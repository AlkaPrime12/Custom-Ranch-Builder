using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using Starlight.Utils;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class WorldEncounters
    {
        const string Prefix="crb_gordo_";
        sealed class Live
        {
            internal GameObject Root;
            internal Il2Cpp.GordoEat Eat;
            internal int LastFed=-1;
        }
        static readonly Dictionary<string,Live> live=new();
        static readonly HashSet<string> keep=new();
        static readonly List<string> remove=new();
        static GameObject pod;
        static string near,armed,slot;
        static float retry,errorUntil;
        static bool Guest=>ModDataManager.IsGuest || Multiplayer.IsClient;
        internal static Vector3 At(Encounter e)=>new(e.Position[0],e.Position[1],e.Position[2]);
        internal static bool Inside(Encounter e,AreaZoneSaveEntry z)=>e?.Position?.Length==3 &&
            (z?.CustomWorld==true?OceanWorlds.Contains(z,e.Position[0],e.Position[2]):MissionRegions.At(At(e))==z);
        internal static Il2Cpp.IdentifiableType Gordo(string key){
            foreach(var t in LookupEUtil.gordoTypes)
                if(t!=null && t.ReferenceId==key && t.prefab!=null && t.prefab.GetComponent<Il2Cpp.GordoEat>()!=null)return t;
            return null;
        }

        static void PodShell(Transform parent){
            if(pod==null){
                foreach(var source in Resources.FindObjectsOfTypeAll<Il2Cpp.TreasurePod>()){
                    if(source==null)continue;
                    pod=MissionStations.Visual(source.transform,true);
                    if(pod!=null)break;
                }
            }
            if(pod!=null)MissionStations.Place(pod,parent,Vector3.zero,1.34f);
            else{
                for(int i=0;i<3;i++){
                    var part=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    part.GetComponent<Collider>().enabled=false;
                    part.transform.SetParent(parent,false);
                    part.transform.localPosition=Vector3.up*(.49f+i*.23f);
                    part.transform.localScale=i==1?new(1.47f,.23f,1.47f):new(1.38f,.99f,1.38f);
                    part.GetComponent<Renderer>().material.color=i==1?Color.cyan:i==0?new Color(.18f,.23f,.39f):new Color(.97f,.39f,.62f);
                }
            }
            var collider=parent.gameObject.AddComponent<SphereCollider>();
            collider.center=Vector3.up*.67f;collider.radius=.67f;
        }

        static Live Spawn(Encounter e){
            var position=At(e);
            var obj=new Live{Root=new GameObject("CRB."+e.Id)};
            try{
                if(e.Gordo==null){
                    PodShell(obj.Root.transform);
                    obj.Root.transform.SetPositionAndRotation(position,Quaternion.Euler(0,e.Yaw,0));
                }else{
                    var type=Gordo(e.Gordo);
                    if(type==null)throw new InvalidOperationException("Gordo pendiente "+e.Gordo);
                    Il2Cpp.CellDirector best=null;float min=float.MaxValue;
                    foreach(var cell in Object.FindObjectsOfType<Il2Cpp.CellDirector>()){
                        if(cell==null || !cell.isActiveAndEnabled)continue;
                        var d=(cell.transform.position-position).sqrMagnitude;
                        if(d<min){best=cell;min=d;}
                    }
                    if(best==null)throw new InvalidOperationException("CellDirector pendiente");
                    // Set the shared ID before Awake, including SR2MP's native registration.
                    obj.Root.SetActive(false);
                    obj.Root.transform.SetParent(best.transform,true);
                    obj.Root.transform.SetPositionAndRotation(position,Quaternion.Euler(0,e.Yaw,0));
                    var body=Object.Instantiate(type.prefab,obj.Root.transform,false);
                    body.transform.localPosition=Vector3.zero;
                    body.transform.localRotation=Quaternion.identity;
                    obj.Eat=body.GetComponent<Il2Cpp.GordoEat>();
                    obj.Eat._id=Prefix+e.Id;
                    body.SetActive(true);
                    obj.Root.SetActive(true);
                }
                return obj;
            }catch{Object.Destroy(obj.Root);throw;}
        }
        internal static void Reset(){
            foreach(var v in live.Values)if(v.Root!=null)Object.Destroy(v.Root);
            live.Clear();near=armed=slot=null;retry=errorUntil=0;
            pending=null;rewards.Clear();
            MissionStations.ReleaseShell(pod);
            pod=null;
        }
        internal static void Tick(){
            var data=ModDataManager.GetCurrentData();
            if(slot!=ModDataManager.CurrentSlotId){Reset();slot=ModDataManager.CurrentSlotId;}
            if(data==null || OceanWorlds.PlayerPosition is not Vector3 p)return;
            keep.Clear();near=null;
            float best=3.6f*3.6f;
            bool changed=false;
            int budget=3;
            var local=OceanWorlds.Current(p);
            foreach(var e in data.Encounters){
                if(e==null || e.Done || e.Position?.Length!=3)continue;
                var at=At(e);
                var z=OceanWorlds.Current(at);
                if(e.MissionId!=null && !e.Available(MissionRegions.At(at)))continue;
                float d=(at-p).sqrMagnitude;
                if((z!=local || d>220*220) && !Multiplayer.IsActive)continue;
                if(z!=local && e.Gordo==null)continue;
                keep.Add(e.Id);
                if(!live.TryGetValue(e.Id,out var o) || o.Root==null || !o.Root.activeInHierarchy){
                    if(o?.Root!=null)Object.Destroy(o.Root);
                    live.Remove(e.Id);
                    if(budget<=0 || Time.unscaledTime<retry || !e.Valid())continue;
                    budget--;
                    try{live[e.Id]=o=Spawn(e);}
                    catch(Exception ex){retry=Time.unscaledTime+4;ModEntry.LogErrorOnce("Encounter.Spawn",ex);continue;}
                }
                if(e.Gordo==null){
                    if(d<best && e!=pending){near=e.Id;best=d;}
                    continue;
                }
                if(o.Eat==null || o.Eat.GordoModel==null)continue;
                if(!Guest && (o.Eat.HasPopped() || o.Eat.GetEatenCount()>=o.Eat.GetTargetCount())){
                    e.Done=true;changed=true;continue;
                }
                int count=o.Eat.GetEatenCount();
                if(o.LastFed!=e.Fed && e.Fed>count && e.Fed<o.Eat.GetTargetCount())o.Eat.SetEatenCount(e.Fed);
                else if(!Guest && count>e.Fed){e.Fed=count;changed=true;}
                o.LastFed=e.Fed;
            }
            remove.Clear();
            foreach(var pair in live)if(!keep.Contains(pair.Key))remove.Add(pair.Key);
            foreach(string id in remove){
                var root=live[id].Root;
                if(root!=null)Object.Destroy(root);
                live.Remove(id);
            }
            if(changed)ModDataManager.ForceSave();
        }

        static string T(string es,string en)=>Loc.Native(es,en);
        internal static string Prompt=>near==null?null:Time.unscaledTime<errorUntil?
            T("Recompensa pendiente. Volvé a intentar.","Reward pending. Try again."):T("[E]  Abrir cápsula","[E]  Open treasure pod");
        internal static void Input(bool free){
            if(!free || near==null || !Application.isFocused || Time.timeScale<=0 || !UI.CursorGuard.InGameplay){
                armed=null;return;
            }
            if(!InputHelper.GetKey(KeyCode.E)){armed=near;return;}
            if(near!=armed || !InputHelper.GetKeyDown(KeyCode.E))return;
            armed=null;
            if(Guest){if(Multiplayer.IsActive)RequestOpen(near);return;}
            if(OceanWorlds.PlayerPosition is Vector3 p)Open(near,p);
        }
        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestOpen(string id){
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal || !ModDataManager.HasLoadedSlot() ||
               !Encounter.ValidId(id))return;
            var player=Multiplayer.Caller.Object;
            if(player!=null)Open(id,player.transform.position);
        }
        static Encounter pending;
        static readonly Queue<(Il2Cpp.IdentifiableType type,int end)> rewards=new();
        static void Open(string id,Vector3 player){
            var e=ModDataManager.GetCurrentData()?.Encounters.Find(x=>x.Id==id);
            if(Guest || pending!=null || slot!=ModDataManager.CurrentSlotId || e==null || !e.Valid() ||
                e.Gordo!=null || e.Done || !((At(e)-player).sqrMagnitude<=16) ||
                !Inside(e,MissionRegions.At(player)) || !e.Available(MissionRegions.At(At(e))))return;
            pending=e;
            try{
                var catalog=MissionItems.Catalog();
                int end=0;
                foreach(var (key,count) in e.Rewards()){
                    end+=count;
                    if(e.Dispensed>=end)continue;
                    var item=MissionItems.Resolve(key);
                    if(item==null || item.prefab==null || item.IsPlayer || !catalog.Exists(c=>c.Id==key))
                        throw new InvalidOperationException("Unavailable pod item "+key);
                    rewards.Enqueue((item,end));
                }
                foreach(string plan in e.Plans()){
                    var def=Gadgets.GadgetFactory.FindById(plan)?.Def;
                    var director=Il2Cpp.SceneContext.Instance?.GadgetDirector;
                    if(def==null || director==null || (!director.HasBlueprint(def) && !director.AddBlueprint(def,true)))
                        throw new InvalidOperationException("Unavailable blueprint "+plan);
                }
                if(id==near)near=null;
            }catch(Exception ex){FinishPod(ex);}
        }
        internal static void Dispense(){
            var e=pending;
            if(e==null || Time.timeScale<=0)return;
            if(Guest || slot!=ModDataManager.CurrentSlotId || e.Done ||
                ModDataManager.GetCurrentData()?.Encounters.Contains(e)!=true){
                pending=null;rewards.Clear();return;
            }
            try{
                double deadline=Time.realtimeSinceStartupAsDouble+.0015;
                for(int i=0;i<4 && rewards.TryPeek(out var reward);i++){
                    float a=e.Dispensed*2.4f;
                    var pos=At(e)+new Vector3(Mathf.Cos(a)*.84f,1.55f+.25f*(e.Dispensed%20/5),Mathf.Sin(a)*.84f);
                    var go=SpawnEUtil.SpawnActor(reward.type,pos,Quaternion.identity);
                    if(go==null)throw new InvalidOperationException("SpawnActor "+reward.type.ReferenceId);
                    if(++e.Dispensed>=reward.end)rewards.Dequeue();
                    var rb=go.GetComponent<Rigidbody>();
                    if(rb!=null && !rb.isKinematic)rb.velocity=(pos-At(e))*1.8f;
                    if(Time.realtimeSinceStartupAsDouble>=deadline)break;
                }
                if(rewards.Count!=0){ModDataManager.QueueSceneSave();return;}
            }catch(Exception ex){FinishPod(ex);return;}
            e.Done=true;
            FinishPod(null);
        }
        static void FinishPod(Exception error){
            pending=null;rewards.Clear();
            if(error!=null){errorUntil=Time.unscaledTime+3;ModEntry.LogErrorOnce("Pod",error);}
            ModDataManager.ForceSave();
        }
    }
}
