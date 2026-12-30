#if !WORLDS_ONLY
using System;
using UnityEngine;
using UnityEngine.UI;
using Starlight.UI;
using Starlight.Enums;
using Starlight.Utils;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.UI;
using SlimeCorralSpawn.Spawners;
using Library=SlimeCorralSpawn.SceneBuilder.SceneModelLibrary;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private const string ThemeKey="crb.builder.theme";
        private static readonly StarlightMenuTheme[] Palettes={
            StarlightMenuTheme.Nature, StarlightMenuTheme.Melon, StarlightMenuTheme.Lava,
            StarlightMenuTheme.Snow, StarlightMenuTheme.Starlight,StarlightMenuTheme.Black};
        private static int PaletteIndex=>Math.Clamp(PlayerPrefs.GetInt(ThemeKey,0),0,Palettes.Length-1);
        private static UITheme BuilderTheme()
        {
            var theme=MenuEUtil.GetTheme(Palettes[PaletteIndex])??MenuEUtil.GetTheme(StarlightMenuTheme.Nature);
            if(theme==null)return _worldTheme;
            bool dark=Themes.SlimeTheme.DarkMode || Palettes[PaletteIndex]==StarlightMenuTheme.Black;
            Color accent=theme.AccentColor;
            if(PaletteIndex==0)accent=new Color32(52,145,128,255);
            if(Palettes[PaletteIndex]==StarlightMenuTheme.Black)accent=new Color32(106,130,180,255);
            Color ink=dark?new Color32(243,245,247,255):new Color32(49,53,65,255);
            Color paper=dark?new Color32(28,34,48,255):new Color32(255,251,240,255);
            Color surface=Color.Lerp(paper,accent,dark?.17f:.075f);
            theme.PrimaryColor=Color.Lerp(paper,theme.PrimaryColor,dark?.045f:.09f);
            theme.AccentColor=accent;
            theme.SecondaryColor=surface;
            theme.TextGeneralColor=theme.TextButtonColor=ink;
            theme.AccentAlternateColor=surface;
            theme.TextCategoryColor=Color.Lerp(ink,accent,dark?.32f:.42f);
            ColorBlock Style(ColorBlock b,float amount)
            {
                b.normalColor=Color.Lerp(paper,accent,amount);
                b.highlightedColor=Color.Lerp(b.normalColor,accent,dark?.24f:.22f);
                b.selectedColor=Color.Lerp(b.highlightedColor,accent,.11f);
                b.pressedColor=Color.Lerp(b.normalColor,accent,.46f);
                b.colorMultiplier=1;
                b.fadeDuration=.075f;
                return b;
            }
            Themes.RanchMenuTheme.ApplyBuilder(accent,dark);
            theme.ButtonColors=Style(theme.ButtonColors,dark?.43f:.39f);
            theme.AlternativeButtonColors=Style(theme.AlternativeButtonColors,dark?.15f:.095f);
            return theme;
        }
        private static bool _libraryTools;
        private static void DockActions()
        {
            void Head(int y,string name,int icon){
                LaterArt(_panel,icon,-222,y,42,42);
                Text(name,-57,y,267,43,19,true,UIColor.TextCategory);
            }
            void Tile(int side,int y,int art,string label,Action action){
                var t=Button("",side*124,y,231,75,action,true);
                var root=t.transform.parent.GetComponent<RectTransform>();
                LaterArt(root,art,-78,0,48,48);
                var caption=Label(label,146,60,17,false,UIColor.TextButton);
                caption.Position=new(28,0);
                caption.Render(_theme,_font,root);
            }
            void Pair(int y,string left,string right,Action a,Action b){
                Button(left,-124,y,230,54,a,true);
                Button(right,124,y,230,54,b,true);
            }
            var start=Button("",0,282,484,98,()=>Leave(SceneBuilderTool.StartSceneTool));
            var hero=start.transform.parent.GetComponent<RectTransform>();
            LaterArt(hero,4,-184,0,74,74);
            Text("Scene Tool",-7,299,265,39,25,true);
            Text(T("Colocar, pintar y volar","Place, paint and fly"),23,265,325,34,17,true,UIColor.TextCategory);
            Text(">",201,282,44,47,30);
            if(!_libraryTools){
                Head(183,T("Construcción","Build"),3);
                Tile(-1,115,0,T("Vegetales","Vegetables"),()=>{
                    _zone=ConsumableCatalog.MenuZoneId;_group="Vegetacion";_category=ConsumableCatalog.VegetableCategory;
                    _favorites=false;_advancedScene=false;_query="";_first=0;Render(Page.Tools);
                });
                Tile(1,115,13,T("Generadores","Spawners"),()=>Render(Page.Catalog));
                Tile(-1,25,3,Loc.T("zone_solids"),()=>Leave(()=>{SceneBuilderTool.StartSceneTool();SceneToolGUI.OpenSolids();}));
                Tile(1,25,12,T("Borrar piezas","Delete pieces"),()=>Leave(()=>{SceneBuilderTool.StartSceneTool();SceneBuilderTool.SetToolMode(ToolMode.Delete);}));
                Box(0,-44,469,2,UIColor.Accent,0).raycastTarget=false;
                Head(-93,T("Líquidos","Liquids"),11);
                Button(SceneLiquids.ShapeName(SceneLiquids.SelectedShape)+"  >",136,-93,206,47,()=>{
                    SceneLiquids.SelectedShape=(SceneLiquids.Shape)(((int)SceneLiquids.SelectedShape+1)%4);Render(Page.Tools);
                },true);
                Button(T("Agua","Water"),-124,-168,230,60,()=>Leave(()=>SceneLiquids.Select(false)));
                Button("Lava",124,-168,230,60,()=>Leave(()=>SceneLiquids.Select(true)));
                Pair(-239,T("Quitar agua","Remove water"),T("Quitar lava","Remove lava"),
                    ()=>Leave(()=>{SceneBuilderTool.StartSceneTool();SceneBuilderTool.RemoveLiquid(false);}),
                    ()=>Leave(()=>{SceneBuilderTool.StartSceneTool();SceneBuilderTool.RemoveLiquid(true);}));
                Box(0,-305,469,2,UIColor.Accent,0).raycastTarget=false;
                Button(T("Biblioteca y limpieza   >","Library and cleanup   >"),0,-367,479,62,()=>{_libraryTools=true;Render(Page.Tools);},true);
                Button(T("Guía de construcción","Building guide"),0,-446,479,57,()=>SceneDialog(1),true);
            }else{
                Head(173,T("Biblioteca","Library"),2);
                _lastProcessed=-1;
                _cacheProgress=Text("",133,173,210,52,16);
                Button(T("Guardar modelos","Save models"),0,92,476,66,()=>Library.SaveDetectedToDisk(),true);
                Button(T("Recargar texturas","Reload textures"),0,12,476,66,()=>Library.RefreshTexturesLoaded(),true);
                Button(NativeSceneLoader.Saving?T("Detener","Stop cache"):T("Guardar catálogo","Cache catalog"),0,-68,476,66,()=>{
                    if(NativeSceneLoader.Saving)NativeSceneLoader.CancelSave();else Library.SaveNativeCatalog();Render(Page.Tools);
                },true);
                Head(-167,T("Limpieza","Cleanup"),12);
                Button(T("Vaciar caché","Clear cache"),0,-237,476,58,()=>SceneDialog(-1),true);
                Button(T("Quitar criaturas","Clear creatures"),0,-310,476,58,()=>SceneDialog(-2),true);
                Button(T("<   Herramientas","<   Tools"),0,-435,476,60,()=>{_libraryTools=false;Render(Page.Tools);});
            }
        }
        private static void DockDialog()
        {
            bool reset=_sceneDialog<0,clear=_sceneDialog==-2;
            Text(reset?T("Confirmar","Confirm"):Loc.T("scb_tut_title")+"   "+_sceneDialog+" / 12",0,314,470,110,25);
            Text(reset?Loc.T(clear?"spw_clear_confirm":"scb_del_q"):Loc.T("scb_tut_p"+_sceneDialog),0,-12,451,515,20,true);
            Button(T("Volver","Back"),0,-433,457,60,()=>SceneDialog(0),true,true);
            if(reset)
                Button(T("Confirmar","Confirm"),0,-336,457,62,()=>{
                    if(clear)SpawnerManager.RemoveAllSpawned();else Library.WipeDownloadedAssets();
                    SceneDialog(0);
                });
            else
            {
                if(_sceneDialog>1)Button("<",-128,-336,214,58,()=>SceneDialog(_sceneDialog-1));
                if(_sceneDialog<12)Button(">",128,-336,214,58,()=>SceneDialog(_sceneDialog+1));
            }
        }
    }
}
#endif
