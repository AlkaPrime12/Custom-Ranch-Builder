using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Prism.Data.Native;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Element=Il2Cpp.SlimeAppearanceElement.ElementType;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Cache only visual sources. Never instantiate the donor actor or its gameplay modules.
    internal static class PlortEffects
    {
        private sealed class Parts
        {
            internal readonly List<ParticleSystem> Emitters=new();
            internal Mesh Ornament;
            internal Material Material;
        }
        private static readonly Dictionary<string,Parts> Sources=new();
        internal static void Clear()=>Sources.Clear();
        private static readonly string[] TintProperties={"_BaseColor","_Color","_TintColor","_GlowColor","_EmissiveColor","_EmissionColor","_TopColor","_MiddleColor","_BottomColor"};

        private static void Collect(Parts result,GameObject node)
        {
            if(node==null || result.Emitters.Count>=3)return;
            foreach(var fx in node.GetComponentsInChildren<ParticleSystem>(true))
            {
                if(fx==null || result.Emitters.Count>=3 || fx.GetComponent<Identifiable>()!=null)continue;
                var renderer=fx.GetComponent<ParticleSystemRenderer>();
                if(renderer==null || renderer.sharedMaterial==null || !renderer.enabled)continue;
                var name=fx.name.ToLowerInvariant();
                if(name.Contains("death") || name.Contains("splash") || name.Contains("eatfx") || name.Contains("hitfx"))continue;
                bool nested=false;
                foreach(var other in result.Emitters)if(other==fx || fx.transform.IsChildOf(other.transform)){nested=true;break;}
                if(!nested)result.Emitters.Add(fx);
            }
        }
        private static Parts Resolve(SlimeDefinition donor,string name)
        {
            if(Sources.TryGetValue(name,out var cached))return cached;
            var result=new Parts();
            var looks=donor.AppearancesDefault;
            if(looks!=null && looks.Length>0 && looks[0]?.Structures!=null)
                foreach(var structure in looks[0].Structures)
                {
                    var element=structure?.Element;
                    if(element?.Prefabs==null)continue;
                    string label=(element.name+" "+element.Name).ToLowerInvariant();
                    bool ornament=element.Type is Element.AURA or Element.ORBITAL or Element.CORE ||
                        name=="Flutter" && element.Type==Element.WINGS ||
                        name=="Crystal" && (label.Contains("spike") || label.Contains("shard") || label.Contains("crystal") && element.Type==Element.SURFACE || element.Type==Element.TOP);
                    foreach(var part in element.Prefabs)
                    {
                        if(part==null || part.LODIndex>0)continue;
                        Collect(result,part.gameObject);
                        if(!ornament || result.Ornament!=null)continue;
                        var mesh=part.GetComponentInChildren<MeshFilter>(true)?.sharedMesh ??
                            part.GetComponentInChildren<SkinnedMeshRenderer>(true)?.sharedMesh;
                        if(mesh==null || mesh.subMeshCount!=1 || mesh.bounds.size.sqrMagnitude<.0001f)continue;
                        var mat=structure.DefaultMaterials?.Length>0?structure.DefaultMaterials[0]:
                            part.GetComponentInChildren<Renderer>(true)?.sharedMaterial;
                        if(mat==null)continue;
                        result.Ornament=mesh;
                        result.Material=mat;
                    }
                }
            if(result.Emitters.Count==0)Collect(result,donor.prefab);
            if(result.Emitters.Count==0 && Enum.TryParse<PrismNativePlort>(name,out var plort))
                Collect(result,NativePlorts.Find(plort)?.prefab);
            Sources[name]=result;
            return result;
        }
        private static void Tint(Renderer renderer,Color color)
        {
            var mat=renderer.sharedMaterial;
            if(mat==null)return;
            var props=new MaterialPropertyBlock();
            renderer.GetPropertyBlock(props);
            foreach(string key in TintProperties)
            {
                if(!mat.HasProperty(key))continue;
                var source=mat.GetColor(key);
                var tint=color*Mathf.Max(1f,source.maxColorComponent);
                tint.a=source.a;
                props.SetColor(key,tint);
            }
            renderer.SetPropertyBlock(props);
        }
        internal static bool Attach(GameObject root,SlimeDefinition donor,SlimeDesign design)
        {
            if(donor==null)return false;
            var parts=Resolve(donor,design.Aura);
            var color=SlimeLibrary.ColorOf(design.AuraColor);
            int active=0;
            if(parts.Ornament!=null && parts.Material!=null)
            {
                var node=new GameObject("CRB."+design.Aura);
                node.transform.SetParent(root.transform,false);
                node.layer=root.layer;
                var mesh=parts.Ornament;
                float scale=.85f/Mathf.Max(.02f,Mathf.Max(mesh.bounds.size.x,Mathf.Max(mesh.bounds.size.y,mesh.bounds.size.z)));
                node.transform.localScale=Vector3.one*scale;
                node.transform.localPosition=-mesh.bounds.center*scale;
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=node.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.sharedMaterial=parts.Material;
                Tint(renderer,color);
                active++;
            }
            foreach(var source in parts.Emitters)
            {
                if(source==null)continue;
                var go=source.gameObject;
                if(go.GetComponentInChildren<Rigidbody>(true)!=null || go.GetComponentInChildren<Identifiable>(true)!=null)continue;
                // Keep the original renderer, flipbook, trails, curves, meshes and subemitters.
                var copy=Object.Instantiate(go,root.transform,false);
                copy.SetActive(false);
                copy.transform.localPosition=Vector3.zero;
                copy.transform.localScale=Vector3.one*.52f;
                foreach(var script in copy.GetComponentsInChildren<MonoBehaviour>(true))if(script!=null)Object.DestroyImmediate(script);
                foreach(var col in copy.GetComponentsInChildren<Collider>(true))if(col!=null)col.enabled=false;
                foreach(var b in copy.GetComponentsInChildren<Behaviour>(true))if(b!=null)b.enabled=false;
                foreach(var r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    if(r==null)continue;
                    if(r.TryCast<ParticleSystemRenderer>()==null){r.enabled=false;continue;}
                    r.gameObject.layer=root.layer;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    Tint(r,color);
                }
                foreach(var fx in copy.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if(fx==null)continue;
                    fx.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main=fx.main;
                    main.scalingMode=ParticleSystemScalingMode.Hierarchy;
                    main.maxParticles=Math.Min(32,main.maxParticles);
                    var start=main.startColor;
                    if(start.m_Mode==ParticleSystemGradientMode.Color)
                    {
                        var tint=color;
                        tint.a=start.m_ColorMax.a;
                        main.startColor=new ParticleSystem.MinMaxGradient(tint);
                    }
                    if(fx.gameObject==copy)
                    {
                        main.playOnAwake=true;
                        main.loop=true;
                    }
                }
                copy.SetActive(true);
                active++;
            }
            return active>0;
        }
    }
}
