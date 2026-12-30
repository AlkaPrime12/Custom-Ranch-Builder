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
        readonly record struct EditTone(string Id,string Finish,ToneShift Base);
        static readonly List<EditTone> tones=new();
        static ToneShift change,renderedShift;
        static bool pendingTone;
        static int cursorTone;
        static bool toneOpen,compareTone;
        static float toneDue;
        internal static void OpenTone(){
            if(RanchNetwork.ReadOnly || toneOpen)return;
            tones.Clear();
            foreach(var uid in SceneSelection.Uids){
                var model=SceneBuilderManager.FindPlacedInternal(uid);
                if(model?.LinkedObject!=null)tones.Add(new(uid,model.Finish,SceneFinish.ToneOf(model.Finish)));
            }
            if(tones.Count==0){SceneBuilderTool.SetNotice(T("Seleccioná un modelo de escena","Select a scene model"));return;}
            if(!RanchNavigation.Request(RanchNavigation.Source.Tone))tones.Clear();
        }
        static void TonePanel(){
            toneOpen=true;change=default;compareTone=false;cursorTone=tones.Count;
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
                for(int i=0;i<samples.Length;i++)samples[i].color=compareTone?Color.HSVToRGB(i/12f,.72f,.94f):
                    (Color)change.Change((Color32)Color.HSVToRGB(i/12f,.72f,.94f));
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
                hue.value=saturation.value=light.value=0;change=default;compareTone=false;
                compare.text=T("Ver original","View original");Refresh();
            },true);
            Text(T("Ctrl + Z para deshacer después de aplicar","Ctrl + Z to undo after applying"),0,-301,460,55,17,false,UIColor.TextCategory);
            Button(T("Cancelar","Cancel"),-122,-404,218,66,()=>_menu.Close(),true);
            Button(T("Aplicar","Apply"),119,-404,229,66,CommitTone);
        }
        static void TickTone(){
            if(RanchNetwork.ReadOnly){_menu.Close();return;}
            if(cursorTone>=tones.Count){
                if(!pendingTone || Time.unscaledTime<toneDue)return;
                pendingTone=false;renderedShift=compareTone?default:change;
                cursorTone=0;toneDue=Time.unscaledTime+.08f;
            }
            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/400;
            while(cursorTone<tones.Count){
                var edit=tones[cursorTone++];
                var model=SceneBuilderManager.FindPlacedInternal(edit.Id);
                if(model?.LinkedObject!=null && model.Finish==edit.Finish)
                    SceneFinish.ShowTone(model,edit.Base.Plus(renderedShift));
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
            if(RanchNetwork.ReadOnly || change==default){_menu.Close();return;}
            var changes=new List<(string uid,string before,string after)>();
            foreach(var edit in tones){
                var model=SceneBuilderManager.FindPlacedInternal(edit.Id);
                if(model==null||model.Finish!=edit.Finish)continue;
                var shifted=SceneFinish.Shifted(edit.Finish,edit.Base.Plus(change));
                if(shifted!=edit.Finish)changes.Add((edit.Id,edit.Finish,shifted));
            }
            void Set(bool forward){
                if(RanchNetwork.ReadOnly)return;
                foreach(var item in changes){
                    var model=SceneBuilderManager.FindPlacedInternal(item.uid);
                    if(model==null || model.Finish!=(forward?item.before:item.after))continue;
                    model.Finish=forward?item.after:item.before;
                    SceneBuilderManager.PersistPlaced(model);
                    if(!toneOpen)SceneFinish.Schedule(model);
                }
                WorldMapLayer.Dirty();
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
