using System;
using UnityEngine;
using UnityEngine.UI;
using Il2CppTMPro;
using Starlight.UI;
using Starlight.UI.Blueprints;
using Starlight.Networking;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.UI;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.Spawners;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static TextMeshProUGUI syncLine,netDetail,netPlayers,netCounts;
        private static float refreshAt;
        private static bool Spanish=>Loc.Current==Loc.Lang.ES;
        private static void NetworkLabels(){
            if((syncLine==null && netDetail==null) || Time.unscaledTime<refreshAt)return;
            refreshAt=Time.unscaledTime+.22f;
            string state=RanchNetwork.Status(Spanish);
            if(syncLine!=null){
                var caption=state.Length==0?T("Individual","Solo"):state;
                if(caption!=syncLine.text)syncLine.text=caption;
            }
            if(netDetail!=null){
                string detail=state.Length==0?T("Sin sesión en curso","No active session"):state;
                string players=Multiplayer.IsActive?Multiplayer.Players.Count+T(" en la partida"," in session"):
                    Multiplayer.IsInstalled?T("Multijugador instalado","Multiplayer installed"):T("Falta Ranching Together","Ranching Together missing");
                string counts=SceneBuilderManager.Count+T(" modelos     /     "," models     /     ")+
                    SpawnerManager.All.Count+T(" generadores     /     "," spawners     /     ")+SlimeLibrary.Designs.Count+T(" especies propias"," custom species");
                if(netDetail.text!=detail)netDetail.text=detail;
                if(netPlayers!=null && netPlayers.text!=players)netPlayers.text=players;
                if(netCounts!=null && netCounts.text!=counts)netCounts.text=counts;
            }
        }
        private static void HeaderStatus(int x,int y,int w,int h){
            if(!Multiplayer.IsActive)return;
            Box(x,y,w,h,UIColor.AccentAlternate,h/2).raycastTarget=false;
            var lamp=Box(x-w/2+19,y,12,12,UIColor.Accent,6);
            lamp.raycastTarget=false;
            lamp.color=new Color32(31,170,136,255);
            syncLine=Text("",x+9,y,w-37,h-4,17,false,UIColor.TextCategory);
            refreshAt=0;
        }
#if !WORLDS_ONLY
        private static void NetworkSection(){
            Box(0,89,1080,137,UIColor.AccentAlternate,24).raycastTarget=false;
            LaterArt(_panel,0,-464,92,94,94);
            netDetail=Text("",-155,116,510,57,30,true);
            netPlayers=Text("",-155,66,510,41,21,true,UIColor.TextCategory);
            Text("Ranching Together",317,112,402,45,25);
            Text("Starlight   /   CRB "+ModEntry.Version,317,66,400,41,19,false,UIColor.TextCategory);
            netCounts=Text("",0,-24,1070,49,21);
            Box(0,-70,1063,2,UIColor.Accent,1).raycastTarget=false;
            Text(T("Construcción compartida","Shared building"),-248,-118,559,50,23,true,UIColor.TextCategory);
            Text(T("El anfitrión guarda la partida y administra las parcelas, los portales y las especies. Cada jugador conserva sus favoritos y su cámara.",
                   "The host saves the ranch and manages plots, portals and species. Each player keeps their own favorites and camera."),-242,-213,574,132,19,true);
            var locked=RanchNetwork.ReadOnly;
            Button(!Multiplayer.IsActive?T("Actualizar estado","Refresh status"):Multiplayer.IsClient?
                T("Pedir copia del rancho","Request ranch snapshot"):T("Reenviar rancho","Resend ranch"),307,-145,440,64,()=>{
                    RanchNetwork.Refresh();refreshAt=0;_status.text=Multiplayer.IsActive?T("Solicitud enviada","Request queued"):"";
                });
            if(Multiplayer.IsActive&&Multiplayer.IsHost)
                Button(locked?T("Permitir edición","Allow building"):T("Bloquear edición de invitados","Lock guest editing"),307,-231,440,61,
                    ()=>{RanchNetwork.SetReadOnly(!locked);Render(Page.Tools);},true);
            else Text(locked?T("Solo lectura","Read only"):T("Mismos mods y expansiones en cada equipo","Use matching mods and expansions on every PC"),307,-234,433,82,19);
            Text(T("Si dos personas editan la misma pieza a la vez, se conserva el cambio aceptado por el anfitrión.",
                "If two people edit the same piece, the change accepted by the host wins."),0,-337,1052,69,18,false,UIColor.TextCategory);
            refreshAt=0;NetworkLabels();
        }
#endif
        private static void StyleControl(RectTransform root,UITheme theme,bool primary,string label){
            if(root==null)return;
            var control=root.GetComponent<Button>();
            if(control==null)return;
            bool danger=label!=null && (label.StartsWith("Borrar",StringComparison.OrdinalIgnoreCase)||
                label.StartsWith("Eliminar",StringComparison.OrdinalIgnoreCase)||label.StartsWith("Delete",StringComparison.OrdinalIgnoreCase)||
                label.StartsWith("Vaciar",StringComparison.OrdinalIgnoreCase)||label.StartsWith("¿Seguro",StringComparison.OrdinalIgnoreCase));
            bool night=theme.PrimaryColor.g<.48f;
            Color edge=theme.TextCategoryColor;
            if(danger){
                var c=control.colors;
                edge=night?new Color32(255,148,151,255):new Color32(191,69,91,255);
                c.normalColor=Color.Lerp(theme.PrimaryColor,edge,night?.31f:.17f);
                c.highlightedColor=c.selectedColor=Color.Lerp(theme.PrimaryColor,edge,.34f);
                c.pressedColor=Color.Lerp(theme.PrimaryColor,edge,.48f);
                control.colors=c;
            }
            // Each mesh effect duplicates the previous vertices. Use one per control.
            if(!control.interactable)return;
            if(!danger){
                var colors=control.colors;
                colors.selectedColor=Color.Lerp(colors.normalColor,theme.AccentAlternateColor,primary?.22f:.36f);
                colors.fadeDuration=.09f;
                control.colors=colors;
            }
            if(danger){
                var border=root.gameObject.AddComponent<UnityEngine.UI.Outline>();
                border.effectDistance=new Vector2(1.1f,-1.1f)*UIBlueprint.ScaleFactor;
                edge.a=.42f;border.effectColor=edge;
            }
            else if(root.rect.height>=46*UIBlueprint.ScaleFactor){
                var shade=root.gameObject.AddComponent<Shadow>();
                shade.effectDistance=new Vector2(0,-(primary?3.2f:2f)*UIBlueprint.ScaleFactor);
                shade.effectColor=new Color(.08f,.14f,.19f,night?.32f:.14f);
            }
        }
    }
}
