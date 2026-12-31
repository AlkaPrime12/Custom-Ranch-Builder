using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Tabla de semillas de jardín, copiada UNA vez de un jardín del juego y guardada para siempre.
    /// Los plots custom clonan el prefab sin <c>Plantable[]</c> / dict, y CanAccept rebota la semilla.
    /// </summary>
    internal static class GardenPlantableStore
    {
        private class FileDto
        {
            public List<string> Ids { get; set; } = new List<string>();
            public List<string> Prefabs { get; set; } = new List<string>();
            public string FruitGroup { get; set; } = "";
        }

        private static readonly HashSet<string> _ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _prefabNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GameObject> _livePrefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private static string _fruitGroup;
        private static bool _loaded;
        private static bool _askedUnlock;
        private static float _nextNotify;
        private static Il2Cpp.IdentifiableTypeGroup _group;

        private static string PathFile => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "SlimeRancher2", "SlimeCorralSpawn", "garden_plantables.json");

        public static bool Ready
        {
            get { EnsureLoaded(); return _ids.Count > 0; }
        }

        public static int Count { get { EnsureLoaded(); return _ids.Count; } }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(PathFile)) return;
                var dto = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(PathFile));
                if (dto?.Ids == null) return;
                for (int i = 0; i < dto.Ids.Count; i++)
                    if (!string.IsNullOrEmpty(dto.Ids[i])) _ids.Add(dto.Ids[i]);
                if (dto.Prefabs != null)
                    for (int i = 0; i < dto.Prefabs.Count; i++)
                    {
                        var row = dto.Prefabs[i];
                        if (string.IsNullOrEmpty(row)) continue;
                        int eq = row.IndexOf('=');
                        if (eq <= 0) continue;
                        _prefabNames[row.Substring(0, eq)] = row.Substring(eq + 1);
                    }
                _fruitGroup = dto.FruitGroup;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenPlantableStore.Load", ex); }
        }

        private static void Save()
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(PathFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var dto = new FileDto { FruitGroup = _fruitGroup ?? "" };
                foreach (var id in _ids) dto.Ids.Add(id);
                dto.Ids.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in _prefabNames)
                    if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                        dto.Prefabs.Add(kv.Key + "=" + kv.Value);
                File.WriteAllText(PathFile, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenPlantableStore.Save", ex); }
        }

        internal static bool Harvest(Il2Cpp.GardenCatcher gc)
        {
            if (gc == null) return false;
            EnsureLoaded();
            int before = _ids.Count;
            try
            {
                var d = gc._plantableDict;
                if (d != null)
                {
                    foreach (var kv in d)
                    {
                        AddType(kv.Key);
                        try
                        {
                            var go = kv.Value;
                            string pk = TypeKey(kv.Key);
                            string pn = CleanGoName(go != null ? go.name : null);
                            if (!string.IsNullOrEmpty(pk) && !string.IsNullOrEmpty(pn))
                            {
                                _prefabNames[pk] = pn;
                                _livePrefabs[pk] = go;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            try
            {
                var pl = gc.Plantable;
                if (pl != null)
                    for (int i = 0; i < pl.Length; i++)
                        AddSlot(pl[i]);
            }
            catch { }
            try
            {
                var g = gc.FruitTypeGroup;
                if (g != null)
                {
                    _group = g;
                    string gk = TypeKey(g);
                    if (!string.IsNullOrEmpty(gk)) _fruitGroup = gk;
                    HarvestGroup(g);
                }
            }
            catch { }

            if (_ids.Count > before)
            {
                Save();
                return true;
            }
            return _ids.Count > 0 && before > 0;
        }

        internal static bool Apply(Il2Cpp.GardenCatcher gc)
        {
            if (gc == null) return false;
            EnsureLoaded();
            if (_ids.Count == 0) return false;

            bool any = false;
            try
            {
                var g = ResolveGroup();
                if (g != null)
                {
                    try { gc.FruitTypeGroup = g; any = true; } catch { }
                }
            }
            catch { }

            try
            {
                var dict = gc._plantableDict;
                if (dict == null)
                {
                    dict = new Il2CppSystem.Collections.Generic.Dictionary<Il2Cpp.IdentifiableType, GameObject>();
                    gc._plantableDict = dict;
                }
                foreach (var key in _ids)
                {
                    var id = ResolveType(key);
                    if (id == null) continue;
                    try { if (dict.ContainsKey(id) && dict[id] != null) { any = true; continue; } } catch { }
                    var prefab = ResolvePrefab(key);
                    if (prefab == null) continue;
                    try { dict[id] = prefab; any = true; } catch { }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenPlantableStore.ApplyDict", ex); }

            return any;
        }

        internal static bool Accepts(Il2Cpp.IdentifiableType id)
        {
            if (id == null) return false;
            EnsureLoaded();
            if (_ids.Count == 0) return false;
            string k = TypeKey(id);
            if (!string.IsNullOrEmpty(k) && _ids.Contains(k)) return true;
            try
            {
                var g = ResolveGroup();
                if (g != null && g.IsMember(id)) return true;
            }
            catch { }
            return false;
        }

        internal static void OnCustomGardenPlaced()
        {
            EnsureLoaded();
            bool copied = HarvestWorld();
            if (Ready)
            {
                if (!_askedUnlock || copied)
                    UI.PlotsMenuUI.Notify(Loc.T("garden_unlock_ok"));
                _askedUnlock = true;
                return;
            }
            AskUnlock(force: true);
        }

        internal static void AskUnlock(bool force = false)
        {
            EnsureLoaded();
            if (Ready) return;
            if (!force && Time.unscaledTime < _nextNotify) return;
            _nextNotify = Time.unscaledTime + 12f;
            _askedUnlock = true;
            UI.PlotsMenuUI.Notify(Loc.T("garden_unlock_need"));
        }

        internal static bool HarvestWorld()
        {
            bool got = false;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<Il2Cpp.GardenCatcher>();
                if (all == null) return Ready;
                for (int i = 0; i < all.Length; i++)
                {
                    var gc = all[i];
                    if (gc == null) continue;
                    bool ours = false;
                    try { ours = gc.Activator != null && Patches.GamePatches.IsOurLandPlot(gc.Activator); } catch { }
                    if (ours) continue;
                    if (Harvest(gc)) got = true;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenPlantableStore.HarvestWorld", ex); }
            return got;
        }

        private static void HarvestGroup(Il2Cpp.IdentifiableTypeGroup g)
        {
            if (g == null) return;
            try
            {
                var list = g.ImmediateMemberTypes;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        AddType(list[i]);
            }
            catch { }
            try
            {
                var list = g._memberTypes;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        AddType(list[i]);
            }
            catch { }
        }

        private static void AddSlot(object slot)
        {
            if (slot == null) return;
            try
            {
                var t = slot.GetType();
                Il2Cpp.IdentifiableType id = null;
                GameObject prefab = null;
                foreach (var name in new[] { "id", "Id", "identifiableType", "IdentifiableType", "crop", "ident" })
                {
                    var p = t.GetProperty(name);
                    if (p != null) { id = p.GetValue(slot) as Il2Cpp.IdentifiableType; if (id != null) break; }
                    var f = t.GetField(name);
                    if (f != null) { id = f.GetValue(slot) as Il2Cpp.IdentifiableType; if (id != null) break; }
                }
                foreach (var name in new[] { "prefab", "Prefab", "planted", "deluxe", "garden", "plantedPrefab" })
                {
                    var p = t.GetProperty(name);
                    if (p != null) { prefab = p.GetValue(slot) as GameObject; if (prefab != null) break; }
                    var f = t.GetField(name);
                    if (f != null) { prefab = f.GetValue(slot) as GameObject; if (prefab != null) break; }
                }
                AddType(id);
                string pk = TypeKey(id);
                string pn = CleanGoName(prefab != null ? prefab.name : null);
                if (!string.IsNullOrEmpty(pk) && !string.IsNullOrEmpty(pn))
                {
                    _prefabNames[pk] = pn;
                    _livePrefabs[pk] = prefab;
                }
            }
            catch { }
        }

        private static void AddType(Il2Cpp.IdentifiableType id)
        {
            string k = TypeKey(id);
            if (!string.IsNullOrEmpty(k)) _ids.Add(k);
        }

        private static string TypeKey(Il2Cpp.IdentifiableType id)
        {
            if (id == null) return null;
            try { var r = id.ReferenceId; if (!string.IsNullOrEmpty(r)) return r; } catch { }
            try { return id.name; } catch { return null; }
        }

        private static string TypeKey(Il2Cpp.IdentifiableTypeGroup g)
        {
            if (g == null) return null;
            try { var r = g.ReferenceId; if (!string.IsNullOrEmpty(r)) return r; } catch { }
            try { return g.name; } catch { return null; }
        }

        private static Il2Cpp.IdentifiableType ResolveType(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            try
            {
                var lookup = Il2Cpp.GameContext.Instance?.LookupDirector;
                if (lookup != null && lookup.TryFindIdentifiableTypeByReferenceId(key, out var type) && type != null)
                    return type;
            }
            catch { }
            try
            {
                var all = RanchItems.All();
                if (all != null)
                    foreach (var it in all)
                    {
                        if (it == null) continue;
                        if (string.Equals(TypeKey(it), key, StringComparison.OrdinalIgnoreCase)) return it;
                        try { if (string.Equals(it.name, key, StringComparison.OrdinalIgnoreCase)) return it; } catch { }
                    }
            }
            catch { }
            return null;
        }

        private static float nextGroupLookup;
        private static Il2Cpp.IdentifiableTypeGroup ResolveGroup()
        {
            if (_group != null) return _group;
            if (string.IsNullOrEmpty(_fruitGroup)) return null;
            if (Time.realtimeSinceStartup < nextGroupLookup) return null;
            nextGroupLookup = Time.realtimeSinceStartup + 3f;
            try
            {
                var group = Starlight.Prism.Lib.Groups.Find(_fruitGroup);
                if (group != null) return _group = group;
                var all = Starlight.Utils.LookupEUtil.allIdentifiableTypeGroups.Values;
                if (all != null)
                    foreach (var g in all)
                    {
                        if (g == null) continue;
                        if (string.Equals(TypeKey(g), _fruitGroup, StringComparison.OrdinalIgnoreCase))
                        { _group = g; return g; }
                        try
                        {
                            if (string.Equals(g.name, _fruitGroup, StringComparison.OrdinalIgnoreCase))
                            { _group = g; return g; }
                        }
                        catch { }
                    }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Garden.PrismGroup", ex); }
            // Older saves may use a reference ID before Prism has a named group.
            try
            {
                foreach (var group in Resources.FindObjectsOfTypeAll<Il2Cpp.IdentifiableTypeGroup>())
                    if (group != null && string.Equals(TypeKey(group), _fruitGroup, StringComparison.OrdinalIgnoreCase))
                        return _group = group;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Garden.LoadedGroup", ex); }
            return null;
        }

        private static string CleanGoName(string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            int idx = n.IndexOf(" (", StringComparison.Ordinal);
            if (idx > 0) n = n.Substring(0, idx);
            return n;
        }

        private static GameObject ResolvePrefab(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_livePrefabs.TryGetValue(key, out var live) && live != null) return live;
            if (!_prefabNames.TryGetValue(key, out var name) || string.IsNullOrEmpty(name)) return null;
            try
            {
                var all = Resources.FindObjectsOfTypeAll<GameObject>();
                if (all != null)
                    foreach (var go in all)
                    {
                        if (go == null) continue;
                        string n = CleanGoName(go.name);
                        if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                        {
                            _livePrefabs[key] = go;
                            return go;
                        }
                    }
            }
            catch { }
            return null;
        }
    }
}
