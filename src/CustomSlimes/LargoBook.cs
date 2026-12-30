using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using Il2Cpp;
using Starlight.Prism.Creators;
using Starlight.Prism.Creators.Actions;
using Starlight.Enums.Features;
using Starlight.Utils;
using SlimeCorralSpawn.AreaMaps;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class LargoBook
    {
        internal sealed record Item(Guid Owner,Guid Partner,SlimeDefinition Def,SlimeDesign Default);
        internal static readonly List<Item> Items=new();
        private static readonly Dictionary<string,SlimeDesign> Local=new(), Bundled=new();
        private static readonly HashSet<Guid> Imported=new();
        private static string FileName=>Path.Combine(SlimeLibrary.DirectoryPath,"Pedia","largos.json");
        private static readonly Dictionary<string,SlimeDesign> shared=new();
        internal static void Shared(string id,SlimeDesign d){
            var item=Items.Find(i=>i.Def!=null&&i.Def.ReferenceId==id);
            if(item==null)return;
            if(d==null)shared.Remove(id);else shared[id]=DesignStore.Validate(d);
            Apply(item,Read(item));
        }
        internal static void EndShared(){
            foreach(var id in new List<string>(shared.Keys))
                try{Shared(id,null);}catch(Exception ex){ModEntry.LogErrorOnce("CRB.LargoRestore",ex);}
            shared.Clear();
        }
        internal static SlimeDesign Read(Item i)=>shared.GetValueOrDefault(i.Def.ReferenceId)??Local.GetValueOrDefault(i.Def.ReferenceId)
            ??Bundled.GetValueOrDefault(i.Def.ReferenceId)??i.Default;

        private static void Merge(Dictionary<string,SlimeDesign> into,Dictionary<string,SlimeDesign> source)
        {
            if(source==null)return;
            foreach(var pair in source)
                try{if(pair.Key.Length<=512)into.TryAdd(pair.Key,DesignStore.Validate(pair.Value));}
                catch(ArgumentException e){ModEntry.LogErrorOnce("Largo.Invalid",e);}
        }

        internal static void Load(Dictionary<Guid,SlimeDesign> designs)
        {
            try{
                if(File.Exists(FileName))Merge(Local,JsonSerializer.Deserialize<Dictionary<string,SlimeDesign>>(File.ReadAllText(FileName)));
            }catch(Exception e){ModEntry.LogErrorOnce("Largo.Read",e);}
            try{
                foreach(var map in AreaMapService.ListExpansionsExcept(null,null)){
                    if(map.Species!=null)foreach(var pair in map.Species)
                        try{
                            if(pair.Key!=Guid.Empty && designs.TryAdd(pair.Key,DesignStore.Validate(pair.Value)))Imported.Add(pair.Key);
                        }catch(ArgumentException e){ModEntry.LogErrorOnce("Species.Invalid",e);}
                    Merge(Bundled,map.LargoPages);
                }
            }catch(Exception e){ModEntry.LogErrorOnce("Species.Import",e);}
        }

        // Called on the Unity thread. The archive writer only receives portable records.
        internal static void Capture(AreaMapPackage map)
        {
            map.Species??=new();
            map.LargoPages??=new();
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(map.Story?.Missions!=null)foreach(var letter in map.Story.Missions)
                foreach(var need in letter.Needs)used.Add(need.Item);
            if(map.Weather?.Events!=null)foreach(var edit in map.Weather.Events.Values)
                if(!string.IsNullOrEmpty(edit.Slime))used.Add(edit.Slime);
            if(map.Pieces?.Spawners!=null)foreach(var sp in map.Pieces.Spawners){
                if(sp.Ids!=null)foreach(var id in sp.Ids)used.Add(id);
                if(sp.LargoWith!=null)used.Add(sp.LargoWith);
            }
            foreach(var pair in SlimeLibrary.Designs)
                if(!Imported.Contains(pair.Key)||map.Species.ContainsKey(pair.Key)||used.Contains(SlimeLibrary.Find(pair.Key)?.ReferenceId)||used.Contains(SpeciesDiet.Product(pair.Key)?.ReferenceId))
                    map.Species[pair.Key]=pair.Value;
            foreach(var i in Items){
                string key=i.Def.ReferenceId;
                if(used.Contains(key)||Local.ContainsKey(key)){
                    foreach(var id in new[]{i.Owner,i.Partner})
                        if(SlimeLibrary.Designs.TryGetValue(id,out var d))map.Species[id]=d;
                }
            }
            foreach(var i in Items)
                if(map.Species.ContainsKey(i.Owner)&&(i.Partner==Guid.Empty||map.Species.ContainsKey(i.Partner)))
                    map.LargoPages[i.Def.ReferenceId]=Read(i);
        }

        internal static void Add(Guid id,Guid partner,SlimeDefinition other,SlimeDefinition def)
        {
            string first=SlimeLibrary.Designs[id].Name;
            string second=partner==Guid.Empty?other.name:SlimeLibrary.Designs[partner].Name;
            if(partner==Guid.Empty)try{second=other.localizedName.GetLocalizedString()??second;}catch{}
            string name=first+" + "+second;
            if(name.Length>32)name=first[..Math.Min(13,first.Length)]+" + "+second[..Math.Min(16,second.Length)];
            var item=new Item(id,partner,def,new SlimeDesign{Name=name,Summary="Largo · "+first+" + "+second,
                Slimeology="Combina las características de "+first+" y "+second+".",
                Risks="Evitá que coma plorts de otra especie.",Plortonomics="Produce plorts de ambas especies."});
            Items.Add(item);
            Apply(item,Read(item));
        }
        private static void Apply(Item i,SlimeDesign d)
        {
            var def=i.Def;
            string key="largo."+def.name;
            var info=SpeciesRuntime.Page(key,d with{
                Slimeology=d.Slimeology.Length==0?i.Default.Slimeology:d.Slimeology,
                Risks=d.Risks.Length==0?i.Default.Risks:d.Risks,
                Plortonomics=d.Plortonomics.Length==0?i.Default.Plortonomics:d.Plortonomics});
            var title=LanguageEUtil.AddTranslation(d.Name,"crb."+key+".title","Actor");
            LanguageEUtil.SetTranslation(d.Name,"crb."+key+".title","Actor");
            def.localizedName=title;
            if(PrismPediaCreatorV02.EntryFor(def)==null)
                PrismPediaCreatorV02.CreateFor(def,info,PediaCategoryKind.Slimes,PediaFactSetKind.Slime);
            var entry=PrismPediaCreatorV02.EntryFor(def);
            if(entry!=null){entry._title=title;entry._description=info.Description;}
        }
        internal static void Save(Item i,SlimeDesign draft)
        {
            var d=DesignStore.Validate(draft);
            if(Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("El anfitrión edita las fichas.");
            SaveData.RanchNetwork.Changed();
            string file=FileName;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var updated=new Dictionary<string,SlimeDesign>(Local){[i.Def.ReferenceId]=d};
            File.WriteAllText(file+".tmp",JsonSerializer.Serialize(updated));
            File.Move(file+".tmp",file,true);
            Local[i.Def.ReferenceId]=d;
            Apply(i,d);
        }
    }
}
