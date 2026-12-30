using System;
using HarmonyLib;
using MelonLoader;
using Il2CppLandPlot = Il2Cpp.LandPlot;
using Il2CppLandPlotLocation = Il2Cpp.LandPlotLocation;

namespace SlimeCorralSpawn.Patches
{
    [HarmonyPatch(typeof(Il2CppLandPlot), nameof(Il2CppLandPlot.Start))]
    internal static class LandPlotStartPatch
    {
        private static Il2CppLandPlotLocation FindLPL(Il2CppLandPlot lp)
        {
            var t = lp.transform;
            while (t != null)
            {
                var loc = t.GetComponent<Il2CppLandPlotLocation>();
                if (loc != null) return loc;
                t = t.parent;
            }
            return null;
        }

        [HarmonyPrefix]
        internal static bool Prefix(Il2CppLandPlot __instance)
        {
            try
            {
                // Plots custom: InitModel nosotros y SALTAR Start vanilla (NRE + a veces corrompe el save).
                if (!GamePatches.IsOurLandPlot(__instance)) return true;

                // RT can instantiate a plot before CRB sees the location.
                Placement.CorralRegistrationHelper.HoldUpgrades(__instance);
                var sc = Il2Cpp.SceneContext.Instance;
                if (sc?.GameModel != null)
                {
                    var lpl = FindLPL(__instance);
                    if (lpl != null && !string.IsNullOrEmpty(lpl._id))
                    {
                        var model = sc.GameModel.GetLandPlotModel(lpl._id);
                        if (model == null)
                        {
                            try { sc.GameModel.InitializeLandPlotModel(lpl._id); } catch { }
                            model = sc.GameModel.GetLandPlotModel(lpl._id);
                        }
                        if (model != null)
                            Placement.RealPlotFactory.Bind(__instance,lpl);
                    }
                }
                return false; // no ejecutar LandPlot.Start nativo
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[CRB] LandPlot.Start prefix: " + ex.Message);
                // Si falló el prep, igual saltamos el Start nativo en plots nuestros para no NRE.
                try { if (GamePatches.IsOurLandPlot(__instance)) return false; } catch { }
                return true;
            }
        }

        [HarmonyPostfix]
        internal static void Postfix(Il2CppLandPlot __instance)
        {
            try
            {
                if (!GamePatches.IsOurLandPlot(__instance)) return;

                Deferred.Run(() =>
                {
                    try
                    {
                        if (__instance == null || !GamePatches.IsOurLandPlot(__instance)) return;
                        if (Placement.CorralRegistrationHelper.IsRegistered(__instance)) return;
                        string key = null;
                        try { key = __instance.transform?.parent?.name; } catch { }
                        Placement.CorralRegistrationHelper.RegisterPlotForInit(__instance, key);
                    }
                    catch { }
                }, 15);
            }
            catch (Exception ex) { MelonLogger.Warning("[CRB] LandPlot.Start postfix: " + ex.Message); }
        }
    }
}
