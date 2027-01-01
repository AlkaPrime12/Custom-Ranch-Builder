using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Mantiene las instancias recorridas en el mundo activo y retira las de otros mundos.
    /// </summary>
    internal static class PlacedCellStreamer
    {
        private const string PrefKey = "scs_placed_stream";
        private static int _on = -1;

        public static bool Enabled
        {
            get { if (_on < 0) { try { _on = PlayerPrefs.GetInt(PrefKey, 1); } catch { _on = 1; } } return _on != 0; }
            set
            {
                _on = value ? 1 : 0;
                SceneBuilderManager.RequestSpawnRebuild();
                try { PlayerPrefs.SetInt(PrefKey, _on); PlayerPrefs.Save(); } catch { }
            }
        }

        // Distancia (m) para hidratar / deshidratar (histéresis).
        // Stream expansion terrain well ahead of decoration. Keep its colliders once placed.
        private const float HydrateDist = 140f;
        private static Vector3 _lastRequest;

        private static readonly HashSet<string> _dehydrated = new HashSet<string>();
        private static readonly Queue<PlacedSceneModel> _work = new Queue<PlacedSceneModel>();
        private static Vector3 _player;
        private static bool _hasPlayer;
        private static int _probeFrame = -1;
        private static bool _probeFound;
        private static Vector3 _destination;
        private static float _destinationUntil;
        private static float _destinationRadius;
        private static float _nextRebuild = -999f;
        private static int _scanCursor, _scanEnd;
        private static int _phase = 2;
        private static float _phaseAt;

        internal static void ResumeRestoration()
        {
            if (_hasPlayer && !HasActiveDestination && !SaveData.RanchNetwork.AwaitingInitialState)
                TerrainLandingGuard.BeginArrival(_player);
            _phase = 1;
            _phaseAt = Time.realtimeSinceStartup + 1.5f;
            SceneBuilderManager.RequestSpawnRebuild();
        }

        internal static bool NearArrival(Vector3 position, bool terrain, float scale = 1f)
        {
            if (!TryAnchor(out var origin)) return false;
            float radius = RestorePolicy.Reach((int)PerformanceMode.Current, terrain, scale, 0);
            return FlatDistanceSquared(position, origin) <= radius * radius;
        }

        public static int DehydratedCount => _dehydrated.Count;

        public static void MarkDirty() => _nextRebuild = 0f;

        /// <summary>Precarga visuales alrededor de un punto (teleport / cambio de zona).</summary>
        public static void PreloadAround(Vector3 center, float radius = 140f, bool trimImmediately = true)
        {
            TerrainLandingGuard.BeginArrival(center);
            if (!Enabled) return;
            _destination = center;
            _destinationRadius = radius;
            _destinationUntil = Time.realtimeSinceStartup + 6f;
            // Never sweep all renderers on the teleport frame. Tick rechecks ownership before eviction.
            if (trimImmediately) MarkDirty();
            SceneBuilderManager.RequestSpawnRebuild();
        }

        private static float FlatDistanceSquared(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        internal static bool HasActiveDestination => _destinationUntil > 0 && _destinationUntil > Time.realtimeSinceStartup;

        internal static bool IsDestination(Vector3 pos) =>
            HasActiveDestination &&
            FlatDistanceSquared(pos, _destination) <= _destinationRadius * _destinationRadius;

        internal static bool IsWalkable(PlacedSceneModel p)
        {
            if (p == null) return false;
            if (p.WalkableTerrain.HasValue) return p.WalkableTerrain.Value;
            var info = SceneModelLibrary.FindExactModel(p.Zone, p.Key);
            bool walkable = SceneModelLibrary.IsWalkableTerrain(info, p.Key);
            if (info != null) p.WalkableTerrain = walkable;
            return walkable;
        }

        internal static float ArrivalDistanceSquared(Vector3 position, Vector3 current) =>
            FlatDistanceSquared(position, IsDestination(position) ? _destination : current);

        // Expansion records have stable area_scene_* ids. Local builds may have pivots
        // arbitrarily far from their visible meshes, so preserve their original rule.
        internal static float ExpansionReach(bool terrain,float scale)
        {
            if(!terrain)return 96f;
            return 205f+Math.Max(0f,Math.Abs(scale)-1f)*32f;
        }
        // Only the host simulates CRB spawners. Keep the nearby physics and
        // harvest sources alive when a guest goes through a portal on their own.
        private static bool NeededByPeer(PlacedSceneModel p) =>
            Spawners.SpawnerManager.NearPeer(p.Position, 174f, true) &&
            (ConsumableCatalog.IsConsumableZone(p.Zone) || IsWalkable(p) ||
             Spawners.SpawnerManager.NearPeer(p.Position, 88f, true));

        internal static bool ShouldHydrate(PlacedSceneModel p)
        {
            if (p == null) return false;
            if (!CustomSlimes.OceanWorlds.Allows(p.Position)) return NeededByPeer(p);
            if (IsDestination(p.Position) || CustomSlimes.WorldPortals.Previewing(p.Position) || NeededByPeer(p)) return true;
            int phase = CustomSlimes.ChartStartup.Active ? 0 : _phase;
            bool crop = ConsumableCatalog.IsConsumableZone(p.Zone);
            if (phase == 2 && (!Enabled || !crop)) return true;
            if (!TryAnchor(out Vector3 origin)) return false;
            float dist=FlatDistanceSquared(p.Position,origin);
            if (crop && phase != 0) return !Enabled || dist <= HydrateDist * HydrateDist;
            var scale = Math.Max(Math.Abs(p.ScaleMul.x), Math.Abs(p.ScaleMul.z));
            float radius = RestorePolicy.Reach((int)PerformanceMode.Current, !crop && IsWalkable(p), scale, phase);
            return dist <= radius * radius;
        }

        // Park only static builds. Keep their renderer, finish and collider registrations intact.
        static readonly Dictionary<PlacedSceneModel,int> parked=new();
        static readonly Queue<PlacedSceneModel> wake=new();
        static readonly Queue<(PlacedSceneModel model,int root)> parkedChecks=new();
        static float checkParked;
        static void WakeNearby(){
            if(parked.Count==0){wake.Clear();parkedChecks.Clear();return;}
            if(wake.Count==0 && Time.realtimeSinceStartup>=checkParked){
                int checks=Math.Min(24,parkedChecks.Count);
                for(int i=0;i<checks;i++){
                    var item=parkedChecks.Dequeue();
                    var piece=item.model;
                    if(!parked.TryGetValue(piece,out int current)||item.root!=current)continue;
                    if(piece.LiveInstanceId!=current||!piece.LinkedObject){parked.Remove(piece);continue;}
                    parkedChecks.Enqueue(item);
                    if(CustomSlimes.OceanWorlds.Allows(piece.Position)||NeededByPeer(piece))wake.Enqueue(piece);
                }
                checkParked=Time.realtimeSinceStartup+(parkedChecks.Count<=24?.25f:.03f);
            }
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/1200;
            for(int n=0;n<24 && (n==0||System.Diagnostics.Stopwatch.GetTimestamp()<until) && wake.TryDequeue(out var p);n++){
                if(!parked.TryGetValue(p,out var id))continue;
                if(p.LinkedObject && p.LiveInstanceId==id){
                    if(!CustomSlimes.OceanWorlds.Allows(p.Position) && !NeededByPeer(p))continue;
                    p.LinkedObject.SetActive(true);
                    SurfaceGrass.Track(p,true);
                }
                parked.Remove(p);
            }
        }
        internal static void PeerMoved(bool teleport)
        {
            // A normal step across a streaming cell doesn't change the active world.
            if (teleport) { DropDisallowed(); return; }
            checkParked=0;
            MarkDirty();
            if(SceneBuilderManager.Count>PlacedSceneRenderBudget.ResidentCount)
                SceneBuilderManager.RequestSpawnRebuild();
        }

        internal static void DropDisallowed()
        {
            wake.Clear();checkParked=0;
            var origin=CustomSlimes.OceanWorlds.PlayerPosition??_player;
            var floors=new List<PlacedSceneModel>();
            foreach(var p in parked.Keys)
                if(CustomSlimes.OceanWorlds.Allows(p.Position) && IsWalkable(p))floors.Add(p);
            floors.Sort((a,b)=>FlatDistanceSquared(a.Position,origin).CompareTo(FlatDistanceSquared(b.Position,origin)));
            foreach(var p in floors)wake.Enqueue(p);
            foreach(var p in parked.Keys)
                if(CustomSlimes.OceanWorlds.Allows(p.Position) && !IsWalkable(p))wake.Enqueue(p);
            WakeNearby();
            _work.Clear();
            foreach (var p in SceneBuilderManager.AllPlacedInternal())
                if (p != null && p.LiveInstanceId != 0 && !NeededByPeer(p) && !CustomSlimes.OceanWorlds.Allows(p.Position))
                    _work.Enqueue(p);
            MarkDirty();
            SceneBuilderManager.RequestSpawnRebuild();
        }

        private static bool TryAnchor(out Vector3 origin)
        {
            origin = _player;
            if (_hasPlayer) return true;
            int frame = Time.frameCount;
            if (_probeFrame == frame) return _probeFound;
            _probeFrame = frame;
            return _probeFound = ResolvePlayerPosition(out origin, requestRebuild: false);
        }

        private static bool ResolvePlayerPosition(out Vector3 pos, bool requestRebuild = true)
        {
            pos = _player;
            try
            {
                var player = Il2Cpp.SceneContext.Instance?.Player;
                if (player != null)
                {
                    pos = player.transform.position;
                    RememberPlayer(pos, requestRebuild);
                    return true;
                }
            }
            catch { }
            try
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go != null)
                {
                    pos = go.transform.position;
                    RememberPlayer(pos, requestRebuild);
                    return true;
                }
            }
            catch { }
            try
            {
                var cam = ModEntry.GetMainCamera();
                if (cam != null)
                {
                    pos = cam.transform.position;
                    if (!_hasPlayer) _player = pos;
                    return true;
                }
            }
            catch { }
            return _hasPlayer;
        }

        private static void RememberPlayer(Vector3 pos, bool requestRebuild)
        {
            bool moved = !_hasPlayer || FlatDistanceSquared(pos,_lastRequest)>=32f*32f;
            _hasPlayer = true;
            _player = pos;
            if(requestRebuild && moved && Enabled){
                _lastRequest=pos;
                if(SceneBuilderManager.Count>PlacedSceneRenderBudget.ResidentCount)SceneBuilderManager.RequestSpawnRebuild();
            }
        }

        public static void Tick()
        {
            try
            {
                if (_phase == 1 && !CustomSlimes.ChartStartup.Active && Time.timeScale > 0 &&
                    Time.realtimeSinceStartup >= _phaseAt && !SaveData.RanchNetwork.AwaitingInitialState &&
                    (SceneBuilderManager.PendingSpawns == 0 || Time.realtimeSinceStartup >= _phaseAt + 5f))
                {
                    _phase = 2;
                    SceneBuilderManager.RequestSpawnRebuild();
                }
                if (_destinationUntil > 0 && !HasActiveDestination)
                {
                    _destinationUntil = 0;
                    SceneBuilderManager.RequestSpawnRebuild();
                }
                WakeNearby();
                bool live = ResolvePlayerPosition(out var pos);
                var cam = ModEntry.GetMainCamera();
                PlacedSceneRenderBudget.Tick(cam != null ? cam.transform.position : pos);
                if (!Enabled) { DrainBudget(.00055f, 6); _scanEnd = 0; return; }
                if (!live || CustomSlimes.ChartStartup.Active) return;

                if (_scanCursor >= _scanEnd && _work.Count == 0 && Time.realtimeSinceStartup >= _nextRebuild)
                {
                    _nextRebuild = Time.realtimeSinceStartup + 1.2f;
                    _scanCursor = 0;
                    _scanEnd = PlacedSceneRenderBudget.ResidentCount;
                }
                // Residents can swap slots on removal. Recheck the live range on
                // each slice and pick up moved entries on the next pass.
                int end = Math.Min(Math.Min(_scanEnd, PlacedSceneRenderBudget.ResidentCount), _scanCursor + 32);
                while (_scanCursor < end)
                {
                    var p = PlacedSceneRenderBudget.ResidentAt(_scanCursor++);
                    if (p.LiveInstanceId != 0 && CanDehydrate(p)) _work.Enqueue(p);
                }
                if (_scanCursor >= PlacedSceneRenderBudget.ResidentCount) _scanEnd = 0;
                if (_work.Count != 0) DrainBudget(.00055f, 6);

            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlacedCellStreamer.Tick", ex); }
        }

        // Keep already loaded pieces resident on the active map. Only portals and
        // changes of world retire roots. The render budget handles distant props.
        private static bool CanDehydrate(PlacedSceneModel p) => !p.Editing && !parked.ContainsKey(p) &&
            !CustomSlimes.OceanWorlds.Allows(p.Position) && !NeededByPeer(p);

        private static void DrainBudget(float budgetSec, int maxOps)
        {
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(budgetSec * System.Diagnostics.Stopwatch.Frequency);
            int n = 0;
            while (_work.Count > 0 && n < maxOps && (n == 0 || System.Diagnostics.Stopwatch.GetTimestamp() < deadline))
            {
                var p = _work.Dequeue();
                n++;
                if (p.LinkedObject == null || !CanDehydrate(p)) continue;
                if(!p.Editing && p.LinkedObject.activeSelf && !ConsumableCatalog.IsConsumableZone(p.Zone)
                    && !NaturalNodes.IsNode(p.Zone,p.Key) && parked.Count<4096){
                    parked[p]=p.LiveInstanceId;
                    parkedChecks.Enqueue((p,p.LiveInstanceId));
                    SurfaceGrass.Track(p,false);
                    p.LinkedObject.SetActive(false);
                    continue;
                }
                UnityEngine.Object.Destroy(p.LinkedObject);
                p.LinkedObject = null;
                _dehydrated.Add(p.UniqueId);
            }
        }

        private const float HideCollideRenderDist = 220f;

        internal static bool HideSolid(float distance, bool hidden)
        {
            if (!Enabled || !_hasPlayer) return false;
            return hidden ? distance > HydrateDist * HydrateDist : distance >= HideCollideRenderDist * HideCollideRenderDist;
        }

        internal static void MarkResident(string id) => _dehydrated.Remove(id);

        public static void Clear()
        {
            TerrainLandingGuard.Clear();
            _dehydrated.Clear();parked.Clear();parkedChecks.Clear();wake.Clear();checkParked=0;
            _work.Clear();
            _hasPlayer = false;
            _probeFrame = -1;
            _probeFound = false;
            _phase = 2;
            _lastRequest = default;
            _destinationUntil = 0f;
            _nextRebuild = 0f;
            _scanCursor = _scanEnd = 0;
        }
    }
}
