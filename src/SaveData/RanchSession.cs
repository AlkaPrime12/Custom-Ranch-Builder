using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SlimeCorralSpawn.CustomSlimes;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.SaveData
{
    // Only session data travels. No filesystem paths, menus, personal return points or preferences.
    internal static class RanchSession
    {
        internal sealed record Rules(bool Creative,bool Structures,bool Plots,bool Houses,bool Hide);
        private static Rules Local()=>new(CreativeMode.Enabled,UI.StructureManager.DebugOneNewbuck,
            Placement.PlotDefinitions.DebugOneNewbuck,Houses.HouseManager.DebugOneNewbuck,Plots.VanillaPlotHider.Enabled);
        private static Rules original;
        private static void Prices(Rules rules){
            UI.StructureManager.DebugOneNewbuck=rules.Structures;
            Placement.PlotDefinitions.DebugOneNewbuck=rules.Plots;
            Houses.HouseManager.DebugOneNewbuck=rules.Houses;
        }
        internal static void End(){
            if(original!=null)Prices(original);
            original=null;
            CreativeMode.Shared=null;Plots.VanillaPlotHider.Shared=null;
            SceneCropHarvest.Remote.Clear();
            NaturalNodes.Seeds.Clear();
            WorldPortals.Clear();
        }
        internal static void Capture(ModSaveData data,Dictionary<string,string> rows){
            rows["cRules"]=JsonSerializer.Serialize(Local());
            rows["cPermits"]=JsonSerializer.Serialize(data.PurchasedLicenses);
            rows["cDisabled"]=JsonSerializer.Serialize(data.DisabledExpansions);
            rows["cWeather"]=JsonSerializer.Serialize(data.RanchWeather);
            try{rows["cTypes"]=RanchActors.Capture();}
            catch(Exception ex){ModEntry.LogErrorOnce("CRB.Network.Types",ex);}
            rows["cFruit"]=JsonSerializer.Serialize(SceneCropHarvest.Attached());
            rows["cNodes"]=JsonSerializer.Serialize(NaturalNodes.Snapshot());
            rows["cPortal"]=JsonSerializer.Serialize(WorldPortals.Link);
        }
        internal static void Apply(ModSaveData copy,Dictionary<string,string> changes){
            if(changes.TryGetValue("cPermits",out var licenses))
                copy.PurchasedLicenses=JsonSerializer.Deserialize<List<PurchasedPlotLicense>>(licenses)??new();
            if(changes.TryGetValue("cDisabled",out var hidden))
                copy.DisabledExpansions=JsonSerializer.Deserialize<List<string>>(hidden);
            if(changes.TryGetValue("cRules",out var json)){
                var rules=JsonSerializer.Deserialize<Rules>(json)??throw new System.IO.InvalidDataException();
                original??=Local();Prices(rules);
                CreativeMode.Shared=rules.Creative;Plots.VanillaPlotHider.Shared=rules.Hide;
            }
            if(changes.TryGetValue("cWeather",out var weather)){
                copy.RanchWeather=JsonSerializer.Deserialize<WeatherProfile>(weather);
                copy.RanchWeather?.Validate();
            }
            if(changes.TryGetValue("cTypes",out var types) && types!=null)
                try{RanchActors.Receive(types);}catch(Exception ex){ModEntry.LogErrorOnce("CRB.Network.Types",ex);}
            if(changes.TryGetValue("cFruit",out var fruit))
                SceneCropHarvest.Remote=fruit==null?new():JsonSerializer.Deserialize<Dictionary<string,long[]>>(fruit)??new();
            if(changes.TryGetValue("cNodes",out var nodes))
                NaturalNodes.Seeds=JsonSerializer.Deserialize<Dictionary<string,NaturalNodes.Seed>>(nodes)??new();
            if(changes.TryGetValue("cPortal",out var link))
                OceanWorlds.ReceivePortal(JsonSerializer.Deserialize<WorldPortals.Connection>(link));
        }
    }
}
