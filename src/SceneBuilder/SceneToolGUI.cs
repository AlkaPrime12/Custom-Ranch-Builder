using System;
using System.Collections.Generic;
using UnityEngine;
using Overlay=SlimeCorralSpawn.CustomSlimes.RanchScreen.BuildOverlay;

namespace SlimeCorralSpawn.SceneBuilder
{
    public static class SceneToolGUI
    {
        internal static bool Typing=>Overlay.Typing;
        internal static bool ContainsScreenPoint(Vector2 point)=>Overlay.Over(point);
        internal static void OpenModels()=>Overlay.OpenModels();
        internal static void OpenSolids()=>Overlay.Solids();
        private static readonly List<SceneModelInfo> _recent=new();
        internal static IReadOnlyList<SceneModelInfo> Recent=>_recent;
        public static void PushRecent(SceneModelInfo m)
        {
            if (m == null) return;
            m = SceneModelLibrary.Representative(m);
            _recent.RemoveAll(x => SceneModelLibrary.Representative(x) == m);
            _recent.Insert(0, m);
            if (_recent.Count > 40) _recent.RemoveAt(_recent.Count - 1);
        }

        internal static (int Start, int End) VisibleModelRange(int count, int columns, float top,
            float cardHeight, float gap, float viewportHeight)
        {
            float stride = cardHeight + gap;
            int firstRow = Math.Max(0, (int)Math.Floor((-top - cardHeight) / stride) + 1);
            int pastLastRow = Math.Max(firstRow, (int)Math.Ceiling((viewportHeight - top) / stride));
            return (Math.Min(count, firstRow * columns), Math.Min(count, pastLastRow * columns));
        }
    }
}
