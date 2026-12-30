using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;

namespace SlimeCorralSpawn.SaveData
{
    /// <summary>
    /// Antes del save vanilla: saca LandPlots custom de RanchMetadata para que no entren al .sav
    /// y rompan la carga. Después del save: los vuelve a registrar en vivo.
    /// </summary>
    internal static class VanillaSavePrep
    {
        public static string LastStatus { get; private set; } = "";

        private static readonly List<(Il2Cpp.RanchMetadata metadata, Il2CppLandPlot plot)> Removed =
            new List<(Il2Cpp.RanchMetadata, Il2CppLandPlot)>();

        /// <summary>Captura moddata + desregistra plots custom de RanchMetadata. Safe to call from SaveGameImpl prefix.</summary>
        public static int PrepareForVanillaSave()
        {
            Removed.Clear();
            int n = 0;
            try
            {
                try { Plots.PlotData.CaptureAndForceSave(); }
                catch (Exception ex) { ModEntry.LogErrorOnce("VanillaSavePrep.Capture", ex); }

                try
                {
                    var gm = Il2Cpp.SceneContext.Instance != null ? Il2Cpp.SceneContext.Instance.GameModel : null;
                    SceneBuilder.SceneCropHarvest.PurgePoisonActors(gm);
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("VanillaSavePrep.PurgeProduce", ex); }

                foreach (var pd in Plots.PlotData.GetAll())
                {
                    if (pd?.LinkedObject == null) continue;
                    var lp = pd.LinkedObject.GetComponentInChildren<Il2CppLandPlot>(true);
                    if (!Patches.GamePatches.IsOurLandPlot(lp)) continue;
                    var rm = lp._ranchMetadata ?? Il2Cpp.RanchMetadata.Find(lp.gameObject);
                    if (rm == null || !IsRegistered(rm, lp)) continue;
                    try
                    {
                        if (rm.Deregister(lp) && !IsRegistered(rm, lp))
                        {
                            Removed.Add((rm, lp));
                            n++;
                        }
                    }
                    catch (Exception ex)
                    {
                        ModEntry.LogErrorOnce("VanillaSavePrep.Deregister." + (pd.UniqueId ?? "?"), ex);
                    }
                }
                LastStatus = n > 0
                    ? $"RanchMetadata prep: -{n} custom plot(s) for vanilla save"
                    : "RanchMetadata prep: nothing to strip";
                if (n > 0) ModEntry.LogInfo("[VanillaPrep] " + LastStatus);
            }
            catch (Exception ex)
            {
                LastStatus = Loc.T("cfg_pack_fail");
                ModEntry.LogErrorOnce("VanillaSavePrep.PrepareForVanillaSave", ex);
            }
            return n;
        }

        /// <summary>UI button: same as PrepareForVanillaSave (kept for config pack flow).</summary>
        public static int Prepare() => PrepareForVanillaSave();

        /// <summary>Re-enganche plots custom tras el save vanilla.</summary>
        public static void RestoreAfterVanillaSave()
        {
            try
            {
                foreach (var (metadata, plot) in Removed)
                {
                    if (plot == null) continue;
                    try
                    {
                        if (metadata != null && !IsRegistered(metadata, plot))
                            metadata.Register(plot);
                    }
                    catch { }
                    try { Placement.CorralRegistrationHelper.RegisterPlotForInit(plot, null); } catch { }
                }
                if (Removed.Count > 0)
                    ModEntry.LogInfo("[VanillaPrep] restaurados " + Removed.Count + " plot(s) tras save vanilla.");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("VanillaSavePrep.Restore", ex); }
            finally { Removed.Clear(); }
        }

        private static bool IsRegistered(Il2Cpp.RanchMetadata metadata, Il2CppLandPlot lp)
        {
            if (metadata?.plots == null) return false;
            foreach (var entry in metadata.plots)
                if (entry?.plot == lp) return true;
            return false;
        }
    }
}
