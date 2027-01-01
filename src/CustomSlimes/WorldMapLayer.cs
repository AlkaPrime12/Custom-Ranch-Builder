using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppMonomiPark.SlimeRancher.UI.Framework.Displays;
using Il2CppMonomiPark.SlimeRancher.UI.Map;
using Il2CppTMPro;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using UnityEngine;
using UnityEngine.UI;
using Controller=Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCharacterController;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Keep the game's map input, zoom, pan and waypoint conversion. The custom chart
    // lives on the open map instance only. Never edit shared MapDefinition assets.
    internal static partial class WorldMapLayer
    {
        static MapUI ui;
        static MapViewModel vm;
        static Map map;
        static Rect oldWorld,oldArea,world;
        static bool projected;
        static TextMeshProUGUI zoomTitle;
        static string savedZoom;
        static RectTransform heading;
        static MapUI cached;
        static Controller controller;
        static Vector2 oldScale,oldOffset,oldAnchor;
        static RectTransform content,player,objective;
        static readonly List<RectTransform> radios=new();
        static RawImage image;
        static Texture2D texture,pointer;
        static TextMeshProUGUI title;
        static string savedTitle;
        static AreaZoneSaveEntry zone;
        static float check;
        static WorldChart.Climate climate;
        static Task<Color32[]> draw;
        static bool changed;
        static List<WorldChart.Footprint> shapes;
        static float width,height,detailSpan;

        // MapUI can be parented to a different canvas by another display manager.
        // Resolve the live screen on demand without installing IL2CPP detours at boot.
        static float nextProbe,radioCheck,radioScale;
        static bool probingMenus;
        // MapUI is created by the active display. Capture it before the first
        // LateUpdate rather than waiting for the periodic fallback lookup.
        internal static void ScreenOpened(MapUI __instance){
            if(ModEntry.Quitting)return;
            cached=__instance;nextProbe=check=fallbackAt=0;
        }
        static float fallbackAt;
        static MapUI FindScreen(){
            // The map is a runtime display. Starlight and the game do not
            // necessarily place it under the current input target.
            try{
                var manager=UIDisplayManager.Instance;
                var layers=manager?._runtimeLayers;
                if(layers!=null)foreach(var layer in layers){
                    var displays=layer?.ActiveDisplays;
                    if(displays==null)continue;
                    for(int i=displays.Count-1;i>=0;i--){
                        var display=displays[i];
                        if(display==null || display.IsHidden || display.IsClosing)continue;
                        var root=display.DisplayGameObject;
                        if(root==null)root=display.RootGameObject;
                        var candidate=root!=null?root.GetComponentInChildren<MapUI>(true):null;
                        if(Visible(candidate))return candidate;
                    }
                }
            }catch(Exception ex){ModEntry.LogErrorOnce("WorldMap.Display",ex);}
            float now=Time.unscaledTime;
            if(now<fallbackAt)return null;
            // Runtime displays are checked above. Limit broad searches while walking.
            fallbackAt=now+(Time.timeScale==0 || Cursor.visible ? .2f : 3f);
            foreach(var screen in Resources.FindObjectsOfTypeAll<MapUI>())
                if(Visible(screen))return screen;
            return null;
        }

        static RectTransform Child(string name,RectTransform parent){
            var root=new GameObject(name);
            root.layer=parent.gameObject.layer;
            var rect=root.AddComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            rect.anchoredPosition=Vector2.zero;
            return rect;
        }
        static Vector2 XZ(Vector3 pos)=>new(pos.x,pos.z);
        static bool In(float[] pos,Vector2 center)=>pos?.Length==3&&
            Math.Abs(pos[0]-center.x)<360&&Math.Abs(pos[2]-center.y)<360;
        static SurveyQueue surveysInProgress;
        static List<WorldChart.Footprint> Capture(AreaZoneSaveEntry z,Vector2 center,SurveyQueue jobs){
            var id=CacheId(z);
            if(ready.TryGetValue(id,out var previous))return previous;
            var pieces=new List<WorldChart.Footprint>();
            float sea=0;
            try{sea=OceanWorlds.LevelFor(z);}catch(Exception e){ModEntry.LogErrorOnce("Chart.Sea",e);}
            bool local=localTiles.TryGetValue(z,out var data);
            if(!local)data=ModDataManager.GetCurrentData();
            // The save is complete even while scene cells are still being restored.
            string prefix="area_scene_"+z.Id+"_";
            string sourcePrefix=FormattableString.Invariant($"{z.Id}|{center.x:R}|{center.y:R}|");
            // A reflection plane can be absent, or still at y=0 on scene load.
            // A cluster of rooted plants is evidence of a lower, playable bank.
            if(!z.CustomWorld){
                var anchors=new List<float>();
                foreach(var m in data.SceneModels){
                    if(m?.Position?.Length!=3 || m.UniqueId?.StartsWith(prefix,StringComparison.Ordinal)!=true ||
                       m.Key?.Contains("flower",StringComparison.OrdinalIgnoreCase)!=true)continue;
                    anchors.Add(m.Position[1]);
                }
                sea=WorldChart.BankLevel(sea,anchors);
            }
            bool Matches(float[] p)=>z.CustomWorld?In(p,center):p?.Length==3 && Math.Abs(p[0]-center.x)<=z.Size[0]*.5f && Math.Abs(p[2]-center.y)<=z.Size[2]*.5f;
            void Append(SceneModelSaveEntry item){
                if(item?.Position?.Length!=3 || !local && (z.CustomWorld?!In(item.Position,center):
                   item.UniqueId?.StartsWith("area_scene_",StringComparison.Ordinal)==true?!item.UniqueId.StartsWith(prefix,StringComparison.Ordinal):!Matches(item.Position)))return;
                var live=SceneBuilderManager.FindPlacedInternal(item.UniqueId);
                var pt=new Vector3(item.Position[0],item.Position[1],item.Position[2]);
                string key=(item.Key??"").ToLowerInvariant();
                bool grass=SurfaceGrass.GrassName(item.Key) || SurfaceGrass.GrassName(item.Finish) ||
                    key.StartsWith("areafieldshill") || key.StartsWith("areahillfields");
                bool floor=live?.WalkableTerrain==true || grass || SceneModelLibrary.IsWalkableTerrain(null,item.Key);
                var scale=item.Scale3?.Length==3?new Vector3(Math.Abs(item.Scale3[0]),1,Math.Abs(item.Scale3[2])):Vector3.one*Mathf.Max(.1f,item.Scale);
                var size=scale*(floor?15:3);
                if(live!=null && PlacedSceneRenderBudget.TryBounds(live.LiveInstanceId,out var b)){pt=b.center;size=b.size;}
                bool stone=key.Contains("rock") || key.Contains("cliff") || key.Contains("boulder") || key.Contains("stone") || key.Contains("ledge") || key.Contains("mountain") || key.Contains("hill") || key.Contains("pillar") || key.Contains("column");
                bool pine=key.Contains("pine")||key.Contains("boreal")&&!stone||key.Contains("conifer")||key.Contains("icetree");
                bool bush=key.Contains("bush")||key.Contains("shrub")||key.Contains("fern")||key.Contains("flower")||key.Contains("hedge");
                bool tree=pine||key.Contains("tree")||key.Contains("palm")||key.Contains("leaves");
                stone=!tree && (stone || key.Contains("mtn") || key.Contains("mound"));
                bool crystal=WorldChart.IsCrystal(key)&&!tree;
                var style=WorldChart.TerrainKind(item.Zone,key);
                if(style==WorldChart.Surface.Slab && (item.Scale3?.Length!=3 ||
                   Math.Abs(item.Scale3[1])*6>Math.Min(Math.Abs(item.Scale3[0]),Math.Abs(item.Scale3[2]))))
                    style=WorldChart.Surface.Normal;
                if(key.Contains("ceilingunstable")){style=WorldChart.Surface.CoolRock;stone=true;}
                if(style==WorldChart.Surface.Normal && stone && !grass &&
                    (key.Contains("mtnrock")||key.Contains("rockfields")) &&
                    (item.Zone?.Contains("Bluffs",StringComparison.OrdinalIgnoreCase)==true ||
                     item.Zone?.Contains("LabyrinthCore",StringComparison.OrdinalIgnoreCase)==true))
                    style=WorldChart.Surface.CoolRock;
                // A legacy whole-object color can be saved for an emissive
                // prismatic gadget even though its shader ignores that color.
                if(WorldChart.Sandy(style)){
                    grass=false;stone=false;floor=true;
                }else if(style==WorldChart.Surface.Flower){
                    grass=false;stone=false;bush=true;floor=false;
                }else if(style==WorldChart.Surface.Moss&&!tree){
                    grass=true;
                }else if(!string.IsNullOrEmpty(item.Finish) || item.TintRgb>0 && style!=WorldChart.Surface.Carousel)
                    style=WorldChart.Surface.Normal;
                int turfColor=WorldChart.BiomeColor(item.Zone,key,true);
                int color=item.TintRgb>0?item.TintRgb-1:key.Contains("water")?0x44c9da:
                    tree||bush?FoliageColor(key,pine):key.Contains("sand")?0xe6be88:
                    crystal?WorldChart.MineralColor(key):stone?WorldChart.BiomeColor(item.Zone,key,false):grass?turfColor:0x9a9eb2;
                if(style==WorldChart.Surface.Flower && item.TintRgb<=0)color=WorldChart.Bloom(key,null);
                if(item.TintRgb<=0 || !WorldChart.Sandy(style)&&style!=WorldChart.Surface.Moss || key.Contains("rocklayered"))color=WorldChart.SurfaceTint(style,color);
                if(style==WorldChart.Surface.Moss)turfColor=color;
                var stamp=new WorldChart.Footprint(pt.x-center.x,pt.z-center.y,size.x,size.z,0,color,true,floor?0:1){
                    Style=style,Glow=SceneLiquids.IsLava(item.Key)||key.Contains("lavaflow")?2:
                        key.Contains("lantern")||key.Contains("lamp")||key.Contains("torch")||key.Contains("lightbulb")?1:0,
                    Stone=stone&&!crystal,Crystal=crystal,Floor=floor,Elevation=pt.y+size.y*.5f,Depth=size.y,Tree=tree,Sea=sea,
                    Hill=stone&&grass&&key.Contains("hill")&&!key.Contains("flat")&&item.TintRgb==0&&string.IsNullOrEmpty(item.Finish),
                    Bush=bush,Crown=pine?7:key.Contains("palm")?5:key.Contains("bonsai")?3:tree||bush?4:0,
                    Source=sourcePrefix+RanchNetwork.ModelRow(item),
                    Thin=key.Contains("fence")||key.Contains("rail"),Cap=grass?(item.TintRgb>0?color:turfColor):0};
                if(live?.LinkedObject!=null){
                    try{if(Survey(live,center,stamp,pieces,jobs))return;}
                    catch(Exception ex){ModEntry.LogErrorOnce("WorldMap.Geometry",ex);}
                }
                if(item.UniqueId!=null && surveys.TryGetValue(item.UniqueId,out var saved) && saved.parts.Count>0 &&
                    saved.parts[0].Source==stamp.Source)pieces.AddRange(saved.parts);
                else pieces.Add(stamp);
            }
            // The base-map projection is fixed. Process its entries in slices.
            if(!z.CustomWorld){
                var snapshot=data.SceneModels.ToArray();
                for(int start=0;start<snapshot.Length;start+=16){
                    int first=start;
                    jobs.Add(()=>{
                        for(int j=first;j<Math.Min(first+16,snapshot.Length);j++)Append(snapshot[j]);
                    });
                }
            }else foreach(var item in data.SceneModels)Append(item);
            foreach(var s in data.Structures){
                if(s?.Position?.Length!=3 || !local && !Matches(s.Position))continue;
                float sx=s.ScaleXYZ?.Length==3?Math.Abs(s.ScaleXYZ[0]):s.Scale;
                float sz=s.ScaleXYZ?.Length==3?Math.Abs(s.ScaleXYZ[2]):s.Scale;
                float angle=s.Rotation?.Length==4?new Quaternion(s.Rotation[0],s.Rotation[1],s.Rotation[2],s.Rotation[3]).eulerAngles.y*Mathf.Deg2Rad:0;
                var surface=WorldChart.SandKind((s.Surface??s.DefinitionId??"").ToLowerInvariant());
                bool green=!WorldChart.Sandy(surface)&&(s.DefinitionId=="f_grass"||s.Mat==(int)Themes.MatKind.Grass||SurfaceGrass.GrassName(s.Surface));
                bool starter=z.CustomWorld && s.DefinitionId=="free_floor" && (s.SizeX==24 && s.SizeZ==24 || z.LocalStudio && s.UniqueId=="area_structure_"+z.Id+"_1") &&
                    Math.Abs(s.Position[0]-center.x)<.1f && Math.Abs(s.Position[2]-center.y)<.1f && Math.Abs(s.Position[1]-z.Origin[1])<.1f;
                int color=green?0x41b5a1:WorldChart.SurfaceTint(surface,0xf1ba82);
                if(s.Tint?.Length>=3)color=RGB(s.Tint);
                float rise=s.DefinitionId=="free_floor" || s.DefinitionId?.StartsWith("f_")==true ? .3f : 0;
                pieces.Add(new WorldChart.Footprint(s.Position[0]-center.x,s.Position[2]-center.y,(starter?s.SizeX*1.25f:s.SizeX>0?s.SizeX:4)*sx,
                    (starter?s.SizeZ*1.25f:s.SizeZ>0?s.SizeZ:4)*sz,angle,color,starter,2){Style=surface,Floor=rise>0,Elevation=s.Position[1]+rise*(s.ScaleXYZ?.Length==3?Math.Abs(s.ScaleXYZ[1]):s.Scale)});
            }
            foreach(var poly in data.Polygons)if(poly.Verts?.Length>=9 && poly.Verts.Length<=1536 &&
                (z.CustomWorld?Math.Abs(poly.Verts[0]-center.x)<360 && Math.Abs(poly.Verts[2]-center.y)<360:Matches(new[]{poly.Verts[0],0,poly.Verts[2]})))
                TracePolygon(poly,center,pieces);
            if(z.CustomWorld && WorldPortals.TryWorldAnchor(out var gate)&&WorldPortals.Link?.Id==z.PackageId)
                pieces.Add(new WorldChart.Footprint(gate.x-center.x,gate.z-center.y,1.8f,1.8f,0,0x4af9ff,true,4){Elevation=gate.y+2});
            for(int i=0;i<pieces.Count;i++)pieces[i]=pieces[i] with{Sea=sea};
            if(!local && !z.CustomWorld && (pieces.Count>0||jobs.Pending))QueueNativeCover(z,center,pieces,jobs,sea);
            int generation=revision;
            jobs.Completed=()=>{if(revision==generation)ready[id]=pieces;};
            return pieces;
        }
        static WorldChart.Climate Sky(AreaZoneSaveEntry z){
            var p=z.Weather;
            if(p?.Active!=null&&p.Events!=null&&p.Events.TryGetValue(p.Active,out var e)&&e!=null){
                bool wet=p.Active.Contains("Rain",StringComparison.OrdinalIgnoreCase) ||
                    p.Active.Contains("Thunder",StringComparison.OrdinalIgnoreCase);
                return new(z.WorldSea,z.CloudTint,wet?e.Rain:-1,wet?e.Intensity:0);
            }
            var control=ui._mapDirector!=null?WorldWeather.Control:null;
            int rain=control==null?0:Mathf.RoundToInt(Mathf.Max(control.GetRainVisualIntensity(),control.GetThunderstormVisualIntensity())*10)*10;
            return new(z.WorldSea,z.CloudTint,-1,rain);
        }
        static WorldChart.Climate SafeSky(AreaZoneSaveEntry z){
            try{return Sky(z);}
            catch(Exception e){ModEntry.LogErrorOnce("WorldMap.Sky",e);return new(z.WorldSea,z.CloudTint,-1,0);}
        }
        static void Paint(WorldChart.Climate sky){
            climate=sky;
            chartSignature=Signature(shapes);
            bool reuse=texture!=null&&charts.TryGetValue(chartKey,out var last)&&last.hash==chartSignature;
            float w=detailSpan,h=detailSpan;
            sky=sky with{
                Water=sky.Water==0?WorldChart.DefaultWater:sky.Water,
                Clouds=sky.Clouds==0?0xe3f1f8:sky.Clouds
            };
            waterColor=WorldChart.Blend(sky.Water,sky.Rain<0?0x263855:sky.Rain,Math.Clamp(sky.Strength/100f,0,1)*.22f);
            SetSea(waterColor);
            if(reuse)return;
            draw=Bake(CacheId(zone),shapes,w,h,false,chartSignature);
        }
        static int centerFrames,waterColor,revision;
        static int visibleRevision,observedRevision;
        static float refreshAfter;
        static void Center(Vector2 pos){
            if(vm==null)return;
            vm._anchorTween=null;
            vm._worldRect=world;
            vm.SetCursorOffsetFromCenter(Vector2.zero);
            vm.CenterOnWorldPosition(pos);
            if(content==null || !ui)return;
            // Some tabs use a padded native rectangle. Check where the actual
            // player anchor landed after layout, in viewport coordinates.
            var viewport=ui.GetComponent<RectTransform>();
            if(!viewport)return;
            // Native anchor changes can be delayed or clamped at minimum zoom.
            // Measure the visible marker in parent space after layout has settled.
            var target=viewport.TransformPoint(viewport.rect.center);
            var point=content.TransformPoint(Rect.NormalizedToPoint(content.rect,Rect.PointToNormalized(world,pos)));
            content.anchoredPosition+=(Vector2)content.parent.InverseTransformVector(target-point);
        }
        static void FitChart(){
            if(!image)return;
            var span=new Vector2(detailSpan/width,detailSpan/height);
            image.rectTransform.anchorMin=(Vector2.one-span)*.5f;
            image.rectTransform.anchorMax=(Vector2.one+span)*.5f;
            image.rectTransform.offsetMin=image.rectTransform.offsetMax=Vector2.zero;
        }
        static void Open(AreaZoneSaveEntry z,MapUI screen,Vector2 pos){
            var model=screen._viewModel;
            if(model==null || model._fullMapRect.width==0 || model._fullMapRect.height==0)return;
            centerFrames=4;
            var current=screen._map;
            if(current!=null && !current.gameObject.activeInHierarchy)return;
            var surface=current?current._rectTransform:null;
            if(surface==null && current!=null)surface=current.GetComponent<RectTransform>();
            if(surface==null && screen._mapContainer!=null)surface=screen._mapContainer.GetComponent<RectTransform>();
            if(surface==null || !surface.gameObject.activeInHierarchy)return;
            if(surface.rect.width<=0 || surface.rect.height<=0)Canvas.ForceUpdateCanvases();
            var center=new Vector2(z.Origin[0],z.Origin[2]);
            surveysInProgress=new SurveyQueue();
            shapes=Capture(z,center,surveysInProgress);
            detailSpan=LandSpan(shapes);
            float extent=64;
            if(z.Story?.Missions!=null)foreach(var m in z.Story.Missions)
                if(m.Reach && m.TargetPackage==null)extent=Mathf.Max(extent,Mathf.Max(Math.Abs(m.X),Math.Abs(m.Z))+24);
            foreach(var p in shapes)extent=Mathf.Max(extent,Mathf.Max(Math.Abs(p.X)+p.W*.5f,Math.Abs(p.Z)+p.D*.5f)+16);
            // The old map's playable rectangle can be inverted, offset or smaller
            // than the painted map. Give this zone the entire scrollable surface.
            var full=model!=null?model._fullMapRect:default;
            float aspect=surface.rect.height>0?Mathf.Clamp(surface.rect.width/surface.rect.height,.5f,3f):1;
            if(z.Story!=null)foreach(var s in z.Story.Stations)
                extent=Mathf.Max(extent,Mathf.Max(Math.Abs(s.X),Math.Abs(s.Z))+32);
            var data=ModDataManager.GetCurrentData();
            foreach(var plot in data.Plots)if(In(plot.Position,center))
                extent=Mathf.Max(extent,Math.Abs(plot.Position[0]-center.x)+12,Math.Abs(plot.Position[2]-center.y)+12);
            foreach(var e in data.Encounters)if(WorldEncounters.Inside(e,z) && e.Available(z))
                extent=Mathf.Max(extent,Math.Abs(e.Position[0]-center.x)+12,Math.Abs(e.Position[2]-center.y)+12);
            // Allocate the full land texture to the build, independent of the ocean and zoom.
            width=Mathf.Clamp(extent*5.2f,620f,2150f)*Mathf.Max(1,aspect);
            const float verticalSpan=1.22f;
            height=width/aspect*verticalSpan;
            ui=screen;zone=z;vm=model;map=current;visibleRevision=revision;
            world=new Rect(center.x-width*.5f,center.y-height*.5f,width,height);
            changed=true;
            if(model!=null){
                oldWorld=vm._worldRect;oldAnchor=vm._mapAnchor;oldArea=vm._mapRect;
                oldZoom=vm.MapZoom;
                vm.SetMapZoom(.54f);
                if(Mathf.Abs(full.width)>.01f && Mathf.Abs(full.height)>.01f)
                    vm._mapRect=new Rect(Mathf.Min(full.xMin,full.xMax),full.center.y-Math.Abs(full.height)*verticalSpan*.5f,
                        Math.Abs(full.width),Math.Abs(full.height)*verticalSpan);
                vm._worldRect=world;
                var projection=map!=null?map._projectionHelper:null;
                if(projection!=null && Mathf.Abs(oldArea.width)>.01f && Mathf.Abs(oldArea.height)>.01f){
                    oldScale=projection._worldToMapScale;oldOffset=projection._worldToMapOffset;
                    projected=true;
                    var scale=new Vector2(oldScale.x*oldWorld.width/width*vm._mapRect.width/oldArea.width,
                                          oldScale.y*oldWorld.height/height*vm._mapRect.height/oldArea.height);
                    projection._worldToMapScale=scale;
                    projection._worldToMapOffset=oldOffset+Vector2.Scale(oldWorld.center,oldScale)+vm._mapRect.center-oldArea.center-Vector2.Scale(center,scale);
                }
                Center(pos);
            }
            content=Child("CRB.WorldChart",surface);
            content.anchorMin=new Vector2(0,(1-verticalSpan)*.5f);
            content.anchorMax=new Vector2(1,(1+verticalSpan)*.5f);
            content.offsetMin=content.offsetMax=Vector2.zero;
            content.SetAsLastSibling();
            StartMotion();
            chartKey=TextureKey(CacheId(z),detailSpan,detailSpan);
            RestoreChart(chartKey,image);
            FitChart();
            if(charts.TryGetValue(chartKey,out var previous))texture=previous.tex;
            title=ui._mapNameLabel?.GetComponentInChildren<TextMeshProUGUI>(true);
            if(title!=null)savedTitle=title.text;
            zoomTitle=ui._zoomedInUI?ui._zoomedInUI._zoneName?.GetComponentInChildren<TextMeshProUGUI>(true):null;
            if(zoomTitle!=null)savedZoom=zoomTitle.text;
            if(ModDiagnostics.Enabled)ModEntry.LogInfo("[WorldMap] "+z.Name+" · "+Math.Round(width)+" × "+Math.Round(height));
            objective=null;
            player=Child("CRB.You",content);
            var arrow=player.gameObject.AddComponent<RawImage>();arrow.raycastTarget=false;
            if(!pointer){
            var dots=new Color32[64*64];
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                int dx=Math.Abs(x-32);
                if(y<6||dx>(62-y)*.43f||y<16-dx*.4f)continue;
                dots[y*64+x]=dx>(54-y)*.43f||y<22-dx*.4f?new Color32(255,249,225,255):new Color32(250,77,114,255);
            }
            pointer=new Texture2D(64,64,TextureFormat.RGBA32,false);
            pointer.SetPixels32(dots);pointer.Apply(false,true);
            }
            arrow.texture=pointer;
            // A missing marker or weather effect should not discard the terrain.
            try{OpenOverlay(z);}catch(Exception e){ModEntry.LogErrorOnce("WorldMap.Markers",e);}
            if(surveysInProgress.FinishSlice())surveysInProgress=null;
            if(surveysInProgress==null)Paint(SafeSky(z));
        }
        internal static void Close(){
            CloseExpansions();
            CloseFog();
            if(!changed)return;
            changed=false;
            surveysInProgress=null;
            EndMotion();
            CloseOverlay();
            peers.Clear();radios.Clear();peerCheck=radioCheck=0;
            if(content!=null)Object.Destroy(content.gameObject);
            if(title!=null&&savedTitle!=null)title.text=savedTitle;
            if(zoomTitle!=null && savedZoom!=null)zoomTitle.text=savedZoom;
            if(heading!=null)Object.Destroy(heading.gameObject);
            zoomTitle=null;heading=null;savedTitle=savedZoom=null;
            // The game can reuse the view model for another tab before LateUpdate.
            bool sameMap=ui!=null && ui._map==map && ui._viewModel?.Pointer==vm?.Pointer;
            if(vm!=null && (sameMap || vm._worldRect==world)){
                if(sameMap && ui.isActiveAndEnabled)vm.SetMapZoom(oldZoom);
                else vm._mapZoom=oldZoom;
                vm._worldRect=oldWorld;vm._mapRect=oldArea;
                if(sameMap && ui.isActiveAndEnabled)vm.SetMapAnchor(oldAnchor);
                else vm._mapAnchor=oldAnchor;
            }
            if(projected&&map!=null&&map._projectionHelper!=null){
                map._projectionHelper._worldToMapScale=oldScale;
                map._projectionHelper._worldToMapOffset=oldOffset;
            }
            projected=false;
            controller=null;check=0;
            title=null;content=null;texture=null;draw=null;shapes=null;ui=null;vm=null;map=null;zone=null;
        }
        static float peerCheck;
        static readonly List<RectTransform> peers=new();
        static void UpdatePeers(AreaZoneSaveEntry z){
            int count=0;
            if(Starlight.Networking.Multiplayer.IsActive)foreach(var peer in Starlight.Networking.Multiplayer.Players){
                if(peer.IsLocal)continue;
                var obj=peer.Object;
                if(obj==null || OceanWorlds.Current(obj.transform.position)?.Id!=z.Id)continue;
                if(count==peers.Count){
                    var pin=Child("CRB.Party",content);
                    var arrow=pin.gameObject.AddComponent<RawImage>();
                    arrow.raycastTarget=false;arrow.texture=pointer;
                    arrow.color=new Color(.3f,1f,1f,1);
                    peers.Add(pin);player.SetAsLastSibling();
                }
                var marker=peers[count++];
                marker.gameObject.SetActive(true);
                marker.anchorMin=marker.anchorMax=Rect.PointToNormalized(world,XZ(obj.transform.position));
                marker.sizeDelta=Vector2.one*(36f/Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x)));
                marker.localRotation=Quaternion.Euler(0,0,-obj.transform.eulerAngles.y);
            }
            for(int i=count;i<peers.Count;i++)peers[i].gameObject.SetActive(false);
        }
        // Keep the terminal visible even after its last message has been read.
        // A pending letter replaces the radio pin with the yellow objective at that location.
        static void UpdateRadios(AreaZoneSaveEntry z, string highlighted){
            int used=0;
            if(z.Story?.Stations!=null)foreach(var s in z.Story.Stations){
                if(s.Id==highlighted)continue;
                if(used==radios.Count){
                    radios.Add(RanchScreen.MissionMarker(content,true));
                    player.SetAsLastSibling();
                }
                var pin=radios[used++];
                if(!pin.gameObject.activeSelf)pin.gameObject.SetActive(true);
                pin.anchorMin=pin.anchorMax=Rect.PointToNormalized(world,new Vector2(z.Origin[0]+s.X,z.Origin[2]+s.Z));
                pin.localScale=Vector3.one/Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x));
            }
            for(int i=used;i<radios.Count;i++)if(radios[i].gameObject.activeSelf)radios[i].gameObject.SetActive(false);
        }
        static bool Visible(MapUI screen)=>screen!=null && screen.gameObject.activeInHierarchy &&
            ((screen._map!=null && screen._map.gameObject.activeInHierarchy) ||
            (screen._mapContainer!=null && screen._mapContainer.activeInHierarchy));
        internal static void Tick(){
            float now=Time.unscaledTime;
            PollTransfers();
            PrepareCharts(now);
            if(ChartStartup.Active && !changed && !expansionMap)return;
            if(!changed && !expansionMap && RanchNavigation.Active)return;
            if(!changed && now<check && Time.timeScale>0 && !Cursor.visible && !expansions.Exists(layer=>layer.jobs.Pending||layer.pixels!=null))return;
            if(!changed)check=now+.18f;
            var scene=Il2Cpp.SceneContext.Instance;
            var actor=scene?.Player;
            if(actor==null || !ModDataManager.IsSlotResolved){
                Close();cached=null;controller=null;return;
            }
            if(changed && (!Visible(ui) || ui._map!=map ||
                ui._viewModel?.Pointer!=vm?.Pointer || content==null))Close();
            if(!changed){
                if(!Visible(cached)){
                    CloseExpansions();
                    bool menu=Time.timeScale==0 || Cursor.visible;
                    if(now<nextProbe && menu==probingMenus)return;
                    if(menu && !probingMenus)fallbackAt=0;
                    probingMenus=menu;
                    nextProbe=now+(menu ? .048f : scene.MapDirector?._viewModel!=null ? .18f : .65f);
                    cached=FindScreen();
                }
                if(!Visible(cached))return;
                if(!controller)controller=actor.GetComponentInChildren<Controller>(true);
            }
            // Opening M pauses simulation. A restored player may already be inside
            // a custom world before OceanWorlds.Tick can activate its environment.
            var position=controller!=null?controller.Position:actor.transform.position;
            var z=OceanWorlds.Current(position);
            // Coalesce attachment bursts while a peer is editing. Keep the last
            // complete image visible until the replacement is uploaded.
            if(observedRevision!=revision){observedRevision=revision;refreshAfter=now+.3f;}
            bool refresh=visibleRevision!=revision && now>=refreshAfter;
            if(z==null){
                if(changed)Close();
                else{
                    if(refresh && expansionMap)CloseExpansions();
                    TickExpansions(cached);
                }
                return;
            }
            if(expansionMap!=null)CloseExpansions();
            var pos=XZ(position);
            if(changed && (z.Id!=zone.Id || z.Origin[0]!=zone.Origin[0] || z.Origin[2]!=zone.Origin[2])){
                Close();return;
            }
            if(!changed){
                Open(z,cached,pos);
                if(!changed)return;
            }else{
                zone=z;
                if(refresh && draw==null){
                    surveysInProgress=new SurveyQueue();
                    shapes=Capture(z,new Vector2(z.Origin[0],z.Origin[2]),surveysInProgress);
                    detailSpan=LandSpan(shapes);
                    chartKey=TextureKey(CacheId(z),detailSpan,detailSpan);
                    visibleRevision=revision;
                }
            }
            if(centerFrames>0){
                if(UnityEngine.InputSystem.Mouse.current is {} mouse && (mouse.leftButton.isPressed || mouse.scroll.ReadValue().sqrMagnitude>0))centerFrames=0;
                else {centerFrames--;Center(pos);}
            }
            Motion(Time.realtimeSinceStartup);
            if(draw!=null&&draw.IsCompleted){
                var task=draw;draw=null;
                texture=Upload(chartKey,task,chartSignature,WorldChart.N);
                FitChart();
                image.texture=texture;image.color=Color.white;
                ModEntry.LogInfo("[WorldMap] "+z.Name+" · "+shapes.Count+" formas, "+pins.Count+" marcadores");
            }
            if(surveysInProgress!=null && surveysInProgress.FinishSlice() && draw==null){
                surveysInProgress=null;
                detailSpan=LandSpan(shapes);
                chartKey=TextureKey(CacheId(zone),detailSpan,detailSpan);
                Paint(SafeSky(z));
            }
            if(now>=check){
                check=now+.6f;
                var updated=SafeSky(z);
                try{RefreshOverlay(z);}catch(Exception e){ModEntry.LogErrorOnce("WorldMap.Refresh",e);}
                if(updated!=climate){climate=updated;SetSea(WorldChart.Blend(updated.Water==0?WorldChart.DefaultWater:updated.Water,
                    updated.Rain<0?0x263855:updated.Rain,Math.Clamp(updated.Strength/100f,0,1)*.22f));}
            }
            try{UpdateOverlay();}catch(Exception e){ModEntry.LogErrorOnce("WorldMap.UpdatePins",e);}
            if(title!=null&&title.text!=z.Name)title.text=z.Name;
            if(zoomTitle!=null&&zoomTitle.text!=z.Name)zoomTitle.text=z.Name;
            bool showHeading=title==null || !title.isActiveAndEnabled;
            if(showHeading && heading==null)heading=RanchScreen.WorldHeading(ui.GetComponent<RectTransform>(),z.Name);
            if(heading!=null && heading.gameObject.activeSelf!=showHeading)heading.gameObject.SetActive(showHeading);
            if(vm!=null && vm._worldRect!=world)vm._worldRect=world;
            if(now>=peerCheck){
                peerCheck=now+.15f;
                UpdatePeers(z);
            }
            var mission=z.Pending;
            var station=z.Story?.Stations.Find(s=>s.Id==mission?.StationId);
            bool destination=z.Accepted && mission?.Reach==true && mission.TargetPackage==null;
            float scale=Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x));
            if(now>=radioCheck || Math.Abs(radioScale-scale)>.0001f){
                radioCheck=now+.3f;radioScale=scale;
                UpdateRadios(z,destination?null:station?.Id);
            }
            if(destination || station!=null){
                if(objective==null){
                    objective=RanchScreen.MissionMarker(content);
                    player.SetAsLastSibling();
                }
                if(!objective.gameObject.activeSelf)objective.gameObject.SetActive(true);
                objective.anchorMin=objective.anchorMax=Rect.PointToNormalized(world,new Vector2(z.Origin[0]+(destination?mission.X:station.X),z.Origin[2]+(destination?mission.Z:station.Z)));
                objective.localScale=Vector3.one/Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x));
            }else if(objective!=null)objective.gameObject.SetActive(false);
            player.anchorMin=player.anchorMax=Rect.PointToNormalized(world,pos);
            player.sizeDelta=Vector2.one*(44f/Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x)));
            player.localRotation=Quaternion.Euler(0,0,-(controller!=null?controller.Rotation:actor.transform.rotation).eulerAngles.y);
        }
    }
}
