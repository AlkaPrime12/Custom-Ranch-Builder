using System;
using System.Collections.Generic;
using System.Linq;
using SlimeCorralSpawn.Music;
using SlimeCorralSpawn.SaveData;
using Starlight.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static AreaZoneSaveEntry mapEdit;
        private static string AreaLabel(ZoneMusicCatalog.ZoneEntry zone)
        {
            try
            {
                var name=Starlight.Utils.NamingEUtil.GetName(zone.Zone,false);
                if(!string.IsNullOrWhiteSpace(name) && !name.StartsWith("No translation",StringComparison.OrdinalIgnoreCase))
                    return name;
            }
            catch(Exception e){ModEntry.LogErrorOnce("Music.ZoneName",e);}
            return zone.DisplayName;
        }
        static string editSlot;
        static RectTransform editChart;
        static Texture2D editTexture;
        static float nextPreview;
        static readonly List<float[]> newNodes=new();
        internal static AreaZoneSaveEntry MapTarget=>RanchNavigation.Active && _page==Page.MapEdit && CanEditMap()?mapEdit:null;
        static float editSpan;
        static int districtIndex,districtPage;
        static bool tracing,pickingNode;
        static MapDistrict draftZone;
        static readonly List<float[]> outline=new();
        static bool CanEditMap()=>editSlot==ModDataManager.CurrentSlotId && mapEdit is {Published:false,VanillaMissions:false} &&
            !ModDataManager.IsGuest && !Starlight.Networking.Multiplayer.IsClient &&
            ModDataManager.GetCurrentData()?.AreaZones?.Contains(mapEdit)==true;
        static void OpenNodePicker(AreaZoneSaveEntry z){
            EditMap(z);
            if(!CanEditMap())return;
            pickingNode=true;
            if(z.Districts.Count==0)tracing=true;
            Render(Page.MapEdit);
        }
        static void PlaceNode(){
            if(!CanEditMap() || draftZone==null)return;
            pickingNode=false;
            var focus=draftZone.Points;
            var at=MissionRegions.Origin(mapEdit)+new Vector3(focus.Average(p=>p[0]),0,focus.Average(p=>p[1]));
            Leave(()=>MapNodes.Begin(mapEdit,at));
        }
        static void EditMap(AreaZoneSaveEntry target){
            pickingNode=false;
            editSlot=ModDataManager.CurrentSlotId;mapEdit=target;
            tracing=false;districtPage=0;outline.Clear();newNodes.Clear();
            if(!CanEditMap())return;
            WorldMapLayer.RequestPreview(target);
            Render(Page.MapEdit);
        }

        static void AreaActions(AreaZoneSaveEntry z,int y){
            void Journal(bool stations){
                MissionRegions.Editing=z;
                if(stations){journalZone=z.Id;ShowLetter(LetterPage.Stations);}
                else OpenJournal();
            }
            Button(T("Misiones","Missions"),-136,y,250,46,()=>Journal(false),true);
            Button("Intercom",136,y,250,46,()=>Journal(true),true);
            Button(T("Cápsulas","Pods"),408,y,250,46,()=>OpenAreaPods(z),true);
        }
        static void MapEditor(){
            if(!CanEditMap())return;
            var zones=mapEdit.Districts;
            if(!tracing && !pickingNode){
                Button(T("+ Nodo de mapa","+ Map node"),-408,-403,250,46,()=>OpenNodePicker(mapEdit),true);
                AreaActions(mapEdit,-403);
            }
            var area=Box(-193,-21,680,680,UIColor.Accent,4);
            area.color=Color.Lerp(new Color(.04f,.25f,.36f),SlimeLibrary.ColorOf(mapEdit.WorldSea==0?0x187693:mapEdit.WorldSea),.32f);
            editChart=area.rectTransform;
            var map=WorldMapLayer.Preview(mapEdit,out float span);
            editTexture=map;
            editSpan=Math.Max(48,span);
            foreach(var d in zones)foreach(var v in d.Points)
                editSpan=Math.Max(editSpan,2*Math.Max(Math.Abs(v[0]),Math.Abs(v[1]))+10);
            foreach(var v in outline)editSpan=Math.Max(editSpan,2*Math.Max(Math.Abs(v[0]),Math.Abs(v[1])));
            if(map!=null){
                var child=WorldMapLayer.MapChild("CRB.MapPreview",editChart);
                var view=child.gameObject.AddComponent<RawImage>();view.raycastTarget=false;view.texture=map;
                var size=mapEdit.CustomWorld?Vector2.one*span:new Vector2(Math.Max(32,mapEdit.Size[0]+48),Math.Max(32,mapEdit.Size[2]+48));
                child.anchorMin=(Vector2.one-size/editSpan)*.5f;child.anchorMax=(Vector2.one+size/editSpan)*.5f;
                child.offsetMin=child.offsetMax=Vector2.zero;
            }else{
                for(int i=-3;i<=3;i++){
                    Box(-193+i*85,-21,1,680,UIColor.Accent,0).color=new Color(1,1,1,.25f);
                    Box(-193,-21+i*85,680,1,UIColor.Accent,0).color=new Color(1,1,1,.25f);
                }
                Text(T("Vista sin explorar","Uncharted area"),-193,281,476,49,18);
            }
            Vector2 Point(float[] p)=>new(-193+680*p[0]/editSpan,-21+680*p[1]/editSpan);
            void Trace(IList<float[]> points,Color color,bool selected){
                for(int i=0;i<points.Count;i++){
                    var a=Point(points[i]);var b=Point(points[(i+1)%points.Count]);
                    if(selected)Box(a.x,a.y,12,12,UIColor.Accent,6).color=color;
                    if(points.Count<2)continue;
                    var line=Box((a.x+b.x)/2,(a.y+b.y)/2,(a-b).magnitude,selected?4:2,UIColor.Accent,0);
                    line.color=color;line.rectTransform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg);
                }
            }
            foreach(var zone in zones)Trace(zone.Points,SlimeLibrary.ColorOf(zone.Tint),false);
            Trace(outline,new Color(1,.86f,.26f),true);
            Text(pickingNode?T("Elegí zona para el nodo","Choose node area"):mapEdit.Name,355,297,364,63,24).richText=false;
            Button(T("Clima","Weather"),355,210,358,64,OpenWeather,true);
            Button(T("Seleccionar zonas","Select zones"),355,131,358,63,()=>{
                if(zones.Count>=32)return;
                tracing=true;outline.Clear();Render(Page.MapEdit);
            });
            if(tracing){
                Text(T("Marcá al menos tres puntos. Enter cierra el contorno.","Mark at least three points. Press Enter to close the outline."),355,25,354,116,20);
                Button(T("Deshacer","Undo")+"   ·   "+outline.Count,355,-88,352,62,UndoPoint,true);
                Button("Enter",355,-173,352,62,FinishOutline);
                Button(T("Cancelar","Cancel"),355,-259,352,62,()=>EditMap(mapEdit),true);
            }else{
                int pages=Math.Max(1,(zones.Count+4)/5);
                districtPage=Math.Clamp(districtPage,0,pages-1);
                for(int i=0;i<5 && districtPage*5+i<zones.Count;i++){
                    int k=districtPage*5+i;
                    Button(zones[k].Name,355,49-i*73,354,60,()=>{
                        draftZone=zones[k] with{};districtIndex=k;newNodes.Clear();if(pickingNode)PlaceNode();else Render(Page.District);
                    },true);
                }
                if(pages>1){
                    Button("<",234,-324,92,51,()=>{districtPage=(districtPage+pages-1)%pages;Render(Page.MapEdit);},true);
                    Text((districtPage+1)+" / "+pages,355,-324,128,52,18);
                    Button(">",476,-324,92,51,()=>{districtPage=(districtPage+1)%pages;Render(Page.MapEdit);},true);
                }
            }
        }
        static void UndoPoint(){
            if(outline.Count>0)outline.RemoveAt(outline.Count-1);
            Render(Page.MapEdit);
        }
        static void FinishOutline(){
            if(outline.Count<3)return;
            districtIndex=-1;newNodes.Clear();draftZone=new MapDistrict{Points=outline.ToArray(),Name=""};
            tracing=false;outline.Clear();if(pickingNode)PlaceNode();else Render(Page.District);
        }
        static void MapEditorInput(){
            if(!editChart || !CanEditMap())return;
            if(Time.unscaledTime>=nextPreview){
                nextPreview=Time.unscaledTime+.4f;
                if(WorldMapLayer.Preview(mapEdit,out _)!=editTexture){Render(Page.MapEdit);return;}
            }
            if(!tracing)return;
            if(InputHelper.GetKeyDown(KeyCode.Return) || InputHelper.GetKeyDown(KeyCode.KeypadEnter)){FinishOutline();return;}
            if(InputHelper.GetMouseButtonDown(1)){UndoPoint();return;}
            if(!InputHelper.GetMouseButtonDown(0) || outline.Count>=64)return;
            var canvas=editChart.GetComponentInParent<Canvas>();
            var camera=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(editChart,InputHelper.GetMousePosition(),camera,out var local) ||
                !editChart.rect.Contains(local))return;
            var uv=Rect.PointToNormalized(editChart.rect,local)-Vector2.one*.5f;
            outline.Add(new[]{Math.Clamp(uv.x*editSpan,-359.99f,359.99f),Math.Clamp(uv.y*editSpan,-359.99f,359.99f)});
            Render(Page.MapEdit);
        }
        static void DistrictEditor(){
            if(!CanEditMap() || draftZone==null)return;
            var zones=mapEdit.Districts;
            Field(T("Nombre","Name"),draftZone.Name,298,63,48,s=>draftZone=draftZone with{Name=s});
            Button(T("Ocultar con nubes","Hide under clouds")+"   "+Loc.T(draftZone.Hidden?"on_label":"off_label"),-277,207,527,64,()=>{
                draftZone=draftZone with{Hidden=!draftZone.Hidden};Render(Page.District);
            },!draftZone.Hidden);
            Button(T("+ Nodo de mapa","+ Map node"),278,207,524,64,PlaceNode);
            var nodes=zones.Select(d=>d.Node).Concat(newNodes).Where(p=>p!=null).DistinctBy(p=>(p[0],p[1],p[2])).ToList();
            int chosen=nodes.FindIndex(p=>p.SequenceEqual(draftZone.Node??Array.Empty<float>()));
            void CycleNode(int step){
                int next=(chosen+1+step+nodes.Count+1)%(nodes.Count+1)-1;
                draftZone=draftZone with{Node=next<0?null:nodes[next]};Render(Page.District);
            }
            Button("<",-482,122,104,54,()=>CycleNode(-1),true);
            Button(">",482,122,104,54,()=>CycleNode(1),true);
            Text(chosen<0?T("Sin nodo de mapa","No map node"):T("Nodo de mapa","Map node")+
                $" {chosen+1} / {nodes.Count}   ·   X {draftZone.Node[0]:0.#}   Z {draftZone.Node[2]:0.#}",0,122,836,58,22);
            if(ZoneMusicCatalog.Zones.Count==0)ZoneMusicCatalog.Build();
            var icons=ZoneMusicCatalog.Zones.Where(z=>z.Zone?.Icon!=null).DistinctBy(z=>z.Zone.Icon.GetInstanceID()).ToList();
            int index=icons.FindIndex(z=>z.ReferenceId==draftZone.Icon);
            void CycleIcon(int step){
                if(icons.Count==0)return;
                var pick=icons[(Math.Max(0,index)+icons.Count+step)%icons.Count];
                draftZone=draftZone with{Icon=pick.ReferenceId};Render(Page.District);
            }
            if(index<0 && icons.Count>0){index=0;draftZone=draftZone with{Icon=icons[0].ReferenceId};}
            Button("<",-482,13,104,55,()=>CycleIcon(-1),true);
            Button(">",482,13,104,55,()=>CycleIcon(1),true);
            if(index>=0){
                var icon=Box(-333,12,102,102,UIColor.Accent);
                icon.sprite=icons[index].Zone.Icon;icon.preserveAspect=true;icon.color=SlimeLibrary.ColorOf(draftZone.Tint);
                Text(AreaLabel(icons[index]),60,12,655,71,23);
            }
            int[] tints={0xffffff,0xffbd77,0xff779a,0xb296ff,0x79c4ff,0x4ce7df,0x97e780,0xffed74};
            for(int i=0;i<tints.Length;i++){
                int tint=tints[i],x=-469+134*i;
                Button("",x,-103,123,63,()=>{draftZone=draftZone with{Tint=tint};Render(Page.District);},draftZone.Tint!=tint);
                Box(x,-103,99,40,UIColor.Accent,10).color=SlimeLibrary.ColorOf(tint);
            }
            Button(T("Nombre sobre el mapa","Name on map")+"   "+Loc.T(draftZone.HideLabel?"off_label":"on_label"),-265,-196,528,58,()=>{
                draftZone=draftZone with{HideLabel=!draftZone.HideLabel};Render(Page.District);
            },draftZone.HideLabel);
            _status=Text("",275,-196,520,88,17);
            Button(T("Guardar","Save"),268,-298,512,68,()=>{
                if(!CanEditMap())return;
                bool unlocked=draftZone.Node!=null && zones.Any(d=>d.Revealed && d.Node!=null && d.Node.SequenceEqual(draftZone.Node));
                var value=draftZone with{Name=draftZone.Name.Trim(),Revealed=unlocked};
                if(!value.Valid()){
                    _status.text=T("Revisá el nombre, el contorno y el nodo de las zonas ocultas.","Check the name and outline. Hidden zones need a map node.");return;
                }
                if(districtIndex<0 && zones.Count<32)zones.Add(value);
                else if(districtIndex>=0 && districtIndex<zones.Count)zones[districtIndex]=value;
                newNodes.Clear();ModDataManager.ForceSave();RanchNetwork.Changed();WorldMapLayer.Dirty();Render(Page.MapEdit);
            });
            Button(T("Cancelar","Cancel"),-268,-298,512,68,()=>Render(Page.MapEdit),true);
        }
        internal static void NodePlaced(float[] point){
            if(point!=null && draftZone!=null){
                newNodes.Add(point);
                draftZone=draftZone with{Node=point,Hidden=true};
            }
            if(CanEditMap())RanchNavigation.Request(RanchNavigation.Source.MapNode);
        }
    }

    internal static partial class WorldMapLayer
    {
        internal static RectTransform MapChild(string name,RectTransform parent)=>Child(name,parent);
        internal static void RequestPreview(AreaZoneSaveEntry z){
            if(!ready.TryGetValue(CacheId(z),out var parts) || parts.Count==0){ready.Remove(CacheId(z));requestedRevision=-1;prepareAt=0;}
        }
        internal static Texture2D Preview(AreaZoneSaveEntry z,out float span){
            string id=CacheId(z);
            float w=z.CustomWorld?Math.Max(48,z.Size[0]):Math.Max(32,z.Size[0]+48);
            float h=z.CustomWorld?w:Math.Max(32,z.Size[2]+48);
            if(ready.TryGetValue(id,out var parts) && parts.Count>0){
                if(z.CustomWorld)w=h=LandSpan(parts);
                span=Math.Max(w,h);
                int hash=Signature(parts);
                string key=TextureKey(id+"/edit",w,h);
                if(charts.TryGetValue(key,out var chart) && chart.hash==hash && chart.tex)return chart.tex;
                var task=Bake(id+"/edit",parts,w,h,!z.CustomWorld,hash);
                if(task.IsCompletedSuccessfully)return Upload(key,task,hash,z.CustomWorld?WorldChart.N:WorldChart.SheetSize(id));
                if(charts.TryGetValue(TextureKey(id,w,h),out var old) && old.hash==hash && old.tex)return old.tex;
            }
            span=Math.Max(w,h);
            return null;
        }
    }
}
