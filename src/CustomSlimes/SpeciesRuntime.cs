using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Prism.Creators;
using Starlight.Prism.Creators.Actions;
using Starlight.Prism.Data.Native;
using Starlight.Utils;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class SpeciesRuntime
    {
        private static UnityEngine.Localization.LocalizedString Translate(string value,string key)
        {
            var result=LanguageEUtil.AddTranslation(value,key,"Actor");
            try { LanguageEUtil.SetTranslation(value,key,"Actor"); }
            catch(Exception ex){ModEntry.LogErrorOnce("Species.Translation",ex);}
            return result;
        }
        internal static PediaInfo Page(string key,SlimeDesign d)
        {
            var sections=new List<PediaSection>();
            void Section(PediaSectionKind kind,string body)
            {
                if(!string.IsNullOrWhiteSpace(body))
                    sections.Add(new(kind,Translate(body,"crb."+key+"."+kind)));
            }
            Section(PediaSectionKind.Slimeology,d.Slimeology);
            Section(PediaSectionKind.RancherRisks,d.Risks);
            Section(PediaSectionKind.Plortonomics,d.Plortonomics);
            if(sections.Count==0 && d.Summary.Length==0)return new();
            return new PediaInfo {
                Description=Translate(d.Summary.Length==0?d.Name:d.Summary,"crb."+key+".summary"),
                Sections=sections
            };
        }

        internal static IdentifiableType Plort(string key,SlimeDesign d,Guid id)
        {
            var request=Activator.CreateInstance<PlortRequest>() with {
                Name=key,Edible=true,Base=Enum.Parse<PrismNativePlort>(d.Plort),
                DisplayName=LanguageEUtil.AddTranslation(d.PlortName.Length>0?d.PlortName:d.Name+" Plort","crb."+key+".plort","Actor"),
                Color=SlimeLibrary.ColorOf(d.PlortColor),
                Pedia=d.Plortonomics.Length==0?null:new PediaInfo {
                    Description=LanguageEUtil.AddTranslation(d.Plortonomics,"crb."+key+".product","Actor")},
                Actions=new ItemActions { CustomSpawnAction=spawn=>{
                    if(SlimeLibrary.Designs.TryGetValue(id,out var active) && active.Aura!="None")Aura(spawn.Item,active);
                } }
            };
            return PrismPlortCreatorV02.Create(request)?.Type ?? throw new InvalidOperationException("Prism could not register plort "+key);
        }

        private static void Halo(GameObject root,SlimeDesign design)
        {
            var donor=NativeSlimes.Find(Enum.Parse<PrismNativeBaseSlime>(design.Aura));
            var glow=donor?.RadiantBase??NativeSlimes.Find(PrismNativeBaseSlime.Pink)?.RadiantBase;
            if(glow?.Structures==null)return;
            foreach(var piece in glow.Structures)
            {
                if(piece?.Element==null || !piece.Element.name.Contains("RadiantSphereLight",StringComparison.Ordinal) ||
                   piece.Element.Prefabs==null || piece.DefaultMaterials==null || piece.DefaultMaterials.Length==0)continue;
                var mat=piece.DefaultMaterials[0];
                if(mat==null || !mat.HasProperty("_Color"))continue;
                foreach(var obj in piece.Element.Prefabs)
                {
                    var mesh=obj?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
                    if(mesh==null || mesh.bounds.size.x<.001f)continue;
                    var sphere=new GameObject("Glow");
                    sphere.layer=root.layer;
                    sphere.transform.SetParent(root.transform,false);
                    sphere.transform.localScale=Vector3.one*(.85f/mesh.bounds.size.x);
                    sphere.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=sphere.AddComponent<MeshRenderer>();
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.sharedMaterial=mat;
                    var props=new MaterialPropertyBlock();
                    var color=SlimeLibrary.ColorOf(design.AuraColor);
                    color.a=mat.GetColor("_Color").a;
                    props.SetColor("_Color",color);renderer.SetPropertyBlock(props);
                    return;
                }
            }
        }
        private static void Aura(GameObject item,SlimeDesign d)
        {
            if(item==null || item.transform.Find("CRB.Aura")!=null)return;
            GameObject root=null;
            try
            {
                root=new GameObject("CRB.Aura");
                root.SetActive(false);
                root.transform.SetParent(item.transform,false);
                root.layer=item.layer;
                var donor=NativeSlimes.Find(Enum.Parse<PrismNativeBaseSlime>(d.Aura));
                if(!PlortEffects.Attach(root,donor,d))
                {
                    ModEntry.LogInfo($"[Prism] {d.Aura}: sin efectos compatibles, usando halo nativo.");
                    Halo(root,d);
                }
                root.SetActive(true);
            }
            catch(Exception ex){if(root!=null)UnityEngine.Object.Destroy(root);ModEntry.LogErrorOnce("Plort.Aura",ex);}
        }

        // Spawn hooks can run before the model, face renderer and radiant appearance are bound.
        private sealed class Check
        {
            internal GameObject Actor;
            internal int Frame, Attempts;
            internal bool FromSpawner, Bound;
            internal Animator Waking;
            internal AnimatorCullingMode OriginalMode;
            internal void Restore(){
                if(Waking!=null)Waking.cullingMode=OriginalMode;
                Waking=null;
            }
        }
        private static readonly List<Check> Pending=new();
        internal static bool NeedsRepair(GameObject obj)
        {
            var app=obj.GetComponentInChildren<SlimeAppearanceApplicator>(true);
            if(app==null)return false;
            var anim=app._animator??obj.transform.GetObjectRecursively<Animator>("Appearance");
            return !app._isInitialized || anim==null || !anim.enabled || !anim.isInitialized ||
                anim.runtimeAnimatorController==null || anim.speed==0f || app._faceRenderers==null || app._faceRenderers.Count==0;
        }
        internal static void Schedule(GameObject obj,bool spawner=false)
        {
            if(obj==null)return;
            var check=Pending.Find(p=>p.Actor==obj);
            if(check!=null && (!spawner || check.FromSpawner))return;
            if(check==null){
                check=new Check{Actor=obj,Frame=Time.frameCount+2};
                Pending.Add(check);
            }
            if(!spawner)return;
            check.FromSpawner=true;
            check.Frame=Time.frameCount+1;
            if(obj.activeInHierarchy)try{Bind(check);}
            catch(Exception e){ModEntry.LogErrorOnce("Spawner.Animation.Init",e);}
        }
        internal static void Clear(){foreach(var check in Pending)check.Restore();Pending.Clear();PlortEffects.Clear();}
        private static bool Bind(Check check)
        {
            var go=check.Actor;
            if(!go.activeInHierarchy)return false;
            var app=go.GetComponentInChildren<SlimeAppearanceApplicator>(true);
            if(app==null || app.SlimeDefinition==null)return false;
            if(!app._isInitialized)app.Initialize();
            SlimeWardrobe.Dress(go,app.SlimeDefinition);
            var face=go.GetComponentInChildren<SlimeFaceAnimator>(true);
            var anim=app._animator??go.transform.GetObjectRecursively<Animator>("Appearance");
            bool missing=app._faceRenderers==null || app._faceRenderers.Count==0;
            if((!check.Bound && (check.FromSpawner || missing)) || (missing && check.Attempts==3))
            {
                if(missing && check.Attempts==3)app.Initialize(true);
                var appearance=app.Appearance;
                if(appearance==null)
                {
                    var options=app.SlimeDefinition.AppearancesDefault;
                    if(options==null || options.Length==0 || options[0]==null)return false;
                    appearance=options[0];
                }
                // Preserve radiant forms. Starlight's RotateSlimeActorAppearance cycles back to default.
                app.Appearance=appearance;
                app.ApplyAppearance();
                app.HandleChosenAppearanceChanged(app.SlimeDefinition,appearance);
                anim=app._animator??anim;
            }
            if(anim==null || !anim.gameObject.activeInHierarchy)return false;
            if(anim.runtimeAnimatorController==null && check.FromSpawner){
                var source=app.SlimeDefinition.prefab?.GetComponentInChildren<SlimeAppearanceApplicator>(true);
                var controller=source?._animator?.runtimeAnimatorController;
                if(controller!=null){anim.runtimeAnimatorController=controller;check.Bound=false;}
            }
            if(anim.runtimeAnimatorController==null)return false;
            if(check.FromSpawner && check.Waking!=anim){
                check.Restore();
                check.Waking=anim;
                check.OriginalMode=anim.cullingMode;
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                check.Bound=false;
            }
            if(check.FromSpawner && anim.cullingMode!=AnimatorCullingMode.AlwaysAnimate)
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            if(!anim.enabled){anim.enabled=true;check.Bound=false;}
            if(anim.speed==0f)anim.speed=1f;
            if(!anim.isInitialized || !check.Bound && (check.FromSpawner || missing))
            {
                anim.Rebind();
                anim.Update(0f);
            }
            if(face!=null && (!check.Bound || missing || face._animatorCulled))
            {
                if(face.AppearanceApplicator!=app)face.AppearanceApplicator=app;
                if(!face.enabled)face.enabled=true;
                if(face.states==null || face.states.Length==0)face.InitStates();
                face.SetAnimatorCulled(false);
                face.UpdateInstanceManually();
                app.SetExpression(app.SlimeExpression);
            }
            check.Bound=true;
            return anim.isInitialized && app._faceRenderers!=null && app._faceRenderers.Count>0;
        }
        internal static void Tick()
        {
            if(Pending.Count==0 || Time.timeScale==0)return;
            int budget=2,frame=Time.frameCount;
            for(int i=Pending.Count-1;i>=0 && budget>0;i--)
            {
                var p=Pending[i];
                if(p.Frame>frame)continue;
                if(p.Actor==null){Pending.RemoveAt(i);continue;}
                budget--;
                bool ready=false;
                try{ready=Bind(p);}
                catch(Exception ex){ModEntry.LogErrorOnce("Slimes.Animation",ex);}
                p.Attempts++;
                if((ready && p.Attempts>=(p.FromSpawner?8:3)) || p.Attempts>=(p.FromSpawner?18:6))
                {
                    if(!ready && (p.FromSpawner || ModDiagnostics.Enabled) && p.Actor!=null && p.Actor.activeInHierarchy)
                        ModEntry.LogInfo($"[Prism] Apariencia sin confirmar: {p.Actor.name}");
                    p.Restore();
                    Pending.RemoveAt(i);
                }
                else p.Frame=frame+(p.FromSpawner?Math.Min(32,1<<Math.Min(5,p.Attempts-1)):4*p.Attempts);
            }
        }
    }
}
