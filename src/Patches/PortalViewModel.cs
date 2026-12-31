using System;
using HarmonyLib;
using UnityEngine;
using Spring = Il2CppMonomiPark.KFC.FirstPerson.SpringEffect.ObjectSpringEffect;

namespace SlimeCorralSpawn.Patches
{
    internal static class PortalViewModel
    {
        private static int lastFrame = -1;
        private static Transform lastRoot;
        private static Vector3 position;
        private static Quaternion rotation;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Spring), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(PortalViewModel), nameof(Stabilize)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Spring), "UpdateCameraLag"),
                prefix: new HarmonyMethod(typeof(PortalViewModel), nameof(AllowCameraLag)));
        }

        private static bool Local(Transform root)
        {
            if (root == null) return false;
            var camera = ModEntry.GetMainCamera();
            if (camera != null && root.IsChildOf(camera.transform)) return true;
            var player = Il2Cpp.SceneContext.Instance?.Player;
            return player != null && root.IsChildOf(player.transform);
        }

        // Keep recoil, steps and sway. Camera lag adds another displacement after portal travel.
        private static bool AllowCameraLag(Spring __instance)
        {
            if (!CustomSlimes.OceanWorlds.InWorld) return true;
            try { return !Local(__instance.transform); }
            catch (Exception e) { ModEntry.LogErrorOnce("Vacpack.Lag", e); return true; }
        }

        internal static float Blend(float dt) => 1f - MathF.Exp(-22f * Math.Max(0f, dt));

        private static void Stabilize(Spring __instance)
        {
            if (!CustomSlimes.OceanWorlds.InWorld) { lastFrame = -1; lastRoot = null; return; }
            try
            {
                var root = __instance.transform;
                if (!Local(root)) return;
                int frame = Time.frameCount;
                var target = root.localPosition;
                var facing = root.localRotation;
                // Never interpolate across a teleport, item swap or interrupted animation.
                if (lastFrame >= 0 && lastFrame + 1 == frame && lastRoot == root &&
                    (target - position).sqrMagnitude < .0625f && Quaternion.Angle(rotation, facing) < 35f)
                {
                    float weight = Blend(Time.unscaledDeltaTime);
                    target = Vector3.Lerp(position, target, weight);
                    facing = Quaternion.Slerp(rotation, facing, weight);
                    root.localPosition = target;
                    root.localRotation = facing;
                }
                lastFrame = frame;
                lastRoot = root;
                position = target;
                rotation = facing;
            }
            catch (Exception e) { lastFrame = -1; ModEntry.LogErrorOnce("Vacpack.Smooth", e); }
        }
    }
}
