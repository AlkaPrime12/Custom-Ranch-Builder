using System;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.CullingGroups;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Regions;
using Il2CppMonomiPark.SlimeRancher.Slime.SquashWobble;
using Il2CppMonomiPark.SlimeRancher.VFX.Weather;

namespace SlimeCorralSpawn.Patches
{
    internal static class SceneLifetime
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            void Prefix(Type type, string method, string guard)
            {
                try
                {
                    var original = AccessTools.DeclaredMethod(type, method);
                    if (original == null) throw new MissingMethodException(type.FullName, method);
                    harmony.Patch(original, prefix: new HarmonyMethod(typeof(SceneLifetime), guard));
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("Lifetime." + method, ex); }
            }
            Prefix(typeof(PollenVFXControl), "SetPollen", nameof(SceneAlive));
            Prefix(typeof(RainVFXControl), "SetWetnessValues", nameof(SceneAlive));
            Prefix(typeof(Il2Cpp.ZoneDirector), "OnDestroy", nameof(SceneAlive));
            Prefix(typeof(Il2Cpp.GameObjectActorModelIdentifiableIndex), "Deregister", nameof(HasIdentity));
            Prefix(typeof(CullingGroupManager), "UnregisterCullable", nameof(SceneAlive));
            Prefix(typeof(Region), "OnDisable", nameof(HasRegion));
            Prefix(typeof(SquashWobbleViaShader), "SetGlobalArrayIndex", nameof(RemoveDestroyedRenderers));
        }

        // Menu transitions, portals and multiplayer scene unloads still run normal cleanup.
        // On quit the native culling set may already be disposed even when its
        // managed wrapper and member list are both non-null.
        static bool SceneAlive() => !ModEntry.Quitting;

        static bool HasIdentity(ActorModel __1) =>
            !ModEntry.Quitting || (__1 != null && __1.ident != null);

        static bool HasRegion(Region __instance)
        {
            if (!ModEntry.Quitting) return true;
            if (!__instance || !__instance._regionReg || !__instance.SceneGroup) return false;
            var trees = __instance._regionReg._sceneGroupQuadTrees;
            return trees != null && trees.ContainsKey(__instance.SceneGroup);
        }

        // A renderer can disappear while the slime remains registered. Remove only
        // stale references when assigning an index, leaving live renderers in order.
        static void RemoveDestroyedRenderers(SquashWobbleViaShader __instance)
        {
            if (!__instance) return;
            var list = __instance.renderers;
            if (list == null) return;
            for (int i = list.Count - 1; i >= 0; --i)
                if (!list[i]) list.RemoveAt(i);
        }
    }
}
