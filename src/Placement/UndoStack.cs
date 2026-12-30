using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Ctrl+Z / Ctrl+Y para lo que construye el mod: colocar, borrar, mover/rotar/escalar
    /// (ghost y multiselección), duplicar, restar malla, spawners…
    /// </summary>
    internal static class UndoStack
    {
        private const int MaxDepth = 60;

        private class UndoAction
        {
            public string Label;
            public Action Revert;
            public Action Redo;
        }

        private static readonly List<UndoAction> _stack = new List<UndoAction>();
        private static readonly List<UndoAction> _redo = new List<UndoAction>();

        public static int Depth => _stack.Count;
        public static string TopLabel => _stack.Count > 0 ? _stack[_stack.Count - 1].Label : null;

        private static void Push(string label, Action revert, Action redo = null)
        {
            if (revert == null) return;
            _stack.Add(new UndoAction { Label = label, Revert = revert, Redo = redo });
            if (_stack.Count > MaxDepth) _stack.RemoveAt(0);
            _redo.Clear();
        }

        public static void Clear()
        {
            _stack.Clear();
            _redo.Clear();
        }

        /// <summary>Deshace la última acción. Devuelve la etiqueta (o null).</summary>
        public static string UndoLast()
        {
            while (_stack.Count > 0)
            {
                var a = _stack[_stack.Count - 1];
                _stack.RemoveAt(_stack.Count - 1);
                try
                {
                    a.Revert();
                    if (a.Redo != null)
                    {
                        _redo.Add(a);
                        if (_redo.Count > MaxDepth) _redo.RemoveAt(0);
                    }
                    return a.Label;
                }
                catch (Exception ex)
                {
                    ModEntry.LogErrorOnce("UndoStack.Revert:" + a.Label, ex);
                }
            }
            return null;
        }

        /// <summary>Rehace lo último deshecho (Ctrl+Y).</summary>
        public static string RedoLast()
        {
            while (_redo.Count > 0)
            {
                var a = _redo[_redo.Count - 1];
                _redo.RemoveAt(_redo.Count - 1);
                try
                {
                    if (a.Redo != null) a.Redo();
                    else continue;
                    _stack.Add(a);
                    if (_stack.Count > MaxDepth) _stack.RemoveAt(0);
                    return a.Label;
                }
                catch (Exception ex)
                {
                    ModEntry.LogErrorOnce("UndoStack.Redo:" + a.Label, ex);
                }
            }
            return null;
        }

        internal static void Update()
        {
            bool ctrl = InputHelper.GetKey(KeyCode.LeftControl) || InputHelper.GetKey(KeyCode.RightControl);
            if (!ctrl) return;

            if (InputHelper.GetKeyDown(KeyCode.Z))
            {
                string done = UndoLast();
                LastToast = done != null ? $"{Loc.T("undo_done")}: {done}" : Loc.T("undo_empty");
                LastToastAt = Time.realtimeSinceStartup;
                ModEntry.LogInfo($"[Undo] {(done != null ? "deshecho: " + done : "nada que deshacer")} (quedan {_stack.Count})");
                return;
            }

            if (InputHelper.GetKeyDown(KeyCode.Y))
            {
                string done = RedoLast();
                LastToast = done != null ? $"{Loc.T("redo_done")}: {done}" : Loc.T("redo_empty");
                LastToastAt = Time.realtimeSinceStartup;
                ModEntry.LogInfo($"[Undo] {(done != null ? "rehecho: " + done : "nada que rehacer")} (redo {_redo.Count})");
            }
        }

        public static string LastToast;
        public static float LastToastAt;

        internal static void OnGUI()
        {
            if (string.IsNullOrEmpty(LastToast)) return;
            float age = Time.realtimeSinceStartup - LastToastAt;
            if (age > 2.2f) { LastToast = null; return; }

            var st = _toast ?? (_toast = new GUIStyle { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
            st.normal.textColor = new Color(1f, 1f, 1f, Mathf.Clamp01(2.2f - age));
            float w = 340f, h = 30f;
            var r = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.18f, w, h);
            Themes.UIKit.Fill(r, new Color(0.10f, 0.12f, 0.18f, 0.75f * Mathf.Clamp01(2.2f - age)));
            GUI.Label(r, new GUIContent(LastToast), st);
        }
        private static GUIStyle _toast;

        public static void PushSceneModelPlaced(string uniqueId, string key)
        {
            if (string.IsNullOrEmpty(uniqueId)) return;
            string uid = uniqueId;
            string k = key;
            Push(Loc.T("undo_place") + " " + k,
                 () => SceneBuilder.SceneBuilderManager.RemovePlaced(uid),
                 null);
        }

        public static void PushSceneModelRemoved(string zone, string key, Vector3 pos, Quaternion rot, float scale)
        {
            PushSceneModelRemoved(zone, key, pos, rot, Vector3.one * (scale <= 0f ? 1f : scale));
        }

        public static void PushSceneModelRemoved(string zone, string key, Vector3 pos, Quaternion rot, Vector3 scaleMul)
        {
            string z = zone, k = key;
            Vector3 p = pos, m = scaleMul;
            Quaternion r = rot;
            Push(Loc.T("undo_delete") + " " + k, () =>
            {
                var info = SceneBuilder.SceneModelLibrary.FindModel(z, k);
                if (info != null) SceneBuilder.SceneBuilderManager.PlaceAndSave(info, p, r, m, null);
            });
        }

        public static void PushSceneModelMoved(string uid, string key,
                                               Vector3 oldPos, Quaternion oldRot, float oldScale)
        {
            PushSceneModelMoved(uid, key, oldPos, oldRot, Vector3.one * (oldScale <= 0f ? 1f : oldScale));
        }

        public static void PushSceneModelMoved(string uid, string key,
                                               Vector3 oldPos, Quaternion oldRot, Vector3 oldScaleMul)
        {
            string id = uid, k = key;
            Vector3 op = oldPos, om = oldScaleMul;
            Quaternion orot = oldRot;
            // Capturar estado actual para redo
            Vector3 np = oldPos; Quaternion nr = oldRot; Vector3 nm = oldScaleMul;
            if (SceneBuilder.SceneSelection.TryGet(id, out var cp, out var cr, out var cm, out _))
            { np = cp; nr = cr; nm = cm; }
            else if (SceneBuilder.SceneBuilderManager.TryGet(id, out cp, out cr, out cm, out _))
            { np = cp; nr = cr; nm = cm; }

            Vector3 redoP = np; Quaternion redoR = nr; Vector3 redoM = nm;
            Push(Loc.T("undo_move") + " " + k,
                () => SceneBuilder.SceneBuilderManager.UndoPlacementEdit(id, op, orot, om),
                () => SceneBuilder.SceneBuilderManager.UndoPlacementEdit(id, redoP, redoR, redoM));
        }

        /// <summary>Gesto de grupo: restaurar snaps before/after.</summary>
        public static void PushSelectionTransform(string label,
            Dictionary<string, SceneBuilder.SceneSelection.Snap> before,
            Dictionary<string, SceneBuilder.SceneSelection.Snap> after)
        {
            if (before == null || before.Count == 0) return;
            var b = new Dictionary<string, SceneBuilder.SceneSelection.Snap>(before);
            var a = after != null
                ? new Dictionary<string, SceneBuilder.SceneSelection.Snap>(after)
                : SceneBuilder.SceneSelection.CopySnap();
            Push(label ?? Loc.T("undo_move"),
                () => SceneBuilder.SceneSelection.Restore(b),
                () => SceneBuilder.SceneSelection.Restore(a));
        }

        public static void PushSpawnerPlaced(Spawners.PlacedSpawner s)
        {
            if (s == null) return;
            Push(Loc.T("undo_spawner"), () => Spawners.SpawnerManager.Remove(s));
        }

        public static void PushCustom(string label, Action revert, Action redo = null)
            => Push(label, revert, redo);
    }
}
