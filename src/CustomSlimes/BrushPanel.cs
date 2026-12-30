#if !WORLDS_ONLY
using System;
using System.Linq;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.Themes;
using Starlight.UI;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static bool _palette,legacy;
        private static int _brushPage;
        private static string _brushSearch="";
        private static Color _brushColour;
        private static RectTransform brushWheel;
        private static Action<Color> wheelChanged;
        internal static bool OpenPalette(bool material)
        {
            _palette=material;
            _brushColour=PaintTool.CurrentColor;
            return RanchNavigation.Request(RanchNavigation.Source.Brush);
        }
        private static void BrushPanel()
        {
            Button(T("Color","Colour"),-360,287,345,61,()=>{_palette=false;Render(Page.Brush);},_palette);
            Button(T("Texturas","Textures"),0,287,345,61,()=>{_palette=true;legacy=false;Render(Page.Brush);},!_palette||legacy);
            Button(T("Clásicos","Classic"),360,287,345,61,()=>{_palette=true;legacy=true;Render(Page.Brush);},!_palette||!legacy);
            if(!_palette)
            {
                brushWheel=Place(new Starlight.UI.Blueprints.TextureUIBlueprintV01{Name="Hue",Size=new(274,274),Position=new(-380,80),Texture=PaintTool.Wheel,CustomColor=Color.white});
                var chip=Box(-129,154,80,114,UIColor.AccentAlternate,22);
                chip.color=_brushColour;
                var code=Text("#"+PaintTool.Hex(_brushColour),-126,58,191,40,19);
                var hex=Place(new Starlight.UI.Blueprints.InputUIBlueprintV01{
                    Name="Hex",Position=new(-402,-124),Size=new(240,57),FontSize=23,CornerRadius=13,
                    DefaultValue=PaintTool.Hex(_brushColour),PlaceHolderContent="#RRGGBB",DisablePlaceHolderAutoTranslation=true,
                    BackgroundColor=UIColor.AccentAlternate}).GetComponentInChildren<Il2CppTMPro.TMP_InputField>(true);
                hex.characterLimit=7;
                Button(T("Aplicar HEX","Apply HEX"),-168,-124,205,55,()=>{
                    string raw=hex.text.Trim().TrimStart('#');
                    if(raw.Length==6 && int.TryParse(raw,System.Globalization.NumberStyles.HexNumber,null,out int val)){
                        _brushColour=SlimeLibrary.ColorOf(val);Render(Page.Brush);
                    }else code.text=T("Usá seis dígitos HEX","Use six hex digits");
                });
                Color.RGBToHSV(_brushColour,out float h,out float s,out float v);
                void Change()
                {
                    _brushColour=Color.HSVToRGB(h,s,v);
                    chip.color=_brushColour;
                    code.text="#"+PaintTool.Hex(_brushColour);hex.text=PaintTool.Hex(_brushColour);
                }
                var sliders=new UnityEngine.UI.Slider[3];int nextSlider=0;
                void Channel(string name,int y,float value,int max,Action<float> set)
                {
                    Text(name,222,y,510,46,20,true);
                    sliders[nextSlider++]=SliderAt(name,245,y-54,525,0,max,Mathf.RoundToInt(value*max),n=>{set(n/max);Change();});
                }
                Channel(T("Tono","Hue"),192,h,360,f=>h=f);
                Channel(T("Saturación","Saturation"),67,s,100,f=>s=f);
                Channel(T("Brillo","Brightness"),-58,v,100,f=>v=f);
                wheelChanged=c=>{
                    Color.RGBToHSV(c,out h,out s,out _);
                    if(v<=0)v=1;
                    sliders[0].SetValueWithoutNotify(h*360);
                    sliders[1].SetValueWithoutNotify(s*100);
                    sliders[2].SetValueWithoutNotify(v*100);
                    Change();
                };
                for(int i=0;i<10;i++)
                {
                    Color c=i<PaintTool.RecentColours.Count?PaintTool.RecentColours[i]:Color.HSVToRGB(i/10f,.72f,.96f);
                    int x=-464+103*i;
                    Button("",x,-237,88,71,()=>{_brushColour=c;Render(Page.Brush);},true);
                    var swatch=Box(x,-237,70,54,UIColor.Accent,12);
                    swatch.color=c;swatch.raycastTarget=false;
                }
                Button(T("Usar color","Use colour"),0,-367,664,76,()=>{PaintTool.ChooseColour(_brushColour);_menu.Close();});
                return;
            }
            if(!legacy){NativeGrid(Page.Brush);return;}
            var input=MapInput(T("Material","Material"),174,_brushSearch,48);
            Button(T("Buscar","Search"),404,104,229,49,()=>{_brushSearch=input.text.Trim();_brushPage=0;Render(Page.Brush);},true);
            Button(T("Todos","All"),167,104,204,49,()=>{_brushSearch="";_brushPage=0;Render(Page.Brush);},true);
            var choices=PaintTool.MatOptions.Where(k=>k.ToString().Contains(_brushSearch,StringComparison.OrdinalIgnoreCase) ||
                PaintTool.NameOf(k).Contains(_brushSearch,StringComparison.OrdinalIgnoreCase)).ToList();
            Text(choices.Count+T(" materiales"," materials"),-285,104,462,47,21,true);
            int pages=Math.Max(1,(choices.Count+11)/12);
            _brushPage=Math.Clamp(_brushPage,0,pages-1);
            for(int i=0;i<12 && 12*_brushPage+i<choices.Count;i++)
            {
                var mat=choices[12*_brushPage+i];
                int x=-409+i%4*273,y=0-i/4*139;
                var title=Button("",x,y,255,125,()=>{PaintTool.ChooseMaterial(mat);_menu.Close();},mat!=PaintTool.CurrentMaterial);
                Preview(title.transform.parent.GetComponent<RectTransform>(),0,17,75,()=>TextureFactory.GetThumb(mat));
                Text(Loc.Current==Loc.Lang.ES?PaintTool.NameOf(mat):FriendlyName(mat.ToString()),x,y-39,235,41,17);
            }
            void Move(int d){_brushPage=(_brushPage+pages+d)%pages;Render(Page.Brush);}
            PageArrow("<",-196,-401,132,53,()=>Move(-1),true);
            PageNumber($"{_brushPage+1} / {pages}",0,-401,198,45,21);
            PageArrow(">",196,-401,132,53,()=>Move(1),true);
        }
        private static void NamePrefab()
        {
            var input=MapInput(T("Nombre","Name"),116,PrefabTool.DraftName,40);
            Text(T("El plano aparecerá en tu biblioteca.","The build will appear in your saved prefabs."),0,2,986,67,23);
            Button(T("Guardar plano","Save prefab"),0,-126,654,74,()=>{
                PrefabTool.SaveDraft(input.text);_menu.Close();
            });
            Button(T("Cancelar","Cancel"),0,-241,340,62,()=>_menu.Close(),true);
        }
    }
}
#endif
