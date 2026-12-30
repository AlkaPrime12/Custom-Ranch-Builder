using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using Il2Cpp;
using SlimeCorralSpawn.CustomSlimes;
using Starlight.Networking;
using Starlight.Prism.Lib;

namespace SlimeCorralSpawn.SaveData
{
    // Py8 takes its type snapshot when the session starts. A Prism design can
    // arrive later via the builder. Fill missing entries only for our own types.
    internal static class RanchActors
    {
        static readonly Dictionary<int,IdentifiableType> added=new();
        static Dictionary<int,IdentifiableType> registry;
        static Dictionary<string,int> ids;
        static int count=-1;
        static Dictionary<int,IdentifiableType> FindRegistry()
        {
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic;
            var manager=Type.GetType("SR2MP.GlobalVariables, SR2MP",false)
                ?.GetField("ActorManager",flags|BindingFlags.Static)?.GetValue(null);
            return manager?.GetType().GetField("ActorTypes",flags|BindingFlags.Instance)
                ?.GetValue(manager) as Dictionary<int,IdentifiableType>;
        }

        internal static void Reset()
        {
            if(registry!=null)
                foreach(var row in added)
                    if(registry.TryGetValue(row.Key,out var mapped) && ReferenceEquals(mapped,row.Value))
                        registry.Remove(row.Key);
            registry=null;added.Clear();ids=null;count=-1;
        }

        static IEnumerable<IdentifiableType> LocalTypes()
        {
            foreach(var id in SlimeLibrary.Designs.Keys){
                yield return SlimeLibrary.Find(id);
                yield return SpeciesDiet.Product(id);
            }
            foreach(var item in LargoBook.Items)yield return item.Def;
        }

        static void Add(int key,IdentifiableType type)
        {
            if(registry==null || key<0)return;
            if(registry.TryAdd(key,type))added[key]=type;
            else if(registry.TryGetValue(key,out var existing) && existing!=null &&
                    existing.ReferenceId!=type.ReferenceId)
                ModEntry.LogErrorOnce("CRB.Network.ID."+key,new InvalidOperationException("Conflicto de ID para "+type.ReferenceId));
        }

        internal static string Capture()
        {
            if(!Multiplayer.IsActive || Multiplayer.IsClient)return "{}";
            var table=GameContext.Instance?.AutoSaveDirector?._saveReferenceTranslation;
            if(table==null)return "{}";
            int size=SlimeLibrary.Designs.Count+LargoBook.Items.Count+SpeciesDiet.ProductCount;
            if(size!=count || ids==null || registry==null){
                ids=new();registry??=FindRegistry();count=size;
                foreach(var type in LocalTypes()){
                    if(type==null || !SaveRegistry.IsRegistered(type) || string.IsNullOrEmpty(type.ReferenceId))continue;
                    int key=table.GetPersistenceId(type);
                    if(key>=0){ids[type.ReferenceId]=key;Add(key,type);}
                }
            }
            return JsonSerializer.Serialize(ids);
        }

        internal static void Receive(string json)
        {
            var map=JsonSerializer.Deserialize<Dictionary<string,int>>(json);
            if(!Multiplayer.IsClient || map==null)return;
            registry??=FindRegistry();
            foreach(var type in LocalTypes())
                if(type!=null && !string.IsNullOrEmpty(type.ReferenceId) && map.TryGetValue(type.ReferenceId,out var key))
                    Add(key,type);
        }
    }
}
