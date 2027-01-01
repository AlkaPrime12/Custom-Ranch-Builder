using System;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class RestorePolicy
    {
        internal static bool ScanStructures(int floors, int details, bool arriving) =>
            floors == 0 && (arriving || details == 0);

        // A decoration pass can run for many frames after collision checks have completed.
        internal static bool TerrainChecked(bool waitingForPlayer, bool checkedArea, int missing, bool scanningFloors) =>
            !waitingForPlayer && checkedArea && missing == 0 && !scanningFloors;

        internal const float TerrainWaitLimit = 8f;
        internal static bool ReleaseWithTerrain(int mode, float held, bool waitingForHost,
            bool terrainReady, bool localReady, bool chartReady)
        {
            if (waitingForHost) return true;
            if (!terrainReady) return held >= TerrainWaitLimit;
            return Release(mode, held, false, localReady, chartReady);
        }

        // The loading screen only owns the arrival area. A large model may
        // extend under the player even when its pivot is outside the radius.
        internal static float Reach(int mode, bool terrain, float scale, int phase)
        {
            float radius = mode switch { 0 => 48f, 2 => 108f, _ => 72f };
            if (terrain) radius += 48f;
            if (phase == 1) radius = Math.Max(radius, terrain ? 205f : 144f);
            if (phase >= 2) return float.PositiveInfinity;
            return radius + Math.Max(0f, Math.Abs(scale) - 1f) * (terrain ? 32f : 10f);
        }

        // Count only the extra time requested after the game itself is ready.
        internal static bool Release(int mode, float held, bool waitingForHost, bool localReady, bool chartReady)
        {
            if (waitingForHost) return true;
            if (localReady && (mode != 2 || chartReady)) return true;
            return held >= (mode switch { 0 => 3f, 2 => 8f, _ => 5f });
        }
    }
}
