using System;
using System.Collections.Generic;
using Il2CppMonomiPark.SlimeRancher.VFX.Weather;
using UnityEngine;
using UnityEngine.VFX;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Only temporary rain dressing participates. Do not tint ponds, permanent puddles or the ocean.
    internal static class WeatherColors
    {
        const string TintGraph="Shader Graphs/RainWeatherPuddleSG";
        static VisualEffect drops;
        static int parameter;
        static Vector4 original;
        static bool vector3;
        static int puddle=-1;
        static Shader graph;
        static readonly Dictionary<int,(Renderer Renderer,Material Original,Material Tinted)> patches=new();
        static readonly Dictionary<int,(Material Original,Material Tinted)> materials=new();
        static readonly Queue<WeatherSetDressing> pending=new();

        static Color Linear(int rgb)=>((Color)new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255)).linear;

        internal static void Apply(RainVFXControl rain,int rgb,int water){
            if(water>=0 && puddle!=water){
                puddle=water;
                // Already active objects won't receive another OnEnable until the next shower.
                foreach(var item in Object.FindObjectsOfType<WeatherSetDressing>())pending.Enqueue(item);
            }
            if(rgb<0)return;
            var fx=rain?.rainVFX?.particleSpawner?.vfx;
            if(fx==null)return;
            if(drops!=fx){
                RestoreDrops();
                // Exposed parameter on Rain_SDFCollision. Use integer IDs for IL2CPP interop.
                parameter=Shader.PropertyToID("Color");
                vector3=!fx.HasVector4(parameter);
                if(vector3&&!fx.HasVector3(parameter))return;
                original=vector3?(Vector4)fx.GetVector3(parameter):fx.GetVector4(parameter);
                drops=fx;
            }
            var c=Linear(rgb);
            if(vector3)fx.SetVector3(parameter,new Vector3(c.r,c.g,c.b));
            else fx.SetVector4(parameter,new Vector4(c.r,c.g,c.b,original.w));
        }

        internal static void Drain(){
            for(int i=0;i<16&&pending.Count!=0;i++)Dressing(pending.Dequeue());
        }

        public static void Dressing(WeatherSetDressing __instance){
            if(puddle<0 || __instance==null)return;
            try{
                int id=__instance.GetInstanceID();
                if(patches.TryGetValue(id,out var old)&&old.Renderer!=null)return;
                string name=__instance.name;
                if(name!="CRB.RainPatch"&&!name.StartsWith("Weather_Rain_Puddle_",StringComparison.Ordinal))return;
                var r=__instance.GetComponent<MeshRenderer>();
                var mat=r?.sharedMaterial;
                if(mat==null||mat.shader==null||mat.name.Contains("Permanent",StringComparison.OrdinalIgnoreCase))return;
                if(mat.shader.name is not ("NewRainPuddle" or TintGraph))return;
                // A CRB patch can be cloned from a native renderer after it was tinted.
                foreach(var pair in materials.Values)
                    if(mat==pair.Tinted){patches[id]=(r,pair.Original,mat);return;}
                if(!materials.TryGetValue(mat.GetInstanceID(),out var swap)){
                    if(!mat.HasProperty("_WaterTint")&&graph==null){
                        graph=Shader.Find(TintGraph);
                        if(graph==null)foreach(var s in Resources.FindObjectsOfTypeAll<Shader>())
                            if(s!=null&&s.name==TintGraph){graph=s;break;}
                        if(graph==null)return;
                    }
                    var copy=new Material(mat);
                    if(!copy.HasProperty("_WaterTint"))copy.shader=graph;
                    var c=Linear(puddle);
                    copy.SetColor("_WaterTint",c);
                    copy.SetColor("_DampnessTint",new Color(c.r*.22f,c.g*.22f,c.b*.22f,1));
                    swap=(mat,copy);
                    materials.Add(mat.GetInstanceID(),swap);
                }
                patches[id]=(r,mat,swap.Tinted);
                r.sharedMaterial=swap.Tinted;
            }catch(Exception e){ModEntry.LogErrorOnce("Weather.Puddle",e);}
        }
        static void RestoreDrops(){
            if(drops!=null){
                if(vector3)drops.SetVector3(parameter,(Vector3)original);
                else drops.SetVector4(parameter,original);
            }
            drops=null;
        }
        internal static void Clear(){
            puddle=-1;
            pending.Clear();
            try{RestoreDrops();}catch(Exception e){drops=null;ModEntry.LogErrorOnce("Weather.Drops",e);}
            foreach(var (r,source,copy) in patches.Values)
                if(r!=null&&r.sharedMaterial==copy)r.sharedMaterial=source;
            patches.Clear();
            foreach(var pair in materials.Values)if(pair.Tinted!=null)Object.Destroy(pair.Tinted);
            materials.Clear();
            graph=null;
        }
    }
}
