using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.CustomSlimes;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class BoxSelection
    {
        static bool held,menu,add,drag;
        static int frame;
        static Vector2 origin,point;
        static SceneBuilderManager.PlacedRef hit;
        internal static void Start(bool fromMenu,SceneBuilderManager.PlacedRef target){
            if(SaveData.RanchNetwork.ReadOnly || GamepadHelper.ChatBusy)return;
            held=true;menu=fromMenu;hit=target;add=InputHelper.CtrlHeld;drag=false;
            origin=point=InputHelper.GetMousePosition();frame=Time.frameCount;
            if(InputHelper.GetMouseButtonUp(0))Update(ModEntry.GetMainCamera(),fromMenu);
        }
        internal static bool CanGrab=>held && !menu && !add && !drag && InputHelper.GetMouseButton(0) &&
            (InputHelper.GetMousePosition()-origin).sqrMagnitude<144;
        internal static void Cancel(){held=drag=false;hit=default;}
        internal static bool Pending(bool fromMenu){
            if(!held)return false;
            if(menu!=fromMenu)return false;
            if(Time.frameCount-frame>1 || !Application.isFocused ||
               SaveData.RanchNetwork.ReadOnly || GamepadHelper.ChatBusy)held=false;
            return held;
        }
        internal static void Update(Camera cam,bool fromMenu){
            if(!Pending(fromMenu))return;
            frame=Time.frameCount;
            if(!cam || InputHelper.GetKeyDown(KeyCode.Escape)||InputHelper.GetMouseButtonDown(1)){held=false;return;}
            point=InputHelper.GetMousePosition();
            drag|=(point-origin).sqrMagnitude>=(hit.Valid?225f:144f);
            if(InputHelper.GetMouseButton(0))return;
            held=false;
            if(!InputHelper.GetMouseButtonUp(0))return;
            bool extend=add;
            if(!drag){
                var clicked=hit;
                if(!clicked.Valid){if(!extend&&!menu)SceneSelection.Clear();return;}
                if(menu)RanchScreen.Leave(()=>{
                    if(extend)SceneBuilderTool.BeginBoxSelection(new List<string>{clicked.UniqueId},true);
                    else SceneBuilderTool.BeginWorldSelection(clicked);
                });
                else{
                    if(extend)SceneSelection.Toggle(clicked);else SceneSelection.Replace(clicked);
                    RanchScreen.BuildOverlay.EditSelection();
                }
                return;
            }
            var ids=new List<string>();
            var min=Vector2.Min(origin,point);var max=Vector2.Max(origin,point);
            float near=cam.nearClipPlane,far=cam.farClipPlane;
            bool Inside(Vector3 center){
                var p=cam.WorldToScreenPoint(center);
                return p.z>=near && p.z<=far && p.x>=min.x && p.x<=max.x && p.y>=min.y && p.y<=max.y;
            }
            for(int i=0;i<PlacedSceneRenderBudget.ResidentCount;i++){
                var model=PlacedSceneRenderBudget.ResidentAt(i);
                if(PlacedSceneRenderBudget.SelectionBounds(i,out var box) && OceanWorlds.Allows(model.Position) &&
                    Inside(box.center))ids.Add(model.UniqueId);
            }
            foreach(var pair in UI.StructureManager.GetPlaced()){
                if(UI.StructureManager.TryGetPlacement(pair.Key,out var pos,out _,out _,out var go) &&
                    go && go.activeInHierarchy && OceanWorlds.Allows(pos) && Inside(pos))ids.Add(pair.Key);
            }
            if(menu){if(ids.Count>0)RanchScreen.Leave(()=>SceneBuilderTool.BeginBoxSelection(ids,extend));}
            else SceneBuilderTool.BeginBoxSelection(ids,extend);
        }
        internal static void Draw(){
            if(!held||!drag||frame!=Time.frameCount||Event.current.type!=EventType.Repaint)return;
            float x=Mathf.Min(point.x,origin.x),y=Screen.height-Mathf.Max(point.y,origin.y);
            float w=Mathf.Abs(point.x-origin.x),h=Mathf.Abs(point.y-origin.y);
            var old=GUI.color;
            try{
                GUI.color=new Color(.19f,.83f,.82f,.18f);
                GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
                GUI.color=new Color(.46f,1f,.94f,.98f);
                GUI.DrawTexture(new Rect(x,y,w,2),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x,y+h,w,2),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x,y,2,h),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x+w,y,2,h),Texture2D.whiteTexture);
            }finally{GUI.color=old;}
        }
    }
}
