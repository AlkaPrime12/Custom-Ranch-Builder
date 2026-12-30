using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Índice compacto por build: metadatos/IDs sin contenido gráfico.
    /// Se genera offline (Tools/dump_catalog_index.py) y se completa en runtime por streaming.
    /// </summary>
    internal static class CatalogIndex
    {
        public sealed class Entry
        {
            public string Zone;
            public string Key;
            public string Category;
            public string Bundle;
            public string HierarchySig;
            public int MeshCount;
            public long VertCount;
            public string ExcludeReason; // null = seleccionable
            public bool Resolvable;
            public string Address;
            public string InternalId;
        }

        private static readonly Dictionary<string, Entry> _byZk = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<Entry>> _byZone = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;
        private static string _buildId = "";
        private static int _excluded;

        public static bool Loaded => _loaded;
        public static string BuildId => _buildId;
        public static int Count => _byZk.Count;
        public static int ExcludedCount => _excluded;

        public static string IndexPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SlimeRancher2", "SlimeCorralSpawn", "index");
                return Path.Combine(dir, "catalog_index.scidx");
            }
        }

        public static string BundledIndexPath
        {
            get
            {
                try
                {
                    string root = Path.GetDirectoryName(typeof(CatalogIndex).Assembly.Location) ?? "";
                    return Path.Combine(root, "catalog_index.scidx");
                }
                catch { return null; }
            }
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string path = BundledIndexPath;
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    ModEntry.LogInfo("[Index] sin catalog_index.scidx — el escaneo vivo + bake siguen funcionando.");
                else
                    LoadFile(path);
                LoadRuntime();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CatalogIndex.EnsureLoaded", ex); }
        }

        private static string RuntimePath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SlimeRancher2", "SlimeCorralSpawn", "index");
                return Path.Combine(dir, "catalog_runtime.tsv");
            }
        }

        private static void LoadRuntime()
        {
            try
            {
                string path = RuntimePath;
                if (!File.Exists(path)) return;
                int n = 0;
                foreach (var line in File.ReadLines(path))
                {
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 3) continue;
                    ObserveLive(parts[0], parts[1], parts.Length > 2 ? parts[2] : "Props", 0, 0,
                        parts.Length > 3 ? parts[3] : null, parts.Length > 4 ? parts[4] : null);
                    n++;
                }
                if (n > 0) ModEntry.LogInfo($"[Index] runtime +{n} direcciones persistidas.");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CatalogIndex.LoadRuntime", ex); }
        }

        public static void SaveRuntime()
        {
            try
            {
                EnsureLoaded();
                string path = RuntimePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                string tmp = path + ".tmp";
                using (var sw = new StreamWriter(tmp, false, Encoding.UTF8))
                {
                    sw.WriteLine("# zone\tkey\tcategory\taddress\tinternalId");
                    foreach (var e in _byZk.Values)
                    {
                        if (e == null || string.IsNullOrEmpty(e.Key)) continue;
                        if (string.IsNullOrEmpty(e.Address) && string.IsNullOrEmpty(e.InternalId)) continue;
                        sw.Write(e.Zone); sw.Write('\t');
                        sw.Write(e.Key); sw.Write('\t');
                        sw.Write(e.Category ?? "Props"); sw.Write('\t');
                        sw.Write(e.Address ?? ""); sw.Write('\t');
                        sw.WriteLine(e.InternalId ?? "");
                    }
                }
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CatalogIndex.SaveRuntime", ex); }
        }

        private static void LoadFile(string path)
        {
            using (var sr = new StreamReader(path, Encoding.UTF8))
            {
                string magic = sr.ReadLine();
                if (magic != "SCIDX2") return; // v1 contenía inferencias por nombre; no usar como claves.
                string catalog = Path.Combine(Application.streamingAssetsPath, "aa", "catalog.bin");
                if (!File.Exists(catalog)) return;
                using var input = File.OpenRead(catalog);
                using var hash = System.Security.Cryptography.SHA256.Create();
                string build = Convert.ToHexString(hash.ComputeHash(input)).ToLowerInvariant();
                if (sr.ReadLine() != "sha256=" + build) return;
                _buildId = build;

                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 7 || string.IsNullOrEmpty(parts[1])) continue;
                    string address = parts.Length > 6 ? parts[6] : "";
                    string internalId = parts.Length > 7 ? parts[7] : address;
                    if (string.IsNullOrEmpty(address) && string.IsNullOrEmpty(internalId)) continue;
                    var e = new Entry
                    {
                        Zone = parts[0],
                        Key = parts[1],
                        Category = parts.Length > 2 ? parts[2] : "Props",
                        Bundle = parts.Length > 3 ? parts[3] : "",
                        Resolvable = true,
                        HierarchySig = (parts.Length > 4 ? parts[4] : "") + ":" + (parts.Length > 5 ? parts[5] : ""),
                        Address = address,
                        InternalId = internalId,
                    };
                    string zk = e.Zone + "/" + e.Key;
                    _byZk[zk] = e;
                    if (!_byZone.TryGetValue(e.Zone, out var list))
                    { list = new List<Entry>(); _byZone[e.Zone] = list; }
                    list.Add(e);
                    if (!string.IsNullOrEmpty(e.ExcludeReason) || !e.Resolvable) _excluded++;
                }
            }
            ModEntry.LogInfo($"[Index] cargado build={_buildId} entradas={_byZk.Count} excluidas={_excluded} desde {path}");
        }

        /// <summary>Inyecta entradas del índice al catálogo vivo (sin necesidad de visitar la zona).</summary>
        public static int SeedCatalog(Action<string, string, string> addIfMissing)
        {
            EnsureLoaded();
            if (addIfMissing == null || _byZk.Count == 0) return 0;
            int n = 0;
            foreach (var e in _byZk.Values)
            {
                if (e == null || string.IsNullOrEmpty(e.Key)) continue;
                if (!string.IsNullOrEmpty(e.ExcludeReason)) continue;
                try
                {
                    addIfMissing(e.Zone, e.Key, string.IsNullOrEmpty(e.Category) ? "Props" : e.Category);
                    n++;
                }
                catch { }
            }
            return n;
        }

        public static Entry Find(string zone, string key)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return null;
            _byZk.TryGetValue(zone + "/" + key, out var e);
            return e;
        }

        public static IEnumerable<Entry> All()
        {
            EnsureLoaded();
            return _byZk.Values;
        }

        /// <summary>Completa el índice en runtime cuando el escaneo vivo encuentra un modelo nuevo.</summary>
        public static void ObserveLive(string zone, string key, string category, int meshes, long verts,
            string address = null, string internalId = null)
        {
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return;
            string zk = zone + "/" + key;
            if (_byZk.TryGetValue(zk, out var e) && e != null)
            {
                if (meshes > 0) e.MeshCount = meshes;
                if (verts > 0) e.VertCount = verts;
                e.Resolvable = true;
                e.ExcludeReason = null;
                if (string.IsNullOrEmpty(e.Address) && !string.IsNullOrEmpty(address)) e.Address = address;
                if (string.IsNullOrEmpty(e.InternalId) && !string.IsNullOrEmpty(internalId)) e.InternalId = internalId;
                return;
            }
            e = new Entry
            {
                Zone = zone, Key = key, Category = category ?? "Props",
                MeshCount = meshes, VertCount = verts, Resolvable = true,
                Address = address, InternalId = internalId
            };
            _byZk[zk] = e;
            if (!_byZone.TryGetValue(zone, out var list))
            { list = new List<Entry>(); _byZone[zone] = list; }
            list.Add(e);
        }

        /// <summary>Cualquier entrada del mismo key (sirve cuando el catálogo offline adivinó otra zona).</summary>
        public static Entry FindByKey(string key)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(key)) return null;
            Entry fallback = null;
            foreach (var e in _byZk.Values)
            {
                if (e == null || !string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(e.Address) || !string.IsNullOrEmpty(e.InternalId)) return e;
                if (fallback == null) fallback = e;
            }
            return fallback;
        }

        public static string CoverageReport()
        {
            EnsureLoaded();
            int ok = 0, bad = 0;
            foreach (var e in _byZk.Values)
            {
                if (e.Resolvable && string.IsNullOrEmpty(e.ExcludeReason)) ok++;
                else bad++;
            }
            return $"index: {_byZk.Count} (resolubles={ok}, excluidos={bad}, build={_buildId})";
        }
    }
}
