using SlimeCorralSpawn.UI;
using Starlight.UI;
using Btn=SlimeCorralSpawn.GamepadHelper.Btn;
using Family=SlimeCorralSpawn.GamepadHelper.Family;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static (string south,string east,string west,string north,string left,string right,string triggers) PadLabels(Family pad)=>pad switch{
            Family.PlayStation=>("Cross","Circle","Square","Triangle","L1","R1","L2 / R2"),
            Family.Nintendo=>("B","A","Y","X","L","R","ZL / ZR"),
            Family.Xbox=>("A","B","X","Y","LB","RB","LT / RT"),
            _=>(T("Abajo","Bottom"),T("Derecha","Right"),T("Izquierda","Left"),T("Arriba","Top"),"L1","R1","L2 / R2")
        };
#if !WORLDS_ONLY
        static bool guideOpen;
        static void ShowGuide(){guideOpen=true;Render(Page.Tools);}
        static int NextSection(int current,int step){
            int next=((current==5?4:current)+step+5)%5;
            return next==4?5:next;
        }
        static bool ControllerShortcuts(bool north){
            if(_page!=Page.Home && _page!=Page.Tools)return false;
            if(GamepadHelper.Down(Btn.South)||GamepadHelper.Down(Btn.East))return false;
            int step=(GamepadHelper.Down(Btn.R1)?1:0)-(GamepadHelper.Down(Btn.L1)?1:0);
            if(_page==Page.Home){
                if(north)OpenTools(PlotsMenuUI.MenuTab.Config,"tab_config",section:2,guide:true);
                else if(GamepadHelper.Down(Btn.West))OpenWorlds();
                else if(step<0)OpenTools(PlotsMenuUI.MenuTab.Scene,"tab_scene");
                else if(step>0)OpenTools(PlotsMenuUI.MenuTab.Config,"tab_config",section:0);
                else return false;
                return true;
            }
            if(step==0 || _confirm!=null)return false;
            if(_tab==PlotsMenuUI.MenuTab.Config && _section!=4){
                Section(NextSection(_section,step));return true;
            }
            if(_tab==PlotsMenuUI.MenuTab.Scene && listField<0 && _sceneDialog==0){
                SelectBrowserTab((BrowserTab+step+4)%4);return true;
            }
            return false;
        }
        static void ControllerGuide(){
            var p=PadLabels(GamepadHelper.Layout);
            Text(GamepadHelper.Available?GamepadHelper.Name:Loc.T("cfg_pad_none"),0,133,1000,47,24,false,UIColor.TextCategory);
            void Row(int row,bool right,string keys,string caption){
                float x=right?274:-274,y=56-row*93;
                Box(x,y,525,78,UIColor.AccentAlternate,19).raycastTarget=false;
                Text(keys,x-157,y,178,59,20,false,UIColor.TextCategory);
                Text(caption,x+99,y,308,64,19,true);
            }
            Row(0,false,"R3  ·  0.5 s",T("Abrir o cerrar el menú","Open or close menu"));
            Row(0,true,p.left+" / "+p.right,T("Inicio · Escena / Ajustes","Home · Scene / Settings"));
            Row(1,false,p.south+" / "+p.east,T("Aceptar / Volver","Confirm / Back"));
            Row(1,true,p.west+" / "+p.north,T("Inicio · Mundos / Guía","Home · Worlds / Guide"));
            Row(2,false,p.triggers,T("Página anterior / siguiente","Previous / next page"));
            Row(2,true,p.north,T("Texto · Teclado / Listo","Text · Keyboard / Done"));
            Row(3,false,p.left+" / "+p.right,T("Pestañas de escena y ajustes","Scene and settings tabs"));
            Row(3,true,p.west,T("Teclado · Borrar","Keyboard · Delete"));
            Button(T("Controles de teclado","Keyboard controls"),0,-335,518,58,()=>Section(2),true);
        }
#endif
    }
}
