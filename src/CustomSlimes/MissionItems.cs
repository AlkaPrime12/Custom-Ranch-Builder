using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Prism.Lib;
using UnityEngine;
using Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class MissionItems
    {
        internal sealed record Choice(string Id,string Name,Sprite Icon,int Filter);
        internal static IdentifiableType Resolve(string key){
            var lookup=GameContext.Instance?.LookupDirector;
            if(lookup!=null && lookup.TryFindIdentifiableTypeByReferenceId(key,out var type) && type!=null)return type;
            foreach(var id in SlimeLibrary.Designs.Keys){
                var product=SpeciesDiet.Product(id);
                if(product!=null && product.ReferenceId==key)return product;
                var slime=SlimeLibrary.Find(id);
                if(slime!=null && slime.ReferenceId==key)return slime;
            }
            return null;
        }
        internal static Sprite Icon(IdentifiableType type){
            if(type==null)return null;
            if(type.icon!=null)return type.icon;
            if(type.Icon!=null)return type.Icon;
            return type.TryCast<SlimeDefinition>()!=null ? Spawners.SpawnerCatalog.Find(type.ReferenceId)?.Icon:null;
        }
        internal static string Name(IdentifiableType type,string fallback){
            if(type==null)return fallback;
            if(SlimeLibrary.Label(type.ReferenceId) is string label)return label;
            try{return type.localizedName?.GetLocalizedString()??type.name;}catch{return type.name;}
        }
        internal static List<Choice> Catalog(){
            var list=new List<Choice>();
            var ids=new HashSet<string>();
            var food=Groups.Find("FoodGroup");
            var resources=Groups.Find("CraftGroup");
            var vac=Groups.Find("VaccableNonLiquids");
            var slimeGroup=Groups.Find("VaccableBaseSlimeGroup");
            var plorts=Groups.Find("PlortGroup");
            foreach(var t in Resources.FindObjectsOfTypeAll<IdentifiableType>()){
                if(t==null || t.IsPlayer || t.prefab==null || string.IsNullOrEmpty(t.ReferenceId))continue;
                int filter=t.IsPlort || plorts?.IsMember(t)==true?3:
                    slimeGroup?.IsMember(t)==true || t.TryCast<SlimeDefinition>() is {IsLargo:false}?1:
                    food?.IsMember(t)==true || t.IsAnimal?2:
                    resources?.IsMember(t)==true || vac?.IsMember(t)==true?4:0;
                if(filter!=0 && !ids.Contains(t.ReferenceId) && Resolve(t.ReferenceId)!=null){
                    var icon=Icon(t);
                    if(icon==null)continue;
                    ids.Add(t.ReferenceId);
                    list.Add(new(t.ReferenceId,Name(t,t.name),icon,filter));
                }
            }
            list.Sort((a,b)=>string.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase));
            return list;
        }
        internal static List<Choice> Speakers(){
            var list=new List<Choice>();
            var ids=new HashSet<string>();
            foreach(var r in Resources.FindObjectsOfTypeAll<RancherDefinition>()){
                if(r==null || r.GetIcon()==null || string.IsNullOrWhiteSpace(r.GetId()) || !ids.Add(r.GetId()))continue;
                string name=r.DebugName;
                try{name=r.GetDefaultName()?.GetLocalizedString()??name;}catch{}
                list.Add(new(r.GetId(),name,r.GetIcon(),0));
            }
            return list;
        }
        internal static RancherDefinition Speaker(string key){
            if(key!=null)foreach(var r in Resources.FindObjectsOfTypeAll<RancherDefinition>())
                if(r!=null && r.GetId()==key)return r;
            return null;
        }
    }
}
