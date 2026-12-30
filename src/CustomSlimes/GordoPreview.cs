using UnityEngine;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class GordoPreview
    {
        static GameObject ghost;
        static AreaZoneSaveEntry zone;
        static string id,slot;
        static bool armed;
        internal static void Begin(string species,AreaZoneSaveEntry area){
            Cancel();
            var type=WorldEncounters.Gordo(species);
            if(type==null)return;
            var source=type.prefab.transform;
            ghost=MissionStations.Visual(source);
            if(!ghost)ghost=new GameObject("CRB.GordoPreview");
            foreach(var r in source.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
                if(!r.sharedMesh||!r.enabled)continue;
                var part=new GameObject("CRB.GordoSkin");
                part.transform.SetParent(ghost.transform,false);
                part.transform.localPosition=source.InverseTransformPoint(r.transform.position);
                part.transform.localRotation=Quaternion.Inverse(source.rotation)*r.transform.rotation;
                part.transform.localScale=r.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh=r.sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
            }
            ghost.transform.localScale=source.localScale;
            slot=ModDataManager.CurrentSlotId;zone=area;id=species;armed=false;
            UI.GameInputBlock.Want("gordo",true,true,true);
            UI.CursorGuard.Lock();
        }
        internal static void Cancel(){
            if(ghost)Object.Destroy(ghost);
            ghost=null;zone=null;id=null;UI.GameInputBlock.Want("gordo",false);
        }
        internal static bool Tick(bool paused){
            if(id==null)return false;
            var cam=ModEntry.GetMainCamera();
            if(paused||!ghost||!cam||!UI.CursorGuard.InGameplay||Time.timeScale<=0||!Application.isFocused||
                ModDataManager.IsGuest||Starlight.Networking.Multiplayer.IsClient||slot!=ModDataManager.CurrentSlotId||
                InputHelper.GetMouseButtonDown(1)||InputHelper.GetKeyDown(KeyCode.Escape)||GamepadHelper.Down(GamepadHelper.Btn.East)){
                Cancel();return false;
            }
            var data=ModDataManager.GetCurrentData();
            bool ok=Physics.Raycast(cam.transform.position,cam.transform.forward,out var hit,24,-1,QueryTriggerInteraction.Ignore)
                && hit.distance>3 && hit.normal.y>.8f && MissionRegions.At(hit.point)==zone
                && !data.Encounters.Exists(x=>!x.Done && Vector3.Distance(WorldEncounters.At(x),hit.point)<4)
                && zone?.Story?.Stations.Exists(s=>Vector3.Distance(MissionStations.At(zone,s),hit.point)<4)!=true;
            float yaw=cam.transform.eulerAngles.y+180;
            ghost.SetActive(ok);
            if(ok)ghost.transform.SetPositionAndRotation(hit.point,Quaternion.Euler(0,yaw,0));
            SceneBuilderTool.SetNotice(ok?Loc.Native("Clic / A colocar · B cancelar","Click / A place · B cancel"):
                Loc.Native("Apuntá a suelo plano y libre · B cancelar","Aim at open flat ground · B cancel"));
            if(!InputHelper.GetMouseButton(0)&&!GamepadHelper.Held(GamepadHelper.Btn.South))armed=true;
            if(armed&&ok&&(InputHelper.GetMouseButtonDown(0)||GamepadHelper.Down(GamepadHelper.Btn.South))){
                var e=new Encounter{Position=new[]{hit.point.x,hit.point.y,hit.point.z},Yaw=yaw,Gordo=id};
                if(e.Valid()){data.Encounters.Add(e);ModDataManager.ForceSave();Cancel();}
            }
            return true;
        }
    }
}
