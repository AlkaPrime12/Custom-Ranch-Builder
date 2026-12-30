using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldChart
    {
        static void FinishProjection(List<Footprint> group,Dictionary<int,(float y,int color)> cells,int n,float w,float h){
            if(cells.Count==0)return;
            if(group[0].Hill)ShadeRidge(cells,n,w,h);
            var style=group[0].Style;
            if(style==Surface.Aurora || style==Surface.Carousel || style==Surface.Prism){
                float low=float.MaxValue,high=float.MinValue;
                foreach(var v in cells.Values){low=Math.Min(low,v.y);high=Math.Max(high,v.y);}
                foreach(var (k,s) in cells){
                    int x=k%n,y=k/n;
                    float level=(s.y-low)/Math.Max(.01f,high-low);
                    int color;
                    if(style==Surface.Aurora){
                        color=AuroraColor(MathF.Pow(level,1.65f));
                        color=Blend(color,s.color,.09f);
                    }else if(style==Surface.Prism){
                        int facet=((x/3)*7+(y/2)*11+(int)(level*9))%5;
                        color=facet switch {0=>0xf1a6d9,1=>0xab9bfb,2=>0xb7f7fd,3=>0x7aaff4,_=>0x47d5f9};
                    }else{
                        color=Blend(0x5551a6,0xb6caff,level);
                        color=Blend(color,s.color,.32f);
                    }
                    cells[k]=(s.y,(s.color&~0xffffff)|color);
                }
            }
            if(style==Surface.Flower && cells.Count<24){
                var petals=new Dictionary<int,(float y,int color)>();
                foreach(var (k,s) in cells){
                    if(k%n<1||k%n>=n-1||k<n||k>=n*(n-1))continue;
                    foreach(int delta in new[]{1,-1,n,-n})
                        if(!cells.ContainsKey(k+delta))petals[k+delta]=s;
                }
                foreach(var pair in petals)cells.Add(pair.Key,pair.Value);
            }
            if(!group.Exists(p=>p.Crystal))return;
            // Thin shards can project to only a couple of texels. Give them a small
            // bevel in their own layer, before resolving depth against other objects.
            var bevel=new Dictionary<int,(float y,int color)>();
            foreach(var (k,s) in cells){
                if((s.color&CrystalBit)==0)continue;
                int x=k%n,y=k/n;
                int radius=style==Surface.Ice && cells.Count<250?2:1;
                if(x<radius||x>=n-radius||y<radius||y>=n-radius)continue;
                for(int j=-radius;j<=radius;j++)for(int i=-radius;i<=radius;i++){
                    if(Math.Abs(i)+Math.Abs(j)>2)continue;
                    int b=k+j*n+i;
                    if(cells.ContainsKey(b)||bevel.TryGetValue(b,out var old)&&old.y>=s.y)continue;
                    bevel[b]=(s.y,CrystalBit|Blend(s.color,j>i?0xf6ffff:0x3269bf,.38f));
                }
            }
            foreach(var pair in bevel)cells.Add(pair.Key,pair.Value);
        }

        // The summit of a tall stretched hill can be a narrow rectangular strip of
        // nearly level triangles. Measure elongation in world space, including yaw.
        internal static bool ShadeRidge(Dictionary<int,(float y,int color)> cells,int n,float w,float h){
            if(cells.Count<120)return false;
            int turf=0,stones=0;
            double x=0,z=0,xx=0,xz=0,zz=0;
            long red=0,green=0,blue=0;
            float lo=float.MaxValue,hi=float.MinValue;
            foreach(var (k,s) in cells){
                double a=(k%n)*w/n,b=(k/n)*h/n;
                x+=a;z+=b;xx+=a*a;xz+=a*b;zz+=b*b;
                lo=Math.Min(lo,s.y);hi=Math.Max(hi,s.y);
                if((s.color&GrassBit)!=0)turf++;
                if((s.color&StoneBit)==0)continue;
                stones++;red+=s.color>>16&255;green+=s.color>>8&255;blue+=s.color&255;
            }
            int count=cells.Count;
            if(turf==0||turf>.145f*count||stones<.8f*count||hi-lo<5)return false;
            x/=count;z/=count;xx=xx/count-x*x;zz=zz/count-z*z;xz=xz/count-x*z;
            double gap=Math.Sqrt((xx-zz)*(xx-zz)+4*xz*xz);
            double minor=xx+zz-gap,major=xx+zz+gap;
            if(minor<=0 || major < 2.56*minor)return false;
            double angle=.5*Math.Atan2(2*xz,xx-zz),cos=Math.Cos(angle),sin=Math.Sin(angle);
            double along=Math.Sqrt(2*major),across=Math.Sqrt(2*minor);
            int baseRock=(int)((red/stones)<<16|(green/stones)<<8|blue/stones);
            // Dictionary value replacement preserves its enumerator in .NET 6.
            foreach(var (k,s) in cells){
                if((s.color&(GrassBit|StoneBit))==0)continue;
                float level=(s.y-lo)/(hi-lo);
                // A broad, off-axis wash avoids the reflective stripe produced
                // by sun and curvature highlights on a flat summit.
                double px=(k%n)*w/n-x,pz=(k/n)*h/n-z;
                float u=(float)((px*cos+pz*sin)/along),v=(float)((pz*cos-px*sin)/across);
                float arc=v+.26f*u-.13f+.09f*MathF.Sin(u*5);
                float wash=Math.Clamp(1-.86f*arc*arc-.72f*u*u,0,1);
                float fold=Math.Abs(arc+.32f-.25f*u*u);
                float shade=.18f*(1-level)+.12f*Math.Clamp(1-fold*13,0,1)*wash;
                int face=Blend(baseRock,0xe6e4ff,.12f+.34f*wash);
                cells[k]=(s.y,StoneBit|RidgeBit|Blend(face,0x4a377b,shade));
            }
            return true;
        }
    }
}
