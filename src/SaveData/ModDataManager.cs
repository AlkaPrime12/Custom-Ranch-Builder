using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MelonLogger = MelonLoader.MelonLogger;
using SlimeCorralSpawn.Placement;
using UnityEngine;

namespace SlimeCorralSpawn.SaveData
{
    public static class ModDataManager
    {
        private static string SaveDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "SlimeRancher2", "SlimeCorralSpawn"
        );

        private static string LegacySavePath => Path.Combine(SaveDirectory, "moddata.json");

        private static string _currentSlotId;
        private static string _lastKnownSlotId;
        private static ModSaveData currentData;
        private static bool _slotResolved;

        internal static bool IsGuest {get;private set;}
        internal static void EnterGuest(){
            if(IsGuest)return;
            ClearSlot();IsGuest=true;currentData=new ModSaveData();_startupScratch=null;
        }
        internal static void ExitGuest(){
            if(!IsGuest)return;
            ClearSlot();
        }
        public static string CurrentSlotId => IsGuest?"multiplayer": _currentSlotId ?? _lastKnownSlotId ?? "unknown";
        public static bool IsSlotResolved => IsGuest || _slotResolved || !string.IsNullOrEmpty(_lastKnownSlotId);

        // ── Slot resolution ──────────────────────────────────────────────

        /// <summary>
        /// Resolves the current save slot ID from the game's AutoSaveDirector.
        /// Returns null if not yet available (menu, loading, no game loaded).
        /// </summary>

        private static string ResolveSlotId()
        {
            if (_slotResolved && !string.IsNullOrEmpty(_currentSlotId)) return _currentSlotId;
            var slot = PeekCurrentSlot();
            if (slot != null) RememberSlot(slot);
            return slot;
        }

        // CurrentSaveGameName is the live directory identifier. Loading the summary
        // reads an autosave from disk and logs a native exception when RT holds it
        // in a different profile. Never fall back to a rotation index or another save.
        public static string PeekCurrentSlot()
        {
            if (IsGuest) return CurrentSlotId;
            try
            {
                var gc = Il2Cpp.GameContext.Instance;
                if (gc == null) return null;
                var director = gc.AutoSaveDirector;
                if (director == null) return null;
                return SlotKey(director.CurrentSaveGameName());
            }
            catch { return null; }
        }

        internal static string SlotKey(string name) =>
            string.IsNullOrWhiteSpace(name) ? null : "game_" + SanitizeSlotName(name);

        private static void RememberSlot(string slot)
        {
            if (string.IsNullOrEmpty(slot)) return;
            if (slot != _currentSlotId)
                ModEntry.LogInfo($"[CustomRanchBuilder] Slot resuelto → {slot}  (archivo: moddata_{slot}.json)");
            _currentSlotId = slot;
            _lastKnownSlotId = slot;
            _slotResolved = true;
        }

        private static string GetSlotPath()
        {
            if(IsGuest||Starlight.Networking.Multiplayer.IsClient)return null;
            string slot = ResolveSlotId();
            if (string.IsNullOrEmpty(slot))
                slot = _lastKnownSlotId;
            if (string.IsNullOrEmpty(slot)) return null;
            return Path.Combine(SaveDirectory, $"moddata_{slot}.json");
        }

        private static string SanitizeSlotName(string raw)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                raw = raw.Replace(c.ToString(), "_");
            return raw;
        }

        // ── Backups + escritura segura ───────────────────────────────────
        private const int MaxBackups = 6;
        private static string BackupDirectory => Path.Combine(SaveDirectory, "backups");

        /// <summary>Escritura ATÓMICA: escribe a .tmp y reemplaza. NUNCA borra el save válido antes de
        /// asegurar el reemplazo (si Replace falla, no dejar al jugador sin el único archivo bueno).</summary>
        internal static void AtomicWrite(string path, string content, bool preserveBackup = false) =>
            WriteAtomically(path, stream =>
            {
                using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true);
                writer.Write(content);
            }, preserveBackup);

        private static void WriteAtomically(string path, Action<Stream> write, bool preserveBackup)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                {
                    write(stream);
                    stream.Flush(flushToDisk: true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, preserveBackup ? null : path + ".bak");
                else File.Move(tmp, path);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>Copia el save válido a backups/ con timestamp y rota (conserva los últimos MaxBackups por slot).
        /// Punto de rollback: si una versión futura rompe algo, el rancho se puede recuperar.</summary>
        private static void CreateRotatingBackup(string slotPath)
        {
            try
            {
                if (string.IsNullOrEmpty(slotPath) || !File.Exists(slotPath)) return;
                if (!Directory.Exists(BackupDirectory)) Directory.CreateDirectory(BackupDirectory);

                string slot = Path.GetFileNameWithoutExtension(slotPath);   // "moddata_{slot}"
                string dest = Path.Combine(BackupDirectory, $"{slot}.{DateTime.Now:yyyyMMdd_HHmmss}.bak");
                if (!File.Exists(dest)) File.Copy(slotPath, dest, false);

                var files = Directory.GetFiles(BackupDirectory, slot + ".*.bak");
                if (files != null && files.Length > MaxBackups)
                {
                    Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                    for (int i = MaxBackups; i < files.Length; i++)
                        try { File.Delete(files[i]); } catch { }
                }
            }
            catch (Exception ex) { MelonLogger.Warning($"[CustomRanchBuilder] backup falló: {ex.Message}"); }
        }

        /// <summary>Carga el backup VÁLIDO más reciente de este slot (para recuperar de un save corrupto).</summary>
        private static ModSaveData TryLoadNewestBackup(string slotPath)
        {
            try
            {
                if (!Directory.Exists(BackupDirectory)) return null;
                string slot = Path.GetFileNameWithoutExtension(slotPath);
                var files = Directory.GetFiles(BackupDirectory, slot + ".*.bak");
                if (files == null || files.Length == 0) return null;
                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                foreach (var f in files)
                {
                    try
                    {
                        var data = JsonSerializer.Deserialize<ModSaveData>(File.ReadAllText(f));
                        if (data != null)
                        {
                            MelonLogger.Msg($"[CustomRanchBuilder] Rancho RECUPERADO desde backup: {Path.GetFileName(f)}");
                            return data;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Clears the resolved slot — used on scene unload / return to menu.
        /// </summary>
        public static void ClearSlot()
        {
            StartupTrace.Reset();
            try { CustomSlimes.RanchScreen.DiscardHome(); }
            catch(Exception ex){ ModEntry.LogErrorOnce("F5.Reset",ex); }
            try { CustomSlimes.WorldMapLayer.ResetCharts(); }
            catch(Exception ex){ ModEntry.LogErrorOnce("Chart.Reset",ex); }
            try { CustomSlimes.MissionStations.Reset(); }
            catch (Exception ex) { ModEntry.LogErrorOnce("Intercom.Reset",ex); }
            IsGuest=false;SceneBuilder.GameSurfaces.Clear();
            CustomSlimes.RanchScreen.BuildOverlay.ForgetResults();
#if !WORLDS_ONLY
            CustomSlimes.RanchScreen.InvalidateBrowser();
#endif
            AreaMaps.ExpansionDiscovery.Reset();
            _currentSlotId = null;
            _slotResolved = false;
            // CLAVE anti "contaminación entre saves": también olvidar el ÚLTIMO slot conocido. Si no, al
            // cargar OTRO save antes de que su slot resuelva, GetSlotPath caía en _lastKnownSlotId (el save
            // ANTERIOR) → leía/escribía el archivo equivocado y todo lo construido aparecía en TODOS los saves
            // (+ cargaba todo = lag). Ahora, sin slot resuelto, NO se lee/escribe nada hasta resolver el correcto.
            _lastKnownSlotId = null;
            currentData = null;
            _readBlockedPath = null;
            _recoveredPath = null;
            _sceneSave.Clear();
            _indexedModels = null;
            SceneSlots.Clear();
        }

        // ── Initialization / loading ─────────────────────────────────────

        public static void Initialize()
        {
            ModPackManager.EnsureDirectories();
            if (!Directory.Exists(SaveDirectory))
                Directory.CreateDirectory(SaveDirectory);

            _currentSlotId = null;
            _slotResolved = false;
            currentData = null;
        }

        internal static RanchCheckpoint Recovery;
        internal static RanchCheckpoint Checkpoint(){
            if(IsGuest || Starlight.Networking.Multiplayer.IsClient || !_slotResolved || currentData==null ||
               currentData==_startupScratch || _readBlockedPath!=null || _currentSlotId==null)return null;
            return RanchCheckpoint.Pack(_currentSlotId,currentData);
        }
        private static string _readBlockedPath;
        private static string _recoveredPath;

        /// <summary>
        /// Try to load data for the current save slot. Safe to call repeatedly.
        /// Returns true if data was loaded (new or existing).
        /// </summary>
        public static bool LoadForCurrentSlot()
        {
            if(Starlight.Networking.Multiplayer.IsClient){EnterGuest();return true;}
            if(IsGuest)return false;
            if (_readBlockedPath != null) return false;
            if (currentData != null && currentData!=_startupScratch && _slotResolved)
                return true;
            if(currentData==_startupScratch)currentData=null;
            _startupScratch=null;

            string slotPath = GetSlotPath();
            if (slotPath == null) return false;

            bool missing = false;
            try
            {
                currentData = ReadSlotFile(slotPath);
            }
            catch (FileNotFoundException) { missing = true; }
            catch (DirectoryNotFoundException) { missing = true; }
            catch (JsonException ex)
            {
                MelonLogger.Warning($"[CustomRanchBuilder] JSON inválido en '{slotPath}': {ex.Message}");
                try { currentData = ReadSlotFile(slotPath + ".bak"); }
                catch { currentData = TryLoadNewestBackup(slotPath); }
                if (currentData == null)
                {
                    _readBlockedPath = slotPath;
                    MelonLogger.Warning("[CustomRanchBuilder] No hay una copia válida; se conserva el archivo sin sobrescribir.");
                    return false;
                }
                _recoveredPath = slotPath;
            }
            catch (Exception ex)
            {
                _readBlockedPath = slotPath;
                MelonLogger.Warning($"[CustomRanchBuilder] No se pudo leer '{slotPath}'; guardado suspendido para este slot: {ex.Message}");
                return false;
            }

            // NOTA: NO migramos el esquema viejo (moddata_saveSlot*.json). Esa migración hacía que CADA partida
            // sin archivo nuevo heredara TODOS los builds viejos = contaminación. Regla del usuario: una partida
            // nueva o distinta arranca 100% VACÍA. El build viejo (mezclado) queda en los .json viejos, sin usar.

            // Punto de rollback: backup del save válido recién cargado (1 por sesión; rota últimos MaxBackups).
            if (currentData != null && _recoveredPath == null) CreateRotatingBackup(slotPath);

            var recovery=Recovery;
            Recovery=null;
            if(missing && currentData==null && recovery!=null){
                try{
                    currentData=recovery.Restore(_currentSlotId);
                    if(currentData!=null)MelonLogger.Msg("[CustomRanchBuilder] Recuperado desde Starlight CustomSaveData.");
                }catch(Exception ex){ModEntry.LogErrorOnce("Starlight.Restore",ex);}
            }
            // Backward compatibility: migrate legacy moddata.json
            if (missing && currentData == null && File.Exists(LegacySavePath))
            {
                try
                {
                    string json = File.ReadAllText(LegacySavePath);
                    currentData = JsonSerializer.Deserialize<ModSaveData>(json);

                    string migratedPath = GetSlotPath();
                    if (migratedPath != null)
                        Save();
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[CustomRanchBuilder] Failed to load legacy save: {ex.Message}");
                }
            }

            if (currentData == null)
            {
                currentData = new ModSaveData();
                EnsureLists();
            }
            else
            {
                EnsureLists();
            }

            CustomSlimes.WorldMapLayer.Preload(currentData);
            return true;
        }

        private static ModSaveData ReadSlotFile(string path) =>
            JsonSerializer.Deserialize<ModSaveData>(File.ReadAllText(path)) ?? throw new JsonException("El slot no contiene datos.");

        public static void RegisterAllPlots()
        {
            if (currentData == null) return;
            try { AreaMaps.AreaMapService.RestoreNativeIds(currentData); }
            catch (Exception ex) { ModEntry.LogErrorOnce("AreaMap.RestoreNativeIds", ex); }
            foreach (var entry in currentData.Plots)
                Plots.PlotData.RegisterFromSave(entry);
            foreach (var entry in currentData.Structures)
                UI.StructureManager.RegisterFromSave(entry);
            if (currentData.Strokes != null)
                foreach (var s in currentData.Strokes)
                    Placement.FreeDrawTool.RegisterFromSave(s);
            if (currentData.Polygons != null)
                foreach (var pg in currentData.Polygons)
                    Placement.PolygonTool.RegisterFromSave(pg);
            AreaMaps.ExpansionDiscovery.Begin(currentData, CurrentSlotId);
            if (currentData.SceneModels != null)
                foreach (var sm in currentData.SceneModels)
                {
                    if (sm?.UniqueId?.StartsWith("area_scene_", StringComparison.Ordinal) == true &&
                        string.IsNullOrEmpty(sm.NativeId) && SceneBuilder.NativeSceneLoader.Index?.Find(sm.Zone, sm.Key) == null)
                        SceneBuilder.SceneModelStore.EnsureMapModelIndexed(sm.Zone, sm.Key);
                    SceneBuilder.SceneBuilderManager.RegisterFromSave(sm);
                }
            // NO respawnear aquí: PlotData/StructureManager.UpdateRetry lo hace con presupuesto
            // de 1 objeto por frame para no congelar al entrar al rancho.
        }

        private static void EnsureLists()
        {
            if (currentData == null) return;
            if (currentData.Plots == null) currentData.Plots = new List<PlotSaveEntry>();
            if (currentData.Structures == null) currentData.Structures = new List<StructureSaveEntry>();
            if (currentData.Strokes == null) currentData.Strokes = new List<StrokeSaveEntry>();
            if (currentData.Polygons == null) currentData.Polygons = new List<PolygonSaveEntry>();
            if (currentData.SceneModels == null) currentData.SceneModels = new List<SceneModelSaveEntry>();
            if (currentData.PurchasedLicenses == null) currentData.PurchasedLicenses = new List<PurchasedPlotLicense>();
            currentData.Spawners ??= new List<SpawnerSaveEntry>();
            currentData.Encounters ??= new();
            currentData.AreaZones ??= new List<AreaZoneSaveEntry>();
        }

        // ── Save operations ──────────────────────────────────────────────

        /// <summary>Ensure slot is loaded before any save operation.</summary>
        private static ModSaveData _startupScratch;
        private static void EnsureSlotLoaded()
        {
            if (currentData == null || (currentData==_startupScratch && IsSlotResolved))
                LoadForCurrentSlot();
            if (currentData == null)
                currentData = _startupScratch = new ModSaveData();
        }

        public static void SavePlot(Plots.PlotData plot)
        {
            EnsureSlotLoaded();
            SyncPlot(plot);
            Save();
        }

        private static bool SamePlot(PlotSaveEntry stored, Plots.PlotData plot)
        {
            static bool Same(float[] saved, Vector3 value) => saved is {Length:3} &&
                saved[0]==value.x && saved[1]==value.y && saved[2]==value.z;
            var q=plot.Rotation;
            if(!Same(stored.Position,plot.Position) || !Same(stored.Scale,plot.Scale) ||
                stored.Rotation is not {Length:4} r || r[0]!=q.x || r[1]!=q.y || r[2]!=q.z || r[3]!=q.w ||
                stored.PlotName!=plot.PlotName || stored.PlotType!=plot.PlotType.ToString() ||
                stored.PlotSize!=plot.PlotSize.ToString() || stored.PlotIndex!=plot.PlotIndex ||
                stored.UpgradeLevel!=plot.UpgradeLevel || stored.IsEditable!=plot.IsEditable ||
                stored.FeederSpeed!=plot.FeederSpeed || stored.GardenCropId!=plot.GardenCropId ||
                stored.PurchasedUpgrades?.Count!=plot.PurchasedUpgrades.Count ||
                stored.SiloContent?.Count!=(plot.SiloContent?.Count??0))return false;
            for(int i=0;i<stored.PurchasedUpgrades.Count;i++)
                if(stored.PurchasedUpgrades[i]!=plot.PurchasedUpgrades[i])return false;
            for(int i=0;i<stored.SiloContent.Count;i++)
            {
                var a=stored.SiloContent[i];
                var b=plot.SiloContent[i];
                if(a==null || b==null || a.Id!=b.Id || a.Count!=b.Count || a.Role!=b.Role ||
                    a.StorageIdx!=b.StorageIdx || a.Slot!=b.Slot)return false;
            }
            return true;
        }

        public static void SyncPlot(Plots.PlotData plot) => SyncChangedPlot(plot);

        internal static bool SyncChangedPlot(Plots.PlotData plot)
        {
            if(IsGuest||Starlight.Networking.Multiplayer.IsClient)return false;
            EnsureSlotLoaded();
            var stored=currentData.Plots.Find(p=>p.UniqueId==plot.UniqueId);
            if(stored!=null && SamePlot(stored,plot))return false;
            if(stored==null)
            {
                stored=new PlotSaveEntry{UniqueId=plot.UniqueId};
                currentData.Plots.Add(stored);
            }
            stored.PlotName=plot.PlotName;
            stored.Position=new[]{plot.Position.x,plot.Position.y,plot.Position.z};
            stored.Rotation=new[]{plot.Rotation.x,plot.Rotation.y,plot.Rotation.z,plot.Rotation.w};
            stored.Scale=new[]{plot.Scale.x,plot.Scale.y,plot.Scale.z};
            stored.PlotType=plot.PlotType.ToString();
            stored.PlotSize=plot.PlotSize.ToString();
            stored.PlotIndex=plot.PlotIndex;
            stored.UpgradeLevel=plot.UpgradeLevel;
            stored.IsEditable=plot.IsEditable;
            stored.PurchasedUpgrades=new List<string>(plot.PurchasedUpgrades);
            stored.GardenCropId=plot.GardenCropId;
            stored.FeederSpeed=plot.FeederSpeed;
            stored.SiloContent=ToSiloEntries(plot.SiloContent);
            CustomSlimes.WorldMapLayer.PlotsChanged();
            RanchNetwork.Changed();
            return true;
        }

        private static List<SiloSlotEntry> ToSiloEntries(List<Plots.PlotData.SiloSlotData> src)
        {
            var list = new List<SiloSlotEntry>();
            if (src != null)
                foreach (var s in src)
                    if (s != null) list.Add(new SiloSlotEntry { Role = s.Role, StorageIdx = s.StorageIdx, Slot = s.Slot, Id = s.Id, Count = s.Count });
            return list;
        }

        public static void RemovePlot(string uniqueId)
        {
            if (currentData == null) return;
            if(currentData.Plots.RemoveAll(p => p.UniqueId == uniqueId)>0)CustomSlimes.WorldMapLayer.PlotsChanged();
            Save();
        }

        // A drag updates many pieces in one edit. Index the current list once per edit.
        static readonly Dictionary<string,int> structureSlots = new(StringComparer.Ordinal);
        static List<StructureSaveEntry> editStructures;
        static int editCount;

        static StructureSaveEntry FindStructure(List<StructureSaveEntry> list,string id)
        {
            if (editDepth==0) return list.Find(s=>s?.UniqueId==id);
            if (editStructures==list && editCount==list.Count)
            {
                if(!structureSlots.TryGetValue(id,out int slot))return null;
                if(list[slot]?.UniqueId==id)return list[slot];
            }
            structureSlots.Clear();
            for(int i=0;i<list.Count;i++)
                if(list[i]?.UniqueId is string key)structureSlots.TryAdd(key,i);
            editStructures=list;
            editCount=list.Count;
            return structureSlots.TryGetValue(id,out int index) ? list[index] : null;
        }

        public static void SaveStructure(StructureSaveEntry structure, bool defer = false)
        {
            if (string.IsNullOrEmpty(structure?.UniqueId)) return;
            EnsureSlotLoaded();
            var list=currentData.Structures ??= new();
            var existing = FindStructure(list,structure.UniqueId);
            if (existing != null)
            {
                existing.DefinitionId = structure.DefinitionId;
                existing.Position = structure.Position;
                existing.Rotation = structure.Rotation;
                existing.Scale = structure.Scale <= 0f ? 1f : structure.Scale;
                existing.ScaleXYZ = structure.ScaleXYZ;
                existing.SizeX = structure.SizeX;
                existing.SizeZ = structure.SizeZ;
                existing.Surface = structure.Surface;
                existing.Mat = structure.Mat;
                existing.Tint = structure.Tint;
            }
            else
            {
                currentData.Structures.Add(new StructureSaveEntry
                {
                    UniqueId = structure.UniqueId,
                    DefinitionId = structure.DefinitionId,
                    Position = structure.Position,
                    Rotation = structure.Rotation,
                    Scale = structure.Scale <= 0f ? 1f : structure.Scale,
                    ScaleXYZ = structure.ScaleXYZ,
                    SizeX = structure.SizeX,
                    SizeZ = structure.SizeZ,
                    Surface = structure.Surface,
                    Mat = structure.Mat,
                    Tint = structure.Tint
                });
                if (editDepth!=0)
                {
                    structureSlots[structure.UniqueId]=list.Count-1;
                    editCount=list.Count;
                }
            }

            if (defer || editDepth!=0) QueueSceneSave();
            else { CustomSlimes.WorldMapLayer.Dirty(); Save(); }
        }

        public static void RemoveStructure(string uniqueId)
        {
            CustomSlimes.WorldMapLayer.Dirty();
            if (currentData == null) return;
            currentData.Structures.RemoveAll(s => s.UniqueId == uniqueId);
            Save();
        }

        public static void SaveStroke(StrokeSaveEntry stroke)
        {
            EnsureSlotLoaded();
            if (currentData.Strokes == null) currentData.Strokes = new List<StrokeSaveEntry>();
            currentData.Strokes.RemoveAll(s => s.UniqueId == stroke.UniqueId);
            currentData.Strokes.Add(stroke);
            Save();
        }

        public static void RemoveStroke(string uniqueId)
        {
            if (currentData == null || currentData.Strokes == null) return;
            currentData.Strokes.RemoveAll(s => s.UniqueId == uniqueId);
            Save();
        }

        /// <summary>Borra del SAVE todo lo dibujado a mano: trazos (Free Draw), formas irregulares (Polygon) y las
        /// estructuras internas "free_*" (Draw Floor). Sin esto, limpiar solo la memoria hacía que TODO VOLVIERA
        /// al recargar la partida (las listas seguían en el archivo). Devuelve cuántas entradas se quitaron.</summary>
        public static int WipeDrawnFromSave()
        {
            EnsureSlotLoaded();
            if (currentData == null) return 0;
            int n = 0;
            try
            {
                if (currentData.Strokes != null) { n += currentData.Strokes.Count; currentData.Strokes.Clear(); }
                if (currentData.Polygons != null) { n += currentData.Polygons.Count; currentData.Polygons.Clear(); }
                if (currentData.Structures != null)
                {
                    int before = currentData.Structures.Count;
                    currentData.Structures.RemoveAll(s =>
                        s != null && !string.IsNullOrEmpty(s.DefinitionId) && s.DefinitionId.StartsWith("free_"));
                    n += before - currentData.Structures.Count;
                }
            }
            catch (Exception ex) { MelonLogger.Error($"[CustomRanchBuilder] WipeDrawnFromSave: {ex.Message}"); }
            ForceSave();
            return n;
        }

        /// <summary>Cuántas piezas DIBUJADAS quedan en el archivo del slot (verificación del "borrar dibujos").</summary>
        public static int CountDrawnInSave()
        {
            if (currentData == null) return 0;
            int n = 0;
            try
            {
                if (currentData.Strokes != null) n += currentData.Strokes.Count;
                if (currentData.Polygons != null) n += currentData.Polygons.Count;
                if (currentData.Structures != null)
                    foreach (var st in currentData.Structures)
                        if (st != null && !string.IsNullOrEmpty(st.DefinitionId) && st.DefinitionId.StartsWith("free_")) n++;
            }
            catch { }
            return n;
        }

        public static void SavePolygon(PolygonSaveEntry poly)
        {
            CustomSlimes.WorldMapLayer.Dirty();
            EnsureSlotLoaded();
            if (currentData.Polygons == null) currentData.Polygons = new List<PolygonSaveEntry>();
            currentData.Polygons.RemoveAll(s => s.UniqueId == poly.UniqueId);
            currentData.Polygons.Add(poly);
            Save();
        }

        public static void RemovePolygon(string uniqueId)
        {
            CustomSlimes.WorldMapLayer.Dirty();
            if (currentData == null || currentData.Polygons == null) return;
            currentData.Polygons.RemoveAll(s => s.UniqueId == uniqueId);
            Save();
        }

        // Group transforms update many models every frame. Keep their original list order
        // and rebuild the index only when the save or the list membership changes.
        private static List<SceneModelSaveEntry> _indexedModels;
        private static readonly Dictionary<string, int> SceneSlots = new(StringComparer.Ordinal);
        private static int _indexedCount;

        public static void SaveSceneModel(SceneModelSaveEntry m)
        {
            EnsureSlotLoaded();
            if (currentData == null) return;
            if (currentData.SceneModels == null) currentData.SceneModels = new List<SceneModelSaveEntry>();
            var models = currentData.SceneModels;
            if (string.IsNullOrEmpty(m?.UniqueId)) return;
            int index = SceneIndex(models, m.UniqueId);
            if (index >= 0)
                models[index] = m;
            else
            {
                SceneSlots[m.UniqueId] = models.Count;
                models.Add(m);
            }
            _indexedCount = models.Count;
            QueueSceneSave();
        }

        private static int SceneIndex(List<SceneModelSaveEntry> models, string id)
        {
            if (_indexedModels == models && _indexedCount == models.Count)
            {
                if (!SceneSlots.TryGetValue(id, out int slot)) return -1;
                if (models[slot]?.UniqueId == id) return slot;
            }
            SceneSlots.Clear();
            for (int i = 0; i < models.Count; i++)
                if (models[i]?.UniqueId is string key) SceneSlots[key] = i;
            _indexedModels = models;
            _indexedCount = models.Count;
            return SceneSlots.TryGetValue(id, out int index) ? index : -1;
        }

        internal static SceneModelSaveEntry FinishTarget(string id)
        {
            var models = currentData?.SceneModels;
            if (models == null || string.IsNullOrEmpty(id)) return null;
            int slot = SceneIndex(models, id);
            return slot < 0 ? null : models[slot];
        }

        internal static ModSaveData TakeSelection(HashSet<string> ids)
        {
            var removed = new ModSaveData();
            if (ids.Count == 0 || currentData == null) return removed;
            // Repeated single-model deletes reuse the placement index. Scene order
            // isn't identity: the save, history and network all address pieces by UID.
            if(ids.Count==1 && currentData.SceneModels is {} models){
                using var it=ids.GetEnumerator();
                if(it.MoveNext() && it.Current is string key && SceneIndex(models,key) is int slot && slot>=0){
                    removed.SceneModels.Add(models[slot]);
                    int last=models.Count-1;
                    if(slot!=last){
                        models[slot]=models[last];
                        if(models[slot]?.UniqueId is string moved)SceneSlots[moved]=slot;
                    }
                    models.RemoveAt(last);SceneSlots.Remove(key);_indexedCount=models.Count;
                    QueueSceneSave();
                    return removed;
                }
            }
            currentData.SceneModels?.RemoveAll(row =>
            {
                if (row?.UniqueId == null || !ids.Contains(row.UniqueId)) return false;
                removed.SceneModels.Add(row);
                return true;
            });
            currentData.Structures?.RemoveAll(row =>
            {
                if (row?.UniqueId == null || !ids.Contains(row.UniqueId)) return false;
                removed.Structures.Add(row);
                return true;
            });
            if (removed.SceneModels.Count > 0) { _indexedModels = null; SceneSlots.Clear(); }
            if (removed.Structures.Count > 0) { editStructures = null; structureSlots.Clear(); }
            if (removed.SceneModels.Count + removed.Structures.Count > 0) QueueSceneSave();
            return removed;
        }

        public static void RemoveSceneModel(string uniqueId)
        {
            if (currentData == null || currentData.SceneModels == null) return;
            if (currentData.SceneModels.RemoveAll(s => s?.UniqueId == uniqueId) != 0)
            {
                _indexedModels = null;
                QueueSceneSave();
            }
        }

        /// <summary>Borra TODOS los modelos de escena colocados del slot (botón "Borrar modelos").</summary>
        public static void WipeSceneModels()
        {
            if (currentData == null || currentData.SceneModels == null) return;
            currentData.SceneModels.Clear();
            CustomSlimes.WorldMapLayer.Dirty();
            _indexedModels = null;
            Save();
        }

        /// <summary>Fuerza guardado antes de salir (usa el último slot conocido si hace falta).</summary>
        public static void FlushBeforeQuit()
        {
            try
            {
                if (currentData == null)
                    LoadForCurrentSlot();
                if (currentData == null && !string.IsNullOrEmpty(_lastKnownSlotId))
                    currentData = new ModSaveData();
                _lastSaveTime = -999;   // sin cooldown al cerrar
                Save();
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[CustomRanchBuilder] FlushBeforeQuit failed: {ex.Message}");
            }
        }

        private static double _lastSaveTime;
        private static SceneSaveSchedule _sceneSave;

        // All changed entries remain visible to saves. Notify the map and network once per group edit.
        private static int editDepth;
        private static bool pendingEdit;
        internal readonly struct SceneEdit : System.IDisposable {
            public void Dispose(){
                if(--editDepth!=0)return;
                editStructures=null;
                if(pendingEdit){
                    pendingEdit=false;
                    QueueSceneSave();
                }
            }
        }
        internal static SceneEdit BeginSceneEdit(){
            ++editDepth;
            return default;
        }
        internal static void QueueSceneSave(){
            if(editDepth!=0){pendingEdit=true;return;}
            CustomSlimes.WorldMapLayer.Dirty();
            RanchNetwork.Changed();
            if(!IsGuest&&!Starlight.Networking.Multiplayer.IsClient)_sceneSave.MarkDirty(Time.realtimeSinceStartupAsDouble);
        }

        internal static void TickSceneSave()
        {
            if (_sceneSave.CanAttempt(Time.realtimeSinceStartupAsDouble, _lastSaveTime)) Save();
        }

        /// <summary>Guardado inmediato (sin cooldown). Para acciones puntuales como CLEAR ALL.</summary>
        public static void ForceSave()
        {
            _lastSaveTime = -999;
            Save();
        }

        /// <summary>CLEAR ALL: vacía TODO el contenido custom de los datos y guarda al instante.</summary>
        public static void WipeAllCustomData()
        {
            if (currentData == null) currentData = new ModSaveData();
            try { currentData.Plots?.Clear(); } catch { }
            try { currentData.Structures?.Clear(); } catch { }
            try { currentData.Strokes?.Clear(); } catch { }
            try { currentData.Polygons?.Clear(); } catch { }
            try { currentData.SceneModels?.Clear(); } catch { }
            foreach (var zone in currentData.AreaZones)
                if (!string.IsNullOrEmpty(zone?.PackageId)) currentData.SuppressExpansion(zone.PackageId);
            currentData.AreaZones.Clear();
            currentData.Encounters.Clear();
            try { currentData.PurchasedLicenses?.Clear(); } catch { }
            currentData.TotalPlotsPlaced = 0;
            ForceSave();
        }

        public static void Save()
        {
            RanchNetwork.Changed();
            if(IsGuest||Starlight.Networking.Multiplayer.IsClient)return;
            try
            {
                // Cooldown de 5s entre escrituras a disco para evitar hitcheos por cada mutación.
                double now = Time.realtimeSinceStartupAsDouble;
                if (now - _lastSaveTime < 5.0) { if(currentData!=null && currentData!=_startupScratch)QueueSceneSave(); return; }

                // No escribir si no hay datos cargados (p.ej. tras ClearSlot): evita pisar un save válido con
                // un archivo VACÍO. Una partida nueva real tiene currentData = ModSaveData() vacío (no null).
                if (currentData == null || currentData==_startupScratch) return;

                string path = GetSlotPath();
                if (path == null)
                {
                    // Menu/startup callbacks can run before a save exists. Never write anonymous data.
                    QueueSceneSave();
                    return;
                }

                if (string.Equals(path, _readBlockedPath, StringComparison.OrdinalIgnoreCase)) return;
                ModPackManager.EnsureDirectories();
                WriteCurrentData(path, now);
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[CustomRanchBuilder] Failed to save: {ex.Message}");
            }
        }

        private static void WriteCurrentData(string path, double now)
        {
            if(IsGuest||Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("Solo guarda el anfitrión");
            RanchNetwork.Changed();
            Directory.CreateDirectory(SaveDirectory);
            currentData.PackFormatVersion = ModPackManager.ModVersion;
            currentData.LastSaveTime = DateTime.Now.ToString("o");
            bool recovered = string.Equals(path, _recoveredPath, StringComparison.OrdinalIgnoreCase);
            WriteAtomically(path, stream => JsonSerializer.Serialize(stream, currentData), preserveBackup: recovered);
            if (recovered) _recoveredPath = null;
            _lastSaveTime = now;
            _sceneSave.Clear();
        }

        internal static void CommitArea(ModSaveData pieces, AreaZoneSaveEntry zone, AreaMaps.AreaSelection remove)
        {
            if(IsGuest||Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("El anfitrión instala los mundos.");
            string live = PeekCurrentSlot();
            string path = GetSlotPath();
            if (currentData == null || path == null || !IsSlotResolved)
                throw new InvalidOperationException("Abrí una partida antes de colocar el mapa.");
            if (live != null && live != _currentSlotId)
                throw new InvalidOperationException("Cambió la partida. Volvé a abrir el save y reintentá.");
            if (string.Equals(path, _readBlockedPath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("La partida está protegida porque falló la lectura del guardado.");

            EnsureLists();
            var before = currentData;
            var next = before.CopyForAreaEdit();
            if (remove != null)
            {
                foreach (var previous in before.AreaZones)
                    if (previous != null && remove.Zones.Contains(previous.Id))
                        next.SuppressExpansion(previous.PackageId);
                remove.RemoveFrom(next);
            }
            if (zone != null)
            {
                next.Plots.AddRange(pieces.Plots);
                next.Structures.AddRange(pieces.Structures);
                next.Strokes.AddRange(pieces.Strokes);
                next.Polygons.AddRange(pieces.Polygons);
                next.SceneModels.AddRange(pieces.SceneModels);
                next.Spawners.AddRange(pieces.Spawners);
                next.Encounters.AddRange(pieces.Encounters);
                next.AreaZones.Add(zone);
                next.DisabledExpansions?.RemoveAll(id => string.Equals(id, zone.PackageId, StringComparison.OrdinalIgnoreCase));
            }
            currentData = next;
            CustomSlimes.WorldMapLayer.Dirty();
            try { WriteCurrentData(path, Time.realtimeSinceStartupAsDouble); }
            catch
            {
                currentData = before;
                throw;
            }
        }

        // ── Querying ─────────────────────────────────────────────────────

        public static List<PlotSaveEntry> GetAllPlots()
        {
            EnsureSlotLoaded();
            return currentData?.Plots ?? new List<PlotSaveEntry>();
        }

        public static ModSaveData GetCurrentData()
        {
            EnsureSlotLoaded();
            return currentData;
        }

        /// <summary>
        /// True si ya hay un slot de partida en memoria. No consulta Peek (en free cam el summary
        /// del juego a veces viene null y bloqueaba capturar/guardar mapas).
        /// </summary>
        public static bool HasLoadedSlot()
        {
            EnsureSlotLoaded();
            if(IsGuest)return currentData!=null;
            return currentData != null && currentData!=_startupScratch && IsSlotResolved && GetSlotPath() != null;
        }

        public static void ReplaceCurrentData(ModSaveData data)
            =>ReplaceCurrentData(data,true);
        internal static void ReplaceCurrentData(ModSaveData data,bool chartChanged)
        {
            _indexedModels=null;SceneSlots.Clear();RanchNetwork.Changed();
            currentData = data ?? new ModSaveData();
            if(chartChanged)CustomSlimes.WorldMapLayer.Dirty();
            EnsureLists();
        }

        /// <summary>Fusiona por UniqueId (plots/structures/strokes/polygons); el paquete importado gana en conflictos.</summary>
        public static void MergeData(ModSaveData incoming)
        {
            EnsureSlotLoaded();
            if (incoming == null) return;
            EnsureLists();

            MergeById(currentData.Plots, incoming.Plots, p => p.UniqueId);
            MergeById(currentData.Structures, incoming.Structures, s => s.UniqueId);
            MergeById(currentData.Spawners, incoming.Spawners, s => s.Id);
            MergeById(currentData.Encounters, incoming.Encounters, s => s.Id);
            MergeById(currentData.AreaZones, incoming.AreaZones, s => s.Id);
            if (incoming.Strokes != null)
            {
                if (currentData.Strokes == null) currentData.Strokes = new List<StrokeSaveEntry>();
                MergeById(currentData.Strokes, incoming.Strokes, s => s.UniqueId);
            }
            if (incoming.Polygons != null)
            {
                if (currentData.Polygons == null) currentData.Polygons = new List<PolygonSaveEntry>();
                MergeById(currentData.Polygons, incoming.Polygons, p => p.UniqueId);
            }
            if (incoming.SceneModels != null)
            {
                if (currentData.SceneModels == null) currentData.SceneModels = new List<SceneModelSaveEntry>();
                MergeById(currentData.SceneModels, incoming.SceneModels, s => s.UniqueId);
                CustomSlimes.WorldMapLayer.Dirty();
            }
            if (incoming.PurchasedLicenses != null)
            {
                if (currentData.PurchasedLicenses == null) currentData.PurchasedLicenses = new List<PurchasedPlotLicense>();
                MergeById(currentData.PurchasedLicenses, incoming.PurchasedLicenses, l => l.LicenseId);
            }

            if (incoming.TotalPlotsPlaced > currentData.TotalPlotsPlaced)
                currentData.TotalPlotsPlaced = incoming.TotalPlotsPlaced;
            if (incoming.TotalNewbucksSpent > currentData.TotalNewbucksSpent)
                currentData.TotalNewbucksSpent = incoming.TotalNewbucksSpent;
        }

        private static void MergeById<T>(List<T> dst, List<T> src, Func<T, string> idFn) where T : class
        {
            if (src == null || dst == null || idFn == null) return;
            foreach (var item in src)
            {
                if (item == null) continue;
                string id = idFn(item);
                if (string.IsNullOrEmpty(id)) { dst.Add(item); continue; }
                int idx = dst.FindIndex(x => x != null && idFn(x) == id);
                if (idx >= 0) dst[idx] = item;
                else dst.Add(item);
            }
        }
    }

    [System.Serializable]
    public class ModSaveData
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public WeatherProfile RanchWeather {get;set;}
        // Only list membership changes. Keep the original entries and all other save
        // fields intact until the combined replacement has been written successfully.
        internal ModSaveData CopyForAreaEdit()
        {
            var copy = (ModSaveData)MemberwiseClone();
            copy.Plots = new(Plots);
            copy.Structures = new(Structures);
            copy.Strokes = new(Strokes);
            copy.Polygons = new(Polygons);
            copy.SceneModels = new(SceneModels);
            copy.Spawners = new(Spawners);
            copy.Encounters = new(Encounters);
            copy.AreaZones = new(AreaZones);
            if (DisabledExpansions != null) copy.DisabledExpansions = new(DisabledExpansions);
            return copy;
        }

        // Per-save opt-out. Removing an installation must survive the next launch with its DLL present.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public List<string> DisabledExpansions { get; set; }

        internal void SuppressExpansion(string packageId)
        {
            if (string.IsNullOrEmpty(packageId)) return;
            DisabledExpansions ??= new();
            if (!DisabledExpansions.Contains(packageId)) DisabledExpansions.Add(packageId);
        }

        public string PackFormatVersion { get; set; } = ModPackManager.ModVersion;
        public List<PlotSaveEntry> Plots { get; set; } = new List<PlotSaveEntry>();
        public List<StructureSaveEntry> Structures { get; set; } = new List<StructureSaveEntry>();
        public List<StrokeSaveEntry> Strokes { get; set; } = new List<StrokeSaveEntry>();
        public List<PolygonSaveEntry> Polygons { get; set; } = new List<PolygonSaveEntry>();
        public List<SceneModelSaveEntry> SceneModels { get; set; } = new List<SceneModelSaveEntry>();
        public List<PurchasedPlotLicense> PurchasedLicenses { get; set; } = new List<PurchasedPlotLicense>();
        public List<SpawnerSaveEntry> Spawners { get; set; } = new List<SpawnerSaveEntry>();
        public List<Encounter> Encounters { get; set; } = new();
        public List<AreaZoneSaveEntry> AreaZones { get; set; } = new List<AreaZoneSaveEntry>();
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public float[] WorldReturn { get; set; }
        public string LastSaveTime { get; set; }
        public int TotalPlotsPlaced { get; set; }
        public int TotalNewbucksSpent { get; set; }

        // Forward-compat: campos de versiones MÁS NUEVAS que esta build no conoce se conservan al re-guardar
        // (no se pierden datos si el jugador abre el save con una versión vieja y vuelve a la nueva).
        [System.Text.Json.Serialization.JsonExtensionData]
        public Dictionary<string, JsonElement> ExtraData { get; set; }
    }

    public sealed partial class AreaZoneSaveEntry
    {
        public string Id { get; set; }
        public string PackageId { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string SectionKey { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool CustomWorld { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int WorldSky { get; set; }
        public int WorldNightSky { get; set; }
        public int WorldSea { get; set; }
        public int CloudTint { get; set; }
        public int SunTint { get; set; }
        public int MoonTint { get; set; }
        public int SunSize { get; set; }
        public int MoonSize { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public WeatherProfile Weather {get;set;}
        public string Name { get; set; }
        public float[] Origin { get; set; }
        public float[] Size { get; set; }
        public DateTime InstalledUtc { get; set; }
    }

    /// <summary>Un spawner de slimes/gallinas colocado por el jugador (feature SlimeSpawner).</summary>
    [System.Serializable]
    public class SpawnerSaveEntry
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string SceneGroup {get;set;}
        public string Id { get; set; }
        public string Kind { get; set; }              // "Slime" | "Animal"
        public float[] Position { get; set; }
        public float IntervalSeconds { get; set; }
        /// <summary>True = IntervalSeconds es tiempo real. Los saves viejos lo guardaban como minutos de juego.</summary>
        public bool IntervalReal { get; set; }
        public int MaxAlive { get; set; }
        public float Radius { get; set; }
        public bool RespawnIfEmpty { get; set; }
        public bool Enabled { get; set; }
        public List<string> Ids { get; set; } = new List<string>();
        public float Yaw { get; set; }
        public float LaunchForce { get; set; }
        public bool Radiant { get; set; }
        public string LargoWith { get; set; }
    }

    [System.Serializable]
    public class PlotSaveEntry
    {
        public string UniqueId { get; set; }
        public string PlotName { get; set; }
        public float[] Position { get; set; }
        public float[] Rotation { get; set; }
        public float[] Scale { get; set; }
        public string PlotType { get; set; }
        public string PlotSize { get; set; }
        public int PlotIndex { get; set; }
        public int UpgradeLevel { get; set; }
        public bool IsEditable { get; set; }
        public List<string> PurchasedUpgrades { get; set; } = new List<string>();
        public string GardenCropId { get; set; }
        public string FeederSpeed { get; set; }
        public List<SiloSlotEntry> SiloContent { get; set; } = new List<SiloSlotEntry>();

        [System.Text.Json.Serialization.JsonExtensionData]
        public Dictionary<string, JsonElement> ExtraData { get; set; }
    }

    [System.Serializable]
    public class SiloSlotEntry
    {
        public string Role { get; set; }
        public int StorageIdx { get; set; }
        public int Slot { get; set; }
        public string Id { get; set; }
        public int Count { get; set; }
    }

    [System.Serializable]
    public class StructureSaveEntry
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string Surface {get;set;}
        public string UniqueId { get; set; }
        public string DefinitionId { get; set; }
        public float[] Position { get; set; }
        public float[] Rotation { get; set; }
        public float Scale { get; set; } = 1f;
        public float[] ScaleXYZ { get; set; }
        public float SizeX { get; set; }
        public float SizeZ { get; set; }
        public int Mat { get; set; } = -1;      // material pintado (-1 = original)
        public float[] Tint { get; set; }        // color pintado (null = ninguno)
    }

    /// <summary>Un modelo de escena colocado por SceneBuilder (clon de un prop del mundo). Se re-crea en el
    /// load buscando en el catálogo el modelo Zona/Key y clonando su Sample vivo.</summary>
    [System.Serializable]
    public class SceneModelSaveEntry
    {
        internal SceneModelSaveEntry Copy() => (SceneModelSaveEntry)MemberwiseClone();

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string Finish { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int TintRgb { get; set; }
        public string UniqueId { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string NativeId { get; set; }
        public string Zone { get; set; }        // raíz de zona del catálogo (zoneConservatory…)
        public string Key { get; set; }         // nombre base del modelo (rockFields, areaFieldsPlane…)
        public float[] Position { get; set; }
        public float[] Rotation { get; set; }   // quaternion
        public float Scale { get; set; } = 1f;
        public float[] Scale3 { get; set; }     // xyz no uniforme (null = Scale en los 3)
    }

    [System.Serializable]
    public class StrokeSaveEntry
    {
        public string UniqueId { get; set; }
        public float[] Points { get; set; }    // x,y,z por punto (aplanado)
        public float[] Normals { get; set; }   // x,y,z por punto (aplanado)
        public int Mat { get; set; }
        public float Width { get; set; } = 0.18f;
        public float[] Tint { get; set; }       // color del trazo (RGBA)
        public int Style { get; set; }           // 0 Ribbon, 1 MultiLine, 2 Scatter, 3 Soft, 4 Chalk
        public int[] Active { get; set; }        // 1/0 por punto (borrador parcial). null = todos activos.
        public float Lift { get; set; }          // levante en Z para que los trazos se cubran sin pelearse
    }

    [System.Serializable]
    public class PolygonSaveEntry
    {
        public string UniqueId { get; set; }
        public float[] Verts { get; set; }   // x,y,z del 1er punto + x,z relativos de cada punto (ver PolygonTool)
        public float Height { get; set; } = 0.3f;
        public int Mat { get; set; }
    }

    [System.Serializable]
    public class PurchasedPlotLicense
    {
        public string LicenseId { get; set; }
        public string PlotType { get; set; }
        public string PlotSize { get; set; }
        public int PurchaseTime { get; set; }
    }
}
