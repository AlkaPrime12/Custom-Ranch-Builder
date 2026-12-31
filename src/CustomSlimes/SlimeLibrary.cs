using System;
using System.Collections.Generic;
using System.IO;
using Il2Cpp;
using SlimeCorralSpawn.Spawners;
using Starlight.Prism.Creators;
using Starlight.Prism.Data.Appearance;
using Starlight.Prism.Data.Native;
using Starlight.Prism.Lib;
using Starlight.Utils;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    /// <summary>CRB library for other expansions. Call from the game thread after Prism initializes.</summary>
    public static class SlimeLibrary
    {
        private static readonly Dictionary<Guid, SlimeDefinition> Registered = new();
        private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Incomplete = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<Guid, SlimeDesign> _designs;
        internal static string DirectoryPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "SlimeRancher2", "SlimeCorralSpawn", "CustomSlimes");
        public static bool Ready { get; private set; }
        internal static readonly List<Guid> Order = new();
        public static IReadOnlyDictionary<Guid, SlimeDesign> Designs { get; private set; }
            = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, SlimeDesign>(new Dictionary<Guid, SlimeDesign>());

        public static SlimeDefinition Find(Guid key) => Registered.GetValueOrDefault(key);
        internal static bool TryDesign(SlimeDefinition def,out SlimeDesign design){
            foreach(var pair in Registered)
                if(pair.Value==def)return Designs.TryGetValue(pair.Key,out design);
            design=null;return false;
        }
        internal static bool IsIncomplete(string id) => Incomplete.Contains(id);
        internal static string Label(string id) => Labels.GetValueOrDefault(id);
        internal static Color ColorOf(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        internal static void Register()
        {
            Ready = false;
            try
            {
                _designs = DesignStore.Read(DirectoryPath, (filename, ex) => ModEntry.LogErrorOnce("Slimes." + filename, ex));
                LargoBook.Load(_designs);
                Designs = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, SlimeDesign>(_designs);
                Order.Clear();
                Order.AddRange(_designs.Keys);
                Order.Sort();
                foreach (var id in Order) RegisterOne(id);
                Ready = true;
                ModEntry.LogInfo($"[Prism V02] CRB slimes: {Registered.Count}/{Order.Count}");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Slimes.Register", ex); }
        }

        // Match only CRB's encoded GUID, never another provider's type.
        internal static bool MissingDesign(string reference)
        {
            const string prefix="SlimeDefinition.ModdedCrb";
            if(!Ready || reference==null || !reference.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)
                || reference.Length!=prefix.Length+36)return false;
            Span<char> hex=stackalloc char[32];
            for(int i=0;i<32;i++)
            {
                int digit=char.ToLowerInvariant(reference[prefix.Length+i])-'a';
                if((uint)digit>=16)return false;
                hex[i]="0123456789abcdef"[digit];
            }
            if(!Guid.TryParseExact(hex,"N",out var id) || _designs.ContainsKey(id))return false;
            return !File.Exists(Path.Combine(DirectoryPath,id.ToString("N")+".json"));
        }
        internal static void Delete(Guid id)
        {
            if(Starlight.Networking.Multiplayer.IsActive)throw new InvalidOperationException("Para eliminar especies, cerrá la sesión multijugador.");
            if(!Ready || !_designs.ContainsKey(id))return;
            var name=id.ToString("N")+".json";
            var def=Find(id);
            bool hadPairings=_designs[id].CustomPlort;
            var reference=def?.ReferenceId ?? ContentNames.SlimeReferenceId(DesignStore.Key(id));
            File.Delete(Path.Combine(DirectoryPath,name));
            var archived=Path.Combine(DirectoryPath,"Archived",name);
            if(File.Exists(archived))File.Delete(archived);
            Incomplete.Add(reference);
            Registered.Remove(id);
            Labels.Remove(reference);
            SpawnerCatalog.Forget(reference);
            SpawnerMenuUI.Forget(reference);
            SpawnerManager.Forget(reference);
            WorldWeather.Forget(reference);
            _designs.Remove(id);
            if(hadPairings)SpeciesLargos.RefreshLive(def,true);
            Order.Remove(id);
        }

        internal static void Edit(Guid id, SlimeDesign draft)
        {
            if(Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("El anfitrión edita las especies compartidas.");
            ApplyDesign(id,draft,true);
            SaveData.RanchNetwork.Changed();
        }
        private static readonly Dictionary<Guid,SlimeDesign> previousDesigns=new();
        internal static void SharedDesign(Guid id,SlimeDesign draft){
            if(!Ready || id==Guid.Empty)return;
            var d=DesignStore.Validate(draft);
            if(_designs.TryGetValue(id,out var prev)){
                if(prev==d)return;
                previousDesigns.TryAdd(id,prev);
                ApplyDesign(id,d,false);
            }else{
                previousDesigns.TryAdd(id,null);
                _designs.Add(id,d);Order.Add(id);RegisterOne(id);
                var def=Find(id);
                if(def!=null)SpawnerCatalog.AddCustom(def,d.Name);
            }
        }
        internal static void EndShared(){
            foreach(var pair in previousDesigns){
                try{
                    if(pair.Value!=null)ApplyDesign(pair.Key,pair.Value,false);
                    else{
                        var def=Find(pair.Key);
                        _designs.Remove(pair.Key);Order.Remove(pair.Key);
                        if(def!=null){
                            SpawnerCatalog.Forget(def.ReferenceId);SpawnerMenuUI.Forget(def.ReferenceId);
                            SpeciesLargos.RefreshLive(def,true);
                        }
                    }
                }catch(Exception ex){ModEntry.LogErrorOnce("CRB.SpeciesRestore",ex);}
            }
            previousDesigns.Clear();
        }
        private static void ApplyDesign(Guid id, SlimeDesign draft,bool persist)
        {
            if(!Ready || !_designs.ContainsKey(id))throw new InvalidOperationException("Unknown design.");
            var previous=_designs[id];
            var design=DesignStore.Validate(draft) with {KeepPlortIds=previous.KeepPlortIds || previous.CustomPlort};
            foreach(var item in _designs)
                if(item.Key!=id && StringComparer.OrdinalIgnoreCase.Equals(design.Name,item.Value.Name))
                    throw new ArgumentException("Duplicate name.");
            if(persist)DesignStore.Write(DirectoryPath,design,id);
            _designs[id]=design;
            var def=Find(id);
            if(def!=null)
            {
                string oldId=ContentNames.SourceModId,oldName=ContentNames.SourceModName;
                try
                {
                    ContentNames.SourceModId=ModEntry.PackageId;
                    ContentNames.SourceModName="Custom Ranch Builder";
                    if(previous.CustomPlort!=design.CustomPlort || previous.Plort!=design.Plort ||
                        previous.Diet!=design.Diet || previous.PlortColor!=design.PlortColor ||
                        previous.PlortName!=design.PlortName || previous.Name!=design.Name)
                    {
                        SpeciesDiet.Apply(id,def,design);
                        SpeciesLargos.RefreshLive(def,previous.CustomPlort!=design.CustomPlort);
                    }
                    if(previous.Hat!=design.Hat || previous.FaceWear!=design.FaceWear)
                        SlimeWardrobe.Refresh(def,previous);
                    var info=SpeciesRuntime.Page(DesignStore.Key(id),design);
                    var entry=PrismPediaCreatorV02.EntryFor(def);
                    if(entry!=null && info.Description!=null)entry._description=info.Description;
                }
                finally{ContentNames.SourceModId=oldId;ContentNames.SourceModName=oldName;}
                Labels[def.ReferenceId]=design.Name;
                SpawnerCatalog.AddCustom(def,design.Name);
            }
        }

        public static Guid Create(SlimeDesign draft)
        {
            if(Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("El anfitrión crea las especies compartidas.");
            SaveData.RanchNetwork.Changed();
            if (!Ready) throw new InvalidOperationException("Prism is not ready.");
            var design = DesignStore.Validate(draft);
            foreach (var saved in _designs.Values)
                if (StringComparer.OrdinalIgnoreCase.Equals(saved.Name, design.Name))
                    throw new ArgumentException("A design with this name already exists.");
            design=design with {KeepPlortIds=false};
            var id = DesignStore.Write(DirectoryPath, design);
            _designs.Add(id, design);
            Order.Insert(0, id);
            RegisterOne(id);
            var definition = Find(id);
            if (definition != null) SpawnerCatalog.AddCustom(definition, design.Name);
            return id;
        }

        private static void ApplyTraits(SlimeAppearance appearance,SlimeDesign design)
        {
            if(appearance==null)return;
            void Part(string choice,params SlimeAppearanceElement.ElementType[] types)
            {
                if(choice=="Base")return;
                bool Match(SlimeAppearanceStructure s)=>s?.Element!=null && Array.IndexOf(types,s.Element.Type)>=0;
                var before=new List<SlimeAppearanceStructure>();
                foreach(var part in appearance.Structures)if(!Match(part))before.Add(part);
                if(choice!="None" && choice!="Glow")
                {
                    var donor=NativeSlimes.Find(Enum.Parse<PrismNativeBaseSlime>(choice))?.AppearancesDefault;
                    if(donor==null || donor.Length==0 || donor[0]==null)return;
                    var parts=new List<SlimeAppearanceStructure>();
                    foreach(var part in donor[0].Structures)if(Match(part))parts.Add(part);
                    if(parts.Count==0)return;
                    var source=UnityEngine.Object.Instantiate(donor[0]);
                    try
                    {
                        source.Structures=parts.ToArray().ToIl2CppArray();
                        appearance.Structures=before.ToArray().ToIl2CppArray();
                        SlimeStructures.Borrow(appearance,source);
                    }
                    finally {UnityEngine.Object.Destroy(source);}
                }
                else appearance.Structures=before.ToArray().ToIl2CppArray();
            }
            Part(design.Ears,SlimeAppearanceElement.ElementType.EARS);
            Part(design.Wings,SlimeAppearanceElement.ElementType.WINGS);
            Part(design.Effect,SlimeAppearanceElement.ElementType.ORBITAL,SlimeAppearanceElement.ElementType.AURA,
                SlimeAppearanceElement.ElementType.SURFACE);
            if(design.Effect=="Glow" && !RadiantGlow.Has(appearance))RadiantGlow.Add(appearance,ColorOf(design.Top));
        }

        private static void RegisterOne(Guid id)
        {
            if (Find(id) != null) return;
            var design = _designs[id];
            string key = DesignStore.Key(id);
            string oldId = ContentNames.SourceModId, oldName = ContentNames.SourceModName;
            try
            {
                // Runtime creations must carry exactly the same Prism tag as startup creations.
                ContentNames.SourceModId = ModEntry.PackageId;
                ContentNames.SourceModName = "Custom Ranch Builder";
                string reference = ContentNames.SlimeReferenceId(key);
                var body = Enum.Parse<PrismNativeBaseSlime>(design.Body);
                var look = Enum.Parse<PrismNativeBaseSlime>(design.Appearance);
                var plort = NativePlorts.Find(Enum.Parse<PrismNativePlort>(design.Plort));
                var food = Groups.Find(design.Diet == "Nectar" ? "NectarFoodGroup" : design.Diet + "Group");
                if (food == null || plort == null || NativeSlimes.Find(body) == null || NativeSlimes.Find(look) == null)
                    throw new InvalidOperationException("Native slime, food or plort unavailable.");
                var colors = new SlimePalette(ColorOf(design.Top), ColorOf(design.Middle), ColorOf(design.Bottom));
                // SDK 6 / C# 10 cannot call a C# 11 required-members constructor directly.
                var pedia=SpeciesRuntime.Page(key,design);

                var radiant=new SlimePalette(Color.Lerp(colors.Top,Color.white,.68f),
                    Color.Lerp(colors.Middle,new Color(1,.79f,.24f),.58f),Color.Lerp(colors.Bottom,colors.Middle,.5f));
                var actions=new Starlight.Prism.Creators.Actions.SlimeActions { CustomSpawnAction=s=>SpeciesRuntime.Schedule(s.Slime) };
                var request = Activator.CreateInstance<SlimeRequest>() with
                {
                    Name = key, DisplayName = LanguageEUtil.AddTranslation(design.Name, "crb." + key, "Actor"),
                    Base = body, AppearanceBase = look, Palette = colors, VacColor = colors.Middle,
                    CanLargofy = design.CustomPlort, Pedia=pedia,
                    Actions=actions,
                    Radiant=design.Radiant ? Activator.CreateInstance<RadiantRequest>() with
                    {
                        Pedia=pedia, AppearanceBase=NativeSlimes.Find(look)?.RadiantBase!=null?look:null,
                        Palette=radiant, Glowing=true, CanSpawnRadiant=true, VacColor=radiant.Middle, Actions=actions
                    } : null
                };
                Incomplete.Add(reference);
                var created = PrismSlimeCreatorV02.Create(request);
                var slime = created?.Definition;
                if (slime == null || slime.prefab == null || created.ReferenceId != reference)
                    throw new InvalidOperationException("Prism did not register the requested slime.");
                try
                {
                    ApplyTraits(created.Appearance,design);
                    if(slime.RadiantBase!=null && slime.RadiantBase!=created.Appearance)
                        ApplyTraits(slime.RadiantBase,design);
                }
                catch(Exception ex){ModEntry.LogErrorOnce("Slime.Traits."+key,ex);}
                SpeciesDiet.Apply(id,slime,design);
                Registered[id] = slime;
                Labels[reference] = design.Name;
                Incomplete.Remove(reference);
                if(Ready && design.CustomPlort)SpeciesLargos.RefreshLive(slime,true);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Slimes.Create." + key, ex); }
            finally
            {
                ContentNames.SourceModId = oldId;
                ContentNames.SourceModName = oldName;
            }
        }
    }
}
