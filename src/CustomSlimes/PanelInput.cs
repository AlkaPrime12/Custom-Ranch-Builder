using System.Collections.Generic;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static readonly List<TMP_InputField> fields=new();
        static RectTransform previousPanel;
        static TMP_InputField writing;
        static System.Action capsKey,spaceKey,eraseKey,doneKey;
        static int keyFrame;
        static void KeyboardShortcuts(){
            if(Time.frameCount==keyFrame || !Application.isFocused || !RanchNavigation.Active ||
               Starlight.Utils.MenuEUtil.isAnyPopUpOpen || !GamepadHelper.Available)return;
            if(!writing){CloseKeys();return;}
            if(GamepadHelper.Down(GamepadHelper.Btn.West))eraseKey?.Invoke();
            else if(GamepadHelper.Down(GamepadHelper.Btn.North))doneKey?.Invoke();
            else if(GamepadHelper.Down(GamepadHelper.Btn.L1))capsKey?.Invoke();
            else if(GamepadHelper.Down(GamepadHelper.Btn.R1))spaceKey?.Invoke();
        }
        static void CloseKeys(){
            capsKey=spaceKey=eraseKey=doneKey=null;
            if(!previousPanel)return;
            if(_panel){_panel.gameObject.SetActive(false);Object.Destroy(_panel.gameObject);}
            _panel=previousPanel;previousPanel=null;
            _panel.gameObject.SetActive(true);
            if(writing)writing.Select();
            writing=null;
        }
        static void Keys(TMP_InputField field){
            if(!field || previousPanel)return;
            writing=field;keyFrame=Time.frameCount;
            field.DeactivateInputField();
            string value=field.text??"";
            bool upper=false;
            var keyboard=new PanelUIBlueprintV01{Name="CRB.Keyboard",Size=new(1030,676),Color=UIColor.Primary,CornerRadius=28}
                .Render(_theme,_font,_menu.transform);
            float scale=Mathf.Max(.01f,UIBlueprint.ScaleFactor);
            keyboard.localScale=Vector3.one*Mathf.Min(1f,(Screen.height/scale-32)/676,(Screen.width/scale-32)/1030);
            previousPanel=_panel;_panel=keyboard;
            previousPanel.gameObject.SetActive(false);
            var line=Text(value,0,254,900,110,22,true);
            var letters=new List<TextMeshProUGUI>();
            string chars="1234567890qwertyuiopasdfghjklñzxcvbnm.,-áéíóúü!?()";
            for(int i=0;i<chars.Length;i++){
                char key=chars[i];
                letters.Add(Button(key.ToString(),(i%10-4.5f)*93,146-i/10*74,81,62,()=>{
                    if(field.characterLimit>0&&value.Length>=field.characterLimit)return;
                    value+=upper?char.ToUpperInvariant(key):key;line.text=value;
                },true));
            }
            Button("Aa",-390,-249,135,64,capsKey=()=>{
                upper=!upper;
                for(int i=0;i<letters.Count;i++)letters[i].text=(upper?char.ToUpperInvariant(chars[i]):chars[i]).ToString();
            },true);
            Button(T("Espacio","Space"),-187,-249,245,64,spaceKey=()=>{
                if(field.characterLimit<=0||value.Length<field.characterLimit)value+=" ";
                line.text=value;
            },true);
            Button(T("Borrar","Delete"),41,-249,184,64,eraseKey=()=>{
                if(value.Length>0)value=value[..(value.Length-(value.Length>=2 && char.IsSurrogatePair(value,value.Length-2)?2:1))];
                line.text=value;
            },true);
            Button(T("Listo","Done"),306,-249,305,64,doneKey=()=>{CloseKeys();if(field)field.text=value;});
            var names=PadLabels(GamepadHelper.Layout);
            Text(names.left+"   Aa      ·      "+names.right+"   "+T("Espacio","Space")+"      ·      "+
                names.west+"   "+T("Borrar","Delete")+"      ·      "+names.north+"   "+T("Listo","Done"),0,-307,941,34,17,false,UIColor.TextCategory);
            letters[0].GetComponentInParent<UnityEngine.UI.Button>()?.Select();
        }
        static void FocusField(TMP_InputField input){
            var events=EventSystem.current;
            if(events)events.SetSelectedGameObject(input.gameObject);
            input.Select();input.ActivateInputField();
        }
        static void PanelInput(){
            if(!Application.isFocused||!RanchNavigation.Active||Starlight.Utils.MenuEUtil.isAnyPopUpOpen)return;
            if(_page==Page.MapEdit){MapEditorInput();return;}
            var events=EventSystem.current;
            bool click=InputHelper.GetMouseButtonDown(0);
            var pointer=click?InputHelper.GetMousePosition():Vector2.zero;
            var canvas=click?_panel.GetComponentInParent<Canvas>():null;
            var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            bool Contains(RectTransform rect)=>RectTransformUtility.RectangleContainsScreenPoint(rect,pointer,camera);
            bool editing=false;
            var selected=events?events.currentSelectedGameObject:null;
            bool pad=GamepadHelper.Available;
            bool north=pad && GamepadHelper.Down(GamepadHelper.Btn.North);
            for(int i=0;i<fields.Count;i++){
                var f=fields[i];
                if(!f||!f.isActiveAndEnabled)continue;
                bool focused=f.isFocused;
                editing|=focused;
                if(north && (focused || selected==f.gameObject)){Keys(f);return;}
                if(click&&Contains(f.GetComponent<RectTransform>())){FocusField(f);return;}
                if(focused&&InputHelper.GetKeyDown(KeyCode.Tab)){
                    for(int j=1;j<=fields.Count;j++){
                        var next=fields[(i+j)%fields.Count];
                        if(next && next.isActiveAndEnabled && next.interactable){FocusField(next);break;}
                    }
                    return;
                }
            }
#if !WORLDS_ONLY
            if(pad && !click && !editing && UI.PlotsMenuUI.Binding==null && ControllerShortcuts(north))return;
#endif
            if(pad && events && (!selected || !selected.transform.IsChildOf(_panel)) &&
                (GamepadHelper.LeftStick.sqrMagnitude>.15f||GamepadHelper.DPadDown()!=Vector2.zero||GamepadHelper.Down(GamepadHelper.Btn.South))){
                foreach(var first in _panel.GetComponentsInChildren<Selectable>()){
                    if(first && first.IsInteractable()){first.Select();break;}
                }
            }
#if !WORLDS_ONLY
            if(toneOpen)return;
            if(!editing && InputHelper.CtrlHeld && InputHelper.GetKeyDown(KeyCode.U) && SceneSelection.HasAny && (_page==Page.Home||Docked)){
                Leave(OpenTone);return;
            }
            if(BoxSelection.Pending(true)){BoxSelection.Update(ModEntry.GetMainCamera(),true);return;}
            if(!click||(!Docked && _page!=Page.Home)||Contains(_panel)||SaveData.RanchNetwork.ReadOnly)return;
            var cam=ModEntry.GetMainCamera();
            if(!cam)return;
            var hit=SceneBuilderTool.PickPlaced(cam,pointer);
            BoxSelection.Start(true,hit);
#endif
        }
    }
}
