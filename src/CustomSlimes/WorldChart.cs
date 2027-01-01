using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Only managed data crosses the thread boundary. Height and contour passes
    // share the same projection as the native map's anchors.
    internal static partial class WorldChart
    {
        internal const int N=1536;
        internal const int DefaultWater=0x087da2;
        // Lift the midtones once when baking land. Keep the transparent sea,
        // authored black and peak highlights intact.
        static readonly byte[] daylight=BuildDaylight();
        static byte[] BuildDaylight(){
            var table=new byte[256];
            for(int i=0;i<table.Length;i++)
                table[i]=(byte)MathF.Round(i+.38f*i*(255-i)/255f);
            return table;
        }
        internal static int Daylight(int rgb)=>
            daylight[(rgb>>16)&255]<<16 | daylight[(rgb>>8)&255]<<8 | daylight[rgb&255];
        internal readonly record struct Footprint(float X,float Z,float W,float D,float Angle,int Color,bool Round,int Layer)
        {
            internal string Source {get;init;}=null;
            internal bool Fine {get;init;}=false;
            internal bool EditorPreview {get;init;}=false;
            internal bool Native {get;init;}=false;
            internal int[] Pattern {get;init;}=null;
            internal int Glow {get;init;}=0;
            internal int[] TopPattern {get;init;}=null;
            internal float[] UV {get;init;}=null;
            internal Surface Style {get;init;}=Surface.Normal;
            internal bool SnowTop {get;init;}=false;
            internal bool Meadow {get;init;}=false;
            internal bool Thin {get;init;}=false;
            internal float[] Points {get;init;}=null;
            internal int[] Indices {get;init;}=null;
            internal bool Stone {get;init;}=false;
            internal bool Crystal {get;init;}=false;
            internal bool Hill {get;init;}=false;
            internal bool Floor {get;init;}=false;
            internal bool Cover {get;init;}=false;
            internal bool Adjacent {get;init;}=false;
            internal float Sea {get;init;}=float.NegativeInfinity;
            internal int Cap {get;init;}=0;
            internal bool Tree {get;init;}=false;
            internal bool Bush {get;init;}=false;
            internal int Crown {get;init;}=0;
            internal float Depth {get;init;}=0;
            internal float Elevation {get;init;}=0;
        }
        internal readonly record struct Climate(int Water,int Clouds,int Rain,int Strength);
        internal static float BankLevel(float level,List<float> roots){
            if(!float.IsFinite(level))level=0;
            roots.RemoveAll(y=>!float.IsFinite(y)||y>=level||y<level-12);
            roots.Sort();
            for(int i=2;i<roots.Count;i++)
                if(roots[i]-roots[i-2]<.65f)return Math.Min(level,roots[i-2]-.8f);
            return level;
        }
        const int StoneBit=1<<24,GrassBit=1<<25,CrystalBit=1<<26,RidgeBit=1<<27;
        internal static int Blend(int a,int b,float weight){
            int c=0;
            for(int shift=0;shift<24;shift+=8){
                int x=(a>>shift)&255,y=(b>>shift)&255;
                c|=(int)(x+(y-x)*weight)<<shift;
            }
            return c;
        }
        internal static int[] Draw(List<Footprint> shapes,float width,float height,Climate sky)=>Raster(shapes,width,height,sky,false,N);
        internal const int OverlaySize=1280;
        internal static int[] DrawOverlay(List<Footprint> shapes,float width,float height)=>
            Raster(shapes,width,height,default,true,OverlaySize);
        static int[] Raster(List<Footprint> shapes,float width,float height,Climate sky,bool overlay,int N,bool shoreline=true){
            int sea=sky.Water==0?DefaultWater:sky.Water;
            float wet=Math.Clamp(sky.Strength/100f,0,1);
            sea=Blend(sea,sky.Rain<0?0x263855:sky.Rain,wet*.22f);

            int cloud=Blend(sky.Clouds==0?0xe3f1f8:sky.Clouds,0x495677,wet*.63f);
            int[] banks={sea,Blend(sea,cloud,.35f),Blend(sea,cloud,.6f),Blend(cloud,0x617296,.31f),Blend(cloud,0x90a3bc,.21f),cloud};
            var pixels=new int[N*N];
            var terrain=new int[N*N];
            byte[] glow=null;
            var top=new float[N*N];Array.Fill(top,float.NegativeInfinity);
            var noise=new float[N];
            for(int x=0;x<N;x++){

                noise[x]=MathF.Sin(x*.041f)*17+MathF.Cos(x*.113f)*6+MathF.Sin(x*.023f)*31;
            }
            if(!overlay)for(int y=0;y<N;y++){
                float dy=y-N*.5f;
                for(int x=0;x<N;x++){
                    float dx=x-N*.5f;
                    float edge=MathF.Sqrt(dx*dx*.57f+dy*dy)-263+wet*45+
                        noise[x]*.58f+noise[y]*.7f+noise[(y+x/2)%N]*.44f;
                    int band=edge<-32?0:edge<-24?1:edge<-14?2:edge<1?3:edge<20?4:5;
                    float boundary=band switch{1=>-32,2=>-24,3=>-14,4=>1,_=>20};
                    pixels[y*N+x]=band==0?sea:Blend(banks[band-1],banks[band],Math.Clamp((edge-boundary)/2,0,1));
                }
            }
            float sx=N/width,sz=N/height;
            var stone=new bool[N*N];
            var grass=new bool[N*N];
            var crystals=new bool[N*N];
            var ridges=new bool[N*N];
            var slabs=new bool[N*N];
            float[] cover=null;
            var layers=new int[N*N];
            var plants=new byte[N*N];
            var ground=new int[N*N];
            // Compose the best available projection once for each placement.
            var batches=new Dictionary<string,List<Footprint>>();
            var ordered=new List<List<Footprint>>();
            foreach(var p in shapes){
                if(p.Cover){
                    if(overlay){
                        if(cover==null){cover=new float[N*N];Array.Fill(cover,float.NegativeInfinity);}
                        Project(p,null);
                    }
                    continue;
                }
                if(p.Source!=null && batches.TryGetValue(p.Source,out var batch)){batch.Add(p);continue;}
                var group=new List<Footprint>{p};
                ordered.Add(group);
                if(p.Source!=null)batches.Add(p.Source,group);
            }
            for(int pass=0;pass<3;pass++)foreach(var group in ordered){
                if((group[0].Tree||group[0].Bush?2:Transition(group[0].Style)?1:0)!=pass)continue;
                var shape=group[0];
                if(shape.Glow!=0)glow??=new byte[N*N];
                var cells=BestSheet(group,width,height,N,Project);
                bool plant=shape.Tree||shape.Bush;
                foreach(var pair in cells){
                    int k=pair.Key;
                    var sample=pair.Value;
                    if(sample.y<top[k] || (sample.y==top[k] && shape.Layer<layers[k]))continue;
                    if(!plant)plants[k]=0;
                    if(plant){
                        if(plants[k]==0)ground[k]=terrain[k];
                        plants[k]=(byte)(shape.Style==Surface.Flower?3:shape.Bush?1:2);
                    }
                    layers[k]=shape.Layer;stone[k]=(sample.color&StoneBit)!=0;grass[k]=(sample.color&GrassBit)!=0;
                    crystals[k]=(sample.color&CrystalBit)!=0;
                    ridges[k]=(sample.color&RidgeBit)!=0;
                    slabs[k]=shape.Style==Surface.Slab;
                    int fill=sample.color&0xffffff;
                    if(pass==1 && terrain[k]!=0 && sample.y-top[k]<1.2f){
                        int d=1;
                        while(d<=5 && cells.ContainsKey(k-d)&&cells.ContainsKey(k+d)&&cells.ContainsKey(k-d*N)&&cells.ContainsKey(k+d*N))d++;
                        fill=Blend(terrain[k],fill,.18f+d*.13f);
                    }
                    if(glow!=null)glow[k]=(byte)(shape.Glow==2?21:shape.Glow==1?16:0);
                    terrain[k]=shape.Glow==2?Blend(fill,0xff6623,.85f):fill;top[k]=sample.y;
                }
            }
            void Project(Footprint p,Dictionary<int,(float y,int color)> cells){
                long budget=64_000_000;
                void Paint(int k,float h,int color,bool flat=false,bool turf=false){
                    if(!float.IsFinite(h))return;
                    if(p.Cover){
                        // A neighbouring chart masks surf only. It must never
                        // punch a hole in this layer when both islands overlap.
                        if(h>p.Sea-(p.Adjacent?.35f:0))cover[k]=Math.Max(cover[k],p.Adjacent?float.MinValue:h);
                        return;
                    }
                    if(h<=p.Sea-(p.Floor&&flat?.35f:0) || (cells.TryGetValue(k,out var old)&&h<old.y))return;
                    float level=p.Depth<=0?1:Math.Clamp(1-(p.Elevation-h)/p.Depth,0,1);
                    if(p.Tree||p.Bush)color=Blend(color,level>.65f?0xd9ecfa:0x272352,.09f+.21f*(1-level));
                    cells[k]=(h,(color==0?1:color)|(p.Crystal?CrystalBit:turf?GrassBit:p.Stone?StoneBit:0));
                }
                float x=N*.5f+p.X*sx,y=N*.5f+p.Z*sz;
                if(p.Points is {} v && p.Indices is {} idx){
                    for(int n=0;n+2<idx.Length && budget>0;n+=3){
                        int a=idx[n]*3,b=idx[n+1]*3,c=idx[n+2]*3;
                        if(a<0||b<0||c<0||Math.Max(a,Math.Max(b,c))>v.Length-3)continue;
                        float ax=N*.5f+v[a]*sx,ay=N*.5f+v[a+2]*sz;
                        float bx=N*.5f+v[b]*sx,by=N*.5f+v[b+2]*sz;
                        float cx=N*.5f+v[c]*sx,cy=N*.5f+v[c+2]*sz;
                        float det=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);
                        if((p.Thin||p.Crystal) && Math.Abs(det)<2f){
                            int steps=Math.Min(N,Math.Max(1,(int)MathF.Ceiling(MathF.Max(MathF.Abs(ax-bx),MathF.Abs(ay-by)))));
                            for(int step=0;step<=steps && budget-->0;step++){
                                float t=step/(float)steps;
                                int px=(int)MathF.Round(ax+(bx-ax)*t),py=(int)MathF.Round(ay+(by-ay)*t);
                                if((uint)px<N&&(uint)py<N)Paint(py*N+px,v[a+1]*(1-t)+v[b+1]*t,p.Color);
                            }
                        }
                        if(Math.Abs(det)<.00001f)continue;
                        int left=Math.Max(0,(int)MathF.Min(ax,MathF.Min(bx,cx))),right=Math.Min(N-1,(int)MathF.Max(ax,MathF.Max(bx,cx)));
                        int low=Math.Max(0,(int)MathF.Min(ay,MathF.Min(by,cy))),high=Math.Min(N-1,(int)MathF.Max(ay,MathF.Max(by,cy)));
                        if(right<left || high<low)continue;
                        budget-=(right-left+1L)*(high-low+1);
                        int face=p.Color;
                        bool flat=false,turf=false;
                        if(p.Stone || p.Cap>0 || p.Floor || p.Crystal){
                            float ab=v[b+1]-v[a+1],ac=v[c+1]-v[a+1];
                            float dx=(ab*(cy-ay)-ac*(by-ay))*sx/det;
                            float dz=(ac*(bx-ax)-ab*(cx-ax))*sz/det;
                            float slope=dx*dx+dz*dz;
                            flat=slope<.32f;
                            if(p.Crystal){
                                float sun=(dx-dz)/MathF.Sqrt(1+slope);
                                face=Blend(face,sun>0?0xf2ffff:0x3358aa,Math.Min(.42f,Math.Abs(sun)*.35f));
                            }
                            else if(p.Cap>0 && flat){face=p.Cap;turf=!p.SnowTop&&(!p.Stone || p.Meadow || p.Hill || p.Style==Surface.Moss);}
                            else if(Sandy(p.Style)){
                                float sun=(dx-dz)/MathF.Sqrt(1+slope);
                                face=Blend(face,sun>0?0xffefb9:0xb26654,Math.Abs(sun)*.38f);
                            }
                            else if(p.Stone){
                                float sun=(dx-dz)/MathF.Sqrt(1+slope);
                                face=Blend(face,sun>0?0xf6efff:0x57437e,Math.Min(.32f,Math.Abs(sun)*.28f));
                            }
                        }
                        for(int j=low;j<=high;j++)for(int i=left;i<=right;i++){
                            float u=((i-ax)*(cy-ay)-(j-ay)*(cx-ax))/det;
                            float w=((j-ay)*(bx-ax)-(i-ax)*(by-ay))/det;
                            if(u<-.0001f||w<-.0001f||u+w>1.0001f)continue;
                            int fill=face;
                            var pattern=p.SnowTop&&flat?null:flat&&p.Cap!=0?p.TopPattern??p.Pattern:p.Pattern;
                            if(pattern!=null && p.Style!=Surface.Slab){
                                float tx=i*.2f/sx,tz=j*.2f/sz;
                                if(p.UV is {} uv && uv.Length/2>=v.Length/3){
                                    int ia=a/3*2,ib=b/3*2,ic=c/3*2;
                                    tx=uv[ia]*(1-u-w)+uv[ib]*u+uv[ic]*w;
                                    tz=uv[ia+1]*(1-u-w)+uv[ib+1]*u+uv[ic+1]*w;
                                }
                                int texel=pattern[((int)MathF.Floor(tz*16)&15)*16+((int)MathF.Floor(tx*16)&15)];
                                float ink=p.Style!=Surface.Normal?.045f:turf?.115f:p.Stone?.16f:p.Tree?.1f:.35f;
                                if(flat && p.Meadow)ink=.095f;
                                else if(p.Stone && !turf){
                                    int tr=texel>>16,tg=texel>>8&255,tb=texel&255;
                                    // Preserve bright stone and saturated mineral veins at their UV coordinates.
                                    bool jade=tg>tr+15 && tg>=tb-9 && tg>60;
                                    bool pale=tr>158 && tg>158 && tb>158 && Math.Abs(tr-tb)<48;
                                    if(jade||pale)ink=flat?.82f:.62f;
                                    else if(flat && p.TopPattern!=null)ink=.52f;
                                    else if(flat && p.Cap!=0)ink=.05f;
                                }
                                fill=Blend(face,texel,ink);
                            }
                            Paint(j*N+i,v[a+1]*(1-u-w)+u*v[b+1]+w*v[c+1],fill,flat,turf);
                        }
                    }
                    return;
                }
                float hw=Math.Clamp(p.W*sx*.5f,1.5f,N),hd=Math.Clamp(p.D*sz*.5f,1.5f,N);
                float ca=MathF.Cos(p.Angle),sa=MathF.Sin(p.Angle);
                float rx=MathF.Abs(ca)*hw+MathF.Abs(sa)*hd,ry=MathF.Abs(sa)*hw+MathF.Abs(ca)*hd;
                int x0=Math.Max(0,(int)(x-rx)),x1=Math.Min(N-1,(int)(x+rx));
                int y0=Math.Max(0,(int)(y-ry)),y1=Math.Min(N-1,(int)(y+ry));
                if(x1<x0||y1<y0)return;
                budget-=(x1-x0+1L)*(y1-y0+1);
                for(int j=y0;j<=y1;j++)for(int i=x0;i<=x1;i++){
                    float u=((i-x)*ca-(j-y)*sa)/hw,w=((j-y)*ca+(i-x)*sa)/hd;
                    float r=p.Round?u*u+w*w:MathF.Max(MathF.Abs(u),MathF.Abs(w));
                    if(p.Crown>0){
                        float theta=MathF.Atan2(w,u);
                        float lobes=.83f+.15f*MathF.Cos(p.Crown*theta)+.04f*MathF.Sin(3*theta);
                        r/=lobes*lobes;
                    }
                    if(r>1)continue;
                    float height=p.Elevation-(p.Round?r*p.Depth*.5f:0);
                    Paint(j*N+i,height,p.Color,!p.Round);
                }
            }
            // Keep the vanilla height test separate from the water mask. A native
            // shore below a bridge is still land even when the bridge wins depth.
            // Compute distance from the custom land only, so we never draw a
            // second set of waves around the entire native coastline.
            var dist=new byte[N*N];
            for(int k=0;k<dist.Length;k++){
                if(terrain[k]!=0)continue;
                int d=60;
                if(k%N>0)d=Math.Min(d,dist[k-1]+3);
                if(k>N && k%N!=0 && k%N!=N-1)d=Math.Min(d,Math.Min(dist[k-N]+3,Math.Min(dist[k-N-1],dist[k-N+1])+4));
                dist[k]=(byte)d;
            }
            for(int k=dist.Length-N-2;k>N;k--){
                int x=k%N;
                if(x<1||x>=N-1||dist[k]==0)continue;
                dist[k]=(byte)Math.Min(dist[k],Math.Min(Math.Min(dist[k+1],dist[k+N])+3,Math.Min(dist[k+N-1],dist[k+N+1])+4));
            }
            // Inward distance to cliffs and seams, independent of the sea outline.
            var inset=new byte[N*N];
            for(int k=N+1;k<inset.Length-N-1;k++){
                if((!stone[k]&&!grass[k]) || k%N==0 || k%N==N-1)continue;
                if(grass[k]!=grass[k-1] || grass[k]!=grass[k+1] || grass[k]!=grass[k-N] || grass[k]!=grass[k+N])continue;
                float h=top[k];
                if(ridges[k]){
                    if(!ridges[k-1]||!ridges[k+1]||!ridges[k-N]||!ridges[k+N])continue;
                }else if(Math.Abs(h-top[k-1])>1.25f || Math.Abs(h-top[k+1])>1.25f ||
                   Math.Abs(h-top[k-N])>1.25f || Math.Abs(h-top[k+N])>1.25f)continue;
                inset[k]=(byte)Math.Min(96,Math.Min(Math.Min(inset[k-1],inset[k-N])+3,Math.Min(inset[k-N-1],inset[k-N+1])+4));
            }
            for(int k=inset.Length-N-2;k>N;k--)
                if(inset[k]!=0)inset[k]=(byte)Math.Min(inset[k],Math.Min(Math.Min(inset[k+1],inset[k+N])+3,Math.Min(inset[k+N-1],inset[k+N+1])+4));
            for(int k=7*N;k<pixels.Length-7*N;k++){
                int x=k%N,y=k/N,color=terrain[k];
                if(x<6||x>=N-6)continue;
                if(color==0){
                    if(!shoreline || dist[k]>45)continue;
                    if(cover!=null && (!float.IsNegativeInfinity(cover[k]) ||
                        dist[k]<=6 && (!float.IsNegativeInfinity(cover[k-1])||!float.IsNegativeInfinity(cover[k+1])||
                        !float.IsNegativeInfinity(cover[k-N])||!float.IsNegativeInfinity(cover[k+N]))))continue;
                    float d=(dist[k]*2+dist[k+1]+dist[k-1]+dist[k+N]+dist[k-N])/18f;
                    float arc=MathF.Sin(x*.069f+y*.043f)+MathF.Cos(y*.093f-x*.034f);
                    float crest=Math.Max(0,1-Math.Abs(d-(arc>.1f?8:13)-noise[x]*.015f));
                    float alpha=.92f*MathF.Exp(-d*.35f)+crest*.34f*Math.Clamp(Math.Abs(arc)*1.55f-.8f,0,1);
                    int foam=Blend(0xfaffff,0x79d3fa,Math.Clamp((d-1)*.29f,0,1));
                    pixels[k]=overlay?(alpha<.018f?0:foam|((int)(alpha*255)<<24)):Blend(pixels[k],foam,alpha);
                    continue;
                }
                float f=top[k];
                float Rise(int step)=>terrain[k+step]==0 || slabs[k]&&slabs[k+step]?0:Math.Clamp(top[k+step]-f,-2,2);
                bool Water(int at)=>shoreline && dist[at]!=0 && (cover==null || float.IsNegativeInfinity(cover[at]));
                bool edge=Water(k-1)||Water(k+1)||Water(k-N)||Water(k+N);
                bool rock=stone[k];
                int shade=rock?Blend(color,0x392759,.8f):grass[k]?Blend(color,0x102e52,.82f):0x153e50;
                float rim=0,shadow=0;
                void Join(int offset){
                    int near=terrain[k+offset];
                    if(near==0||near==terrain[k]||slabs[k]&&slabs[k+offset])return;
                    if(crystals[k] && !crystals[k+offset])return;
                    if(ridges[k] && ridges[k+offset])return;
                    float delta=Math.Abs(Rise(offset));
                    if(delta<.32f && plants[k]==0 && plants[k+offset]==0)
                        color=Blend(color,near,.19f*(1-delta/.32f));
                    else rim=Math.Max(rim,.2f);
                }
                Join(1);Join(-1);Join(N);Join(-N);
                shadow=Math.Clamp(Math.Max(Rise(2*N-1)*.14f,Rise(5*N-3)*.09f),0,.21f);
                float light=0;
                if(grass[k]){
                    float patch=noise[x]*.0012f+noise[y]*.0008f+noise[(x/2+y)%N]*.001f;
                    color=Blend(color,patch>0?0xfffac2:shade,Math.Abs(patch));
                    float border=1-Math.Min(1,inset[k]/30f);
                    int r=color>>16&255,g=color>>8&255,b=color&255;
                    int trim=g>=r && g>=b?0x088898:b>r?0x494698:0xa24076;
                    color=Blend(color,Blend(color,trim,.77f),border*border);
                    shadow+=.23f*border*border;
                    if(inset[k]==0)rim=.22f;
                    float ledge=Math.Max(Math.Max(Rise(-1),Rise(1)),Math.Max(Rise(N),Rise(-N)));
                    shadow+=.14f*Math.Clamp((ledge-.18f)*1.8f,0,1);
                }
                if(crystals[k]){
                    bool glint=!crystals[k-1]||!crystals[k+N];
                    if(glint)light=.42f;
                    else if(!crystals[k+1]||!crystals[k-N])rim=.32f;
                    shade=0x2e4a92;
                }
                if(rock){
                    float inner=inset[k]/96f;
                    float wash=inner*inner*(3-2*inner);
                    color=Blend(color,0xf7f5ff,ridges[k]?.04f*wash:.13f*wash);
                    float border=1-Math.Min(1,inset[k]/59f);
                    shadow+=.24f*border*border;
                    if(border>0){
                        int corners=0;
                        if(!stone[k-5] || !stone[k+5])corners++;
                        if(!stone[k-5*N] || !stone[k+5*N])corners++;
                        if(corners==2)shadow+=.13f*border;
                    }
                    float crease=Rise(3)+Rise(-3)+Rise(3*N)+Rise(-3*N);
                    if(crease>.33f)rim=Math.Max(rim,Math.Min(.22f,(crease-.33f)*.19f));
                    if(crease<-.36f)light=Math.Min(.12f,-crease*.1f);
                    float fold=Rise(1)+Rise(-1)+Rise(N)+Rise(-N);
                    if(fold>.26f)rim=Math.Max(rim,.31f);
                    if(fold<-.24f)light=.11f;
                    if(edge)color=Blend(color,0xa8a1cd,.45f);
                }
                if(plants[k]!=0 && ground[k]!=0)color=Blend(ground[k],color,plants[k]==1?.63f:.89f);
                if(edge)rim=rock?.54f:grass[k]?.52f:.34f;
                else if(Water(k+2*N) || Water(k-2))light+=.1f;
                else if(Water(k-2*N) || Water(k+2))rim=Math.Max(rim,.16f);
                pixels[k]=Daylight(Blend(Blend(color,0xfff4ed,light),shade,Math.Min(.44f,rim+shadow)));
                if(overlay&&plants[k]!=0&&ground[k]==0)pixels[k]|=(plants[k]==1?142:209)<<24;
            }
            // Light antialiasing, without pulling transparent black into coastlines.
            for(int k=N+1;k<pixels.Length-N-1;k++){
                if(terrain[k]==0 || k%N==0 || k%N==N-1)continue;
                int c=pixels[k];
                int Mix(int a)=>a==0?c:a;
                int around=Blend(Blend(Mix(pixels[k-1]),Mix(pixels[k+1]),.5f),Blend(Mix(pixels[k-N]),Mix(pixels[k+N]),.5f),.5f);
                pixels[k]=(c&unchecked((int)0xff000000))|Blend(c,around,.23f);
            }
            // Bake a bounded halo once, after depth composition. No extra lights or per-frame blits.
            if(glow!=null){
                for(int y=1;y<N;y++)for(int x=1;x<N;x++){
                    int k=y*N+x;
                    glow[k]=(byte)Math.Max(glow[k],Math.Max(glow[k-1],glow[k-N])-1);
                }
                for(int y=N-2;y>=0;y--)for(int x=N-2;x>=0;x--){
                    int k=y*N+x;
                    int power=glow[k]=(byte)Math.Max(glow[k],Math.Max(glow[k+1],glow[k+N])-1);
                    if(power==0 || overlay&&pixels[k]==0)continue;
                    pixels[k]=(pixels[k]&unchecked((int)0xff000000))|Blend(pixels[k],0xffce75,power*power*.00081f);
                }
            }
            // Punch out only where the original landscape is above the placed surface.
            if(cover!=null)for(int k=0;k<pixels.Length;k++)if(cover[k]>top[k]+.04f)pixels[k]=0;
            return pixels;
        }
    }
}
