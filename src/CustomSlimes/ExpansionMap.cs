using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppMonomiPark.SlimeRancher.UI.Map;
using SlimeCorralSpawn.SaveData;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        sealed class ExpansionLayer {
            internal string key,id;
            internal int signature;
            internal RawImage image;
            internal Texture2D texture,fog;
            internal Task<Color32[]> pixels;
            internal SurveyQueue jobs;
            internal List<WorldChart.Footprint> pieces;
            internal float width,height;
        }
        static Map expansionMap;
        static string chartKey;
        static int chartSignature;
        static readonly Dictionary<string,(Texture2D tex,int hash)> charts=new();
        static void Remember(string key,Texture2D tex,int hash){
            if(charts.TryGetValue(key,out var old)&&old.tex!=null&&old.tex!=tex)Object.Destroy(old.tex);
            if(charts.Count>=8&&!charts.ContainsKey(key)){
                foreach(var entry in charts){
                    if(entry.Value.tex==texture||expansions.Exists(e=>e.texture==entry.Value.tex))continue;
                    Object.Destroy(entry.Value.tex);charts.Remove(entry.Key);break;
                }
            }
            charts[key]=(tex,hash);
        }
        static void RestoreChart(string key,RawImage target){
            if(!charts.TryGetValue(key,out var old)||old.tex==null)return;
            target.texture=old.tex;target.color=Color.white;target.enabled=true;
        }
        // Published lists are immutable. Their identity lasts until a geometry edit.
        static int Signature(List<WorldChart.Footprint> list)=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(list);
        internal static void ResetCharts(){
            epoch++;readingMeshes.Clear();readingColors.Clear();
            try{Close();}catch(Exception e){ModEntry.LogErrorOnce("WorldMap.Reset",e);}
            ReleaseMotion();
            if(pointer)Object.Destroy(pointer);
            if(plotImage)Object.Destroy(plotImage);
            plotImage=null;
            pointer=null;cached=null;controller=null;fallbackAt=nextProbe=check=0;
            ClearPreparation();
            foreach(var item in charts.Values)if(item.tex!=null)Object.Destroy(item.tex);
            Dirty();warm.Clear();patterns.Clear();charts.Clear();surveys.Clear();surveyedVertices=0;meshCopies.Clear();copiedVertices=0;
        }
        static RectTransform TerrainParent(Map active,out int index){
            var root=active._rectTransform;
            index=0;
            if(root!=null){
                Transform first=null;
                foreach(var fog in active.GetComponentsInChildren<FogMapElement>(true)){
                    var t=fog.transform;
                    while(t.parent!=null && t.parent!=root)t=t.parent;
                    if(t.parent==root && (first==null||t.GetSiblingIndex()<first.GetSiblingIndex()))first=t;
                }
                if(first!=null){index=first.GetSiblingIndex();return root;}
            }
            return active.BelowMarkersContainer?.GetComponent<RectTransform>()??root;
        }
        static readonly List<ExpansionLayer> expansions=new();
        static readonly Dictionary<string,RectTransform> ranchPlots=new();
        static int seenPlots;
        static float lastPlotScale;
        static Rect plotArea;
        static int pinRevision;
        internal static void PlotsChanged()=>pinRevision++;
        static void PositionRanchPlots(Map active,Rect area){
            var parent=active.BelowMarkersContainer?.GetComponent<RectTransform>()??active._rectTransform;
            if(!parent)return;
            if(seenPlots!=pinRevision || plotArea!=area){
                lastPlotScale=0;
                seen.Clear();
                foreach(var plot in ModDataManager.GetCurrentData().Plots){
                    if(plot?.Position is not {Length:3} p || !area.Contains(new Vector2(p[0],p[2]),true))continue;
                    if(!plotImage)plotImage=PlotIcon();
                    string id="Plot."+plot.UniqueId;
                    if(!seen.Add(id))continue;
                    if(!ranchPlots.TryGetValue(id,out var pin)||!pin){
                        ranchPlots[id]=pin=Child("CRB."+id,parent);
                        var icon=pin.gameObject.AddComponent<RawImage>();
                        icon.raycastTarget=false;icon.texture=plotImage;
                    }
                    pin.localPosition=active.GetMapPosition(new Vector3(p[0],p[1],p[2]),parent);
                    float angle=plot.Rotation is {Length:4} r?new Quaternion(r[0],r[1],r[2],r[3]).eulerAngles.y:0;
                    pin.localRotation=Quaternion.Euler(0,0,-angle);
                    pin.SetAsLastSibling();
                }
                removed.Clear();
                foreach(var item in ranchPlots)if(!seen.Contains(item.Key))removed.Add(item.Key);
                foreach(string id in removed){if(ranchPlots[id])Object.Destroy(ranchPlots[id].gameObject);ranchPlots.Remove(id);}
                seenPlots=pinRevision;plotArea=area;
            }
            if(ranchPlots.Count==0)return;
            float span=38f/Mathf.Max(.01f,Mathf.Abs(parent.lossyScale.x));
            if(Math.Abs(span-lastPlotScale)<.01f)return;
            lastPlotScale=span;
            foreach(var pin in ranchPlots.Values)if(pin&&Mathf.Abs(pin.sizeDelta.x-span)>.01f)pin.sizeDelta=Vector2.one*span;
        }
        static void CloseExpansions(){
            foreach(var pin in ranchPlots.Values)if(pin)Object.Destroy(pin.gameObject);
            ranchPlots.Clear();
            foreach(var layer in expansions){
                if(layer.image!=null)Object.Destroy(layer.image.gameObject);
                if(layer.fog)Object.Destroy(layer.fog);
            }
            expansions.Clear();
            expansionMap=null;
        }
        static void TickExpansions(MapUI screen){
            var active=screen?screen._map:null;
            if(active!=expansionMap)CloseExpansions();
            if(!active || active._projectionHelper==null || !active.gameObject.activeInHierarchy)return;
            if(!expansionMap){
                var parent=TerrainParent(active,out int index);
                var zones=ChartAreas();
                if(parent==null || zones==null || screen._viewModel==null)return;
                var area=screen._viewModel._worldRect;
                if(area.width==0 || area.height==0)return;
                expansionMap=active;visibleRevision=revision;seenPlots=pinRevision-1;
                foreach(var z in zones){
                    if(z==null || z.CustomWorld || z.VanillaMissions || z.Origin?.Length!=3 || z.Size?.Length!=3)continue;
                    var center=new Vector2(z.Origin[0],z.Origin[2]);
                    float w=Mathf.Max(32,z.Size[0]+48),h=Mathf.Max(32,z.Size[2]+48);
                    if(!area.Overlaps(new Rect(center.x-w/2,center.y-h/2,w,h),true))continue;
                    var jobs=new SurveyQueue();
                    var pieces=Capture(z,center,jobs);
                    if(pieces.Count==0&&!jobs.Pending)continue;
                    // The native marker projection accounts for the current tab and pivot.
                    var a=active.GetMapPosition(new Vector3(center.x-w/2,0,center.y-h/2),parent);
                    var b=active.GetMapPosition(new Vector3(center.x+w/2,0,center.y+h/2),parent);
                    var rect=Child("CRB.Expansion."+z.Id,parent);
                    rect.SetSiblingIndex(index);
                    rect.localPosition=(a+b)*.5f;
                    rect.sizeDelta=new(Mathf.Abs(b.x-a.x),Mathf.Abs(b.y-a.y));
                    var raw=rect.gameObject.AddComponent<RawImage>();
                    raw.uvRect=new Rect(a.x>b.x?1:0,a.y>b.y?1:0,a.x>b.x?-1:1,a.y>b.y?-1:1);
                    raw.raycastTarget=false;raw.enabled=false;
                    string key=TextureKey(CacheId(z),w,h);
                    RestoreChart(key,raw);
                    var fog=ExpansionDistricts(z,rect,w,h,raw.uvRect.width,raw.uvRect.height);
                    expansions.Add(new ExpansionLayer{fog=fog,id=CacheId(z),key=key,texture=raw.texture?.TryCast<Texture2D>(),image=raw,jobs=jobs,pieces=pieces,width=w,height=h});
                    if(ModDiagnostics.Enabled)ModEntry.LogInfo("[WorldMap] "+z.Name+" · "+pieces.Count+" formas en el mapa base");
                }
            }
            if(screen._viewModel!=null)PositionRanchPlots(active,screen._viewModel._worldRect);
            bool surveyed=false;
            foreach(var layer in expansions){
                if(layer.pieces!=null && !surveyed){
                    surveyed=true;
                    if(!layer.jobs.FinishSlice(650))continue;
                    var parts=layer.pieces;
                    layer.pieces=null;
                    layer.signature=Signature(parts);
                    if(layer.image.enabled&&charts.TryGetValue(layer.key,out var last)&&last.hash==layer.signature)continue;
                    layer.pixels=Bake(layer.id,parts,layer.width,layer.height,true,layer.signature);
                }
                if(layer.pixels?.IsCompleted!=true || !layer.image)continue;
                var task=layer.pixels;layer.pixels=null;
                var tex=layer.texture=Upload(layer.key,task,layer.signature,WorldChart.SheetSize(layer.id));
                layer.image.texture=tex;layer.image.enabled=true;
                break;
            }
        }
    }
}
