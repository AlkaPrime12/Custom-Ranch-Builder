using System.Security.Cryptography;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// PERSISTENCIA COMPLETA EN DISCO de los modelos de escena (mallas + materiales + texturas PROPIAS).
    ///
    /// Por qué así: SR2 no carga las zonas lejanas por su cuenta (no son escenas de SceneManager), y al
    /// descargar una zona DESTRUYE sus mallas/materiales/texturas. Por eso guardar solo referencias (o
    /// materiales compartidos) dejaba TEXTURAS ROSAS. Solución: cuando el modelo está presente (lo visitás),
    /// se hornea TODO a disco:
    ///   • geometría (verts/normals/uv/tris)            → scenebuilder_store/models/*.scsm
    ///   • material: color base + textura albedo (ref)  → scenebuilder_store/mats/*.scmat
    ///   • textura albedo (leída por GPU, sirve aunque no sea readable) → scenebuilder_store/tex/*.png
    /// Al reconstruir se arma una copia PROPIA (mallas nuevas + material HDRP/Lit clonado + textura propia):
    /// no depende de NINGÚN asset del juego → nunca sale rosa, sobrevive a descargar la zona Y a cerrar el
    /// juego. Así el 100% de lo que visitaste queda usable desde cualquier lado, siempre.
    /// </summary>
    public static class SceneModelStore
    {
        private static readonly bool Enabled = true;

        private const uint Magic = 0x53434D32;   // "SCM2" (formato con materiales/texturas propias)
        private const int Version = 4;           // v4: + LUCES (tipo/color/rango/ángulo/intensidad). v3 se sigue leyendo.
        private static bool VersionOk(int v) => v == 3 || v == 4;
        private const uint MatMagic = 0x53434D54;   // "SCMT" (clon completo de material)
        private const int MatVersion = 2;
        // Tope de vértices por modelo. Subido de 250k a 1.5M: con 250k los props GRANDES (montañas/acantilados)
        // quedaban afuera y no se guardaban nunca. Igual siempre se guarda al menos la primera malla (ver BakeOne).
        private const int MaxVertsPerModel = 1500000;

        // ── Diagnostico de horneado: por que NO se pudo guardar un modelo ──────────────────────────────
        // Son publicos y estaticos a proposito: los lee el resumen que se imprime al vaciarse la cola.
        /// <summary>Nombres de los primeros modelos que no se pudieron hornear, para poder confirmar CUALES
        /// son sin tener que volcar cientos de lineas al log.</summary>
        internal static readonly List<string> EjemplosNoHorneados = new List<string>();

        internal static int FallaSinMalla;
        internal static int FallaNoLegible;
        internal static int FallaSinVertices;

        /// <summary>Resumen de por que fallaron los horneados. Se imprime al terminar el trabajo.</summary>
        internal static string ResumenFallas()
            => $"sin malla {FallaSinMalla}, malla NO legible {FallaNoLegible}, sin vertices {FallaSinVertices}";

        internal static void ResetFallas() { FallaSinMalla = 0; FallaNoLegible = 0; FallaSinVertices = 0; }
        // Resolución máxima de las texturas horneadas. Estaba en 512 y el diagnóstico [MatCmp] probó que TODAS las
        // texturas del juego son 1024 → se guardaban a la MITAD y por eso lo reconstruido se veía más borroso/plano
        // que el vivo (shader y keywords eran idénticos; solo cambiaba el tamaño). 1024 = 1:1 con el original.
        // SIN redimensionar: capturamos a la resolución NATIVA de cada textura. El [MatCmp] mostró diferencias en
        // AMBAS direcciones (vivo 512 / disco 1024 y viceversa) → el problema no era "guardar chico" sino REDIMENSIONAR:
        // las texturas del juego vienen en tamaños distintos y cualquier tope fijo las desalinea. 4096 = tope de
        // seguridad (coincide con el límite que valida LoadTex); en la práctica nunca recorta.
        private const int MaxTexSize = 4096;

        internal static readonly SceneDiskCache Cache = new SceneDiskCache(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SlimeRancher2", "SlimeCorralSpawn"));
        private static string Base => Cache.Store;
        internal static string ModelsDir => Path.Combine(Base, "models");
        private static string MatsDir => Path.Combine(Base, "mats");
        private static string TexDir => Path.Combine(Base, "tex");

        // Horneado (solo modelos COLOCADOS o guardados a mano, no el catálogo entero).
        private static readonly HashSet<string> _bakedModels = new HashSet<string>();
        private static readonly HashSet<string> _bakedMats = new HashSet<string>();
        private static readonly HashSet<string> _bakedTex = new HashSet<string>();

        // Índice de lo que hay en disco: ckey "zona/key" → ruta del archivo. Se llena leyendo SOLO las cabeceras
        // (rápido, presupuestado). La MALLA se reconstruye BAJO DEMANDA (al spawnear), NO todo al arrancar →
        // así aunque haya miles de modelos, el arranque no se cuelga ni lagea.
        private static readonly Dictionary<string, string> _diskIndex = new Dictionary<string, string>();
        private static string[] _indexFiles;
        private static int _indexCursor;
        private static bool _indexScanned;
        private static bool _indexStarted;
        // MANIFIESTO: un solo archivo con (zona,key,categoría) de todo lo guardado. Leerlo al arrancar es
        // INSTANTÁNEO; antes se abrían miles de .scsm uno por uno (hitcheaba ~1 minuto entero).
        private static readonly Dictionary<string, (string zone, string key, string cat)> _entries
            = new Dictionary<string, (string zone, string key, string cat)>();
        private static bool _manifestDirty;
        private const uint ManifestMagic = 0x53434958; // "SCIX"
        private const int ManifestVersion = 1;
        private static string ManifestPath => Path.Combine(Base, "index.dat");

        // Caches de reconstrucción (copias PROPIAS).
        private static readonly Dictionary<string, Material> _matCache = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Texture2D> _texCache = new Dictionary<string, Texture2D>();

        // Trabajo en SEGUNDO PLANO (los botones Guardar/Actualizar NO congelan: se procesa por tiempo/frame).
        private struct Job { public int Kind; public SceneModelInfo Info; public GameObject Go; public Material Mat; public string RefreshKey; }
        private static readonly Queue<Job> _work = new Queue<Job>();
        private static readonly Queue<Job> _placedBakes = new Queue<Job>();
        private static readonly HashSet<string> _queuedBakes = new HashSet<string>();
        private static readonly HashSet<string> _queuedPlacedBakes = new HashSet<string>();
        private static float _quietUntil;
        private static int _workTotal, _workDone;
        private static bool _applyRefreshWhenDone;
        private static readonly HashSet<string> Refreshed = new HashSet<string>();
        private static readonly HashSet<string> RefreshFailed = new HashSet<string>();
        private static long _publishGeneration;
        private const float WorkSecondsPerFrame = .00125f;
        private static float _lastDoneLogAt;
        private static float _lastFailLogAt;

        public static bool Working => WorkPending > 0;
        public static int WorkTotal => _workTotal;
        public static int WorkDone => _workDone;

        public static int BakedCount => _diskIndex.Count;
        /// <summary>Ítems pendientes en la cola de trabajo (el auto-guardado la mantiene alimentada sin saturarla).</summary>
        public static int WorkPending => _placedBakes.Count + _work.Count;
        // Modelos cuyo horneado quedó VACÍO: se permiten unos reintentos (la malla puede volverse legible después).
        private static readonly Dictionary<string, int> _bakeFails = new Dictionary<string, int>();
        private static readonly HashSet<string> _placedGpuAttempts = new();

        // ─────────────────────────── util nombres/archivos ───────────────────────────
        private static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "_";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('/', '_');
        }
        private static string ModelPath(string zone, string key) => Path.Combine(ModelsDir, Safe(zone + "__" + key) + ".scsm");
        private static string MatPath(string name) => Path.Combine(MatsDir, Safe(name) + ".scmat");
        // .scstex = píxeles CRUDOS RGBA comprimidos (formato propio). NO usamos PNG: el decodificador de Unity
        // (ImageConversion.LoadImage) está ROTO en este juego (Unity 6 + interop → MissingMethodException).
        private static string TexPath(string key) => Path.Combine(TexDir, Safe(key) + ".scstex");

        // ─────────────────────────── API ───────────────────────────

        // Indexa cabeceras + procesa la cola de trabajo (Guardar/Actualizar), TODO presupuestado por tiempo.
        public static void Tick()
        {
            if (!Enabled) return;
            try
            {
                if(NativeSceneLoader.HeavyFrame)return;
                IndexStep();
                if (SceneBuilderManager.PrioritizingFloors || NativeSceneLoader.Streaming)
                {
                    if (_placedBakes.Count > 0) WorkStep();
                    return;
                }
                WorkStep();
                UpgradeTick();   // re-arma materiales cuyo shader real aún no estaba cargado
                if (_manifestDirty && _indexScanned && WorkPending == 0 && Time.realtimeSinceStartup >= _quietUntil)
                    { _manifestDirty = false; SaveManifest(); }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.Tick", ex); }
        }

        private static void WorkStep()
        {
            if (WorkPending == 0 || Time.realtimeSinceStartup < _quietUntil) return;
            bool editing = SceneBuilderTool.HasGhost;
            if (editing && _placedBakes.Count == 0) return;
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(WorkSecondsPerFrame * System.Diagnostics.Stopwatch.Frequency);
            // Procesar hasta agotar el presupuesto de tiempo (siempre al menos 1 para avanzar).
            do
            {
                bool placed = _placedBakes.Count > 0;
                var j = placed ? _placedBakes.Dequeue() : _work.Dequeue();
                _workDone++;
                try
                {
                    if (j.Kind == 0)   // hornear modelo a disco
                    {
                        string key = j.Info.Zone + "/" + j.Info.Key;
                        if (placed) _queuedPlacedBakes.Remove(key);
                        else _queuedBakes.Remove(key);
                        if (j.Info != null && j.Go != null && !_bakedModels.Contains(key))
                        {
                            bool readback = placed && !editing && SystemInfo.supportsAsyncGPUReadback &&
                                _placedGpuAttempts.Add(key);
                            BakeOne(j.Info, j.Go, forExport: readback);
                            if (readback) break;
                        }
                    }
                    else if (j.Kind == 1)   // re-capturar material (forzado)
                    {
                        long generation = _publishGeneration;
                        if (j.Mat == null || string.IsNullOrEmpty(EnsureMatBaked(j.Mat, true)))
                            RefreshFailed.Add(j.RefreshKey);
                        else if (_publishGeneration != generation)
                            Refreshed.Add(j.RefreshKey);
                    }
                }
                catch { }
            }
            while (!editing && !SceneBuilderManager.PrioritizingFloors && WorkPending > 0 && System.Diagnostics.Stopwatch.GetTimestamp() < deadline);

            if (WorkPending == 0)
            {
                float now = Time.realtimeSinceStartup;
                // Evitar spam: ProcessMaintenance reencola 1 ítem cada ~100 ms → no loguear cada vaciado.
                if (_workDone >= 10 && now - _lastDoneLogAt >= 15f)
                {
                    _lastDoneLogAt = now;
                    ModDiagnostics.Log($"[Store] Trabajo terminado: {_workDone} ítems (en disco {_diskIndex.Count}).");
                }

                // Resumen de fallos: una vez por ráfaga, máximo cada 15 s (antes ahogaba MelonLoader).
                if (FallaSinMalla + FallaNoLegible + FallaSinVertices > 0 && now - _lastFailLogAt >= 15f)
                {
                    _lastFailLogAt = now;
                    try
                    {
                        ModEntry.LogInfo($"[Store] Modelos que no se pudieron guardar → {ResumenFallas()}.");
                        if (EjemplosNoHorneados.Count > 0)
                        {
                            ModEntry.LogInfo($"[Store] Colocables pero sin guardar a disco: {string.Join(", ", EjemplosNoHorneados)}");
                            EjemplosNoHorneados.Clear();
                        }
                    }
                    catch { }
                    ResetFallas();
                }
                else if (FallaSinMalla + FallaNoLegible + FallaSinVertices > 0)
                {
                    // Mantener conteos hasta el próximo resumen; no spamear ejemplos.
                    if (EjemplosNoHorneados.Count > 8) EjemplosNoHorneados.RemoveRange(8, EjemplosNoHorneados.Count - 8);
                }
                _workTotal = 0; _workDone = 0;
                if (_applyRefreshWhenDone)
                {
                    _applyRefreshWhenDone = false;
                    Refreshed.ExceptWith(RefreshFailed);
                    SceneModelLibrary.ApplyTextureRefresh(Refreshed);
                    Refreshed.Clear();
                    RefreshFailed.Clear();
                }
            }
        }

        internal static void PauseAfterPlacement() => _quietUntil = Time.realtimeSinceStartup + 0.4f;

        public static void QueueBake(SceneModelInfo info, GameObject go, bool placed = false)
        {
            if (!Enabled || Cache.Paused || info == null || go == null) return;
            string key = info.Zone + "/" + info.Key;
            // Malla ilegible / agotados reintentos: no reencolar (causaba spam "Trabajo terminado: 1" cada 100 ms).
            if (_bakeFails.TryGetValue(key, out int fails) && fails >= 4 &&
                (!placed || _placedGpuAttempts.Contains(key) || !SystemInfo.supportsAsyncGPUReadback)) return;
            if (_bakedModels.Contains(key) ||
                !(placed ? _queuedPlacedBakes.Add(key) : !_queuedPlacedBakes.Contains(key) && _queuedBakes.Add(key))) return;
            (placed ? _placedBakes : _work).Enqueue(new Job { Kind = 0, Info = info, Go = go });
            _workTotal++;
        }

        // ── Compat con el build nuevo (la GUI/manager nuevos los llaman) — NO-OP en el viejo, sin tocar la carga ──
        public static void SetFrontLoadMode(bool on) { }                                       // tuning GPU de carga (nuevo)
        /// <summary>FASE 6 — CARGA INSTANTÁNEA. Descomprime por adelantado (en 2do plano, presupuestado) las
        /// texturas .scstex de los modelos que están por spawnear. Sin esto, la primera vez que aparece un modelo
        /// hay que gunzipear + crear el Texture2D EN ESE FRAME → tirón. Al precargarlas, cuando el modelo se
        /// spawnea la textura ya está en caché y aparece al instante.</summary>
        private static readonly HashSet<string> _texPreScanned = new HashSet<string>();
        private static readonly Queue<string> _texPreQ = new Queue<string>();

        public static void PreloadTextureFor(System.Collections.Generic.IEnumerable<string> keys)
        {
            if (!Enabled || keys == null) return;
            try
            {
                // 1) juntar las claves de textura de esos modelos (una sola vez por modelo; solo lee cabeceras).
                foreach (var ck in keys)
                {
                    if (string.IsNullOrEmpty(ck) || !_texPreScanned.Add(ck)) continue;
                    if (!_diskIndex.TryGetValue(ck, out var p) || !File.Exists(p)) continue;
                    var mats = new HashSet<string>();
                    try { CollectMatNames(p, mats); } catch { continue; }
                    foreach (var mn in mats)
                    {
                        string mp = MatPath(mn);
                        if (!File.Exists(mp)) continue;
                        var tks = new HashSet<string>();
                        try { CollectTexKeys(mp, tks); } catch { continue; }
                        foreach (var tk in tks)
                            if (!string.IsNullOrEmpty(tk) && !_texCache.ContainsKey(tk)) _texPreQ.Enqueue(tk);
                    }
                }
                // 2) descomprimir unas pocas por llamada (crear Texture2D es caro → presupuesto chico).
                int budget = 2;
                while (_texPreQ.Count > 0 && budget-- > 0)
                {
                    string tk = _texPreQ.Dequeue();
                    if (_texCache.ContainsKey(tk)) continue;
                    try { LoadTex(tk); } catch { }   // queda cacheada → el spawn no paga el costo
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.PreloadTextureFor", ex); }
        }

        /// <summary>FASE 3 — el shader REAL siempre. Antes de spawnear lo colocado, lee de sus .scmat los nombres
        /// de shader y los cachea con FindShaderByName (que ESCANEA los shaders ya cargados; Shader.Find solo suele
        /// fallar). Sin esto, reconstruir temprano caía a Unlit → el modelo se veía PLANO hasta recargar a mano.
        /// Presupuestado: unos pocos por llamada, sin trabar el frame.</summary>
        private static readonly HashSet<string> _shaderPrewarmDone = new HashSet<string>();
        private static readonly Queue<string> _shaderPrewarmQ = new Queue<string>();
        private static int _preShaderDiag = 3;

        public static void PreloadShadersFor(System.Collections.Generic.IEnumerable<string> keys)
        {
            if (!Enabled || keys == null) return;
            try
            {
                // 1) juntar los nombres de shader de los materiales de esos modelos (una sola vez por modelo).
                foreach (var ck in keys)
                {
                    if (string.IsNullOrEmpty(ck) || !_shaderPrewarmDone.Add(ck)) continue;
                    if (!_diskIndex.TryGetValue(ck, out var p) || !File.Exists(p)) continue;
                    var mats = new HashSet<string>();
                    try { CollectMatNames(p, mats); } catch { continue; }
                    foreach (var mn in mats)
                    {
                        string mp = MatPath(mn);
                        if (!File.Exists(mp)) continue;
                        string sn = ReadShaderName(mp);
                        if (!string.IsNullOrEmpty(sn) && !_shaderCache.ContainsKey(sn)) _shaderPrewarmQ.Enqueue(sn);
                    }
                }
                // 2) resolver unos pocos por llamada (el escaneo de shaders cargados no es gratis).
                int budget = 4;
                while (_shaderPrewarmQ.Count > 0 && budget-- > 0)
                {
                    string sn = _shaderPrewarmQ.Dequeue();
                    if (_shaderCache.ContainsKey(sn)) continue;
                    var sh = FindShaderByName(sn);
                    if (sh == null && _preShaderDiag > 0)
                    { _preShaderDiag--; try { ModEntry.LogInfo($"[Pre] shader '{sn}' todavia no esta cargado (se re-armara solo al aparecer)."); } catch { } }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.PreloadShadersFor", ex); }
        }

        /// <summary>Lee SOLO el nombre del shader de la cabecera de un .scmat (barato, no reconstruye nada).</summary>
        private static string ReadShaderName(string scmatPath)
        {
            try
            {
                using (var fs = File.OpenRead(scmatPath))
                using (var br = new BinaryReader(fs))
                {
                    if (br.ReadUInt32() != MatMagic) return null;
                    if (br.ReadInt32() != MatVersion) return null;
                    return br.ReadString();
                }
            }
            catch { return null; }
        }

        public static void QueueRefreshMaterialsOf(GameObject go, string key)
        {
            if (!Enabled || go == null) return;
            try
            {
                Il2CppArrayBase<MeshRenderer> rends = null;
                try { rends = go.GetComponentsInChildren<MeshRenderer>(true); } catch { }
                if (rends == null) return;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i]; if (r == null) continue;
                    Il2CppReferenceArray<Material> mats = null;
                    try { mats = r.sharedMaterials; } catch { }
                    if (mats == null) continue;
                    for (int s = 0; s < mats.Length; s++)
                        if (mats[s] != null) { _work.Enqueue(new Job { Kind = 1, Mat = mats[s], RefreshKey = key }); _workTotal++; }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.QueueRefreshMaterialsOf", ex); }
        }

        public static void RequestRefreshApply() { _applyRefreshWhenDone = true; }

        public static int DeleteAll()
        {
            _work.Clear();
            _placedBakes.Clear();
            _queuedBakes.Clear();
            _queuedPlacedBakes.Clear();
            _workTotal = _workDone = 0;
            _applyRefreshWhenDone = false;
            Refreshed.Clear();
            RefreshFailed.Clear();
            _texPreScanned.Clear();
            _texPreQ.Clear();
            _shaderPrewarmDone.Clear();
            _shaderPrewarmQ.Clear();
            _diskIndex.Clear();
            _bakedModels.Clear();
            _bakedMats.Clear();
            _bakedTex.Clear();
            foreach (var material in _matCache.Values)
                if (material != null) UnityEngine.Object.Destroy(material);
            foreach (var texture in _texCache.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            _matCache.Clear();
            _texCache.Clear();
            _entries.Clear();
            _manifestDirty = false;
            _indexFiles = null;
            _indexCursor = 0;
            _indexScanned = _indexStarted = false;
            _bakeFails.Clear();
            _placedGpuAttempts.Clear();
            _reconReported.Clear();
            _pending.Clear();
            return Cache.Clear();
        }

        /// <summary>True si hay un template de material real disponible para reconstruir sin que salga negro.</summary>
        private static bool MaterialReady()
        {
            // Ya NO bloqueamos la reconstrucción esperando el template Lit: el clon usa el shader REAL (escaneado)
            // o Unlit de fallback, así que se puede reconstruir YA. Igual "calentamos" el template para otras cosas.
            try { Placement.PlacementManager.WarmLitTemplate(); } catch { }
            return true;
        }

        /// <summary>True si ese modelo está guardado en disco con esa zona exacta.</summary>
        public static bool HasBaked(string zone, string key)
            => !string.IsNullOrEmpty(zone) && !string.IsNullOrEmpty(key) && _diskIndex.ContainsKey(zone + "/" + key);

        /// <summary>Ruta .scsm: primero zona+key exactos, si no cualquier zona con el mismo key
        /// (el catálogo offline a veces etiqueta mal la zona).</summary>
        public static string FindBakedPath(string zone, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!string.IsNullOrEmpty(zone) && _diskIndex.TryGetValue(zone + "/" + key, out var exact)
                && !string.IsNullOrEmpty(exact))
                return exact;
            // An existing model can be picked before the background index scan reaches its file.
            if (!string.IsNullOrEmpty(zone))
            {
                string path = ModelPath(zone, key);
                if (VersionOk(PeekVersion(path)))
                {
                    IndexOne(path);
                    if (_diskIndex.TryGetValue(zone + "/" + key, out exact))
                        return exact;
                }
            }
            if (NativeSceneLoader.Index?.Find(zone, key) != null) return null;
            foreach (var kv in _entries)
            {
                if (!string.Equals(kv.Value.key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (_diskIndex.TryGetValue(kv.Key, out var p) && !string.IsNullOrEmpty(p)) return p;
            }
            return null;
        }

        /// <summary>COLOCAR: hornea el modelo a disco (si falta) y reconstruye una copia PROPIA que reemplaza la
        /// compartida → persiste al reiniciar Y sobrevive descargar la zona en esta sesión. Devuelve la copia propia.</summary>
        public static GameObject EnsureBakedNow(SceneModelInfo info, GameObject source)
        {
            if (!Enabled || info == null || source == null) return null;
            string ck = info.Zone + "/" + info.Key;
            // Ya horneado → la copia propia YA está instalada de la 1ª vez. NO reconstruir/reemplazar otra vez
            // (eso destruía la copia y dejaba negro el objeto ya colocado al poner un 2º igual).
            if (_bakedModels.Contains(ck)) return null;
            try { BakeOne(info, source); } catch { }
            try
            {
                var owned = ReconstructNow(info.Zone, info.Key);
                if (owned != null) SceneModelLibrary.InstallParked(info.Zone, info.Key, owned);
                return owned;
            }
            catch { return null; }
        }

        /// <summary>GUARDAR ZONA (botón): solo escribe a disco, sin reconstruir (sería un freeze enorme con
        /// cientos de modelos). Se reconstruirán bajo demanda cuando se usen / al reiniciar.</summary>
        public static void BakeToDiskOnly(SceneModelInfo info, GameObject source, Vector3? placedScale = null, bool forExport = false)
        {
            if (!Enabled || info == null || source == null) return;
            string ck = info.Zone + "/" + info.Key;
            if (forExport)
            {
                if (HasUsableBake(info.Zone, info.Key)) return;
                _bakedModels.Remove(ck);
            }
            else if (_bakedModels.Contains(ck)) return;
            try { BakeOne(info, source, placedScale, forExport); } catch { }
        }

        /// <summary>True si hay geometría .scsm usable (no un archivo vacío o solo luces).</summary>
        public static bool HasUsableBake(string zone, string key)
        {
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return false;
            return FileHasGeometry(FindBakedPath(zone, key));
        }

        private static bool FileHasGeometry(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                using var fs = File.OpenRead(path);
                using var br = new BinaryReader(fs);
                if (br.ReadUInt32() != Magic || !VersionOk(br.ReadInt32())) return false;
                br.ReadString(); br.ReadString(); br.ReadString();
                br.ReadSingle(); br.ReadSingle(); br.ReadSingle();
                return br.ReadByte() != 0;
            }
            catch { return false; }
        }

        /// <summary>ACTUALIZAR TEXTURAS (botón): re-captura y sobrescribe en disco los materiales/texturas del
        /// objeto vivo dado (fuerza, ignora lo ya guardado). Devuelve cuántos materiales tocó.</summary>
        public static int ForceRebakeMaterials(GameObject go)
        {
            if (!Enabled || go == null) return 0;
            int n = 0;
            try
            {
                Il2CppArrayBase<MeshRenderer> rends = null;
                try { rends = go.GetComponentsInChildren<MeshRenderer>(true); } catch { }
                if (rends != null)
                    for (int i = 0; i < rends.Length; i++)
                    {
                        var r = rends[i]; if (r == null) continue;
                        Il2CppReferenceArray<Material> mats = null;
                        try { mats = r.sharedMaterials; } catch { }
                        if (mats == null) continue;
                        for (int s = 0; s < mats.Length; s++)
                            if (mats[s] != null && !string.IsNullOrEmpty(EnsureMatBaked(mats[s], true))) n++;
                    }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.ForceRebakeMaterials", ex); }
            return n;
        }

        /// <summary>Prepara un run de "Actualizar texturas": resetea dedup y activa diagnóstico en el log.</summary>
        public static void BeginTextureRefresh()
        {
            _bakedMats.Clear(); _bakedTex.Clear();
            // (diagnóstico silencioso: _texDiag/_matDiagLoad quedan en 0 → no ensucia la consola)
        }

        // ─────────────────────────── índice (cabeceras, presupuestado) ───────────────────────────
        private const int IndexPerFrame = 60;   // cabeceras por frame en el 1er escaneo (solo si NO hay manifiesto)

        private static void IndexStep()
        {
            if (_indexScanned) return;
            if (!_indexStarted)
            {
                _indexStarted = true;
                try { Directory.CreateDirectory(ModelsDir); Directory.CreateDirectory(MatsDir); Directory.CreateDirectory(TexDir); } catch { }
                // RÁPIDO: leer el manifiesto (1 archivo) en vez de abrir miles de .scsm → instantáneo.
                if (TryLoadManifest()) { _indexScanned = true; return; }
                // Sin manifiesto (1ª vez / formato viejo): escanear .scsm una vez y ESCRIBIR el manifiesto al final.
                try { _indexFiles = Directory.GetFiles(ModelsDir, "*.scsm"); }
                catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.IndexScan", ex); _indexFiles = new string[0]; }
                _indexCursor = 0;
                if (_indexFiles.Length > 0) ModEntry.LogInfo($"[Store] Indexando {_indexFiles.Length} modelos (1ª vez; después será instantáneo)…");
            }
            if (_indexFiles == null) { _indexScanned = true; return; }
            int done = 0;
            while (_indexCursor < _indexFiles.Length && done < IndexPerFrame)
            { IndexOne(_indexFiles[_indexCursor]); _indexCursor++; done++; }
            if (_indexCursor >= _indexFiles.Length)
            {
                _indexScanned = true;
                SaveManifest();   // próximos arranques: instantáneos
                if (_indexFiles.Length > 0)
                    ModEntry.LogInfo($"[Store] Índice listo: {_diskIndex.Count} modelos (manifiesto escrito).");
            }
        }

        private static void IndexOne(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    if (br.ReadUInt32() != Magic) return;
                    if (!VersionOk(br.ReadInt32())) return;
                    string zone = br.ReadString(); string key = br.ReadString(); string category = br.ReadString();
                    string ck = zone + "/" + key;
                    _diskIndex[ck] = path;
                    _entries[ck] = (zone, key, category);
                    _bakedModels.Add(ck);
                    SceneModelLibrary.SeedFromDisk(zone, key, category);   // el menú lo muestra sin reconstruirlo
                }
            }
            catch { }
        }

        /// <summary>Carga el índice del manifiesto (1 archivo). Devuelve false si no existe/está corrupto.</summary>
        private static bool TryLoadManifest()
        {
            try
            {
                if (!File.Exists(ManifestPath)) return false;
                using (var fs = File.OpenRead(ManifestPath))
                using (var br = new BinaryReader(fs))
                {
                    if (br.ReadUInt32() != ManifestMagic) return false;
                    if (br.ReadInt32() != ManifestVersion) return false;
                    int n = br.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        string z = br.ReadString(), k = br.ReadString(), c = br.ReadString();
                        string ck = z + "/" + k;
                        _diskIndex[ck] = ModelPath(z, k);
                        _entries[ck] = (z, k, c);
                        _bakedModels.Add(ck);
                        SceneModelLibrary.SeedFromDisk(z, k, c);
                    }
                }
                if (_diskIndex.Count > 0)
                    ModEntry.LogInfo($"[Store] Índice cargado del manifiesto: {_diskIndex.Count} modelos (instantáneo).");
                return true;
            }
            catch { return false; }
        }

        private static void SaveManifest()
        {
            if (_entries.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Base);
                string tmp = ManifestPath + ".tmp";
                using (var fs = File.Create(tmp))
                using (var bw = new BinaryWriter(fs))
                {
                    bw.Write(ManifestMagic); bw.Write(ManifestVersion);
                    bw.Write(_entries.Count);
                    foreach (var kv in _entries) { bw.Write(kv.Value.zone ?? ""); bw.Write(kv.Value.key ?? ""); bw.Write(kv.Value.cat ?? ""); }
                }
                PublishTemporary(tmp, ManifestPath);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.SaveManifest", ex); }
        }

        // ─────────────── BACKUP: juntar/instalar los archivos de los modelos COLOCADOS ───────────────
        /// <summary>Ruta relativa al store (ej "models/x.scsm") para meter/leer del backup.</summary>
        public static string RelPathOf(string abs)
        {
            try { return Path.GetFileName(Path.GetDirectoryName(abs)) + "/" + Path.GetFileName(abs); }
            catch { return Path.GetFileName(abs); }
        }

        /// <summary>Archivos que necesitan los modelos COLOCADOS (solo lo usado): su .scsm (geometría) → sus .scmat
        /// (materiales) → sus .scstex (texturas). Sirve para adjuntarlos a un backup y que restaure las escenas.</summary>
        /// <summary>VERIFICACIÓN: para los modelos COLOCADOS, cuenta qué hay realmente en disco (geometría .scsm,
        /// material .scmat con shader+props, textura .scstex). Responde sin ambigüedad si el problema es GUARDAR
        /// (faltan archivos) o CARGAR (están todos pero se ven mal).</summary>
        public static void VerifyPlacedAssets(System.Collections.Generic.IEnumerable<string> placedKeys)
        {
            try
            {
                int models = 0, modelsOk = 0, nativeModels = 0;
                var missing = new List<string>();
                var mats = new HashSet<string>();
                foreach (var ck in placedKeys)
                {
                    if (string.IsNullOrEmpty(ck)) continue;
                    models++;
                    if (!_diskIndex.TryGetValue(ck, out var p) || !File.Exists(p))
                    {
                        int slash = ck.IndexOf('/');
                        if (slash > 0)
                        {
                            string zone = ck.Substring(0, slash), key = ck.Substring(slash + 1);
                            if (NativeSceneLoader.Index?.Find(zone, key) != null || SceneSolidTool.IsPrimitive(zone, key) ||
                                (ConsumableCatalog.IsConsumableZone(zone) && ConsumableCatalog.IsKnown(key)))
                            {
                                nativeModels++;
                                continue;
                            }
                        }
                        missing.Add(ck);
                        continue;
                    }
                    modelsOk++;
                    try { CollectMatNames(p, mats); } catch { }
                }
                int matOk = 0; var texKeys = new HashSet<string>();
                foreach (var mn in mats)
                {
                    string mp = MatPath(mn);
                    if (!File.Exists(mp)) continue;
                    matOk++;
                    try { CollectTexKeys(mp, texKeys); } catch { }
                }
                int texOk = 0;
                foreach (var tk in texKeys) if (File.Exists(TexPath(tk))) texOk++;

                ModDiagnostics.Log($"[Verify] COLOCADOS={models} | geometria .scsm={modelsOk}/{models - nativeModels} | referencias nativas/formas={nativeModels} | materiales .scmat={matOk}/{mats.Count} | texturas .scstex={texOk}/{texKeys.Count}");
                // FASE 7: el menú debe listar TODO lo guardado (SeedFromDisk siembra el catálogo desde el
                // manifiesto, aunque su zona no esté cargada). Si el catálogo < guardados, algo no se sembró.
                try
                {
                    int cat = SceneModelLibrary.Count;
                    ModDiagnostics.Log($"[Verify] MENU: catalogo={cat} | guardados en disco={_diskIndex.Count}" +
                                     (cat < _diskIndex.Count ? "  → FALTAN sembrar en el menu" : "  → el menu muestra todo lo guardado"));
                }
                catch { }
                if (missing.Count > 0)
                    ModDiagnostics.Log($"[Verify] Sin copia .scsm ({missing.Count}): " +
                        string.Join(", ", missing.GetRange(0, Math.Min(12, missing.Count))));
                if (matOk < mats.Count) ModDiagnostics.Log("[Verify] → FALTAN MATERIALES en disco (shader/props no guardados).");
                if (texOk < texKeys.Count) ModDiagnostics.Log("[Verify] → FALTAN TEXTURAS en disco.");
                if (missing.Count == 0 && matOk == mats.Count && texOk == texKeys.Count)
                    ModDiagnostics.Log("[Verify] Todos los modelos tienen referencia nativa, forma o respaldo local.");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.VerifyPlacedAssets", ex); }
        }

        public static List<string> CollectAssetFilesFor(System.Collections.Generic.IEnumerable<string> placedKeys)
        {
            var files = new List<string>();
            var seen = new HashSet<string>();
            var mats = new HashSet<string>();
            if (placedKeys != null)
                foreach (var ck in placedKeys)
                {
                    if (string.IsNullOrEmpty(ck)) continue;
                    int i = ck.IndexOf('/'); if (i <= 0) continue;
                    string mp = ModelPath(ck.Substring(0, i), ck.Substring(i + 1));
                    if (File.Exists(mp) && seen.Add(mp)) { files.Add(mp); try { CollectMatNames(mp, mats); } catch { } }
                }
            var texKeys = new HashSet<string>();
            foreach (var mn in mats)
            {
                string matp = MatPath(mn);
                if (File.Exists(matp) && seen.Add(matp)) { files.Add(matp); try { CollectTexKeys(matp, texKeys); } catch { } }
            }
            foreach (var tk in texKeys)
            {
                string tp = TexPath(tk);
                if (File.Exists(tp) && seen.Add(tp)) files.Add(tp);
            }
            return files;
        }

        private static void CollectMatNames(string scsmPath, HashSet<string> mats)
        {
            using (var fs = File.OpenRead(scsmPath))
            using (var br = new BinaryReader(fs))
            {
                if (br.ReadUInt32() != Magic || !VersionOk(br.ReadInt32())) return;
                br.ReadString(); br.ReadString(); br.ReadString();   // zone, key, category
                br.ReadSingle(); br.ReadSingle(); br.ReadSingle();    // escala raíz
                if (br.ReadByte() == 0) return;                        // hasGeom
                int parts = br.ReadInt32();
                for (int p = 0; p < parts; p++)
                {
                    br.BaseStream.Seek(40, SeekOrigin.Current);        // pos3+rot4+scale3 = 10 floats
                    int vc = br.ReadInt32();
                    br.BaseStream.Seek((long)vc * 12, SeekOrigin.Current);                       // verts
                    if (br.ReadByte() != 0) br.BaseStream.Seek((long)vc * 12, SeekOrigin.Current); // normals
                    if (br.ReadByte() != 0) br.BaseStream.Seek((long)vc * 8, SeekOrigin.Current);  // uv
                    if (br.ReadByte() != 0) br.BaseStream.Seek((long)vc * 4, SeekOrigin.Current);  // vcols
                    if (br.ReadByte() != 0) br.BaseStream.Seek((long)vc * 8, SeekOrigin.Current);  // uv2
                    int subCount = br.ReadInt32();
                    for (int s = 0; s < subCount; s++)
                    {
                        int tc = br.ReadInt32();
                        br.BaseStream.Seek((long)tc * 4, SeekOrigin.Current);   // tris (int32)
                        string mn = br.ReadString();
                        if (!string.IsNullOrEmpty(mn)) mats.Add(mn);
                    }
                }
            }
        }

        private static void CollectTexKeys(string scmatPath, HashSet<string> texKeys)
        {
            using (var fs = File.OpenRead(scmatPath))
            using (var br = new BinaryReader(fs))
            {
                if (br.ReadUInt32() != MatMagic || br.ReadInt32() != MatVersion) return;
                br.ReadString();  // shaderName
                br.ReadInt32();   // renderQueue
                int kc = br.ReadInt32(); for (int i = 0; i < kc; i++) br.ReadString();
                int fc = br.ReadInt32(); for (int i = 0; i < fc; i++) { br.ReadString(); br.ReadSingle(); }
                int cc = br.ReadInt32(); for (int i = 0; i < cc; i++) { br.ReadString(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); }
                int vcc = br.ReadInt32(); for (int i = 0; i < vcc; i++) { br.ReadString(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); }
                int tc = br.ReadInt32();
                for (int i = 0; i < tc; i++)
                {
                    br.ReadString();                    // prop
                    string key = br.ReadString();
                    br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle();
                    if (!string.IsNullOrEmpty(key)) texKeys.Add(key);
                }
                string lookKey = br.ReadString();
                if (!string.IsNullOrEmpty(lookKey)) texKeys.Add(lookKey);
            }
        }

        /// <summary>Escribe un archivo del backup en el store (models/mats/tex) y registra la geometría al vuelo.</summary>
        public static void ImportAssetFile(string relPath, byte[] data)
        {
            if (string.IsNullOrEmpty(relPath) || data == null) return;
            try
            {
                string rel = relPath.Replace('\\', '/');
                string abs = Path.Combine(Base, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(abs));
                File.WriteAllBytes(abs, data);
                if (rel.StartsWith("models/", StringComparison.OrdinalIgnoreCase) && abs.EndsWith(".scsm", StringComparison.OrdinalIgnoreCase))
                { try { IndexOne(abs); _manifestDirty = true; } catch { } }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.ImportAssetFile", ex); }
        }

        /// <summary>Installs a validated map dependency without replacing assets already used by saves.</summary>
        internal static string WriteMapAsset(string path, Stream data, long size)
        {
            if (!AreaMaps.SceneStorePayload.ValidPath(path))
                throw new InvalidDataException("Ruta inválida para un asset del mapa.");
            string destination = Path.Combine(Base, path.Replace('/', Path.DirectorySeparatorChar));
            string dir = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(dir);
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(Base) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("La caché de assets usa una ruta redirigida.");

            if (File.Exists(destination) &&
                (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("La caché de assets contiene un archivo redirigido.");

            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    AreaMaps.AreaMapService.CopyBounded(data, output, size);
                    output.Flush(flushToDisk: true);
                }
                try { File.Move(temporary, destination, overwrite: false); }
                catch (IOException) when (File.Exists(destination))
                {
                    using var current = File.OpenRead(destination);
                    using var incoming = File.OpenRead(temporary);
                    using var sha = SHA256.Create();
                    if (current.Length != incoming.Length || !sha.ComputeHash(current).AsSpan().SequenceEqual(sha.ComputeHash(incoming)))
                        throw new InvalidDataException("Este mapa contiene una versión diferente de un asset compartido: " + path);
                }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            return destination;
        }

        internal static void IndexMapModels(IEnumerable<string> paths)
        {
            foreach (string path in paths) IndexOne(path);
            _manifestDirty = true;
        }

        internal static void EnsureMapModelIndexed(string zone, string key)
        {
            if (HasBaked(zone, key)) return;
            string path = ModelPath(zone, key);
            if (!File.Exists(path)) return;
            IndexOne(path);
            _manifestDirty = true;
        }

        // ─────────────────────────── reconstrucción BAJO DEMANDA ───────────────────────────
        /// <summary>Reconstruye una copia PROPIA desde disco SOLO cuando se necesita (al spawnear). null si no
        /// está en disco o si aún no hay material válido (el que llama reintenta el frame siguiente).</summary>
        public static GameObject ReconstructNow(string zone, string key)
        {
            if (!Enabled) return null;
            string ck0 = zone + "/" + key;
            string path = FindBakedPath(zone, key);
            if (string.IsNullOrEmpty(path))
            { ReconDiag(key, "no está en el índice de disco"); return null; }

            // ★ EL ÍNDICE MANDA, PERO EL DISCO DECIDE ★
            // El manifiesto (index.dat) sobrevive aunque el .scsm ya no esté (lo borró la auto-reparación, o el
            // jugador limpió la carpeta). Sin sacarlo del índice, ESE MODELO SE REINTENTA EN CADA PASADA DE
            // CARGA, para siempre: es lo que producía los tirones al mover la cámara y alargaba el arranque.
            // Se limpia el índice y se marca para re-hornear al visitar su zona.
            if (!File.Exists(path))
            {
                ReconDiag(key, "el .scsm ya no existe → se saca del índice para re-hornearlo");
                ForgetFromDisk(ck0);
                return null;
            }
            if (!MaterialReady()) { ReconDiag(key, "el material base del mod todavía no está listo"); return null; }
            try
            {
                var go = BuildFromFile(path);
                if (go == null)
                {
                    // ★ AUTO-REPARACIÓN ★
                    // Medido en la partida del jugador: 36 archivos .scsm tenían VERSIÓN 6 (los dejó una rama
                    // vieja del proyecto) y este lector solo entiende 3 y 4. Cada uno fallaba en CADA carga,
                    // caía al camino lento y sumaba segundos al arranque — eran los 15,9 s de carga.
                    // Un archivo que no se puede leer no sirve para nada: se borra y se saca del índice, así se
                    // vuelve a hornear limpio la próxima vez que se visite su zona. El jugador no pierde nada:
                    // el modelo colocado sigue en el save, solo se regenera su copia en disco.
                    int badVer = PeekVersion(path);
                    if (badVer > 0 && !VersionOk(badVer))
                        ReconDiag(key, $"formato v{badVer} incompatible (este mod lee v3/v4) → se borra para re-hornear");
                    else
                        ReconDiag(key, "cabecera o geometría vacía → se descarta para re-hornear");
                    // En AMBOS casos el archivo es inservible: borrarlo y sacarlo del índice. Si se deja, vuelve
                    // a intentarse en cada pasada y el costo se paga en cada frame de carga.
                    try { File.Delete(path); } catch { }
                    ForgetFromDisk(zone + "/" + key);
                }
                return go;
            }
            catch (Exception ex)
            {
                ReconDiag(key, "excepción: " + ex.GetType().Name + " " + ex.Message);
                ModEntry.LogErrorOnce("SceneModelStore.ReconstructNow:" + key, ex);
                return null;
            }
        }

        // Por qué falló la reconstrucción de un modelo. Una línea por modelo: es lo que faltaba para saber si
        // el problema es el archivo, la versión, el material o la geometría.
        private static readonly HashSet<string> _reconReported = new HashSet<string>();
        private static void ReconDiag(string key, string motivo)
        {
            try { if (_reconReported.Add(key)) ModEntry.LogInfo($"[Recon] '{key}' NO reconstruye → {motivo}"); }
            catch { }
        }

        /// <summary>Saca un modelo del índice de disco y de la lista de horneados, para que deje de reintentarse
        /// y se vuelva a hornear la próxima vez que su zona esté cargada.</summary>
        private static void ForgetFromDisk(string ckey)
        {
            try
            {
                _diskIndex.Remove(ckey);
                _entries.Remove(ckey);
                _bakedModels.Remove(ckey);
                _bakeFails.Remove(ckey);
            }
            catch { }
        }

        /// <summary>Lee SOLO la versión de la cabecera (4+4 bytes). Sirve para distinguir "archivo de otra
        /// versión del formato" de "archivo corrupto", sin cargar la malla entera.</summary>
        private static int PeekVersion(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 16))
                using (var br = new BinaryReader(fs))
                {
                    if (fs.Length < 8) return -1;
                    if (br.ReadUInt32() != Magic) return -1;
                    return br.ReadInt32();
                }
            }
            catch { return -1; }
        }

        private static GameObject BuildFromFile(string path)
        {
            // Buffer grande (256 KB): la reconstrucción lee la malla entera de corrido → menos idas al disco.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18))
            using (var br = new BinaryReader(fs))
            {
                if (br.ReadUInt32() != Magic) return null;
                int ver = br.ReadInt32(); if (!VersionOk(ver)) return null;
                string zone = br.ReadString(); string key = br.ReadString(); string category = br.ReadString();
                SceneModelLibrary.SeedFromDisk(zone, key, category);

                float sx = br.ReadSingle(), sy = br.ReadSingle(), sz = br.ReadSingle();
                bool hasGeom = br.ReadByte() != 0;

                var root = new GameObject("SCSPark_" + key);
                root.transform.SetParent(SceneModelLibrary.StagingRoot(), false);
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = new Vector3(sx, sy, sz);

                if (hasGeom)
                {
                    int partCount = br.ReadInt32();
                    for (int p = 0; p < partCount; p++) ReadPart(br, root.transform);
                }
                if (ver >= 4) ReadLights(br, root.transform);   // luces (v4)

                if (root.transform.childCount == 0) { try { UnityEngine.Object.Destroy(root); } catch { } return null; }
                return root;
            }
        }

        /// <summary>Reconstruye las luces horneadas (v4): recrea Light + HDAdditionalLightData → las zonas lejanas
        /// conservan su luz (antes solo se horneaban mallas → las luces se perdían).</summary>
        private static void ReadLights(BinaryReader br, Transform root)
        {
            int lc; try { lc = br.ReadInt32(); } catch { return; }
            for (int i = 0; i < lc; i++)
            {
                Vector3 pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                Quaternion rot = new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                int type = br.ReadInt32();
                Color col = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                float range = br.ReadSingle(), spot = br.ReadSingle(), hdI = br.ReadSingle(), inten = br.ReadSingle();
                try
                {
                    var lgo = new GameObject("light");
                    lgo.transform.SetParent(root, false);
                    lgo.transform.localPosition = pos;
                    lgo.transform.localRotation = rot;
                    var L = lgo.AddComponent<Light>();
                    try { L.type = (LightType)type; } catch { }
                    L.color = col; L.range = range; L.spotAngle = spot; L.intensity = inten;
                    try
                    {
                        var hd = lgo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                        if (hdI > 0f) hd.intensity = hdI;
                    }
                    catch { }
                }
                catch { }
            }
        }

        private static void ReadPart(BinaryReader br, Transform root)
        {
            Vector3 pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            Quaternion rot = new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            Vector3 scale = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());

            // Leer a arrays MANEJADOS (rápido) y subirlos a Il2Cpp de UNA (copia en bloque). Antes se escribía
            // elemento-por-elemento en el array Il2Cpp → cada asignación cruzaba el marshaling: LENTÍSIMO en mallas
            // grandes y EL gran causante del lag al cargar lo colocado. Ahora es una copia por array.
            // VELOCIDAD: leer los floats en BLOQUE (un ReadBytes + Buffer.BlockCopy) en vez de ReadSingle() uno por
            // uno. Una malla de 100k vértices son 300.000 llamadas a ReadSingle: cada una con su chequeo de buffer.
            // En bloque es una sola lectura + una copia de memoria → MUCHO más rápido y con menos GC.
            int vc = br.ReadInt32();
            var vertsM = new Vector3[vc];
            { var f = ReadFloatBlock(br, vc * 3); for (int i = 0, k = 0; i < vc; i++, k += 3) vertsM[i] = new Vector3(f[k], f[k + 1], f[k + 2]); }

            Vector3[] normalsM = null;
            if (br.ReadByte() != 0)
            { normalsM = new Vector3[vc]; var f = ReadFloatBlock(br, vc * 3); for (int i = 0, k = 0; i < vc; i++, k += 3) normalsM[i] = new Vector3(f[k], f[k + 1], f[k + 2]); }

            Vector2[] uvM = null;
            if (br.ReadByte() != 0)
            { uvM = new Vector2[vc]; var f = ReadFloatBlock(br, vc * 2); for (int i = 0, k = 0; i < vc; i++, k += 2) uvM[i] = new Vector2(f[k], f[k + 1]); }

            Color32[] vcolsM = null;
            if (br.ReadByte() != 0)
            {
                vcolsM = new Color32[vc];
                var raw = br.ReadBytes(vc * 4);
                for (int i = 0, k = 0; i < vc; i++, k += 4) vcolsM[i] = new Color32(raw[k], raw[k + 1], raw[k + 2], raw[k + 3]);
            }

            Vector2[] uv2M = null;
            if (br.ReadByte() != 0)
            { uv2M = new Vector2[vc]; var f = ReadFloatBlock(br, vc * 2); for (int i = 0, k = 0; i < vc; i++, k += 2) uv2M[i] = new Vector2(f[k], f[k + 1]); }

            int subCount = br.ReadInt32();
            var mesh = new Mesh();
            mesh.indexFormat = vc > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = new Il2CppStructArray<Vector3>(vertsM);
            if (normalsM != null) mesh.normals = new Il2CppStructArray<Vector3>(normalsM);
            if (uvM != null) mesh.uv = new Il2CppStructArray<Vector2>(uvM);
            if (vcolsM != null) mesh.colors32 = new Il2CppStructArray<Color32>(vcolsM);
            if (uv2M != null) mesh.uv2 = new Il2CppStructArray<Vector2>(uv2M);
            mesh.subMeshCount = subCount;

            var mats = new Il2CppReferenceArray<Material>(subCount);
            for (int s = 0; s < subCount; s++)
            {
                int tc = br.ReadInt32();
                var trisM = ReadIntBlock(br, tc);   // en bloque (los índices son la parte más voluminosa)
                mesh.SetTriangles(new Il2CppStructArray<int>(trisM), s);
                string matName = br.ReadString();
                mats[s] = ResolveMaterial(matName);
            }

            if (normalsM == null) { try { mesh.RecalculateNormals(); } catch { } }
            try { mesh.RecalculateBounds(); } catch { }
            mesh.hideFlags = HideFlags.HideAndDontSave;

            var go = new GameObject("part");
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        }

        /// <summary>Lee N floats de una sola vez (ReadBytes + copia de memoria). Mucho más rápido que N ReadSingle().</summary>
        private static float[] ReadFloatBlock(BinaryReader br, int count)
        {
            var f = new float[count];
            if (count <= 0) return f;
            var bytes = br.ReadBytes(count * 4);
            Buffer.BlockCopy(bytes, 0, f, 0, Math.Min(bytes.Length, count * 4));
            return f;
        }

        /// <summary>Idem para enteros (índices de triángulos).</summary>
        private static int[] ReadIntBlock(BinaryReader br, int count)
        {
            var v = new int[count];
            if (count <= 0) return v;
            var bytes = br.ReadBytes(count * 4);
            Buffer.BlockCopy(bytes, 0, v, 0, Math.Min(bytes.Length, count * 4));
            return v;
        }

        // ─────────────────────────── horneado (bake) ───────────────────────────
        private static void BakeOne(SceneModelInfo info, GameObject go, Vector3? placedScale = null, bool forExport = false)
        {
            string ckey = info.Zone + "/" + info.Key;
            if (_bakedModels.Contains(ckey)) return;
            if (!forExport && _bakeFails.TryGetValue(ckey, out int attempts) && attempts >= 4) return;

            // Foto del contador para saber si ESTE modelo fallo por malla no legible (y por lo tanto no
            // tiene sentido reintentarlo) o por algo temporal que si puede resolverse mas adelante.
            int _fallasNoLegiblesAlEmpezar = FallaNoLegible;
            int _fallasSinVerticesAlEmpezar = FallaSinVertices;

            try
            {
                Directory.CreateDirectory(ModelsDir);
                string path = ModelPath(info.Zone, info.Key);
                // Si ya está con el formato ACTUAL, no re-hornear; si es de una versión vieja, sobrescribir.
                // Al exportar, un .scsm sin geometría no cuenta: hay que rehacerlo con GPU.
                if (File.Exists(path) && IsCurrentFile(path, Magic, Version) && (!forExport || FileHasGeometry(path)))
                { _bakedModels.Add(ckey); _diskIndex[ckey] = path; return; }

                Transform root = go.transform;
                Il2CppArrayBase<MeshFilter> filters = null;
                try { filters = go.GetComponentsInChildren<MeshFilter>(true); } catch { }

                int written = 0, lightCount = 0;
                bool incomplete = false;
                byte[] bytes;
                using (var ms = new MemoryStream())
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(Magic); bw.Write(Version);
                    bw.Write(info.Zone ?? ""); bw.Write(info.Key ?? ""); bw.Write(info.Category ?? "");
                    Vector3 rs = root.localScale;
                    if (placedScale is Vector3 scale && Mathf.Abs(scale.x) > 0f && Mathf.Abs(scale.y) > 0f && Mathf.Abs(scale.z) > 0f)
                        rs = new Vector3(rs.x / scale.x, rs.y / scale.y, rs.z / scale.z);
                    bw.Write(rs.x); bw.Write(rs.y); bw.Write(rs.z);

                    var parts = new List<MeshFilter>();
                    long totalVerts = 0;
                    if (filters != null)
                        for (int i = 0; i < filters.Length; i++)
                        {
                            var mf = filters[i];
                            if (mf == null) continue;
                            Mesh mesh = null; try { mesh = mf.sharedMesh; } catch { }
                            if (mesh == null) continue;
                            int vc = 0; try { vc = mesh.vertexCount; } catch { }
                            if (vc <= 0) continue;
                            // SIEMPRE incluir al menos la PRIMERA malla válida, por más grande que sea. Antes, si la
                            // primera ya superaba el tope, parts quedaba VACÍO → el modelo se guardaba SIN geometría
                            // y no se registraba nunca → los modelos GRANDES (montañas, rocas enormes) jamás se
                            // guardaban (eran los que faltaban en el [Verify]).
                            if (parts.Count > 0 && totalVerts + vc > MaxVertsPerModel) { incomplete = true; break; }
                            totalVerts += vc; parts.Add(mf);
                        }

                    if (parts.Count == 0) { bw.Write((byte)0); }
                    else
                    {
                        bw.Write((byte)1);
                        long cntPos = ms.Position; bw.Write(0);
                        foreach (var mf in parts)
                        {
                            if (incomplete || !WritePart(bw, root, mf, forExport)) { incomplete = true; break; }
                            written++;
                        }
                        long end = ms.Position; ms.Position = cntPos; bw.Write(written); ms.Position = end;
                        if (written == 0)
                        {
                            ms.SetLength(0); ms.Position = 0;
                            bw.Write(Magic); bw.Write(Version);
                            bw.Write(info.Zone ?? ""); bw.Write(info.Key ?? ""); bw.Write(info.Category ?? "");
                            bw.Write(rs.x); bw.Write(rs.y); bw.Write(rs.z); bw.Write((byte)0);
                        }
                    }

                    // LUCES (v4): hornear la lógica de luz de la instancia viva → las zonas lejanas la conservan.
                    lightCount = WriteLights(bw, root, go);
                    bw.Flush();
                    bytes = ms.ToArray();
                }

                // Si el horneado quedó VACÍO (mallas no legibles / sin contenido) NO lo registramos como horneado:
                // así NO aparece "roto" desde disco (invisible al clickearlo). Se usará la instancia VIVA cuando su
                // zona esté cargada. Si había un bake válido, no se invalida por un intento vacío.
                if (incomplete || (written == 0 && lightCount == 0))
                {
                    // REINTENTO: el horneado puede fallar por algo TEMPORAL (la malla todavía no era legible, el
                    // LOD activo no tenía geometría, la zona recién cargaba). Antes quedaba en _bakedModels para
                    // siempre → ese modelo NUNCA volvía a intentarse y se quedaba sin geometría en disco (los 44
                    // faltantes del [Verify]). Ahora lo sacamos y permitimos unos reintentos espaciados.
                    // ★ NO REINTENTAR LO IMPOSIBLE ★
                    // Reporte de Nexus: "los acantilados no aparecen salvo en Dream Land y el Laberinto"
                    // (Hunterslime450). Son mallas de terreno marcadas como NO legibles, y eso no cambia
                    // nunca: reintentar cuatro veces solo gasta GPU y retrasa el aparcado que SI las hace
                    // colocables. Si ya sabemos que la malla no se puede leer, se aparca en el acto.
                    bool imposible = FallaNoLegible > _fallasNoLegiblesAlEmpezar
                        || FallaSinVertices > _fallasSinVerticesAlEmpezar;

                    int fails; _bakeFails.TryGetValue(ckey, out fails);
                    _bakeFails[ckey] = imposible ? 4 : fails + 1;
                    if (!imposible && fails + 1 < 4) { _bakedModels.Remove(ckey); }
                    else
                    {
                        // AGOTADOS los reintentos: esta malla NO se puede leer y nunca va a estar en disco (caso
                        // típico: las VALLAS). Si no hacemos nada, al alejarse de la zona el modelo desaparece del
                        // todo y clickearlo no da ningún ghost. Aparcamos una copia VIVA para que siga siendo
                        // colocable el resto de la sesión.
                        if (EjemplosNoHorneados.Count < 8) EjemplosNoHorneados.Add($"{info.Zone}/{info.Key}");
                        try { SceneModelLibrary.ParkFromLive(info.Zone, info.Key); } catch { }
                    }
                    return;
                }
                _bakeFails.Remove(ckey);

                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                PublishTemporary(tmp, path);

                // Registrar en el índice para poder reconstruirlo bajo demanda (esta sesión y las próximas).
                _bakedModels.Add(ckey);
                _diskIndex[ckey] = path;
                _entries[ckey] = (info.Zone, info.Key, info.Category);
                _manifestDirty = true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.BakeOne:" + info.Key, ex); }
        }

        /// <summary>Hornea las luces (Light) del modelo vivo: posición/rotación relativas + tipo, color, rango,
        /// ángulo, intensidad (y la intensidad HDRP si la tiene) → se reconstruyen aunque la zona no esté cargada.</summary>
        private static int WriteLights(BinaryWriter bw, Transform root, GameObject go)
        {
            var list = new List<Light>();
            try
            {
                var lights = go.GetComponentsInChildren<Light>(true);
                if (lights != null) for (int i = 0; i < lights.Length; i++) if (lights[i] != null) list.Add(lights[i]);
            }
            catch { }
            bw.Write(list.Count);
            foreach (var L in list)
            {
                Matrix4x4 rel = root.worldToLocalMatrix * L.transform.localToWorldMatrix;
                Vector3 lp = rel.GetColumn(3); Quaternion lr = rel.rotation;
                bw.Write(lp.x); bw.Write(lp.y); bw.Write(lp.z);
                bw.Write(lr.x); bw.Write(lr.y); bw.Write(lr.z); bw.Write(lr.w);
                int type = 0; try { type = (int)L.type; } catch { }
                bw.Write(type);
                Color c = Color.white; try { c = L.color; } catch { }
                bw.Write(c.r); bw.Write(c.g); bw.Write(c.b); bw.Write(c.a);
                float range = 10f, spot = 30f, inten = 1f, hdI = -1f;
                try { range = L.range; } catch { }
                try { spot = L.spotAngle; } catch { }
                try { inten = L.intensity; } catch { }
                try { var hd = L.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); if (hd != null) hdI = hd.intensity; } catch { }
                bw.Write(range); bw.Write(spot); bw.Write(hdI); bw.Write(inten);
            }
            return list.Count;
        }

        private static bool WritePart(BinaryWriter bw, Transform root, MeshFilter mf, bool forExport)
        {
            try
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) { FallaSinMalla++; return false; }

                // ★ POR QUE SE CUENTA EL MOTIVO ★
                // Reporte de Nexus: "los acantilados no aparecen salvo en Dream Land y el Labirinto"
                // (Hunterslime450). La sospecha es que las mallas grandes de terreno estan marcadas como NO
                // legibles para ahorrar memoria, y entonces mesh.vertices TIRA. Antes eso devolvia false sin
                // decir nada, asi que el modelo simplemente no se guardaba y no habia forma de saber por que.
                // Contar el motivo es lo que permite confirmarlo o descartarlo con una sola partida.
                // ★ LO QUE DIJO EL DIAGNOSTICO ★
                // La sospecha era que mesh.vertices TIRABA con las mallas no legibles. El log del juego real
                // dijo otra cosa: "malla NO legible 0, sin vertices 63". O sea que NO tira — Unity registra un
                // error interno y devuelve un array VACIO. Por eso el fallo era mudo y parecia otra cosa.
                //
                // Se pregunta isReadable directamente, que es la causa real y ademas se puede saber ANTES de
                // hacer trabajo. Importa para el rendimiento: una malla no legible no va a volverse legible
                // nunca, asi que reintentarla es GPU tirada a la basura (y en una Steam Deck, VRAM que falta).
                // Si isReadable lanza, asumir NO legible — nunca tocar mesh.vertices (crash nativo Il2Cpp).
                bool legible = false;
                try { legible = mesh.isReadable; } catch { legible = false; }

                Il2CppStructArray<Vector3> verts = null;
                if (legible)
                {
                    try { verts = mesh.vertices; }
                    catch { verts = null; }
                }
                int vc = verts != null ? verts.Length : 0;

                SceneMeshCpuRead.Data gpu = null;
                if (vc == 0)
                {
                    // Respaldo de piezas colocadas y exportaciones: leer buffers GPU si no hay copia CPU.
                    if (forExport) gpu = SceneMeshCpuRead.Copy(mesh);
                    if (gpu == null)
                    {
                        if (!legible) FallaNoLegible++;
                        else FallaSinVertices++;
                        return false;
                    }
                    vc = gpu.Positions.Length;
                    try { ModEntry.LogInfo($"[Store] respaldo GPU OK · {mf.name} · verts={vc}"); } catch { }
                }

                Matrix4x4 rel = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3 pos = rel.GetColumn(3); Quaternion rot = rel.rotation; Vector3 scale = rel.lossyScale;
                bw.Write(pos.x); bw.Write(pos.y); bw.Write(pos.z);
                bw.Write(rot.x); bw.Write(rot.y); bw.Write(rot.z); bw.Write(rot.w);
                bw.Write(scale.x); bw.Write(scale.y); bw.Write(scale.z);

                bw.Write(vc);
                if (gpu != null)
                {
                    foreach (var v in gpu.Positions) { bw.Write(v.x); bw.Write(v.y); bw.Write(v.z); }
                    bw.Write(gpu.Normals != null);
                    if (gpu.Normals != null) foreach (var n in gpu.Normals) { bw.Write(n.x); bw.Write(n.y); bw.Write(n.z); }
                    bw.Write(gpu.UV != null);
                    if (gpu.UV != null) foreach (var u in gpu.UV) { bw.Write(u.x); bw.Write(u.y); }
                    bw.Write(gpu.Colors != null);
                    if (gpu.Colors != null) foreach (var c in gpu.Colors) { bw.Write(c.r); bw.Write(c.g); bw.Write(c.b); bw.Write(c.a); }
                    bw.Write(gpu.UV2 != null);
                    if (gpu.UV2 != null) foreach (var u in gpu.UV2) { bw.Write(u.x); bw.Write(u.y); }
                }
                else
                {
                    for (int i = 0; i < vc; i++) { var v = verts[i]; bw.Write(v.x); bw.Write(v.y); bw.Write(v.z); }

                    Il2CppStructArray<Vector3> normals = null; try { normals = mesh.normals; } catch { }
                    if (normals != null && normals.Length == vc)
                    { bw.Write((byte)1); for (int i = 0; i < vc; i++) { var n = normals[i]; bw.Write(n.x); bw.Write(n.y); bw.Write(n.z); } }
                    else bw.Write((byte)0);

                    Il2CppStructArray<Vector2> uv = null; try { uv = mesh.uv; } catch { }
                    if (uv != null && uv.Length == vc)
                    { bw.Write((byte)1); for (int i = 0; i < vc; i++) { var u = uv[i]; bw.Write(u.x); bw.Write(u.y); } }
                    else bw.Write((byte)0);

                    Il2CppStructArray<Color32> vcols = null; try { vcols = mesh.colors32; } catch { }
                    if (vcols != null && vcols.Length == vc)
                    { bw.Write((byte)1); for (int i = 0; i < vc; i++) { var cc = vcols[i]; bw.Write(cc.r); bw.Write(cc.g); bw.Write(cc.b); bw.Write(cc.a); } }
                    else bw.Write((byte)0);

                    Il2CppStructArray<Vector2> uv2 = null; try { uv2 = mesh.uv2; } catch { }
                    if (uv2 != null && uv2.Length == vc)
                    { bw.Write((byte)1); for (int i = 0; i < vc; i++) { var u = uv2[i]; bw.Write(u.x); bw.Write(u.y); } }
                    else bw.Write((byte)0);
                }

                int subCount = 1; try { subCount = Mathf.Max(1, mesh.subMeshCount); } catch { }
                if (gpu != null) subCount = gpu.Triangles.Length;
                bw.Write(subCount);

                Il2CppReferenceArray<Material> sharedMats = null;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null) { try { sharedMats = mr.sharedMaterials; } catch { } }

                for (int s = 0; s < subCount; s++)
                {
                    int tc;
                    if (gpu != null)
                    {
                        var tri = gpu.Triangles[s];
                        tc = tri.Length;
                        bw.Write(tc);
                        for (int i = 0; i < tc; i++) bw.Write(tri[i]);
                    }
                    else
                    {
                        Il2CppStructArray<int> tris; try { tris = mesh.GetTriangles(s); } catch { tris = null; }
                        tc = tris != null ? tris.Length : 0;
                        bw.Write(tc);
                        for (int i = 0; i < tc; i++) bw.Write(tris[i]);
                    }
                    Material sm = (sharedMats != null && s < sharedMats.Length) ? sharedMats[s] : null;
                    string matName = EnsureMatBaked(sm, false);
                    if (sm != null && string.IsNullOrEmpty(matName)) return false;
                    bw.Write(matName ?? "");
                }
                return true;
            }
            catch { return false; }
        }

        // ─────────────────────────── materiales / texturas ───────────────────────────
        private static string CleanMatName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            int idx = n.IndexOf(" (Instance)", StringComparison.Ordinal);
            if (idx > 0) n = n.Substring(0, idx);
            return n;
        }

        /// <summary>Hornea el material (color + albedo). force=true re-captura aunque ya exista (botón "Actualizar
        /// texturas"). Devuelve el nombre (clave del .scmat).</summary>
        private static string EnsureMatBaked(Material mat, bool force)
        {
            if (mat == null) return "";
            string name;
            try { name = CleanMatName(mat.name); } catch { return ""; }
            if (string.IsNullOrEmpty(name)) return "";
            // Sólo marcar tras éxito (no contaminar con claves parciales).
            if (_bakedMats.Contains(name) && !force && File.Exists(MatPath(name))) return name;
            try
            {
                string path = MatPath(name);
                if (!force && File.Exists(path) && IsCurrentFile(path, MatMagic, MatVersion))
                { _bakedMats.Add(name); return name; }

                // CLON COMPLETO DEL MATERIAL a disco: shader real (por nombre) + keywords + floats/colores/
                // vectores + TODAS las texturas (fotografiadas por cámara → copias legibles propias) con su
                // tiling/offset. Al reconstruir, el shader REAL del juego dibuja EXACTAMENTE igual que el
                // original (la clonación en vivo de la 1ª versión funcionaba por esto).
                string shaderName = ""; Shader sh = null;
                try { sh = mat.shader; shaderName = sh != null ? (sh.name ?? "") : ""; } catch { }
                if (sh != null && !string.IsNullOrEmpty(shaderName)) _shaderCache[shaderName] = sh;

                var keywords = new List<string>();
                try
                {
                    var kw = mat.shaderKeywords;
                    if (kw != null) for (int i = 0; i < kw.Length; i++) if (!string.IsNullOrEmpty(kw[i])) keywords.Add(kw[i]);
                }
                catch { }

                int renderQueue = -1; try { renderQueue = mat.renderQueue; } catch { }

                // Enumerar TODAS las propiedades del shader (floats/colores/vectores/texturas).
                var floats = new List<KeyValuePair<string, float>>();
                var colors = new List<KeyValuePair<string, Color>>();
                var vectors = new List<KeyValuePair<string, Vector4>>();
                var texProps = new List<string>();
                bool enumerated = false;
                try
                {
                    if (sh != null)
                    {
                        int pc = sh.GetPropertyCount();
                        for (int i = 0; i < pc; i++)
                        {
                            string pn = null; try { pn = sh.GetPropertyName(i); } catch { }
                            if (string.IsNullOrEmpty(pn)) continue;
                            try
                            {
                                var pt = sh.GetPropertyType(i);
                                switch (pt)
                                {
                                    case UnityEngine.Rendering.ShaderPropertyType.Float:
                                    case UnityEngine.Rendering.ShaderPropertyType.Range:
                                        floats.Add(new KeyValuePair<string, float>(pn, mat.GetFloat(pn))); break;
                                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                                        colors.Add(new KeyValuePair<string, Color>(pn, mat.GetColor(pn))); break;
                                    case UnityEngine.Rendering.ShaderPropertyType.Vector:
                                        vectors.Add(new KeyValuePair<string, Vector4>(pn, mat.GetVector(pn))); break;
                                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                                        texProps.Add(pn); break;
                                }
                            }
                            catch { }
                        }
                        enumerated = true;
                    }
                }
                catch { }
                if (!enumerated)
                {
                    try
                    {
                        var tn = mat.GetTexturePropertyNames();
                        if (tn != null) for (int i = 0; i < tn.Length; i++) if (!string.IsNullOrEmpty(tn[i])) texProps.Add(tn[i]);
                    }
                    catch { }
                }

                // Fotografiar cada textura del material (dedup global) y guardar su tiling/offset.
                var texEntries = new List<(string prop, string key, Vector2 sc, Vector2 off)>();
                foreach (var pn in texProps)
                {
                    Texture t = null; try { t = mat.GetTexture(pn); } catch { }
                    // NOTA: NO capturamos Shader.GetGlobalTexture(pn) acá. Se probó (TODO-14) y fue una REGRESIÓN:
                    // como SR2 tiene varias zonas cargadas a la vez, la textura global vigente es la de la última
                    // zona que la seteó → al re-hornear en otra zona quedaba pegado el "shader de zona" equivocado.
                    // Solo guardamos las texturas LOCALES del material (deterministas). Las globales las setea el
                    // juego por-zona en runtime, que es el comportamiento vanilla correcto.
                    if (t == null) continue;
                    // Pasamos el NOMBRE de la propiedad: define si es mapa de color (sRGB) o de datos (LINEAL:
                    // normales, máscaras, metallic/smoothness/AO) → se captura y se recarga en el espacio correcto.
                    string tk = EnsureTexBaked(t, force, pn);
                    if (string.IsNullOrEmpty(tk)) return ""; // no publicar un material al que le falta un mapa esperado
                    Vector2 tsc = Vector2.one, toff = Vector2.zero;
                    try { tsc = mat.GetTextureScale(pn); toff = mat.GetTextureOffset(pn); } catch { }
                    texEntries.Add((pn, tk, tsc, toff));
                }

                // Foto del aspecto (SOLO como fallback por si el shader no está disponible al reconstruir).
                string lookKey = "";
                var look = CaptureMaterialLook(mat, 256);
                if (look != null)
                {
                    var avg = Average(look);
                    bool bad = (avg.r < 8 && avg.g < 8 && avg.b < 8) || (avg.r > 250 && avg.g > 250 && avg.b > 250);
                    if (!bad) { lookKey = "look_" + name; if (!SaveTexRaw(lookKey, look)) lookKey = ""; }
                    try { UnityEngine.Object.Destroy(look); } catch { }
                }

                if (_texDiag > 0)
                { _texDiag--; ModEntry.LogInfo($"[Store] clon mat '{name}' shader='{shaderName}' tex={texEntries.Count} floats={floats.Count} colores={colors.Count} kw={keywords.Count}"); }

                Directory.CreateDirectory(MatsDir);
                using (var ms = new MemoryStream())
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(MatMagic); bw.Write(MatVersion);
                    bw.Write(shaderName ?? "");
                    bw.Write(renderQueue);
                    bw.Write(keywords.Count);
                    foreach (var k in keywords) bw.Write(k);
                    bw.Write(floats.Count);
                    foreach (var f in floats) { bw.Write(f.Key); bw.Write(f.Value); }
                    bw.Write(colors.Count);
                    foreach (var ckv in colors) { bw.Write(ckv.Key); var cv = ckv.Value; bw.Write(cv.r); bw.Write(cv.g); bw.Write(cv.b); bw.Write(cv.a); }
                    bw.Write(vectors.Count);
                    foreach (var v in vectors) { bw.Write(v.Key); var vv = v.Value; bw.Write(vv.x); bw.Write(vv.y); bw.Write(vv.z); bw.Write(vv.w); }
                    bw.Write(texEntries.Count);
                    foreach (var te in texEntries)
                    { bw.Write(te.prop); bw.Write(te.key); bw.Write(te.sc.x); bw.Write(te.sc.y); bw.Write(te.off.x); bw.Write(te.off.y); }
                    bw.Write(lookKey ?? "");
                    string tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, ms.ToArray());
                    PublishDependency(tmp, path, compare: force);
                }
                _bakedMats.Add(name);
                if (force) _matCache.Remove(name);
                return name;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.EnsureMatBaked:" + name, ex); return ""; }
        }

        // Shaders vivos capturados al hornear (por nombre). Los shaders son assets compartidos del build:
        // suelen seguir cargados aunque la zona se descargue; si no, Shader.Find y último recurso el look-Unlit.
        private static readonly Dictionary<string, Shader> _shaderCache = new Dictionary<string, Shader>();

        // Índice de TODOS los shaders cargados en memoria (name → Shader). Shader.Find sólo encuentra shaders
        // registrados; al RECIÉN entrar (o mirando una zona lejana no cargada) ese registro puede estar vacío
        // aunque el objeto Shader del juego SÍ esté en memoria. Escanear Resources los encuentra igual.
        private static Dictionary<string, Shader> _shaderIndex;
        private static int _shaderIndexCount = -1;

        /// <summary>Busca el shader del juego por nombre de forma ROBUSTA: cache viva → Shader.Find → escaneo de
        /// todos los shaders cargados. Devuelve null sólo si el shader no está en memoria en absoluto.</summary>
        private static Shader FindShaderByName(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return null;
            if (_shaderCache.TryGetValue(shaderName, out var cached) && cached != null) return cached;
            Shader sh = null;
            try { sh = Shader.Find(shaderName); } catch { }
            if (sh == null) sh = ScanLoadedShaders(shaderName);
            if (sh != null) _shaderCache[shaderName] = sh;
            return sh;
        }

        private static Shader ScanLoadedShaders(string shaderName)
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Shader>();
                if (all == null) return null;
                // Reconstruir el índice sólo si cambió la cantidad (shaders que se van cargando al entrar a zonas).
                if (_shaderIndex == null || all.Length != _shaderIndexCount)
                {
                    _shaderIndex = new Dictionary<string, Shader>(all.Length);
                    for (int i = 0; i < all.Length; i++)
                    {
                        var s = all[i]; if (s == null) continue;
                        string n = null; try { n = s.name; } catch { }
                        if (!string.IsNullOrEmpty(n)) _shaderIndex[n] = s;
                    }
                    _shaderIndexCount = all.Length;
                }
                return _shaderIndex.TryGetValue(shaderName, out var hit) ? hit : null;
            }
            catch { return null; }
        }

        /// <summary>Aplica keywords + renderQueue + floats/colores/vectores + texturas propias a un material que ya
        /// tiene el shader real puesto. Compartido por la reconstrucción inicial y por el re-armado (UpgradeTick).</summary>
        private static void ApplyCloneData(Material m, int renderQueue, List<string> keywords,
            List<KeyValuePair<string, float>> floats, List<KeyValuePair<string, Color>> colors,
            List<KeyValuePair<string, Vector4>> vectors,
            List<(string prop, string key, Vector2 sc, Vector2 off)> texEntries, out int texOk)
        {
            texOk = 0;
            // Keywords EXACTAS del original: `new Material(shader)` viene con las keywords POR DEFECTO del shader,
            // que pueden NO coincidir (p.ej. las rocas de montaña con overlay de pasto arriba: si queda una keyword
            // de más, el shader pinta TODO como pasto). Reemplazar el set completo (no solo agregar) lo arregla.
            try
            {
                var kwArr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray(keywords != null ? keywords.Count : 0);
                if (keywords != null) for (int i = 0; i < keywords.Count; i++) kwArr[i] = keywords[i];
                m.shaderKeywords = kwArr;   // setter REEMPLAZA todo el set de keywords
            }
            catch { if (keywords != null) foreach (var k in keywords) { try { m.EnableKeyword(k); } catch { } } }
            if (renderQueue > 0) { try { m.renderQueue = renderQueue; } catch { } }
            if (floats != null) foreach (var f in floats) { try { m.SetFloat(f.Key, f.Value); } catch { } }
            if (colors != null) foreach (var ckv in colors) { try { m.SetColor(ckv.Key, ckv.Value); } catch { } }
            if (vectors != null) foreach (var v in vectors) { try { m.SetVector(v.Key, v.Value); } catch { } }
            if (texEntries != null) foreach (var te in texEntries)
            {
                var t = LoadTex(te.key);
                if (t == null) continue;
                try { m.SetTexture(te.prop, t); texOk++; } catch { }
                try { m.SetTextureScale(te.prop, te.sc); m.SetTextureOffset(te.prop, te.off); } catch { }
            }
        }

        // Materiales reconstruidos con el fallback Unlit porque su shader real aún no estaba cargado. Se re-arman
        // EN EL MISMO material (los meshes ya lo referencian) cuando el shader aparece → el color se corrige solo.
        private sealed class PendingMat
        {
            public Material Mat;
            public string ShaderName;
            public int RenderQueue;
            public List<string> Keywords;
            public List<KeyValuePair<string, float>> Floats;
            public List<KeyValuePair<string, Color>> Colors;
            public List<KeyValuePair<string, Vector4>> Vectors;
            public List<(string prop, string key, Vector2 sc, Vector2 off)> Texs;
        }
        private static readonly Dictionary<string, PendingMat> _pending = new Dictionary<string, PendingMat>();
        private static int _upgradeThrottle;

        /// <summary>Reintenta re-armar los materiales pendientes con su shader real una vez que éste se carga
        /// (al entrar a la zona o al terminar de cargar). Presupuestado: corre cada ~3 s y no congela.</summary>
        private static void UpgradeTick()
        {
            if (_pending.Count == 0) return;
            if (++_upgradeThrottle < 180) return;   // ~3 s entre intentos
            _upgradeThrottle = 0;
            List<string> done = null;
            foreach (var kv in _pending)
            {
                var pm = kv.Value;
                if (pm == null || pm.Mat == null) { (done ??= new List<string>()).Add(kv.Key); continue; }
                var sh = FindShaderByName(pm.ShaderName);
                if (sh == null) continue;   // sigue sin estar cargado → reintentar luego
                try
                {
                    pm.Mat.shader = sh;
                    ApplyCloneData(pm.Mat, pm.RenderQueue, pm.Keywords, pm.Floats, pm.Colors, pm.Vectors, pm.Texs, out _);
                }
                catch { }
                (done ??= new List<string>()).Add(kv.Key);
            }
            if (done != null)
            {
                foreach (var k in done) _pending.Remove(k);
                ModEntry.LogInfo($"[Store] Materiales re-armados con shader real: {done.Count} (quedan {_pending.Count}).");
            }
        }

        /// <summary>True si el archivo tiene el magic+versión actuales (para re-hornear formatos viejos).</summary>
        private static bool IsCurrentFile(string path, uint magic, int version)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                    return br.ReadUInt32() == magic && br.ReadInt32() == version;
            }
            catch { return false; }
        }

        /// <summary>Encuentra la textura de color/albedo de un material, sea cual sea el shader. SR2 usa shaders
        /// PROPIOS con nombres de propiedad raros → hay que enumerar TODAS las propiedades de textura, no adivinar.</summary>
        internal static Texture FindAlbedo(Material mat)
        {
            if (mat == null) return null;
            // mainTexture busca _MainTex incluso en shaders que no lo declaran.
            // HasProperty tampoco distingue un color de una textura.
            foreach (var p in AlbedoSlots)
            { try { if (mat.HasTexture(p)) { var t = mat.GetTexture(p); if (t != null) return t; } } catch { } }
            // 3) enumerar TODAS las propiedades de textura del shader y elegir la que parezca albedo (o la 1ª válida).
            try
            {
                var names = mat.GetTexturePropertyNames();
                if (names != null)
                {
                    Texture first = null;
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = names[i];
                        if (string.IsNullOrEmpty(n)) continue;
                        Texture t = null;
                        try { t = mat.GetTexture(n); } catch { }
                        if (t == null) continue;
                        string nl = n.ToLowerInvariant();
                        // Descartar mapas que NO son color (normal/mask/emisivo/altura/oclusión/detalle).
                        if (nl.Contains("normal") || nl.Contains("bump") || nl.Contains("mask") || nl.Contains("emiss") ||
                            nl.Contains("height") || nl.Contains("occl") || nl.Contains("metal") || nl.Contains("rough") ||
                            nl.Contains("smooth") || nl.Contains("specular") || nl.Contains("detail")) continue;
                        if (first == null) first = t;
                        if (nl.Contains("base") || nl.Contains("albedo") || nl.Contains("color") || nl.Contains("diff") || nl.Contains("main"))
                            return t;
                    }
                    if (first != null) return first;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Captura la textura albedo a PNG (por cámara, sirve aunque no sea readable). force re-captura.</summary>
        private static string EnsureTexBaked(Texture tex, bool force) => EnsureTexBaked(tex, force, null);

        private static string EnsureTexBaked(Texture tex, bool force, string propName)
        {
            if (tex == null) return "";
            string key;
            try { key = CleanMatName(tex.name); } catch { return ""; }
            if (string.IsNullOrEmpty(key)) { try { key = "tex_" + tex.GetInstanceID(); } catch { return ""; } }
            if (tex.TryCast<Texture2D>() == null) return ""; // el formato STX no representa arrays o cubemaps
            bool linear = IsDataMapProp(propName);
            key = key + "_" + SafeSize(tex) + (linear ? "_linear" : "_srgb");
            // NO marcar _bakedTex antes del éxito (evita claves fantasma tras fallo parcial).
            if (_bakedTex.Contains(key) && !force && File.Exists(TexPath(key))) return key;
            try
            {
                if (!force && File.Exists(TexPath(key))) { _bakedTex.Add(key); return key; }
                // FASE 4: primero COPIA GPU EXACTA (Blit). Los mapas de datos (normales/máscaras) se copian en
                // espacio LINEAL. Si el Blit no da contenido válido, caemos a la captura por cámara de siempre.
                var readable = CaptureTextureBlit(tex, linear, allowUniform: true);
                if (readable == null && !linear) readable = CaptureTexture(tex);
                if (readable == null) return "";
                bool ok = SaveTexRaw(key, readable, linear);
                try { UnityEngine.Object.Destroy(readable); } catch { }
                if (!ok) return "";
                _bakedTex.Add(key);
                if (force) _texCache.Remove(key);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.EnsureTexBaked:" + key, ex); return ""; }
            return key;
        }

        private static string SafeSize(Texture t) { try { return t.width + "x" + t.height; } catch { return "0"; } }

        // Rig de captura de textura por CÁMARA (el Graphics.Blit NO funciona en este HDRP; el render de cámara SÍ,
        // igual que el de las miniaturas). Una cámara ortográfica mira un quad Unlit con la textura → RT → ReadPixels.
        private const int TexCaptureLayer = 30;
        private static Camera _texCam;
        private static Light _texLight;
        private static UnityEngine.Rendering.HighDefinition.HDAdditionalLightData _texLightHD;
        private static GameObject _texRig, _texQuad;
        private static Material _texQuadMat;
        private static int _texDiag;   // cuántas capturas loguear (diagnóstico)
        private static float _lookLux = 1200f;   // intensidad que funcionó la última vez (converge solo)

        private static void EnsureTexRig()
        {
            if (_texCam != null) return;
            _texRig = new GameObject("SCS_TexRig");
            UnityEngine.Object.DontDestroyOnLoad(_texRig);
            _texRig.transform.position = new Vector3(0f, 8000f, 0f);   // lejos del mundo

            var camGo = new GameObject("SCS_TexCam");
            camGo.transform.SetParent(_texRig.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0f, -2f);
            camGo.transform.localRotation = Quaternion.identity;       // mira +Z → ve el frente del quad
            _texCam = camGo.AddComponent<Camera>();
            _texCam.enabled = false;
            _texCam.orthographic = true;
            _texCam.orthographicSize = 0.5f;                           // vista de alto 1
            _texCam.nearClipPlane = 0.01f;
            _texCam.farClipPlane = 10f;
            _texCam.clearFlags = CameraClearFlags.SolidColor;
            _texCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _texCam.cullingMask = 1 << TexCaptureLayer;
            _texCam.allowHDR = false;
            _texCam.allowMSAA = false;
            try { camGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(); } catch { }

            // Luz frontal (solo durante Render, como el rig de miniaturas): materiales Lit del juego la necesitan
            // para no salir negros al fotografiar su aspecto.
            var lightGo = new GameObject("SCS_TexLight");
            lightGo.transform.SetParent(_texRig.transform, false);
            lightGo.transform.localRotation = Quaternion.Euler(12f, 10f, 0f);   // casi frontal al quad
            _texLight = lightGo.AddComponent<Light>();
            _texLight.type = LightType.Directional;
            _texLight.color = Color.white;
            _texLight.intensity = 1f;
            _texLight.cullingMask = 1 << TexCaptureLayer;
            try
            {
                _texLightHD = lightGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                try { _texLightHD.intensity = _lookLux; } catch { }   // lux (se ajusta adaptativamente)
            }
            catch { }
            _texLight.enabled = false;

            // No CreatePrimitive — crash nativo en Unity 6 Il2Cpp. Quad con mesh propia (SET de arrays).
            _texQuad = new GameObject("SCS_TexQuad");
            _texQuad.transform.SetParent(_texRig.transform, false);
            _texQuad.transform.localPosition = Vector3.zero;
            _texQuad.transform.localRotation = Quaternion.identity;    // el quad encara -Z → visible desde la cámara en -Z
            var mf = _texQuad.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildTexCaptureQuad();
            var mr = _texQuad.AddComponent<MeshRenderer>();
            var sh = UnlitShader();
            _texQuadMat = new Material(sh);
            _texQuadMat.hideFlags = HideFlags.HideAndDontSave;
            try { mr.sharedMaterial = _texQuadMat; } catch { }
            _texQuad.layer = TexCaptureLayer;
        }

        private static Mesh BuildTexCaptureQuad()
        {
            var mesh = new Mesh { name = "SCS_TexQuadMesh", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Captura los píxeles de una textura (aunque no sea readable) renderizándola con una cámara
        /// (método probado: el de las miniaturas). Devuelve un Texture2D legible o null.</summary>
        // ── FASE 4: captura FIEL de texturas por BLIT DIRECTO (GPU) ──────────────────────────────────────────
        // Investigado en los docs de Unity: Graphics.Blit SÍ funciona con texturas NO legibles (todo el trabajo es
        // en GPU); lo que estaba roto históricamente era guardar el PNG (ImageConversion), no el Blit. Copiar los
        // píxeles TAL CUAL es mucho más fiel que "fotografiar" la textura en un quad con una cámara y una luz
        // (que mete exposición/tonemapping/color y arruina máscaras y normales).
        //   - linear=true para mapas de DATOS (normales, máscaras, metallic/smoothness/AO): no llevan corrección
        //     gamma. Unity asume que los normal maps están en espacio LINEAL.
        //   - GL.sRGBWrite controla la conversión sRGB↔lineal al escribir en el RT.
        // Si el resultado sale vacío/plano (todo un mismo color) caemos a la captura por cámara de siempre.
        /// <summary>Copia GPU de textura. allowUniform=true conserva máscaras planas legítimas.</summary>
        internal static Texture2D CaptureTextureBlit(Texture src, bool linear, bool allowUniform = false,int maxSide=MaxTexSize)
        {
            RenderTexture rt = null; var prevActive = RenderTexture.active; bool prevSrgb = false; bool srgbSet = false;
            try
            {
                int w = src.width, h = src.height;
                if (w <= 0 || h <= 0) return null;
                float sc = Mathf.Min(1f, (float)maxSide / Mathf.Max(w, h));
                int tw = Mathf.Max(1, Mathf.RoundToInt(w * sc));
                int th = Mathf.Max(1, Mathf.RoundToInt(h * sc));

                rt = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32,
                                                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                try { prevSrgb = GL.sRGBWrite; GL.sRGBWrite = !linear; srgbSet = true; } catch { }
                Graphics.Blit(src, rt);                       // copia GPU pura: no necesita que la textura sea legible
                RenderTexture.active = rt;
                var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false, linear);
                tex.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                tex.Apply(false, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!allowUniform && !HasVariation(tex)) { try { UnityEngine.Object.Destroy(tex); } catch { } return null; }
                return tex;
            }
            catch { return null; }
            finally
            {
                RenderTexture.active = prevActive;
                if (srgbSet) { try { GL.sRGBWrite = prevSrgb; } catch { } }
                if (rt != null) { try { RenderTexture.ReleaseTemporary(rt); } catch { } }
            }
        }

        /// <summary>True si la textura capturada tiene contenido real (no es un color plano ni está vacía).
        /// Muestrea unos pocos píxeles: barato y suficiente para detectar una captura fallida.</summary>
        private static bool HasVariation(Texture2D t)
        {
            try
            {
                var px = t.GetPixels32();
                if (px == null || px.Length == 0) return false;
                int step = Mathf.Max(1, px.Length / 512);
                Color32 f = px[0]; bool diff = false; int nonZero = 0;
                for (int i = 0; i < px.Length; i += step)
                {
                    var c = px[i];
                    if (c.r != f.r || c.g != f.g || c.b != f.b || c.a != f.a) diff = true;
                    if (c.r > 4 || c.g > 4 || c.b > 4) nonZero++;
                }
                return diff && nonZero > 0;   // ni monocroma ni completamente negra
            }
            catch { return true; }   // ante la duda, aceptarla (mejor que descartar una buena)
        }

        /// <summary>True si la propiedad es un mapa de DATOS (no de color) → debe tratarse como LINEAL.</summary>
        private static bool IsDataMapProp(string prop)
        {
            if (string.IsNullOrEmpty(prop)) return false;
            string p = prop.ToLowerInvariant();
            return p.Contains("normal") || p.Contains("bump") || p.Contains("mask") || p.Contains("metallic")
                || p.Contains("smoothness") || p.Contains("roughness") || p.Contains("occlusion") || p.Contains("_ao")
                || p.Contains("height") || p.Contains("detailmap") || p.Contains("data");
        }

        private static Texture2D CaptureTexture(Texture src)
        {
            RenderTexture rt = null; var prev = RenderTexture.active;
            try
            {
                EnsureTexRig();
                int w = src.width, h = src.height;
                if (w <= 0 || h <= 0) return null;
                float sc = Mathf.Min(1f, (float)MaxTexSize / Mathf.Max(w, h));
                int tw = Mathf.Max(1, Mathf.RoundToInt(w * sc));
                int th = Mathf.Max(1, Mathf.RoundToInt(h * sc));

                // Quad al aspecto de la textura → sin deformar.
                _texQuad.transform.localScale = new Vector3((float)tw / th, 1f, 1f);
                try { _texQuadMat.mainTexture = src; } catch { }
                SetTexSafe(_texQuadMat, "_UnlitColorMap", src);
                SetTexSafe(_texQuadMat, "_BaseColorMap", src);
                SetTexSafe(_texQuadMat, "_MainTex", src);
                SetColorSafe(_texQuadMat, "_UnlitColor", Color.white);
                SetColorSafe(_texQuadMat, "_BaseColor", Color.white);
                try { _texQuadMat.color = Color.white; } catch { }

                rt = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32);
                _texCam.targetTexture = rt;
                try { _texCam.Render(); } catch { }
                RenderTexture.active = rt;
                var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                tex.Apply();
                _texCam.targetTexture = null;

                if (_texDiag > 0)
                {
                    _texDiag--;
                    try
                    {
                        var px = tex.GetPixels32();
                        long r = 0, g = 0, bl = 0; int step = Mathf.Max(1, px.Length / 500), cnt = 0;
                        for (int i = 0; i < px.Length; i += step) { r += px[i].r; g += px[i].g; bl += px[i].b; cnt++; }
                        ModEntry.LogInfo($"[Store] captura tex '{src.name}' {tw}x{th} color medio=({r / cnt},{g / cnt},{bl / cnt})");
                    }
                    catch { }
                }
                return tex;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.CaptureTexture", ex); return null; }
            finally { RenderTexture.active = prev; if (rt != null) RenderTexture.ReleaseTemporary(rt); }
        }

        /// <summary>FOTOGRAFÍA EL MATERIAL con su shader REAL del juego: pone el material vivo en el quad y lo
        /// renderiza con luz. Los shaders de SR2 componen el color con gradientes/ramps/máscaras (extraer "el
        /// albedo" da una máscara casi BLANCA); acá el shader del juego dibuja su aspecto final → lo que se
        /// guarda es lo que se VE.</summary>
        private static Texture2D CaptureMaterialLook(Material src, int size)
        {
            RenderTexture rt = null; var prev = RenderTexture.active;
            MeshRenderer qr = null; bool swapped = false;
            Texture2D tex = null;
            try
            {
                EnsureTexRig();
                qr = _texQuad.GetComponent<MeshRenderer>();
                if (qr == null) return null;
                qr.sharedMaterial = src; swapped = true;    // el shader real del juego dibuja el quad
                _texQuad.transform.localScale = Vector3.one;

                rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
                _texCam.targetTexture = rt;
                tex = new Texture2D(size, size, TextureFormat.RGBA32, false);

                // EXPOSICIÓN ADAPTATIVA: la exposición física de HDRP puede QUEMAR la foto a blanco (o dejarla
                // negra) según la intensidad de la luz. Probamos intensidades hasta lograr una foto con detalle.
                // _lookLux arranca en la última que funcionó → tras el 1er material converge (1 render por mat).
                float[] tries = { _lookLux, _lookLux / 8f, _lookLux / 64f, _lookLux * 8f };
                for (int a = 0; a < tries.Length; a++)
                {
                    try { if (_texLightHD != null) _texLightHD.intensity = tries[a]; } catch { }
                    if (_texLight != null) _texLight.enabled = true;
                    try { _texCam.Render(); } catch { }
                    if (_texLight != null) _texLight.enabled = false;
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    tex.Apply();
                    var avg = Average(tex);
                    bool blown = avg.r > 245 && avg.g > 245 && avg.b > 245;   // quemada a blanco
                    bool black = avg.r < 10 && avg.g < 10 && avg.b < 10;      // sin luz / no dibujó
                    if (!blown && !black) { _lookLux = tries[a]; break; }
                }
                _texCam.targetTexture = null;
                return tex;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("SceneModelStore.CaptureMaterialLook", ex);
                if (tex != null) { try { UnityEngine.Object.Destroy(tex); } catch { } }
                return null;
            }
            finally
            {
                RenderTexture.active = prev; if (rt != null) RenderTexture.ReleaseTemporary(rt);
                try { if (swapped && qr != null && _texQuadMat != null) qr.sharedMaterial = _texQuadMat; } catch { }
            }
        }

        /// <summary>Color promedio (muestreado) de una textura legible.</summary>
        private static Color32 Average(Texture2D tex)
        {
            try
            {
                var px = tex.GetPixels32();
                if (px == null || px.Length == 0) return new Color32(0, 0, 0, 0);
                long r = 0, g = 0, b = 0; int step = Mathf.Max(1, px.Length / 500), cnt = 0;
                for (int i = 0; i < px.Length; i += step) { r += px[i].r; g += px[i].g; b += px[i].b; cnt++; }
                return new Color32((byte)(r / cnt), (byte)(g / cnt), (byte)(b / cnt), 255);
            }
            catch { return new Color32(0, 0, 0, 0); }
        }

        /// <summary>Escribe la textura como píxeles CRUDOS RGBA gzip (formato propio .scstex). No usa el
        /// codificador/decodificador PNG de Unity (roto en este juego).</summary>
        private static bool SaveTexRaw(string key, Texture2D tex) => SaveTexRaw(key, tex, false);

        private static bool SaveTexRaw(string key, Texture2D tex, bool linear)
        {
            string finalPath = null;
            string tmp = null;
            try
            {
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32();
                if (px == null || px.Length != w * h) return false;
                byte[] raw = new byte[px.Length * 4];
                for (int i = 0; i < px.Length; i++)
                { int o = i * 4; var p = px[i]; raw[o] = p.r; raw[o + 1] = p.g; raw[o + 2] = p.b; raw[o + 3] = p.a; }
                Directory.CreateDirectory(TexDir);
                finalPath = TexPath(key);
                tmp = finalPath + ".tmp";
                using (var fs = File.Create(tmp))
                using (var bw = new BinaryWriter(fs))
                {
                    // STX2 = STX1 + flag "lineal" (mapas de datos: normales/máscaras).
                    bw.Write(0x53545832u);   // "STX2"
                    bw.Write(w); bw.Write(h);
                    bw.Write(linear);
                    bw.Flush();
                    using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest, true))
                        gz.Write(raw, 0, raw.Length);
                }
                // Publicar sólo tras escribir completo: conservar la generación anterior si Replace falla.
                PublishDependency(tmp, finalPath, compare: _applyRefreshWhenDone);
                return true;
            }
            catch (Exception ex)
            {
                try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch { }
                ModEntry.LogErrorOnce("SceneModelStore.SaveTexRaw:" + key, ex);
                return false;
            }
        }

        private static void PublishTemporary(string temporary, string destination)
        {
            try
            {
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch { } }
        }

        private static void PublishDependency(string temporary, string destination, bool compare)
        {
            try
            {
                if (compare && File.Exists(destination) && SameContents(temporary, destination)) return;
                PublishTemporary(temporary, destination);
                _publishGeneration++;
            }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch { } }
        }

        private static bool SameContents(string first, string second)
        {
            using var a = File.OpenRead(first);
            using var b = File.OpenRead(second);
            if (a.Length != b.Length) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            return sha.ComputeHash(a).AsSpan().SequenceEqual(sha.ComputeHash(b));
        }

        // Diagnóstico de reconstrucción (silencioso por defecto: 0 = no loguea; subir para depurar).
        private static int _matDiagLoad = 0;

        /// <summary>Reconstruye el material desde disco. Formato nuevo = CLON con el shader REAL del juego
        /// (+ texturas propias) → se ve idéntico al original. Fallback = Unlit + foto del aspecto.</summary>
        private static Material ResolveMaterial(string name)
        {
            if (string.IsNullOrEmpty(name)) return NewOwnedMaterial(Color.white, null);
            if (_matCache.TryGetValue(name, out var cached) && cached != null) return cached;

            Material m = null;
            try
            {
                string mp = MatPath(name);
                if (File.Exists(mp))
                {
                    using (var fs = File.OpenRead(mp))
                    using (var br = new BinaryReader(fs))
                    {
                        uint m0 = br.ReadUInt32();
                        if (m0 == MatMagic && br.ReadInt32() == MatVersion)
                        {
                            // ── CLON COMPLETO ──
                            string shaderName = br.ReadString();
                            int renderQueue = br.ReadInt32();
                            int kc = br.ReadInt32();
                            var keywords = new List<string>(kc);
                            for (int i = 0; i < kc; i++) keywords.Add(br.ReadString());
                            int fc = br.ReadInt32();
                            var floats = new List<KeyValuePair<string, float>>(fc);
                            for (int i = 0; i < fc; i++) floats.Add(new KeyValuePair<string, float>(br.ReadString(), br.ReadSingle()));
                            int cc = br.ReadInt32();
                            var colors = new List<KeyValuePair<string, Color>>(cc);
                            for (int i = 0; i < cc; i++) colors.Add(new KeyValuePair<string, Color>(br.ReadString(),
                                new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle())));
                            int vcnt = br.ReadInt32();
                            var vectors = new List<KeyValuePair<string, Vector4>>(vcnt);
                            for (int i = 0; i < vcnt; i++) vectors.Add(new KeyValuePair<string, Vector4>(br.ReadString(),
                                new Vector4(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle())));
                            int tc = br.ReadInt32();
                            var texEntries = new List<(string prop, string key, Vector2 sc, Vector2 off)>(tc);
                            for (int i = 0; i < tc; i++)
                            {
                                string prop = br.ReadString(); string key = br.ReadString();
                                var sc = new Vector2(br.ReadSingle(), br.ReadSingle());
                                var off = new Vector2(br.ReadSingle(), br.ReadSingle());
                                texEntries.Add((prop, key, sc, off));
                            }
                            string lookKey = br.ReadString();

                            // Shader real del juego: cache viva → Shader.Find → escaneo de TODOS los shaders
                            // cargados (Shader.Find falla en recién-entrado porque el registro aún no está poblado,
                            // pero el objeto Shader del juego SÍ está en memoria).
                            Shader sh = FindShaderByName(shaderName);
                            if (sh != null)
                            {
                                m = new Material(sh);
                                m.hideFlags = HideFlags.HideAndDontSave;
                                ApplyCloneData(m, renderQueue, keywords, floats, colors, vectors, texEntries, out int texOk);
                                if (_matDiagLoad > 0)
                                { _matDiagLoad--; ModEntry.LogInfo($"[Store] rebuild mat '{name}': CLON shader='{shaderName}' OK tex={texOk}/{texEntries.Count}"); }
                            }
                            else
                            {
                                // Shader aún NO cargado (zona lejana / arranque temprano) → Unlit + foto del aspecto
                                // como puente, PERO lo dejamos pendiente: cuando el shader real aparezca (al entrar a
                                // la zona o al terminar de cargar), UpgradeTick lo re-arma EN EL MISMO material → color 100%.
                                m = NewOwnedMaterial(Color.white, LoadTex(lookKey));
                                _pending[name] = new PendingMat
                                {
                                    Mat = m, ShaderName = shaderName, RenderQueue = renderQueue,
                                    Keywords = keywords, Floats = floats, Colors = colors, Vectors = vectors, Texs = texEntries
                                };
                                if (_matDiagLoad > 0)
                                { _matDiagLoad--; ModEntry.LogInfo($"[Store] rebuild mat '{name}': shader '{shaderName}' aún no cargado → Unlit+look (se re-armará al aparecer)"); }
                            }
                        }
                        else
                        {
                            // ── LEGADO (color + texKey) ──
                            fs.Position = 0;
                            var color = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                            string texKey = br.ReadString();
                            m = NewOwnedMaterial(color, LoadTex(texKey));
                            if (_matDiagLoad > 0)
                            { _matDiagLoad--; ModEntry.LogInfo($"[Store] rebuild mat '{name}': formato viejo → Unlit (re-guardá la zona)"); }
                        }
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.ResolveMaterial:" + name, ex); }

            if (m == null) m = NewOwnedMaterial(Color.white, null);
            _matCache[name] = m;
            return m;
        }

        private static Texture2D LoadTex(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_texCache.TryGetValue(key, out var c) && c != null) return c;
            try
            {
                string p = TexPath(key);
                if (!File.Exists(p)) return null;
                int w, h; byte[] raw; bool linear = false;
                using (var fs = File.OpenRead(p))
                using (var br = new BinaryReader(fs))
                {
                    uint magic = br.ReadUInt32();
                    if (magic != 0x53545831u && magic != 0x53545832u) return null;   // STX1 (viejo) o STX2
                    w = br.ReadInt32(); h = br.ReadInt32();
                    if (magic == 0x53545832u) linear = br.ReadBoolean();             // STX2: mapa de datos
                    if (w <= 0 || h <= 0 || w > 4096 || h > 4096) return null;
                    using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
                    using (var ms = new MemoryStream())
                    { gz.CopyTo(ms); raw = ms.ToArray(); }
                }
                if (raw == null || raw.Length < w * h * 4) return null;

                // linear=true para mapas de DATOS (normales/máscaras): si se cargan como sRGB, el sombreado sale mal.
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
                tex.hideFlags = HideFlags.HideAndDontSave;
                try { tex.wrapMode = TextureWrapMode.Repeat; } catch { }
                int n = w * h;
                var colsM = new Color32[n];   // llenar en MANEJADO (rápido) y subir de una (sin marshaling por-pixel)
                for (int i = 0; i < n; i++)
                { int o = i * 4; colsM[i] = new Color32(raw[o], raw[o + 1], raw[o + 2], raw[o + 3]); }
                tex.SetPixels32(new Il2CppStructArray<Color32>(colsM));   // NO usa el decodificador PNG roto de Unity
                tex.Apply(true, false);     // genera mipmaps (calidad a distancia)
                _texCache[key] = tex;
                return tex;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.LoadTex:" + key, ex); return null; }
        }

        // Shader HDRP/Unlit cacheado (buscarlo cada vez es caro). Unlit = SIEMPRE muestra la textura, nunca
        // sale negro (a diferencia de HDRP/Lit hecho a mano, que necesita setup HDRP y queda negro).
        private static Shader _unlitShader;
        private static Shader UnlitShader()
        {
            if (_unlitShader != null) return _unlitShader;
            // Shader.Find FALLA seguido en SR2 (el registro de shaders no está poblado) → antes esto devolvía null,
            // NewOwnedMaterial devolvía null y el modelo se dibujaba MAGENTA (aunque la miniatura saliera perfecta).
            // Ahora usamos FindShaderByName, que además ESCANEA los shaders ya cargados en memoria.
            string[] cands = { "HDRP/Unlit", "Universal Render Pipeline/Unlit", "Unlit/Texture", "HDRP/Lit", "Sprites/Default" };
            foreach (var c in cands) { var s = FindShaderByName(c); if (s != null) { _unlitShader = s; return _unlitShader; } }
            // Último recurso 1: el shader del material Lit REAL del juego (el mismo que usan los plots del mod).
            try { var lit = Placement.PlacementManager.FallbackLit(); if (lit != null && lit.shader != null) { _unlitShader = lit.shader; return _unlitShader; } } catch { }
            // Último recurso 2: CUALQUIER shader cargado que sirva → nunca magenta.
            _unlitShader = AnyLoadedShader();
            return _unlitShader;
        }

        /// <summary>Cualquier shader cargado que sirva para dibujar (preferimos Unlit/Lit). Red de seguridad para
        /// que un material nunca quede sin shader (= magenta).</summary>
        private static Shader AnyLoadedShader()
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Shader>();
                if (all == null) return null;
                Shader anyOk = null;
                for (int i = 0; i < all.Length; i++)
                {
                    var s = all[i]; if (s == null) continue;
                    bool sup = false; try { sup = s.isSupported; } catch { }
                    if (!sup) continue;
                    string n = null; try { n = s.name; } catch { }
                    if (n == null) continue;
                    if (n.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) return s;   // ideal
                    if (anyOk == null && n.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0) anyOk = s;
                }
                return anyOk;
            }
            catch { return null; }
        }
        private static void SetColorSafe(Material m, string p, Color c) { try { if (m.HasProperty(p)) m.SetColor(p, c); } catch { } }
        private static readonly string[] AlbedoSlots = { "_BaseColorMap", "_BaseMap", "_MainTex", "_AlbedoMap", "_Albedo", "_ColorMap", "_DiffuseMap", "_Diffuse", "_Tex", "_MainTexture" };
        private static void SetTexSafe(Material m, string p, Texture t) { try { if (m.HasTexture(p)) m.SetTexture(p, t); } catch { } }

        /// <summary>Material PROPIO Unlit con la textura horneada. Unlit → la textura SIEMPRE se ve (sin depender
        /// del setup de iluminación HDRP que dejaba todo negro). Si no hay textura, usa el color (no negro).</summary>
        private static Material NewOwnedMaterial(Color color, Texture2D albedo)
        {
            Material m = null;
            try
            {
                var sh = UnlitShader();
                if (sh == null)
                {
                    // NUNCA devolver null: un renderer con material null se dibuja MAGENTA. Clonamos el material
                    // Lit real del juego como último recurso (siempre tiene shader válido).
                    try { var lit = Placement.PlacementManager.FallbackLit(); if (lit != null) { var cm = new Material(lit); cm.hideFlags = HideFlags.HideAndDontSave; return cm; } } catch { }
                    ModEntry.LogErrorOnce("SceneModelStore.NoShader", new Exception("Sin shader disponible para el material propio (saldría magenta)."));
                    return null;
                }
                m = new Material(sh);
                m.hideFlags = HideFlags.HideAndDontSave;

                Color c = color; c.a = 1f;
                // Sin textura y color casi negro → gris visible (evita props negros por color base oscuro).
                if (albedo == null && c.maxColorComponent < 0.06f) c = new Color(0.72f, 0.72f, 0.72f, 1f);
                // Con textura, el color base multiplica: si es muy oscuro, blanquear para no apagar la textura.
                if (albedo != null && c.maxColorComponent < 0.35f) c = Color.white;

                try { m.color = c; } catch { }
                SetColorSafe(m, "_UnlitColor", c);
                SetColorSafe(m, "_BaseColor", c);
                SetColorSafe(m, "_Color", c);

                if (albedo != null)
                {
                    SetTexSafe(m, "_BaseMap", albedo);
                    SetTexSafe(m, "_UnlitColorMap", albedo);
                    SetTexSafe(m, "_BaseColorMap", albedo);
                    SetTexSafe(m, "_MainTex", albedo);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelStore.NewOwnedMaterial", ex); }
            return m;
        }
    }
}
