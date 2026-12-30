using System;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    // sRGB HSL. Every pixel starts from the original, including when dragging back through zero.
    internal readonly record struct ToneShift(int Hue,int Saturation,int Lightness)
    {
        internal ToneShift Plus(ToneShift step)=>new(((Hue+step.Hue+540)%360)-180,
            Math.Clamp(Saturation+step.Saturation,-100,100),Math.Clamp(Lightness+step.Lightness,-100,100));
        static float Adjust(float value,int delta)=>delta<0?value*(1+delta*.01f):value+(1-value)*delta*.01f;
        static byte Byte(float x)=>(byte)Math.Clamp((int)(x*255+.5f),0,255);
        internal Color32 Change(Color32 pixel){
            if(this==default)return pixel;
            float r=pixel.r/255f,g=pixel.g/255f,b=pixel.b/255f;
            float hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),range=hi-lo;
            float l=(hi+lo)*.5f;
            float h=0,s=0;
            if(range>0){
                h=(hi==r?(g-b)/range:hi==g?2+(b-r)/range:4+(r-g)/range);
                h=(h+Hue/60f+12)%6;
                s=Adjust(range/(1-Math.Abs(2*l-1)),Saturation);
            }
            l=Adjust(l,Lightness);
            float c=(1-Math.Abs(2*l-1))*s,x=c*(1-Math.Abs(h%2-1)),m=l-c*.5f;
            (r,g,b)=(int)h switch{0=>(c,x,0f),1=>(x,c,0f),2=>(0f,c,x),3=>(0f,x,c),4=>(x,0f,c),_=>(c,0f,x)};
            return new Color32{r=Byte(r+m),g=Byte(g+m),b=Byte(b+m),a=pixel.a};
        }
        internal int Rgb(int rgb){
            var v=Change(new Color32{r=(byte)(rgb>>16),g=(byte)(rgb>>8),b=(byte)rgb});
            return v.r<<16|v.g<<8|v.b;
        }
        internal static int Transform(int rgb,int hue,int saturation,int lightness)=>new ToneShift(hue,saturation,lightness).Rgb(rgb);
        internal Color ChangeColor(Color color){
            var input=color.gamma;
            var output=((Color)Change((Color32)input)).linear;
            output.a=color.a;
            return output;
        }
    }
}
