using System;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;
using Il2CppLandPlotLocation = Il2Cpp.LandPlotLocation;

namespace SlimeCorralSpawn.Patches
{
    public static class GamePatches
    {
        private static HarmonyLib.Harmony _harmony;

        private static bool dronePatchAttempted;

        internal static void EnableExpansionRoutes()
        {
            if (dronePatchAttempted || _harmony == null || ModEntry.Quitting ||
                !SaveData.ModDataManager.IsSlotResolved || SaveData.ModDataManager.IsGuest ||
                SaveData.StartupTrace.Warming || CustomSlimes.ChartStartup.Active ||
                !(SaveData.ModDataManager.GetCurrentData()?.AreaZones?.Count > 0)) return;
            dronePatchAttempted = true;
            try { ExpansionDroneRoutes.Install(_harmony); }
            catch(Exception ex){ModEntry.LogErrorOnce("DroneRoutes.Patch",ex);}
        }

        public static void ApplyPatches()
        {
            if (_harmony != null) return;
            _harmony = ModEntry.Instance.HarmonyInstance;
            SceneLifetime.Install(_harmony);
            try { PortalViewModel.Install(_harmony); }
            catch(Exception ex){ModEntry.LogErrorOnce("Vacpack.Patch",ex);}
            try { CustomSlimes.ChartStartup.Install(_harmony); }
            catch(Exception ex){ModEntry.LogErrorOnce("Chart.NativeHook",ex);}
            try{
                var open=AccessTools.DeclaredMethod(typeof(Il2CppMonomiPark.SlimeRancher.UI.Map.MapUI),"OpenMap");
                _harmony.Patch(open,postfix:new HarmonyMethod(typeof(CustomSlimes.WorldMapLayer),nameof(CustomSlimes.WorldMapLayer.ScreenOpened)));
            }catch(Exception ex){ModEntry.LogErrorOnce("WorldMap.OpenHook",ex);}
            try { SanctuaryLoad.Install(_harmony); }
            catch (Exception ex) { ModEntry.LogErrorOnce("SanctuaryLoad.Install", ex); }
            try { PatchPostfix("Il2CppMonomiPark.SlimeRancher.VFX.Weather.LightningBolt","UpdateLightning",typeof(CustomSlimes.WorldWeather),nameof(CustomSlimes.WorldWeather.Tint)); }
            catch(Exception ex){ModEntry.LogErrorOnce("Weather.Patch",ex);}
            try
            {
                var map=AccessTools.Method(typeof(Il2Cpp.SlimeDiet),nameof(Il2Cpp.SlimeDiet.RefreshEatMap));
                _harmony.Patch(map,postfix:new HarmonyMethod(typeof(CustomSlimes.SpeciesDiet),nameof(CustomSlimes.SpeciesDiet.Repair)){priority=Priority.Last});
            }
            catch(Exception ex){ModEntry.LogErrorOnce("SpeciesDiet.Patch",ex);}

            PatchPostfix("Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot", "BuyPlot",
                         typeof(LandPlotBuyPlotPatch), "Postfix");

            PatchPostfix("Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot", "Upgrade",
                         typeof(LandPlotUpgradePatch), "Postfix");

            // Antes del save vanilla: strip custom plots de RanchMetadata (si quedan, el .sav no carga).
            // Después: restaurar registro + forzar moddata.
            try
            {
                var saveType = FindType("Il2CppMonomiPark.SlimeRancher.AutoSaveDirector");
                var saveMethod = saveType != null
                    ? saveType.GetMethod("SaveGameImpl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    : null;
                if (saveMethod != null)
                {
                    var savePrefix = new HarmonyMethod(typeof(ModSaveOnGameSavePatch), nameof(ModSaveOnGameSavePatch.Prefix));
                    savePrefix.priority = Priority.First;
                    _harmony.Patch(saveMethod,
                        prefix: savePrefix,
                        postfix: new HarmonyMethod(typeof(ModSaveOnGameSavePatch), nameof(ModSaveOnGameSavePatch.Postfix)));
                }
                else MelonLogger.Warning("[SCS] SaveGameImpl not found — save-safe strip disabled.");
            }
            catch (Exception ex) { MelonLogger.Warning("[SCS] SaveGameImpl patch: " + ex.Message); }

            TryPatchFeederSpeedChange();

            // Install once, after Starlight and the multiplayer adapter have initialized.
            GadgetPlacementPatchInstaller.Apply(_harmony);
            TryPatchFastForwardCorrals();
            TryPatchLandPlotStartSuppress();
            try{
                var destroy=AccessTools.Method(typeof(Il2CppLandPlot),"OnDestroy");
                if(destroy!=null)_harmony.Patch(destroy,
                    prefix:new HarmonyMethod(typeof(PlotCleanup),nameof(PlotCleanup.Before)),
                    finalizer:new HarmonyMethod(typeof(PlotCleanup),nameof(PlotCleanup.After)));
            }catch(Exception ex){ModEntry.LogErrorOnce("Plot.CleanupPatch",ex);}
            TryPatchBeforeTeleport();
            try{
                _harmony.Patch(AccessTools.Method(typeof(Il2Cpp.PlayerDeathHandler),"OnDeath"),
                    prefix:new HarmonyMethod(typeof(GamePatches),nameof(OnLocalDeath)));
            }catch(Exception ex){ModEntry.LogErrorOnce("World.Knockout",ex);}
            TryPatchRadiantAmmo();
            try{
                _harmony.Patch(AccessTools.Method(typeof(Il2CppMonomiPark.SlimeRancher.UI.AmmoSlotViewHolder),"UpdateAmmoDisplay"),
                    postfix:new HarmonyMethod(typeof(RadiantAmmoPatch),nameof(RadiantAmmoPatch.ShowRadiantIcon)));
            }catch(Exception ex){ModEntry.LogErrorOnce("RadiantAmmo.IconPatch",ex);}
            TryPatchGardenCatcher();
            TryPatchProduceSave();
            // No Harmony on CloudVFXControl.UpdateClouds / MapUI.OpenMap / GordoEat.DidCompleteBurst:
            // those Il2Cpp detours AV coreclr during splash (UpdateClouds runs before a save is loaded).
            foreach(var type in new[]{typeof(PlortCollectorActivatorPatch),typeof(PlortCollectorActivatorAwakePatch),
                typeof(PlortCollectorRegionPatch),typeof(SlimeFeederRegionPatch)}){
                try{
                    ModEntry.LogInfo("[Inicio] "+type.Name);
                    _harmony.CreateClassProcessor(type).Patch();
                }catch(Exception ex){ModEntry.LogErrorOnce("Patch."+type.Name,ex);}
            }
        }

        /// <summary>Antes de serializar actores: saca LemonFruit/BasicActorModel que tiran el save.</summary>
        private static void TryPatchProduceSave()
        {
            try
            {
                var t = FindType("Il2CppMonomiPark.SlimeRancher.GameModelPullHelpers")
                     ?? FindType("MonomiPark.SlimeRancher.GameModelPullHelpers");
                var m = t != null ? AccessTools.Method(t, "PullActors") : null;
                if (m == null)
                {
                    MelonLogger.Warning("[SCS] PullActors not found — produce save strip disabled.");
                    return;
                }
                var prefix = new HarmonyMethod(typeof(ProduceSavePatch), nameof(ProduceSavePatch.Prefix));
                prefix.priority = Priority.First;
                _harmony.Patch(m, prefix: prefix);
            }
            catch (Exception ex) { MelonLogger.Warning("[SCS] PullActors patch: " + ex.Message); }
        }

        /// <summary>Jardines custom: CanAccept mira un dict que el Awake vanilla a veces no arma
        /// (plots clonados). Prefix recablea; postfix acepta si FruitTypeGroup o el dict ya están.</summary>
        private static void TryPatchGardenCatcher()
        {
            try
            {
                var t = typeof(Il2Cpp.GardenCatcher);
                var can = AccessTools.Method(t, "CanAccept");
                if (can != null)
                    _harmony.Patch(can, postfix: new HarmonyMethod(typeof(GardenCatcherPatch), nameof(GardenCatcherPatch.CanAcceptPostfix)));
                var enter = AccessTools.Method(t, "OnTriggerEnter");
                if (enter != null)
                    _harmony.Patch(enter, prefix: new HarmonyMethod(typeof(GardenCatcherPatch), nameof(GardenCatcherPatch.OnTriggerPrefix)));
                var plant = AccessTools.Method(t, "Plant");
                if (plant != null)
                    _harmony.Patch(plant, prefix: new HarmonyMethod(typeof(GardenCatcherPatch), nameof(GardenCatcherPatch.PlantPrefix)));
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenCatcher.Patch", ex); }
        }

        /// <summary>El vac arma AmmoMetadata.Radiant desde el actor. Si el slime nació de nuestro
        /// spawner radiante, forzamos el flag para que el inventario y el disparo lo conserven.</summary>
        private static void TryPatchRadiantAmmo()
        {
            try
            {
                PatchAmmoGetter(typeof(Il2Cpp.IdentifiableActor), nameof(RadiantAmmoPatch.ActorPostfix));
                PatchAmmoGetter(typeof(Il2Cpp.Identifiable), nameof(RadiantAmmoPatch.IdentPostfix));

                var ammoType = typeof(Il2CppMonomiPark.SlimeRancher.Player.AmmoSlotManager);
                foreach (var m in ammoType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name != "MaybeAddToAnySlot") continue;
                    var ps = m.GetParameters();
                    if (ps.Length < 1 || ps[0].ParameterType.Name.IndexOf("AmmoMetadata", StringComparison.Ordinal) < 0)
                        continue;
                    _harmony.Patch(m,
                        prefix: new HarmonyMethod(typeof(RadiantAmmoPatch), nameof(RadiantAmmoPatch.AddPrefix)),
                        postfix: new HarmonyMethod(typeof(RadiantAmmoPatch), nameof(RadiantAmmoPatch.AddPostfix)));
                }

                var setMeta = typeof(Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot).GetMethod("SetFromMetadata",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (setMeta != null)
                    _harmony.Patch(setMeta, prefix: new HarmonyMethod(typeof(RadiantAmmoPatch), nameof(RadiantAmmoPatch.SetFromPrefix)));
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("RadiantAmmo.Patch", ex); }
        }

        private static void PatchAmmoGetter(Type type, string postfix)
        {
            var getter = type.GetMethod("get_AmmoMetadata",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                ?? type.GetMethod("get_AmmoMetadata", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (getter == null)
            {
                MelonLogger.Warning("[SCS] " + type.Name + ".get_AmmoMetadata no encontrado");
                return;
            }
            _harmony.Patch(getter, postfix: new HarmonyMethod(typeof(RadiantAmmoPatch), postfix));
        }

        public static void OnLocalDeath(Il2Cpp.PlayerDeathHandler __instance){
            try{
                var player=Il2Cpp.SceneContext.Instance?.Player;
                if(player!=null && (__instance.transform.IsChildOf(player.transform) ||
                    player.transform.IsChildOf(__instance.transform)))CustomSlimes.OceanWorlds.Knockout();
            }catch(Exception ex){ModEntry.LogErrorOnce("World.Death",ex);}
        }

        private static void TryPatchBeforeTeleport()
        {
            try
            {
                var type = typeof(Il2CppMonomiPark.SlimeRancher.World.Teleportation.TeleportNetwork);
                var capture = new HarmonyMethod(typeof(ModTeleportPatch).GetMethod(nameof(ModTeleportPatch.Capture)));
                foreach (string name in new[] { "TeleportImpl", "TeleportToDestinationImpl" })
                {
                    var method = AccessTools.DeclaredMethod(type, name);
                    if (method != null) _harmony.Patch(method, prefix: capture);
                }
                var destination = AccessTools.DeclaredMethod(typeof(Il2Cpp.TeleportablePlayer), "TeleportTo");
                if (destination != null)
                    _harmony.Patch(destination, prefix: new HarmonyMethod(typeof(ModTeleportPatch).GetMethod(nameof(ModTeleportPatch.Preload))));
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Teleport.Patch", ex); }
        }

        /// <summary>Nuestros LandPlots custom (clonados del prefab del juego) lanzan NullReferenceException en
        /// el <c>Start()</c> vanilla (algún ref interno que el juego espera no existe en el clon), pero IGUAL
        /// funcionan por nuestro cableado. Sin esto, al activarlos se spameaban CIENTOS de errores (lag + log).
        /// Finalizer = se traga la excepción de Start (NO afecta plots vanilla: esos no lanzan en Start).</summary>
        private static void TryPatchLandPlotStartSuppress()
        {
            try
            {
                var m = typeof(Il2Cpp.LandPlot).GetMethod("Start",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null)
                    _harmony.Patch(m,
                        prefix:new HarmonyMethod(typeof(LandPlotStartPatch),nameof(LandPlotStartPatch.Prefix)),
                        postfix:new HarmonyMethod(typeof(LandPlotStartPatch),nameof(LandPlotStartPatch.Postfix)),
                        finalizer: new HarmonyMethod(
                        typeof(LandPlotStartSuppressPatch).GetMethod(nameof(LandPlotStartSuppressPatch.Finalizer))));
            }
            catch (Exception ex) { MelonLogger.Warning($"[SCS] LandPlot.Start suppress: {ex.Message}"); }
        }

        private static void PatchPostfix(string typeName, string method, Type patchType, string patchMethod)
        {
            var t = FindType(typeName);
            if (t == null) { MelonLogger.Warning($"[SCS] type not found: {typeName}"); return; }
            MethodInfo m = null;
            try { m = t.GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
            catch (AmbiguousMatchException)
            {
                foreach (var mi in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (mi.Name == method) { m = mi; break; }
            }
            if (m == null) { MelonLogger.Warning($"[SCS] method not found: {typeName}.{method}"); return; }
            _harmony.Patch(m, postfix: new HarmonyMethod(patchType.GetMethod(patchMethod)));
        }

        private static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            { try { var t = asm.GetType(name); if (t != null) return t; } catch { } }
            return null;
        }

        private static void TryPatchFeederSpeedChange()
        {
            var uiType = FindType("Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot");
            if (uiType == null) return;

            foreach (var m in uiType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (m.Name.IndexOf("FeederSpeed", StringComparison.OrdinalIgnoreCase) < 0 &&
                    m.Name.IndexOf("FeedSpeed", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (m.GetParameters().Length > 2) continue;
                try
                {
                    _harmony.Patch(m, postfix: new HarmonyMethod(typeof(FeederSpeedChangePatch).GetMethod(nameof(FeederSpeedChangePatch.Postfix))));
                }
                catch { }
            }
        }

        private static void TryPatchFastForwardCorrals()
        {
            try
            {
                var ffType = typeof(Il2Cpp.RanchCellFastForwarder);
                var ffcMethod = AccessTools.Method(ffType, "FastForwardCorrals");
                if (ffcMethod != null)
                {
                    _harmony.Patch(ffcMethod,
                        prefix: new HarmonyMethod(typeof(RanchCellFFPatch).GetMethod(nameof(RanchCellFFPatch.Prefix),
                            BindingFlags.Static | BindingFlags.Public)));
                    return;
                }

                foreach (var m in ffType.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (m.Name.Contains("FastForward") && m.Name.Contains("Corral"))
                    {
                        _harmony.Patch(m,
                            prefix: new HarmonyMethod(typeof(RanchCellFFPatch).GetMethod(nameof(RanchCellFFPatch.Prefix),
                                BindingFlags.Static | BindingFlags.Public)));
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[FF] TryPatchFastForwardCorrals: {ex.Message}");
            }
        }

        // Let native cleanup run. Only handle an already missing reference on a CRB plot.
        private static class PlotCleanup
        {
            public static void Before(Il2CppLandPlot __instance,out bool __state)
            {
                __state=false;
                try{__state=IsOurLandPlot(__instance);}catch{ }
            }
            public static Exception After(Exception __exception,bool __state)
            {
                if(!__state || __exception==null)return __exception;
                if(__exception.GetType().FullName=="Il2CppInterop.Runtime.Il2CppException" &&
                    __exception.Message.Contains("System.NullReferenceException") &&
                    __exception.Message.Contains("LandPlot.OnDestroy"))return null;
                return __exception;
            }
        }

        internal static bool IsOurLandPlot(Il2CppLandPlot lp)
        {
            if (lp == null || lp.transform == null) return false;
            var t = lp.transform;
            while (t != null)
            {
                var loc = t.GetComponent<Il2CppLandPlotLocation>();
                if (loc != null && Placement.RealPlotFactory.IsOurLocation(loc)) return true;
                string n = t.name;
                if (n != null && (n == "RealPlotGhostPreview" || n.StartsWith("SCS_PlotRoot") || n.StartsWith("SCP_"))) return true;
                t = t.parent;
            }
            return false;
        }
    }

    /// <summary>Se traga la NRE del Start() vanilla de nuestros LandPlots custom (que igual funcionan) para no
    /// spamear el log ni lagear. Devolver null = excepción "manejada".</summary>
    public static class LandPlotStartSuppressPatch
    {
        public static Exception Finalizer(Il2CppLandPlot __instance, Exception __exception)
        {
            if (__exception == null || !GamePatches.IsOurLandPlot(__instance)) return __exception;
            ModEntry.LogErrorOnce("CustomLandPlot.Start", __exception);
            return null;
        }
    }

    public static class ProduceSavePatch
    {
        public static void Prefix(Il2CppMonomiPark.SlimeRancher.DataModel.GameModel __0,
            Il2CppMonomiPark.SlimeRancher.ISaveReferenceTranslation __2)
        {
            try
            {
                SceneBuilder.SceneCropHarvest.PurgePoisonActors(__0, __2);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ProduceSavePatch", ex); }
        }
    }

    /// <summary>
    /// Save-safe: PREFIX saca plots custom de RanchMetadata y escribe moddata;
    /// el juego guarda el .sav limpio; POSTFIX re-registra plots en vivo.
    /// Nunca debe tirar: un fallo acá no debe abortar el save vanilla.
    /// </summary>
    public static class ModSaveOnGameSavePatch
    {
        public static void Prefix()
        {
            SaveData.StartupTrace.Mark("preparación de guardado");
            try { SceneBuilder.NaturalNodes.CheckSavedNodes(); }
            catch (Exception ex) { ModEntry.LogErrorOnce("Recursos.Save",ex); }
            try { SaveData.VanillaSavePrep.PrepareForVanillaSave(); }
            catch (Exception ex) { MelonLogger.Warning($"[SCS] save prefix: {ex.Message}"); }
            SaveData.StartupTrace.Mark("guardado del juego");
        }

        public static void Postfix()
        {
            try { SaveData.VanillaSavePrep.RestoreAfterVanillaSave(); }
            catch (Exception ex) { MelonLogger.Warning($"[SCS] save postfix restore: {ex.Message}"); }
            try { Plots.PlotData.CaptureAndForceSave(); }
            catch (Exception ex) { MelonLogger.Warning($"[SCS] save postfix capture: {ex.Message}"); }
            SaveData.StartupTrace.Mark("guardado terminado");
        }
    }

    public static class ModTeleportPatch
    {
        public static void Capture()
        {
            try { Plots.PlotData.CaptureAllNow(); }
            catch (Exception ex) { ModEntry.LogErrorOnce("Teleport.CapturePlots", ex); }
        }

        public static void Preload(Vector3 __0)
        {
            try { SceneBuilder.PlacedCellStreamer.PreloadAround(__0, 140f); }
            catch (Exception ex) { ModEntry.LogErrorOnce("Teleport.Preload", ex); }
            try
            {
                Deferred.Run(() => Plots.PlotData.RestoreAllLinked(), 12);
                Deferred.Run(() => Plots.PlotData.RestoreAllLinked(), 40);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Teleport.RestorePlots", ex); }
        }
    }

    public static class GardenCatcherPatch
    {
        public static void OnTriggerPrefix(Il2Cpp.GardenCatcher __instance)
        {
            try
            {
                if (__instance == null) return;
                var lp = __instance.Activator;
                if (lp == null || !GamePatches.IsOurLandPlot(lp)) return;
                try
                {
                    var d = __instance._plantableDict;
                    if (d != null && d.Count > 0) return;
                }
                catch { }
                Placement.GardenDriver.ForceRewire(__instance);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenCatcher.OnTrigger", ex); }
        }

        public static void CanAcceptPostfix(Il2Cpp.GardenCatcher __instance, Il2Cpp.IdentifiableType id, ref bool __result)
        {
            if (__result || id == null || __instance == null) return;
            try
            {
                var lp = __instance.Activator;
                if (lp == null || !GamePatches.IsOurLandPlot(lp)) return;
                Placement.GardenDriver.ForceRewire(__instance);
                try
                {
                    var d = __instance._plantableDict;
                    if (d != null && d.ContainsKey(id)) { __result = true; return; }
                }
                catch { }
                try
                {
                    var g = __instance.FruitTypeGroup;
                    if (g != null && g.IsMember(id)) { __result = true; return; }
                }
                catch { }
                if (Placement.GardenPlantableStore.Accepts(id)) { __result = true; return; }
                Placement.GardenPlantableStore.AskUnlock();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenCatcher.CanAccept", ex); }
        }

        public static void PlantPrefix(Il2Cpp.GardenCatcher __instance)
        {
            try
            {
                if (__instance == null) return;
                var lp = __instance.Activator;
                if (lp == null || !GamePatches.IsOurLandPlot(lp)) return;
                Placement.GardenDriver.ForceRewire(__instance);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GardenCatcher.Plant", ex); }
        }
    }

    /// <summary>Fast-forward usando PlotData.GetAll() en vez de FindObjectsOfType (EVITA ALLOC LAG).
    /// El crecimiento del jardín lo maneja el JUEGO de forma nativa (no hay driver propio).</summary>
    public static class RanchCellFFPatch
    {
        public static void Prefix(Il2Cpp.RanchCellFastForwarder __instance, double __0, double __1, double __2)
        {
            try
            {
                foreach (var pd in Plots.PlotData.GetAll())
                {
                    if (pd?.LinkedObject == null) continue;
                    Il2CppLandPlot lp = null;
                    try { lp = pd.LinkedObject.GetComponentInChildren<Il2CppLandPlot>(true); } catch { }
                    if (lp == null || !GamePatches.IsOurLandPlot(lp)) continue;
                    if (!Placement.CorralRegistrationHelper.IsRegistered(lp)) continue;
                    Placement.CorralRegistrationHelper.RunFastForwardOps(lp, __instance);
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[FF] Error: {ex.Message}");
            }
        }
    }

    public static class LandPlotUpgradePatch
    {
        public static void Postfix(Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot __instance,
                                   Il2CppLandPlot.Upgrade upgrade, bool __result)
        {
            try
            {
                if (!__result || __instance == null) return;
                var lp = __instance.Activator;
                if (lp == null || !GamePatches.IsOurLandPlot(lp)) return;
                GameObject locGo = null;
                try { locGo = (lp.transform != null && lp.transform.parent != null) ? lp.transform.parent.gameObject : null; } catch { }
                if (locGo != null)
                    Placement.RealPlotManager.AddSavedUpgrade(locGo.name, upgrade.ToString());

                // Compra nueva: Apply + OnInitialPurchase (defaults), luego registrar y cablear.
                Placement.CorralRegistrationHelper.SyncUpgradeVisibility(lp);
                Placement.UpgradeActivationHelper.EnsureUpgradesActive(lp, freshPurchase: true, purchased: upgrade);
                Placement.CorralRegistrationHelper.RefreshRanchMetadata(lp);
                Deferred.Run(() =>
                {
                    try
                    {
                        string key = null;
                        try { key = lp.transform?.parent?.name; } catch { }
                        Placement.CorralRegistrationHelper.RegisterPlotForInit(lp, key);
                        Placement.UpgradeActivationHelper.EnsureUpgradesActive(lp, freshPurchase: false, purchased: upgrade);
                        Placement.CorralRegistrationHelper.RefreshRanchMetadata(lp);
                        if (upgrade == Il2CppLandPlot.Upgrade.PLORT_COLLECTOR)
                            Placement.CorralRegistrationHelper.ForceCollectNow(lp);
                    }
                    catch { }
                }, 5);
                Deferred.Run(() =>
                {
                    try { Placement.CorralRegistrationHelper.RefreshRanchMetadata(lp); } catch { }
                }, 22);

                Placement.FeederSpeedHelper.CaptureAndSave(lp);
            }
            catch (Exception ex) { MelonLogger.Warning("[CRB] LandPlotUpgrade: " + ex.Message); }
        }
    }

    public static class FeederSpeedChangePatch
    {
        public static void Postfix(Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot __instance)
        {
            try
            {
                var lp = __instance?.Activator;
                if (lp == null || !GamePatches.IsOurLandPlot(lp)) return;
                Placement.FeederSpeedHelper.CaptureAndSave(lp);
                Placement.FeederSpeedHelper.ApplySpeedToFeeder(lp);
            }
            catch (Exception ex) { MelonLogger.Warning("[CRB] FeederSpeed: " + ex.Message); }
        }
    }

    public static class LandPlotBuyPlotPatch
    {
        public static void Postfix(Il2CppMonomiPark.SlimeRancher.UI.Plot.LandPlotUIRoot __instance,
                                   GameObject plotPrefab)
        {
            try
            {
                var lp = __instance != null ? __instance.Activator : null;
                bool ours = GamePatches.IsOurLandPlot(lp);
                GameObject locGo = null;
                try { locGo = (lp != null && lp.transform != null && lp.transform.parent != null) ? lp.transform.parent.gameObject : null; } catch { }

                if (ours && locGo != null && plotPrefab != null)
                {
                    var prefabLp = plotPrefab.GetComponent<Il2CppLandPlot>();
                    if (prefabLp != null)
                        Placement.RealPlotManager.UpdateSavedType(locGo.name,
                            Placement.RealPlotManager.FromRealId(prefabLp.GetPlotId()));
                }

                Deferred.Run(() =>
                {
                    try
                    {
                        var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
                        if (canvases != null)
                            foreach (var c in canvases)
                                if (c != null && c.gameObject != null && c.gameObject.name == "DimBackground(Clone)")
                                    UnityEngine.Object.Destroy(c.gameObject);
                        if (__instance != null && __instance.gameObject != null)
                            __instance.Close();
                    }
                    catch { }
                }, 2);
            }
            catch (Exception ex) { MelonLogger.Warning("[CRB] LandPlotBuy: " + ex.Message); }
        }
    }

    public static class RadiantAmmoPatch
    {
        public static void ShowRadiantIcon(Il2CppMonomiPark.SlimeRancher.UI.AmmoSlotViewHolder __instance,
            Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot __0)
        {
            try{
                if(__0==null || !__0.Radiant || __0.Count<=0 || __instance._icon==null)return;
                var slime=__0.Id?.TryCast<Il2Cpp.SlimeDefinition>();
                if(slime==null || !CustomSlimes.SlimeLibrary.TryDesign(slime,out var design) || !design.Radiant)return;
                var radiant=slime.RadiantBase;
                if(radiant==null)return;
                var sprite=radiant.Icon;
                if(!sprite || sprite==slime.Icon)sprite=radiant.SmallIcon;
                if(sprite)__instance._icon.sprite=sprite;
            }catch(Exception ex){ModEntry.LogErrorOnce("RadiantAmmo.Icon",ex);}
        }
        public static void ActorPostfix(Il2Cpp.IdentifiableActor __instance,
            ref Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot.AmmoMetadata __result)
            => Force(__instance, ref __result);

        public static void IdentPostfix(Il2Cpp.Identifiable __instance,
            ref Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot.AmmoMetadata __result)
            => Force(__instance, ref __result);

        static void Force(Il2Cpp.Identifiable ident,
            ref Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot.AmmoMetadata result)
        {
            try
            {
                if (!Spawners.SpawnerManager.ActorShouldBeRadiant(ident)) return;
                Spawners.SpawnerManager.NoteRadiantVac();
                if (!result.Radiant) result.Radiant = true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("RadiantAmmo.Force", ex); }
        }

        public static void AddPrefix(ref Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot.AmmoMetadata metadata)
        {
            try
            {
                if (!metadata.Radiant && Spawners.SpawnerManager.PendingRadiantVac)
                    metadata.Radiant = true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("RadiantAmmo.AddPrefix", ex); }
        }

        public static void AddPostfix(bool __result)
        {
            try { if (__result) Spawners.SpawnerManager.ConsumePendingRadiantVac(); }
            catch (Exception ex) { ModEntry.LogErrorOnce("RadiantAmmo.AddPostfix", ex); }
        }

        public static void SetFromPrefix(ref Il2CppMonomiPark.SlimeRancher.Player.AmmoSlot.AmmoMetadata input)
        {
            try
            {
                if (!input.Radiant && Spawners.SpawnerManager.PendingRadiantVac)
                    input.Radiant = true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("RadiantAmmo.SetFromPrefix", ex); }
        }
    }
}
