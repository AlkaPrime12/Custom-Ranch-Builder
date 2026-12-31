using System;
using System.Collections.Generic;
using UnityEngine;
using MelonLoader;
using SlimeCorralSpawn.Placement;

namespace SlimeCorralSpawn.Plots
{
    public class PlotData
    {
        public string UniqueId;
        public PlotType PlotType;
        public PlotSize PlotSize;
        public int PlotIndex;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public string PlotName;
        public bool IsEditable = true;
        public int UpgradeLevel = 0;
        public List<string> PurchasedUpgrades = new List<string>();
        public GameObject LinkedObject;

        // Contenido persistido por nosotros (no depende del modelo del juego).
        public string GardenCropId;                                     // cultivo plantado (jardín)
        public List<SiloSlotData> SiloContent = new List<SiloSlotData>(); // plorts/recursos del silo
        public string FeederSpeed;                                      // SlimeFeeder.FeedSpeed enum name
        // Runtime-only: el contenido ya fue restaurado tras recargar. Hasta entonces NO capturar
        // (evita pisar lo guardado con un plot recién spawneado y vacío).
        [System.NonSerialized] public bool ContentReady;
        [System.NonSerialized] private float retryAt;
        private static int restoreCursor;
        private static float nextAudit;

        // OPTIMIZACIÓN anti-lag: cachear el LandPlot para no hacer GetComponentInChildren en CADA tick
        // de CADA driver (collector/feeder/garden/content). Con muchos corrales eso era lag mid-game.
        [System.NonSerialized] private Il2Cpp.LandPlot _cachedLp;
        public Il2Cpp.LandPlot GetLandPlot()
        {
            try { if (_cachedLp != null) return _cachedLp; } catch { _cachedLp = null; }   // null de Unity = destruido
            try { if (LinkedObject != null) _cachedLp = LinkedObject.GetComponentInChildren<Il2Cpp.LandPlot>(true); } catch { }
            return _cachedLp;
        }

        public class SiloSlotData
        {
            public string Role;       // "Feeder" | "Collector" | null (legacy)
            public int StorageIdx;
            public int Slot;
            public string Id;
            public int Count;
        }

        private static Dictionary<string, PlotData> allPlots = new Dictionary<string, PlotData>();

        /// <summary>Recorre las parcelas colocadas por el jugador. Solo lectura.</summary>
        /// <remarks>Lo usa VanillaPlotHider para saber cuáles NO debe ocultar.</remarks>
        public static IEnumerable<PlotData> AllPlots() => allPlots.Values;
        private static bool _dataLoaded;
        internal static bool Registered=>_dataLoaded;

        // ANTI-LAG: GetAll() lo llaman varios drivers VARIAS veces por segundo. Antes alocaba una List nueva
        // cada vez (GC que escala con la cantidad de plots → stutter con muchos plots). Ahora devuelve un
        // snapshot CACHEADO que sólo se reconstruye cuando cambia el conjunto de plots. El rebuild crea una
        // List NUEVA (no muta la vieja) → seguro ante re-entrancia (un foreach en curso conserva su lista).
        private static List<PlotData> _snapshot = new List<PlotData>();
        private static bool _snapshotDirty = true;

        public static void Register(PlotData data)
        {
            allPlots[data.UniqueId] = data;
            nextAudit = 0;
            _snapshotDirty = true;
        }

        public static void Unregister(string uniqueId)
        {
            allPlots.Remove(uniqueId);
            _snapshotDirty = true;
        }

        public static PlotData Find(string uniqueId)
        {
            if (allPlots.TryGetValue(uniqueId, out var data))
                return data;
            return null;
        }

        public static PlotData FindByName(string plotName)
        {
            foreach (var kv in allPlots)
            {
                if (kv.Value.PlotName == plotName) return kv.Value;
            }
            return null;
        }

        public static List<PlotData> GetAll()
        {
            if (_snapshotDirty)
            {
                _snapshot = new List<PlotData>(allPlots.Values);   // lista NUEVA (re-entrancia segura); solo al cambiar
                _snapshotDirty = false;
            }
            return _snapshot;   // NO mutar la lista devuelta (los callers solo iteran)
        }

        public static int Count => allPlots.Count;

        /// <summary>CLEAR ALL: destruye los GameObjects de TODOS los plots y vacía el registro.</summary>
        public static void DestroyAndClearAll()
        {
            foreach (var kv in allPlots)
            {
                try { if (kv.Value != null && kv.Value.LinkedObject != null) UnityEngine.Object.Destroy(kv.Value.LinkedObject); }
                catch { }
            }
            allPlots.Clear();
            _snapshotDirty = true;
        }

        public static string GenerateUniqueId()
        {
            return $"SCP_{DateTime.Now.Ticks}_{UnityEngine.Random.Range(1000, 9999)}";
        }

        public static void RegisterFromSave(SaveData.PlotSaveEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.UniqueId) && allPlots.ContainsKey(entry.UniqueId)) return;

            PlotType pt; PlotSize ps;
            Enum.TryParse(entry.PlotType, out pt);
            Enum.TryParse(entry.PlotSize, out ps);

            string uid = !string.IsNullOrEmpty(entry.UniqueId) ? entry.UniqueId : GenerateUniqueId();

            var pd = new PlotData();
            pd.UniqueId = uid;
            pd.PlotType = pt;
            pd.PlotSize = ps;
            pd.PlotIndex = entry.PlotIndex;
            pd.Position = new Vector3(entry.Position[0], entry.Position[1], entry.Position[2]);
            pd.Rotation = new Quaternion(entry.Rotation[0], entry.Rotation[1], entry.Rotation[2], entry.Rotation[3]);
            if (entry.Scale != null && entry.Scale.Length >= 3)
                pd.Scale = new Vector3(entry.Scale[0], entry.Scale[1], entry.Scale[2]);
            else
                pd.Scale = GetDefaultScale(ps);
            CopyState(pd,entry);
            pd.ContentReady = false;
            pd.LinkedObject = null;
            allPlots[uid] = pd;
            nextAudit=0;
            _snapshotDirty = true;
        }

        internal static bool UpdateSnapshot(SaveData.PlotSaveEntry entry)
        {
            if(!allPlots.TryGetValue(entry.UniqueId,out var pd))return false;
            CopyState(pd,entry);
            var plot=pd.GetLandPlot();
            if(plot!=null && plot._model!=null){
                RealPlotFactory.ApplySavedUpgrades(plot,pd.UniqueId);
                FeederSpeedHelper.RestoreToModel(plot._model,pd);
            }
            return true;
        }

        private static void CopyState(PlotData pd,SaveData.PlotSaveEntry entry)
        {
            pd.PlotName = entry.PlotName;
            pd.UpgradeLevel = entry.UpgradeLevel;
            pd.IsEditable = entry.IsEditable;
            pd.PurchasedUpgrades = entry.PurchasedUpgrades != null ? new List<string>(entry.PurchasedUpgrades) : new List<string>();
            pd.GardenCropId = entry.GardenCropId;
            pd.FeederSpeed = entry.FeederSpeed;
            pd.SiloContent = new List<SiloSlotData>();
            if (entry.SiloContent != null)
                foreach (var s in entry.SiloContent)
                    if (s != null) pd.SiloContent.Add(new SiloSlotData { Role = s.Role, StorageIdx = s.StorageIdx, Slot = s.Slot, Id = s.Id, Count = s.Count });
        }

        public static void RestoreLinkedObjects()
        {
            // Intencionalmente vacío: UpdateRetry respawnea con presupuesto (1 plot/intervalo).
        }

        /// <summary>Al volver al menú principal: desvincular todo para re-spawnear limpio al re-entrar.</summary>
        public static void ResetLinksForSceneChange()
        {
            restoreCursor=0;nextAudit=0;
            foreach (var kv in allPlots) { kv.Value.LinkedObject = null;kv.Value.retryAt=0; }
            ContentPersistence.ClearCache();
            Placement.CorralRegistrationHelper.ClearRegistrationState();
            Placement.UpgradeActivationHelper.ClearState();
        }

        /// <summary>Al cambiar de save: forzar re-carga de datos desde el slot correcto.</summary>
        public static void ResetLoadState()
        {
            _dataLoaded = false;
            restoreCursor=0;nextAudit=0;
            captureCursor=-1;contentDirty=false;
            _lastContentCapture=_lastDiskSave=0;
            allPlots.Clear();
            _snapshotDirty = true;
        }

        /// <summary>Captura inmediata de todo el contenido vivo y guarda moddata.</summary>
        public static void FlushAllContentToModData()
        {
            if (allPlots.Count == 0) return;

            bool any = false;
            foreach (var kv in allPlots)
            {
                var pd = kv.Value;
                if (pd == null || !pd.ContentReady || pd.LinkedObject == null) continue;
                Il2Cpp.LandPlot lp = pd.GetLandPlot();   // cacheado (anti-lag)
                if (lp == null) continue;
                if (!Placement.CorralRegistrationHelper.ContentCaptureReady(lp)) continue;
                ContentPersistence.CaptureContent(lp, pd);
                SaveData.ModDataManager.SyncPlot(pd);
                any = true;
            }
            if (any) SaveData.ModDataManager.Save();
        }

        /// <summary>Captura el contenido vivo de los plots y FUERZA el guardado a disco (sin cooldown). Es el
        /// guardado "de verdad": se llama enganchado al guardado del JUEGO (con el rancho cargado) y al salir al
        /// menú, para que el cambio recién hecho SÍ quede en el archivo del slot. Lo que se coloca (estructuras/
        /// plots/trazos/polígonos) ya está en currentData; esto además captura silo/jardín y escribe todo ya.</summary>
        public static void CaptureAndForceSave()
        {
            foreach (var kv in allPlots)
            {
                var pd = kv.Value;
                if (pd == null || !pd.ContentReady || pd.LinkedObject == null) continue;
                Il2Cpp.LandPlot lp = pd.GetLandPlot();
                if (lp == null) continue;
                if (!Placement.CorralRegistrationHelper.ContentCaptureReady(lp)) continue;
                ContentPersistence.CaptureContent(lp, pd);
                SaveData.ModDataManager.SyncPlot(pd);
            }
            SaveData.ModDataManager.ForceSave();
        }

        /// <summary>
        /// Captura YA el contenido de todas las parcelas, en memoria.
        /// </summary>
        /// <remarks>
        /// Se llama al cambiar de zona, que es el instante critico: el juego esta por descargar el rancho
        /// y con el sus cultivos y silos. Despues de eso, <c>ParcelaViva</c> bloquea la captura — bien,
        /// porque leeria vacio — pero eso significa que lo que valga es lo ultimo capturado ANTES. Esta
        /// llamada garantiza que ese "antes" sea el momento exacto de cruzar la puerta.
        /// </remarks>
        public static void CaptureAllNow()
        {
            if (allPlots.Count == 0) return;

            int n = 0;

            foreach (var kv in allPlots)
            {
                var pd = kv.Value;
                if (pd == null || !pd.ContentReady || pd.LinkedObject == null) continue;

                Il2Cpp.LandPlot lp = pd.GetLandPlot();
                if (lp == null) continue;
                if (!Placement.CorralRegistrationHelper.ContentCaptureReady(lp)) continue;

                ContentPersistence.CaptureContent(lp, pd);
                SaveData.ModDataManager.SyncPlot(pd);
                n++;
            }

            if (n > 0) ModEntry.LogInfo($"[Parcelas] contenido de {n} parcela(s) guardado al cambiar de zona.");
        }

        /// <summary>Reaplica cultivos y silos en las parcelas ya instanciadas (vuelta de teleport / zona).</summary>
        public static void RestoreAllLinked()
        {
            if (allPlots.Count == 0) return;
            int n = 0;
            foreach (var kv in allPlots)
            {
                var pd = kv.Value;
                if (pd == null || pd.LinkedObject == null) continue;
                Il2Cpp.LandPlot lp = pd.GetLandPlot();
                if (lp == null) continue;
                try { Placement.GardenDriver.EnsureCatcherWired(lp); } catch { }
                try { ContentPersistence.RestoreContent(lp, pd); n++; } catch { }
            }
            if (n > 0) ModEntry.LogInfo($"[Parcelas] contenido restaurado en {n} parcela(s) al volver.");
        }

        private static float _lastContentCapture;
        private static float _lastDiskSave;

        private static int captureCursor=-1;
        private static bool contentDirty;
        // Periodic capture is incremental. Zone transitions and explicit saves
        // still flush all live plots before their contents can be unloaded.
        public static void UpdateContentCapture()
        {
            if (allPlots.Count == 0 || SaveData.ModDataManager.IsGuest || Starlight.Networking.Multiplayer.IsClient ||
                CustomSlimes.ChartStartup.Active || SceneBuilder.NativeSceneLoader.HeavyFrame) return;
            float now=Time.time;
            if(captureCursor<0)
            {
                if(now-_lastContentCapture<1.5f)return;
                _lastContentCapture=now;
                captureCursor=0;
            }
            var plots=GetAll();
            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/2000;
            for(int i=0;i<6 && captureCursor<plots.Count;i++)
            {
                if(i>0 && System.Diagnostics.Stopwatch.GetTimestamp()>=end)break;
                var pd=plots[captureCursor++];
                if(pd==null || !pd.ContentReady || pd.LinkedObject==null)continue;
                var lp=pd.GetLandPlot();
                if(lp==null || !Placement.CorralRegistrationHelper.ContentCaptureReady(lp))continue;
                ContentPersistence.CaptureContent(lp,pd);
                contentDirty|=SaveData.ModDataManager.SyncChangedPlot(pd);
            }
            if(captureCursor>=plots.Count)captureCursor=-1;
            if(!contentDirty || now-_lastDiskSave<30f)return;
            _lastDiskSave=now;
            SaveData.ModDataManager.Save();
            contentDirty=false;
        }

        public static void UpdateRetry()
        {
            // First call: load saved data from disk and register all plots/structures.
            if (!_dataLoaded)
            {
                if (SaveData.ModDataManager.LoadForCurrentSlot())
                {
                    SaveData.ModDataManager.RegisterAllPlots();
                    _dataLoaded = true;
                    // El respawn va por UpdateRetry con presupuesto (1 plot por intervalo).
                }
                else
                {
                    return;
                }
            }

            if (allPlots.Count == 0) return;

            // Esperar material Lit del juego para que los materiales tengan normal map real.
            if (!Placement.PlacementManager.LitTemplateReady) return;

            float now=Time.realtimeSinceStartup;
            if (now<nextAudit) return;
            var plots=GetAll();
            bool loading=CustomSlimes.ChartStartup.Active;
            int budget = RestoreBudget.PlotsPerFrame;
            if(restoreCursor>=plots.Count)restoreCursor=0;
            int checks=Math.Min(plots.Count-restoreCursor,32);
            while (checks-- > 0)
            {
                var plot=plots[restoreCursor++];
                if (plot.LinkedObject!=null || plot.retryAt>now || loading && !NearPlot(plot)) continue;
                // Even a failed clone consumes this frame's allowance.
                plot.retryAt=now+1f;
                plot.LinkedObject=RealPlotManager.RespawnFromSave(plot);
                if (plot.LinkedObject!=null) plot.retryAt=0;
                if (--budget<=0) return;
            }
            if (restoreCursor>=plots.Count) {restoreCursor=0;nextAudit=now+(loading?.2f:1f);}
        }

        private static bool NearPlot(PlotData plot) =>
            CustomSlimes.OceanWorlds.Allows(plot.Position) && SceneBuilder.PlacedCellStreamer.NearArrival(plot.Position,false);

        public static bool HasPendingRestore()
        {
            foreach (var kv in allPlots)
                if (kv.Value != null && kv.Value.LinkedObject == null && (!CustomSlimes.ChartStartup.Active || NearPlot(kv.Value))) return true;
            return false;
        }

        private static Vector3 GetDefaultScale(PlotSize s)
        {
            switch (s)
            {
                case PlotSize.Size05x05: return new Vector3(1f, 0.6f, 1f);
                case PlotSize.Size1x1: return new Vector3(2f, 1f, 2f);
                case PlotSize.Size2x2: return new Vector3(4f, 1.5f, 4f);
                case PlotSize.Size4x4: return new Vector3(8f, 2f, 8f);
                case PlotSize.Size6x6: return new Vector3(12f, 3f, 12f);
                default: return new Vector3(2f, 1f, 2f);
            }
        }

        public void SaveToModData()
        {
            SaveData.ModDataManager.SavePlot(this);
        }

        public void AddUpgrade(string upgradeId)
        {
            if (!PurchasedUpgrades.Contains(upgradeId))
                PurchasedUpgrades.Add(upgradeId);
        }

        public bool HasUpgrade(string upgradeId)
        {
            return PurchasedUpgrades.Contains(upgradeId);
        }

        public void UpgradePlot()
        {
            var def = PlotDefinitions.GetByType(PlotType);
            if (def == null || UpgradeLevel >= def.MaxUpgrades) return;

            UpgradeLevel++;
            ApplyUpgradeVisuals();
            SaveToModData();
        }

        private void ApplyUpgradeVisuals()
        {
            if (LinkedObject == null) return;

            float upgradeMultiplier = 1f + (UpgradeLevel * 0.15f);
            Vector3 baseScale = GetBaseScale();
            LinkedObject.transform.localScale = baseScale * upgradeMultiplier;

            MeshRenderer renderer = LinkedObject.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Color c = renderer.material.color;
                float brightness = 1f + (UpgradeLevel * 0.1f);
                renderer.material.color = new Color(
                    Mathf.Clamp01(c.r * brightness),
                    Mathf.Clamp01(c.g * brightness),
                    Mathf.Clamp01(c.b * brightness),
                    c.a
                );
            }
        }

        private Vector3 GetBaseScale()
        {
            switch (PlotSize)
            {
                case PlotSize.Size1x1: return new Vector3(2f, 1f, 2f);
                case PlotSize.Size2x2: return new Vector3(4f, 1.5f, 4f);
                case PlotSize.Size4x4: return new Vector3(8f, 2f, 8f);
                case PlotSize.Size6x6: return new Vector3(12f, 3f, 12f);
                default: return new Vector3(2f, 1f, 2f);
            }
        }
    }
}
