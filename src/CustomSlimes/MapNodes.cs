using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using Starlight.Networking;
using UnityEngine;
using Object=UnityEngine.Object;
using Node=Il2CppMonomiPark.SlimeRancher.UI.Map.MapNodeActivator;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class MapNodes
    {
        static GameObject shell,preview;
        static Sprite hologramIcon;
        static Mesh hologramMesh;
        static Material[] hologramMaterials;
        static void ReadHologram(GameObject source){
            if(!source)return;
            var sprite=source.GetComponentInChildren<SpriteRenderer>(true);
            var ui=source.GetComponentInChildren<UnityEngine.UI.Image>(true);
            hologramIcon=sprite && sprite.sprite?sprite.sprite:ui?ui.sprite:null;
            if(hologramIcon)return;
            foreach(var mesh in source.GetComponentsInChildren<MeshFilter>(true)){
                var renderer=mesh.GetComponent<MeshRenderer>();
                if(!mesh.sharedMesh || !renderer || !renderer.sharedMaterial || mesh.sharedMesh.bounds.size.sqrMagnitude<.0001f)continue;
                hologramMesh=mesh.sharedMesh;hologramMaterials=renderer.sharedMaterials;
                break;
            }
        }
        static void FaceCamera(GameObject node){
            var badge=node.transform.Find("CRB.Unlock");
            var camera=ModEntry.GetMainCamera();
            if(badge && camera)badge.rotation=camera.transform.rotation;
        }
        static readonly Dictionary<Vector3,GameObject> active=new();
        static AreaZoneSaveEntry target;
        static string slot;
        static bool armed;
        static float next,lookupAfter;
        static Vector3? near;
        internal static bool Placing=>target!=null;
        internal static string Prompt=>near.HasValue?Loc.Native("[E] Revelar mapa","[E] Reveal map"):null;
        static Vector3 Origin(AreaZoneSaveEntry z)=>new(z.Origin[0],z.Origin[1],z.Origin[2]);
        static Vector3 Position(AreaZoneSaveEntry z,float[] p)=>Origin(z)+new Vector3(p[0],p[1],p[2]);

        static GameObject Model(){
            if(!shell && Time.unscaledTime>=lookupAfter){
                hologramIcon=null;hologramMesh=null;hologramMaterials=null;
                lookupAfter=Time.unscaledTime+5;
                foreach(var node in Resources.FindObjectsOfTypeAll<Node>()){
                    if(!node)continue;
                    ReadHologram(node._hologram);
                    shell=MissionStations.VisualExcept(node.transform,true,(hologramIcon || hologramMesh) && node._hologram?node._hologram.transform:null);
                    if(shell)break;
                }
            }
            var root=new GameObject("CRB.MapNode");
            if(shell)MissionStations.Place(shell,root.transform,Vector3.zero,2.4f);
            else{
                for(int i=0;i<3;i++){
                    var part=GameObject.CreatePrimitive(i==2?PrimitiveType.Sphere:PrimitiveType.Cylinder);
                    part.GetComponent<Collider>().enabled=false;
                    part.transform.SetParent(root.transform,false);
                    part.transform.localPosition=Vector3.up*(i==0?.52f:i==1?1.1f:1.7f);
                    part.transform.localScale=i==0?new Vector3(.54f,.52f,.54f):i==1?new Vector3(.92f,.1f,.92f):Vector3.one*.72f;
                    part.GetComponent<Renderer>().material.color=i==2?Color.cyan:new Color(.25f,.27f,.48f);
                }
            }
            if(hologramIcon || hologramMesh){
                var badge=new GameObject("CRB.Unlock");
                badge.transform.SetParent(root.transform,false);
                badge.transform.localPosition=Vector3.up*2.95f;
                if(hologramIcon){
                    badge.AddComponent<SpriteRenderer>().sprite=hologramIcon;
                    badge.transform.localScale=Vector3.one*(1.05f/Math.Max(.01f,hologramIcon.bounds.size.y));
                }else{
                    badge.AddComponent<MeshFilter>().sharedMesh=hologramMesh;
                    badge.AddComponent<MeshRenderer>().sharedMaterials=hologramMaterials;
                    badge.transform.localScale=Vector3.one*(1.1f/hologramMesh.bounds.size.magnitude);
                }
                FaceCamera(root);
            }
            return root;
        }

        internal static void Begin(AreaZoneSaveEntry z,Vector3 focus){
            if(ModDataManager.IsGuest || Multiplayer.IsClient || z.Published || !MissionRegions.Zones.Contains(z))return;
            slot=ModDataManager.CurrentSlotId;target=z;armed=false;
            try{
                preview=Model();
                preview.SetActive(false);
                SceneBuilderTool.StartSceneTool();
                if(!SceneBuilderTool.IsFreeCamActive)SceneBuilderTool.ToggleFreeCam();
                if(!SceneBuilderTool.IsFreeCamActive){Finish(null);return;}
                if(SceneBuilderTool.CursorUnlocked)SceneBuilderTool.ToggleCursorUnlock();
                if(Physics.Raycast(focus+Vector3.up*320,Vector3.down,out var floor,650,~0,QueryTriggerInteraction.Ignore))
                    focus.y=floor.point.y;
                Gadgets.GadgetEditor.FocusMapNode(focus);
                PlacedCellStreamer.PreloadAround(focus,140,false);
            }catch{Finish(null);throw;}
        }
        static void Finish(float[] point){
            target=null;
            if(preview)Object.Destroy(preview);
            preview=null;
            SceneBuilderTool.ExitSceneTool();
            if(slot==ModDataManager.CurrentSlotId)RanchScreen.NodePlaced(point);
        }
        internal static void Placement(){
            try{
                if(slot!=ModDataManager.CurrentSlotId || !SceneBuilderTool.IsFreeCamActive || !SceneBuilderTool.ToolOpen ||
                    !Application.isFocused || InputHelper.GetKeyDown(KeyCode.Escape) || InputHelper.GetMouseButtonDown(1) ||
                    ModDataManager.IsGuest || Multiplayer.IsClient || GamepadHelper.Down(GamepadHelper.Btn.East)){
                    Finish(null);return;
                }
                if(Time.timeScale<=0 || GamepadHelper.ChatBusy)return;
                Gadgets.GadgetEditor.ExternalFreeCamTick(true);
                var cam=ModEntry.GetMainCamera();
                if(!cam)return;
                bool ok=Physics.Raycast(cam.transform.position,cam.transform.forward,out var hit,90,~0,QueryTriggerInteraction.Ignore)
                    && hit.normal.y>.55f && (target.CustomWorld?OceanWorlds.Contains(target,hit.point.x,hit.point.z):MissionRegions.Contains(target,hit.point))
                    && (hit.point-Origin(target)) is var delta && Math.Abs(delta.x)<360 && Math.Abs(delta.y)<360 && Math.Abs(delta.z)<360;
                preview.SetActive(ok);
                if(ok){preview.transform.position=hit.point;FaceCamera(preview);}
                SceneBuilderTool.SetNotice(ok?Loc.Native("Clic para colocar · Esc para volver","Click to place · Esc to return"):
                    Loc.Native("Apuntá al suelo · Esc para volver","Aim at the ground · Esc to return"));
                if(!InputHelper.GetMouseButton(0) && !GamepadHelper.Held(GamepadHelper.Btn.South))armed=true;
                if(ok && armed && (InputHelper.GetMouseButtonDown(0)||GamepadHelper.Down(GamepadHelper.Btn.South))){
                    var p=hit.point-Origin(target);
                    Finish(new[]{p.x,p.y,p.z});
                }
            }catch(Exception ex){ModEntry.LogErrorOnce("MapNode.Place",ex);if(Placing)Finish(null);}
        }
        internal static void Reset(){
            foreach(var obj in active.Values)if(obj)Object.Destroy(obj);
            active.Clear();near=null;next=0;
        }
        internal static void Tick(bool input){
            if(near.HasValue && input && !Placing && InputHelper.GetKeyDown(KeyCode.E) && Application.isFocused && Time.timeScale>0){
                if(Multiplayer.IsClient)RequestReveal();
                else if(OceanWorlds.PlayerPosition is Vector3 pos)Reveal(pos);
                next=0;
            }
            if(Time.unscaledTime<next)return;
            next=Time.unscaledTime+.35f;near=null;
            var z=MissionRegions.Here;
            if(z?.Districts is not {Count:>0} || OceanWorlds.PlayerPosition is not Vector3 p){
                if(active.Count!=0)Reset();
                return;
            }
            var keys=new HashSet<Vector3>();
            foreach(var d in z.Districts){
                if(d.Node==null || !d.Hidden || d.Revealed)continue;
                var at=Position(z,d.Node);
                if(!keys.Add(at))continue;
                if(!active.TryGetValue(at,out var obj)||!obj||!shell && Time.unscaledTime>=lookupAfter){
                    if(obj)Object.Destroy(obj);
                    obj=active[at]=Model();obj.transform.position=at;
                }
                FaceCamera(obj);
                if((p-at).sqrMagnitude<=12)near=at;
            }
            foreach(var key in active.Keys.ToArray())if(!keys.Contains(key)){
                Object.Destroy(active[key]);active.Remove(key);
            }
        }
        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestReveal(){
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal || Multiplayer.Caller.Object==null)return;
            Reveal(Multiplayer.Caller.Object.transform.position);
        }
        static void Reveal(Vector3 player){
            if(ModDataManager.IsGuest || Multiplayer.IsClient || !ModDataManager.HasLoadedSlot())return;
            var z=MissionRegions.At(player);
            if(z==null)return;
            var nearest=z.Districts.Where(d=>d.Hidden && !d.Revealed && d.Node!=null)
                .OrderBy(d=>(Position(z,d.Node)-player).sqrMagnitude).FirstOrDefault();
            if(nearest==null || !((Position(z,nearest.Node)-player).sqrMagnitude<=16))return;
            foreach(var d in z.Districts)if(d.Node!=null && d.Node.SequenceEqual(nearest.Node))d.Revealed=true;
            ModDataManager.ForceSave();
            RanchNetwork.Changed();WorldMapLayer.Dirty();next=0;
        }
    }
}
