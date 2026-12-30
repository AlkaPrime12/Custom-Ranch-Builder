using UnityEngine;
using UnityEngine.UI;

namespace SlimeCorralSpawn.Spawners
{
    // Una malla sin raycaster debajo del HUD. Todos los cálculos usan píxeles
    // con origen inferior izquierdo, igual que WorldToScreenPoint.
    internal static class SpawnerMarkerLayer
    {
        static GameObject root;
        static CanvasRenderer renderer;
        static Mesh mesh;
        static VertexHelper vertices;
        static RectTransform chat;
        static float lookupAfter;
        static Rect chatRect, dockRect;
        static int count;

        internal static void Reset()
        {
            // Fuera del editor no cruzar a IL2CPP ni siquiera para comprobar un Object destruido.
            if(root is null && mesh is null && vertices is null && chat is null && lookupAfter==0)return;
            var oldRoot=root;
            var oldRenderer=renderer;
            var oldMesh=mesh;
            var oldVertices=vertices;
            root=null; renderer=null; mesh=null; vertices=null;
            chat=null; lookupAfter=0; count=0;
            chatRect=dockRect=default;

            // Destroy es diferido. Retirar las líneas en este cuadro y liberar también la
            // malla independiente si Unity ya descargó la escena que contenía el Canvas.
            try {
                if(oldRoot!=null)oldRoot.SetActive(false);
                if(oldRenderer!=null)oldRenderer.Clear();
            }
            finally {
                try { if(oldRoot!=null)Object.Destroy(oldRoot); }
                finally {
                    try { if(oldMesh!=null)Object.Destroy(oldMesh); }
                    finally { oldVertices?.Dispose(); }
                }
            }
        }

        static void Clear()
        {
            if(root!=null && root.activeSelf)root.SetActive(false);
            chatRect=dockRect=default;
        }

        internal static void Begin()
        {
            count=0;
            var dock=CustomSlimes.RanchScreen.BuildOverlay.DockBounds;
            dockRect=new Rect(dock.x,Screen.height-dock.yMax,dock.width,dock.height);
            chatRect=default;
            if(!Starlight.Networking.Multiplayer.IsActive)return;
            if(chat==null && Time.unscaledTime>=lookupAfter){
                lookupAfter=Time.unscaledTime+1f;
                chat=GameObject.Find("SR2MP_Chat/Panel")?.GetComponent<RectTransform>();
            }
            if(chat!=null && chat.gameObject.activeInHierarchy){
                var p=chat.position;
                var s=chat.lossyScale;
                var r=chat.rect;
                chatRect=new Rect(p.x+r.x*s.x-4,p.y+r.y*s.y-4,r.width*s.x+8,r.height*s.y+8);
            }
        }

        internal static bool Covered(Rect gui)
        {
            var r=new Rect(gui.x,Screen.height-gui.yMax,gui.width,gui.height);
            return (chatRect.width>0 && chatRect.Overlaps(r)) || (dockRect.width>0 && dockRect.Overlaps(r));
        }

        internal static void Commit()
        {
            if(count==0){Clear();return;}
            if(root==null || renderer==null){
                if(root!=null)Object.Destroy(root);
                root=new GameObject("CRB_SpawnerMarkers");
                var canvas=root.AddComponent<Canvas>();
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder=-32000;
                var child=new GameObject("Segments");
                var rect=child.AddComponent<RectTransform>();
                rect.SetParent(root.transform,false);
                rect.anchorMin=rect.pivot=Vector2.zero;
                rect.anchorMax=Vector2.one;
                rect.sizeDelta=rect.anchoredPosition=Vector2.zero;
                renderer=child.AddComponent<CanvasRenderer>();
            }
            // UnloadUnusedAssets puede liberar la malla sin destruir el Canvas.
            if(mesh==null){
                mesh=new Mesh{name="CRB.SpawnerLines"};
                mesh.MarkDynamic();
            }
            if(!root.activeSelf)root.SetActive(true);
            vertices.FillMesh(mesh);
            renderer.materialCount=1;
            renderer.SetMaterial(Graphic.defaultGraphicMaterial,0);
            renderer.SetTexture(Texture2D.whiteTexture);
            renderer.SetMesh(mesh);
        }

        internal static void Box(Rect r,Color color)
        {
            float y=Screen.height-r.center.y;
            Line(new Vector3(r.x,y,0),new Vector3(r.xMax,y,0),color,r.height);
        }

        static bool Intersect(float start,float delta,float min,float max,ref float from,ref float to)
        {
            if(Mathf.Abs(delta)<.0001f)return start>=min && start<=max;
            float a=(min-start)/delta,b=(max-start)/delta;
            from=Mathf.Max(from,Mathf.Min(a,b));
            to=Mathf.Min(to,Mathf.Max(a,b));
            return from<to;
        }

        internal static void Line(Vector3 a,Vector3 b,Color color,float width,int panel=0)
        {
            if(count>=64996)return;
            a.z=b.z=0;
            var d=b-a;
            float len=d.magnitude;
            if(!(len>=.5f && len<=6000f))return;
            // El chat de py8 es translúcido. Recortar también lo que queda detrás.
            for(;panel<2;panel++){
                var r=panel==0?chatRect:dockRect;
                if(r.width<=0)continue;
                float from=0,to=1;
                if(!Intersect(a.x,d.x,r.xMin-width,r.xMax+width,ref from,ref to) ||
                   !Intersect(a.y,d.y,r.yMin-width,r.yMax+width,ref from,ref to))continue;
                if(from>0)Line(a,a+d*from,color,width,panel+1);
                if(to<1)Line(a+d*to,b,color,width,panel+1);
                return;
            }
            vertices??=new VertexHelper();
            if(count==0)vertices.Clear();
            var n=new Vector3(-d.y,d.x,0)*(.5f*width/len);
            vertices.AddVert(a+n,color,Vector2.zero);
            vertices.AddVert(b+n,color,Vector2.zero);
            vertices.AddVert(b-n,color,Vector2.zero);
            vertices.AddVert(a-n,color,Vector2.zero);
            vertices.AddTriangle(count,count+1,count+2);
            vertices.AddTriangle(count,count+2,count+3);
            count+=4;
        }
    }
}
