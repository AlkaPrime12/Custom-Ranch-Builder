using System;
using System.Collections.Generic;
using System.Linq;
using Starlight.UI;
using Starlight.Utils;
using Starlight.Enums;
using SlimeCorralSpawn.Music;
using SlimeCorralSpawn.SaveData;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using Fog=Il2CppMonomiPark.SlimeRancher.UI.Map.FogMapElement;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        static Texture2D districtClouds;
        static RawImage fogLayer;
        static int fogStamp;
        static Sprite cloudSprite;
        static Texture cloudTexture;
        static float cloudRetry;
        static void AddCloudArt(RawImage mask,AreaZoneSaveEntry z){
            if(mask.transform.childCount>0)return;
            if(!cloudSprite && !cloudTexture && Time.unscaledTime>=cloudRetry){
                cloudRetry=Time.unscaledTime+3;
                foreach(var native in Resources.FindObjectsOfTypeAll<Fog>()){
                    if(!native)continue;
                    foreach(var image in native.GetComponentsInChildren<Image>(true)){
                        if(!image.sprite || image.sprite.rect.width<64)continue;
                        if(!cloudSprite || image.sprite.rect.width>cloudSprite.rect.width)cloudSprite=image.sprite;
                    }
                    if(cloudSprite)break;
                    foreach(var raw in native.GetComponentsInChildren<RawImage>(true))
                        if(raw.texture && raw.texture.width>=64){cloudTexture=raw.texture;break;}
                    if(cloudTexture)break;
                }
                if(!cloudSprite && !cloudTexture)
                    cloudSprite=Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s=>s && s.rect.width>=64 &&
                        s.name.Contains("map",StringComparison.OrdinalIgnoreCase) &&
                        (s.name.Contains("cloud",StringComparison.OrdinalIgnoreCase)||s.name.Contains("fog",StringComparison.OrdinalIgnoreCase)));
            }
            if(!cloudSprite && !cloudTexture)return;
            if(!mask.GetComponent<Mask>())mask.gameObject.AddComponent<Mask>().showMaskGraphic=true;
            foreach(var district in z.Districts){
            if(!district.Hidden || district.Revealed)continue;
                var child=Child("CRB.MapClouds",mask.rectTransform);
                var uv=mask.uvRect;
                var points=district.Points;
                float left=points.Min(p=>p[0]*uv.width)-2,right=points.Max(p=>p[0]*uv.width)+2;
                float bottom=points.Min(p=>p[1]*uv.height)-2,top=points.Max(p=>p[1]*uv.height)+2;
                child.anchorMin=Vector2.one*.5f+new Vector2(left,bottom)/720;
                child.anchorMax=Vector2.one*.5f+new Vector2(right,top)/720;
                child.offsetMin=child.offsetMax=Vector2.zero;
                if(cloudSprite){
                    var image=child.gameObject.AddComponent<Image>();
                    image.sprite=cloudSprite;image.raycastTarget=false;
                }else{
                    var raw=child.gameObject.AddComponent<RawImage>();
                    raw.texture=cloudTexture;raw.raycastTarget=false;
                }
            }
        }
        static bool LabelVisible(AreaZoneSaveEntry z,MapDistrict d){
            var pos=OceanWorlds.PlayerPosition;
            return pos.HasValue && d.ShowLabel(pos.Value.x-z.Origin[0],pos.Value.z-z.Origin[2]);
        }
        static void NamePin(RectTransform parent,MapDistrict district,AreaZoneSaveEntry z){
            if(parent.childCount==0){
                var label=RanchScreen.DistrictLabel(parent,district.Name);
                label.anchorMin=new Vector2(-1.6f,-.64f);label.anchorMax=new Vector2(2.6f,0);
                label.offsetMin=label.offsetMax=Vector2.zero;
            }
            var child=parent.GetChild(0);
            var caption=child.GetComponent<Il2CppTMPro.TextMeshProUGUI>();
            if(caption && caption.text!=district.Name)caption.text=district.Name;
            child.gameObject.SetActive(LabelVisible(z,district));
        }
        static Texture2D ExpansionDistricts(AreaZoneSaveEntry z,RectTransform parent,float w,float h,float dx,float dy){
            if(z.Districts is not {Count:>0})return null;
            if(ZoneMusicCatalog.Zones.Count==0)ZoneMusicCatalog.Build();
            bool locked=false;
            foreach(var d in z.Districts){
                if(d.Hidden && !d.Revealed){locked=true;continue;}
                var icon=ZoneMusicCatalog.Zones.FirstOrDefault(v=>v.ReferenceId==d.Icon)?.Zone?.Icon;
                if(!icon)continue;
                var pin=Child("CRB.Area",parent);
                pin.anchorMin=pin.anchorMax=new Vector2(.5f+dx*d.Points.Average(a=>a[0])/w,.5f+dy*d.Points.Average(a=>a[1])/h);
                pin.sizeDelta=Vector2.one*(42/Math.Max(.01f,Math.Abs(parent.lossyScale.x)));
                var image=pin.gameObject.AddComponent<Image>();
                image.sprite=icon;image.preserveAspect=true;image.raycastTarget=false;image.color=SlimeLibrary.ColorOf(d.Tint);
                NamePin(pin,d,z);
            }
            if(!locked)return null;
            var mask=CreateFog(parent,w,h);
            mask.uvRect=new Rect(dx<0?1:0,dy<0?1:0,dx,dy);
            return PaintFog(z,mask,null);
        }
        static void CloseFog(){
            if(districtClouds)Object.Destroy(districtClouds);
            districtClouds=null;fogLayer=null;fogStamp=0;
        }
        static void DistrictOverlay(AreaZoneSaveEntry z,Action<string,float[],float,float,Func<Sprite>> pin){
            if(z.Districts==null)return;
            int stamp=17,index=0;
            bool hidden=false;
            foreach(var d in z.Districts){
                index++;
                bool locked=d.Hidden && !d.Revealed;
                stamp=unchecked(stamp*31+HashCode.Combine(d.Name,d.Points,locked));
                if(locked){hidden=true;continue;}
                if(ZoneMusicCatalog.Zones.Count==0)ZoneMusicCatalog.Build();
                var icon=ZoneMusicCatalog.Zones.FirstOrDefault(v=>v.ReferenceId==d.Icon)?.Zone?.Icon;
                var p=new[]{z.Origin[0]+d.Points.Average(a=>a[0]),0,z.Origin[2]+d.Points.Average(a=>a[1])};
                string id="District."+index;
                if(icon==null)continue;
                pin(id,p,0,54,()=>icon);
                if(!pins.TryGetValue(id,out var saved))continue;
                var image=saved.Pin.GetComponent<Image>();
                image.sprite=icon;image.color=SlimeLibrary.ColorOf(d.Tint);
                NamePin(saved.Pin,d,z);
            }
            if(!hidden){if(fogLayer)fogLayer.gameObject.SetActive(false);return;}
            if(!fogLayer)fogLayer=CreateFog(content,width,height);
            fogLayer.gameObject.SetActive(true);fogLayer.rectTransform.SetAsLastSibling();
            if(districtClouds && stamp==fogStamp){AddCloudArt(fogLayer,z);return;}
            for(int i=fogLayer.transform.childCount-1;i>=0;i--){
                var old=fogLayer.transform.GetChild(i);
                old.SetParent(null,false);Object.Destroy(old.gameObject);
            }
            districtClouds=PaintFog(z,fogLayer,districtClouds);
            fogStamp=stamp;
        }
        static RawImage CreateFog(RectTransform parent,float w,float h){
            var mask=Child("CRB.DistrictFog",parent).gameObject.AddComponent<RawImage>();
            mask.raycastTarget=false;
            var span=new Vector2(720/w,720/h);
            mask.rectTransform.anchorMin=(Vector2.one-span)*.5f;
            mask.rectTransform.anchorMax=(Vector2.one+span)*.5f;
            mask.rectTransform.offsetMin=mask.rectTransform.offsetMax=Vector2.zero;
            return mask;
        }
        static Texture2D PaintFog(AreaZoneSaveEntry z,RawImage mask,Texture2D texture){
            const int n=720;
            var pixels=new Color32[n*n];
            var edges=new List<float>();
            foreach(var d in z.Districts){
                if(!d.Hidden || d.Revealed)continue;
                for(int y=0;y<n;y++){
                    float z0=y-359.5f;
                    edges.Clear();
                    for(int i=0,j=d.Points.Length-1;i<d.Points.Length;j=i++){
                        var a=d.Points[i];var b=d.Points[j];
                        if((a[1]>z0)!=(b[1]>z0))edges.Add(360+a[0]+(z0-a[1])*(b[0]-a[0])/(b[1]-a[1]));
                    }
                    edges.Sort();
                    for(int k=1;k<edges.Count;k+=2)
                        for(int x=(int)edges[k-1];x<n && x<edges[k];x++){
                            pixels[y*n+x]=new Color32(218,231,243,255);
                        }
                }
            }
            if(!texture)texture=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            texture.SetPixels32(pixels);texture.Apply(false,false);
            mask.texture=texture;
            AddCloudArt(mask,z);
            return texture;
        }
    }
    internal static partial class RanchScreen
    {
        internal static RectTransform DistrictLabel(RectTransform parent,string text){
            var t=Label(text,225,39,17,false,Starlight.UI.UIColor.TextButton);
            var root=t.Render(Starlight.Utils.MenuEUtil.GetTheme(Starlight.Enums.StarlightMenuTheme.Nature),
                MenuFonts.ForLanguage(Starlight.Enums.StarlightMenuFont.Native.GetFontTheme()),parent);
            var label=root.GetComponent<Il2CppTMPro.TextMeshProUGUI>();
            if(label!=null){label.raycastTarget=false;label.richText=false;label.enableAutoSizing=true;label.fontSizeMin=7;}
            return root;
        }
    }
}
