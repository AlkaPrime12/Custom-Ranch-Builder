#if !WORLDS_ONLY
using System;
using System.IO;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.UI;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.SceneBuilder;
using UnityEngine;
using Starlight.UI;
using Tab=SlimeCorralSpawn.UI.PlotsMenuUI.MenuTab;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static int _section,_packNumber;
        private static int _captureFrame;
        private static string _notice="";
        private static void Section(int id)
        {
            guideOpen=false;
            _section=id;_offset=0;_confirm=null;_notice="";
            PlotsMenuUI.Binding=null;
            Render(Page.Tools);
        }

        private static string NativeLanguageLabel()=>Loc.Current switch {
            Loc.Lang.ZH=>"ZH  /  中文",Loc.Lang.RU=>"RU  /  Русский",_=>Loc.LangNames[(int)Loc.Current]};
        private static void Settings()
        {
            if(_section==4){
                Text(Loc.T("cfg_lang"),0,251,934,65,29);
                var names=new[]{"ES    Español","EN    English","ZH    Chinese","RU    Russian","FR    Français","PT    Português"};
                for(int i=0;i<6;i++){
                    int index=i;
                    Button(names[i],i%2==0?-241:241,116-119*(i/2),449,88,()=>{
                        Loc.Current=(Loc.Lang)index;ToolTitle=Loc.T("tab_config");Section(0);
                    },(int)Loc.Current!=i);
                }
                Button(Loc.T("spw_back"),0,-303,337,60,()=>Section(0),true);return;
            }
            string[] labels={T("Aspecto","General"),T("Juego","Gameplay"),T("Controles","Controls"),T("Archivos","Files"),T("Red","Network")};
            for(int i=0;i<labels.Length;i++)
            {
                int n=i;
                int tab=n==4?5:n;
                Button(labels[i],-440+220*i,219,204,57,()=>Section(tab),tab!=_section);
            }
            _status=Text(_notice,0,-417,1079,60,18,false,UIColor.TextCategory);
            if(_section==5){NetworkSection();return;}
            if(_section==0){GeneralSettings();return;}
            if(_section==1)
            {
                void Setting(int row,string name,string current,Action clicked)
                {
                    int y=116-85*row;
                    Text(name,-254,y,552,57,22,true);
                    if(row is 1 or 2 && Starlight.Networking.Multiplayer.IsClient)
                        Text(current+T(" · Anfitrión"," · Host"),298,y,466,62,20,false,UIColor.TextCategory);
                    else Button(current,298,y,467,63,()=>{clicked();if(row is 1 or 2)SaveData.RanchNetwork.Changed();Render(Page.Tools);},true);
                }
                string Active(bool value)=>Loc.T(value?"on_label":"off_label");
                Setting(0,T("Tipo de carga","Loading mode"),PerformanceMode.CurrentName,PerformanceMode.Cycle);
                if(string.IsNullOrEmpty(_notice)){
                    int mode=(int)PerformanceMode.Current;
                    _status.text=string.Format(T("Al entrar · Terreno {0} m   /   Objetos {1} m   ·   El resto se carga mientras jugás.",
                        "On arrival · Terrain {0} m   /   Objects {1} m   ·   The rest loads as you play."),
                        RestorePolicy.Reach(mode,true,1,0),RestorePolicy.Reach(mode,false,1,0));
                }
                Setting(1,T("Costes de construcción","Building costs"),CreativeMode.Enabled?T("Creativo","Creative"):
                    StructureManager.DebugOneNewbuck?"1 NB":T("Normal","Standard"),()=>{
                    if(CreativeMode.Enabled){
                        CreativeMode.Enabled=false;
                        StructureManager.DebugOneNewbuck=PlotDefinitions.DebugOneNewbuck=Houses.HouseManager.DebugOneNewbuck=false;
                    }
                    else if(StructureManager.DebugOneNewbuck)CreativeMode.Enabled=true;
                    else StructureManager.DebugOneNewbuck=PlotDefinitions.DebugOneNewbuck=Houses.HouseManager.DebugOneNewbuck=true;
                });
                Setting(2,T("Ocultar parcelas originales","Hide original plots"),Active(Plots.VanillaPlotHider.Enabled),Plots.VanillaPlotHider.Toggle);
                Setting(3,T("Avisos de edición","Edit prompts"),Active(Gadgets.GadgetEditor.ShowNearGadgetPrompt),
                    ()=>Gadgets.GadgetEditor.ShowNearGadgetPrompt=!Gadgets.GadgetEditor.ShowNearGadgetPrompt);
                Setting(4,T("Estilo clásico de herramientas","Classic tool style"),Active(Themes.RanchMenuTheme.Classic),
                    ()=>Themes.RanchMenuTheme.Classic=!Themes.RanchMenuTheme.Classic);
                Button(T("Guía de construcción","Building guide"),-275,-329,511,59,()=>{OpenTools(Tab.Scene,"tab_scene");SceneDialog(1);},true);
                Button(T("Vaciar caché","Clear model cache"),275,-329,511,59,()=>{OpenTools(Tab.Scene,"tab_scene");SceneDialog(-1);},true);
                return;
            }
            if(_section==2)
            {
                if(guideOpen){ControllerGuide();return;}
                Text(GamepadHelper.Available?GamepadHelper.Name:Loc.T("cfg_pad_none"),-193,129,650,49,22,true).richText=false;
                Button(T("Guía de mando","Controller guide"),333,129,366,53,ShowGuide);
                int i=0;
                foreach(var a in Enum.GetValues<ModAction>())
                {
                    int y=52-i++*76;
                    Text(ModKeybinds.Label(a),-198,y,639,52,21,true);
                    Button(PlotsMenuUI.Binding==a?"...":ModKeybinds.KeyName(ModKeybinds.Get(a)),333,y,366,55,()=>{
                        PlotsMenuUI.Binding=a;_captureFrame=Time.frameCount;
                        _notice=Loc.T("cfg_keybind_press");Render(Page.Tools);
                    },PlotsMenuUI.Binding!=a);
                }
                Button(Loc.T("cfg_keybind_reset"),0,-335,647,57,()=>{ModKeybinds.ResetDefaults();Section(2);},true);
                return;
            }
            void Result(bool ok)
            {
                _notice=ok?T("Listo","Done"):Loc.T("cfg_pack_fail");_confirm=null;Render(Page.Tools);
            }
            if(GuestSession){
                Box(0,-67,1068,361,UIColor.AccentAlternate,23);
                LaterArt(_panel,2,0,18,106,106);
                Text(HostTools,0,-103,883,91,23);
                Button(T("Red","Network"),0,-202,381,57,()=>Section(5));
                return;
            }
            Button(T("Copia de seguridad","Backup"),-365,121,347,63,()=>Result(ModPackManager.CreateBackup()!=null));
            Button(T("Exportar","Export"),0,121,347,63,()=>Result(ModPackManager.ExportCurrent()!=null));
            Button(T("Abrir carpeta","Open folder"),365,121,347,63,ModPackManager.OpenImportsFolder,true);
            var packs=ModPackManager.ListPacks();
            if(packs.Count>0)
            {
                _packNumber=Math.Clamp(_packNumber,0,packs.Count-1);
                var file=packs[_packNumber];
                void Next(int d){_packNumber=(_packNumber+d+packs.Count)%packs.Count;Section(3);}
                Button("<",-491,27,96,50,()=>Next(-1),true);
                Button(">",491,27,96,50,()=>Next(1),true);
                Text($"{_packNumber+1} / {packs.Count}     {file.Kind}     {file.WriteTimeUtc.ToLocalTime():g}",0,27,811,55,21);
                var name=MapInput(T("Nombre","Name"),-59,ModPackManager.GetDisplayName(file),80);
                void Import(bool replace)
                {
                    var id=(replace?"replace/":"merge/")+file.Path;
                    if(_confirm!=id){_confirm=id;_notice=replace?T("Se reemplazará la construcción actual. Confirmá para seguir.","This replaces the current build. Confirm to proceed."):T("Confirmá para combinar.","Confirm to merge.");Render(Page.Tools);return;}
                    Result(ModPackManager.ImportPack(file.Path,replace));
                }
                Button(T("Renombrar","Rename"),-365,-158,341,59,()=>Result(ModPackManager.RenamePack(file.Path,name.text.Trim())),true);
                Button(T("Combinar","Merge"),0,-158,341,59,()=>Import(false),true);
                Button(T("Reemplazar","Replace"),365,-158,341,59,()=>Import(true),true);
            }
            else {
                Box(0,-71,1068,239,UIColor.AccentAlternate,22);
                LaterArt(_panel,2,-401,-71,129,129);
                Text(T("Todavía no hay copias guardadas.","No backups yet."),82,-26,732,56,26,true);
                Text(T("Guardá una copia antes de combinar construcciones o reemplazar lo que ya tenés.",
                    "Make a backup before merging builds or replacing your current one."),82,-108,732,87,21,true,UIColor.TextCategory);
            }
            Box(0,-237,1068,2,UIColor.Accent,0);
            Button(_confirm=="clear2"?Loc.T("cfg_clear_yes_all"):_confirm=="clear1"?Loc.T("cfg_clear_yes"):Loc.T("cfg_clear_btn"),
                -130,-316,763,61,()=>{
                    if(_confirm=="clear2"){PlotsMenuUI.ExecuteClearAll();Result(true);return;}
                    _confirm=_confirm=="clear1"?"clear2":"clear1";
                    _notice=T("Se borrarán las construcciones del mod de esta partida.","This clears the mod builds from this save.");
                    Render(Page.Tools);
                },true);
            Button(T("Cancelar","Cancel"),395,-316,234,61,()=>Section(3),true);
        }
        private static void TickBinding()
        {
            if(PlotsMenuUI.Binding==null || Time.frameCount==_captureFrame)return;
            PlotsMenuUI.UpdateKeybindCapture();
            if(PlotsMenuUI.Binding==null)Section(2);
        }
    }
}
#endif
