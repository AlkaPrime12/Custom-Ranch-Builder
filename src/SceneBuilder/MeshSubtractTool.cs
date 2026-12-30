using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Cutter caja/cilindro para restar volumen a la selección (agujeros estilo Negate).</summary>
    internal static class MeshSubtractTool
    {
        public enum Shape { Box, Cylinder }

        private static bool _active;
        private static Shape _shape = Shape.Box;
        private static GameObject _ghost;
        private static Vector3 _pos;
        private static Quaternion _rot = Quaternion.identity;
        private static Vector3 _size = new Vector3(1.2f, 1.2f, 1.2f); // box full size / cylinder (diam, height, diam)

        public static bool Active => _active;
        public static Shape CurrentShape => _shape;

        public static void Toggle()
        {
            if (_active) Cancel();
            else Begin(Shape.Box);
        }

        public static void Begin(Shape shape)
        {
            _shape = shape;
            _active = true;
            _size = shape == Shape.Box ? new Vector3(1.2f, 1.2f, 1.2f) : new Vector3(1.2f, 2f, 1.2f);
            EnsureGhost();
            SetNotice(Loc.T("subtract_hint"));
        }

        public static void SetShape(Shape s)
        {
            _shape = s;
            if (_active) { RebuildGhostMesh(); }
        }

        public static void Cancel()
        {
            _active = false;
            if (_ghost != null) { UnityEngine.Object.Destroy(_ghost); _ghost = null; }
        }

        private static void SetNotice(string msg)
        {
            try { SceneBuilderTool.SetNotice(msg); } catch { }
            Placement.UndoStack.LastToast = msg;
            Placement.UndoStack.LastToastAt = Time.realtimeSinceStartup;
        }

        public static void Update()
        {
            if (!_active) return;
            if (UI.PlotsMenuUI.IsVisible || Spawners.SpawnerMenuUI.IsOpen) return;
            Camera cam = ModEntry.GetMainCamera();
            if (cam == null) return;

            if (InputHelper.GetKeyDown(KeyCode.Escape) || InputHelper.GetMouseButtonDown(1))
            { Cancel(); return; }

            float scroll = InputHelper.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                float f = 1f + Mathf.Sign(scroll) * 0.08f;
                _size *= f;
                _size = new Vector3(
                    Mathf.Clamp(_size.x, 0.05f, 80f),
                    Mathf.Clamp(_size.y, 0.05f, 80f),
                    Mathf.Clamp(_size.z, 0.05f, 80f));
                RebuildGhostMesh();
            }

            Vector2 rp = SceneBuilderTool.LookActive
                ? new Vector2(Screen.width / 2f, Screen.height / 2f)
                : InputHelper.GetMousePosition();
            Ray ray = cam.ScreenPointToRay(new Vector3(rp.x, rp.y, 0f));
            if (Physics.Raycast(ray, out var hit, 300f, ~0, QueryTriggerInteraction.Ignore))
            {
                _pos = hit.point;
                _rot = Quaternion.FromToRotation(Vector3.up, hit.normal.sqrMagnitude > 0.01f ? hit.normal : Vector3.up);
            }
            else
                _pos = cam.transform.position + cam.transform.forward * 8f;

            EnsureGhost();
            if (_ghost != null)
            {
                _ghost.transform.position = _pos;
                _ghost.transform.rotation = _rot;
                _ghost.transform.localScale = Vector3.one;
            }

            if (InputHelper.GetKeyDown(KeyCode.Return) || InputHelper.GetKeyDown(KeyCode.KeypadEnter) ||
                InputHelper.GetMouseButtonDown(0))
            {
                ApplyToSelection();
            }
        }

        private static void EnsureGhost()
        {
            if (_ghost != null) return;
            _ghost = GameObject.CreatePrimitive(_shape == Shape.Box ? PrimitiveType.Cube : PrimitiveType.Cylinder);
            _ghost.name = "SCS_SubtractGhost";
            foreach (var c in _ghost.GetComponentsInChildren<Collider>())
                UnityEngine.Object.Destroy(c);
            var r = _ghost.GetComponent<Renderer>();
            if (r != null)
            {
                var sh = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
                var mat = sh != null ? new Material(sh) : new Material(r.sharedMaterial);
                try
                {
                    mat.color = new Color(1f, 0.25f, 0.2f, 0.35f);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(1f, 0.25f, 0.2f, 0.35f));
                }
                catch { }
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            RebuildGhostMesh();
        }

        private static void RebuildGhostMesh()
        {
            if (_ghost == null) return;
            _ghost.transform.localScale = _shape == Shape.Box
                ? _size
                : new Vector3(_size.x, _size.y * 0.5f, _size.z); // Unity cylinder height is 2
        }

        private static void ApplyToSelection()
        {
            var targets = new List<string>();
            if (SceneSelection.HasAny)
                for (int i = 0; i < SceneSelection.Uids.Count; i++) targets.Add(SceneSelection.Uids[i]);
            if (targets.Count == 0)
            {
                SetNotice(Loc.T("subtract_need_sel"));
                return;
            }

            var undoPack = new List<(string uid, int idx, Mesh before)>();
            int cuts = 0;
            foreach (var uid in targets)
            {
                if (!SceneSelection.TryGet(uid, out _, out _, out _, out var go) || go == null) continue;
                var filters = go.GetComponentsInChildren<MeshFilter>(true);
                for (int fi = 0; fi < filters.Length; fi++)
                {
                    var mf = filters[fi];
                    if (mf == null || mf.sharedMesh == null) continue;
                    Mesh src = mf.sharedMesh;
                    // Trabajar en espacio local del filter.
                    Matrix4x4 worldToLocal = mf.transform.worldToLocalMatrix;
                    Vector3 localCenter = worldToLocal.MultiplyPoint3x4(_pos);
                    Quaternion localRot = Quaternion.Inverse(mf.transform.rotation) * _rot;

                    Mesh cut;
                    if (_shape == Shape.Box)
                    {
                        Vector3 half = Vector3.Scale(_size, InvLossy(mf.transform)) * 0.5f;
                        half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
                        // size already world-ish; convert half extents to local approx
                        half = new Vector3(
                            _size.x / (2f * Mathf.Max(0.001f, mf.transform.lossyScale.x)),
                            _size.y / (2f * Mathf.Max(0.001f, mf.transform.lossyScale.y)),
                            _size.z / (2f * Mathf.Max(0.001f, mf.transform.lossyScale.z)));
                        cut = ConvexMeshCut.SubtractBox(src, localCenter, half, localRot);
                    }
                    else
                    {
                        float radius = (_size.x * 0.5f) / Mathf.Max(0.001f, mf.transform.lossyScale.x);
                        float halfH = (_size.y * 0.5f) / Mathf.Max(0.001f, mf.transform.lossyScale.y);
                        Vector3 axis = localRot * Vector3.up;
                        cut = ConvexMeshCut.SubtractCylinder(src, localCenter, axis, radius, halfH);
                    }
                    if (cut == null) continue;

                    Mesh before = src;
                    undoPack.Add((uid, fi, before));
                    mf.sharedMesh = cut;
                    var mc = mf.GetComponent<MeshCollider>();
                    if (mc != null) mc.sharedMesh = cut;
                    MeshOverrideStore.Save(uid, fi, cut);
                    cuts++;
                }
            }

            if (cuts == 0)
            {
                SetNotice(Loc.T("subtract_fail"));
                return;
            }

            var pack = undoPack;
            Placement.UndoStack.PushCustom(Loc.T("undo_subtract"), () =>
            {
                foreach (var e in pack)
                {
                    if (!SceneSelection.TryGet(e.uid, out _, out _, out _, out var go) &&
                        !SceneBuilderManager.TryGet(e.uid, out _, out _, out _, out go))
                        continue;
                    if (go == null) continue;
                    var filters = go.GetComponentsInChildren<MeshFilter>(true);
                    if (e.idx < 0 || e.idx >= filters.Length || filters[e.idx] == null) continue;
                    filters[e.idx].sharedMesh = e.before;
                    var mc = filters[e.idx].GetComponent<MeshCollider>();
                    if (mc != null) mc.sharedMesh = e.before;
                    MeshOverrideStore.DeleteAll(e.uid);
                }
            }, () =>
            {
                // redo: re-apply saved overrides
                var seen = new HashSet<string>();
                foreach (var e in pack)
                    if (seen.Add(e.uid) && SceneBuilderManager.TryGet(e.uid, out _, out _, out _, out var go))
                        MeshOverrideStore.ApplyTo(go, e.uid);
            });

            SetNotice(string.Format(Loc.T("subtract_ok"), cuts));
            Cancel();
        }

        private static Vector3 InvLossy(Transform t)
        {
            var s = t.lossyScale;
            return new Vector3(1f / Mathf.Max(0.001f, s.x), 1f / Mathf.Max(0.001f, s.y), 1f / Mathf.Max(0.001f, s.z));
        }
    }
}
