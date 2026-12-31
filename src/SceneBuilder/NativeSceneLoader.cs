using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Source = SlimeCorralSpawn.SceneBuilder.NativeSceneIndex.Source;
using SceneHandle = UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<UnityEngine.ResourceManagement.ResourceProviders.SceneInstance>;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class NativeSceneLoader
    {
        private sealed class Batch
        {
            internal Source First;
            internal readonly Dictionary<string, Source> Requests = new();
            internal readonly Queue<Source> Pending = new();
            internal Dictionary<string, Transform> Roots;
            internal bool Retained, Initialized;
            internal bool PreviewOnly, Streamed;
            internal int Extra;
            internal float LastPreview;
            internal int Found;
            internal Queue<(Source Source, SceneModelInfo Info)> Save;
            internal readonly HashSet<int> ExistingScenes=new();
            internal SceneHandle Load;
            internal AsyncOperation Activation;
            internal SceneHandle Unload;
            internal bool Cancelled;
        }

        private static Task<NativeSceneIndex> _index;
        private static Exception _indexFailure;

        internal static NativeSceneIndex ExportIndex() =>
            _index?.GetAwaiter().GetResult() ?? throw new InvalidOperationException(
                "No se pudo cargar el índice de escenas. " + _indexFailure?.Message);
        private static readonly Dictionary<string, GameObject> Templates = new();
        private static readonly Dictionary<string, Batch> Batches = new();
        private static readonly Queue<Batch> Queue = new();
        private static readonly Dictionary<string, float> Retry = new();
        private static readonly List<AsyncOperationHandle> Dependencies = new();
        private static readonly HashSet<IntPtr> retainedOperations=new();
        private static float grassRetryAt;
        private static Batch _current;

        internal static void Initialize()
        {
            if (typeof(NativeSceneIndex).Assembly.GetManifestResourceInfo("CRB.NativeScenes") == null)
            {
                ModEntry.LogInfo("[NativeScenes] Using live scene discovery.");
                return;
            }
            string catalog = Path.Combine(MelonLoader.Utils.MelonEnvironment.UnityGameDataDirectory,
                "StreamingAssets", "aa", "catalog.bin");
            _index = Task.Run(() => NativeSceneIndex.Read(catalog));
        }

        internal static NativeSceneIndex Index => _index?.IsCompletedSuccessfully == true ? _index.Result : null;

        internal static string Identify(SceneModelInfo info, Vector3 scale)
        {
            if (ConsumableCatalog.IsConsumableZone(info.Zone)) return GrowerIds.For(info.Key);
            return Index?.Find(info.Zone, info.Key, scale: new[] { scale.x, scale.y, scale.z }, path: info.SamplePath)?.Id;
        }

        // Called by the normal retry queue. A scene is opened once for all pending
        // objects in that scene. Only the selected inactive templates survive it.
        internal static bool TrySource(string zone, string key, string id, out GameObject template, bool preview = false,bool streamed=false)
        {
            template = null;
            if (_index != null && !_index.IsCompleted) return true;
            var source = Index?.Find(zone, key, id);
            if (source == null && id != null) source = Index?.Find(zone, key);
            if (source == null || source.Prefab) return false;
            if (Templates.TryGetValue(source.Id, out template) && template != null) return true;
            if (Retry.TryGetValue(source.Id, out float when) && Time.realtimeSinceStartup < when) return false;
            if (!Batches.TryGetValue(source.Guid, out var batch))
            {
                batch = new Batch { First = source, PreviewOnly = preview, Streamed=streamed };
                Batches.Add(source.Guid, batch);
                Queue.Enqueue(batch);
            }
            if(!streamed)batch.Streamed=false;
            if (!preview) batch.PreviewOnly = false;
            else batch.LastPreview = Time.realtimeSinceStartup;
            if (batch.Requests.TryAdd(source.Id, source)) batch.Pending.Enqueue(source);
            return true;
        }

        // A click takes priority over the thumbnail and background save queues.
        // Never interrupt an additive load that is already activating.
        internal static void Prioritize(SceneModelInfo info)
        {
            var source = Index?.Find(info.Zone, info.Key);
            if (source == null) return;
            if (source.Prefab) { Prefab(source, info.Key); return; }
            if (!TrySource(info.Zone, info.Key, source.Id, out var ready) || ready != null ||
                !Batches.TryGetValue(source.Guid, out var batch)) return;
            if (batch.Pending.Count > 1)
            {
                var tail = batch.Pending.ToArray();
                batch.Pending.Clear();
                batch.Pending.Enqueue(source);
                foreach (var item in tail) if (item.Id != source.Id) batch.Pending.Enqueue(item);
            }
            if (_current == batch || Queue.Count < 2 || Queue.Peek() == batch) return;
            var queued = Queue.ToArray();
            Queue.Clear();
            Queue.Enqueue(batch);
            foreach (var other in queued) if (other != batch) Queue.Enqueue(other);
        }

        internal static GameObject Prefab(NativeSceneIndex.Source source, string key)
        {
            if (source.Gadget) return VerifiedPrefabCache.GetGadget(source);
            return VerifiedPrefabCache.GetOrRequest(new CatalogIndex.Entry
            {
                Key = key, Address = source.Guid, InternalId = source.Path, Resolvable = true
            });
        }

        internal static bool TryRetained(SceneModelInfo info, out GameObject go)
        {
            go = null;
            var source = Index?.Find(info.Zone, info.Key);
            return source != null && Templates.TryGetValue(source.Id, out go) && go != null;
        }

        internal static void RequestGrassPass()
        {
            if(Time.realtimeSinceStartup<grassRetryAt)return;
            var source = Index?.Find("zoneFields_Area1", "areaFieldsHill01");
            if (source == null) return;
            grassRetryAt=Time.realtimeSinceStartup+60f;
            if (Batches.TryGetValue(source.Guid, out var existing))
            {
                existing.PreviewOnly = false;
                existing.Streamed=false;
                return;
            }
            var batch = new Batch { First = source };
            Batches.Add(source.Guid, batch);
            Queue.Enqueue(batch);
        }

        private static readonly Queue<Batch> SaveScenes = new();
        private static readonly Queue<(Source Source, SceneModelInfo Info)> SavePrefabs = new();
        private static float _prefabDeadline;
        internal static int Total { get; private set; }
        internal static int Processed { get; private set; }
        internal static int Saved { get; private set; }
        internal static bool Saving => Processed < Total;
        internal static bool Streaming => _current?.Streamed == true;

        internal static void CancelSave()
        {
            SaveScenes.Clear();
            SavePrefabs.Clear();
            if (_current != null) _current.Save = null;
            Processed = Total = Saved = 0;
            _prefabDeadline = 0;
        }

        internal static void SaveCatalog(IEnumerable<SceneModelInfo> models)
        {
            CancelSave();
            SceneModelStore.Cache.Resume();
            var scenes = new Dictionary<string, Batch>();
            foreach (var info in models)
            {
                var source = Index?.Find(info.Zone, info.Key);
                if (source == null || SceneModelStore.HasBaked(info.Zone, info.Key)) continue;
                Total++;
                if (source.Prefab) { SavePrefabs.Enqueue((source, info)); continue; }
                if (!scenes.TryGetValue(source.Guid, out var batch))
                {
                    scenes[source.Guid] = batch = new Batch { First = source, Save = new() };
                    SaveScenes.Enqueue(batch);
                }
                batch.Save.Enqueue((source, info));
            }
            ModEntry.LogInfo($"[Caché] {Total} modelos nativos pendientes en el disco local.");
        }

        private static void Store(SceneModelInfo info, GameObject obj)
        {
            Processed++;
            if (obj == null) return;
            SceneModelStore.BakeToDiskOnly(info, obj, forExport: true);
            if (SceneModelStore.HasUsableBake(info.Zone, info.Key)) Saved++;
        }

        // One low-priority scene at a time. Keep only the saved files, never
        // thousands of extra instantiated templates. Placements take precedence.
        private static void StartCacheWork()
        {
            if (!Saving || SceneModelStore.Cache.Paused || SceneBuilderTool.HasGhost ||
                SceneBuilderManager.PendingSpawns > 0 || SceneModelStore.WorkPending > 0) return;
            if (SaveScenes.TryDequeue(out var batch))
            {
                Batches.Add(batch.First.Guid, batch);
                _current = batch;
                return;
            }
            if (!SavePrefabs.TryPeek(out var entry)) return;
            float now = Time.realtimeSinceStartup;
            if (_prefabDeadline == 0f) _prefabDeadline = now + 8f;
            var prefab = Prefab(entry.Source, entry.Info.Key);
            if (prefab == null && now < _prefabDeadline) return;
            SavePrefabs.Dequeue();
            _prefabDeadline = 0f;
            Store(entry.Info, prefab);
        }

        private static UnityEngine.ThreadPriority? previousPriority;
        private static void LowerPriority()
        {
            try
            {
                var value=Application.backgroundLoadingPriority;
                if(value==UnityEngine.ThreadPriority.Low)return;
                previousPriority=value;
                Application.backgroundLoadingPriority=UnityEngine.ThreadPriority.Low;
            }
            catch(Exception e){ModEntry.LogErrorOnce("NativeScenes.Priority",e);}
        }
        private static void RestorePriority()
        {
            if(previousPriority is not UnityEngine.ThreadPriority value)return;
            previousPriority=null;
            try
            {
                if(Application.backgroundLoadingPriority==UnityEngine.ThreadPriority.Low)
                    Application.backgroundLoadingPriority=value;
            }
            catch(Exception e){ModEntry.LogErrorOnce("NativeScenes.RestorePriority",e);}
        }

        private static int transitionFrame=-1, measuredFrame=-1;
        private static long elapsed;
        internal static long FrameCost => measuredFrame==Time.frameCount ? elapsed : 0;
        internal static bool HeavyFrame => transitionFrame==Time.frameCount ||
            FrameCost>=System.Diagnostics.Stopwatch.Frequency/800;

        internal static void Tick()
        {
            measuredFrame=Time.frameCount;
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            try { TickCore(); }
            finally { elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-start; }
        }

        // Join an already planned zone load after its floors. Never open a scene just for these props.
        internal static void JoinPending(Source source)
        {
            if(source==null || source.Prefab || !Batches.TryGetValue(source.Guid,out var batch) ||
                batch.Cancelled || batch.PreviewOnly || batch.Save!=null || batch.Unload!=null ||
                batch.Requests.ContainsKey(source.Id) || (Templates.TryGetValue(source.Id,out var t) && t!=null) ||
                (Retry.TryGetValue(source.Id,out float when) && Time.realtimeSinceStartup<when))return;
            if(batch.Extra>=16)return;
            batch.Extra++;
            batch.Requests.Add(source.Id,source);
            batch.Pending.Enqueue(source);
        }

        private static void TickCore()
        {
            if (_index?.IsFaulted == true)
            {
                ModEntry.LogErrorOnce("NativeScenes.Index", _index.Exception.GetBaseException());
                _indexFailure = _index.Exception.GetBaseException();
                _index = null;
            }
            if (_current == null)
            {
                if(Time.frameCount<=transitionFrame+1)return;
                if ((Queue.Count == 0 && !Saving) || SceneForceLoader.Running ||
                    (Time.timeScale == 0f && !CustomSlimes.ChartStartup.Active && (!CustomSlimes.RanchScreen.Browsing || Queue.Count==0)) ||
                    !Placement.RealPlotFactory.ContextReady()) return;
                if (Queue.Count == 0)
                {
                    try { StartCacheWork(); }
                    catch (Exception ex) { CancelSave(); ModEntry.LogErrorOnce("NativeScenes.Save", ex); }
                }
                else
                {
                    // Only discard queued, unstarted previews. A click, a placement or
                    // a save promotes the batch and must always complete.
                    while (Queue.TryDequeue(out var next))
                    {
                        if (next.PreviewOnly && ((!UI.PlotsMenuUI.IsVisible && !SceneBuilderTool.ToolOpen && !CustomSlimes.RanchScreen.Browsing) ||
                            Time.realtimeSinceStartup - next.LastPreview > .8f))
                        {
                            Batches.Remove(next.First.Guid);
                            continue;
                        }
                        if(next.Streamed && !SceneBuilderManager.StillNeeded(next.Requests.Keys))
                        {
                            Batches.Remove(next.First.Guid);
                            continue;
                        }
                        _current = next;
                        break;
                    }
                }
                if (_current == null) return;
            }
            var batch = _current;
            try
            {
                if (batch.Unload != null)
                {
                    if (batch.Unload.IsValid() && !batch.Unload.IsDone) return;
                    transitionFrame=Time.frameCount;
                    if (batch.Unload.IsValid()) Addressables.Release(batch.Unload);
                    _current = null;
                    return;
                }
                if (batch.Load == null)
                {
                    if (TryLoadedScene(batch.First, out var existing))
                    {
                        // Borrow a game-owned scene without changing its state or unloading it.
                        if (existing.isLoaded && !batch.Cancelled && !Collect(batch, existing)) return;
                        Finish(batch);
                        return;
                    }
                    var parameters = new LoadSceneParameters(LoadSceneMode.Additive)
                    {
                        localPhysicsMode = LocalPhysicsMode.Physics3D
                    };
                    LowerPriority();
                    for(int i=0;i<SceneManager.sceneCount;i++)batch.ExistingScenes.Add(SceneManager.GetSceneAt(i).handle);
                    batch.Load = Addressables.LoadSceneAsync((Il2CppSystem.String)batch.First.Guid, parameters, false, batch.PreviewOnly || batch.Save!=null ? 0 : 50);
                    ModEntry.LogInfo($"[NativeScenes] Cargando {batch.First.ScenePath} ({batch.Requests.Count} referencias, {(batch.Streamed?"mapa":batch.PreviewOnly?"miniatura":batch.Save!=null?"caché":"directa")})");
                    return;
                }
                if (!batch.Load.IsValid()) { Finish(batch); return; }
                if (!batch.Load.IsDone) return;
                RestorePriority();
                if (batch.Load.Status != AsyncOperationStatus.Succeeded)
                {
                    ModEntry.LogInfo($"[NativeScenes] Addressables falló al cargar {batch.First.ScenePath} ({batch.First.Guid})");
                    Finish(batch);
                    return;
                }
                // Unity requires activation even on cancellation to unblock the async queue.
                if (batch.Activation == null)
                {
                    transitionFrame=Time.frameCount;
                    batch.Activation = batch.Load.Result.ActivateAsync();
                    return;
                }
                if (!batch.Activation.isDone) return;
                var scene = batch.Load.Result.Scene;
                if (!batch.Cancelled && Matches(batch, scene))
                {
                    if (batch.Roots == null) { CacheRoots(batch,scene,true); return; }
                    if (transitionFrame==Time.frameCount) return;
                    if (!Collect(batch, scene)) return;
                }
                Finish(batch);
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("NativeScenes.Load:" + batch.First.ScenePath, ex);
                Finish(batch);
            }
        }

        internal static bool UnloadingTemporaryScene(string sceneName) =>
            _current?.Unload != null && string.Equals(sceneName,
                Path.GetFileNameWithoutExtension(_current.First.ScenePath), StringComparison.OrdinalIgnoreCase);

        internal static bool OnLoaded(string sceneName)
        {
            var batch = _current;
            if (batch?.Activation == null || batch.Unload != null || !batch.Load.IsValid()) return false;
            var scene = batch.Load.Result.Scene;
            if (!Matches(batch, scene) || scene.name != sceneName) return false;
            CacheRoots(batch,scene,true);
            return true;
        }

        // Unity 6's generated path lookup calls a missing ReadOnlySpan method in IL2CPP.
        // Enumerate handles instead. Never take ownership of a scene streamed by the game.
        private static bool TryLoadedScene(Source source, out Scene scene)
        {
            int count = SceneManager.sceneCount;
            for (int i = 0; i < count; i++)
            {
                scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && SameScene(source, scene)) return true;
            }
            scene = default;
            return false;
        }

        private static bool SameScene(Source source, Scene scene) =>
            string.Equals(scene.path, source.ScenePath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(scene.name, Path.GetFileNameWithoutExtension(source.ScenePath), StringComparison.OrdinalIgnoreCase);

        private static bool Matches(Batch batch, Scene scene) =>
            scene.IsValid() && scene.isLoaded && scene.handle != SceneManager.GetActiveScene().handle && !batch.ExistingScenes.Contains(scene.handle) &&
            SameScene(batch.First, scene);

        private static void CacheRoots(Batch batch, Scene scene, bool temporary)
        {
            if (batch.Roots!=null) return;
            if(temporary) transitionFrame=Time.frameCount;
            var roots=new Dictionary<string,Transform>(StringComparer.Ordinal);
            foreach (var root in scene.GetRootGameObjects())
            {
                if(root==null) continue;
                if(temporary && root.activeSelf && root.scene.handle==scene.handle &&
                   batch.Load!=null && batch.Load.IsValid() && batch.Load.Result.Scene.handle==scene.handle &&
                   Matches(batch,scene))root.SetActive(false);
                roots.TryAdd(root.name,root.transform);
            }
            batch.Roots=roots;
        }

        private static bool RetainDependencies(SceneHandle handle)
        {
            if (handle == null) return false;
            try
            {
                // The game can unload shared materials as soon as the last scene
                // handle is released. Retain its bundle dependencies, not the scene.
                var deps = new Il2CppSystem.Collections.Generic.List<AsyncOperationHandle>();
                handle.GetDependencies(deps);
                for (int i = 0; i < deps.Count; i++)
                {
                    var dependency = deps[i];
                    if (!dependency.IsValid()) return false;
                    var op=dependency.InternalOp.Pointer;
                    if(retainedOperations.Contains(op))continue;
                    Addressables.ResourceManager.Acquire(dependency);
                    Dependencies.Add(dependency);
                    retainedOperations.Add(op);
                }
                return deps.Count > 0;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("NativeScenes.Dependencies", ex);
                return false;
            }
        }

        private static bool Collect(Batch batch, Scene scene)
        {
            if (!batch.Initialized)
            {
                CacheRoots(batch,scene,false);
                batch.Initialized=true;
                if (batch.Save == null) batch.Retained = RetainDependencies(batch.Load);
                if (batch.Roots.TryGetValue("zoneFields_Area1", out var fields))
                    try { SurfaceGrass.Observe(fields); }
                    catch (Exception ex) { ModEntry.LogErrorOnce("SurfaceGrass.Source", ex); }
                return false;
            }
            if (batch.Save != null && batch.Pending.Count > 0 && !batch.Retained)
                batch.Retained = RetainDependencies(batch.Load);
            // Bound template construction independently of the placement budget.
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency /
                (Time.unscaledDeltaTime > .024f ? 3500 : CustomSlimes.ChartStartup.Active ? 950 : 1900);
            do
            {
                if (!batch.Pending.TryDequeue(out var source)) break;
                GameObject copy = null;
                try
                {
                    var node = Resolve(batch.Roots, source);
                    if (node == null || node.GetComponentInChildren<Renderer>(true) == null) continue;
                    if (source.Path.Contains("/Water Scaler/Surface", StringComparison.Ordinal))
                        SceneLiquids.ReadSource(node);
                    copy = UnityEngine.Object.Instantiate(node.gameObject, SceneModelLibrary.StagingRoot());
                    copy.SetActive(false);
                    SceneModelLibrary.StripClone(copy, forceLod0: false);
                    SceneModelLibrary.RestoreVisuals(copy, node.name);
                    SceneModelLibrary.ClearLightmaps(copy);
                    if (!batch.Retained) OwnedAssetCache.Adoptar(copy);
                    Templates[source.Id] = copy;
                    batch.Found++;
                    SceneBuilderManager.NativeReady(source.Id);
                }
                catch (Exception ex)
                {
                    if (copy != null) UnityEngine.Object.Destroy(copy);
                    ModEntry.LogErrorOnce("NativeScenes.Object:" + source.Id, ex);
                }
            } while (System.Diagnostics.Stopwatch.GetTimestamp() < deadline);
            if (batch.Pending.Count > 0) return false;
            if (batch.Save?.Count > 0)
            {
                if (Queue.Count > 0 || SceneBuilderTool.HasGhost)
                {
                    SaveScenes.Enqueue(new Batch { First = batch.First, Save = batch.Save });
                    batch.Save = null;
                }
                else
                {
                    var job = batch.Save.Dequeue();
                    var target = Resolve(batch.Roots, job.Source);
                    Store(job.Info, target == null ? null : target.gameObject);
                    if (batch.Save.Count > 0) return false;
                }
            }
            ModEntry.LogInfo($"[NativeScenes] {scene.name} {batch.Found}/{batch.Requests.Count}");
            return true;
        }

        private static Transform Resolve(Dictionary<string, Transform> roots, Source source)
        {
            string[] names = source.Path.Split('/');
            string[] indices = source.Indices.Split('.');
            if (!roots.TryGetValue(names[0], out var node) || indices.Length != names.Length - 1) return null;
            for (int i = 0; i < indices.Length; i++)
            {
                int index = int.Parse(indices[i]);
                var child = index < node.childCount ? node.GetChild(index) : null;
                if (child == null || child.name != names[i + 1]) child = node.Find(names[i + 1]);
                if (child == null) return null;
                node = child;
            }
            var scale = node.localScale;
            return source.Distance(scale.x, scale.y, scale.z) <= 0.0001f ? node : null;
        }

        private static void Finish(Batch batch)
        {
            RestorePriority();
            if (!batch.Cancelled)
            {
                Batches.Remove(batch.First.Guid);
                if (batch.Save != null) Processed += batch.Save.Count;
                int missing = 0;
                string example = null;
                foreach (var source in batch.Requests.Values)
                    if (!Templates.TryGetValue(source.Id, out var copy) || copy == null)
                    {
                        SceneBuilderManager.NativeReady(source.Id);
                        Retry[source.Id] = Time.realtimeSinceStartup + 30f;
                        example ??= source.Path;
                        missing++;
                    }
                if (missing > 0)
                    ModEntry.LogInfo($"[NativeScenes] {batch.First.ScenePath} · {missing} pendientes, por ejemplo {example}");
            }
            _current = null;
            try
            {
                if (batch.Load == null || !batch.Load.IsValid() || batch.Unload != null) return;
                if (batch.Load.Status == AsyncOperationStatus.Succeeded && Matches(batch, batch.Load.Result.Scene))
                {
                    transitionFrame=Time.frameCount;
                    batch.Unload = Addressables.UnloadSceneAsync(batch.Load, false);
                    _current = batch;
                }
                else Addressables.Release(batch.Load);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("NativeScenes.Unload", ex); }
        }

        internal static void Reset()
        {
            RestorePriority();
            CancelSave();
            if (_current != null) _current.Cancelled = true;
            Queue.Clear();
            Batches.Clear();
            Retry.Clear();
            foreach (var template in Templates.Values)
                if (template != null) UnityEngine.Object.Destroy(template);
            Templates.Clear();
            SceneModelLibrary.ForgetSolidTemplates();
            foreach (var dependency in Dependencies)
            {
                try { if (dependency.IsValid()) Addressables.Release(dependency); }
                catch (Exception ex) { ModEntry.LogErrorOnce("NativeScenes.Release", ex); }
            }
            Dependencies.Clear();
            retainedOperations.Clear();
            grassRetryAt=0;
        }
    }
}
