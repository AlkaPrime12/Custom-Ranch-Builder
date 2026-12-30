using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using Locations = Il2CppSystem.Collections.Generic.IList<UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation>;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>One addressable handle per indexed prefab, retained for the lifetime of its manual clones.</summary>
    internal static class VerifiedPrefabCache
    {
        private sealed class Entry
        {
            public string Key;
            public CatalogIndex.Entry Info;
            public AsyncOperationHandle<Locations> Locating;
            public AsyncOperationHandle<GameObject> Loading;
            public AsyncOperationHandle<Il2Cpp.GadgetDefinition> Gadget;
            public GameObject Prefab;
            public bool OwnsTemplate;
            public float Deadline;
            public float LastAccess;
            public readonly List<GameObject> Consumers = new List<GameObject>();
        }

        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly Queue<Entry> Rotation = new Queue<Entry>();
        private static readonly Dictionary<string, float> Retry = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly HashSet<Entry> Pending = new HashSet<Entry>();
        private const int ConcurrentLoads = 16;
        internal static string LastKey { get; private set; }

        private static IEnumerable<string> LoadKeys(CatalogIndex.Entry info)
        {
            if (info == null) yield break;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string s)
            {
                if (string.IsNullOrWhiteSpace(s) || !seen.Add(s)) return;
            }
            Add(info.Address);
            Add(info.InternalId);
            if (seen.Count == 0) Add(info.Key);
            foreach (var k in seen) yield return k;
        }

        internal static GameObject GetGadget(NativeSceneIndex.Source source)
        {
            string key = source.Guid;
            LastKey = key;
            float now = Time.realtimeSinceStartup;
            if (Entries.TryGetValue(key, out var current))
            {
                current.LastAccess = now;
                return current.Prefab;
            }
            if (Pending.Count >= ConcurrentLoads || (Retry.TryGetValue(key, out float retry) && retry > now))
                return null;
            var entry = new Entry
            {
                Key = key, Deadline = now + 30f, LastAccess = now,
                Gadget = Addressables.LoadAssetAsync<Il2Cpp.GadgetDefinition>((Il2CppSystem.String)key)
            };
            Entries.Add(key, entry);
            Pending.Add(entry);
            Rotation.Enqueue(entry);
            return null;
        }

        internal static GameObject GetOrRequest(CatalogIndex.Entry info)
        {
            LastKey = null;
            float now = Time.realtimeSinceStartup;
            string firstMissing = null;
            foreach (var key in LoadKeys(info))
            {
                if (Entries.TryGetValue(key, out var current))
                {
                    current.LastAccess = now;
                    if (current.Prefab != null) { LastKey = key; return current.Prefab; }
                    return null;
                }
                if (firstMissing == null && !(Retry.TryGetValue(key, out float retry) && now < retry))
                    firstMissing = key;
            }
            if (string.IsNullOrEmpty(firstMissing) || Pending.Count >= ConcurrentLoads) return null;
            try
            {
                var entry = new Entry
                {
                    Key = firstMissing,
                    Info = info,
                    Locating = Addressables.LoadResourceLocationsAsync((Il2CppSystem.String)firstMissing, Il2CppType.Of<GameObject>()),
                    Deadline = now + 30f,
                    LastAccess = now
                };
                Entries.Add(firstMissing, entry);
                Pending.Add(entry);
                Rotation.Enqueue(entry);
            }
            catch (Exception ex) { Retry[firstMissing] = now + 12f; ModEntry.LogErrorOnce("Prefab.Location:" + firstMissing, ex); }
            return null;
        }

        /// <summary>Carga bloqueante para captura/export: espera el Addressable de un prefab no descubierto.</summary>
        internal static GameObject GetBlocking(CatalogIndex.Entry info)
        {
            var ready = GetOrRequest(info);
            if (ready != null) return ready;
            foreach (var key in LoadKeys(info))
            {
                if (!Entries.TryGetValue(key, out var entry))
                {
                    try
                    {
                        float now = Time.realtimeSinceStartup;
                        if (Retry.TryGetValue(key, out float retry) && now < retry) continue;
                        entry = new Entry
                        {
                            Key = key,
                            Info = info,
                            Locating = Addressables.LoadResourceLocationsAsync((Il2CppSystem.String)key, Il2CppType.Of<GameObject>()),
                            Deadline = now + 30f,
                            LastAccess = now
                        };
                        Entries[key] = entry;
                        Pending.Add(entry);
                        Rotation.Enqueue(entry);
                    }
                    catch (Exception ex) { Retry[key] = Time.realtimeSinceStartup + 12f; ModEntry.LogErrorOnce("Prefab.Block:" + key, ex); continue; }
                }
                try
                {
                    if (entry.Locating != null && entry.Locating.IsValid() && !entry.Locating.IsDone)
                        entry.Locating.WaitForCompletion();
                    Advance(entry, Time.realtimeSinceStartup);
                    if (entry.Loading != null && entry.Loading.IsValid() && !entry.Loading.IsDone)
                        entry.Loading.WaitForCompletion();
                    Advance(entry, Time.realtimeSinceStartup);
                    if (entry.Prefab != null) { LastKey = key; return entry.Prefab; }
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("Prefab.Wait:" + key, ex); }
            }
            return GetOrRequest(info);
        }

        internal static void Track(string address, GameObject clone)
        {
            if (!string.IsNullOrEmpty(address) && clone != null && Entries.TryGetValue(address, out var entry))
                entry.Consumers.Add(clone);
        }

        internal static void RetainForClone(GameObject source, GameObject copy)
        {
            foreach (var entry in Entries.Values)
            {
                if (!entry.Consumers.Contains(source)) continue;
                entry.Consumers.Add(copy);
                return;
            }
        }

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            int count = Math.Min(8, Rotation.Count);
            for (int i = 0; i < count; i++)
            {
                Entry entry = Rotation.Dequeue();
                bool keep = false;
                try { keep = Advance(entry, now); }
                catch (Exception ex) { ModEntry.LogErrorOnce("Prefab.Resolve:" + entry.Key, ex); }
                if (keep) Rotation.Enqueue(entry);
                else
                {
                    Pending.Remove(entry);
                    Entries.Remove(entry.Key);
                    if (entry.Prefab == null) Retry[entry.Key] = now + 30f;
                    Release(entry);
                }
            }
        }

        private static bool Advance(Entry entry, float now)
        {
            if (entry.Prefab != null)
            {
                for (int i = entry.Consumers.Count - 1; i >= 0; i--)
                    if (entry.Consumers[i] == null) entry.Consumers.RemoveAt(i);
                return entry.Consumers.Count > 0 || now - entry.LastAccess < 5f;
            }
            if (now > entry.Deadline) return false;
            if (entry.Gadget != null)
            {
                if (!entry.Gadget.IsValid()) return false;
                if (!entry.Gadget.IsDone) return true;
                if (entry.Gadget.Status != AsyncOperationStatus.Succeeded || entry.Gadget.Result == null) return false;
                var definition = entry.Gadget.Result;
                var original = definition.prefab;
                if (original == null && definition.VariantOf != null) original = definition.VariantOf.prefab;
                if (original == null) return false;
                // The editor never instantiates a working gadget or touches its save data.
                entry.Prefab = original;
                if (definition.IsVariant && definition.VariantMaterialOverride != null)
                {
                    var copy = UnityEngine.Object.Instantiate(original, SceneModelLibrary.StagingRoot());
                    copy.SetActive(false);
                    SceneModelLibrary.StripClone(copy, false);
                    foreach (var r in copy.GetComponentsInChildren<MeshRenderer>(true))
                        if (r != null && r.sharedMaterial != null && r.sharedMaterial.shader == definition.VariantMaterialOverride.shader)
                            r.sharedMaterial = definition.VariantMaterialOverride;
                    entry.Prefab = copy;
                    entry.OwnsTemplate = true;
                }
                Pending.Remove(entry);
                entry.LastAccess = now;
                return true;
            }
            if (entry.Locating != null && entry.Locating.IsValid())
            {
                if (!entry.Locating.IsDone) return true;
                var locations = entry.Locating.Result;
                var collection = locations?.TryCast<Il2CppSystem.Collections.Generic.ICollection<IResourceLocation>>();
                if (entry.Locating.Status != AsyncOperationStatus.Succeeded || collection == null || collection.Count < 1)
                    return false;
                IResourceLocation location = null;
                string want = entry.Info?.InternalId;
                int n = collection.Count;
                for (int i = 0; i < n; i++)
                {
                    var loc = locations[i];
                    if (loc == null) continue;
                    if (string.IsNullOrEmpty(want) ||
                        string.Equals(want, loc.InternalId, StringComparison.OrdinalIgnoreCase))
                    { location = loc; break; }
                    if (n == 1 && string.Equals(want, entry.Info.Key, StringComparison.Ordinal)) location = loc;
                }
                if (location == null) return false;
                entry.Loading = Addressables.LoadAssetAsync<GameObject>(location);
                Addressables.Release(entry.Locating);
                entry.Locating = null;
                return true;
            }
            if (entry.Loading == null || !entry.Loading.IsValid()) return false;
            if (!entry.Loading.IsDone) return true;
            if (entry.Loading.Status != AsyncOperationStatus.Succeeded || entry.Loading.Result == null) return false;
            entry.Prefab = entry.Loading.Result;
            entry.LastAccess = now;
            Pending.Remove(entry);
            return true;
        }

        private static void Release(Entry entry)
        {
            if (entry.Locating != null && entry.Locating.IsValid()) Addressables.Release(entry.Locating);
            if (entry.OwnsTemplate && entry.Prefab != null) UnityEngine.Object.Destroy(entry.Prefab);
            if (entry.Gadget != null && entry.Gadget.IsValid()) Addressables.Release(entry.Gadget);
            if (entry.Loading != null && entry.Loading.IsValid()) Addressables.Release(entry.Loading);
        }
    }
}
