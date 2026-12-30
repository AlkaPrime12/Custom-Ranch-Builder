#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SlimeCorralSpawn.SceneBuilder
{
    // The DLL supplies IDs only. Paths, scene keys and transform indices are trusted
    // metadata from the matching game build, never instructions from a shared world.
    internal sealed class NativeSceneIndex
    {
        internal sealed class Source
        {
            internal string Id = "", Guid = "", ScenePath = "", Path = "", Indices = "", Fingerprint = "";
            internal float X, Y, Z;
            internal bool Prefab;
            internal bool Gadget => Prefab && Path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);

            internal float Distance(float x, float y, float z) =>
                Math.Max(Math.Abs(X - x), Math.Max(Math.Abs(Y - y), Math.Abs(Z - z)));
        }

        private readonly Dictionary<(string, string), List<Source>> _sources = new();
        private readonly Dictionary<(string, string), Source> _defaults = new();
        private readonly Dictionary<(string, string, string), Source> _exact = new();
        private readonly HashSet<string> _zones = new(StringComparer.Ordinal);
        internal bool ContainsZone(string zone) => _zones.Contains(zone);
        internal int Count => _sources.Count;
        internal IEnumerable<string> ZoneNames=>_zones;
        internal IEnumerable<(string Zone, string Key)> Entries => _defaults.Keys;

        internal static NativeSceneIndex Read(string catalogPath)
        {
            var index = new NativeSceneIndex();
            using var stream = typeof(NativeSceneIndex).Assembly.GetManifestResourceStream("CRB.NativeScenes")
                ?? throw new InvalidDataException("Falta el índice de escenas.");
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            string version = reader.ReadLine();
            // The offline packer can use the embedded build without a game installation.
            // The in-game loader always supplies the installed catalog.
            if (catalogPath != null)
            {
                using var catalog = File.OpenRead(catalogPath);
                using var sha = SHA256.Create();
                if (!string.Equals(version, Convert.ToHexString(sha.ComputeHash(catalog)), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("El índice de escenas no corresponde al catalog.bin instalado.");
            }

            string guid = "", scene = "";
            while (reader.ReadLine() is string line)
            {
                var parts = line.Split('\t');
                if (parts[0] == "scene")
                {
                    guid = parts[1];
                    scene = parts[2];
                    continue;
                }
                if (parts[0] == "prefab")
                {
                    var asset = new Source { Id = parts[1], Guid = parts[1], Path = parts[2],
                        Fingerprint = parts[1], X = 1, Y = 1, Z = 1, Prefab = true };
                    index._zones.Add(parts[3]);
                    index._defaults.Add((parts[3], parts[4]), asset);
                    index._exact.Add((parts[3], parts[4], asset.Id), asset);
                    continue;
                }
                index._zones.Add(parts[0]);
                var pair = (parts[0], parts[1]);
                if (!index._sources.TryGetValue(pair, out var variants))
                    index._sources.Add(pair, variants = new List<Source>());
                var item = new Source
                {
                    Id = guid + ":" + parts[2], Guid = guid, ScenePath = scene,
                    Path = parts[3], Indices = parts[4], Fingerprint = parts.Length > 8 ? parts[8] : "",
                    X = float.Parse(parts[5], CultureInfo.InvariantCulture),
                    Y = float.Parse(parts[6], CultureInfo.InvariantCulture),
                    Z = float.Parse(parts[7], CultureInfo.InvariantCulture)
                };
                // Alternative visuals get stable aliases below. Preserve the historical
                // default for old saves even when an alternative has the same scale.
                if (parts.Length > 9 && parts[9] == "variant")
                {
                    index._exact[(pair.Item1, pair.Item2, item.Id)] = item;
                    continue;
                }
                variants.Add(item);
                index._exact[(pair.Item1, pair.Item2, item.Id)] = item;
                if (!index._defaults.TryGetValue(pair, out var first) || item.Distance(1, 1, 1) < first.Distance(1, 1, 1))
                    index._defaults[pair] = item;
            }
            foreach (var pair in new List<KeyValuePair<(string, string, string), Source>>(index._exact))
            {
                var (zone, key, _) = pair.Key;
                var item = pair.Value;
                if (key == "Surface" && item.Path.Contains("/Water Scaler/Surface", StringComparison.Ordinal))
                {
                    const string pond = "WaterSurfacePond";
                    if (!index._defaults.TryGetValue((zone, pond), out var prior) ||
                        item.Distance(1, 1, 1) < prior.Distance(1, 1, 1))
                        index._defaults[(zone, pond)] = item;
                    index._exact[(zone, pond, item.Id)] = item;
                }
                if (item.Prefab || item.Fingerprint.Length < 8 ||
                    !index._defaults.TryGetValue((zone, key), out var first) || item.Fingerprint == first.Fingerprint) continue;
                string alias = key + " · " + item.Fingerprint.Substring(0, 8);
                if (!index._defaults.TryGetValue((zone, alias), out var alternative) ||
                    item.Distance(1, 1, 1) < alternative.Distance(1, 1, 1))
                    index._defaults[(zone, alias)] = item;
                index._exact[(zone, alias, item.Id)] = item;
            }
            return index;
        }

        // Shape is a placement parameter. Both the in-game builder and PackExpansion
        // resolve the material from the original vanilla surface.
        internal static string LiquidSourceKey(string key) => key switch
        {
            "WaterSurfacePond.Box" or "WaterSurfacePond.Cylinder" or "WaterSurfacePond.Sphere" => "WaterSurfacePond",
            "LavaPlane_Interactive.Box" or "LavaPlane_Interactive.Cylinder" or "LavaPlane_Interactive.Sphere" => "LavaPlane_Interactive",
            _ => key
        };

        internal Source Find(string zone, string key, string id = null, float[] scale = null, string path = null)
        {
            key = LiquidSourceKey(key);
            if (id != null) return _exact.GetValueOrDefault((zone, key, id));
            if (scale == null && path == null) return _defaults.GetValueOrDefault((zone, key));
            if (!_sources.TryGetValue((zone, key), out var variants)) return _defaults.GetValueOrDefault((zone, key));
            Source best = null;
            float distance = float.PositiveInfinity;
            foreach (var source in variants)
            {
                float delta = scale == null ? source.Distance(1, 1, 1) : source.Distance(scale[0], scale[1], scale[2]);
                if (delta < distance || (delta == distance && path == source.Path))
                {
                    distance = delta;
                    best = source;
                }
            }
            return best;
        }

        // Old maps store a multiplier relative to the original transform. Only read the
        // three scale values in the local header to identify that instance before export.
        internal static float[] ReadScale(string modelsDirectory, string zone, string key)
        {
            string file = zone + "__" + key;
            foreach (char c in Path.GetInvalidFileNameChars()) file = file.Replace(c, '_');
            string path = System.IO.Path.Combine(modelsDirectory, file + ".scsm");
            if (!File.Exists(path)) return null;
            try
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                if (reader.ReadInt32() != 0x53434D32 || reader.ReadInt32() is not (3 or 4) ||
                    reader.ReadString() != zone || reader.ReadString() != key) return null;
                reader.ReadString();
                var scale = new[] { reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() };
                return Array.TrueForAll(scale, float.IsFinite) ? scale : null;
            }
            catch (IOException) { return null; }
        }
    }
}
