#if !WORLDS_ONLY
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Starlight.UI;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        readonly record struct EditTone(string Id,string Finish,ToneShift Base,int Original,int Role);
        static readonly List<EditTone> tones=new();
        static ToneShift change,renderedShift;
        static int[] colors,renderColors;
        static int Role(string key,int index){
            var name=(key??"").ToLowerInvariant();
            if(name.Contains("flower") || name.Contains("crystal") || name.Contains("lamp"))return 4;
            if(name.Contains("rock") || name.Contains("wall") || name.Contains("cliff"))return 2;
            if(name.Contains("tree") || name.Contains("bush"))return 3;
            if(name.Contains("grass") || name.Contains("floor") || name.Contains("terrain"))return 0;
            return (index%10) switch {9=>4,8=>3,6 or 7=>2,3 or 4 or 5=>1,_=>0};
        }
        static int[] HarmonyColors(){
            var random=System.Random.Shared;
            float hue=random.Next(360);
            int secondary=random.Next(3) switch {0=>38,1=>120,_=>150};
            int accent=secondary==38?190:360-secondary;
            int Swatch(int offset,float s,float v){
                Color32 c=Color.HSVToRGB(((hue+offset+360)%360)/360f,s,v);
                return 1+(c.r<<16)+(c.g<<8)+c.b;
            }
            return new[]{Swatch(0,.42f,.92f),Swatch(-17,.57f,.82f),Swatch(secondary,.31f,.69f),
                Swatch(secondary-13,.5f,.94f),Swatch(accent,.7f,1)};
        }
        static bool pendingTone;
        static int cursorTone;
        static bool toneOpen,compareTone;
        static float toneDue;
        internal static void OpenTone(){
            if(RanchNetwork.ReadOnly || toneOpen)return;
            if(SceneSelection.BuildingCopies){SceneBuilderTool.SetNotice(Loc.T("st_loading"));return;}
            tones.Clear();
            foreach(var uid in SceneSelection.Uids){
                var model=SceneBuilderManager.FindPlacedInternal(uid);
                if(model!=null)tones.Add(new(uid,model.Finish,SceneFinish.ToneOf(model.Finish),model.TintRgb,Role(model.Key,tones.Count)));
            }
            if(tones.Count==0){SceneBuilderTool.SetNotice(T("Seleccioná un modelo de escena","Select a scene model"));return;}
            if(!RanchNavigation.Request(RanchNavigation.Source.Tone))tones.Clear();
        }
        static void TonePanel(){
            toneOpen=true;colors=renderColors=null;change=default;compareTone=false;cursorTone=tones.Count;
            pendingTone=false;toneDue=0;
            Box(0,353,475,82,UIColor.AccentAlternate,20).raycastTarget=false;
            Text(tones.Count+T(" modelos seleccionados"," selected models"),0,369,438,37,23);
            Text(T("Ajustes relativos a cada original","Relative to each original"),0,335,438,32,17,false,UIColor.TextCategory);
            var samples=new Image[12];
            for(int i=0;i<samples.Length;i++){
                float x=(i-5.5f)*38;
                var original=Box(x,274,36,23,UIColor.Accent,6);
                original.raycastTarget=false;original.color=Color.HSVToRGB(i/12f,.72f,.94f);
                samples[i]=Box(x,240,36,34,UIColor.Accent,7);
                samples[i].raycastTarget=false;samples[i].color=original.color;
            }
            void Refresh(){
                pendingTone=true;
                for(int i=0;i<samples.Length;i++){
                    var source=colors==null || compareTone?Color.HSVToRGB(i/12f,.72f,.94f):SlimeLibrary.ColorOf(colors[i*5/12]-1);
                    samples[i].color=compareTone?source:(Color)change.Change((Color32)source);
                }
            }
            Slider Bar(string title,int y,int limit,Action<int> set){
                Text(title,-58,y,342,43,23,true);
                var number=Text("0",174,y,104,43,23,false,UIColor.TextCategory);
                return SliderAt(title,0,y-53,450,-limit,limit,0,v=>{
                    set((int)v);number.text=((int)v).ToString("+0;-0;0");Refresh();
                });
            }
            var hue=Bar(T("Tono","Hue"),170,180,v=>change=change with{Hue=v});
            var saturation=Bar(T("Saturación","Saturation"),43,100,v=>change=change with{Saturation=v});
            var light=Bar(T("Luminosidad","Lightness"),-84,100,v=>change=change with{Lightness=v});
            Il2CppTMPro.TextMeshProUGUI compare=null;
            compare=Button(T("Ver original","View original"),-119,-225,225,56,()=>{
                compareTone=!compareTone;compare.text=compareTone?T("Ver cambios","View changes"):T("Ver original","View original");Refresh();
            },true);
            Button(T("Restablecer","Reset"),119,-225,225,56,()=>{
                hue.value=saturation.value=light.value=0;change=default;compareTone=false;colors=null;
                compare.text=T("Ver original","View original");Refresh();
            },true);
            Button(T("Paleta aleatoria","Random palette"),0,-295,461,52,()=>{
                colors=HarmonyColors();compareTone=false;compare.text=T("Ver original","View original");Refresh();
            });
            Text(T("Ctrl + Z para deshacer después de aplicar","Ctrl + Z to undo after applying"),0,-345,460,34,16,false,UIColor.TextCategory);
            Button(T("Cancelar","Cancel"),-122,-404,218,66,()=>_menu.Close(),true);
            Button(T("Aplicar","Apply"),119,-404,229,66,CommitTone);
        }
        static void TickTone(){
            if(RanchNetwork.ReadOnly){_menu.Close();return;}
            if(cursorTone>=tones.Count){
                if(!pendingTone || Time.unscaledTime<toneDue)return;
                pendingTone=false;renderColors=compareTone?null:colors;renderedShift=compareTone?default:change;
                cursorTone=0;toneDue=Time.unscaledTime+.08f;
            }
            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/400;
            while(cursorTone<tones.Count){
                var edit=tones[cursorTone++];
                var model=SceneBuilderManager.FindPlacedInternal(edit.Id);
                if(model?.LinkedObject!=null && model.Finish==edit.Finish)
                    SceneFinish.ShowTone(model,edit.Base.Plus(renderedShift),renderColors?[edit.Role]);
                if(System.Diagnostics.Stopwatch.GetTimestamp()>=end)break;
            }
        }
        static void CloseTone(){
            if(!toneOpen)return;
            toneOpen=false;
            foreach(var item in tones){
                var model=SceneBuilderManager.FindPlacedInternal(item.Id);
                if(model?.LinkedObject!=null)SceneFinish.Schedule(model);
            }
            tones.Clear();ToneTextures.EndPreview();
        }
        static void CommitTone(){
            if(!toneOpen)return;
            if(RanchNetwork.ReadOnly || change==default && colors==null){_menu.Close();return;}
            var changes=new List<(string uid,string before,string after,int oldTint,int newTint)>();
            var styles=new Dictionary<(string finish,ToneShift shift,int palette),string>();
            foreach(var edit in tones){
                var model=SceneBuilderManager.FindPlacedInternal(edit.Id);
                if(model==null||model.Finish!=edit.Finish)continue;
                int tint=colors?[edit.Role]??edit.Original;
                var key=(edit.Finish,edit.Base.Plus(change),colors==null?-1:tint);
                if(!styles.TryGetValue(key,out var shifted)){
                    shifted=SceneFinish.Shifted(edit.Finish,key.Item2);
                    if(colors!=null)shifted=SceneFinish.Recolored(shifted,tint);
                    styles.Add(key,shifted);
                }
                if(model.TintRgb==edit.Original && (shifted!=edit.Finish || tint!=edit.Original))
                    changes.Add((edit.Id,edit.Finish,shifted,edit.Original,tint));
            }
            void Set(bool forward){
                if(RanchNetwork.ReadOnly)return;
                using var batch=ModDataManager.BeginSceneEdit();
                foreach(var item in changes){
                    var model=SceneBuilderManager.FindPlacedInternal(item.uid);
                    if(model==null || model.Finish!=(forward?item.before:item.after))continue;
                    if(model.TintRgb!=(forward?item.oldTint:item.newTint))continue;
                    SceneFinish.Commit(model,forward?item.after:item.before,forward?item.newTint:item.oldTint);
                }
            }
            if(changes.Count>0){
                Set(true);
                Placement.UndoStack.PushCustom(T("Ajustar color","Adjust color"),()=>Set(false),()=>Set(true));
            }
            _menu.Close();
        }
    }
}
#endif
