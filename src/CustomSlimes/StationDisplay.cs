using UnityEngine;
using UnityEngine.UI;
using Starlight.UI;
using Starlight.UI.Blueprints;
using Starlight.Enums;
using Starlight.Utils;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static RectTransform ScreenFace(Transform parent,Vector3 position,float scale){
            var face=new GameObject("CRB.Screen");
            var rect=face.AddComponent<RectTransform>();
            rect.SetParent(parent,false);
            face.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            rect.sizeDelta=new(520,128);
            rect.localScale=Vector3.one*scale;
            rect.localPosition=position;
            rect.localRotation=Quaternion.Euler(0,180,0);
            return rect;
        }
        static void FaceText(RectTransform face,string text,int x,int y,int w,int h,int font){
            var rect=Label(text,w,h,font,false,UIColor.TextGeneral).Render(MenuEUtil.GetTheme(StarlightMenuTheme.Nature),MenuFonts.ForLanguage(StarlightMenuFont.Native.GetFontTheme()),face);
            rect.anchoredPosition=new(x,y);
            var tmp=rect.GetComponent<Il2CppTMPro.TextMeshProUGUI>();
            tmp.color=Color.white;tmp.raycastTarget=false;tmp.richText=false;
        }
        static void FaceImage(RectTransform face,Sprite sprite,int x,int y,int w,int h,Color tint){
            var node=new GameObject("CRB.Glyph");
            var rect=node.AddComponent<RectTransform>();
            rect.SetParent(face,false);
            rect.anchoredPosition=new(x,y);rect.sizeDelta=new(w,h);
            var image=node.AddComponent<Image>();
            image.sprite=sprite;image.preserveAspect=true;image.color=tint;image.raycastTarget=false;
        }
        internal static GameObject UseHint(Transform parent){
            var face=ScreenFace(parent,Vector3.zero,.0028f);
            FaceImage(face,null,-61,0,58,58,new Color(.43f,.52f,.65f));
            FaceText(face,"F",-61,0,50,54,42);
            FaceText(face,T("USAR","USE"),45,0,137,56,39);
            return face.gameObject;
        }
        internal static void StationDisplay(Transform parent,AreaZoneSaveEntry z,WorldMission m,Sprite signal,Transform anchor,Transform intake){
            var radio=ScreenFace(parent,new Vector3(0,1.23f,.37f),.00255f);
            if(anchor!=null){
                radio.rotation=anchor.rotation;
                radio.position=anchor.position-anchor.forward*.008f;
                float width=Mathf.Min(Mathf.Abs(anchor.lossyScale.x),Mathf.Abs(anchor.lossyScale.y))/Mathf.Max(.001f,parent.lossyScale.x);
                if(width>.08f)radio.localScale=Vector3.one*(Mathf.Clamp(width,.18f,.35f)/125);
            }
            if(signal!=null)FaceImage(radio,signal,0,0,123,125,Color.white);
            else if(m!=null && !z.Accepted)FaceText(radio,"!",0,0,86,102,76);
            if(m==null || !z.Accepted || m.Needs.Length==0 || !MissionRegions.Enough(m))return;
            var face=ScreenFace(parent,new Vector3(3.17f,.57f,1.23f),.0021f);
            face.name="CRB.Delivery";
            if(intake!=null){
                face.rotation=intake.rotation;
                face.position=intake.position-intake.forward*.035f;
            }
            FaceImage(face,null,0,0,540,141,new Color(.17f,.86f,.95f));
            FaceImage(face,null,0,0,528,129,new Color(.035f,.19f,.35f));
            var icon=MissionItems.Speaker(m.RancherId)?.GetIcon();
            if(icon!=null)FaceImage(face,icon,-203,0,99,106,Color.white);
            for(int i=0;i<m.Needs.Length;i++){
                var item=m.Needs[i];int x=-100+i*101;
                var sprite=MissionItems.Icon(MissionItems.Resolve(item.Item));
                if(sprite!=null)FaceImage(face,sprite,x,19,78,78,Color.white);
                FaceText(face,(z.Accepted?z.Delivered[i]:0)+"/"+item.Amount,x,-39,96,38,27);
            }
            if(m.Needs.Length==0)FaceText(face,m.Subject,-4,0,280,90,29);
            FaceImage(face,null,201,0,103,100,z.CanSubmit()?new Color(.1f,.75f,.51f):new Color(.17f,.37f,.54f));
            FaceText(face,z.CanSubmit()?T("F\nEntregar","F\nSubmit"):T("F\nVer","F\nView"),201,0,99,88,21);
        }
    }
}
