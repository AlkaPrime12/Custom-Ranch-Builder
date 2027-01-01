using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class SceneCropHarvest
    {
        private const float NearbyDistance = 55f;
        private const int MaxBatch = 4;
        private static readonly List<Plant> Plants = new();
        private static readonly HashSet<int> Seen = new();
        private static float _nextTick;
        private static int remainingPlants, harvestBudget;
        private static int _cursor;
        private static readonly HashSet<string> Unsupported = new(StringComparer.Ordinal);

        private static bool MissingId(Exception ex, IdentifiableType type)
        {
            string id = type.ReferenceId;
            return (ex is KeyNotFoundException || ex is Il2CppInterop.Runtime.Il2CppException) &&
                ex.Message.Contains("KeyNotFoundException", StringComparison.Ordinal) &&
                ((!string.IsNullOrEmpty(id) && ex.Message.Contains("'" + id + "'", StringComparison.Ordinal)) ||
                 ex.Message.Contains("'IdentifiableType." + type.name + "'", StringComparison.Ordinal));
        }

        private static readonly Dictionary<IntPtr,float> retryTypes = new();
        private static IntPtr lastTable;

        private static IdentifiableType HarvestType(IdentifiableType raw, float now)
        {
            var table = GameContext.Instance?.AutoSaveDirector?._saveReferenceTranslation;
            if (table == null || raw == null) return null;
            if (lastTable != table.Pointer)
            {
                lastTable = table.Pointer;
                retryTypes.Clear();
                Unsupported.Clear();
            }
            var key = raw.Pointer;
            if (retryTypes.TryGetValue(key, out var retry) && now < retry) return null;
            retryTypes.Remove(key);
            var id = raw.ReferenceId;
            // A scene clone can have the same reference ID as the registered produce.
            if (Starlight.Prism.Lib.SaveRegistry.IsRegistered(raw) && table.GetPersistenceId(raw) >= 0)
                return raw;
            var registered = NaturalNodes.Resolve(id);
            if (registered != null && registered != raw && table.GetPersistenceId(registered) >= 0)
                return registered;

            retryTypes[key] = now + 10f;
            if (Unsupported.Add(id ?? raw.name))
                ModEntry.LogInfo($"[Crops] Waiting for a save ID for {raw.name}.");
            return null;
        }

        internal static bool SameResource(string a, string b) =>
            !string.IsNullOrWhiteSpace(a) && string.Equals(a,b,StringComparison.Ordinal);

        private sealed class Plant
        {
            internal GameObject Root;
            internal Transform Anchor;
            internal ResourceGrowerDefinition Definition;
            internal UnityEngine.Joint[] Joints;
            internal int Id, Branch;
            internal float WarmupAt = -1f, RetryAt;
            internal float RipenAt, DropAt;
            internal double NextHarvestHour = double.NaN;
        }

        // El prefab conserva sus ramas, parches y puntos de aparición. Su componente
        // define el alimento, pero en el editor no tiene un LandPlot nativo.
        internal static void Register(GameObject root)
        {
            // Only the builder's still-inactive clone. A disabled SpawnResource is picked up
            // and re-enabled by NetworkGarden when a player starts hosting later.
            if(root==null||root.activeSelf||!root.name.StartsWith("SCS_",StringComparison.Ordinal))
                throw new InvalidOperationException("Se esperaba un clon inactivo de cultivo.");
            int added = 0;
            var growers=root.GetComponentsInChildren<SpawnResource>(true);
            bool hasEnabled=false;
            foreach(var candidate in growers)
                if(candidate!=null && candidate.enabled && candidate.ResourceGrowerDefinition!=null &&
                   candidate.SpawnJoints is {Length:>0}){hasEnabled=true;break;}
            foreach (var grower in growers)
            {
                if(grower==null)continue;
                if(hasEnabled && !grower.enabled)
                {
                    UnityEngine.Object.DestroyImmediate(grower);
                    continue;
                }
                var definition=grower.ResourceGrowerDefinition;
                int id=grower.GetInstanceID();
                var points=grower.SpawnJoints;
                if(definition!=null&&points!=null&&points.Length>0&&Seen.Add(id)){
                    var joints=new UnityEngine.Joint[points.Length];
                    for(int i=0;i<points.Length;i++){
                        var joint=points[i];
                        if(joint!=null&&joint.transform.IsChildOf(root.transform))joints[i]=joint;
                    }
                    Plants.Add(new Plant{Root=root,Anchor=grower.transform,Definition=definition,Joints=joints,Id=id,Branch=added});
                    added++;
                }
                // No native LandPlot exists here. Preserve the joints and remove only the
                // uninitialized component before Awake, including dormant LOD variants.
                UnityEngine.Object.DestroyImmediate(grower);
            }
            if (added == 0) ModDiagnostics.Log($"[Cultivos] {root.name}: prefab sin un productor habilitado.");
        }

        // An editor plant has no LandPlot. RT synchronizes the actual ProduceModel
        // and its growth, while CRB identifies the branch for late joiners.
        internal static Dictionary<string,long[]> Remote=new();
        private static string Key(Plant p){
            var id=PlacedSceneRenderBudget.FindByRoot(p.Root)?.UniqueId;
            return string.IsNullOrEmpty(id)?null:id+"/"+p.Branch;
        }
        internal static Dictionary<string,long[]> Attached(){
            var result=new Dictionary<string,long[]>();
            foreach(var p in Plants){
                if(p.Root==null || p.Anchor==null || p.DropAt<=0)continue;
                var key=Key(p);
                if(key==null)continue;
                long[] ids=null;
                for(int i=0;i<p.Joints.Length;i++){
                    var joint=p.Joints[i];
                    var body=joint!=null?joint.connectedBody:null;
                    if(body==null)continue;
                    var model=body.GetComponentInParent<ResourceCycle>()?._model;
                    if(model==null)continue;
                    ids??=new long[p.Joints.Length];
                    ids[i]=model.actorId.Value;
                }
                if(ids!=null)result[key]=ids;
            }
            return result;
        }

        private static void FollowHost(GameModel game){
            if(Plants.Count==0 || game==null || game.expectingPush)return;
            int count=Math.Min(Plants.Count,24);
            while(count-->0){
                if(_cursor>=Plants.Count)_cursor=0;
                var p=Plants[_cursor++];
                if(p.Root==null || p.Anchor==null){
                    Plants.RemoveAt(--_cursor);Seen.Remove(p.Id);
                    if(Plants.Count==0)return;
                    continue;
                }
                if(!p.Anchor.gameObject.activeInHierarchy || p.Definition==null)continue;
                if(Remote.Count==0)continue;
                var key=Key(p);
                if(key==null || !Remote.TryGetValue(key,out var ids) || ids?.Length!=p.Joints.Length)continue;
                for(int i=0;i<ids.Length;i++){
                    var j=p.Joints[i];
                    if(ids[i]==0 || j==null || j.connectedBody!=null)continue;
                    if(!game.TryGetIdentifiableModel(new ActorId(ids[i]),out var actor))continue;
                    var model=actor?.TryCast<ProduceModel>();
                    if(model==null || model.ident==null)continue;
                    var primary=p.Definition.PrimaryResourceType;
                    if(primary==null || (model.ident!=primary && !SameResource(model.ident.ReferenceId,primary.ReferenceId)) ||
                        model.state is not (ResourceCycle.State.RIPE or ResourceCycle.State.UNRIPE))continue;
                    var go=model.GetGameObject();
                    if(go==null || Starlight.Networking.Multiplayer.Owns(go) ||
                        (go.transform.position-j.transform.TransformPoint(j.anchor)).sqrMagnitude>2.25f)continue;
                    var cycle=go.GetComponentInChildren<ResourceCycle>();
                    if(cycle==null || (cycle._joint!=null && cycle._joint.Joint!=null))continue;
                    var state=model.state;var progress=model.progressTime;var scale=go.transform.localScale;
                    try{cycle.Attach(j);}
                    finally{model.state=state;model.progressTime=progress;go.transform.localScale=scale;}
                }
            }
        }

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (Plants.Count == 0 || now < _nextTick) return;
            _nextTick = now + .5f;
            var context = SceneContext.Instance;
            if (context == null) return;
            var clock = context.TimeDirector;
            var model = context.GameModel;
            if(Starlight.Networking.Multiplayer.IsClient || SaveData.ModDataManager.IsGuest){FollowHost(model);return;}
            if(Time.timeScale<=0 || model==null || model.expectingPush)return;
            var player = context.Player;
            var registry = context.RegionRegistry;
            if (clock == null || model == null || player == null || registry == null) return;
            var playerPos = player.transform.position;
            float hour = clock.CurrHour();
            double gameHours = clock.CurrDay() * 24d + hour;

            if (remainingPlants <= 0 || harvestBudget <= 0)
            {
                remainingPlants=Plants.Count;
                harvestBudget=8;
            }
            // Distant or dormant plants still cost several Unity calls each.
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/3000;
            for (int scanned=0; scanned<32 && remainingPlants>0 && harvestBudget>0 && Plants.Count>0; scanned++)
            {
                if(scanned>0 && System.Diagnostics.Stopwatch.GetTimestamp()>=until)break;
                remainingPlants--;
                if (_cursor >= Plants.Count) _cursor = 0;
                var plant = Plants[_cursor];
                if (plant.Root == null || plant.Anchor == null)
                {
                    Seen.Remove(plant.Id);
                    Plants.RemoveAt(_cursor);
                    continue;
                }
                _cursor++;
                if (!plant.Root.activeInHierarchy) continue;
                if (plant.DropAt > 0 && now >= plant.RipenAt)
                {
                    bool drop = now >= plant.DropAt;
                    AdvanceFruit(plant, drop);
                    if (drop) { plant.DropAt = 0; SaveData.RanchNetwork.Changed(); }
                    else plant.RipenAt = plant.DropAt;
                }
                if (now < plant.RetryAt || plant.DropAt > 0) continue;
                Vector3 center = plant.Anchor.position;
                if ((playerPos - center).sqrMagnitude > NearbyDistance * NearbyDistance && !Spawners.SpawnerManager.NearPeer(center, NearbyDistance))
                {
                    plant.WarmupAt = -1f;
                    continue;
                }
                if (plant.WarmupAt < 0f) plant.WarmupAt = now + 3f;
                if (now < plant.WarmupAt || !HarvestClock.IsDue(gameHours, plant.NextHarvestHour)) continue;

                plant.RetryAt = now + 3f;
                harvestBudget--;
                try
                {
                    var definition = plant.Definition;
                    if (definition == null) continue;
                    var type = HarvestType(definition.PrimaryResourceType, now);
                    if (type==null) { plant.RetryAt = now + 10f; continue; }
                    var prefab = type.prefab;
                    if (prefab == null || prefab.GetComponent<Identifiable>() == null) continue;

                    bool first = double.IsNaN(plant.NextHarvestHour);
                    if (!first && !HarvestClock.InHours(hour, definition.SpawnStartTimeOfDay, definition.SpawnEndTimeOfDay))
                        continue;
                    var joints = plant.Joints;
                    int jointCount = joints == null ? 0 : joints.Length;
                    if (jointCount == 0) continue;
                    int configured = definition.MaxActiveSpawns;
                    int limit = Math.Min(MaxBatch, Math.Min(jointCount, configured > 0 ? configured : jointCount));
                    int occupied = CountOccupied(plant);
                    if (occupied >= limit)
                    {
                        // A restored full branch may have lost its pending drop timer.
                        // Resume the same fruits instead of scheduling another empty cycle.
                        plant.RipenAt=now+1;
                        plant.DropAt=now+12;
                        continue;
                    }

                    int made = PlantOnJoints(plant, type, clock, model, limit - occupied);
                    if (made > 0)
                    {
                        SaveData.RanchNetwork.Changed();
                        plant.RipenAt = now + 12f;
                        plant.DropAt = now + 24f;
                        plant.NextHarvestHour = HarvestClock.Next(gameHours, definition.MinSpawnIntervalGameHours, definition.MaxSpawnIntervalGameHours);
                        if (ModDiagnostics.Enabled)
                            ModEntry.LogInfo($"[Cultivos] {plant.Root.name}: {made} × {type.name} recolectables.");
                    }
                }
                catch (Exception ex)
                {
                    ModEntry.LogErrorOnce("SceneCropHarvest.Produce:" + plant.Root.name, ex);
                }
            }
            if (remainingPlants>0 && harvestBudget>0 && Plants.Count>0) _nextTick=now;
        }

        private static ResourceCycle.AdditionalRipeness _ripeness;
        private static ResourceCycle.DetachmentEvent _detached;

        // The editor has no garden model to initialize the produce. Register the actual
        // ProduceModel before materializing it, so the vacuum, clock and save share one ID.
        private static int PlantOnJoints(Plant grower, IdentifiableType type, TimeDirector clock,
            GameModel game, int want)
        {
            var group = SceneContext.Instance.RegionRegistry.CurrentSceneGroup;
            var joints = grower.Joints;
            if (group == null || joints == null || game._actorIdProvider == null) return 0;
            _ripeness ??= new Func<float>(() => 0f);
            _detached ??= new Action(() => { });
            int planted = 0;
            for (int i = 0; i < joints.Length && planted < want; i++)
            {
                var joint = joints[i];
                if (joint == null || !joint.gameObject.activeInHierarchy || joint.connectedBody != null) continue;
                bool network = Starlight.Networking.Multiplayer.IsActive;
                var position = joint.transform.TransformPoint(joint.anchor);
                ProduceModel produce = null;
                GameObject go = null;
                bool keep = false;
                try
                {
                    if (network)
                    {
                        go = Starlight.Utils.SpawnEUtil.SpawnActor(type, position, joint.transform.rotation);
                        produce = go?.GetComponent<IdentifiableActor>()?._model?.TryCast<ProduceModel>();
                        if (produce == null) continue;
                    }
                    else
                    {
                        var id = game._actorIdProvider.GetNewId();
                        produce = new ProduceModel(id, type, group, position, joint.transform.rotation);
                        game.RegisterIdentifiableModel(id, produce);
                        go = InstantiationHelpers.InstantiateActorFromModel(produce);
                    }
                    if (go == null) continue;
                    var cycle = go.GetComponentInChildren<ResourceCycle>(true);
                    if (cycle == null) continue;
                    cycle._timeDir = clock;
                    if (cycle._model == null) cycle.SetModel(produce);
                    cycle._body ??= go.GetComponentInChildren<Rigidbody>(true);
                    cycle._ident ??= go.GetComponentInChildren<Identifiable>(true);
                    if (cycle._model == null || cycle._body == null || cycle._ident == null) continue;
                    try { cycle.Attach(joint, _ripeness, _detached); }
                    catch (Exception ex) { ModEntry.LogErrorOnce("SceneCropHarvest.Joint:" + type.name, ex); }
                    if (joint.connectedBody != cycle._body)
                    {
                        // A branch without a usable anchor still yields a collectible.
                        cycle.ImmediatelyRipen(0f);
                        cycle.MakeEdible();
                        cycle._body.isKinematic = false;
                        cycle._body.useGravity = true;
                    }
                    keep = true;
                    planted++;
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("SceneCropHarvest.Plant:" + type.name, ex); }
                finally
                {
                    if (!keep)
                    {
                        if (network && go != null) Il2Cpp.Destroyer.DestroyActor(go,"CRB.Crop",true);
                        else {
                            if (go != null) UnityEngine.Object.Destroy(go);
                            if (produce != null && game.IsRegisteredIdentifiableModel(produce.actorId)) game.DestroyIdentifiableModel(produce);
                        }
                    }
                }
            }
            return planted;
        }

        private static void AdvanceFruit(Plant grower, bool drop)
        {
            var joints = grower.Joints;
            if (joints == null) return;
            foreach (var joint in joints)
            {
                try
                {
                    var body = joint != null ? joint.connectedBody : null;
                    if (body == null) continue;
                    var cycle = body.GetComponentInParent<ResourceCycle>() ?? body.GetComponentInChildren<ResourceCycle>(true);
                    if (cycle == null || cycle._model == null) continue;
                    if (!drop) cycle.ImmediatelyRipen(0f);
                    else
                    {
                        cycle.ImmediatelyRipen(0f);
                        cycle.DetachFromJoint();
                        cycle.MakeEdible();
                        if(joint.connectedBody==body)joint.connectedBody=null;
                        body.isKinematic=false;body.useGravity=true;body.WakeUp();
                    }
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("SceneCropHarvest.Advance", ex); }
            }
        }

        private static int CountOccupied(Plant grower)
        {
            int n = 0;
            try
            {
                var joints = grower.Joints;
                if (joints == null) return 0;
                for (int i = 0; i < joints.Length; i++)
                    try { if (joints[i] != null && joints[i].connectedBody != null) n++; } catch { }
            }
            catch { }
            return n;
        }

        /// <summary>
        /// Revisa modelos antiguos y verifica LemonFruit contra la tabla del guardado actual.
        /// </summary>
        internal static int PurgePoisonActors(GameModel game,
            Il2CppMonomiPark.SlimeRancher.ISaveReferenceTranslation table = null)
        {
            if (game == null) return 0;
            var kill = new List<IdentifiableModel>();
            try
            {
                var actors = game.identifiables;
                if (actors == null) return 0;
                var checkedLemons = new Dictionary<IntPtr, bool>();
                var it = actors.GetEnumerator();
                while (it.MoveNext())
                {
                    var item = it.Current.Value;
                    if (item == null) continue;
                    if (item.TryCast<ProduceModel>() == null)
                    {
                        if (IsPoisonActor(item.TryCast<ActorModel>())) kill.Add(item);
                        continue;
                    }
                    if (table == null) continue;
                    var type = item.ident;
                    if (type == null) continue;
                    if (!checkedLemons.TryGetValue(type.Pointer, out bool invalid))
                    {
                        if (type.ReferenceId == "IdentifiableType.LemonFruit" || type.name == "LemonFruit")
                        {
                            try { table.GetPersistenceId(type); }
                            catch (Exception ex) when (MissingId(ex, type)) { invalid = true; }
                        }
                        checkedLemons[type.Pointer] = invalid;
                    }
                    if (invalid) kill.Add(item);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneCropHarvest.PurgeScan", ex); }

            int n = 0;
            var seen = new HashSet<long>();
            for (int i = 0; i < kill.Count; i++)
            {
                var item = kill[i];
                if (item == null) continue;
                long ptr = 0;
                try { ptr = item.Pointer.ToInt64(); } catch { }
                if (ptr != 0 && !seen.Add(ptr)) continue;
                if (DestroyPoison(game, item)) n++;
            }
            if (n > 0) ModEntry.LogInfo($"[Cultivos] retirados {n} fruto(s) incompatibles con el guardado.");
            return n;
        }

        internal static bool IsPoisonActor(ActorModel actor)
        {
            if (actor == null || actor.TryCast<ProduceModel>() != null) return false;
            if (actor.TryCast<BasicActorModel>() == null) return false;
            IdentifiableType ident = null;
            try { ident = actor.ident; } catch { }
            return IsFruitIdent(ident);
        }

        private static bool DestroyPoison(GameModel game, IdentifiableModel model)
        {
            try
            {
                var actor = model.TryCast<ActorModel>();
                GameObject go = null;
                try { if (actor != null) go = actor.GetGameObject(); } catch { }
                if (go != null)
                {
                    try { Destroyer.DestroyActor(go, "CustomRanchBuilder.ProducePurge", true); }
                    catch { }
                }
                // Unity can defer destruction until the end of the frame. PullActors runs now.
                if (game.TryGetIdentifiableModel(model.actorId, out var registered) &&
                    registered != null && registered.Pointer == model.Pointer)
                    game.DestroyIdentifiableModel(model);
                return !game.IsRegisteredIdentifiableModel(model.actorId);
            }
            catch { return false; }
        }

        internal static bool IsFruitIdent(IdentifiableType ident)
        {
            if (ident == null) return false;
            string n = null;
            try { n = ident.name; } catch { }
            if (!string.IsNullOrEmpty(n) &&
                (n.IndexOf("Fruit", StringComparison.OrdinalIgnoreCase) >= 0
                 || n.IndexOf("Veggie", StringComparison.OrdinalIgnoreCase) >= 0
                 || n.IndexOf("Lemon", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            try
            {
                var prefab = ident.prefab;
                if (prefab == null) return false;
                return prefab.GetComponent<ResourceCycle>() != null
                    || prefab.GetComponentInChildren<ResourceCycle>(true) != null;
            }
            catch { return false; }
        }

        internal static void Reset()
        {
            Plants.Clear();Remote.Clear();
            Unsupported.Clear();
            retryTypes.Clear();
            lastTable = IntPtr.Zero;
            Seen.Clear();
            _cursor = 0;
            remainingPlants=harvestBudget=0;
            _nextTick = 0f;
            try
            {
                var gm = SceneContext.Instance != null ? SceneContext.Instance.GameModel : null;
                PurgePoisonActors(gm);
            }
            catch { }
        }
    }

    internal static class HarvestClock
    {
        internal static bool IsDue(double now, double next) => double.IsFinite(now) && (double.IsNaN(next) || now >= next);

        internal static double Next(double now, float minimum, float maximum)
        {
            if (!float.IsFinite(minimum) || minimum <= 0f) minimum = 18f;
            if (!float.IsFinite(maximum) || maximum < minimum) maximum = minimum;
            return now + (minimum + maximum) * 0.5d;
        }

        internal static bool InHours(float hour, float start, float end)
        {
            if (start == end) return true;
            if (start < end) return hour >= start && hour < end;
            return hour >= start || hour < end;
        }
    }
}
