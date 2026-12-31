#if !WORLDS_ONLY
using UnityEngine;
using UnityEngine.UI;
using System;
using System.Linq;
using Starlight.UI;
using Starlight.UI.Blueprints;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.UI;
namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static bool pickRegion;
        private static readonly GameSurfaces.Tiles finishTiles=new();
        private static bool _textures;
        private static int partIndex=-1;
        private static (int Id,string Name)[] parts=Array.Empty<(int,string)>();
        private static int PartKey=>partIndex<0?-1:parts[partIndex].Id;
        private static void ChoosePart(int index)
        {
            partIndex=index;
            int tint=SceneFinish.Tint(SceneBuilderManager.FindPlacedInternal(_paintIds[0]),PartKey);
            _paintRgb=tint==0?0xffffff:tint-1;
        }
        private static string[] _paintIds;
        private static int _paintRgb, _materialPage;

        internal static void OpenFinish(bool textures)
        {
            if(SceneSelection.BuildingCopies){SceneBuilderTool.SetNotice(Loc.T("st_loading"));return;}
            _paintIds=SceneSelection.PaintTargets();
            if(_paintIds.Length==0){SceneBuilderTool.SetNotice(T("Seleccioná un modelo de escena","Select a scene model"));return;}
            var p=SceneBuilderManager.FindPlacedInternal(_paintIds[0]);
            if(p==null)return;
            parts=_paintIds.Length==1?SceneFinish.Zones(p.LinkedObject).ToArray():Array.Empty<(int,string)>();
            ChoosePart(-1);
            _textures=textures;
            RanchNavigation.Request(RanchNavigation.Source.Finish);
        }
        private static void CommitFinish(string source,int tint)
        {
            if(SaveData.RanchNetwork.ReadOnly || _paintIds==null)return;
            using var batch=SaveData.ModDataManager.BeginSceneEdit();
            foreach(var id in _paintIds)
            {
                var p=SceneBuilderManager.FindPlacedInternal(id);
                if(p==null)continue;
                SceneFinish.PaintPlaced(p,PartKey,_textures,source,tint);
            }
            _paintIds=null;
            _menu.Close();
        }
        private static void FinishPanel()
        {
            Button("Color",-430,282,218,59,()=>{_textures=false;Render(Page.Finish);},_textures);
            Button(T("Texturas","Textures"),-197,282,218,59,()=>{_textures=true;Render(Page.Finish);},!_textures);
            void StepPart(int d){ChoosePart((partIndex+1+d+parts.Length+1)%(parts.Length+1)-1);Render(Page.Finish);}
            if(parts.Length>0){
                Button("<",-39,282,57,55,()=>StepPart(-1),true);
                Button(">",511,282,57,55,()=>StepPart(1),true);
            }
            Text(partIndex<0?T("Modelo completo","Entire model"):$"{partIndex+1}/{parts.Length}   {parts[partIndex].Name}",234,282,463,59,20);
            Button(T("Restablecer","Reset"),-379,-394,327,57,()=>CommitFinish(null,0),true);
            if(!_textures)
            {
                brushWheel=Place(new TextureUIBlueprintV01{Name="Hue",Size=new(332,332),Position=new(-330,36),
                    Texture=PaintTool.Wheel,CustomColor=Color.white});
                var sample=Box(-489,-194,75,61,UIColor.AccentAlternate,14);
                var input=Place(new InputUIBlueprintV01{Name="Hex",Position=new(-293,-194),Size=new(278,61),
                    FontSize=24,DefaultValue="#"+_paintRgb.ToString("X6"),BackgroundColor=UIColor.AccentAlternate,
                    DisablePlaceHolderAutoTranslation=true}).GetComponentInChildren<Il2CppTMPro.TMP_InputField>(true);
                input.characterLimit=7;
                sample.color=SlimeLibrary.ColorOf(_paintRgb);
                var sliders=new Slider[3];
                void UpdateSample(){
                    sample.color=SlimeLibrary.ColorOf(_paintRgb);
                    input.text="#"+_paintRgb.ToString("X6");
                }
                for(int i=0;i<3;i++){
                    int shift=16-i*8,y=145-i*125;
                    Text("RGB"[i].ToString(),-40,y,70,55);
                    sliders[i]=SliderAt("Finish"+i,273,y,507,0,255,(_paintRgb>>shift)&255,v=>{
                        _paintRgb=(_paintRgb&~(255<<shift))|((int)v<<shift);
                        UpdateSample();
                    });
                }
                wheelChanged=c=>{
                    _paintRgb=Convert.ToInt32(PaintTool.Hex(c),16);
                    for(int i=0;i<3;i++)sliders[i].SetValueWithoutNotify((_paintRgb>>(16-i*8))&255);
                    UpdateSample();
                };
                var warning=Text("",0,-289,989,49,20);
                void ApplyHex(){
                    string value=input.text.Trim().TrimStart('#');
                    if(value.Length==6 && int.TryParse(value,System.Globalization.NumberStyles.AllowHexSpecifier,null,out int rgb))
                        CommitFinish(null,rgb+1);
                    else warning.text=T("Escribí seis dígitos HEX","Enter six hex digits");
                }
                Button(T("Aplicar color","Apply colour"),236,-394,604,57,ApplyHex);
                return;
            }
            NativeGrid(Page.Finish);
        }
        private static void NativeGrid(Page destination)
        {
            bool brush=destination==Page.Brush;
            void Select(string source){
                if(brush){PaintTool.ChooseSurface(source);_menu.Close();}
                else CommitFinish(source,0);
            }
            finishTiles.Clear();
            void Zone(int d){GameSurfaces.Change(d);_materialPage=0;Render(destination);}
            Button("<",-483,181,75,40,()=>Zone(-1));
            Button(">",483,181,75,40,()=>Zone(1));
            Button(GameSurfaces.Title+"   +",0,181,840,40,()=>{pickRegion=!pickRegion;listPage=0;Render(destination);},true);
            if(pickRegion){
                OptionList(GameSurfaces.Regions,GameSurfaces.RegionLabel,k=>{
                    if(k!=null){GameSurfaces.Restore(k);_materialPage=0;}
                    pickRegion=false;Render(destination);
                },()=>Render(destination),116,-394,1040);
                return;
            }
            if(!GameSurfaces.More)_materialPage=Math.Min(_materialPage,Math.Max(0,(GameSurfaces.Count-1)/8));
            finishTiles.First=_materialPage*8;
            for(int i=0;i<8;i++){
                int index=_materialPage*8+i;
                int x=-408+(i%4)*272,y=35-(i/4)*239;
                var root=Place(new ButtonUIBlueprintV01{Name="Finish"+i,Position=new(x,y),Size=new(254,226),
                    CornerRadius=19,ButtonColors=UIColorBlock.AlternativeButtons,OnClick=()=>{
                        var sample=GameSurfaces.Get(index);if(sample!=null)Select(sample.Source);
                    }});
                var image=new TextureUIBlueprintV01{Name="Surface",Texture=Texture2D.whiteTexture,
                    CustomColor=Color.clear,Size=new(166,166),Position=new(0,17)}
                    .Render(_theme,_font,root).GetComponent<RawImage>();
                finishTiles.Add(index,image,Text("...",x,y-88,236,42,18));
            }
            PageArrow("<",13,-394,100,57,()=>{_materialPage=Math.Max(0,_materialPage-1);Render(destination);});
            finishTiles.Counter=PageNumber("...",240,-394,299,52,24);
            PageArrow(">",490,-394,100,57,()=>{if(GameSurfaces.Count>(_materialPage+1)*8){_materialPage++;Render(destination);}});
        }
    }
}
#endif
