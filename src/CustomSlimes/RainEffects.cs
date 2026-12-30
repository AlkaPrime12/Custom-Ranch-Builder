using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class RainEffects
    {
        static Texture2D bead,stream;
        static readonly List<RawImage> falls=new();
        static float exposureAt;
        static bool covered;
        static Texture2D Pattern(bool streak){
            const int n=64;
            var data=new Color32[n*n];
            for(int i=0;i<data.Length;i++){
                float x=(i%n+.5f)/32-1,y=(i/n+.5f)/32-1;
                float r=x*x+y*y;
                float a=streak?Mathf.Clamp01((.79f-Mathf.Abs(x+.075f*Mathf.Sin(y*Mathf.PI)))*7)*
                    (.56f+.19f*Mathf.Sin(x*12+y*Mathf.PI)+.16f*Mathf.Cos(x*32-y*2*Mathf.PI)):
                    Mathf.Clamp01((.96f-r)*9)*(.13f+.31f*r+.52f*Mathf.Exp(-16*((x+.32f)*(x+.32f)+(y-.44f)*(y-.44f))));
                data[i]=new Color32(255,255,255,(byte)(255*a));
            }
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=streak?TextureWrapMode.Repeat:TextureWrapMode.Clamp};
            tex.SetPixels32(data);tex.Apply(false,true);return tex;
        }
        internal static void Lens(){
            float strength=WorldWeather.Shower;
            if(strength<=.015f||Time.timeScale==0||Event.current.type!=EventType.Repaint||Cursor.visible)return;
            if(Time.time>=exposureAt){
                exposureAt=Time.time+.32f;
                var camera=ModEntry.GetMainCamera();
                covered=!camera||Physics.Raycast(camera.transform.position,Vector3.up,42,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
            if(covered)return;
            if(!bead)bead=Pattern(false);
            var old=GUI.color;
            var c=SlimeLibrary.ColorOf(WorldWeather.LensColor);
            try{
                for(int i=0;i<8+30*strength;i++){
                    float t=Time.time*(.18f+.039f*(i%7))+i*.614f;
                    float age=Mathf.Repeat(t,1);
                    float x=Mathf.Repeat(i*.38196f+Mathf.Floor(t)*.179f,1);
                    float y=Mathf.Repeat(i*.7161f+Mathf.Floor(t)*.392f,.94f);
                    float width=Screen.height*(.004f+.0023f*(i%6));
                    c.a=.63f*Mathf.Sin(age*Mathf.PI);GUI.color=c;
                    GUI.DrawTexture(new Rect(x*Screen.width,(y+age*age*.15f)*Screen.height,width,width*(1+age*age*2)),bead);
                }
            }finally{GUI.color=old;}
        }
        static RawImage Sheet(Transform parent){
            var go=new GameObject("CRB.Runoff");
            var rect=go.AddComponent<RectTransform>();rect.SetParent(parent,false);
            go.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var raw=go.AddComponent<RawImage>();raw.raycastTarget=false;
            if(!stream)stream=Pattern(true);
            raw.texture=stream;
            return raw;
        }
        internal static void Survey(List<Matrix4x4> puddles,Transform parent){
            int count=0;
            if(WorldWeather.Shower>.08f){
                // Work from existing puddle candidates. Check for a higher lip beside a flat landing.
                for(int i=0;i<Mathf.Min(16,puddles.Count)&&count<4;i++){
                    Vector3 floor=puddles[i].GetColumn(3);
                    if(!Physics.Raycast(floor+Vector3.up*.3f,Vector3.down,out var foot,.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||foot.normal.y<.965f)continue;
                    if(Physics.Raycast(floor+Vector3.up*.06f,Vector3.up,18,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                    for(int k=0;k<6;k++){
                        Vector3 dir=Quaternion.Euler(0,k*60,0)*Vector3.forward;
                        if(!Physics.Raycast(floor+dir*.68f+Vector3.up*18,Vector3.down,out var lip,17,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                            ||lip.normal.y<.57f||lip.rigidbody!=null)continue;
                        float drop=lip.point.y-floor.y;
                        if(drop<1.3f||!Physics.Raycast(floor+Vector3.up*(drop*.5f),dir,.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                        if(count>=falls.Count)falls.Add(Sheet(parent));
                        if(!falls[count])falls[count]=Sheet(parent);
                        var raw=falls[count++];raw.gameObject.SetActive(true);
                        raw.transform.position=(floor+lip.point)*.5f;
                        raw.rectTransform.sizeDelta=new Vector2(.45f,(lip.point-floor).magnitude+.08f);
                        raw.transform.up=(lip.point-floor).normalized;
                        break;
                    }
                }
            }
            for(int i=count;i<falls.Count;i++)if(falls[i])falls[i].gameObject.SetActive(false);
        }
        internal static void Flow(Camera camera){
            foreach(var raw in falls){
                if(!raw||!raw.gameObject.activeSelf)continue;
                var up=raw.transform.up;
                var toward=Vector3.ProjectOnPlane(raw.transform.position-camera.transform.position,up);
                if(toward.sqrMagnitude>.001f)raw.transform.rotation=Quaternion.LookRotation(toward,up);
                var c=SlimeLibrary.ColorOf(WorldWeather.RunoffColor);
                c.a=.8f*WorldWeather.Shower;raw.color=c;
                raw.uvRect=new Rect(0,Mathf.Repeat(Time.time*1.65f,1),1,raw.rectTransform.sizeDelta.y*.39f);
            }
        }
        internal static void Reset(){
            falls.Clear();exposureAt=0;
            if(stream)Object.Destroy(stream);
            if(bead)Object.Destroy(bead);
            stream=bead=null;
        }
    }
}
