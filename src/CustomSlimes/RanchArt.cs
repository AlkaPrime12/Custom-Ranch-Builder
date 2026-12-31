#if !WORLDS_ONLY
using UnityEngine;
using UnityEngine.UI;
using Starlight.UI.Blueprints;
using Tab=SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static readonly Texture2D[] Art=new Texture2D[14];
        private static Texture2D Badge(int id,Starlight.UI.UITheme theme=null)
        {
            theme??=_theme;
            Color border=theme==null?new Color(.15f,.52f,.56f):Color.Lerp(theme.PrimaryColor,theme.AccentAlternateColor,.7f);
            if(Art[id]!=null)return Art[id];
            const int k=1,n=128*k;
            var pixels=new Color32[n*n];
            Color32 ink=new(42,70,66,255),paper=new(255,249,224,255),gold=new(255,195,85,255);
            Color32 fill=id switch {0 or 4=>new(111,212,183,255),1 or 5=>new(255,155,126,255),
                2 or 6=>new(179,165,242,255), _=>new(249,206,109,255)};
            void Dot(float x,float y,float r,Color32 c)
            {
                x*=k;y*=k;r*=k;
                for(int j=(int)(y-r);j<=y+r;j++)
                for(int i=(int)(x-r);i<=x+r;i++)
                    if((uint)i<n && (uint)j<n && (x-i)*(x-i)+(y-j)*(y-j)<=r*r)pixels[j*n+i]=c;
            }
            void Line(int ax,int ay,int bx,int by,Color32 color,float w=4)
            {
                int steps=System.Math.Max(System.Math.Abs(ax-bx),System.Math.Abs(ay-by));
                for(int i=0;i<=steps;i++)Dot(ax+(bx-ax)*i/(float)steps,ay+(by-ay)*i/(float)steps,w,color);
            }
            void Path(Color32 color,params int[] xy)
            {
                for(int i=2;i<xy.Length;i+=2)Line(xy[i-2],xy[i-1],xy[i],xy[i+1],color);
            }
            void Poly(Color32 c,params int[] p)
            {
                int count=p.Length/2;
                var crossings=new int[count];
                for(int y=0;y<n;y++)
                {
                    int hits=0;
                    for(int i=0,j=count-1;i<count;j=i++)
                    {
                        int a=p[2*i+1]*k,b=p[2*j+1]*k;
                        if((a>y)==(b>y))continue;
                        crossings[hits++]=p[2*i]*k+(y-a)*(p[2*j]-p[2*i])*k/(b-a);
                    }
                    System.Array.Sort(crossings,0,hits);
                    for(int i=1;i<hits;i+=2)for(int x=crossings[i-1];x<crossings[i];x++)
                        if((uint)x<n)pixels[y*n+x]=c;
                }
            }
            Color32 pine=new(36,103,93,255),leaf=new(87,188,114,255),lime=new(175,226,105,255),
                sea=new(84,199,208,255),blue=new(51,112,159,255),plum=new(78,68,122,255),
                lilac=new(172,153,232,255),brick=new(201,86,69,255),clay=new(250,143,95,255),
                shade=new(109,63,70,255),sand=new(255,217,140,255);
            Color32 night=new(61,57,93,255),foam=new(174,248,226,255),rose=new(247,101,112,255),
                ocean=new(43,146,180,255),cloud=new(255,239,183,255),jade=new(28,143,132,255),
                deep=new(47,77,118,255),peach=new(255,176,102,255),bark=new(136,72,78,255);
            void Oval(int x,int y,int rx,int ry,Color32 c)
            {
                for(int j=-ry*k;j<=ry*k;j++){
                    int width=(int)(rx*k*System.Math.Sqrt(System.Math.Max(0,1-(double)j*j/(ry*ry*k*k))));
                    for(int i=-width;i<=width;i++)
                        if((uint)(x*k+i)<n && (uint)(y*k+j)<n)pixels[(y*k+j)*n+x*k+i]=c;
                }
            }
            void Shine(int x,int y,int d)
            {
                Poly(paper,x-d,y,x-2,y+2,x,y+d+2,x+2,y+2,x+d,y,x+2,y-2,x,y-d-2,x-2,y-2);
            }
            if(id is 7 or 9){Dot(64,64,61,border);Dot(64,64,56,fill);}
            switch(id)
            {
                case 0: // Waterfall over a floating garden
                    Dot(84,95,21,peach);Dot(83,97,18,cloud);
                    Line(53,89,78,89,paper,4);Dot(62,93,7,paper);
                    Poly(deep,8,57,118,59,107,32,92,30,82,13,60,6,44,21,27,23);
                    Poly(plum,10,54,47,35,43,22,27,24);
                    Poly(lilac,15,49,37,37,33,30,24,32);
                    Poly(blue,78,35,116,56,106,34,93,32,84,17,73,13);
                    Poly(pine,5,56,36,76,88,79,122,56,105,44,70,33,31,39);
                    Poly(leaf,5,59,32,75,75,80,103,72,122,58,92,45,56,41,27,47);
                    Poly(lime,6,59,31,75,80,79,100,73,52,62,26,51);
                    Poly(ocean,71,73,91,71,75,61,86,51,72,39,70,10,54,16,53,43,67,52,59,62);
                    Poly(sea,73,74,88,72,70,61,81,51,69,42,67,13,57,17,57,44,70,52,62,62);
                    Line(61,42,61,25,foam,2);Line(59,45,70,45,paper,2);
                    Dot(54,14,5,foam);Dot(65,11,7,foam);Dot(74,13,5,paper);
                    Oval(34,59,17,5,jade);Line(34,60,32,84,shade,5);Line(34,67,44,78,bark,3);
                    Dot(26,85,17,pine);Dot(43,87,15,pine);Dot(34,100,17,pine);
                    Dot(26,90,15,leaf);Dot(44,92,12,jade);Dot(33,102,14,lime);Dot(22,94,8,lime);
                    Dot(37,89,5,rose);Dot(38,91,2,paper);Dot(20,85,4,peach);
                    Line(100,57,94,68,pine,4);Line(101,56,109,68,lime,4);Dot(102,60,5,gold);
                    Shine(111,88,7);break;
                case 1: // Terraced garden with an orange harvest
                    Poly(bark,8,61,65,86,120,62,115,30,64,8,12,29);
                    Poly(clay,12,56,64,34,64,14,16,33);
                    Poly(brick,64,34,117,57,112,33,64,14);
                    Poly(gold,6,63,64,90,122,64,118,54,64,30,9,53);
                    Poly(cloud,6,64,64,91,122,65,64,37);
                    Poly(shade,19,64,64,84,108,65,64,45);
                    Poly(bark,23,62,61,75,102,63,64,46);
                    Line(51,57,62,82,brick,12);Line(56,61,66,86,clay,12);
                    Poly(peach,43,56,52,83,65,90,53,57);
                    Line(66,94,55,108,pine,8);Line(68,93,78,115,leaf,8);Line(71,93,94,103,lime,6);
                    Dot(62,86,14,clay);Line(52,79,57,78,cloud,2);Line(60,68,66,66,sand,2);
                    Oval(84,58,8,4,pine);Line(83,61,76,68,leaf,4);Line(85,60,93,69,lime,4);
                    Dot(30,63,4,lime);Dot(22,40,3,cloud);Dot(103,38,3,gold);
                    Shine(31,90,8);break;
                case 2: // Rolled architectural drawing.
                    Poly(plum,9,36,24,105,114,88,101,16);Poly(blue,13,40,25,111,108,94,95,25);
                    Poly(sea,20,44,30,102,98,89,87,33);
                    Path(paper,34,64,61,84,84,56);Path(paper,42,65,39,50,70,44,75,59);
                    Line(28,106,109,91,lilac,9);Dot(108,91,8,plum);Dot(108,91,4,paper);
                    Line(17,40,96,23,paper,10);Dot(96,23,10,lilac);Dot(96,23,5,plum);break;
                case 3: // Staggered stone wall with a capstone
                    void Block(int x,int y,Color32 side,Color32 face,Color32 cap){
                        Poly(night,x,y+8,x+17,y+20,x+60,y+15,x+58,y-9,x+42,y-18,x,y-12);
                        Poly(side,x+41,y+1,x+58,y+13,x+57,y-7,x+41,y-16);
                        Poly(face,x+2,y+6,x+41,y+1,x+40,y-15,x+2,y-10);
                        Poly(cap,x+1,y+8,x+18,y+19,x+58,y+14,x+41,y+3);
                        Line(x+5,y+6,x+33,y+2,cap,1.6f);
                    }
                    Block(10,53,brick,clay,sand);Block(53,47,brick,clay,sand);
                    Block(32,72,blue,sea,foam);Block(9,32,plum,lilac,paper);
                    Block(52,26,brick,clay,sand);
                    Line(58,88,48,101,pine,5);Line(59,88,66,108,leaf,6);Line(61,87,77,97,lime,5);
                    Shine(101,89,8);break;
                case 4: // Carpenter's square and mallet.
                    Poly(blue,12,20,19,111,41,106,34,44,107,36,106,14);
                    Poly(sea,13,25,20,110,33,108,26,37,104,30,104,19);
                    for(int i=0;i<4;i++)Line(18,55+12*i,24,54+12*i,pine,2);
                    Line(44,26,92,92,shade,11);Line(44,28,92,92,gold,6);
                    Poly(plum,51,91,69,116,119,82,100,55);
                    Poly(lilac,56,94,69,112,112,82,99,64);
                    Line(102,62,117,81,plum,6);break;
                case 6: // A folded sea chart and a raised compass pin
                    Poly(deep,6,23,14,95,44,105,80,90,116,100,121,31,85,15,42,29);
                    Poly(sand,8,27,16,98,47,108,81,94,116,104,119,36,84,19,42,33);
                    Poly(paper,8,31,16,100,47,110,81,96,116,106,118,40,84,24,42,38);
                    Poly(sea,14,39,21,94,46,103,43,45);
                    Poly(ocean,43,45,46,103,81,89,84,32);
                    Poly(sea,84,32,81,89,111,98,113,45);
                    Poly(lime,18,62,31,83,46,91,56,78,52,65,40,72,33,55);
                    Poly(leaf,52,48,69,60,83,58,98,76,112,72,113,45,85,32);
                    for(int i=0;i<5;i++)Dot(33+i*10,50+5*(float)System.Math.Sin(i*1.4),2.7f,paper);
                    Oval(80,54,13,5,blue);
                    Poly(brick,58,86,103,86,79,51);Dot(81,91,24,brick);
                    Poly(rose,60,87,100,86,79,57);Dot(80,94,21,rose);Dot(79,95,12,paper);Dot(79,95,7,peach);
                    Shine(29,108,6);break;
                case 5: // Portable radio with a brass tuning dial
                    Line(61,83,94,114,deep,4);Dot(96,115,6,gold);
                    Path(plum,28,75,31,94,65,94,67,75);
                    Poly(plum,10,32,12,77,105,81,118,72,117,24,104,15,18,18);
                    Line(20,69,102,69,brick,12);Line(20,31,102,31,brick,12);
                    Poly(brick,8,30,8,70,114,70,114,30);
                    Line(19,71,98,71,peach,11);Line(19,34,98,34,clay,11);
                    Poly(clay,8,35,8,70,109,70,109,35);
                    Dot(39,53,25,cloud);Dot(39,53,21,plum);Dot(39,53,15,blue);Dot(39,53,8,foam);
                    Line(73,66,97,66,shade,5);Line(82,63,82,69,paper,2);
                    Dot(77,43,7,shade);Dot(76,45,6,gold);Dot(95,43,7,shade);Dot(94,45,6,cloud);
                    Line(25,79,60,79,cloud,2);Shine(112,94,6);break;
                case 10: // Conservatory dome
                    Oval(63,29,58,18,pine);Oval(63,34,58,17,leaf);
                    Dot(63,68,46,plum);Dot(63,67,42,sea);Dot(58,73,33,foam);
                    Path(blue,42,58,46,88,63,111,82,89,86,58);
                    Line(64,112,64,72,blue,3);Dot(64,114,7,gold);
                    Poly(sand,20,31,20,62,62,92,107,61,107,31,61,20);
                    Poly(clay,63,22,64,85,107,61,107,31);
                    Path(shade,12,55,39,81,63,96,88,81,115,55);
                    Path(rose,12,61,39,86,63,101,88,86,115,61);
                    Line(36,85,61,101,peach,3);
                    Poly(deep,46,25,46,49,80,49,80,24);Dot(63,48,17,deep);
                    Oval(62,24,24,5,cloud);Dot(63,77,8,paper);
                    Dot(19,35,10,jade);Dot(31,30,9,lime);Dot(104,36,11,jade);Dot(92,30,8,leaf);
                    Dot(19,38,4,rose);Dot(102,39,4,gold);break;
                case 11: // Water and lava
                    Poly(ocean,13,44,27,81,50,117,77,75,87,44);
                    Dot(50,45,38,ocean);Dot(48,49,32,sea);
                    Poly(sea,20,56,49,108,72,61);
                    Line(32,49,39,65,foam,6);Dot(32,38,4,paper);
                    Poly(brick,70,34,92,83,115,34);Dot(92,32,24,brick);
                    Poly(clay,73,34,92,74,110,34);Dot(91,34,19,clay);Dot(88,30,11,gold);
                    Shine(90,103,8);break;
                case 12: // Trash can
                    Poly(plum,28,87,101,87,94,16,34,16);
                    Poly(rose,33,82,96,82,88,22,38,22);
                    Line(52,34,49,70,cloud,4);Line(75,34,78,70,cloud,4);
                    Path(plum,48,101,48,111,74,115,78,105);
                    Line(23,88,103,101,bark,9);Line(22,92,102,105,peach,7);break;
                case 13: // Emitter pad
                    Oval(64,32,54,24,plum);Oval(64,39,54,24,lilac);Oval(64,40,46,19,blue);
                    Oval(64,41,36,13,foam);Oval(63,44,29,9,sea);
                    Line(32,60,38,80,sea,4);Line(96,63,101,84,sea,4);
                    Dot(65,86,26,rose);Oval(65,74,31,16,rose);Dot(54,97,7,peach);
                    Dot(56,81,3,shade);Dot(75,81,3,shade);Line(63,78,67,78,shade,2);
                    Shine(24,99,8);Shine(99,104,5);break;
                case 9:
                    Dot(64,62,37,ink);Dot(64,61,31,paper);
                    Dot(50,65,5,ink);Dot(78,65,5,ink);
                    Path(ink,55,52,64,47,73,52);Dot(75,81,5,fill);break;
                default:
                    for(int b=0;b<3;b++){int y=39+b*24;Line(32,y,96,y,ink);int x=b==1?79:48;Dot(x,y,11,ink);Dot(x,y,5,paper);}break;
            }
            if(id is 0 or 1 or 3 or 5 or 6 or 10 or 11 or 12 or 13)
            {
                // Use the same dark outline on light and dark panels.
                int d=3*k;
                Color32 stroke=new(63,55,86,255);
                for(int y=d;y<n-d;y++)for(int x=d;x<n-d;x++)
                {
                    int i=y*n+x;
                    if(pixels[i].a!=0)continue;
                    if(pixels[i-1].a==255 || pixels[i+1].a==255 || pixels[i-n].a==255 || pixels[i+n].a==255 ||
                       pixels[i-d].a==255 || pixels[i+d].a==255 || pixels[i-n*d].a==255 || pixels[i+n*d].a==255 ||
                       pixels[i-2*k*(n+1)].a==255 || pixels[i+2*k*(n+1)].a==255 ||
                       pixels[i-2*k*(n-1)].a==255 || pixels[i+2*k*(n-1)].a==255)
                        pixels[i]=new Color32(stroke.r,stroke.g,stroke.b,254);
                }
            }
            return Art[id]=ArtTexture(n,n,pixels);
        }
        private static Texture2D Vista()
        {
            if(Art[8]!=null)return Art[8];
            const int w=720,h=234;
            var p=new Color32[w*h];
            for(int x=0;x<w;x++)
            {
                float u=x/(float)w;
                float far=101+25*Mathf.Sin(11*u)+18*Mathf.Sin(24*u);
                float near=63+36*Mathf.Cos(7*u+.6f);
                for(int y=0;y<h;y++)
                {
                    int dx=System.Math.Max(0,32-System.Math.Min(x,w-1-x)),dy=System.Math.Max(0,32-System.Math.Min(y,h-1-y));
                    if(dx*dx+dy*dy>1024)continue;
                    Color32 c=Color.Lerp(new Color(1,.84f,.58f),new Color(.96f,.49f,.52f),y/(float)h);
                    if((x-445)*(x-445)+(y-128)*(y-128)<53*53)c=new(255,243,177,255);
                    if(y<far)c=new(128,112,159,255);
                    if(y<87)c=new(93,191,194,255);
                    if(y<87 && y%17<4 && Mathf.Abs(x-440+Mathf.Sin(y)*23)<y*.9f)c=new(255,230,167,255);
                    if(y<near)c=new(50,112,115,255);
                    if(y<near*.65f)c=new(33,80,86,255);
                    p[y*w+x]=c;
                }
            }
            return Art[8]=ArtTexture(w,h,p);
        }
        private static Texture2D ArtTexture(int w,int h,Color32[] pixels)
        {
            var t=new Texture2D(w,h,TextureFormat.RGBA32,true){hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
            t.SetPixels32(pixels); t.Apply(true,true);return t;
        }
        private static readonly System.Collections.Generic.Queue<(RawImage image,int id)> pendingArt=new();
        private static void TickArt(){
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/1000;
            while(pendingArt.TryDequeue(out var task)){
                var (image,id)=task;
                if(!image){
                    if(System.Diagnostics.Stopwatch.GetTimestamp()>=until)break;
                    continue;
                }
                image.texture=id==8?Vista():Badge(id);
                image.color=Color.white;image.enabled=image.texture!=null;
                if(System.Diagnostics.Stopwatch.GetTimestamp()>=until)break;
            }
        }
        private static void LaterArt(RectTransform root,int id,int x,int y,int w,int h){
            var texture=Art[id];
            var image=new TextureUIBlueprintV01{Name="Preview",Position=new(x,y),Size=new(w,h),
                Texture=texture?texture:Texture2D.whiteTexture,CustomColor=texture?Color.white:Color.clear}
                .Render(_theme,_font,root).GetComponent<RawImage>();
            image.raycastTarget=false;
            image.enabled=texture!=null;
            if(!image.enabled){image.color=Color.clear;pendingArt.Enqueue((image,id));}
        }
        private static void ArtAt(RectTransform root,Texture texture,int x,int y,int w,int h)
        {
            var icon=new TextureUIBlueprintV01{Name="Illustration",Position=new(x,y),Size=new(w,h),Texture=texture,
                CustomColor=Color.white}.Render(_theme,_font,root).GetComponent<RawImage>();
            icon.raycastTarget=false;
        }

        private static string SectionName(Tab tab)=>tab switch {
            Tab.Scene=>T("Escena","Scene"), Tab.Plots=>T("Parcelas","Plots"),Tab.Houses=>T("Planos","Prefabs"),
            Tab.Structures=>T("Piezas","Parts"),Tab.FreeBuild=>T("Libre","Free build"),Tab.Music=>T("Música","Music"),
            Tab.Expansions=>T("Expansiones","Expansions"),Tab.Config=>T("Ajustes","Settings"),_=>"Slimes"};
    }
}
#endif
