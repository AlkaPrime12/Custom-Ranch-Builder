using System;
using System.Collections.Generic;
using System.Text.Json;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;
using UnityEngine;

namespace SlimeCorralSpawn.Spawners
{
    /// <summary>Un spawner COLOCADO por el jugador, con su configuración.</summary>
    public class PlacedSpawner
    {
        public string Id = Guid.NewGuid().ToString("N");
        public SpawnKind Kind = SpawnKind.Slime;
        public Vector3 Pos;
        /// <summary>Un spawner cargado espera su primer intervalo completo.</summary>
        public bool FromSave;

        public float IntervalSeconds = 180f;  // tiempo REAL en segundos (10 s … 30 min)
        public int MaxAlive = 6;              // máximo vivos en la zona del spawner
        public float Radius = 6f;             // radio donde aparecen
        public bool RespawnIfEmpty = true;    // si no queda ninguno, spawnear sin esperar el intervalo
        public bool Enabled = true;
        public List<string> Ids = new List<string>();   // referenceIds que puede spawnear (elige al azar)

        // Dirección e intensidad con la que salen disparados (la línea que se ve al colocarlo).
        public Vector3 LaunchDir = Vector3.forward;
        public float LaunchForce = 0f;
        public float Yaw;                               // rotación del spawner, en grados
        public bool Radiant;                            // spawnear la variante RADIANTE (solo slimes)
        public string LargoWith;                        // refId del slime con el que se mezcla (modo LARGO)

        // ── runtime (no se guarda) ──
        [NonSerialized] public float NextSpawn;
        [NonSerialized] internal string SceneGroupId;
        [NonSerialized] internal double LastGameHour = double.NaN;
        [NonSerialized] internal float NextCheck;
        [NonSerialized] internal float NearbySince = -1f;
        [NonSerialized] internal string LastFailure;
    }

    /// <summary>
    /// Motor de los spawners del mod: los guarda, los tickea y spawnea usando los PREFABS VANILLA del juego
    /// (IdentifiableType.prefab). No inventa criaturas ni copia lógica: instancia lo mismo que instancia el juego.
    /// </summary>
    internal static class SpawnerManager
    {
        /// <summary>Suelo DURO entre spawns de un mismo spawner. Es la red que impide que cualquier fallo futuro
        /// se convierta otra vez en un bucle de spawn por frame.</summary>
        private const float MinInterval = 3f;

        // ── VIGILANTE anti-desborde ──────────────────────────────────────────────────────────────────────
        // Segunda línea de defensa, independiente de la lógica de cada spawner: si en un minuto se crean más
        // criaturas de las que cualquier configuración razonable podría pedir, algo está mal → se apagan TODOS
        // los spawners y se avisa. Es preferible que dejen de producir a que vuelvan a inflar el save del juego
        // hasta dejarlo sin poder cargar.
        private const int MaxSpawnsPerMinute = 60;
        private static readonly List<float> _recentSpawns = new List<float>();
        public static bool TrippedByWatchdog { get; private set; }

        private static bool WatchdogAllows(float now)
        {
            for (int i = _recentSpawns.Count - 1; i >= 0; i--)
                if (now - _recentSpawns[i] >= 60f) _recentSpawns.RemoveAt(i);

            if (_recentSpawns.Count < MaxSpawnsPerMinute) { TrippedByWatchdog = false; return true; }

            // ★ PAUSA, NO APAGADO ★
            // Antes esto ponía Enabled=false en todos los spawners Y LO GUARDABA. Resultado: varios jugadores
            // reportaron que "los spawners dejan de funcionar después de un rato" — y no volvían ni recargando,
            // porque el apagado quedaba escrito en la partida. Ahora es una PAUSA temporal en memoria: se corta
            // el minuto en curso y se reanuda solo. La protección contra el desborde se mantiene igual.
            if (!TrippedByWatchdog)
            {
                TrippedByWatchdog = true;
                try { ModEntry.LogInfo($"[Spawner] ⚠ VIGILANTE: más de {MaxSpawnsPerMinute} criaturas en un minuto → pausa temporal (se reanuda solo)."); }
                catch { }
            }
            return false;
        }

        private static readonly List<PlacedSpawner> _spawners = new List<PlacedSpawner>();
        public static List<PlacedSpawner> All => _spawners;
        public static int Count => _spawners.Count;

        internal const float ActivationRange = 75f;
        private const float StreamGrace = 2f;
        private static SceneGroup _currentGroup;
        private static Vector3 _lastPlayerPos;
        private static float _stableAt;
        private static float _nextLoad;
        private static GameModel _gameModel;

        public static bool Add(PlacedSpawner s)
        {
            if (s == null || s.Ids.Count == 0 || !_loaded || !InLoadedSession()) return false;
            var group = Il2Cpp.SceneContext.Instance?.RegionRegistry?.CurrentSceneGroup;
            if (group == null) return false;
            if (_spawners.Exists(existing => string.Equals(existing.Id, s.Id, StringComparison.OrdinalIgnoreCase))) return false;
            s.SceneGroupId = GroupId(group);
            _spawners.Add(s);
            s.NextSpawn = Time.time + 1f;
            s.NearbySince = Time.time - StreamGrace;   // el jugador acaba de confirmar una superficie cargada
            Save();
            return true;
        }

        public static void Remove(PlacedSpawner s) => Remove(s, true);

        public static void Remove(PlacedSpawner s, bool persist)
        {
            if (s == null) return;
            // Al borrar el spawner NO matamos lo ya spawneado: son criaturas del juego que el jugador puede
            // haber movido/encorralado. Solo dejamos de producir.
            _spawners.Remove(s);
            if (persist) Save();
        }

        public static void Clear() { _spawners.Clear(); Save(); }

        // ─────────────────────────────── tick ───────────────────────────────

        private static bool _loaded;
        private static string _slot;

        internal static void Update()
        {
            var sc = Il2Cpp.SceneContext.Instance;
            var gm = sc?.GameModel;
            var player = sc?.Player;
            var group = sc?.RegionRegistry?.CurrentSceneGroup;
            if (sc == null || gm == null || player == null || !player.activeInHierarchy || group == null)
            {
                _currentGroup = null;
                return;
            }

            float now = Time.time;
            if (_gameModel != null && _gameModel.Pointer != gm.Pointer) Reset();
            if (!_loaded)
            {
                if (now < _nextLoad) return;
                _nextLoad = now + 1f;
                if (!LoadFromSave()) return;
                _gameModel = gm;
            }

            // SR2MP replicates actors spawned on the host.
            if(Starlight.Networking.Multiplayer.IsClient){_currentGroup=group;return;}
            if(now>=peerAt){
                peerAt=now+.25f;peers.Clear();
                if(Starlight.Networking.Multiplayer.IsActive)
                    foreach(var p in Starlight.Networking.Multiplayer.Players){
                        if(p.IsLocal)continue;
                        var go=p.Object;
                        if(go!=null&&go.activeInHierarchy)peers.Add(go.transform.position);
                    }
                // Update streaming on cell transitions, never rebuild for every position packet.
                bool changed = peers.Count != anchors.Count;
                for(int i=0;!changed && i<peers.Count;i++)
                    changed = (peers[i]-anchors[i]).sqrMagnitude >= 32f*32f;
                if(changed) {
                    anchors.Clear();anchors.AddRange(peers);
                    SceneBuilder.PlacedCellStreamer.DropDisallowed();
                }
            }
            var playerPos = player.transform.position;
            if (_currentGroup != group || (playerPos - _lastPlayerPos).sqrMagnitude > 25f * 25f)
            {
                // Incluye teleport dentro del mismo grupo. Da tiempo al registro y a las físicas de destino.
                _currentGroup = group;
                _stableAt = now + StreamGrace;
                foreach (var s in _spawners) s.NearbySince = -1f;
                foreach (var actor in _tracked)
                    if (!actor.Materialized) actor.Deadline = _stableAt + 10f;
            }
            _lastPlayerPos = playerPos;
            if (now < _stableAt || gm.expectingPush || SaveData.StartupTrace.Waiting(2.5f)) return;

            TickTrackedActors(gm, group, playerPos, now);
            TickRadiantKeep(now);
            if (_spawners.Count == 0) return;

            bool haveModels = false;
            string groupKey = null;
            for (int i = 0; i < _spawners.Count; i++)
            {
                var s = _spawners[i];
                if (!s.Enabled || s.Ids.Count == 0) continue;
                if (!IsNearby(playerPos, s.Pos) ||
                    (!string.IsNullOrEmpty(s.SceneGroupId) && s.SceneGroupId != (groupKey ??= GroupId(group))))
                {
                    s.NearbySince = -1f;
                    continue;
                }
                if (s.NearbySince < 0f) s.NearbySince = now;
                if (now < s.NearbySince + StreamGrace || now < s.NextCheck) continue;
                s.NextCheck = now + 1f;
                if (!WatchdogAllows(now)) continue;
                if (!s.RespawnIfEmpty && now < s.NextSpawn) continue;
                if (_tracked.Exists(t => t.Spawner == s && !t.Materialized)) continue;

                ResolveTypes(s, _products, _matchingTypes);
                if (_products.Count == 0)
                {
                    LogFailure(s, "sin tipos disponibles: " + string.Join(", ", s.Ids));
                    continue;
                }
                if (!haveModels)
                {
                    SnapshotActors(gm, group, playerPos);
                    haveModels = true;
                }
                int alive = CountModelsNear(s, group);
                if (alive >= s.MaxAlive)
                {
                    if (ModDiagnostics.Enabled) LogFailure(s, $"tope alcanzado: {alive}/{s.MaxAlive}");
                    continue;
                }
                bool emptyBoost = s.RespawnIfEmpty && alive == 0;
                if (now < s.NextSpawn && !emptyBoost) continue;
                s.NextSpawn = now + MinInterval;
                if (SpawnOne(s, gm, group, now))
                {
                    if (SaveData.StartupTrace.Active) SaveData.StartupTrace.Milestone("Generador "+s.Id);
                    // Let Unity finish materializing the actor before running another generator.
                    break;
                }
            }
            if (haveModels) NearbyActors.Clear();
        }

        // Reuse the same positions for every due spawner in this frame, including
        // models without GameObjects. Never hold a position snapshot across frames.
        private static readonly List<(ActorModel Model, Vector3 Position)> NearbyActors = new();
        private static void SnapshotActors(GameModel gm, SceneGroup group, Vector3 player)
        {
            NearbyActors.Clear();
            float maxRadius = 0f;
            foreach (var s in _spawners) maxRadius = Math.Max(maxRadius, s.Radius);
            float range = ActivationRange + maxRadius + 2f;
            _actorModels.Clear();
            gm.FillActorsList(_actorModels);
            int count = _actorModels.Count;
            for (int i = 0; i < count; i++)
            {
                var model = _actorModels[i];
                if (model == null || model.sceneGroup != group) continue;
                var pos = model.GetPos();
                float dx = pos.x - player.x, dz = pos.z - player.z;
                if (dx * dx + dz * dz <= range * range || NearPeer(pos,range,true)) NearbyActors.Add((model, pos));
            }
            _actorModels.Clear();
        }

        private static string GroupId(SceneGroup group) =>
            string.IsNullOrEmpty(group.ReferenceId) ? group.name : group.ReferenceId;

        private static bool IsInGroup(PlacedSpawner s, SceneGroup group) =>
            group != null && (string.IsNullOrEmpty(s.SceneGroupId) || s.SceneGroupId == GroupId(group));

        internal static bool IsInCurrentGroup(PlacedSpawner s) => IsInGroup(s, _currentGroup);

        private static float peerAt;
        private static readonly List<Vector3> peers=new(),anchors=new();
        internal static bool NearPeer(Vector3 pos,float range,bool flat=false){
            foreach(var peer in peers){var d=peer-pos;if(flat)d.y=0;if(d.sqrMagnitude<=range*range)return true;}
            return false;
        }
        private static bool IsNearby(Vector3 player, Vector3 pos) => (player - pos).sqrMagnitude <= ActivationRange * ActivationRange || NearPeer(pos,ActivationRange);

        private static readonly Il2CppSystem.Collections.Generic.List<ActorModel> _actorModels = new();
        private static readonly List<SpawnEntry> _products = new();
        private static readonly HashSet<string> _matchingTypes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _productIds = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<IntPtr> _countedModels = new();
        private static readonly HashSet<int> _countedCreatures = new();

        private static void ResolveTypes(PlacedSpawner s, List<SpawnEntry> products, HashSet<string> matching)
        {
            products.Clear();
            matching.Clear();
            _productIds.Clear();
            var partner = SpawnerCatalog.Find(s.LargoWith);
            foreach (var id in s.Ids)
            {
                var entry = SpawnerCatalog.Find(id);
                if (entry?.Type == null || entry.Kind != s.Kind) continue;
                matching.Add(entry.RefId);
                if (entry.Slime != null && partner?.Slime != null && entry.Type != partner.Type)
                    entry = SpawnerCatalog.LargoOf(entry.Slime, partner.Slime) ?? entry;
                matching.Add(entry.RefId);
                if (_productIds.Add(entry.RefId)) products.Add(entry);
            }
        }

        private static bool InCountRadius(PlacedSpawner s, Vector3 pos)
        {
            var offset = pos - s.Pos;
            float radius = s.Radius + 2f;  // margen de borde; incluye todo el disco de spawn sobre pendientes
            return offset.x * offset.x + offset.z * offset.z <= radius * radius && Mathf.Abs(offset.y) <= 7f;
        }

        private static int CountModelsNear(PlacedSpawner s, SceneGroup group)
        {
            // Una entrada del GameModel por ActorId, aun si el juego no cargó su GameObject.
            _countedModels.Clear();
            for (int i = 0; i < NearbyActors.Count && _countedModels.Count < s.MaxAlive; i++)
            {
                var (model, position) = NearbyActors[i];
                if (!InCountRadius(s, position)) continue;
                if (!_matchingTypes.Contains(SpawnerCatalog.Key(model.ident))) continue;
                var go = model.GetGameObject();
                if (go != null && go.GetComponentInParent<Il2Cpp.LandPlot>() != null) continue;
                _countedModels.Add(model.Pointer);
            }
            // Una creación diferida puede no estar en la lista nativa todavía. Reserva el lugar también
            // para otro spawner que se solapa, sin volver a contar el modelo si ya figura en la lista.
            foreach (var actor in _tracked)
            {
                if (_countedModels.Count >= s.MaxAlive) break;
                if (!actor.Materialized && actor.Model.sceneGroup == group &&
                    InCountRadius(s, actor.Position) && _matchingTypes.Contains(actor.Entry.RefId))
                    _countedModels.Add(actor.Model.Pointer);
            }
            return _countedModels.Count;
        }

        /// <summary>La lista de la UI muestra sólo criaturas ya visibles, no reservas del GameModel.</summary>
        public static int CountAliveReal(PlacedSpawner s)
        {
            if (s == null || !IsInCurrentGroup(s)) return 0;
            ResolveTypes(s, _products, _matchingTypes);
            _countedCreatures.Clear();
            float radius = s.Radius + 2f;
            var hits = Physics.OverlapBox(s.Pos, new Vector3(radius, 7f, radius), Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            if (hits == null) return 0;
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                if (col == null) continue;
                var id = col.GetComponentInParent<Il2Cpp.Identifiable>();
                if (id == null || !id.gameObject.activeInHierarchy || !InCountRadius(s, id.transform.position)) continue;
                if (id.GetComponentInParent<Il2Cpp.LandPlot>() != null) continue;
                if (_matchingTypes.Contains(SpawnerCatalog.Key(id.identType))) _countedCreatures.Add(id.GetInstanceID());
            }
            return _countedCreatures.Count;
        }

        /// <summary>Hora del juego ahora mismo, en horas absolutas, o <c>-1</c> si no hay reloj.</summary>
        private static double GameHoursNow()
        {
            try
            {
                var td = Il2Cpp.SceneContext.Instance != null ? Il2Cpp.SceneContext.Instance.TimeDirector : null;
                if (td == null) return -1.0;

                return (td.CurrDay() * 24.0) + td.CurrHour();
            }
            catch { return -1.0; }
        }

        internal const float MinIntervalSeconds = 10f;
        internal const float MaxIntervalSeconds = 1800f;

        internal static float ClampInterval(float seconds)
            => Mathf.Clamp(float.IsFinite(seconds) && seconds > 0f ? seconds : 180f, MinIntervalSeconds, MaxIntervalSeconds);

        internal static string FormatInterval(float seconds)
        {
            seconds = ClampInterval(seconds);
            return seconds < 90f ? $"{seconds:0} s" : $"{seconds / 60f:0.#} min";
        }

        /// <summary>Segundos reales que faltan para el próximo spawn, o -1 si no aplica.</summary>
        public static float SecondsUntilNext(PlacedSpawner s)
        {
            if (s == null || !IsInCurrentGroup(s) || s.NearbySince < 0f) return -1f;
            return Mathf.Max(0f, s.NextSpawn - Time.time);
        }

        internal static bool TrySurface(Ray ray, float distance, out Vector3 point)
        {
            point = default;
            var hits = Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null) return false;
            var player = Il2Cpp.SceneContext.Instance?.Player;
            float best = float.PositiveInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                var col = hit.collider;
                if (hit.distance >= best || hit.normal.y < 0.45f || !Placement.SurfaceContact.Surface(col) || !col.gameObject.scene.isLoaded) continue;
                if (col.GetComponentInParent<Il2Cpp.Identifiable>() != null) continue;
                if (player != null && col.transform.IsChildOf(player.transform)) continue;
                if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) continue;
                point = hit.point;
                best = hit.distance;
            }
            return !float.IsPositiveInfinity(best);
        }

        internal static class ExpansionRoute
        {
            internal static bool CheckGroundRoute(string id, float force, string species)
            {
                if (force > 0 || id?.StartsWith("area_spawner_", StringComparison.Ordinal) != true ||
                    string.IsNullOrEmpty(species)) return false;
                foreach (var key in AirborneOrSpecial)
                    if (species.Contains(key, StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            private static readonly string[] AirborneOrSpecial = { "Puddle", "Fire", "Flutter", "Phosphor", "Batty", "Dervish" };

            internal static bool WalkableStep(float normalY, float rise, float run) =>
                normalY >= .65f && Math.Abs(rise) <= .35f + run * .8f;
        }

        // A little more conservative than a slime jump. Only probe at spawn time.
        private static bool SupportedRoute(Vector3 from, Vector3 to, ref int budget)
        {
            float distance = new Vector2(to.x - from.x, to.z - from.z).magnitude;
            int steps = Math.Max(1, (int)Math.Ceiling(distance / 1.5f));
            if (steps > budget) return false;
            Vector3 previous = from;
            for (int i = 1; i <= steps; ++i)
            {
                budget--;
                var sample = Vector3.Lerp(from, to, (float)i / steps);
                if (!Physics.Raycast(sample + Vector3.up * 1.25f, Vector3.down, out var hit, 2.5f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    !Placement.SurfaceContact.Surface(hit.collider) ||
                    !ExpansionRoute.WalkableStep(hit.normal.y, hit.point.y - previous.y, distance / steps)) return false;
                var delta = hit.point - previous;
                if (delta.sqrMagnitude > .001f && Physics.Raycast(previous + Vector3.up * .6f, delta.normalized,
                        delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                previous = hit.point;
            }
            return Math.Abs(previous.y - to.y) < .15f &&
                !Physics.CheckSphere(to + Vector3.up * .6f, .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private static bool TrySpawnPosition(PlacedSpawner s, SpawnEntry entry, out Vector3 pos)
        {
            if (!entry.IsCustom && entry.Kind == SpawnKind.Slime && ExpansionRoute.CheckGroundRoute(s.Id, s.LaunchForce, entry.RefId))
            {
                if (!TrySurface(new Ray(s.Pos + Vector3.up, Vector3.down), 3f, out pos)) return false;
                int budget = 24;
                for (int i = 0; i < 4 && budget > 0; i++)
                {
                    float radius = Math.Min(s.Radius, 1.5f * budget) * (i < 2 ? 1f : .25f);
                    var offset = UnityEngine.Random.insideUnitCircle * radius;
                    var ray = new Ray(pos + new Vector3(offset.x, 3f, offset.y), Vector3.down);
                    if (!TrySurface(ray, 9f, out var target) || !SupportedRoute(pos, target, ref budget)) continue;
                    pos = target;
                    return true;
                }
                budget = 1;
                return SupportedRoute(pos, pos, ref budget);
            }
            for (int i = 0; i < 4; i++)
            {
                var off = UnityEngine.Random.insideUnitCircle * s.Radius;
                var start = s.Pos + new Vector3(off.x, 3f, off.y);
                if (TrySurface(new Ray(start, Vector3.down), 9f, out pos)) return true;
            }
            return TrySurface(new Ray(s.Pos + Vector3.up, Vector3.down), 3f, out pos);
        }

        private sealed class TrackedActor
        {
            internal ActorModel Model;
            internal PlacedSpawner Spawner;
            internal SpawnEntry Entry;
            internal Vector3 Position;
            internal Vector3 Velocity;
            internal bool Radiant;
            internal bool WasRegistered;
            internal bool Materialized;
            internal GameObject AnimatedObject;
            internal float CheckAnimationAt;
            internal bool TriedVisual;
            internal bool RemoveWhenRegistered;
            internal float Deadline;
        }

        private static readonly List<TrackedActor> _tracked = new();
        private static float _nextTrackedTick;

        private static bool SpawnOne(PlacedSpawner s, GameModel gm, SceneGroup group, float now)
        {
            var entry = _products[UnityEngine.Random.Range(0, _products.Count)];
            if (entry.IsCustom && !Starlight.Prism.Lib.SaveRegistry.IsRegistered(entry.Type))
            {
                LogFailure(s, $"Prism aún no registró '{entry.Display}' para guardado");
                return false;
            }
            if (!TrySpawnPosition(s, entry, out var pos))
            {
                LogFailure(s, "sin suelo cargado en el radio");
                return false;
            }
            pos += Vector3.up * 0.6f;
            try
            {
                var rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                // SR2MP.OnStarlightSpawnActor announces this overload once. Keep
                // a single native ID for the owner, replicated body and save.
                bool network = Starlight.Networking.Multiplayer.IsActive;
                if (network && !Starlight.Prism.Lib.SaveRegistry.IsRegistered(entry.Type)) {
                    LogFailure(s, $"sin ID de red para '{entry.RefId}'");
                    return false;
                }
                GameObject go = network
                    ? Starlight.Utils.SpawnEUtil.SpawnActor(entry.Type, pos, rot)
                    : null;
                var model = network
                    ? go?.GetComponent<Il2Cpp.IdentifiableActor>()?._model
                    : gm.InstantiateActorModel(entry.Type, group, pos, rot, true);
                if (model == null)
                {
                    LogFailure(s, $"la fábrica vanilla no aceptó '{entry.RefId}' en '{GroupId(group)}'");
                    return false;
                }
                var spawn = new TrackedActor
                {
                    Model = model,
                    Spawner = s,
                    Entry = entry,
                    Position = pos,
                    Velocity = (s.LaunchDir.normalized + Vector3.up * 0.35f) * s.LaunchForce,
                    Radiant = s.Radiant && entry.CanRadiant,
                    Deadline = now + 10f,
                };
                _tracked.Add(spawn);
                // Keep overlapping spawners aware of this new actor without refilling the world list.
                NearbyActors.Add((model, pos));
                _recentSpawns.Add(now);

                try { if (!network) go = Il2Cpp.InstantiationHelpers.InstantiateActorFromModel(model); }
                catch (Exception ex)
                {
                    LogFailure(s, $"InstantiateActorFromModel '{entry.RefId}' ({ex.GetType().Name}: {ex.Message})");
                }
                spawn.TriedVisual = go != null;
                if (go != null && go.activeInHierarchy)
                    FinishSpawn(spawn, go);
                return true;
            }
            catch (Exception ex)
            {
                LogFailure(s, $"falló fábrica para '{entry.RefId}' ({ex.GetType().Name}: {ex.Message})");
                return false;
            }
        }

        private static void TickTrackedActors(GameModel gm, SceneGroup group, Vector3 playerPos, float now)
        {
            if (now < _nextTrackedTick) return;
            _nextTrackedTick = now + 0.25f;
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                var spawn = _tracked[i];
                try
                {
                    if (!spawn.Materialized &&
                        (spawn.Model.sceneGroup != group || !IsNearby(playerPos, spawn.Position)))
                        spawn.Deadline = now + 10f;

                    if (!gm.TryGetIdentifiableModel(spawn.Model.actorId, out var registered) ||
                        registered == null || registered.Pointer != spawn.Model.Pointer)
                    {
                        // Si alguna vez estuvo registrado y ya no está, se aspiró o se retiró. Una creación
                        // recién aceptada que aún no figura necesita la misma ventana que su GameObject.
                        if (spawn.WasRegistered || now >= spawn.Deadline) _tracked.RemoveAt(i);
                        continue;
                    }
                    spawn.WasRegistered = true;
                    if (spawn.RemoveWhenRegistered)
                    {
                        RemoveVanilla(gm, spawn.Model);
                        _tracked.RemoveAt(i);
                        continue;
                    }
                    if (spawn.Materialized)
                    {
                        if(now>=spawn.CheckAnimationAt && spawn.Entry.Slime!=null){
                            spawn.CheckAnimationAt=now+1f;
                            var current=spawn.Model.GetGameObject();
                            if(current==null || !current.activeInHierarchy)spawn.AnimatedObject=null;
                            else if(current!=spawn.AnimatedObject || CustomSlimes.SpeciesRuntime.NeedsRepair(current)){
                                CustomSlimes.SpeciesRuntime.Schedule(current,true);
                                spawn.AnimatedObject=current;
                            }
                        }
                        continue;
                    }

                    var go = spawn.Model.GetGameObject();
                    if (go == null && !spawn.TriedVisual)
                    {
                        spawn.TriedVisual = true;
                        try { if (!Starlight.Networking.Multiplayer.IsActive) go = Il2Cpp.InstantiationHelpers.InstantiateActorFromModel(spawn.Model); }
                        catch (Exception ex)
                        {
                            LogFailure(spawn.Spawner, $"reintento visual '{spawn.Entry.RefId}' ({ex.GetType().Name})");
                        }
                    }
                    if (go != null && go.activeInHierarchy)
                    {
                        FinishSpawn(spawn, go);
                        continue;
                    }
                    if (now < spawn.Deadline) continue;

                    // Nunca soltar la reserva y reintentar dejando un ActorModel huérfano en el save.
                    gm.DestroyIdentifiableModel(spawn.Model);
                    LogFailure(spawn.Spawner, $"'{spawn.Entry.RefId}' no se materializó en 10 s; se retiró su modelo");
                    _tracked.RemoveAt(i);
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("SpawnerManager.TickTrackedActors", ex); }
            }
        }

        private static void FinishSpawn(TrackedActor spawn, GameObject go)
        {
            spawn.Materialized = true;
            spawn.AnimatedObject=go;
            spawn.TriedVisual = true;
            var s = spawn.Spawner;
            bool first = double.IsNaN(s.LastGameHour) || s.FromSave;
            var hour = GameHoursNow();
            if (hour >= 0.0) s.LastGameHour = hour;
            s.FromSave = false;
            s.LastFailure = null;
            s.NextSpawn = Time.time + Mathf.Max(MinInterval, ClampInterval(s.IntervalSeconds));
            if (string.IsNullOrEmpty(s.SceneGroupId) && spawn.Model.sceneGroup != null && _spawners.Contains(s))
            {
                s.SceneGroupId = GroupId(spawn.Model.sceneGroup);
                Save();  // migra un spawner viejo sólo tras el primer nacimiento en ese grupo
            }
            if (spawn.Radiant)
            {
                ApplyRadiant(go, spawn.Entry);
                KeepRadiant(spawn.Model, spawn.Entry, go);
            }
            if(spawn.Entry.Slime!=null || CustomSlimes.SlimeLibrary.Label(spawn.Entry.RefId)!=null)
                CustomSlimes.SpeciesRuntime.Schedule(go,true);
            if (spawn.Velocity.sqrMagnitude > 0.0001f)
            {
                try { go.GetComponent<Rigidbody>()?.AddForce(spawn.Velocity, ForceMode.VelocityChange); }
                catch { }
            }
            if (first || ModDiagnostics.Enabled)
                ModEntry.LogInfo($"[Spawner] nació '{spawn.Entry.RefId}' · spawner={s.Id} · posición={go.transform.position}");
        }

        private static void LogFailure(PlacedSpawner s, string failure)
        {
            if (s.LastFailure == failure) return;
            s.LastFailure = failure;
            ModEntry.LogInfo($"[Spawner] {s.Id}: {failure}.");
        }

        private struct RadiantKeep
        {
            internal Il2CppMonomiPark.SlimeRancher.DataModel.ActorModel Model;
            internal SpawnEntry Entry;
        }

        private static readonly List<RadiantKeep> _radiantKeep = new();
        private static readonly HashSet<IntPtr> _radiantIdents = new();
        private static float _nextRadiantTick;
        private static bool _pendingVacRadiant;

        internal static void NoteRadiantVac() { _pendingVacRadiant = true; }
        internal static bool PendingRadiantVac => _pendingVacRadiant;
        internal static bool ConsumePendingRadiantVac()
        {
            bool v = _pendingVacRadiant;
            _pendingVacRadiant = false;
            return v;
        }

        private static void KeepRadiant(ActorModel model, SpawnEntry entry, GameObject go = null)
        {
            if (model == null || entry == null) return;
            bool known = false;
            for (int i = 0; i < _radiantKeep.Count; i++)
                if (_radiantKeep[i].Model != null && _radiantKeep[i].Model.Pointer == model.Pointer) { known = true; break; }
            if (!known) _radiantKeep.Add(new RadiantKeep { Model = model, Entry = entry });
            RememberIdent(go);
        }

        private static void RememberIdent(GameObject go)
        {
            if (go == null) return;
            try
            {
                var ident = go.GetComponent<Il2Cpp.Identifiable>();
                if (ident != null && !ident.WasCollected) _radiantIdents.Add(ident.Pointer);
                var actor = go.GetComponent<Il2Cpp.IdentifiableActor>();
                if (actor != null && !actor.WasCollected) _radiantIdents.Add(actor.Pointer);
            }
            catch { }
        }

        private static void TickRadiantKeep(float now)
        {
            if (now < _nextRadiantTick) return;
            _nextRadiantTick = now + 0.45f;
            for (int i = _radiantKeep.Count - 1; i >= 0; i--)
            {
                var keep = _radiantKeep[i];
                if (keep.Model == null || keep.Entry == null) { _radiantKeep.RemoveAt(i); continue; }
                GameObject go = null;
                try { go = keep.Model.GetGameObject(); } catch { }
                if (go == null || !go.activeInHierarchy) continue;
                ApplyRadiant(go, keep.Entry);
            }
        }

        /// <summary>True si este actor nació radiante de un spawner nuestro (para el vac: el inventario
        /// lee AmmoMetadata.Radiant, que sale de SlimeRadiant.IsRadiant, no del mesh).</summary>
        internal static bool ActorShouldBeRadiant(Il2Cpp.Identifiable ident)
        {
            try
            {
                if (ident == null || ident.WasCollected) return false;
                if (_radiantIdents.Contains(ident.Pointer)) return true;
                var actor = ident.TryCast<Il2Cpp.IdentifiableActor>();
                if (actor != null) return ActorShouldBeRadiant(actor);
            }
            catch { }
            return false;
        }

        internal static bool ActorShouldBeRadiant(Il2Cpp.IdentifiableActor actor)
        {
            try
            {
                if (actor == null || actor.WasCollected) return false;
                if (_radiantIdents.Contains(actor.Pointer)) return true;
                var model = actor._model;
                if (model == null) return false;
                for (int i = 0; i < _radiantKeep.Count; i++)
                    if (_radiantKeep[i].Model != null && _radiantKeep[i].Model.Pointer == model.Pointer)
                        return true;
            }
            catch { }
            return false;
        }

        /// <summary>Marca el slime como radiante de verdad (SlimeRadiant.SetRadiant persiste en el modelo
        /// y en el vac). ApplyAppearance sólo pinta el mesh.</summary>
        private static void ApplyRadiant(GameObject go, SpawnEntry entry)
        {
            try
            {
                if (entry?.Slime == null || go == null) return;
                RememberIdent(go);
                var flag = go.GetComponentInChildren<Il2CppMonomiPark.SlimeRancher.Slime.SlimeRadiant>(true);
                if (flag != null)
                {
                    try { flag.SetRadiant(entry.Slime); } catch { }
                    try { if (!flag.IsRadiant) flag.SetRadiant(); } catch { }
                    try { flag.SetRadiantAppearance(entry.Slime); } catch { }
                }
                var app = entry.Slime.RadiantBase;
                if (app == null) return;
                var applicator = go.GetComponentInChildren<Il2Cpp.SlimeAppearanceApplicator>(true);
                if (applicator == null) return;
                Il2Cpp.SlimeAppearance want = app;
                try
                {
                    var extra = entry.Slime.GetRadiantAppearance(entry.Slime);
                    if (extra != null) want = extra;
                }
                catch { }
                bool already = false;
                try { already = applicator.Appearance != null && applicator.Appearance.Pointer == want.Pointer; } catch { }
                if (already) return;
                applicator.Appearance = want;
                applicator.ApplyAppearance();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SpawnerManager.ApplyRadiant", ex); }
        }

        // ── Marcadores visibles (toggle "Spawners visibles") ──
        private const string ShowKey = "scs_spawners_visible";
        private static int _show = -1;
        public static bool ShowMarkers
        {
            get { if (_show < 0) { try { _show = PlayerPrefs.GetInt(ShowKey, 1); } catch { _show = 1; } } return _show != 0; }
            set { _show = value ? 1 : 0; try { PlayerPrefs.SetInt(ShowKey, _show); PlayerPrefs.Save(); } catch { } }
        }

        // Sólo se afirma la pertenencia en la sesión que creó el modelo. Tras recargar sí cuenta para
        // el tope, pero no se etiqueta ni se borra un animal del jugador por estar cerca del spawner.
        public static int CountSpawned() => _tracked.Count;

        private static void RemoveVanilla(GameModel gm, ActorModel model)
        {
            var go = model.GetGameObject();
            var id = go != null ? go.GetComponent<Il2Cpp.Identifiable>() : null;
            if (id != null && id.GetActorId() == model.actorId)
                Il2Cpp.Destroyer.DestroyActor(go, "CustomRanchBuilder.Spawner", true);
            else
                gm.DestroyIdentifiableModel(model);
        }

        internal static void Forget(string id)
        {
            if(!_loaded || !InLoadedSession())return;
            foreach(var actor in _tracked)
                if(actor.Entry?.RefId==id)actor.RemoveWhenRegistered=true;
            _radiantKeep.RemoveAll(a=>a.Entry?.RefId==id);
            _products.RemoveAll(p=>p?.RefId==id);
            bool changed=false;
            foreach(var s in _spawners.ToArray())
            {
                if(s.LargoWith==id){s.LargoWith=null;changed=true;}
                if(s.Ids.RemoveAll(x=>string.Equals(x,id,StringComparison.OrdinalIgnoreCase))==0)continue;
                changed=true;
                if(s.Ids.Count==0)Remove(s,false);
            }
            if(changed)Save();
        }

        public static int RemoveAllSpawned()
        {
            var gm = Il2Cpp.SceneContext.Instance?.GameModel;
            if (gm == null || _gameModel == null || gm.Pointer != _gameModel.Pointer) return 0;

            int n = 0;
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                var actor = _tracked[i];
                var model = actor.Model;
                try
                {
                    if (gm.TryGetIdentifiableModel(model.actorId, out var current) && current != null && current.Pointer == model.Pointer)
                    {
                        RemoveVanilla(gm, model);
                        n++;
                    }
                    else if (!actor.WasRegistered)
                    {
                        actor.RemoveWhenRegistered = true;
                        continue;
                    }
                    _tracked.RemoveAt(i);
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("SpawnerManager.RemoveAllSpawned", ex); }
            }
            foreach (var s in _spawners) s.NextSpawn = Mathf.Max(s.NextSpawn, Time.time + MinInterval);
            try { ModEntry.LogInfo($"[Spawner] quitadas {n} criatura(s) creadas por el mod."); } catch { }
            return n;
        }

        // ─────────────────────────────── persistencia ───────────────────────────────

        // ExtraData permite añadir el grupo sin alterar el esquema compartido ni los guardados anteriores.
        internal const string SceneGroupsKey = "SpawnerSceneGroups";

        private static bool InLoadedSession()
        {
            var gm = Il2Cpp.SceneContext.Instance?.GameModel;
            if (gm == null || _gameModel == null || gm.Pointer != _gameModel.Pointer ||
                !SaveData.ModDataManager.IsSlotResolved || _slot != SaveData.ModDataManager.CurrentSlotId) return false;
            var live = SaveData.ModDataManager.PeekCurrentSlot();
            return live == null || live == _slot;
        }

        public static void Save()
        {
            try
            {
                if (!_loaded || !InLoadedSession()) return;
                var data = SaveData.ModDataManager.GetCurrentData();
                if (data == null) return;
                var entries = new List<SaveData.SpawnerSaveEntry>(_spawners.Count);
                var groups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in _spawners)
                {
                    if (!string.IsNullOrEmpty(s.SceneGroupId)) groups[s.Id] = s.SceneGroupId;
                    entries.Add(new SaveData.SpawnerSaveEntry
                    {
                        Id = s.Id,SceneGroup=s.SceneGroupId,
                        Kind = s.Kind.ToString(),
                        Position = new[] { s.Pos.x, s.Pos.y, s.Pos.z },
                        IntervalSeconds = ClampInterval(s.IntervalSeconds),
                        IntervalReal = true,
                        MaxAlive = s.MaxAlive,
                        Radius = s.Radius,
                        RespawnIfEmpty = s.RespawnIfEmpty,
                        Enabled = s.Enabled,
                        Ids = new List<string>(s.Ids),
                        Yaw = s.Yaw,
                        LaunchForce = s.LaunchForce,
                        Radiant = s.Radiant,
                        LargoWith = s.LargoWith,
                    });
                }
                if (groups.Count > 0)
                    (data.ExtraData ??= new Dictionary<string, JsonElement>())[SceneGroupsKey] = JsonSerializer.SerializeToElement(groups);
                else
                    data.ExtraData?.Remove(SceneGroupsKey);
                data.Spawners = entries;
                SaveData.ModDataManager.ForceSave();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SpawnerManager.Save", ex); }
        }

        private static bool LoadFromSave()
        {
            try
            {
                if (!SaveData.ModDataManager.LoadForCurrentSlot() || !SaveData.ModDataManager.IsSlotResolved) return false;
                var slot = SaveData.ModDataManager.CurrentSlotId;
                var live = SaveData.ModDataManager.PeekCurrentSlot();
                if (live != null && live != slot) return false;
                var data = SaveData.ModDataManager.GetCurrentData();
                if (data == null) return false;

                JsonElement groups = default;
                data.ExtraData?.TryGetValue(SceneGroupsKey, out groups);
                bool cleaned=false;
                var entries = new List<PlacedSpawner>();
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in data.Spawners ?? new List<SaveData.SpawnerSaveEntry>())
                {
                    var s = DecodeEntry(e);
                    if (s == null || !ids.Add(s.Id)) continue;
                    if(s.Ids.RemoveAll(CustomSlimes.SlimeLibrary.MissingDesign)>0)
                    {
                        cleaned=true;
                        if(s.Ids.Count==0)continue;
                    }
                    if(CustomSlimes.SlimeLibrary.MissingDesign(s.LargoWith)){s.LargoWith=null;cleaned=true;}
                    if (string.IsNullOrEmpty(e.SceneGroup) && groups.ValueKind == JsonValueKind.Object && groups.TryGetProperty(s.Id, out var savedGroup) &&
                        savedGroup.ValueKind == JsonValueKind.String) s.SceneGroupId = savedGroup.GetString();
                    e.SceneGroup=s.SceneGroupId;entries.Add(s);
                }
                _spawners.Clear();
                _spawners.AddRange(entries);
                _slot = slot;
                _loaded = true;
                if(cleaned)
                {
                    _gameModel=Il2Cpp.SceneContext.Instance?.GameModel;
                    Save();
                }
                ModEntry.LogInfo($"[Spawner] cargados {_spawners.Count} spawner(s) de la partida.");
                return true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SpawnerManager.LoadFromSave", ex); }
            return false;
        }

        internal static void AttachImported(IEnumerable<SaveData.SpawnerSaveEntry> entries)
        {
            // If initial loading has not run yet, the normal loader already sees the atomic commit.
            if (!_loaded || !InLoadedSession()) return;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var current in _spawners) ids.Add(current.Id);
            foreach (var entry in entries)
            {
                var spawner = DecodeEntry(entry);
                if (spawner != null && ids.Add(spawner.Id)) _spawners.Add(spawner);
            }
        }

        private static PlacedSpawner DecodeEntry(SaveData.SpawnerSaveEntry e)
        {
            if (e?.Position == null || e.Position.Length < 3 || !float.IsFinite(e.Position[0]) ||
                !float.IsFinite(e.Position[1]) || !float.IsFinite(e.Position[2])) return null;
            var id = string.IsNullOrWhiteSpace(e.Id) ? Guid.NewGuid().ToString("N") : e.Id;
            float interval = float.IsFinite(e.IntervalSeconds) && e.IntervalSeconds > 0f ? e.IntervalSeconds : 180f;
            if (!e.IntervalReal) interval = Mathf.Clamp(interval, 3f, 300f) * 60f;
            var s = new PlacedSpawner
            {
                Id = id,SceneGroupId=e.SceneGroup,
                Kind = string.Equals(e.Kind, "Animal", StringComparison.OrdinalIgnoreCase) ? SpawnKind.Animal : SpawnKind.Slime,
                Pos = new Vector3(e.Position[0], e.Position[1], e.Position[2]),
                IntervalSeconds = ClampInterval(interval),
                MaxAlive = e.MaxAlive <= 0 ? 6 : Mathf.Min(30, e.MaxAlive),
                Radius = float.IsFinite(e.Radius) && e.Radius > 0f ? Mathf.Clamp(e.Radius, 2f, 30f) : 6f,
                RespawnIfEmpty = e.RespawnIfEmpty,
                Enabled = e.Enabled,
                FromSave = true,
            };
            // Only the verified emptyBoost above may bypass the saved interval.
            s.NextSpawn = Time.time + s.IntervalSeconds;
            if (e.Ids != null)
            {
                var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var type in e.Ids)
                    if (!string.IsNullOrWhiteSpace(type) && selected.Add(type)) s.Ids.Add(type);
            }
            s.Yaw = float.IsFinite(e.Yaw) ? Mathf.Repeat(e.Yaw, 360f) : 0f;
            s.LaunchForce = float.IsFinite(e.LaunchForce) ? Mathf.Clamp(e.LaunchForce, 0f, 30f) : 0f;
            s.LaunchDir = Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward;
            s.Radiant = e.Radiant;
            s.LargoWith = e.LargoWith;
            return s;
        }

        internal static void Reset()
        {
            peers.Clear();anchors.Clear();peerAt=0;
            _spawners.Clear();
            _loaded = false;
            _slot = null;
            _gameModel = null;
            _currentGroup = null;
            _stableAt = _nextLoad = _nextTrackedTick = 0f;
            _tracked.Clear();
            NearbyActors.Clear();
            _actorModels.Clear();
            _radiantKeep.Clear();
            _recentSpawns.Clear();
            TrippedByWatchdog = false;
            SpawnerCatalog.Reset();
        }
    }
}
