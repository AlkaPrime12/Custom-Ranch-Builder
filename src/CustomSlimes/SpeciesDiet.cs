using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Prism.Creators;
using Starlight.Prism.Data.Appearance;
using Starlight.Prism.Data.Native;
using Starlight.Prism.Lib;
using Starlight.Utils;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Prism builds the list of foods. The game's eat map, not just ProduceIdents,
    // decides which actor each bite creates.
    internal static class SpeciesDiet
    {
        private static readonly Dictionary<Guid,IdentifiableType> Products=new();
        private static readonly Dictionary<IntPtr,IdentifiableType> Rules=new();

        internal static IdentifiableType Product(Guid id)=>Products.GetValueOrDefault(id);
        internal static int ProductCount=>Products.Count;

        internal static void Apply(Guid id,SlimeDefinition definition,SlimeDesign design)
        {
            string key=DesignStore.Key(id);
            var group=Groups.Find(design.Diet=="Nectar"?"NectarFoodGroup":design.Diet+"Group");
            var product=NativePlorts.Find(Enum.Parse<PrismNativePlort>(design.Plort));
            if(group==null || product==null || definition?.Diet==null)throw new InvalidOperationException("Missing native diet");
            var ordinary=product;
            if(design.CustomPlort || design.KeepPlortIds)
            {
                if(!Products.TryGetValue(id,out product) || product==null)
                {
                    product=SpeciesRuntime.Plort(key,design,id);
                    if(product?.prefab==null || !SaveRegistry.IsRegistered(product))
                        throw new InvalidOperationException("Prism did not register the plort");
                    Products[id]=product;
                }
                else
                {
                    LanguageEUtil.SetTranslation(string.IsNullOrWhiteSpace(design.PlortName)?design.Name+" Plort":design.PlortName,"crb."+key+".plort","Actor");
                    var c=SlimeLibrary.ColorOf(design.PlortColor);
                    product.color=c;
                    var colors=new SlimePalette(c,c,c*.7f);
                    foreach(var r in product.prefab.GetComponentsInChildren<UnityEngine.MeshRenderer>(true))
                        foreach(var mat in r.materials)
                            if(mat!=null && SlimeColors.Apply(mat,colors)==0)SlimeColors.Tint(mat,c);
                }
            }
            definition.CanLargofy=design.CustomPlort;
            Rules[definition.Pointer]=design.CustomPlort?product:ordinary;
            var diet=definition.Diet;
            diet.MajorFoodIdentifiableTypeGroups=new[]{group}.ToIl2CppArray();
            diet.ProduceIdents=new[]{product}.ToIl2CppArray();
            PrismSlimeDietCreatorV02.Refresh(definition);
            Repair(definition);
            if(design.CustomPlort || design.KeepPlortIds)
                SpeciesLargos.Register(id,definition,product,SlimeLibrary.Ready);
            ModEntry.LogInfo($"[Prism] {design.Name} -> {Rules[definition.Pointer].ReferenceId} ({diet.EatMap?.Count ?? 0})");
        }

        public static void Repair(SlimeDefinition definition)
        {
            SpeciesLargos.Refresh(definition);
            if(Rules.Count==0 || definition==null || !Rules.TryGetValue(definition.Pointer,out var product) || product==null)return;
            try
            {
                var map=definition.Diet?.EatMap;
                if(map==null)return;
                for(int i=0;i<map.Count;i++)
                {
                    var entry=map[i];
                    if(entry?.EatsIdent==null || entry.BecomesIdent!=null || entry.EatsIdent.IsPlort)continue;
                    if(entry.ProducesIdent==null && entry.Driver!=Il2CppMonomiPark.SlimeRancher.Slime.SlimeEmotions.Emotion.HUNGER)continue;
                    if(entry.ProducesIdent!=null && !entry.ProducesIdent.IsPlort)continue;
                    entry.ProducesIdent=product;
                    if(entry.ProductionCount<1)entry.ProductionCount=1;
                }
            }
            catch(Exception e){ModEntry.LogErrorOnce("SpeciesDiet.Repair",e);}
        }
    }
}
