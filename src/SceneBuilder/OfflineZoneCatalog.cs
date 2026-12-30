using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Lee TODAS las zonas desde los archivos del juego (StreamingAssets/aa/*.bundle)
    /// SIN estar en ellas y SIN LoadSceneAsync.
    ///
    /// Por qué hace falta: SR2 solo streamea la celda cercana; una zona grande nunca está
    /// completa en memoria aunque te teletransportes. Teleport + ForceLoad no alcanza.
    /// Acá se leen los nombres de contenedor UnityFS (metadatos) y se siembran en el catálogo.
    /// </summary>
    internal static class OfflineZoneCatalog
    {
        private const string PrefDone = "scs_offline_catalog_v3";
        private static bool _running;
        private static bool _started;
        private static string _aaRoot;
        private static readonly List<string> _bundleQueue = new List<string>();
        private static int _cursor;
        private static int _added;
        private static int _scanned;
        private static float _budget = 0.004f; // segundos/frame

        // bundle name substring → zone id del menú
        private static readonly (string hint, string zone)[] ZoneMap =
        {
            ("conservatory", "zoneConservatory"),
            ("labyrinth", "zoneLabyrinth"),
            ("sanctuary", "zoneSanctuary"),
            ("rumblinggorge", "zoneRumblingGorge"),
            ("rumbling", "zoneRumblingGorge"),
            ("luminousstrand", "zoneStarlightStrand"),
            ("luminous", "zoneStarlightStrand"),
            ("powderfall", "zonePowderfallBluffs"),
            ("empyrean", "zoneTheRainbowFields"),
            ("overgrown", "zoneTheRainbowFields"),
            ("magma", "zoneEmberValley"),
            ("ruins", "zoneLabyrinth"),
            ("tutorial", "zoneConservatory"),
            ("corescenes", "zoneConservatory"),
            ("proxies", "zoneProxies"),
        };

        private static readonly HashSet<string> Noise = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cube","blank","body","surface","emptymesh","mesh","quad","collider","trigger"
        };

        public static bool Running => _running;
        public static string Status
        {
            get
            {
                if (!_started) return "";
                if (_running) return $"Offline catalog {_cursor}/{_bundleQueue.Count} (+{_added})";
                return $"Offline catalog listo: +{_added} modelos ({_scanned} bundles)";
            }
        }

        /// <summary>Busca la carpeta aa del juego (junto al exe o vía Melon base).</summary>
        public static string FindAddressablesRoot()
        {
            if (!string.IsNullOrEmpty(_aaRoot) && Directory.Exists(_aaRoot)) return _aaRoot;
            try
            {
                // 1) Junto al ejecutable
                string data = Application.dataPath; // .../SlimeRancher2_Data
                string cand = Path.Combine(data, "StreamingAssets", "aa");
                if (Directory.Exists(cand)) { _aaRoot = cand; return _aaRoot; }

            }
            catch { }
            return null;
        }

        /// <summary>Arranca el barrido presupuestado de bundles. No congela; avanza en Tick.</summary>
        public static void BeginPrepareFull()
        {
            if (_running) return;
            string root = FindAddressablesRoot();
            if (string.IsNullOrEmpty(root))
            {
                ModEntry.LogInfo("[OfflineCatalog] no se encontró StreamingAssets/aa");
                return;
            }

            _bundleQueue.Clear();
            _cursor = 0; _added = 0; _scanned = 0;
            try
            {
                foreach (var f in Directory.EnumerateFiles(root, "*.bundle", SearchOption.AllDirectories))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    // Priorizar escenas/assets de zona; dejar isolation/duplicate al final.
                    if (n.Contains("scene") || n.Contains("zone") || n.Contains("conservatory")
                        || n.Contains("labyrinth") || n.Contains("sanctuary") || n.Contains("rumbling")
                        || n.Contains("luminous") || n.Contains("powder") || n.Contains("identifiable")
                        || n.Contains("assets_all") || n.Contains("duplicateasset"))
                        _bundleQueue.Insert(0, f);
                    else
                        _bundleQueue.Add(f);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("OfflineZoneCatalog.Enum", ex); }

            _running = true;
            _started = true;
            ModEntry.LogInfo($"[OfflineCatalog] prepare: {_bundleQueue.Count} bundles en {root}");
        }

        /// <summary>Siembra rápida desde .scidx + nombres de .scsm ya horneados (sin visitar zonas).</summary>
        public static void EnsureBootstrap()
        {
            if (_started) return;
            _started = true;
            CatalogIndex.EnsureLoaded();
            SeedFromBakedFileNames();
            // Auto-prepare bundles en background la primera vez (zonas nunca visitadas / sin bake).
            bool need = CatalogIndex.Count < 50;
            try { if (PlayerPrefs.GetInt(PrefDone, 0) == 0) need = true; } catch { }
            if (need) BeginPrepareFull();
        }

        /// <summary>
        /// Los .scsm ya tienen zone__key reales (cliffArch01/02, bonsáis, etc.).
        /// Sembrar el menú desde el disco, sin LoadScene ni teletransporte.
        /// </summary>
        public static void SeedFromBakedFileNames()
        {
            try
            {
                string models = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SlimeRancher2", "SlimeCorralSpawn", "scenebuilder_store", "models");
                if (!Directory.Exists(models)) return;
                int n = 0;
                foreach (var f in Directory.EnumerateFiles(models, "*.scsm"))
                {
                    string stem = Path.GetFileNameWithoutExtension(f);
                    int sep = stem.IndexOf("__", StringComparison.Ordinal);
                    if (sep <= 0) continue;
                    string zone = stem.Substring(0, sep);
                    string key = stem.Substring(sep + 2);
                    if (string.IsNullOrEmpty(key)) continue;
                    string cat = Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, SceneModelLibrary.Classify(key));
                    CatalogIndex.ObserveLive(zone, key, cat, 0, 0);
                    if (SceneModelLibrary.TryAddIndexEntry(zone, key, cat)) n++;
                }
                if (n > 0) ModEntry.LogInfo($"[OfflineCatalog] sembrados {n} modelos desde .scsm (sin visitar zonas).");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("OfflineZoneCatalog.SeedBaked", ex); }
        }

        public static void Tick()
        {
            if (!_running) return;
            float start = Time.realtimeSinceStartup;
            int ops = 0;
            while (_cursor < _bundleQueue.Count && ops < 2 && (Time.realtimeSinceStartup - start) < _budget)
            {
                string path = _bundleQueue[_cursor++];
                ops++;
                _scanned++;
                try { ScanBundle(path); }
                catch (Exception ex) { ModEntry.LogErrorOnce("OfflineZoneCatalog.Scan:" + Path.GetFileName(path), ex); }
            }
            if (_cursor >= _bundleQueue.Count)
            {
                _running = false;
                try { PlayerPrefs.SetInt(PrefDone, 1); PlayerPrefs.Save(); } catch { }
                try { CatalogIndex.SaveRuntime(); } catch { }
                ModEntry.LogInfo($"[OfflineCatalog] fin: escaneados={_scanned} añadidos={_added}. {CatalogIndex.CoverageReport()}");
            }
        }

        private static void ScanBundle(string path)
        {
            string zone = ZoneFromBundle(Path.GetFileName(path));
            // Leer SOLO la tabla de nombres (cabecera UnityFS + strings), no descomprimir assets.
            var names = UnityFsNameTable.ExtractContainerNames(path, maxNames: 800);
            if (names == null || names.Count == 0) return;

            for (int i = 0; i < names.Count; i++)
            {
                string raw = names[i];
                if (string.IsNullOrEmpty(raw)) continue;
                string key = CleanKey(raw);
                if (string.IsNullOrEmpty(key)) continue;
                if (Noise.Contains(key)) continue;
                if (IsNoiseKey(key)) continue;
                if (!LooksLikeProp(key)) continue;

                string cat = Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, SceneModelLibrary.Classify(key));
                string addr = AddressFromRaw(raw);
                CatalogIndex.ObserveLive(zone, key, cat, 0, 0, addr, addr);
                if (SceneModelLibrary.TryAddIndexEntry(zone, key, cat))
                    _added++;
            }
        }

        private static string ZoneFromBundle(string fileName)
        {
            string n = (fileName ?? "").ToLowerInvariant();
            for (int i = 0; i < ZoneMap.Length; i++)
                if (n.Contains(ZoneMap[i].hint)) return ZoneMap[i].zone;
            return "zoneFromBundle";
        }

        private static string AddressFromRaw(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string s = raw.Replace('\\', '/');
            int assets = s.IndexOf("Assets/", StringComparison.OrdinalIgnoreCase);
            if (assets >= 0) return s.Substring(assets);
            if (s.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase))
                return s;
            return null;
        }

        private static string CleanKey(string raw)
        {
            // "Assets/.../decoReefShells01.prefab" → decoReefShells01
            string s = raw.Replace('\\', '/');
            int slash = s.LastIndexOf('/');
            if (slash >= 0) s = s.Substring(slash + 1);
            int dot = s.LastIndexOf('.');
            if (dot > 0) s = s.Substring(0, dot);
            if (s.EndsWith("_LOD", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Trim();
        }

        private static bool IsNoiseKey(string key)
        {
            string s = key.ToLowerInvariant();
            return s.Contains("collider") || s.Contains("collision") || s.Contains("trigger")
                || s.Contains("volume") || s.Contains("occlusion") || s.Contains("occluder")
                || s.Contains("reflection") || s.Contains("probe") || s.Contains("spawner")
                || s.Contains("marker") || s.Contains("waypoint") || s.Contains("audio")
                || s.Contains("sound") || s.Contains("vfx") || s.Contains("particle")
                || s.Contains("blocker") || s.Contains("fakerig") || s.Contains("bone_");
        }

        private static bool LooksLikeProp(string key)
        {
            if (key.Length < 4) return false;
            string s = key.ToLowerInvariant();
            // Aceptar nombres tipicos SR2; rechazar GUIDs / hashes.
            if (s.Length == 32 && IsHex(s)) return false;
            return char.IsLetter(key[0]);
        }

        private static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!ok) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Lector mínimo UnityFS: localiza corridas ASCII de rutas/nombres de contenedor
    /// sin descomprimir bloques enteros (presupuesto bajo).
    /// </summary>
    internal static class UnityFsNameTable
    {
        public static List<string> ExtractContainerNames(string path, int maxNames)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;

            // Leer cabecera + primer tramo (hasta 4 MB): ahí suelen vivir path tables / container names.
            const int Cap = 4 * 1024 * 1024;
            byte[] buf;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int n = (int)Math.Min(Cap, fs.Length);
                    buf = new byte[n];
                    int read = 0;
                    while (read < n)
                    {
                        int r = fs.Read(buf, read, n - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    if (read < 8) return result;
                    // UnityFS magic
                    if (buf[0] != (byte)'U' || buf[1] != (byte)'n' || buf[2] != (byte)'i') return result;
                }
            }
            catch { return result; }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            while (i < buf.Length && result.Count < maxNames)
            {
                // Buscar ASCII printable runs
                if (buf[i] < 0x20 || buf[i] > 0x7e) { i++; continue; }
                int start = i;
                while (i < buf.Length && buf[i] >= 0x20 && buf[i] <= 0x7e) i++;
                int len = i - start;
                if (len < 4 || len > 180) continue;

                string s = Encoding.ASCII.GetString(buf, start, len);
                if (!UsefulName(s)) continue;
                if (!seen.Add(s)) continue;
                result.Add(s);
            }
            return result;
        }

        private static bool UsefulName(string s)
        {
            // Rutas de assets o nombres de prefab/mesh
            if (s.Contains("Assets/") || s.Contains("assets/")) return true;
            if (s.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase)) return true;
            // Nombre suelto tipo decoReefShells01
            if (s.Length >= 5 && s.Length <= 64 && char.IsLetter(s[0]))
            {
                bool hasDigitOrCamel = false;
                for (int i = 1; i < s.Length; i++)
                {
                    char c = s[i];
                    if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) return false;
                    if (char.IsDigit(c) || char.IsUpper(c)) hasDigitOrCamel = true;
                }
                return hasDigitOrCamel;
            }
            return false;
        }
    }
}
