using System;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using SlimeCorralSpawn.CustomSlimes;
using SlimeCorralSpawn.SaveData;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SlimeCorralSpawn.Patches
{
    // SR2 1.3.0: SetModel enqueues a continuation during a normal scene transition.
    // During additive streaming it can instead block in AssetBundleRequest.GetResult
    // from Awake, while Unity is still activating the scene that owns the room.
    internal static class SanctuaryLoad
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            var method = AccessTools.Method(typeof(SanctuaryRoomController),
                nameof(SanctuaryRoomController.SetModel), new[] { typeof(SanctuaryRoomModel) });
            if (method == null || method.ReturnType != typeof(void))
                throw new MissingMethodException("SanctuaryRoomController.SetModel");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(SanctuaryLoad), nameof(BeforeSetModel)));
            ModEntry.LogInfo("[Carga] Protección de carga del Santuario instalada.");
        }

        internal static bool NeedsAsync(bool inWorld, bool nativeQueue, bool slotReady)
            => inWorld && !nativeQueue && slotReady;

        public static bool BeforeSetModel(SanctuaryRoomController __instance, SanctuaryRoomModel __0)
        {
            bool requested = false;
            try
            {
                if (__instance == null || __0 == null || !OceanWorlds.InWorld) return true;
                var loader = Il2Cpp.SystemContext.Instance?.SceneLoader;
                if (!NeedsAsync(OceanWorlds.InWorld, loader?.IsSceneLoadInProgress == true,
                                ModDataManager.IsSlotResolved)) return true;
                var theme = __0.GetTheme();
                if (theme == null) return true;

                // InstantiateTheme registers the game's own OnThemeInstantiated callback.
                // Preserve model identity, ownership and transition mode. Never instantiate
                // twice, release a game-owned handle, or block the scene activation thread.
                __instance._model = __0;
                requested = true;
                var handle = __instance.InstantiateTheme(theme, false);
                if (handle == null || !handle.IsValid())
                    throw new InvalidOperationException("El Santuario devolvió una operación de carga inválida.");
                if (StartupTrace.Active)
                {
                    StartupTrace.Milestone("Santuario en mundo personalizado. Tema solicitado en segundo plano.");
                    // Read status only, on the main thread. Leaving this room cancels observation.
                    void Check(int remaining)
                    {
                        try
                        {
                            if (!StartupTrace.Active || __instance == null || !handle.IsValid()) return;
                            if (handle.IsDone)
                                StartupTrace.Milestone(handle.Status == AsyncOperationStatus.Succeeded
                                    ? "Tema del Santuario cargado." : "Falló el tema del Santuario.");
                            else if (remaining > 0) Deferred.Run(() => Check(remaining - 1), 30);
                            else StartupTrace.Milestone("Tema del Santuario aún pendiente. La simulación sigue activa.");
                        }
                        catch (Exception e) { ModEntry.LogErrorOnce("SanctuaryLoad.Status", e); }
                    }
                    Deferred.Run(() => Check(9), 30);
                }
                return false;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("SanctuaryLoad.SetModel", ex);
                return !requested;
            }
        }
    }
}
