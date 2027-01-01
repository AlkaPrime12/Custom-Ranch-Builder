using System;
using System.Collections.Generic;
using Il2CppMonomiPark.SlimeRancher.Prestige;
using Il2CppMonomiPark.SlimeRancher.Ranch;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    // The local station uses the installed game's renderers, without copying story,
    // storage, IDs, persistent UnityEvents or save handlers from the Conservatory.
    internal static class MissionStations
    {
        static GameObject comm,refinery;
        static Sprite available,alert,unavailable;
        static GameObject nativeHint;
        static Il2CppMonomiPark.SlimeRancher.Input.InputEvent use;
        internal static bool UsingButton(){
            if(InputHelper.GetKey(KeyCode.F))return true;
            try{return use!=null && use.PollValue!=null && use.PollValue.Invoke()>.5f;}
            catch{use=null;return false;}
        }
        internal static AreaZoneSaveEntry NearZone {get;private set;}
        internal static bool AtReceiver {get;private set;}
        static float retry;
        internal static string Near {get;private set;}
        internal static string Prompt {get;private set;}
        static readonly Dictionary<(string,string),Station> live=new();
        static readonly HashSet<(string,string)> keep=new();
        static readonly List<(string,string)> drop=new();
        internal static Vector3 At(AreaZoneSaveEntry z,WorldStation s)=>
            new(z.Origin[0]+s.X,z.Origin[1]+s.Y,z.Origin[2]+s.Z);
        internal static bool InRange(AreaZoneSaveEntry z,string id,Vector3 p){
            if(id==null)return true; // Legacy letters
            var s=z.Story?.Stations.Find(i=>i.Id==id);
            return s!=null && (At(z,s)+Vector3.up-p).sqrMagnitude<Mathf.Pow(4f+3.4f*s.Scale,2);
        }
        static bool Usable(Vector3 v)=>float.IsFinite(v.sqrMagnitude);
        internal static void ReleaseShell(GameObject shell){
            if(!shell)return;
            foreach(var filter in shell.GetComponentsInChildren<MeshFilter>(true)){
                var mesh=filter.sharedMesh;
                if(mesh && mesh.name=="CRB.BakedShell")Object.Destroy(mesh);
            }
            Object.Destroy(shell);
        }
        internal static GameObject Visual(Transform source,bool treasure=false)=>VisualExcept(source,treasure,null);
        internal static GameObject VisualExcept(Transform source,bool treasure,Transform skip){
            var b=source.lossyScale;
            if(!Usable(b) || Mathf.Abs(b.x)<.0001f || Mathf.Abs(b.y)<.0001f || Mathf.Abs(b.z)<.0001f)return null;
            var result=new GameObject("CRB.Visual."+source.name);
            result.SetActive(false);
            Object.DontDestroyOnLoad(result);
            int count=0;
            foreach(var r in source.GetComponentsInChildren<Renderer>(true)){
                if(skip && r.transform.IsChildOf(skip))continue;
                if(!treasure && !r.enabled)continue;
                var skin=treasure?r.TryCast<SkinnedMeshRenderer>():null;
                var mesh=skin!=null?skin.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
                if(mesh==null || mesh.vertexCount==0 || r.sharedMaterial==null)continue;
                if(treasure && (r.name.Contains("shadow",StringComparison.OrdinalIgnoreCase) ||
                    r.name.Contains("FX",StringComparison.OrdinalIgnoreCase)))continue;
                // Inactive animation and FX children may have zero scale or invalid bounds.
                var a=r.transform.lossyScale;
                var scale=new Vector3(a.x/b.x,a.y/b.y,a.z/b.z);
                var pos=source.InverseTransformPoint(r.transform.position);
                if(!Usable(pos) || !Usable(scale) || scale.sqrMagnitude<1e-9f || !Usable(mesh.bounds.size))continue;
                var part=new GameObject("CRB.Shell");
                part.transform.SetParent(result.transform,false);
                part.transform.localPosition=pos;
                part.transform.localRotation=Quaternion.Inverse(source.rotation)*r.transform.rotation;
                part.transform.localScale=scale;
                if(skin!=null){
                    var baked=new Mesh{name="CRB.BakedShell"};
                    try{
                        skin.BakeMesh(baked);
                        baked.RecalculateBounds();
                        if(baked.vertexCount>0 && baked.bounds.size.sqrMagnitude>.001f)mesh=baked;
                        else Object.Destroy(baked);
                    }catch{Object.Destroy(baked);}
                }
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                part.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
                count++;
            }
            // Preserve the position of the native panel even when the mesh origin
            // is offset. Place scales these anchors with the shell.
            void Anchor(RectTransform sourceRect,string name){
                if(sourceRect==null)return;
                var anchor=new GameObject(name).transform;
                anchor.SetParent(result.transform,false);
                anchor.localPosition=source.InverseTransformPoint(sourceRect.TransformPoint(sourceRect.rect.center));
                anchor.localRotation=Quaternion.Inverse(source.rotation)*sourceRect.rotation;
                var size=sourceRect.rect.size;
                anchor.localScale=new(Math.Abs(size.x*sourceRect.lossyScale.x/b.x),Math.Abs(size.y*sourceRect.lossyScale.y/b.y),1);
            }
            var station=source.GetComponentInChildren<CommStation>(true);
            if(station!=null)Anchor(station._screenImageObject?.rectTransform,"CRB.Signal");
            if(count!=0)return result;
            Object.Destroy(result);return null;
        }
        // Keep only the shell and the position of the game's collection trigger.
        // A live SiloCatcher would put mission items into the ranch inventory.
        static GameObject FindRefinery(){
            foreach(var catcher in Resources.FindObjectsOfTypeAll<Il2Cpp.SiloCatcher>()){
                if(!catcher || catcher.Type!=Il2Cpp.SiloCatcherType.REFINERY)continue;
                var gadget=catcher.GetComponentInParent<Il2CppMonomiPark.SlimeRancher.World.Gadget>(true);
                Transform source=gadget ? gadget.transform : null;
                if(!source){
                    var t=catcher.transform;
                    for(int i=0;i<5 && t;i++,t=t.parent){
                        if(t.name.Contains("refiner",StringComparison.OrdinalIgnoreCase) &&
                            t.GetComponentsInChildren<MeshRenderer>(true).Length is >0 and <80)source=t;
                    }
                }
                if(!source || source.GetComponentInChildren<CommStation>(true))continue;
                var shell=Visual(source);
                if(!shell)continue;
                var point=catcher.transform.position;
                if(catcher.GetComponent<SphereCollider>() is {} sphere)point=catcher.transform.TransformPoint(sphere.center);
                else if(catcher.GetComponent<BoxCollider>() is {} box)point=catcher.transform.TransformPoint(box.center);
                var port=new GameObject("CRB.Port").transform;
                port.SetParent(shell.transform,false);
                port.localPosition=source.InverseTransformPoint(point);
                return shell;
            }
            return null;
        }

        internal static bool CanReceive(AreaZoneSaveEntry z,string station,int step) =>
            z!=null && z.Step==step && z.Accepted && z.Pending is { } mission &&
            mission.StationId==station && mission.Needs.Length>0 && MissionRegions.Enough(mission);

        static void Discover(){
            if((comm!=null && available!=null && refinery!=null) || Time.unscaledTime<retry)return;
            retry=Time.unscaledTime+15;
            if(!refinery){
                try{refinery=FindRefinery();}
                catch(Exception e){ModEntry.LogErrorOnce("Intercom.Refinery",e);}
            }
            // Transform.Find also resolves inactive sectors. Never force a sector
            // to load or activate the original intercom.
            for(int i=0;i<SceneManager.sceneCount;i++){
                var scene=SceneManager.GetSceneAt(i);
                if(!scene.isLoaded || !scene.name.Contains("Conservatory",StringComparison.OrdinalIgnoreCase))continue;
                foreach(var root in scene.GetRootGameObjects()){
                    if(root==null)continue;
                    var sector=root.transform.Find("cellConservatory/Sector");
                    if(sector==null && root.name=="cellConservatory")sector=root.transform.Find("Sector");
                    if(sector==null)continue;
                    var radio=sector.Find("Upgrades/techCommStation");
                    if(radio!=null && comm==null)comm=Visual(radio);
                }
            }
            if(available==null || comm==null)foreach(var c in Resources.FindObjectsOfTypeAll<CommStation>()){
                if(c==null)continue;
                available=c._availableSprite;alert=c._alertSprite;unavailable=c._unavailableSprite;
                var activator=c._uiActivatorObject;
                if(activator!=null){
                    nativeHint=activator.defaultInteractionPrompt;
                    use=activator.interactionInput;
                }
                if(comm!=null)break;
                var root=c.transform;
                for(var t=root;t!=null;t=t.parent)if(t.name.StartsWith("techCommStation",StringComparison.OrdinalIgnoreCase)){root=t;break;}
                comm=Visual(root);if(comm!=null)break;
            }

        }

        internal static GameObject Place(GameObject source,Transform parent,Vector3 local,float height){
            GameObject obj;
            if(source!=null){
                obj=Object.Instantiate(source,parent,false);
                obj.SetActive(true);
                var renderers=obj.GetComponentsInChildren<MeshRenderer>();
                if(renderers.Length>0){
                    var bounds=renderers[0].bounds;
                    foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                    float scale=height/Mathf.Max(.1f,bounds.size.y);
                    obj.transform.localScale=Vector3.one*scale;
                    obj.transform.localPosition=local-obj.transform.InverseTransformDirection(bounds.center-obj.transform.position-Vector3.up*bounds.extents.y)*scale;
                    return obj;
                }
                Object.Destroy(obj);
            }
            obj=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            obj.GetComponent<Collider>().enabled=false;
            obj.transform.SetParent(parent,false);
            obj.transform.localScale=new Vector3(.85f,height*.5f,.85f);
            obj.transform.localPosition=local+Vector3.up*(height*.5f);
            return obj;
        }
        sealed class Station
        {
            internal GameObject root,receiver,display,useHint,mailbox;
            internal bool HasMailbox=>mailbox!=null && accepting;
            bool accepting;
            internal bool hasRefinery;
            Transform signal;
            WorldMission shown;
            string lastDisplay;
            internal Vector3 Button(bool intake)=>root.transform.TransformPoint(intake?new Vector3(2.9f,.38f,1.23f):new Vector3(0,1.02f,.63f));
            internal void Show(AreaZoneSaveEntry z){
                var m=z.Pending?.StationId==definition.Id?z.Pending:null;
                int choice=z.ForStation(definition.Id);
                var state=HasMailbox.ToString()+choice.ToString()+":"+z.Step+(z.Accepted?"A":"B")+string.Join(",",z.Delivered);
                if(display!=null && OceanWorlds.PlayerPosition is Vector3 eye){
                    var screen=display.transform.Find("CRB.Delivery");
                    if(screen!=null)screen.localRotation=Quaternion.Euler(0,root.transform.InverseTransformPoint(eye).z>screen.localPosition.z?180:0,0);
                }
                if(shown==m && lastDisplay==state && display!=null)return;
                if(display!=null)Object.Destroy(display);
                display=new GameObject("CRB.Signals");
                display.transform.SetParent(root.transform,false);
                shown=m;lastDisplay=state;
                if(m!=null)CallArt.Warm(m);
                RanchScreen.StationDisplay(display.transform,z,m,choice<0?unavailable:z.Active(choice)?available:alert,signal,receiver.transform);
            }
            internal void Hint(bool show,bool intake){
                if(!show){if(useHint!=null && useHint.activeSelf)useHint.SetActive(false);return;}
                if(useHint==null && nativeHint!=null){
                    try{useHint=Object.Instantiate(nativeHint,root.transform,false);}
                    catch(Exception e){ModEntry.LogErrorOnce("Intercom.Prompt",e);}
                }
                if(useHint==null)useHint=RanchScreen.UseHint(root.transform);
                useHint.SetActive(true);
                useHint.transform.position=Button(intake)+Vector3.up*.15f;
                var cam=ModEntry.GetMainCamera();
                if(cam!=null)useHint.transform.rotation=cam.transform.rotation;
            }
            internal WorldStation definition;
            internal bool hasComm;
            internal int builtFrame;
            ResourceDepositor input;
            Il2Cpp.IdentifiableTypeGroupRuntimeObject allowed;
            AreaZoneSaveEntry bound;
            int step;
            readonly Dictionary<string,int> pending=new();
            float pendingUntil;
            bool client;
            string counts;
            internal void Build(AreaZoneSaveEntry z,WorldStation s){
                definition=s;hasComm=comm!=null;hasRefinery=refinery!=null;
                builtFrame=Time.frameCount;
                root=new GameObject("CRB.Intercom."+s.Id);
                root.transform.position=At(z,s);
                signal=Place(comm,root.transform,Vector3.zero,2.6f).transform.Find("CRB.Signal");
                mailbox=new GameObject("CRB.StoryMailbox");
                mailbox.transform.SetParent(root.transform,false);
                void Part(Vector3 pos,Vector3 size,Color color){
                    var part=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    part.GetComponent<Collider>().enabled=false;
                    part.transform.SetParent(mailbox.transform,false);
                    part.transform.localPosition=pos;
                    part.transform.localScale=size;
                    var paint=new MaterialPropertyBlock();
                    paint.SetColor("_Color",color);paint.SetColor("_BaseColor",color);
                    part.GetComponent<Renderer>().SetPropertyBlock(paint);
                }
                var mouth=new Vector3(2.9f,1.15f,1.07f);
                if(refinery){
                    var shell=Place(refinery,mailbox.transform,new(2.9f,0,.37f),2.1f);
                    var port=shell.transform.Find("CRB.Port");
                    if(port){
                        var local=mailbox.transform.InverseTransformPoint(port.position);
                        var direction=new Vector3(local.x-2.9f,0,local.z-.37f);
                        if(Usable(local) && direction.sqrMagnitude>.01f && direction.sqrMagnitude<4f &&
                           local.y>.25f && local.y<2.2f){
                            var turn=Quaternion.FromToRotation(direction.normalized,Vector3.forward);
                            var pivot=new Vector3(2.9f,0,.37f);
                            shell.transform.localPosition=pivot+turn*(shell.transform.localPosition-pivot);
                            shell.transform.localRotation=turn*shell.transform.localRotation;
                            mouth=pivot+turn*(local-pivot);
                        }
                    }
                }
                else{
                    Part(new(2.9f,.84f,.37f),new(1.65f,1.68f,1.18f),new(.04f,.28f,.32f));
                    Part(new(2.9f,1.76f,.37f),new(1.74f,.19f,1.29f),new(.96f,.62f,.21f));
                    void Ring(float diameter,float depth,Color color){
                        var disc=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        disc.GetComponent<Collider>().enabled=false;
                        disc.transform.SetParent(mailbox.transform,false);
                        disc.transform.localPosition=mouth+Vector3.forward*depth;
                        disc.transform.localRotation=Quaternion.Euler(90,0,0);
                        disc.transform.localScale=new(diameter,.055f,diameter);
                        var block=new MaterialPropertyBlock();
                        block.SetColor("_Color",color);block.SetColor("_BaseColor",color);
                        disc.GetComponent<Renderer>().SetPropertyBlock(block);
                    }
                    Ring(1.27f,-.08f,new(.96f,.62f,.21f));
                    Ring(1.10f,-.04f,new(.13f,.92f,.89f));
                    Ring(.91f,0,new(.015f,.04f,.11f));
                }
                root.transform.rotation=Quaternion.Euler(0,s.Yaw,0);
                root.transform.localScale=Vector3.one*s.Scale;
                receiver=new GameObject("CRB.Intake");receiver.SetActive(false);
                receiver.transform.SetParent(root.transform,false);
                receiver.transform.localPosition=mouth;
                var trigger=receiver.AddComponent<SphereCollider>();
                trigger.radius=.75f;trigger.isTrigger=true;
            }
            internal void Bind(AreaZoneSaveEntry z){
                bool guest=Multiplayer.IsActive && Multiplayer.IsClient;
                bool accept=guest==ModDataManager.IsGuest && CanReceive(z,definition.Id,z.Step);
                accepting=accept;
                if(guest && (OceanWorlds.PlayerPosition is not Vector3 p || (At(z,definition)-p).sqrMagnitude>30*30))accept=false;
                if(!accept){
                    if(receiver.activeSelf)receiver.SetActive(false);
                    bound=null;pending.Clear();return;
                }
                var progress=string.Join(",",z.Delivered);
                bool expired=pending.Count>0 && Time.unscaledTime>=pendingUntil;
                if(bound==z && step==z.Step && counts==progress && client==guest && !expired &&
                    (receiver.activeSelf || pending.Count>0 || z.CanSubmit()))return;
                if(expired || bound==null || step!=z.Step || client!=guest)pending.Clear();
                counts=progress;client=guest;
                receiver.SetActive(false);
                if(input==null){
                    input=receiver.AddComponent<ResourceDepositor>();
                    input._onResourceDeposited=new UnityEvent<Il2Cpp.IdentifiableType>();
                    input._onResourceRejected=new UnityEvent<Il2Cpp.IdentifiableType>();
                    input._accelerationInput=Il2Cpp.VacAccelerationHelper.CreateInput();
                    foreach(var donor in Resources.FindObjectsOfTypeAll<ResourceDepositor>())
                        if(donor!=null && donor!=input && donor._resourceDepositedFX!=null){
                            input._resourceDepositedFX=donor._resourceDepositedFX;break;
                        }
                    input._onResourceDeposited.AddListener((UnityAction<Il2Cpp.IdentifiableType>)(Action<Il2Cpp.IdentifiableType>)Received);
                }
                bound=z;step=z.Step;
                allowed=Il2Cpp.IdentifiableTypeGroupRuntimeObject.MakeDynamic();
                input.SetSingleAllowedTypeGroups(allowed);
                receiver.SetActive(Refresh());
            }
            bool Refresh(){
                allowed.ClearMembers();
                if(!CanReceive(bound,definition.Id,step))return false;
                bool any=false;
                for(int i=0;i<bound.Pending.Needs.Length;i++){
                    var need=bound.Pending.Needs[i];
                    if(Math.Max(bound.Delivered[i],pending.GetValueOrDefault(need.Item))>=need.Amount)continue;
                    var item=MissionItems.Resolve(need.Item);
                    if(item!=null){allowed.AddMember(item);any=true;}
                }
                return any;
            }
            void Received(Il2Cpp.IdentifiableType type){
                try{
                    if(bound==null || type==null || root==null || client!=Multiplayer.IsClient || client!=ModDataManager.IsGuest)return;
                    var current=MissionRegions.Zones.Find(a=>a.Id==bound.Id);
                    if(current==null || current.Id!=bound.Id || current.Step!=step || !MissionRegions.Enough(current.Pending) || current.Pending?.StationId!=definition.Id)return;
                    bound=current;
                    string id=type.ReferenceId;
                    int i=bound.Requested(id);
                    if(i<0)return;
                    if(client){
                        pending[id]=Math.Max(bound.Delivered[i],pending.GetValueOrDefault(id))+1;
                        pendingUntil=Time.unscaledTime+4;
                        MissionLog.ReportDelivery(bound,definition.Id,id);
                    }else if(bound.Deposit(definition.Id,step,id)){
                        MissionLog.Persist(bound,step);
                        counts=string.Join(",",bound.Delivered);
                    }
                    if(!Refresh())receiver.SetActive(false);
                }catch(Exception ex){receiver.SetActive(false);ModEntry.LogErrorOnce("Mission.Deposit",ex);}
            }
            internal void Remove(){
                bound=null;
                if(root!=null){root.SetActive(false);Object.Destroy(root);}
            }
        }
        internal static string MoveStation,MoveZone;
        internal static bool Protect(Ray ray,float maxDistance){
            WorldStation selected=null;string zone=null;
            foreach(var pair in live){
                var slot=pair.Value;
                if(slot.root==null)continue;
                foreach(bool receiver in new[]{false,true}){
                    var box=new Bounds(slot.Button(receiver)+Vector3.up*.42f,Vector3.one*(receiver?2.4f:1.8f)*slot.definition.Scale);
                    if(box.IntersectRay(ray,out float distance) && distance<maxDistance){
                        maxDistance=distance;selected=slot.definition;zone=pair.Key.Item1;
                    }
                }
            }
            if(selected==null)return false;
            if(!MissionRegions.Host){SceneBuilder.SceneBuilderTool.SetNotice("Intercom protegido / Protected intercom");return true;}
            MoveStation=selected.Id;MoveZone=zone;
            SceneBuilder.SceneBuilderTool.ExitSceneTool();
            RanchNavigation.Request(RanchNavigation.Source.MoveStation);
            return true;
        }
        internal static void RefreshSelection(AreaZoneSaveEntry z){
            foreach(var slot in live.Values){
                if(slot.root==null || slot.definition.Id!=Near || NearZone!=z)continue;
                try{slot.Bind(z);slot.Show(z);}
                catch(Exception e){ModEntry.LogErrorOnce("Intercom.Selection",e);}
            }
        }
        internal static void Reset(){
            CallArt.Clear();
            foreach(var station in live.Values)station.Remove();
            live.Clear();Near=Prompt=null;NearZone=null;retry=0;
            available=alert=unavailable=null;nativeHint=null;use=null;
            if(comm!=null)Object.Destroy(comm);
            if(refinery!=null)Object.Destroy(refinery);
            refinery=null;
            comm=null;
        }
        internal static void Tick(){
            Near=Prompt=null;NearZone=null;AtReceiver=false;keep.Clear();
            float distance=3.4f*3.4f;Station nearest=null;
            var local=OceanWorlds.PlayerPosition;
            var zones=ModDataManager.GetCurrentData()?.AreaZones;
            bool searched=false,built=false;
            if(zones!=null)foreach(var z in zones){
                if(z?.Story?.Stations==null)continue;
                foreach(var s in z.Story.Stations){
                    // Keep a receiver on the host even if only a guest is in this world.
                    if((local is not Vector3 where || (At(z,s)-where).sqrMagnitude>120*120) && (Multiplayer.IsClient || !Multiplayer.IsActive || !z.Accepted || z.Pending?.StationId!=s.Id))continue;
                    if(!searched){
                        searched=true;
                        try{Discover();}catch(Exception e){ModEntry.LogErrorOnce("Intercom.Models",e);}
                    }
                    var key=(z.Id,s.Id);keep.Add(key);
                    if(!live.TryGetValue(key,out var slot) || slot.root==null || slot.definition!=s ||
                       slot.hasComm!=(comm!=null) || slot.hasRefinery!=(refinery!=null) || slot.root.transform.position!=At(z,s)){
                        if(built)continue;
                        built=true;
                        slot?.Remove();
                        live[key]=slot=new Station();
                        try{slot.Build(z,s);}
                        catch{slot.Remove();live.Remove(key);throw;}
                        if(StartupTrace.Active)StartupTrace.Milestone($"Intercom colocado en {z.Name} " +
                            $"({(slot.hasComm?"modelo del juego":"modelo temporal")}, {live.Count} en escena)");
                        continue;
                    }
                    if(Time.frameCount-slot.builtFrame<2)continue;
                    try{slot.Bind(z);}catch(Exception ex){slot.Remove();live.Remove(key);ModEntry.LogErrorOnce("Intercom.Bind",ex);continue;}
                    if(local is not Vector3 p || (At(z,s)-p).sqrMagnitude>45*45)continue;
                    try{slot.Show(z);}catch(Exception e){ModEntry.LogErrorOnce("Intercom.Screen",e);}
                    float radio=(slot.Button(false)-p).sqrMagnitude;
                    float intake=slot.HasMailbox?(slot.Button(true)-p).sqrMagnitude:float.PositiveInfinity;
                    float d=Mathf.Min(radio,intake);
                    if(d>=distance)continue;
                    nearest=slot;Near=s.Id;NearZone=z;AtReceiver=intake<radio;distance=d;
                }
            }
            foreach(var slot in live.Values)slot.Hint(slot==nearest && !RanchNavigation.Active && !UI.VirtualCursor.Paused,AtReceiver);
            drop.Clear();
            foreach(var key in live.Keys)if(!keep.Contains(key))drop.Add(key);
            foreach(var key in drop){live[key].Remove();live.Remove(key);}
        }
    }
}
