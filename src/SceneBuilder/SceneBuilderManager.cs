using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Un modelo de escena colocado por el jugador (clon vivo + sus datos para re-crearlo).</summary>
    internal class PlacedSceneModel
    {
        public string UniqueId;
        public string NativeId;
        public string Finish;
        public int TintRgb;
        internal SceneFinish.Original[] Originals;
        public string Zone;
        public string Key;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Scale = 1f;
        public Vector3 ScaleMul = Vector3.one;
        public Vector3 NativeScale = Vector3.one;
        private GameObject _linkedObject;
        internal int LiveInstanceId;
        internal bool? SurveyedFromDisk;
        internal bool MissingTerrainCollider;
        internal bool? WalkableTerrain;
        public GameObject LinkedObject
        {
            get => _linkedObject;
            set
            {
                if (LiveInstanceId != 0) SurfaceGrass.Track(this, false);
                PlacedSceneRenderBudget.Detach(LiveInstanceId);
                LiveInstanceId = 0;
                if(!ReferenceEquals(value,_linkedObject) && Originals!=null){
                    foreach(var part in Originals)
                        for(int i=0;i<part.Slots.Length;i++)ToneTextures.Release(part.Renderer,i);
                    Originals=null;
                }
                _linkedObject = value;
                if(NaturalNodes.IsNode(Zone,Key))NaturalNodes.Track(this,value);
                if(value!=null && (Finish!=null || TintRgb!=0))SceneFinish.Schedule(this);
                MissingTerrainCollider = false;
                if (value != null && PlacedCellStreamer.IsWalkable(this))
                {
                    try { MissingTerrainCollider = !SceneModelLibrary.HasSolidCollider(value); }
                    catch (Exception ex) { ModEntry.LogErrorOnce("SceneBuilderManager.TerrainCollider", ex); }
                }
                if (value != null) { PlacedSceneRenderBudget.Attach(this, value); SurfaceGrass.Track(this, true); }
            }
        }
        public bool BuiltFromDisk;
        public float SortKey;             // orden de carga (pisos y cercanos primero); lo calcula RebuildWorkList
        public int SpawnPriority;
        public bool Editing;
        public GameObject EditingObject;
    }

    /// <summary>
    /// Registro y persistencia de los modelos de escena colocados con SceneBuilder. Mismo patrón que
    /// StructureManager: los datos se guardan en el slot (ModDataManager) y los GameObjects se re-crean con
    /// PRESUPUESTO por frame (1 por frame) para no congelar al entrar al rancho.
    /// </summary>
    public static class SceneBuilderManager
    {
        private static readonly Dictionary<string, PlacedSceneModel> _placed = new Dictionary<string, PlacedSceneModel>();

        // ── colocación (desde el menú / tool) ──
        /// <summary>Coloca un modelo del catálogo en pos/rot y lo guarda en el slot. Devuelve el clon o null.</summary>
        public static GameObject PlaceAndSave(SceneModelInfo info, Vector3 pos, Quaternion rot, float scale) =>
            PlaceAndSave(info, pos, rot, Vector3.one * (scale <= 0f ? 1f : scale), null);

        internal static GameObject PlaceAndSave(SceneModelInfo info, Vector3 pos, Quaternion rot, float scale, string editingId) =>
            PlaceAndSave(info, pos, rot, Vector3.one * (scale <= 0f ? 1f : scale), editingId);

        internal static GameObject PlaceAndSave(SceneModelInfo info, Vector3 pos, Quaternion rot, Vector3 scaleMul, string editingId, SceneFinish.Style preset=null)
        {
            if (info == null) return null;
            PlacedSceneModel editing = null;
            if (editingId != null && (!_placed.TryGetValue(editingId, out editing) || !editing.Editing)) return null;
            _placementQuietUntil = Time.realtimeSinceStartup + 0.4f;
            if (Mathf.Abs(scaleMul.x) <= 0.001f) scaleMul.x = 1f;
            if (Mathf.Abs(scaleMul.y) <= 0.001f) scaleMul.y = 1f;
            if (Mathf.Abs(scaleMul.z) <= 0.001f) scaleMul.z = 1f;
            bool collide = SceneModelLibrary.ShouldCollide(info);
            var go = SceneModelLibrary.Spawn(info, pos, rot, 1f, park: true,
                addColliders: collide, deferAdoption: true, scaleMul: scaleMul);
            bool ownedDisk = go != null && SceneModelLibrary.LastSpawnOwned;
            if (go == null) return null;
            if (editing?.EditingObject != null && !NaturalNodes.IsNode(info.Zone,info.Key) && SceneModelLibrary.ShouldCollide(info) &&
                SceneModelLibrary.HasSolidCollider(editing.EditingObject) && !SceneModelLibrary.HasSolidCollider(go))
            {
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
                return null;
            }
            SceneModelStore.PauseAfterPlacement();

            var native = NativeFromLive(go.transform.localScale, scaleMul);
            var entry = new PlacedSceneModel
            {
                UniqueId = editingId ?? "scm_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                Finish=preset!=null?preset.Source:editing?.Finish,TintRgb=preset?.Tint??editing?.TintRgb??0,
                NativeId = editing?.NativeId ?? NativeSceneLoader.Identify(info, native),
                Zone = info.Zone,
                Key = info.Key,
                Position = pos,
                Rotation = rot,
                Scale = (scaleMul.x + scaleMul.y + scaleMul.z) / 3f,
                ScaleMul = scaleMul,
                NativeScale = native,
                LinkedObject = go,
                BuiltFromDisk = ownedDisk,   // si arrancó de disco (flat), el swap lo pasa al material vivo al cargar la zona
            };
            _placed[entry.UniqueId] = entry;
            MeshOverrideStore.ApplyTo(go, entry.UniqueId);
            if (editing?.EditingObject != null) UnityEngine.Object.Destroy(editing.EditingObject);
            PersistPlaced(entry);
            return go;
        }

        private static Vector3 NativeFromLive(Vector3 live, Vector3 mul)
        {
            return new Vector3(
                live.x / SafeScaleAxis(mul.x),
                live.y / SafeScaleAxis(mul.y),
                live.z / SafeScaleAxis(mul.z));
        }

        private static float SafeScaleAxis(float value) =>
            Mathf.Abs(value) < 0.001f ? (value < 0f ? -0.001f : 0.001f) : value;

        private static Vector3 ReadScale3(SceneModelSaveEntry e)
        {
            if (e?.Scale3 != null && e.Scale3.Length >= 3)
                return new Vector3(e.Scale3[0], e.Scale3[1], e.Scale3[2]);
            float s = e != null && e.Scale > 0f ? e.Scale : 1f;
            return new Vector3(s, s, s);
        }

        private static bool NonUniform(Vector3 m)
            => m.x < 0f || m.y < 0f || m.z < 0f || Mathf.Abs(m.x - m.y) > 0.001f || Mathf.Abs(m.y - m.z) > 0.001f || Mathf.Abs(m.x - m.z) > 0.001f;

        internal static void PersistPlaced(PlacedSceneModel entry)
        {
            try
            {
                var pos = entry.Position;
                var rot = entry.Rotation;
                var mul = entry.ScaleMul.sqrMagnitude > 0.00001f ? entry.ScaleMul : Vector3.one * (entry.Scale <= 0f ? 1f : entry.Scale);
                SaveData.ModDataManager.SaveSceneModel(new SceneModelSaveEntry
                {
                    UniqueId = entry.UniqueId,
                    NativeId = entry.NativeId, Finish=entry.Finish,TintRgb=entry.TintRgb,
                    Zone = entry.Zone,
                    Key = entry.Key,
                    Position = new[] { pos.x, pos.y, pos.z },
                    Rotation = new[] { rot.x, rot.y, rot.z, rot.w },
                    Scale = (mul.x + mul.y + mul.z) / 3f,
                    Scale3 = NonUniform(mul) ? new[] { mul.x, mul.y, mul.z } : null,
                });
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneBuilderManager.Save", ex); }
        }

        internal static bool TryMeta(string uid, out string zone, out string key)
        {
            zone = key = null;
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var p) || p == null) return false;
            zone = p.Zone; key = p.Key;
            return true;
        }

        internal static bool TryGet(string uid, out Vector3 pos, out Quaternion rot, out Vector3 scaleMul, out GameObject go)
        {
            pos = default; rot = Quaternion.identity; scaleMul = Vector3.one; go = null;
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var p) || p == null) return false;
            pos = p.Position; rot = p.Rotation;
            scaleMul = p.ScaleMul.sqrMagnitude > 0.00001f ? p.ScaleMul : Vector3.one * (p.Scale <= 0f ? 1f : p.Scale);
            go = p.LinkedObject;
            return true;
        }

        // First change replaces the row (undo may still own the old arrays). Subsequent
        // frames can update this gesture's private copy while saves stay current.
        static readonly Dictionary<string,SceneModelSaveEntry> liveRows = new();
        static bool liveGesture;
        internal static void BeginLiveGesture(){ liveRows.Clear(); liveGesture=true; }
        internal static void EndLiveGesture(){ liveRows.Clear(); liveGesture=false; }
        static void PersistTransform(PlacedSceneModel p, bool resized)
        {
            if(liveGesture && !resized && liveRows.TryGetValue(p.UniqueId,out var row) &&
                ReferenceEquals(row,ModDataManager.FinishTarget(p.UniqueId)))
            {
                var v=p.Position;var q=p.Rotation;
                row.Position[0]=v.x;row.Position[1]=v.y;row.Position[2]=v.z;
                row.Rotation[0]=q.x;row.Rotation[1]=q.y;row.Rotation[2]=q.z;row.Rotation[3]=q.w;
                ModDataManager.QueueSceneSave();
                return;
            }
            PersistPlaced(p);
            if(liveGesture && ModDataManager.FinishTarget(p.UniqueId) is {Position.Length:3,Rotation.Length:4} updated)
                liveRows[p.UniqueId]=updated;
        }

        internal static bool ApplyLive(string uid, Vector3 pos, Quaternion rot, Vector3 scaleMul)
        {
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var p) || p == null) return false;
            // Mínimo por eje (permite escala negativa = flip).
            if (Mathf.Abs(scaleMul.x) < 0.001f) scaleMul.x = scaleMul.x < 0f ? -0.001f : 0.001f;
            if (Mathf.Abs(scaleMul.y) < 0.001f) scaleMul.y = scaleMul.y < 0f ? -0.001f : 0.001f;
            if (Mathf.Abs(scaleMul.z) < 0.001f) scaleMul.z = scaleMul.z < 0f ? -0.001f : 0.001f;
            bool resized=p.ScaleMul.x!=scaleMul.x || p.ScaleMul.y!=scaleMul.y || p.ScaleMul.z!=scaleMul.z;
            p.Position = pos;
            p.Rotation = rot;
            p.ScaleMul = scaleMul;
            p.Scale = (scaleMul.x + scaleMul.y + scaleMul.z) / 3f;
            var go = p.LinkedObject;
            if (go != null)
            {
                var t = go.transform;
                t.SetPositionAndRotation(pos,rot);
                if(resized)t.localScale = Vector3.Scale(p.NativeScale.sqrMagnitude > 0.00001f ? p.NativeScale : Vector3.one, scaleMul);
            }
            if (go != null){
                PlacedSceneRenderBudget.MoveBounds(p,resized);
                if(Moved.Add(p)) BoundsUpdates.Enqueue(p);
                if(!liveGesture || _lastMoveFrame!=Time.frameCount){
                    _lastMoveFrame=Time.frameCount;
                    _refreshBoundsAt=Time.realtimeSinceStartup+.08f;
                }
            }
            PersistTransform(p,resized);
            return true;
        }

        private struct DupJob
        {
            public string SrcUid;
            public Vector3 Offset;
            public List<string> Batch;
            public int Tries;
        }

        private static readonly Queue<DupJob> _dupQ = new();
        private static readonly Dictionary<List<string>, int> pendingCopies = new();
        private static void QueueCopy(DupJob job)
        {
            _dupQ.Enqueue(job);
            pendingCopies.TryGetValue(job.Batch, out var count);
            pendingCopies[job.Batch] = count + 1;
        }
        internal static bool HasDupPending => _dupQ.Count > 0;

        internal static bool PendingBatch(List<string> batch)
        {
            return batch != null && pendingCopies.ContainsKey(batch);
        }

        internal static void CancelDupBatch(List<string> batch)
        {
            if (batch == null || !pendingCopies.Remove(batch)) return;
            for(int i=_dupQ.Count;i>0;i--){
                var job=_dupQ.Dequeue();
                if(!ReferenceEquals(batch,job.Batch))_dupQ.Enqueue(job);
            }
        }

        /// <summary>Duplica en tandas. Clona el GO vivo (no espera Addressables). Lo que no entra
        /// en el presupuesto queda en cola y se suma a <paramref name="batch"/> al nacer.</summary>
        internal static List<string> DuplicateMany(IReadOnlyList<string> uids, Vector3 offset, int budget = 24)
        {
            var batch = new List<string>();
            if (uids == null) return batch;
            using var edit=ModDataManager.BeginSceneEdit();
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/500;
            for (int i = 0; i < uids.Count; i++)
            {
                if (i < budget && (i==0 || System.Diagnostics.Stopwatch.GetTimestamp()<until))
                {
                    bool model = _placed.ContainsKey(uids[i]);
                    string neu = model ? DuplicatePlaced(uids[i], offset) : UI.StructureManager.DuplicatePlacement(uids[i], offset);
                    if (!string.IsNullOrEmpty(neu)) { batch.Add(neu); }
                    else if (model) QueueCopy(new DupJob { SrcUid = uids[i], Offset = offset, Batch = batch });
                }
                else QueueCopy(new DupJob { SrcUid = uids[i], Offset = offset, Batch = batch });
            }
            return batch;
        }

        internal static void TickDupRetry()
        {
            if (_dupQ.Count == 0) return;
            using var edit=ModDataManager.BeginSceneEdit();
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/750;
            int n = Mathf.Min(8, _dupQ.Count);
            for (int i = 0; i < n; i++)
            {
                if(i>0 && System.Diagnostics.Stopwatch.GetTimestamp()>=until)break;
                var job = _dupQ.Dequeue();
                if (--pendingCopies[job.Batch] == 0) pendingCopies.Remove(job.Batch);
                bool model = _placed.ContainsKey(job.SrcUid);
                string neu = model ? DuplicatePlaced(job.SrcUid, job.Offset) : UI.StructureManager.DuplicatePlacement(job.SrcUid, job.Offset);
                if (string.IsNullOrEmpty(neu))
                {
                    job.Tries++;
                    if (model && job.Tries < 120) QueueCopy(job);
                    continue;
                }
                job.Batch?.Add(neu);
                SceneSelection.AddFromDuplicate(job.Batch, neu);
            }
        }

        internal static GameObject FindLiveObject(string zone, string key, out Vector3 scale)
        {
            scale = Vector3.one;
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var kv in _placed)
            {
                var p = kv.Value;
                if (p?.LinkedObject == null) continue;
                if (!string.Equals(p.Key, key, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(zone) && !string.Equals(p.Zone, zone, StringComparison.Ordinal)) continue;
                scale = p.ScaleMul.sqrMagnitude > 0.00001f ? p.ScaleMul : Vector3.one * (p.Scale <= 0f ? 1f : p.Scale);
                return p.LinkedObject;
            }
            return null;
        }

        internal static string DuplicatePlaced(string uid, Vector3 offset)
        {
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var p) || p == null) return null;
            var mul = p.ScaleMul.sqrMagnitude > 0.00001f ? p.ScaleMul : Vector3.one * (p.Scale <= 0f ? 1f : p.Scale);
            Vector3 pos = p.Position + offset;

            // Clonar el objeto YA colocado: misma malla/material, sin esperar Addressables.
            var src = p.LinkedObject;
            if (src != null && !ConsumableCatalog.IsConsumableZone(p.Zone) && !SceneLiquids.IsSurface(p.Key))
            {
                GameObject clone=null;
                try
                {
                    clone = UnityEngine.Object.Instantiate(src);
                    VerifiedPrefabCache.RetainForClone(src, clone);
                    SceneFinish.RestoreClone(p,clone);
                    clone.SetActive(true);
                    clone.name = "SCS_" + p.Key;
                    var t = clone.transform;
                    t.SetParent(null, true);
                    t.position = pos;
                    t.rotation = p.Rotation;
                    t.localScale = src.transform.localScale;
                    var entry = new PlacedSceneModel
                    {
                        UniqueId = "scm_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                        NativeId = p.NativeId, Finish=p.Finish,TintRgb=p.TintRgb,
                        Zone = p.Zone,
                        Key = p.Key,
                        Position = pos,
                        Rotation = p.Rotation,
                        Scale = p.Scale,
                        ScaleMul = mul,
                        NativeScale = p.NativeScale,
                        LinkedObject = clone,
                        BuiltFromDisk = p.BuiltFromDisk,
                    };
                    _placed[entry.UniqueId] = entry;
                    PersistPlaced(entry);
                    return entry.UniqueId;
                }
                catch (Exception ex) {
                    if(clone!=null)UnityEngine.Object.Destroy(clone);
                    ModEntry.LogErrorOnce("DuplicatePlaced.clone:" + p.Key, ex);
                }
            }

            var info = SceneModelLibrary.FindModel(p.Zone, p.Key);
            if (info == null) return null;
            var go = PlaceAndSave(info, pos, p.Rotation, mul, null);
            var copy=UidOf(go);
            if(FindPlacedInternal(copy) is {} placed && (p.Finish!=null || p.TintRgb!=0))
            {
                placed.Finish=p.Finish;placed.TintRgb=p.TintRgb;
                PersistPlaced(placed);
                SceneFinish.Schedule(placed);
            }
            return copy;
        }

        internal static bool TryCachedBounds(string uid,out Bounds b){
            b=default;
            return _placed.TryGetValue(uid,out var p) && p.LiveInstanceId!=0 && (!Moved.Contains(p) || SceneSelection.Count>12 && PlacedSceneRenderBudget.ShiftedBounds(p.LiveInstanceId)) &&
                PlacedSceneRenderBudget.TryBounds(p.LiveInstanceId,out b);
        }
        internal static bool TryWorldBoundsOf(string uid, out Bounds b)
        {
            b = default;
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var p) || p?.LinkedObject == null) return false;
            try
            {
                var rends = p.LinkedObject.GetComponentsInChildren<Renderer>(true);
                if (rends == null || rends.Length == 0)
                {
                    b = new Bounds(p.Position, Vector3.one);
                    return true;
                }
                bool has = false;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i]; if (r == null) continue;
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
                return has;
            }
            catch { return false; }
        }

        internal static bool BeginPlacementEdit(string uid)
        {
            if (uid == null || !_placed.TryGetValue(uid, out var model) || model.Editing || model.LinkedObject == null) return false;
            PlacedSceneRenderBudget.RestoreVisuals(model.LiveInstanceId);
            model.LinkedObject.SetActive(false);
            model.EditingObject = model.LinkedObject;
            model.LinkedObject = null;
            model.Editing = true;
            return true;
        }

        internal static void CancelPlacementEdit(string uid)
        {
            if (uid == null || !_placed.TryGetValue(uid, out var model) || !model.Editing) return;
            var original = model.EditingObject;
            model.Editing = false;
            model.EditingObject = null;
            if (original == null) { RequestSpawnRebuild(); return; }
            original.SetActive(true);
            model.LinkedObject = original;
        }

        internal static void UndoPlacementEdit(string uid, Vector3 pos, Quaternion rot, float scale)
            => UndoPlacementEdit(uid, pos, rot, Vector3.one * (scale <= 0f ? 1f : scale));

        internal static void UndoPlacementEdit(string uid, Vector3 pos, Quaternion rot, Vector3 scaleMul)
        {
            if (string.IsNullOrEmpty(uid) || !_placed.TryGetValue(uid, out var model) || model.Editing) return;
            var mul = scaleMul.sqrMagnitude > 0.00001f ? scaleMul : Vector3.one;
            if (model.LinkedObject == null)
            {
                model.Position = pos;
                model.Rotation = rot;
                model.ScaleMul = mul;
                model.Scale = (mul.x + mul.y + mul.z) / 3f;
                PersistPlaced(model);
                RequestSpawnRebuild();
                return;
            }
            // Preferir ApplyLive (mantiene UID y ScaleMul no uniforme).
            if (ApplyLive(uid, pos, rot, mul)) return;
            var info = SceneModelLibrary.FindModel(model.Zone, model.Key);
            if (info == null || !BeginPlacementEdit(uid)) return;
            try { PlaceAndSave(info, pos, rot, mul, uid); }
            finally { CancelPlacementEdit(uid); }
        }

        // ── carga desde el save ──
        internal static bool TryUpdateFinish(SceneModelSaveEntry e)
        {
            var p = FindPlacedInternal(e?.UniqueId);
            if (p == null || e.Position?.Length != 3 || e.Rotation?.Length != 4 ||
                p.NativeId != e.NativeId || p.Zone != e.Zone || p.Key != e.Key ||
                p.Position.x != e.Position[0] || p.Position.y != e.Position[1] || p.Position.z != e.Position[2] ||
                p.Rotation.x != e.Rotation[0] || p.Rotation.y != e.Rotation[1] ||
                p.Rotation.z != e.Rotation[2] || p.Rotation.w != e.Rotation[3]) return false;
            var scale = ReadScale3(e);
            if (p.ScaleMul.x != scale.x || p.ScaleMul.y != scale.y || p.ScaleMul.z != scale.z) return false;
            if (p.Finish != e.Finish || p.TintRgb != e.TintRgb)
            {
                p.Finish = e.Finish;
                p.TintRgb = e.TintRgb;
                if (p.LiveInstanceId != 0) SceneFinish.Schedule(p);
            }
            return true;
        }

        public static void RegisterFromSave(SceneModelSaveEntry e)
        {
            if (e == null || string.IsNullOrEmpty(e.UniqueId)) return;
            if (e.Position == null || e.Position.Length < 3) return;
            var rot = (e.Rotation != null && e.Rotation.Length >= 4)
                ? new Quaternion(e.Rotation[0], e.Rotation[1], e.Rotation[2], e.Rotation[3])
                : Quaternion.identity;
            var mul = ReadScale3(e);
            if (TryUpdateFinish(e)) return;
            if (_placed.ContainsKey(e.UniqueId)) RemoveFromWorld(e.UniqueId);
            _placed[e.UniqueId] = new PlacedSceneModel
            {
                UniqueId = e.UniqueId,
                NativeId = e.NativeId, Finish=e.Finish,TintRgb=e.TintRgb,
                Zone = e.Zone,
                Key = e.Key,
                Position = new Vector3(e.Position[0], e.Position[1], e.Position[2]),
                Rotation = rot,
                Scale = e.Scale <= 0f ? (mul.x + mul.y + mul.z) / 3f : e.Scale,
                ScaleMul = mul,
                LinkedObject = null,
            };
        }

        // Scene activation, the model scan and spawning share the frame budget.
        private static float _ctxSince = -1f, _arrivalSince = -1f;
        private static Vector3 _playerPos;
        private static float _lastPlayerPosTime;
        private static bool _prevFrontLoad;
        private static bool _timed;
        internal static bool StartupReady=>_placed.Count==0 || (ArrivalTerrainReady && _timed &&
            PendingSpawns==0 && !_deferredProps && (!_scanMissing || _placed.Count==PlacedSceneRenderBudget.ResidentCount));
        internal static bool ArrivalTerrainReady=>_placed.Count==0 || RestorePolicy.TerrainChecked(
            PlacedCellStreamer.WaitingForPlayer, _ctxSince>=0f && _lastRebuild>=0f, _walkMissing, _scanning && _scanFloors);
        internal static string ArrivalStatus => $"player pending {PlacedCellStreamer.WaitingForPlayer}, walkable missing {_walkMissing!=0}, scanning floors {_scanning && _scanFloors}, waiting for sources {_waitingCount}";
        private static bool _walkTimed;
        private static int _savedTimeSlice;
        private static float _placementQuietUntil;
        private static readonly Queue<GameObject> AssetAdoptions = new();

        internal static void DeferAssetAdoption(GameObject go) => AssetAdoptions.Enqueue(go);

        // Cola de trabajo PERSISTENTE: se arma UNA vez (ordenada: pisos y cercanos primero) y se consume de a poco por
        // frame. Antes se recorría y ORDENABA TODO cada frame (varias pasadas O(N) + 2 sorts + pre-cargar todas las
        // texturas de una) → eso era lo que laggeaba y demoraba con muchos modelos. Ahora casi todo frame es O(budget).
        private static readonly System.Collections.Generic.List<PlacedSceneModel> _workList = new System.Collections.Generic.List<PlacedSceneModel>();
        private static int _workCursor;
        private static float _lastRebuild = -999f;
        private static float _idleUntil;
        private static readonly System.Collections.Generic.HashSet<string> _ownedChecked = new System.Collections.Generic.HashSet<string>();
        private static readonly HashSet<string> _terrainIndexChecked = new();
        private static readonly Dictionary<(string zone,string key,string native),float> retryAt=new();
        private static readonly HashSet<string> availableSources=new();

        /// <summary>Cuántos modelos COLOCADOS por el jugador faltan spawnear. El auto-guardado de zona lo consulta
        /// para NO robarle tiempo: primero aparece todo lo que colocaste, después se hornea el resto de la zona.</summary>
        private static readonly Dictionary<string, List<PlacedSceneModel>> Waiting = new();
        private static int _waitingCount, _walkMissing;
        private static float _checkWalkAt;
        private static float _floorPhase = -1f;
        private static bool _deferredProps;
        private static bool FloorsFirst => PrioritizingFloors || UI.StructureManager.HasPendingFloorRestore();
        internal static bool PrioritizingFloors => _floorPhase >= 0f &&
            (CustomSlimes.ChartStartup.Active || Time.realtimeSinceStartup - _floorPhase < RestorePolicy.TerrainWaitLimit);
        public static int PendingSpawns => (_scanning ? 1 : 0) + _waitingCount + Mathf.Max(0, _workList.Count - _workCursor);

        internal static void NativeReady(string id)
        {
            if (!Waiting.Remove(id, out var pieces)) return;
            _waitingCount -= pieces.Count;
            _workList.AddRange(pieces);
        }

        internal static bool StillNeeded(IEnumerable<string> requests)
        {
            // Don't discard queued requests during the short window where the waiting index is rebuilt.
            if(_scanning)return true;
            foreach(var id in requests)
                if(Waiting.TryGetValue(id,out var pieces))
                    foreach(var p in pieces)
                        if(p.LiveInstanceId==0 && !p.Editing && _placed.TryGetValue(p.UniqueId,out var current) &&
                           p==current && PlacedCellStreamer.ShouldHydrate(p))return true;
            foreach(var id in requests)if(Waiting.Remove(id,out var pieces))_waitingCount-=pieces.Count;
            return false;
        }

        private static bool WaitForSource(PlacedSceneModel p)
        {
            if (ConsumableCatalog.IsConsumableZone(p.Zone)) return false;
            var source = NativeSceneLoader.Index?.Find(p.Zone, p.Key, p.NativeId);
            if (source == null || source.Prefab) return false;
            if (availableSources.Contains(source.Id)) return false;
            if (!Waiting.TryGetValue(source.Id, out var pieces))
            {
                if (!NativeSceneLoader.TrySource(p.Zone, p.Key, source.Id, out var template,streamed:true) || template != null){
                    availableSources.Add(source.Id);
                    return false;
                }
                Waiting[source.Id] = pieces = new List<PlacedSceneModel>();
            }
            pieces.Add(p);
            _waitingCount++;
            return true;
        }

        internal static void BeginTerrainArrival(Vector3 position)
        {
            EndScan();
            _playerPos = position;
            _lastPlayerPosTime = _arrivalSince = Time.realtimeSinceStartup;
            _floorPhase = -1f;
            _checkWalkAt = _idleUntil = nextColliderRepair = 0f;
            _walkTimed = _timed = false;
            RequestSpawnRebuild();
        }

        internal static void RequestSpawnRebuild() => _lastRebuild = float.NegativeInfinity;

        /// <summary>Zona (cruda) del modelo COLOCADO más cercano al jugador → buena pista de "dónde está parado".
        /// La usa "Actualizar texturas" para tocar SOLO esa zona en vez de todo lo cargado. null si no hay nada.</summary>
        public static string PlayerZoneHint()
        {
            try
            {
                UpdatePlayerPos();
                string best = null; float bestSq = float.MaxValue;
                foreach (var kv in _placed)
                {
                    var p = kv.Value; if (p == null || p.LinkedObject == null) continue;
                    float d = (p.Position - _playerPos).sqrMagnitude;
                    if (d < bestSq) { bestSq = d; best = p.Zone; }
                }
                return best;
            }
            catch { return null; }
        }

        public static void UpdateRetry()
        {
            if (_placed.Count == 0 && HasDupPending && !PlacedCellStreamer.WaitingForPlayer &&
                !NativeSceneLoader.HeavyFrame && Placement.RealPlotFactory.ContextReady()) TickDupRetry();
            if (_placed.Count == 0 || !Placement.RealPlotFactory.ContextReady())
            {
                _ctxSince = _arrivalSince = -1f;
                _floorPhase = -1f;
                _deferredProps = false;
                TerrainLandingGuard.Clear();
                if (_placed.Count == 0) { EndScan(); _workList.Clear(); _workCursor = 0; Waiting.Clear(); _waitingCount = 0; }
                if (_prevFrontLoad) RestoreGpuSettings();
                return;
            }
            if (PlacedCellStreamer.WaitingForPlayer) return;
            if (_ctxSince < 0f) _ctxSince = _arrivalSince = Time.realtimeSinceStartup;

            long frameStart = System.Diagnostics.Stopwatch.GetTimestamp();
            float now = Time.realtimeSinceStartup;
            bool settled = _timed && _walkMissing == 0 && PendingSpawns == 0 &&
                (_placed.Count == PlacedSceneRenderBudget.ResidentCount || now<_idleUntil) && !float.IsNegativeInfinity(_lastRebuild);
            if (!settled && !_scanning && (now >= _checkWalkAt || float.IsNegativeInfinity(_lastRebuild)))
            {
                _walkMissing = HasMissingWalkables(now) ? 1 : 0;
                _checkWalkAt = now + (_walkMissing > 0 ? .2f : 1.5f);
            }
            int walkMissing = _walkMissing;
            if (settled) walkMissing = _walkMissing = 0;
            if (walkMissing == 0) _floorPhase = -1f;
            else if (_floorPhase < 0f) _floorPhase = now;
            bool floorsUrgent = FloorsFirst;
            if(!floorsUrgent && !NativeSceneLoader.HeavyFrame && HasDupPending)
                try { TickDupRetry(); } catch (Exception ex) { ModEntry.LogErrorOnce("TickDupRetry", ex); }
            if (_deferredProps && !floorsUrgent && !_scanning && _workCursor>=_workList.Count) RequestSpawnRebuild();
            try { if(!CustomSlimes.ChartStartup.Active || Time.timeScale>0)TerrainLandingGuard.Tick(now, _ctxSince, walkMissing > 0); }
            catch (Exception ex) { ModEntry.LogErrorOnce("TerrainLandingGuard.Tick", ex); }
            if (NativeSceneLoader.HeavyFrame || (settled && !_prevFrontLoad)) return;
            if(floorsUrgent && _scanning && !_scanFloors){EndScan();RequestSpawnRebuild();}

            // Frames largos no frenan el spawn de pisos: si esperamos, el jugador se cae del mapa.
            if (!floorsUrgent && (Time.unscaledDeltaTime > 0.25f || now < _placementQuietUntil)) return;

            bool exhausted = _workCursor >= _workList.Count;
            float rebuildGap = _waitingCount > 0 ? 5f : CustomSlimes.ChartStartup.Active ? .25f : floorsUrgent ? .35f : 1.5f;
            bool rebuilt = _scanning || float.IsNegativeInfinity(_lastRebuild) || (exhausted && now - _lastRebuild > rebuildGap);
            if (rebuilt && !RebuildWorkList(now))
            {
                // The plan is already sorted. Spawn ready ground while other sources resolve.
                if(floorsUrgent && _scanFloors && _planIndex>=0 && _workCursor<_workList.Count)
                    ConsumeWorkList(frameStart-NativeSceneLoader.FrameCost,CustomSlimes.ChartStartup.Active?.004f:.0015f,4);
                return;
            }

            int pending = _workList.Count - _workCursor;
            if (pending <= 0)
            {
                if (_prevFrontLoad && !floorsUrgent) RestoreGpuSettings();
                if (_waitingCount > 0) return;
                if (_prevFrontLoad && walkMissing == 0) RestoreGpuSettings();
                if (!rebuilt) return;
                if (walkMissing == 0)
                {
                    if(!_deferredProps)_idleUntil=now+5f;
                    if (!_walkTimed && ArrivalTerrainReady && !UI.StructureManager.HasPendingFloorRestore())
                    {
                        _walkTimed = true;
                        try { ModEntry.LogInfo($"[Carga] Pisos/montañas listos en {(now - _arrivalSince):0.0}s."); } catch { }
                    }
                    if (!_timed && _walkTimed && !_deferredProps && !_scanMissing && ArrivalTerrainReady)
                    {
                        _timed = true;
                        try { ModEntry.LogInfo($"[Carga] Cola de modelos residentes al día en {(now - _arrivalSince):0.0}s ({_placed.Count} registros en el slot)."); }
                        catch { }
                    }
                    if (!_verified && _placed.Count > 0 && ModDiagnostics.Enabled && !_scanMissing && !CustomSlimes.ChartStartup.Active)
                    {
                        _verified = true;
                        var keys = new System.Collections.Generic.List<string>();
                        foreach (var kv in _placed) if (kv.Value != null && string.IsNullOrEmpty(kv.Value.NativeId)) keys.Add(kv.Value.Zone + "/" + kv.Value.Key);
                        try { if(keys.Count!=0) SceneModelStore.VerifyPlacedAssets(keys); } catch { }
                    }
                }
                else if (!floorsUrgent && _prevFrontLoad) RestoreGpuSettings();
                return;
            }

            bool frontLoad = floorsUrgent && !SceneBuilderTool.HasGhost;

            if (frontLoad && !_prevFrontLoad)
            {
                _prevFrontLoad = true;
                SceneModelStore.SetFrontLoadMode(true);
                try { _savedTimeSlice = QualitySettings.asyncUploadTimeSlice; QualitySettings.asyncUploadTimeSlice = Math.Min(2, _savedTimeSlice); } catch { }
            }
            else if (!frontLoad && _prevFrontLoad) RestoreGpuSettings();

            if (!_walkTimed && ArrivalTerrainReady && !UI.StructureManager.HasPendingFloorRestore())
            {
                _walkTimed = true;
                try { ModEntry.LogInfo($"[Carga] Pisos/montañas listos en {(now - _arrivalSince):0.0}s."); } catch { }
            }

            float budget;
            int cap;
            bool headroom=Time.unscaledDeltaTime<.0165f && !SceneBuilderTool.HasGhost;
            if (floorsUrgent || frontLoad)
            {
                budget = Mathf.Min(PerformanceMode.SpawnBudgetFrontLoad, Time.unscaledDeltaTime > .023f ? .0011f : headroom ? .0034f : .0022f);
                cap = Mathf.Min(PerformanceMode.SpawnCapFrontLoad, headroom ? 16 : 10);
            }
            else
            {
                budget = Mathf.Min(headroom ? .0022f : .00125f, PerformanceMode.SpawnBudgetNormal) *
                    Mathf.Clamp01(0.025f / Mathf.Max(0.001f, Time.unscaledDeltaTime));
                cap = SceneBuilderTool.HasGhost || Time.unscaledDeltaTime > .025f ? 2 : headroom ? 12 : 8;
            }
            if(CustomSlimes.ChartStartup.Active && !SceneBuilderTool.HasGhost){
                // Reserve frame time for Unity's loader animation and GPU uploads.
                bool fast=PerformanceMode.Current==PerformanceMode.Level.Rapido;
                float ceiling=fast?.006f:PerformanceMode.Current==PerformanceMode.Level.Modesto?.0016f:.0036f;
                budget=Mathf.Clamp(.024f-Time.unscaledDeltaTime,.0012f,ceiling);
                cap=headroom?(fast?30:16):10;
            }else if(PerformanceMode.Current==PerformanceMode.Level.Modesto){
                budget=Math.Min(budget,.001f);cap=Math.Min(cap,5);
            }
            ConsumeWorkList(frameStart - NativeSceneLoader.FrameCost, budget, cap);
        }

        private static float nextColliderRepair;
        private static bool HasMissingWalkables(float now)
        {
            foreach (var kv in _placed)
            {
                var p = kv.Value;
                if (p == null || p.Editing || (p.LiveInstanceId != 0 && !p.MissingTerrainCollider && !PlacedCellStreamer.IsParked(p))) continue;
                if (!PlacedCellStreamer.IsDestination(p.Position) &&
                    !PlacedCellStreamer.NearArrival(p.Position,true,Math.Max(Math.Abs(p.ScaleMul.x),Math.Abs(p.ScaleMul.z)))) continue;
                if (!PlacedCellStreamer.IsWalkable(p) || !PlacedCellStreamer.ShouldHydrate(p)) continue;
                // A parked root still has an instance ID, but its colliders are inactive.
                if (PlacedCellStreamer.IsParked(p)) return true;
                if(p.MissingTerrainCollider && p.LiveInstanceId!=0 && now>=nextColliderRepair &&
                    !NativeSceneLoader.HeavyFrame && (CustomSlimes.ChartStartup.Active || PrioritizingFloors)){
                    nextColliderRepair=now+.25f;
                    RepairArrivalCollider(p);
                    if(!p.MissingTerrainCollider)continue;
                }
                return true;
            }
            return false;
        }

        private static void RepairArrivalCollider(PlacedSceneModel nearest)
        {
            if(nearest.LinkedObject==null)return;
            var info=SceneModelLibrary.FindModel(nearest.Zone,nearest.Key);
            if(info==null)return;
            try{
                SceneModelLibrary.EnsurePlacedColliders(nearest.LinkedObject,info);
                nearest.MissingTerrainCollider=!SceneModelLibrary.HasSolidCollider(nearest.LinkedObject);
            }catch(Exception ex){ModEntry.LogErrorOnce("Terrain.ArrivalCollider",ex);}
        }

        internal static bool HasPendingTerrainNear(Vector3 point)
        {
            foreach (var p in _placed.Values)
            {
                if (p == null || p.Editing || (p.LiveInstanceId != 0 && !p.MissingTerrainCollider && !PlacedCellStreamer.IsParked(p))) continue;
                var offset = p.Position - point;
                if (Math.Abs(offset.y) < 100f && offset.x * offset.x + offset.z * offset.z < 100f * 100f &&
                    CustomSlimes.OceanWorlds.Allows(p.Position) && PlacedCellStreamer.IsWalkable(p))
                    return true;
            }
            return false;
        }

        /// <summary>Arma la lista de pendientes lista-para-spawnear, ordenada (pisos primero, luego por cercanía).
        /// Barato de consumir después. Solo se llama cuando la cola se agota o cada ~1s.</summary>
        private static readonly HashSet<string> PendingLegacyKeys = new();
        private static readonly List<PlacedSceneModel> Scan = new();
        private static readonly HashSet<NativeSceneIndex.Source> DeferredSources = new();
        private static bool _scanning, _scanFloors, _scanMissing;
        private static readonly PriorityQueue<PlacedSceneModel,(int,float,int)> Plan=new();
        private static readonly Queue<NativeSceneIndex.Source> deferredQueue=new();
        private static readonly Dictionary<(string,string),(string catalogKey,bool native,SceneModelInfo info)> scanModels=new();
        private static int _scanIndex, _planIndex;
        private static void EndScan()
        {
            _scanning=false;
            Scan.Clear();
            DeferredSources.Clear();
            deferredQueue.Clear();
            scanModels.Clear();
            availableSources.Clear();
            Plan.Clear();
            _scanIndex=0; _planIndex=-1;
        }
        private static bool RebuildWorkList(float now)
        {
            var pendKeys=PendingLegacyKeys;
            if(!_scanning)
            {
                _lastRebuild=now;
                _scanMissing=false;
                _deferredProps=false;
                _scanFloors=FloorsFirst;
                UpdatePlayerPos();
                _workList.Clear(); _workCursor=0;
                Waiting.Clear(); _waitingCount=0;
                pendKeys.Clear();
                Scan.AddRange(_placed.Values);
                _planIndex=-1;
                _scanning=true;
            }
            bool floorsFirst=_scanFloors;
            bool loadingTerrain=CustomSlimes.ChartStartup.Active && floorsFirst;
            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/
                (loadingTerrain?300:CustomSlimes.ChartStartup.Active && Time.unscaledDeltaTime<.022f?600:1500);
            int limit=Math.Min(Scan.Count,_scanIndex+(loadingTerrain?960:320));
            while(_scanIndex<limit)
            {
                if((_scanIndex & 15)==0 && System.Diagnostics.Stopwatch.GetTimestamp()>=end)return false;
                var p=Scan[_scanIndex++];
                if(p==null || !_placed.TryGetValue(p.UniqueId,out var live) || live!=p)continue;
                // Destroyed Unity roots are detected incrementally by PlacedSceneRenderBudget.
                if(p.Editing || p.LiveInstanceId!=0)continue;
                if(floorsFirst && !PlacedCellStreamer.IsWalkable(p)){
                    _deferredProps=true;
                    continue;
                }
                if(!PlacedCellStreamer.ShouldHydrate(p))
                {
                    // Only retain nearby expansion templates from zones already being opened.
                    // This avoids another activation on every 32 m cell crossing.
                    if(p.NativeId!=null && p.UniqueId.StartsWith("area_scene_",StringComparison.Ordinal) &&
                       (p.Position-_playerPos).sqrMagnitude<=195f*195f && CustomSlimes.OceanWorlds.Allows(p.Position))
                    {
                        var nearby=NativeSceneLoader.Index?.Find(p.Zone,p.Key,p.NativeId);
                        if(nearby!=null && !nearby.Prefab && DeferredSources.Add(nearby))deferredQueue.Enqueue(nearby);
                    }
                    continue;
                }
                _scanMissing=true;
                if(retryAt.TryGetValue((p.Zone,p.Key,p.NativeId),out float retry) && now<retry)continue;
                // Repeated grass and rock instances share one catalog lookup per restore pass.
                if (!scanModels.TryGetValue((p.Zone,p.Key),out var model))
                {
                    string catalogKey=p.Zone+"/"+p.Key;
                    bool indexed=NativeSceneLoader.Index?.Find(p.Zone,p.Key)!=null;
                    var info=SceneModelLibrary.FindExactModel(p.Zone,p.Key);
                    if (info==null && !indexed && _terrainIndexChecked.Add(catalogKey))
                    {
                        SceneModelStore.EnsureMapModelIndexed(p.Zone,p.Key);
                        info=SceneModelLibrary.FindExactModel(p.Zone,p.Key);
                    }
                    if (info==null)
                    {
                        SceneModelLibrary.SeedFromDisk(p.Zone,p.Key,SceneModelLibrary.Classify(p.Key));
                        info=SceneModelLibrary.FindModel(p.Zone,p.Key);
                    }
                    if (info==null || !SceneModelLibrary.CanSpawn(info))
                    {
                        retryAt[(p.Zone,p.Key,p.NativeId)]=now+1.5f;
                        continue;
                    }
                    model=(catalogKey,indexed,info);
                    scanModels[(p.Zone,p.Key)]=model;
                }
                bool walk=PlacedCellStreamer.IsWalkable(p);
                var (ck,native,resolved)=model;
                if (!native && (walk || now - _ctxSince >= 2f))
                {
                    if (_ownedChecked.Add(ck)) { try { SceneModelLibrary.EnsureOwnedCopy(resolved); } catch { } }
                }
                bool destination = PlacedCellStreamer.IsDestination(p.Position);
                p.SpawnPriority = walk ? (destination ? 0 : 1) : (destination ? 3 : 4);
                p.SortKey = PlacedCellStreamer.ArrivalDistanceSquared(p.Position, _playerPos);
                if(!destination){
                    float reach=PlacedCellStreamer.ExpansionReach(walk,Math.Max(Math.Abs(p.ScaleMul.x),Math.Abs(p.ScaleMul.z)));
                    if(p.SortKey>reach*reach)p.SpawnPriority=walk?2:5;
                }
                Plan.Enqueue(p,(p.SpawnPriority,p.SortKey,_scanIndex));
                if (!native) pendKeys.Add(ck);
            }
            if(_scanIndex<Scan.Count)return false;
            // Heap work shares the frame budget with scanning, including the final slice.
            if(_planIndex<0)_planIndex=0;
            while(Plan.Count>0)
            {
                if((_planIndex & 7)==0 && System.Diagnostics.Stopwatch.GetTimestamp()>=end)return false;
                _planIndex++;
                var candidate=Plan.Dequeue();
                if(!WaitForSource(candidate))_workList.Add(candidate);
            }
            while(deferredQueue.Count>0)
            {
                if(System.Diagnostics.Stopwatch.GetTimestamp()>=end)return false;
                NativeSceneLoader.JoinPending(deferredQueue.Dequeue());
            }
            EndScan();
            if (pendKeys.Count == 0) return true;
            // Descomprimir texturas DESPUÉS de spawnear pisos: si lo hacemos ahora, el jugador se cae.
            if (now - _ctxSince >= 10f) return true;
            if (_workList.Count>0 && _workList[0].SpawnPriority<=1) return true;
            if (!CustomSlimes.ChartStartup.Active) return true;
            try { SceneModelStore.PreloadTextureFor(pendKeys); } catch { }
            // Pre-buscar los SHADERS reales de lo colocado → la reconstrucción los encuentra al toque (menos
            // fallback Unlit blanco/gris; el material se ve bien antes).
            try { SceneModelStore.PreloadShadersFor(pendKeys); } catch { }
            return true;
        }

        /// <summary>Spawnea de la cola hasta llenar el budget de tiempo o el tope de cantidad. O(spawneados) por frame.</summary>
        private static void ConsumeWorkList(long start, float budget, int maxCount)
        {
            long deadline = start + (long)(budget * System.Diagnostics.Stopwatch.Frequency);
            int attempted = 0;
            float now=Time.realtimeSinceStartup;
            while (_workCursor < _workList.Count && attempted < maxCount)
            {
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline) break;
                var p = _workList[_workCursor++];
                attempted++;
                if (p.Editing || p.LinkedObject != null || !PlacedCellStreamer.ShouldHydrate(p) ||
                    !_placed.TryGetValue(p.UniqueId, out var current) || current != p) continue;
                if(FloorsFirst && !PlacedCellStreamer.IsWalkable(p)){_deferredProps=true;continue;}
                var key=(p.Zone,p.Key,p.NativeId);
                if(retryAt.TryGetValue(key,out float when) && when>now)continue;
                var info = SceneModelLibrary.FindModel(p.Zone, p.Key);
                if (info == null || !SceneModelLibrary.CanSpawn(info)) continue;
                RespawnOneInternal(p, info);
                if(p.LiveInstanceId==0)retryAt[key]=now+.7f;
                else retryAt.Remove(key);
            }
        }

        private static void RestoreGpuSettings()
        {
            _prevFrontLoad = false;
            SceneModelStore.SetFrontLoadMode(false);
            try { QualitySettings.asyncUploadTimeSlice = _savedTimeSlice; } catch { }
        }

        private static void UpdatePlayerPos()
        {
            try
            {
                if (Time.realtimeSinceStartup - _lastPlayerPosTime > 0.15f)
                {
                    _lastPlayerPosTime = Time.realtimeSinceStartup;
                    try
                    {
                        var player = Il2Cpp.SceneContext.Instance?.Player;
                        if (player != null) { _playerPos = player.transform.position; return; }
                    }
                    catch { }
                    var go = GameObject.FindGameObjectWithTag("Player");
                    if (go != null) { _playerPos = go.transform.position; return; }
                    var cam = ModEntry.GetMainCamera();
                    if (cam != null) _playerPos = cam.transform.position;
                }
            }
            catch { }
        }

        // Keep resident meshes stable across scene loads. Only the explicit texture
        // refresh requests a replacement. Missing dependencies are handled by the sweep.
        private static float _nextRefresh;
        private static float _nextAdoption;
        private static readonly HashSet<PlacedSceneModel> Moved = new();
        private static readonly Queue<PlacedSceneModel> BoundsUpdates = new();
        private static int _lastMoveFrame=-1;
        private static float _refreshBoundsAt;

        // A drag can send hundreds of transforms per second. Recompute each final
        // world bound once, with a cap on work for large multi-selections.
        private static void RefreshMovedBounds()
        {
            long end = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 2000;
            for (int i = 0; i < 8 && BoundsUpdates.TryDequeue(out var p); i++)
            {
                Moved.Remove(p);
                if (!_placed.TryGetValue(p.UniqueId, out var current) || current != p || p.LinkedObject == null) continue;
                PlacedSceneRenderBudget.RefreshBounds(p);
                SurfaceGrass.Track(p, true);
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= end) break;
            }
        }

        public static void ProcessMaintenance()
        {
            if(NativeSceneLoader.HeavyFrame)return;
            float now = Time.realtimeSinceStartup;
            if (BoundsUpdates.Count > 0 && now >= _refreshBoundsAt) RefreshMovedBounds();
            if (_placed.Count == 0 || now < _placementQuietUntil) return;
            if (AssetAdoptions.Count > 0 && now >= _nextAdoption)
            {
                _nextAdoption = now + 0.12f;
                var go = AssetAdoptions.Dequeue();
                if (go != null) OwnedAssetCache.Adoptar(go);
                return;
            }
            if (SceneBuilderTool.HasGhost || PendingSpawns > 0) return;
            EnsureCollidersSweep();
            if (RefreshQueue.Count > 0 && now >= _nextRefresh)
            {
                _nextRefresh = now + .10f;
                ProcessRefreshQueue();
            }
        }

        // ── PRUEBA F7: exagerar el ramp de TODO lo colocado (+40 / volver) para ver a simple vista si el ramp
        // controla el aspecto. Si al presionar F7 el mundo cambia dramáticamente → el ramp ES la palanca. Si no
        // cambia nada → el ramp no afecta el síntoma visible y hay que buscar en otro lado.
        private static bool _extremeRamp;
        public static void DebugToggleExtremeRamp()
        {
            _extremeRamp = !_extremeRamp;
            float d = _extremeRamp ? 40f : -40f;
            int n = 0;
            foreach (var kv in _placed)
            {
                var go = kv.Value != null ? kv.Value.LinkedObject : null;
                if (go == null) continue;
                try { SceneModelLibrary.ApplyHeightRampOffset(go, d); n++; } catch { }
            }
            try { ModEntry.LogInfo($"[RampTest] EXTREMO={_extremeRamp} (deltaY {(d > 0 ? "+" : "")}{d}) aplicado a {n} props colocados → ¿cambió algo a simple vista?"); } catch { }
        }

        // Barrido incremental de colisiones (cursor por el dict) para no recorrer todo cada frame.
        private static float _colSweepThrottle;
        private static readonly System.Collections.Generic.List<string> _colSweepKeys = new System.Collections.Generic.List<string>();
        private static int _colSweepCursor;
        private static int _rescued;
        private static int _rescueDiag = 5;
        private static bool _verified;   // la verificación de assets en disco corre 1 sola vez por sesión

        /// <summary>True si el objeto colocado quedó ROTO porque el juego descargó la zona de la que se clonó:
        /// sus renderers perdieron la malla o el material (referencias muertas) → hay que rehacerlo desde disco.</summary>
        private static bool IsBroken(GameObject go)
        {
            try
            {
                // Effects and empty helper renderers may legitimately have no material.
                // Recover a mesh only if all of its visible geometry is unusable.
                bool missing=false;
                foreach(var r in go.GetComponentsInChildren<MeshRenderer>(true)){
                    if(!r || !r.enabled)continue;
                    var filter=r.GetComponent<MeshFilter>();
                    if(!filter)continue;
                    if(filter.sharedMesh && r.sharedMaterial)return false;
                    missing=true;
                }
                return missing;
            }
            catch { return false; }
        }

        private static bool CropMeshLost(GameObject crop)
        {
            bool hasMeshRenderers = false;
            foreach (var renderer in crop.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null) continue;
                hasMeshRenderers = true;
                if (filter.sharedMesh != null && renderer.sharedMaterial != null) return false;
            }
            return hasMeshRenderers;
        }

        private static void EnsureCollidersSweep()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _colSweepThrottle) return;
            _colSweepThrottle = now + 0.05f;
            if (_colSweepCursor >= _colSweepKeys.Count)
            { _colSweepKeys.Clear(); _colSweepKeys.AddRange(_placed.Keys); _colSweepCursor = 0; }
            int budget = 1;
            while (_colSweepCursor < _colSweepKeys.Count && budget-- > 0)
            {
                var k = _colSweepKeys[_colSweepCursor++];
                if (!_placed.TryGetValue(k, out var p) || p == null || p.Editing || !p.LinkedObject || !p.LinkedObject.activeInHierarchy) continue;

                // RESCATE al cambiar de zona: lo colocado se clona de la instancia VIVA del juego (para que se vea
                // perfecto), así que comparte sus mallas/materiales. Cuando SR2 DESCARGA esa zona los destruye y el
                // objeto queda roto/invisible ("los modelos se pierden al ir a otra zona"). Lo detectamos y lo
                // marcamos para re-spawnear: sin Sample vivo, UpdateRetry lo reconstruye desde la copia de DISCO
                // (independiente del juego) → sobrevive el cambio de zona.
                if(NaturalNodes.IsNode(p.Zone,p.Key))continue; // Harvested nodes legitimately have no mesh.
                if (ConsumableCatalog.IsConsumableZone(p.Zone) ? CropMeshLost(p.LinkedObject) : IsBroken(p.LinkedObject))
                {
                    try { UnityEngine.Object.Destroy(p.LinkedObject); } catch { }
                    p.LinkedObject = null;
                    RequestSpawnRebuild();
                    _rescued++;
                    if (_rescueDiag > 0) { _rescueDiag--; try { ModEntry.LogInfo($"[Rescate] '{p.Key}' se rompio al descargar su zona → reconstruyendo desde disco."); } catch { } }
                    continue;
                }

                var info = SceneModelLibrary.FindModel(p.Zone, p.Key);
                if (info == null || !SceneModelLibrary.ShouldCollide(info)) continue;
                try
                {
                    SceneModelLibrary.EnsurePlacedColliders(p.LinkedObject, info);
                    if (p.MissingTerrainCollider)
                        p.MissingTerrainCollider = !SceneModelLibrary.HasSolidCollider(p.LinkedObject);
                }
                catch { }
            }
        }

        /// <summary>Devuelve el objeto COLOCADO vivo más cercano a 'pos' dentro de maxDist (para engancharse borde a
        /// borde con él en el modo grilla). Barato: solo compara posiciones. 'exclude' se ignora (p.ej. el fantasma).</summary>
        public static GameObject FindNearestPlacedObject(Vector3 pos, float maxDist, GameObject exclude = null)
        {
            GameObject best = null; float bestSq = maxDist * maxDist;
            foreach (var kv in _placed)
            {
                var go = kv.Value.LinkedObject;
                if (go == null || go == exclude) continue;
                float d = (go.transform.position - pos).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = go; }
            }
            return best;
        }

        public static void ResetLinksForSceneChange()
        {
            EndLiveGesture();
            foreach (var kv in _placed) kv.Value.LinkedObject = null;
        }

        /// <summary>Destruye los clones colocados y los deja para re-spawnear (UpdateRetry) desde la fuente FRESCA
        /// → aplica las texturas nuevas a lo ya colocado sin reiniciar. Para "Actualizar texturas".</summary>
        public static void RespawnAll()
        {
            foreach (var kv in _placed)
            {
                try
                {
                    if (kv.Value?.LinkedObject != null) UnityEngine.Object.Destroy(kv.Value.LinkedObject);
                    if (kv.Value?.EditingObject != null) UnityEngine.Object.Destroy(kv.Value.EditingObject);
                }
                catch { }
                if (kv.Value != null) kv.Value.LinkedObject = null;
            }
        }

        private static readonly Queue<string> RefreshQueue = new Queue<string>();
        private static readonly HashSet<string> RefreshPending = new HashSet<string>();

        /// <summary>Encola únicamente representaciones residentes; no hidrata celdas que estaban descargadas.</summary>
        public static void RespawnMatching(System.Collections.Generic.HashSet<string> keys)
        {
            if (keys == null || keys.Count == 0) return;
            foreach (var kv in _placed)
            {
                var p = kv.Value;
                if (p?.LinkedObject != null && keys.Contains(p.Zone + "/" + p.Key) && RefreshPending.Add(kv.Key))
                    RefreshQueue.Enqueue(kv.Key);
            }
        }

        private static void ProcessRefreshQueue()
        {
            if (RefreshQueue.Count == 0) return;
            string id = RefreshQueue.Dequeue();
            RefreshPending.Remove(id);
            if (!_placed.TryGetValue(id, out var p) || !p.LinkedObject || !p.LinkedObject.activeInHierarchy || p.Editing || ConsumableCatalog.IsConsumableZone(p.Zone)) return;
            var info = SceneModelLibrary.FindModel(p.Zone, p.Key);
            if (info?.Sample == null) return;
            var old = p.LinkedObject;
            GameObject fresh = null;
            try
            {
                bool solid = SceneModelLibrary.ShouldCollide(info);
                fresh = SceneModelLibrary.Spawn(info, p.Position, p.Rotation, p.Scale, addColliders: solid,
                    activate: false, scaleMul: p.ScaleMul);
                if (fresh == null || !MatchesRenderDependencies(info.Sample.gameObject, fresh)) return;
                if (solid && SceneModelLibrary.HasSolidCollider(old) && !SceneModelLibrary.HasSolidCollider(fresh))
                    return;
                if(TryWorldSize(old,out var a) && TryWorldSize(fresh,out var b)){
                    float Ratio(float x,float y)=>x>.001f&&y>.001f?x/y:1f;
                    var ratio=new Vector3(Ratio(a.x,b.x),Ratio(a.y,b.y),Ratio(a.z,b.z));
                    fresh.transform.localScale=Vector3.Scale(fresh.transform.localScale,ratio);
                }
                p.BuiltFromDisk=SceneModelLibrary.LastSpawnOwned;
                fresh.SetActive(true);
                p.LinkedObject = fresh;
                p.NativeScale = NativeFromLive(fresh.transform.localScale, p.ScaleMul);
                fresh = null; // la instancia tiene dueño desde este punto
                old.SetActive(false);
                UnityEngine.Object.Destroy(old);
                CustomSlimes.WorldMapLayer.RefreshSurface(id);
                SceneThumbnailRenderer.InvalidateMatching(new HashSet<string> { p.Zone + "/" + p.Key });
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneBuilder.Refresh:" + p.Key, ex); }
            finally { if (fresh != null) UnityEngine.Object.Destroy(fresh); }
        }

        private static bool MatchesRenderDependencies(GameObject source, GameObject clone)
        {
            var expected = source.GetComponentsInChildren<Renderer>(true);
            var actual = clone.GetComponentsInChildren<Renderer>(true);
            if (expected.Length == 0 || expected.Length != actual.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                var src = expected[i];
                var dst = actual[i];
                if (src == null || dst == null || src.enabled != dst.enabled ||
                    src.shadowCastingMode != dst.shadowCastingMode || src.receiveShadows != dst.receiveShadows ||
                    src.renderingLayerMask != dst.renderingLayerMask) return false;
                var expectedMats = src.sharedMaterials;
                var actualMats = dst.sharedMaterials;
                if (expectedMats.Length != actualMats.Length) return false;
                for (int m = 0; m < expectedMats.Length; m++)
                {
                    var a = expectedMats[m];
                    var b = actualMats[m];
                    if (a == null ? b != null : b == null || a.shader == null || a.shader != b.shader) return false;
                    if (a == null) continue;
                    foreach (var prop in a.GetTexturePropertyNameIDs())
                        if (a.GetTexture(prop) != null && b.GetTexture(prop) == null) return false;
                }
            }
            return true;
        }

        public static void DestroyAndClearAll()
        {
            NativeSceneLoader.Reset();
            SceneModelLibrary.ResetLiveLookups();
            SceneSolidTool.Reset();
            NaturalNodes.Reset();
            SceneCropHarvest.Reset();
            SceneLiquids.Reset();
            SurfaceGrass.Reset();
            SceneFinish.Clear();
            MeshOverrideStore.ResetIndex();
            foreach (var kv in _placed)
            {
                try
                {
                    if (kv.Value?.LinkedObject != null) UnityEngine.Object.Destroy(kv.Value.LinkedObject);
                    if (kv.Value?.EditingObject != null) UnityEngine.Object.Destroy(kv.Value.EditingObject);
                }
                catch { }
            }
            _placed.Clear();
            _dupQ.Clear();
            pendingCopies.Clear();
            nextColliderRepair=0;
            PlacedSceneRenderBudget.Clear();
            PlacedCellStreamer.Clear();
            AssetAdoptions.Clear();
            BoundsUpdates.Clear();
            Moved.Clear();
            EndScan();
            _workList.Clear();
            Waiting.Clear();
            _waitingCount = 0;
            _workCursor = 0;
            _ctxSince = _arrivalSince = -1f;
            _timed = _verified = _walkTimed = false;
            _walkMissing=0;_floorPhase=-1f;_deferredProps=false;
            _idleUntil=_checkWalkAt=_lastPlayerPosTime=0;
            _ownedChecked.Clear();
            _terrainIndexChecked.Clear();
            retryAt.Clear();
            PendingLegacyKeys.Clear();
            _colSweepKeys.Clear();
            _colSweepCursor = 0;
            _nextRefresh = 0;
            RequestSpawnRebuild();
            if (_prevFrontLoad) RestoreGpuSettings();
            RefreshQueue.Clear();
            RefreshPending.Clear();
        }

        public static int Count => _placed.Count;

        /// <summary>Datos livianos de un modelo colocado (para la herramienta de escena: seleccionar/mover/borrar).</summary>
        public struct PlacedRef
        {
            public bool Valid;
            public string UniqueId, Zone, Key;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Scale;
            public Vector3 ScaleMul;
        }

        /// <summary>Encuentra el modelo COLOCADO al que pertenece un transform golpeado por un raycast (sube por los
        /// padres hasta el LinkedObject de algún colocado). default si no es nuestro.</summary>
        private static PlacedRef ToRef(PlacedSceneModel p)
        {
            if (p == null) return default;
            var mul = p.ScaleMul.sqrMagnitude > 0.00001f ? p.ScaleMul : Vector3.one * (p.Scale <= 0f ? 1f : p.Scale);
            return new PlacedRef
            {
                Valid = true, UniqueId = p.UniqueId, Zone = p.Zone, Key = p.Key,
                Position = p.Position, Rotation = p.Rotation, Scale = p.Scale, ScaleMul = mul
            };
        }

        public static PlacedRef FindPlacedByTransform(Transform hit)
        {
            for (Transform t = hit; t != null; t = t.parent)
            {
                var model = PlacedSceneRenderBudget.FindByRoot(t.gameObject);
                if (model != null) return ToRef(model);
            }
            return default;
        }

        /// <summary>Fallback de selección para modelos SIN collider (vegetación): el colocado cuyo bounding-box de
        /// renderers cruza el rayo de la mira y está más cerca. Así también se pueden agarrar plantas.</summary>
        public static PlacedRef FindPlacedByRayBounds(Ray ray,int liquid=0,float distance=500f) =>
            ToRef(PlacedSceneRenderBudget.FindByRay(ray,distance,liquid));

        /// <summary>UniqueId del modelo colocado cuyo GameObject raíz es el dado (null si no es nuestro).
        /// Lo usa el Ctrl+Z para saber QUÉ acaba de colocarse y poder deshacerlo.</summary>
        public static string UidOf(GameObject obj)
            => PlacedSceneRenderBudget.FindByRoot(obj)?.UniqueId;

        /// <summary>Quita un modelo colocado encontrándolo por su GameObject raíz (para el modo borrar escena).</summary>
        public static bool RemoveByGameObject(GameObject obj)
        {
            var uid = UidOf(obj);
            if (uid == null) return false;
            RemovePlaced(uid);
            return true;
        }

        /// <summary>Quita un modelo colocado (destruye el clon del mundo + lo borra del slot). Para "agarrar"/borrar.</summary>
        public static void RemovePlaced(string uid)
        {
            RemoveFromWorld(uid);
            try { SaveData.ModDataManager.RemoveSceneModel(uid); } catch { }
        }

        internal static void RemoveFromWorld(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return;
            SceneSolidTool.Forget(uid);
            if (_placed.TryGetValue(uid, out var p))
            {
                try { if (p != null && p.LinkedObject != null) UnityEngine.Object.Destroy(p.LinkedObject); } catch { }
                try { if (p?.EditingObject != null) UnityEngine.Object.Destroy(p.EditingObject); } catch { }
                if (p != null) p.LinkedObject = null;
                _placed.Remove(uid);
            }
        }

        internal static void RestoreSolidOperand(PlacedSceneModel entry)
        {
            if (entry == null || _placed.ContainsKey(entry.UniqueId)) return;
            _placed.Add(entry.UniqueId, entry);
            PersistPlaced(entry);
            RequestSpawnRebuild();
        }

        private static readonly System.Collections.Generic.List<GameObject> _liveBuf = new System.Collections.Generic.List<GameObject>();

        /// <summary>Los objetos vivos de los modelos colocados.</summary>
        /// <remarks>
        /// Lo usa el encaje por bordes. Hace falta porque estos modelos NO tienen collider — son mallas
        /// horneadas — y por eso la busqueda por fisica no los encontraba nunca.
        /// </remarks>
        public static System.Collections.Generic.List<GameObject> LiveObjects()
        {
            _liveBuf.Clear();

            foreach (var kv in _placed)
            {
                var p = kv.Value;
                if (p == null || p.LinkedObject == null) continue;
                _liveBuf.Add(p.LinkedObject);
            }

            return _liveBuf;
        }

        /// <summary>Todos los colocados como PlacedRef (para prefabs: incluir modelos de escena en la caja).</summary>
        public static System.Collections.Generic.List<PlacedRef> AllPlaced()
        {
            var list = new System.Collections.Generic.List<PlacedRef>();
            foreach (var kv in _placed)
            {
                var p = kv.Value; if (p == null) continue;
                list.Add(new PlacedRef { Valid = true, UniqueId = p.UniqueId, Zone = p.Zone, Key = p.Key, Position = p.Position, Rotation = p.Rotation, Scale = p.Scale });
            }
            return list;
        }

        /// <summary>Acceso interno a registros vivos (streaming por celdas).</summary>
        internal static IEnumerable<PlacedSceneModel> AllPlacedInternal() => _placed.Values;

        internal static PlacedSceneModel FindPlacedInternal(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            _placed.TryGetValue(uid, out var p);
            return p;
        }

        /// <summary>Rehidrata un registro sin GO (streaming). Conserva tamaño si había bounds previos.</summary>
        private static void RespawnOneInternal(PlacedSceneModel p, SceneModelInfo info)
        {
            if (p == null || p.Editing || p.LinkedObject != null || FindPlacedInternal(p.UniqueId) != p) return;
            if (info == null) return;
            bool wantsCol = SceneModelLibrary.ShouldCollide(info);
            var mul = p.ScaleMul.sqrMagnitude > 0.00001f ? p.ScaleMul : Vector3.one * (p.Scale <= 0f ? 1f : p.Scale);
            var go = SceneModelLibrary.Spawn(info, p.Position, p.Rotation, 1f, park: true, addColliders: wantsCol,
                scaleMul: mul, nativeId: p.NativeId);
            if (go == null) return;
            p.ScaleMul = mul;
            p.NativeScale = NativeFromLive(go.transform.localScale, mul);
            p.BuiltFromDisk = SceneModelLibrary.LastSpawnOwned;
            MeshOverrideStore.ApplyTo(go, p.UniqueId);
            p.LinkedObject = go;
            PlacedCellStreamer.MarkResident(p.UniqueId);
        }

        /// <summary>Tamaño world de un GO (para swap disco→vivo sin cambiar escala aparente).</summary>
        private static bool TryWorldSize(GameObject go, out Vector3 size)
        {
            size = Vector3.zero;
            try
            {
                var rends = go.GetComponentsInChildren<Renderer>(true);
                if (rends == null || rends.Length == 0) return false;
                Bounds b = default; bool has = false;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i]; if (r == null) continue;
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
                if (!has) return false;
                size = b.size;
                return size.x > 0.0001f || size.y > 0.0001f || size.z > 0.0001f;
            }
            catch { return false; }
        }

        /// <summary>Set de "zona/key" de TODO lo colocado (para conservar su geometría al borrar el catálogo).</summary>
        public static System.Collections.Generic.HashSet<string> PlacedKeys()
        {
            var set = new System.Collections.Generic.HashSet<string>();
            foreach (var kv in _placed) { var p = kv.Value; if (p != null) set.Add(p.Zone + "/" + p.Key); }
            return set;
        }
    }
}
