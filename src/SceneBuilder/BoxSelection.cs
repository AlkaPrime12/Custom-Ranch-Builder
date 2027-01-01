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
            if(!Application.isFocused || (Time.frameCount!=frame && InputHelper.GetMouseButtonDown(0)) ||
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
            var view=cam.worldToCameraMatrix;
            var matrix=cam.projectionMatrix*view;
            var rect=cam.pixelRect;
            float near=cam.nearClipPlane,far=cam.farClipPlane;
            bool Inside(Vector3 center){
                float depth=-(view.m20*center.x+view.m21*center.y+view.m22*center.z+view.m23);
                if(depth<near || depth>far)return false;
                var clip=matrix*new Vector4(center.x,center.y,center.z,1);
                if(clip.w<=0)return false;
                float x=rect.x+(1+clip.x/clip.w)*rect.width*.5f;
                float y=rect.y+(1+clip.y/clip.w)*rect.height*.5f;
                return x>=min.x && x<=max.x && y>=min.y && y<=max.y;
            }
            for(int i=0;i<PlacedSceneRenderBudget.ResidentCount;i++){
                var model=PlacedSceneRenderBudget.ResidentAt(i);
                if(PlacedSceneRenderBudget.SelectionBounds(i,out var box) && Inside(box.center) && OceanWorlds.Allows(model.Position))ids.Add(model.UniqueId);
            }
            UI.StructureManager.CollectVisible(ids,Inside);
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
