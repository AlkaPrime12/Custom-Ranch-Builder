using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Prism.Creators;
using Starlight.Prism.Creators.Actions;
using Starlight.Prism.Data.Native;
using Starlight.Prism.Lib;
using Starlight.Utils;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Prism owns the prefab, appearance, pair index and save ID. Only patch the food
    // table for an exact pair: a regular Pink plort must never identify a CRB slime.
    internal static class SpeciesLargos
    {
        private sealed record Pair(Guid Owner,Guid Partner, SlimeDefinition Base, IdentifiableType Food, SlimeDefinition Result);
        private static readonly Dictionary<IntPtr,List<Pair>> Meals=new();
        private static readonly HashSet<Guid> Created=new();
        private static readonly HashSet<IntPtr> Changed=new();

        private const string Preference="crb.custom.largos";
        private static bool? shared;
        internal static bool Enabled=>shared??(PlayerPrefs.GetInt(Preference,1)!=0);
        internal static void Shared(bool? value){
            if(value==shared)return;
            shared=value;RefreshLive(null,true);
        }
        internal static void Toggle()
        {
            if(Starlight.Networking.Multiplayer.IsClient)return;
            SaveData.RanchNetwork.Changed();
            PlayerPrefs.SetInt(Preference,Enabled?0:1);
            PlayerPrefs.Save();
            RefreshLive(null,true);
        }
        private static readonly Dictionary<Guid,(SlimeDefinition Slime,IdentifiableType Food)> Registered=new();
        private static void Link(Guid id,Guid partner,SlimeDefinition from,IdentifiableType food,SlimeDefinition to)
        {
            if(!Meals.TryGetValue(from.Pointer,out var list))Meals[from.Pointer]=list=new();
            list.Add(new Pair(id,partner,from,food,to));
            Changed.Add(from.Pointer);
        }

        internal static void Register(Guid id,SlimeDefinition custom,IdentifiableType product,bool live)
        {
            if(!Created.Add(id))return;
            int count=0;
            var seen=new HashSet<IntPtr>();
            void Mix(SlimeDefinition other,Guid partner,IdentifiableType food)
            {
                if(other==null || other==custom || other.IsLargo || other.prefab==null || seen.Contains(other.Pointer))return;
                if(partner==Guid.Empty){
                    if(!other.CanLargofy || other.name.StartsWith("Crb",StringComparison.OrdinalIgnoreCase))return;
                    var products=other.Diet?.ProduceIdents;
                    if(products==null)return;
                    foreach(var item in products)if(item!=null && item.IsPlort){food=item;break;}
                }
                if(food==null || food==product)return;
                var first=partner==Guid.Empty || id.CompareTo(partner)<0;
                var a=first?custom:other;
                var b=first?other:custom;
                var largo=PrismLargoCreatorV02.Find(a,b) ?? PrismLargoCreatorV02.Create(a,b,actions:new SlimeActions {
                    CustomSpawnAction=s=>SpeciesRuntime.Schedule(s.Slime)
                });
                if(largo?.prefab==null || !SaveRegistry.IsRegistered(largo))return;
                seen.Add(other.Pointer);
                Link(id,partner,other,product,largo);
                Link(id,partner,custom,food,largo);
                count++;
                try{LargoBook.Add(id,partner,other,largo);}
                catch(Exception ex){ModEntry.LogErrorOnce("Largo.Pedia",ex);}
            }
            foreach(var entry in Registered){
                try{Mix(entry.Value.Slime,entry.Key,entry.Value.Food);}
                catch(Exception e){ModEntry.LogErrorOnce("Largo.Custom."+entry.Key,e);}
            }
            Registered[id]=(custom,product);
            foreach(var kind in Enum.GetValues<PrismNativeBaseSlime>()){
                try{Mix(NativeSlimes.Find(kind),Guid.Empty,null);}
                catch(Exception e){ModEntry.LogErrorOnce("Largo."+kind,e);}
            }
            try{
                var all=GameContext.Instance?.SlimeDefinitions?.Slimes;
                if(all!=null)foreach(var other in all){
                    try{Mix(other,Guid.Empty,null);}
                    catch(Exception e){ModEntry.LogErrorOnce("Largo.Base."+other?.name,e);}
                }
            }catch(Exception e){ModEntry.LogErrorOnce("Largo.Bases",e);}
            ModEntry.LogInfo($"[Prism] {custom.name} · {count} pares de largo.");
            // At startup Starlight commits all expansions together before restoring actors.
            if(live && count>0)
            {
                // The live create/edit path reindexes actors once the new design is visible.
                try{PrismLargoCreatorV02.CommitPairings();}
                catch(Exception e){ModEntry.LogErrorOnce("Largo.Commit",e);}
            }
        }

        internal static void Ready()
        {
            foreach(var list in Meals.Values)if(list.Count!=0)Refresh(list[0].Base);
        }

        internal static void Refresh(SlimeDefinition definition)
        {
            if(definition==null || !Meals.TryGetValue(definition.Pointer,out var pairs))return;
            try
            {
                var map=definition.Diet?.EatMap;
                if(map==null)return;
                foreach(var pair in pairs)
                {
                    if(pair.Result==null || pair.Food==null)continue;
                    bool enabled=Enabled && SlimeLibrary.Designs.TryGetValue(pair.Owner,out var design) && design.CustomPlort &&
                        (pair.Partner==Guid.Empty || SlimeLibrary.Designs.TryGetValue(pair.Partner,out var second) && second.CustomPlort);
                    bool found=false;
                    for(int i=map.Count-1;i>=0;i--)
                    {
                        var entry=map[i];
                        if(entry?.EatsIdent!=pair.Food)continue;
                        if(!enabled){if(entry.BecomesIdent==pair.Result)map.RemoveAt(i);continue;}
                        if(entry.BecomesIdent!=null && entry.BecomesIdent!=pair.Result){found=true;continue;}
                        if(found){if(entry.BecomesIdent==pair.Result)map.RemoveAt(i);continue;}
                        entry.ProducesIdent=null;
                        entry.BecomesIdent=pair.Result;
                        found=true;
                    }
                    if(enabled && !found)map.Add(new SlimeDiet.EatMapEntry {
                        EatsIdent=pair.Food, BecomesIdent=pair.Result, ProductionCount=1,
                        Driver=Il2CppMonomiPark.SlimeRancher.Slime.SlimeEmotions.Emotion.HUNGER,
                        MinDrive=0f
                    });
                }
            }
            catch(Exception e){ModEntry.LogErrorOnce("Largo.Refresh",e);}
        }

        // Existing actors cache the edible ids on Start. Reindex them only on a live edit.
        internal static void RefreshLive(SlimeDefinition custom,bool pairingChanged)
        {
            try
            {
                if(pairingChanged)Ready();
                foreach(var eat in UnityEngine.Object.FindObjectsOfType<SlimeEat>())
                {
                    var type=eat?.SlimeDefinition;
                    if(type!=null && (type==custom || pairingChanged && Changed.Contains(type.Pointer)))
                        eat.CalculateAllEats();
                }
            }
            catch(Exception e){ModEntry.LogErrorOnce("Largo.RefreshLive",e);}
        }
    }
}
