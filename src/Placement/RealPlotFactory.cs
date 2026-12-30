using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Il2CppLandPlot = Il2Cpp.LandPlot;
using Il2CppLandPlotLocation = Il2Cpp.LandPlotLocation;
using Il2CppCellDirector = Il2Cpp.CellDirector;

namespace SlimeCorralSpawn.Placement
{
    public static class RealPlotFactory
    {
        public static readonly HashSet<Il2CppLandPlotLocation> OurLocations = new HashSet<Il2CppLandPlotLocation>();
        private static readonly Dictionary<string, GameObject> _roots = new Dictionary<string, GameObject>();
        private static int generation;
        private const int MaxReplaceRetries = 4;

        public static bool IsOurLocation(Il2CppLandPlotLocation loc)
        {
            return loc != null && OurLocations.Contains(loc);
        }

        // RegisterLandPlot can synchronously receive a pending RT snapshot. A
        // second build is scheduled for the following frame. Both paths must
        // refer to the same model and purchase table, even on an empty corral.
        internal static bool Bind(Il2CppLandPlot plot, Il2CppLandPlotLocation location)
        {
            if (plot==null || !IsOurLocation(location) || string.IsNullOrEmpty(location._id)) return false;
            var model=Il2Cpp.SceneContext.Instance?.GameModel?.GetLandPlotModel(location._id);
            if(model==null || (model.gameObj!=null && model.gameObj!=location.gameObject))return false;
            model.gameObj=location.gameObject;
            model.upgrades??=new Il2CppSystem.Collections.Generic.HashSet<Il2CppLandPlot.Upgrade>();
            if(plot._model?.Pointer!=model.Pointer){
                if(Starlight.Networking.Multiplayer.IsActive && model.typeId==plot.TypeId)
                    plot.SetModel(model);
                else plot.InitModel(model);
                if(plot._model?.Pointer!=model.Pointer)plot.SetModel(model);
            }
            return plot._model?.Pointer==model.Pointer;
        }

        private static float nextCheck;
        internal static void CheckLinks()
        {
            if(!Starlight.Networking.Multiplayer.IsActive || Time.unscaledTime<nextCheck || !CanSpawn())return;
            nextCheck=Time.unscaledTime+.75f;
            var gm=Il2Cpp.SceneContext.Instance.GameModel;
            if(gm.expectingPush)return;
            foreach(var pd in Plots.PlotData.GetAll()){
                if(pd?.LinkedObject==null || !pd.LinkedObject.activeInHierarchy)continue;
                var location=pd.LinkedObject.GetComponent<Il2CppLandPlotLocation>();
                if(!IsOurLocation(location))continue;
                var plot=pd.GetLandPlot();
                if(plot==null)continue;
                var model=gm.GetLandPlotModel(location._id);
                if(model!=null && plot._model?.Pointer==model.Pointer && model.upgrades!=null && model.gameObj==pd.LinkedObject)continue;
                if(model==null || model.gameObj==null)gm.RegisterLandPlot(location._id,pd.LinkedObject);
                CorralRegistrationHelper.HoldUpgrades(plot);
                if(!Bind(plot,location))continue;
                ApplySavedUpgrades(plot,pd.UniqueId);
                CorralRegistrationHelper.WirePlotComponents(plot);
                CorralRegistrationHelper.RegisterPlotForInit(plot,pd.UniqueId);
            }
        }

        public static void ApplySavedUpgrades(Il2CppLandPlot lp, string plotKey)
        {
            if (lp == null) return;
            var pd = SlimeCorralSpawn.Plots.PlotData.Find(plotKey);
            if (pd == null || pd.PurchasedUpgrades == null || pd.PurchasedUpgrades.Count == 0) return;

            var sc = Il2Cpp.SceneContext.Instance;
            if (sc == null) return;

            // A restore is not a purchase. Replay through the same non-purchase
            // upgrader path as a loaded vanilla plot, without publishing buy RPCs.
            try
            {
                var location=lp.GetComponentInParent<Il2CppLandPlotLocation>(true);
                if(!IsOurLocation(location) || string.IsNullOrEmpty(location._id))return;
                var model=sc.GameModel?.GetLandPlotModel(location._id);
                if(model==null)return;
                if(lp._model?.Pointer!=model.Pointer)lp.InitModel(model);
                FeederSpeedHelper.RestoreToModel(model,pd);
                model.upgrades??=new Il2CppSystem.Collections.Generic.HashSet<Il2CppLandPlot.Upgrade>();
                var added=new Il2CppSystem.Collections.Generic.List<Il2CppLandPlot.Upgrade>();
                foreach (var u in pd.PurchasedUpgrades)
                {
                    if (!Enum.TryParse<Il2CppLandPlot.Upgrade>(u, out var up)) continue;

                    // El recolector guardado dice "PLORT_COLLECTOR" a secas, pero el estanque y el
                    // incinerador esperan SU variante. Conceder la generica en esas parcelas es lo que
                    // hacia que el recolector no apareciera: el upgrader no encontraba nada que activar.
                    if (up == Il2CppLandPlot.Upgrade.PLORT_COLLECTOR)
                    {
                        var real = CollectorUpgradeMap.For(pd.PlotType);
                        if (real == Il2CppLandPlot.Upgrade.NONE) continue;   // esa parcela no lleva recolector
                        up = real;
                    }

                    if(up!=Il2CppLandPlot.Upgrade.NONE && model.upgrades.Add(up))added.Add(up);
                }
                if(added.Count!=0)
                    lp.ApplyUpgrades(added.Cast<Il2CppSystem.Collections.Generic.IEnumerable<Il2CppLandPlot.Upgrade>>(),false);
                // Las mejoras ya estan aplicadas: recien AHORA existen los objetos que traen (recolector
                // elder del Deluxe Coop, recolectores de estanque/incinerador). Se vuelve a registrar para
                // que RanchMetadata rearme sus arrays incluyendolos -- si no, el juego no los conoce.
                CorralRegistrationHelper.RefreshRanchMetadata(lp);
            }
            catch (Exception e) { ModEntry.LogErrorOnce("ApplySavedUpgrades", e); }

            // Apply + cableado van en RegisterAndInitialize (después de RegisterToRanchMetadata).
        }

        public static bool ContextReady()=>Il2Cpp.SceneContext.Instance!=null && Il2Cpp.GameContext.Instance!=null;

        private static bool CanSpawn()
        {
            var scene=Il2Cpp.SceneContext.Instance;
            return scene!=null && scene.GameModel!=null && scene.Player!=null &&
                scene.Player.activeInHierarchy && Il2Cpp.GameContext.Instance!=null;
        }

        public static GameObject SpawnRealPlot(string plotKey, Vector3 pos, Quaternion rot, Il2CppLandPlot.Id plotId)
        {
            var sc = Il2Cpp.SceneContext.Instance;
            var gc = Il2Cpp.GameContext.Instance;
            if (!CanSpawn() || gc.LookupDirector==null) return null;

            if(activeModel!=sc.GameModel.Pointer)ResetRoots();
            GameObject root = GetRootForPosition(pos);
            var obj = new GameObject(plotKey);
            // LandPlotLocation.Awake registers its ID immediately, including with SR2MP.
            obj.SetActive(false);
            var lpl = obj.AddComponent<Il2CppLandPlotLocation>();
            OurLocations.Add(lpl);
            lpl._id = "plot" + plotKey;
            if (root != null) obj.transform.SetParent(root.transform);
            obj.transform.position = pos;
            obj.transform.rotation = rot;

            if (plotId == Il2CppLandPlot.Id.NONE) plotId = Il2CppLandPlot.Id.EMPTY;

            obj.SetActive(true);
            // If the cell is disabled, defer registration until its location wakes.
            if(obj.activeInHierarchy && sc.GameModel.GetLandPlotModel(lpl._id)?.gameObj!=obj)
                sc.GameModel.RegisterLandPlot(lpl._id, obj);
            EnsurePlotModel(sc, lpl._id);
            var registered=sc.GameModel.GetLandPlotModel(lpl._id);
            if(registered!=null){
                registered.upgrades??=new Il2CppSystem.Collections.Generic.HashSet<Il2CppLandPlot.Upgrade>();
                if(registered.typeId==Il2CppLandPlot.Id.NONE || registered.typeId==Il2CppLandPlot.Id.EMPTY)
                    registered.typeId=plotId;
            }

            // Do not create and destroy a temporary EMPTY LandPlot. The location and
            // its model already exist, so instantiate only the requested prefab.
            int epoch=generation;
            var gameModel=sc.GameModel;
            bool Live()=>epoch==generation && obj!=null && lpl!=null && sc!=null && gc!=null &&
                sc==Il2Cpp.SceneContext.Instance && gc==Il2Cpp.GameContext.Instance &&
                sc.GameModel!=null && sc.GameModel.Pointer==gameModel.Pointer && IsOurLocation(lpl);
            void Spawn(int attempt){
                if(!Live())return;
                EnsurePlotModel(sc,lpl._id);
                var model=gameModel.GetLandPlotModel(lpl._id);
                var prefab=gc.LookupDirector==null?null:gc.LookupDirector.GetPlotPrefab(plotId);
                if(model==null || prefab==null || !CanSpawn() || (model.gameObj!=null && model.gameObj!=obj)){
                    if(attempt<MaxReplaceRetries)Deferred.Run(()=>Spawn(attempt+1),4);
                    return;
                }
                var existing=obj.GetComponentInChildren<Il2CppLandPlot>(true);
                // When py8 built the child first, finish the CRB wiring on it.
                var go=existing!=null ? (Bind(existing,lpl)?existing.gameObject:null) : CreatePlotChild(lpl,prefab,sc);
                if(go==null){
                    if(attempt<MaxReplaceRetries)Deferred.Run(()=>Spawn(attempt+1),4);
                    return;
                }
                if(plotId==Il2CppLandPlot.Id.EMPTY){
                    var pd=Plots.PlotData.Find(plotKey);
                    if(pd!=null)pd.ContentReady=true;
                }else FinalizeSpawnedPlot(sc,obj,plotKey,lpl,go);
            }
            Deferred.Run(()=>Spawn(0),1);

            return obj;
        }

        private static void EnsurePlotModel(Il2Cpp.SceneContext sc, string plotModelId)
        {
            if (sc == null || string.IsNullOrEmpty(plotModelId)) return;
            try
            {
                if (sc.GameModel.GetLandPlotModel(plotModelId) != null) return;
                sc.GameModel.InitializeLandPlotModel(plotModelId);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("EnsurePlotModel." + plotModelId, ex); }
        }

        internal static GameObject CreatePlotChild(Il2CppLandPlotLocation location, GameObject prefab, Il2Cpp.SceneContext scene)
        {
            if(location==null || prefab==null || scene==null || scene!=Il2Cpp.SceneContext.Instance ||
                !IsOurLocation(location) || !CanSpawn())return null;
            var model=scene.GameModel.GetLandPlotModel(location._id);
            if(model==null)return null;
            var go=UnityEngine.Object.Instantiate(prefab,location.transform);
            if(go==null)return null;
            go.transform.localPosition=Vector3.zero;
            go.transform.localRotation=Quaternion.identity;
            go.transform.localScale=Vector3.one;
            var plot=go.GetComponentInChildren<Il2CppLandPlot>(true);
            if(plot==null){UnityEngine.Object.Destroy(go);return null;}
            try{
                CorralRegistrationHelper.HoldUpgrades(plot);
                if(!Bind(plot,location))throw new InvalidOperationException("Parcela sin modelo activo");
            }
            catch(Exception e){
                UnityEngine.Object.Destroy(go);
                ModEntry.LogErrorOnce("Plot.InitModel",e);
                return null;
            }
            return go;
        }

        private static void FinalizeSpawnedPlot(Il2Cpp.SceneContext sc, GameObject obj, string plotKey,
            Il2CppLandPlotLocation lpl, GameObject plotGo)
        {
            Deferred.Run(() =>
            {
                if(sc==null || sc!=Il2Cpp.SceneContext.Instance || obj==null || !IsOurLocation(lpl))return;
                Il2CppLandPlot newLp = null;
                try { newLp = plotGo != null ? plotGo.GetComponent<Il2CppLandPlot>() : null; } catch { }
                // GUARDA: obj puede haberse destruido entre el spawn y este frame diferido → tiraba NRE en bucle.
                if (newLp == null && obj != null)
                {
                    try { newLp = obj.GetComponentInChildren<Il2CppLandPlot>(); } catch { newLp = null; }
                }
                if (newLp == null) return;   // plot destruido / aún no listo → no seguir

                if(!Bind(newLp,lpl))return;
                ApplySavedUpgrades(newLp, plotKey);
                try { CorralRegistrationHelper.BindPlotStorage(newLp); }
                catch (Exception e) { ModEntry.LogErrorOnce("Plot.Storage", e); }
                CorralRegistrationHelper.SyncUpgradeVisibility(newLp);
                CorralRegistrationHelper.WirePlotComponents(newLp);

                Deferred.Run(() =>
                {
                    if(sc==null || sc!=Il2Cpp.SceneContext.Instance || obj==null || !IsOurLocation(lpl))return;
                    var pdc = SlimeCorralSpawn.Plots.PlotData.Find(plotKey);
                    if (pdc == null) return;
                    Il2CppLandPlot lp2 = newLp;
                    if (lp2 == null && obj != null)
                    {
                        try { lp2 = obj.GetComponentInChildren<Il2CppLandPlot>(); } catch { lp2 = null; }
                    }
                    if (lp2 == null) return;
                    CorralRegistrationHelper.RegisterPlotForInit(lp2, plotKey);
                }, 3);
            }, 2);
        }

        private static IntPtr activeModel;
        public static void ResetRoots()
        {
            // Loading an additive terrain cell is not a new ranch. Dropping the
            // location set here made live plots lose their model and drivers.
            var current=Il2Cpp.SceneContext.Instance?.GameModel?.Pointer??IntPtr.Zero;
            _cachedCellDirectors=null;
            if(current!=IntPtr.Zero && current==activeModel){
                OurLocations.RemoveWhere(location=>location==null);
                return;
            }
            activeModel=current;
            _roots.Clear();
            OurLocations.Clear();
            generation++;nextCheck=0;
            CorralRegistrationHelper.ClearRegistrationState();
        }

        internal static IEnumerable<GameObject> GetAllRoots()
        {
            foreach (var r in _roots.Values)
                if (r != null) yield return r;
        }

        private static Il2CppCellDirector[] _cachedCellDirectors;
        private static float _cellDirectorCacheTime;

        private static Il2CppCellDirector[] GetCellDirectors()
        {
            if (_cachedCellDirectors==null || Time.time - _cellDirectorCacheTime > 30f)
            {
                _cachedCellDirectors = UnityEngine.Object.FindObjectsOfType<Il2CppCellDirector>();
                _cellDirectorCacheTime = Time.time;
            }
            return _cachedCellDirectors;
        }

        private static GameObject GetRootForPosition(Vector3 pos)
        {
            // A custom world has no vanilla cell. A distant mainland cell can
            // hibernate or unload under a guest while their corral is in use.
            if(CustomSlimes.OceanWorlds.Current(pos)!=null){
                var scene=Il2Cpp.SceneContext.Instance.gameObject.scene;
                if(scene.IsValid() && scene.isLoaded){
                    string key="crbWorld/"+scene.handle;
                    if(_roots.TryGetValue(key,out var live) && live!=null)return live;
                    var anchor=new GameObject("SCS_PlotRoot_Worlds");
                    SceneManager.MoveGameObjectToScene(anchor,scene);
                    return _roots[key]=anchor;
                }
                return null;
            }
            var cells = GetCellDirectors();
            Il2CppCellDirector best = null; float bestDist = float.MaxValue;
            if (cells != null)
                foreach (var c in cells)
                {
                    if (c == null) continue;
                    float d = (c.transform.position - pos).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; best = c; }
                }
            if (best == null) return null;
            string sceneName = best.gameObject.scene.name;
            if (_roots.TryGetValue(sceneName, out var r) && r != null) return r;
            var go = new GameObject("SCS_PlotRoot_" + sceneName);
            try { SceneManager.MoveGameObjectToScene(go, best.gameObject.scene); } catch { }
            go.transform.SetParent(best.transform);
            _roots[sceneName] = go;
            return go;
        }
    }
}
