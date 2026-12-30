using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        // Some characters use canvas art, others animate a hierarchy of SpriteRenderers.
        // Keep the native animation rig and present its parts in the masked call panel.
        static readonly List<(SpriteRenderer source,Image image)> speakerParts=new();
        static bool awaitingSpeaker;

        static void UpdateSpeaker(){
            if(awaitingSpeaker && !CallArt.Loading()){
                awaitingSpeaker=false;
                Render(Page.Missions);
                return;
            }
            foreach(var (source,image) in speakerParts){
                if(source==null || image==null)continue;
                var sprite=source.sprite;
                bool visible=source.gameObject.activeInHierarchy && source.enabled && sprite!=null;
                if(image.enabled!=visible)image.enabled=visible;
                if(!visible)continue;
                var rect=image.rectTransform;
                if(image.sprite!=sprite){
                    image.sprite=sprite;
                    var size=sprite.rect.size;
                    rect.sizeDelta=size/sprite.pixelsPerUnit;
                    rect.pivot=new(sprite.pivot.x/size.x,sprite.pivot.y/size.y);
                }
                image.color=source.color;
                rect.position=source.transform.position;
                rect.rotation=source.transform.rotation;
                var a=source.transform.lossyScale;
                var b=rect.parent.lossyScale;
                if(Mathf.Abs(b.x)>.00001f && Mathf.Abs(b.y)>.00001f)
                    rect.localScale=new((source.flipX?-a.x:a.x)/b.x,(source.flipY?-a.y:a.y)/b.y,1);
            }
        }

        static bool ShowSpeaker(RancherDefinition speaker,Image bg,int line){
            var art=speaker.DefaultArt;
            var poses=new List<RancherArt>();
            var pages=speaker._introCall?.pages;
            if(pages!=null)foreach(var page in pages){
                var speech=page?.TryCast<ConversationPageSpeech>();
                var pose=speech?._characterArt;
                if(pose!=null && speech._character!=null && speech._character.GetId()==speaker.GetId() && !poses.Contains(pose))poses.Add(pose);
            }
            if(poses.Count>0)art=poses[line%poses.Count];
            var nativePose=CallArt.Pose(speaker,line);
            if(nativePose!=null)art=nativePose;
            if(art==null)return false;
            var frame=new GameObject("CRB.Rancher").AddComponent<RectTransform>();
            frame.SetParent(bg.transform,false);
            frame.sizeDelta=bg.rectTransform.rect.size;
            GameObject model=null;
            var providers=new List<RancherArtAssetProvider>();
            var loaded=CallArt.Source();
            if(loaded!=null)providers.Add(loaded);
            foreach(var foundProvider in Resources.FindObjectsOfTypeAll<RancherArtAssetProvider>())
                if(foundProvider!=null && foundProvider!=loaded)providers.Add(foundProvider);
            foreach(var provider in providers){
                if(!provider)continue;
                try{
                    if(art.CanInstantiate(provider))model=art.CreateGameObject(null,provider,frame);
                    if(model==null && art._settings!=null){
                        var native=provider.GetSpriteAsset(art._settings);
                        if(native!=null)model=Object.Instantiate(native,frame,false);
                    }
                    if(model==null && speaker.HasDefaultDisplayObject(provider)){
                        var setup=speaker.GetDefaultDisplaySetup(provider);
                        if(setup.IsValid)model=setup.CreateGameObject(frame);
                    }
                    if(model!=null)break;
                }catch(Exception ex){ModEntry.LogErrorOnce("Intercom.Provider",ex);}
            }
            if(model==null){
                var prefab=art._settings?.SpriteAsset??speaker.DefaultArt?._settings?.SpriteAsset;
                if(prefab==null){Object.Destroy(frame.gameObject);return false;}
                model=Object.Instantiate(prefab,frame,false);
            }
            model.SetActive(true);
            foreach(var animator in model.GetComponentsInChildren<Animator>(true)){
                if(art.AnimatorController!=null && (nativePose!=null || !animator.runtimeAnimatorController))animator.runtimeAnimatorController=art.AnimatorController;
                animator.enabled=true;
                animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                animator.updateMode=AnimatorUpdateMode.UnscaledTime;
                if(!animator.runtimeAnimatorController || !animator.gameObject.activeInHierarchy)continue;
                var triggers=animator.parameters.Where(a=>a.type==AnimatorControllerParameterType.Trigger &&
                    !System.Text.RegularExpressions.Regex.IsMatch(a.name,"exit|close|hide|endcall|outro",System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToArray();
                var trigger=triggers.FirstOrDefault(a=>a.nameHash==art.AnimationTrigger);
                if(triggers.Length>0){
                    if(trigger==null || (nativePose==null && poses.Count<2 && line>0))trigger=triggers[line%triggers.Length];
                    animator.SetTrigger(trigger.nameHash);
                }
                animator.Update(.035f);
            }
            var sprites=model.GetComponentsInChildren<SpriteRenderer>(true);
            foreach(var source in sprites.OrderBy(s=>s.sortingOrder)){
                source.forceRenderingOff=true;
                var part=new GameObject("CRB.Part").AddComponent<RectTransform>();
                part.SetParent(frame,false);
                var image=part.gameObject.AddComponent<Image>();
                image.useSpriteMesh=true;
                image.raycastTarget=false;
                speakerParts.Add((source,image));
            }
            UpdateSpeaker();
            bool found=false;
            Bounds bounds=default;
            var corners=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            foreach(var graphic in frame.GetComponentsInChildren<Graphic>(true)){
                graphic.raycastTarget=false;
                if(!graphic.isActiveAndEnabled)continue;
                graphic.gameObject.layer=bg.gameObject.layer;
                var rect=graphic.rectTransform;
                if(rect.rect.width<=0 || rect.rect.height<=0)continue;
                rect.GetWorldCorners(corners);
                for(int k=0;k<4;k++){
                    var point=frame.InverseTransformPoint(corners[k]);
                    if(!found){bounds=new Bounds(point,Vector3.zero);found=true;}
                    else bounds.Encapsulate(point);
                }
            }
            if(!found || bounds.size.x<=0 || bounds.size.y<=0){
                Object.Destroy(frame.gameObject);speakerParts.Clear();return false;
            }
            var panel=bg.rectTransform.rect;
            float fit=Mathf.Min(panel.width*.95f/bounds.size.x,panel.height*.98f/bounds.size.y);
            bool portrait=speaker.name.Contains("viktor",StringComparison.OrdinalIgnoreCase);
            if(portrait)fit=Mathf.Min(panel.width*.93f/bounds.size.x,panel.height*1.35f/bounds.size.y);
            frame.localScale=Vector3.one*fit;
            frame.localPosition=-bounds.center*fit+(portrait?Vector3.up:Vector3.down)*(panel.height-bounds.size.y*fit)*.5f;
            return true;
        }
    }
}
