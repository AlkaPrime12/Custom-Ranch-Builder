using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SlimeCorralSpawn.SaveData;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class MissionSuggestion
    {
        // Explicit editor action only. An ambiguous or incomplete match never
        // replaces an existing objective and never changes a published story.
        static string Key(string s){
            var words=Regex.Matches(s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD),@"[a-z\p{Mn}]+")
                .Select(m=>Regex.Replace(m.Value,@"\p{Mn}","").TrimEnd('s'))
                .Where(w=>w.Length>0 && w!="y" && w!="and" && w!="x" && w!="de");
            var key=string.Join(" ",words);
            return key switch{
                "gallina petrea" or "stony hen" or "chickenstony" or "stonyhen"=>"stony hen",
                "cebolla extrana" or "odd onion" or "oddonion"=>"odd onion",
                _=>key
            };
        }
        internal static WorldDemand[] Parse(string message,Dictionary<string,string> catalog){
            var parts=Regex.Matches(message,@"(?<!\d)(\d+)\s*(?:[x×]\s*)?([^\d]+)");
            if(parts.Count is <1 or >3)return null;
            var result=new List<WorldDemand>();
            var keys=catalog.ToLookup(k=>Key(k.Value),v=>v.Key);
            foreach(Match part in parts){
                if(!int.TryParse(part.Groups[1].Value,out int n) || n is <1 or >99)return null;
                var ids=keys[Key(part.Groups[2].Value)].Distinct().ToArray();
                if(ids.Length!=1 || result.Any(d=>d.Item==ids[0]))return null;
                result.Add(new WorldDemand(ids[0],n));
            }
            return result.ToArray();
        }
    }
}
