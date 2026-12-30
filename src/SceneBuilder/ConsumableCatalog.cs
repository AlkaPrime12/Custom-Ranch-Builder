using static SlimeCorralSpawn.SceneBuilder.GrowerIds;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class ConsumableCatalog
    {
        public const string ZoneId = "zoneConsumables";
        internal const string MenuZoneId = "consumables";
        internal const string NaturalCategory = "Recursos naturales";
        internal const string VegetableCategory = "Vegetales de suelo";

        private static AsyncOperationHandle<Il2Cpp.ResourceGrowerList> _listLoad;
        private static bool _listPending, _listPinned, _checkedLoadedLists;
        private static float _retryListAt;

        private static readonly Dictionary<string, CatalogIndex.Entry> Addresses = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GameObject> Prefabs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> LegacyKits = new(StringComparer.OrdinalIgnoreCase);
        private static bool _registered, _scanning;
        private static float _nextScan;

        public static bool IsConsumableZone(string zone) =>
            string.Equals(zone, ZoneId, StringComparison.OrdinalIgnoreCase);

        internal static void RegisterIndex()
        {
            if (_registered) return;
            foreach (var (key, address) in Vanilla)
            {
                Addresses.TryAdd(key, new CatalogIndex.Entry { Zone = ZoneId, Key = key, Address = address });
                SceneModelLibrary.TryAddIndexEntry(ZoneId, key, Category(key));
            }
            foreach (string key in DefinitionOnly)
                SceneModelLibrary.TryAddIndexEntry(ZoneId, key, Category(key));
            _registered = true;
        }

        internal static bool IsPortableNative(string key) => GrowerIds.For(key) != null;

        internal static bool IsKnown(string key) =>
            GrowerIds.IsNode(key) || Addresses.ContainsKey(key) || Prefabs.ContainsKey(key) || LegacyKits.ContainsKey(key) ||
            Array.Exists(DefinitionOnly, variant => string.Equals(variant, key, StringComparison.OrdinalIgnoreCase));

        private static void ReadDefinition(Il2Cpp.ResourceGrowerDefinition definition)
        {
            if (definition == null) return;
            var prefab = definition.Prefab;
            if (prefab != null && IsCropName(prefab.name))
                AddPrefab(prefab, definition.PrimaryResourceType, true);
        }

        private static bool ReadGrowerList(Il2Cpp.ResourceGrowerList list)
        {
            if (list == null || list.Count == 0) return false;
            for (int i = 0; i < list.Count; i++) ReadDefinition(list[i]);
            return true;
        }

        private static void LoadGrowerList()
        {
            if (_listPinned) return;
            if (_listPending)
            {
                if (!_listLoad.IsDone) return;
                _listPending = false;
                if (_listLoad.Status == AsyncOperationStatus.Succeeded && ReadGrowerList(_listLoad.Result))
                {
                    _listPinned = true;
                    ModEntry.LogInfo($"[Consumibles] Catálogo nativo retenido: {Prefabs.Count} prefabs de cultivo.");
                    return;
                }
                Addressables.Release(_listLoad);
                _retryListAt = Time.realtimeSinceStartup + 20f;
                return;
            }
            if (Time.realtimeSinceStartup < _retryListAt) return;
            if (!_checkedLoadedLists)
            {
                _checkedLoadedLists = true;
                foreach (var list in Resources.FindObjectsOfTypeAll<Il2Cpp.ResourceGrowerList>())
                    if (ReadGrowerList(list)) break;
            }
            // Conservar un handle propio aun cuando el juego ya tenía la lista cargada.
            _listLoad = Addressables.LoadAssetAsync<Il2Cpp.ResourceGrowerList>((Il2CppSystem.String)GrowerListAddress);
            _listPending = true;
        }

        private static bool _supplemented;
        internal static void SceneChanged()
        {
            _supplemented = false;
            _nextScan = Time.realtimeSinceStartup + 3f;
        }

        internal static void Tick()
        {
            NaturalNodes.Discover();
            RegisterIndex();
            if (_listPinned && _supplemented) return;
            var context = Il2Cpp.SceneContext.Instance;
            if (context == null || context.GameModel == null) return;
            // El Addressable termina independientemente del escaneo periódico de jardines.
            try { LoadGrowerList(); }
            catch (Exception ex)
            {
                _retryListAt = Time.realtimeSinceStartup + 20f;
                ModEntry.LogErrorOnce("ConsumableCatalog.LoadGrowers", ex);
            }
            if (_scanning || Time.realtimeSinceStartup < _nextScan) return;

            _scanning = true;
            _nextScan = Time.realtimeSinceStartup + 20f;
            try
            {
                // Los arrays de Resources son snapshots. Registrar entradas puede invalidar
                // el catálogo de la GUI, así que se hace desde Tick, fuera de su enumeración.
                if (!_listPinned) foreach (var definition in Resources.FindObjectsOfTypeAll<Il2Cpp.ResourceGrowerDefinition>())
                {
                    ReadDefinition(definition);
                }

                foreach (var garden in Resources.FindObjectsOfTypeAll<Il2Cpp.GardenCatcher>())
                {
                    if (garden == null) continue;
                    var slots = garden.Plantable;
                    if (slots == null) continue;
                    foreach (var slot in slots)
                    {
                        if (slot?.IdentType == null) continue;
                        AddPrefab(slot.PlantedPrefab, slot.IdentType, true);
                        AddPrefab(slot.DeluxePlantedPrefab, slot.IdentType, true);
                    }
                }
                _supplemented = _listPinned;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ConsumableCatalog.Scan", ex); }
            finally { _scanning = false; }
        }

        private static bool IsCropName(string key) =>
            !string.IsNullOrEmpty(key) &&
            (key.StartsWith("tree", StringComparison.OrdinalIgnoreCase) ||
             key.StartsWith("patch", StringComparison.OrdinalIgnoreCase));

        private static void AddPrefab(GameObject prefab, Il2Cpp.IdentifiableType crop, bool isFood)
        {
            if (!isFood || prefab == null || prefab.scene.IsValid() || crop == null ||
                prefab.GetComponentInChildren<Il2Cpp.SpawnResource>(true) == null)
                return;

            string key = prefab.name;
            Prefabs[key] = prefab;
            SceneModelLibrary.TryAddIndexEntry(ZoneId, key, Category(key));
            string legacyKey = "kit_" + crop.name;
            if (!LegacyKits.TryGetValue(legacyKey, out string existing) ||
                string.Compare(key, existing, StringComparison.OrdinalIgnoreCase) < 0)
                LegacyKits[legacyKey] = key;
        }

        internal static SceneModelInfo ResolveSaved(string key)
        {
            RegisterIndex();
            if (LegacyKits.TryGetValue(key, out string replacement))
                return new SceneModelInfo { Zone = ZoneId, Key = key, Category = Category(replacement), Count = 1 };
            if (GrowerIds.IsNode(key) || Addresses.ContainsKey(key))
                return new SceneModelInfo { Zone = ZoneId, Key = key, Category = Category(key), Count = 1 };
            return null;
        }

        internal static GameObject Source(string key, out string address)
        {
            address = null;
            if(GrowerIds.IsNode(key))return NaturalNodes.Preview(key);
            if (LegacyKits.TryGetValue(key, out string alias)) key = alias;
            if (Prefabs.TryGetValue(key, out var prefab) && prefab != null) return prefab;
            if (!Addresses.TryGetValue(key, out var entry)) return null;
            prefab = VerifiedPrefabCache.GetOrRequest(entry);
            address = VerifiedPrefabCache.LastKey;
            return prefab;
        }

        internal static string Category(string key) =>
            GrowerIds.IsNode(key)?NaturalCategory:key.StartsWith("tree", StringComparison.OrdinalIgnoreCase) ? "Arboles" : VegetableCategory;
    }
}
