using System;
using HarmonyLib;
using UnityEngine;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Use the game's normal before-removal step. Never block the main thread,
    // change timeScale, replace a Starlight callback or hold scene activation.
    internal static class ChartStartup
    {
        static SceneLoader.LoadStep beforeRemoval;
        static Il2CppSystem.Action poll;
        static bool waiting,finished,gameplayLoad;
        static int lastFrame;
        static float started,holdStarted;
        internal static bool Active {get;private set;}
        internal static void Install(HarmonyLib.Harmony harmony){
            beforeRemoval=(Action<Il2CppSystem.Action<SceneLoadErrorData>>)BeforeRemoval;
            poll=(Action)Poll;
            var method=AccessTools.DeclaredMethod(typeof(SceneLoader),nameof(SceneLoader.EnqueueLoadSceneGroup));
            harmony.Patch(method,prefix:new HarmonyMethod(typeof(ChartStartup),nameof(Register)));
        }
        static void Register(SceneLoader __instance,SceneGroup __0,SceneLoadingParameters __2){
            try{
                gameplayLoad=__0!=null && __0.IsGameplay && __0.ShowLoadingScreen && __0!=__instance.MainMenuSceneGroup;
                if(!gameplayLoad || __2==null)return;
                Reset();
                var prior=__2.BeforeLoadScreenRemoved;
                // Parameters may be reused by the game.
                if(prior!=null)prior=Il2CppSystem.Delegate.Remove(prior,beforeRemoval)?.TryCast<SceneLoader.LoadStep>();
                var combined=Il2CppSystem.Delegate.Combine(prior,beforeRemoval)?.TryCast<SceneLoader.LoadStep>();
                if(combined!=null)__2.BeforeLoadScreenRemoved=combined;
                ModEntry.LogInfo("[WorldMap] Gameplay loading screen detected.");
            }catch(Exception e){ModEntry.LogErrorOnce("Chart.RegisterLoad",e);}
        }
        internal static void Reset(){
            Stop();finished=false;
        }
        internal static void Stop(){
            bool resume=Active;
            waiting=Active=false;finished=true;
            if(resume){
                PlacedCellStreamer.ResumeRestoration();
                UI.StructureManager.ResumeRestoration();
            }
        }
        static bool Eligible(SceneLoader loader)=>!ModEntry.Quitting && loader!=null &&
            loader.IsSceneLoadInProgress && !loader.HasAnyLoadErrors &&
            Placement.RealPlotFactory.ContextReady() && Il2Cpp.SceneContext.Instance.GameModel!=null;
        internal static void Tick(){
            if(finished || !gameplayLoad)return;
            var loader=Il2Cpp.SystemContext.Instance?.SceneLoader;
            if(!Eligible(loader)){
                if(Active)Stop();
                return;
            }
            if(!Active && (ModDataManager.IsSlotResolved || Starlight.Networking.Multiplayer.IsClient ||
                ModDataManager.PeekCurrentSlot()!=null)){
                Active=true;
                started=Time.realtimeSinceStartup;
                ModEntry.LogInfo("[WorldMap] Native loading · "+PerformanceMode.Current);
            }
        }
        static void BeforeRemoval(Il2CppSystem.Action<SceneLoadErrorData> onFailure){
            try{
                Tick();
                if(!Active || waiting)return;
                waiting=true;lastFrame=-1;
                holdStarted=Time.realtimeSinceStartup;
                Poll();
            }catch(Exception e){Stop();ModEntry.LogErrorOnce("Chart.BeforeRemoval",e);}
        }
        static void Poll(){
            try{
                if(!waiting)return;
                var loader=Il2Cpp.SystemContext.Instance?.SceneLoader;
                if(!Eligible(loader)){Stop();return;}
                float now=Time.realtimeSinceStartup;
                int pending=SceneBuilderManager.PendingSpawns;
                bool network=RanchNetwork.AwaitingInitialState;
                bool restored=SceneBuilderManager.StartupReady;
                bool plots=Plots.PlotData.HasPendingRestore();
                bool structures=UI.StructureManager.HasPendingRestore();
                bool local=Plots.PlotData.Registered && restored && !plots && !structures;
                float held=now-holdStarted;
                bool terrain=Plots.PlotData.Registered && SceneBuilderManager.ArrivalTerrainReady &&
                    !UI.StructureManager.HasPendingFloorRestore();
                // RT may deliver its first snapshot only after gameplay starts.
                if(lastFrame==Time.frameCount || RestorePolicy.ReleaseWithTerrain((int)PerformanceMode.Current,held,network,terrain,local,WorldMapLayer.Prepared)){
                    if(!network && !terrain && held>=RestorePolicy.TerrainWaitLimit)
                        ModEntry.LogInfo($"[Loading] Landing protection active. Save registered {Plots.PlotData.Registered}, structure floors pending {UI.StructureManager.HasPendingFloorRestore()}, {SceneBuilderManager.ArrivalStatus}.");
                    ModEntry.LogInfo($"[WorldMap] Native loading {now-started:0.00}s · CRB wait {held:0.00}s · pending {pending}, sync {network}, nearby {restored}, plots pending {plots}, structures pending {structures}, chart {WorldMapLayer.Prepared}");
                    Stop();return;
                }
                lastFrame=Time.frameCount;
                loader.EnqueueDelaySeconds("CRB.Map",.05f);
                loader.Enqueue("CRB.MapReady",poll);
            }catch(Exception e){Stop();ModEntry.LogErrorOnce("Chart.LoadQueue",e);}
        }

        internal static void RestorePaused(){
            if(!Active || !Placement.RealPlotFactory.ContextReady())return;
            var game = Il2Cpp.SceneContext.Instance?.GameModel;
            if(game==null || game.expectingPush)return;
            VerifiedPrefabCache.Tick();
            AddressablesSafe.Tick();
            if(!Placement.PlacementManager.LitTemplateReady)Placement.PlacementManager.WarmLitTemplate();
            Plots.PlotData.UpdateRetry();
            if(!Plots.PlotData.Registered || RanchNetwork.AwaitingInitialState)return;
            SceneModelLibrary.Tick();
            PlacedCellStreamer.Tick();
            SceneBuilderManager.UpdateRetry();
            UI.StructureManager.UpdateRetry();
            if(SceneBuilderManager.PrioritizingFloors)return;
            if(SceneBuilderManager.PendingSpawns==0)SceneBuilderManager.ProcessMaintenance();
            SceneFinish.Tick();
        }
    }
}
