using System;
using Il2CppTMPro;
using Starlight.UI;
using Starlight.UI.Blueprints;
using UnityEngine;
namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static TMP_InputField Field(string label,string value,int y,int h,int limit,Action<string> change)
        {
            Text(label,-411,y,267,h,20,true,UIColor.TextCategory);
            var input=Place(new InputUIBlueprintV01 {
                Name="Species."+label,Position=new(146,y),Size=new(790,h),FontSize=20,CornerRadius=15,
                BackgroundColor=UIColor.AccentAlternate,DefaultValue=value??"",DisablePlaceHolderAutoTranslation=true,
                OnValueChanged=v=>change(v)
            }).GetComponentInChildren<TMP_InputField>(true);
            input.richText=false;input.characterLimit=limit;
            if(h>80){
                input.lineType=TMP_InputField.LineType.MultiLineNewline;
                input.textComponent.enableWordWrapping=true;
                input.textComponent.alignment=TextAlignmentOptions.TopLeft;
            }
            return input;
        }
        private static SlimeDesign PendingDesign()
        {
            var draft=new SlimeDesign();
            foreach(var key in new[]{"crb.pendingProduct","crb.pendingPage"})
            {

                try{
                    var saved=PlayerPrefs.GetString(key,"");
                    if(string.IsNullOrEmpty(saved))continue;
                    var data=DesignStore.Validate(System.Text.Json.JsonSerializer.Deserialize<SlimeDesign>(saved));
                    draft=key=="crb.pendingProduct"?DesignStore.WithProduct(draft,data):draft with{
                        Summary=data.Summary,Slimeology=data.Slimeology,Risks=data.Risks,Plortonomics=data.Plortonomics};
                }catch(Exception ex){ModEntry.LogErrorOnce("Draft.Read",ex);}
            }
            return draft;
        }
        private static void ClearPendingDesign()
        {
            // Unity's IL2CPP DeleteKey wrapper calls a missing ReadOnlySpan method.
            // Draft cleanup must never interrupt "Create and use" after a successful registration.
            try
            {
                PlayerPrefs.SetString("crb.pendingProduct","");
                PlayerPrefs.SetString("crb.pendingPage","");
                PlayerPrefs.Save();
            }
            catch(Exception e){ModEntry.LogErrorOnce("Draft.Clear",e);}
        }
        private static void Journal()
        {
            Field(T("Descripción de Slimepedia","Slimepedia description"),_draft.Summary,275,99,150,s=>_draft=_draft with{Summary=s});
            Field(T("Slimología","Slimeology"),_draft.Slimeology,144,137,480,s=>_draft=_draft with{Slimeology=s});
            Field(T("Riesgos","Rancher risks"),_draft.Risks,-11,137,480,s=>_draft=_draft with{Risks=s});
            Field(T("Plortonomía","Plortonomics"),_draft.Plortonomics,-166,137,480,s=>_draft=_draft with{Plortonomics=s});
            EditorReturn();
        }
        private static void EditorReturn()
        {
            bool product=_page==Page.Product;
            _status=Text(_editId==Guid.Empty?T("Guardá también la especie al terminar.","Save the species when finished."):
                T("Se actualizará el diseño de tu biblioteca.","Updates your library design."),0,-305,1048,54,19);
            Button(T("Volver al editor","Return to editor"),-272,-385,514,66,()=>Render(Page.Editor),true);
            Button(product?T("Guardar preferencia","Save preference"):T("Guardar descripción","Save description"),272,-385,514,66,()=>{
                var clean=DesignStore.Validate(_draft with{Name="Draft"});
                if(_editId!=Guid.Empty && SlimeLibrary.Designs.TryGetValue(_editId,out var existing))
                {
                    SlimeLibrary.Edit(_editId,product?DesignStore.WithProduct(existing,clean):existing with{
                        Summary=clean.Summary,Slimeology=clean.Slimeology,Risks=clean.Risks,Plortonomics=clean.Plortonomics});
                }
                else
                {
                    var blank=new SlimeDesign{Name="Draft"};
                    var data=product?DesignStore.WithProduct(blank,clean):blank with{
                        Summary=clean.Summary,Slimeology=clean.Slimeology,Risks=clean.Risks,Plortonomics=clean.Plortonomics};
                    PlayerPrefs.SetString(product?"crb.pendingProduct":"crb.pendingPage",System.Text.Json.JsonSerializer.Serialize(data));
                    PlayerPrefs.Save();
                }
                Render(Page.Editor);
                _status.text=product?T("Preferencia guardada","Preference saved"):T("Descripción guardada","Description saved");
            });
        }
        private static void Product()
        {
            Button(T("Plort del juego","Game plort"),-275,297,518,64,()=>{_draft=_draft with{CustomPlort=false};Render(Page.Product);},_draft.CustomPlort);
            Button(T("Plort propio","Custom plort"),275,297,518,64,()=>{_draft=_draft with{CustomPlort=true};Render(Page.Product);},!_draft.CustomPlort);
            Selector(T("Modelo","Model"),210,DesignStore.Bases,_draft.Plort,s=>_draft=_draft with{Plort=s});
            if(_draft.CustomPlort)
            {
                Selector("Aura",152,DesignStore.Auras,_draft.Aura,s=>_draft=_draft with{Aura=s});
                Field(T("Nombre del plort","Plort name"),_draft.PlortName,75,62,32,s=>_draft=_draft with{PlortName=s});
                void Palette(int x,bool aura)
                {
                    int color=aura?_draft.AuraColor:_draft.PlortColor;
                    var chip=Box(x-192,-25,113,64,UIColor.Accent,18);
                    var label=Text("",x+56,-25,362,64,22);
                    void Refresh()
                    {
                        label.text=(aura?"Aura":"Plort")+"    #"+color.ToString("X6");
                        chip.color=SlimeLibrary.ColorOf(color);
                    }
                    Refresh();
                    for(int i=0;i<3;i++)
                    {
                        int shift=16-i*8,y=-100-i*63;
                        Text("RGB"[i].ToString(),x-219,y,46,52,21);
                        SliderAt((aura?"Aura":"Plort")+i,x+37,y,391,0,255,(color>>shift)&255,v=>{
                            color=(color&~(255<<shift))|((int)v<<shift);
                            _draft=aura?_draft with{AuraColor=color}:_draft with{PlortColor=color};
                            Refresh();
                        });
                    }
                }
                Palette(-278,false);Palette(278,true);
            }
            else Text(T("El slime produce el plort del modelo elegido.","The slime produces the selected model’s regular plort."),0,5,957,86,24);
            EditorReturn();
        }
    }
}
