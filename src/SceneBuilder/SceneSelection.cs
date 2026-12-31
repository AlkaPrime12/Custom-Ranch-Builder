using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.Placement;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Multiselección de modelos ya colocados. Ctrl+click suma, click suelto reemplaza,
    /// Ctrl+D duplica, gizmos mueven/rotan/escalan el grupo junto.</summary>
    internal static class SceneSelection
    {
        public struct Snap
        {
            public string Uid;
            public Vector3 Pos, ScaleMul;
            public Quaternion Rot;
        }

        private static readonly List<string> _uids = new List<string>();
        private static readonly Dictionary<string, Snap> _snap = new Dictionary<string, Snap>();
        private static List<string> _duplicateBatch;
        private static readonly HashSet<string> members=new();
        private static Bounds cachedBounds;
        private static Quaternion cachedRotation;
        private static int expires,orientedUntil;
        private static Quaternion orientedFrame;
        private static Vector3 orientedCenter,orientedExtents;
        internal static void Invalidate()=>expires=orientedUntil=0;

        internal static bool BuildingCopies=>SceneBuilderManager.PendingBatch(_duplicateBatch);
        public static int Count => _uids.Count;
        public static bool HasAny => _uids.Count > 0;
        public static IReadOnlyList<string> Uids => _uids;

        internal static string[] PaintTargets()
        {
            var models = new List<string>(_uids.Count);
            foreach (var uid in _uids)
                if (SceneBuilderManager.FindPlacedInternal(uid) != null) models.Add(uid);
            return models.ToArray();
        }

        public static bool Contains(string uid)
            => !string.IsNullOrEmpty(uid) && members.Contains(uid);

        public static void Clear()
        {
            _uids.Clear();members.Clear();Invalidate();
            _snap.Clear();
            _duplicateBatch = null;
        }

        public static void Replace(SceneBuilderManager.PlacedRef r)
        {
            _uids.Clear();members.Clear();Invalidate();
            _duplicateBatch = null;
            if (r.Valid && !string.IsNullOrEmpty(r.UniqueId)) AddUid(r.UniqueId);
        }

        public static void Toggle(SceneBuilderManager.PlacedRef r)
        {
            if (!r.Valid || string.IsNullOrEmpty(r.UniqueId)) return;
            _duplicateBatch = null;
            int i = members.Contains(r.UniqueId)?_uids.IndexOf(r.UniqueId):-1;
            if (i >= 0){_uids.RemoveAt(i);members.Remove(r.UniqueId);Invalidate();}
            else AddUid(r.UniqueId);
        }

        public static void AddUid(string uid)
        {
            if (string.IsNullOrEmpty(uid) || !members.Add(uid)) return;
            Invalidate();
            _uids.Add(uid);
        }

        internal static void SetGroup(List<string> ids,bool add){
            if(!add)Clear();
            _duplicateBatch=null;
            foreach(string uid in ids)AddUid(uid);
        }

        internal static void SelectCopies(List<string> created)
        {
            SetGroup(created,false);
            _duplicateBatch=created;
        }

        internal static void AddFromDuplicate(List<string> batch, string uid)
        {
            if (ReferenceEquals(batch, _duplicateBatch)) AddUid(uid);
        }

        internal static bool TryGet(string uid, out Vector3 pos, out Quaternion rot, out Vector3 scale, out GameObject go) =>
            SceneBuilderManager.TryGet(uid, out pos, out rot, out scale, out go) ||
            UI.StructureManager.TryGetPlacement(uid, out pos, out rot, out scale, out go);

        internal static bool Apply(string uid, Vector3 pos, Quaternion rot, Vector3 scale){
            Invalidate();
            return SceneBuilderManager.ApplyLive(uid, pos, rot, scale) || UI.StructureManager.ApplyPlacement(uid, pos, rot, scale);
        }

        internal static void Remove(string uid)
        {
            if (UI.StructureManager.GetSnapshot(uid) != null) UI.StructureManager.DeleteStructure(uid);
            else SceneBuilderManager.RemovePlaced(uid);
        }

        internal static bool TryWorldBoundsOf(string uid, out Bounds bounds)
        {
            if (SceneBuilderManager.TryCachedBounds(uid,out bounds) || SceneBuilderManager.TryWorldBoundsOf(uid, out bounds)) return true;
            if (!UI.StructureManager.TryGetPlacement(uid, out _, out _, out _, out var go) || go == null) return false;
            bool first = true;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                if (renderer != null)
                {
                    if (first) { bounds = renderer.bounds; first = false; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            return !first;
        }

        public static bool TryCentroid(out Vector3 center, out Quaternion rot, out Bounds bounds)
        {
            center = Vector3.zero;
            rot = Quaternion.identity;
            bounds = default;
            if(_uids.Count>12 && Time.frameCount<expires){
                bounds=cachedBounds;center=bounds.center;rot=cachedRotation;return true;
            }
            bool has = false;
            for (int i = 0; i < _uids.Count; i++)
            {
                if (!TryWorldBoundsOf(_uids[i],out var b))continue;
                if (!has) { bounds = b; has = true; }
                else bounds.Encapsulate(b);
            }
            if (!has) return false;
            center = bounds.center;
            if(_uids.Count>12){
                cachedBounds=bounds;cachedRotation=rot;expires=Time.frameCount+12;
            }else TryGet(_uids[0], out _, out rot, out _, out _);
            return true;
        }

        internal static bool TryOrientedBounds(Quaternion frame, out Vector3 center, out Vector3 extents)
        {
            if(_uids.Count>12){center=extents=default;return false;}
            if(Time.frameCount<orientedUntil && orientedFrame==frame){
                center=orientedCenter;
                extents=orientedExtents;
                return true;
            }
            var inverse = Quaternion.Inverse(frame);
            Bounds bounds = default;
            bool found = false;
            foreach (var uid in _uids)
                if (TryGet(uid, out _, out _, out _, out var go) && go != null)
                    GrowOrientedBounds(go.GetComponentsInChildren<Renderer>(true), inverse, ref bounds, ref found);
            center = frame * bounds.center;
            extents = bounds.extents;
            if(found){
                orientedFrame=frame;orientedCenter=center;orientedExtents=extents;
                orientedUntil=Time.frameCount+5;
            }
            return found;
        }

        internal static void GrowOrientedBounds(Renderer[] renderers, Quaternion inverse, ref Bounds bounds, ref bool found)
        {
            if (renderers == null) return;
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var box = renderer.localBounds;
                Matrix4x4 matrix = renderer.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    Vector3 p = inverse * matrix.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, sign));
                    if (found) bounds.Encapsulate(p);
                    else { bounds = new Bounds(p, Vector3.zero); found = true; }
                }
            }
        }

        public static void Snapshot()
        {
            _snap.Clear();
            for (int i = 0; i < _uids.Count; i++)
            {
                string uid = _uids[i];
                if (!TryGet(uid, out var pos, out var rot, out var mul, out _)) continue;
                _snap[uid] = new Snap { Uid = uid, Pos = pos, Rot = rot, ScaleMul = mul };
            }
        }

        public static Dictionary<string, Snap> CopySnap()
            => new Dictionary<string, Snap>(_snap);

        public static void Restore(Dictionary<string, Snap> snap)
        {
            using var edit=SaveData.ModDataManager.BeginSceneEdit();
            if (snap == null) return;
            foreach (var kv in snap)
                Apply(kv.Key, kv.Value.Pos, kv.Value.Rot, kv.Value.ScaleMul);
        }

        public static void ApplyMove(Vector3 delta)
        {
            using var edit=SaveData.ModDataManager.BeginSceneEdit();
            if (delta.sqrMagnitude < 0.0000001f) return;
            bool translateBounds=_uids.Count>12 && Time.frameCount<expires;
            for (int i = 0; i < _uids.Count; i++)
            {
                if (!TryGet(_uids[i], out var pos, out var rot, out var mul, out _)) {translateBounds=false;continue;}
                if(!Apply(_uids[i], pos + delta, rot, mul))translateBounds=false;
            }
            if(translateBounds){
                cachedBounds.center+=delta;
                expires=Time.frameCount+12;
            }
        }

        public static void ApplyRotate(Vector3 origin, Vector3 axis, float degrees)
        {
            using var edit=SaveData.ModDataManager.BeginSceneEdit();
            if (Mathf.Abs(degrees) < 0.0001f) return;
            var q = Quaternion.AngleAxis(degrees, axis);
            for (int i = 0; i < _uids.Count; i++)
            {
                if (!TryGet(_uids[i], out var pos, out var rot, out var mul, out _)) continue;
                Vector3 next = origin + q * (pos - origin);
                Apply(_uids[i], next, q * rot, mul);
            }
        }

        /// <summary>
        /// Escala desde una cara (ScaleAround / SetScaleFrom): el lado opuesto queda fijo.
        /// factor = newSize/oldSize a lo largo del eje de la cara.
        /// </summary>
        public static void ApplyScaleFace(Vector3 oppositePivot, Vector3 faceAxis, float factor)
        {
            using var edit=SaveData.ModDataManager.BeginSceneEdit();
            if (Mathf.Abs(factor - 1f) < 0.0001f) return;
            factor = Mathf.Clamp(factor, 0.001f, 1000f);
            Vector3 ax = faceAxis.normalized;
            for (int i = 0; i < _uids.Count; i++)
            {
                if (!TryGet(_uids[i], out var pos, out var rot, out var mul, out _)) continue;

                Vector3 localAxis = Quaternion.Inverse(rot) * ax;
                float axAbsX = Mathf.Abs(localAxis.x), axAbsY = Mathf.Abs(localAxis.y), axAbsZ = Mathf.Abs(localAxis.z);
                Vector3 newMul = mul;
                if (axAbsX >= axAbsY && axAbsX >= axAbsZ) newMul.x = Mathf.Clamp(mul.x * factor, 0.001f, 1000f);
                else if (axAbsY >= axAbsZ) newMul.y = Mathf.Clamp(mul.y * factor, 0.001f, 1000f);
                else newMul.z = Mathf.Clamp(mul.z * factor, 0.001f, 1000f);

                // ScaleAround sobre la pose/mul virtual (ratio = newMul/mul).
                if (_uids.Count == 1)
                    GizmoDragProjection.ScaleAround(ref pos, rot, ref mul, oppositePivot, newMul);
                else
                    pos += ax * (Vector3.Dot(pos - oppositePivot, ax) * (factor - 1f));
                Apply(_uids[i], pos, rot, newMul);
            }
        }

        /// <summary>Rota el grupo +90° alrededor de un eje que pasa por el pivote.</summary>
        public static void Rotate90(Vector3 pivot, Vector3 axis)
            => ApplyRotate(pivot, axis, 90f);

        /// <summary>Espejo respecto al plano YZ del gizmo: refleja posición y escala X.</summary>
        public static void FlipX(Vector3 pivot, Quaternion gizmoSpace)
        {
            using var edit=SaveData.ModDataManager.BeginSceneEdit();
            Vector3 axis = gizmoSpace * Vector3.right;
            var flipQ = Quaternion.AngleAxis(180f, gizmoSpace * Vector3.up);
            for (int i = 0; i < _uids.Count; i++)
            {
                if (!TryGet(_uids[i], out var pos, out var rot, out var mul, out _)) continue;
                Vector3 rel = pos - pivot;
                Vector3 reflected = rel - 2f * Vector3.Dot(rel, axis) * axis;
                Vector3 newMul = mul;
                newMul.x = mul.x == 0f ? -1f : -mul.x;
                Apply(_uids[i], pivot + reflected, flipQ * rot, newMul);
            }
        }

        /// <summary>Duplica el grupo. Los originales quedan; la selección pasa a las copias
        /// (las que nacen después por cola también se suman).</summary>
        public static List<string> Duplicate(Vector3 offset)
        {
            var scenes = new List<string>();
            var structures = new List<string>();
            foreach (var uid in _uids)
                if (UI.StructureManager.GetSnapshot(uid) != null) structures.Add(uid);
                else scenes.Add(uid);
            var created = SceneBuilderManager.DuplicateMany(scenes, offset);
            foreach (var uid in structures)
            {
                string clone = UI.StructureManager.DuplicatePlacement(uid, offset);
                if (!string.IsNullOrEmpty(clone)) created.Add(clone);
            }
            if (created.Count > 0 || SceneBuilderManager.HasDupPending)
            {
                SelectCopies(created);
            }
            return created;
        }

    }
}
