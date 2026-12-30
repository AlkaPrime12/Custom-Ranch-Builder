using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.AreaMaps
{
    // Both the in-game creator and PackExpansion use this resolver and archive format.
    internal sealed class ExpansionArchive
    {
        private readonly NativeSceneIndex _index;
        private readonly string _models;
        private readonly Dictionary<(string, string), string> _defaults = new();

        internal ExpansionArchive(NativeSceneIndex index, string models)
        {
            _index = index;
            _models = models;
        }

        internal string Resolve(string zone, string key, string original)
        {
            if (zone == "zoneConsumables") return GrowerIds.For(key);
            if (_index == null) return original;
            if (original != null && _index.Find(zone, key, original) != null) return original;
            if (!_defaults.TryGetValue((zone, key), out string id))
            {
                var source = _index.Find(zone, key);
                if (source != null && !source.Prefab)
                {
                    var scale = NativeSceneIndex.ReadScale(_models, zone, key);
                    if (scale != null) source = _index.Find(zone, key, scale: scale) ?? source;
                }
                id = source?.Id;
                _defaults.Add((zone, key), id);
            }
            return id;
        }

        internal static (string Id, byte[] Bytes, int Resolved, int Total) Build(
            Stream input, NativeSceneIndex index, string models,
            string title = null, string author = null, string description = null, Action<JsonObject> updateManifest = null)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            var map = zip.GetEntry("map.json") ?? throw new InvalidDataException("Falta map.json.");
            if (map.Length > 32 * 1024 * 1024) throw new InvalidDataException("Manifiesto demasiado grande.");
            using var stream = map.Open();
            var manifest = JsonNode.Parse(stream).AsObject();
            updateManifest?.Invoke(manifest);
            string id = manifest["Id"]?.GetValue<string>();
            if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException("Identificador de mapa inválido.");
            if (title != null) manifest["Name"] = title;
            if (author != null) manifest["Author"] = author;
            if (description != null) manifest["Description"] = description;
            var pieces = manifest["Pieces"]?["SceneModels"]?.AsArray()
                ?? throw new InvalidDataException("Falta la lista de modelos.");
            var resolver = new ExpansionArchive(index, models);
            int resolved = 0;
            var missing = new HashSet<string>(StringComparer.Ordinal);
            foreach (var piece in pieces)
            {
                string zone = piece["Zone"].GetValue<string>();
                string key = piece["Key"].GetValue<string>();
                if (zone.StartsWith("zoneExpansion_", StringComparison.Ordinal) ||
                    (zone == "zoneSolids" && key is not ("solidBox" or "solidCylinder" or "solidSphere" or "gadgetPlacementFloor")))
                    throw new InvalidDataException($"La pieza editada {key} requiere geometría local. Volvé a usar la pieza original para compartir sin archivos de juego.");
                string native = resolver.Resolve(zone, key, piece["NativeId"]?.GetValue<string>());
                if (native == null)
                {
                    if (zone != "zoneSolids" && missing.Count < 6) missing.Add(zone + "/" + key);
                    continue;
                }
                piece["NativeId"] = native;
                resolved++;
            }
            if (missing.Count > 0)
                throw new InvalidDataException("No se puede compartir sin archivos locales. Faltan referencias nativas para " +
                    string.Join(", ", missing) + ". Sustituí esas piezas o excluilas de la selección.");
            using var output = new MemoryStream();
            using (var result = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var destination = CreateEntry(result, "map.json"))
                    JsonSerializer.Serialize(destination, manifest);
            }
            return (id, output.ToArray(), resolved, pieces.Count);
        }

        private static Stream CreateEntry(ZipArchive archive, string path)
        {
            var entry = archive.CreateEntry(path, CompressionLevel.SmallestSize);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            return entry.Open();
        }
    }
}
