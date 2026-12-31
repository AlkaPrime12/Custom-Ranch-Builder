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

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        static Texture2D districtClouds;
        static RawImage fogLayer;
        static int fogStamp;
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
                stamp=unchecked(stamp*31+HashCode.Combine(d.Name,d.Points.Length,d.Points[0][0],locked));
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
                if(saved.Pin.childCount==0){
                    var label=RanchScreen.DistrictLabel(saved.Pin,d.Name);
                    label.anchorMin=new Vector2(-1.6f,-.64f);label.anchorMax=new Vector2(2.6f,0);
                    label.offsetMin=label.offsetMax=Vector2.zero;
                }
            }
            if(!hidden){if(fogLayer)fogLayer.enabled=false;return;}
            if(!fogLayer){
                fogLayer=Child("CRB.DistrictFog",content).gameObject.AddComponent<RawImage>();
                fogLayer.raycastTarget=false;
                var span=new Vector2(720/width,720/height);
                fogLayer.rectTransform.anchorMin=(Vector2.one-span)*.5f;
                fogLayer.rectTransform.anchorMax=(Vector2.one+span)*.5f;
                fogLayer.rectTransform.offsetMin=fogLayer.rectTransform.offsetMax=Vector2.zero;
            }
            fogLayer.enabled=true;fogLayer.rectTransform.SetAsLastSibling();
            if(districtClouds && stamp==fogStamp)return;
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
                            float roll=MathF.Sin(x*.09f+y*.05f)+MathF.Cos(y*.11f-x*.024f);
                            byte v=(byte)(214+roll*10);
                            pixels[y*n+x]=new Color32(v,(byte)(v+12),(byte)(v+20),255);
                        }
                }
            }
            if(!districtClouds)districtClouds=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            districtClouds.SetPixels32(pixels);districtClouds.Apply(false,false);
            fogLayer.texture=districtClouds;fogStamp=stamp;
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
