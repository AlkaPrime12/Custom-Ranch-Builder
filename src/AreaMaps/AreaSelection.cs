using System;
using System.Collections.Generic;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.AreaMaps
{
    // Use saved IDs so the prompt, atomic save and live removal all refer to the
    // same pieces, including objects that have not yet been streamed in.
    internal sealed class AreaSelection
    {
        internal readonly HashSet<string> Plots = new();
        internal readonly HashSet<string> Structures = new();
        internal readonly HashSet<string> Models = new();
        internal readonly HashSet<string> Spawners = new();
        internal readonly HashSet<string> Encounters = new();
        internal readonly HashSet<string> Strokes = new();
        internal readonly HashSet<string> Polygons = new();
        internal readonly HashSet<string> Zones = new();
        internal int Count => Plots.Count + Structures.Count + Models.Count + Spawners.Count + Strokes.Count + Polygons.Count + Encounters.Count;

        internal bool SameAs(AreaSelection other) =>
            Plots.SetEquals(other.Plots) && Structures.SetEquals(other.Structures) && Models.SetEquals(other.Models) &&
            Spawners.SetEquals(other.Spawners) && Encounters.SetEquals(other.Encounters) && Strokes.SetEquals(other.Strokes) && Polygons.SetEquals(other.Polygons) &&
            Zones.SetEquals(other.Zones);

        internal static AreaSelection InFootprint(ModSaveData save, float x, float z, float width, float depth)
        {
            bool Inside(float[] points)
            {
                if (points == null) return false;
                for (int i = 0; i + 2 < points.Length; i += 3)
                    if (Math.Abs(points[i] - x) <= width / 2f && Math.Abs(points[i + 2] - z) <= depth / 2f)
                        return true;
                return false;
            }
            return Select(save, (_, points) => Inside(points));
        }

        internal static AreaSelection ForInstallations(ModSaveData save, HashSet<string> zones)
        {
            var result = Select(save, (id, _) => zones.Contains(Owner(id)));
            result.Zones.UnionWith(zones);
            return result;
        }

        internal static AreaSelection BuildsOnly(ModSaveData save, string zoneId)
        {
            var result = ForInstallations(save, new HashSet<string>(StringComparer.Ordinal) { zoneId });
            // Keep the installation only if a plot remains. Spawners belong to the build.
            if (result.Plots.Count != 0) result.Zones.Clear();
            result.Plots.Clear();
            return result;
        }

        private static string Owner(string id)
        {
            if (id == null || !id.StartsWith("area_", StringComparison.Ordinal)) return null;
            int start = id.IndexOf('_', 5) + 1;
            int end = id.LastIndexOf('_');
            return start > 0 && end > start ? id.Substring(start, end - start) : null;
        }

        private static AreaSelection Select(ModSaveData save, Func<string, float[], bool> include)
        {
            var result = new AreaSelection();
            var remaining = new HashSet<string>();
            void Check(HashSet<string> selected, string id, float[] points)
            {
                if (string.IsNullOrEmpty(id)) return;
                string owner = Owner(id);
                if (include(id, points))
                {
                    selected.Add(id);
                    if (owner != null) result.Zones.Add(owner);
                }
                else if (owner != null) remaining.Add(owner);
            }
            foreach (var p in save.Plots) Check(result.Plots, p?.UniqueId, p?.Position);
            foreach (var p in save.Structures) Check(result.Structures, p?.UniqueId, p?.Position);
            foreach (var p in save.SceneModels) Check(result.Models, p?.UniqueId, p?.Position);
            foreach (var p in save.Spawners) Check(result.Spawners, p?.Id, p?.Position);
            foreach (var p in save.Encounters) Check(result.Encounters, p?.Id, p?.Position);
            foreach (var p in save.Strokes) Check(result.Strokes, p?.UniqueId, p?.Points);
            foreach (var p in save.Polygons) Check(result.Polygons, p?.UniqueId, p?.Verts);
            // A partial overlap must not orphan the rest of a neighboring map.
            result.Zones.ExceptWith(remaining);
            return result;
        }

        internal void RemoveFrom(ModSaveData data)
        {
            data.Plots.RemoveAll(p => Plots.Contains(p?.UniqueId));
            data.Structures.RemoveAll(p => Structures.Contains(p?.UniqueId));
            data.SceneModels.RemoveAll(p => Models.Contains(p?.UniqueId));
            data.Spawners.RemoveAll(p => Spawners.Contains(p?.Id));
            data.Encounters.RemoveAll(p => Encounters.Contains(p?.Id));
            const string groupsKey = SlimeCorralSpawn.Spawners.SpawnerManager.SceneGroupsKey;
            if (Spawners.Count > 0 && data.ExtraData != null &&
                data.ExtraData.TryGetValue(groupsKey, out var groups) &&
                groups.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var kept = new Dictionary<string, System.Text.Json.JsonElement>();
                foreach (var entry in groups.EnumerateObject())
                    if (!Spawners.Contains(entry.Name)) kept[entry.Name] = entry.Value;
                // CopyForAreaEdit shares extension data with the rollback snapshot.
                data.ExtraData = new(data.ExtraData);
                if (kept.Count == 0) data.ExtraData.Remove(groupsKey);
                else data.ExtraData[groupsKey] = System.Text.Json.JsonSerializer.SerializeToElement(kept);
            }
            data.Strokes.RemoveAll(p => Strokes.Contains(p?.UniqueId));
            data.Polygons.RemoveAll(p => Polygons.Contains(p?.UniqueId));
            data.AreaZones.RemoveAll(p => Zones.Contains(p?.Id));
        }
    }
}
