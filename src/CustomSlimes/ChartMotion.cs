using System;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        static RawImage swell,crests,back,margin,bank;
        static Texture2D bankTile;
        static Color waveColor;
        static Texture2D CloudBorder(){
            const int n=768;
            var rgba=new Color32[n*n];
            var noise=new float[n];
            for(int i=0;i<n;i++)noise[i]=MathF.Sin(i*.082f)*8+MathF.Cos(i*.226f)*3+MathF.Sin(i*.046f)*15;
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                float a=x-n*.5f,b=y-n*.5f;
                float d=MathF.Sqrt(a*a*.56f+b*b)-137+noise[x]*.58f+noise[y]*.7f+noise[(y+x/2)%n]*.44f;
                float alpha=.32f*Math.Clamp((d+20)/3,0,1)+.27f*Math.Clamp((d+12)/3,0,1)+
                    .23f*Math.Clamp((d+4)/3,0,1)+.18f*Math.Clamp((d-5)/3,0,1);
                rgba[y*n+x]=new Color32(255,255,255,(byte)MathF.Round(alpha*255));
            }
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            tex.SetPixels32(rgba);tex.Apply(true,true);return tex;
        }
        static Texture2D waveTile,wideTile,cloudTile;
        static readonly RawImage[] wisps=new RawImage[11];
        static Vector2 panCorrection;
        static RawImage Cover(string name){
            var r=Child(name,content);
            r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;
            r.offsetMin=r.offsetMax=Vector2.zero;
            var raw=r.gameObject.AddComponent<RawImage>();raw.raycastTarget=false;
            return raw;
        }
        static Texture2D Tile(bool waves,float thickness=.049f){
            const int n=256;
            var rgba=new Color32[n*n];
            for(int i=0;i<rgba.Length;i++){
                float u=(i%n+.5f)/n,v=(i/n+.5f)/n;
                float alpha;
                if(waves){
                    float d=(v+.032f*MathF.Sin(u*2*MathF.PI))*4;
                    float line=MathF.Abs(d-MathF.Round(d));
                    alpha=Math.Clamp((thickness-line)*43,0,1);
                }else{
                    float Puff(float x,float y,float a,float b){
                        float dx=(u-x)/a,dy=(v-y)/b;
                        return 1-dx*dx-dy*dy;
                    }
                    float f=Math.Max(Puff(.33f,.47f,.31f,.31f),Math.Max(Puff(.56f,.56f,.27f,.39f),Puff(.73f,.41f,.24f,.28f)));
                    alpha=Math.Clamp(f*6,0,1)*(.38f+.28f*Math.Clamp((f-.25f)*12,0,1)+.25f*Math.Clamp((f-.54f)*10,0,1));
                }
                rgba[i]=new Color32(255,255,255,(byte)(255*alpha));
            }
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=waves?TextureWrapMode.Repeat:TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            tex.SetPixels32(rgba);tex.Apply(true,true);return tex;
        }
        static void StartMotion(){
            panCorrection=Vector2.zero;
            margin=Cover("CRB.Horizon");margin.rectTransform.localScale=Vector3.one*6;
            back=Cover("CRB.Sea");
            if(!waveTile)waveTile=Tile(true);
            if(!wideTile)wideTile=Tile(true,.107f);
            if(!bankTile)bankTile=CloudBorder();
            swell=Cover("CRB.Waves");swell.texture=waveTile;
            crests=Cover("CRB.Crests");crests.texture=wideTile;
            bank=Cover("CRB.CloudBank");bank.texture=bankTile;
            // Extend only the clamped outer texels. The animated bank must still
            // cover the sea at its smallest scale and maximum horizontal drift.
            bank.rectTransform.anchorMin=new Vector2(-.12f,-.12f);
            bank.rectTransform.anchorMax=new Vector2(1.12f,1.12f);
            bank.uvRect=new Rect(-.12f,-.12f,1.24f,1.24f);
            image=Cover("CRB.Land");image.color=Color.clear;
            var span=new Vector2(detailSpan/width,detailSpan/height);
            image.rectTransform.anchorMin=(Vector2.one-span)*.5f;
            image.rectTransform.anchorMax=(Vector2.one+span)*.5f;
            image.rectTransform.offsetMin=image.rectTransform.offsetMax=Vector2.zero;
            if(!cloudTile)cloudTile=Tile(false);
            for(int i=0;i<wisps.Length;i++){
                var r=Child("CRB.Mist",content);
                var w=wisps[i]=r.gameObject.AddComponent<RawImage>();w.raycastTarget=false;w.texture=cloudTile;
                r.localRotation=Quaternion.Euler(0,0,8+(i*17)%29);
            }
            SetSea(zone.WorldSea==0?WorldChart.DefaultWater:zone.WorldSea);
        }
        static void SetSea(int rgb){
            back.color=SlimeLibrary.ColorOf(rgb);
            margin.color=SlimeLibrary.ColorOf(zone.CloudTint==0?0xe3f1f8:zone.CloudTint);
            bank.color=margin.color;
            waveColor=back.color.grayscale>.5f?new Color(.03f,.25f,.46f):new Color(.46f,.91f,1);
        }
        static void Motion(float t){
            if(!swell||vm==null)return;
            var view=ui.GetComponent<RectTransform>();
            var r=content.rect;
            if(!view||r.width<1||r.height<1)return;
            content.anchoredPosition-=panCorrection;
            var min=content.InverseTransformPoint(view.TransformPoint(view.rect.min));
            var max=content.InverseTransformPoint(view.TransformPoint(view.rect.max));
            float Limit(float a,float b)=>a>b?(a+b)*.5f:Math.Clamp(0,a,b);
            // Once zoomed, keep the viewport centered inside the playable part of the chart.
            float cx=(max.x+min.x)*.5f,cy=(max.y+min.y)*.5f;
            panCorrection=new Vector2(
                Limit(Mathf.Max(max.x-r.xMax,cx-r.width*.32f),Mathf.Min(min.x-r.xMin,cx+r.width*.32f)),
                Limit(Mathf.Max(max.y-r.yMax,cy-r.height*.30f),Mathf.Min(min.y-r.yMin,cy+r.height*.30f)));
            content.anchoredPosition+=panCorrection;
            float pulse=Mathf.Sin(t*.95f);
            swell.uvRect=crests.uvRect=new Rect(Mathf.Repeat(t*.105f,1),0,29,32+.16f*Mathf.Sin(.76f*t));
            waveColor.a=.115f*(1+pulse);crests.color=waveColor;
            waveColor.a=.28f-.08f*pulse;swell.color=waveColor;
            bank.rectTransform.localScale=Vector3.one*(1+.034f*Mathf.Sin(.47f*t));
            bank.rectTransform.anchoredPosition=new Vector2(.009f*r.width*Mathf.Sin(t*.32f),.006f*r.height*Mathf.Cos(.41f*t));
            var tint=Color.Lerp(margin.color,Color.white,.65f);
            for(int i=0;i<wisps.Length;i++){
                var w=wisps[i];
                bool small=i>=4;
                tint.a=small?.34f*Mathf.InverseLerp(.08f,.56f,vm.MapZoom):.25f;
                w.color=tint;
                var rect=w.rectTransform;
                float size=r.width*(small?.031f:.081f);
                rect.sizeDelta=new Vector2(size,size*.49f);
                rect.anchoredPosition=new Vector2((Mathf.Repeat(i*.382f+.33f+t*(small?.0058f:.0034f),.82f)-.41f)*r.width,
                    (Mathf.Repeat(i*.119f,.32f)-.16f+.008f*Mathf.Sin(i+t*.29f))*r.height);
            }
        }
        static void EndMotion(){
            bank=crests=swell=back=margin=image=null;
            Array.Clear(wisps,0,wisps.Length);
        }
        static void ReleaseMotion(){
            if(bankTile)Object.Destroy(bankTile);
            bankTile=null;bank=null;
            if(waveTile)Object.Destroy(waveTile);
            if(cloudTile)Object.Destroy(cloudTile);
            if(wideTile)Object.Destroy(wideTile);
            wideTile=null;crests=null;
            waveTile=cloudTile=null;swell=back=margin=image=null;
            Array.Clear(wisps,0,wisps.Length);
        }
    }
}
