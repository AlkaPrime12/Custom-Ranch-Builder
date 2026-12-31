using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Networking;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class SlimeWardrobe
    {
        internal sealed record Accessory(IdentifiableType Type, FashionSlot Slot);
        static readonly Dictionary<string,Accessory> catalog=new();
        static IdentifiableType[] source;
        internal static IEnumerable<Accessory> Catalog(){
            var items=RanchItems.All();
            if(!ReferenceEquals(items,source)){
                catalog.Clear();
                foreach(var type in items){
                    if(type==null || type.prefab==null || string.IsNullOrEmpty(type.ReferenceId))continue;
                    var accessory=type.prefab.GetComponentInChildren<Fashion>(true);
                    if(accessory!=null && accessory.AttachPrefab!=null)
                        catalog[type.ReferenceId]=new(type,accessory.Slot);
                }
                source=items;
            }
            return catalog.Values;
        }

        internal static void Dress(GameObject actor,SlimeDefinition definition,SlimeDesign previous=null){
            if(Multiplayer.IsClient || SaveData.ModDataManager.IsGuest)return;
            if(!SlimeLibrary.TryDesign(definition,out var design))return;
            if(previous==null && design.Hat=="" && design.FaceWear=="")return;
            var wearer=actor.GetComponentInChildren<AttachFashions>(true);
            if(wearer==null || wearer._slimeModel==null)return;
            var current=wearer.GetAllFashions();
            var next=new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
            bool changed=false;
            if(current!=null)foreach(var type in current){
                if(type==null)continue;
                if(previous!=null && (type.ReferenceId==previous.Hat || type.ReferenceId==previous.FaceWear)){
                    changed=true;continue;
                }
                next.Add(type);
            }
            void Equip(string key,FashionSlot slot){
                if(string.IsNullOrEmpty(key))return;
                var item=MissionItems.Resolve(key);
                var fashion=item?.prefab?.GetComponent<Fashion>();
                if(fashion==null || fashion.Slot!=slot || fashion.AttachPrefab==null)return;
                foreach(var worn in next)if(worn.prefab?.GetComponent<Fashion>()?.Slot==slot)return;
                next.Add(item);changed=true;
            }
            Equip(design.Hat,FashionSlot.TOP);
            Equip(design.FaceWear,FashionSlot.FRONT);
            if(changed)wearer.SetFashions(next);
        }
        internal static void Refresh(SlimeDefinition def,SlimeDesign previous){
            if(Multiplayer.IsClient)return;
            foreach(var app in UnityEngine.Object.FindObjectsOfType<SlimeAppearanceApplicator>()){
                if(app.SlimeDefinition!=def)continue;
                var actor=app.GetComponentInParent<IdentifiableActor>();
                if(actor!=null)Dress(actor.gameObject,def,previous);
            }
        }
    }

    internal static partial class RanchScreen
    {
        static int fashionPage;
        static void Wardrobe(){
            var choices=new List<SlimeWardrobe.Accessory>(SlimeWardrobe.Catalog());
            int pages=Math.Max(1,(choices.Count+11)/12);
            fashionPage=Math.Clamp(fashionPage,0,pages-1);
            void Wear(bool top,string id){
                _draft=top?_draft with{Hat=id}:_draft with{FaceWear=id};
                Render(Page.Wardrobe);
            }
            for(int i=0;i<2;i++){
                bool top=i==0;
                string key=top?_draft.Hat:_draft.FaceWear;
                var type=key==""?null:MissionItems.Resolve(key);
                string slot=top?T("Arriba","Top"):T("Cara","Face");
                Button(slot+"   ·   "+(key==""?"—":MissionItems.Name(type,key)+"   ×"),top?-273:273,299,528,66,()=>Wear(top,""),key=="");
            }
            for(int i=0;i<12 && fashionPage*12+i<choices.Count;i++){
                var item=choices[fashionPage*12+i];
                string key=item.Type.ReferenceId;
                bool top=item.Slot==FashionSlot.TOP;
                bool active=(top?_draft.Hat:_draft.FaceWear)==key;
                int x=(i%3-1)*365,y=186-133*(i/3);
                Button("",x,y,350,117,()=>Wear(top,active?"":key),!active);
                SpriteIcon(MissionItems.Icon(item.Type),x-119,y,78);
                Text(MissionItems.Name(item.Type,key),x+44,y,238,105,20);
            }
            if(choices.Count==0)Text(T("Sin opciones disponibles.","No options available."),0,0,980,60);
            Button("<",-455,-343,147,65,()=>{fashionPage=(fashionPage+pages-1)%pages;Render(Page.Wardrobe);},true);
            Button(T("Volver","Back")+"   ·   "+(fashionPage+1)+" / "+pages,0,-343,685,65,()=>Render(Page.Editor));
            Button(">",455,-343,147,65,()=>{fashionPage=(fashionPage+1)%pages;Render(Page.Wardrobe);},true);
        }
    }
}
