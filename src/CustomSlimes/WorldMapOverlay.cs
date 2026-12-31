using System;
using System.Collections.Generic;
using System.Linq;
using SlimeCorralSpawn.Music;
using Il2CppTMPro;
using SlimeCorralSpawn.SaveData;
using Starlight.Enums;
using Starlight.UI;
using Starlight.UI.Blueprints;
using Starlight.Utils;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        internal static RectTransform ZonePill(RectTransform parent,string caption,Sprite sprite,bool counter,out TextMeshProUGUI text,int tint=0xffffff){
            var theme=MenuEUtil.GetTheme(StarlightMenuTheme.Nature);
            var font=MenuFonts.ForLanguage(StarlightMenuFont.Native.GetFontTheme());
            int w=counter?201:373;
            var pill=new PanelUIBlueprintV01{Name=counter?"CRB.Pods":"CRB.Zone",Size=new(w,56),
                CornerRadius=28,CustomColor=new Color(.15f,.71f,.79f)}.Render(theme,font,parent);
            pill.anchorMax=pill.anchorMin=pill.pivot=new Vector2(0,1);
            pill.anchoredPosition=new Vector2(-pill.sizeDelta.y*.5f,-pill.sizeDelta.y*(counter?2.84f:1.6f));
            pill.GetComponent<Image>().raycastTarget=false;
            if(sprite!=null){
                var icon=new PanelUIBlueprintV01{Name="CRB.Badge",Position=new(74-w/2,0),Size=new(46,46),Sprite=sprite,
                    CustomColor=Color.white}.Render(theme,font,pill).GetComponent<Image>();
                icon.color=SlimeLibrary.ColorOf(tint);icon.preserveAspect=true;icon.raycastTarget=false;
            }
#if !WORLDS_ONLY
            else{
                var badge=new TextureUIBlueprintV01{Name="CRB.WorldIcon",Position=new(74-w/2,0),Size=new(46,46),
                    Texture=Badge(0,theme),CustomColor=Color.white}.Render(theme,font,pill).GetComponent<RawImage>();
                badge.raycastTarget=false;
            }
#endif
            var bp=Label(caption,w-123,52,24,true,UIColor.TextGeneral);
            bp.Position=new(46,0);
            text=bp.Render(theme,font,pill).GetComponent<TextMeshProUGUI>();
            text.raycastTarget=false;text.color=Color.white;text.richText=false;
            text.overflowMode=TextOverflowModes.Ellipsis;text.enableWordWrapping=false;
            return pill;
        }
    }

    internal static partial class WorldMapLayer
    {
        static float oldZoom,lastScale;
        static RectTransform region,podCount;
        static TextMeshProUGUI counter;
        static Texture2D plotImage;
        static readonly Dictionary<string,(RectTransform Pin,float Pixels)> pins=new();
        static readonly HashSet<string> seen=new();
        static readonly List<string> removed=new();
        static readonly List<(CanvasGroup Group,float Alpha,bool Added)> hidden=new();
        static void Hide(Transform root){
            if(root==null || content.IsChildOf(root) || (ui._navigationMarker!=null && ui._navigationMarker.transform.IsChildOf(root)))return;
            var group=root.GetComponent<CanvasGroup>();
            if(group!=null && hidden.Exists(pair=>pair.Group==group))return;
            bool added=group==null;
            if(added)group=root.gameObject.AddComponent<CanvasGroup>();
            hidden.Add((group,group.alpha,added));group.alpha=0;
        }
        static Texture2D PlotIcon(){
            var pixels=new Color32[64*64];
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                float a=Math.Abs(x-31.5f),b=Math.Abs(y-31.5f),d=Math.Max(a,b);
                float corner=(a-23)*(a-23)+(b-23)*(b-23);
                pixels[y*64+x]=corner<22?new Color32(251,250,255,255):corner<37?new Color32(107,83,150,255):
                    d>27?default:d>25||d<19 && d>16?new Color32(109,86,155,255):d>16?
                    new Color32(248,247,255,255):new Color32(184,175,213,242);
            }
            var t=new Texture2D(64,64,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp};
            t.SetPixels32(pixels);t.Apply(true,true);return t;
        }
        static void OpenOverlay(AreaZoneSaveEntry z){
            var detail=ui._zoomedInUI;
            var overview=ui._zoomedOutUI;
            if(overview!=null){Hide(overview._markerContainer);Hide(overview.transform);}
            if(detail!=null)Hide(detail.transform);
            if(map!=null){Hide(map._zoneMarkersContainer);Hide(map._staticMarkerContainer);Hide(map._belowMarkersContainer);}
            if(ui._playerMarker!=null)Hide(ui._playerMarker.transform);
            // Floating fog can live outside Map and above its last child.
            foreach(var graphic in ui.GetComponentsInChildren<Graphic>(true)){
                if(graphic==null || graphic.transform.IsChildOf(content))continue;
                var im=graphic.TryCast<Image>();
                var raw=graphic.TryCast<RawImage>();
                if(im==null && raw==null)continue;
                string name=graphic.name+" "+(im!=null && im.sprite!=null?im.sprite.name:raw!=null&&raw.texture!=null?raw.texture.name:"");
                if(name.Contains("cloud",StringComparison.OrdinalIgnoreCase) || name.Contains("fog",StringComparison.OrdinalIgnoreCase))
                    Hide(graphic.transform);
            }
            var parent=ui.GetComponent<RectTransform>();
            Sprite podSprite=detail!=null && detail._podImage!=null?detail._podImage.sprite:null;
            Sprite zoneSprite=null;
#if WORLDS_ONLY
            if(detail!=null && detail._zoneImage!=null)zoneSprite=detail._zoneImage.sprite;
#endif
            var district=OceanWorlds.PlayerPosition is Vector3 at
                ?z.Districts?.LastOrDefault(d=>(!d.Hidden || d.Revealed) && d.Inside(at.x-z.Origin[0],at.z-z.Origin[2])):null;
            if(district!=null){
                if(ZoneMusicCatalog.Zones.Count==0)ZoneMusicCatalog.Build();
                zoneSprite=ZoneMusicCatalog.Zones.FirstOrDefault(v=>v.ReferenceId==district.Icon)?.Zone?.Icon;
            }
            region=RanchScreen.ZonePill(parent,(district?.Name??z.Name).ToUpperInvariant(),zoneSprite,false,out _,district?.Tint??0xffffff);
            podCount=RanchScreen.ZonePill(parent,"0 / 0",podSprite,true,out counter);
            if(!plotImage)plotImage=PlotIcon();
            RefreshOverlay(z);
        }

        static void RefreshOverlay(AreaZoneSaveEntry z){
            var data=ModDataManager.GetCurrentData();
            seen.Clear();
            void Pin(string id,float[] p,float yaw,float size,Func<Sprite> icon){
                if(!seen.Add(id))return;
                if(!pins.TryGetValue(id,out var entry)){
                    var sprite=icon?.Invoke();
                    if(icon!=null && sprite==null)return;
                    var pin=Child("CRB."+id,content);
                    if(sprite==null){
                        var r=pin.gameObject.AddComponent<RawImage>();
                        r.raycastTarget=false;r.texture=plotImage;
                    }else{
                        var i=pin.gameObject.AddComponent<Image>();
                        i.raycastTarget=false;i.sprite=sprite;i.preserveAspect=true;
                    }
                    pins[id]=entry=(pin,size);lastScale=0;
                }
                entry.Pin.anchorMin=entry.Pin.anchorMax=Rect.PointToNormalized(world,new Vector2(p[0],p[2]));
                entry.Pin.localRotation=Quaternion.Euler(0,0,-yaw);
            }
            foreach(var plot in data.Plots){
                if(plot?.Position?.Length!=3 || !OceanWorlds.Contains(z,plot.Position[0],plot.Position[2]))continue;
                var r=plot.Rotation;
                float angle=r?.Length==4?new Quaternion(r[0],r[1],r[2],r[3]).eulerAngles.y:0;
                Pin("Plot."+plot.UniqueId,plot.Position,angle,plot.PlotSize=="Size05x05"?30:39,null);
            }
            int total=0,opened=0;
            foreach(var e in data.Encounters){
                if(!WorldEncounters.Inside(e,z) || !e.Available(z))continue;
                if(e.Gordo==null){total++;if(e.Done)opened++;}
                else if(!e.Done)Pin("Gordo."+e.Id,e.Position,0,62,()=>MissionItems.Icon(WorldEncounters.Gordo(e.Gordo)));
            }
            if(counter!=null)counter.text=opened+" / "+total;
            DistrictOverlay(z,Pin);
            removed.Clear();
            foreach(var item in pins)if(!seen.Contains(item.Key))removed.Add(item.Key);
            foreach(string id in removed){Object.Destroy(pins[id].Pin.gameObject);pins.Remove(id);}
            player.SetAsLastSibling();
        }
        static void UpdateOverlay(){
            foreach(var pair in hidden)if(pair.Group!=null && pair.Group.alpha!=0)pair.Group.alpha=0;
            float scale=Mathf.Max(.01f,Mathf.Abs(content.lossyScale.x));
            if(Math.Abs(lastScale-scale)<.0001f)return;
            lastScale=scale;
            foreach(var entry in pins.Values)if(entry.Pin!=null)entry.Pin.sizeDelta=Vector2.one*(entry.Pixels/scale);
        }
        static void CloseOverlay(){
            foreach(var pair in hidden)if(pair.Group!=null){
                pair.Group.alpha=pair.Alpha;
                if(pair.Added)Object.Destroy(pair.Group);
            }
            hidden.Clear();pins.Clear();seen.Clear();removed.Clear();lastScale=0;
            if(region!=null)Object.Destroy(region.gameObject);
            if(podCount!=null)Object.Destroy(podCount.gameObject);
            region=podCount=null;counter=null;
        }
    }
}
