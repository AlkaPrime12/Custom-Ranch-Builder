using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.SaveData;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Address keys only. The conversation scene and its assets may not be resident in a custom world.
    internal static class CallArt
    {
        const string Provider="3fc55d83952864a468bb79d779521ea9";
        static readonly Dictionary<string,string[]> Poses=new(){
            ["Viktor"]=new[]{"eba2c77ffb7735041a2c320b4f1024fa","1c5d63cb1e31bb94181c6cd1c9b9e906","fb77cb190cec95649b2cba5ebfa20b06","3b87cb0be8db52846bc049159dc60669","0f4fc73af3a33474bb7f3e03feb4b129","9d8053fa61d896c4aa26205278d4d0f9"},
            ["Ogden"]=new[]{"a1c18b93bbb43c142847e2f98b7a7185","4e3a8353441c19248b641fe547b4fcc1","1e65772f74be4874fb091c12376bfec8","6fd61d2b35c09b442977e42c279392b8"},
            ["Thora"]=new[]{"860c6955d7684d84db7c757e8cdf2bb6","df818f4e409351445ad4f494b6ea4ff7","0126e37cc53e47243b11d964b14d3213","0b52bd93da3945f43a86130bd8eac7f5"},
            ["Mochi"]=new[]{"3a51b58d4c26ada4f90394d5f1754775","d5e136b41996ec54eba82a6b0b0b8f38","35e6daae7a433fc49bcb31fbff0cde29","9847b5813f0761a47b73ec146ad077ed"},
            ["Gigi"]=new[]{"e9328ff45704f634cafaf1596a2ce2ea","35963145468eded4e98e5794bd6d4551","c4b95e30d491b464589a53fe206cca7b","64684ba28795b19429b444aa34faf10c"},
            ["Bob"]=new[]{"6c6b5f79d6b76b94dac92a273c8dd16f","c561a3bfe8efefa4c9c0b572ceec6ecc","05153495b78179d49b4aaab4f0bebf50","f2e408f642a6f99418657c20cebff09a"},
            ["Caretaker"]=new[]{"29771135a86d451478b4ce48af6145c8"},
        };
        static readonly Dictionary<string,AsyncOperationHandle<Object>> pending=new();
        static readonly HashSet<string> failed=new();
        static Object Load(string id){
            if(failed.Contains(id))return null;
            try{
                if(!pending.TryGetValue(id,out var handle)){
                    handle=Addressables.LoadAssetAsync<Object>((Il2CppSystem.String)id);
                    pending.Add(id,handle);
                }
                if(!handle.IsDone)return null;
                if(handle.Status==AsyncOperationStatus.Succeeded)return handle.Result;
                failed.Add(id);
            }catch(Exception ex){failed.Add(id);ModEntry.LogErrorOnce("Intercom.Load",ex);}
            return null;
        }
        internal static void Clear(){
            foreach(var h in pending.Values)if(h.IsValid())Addressables.Release(h);
            pending.Clear();failed.Clear();
        }
        internal static RancherArtAssetProvider Source()=>Load(Provider)?.TryCast<RancherArtAssetProvider>();
        internal static bool Loading(){
            foreach(var handle in pending.Values)if(handle.IsValid() && !handle.IsDone)return true;
            return false;
        }
        internal static RancherArt Pose(RancherDefinition who,int index){
            if(!who)return null;
            var name=who.name+" "+who.GetId()+" "+who.DefaultArt?.name;
            foreach(var pair in Poses)if(name.Contains(pair.Key,StringComparison.OrdinalIgnoreCase))
                return Load(pair.Value[index%pair.Value.Length])?.TryCast<RancherArt>();
            return null;
        }
        internal static void Warm(WorldMission m){
            if(m==null)return;
            Source();
            var who=MissionItems.Speaker(m.RancherId);
            for(int i=0;i<Math.Min(m.Lines.Length+1,6);i++)Pose(who,i);
        }
    }
}
