using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;
using Il2CppLandPlotLocation = Il2Cpp.LandPlotLocation;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Elimina previews huérfanos (cuadrícula azul) y reintenta plots que quedaron en EMPTY.
    /// </summary>
    internal static class SceneArtifactCleanup
    {
        private static float _nextSweep;
        private static readonly Stack<(Transform parent,int index)> pending=new();
        private static int plotIndex=-1;

        internal static void Tick()
        {
            if (plotIndex<0 && pending.Count==0 && Time.time<_nextSweep) return;
            if (PlacementManager.IsPlacing || SceneBuilder.NativeSceneLoader.HeavyFrame ||
                !RealPlotFactory.ContextReady()) return;
            if (plotIndex<0 && pending.Count==0)
            {
                _nextSweep=Time.time+30f;
                plotIndex=0;
                foreach (var root in RealPlotFactory.GetAllRoots())
                    if (root!=null) pending.Push((root.transform,0));
            }

            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/4000;
            if(plotIndex>=0) RetryStuckEmptyPlots(end);
            // Never materialize the entire transform hierarchy when a terrain cell arrives.
            for(int i=0; i<48 && pending.Count>0 && System.Diagnostics.Stopwatch.GetTimestamp()<end; i++)
            {
                var (parent,index)=pending.Pop();
                if (parent==null || index>=parent.childCount) continue;
                var t=parent.GetChild(index);
                pending.Push((parent,index+1));
                if(t==null)continue;
                if(t.name is "RealPlotGhostPreview" or "PlacementGhost")
                    UnityEngine.Object.Destroy(t.gameObject);
                else if(t.childCount>0)pending.Push((t,0));
            }
        }

        internal static void OnSceneLoaded()
        {
            pending.Clear();
            plotIndex=-1;
            _nextSweep=Time.time+.5f;
        }

        private static void RetryStuckEmptyPlots(long end)
        {
            try
            {
                var sc = Il2Cpp.SceneContext.Instance;
                var gc = Il2Cpp.GameContext.Instance;
                if (sc == null || gc == null) return;

                var plots=Plots.PlotData.GetAll();
                for(int i=0; i<4 && plotIndex<plots.Count; i++)
                {
                    if(i>0 && System.Diagnostics.Stopwatch.GetTimestamp()>=end)break;
                    var pd=plots[plotIndex++];
                    if (pd?.LinkedObject == null || pd.PlotType == PlotType.Empty || pd.PlotType == PlotType.House)
                        continue;

                    var lpl = pd.LinkedObject.GetComponent<Il2CppLandPlotLocation>();
                    if (lpl == null || !RealPlotFactory.IsOurLocation(lpl)) continue;

                    Il2CppLandPlot lp = null;
                    lp = pd.GetLandPlot();
                    if (lp == null) continue;

                    Il2CppLandPlot.Id expected = RealPlotManager.ToRealId(pd.PlotType);
                    if (expected == Il2CppLandPlot.Id.EMPTY) continue;

                    Il2CppLandPlot.Id current;
                    try { current = lp.GetPlotId(); } catch { continue; }
                    if (current == expected) continue;

                    var targetPrefab = gc.LookupDirector.GetPlotPrefab(expected);
                    if (targetPrefab == null) continue;

                    EnsurePlotModel(sc, lpl._id);
                    var model = sc.GameModel.GetLandPlotModel(lpl._id);
                    if (model == null) continue;

                    if(current!=Il2CppLandPlot.Id.EMPTY || lp.gameObject==pd.LinkedObject)continue;
                    var newPlotGo=RealPlotFactory.CreatePlotChild(lpl,targetPrefab,sc);
                    if(newPlotGo==null)continue;
                    lp.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(lp.gameObject);
                    Il2CppLandPlot newLp = null;
                    try { newLp = newPlotGo.GetComponent<Il2CppLandPlot>(); } catch { }
                    if (newLp == null) newLp = pd.LinkedObject.GetComponentInChildren<Il2CppLandPlot>();

                    RealPlotFactory.ApplySavedUpgrades(newLp, pd.UniqueId);
                    CorralRegistrationHelper.SyncUpgradeVisibility(newLp);
                    CorralRegistrationHelper.RegisterPlotForInit(newLp, pd.UniqueId);
                }
                if(plotIndex>=plots.Count)plotIndex=-1;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneArtifactCleanup.RetryEmpty", ex); }
        }

        private static void EnsurePlotModel(Il2Cpp.SceneContext sc, string plotModelId)
        {
            if (sc == null || string.IsNullOrEmpty(plotModelId)) return;
            try
            {
                if (sc.GameModel.GetLandPlotModel(plotModelId) != null) return;
                sc.GameModel.InitializeLandPlotModel(plotModelId);
            }
            catch { }
        }
    }
}
