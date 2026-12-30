using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.World.ResourceNode;
using Starlight.Networking;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    // Only placed instances get an IdHandler. Thumbnails and ghosts use stripped
    // meshes from the same definition, so inspection cannot create any resources.
    internal static class NaturalNodes
    {
        private static readonly Dictionary<string,ResourceNodeDefinition> definitions=new();
        private static readonly Dictionary<string,string> titles=new();
        private static readonly Dictionary<string,PlacedSceneModel> placed=new();
        private static readonly List<string> order=new();
        private static int cursor;
        private static float scanAt,tickAt;
        private static IntPtr indexed;
        internal static bool IsNode(string zone,string key)=>ConsumableCatalog.IsConsumableZone(zone)&&GrowerIds.IsNode(key);
        internal static string Title(string key)=>titles.GetValueOrDefault(key)??key[GrowerIds.NodePrefix.Length..];

        // A node prefab may originate from another loaded scene, with a second
        // Unity object for the same reference ID. Py8 and PullWorld require the
        // exact object in the current save translation table.
        internal static IdentifiableType Resolve(string id)
        {
            if(string.IsNullOrWhiteSpace(id))return null;
            var table=GameContext.Instance?.AutoSaveDirector?._saveReferenceTranslation?._identifiableTypeLookup;
            if(table!=null && table.TryGetValue(id,out var type) && type!=null &&
                Starlight.Prism.Lib.SaveRegistry.IsRegistered(type))return type;
            var found=Starlight.Utils.LookupEUtil.GetIdentifiableTypeByRefID(id);
            return found!=null && Starlight.Prism.Lib.SaveRegistry.IsRegistered(found) ? found : null;
        }

        private static readonly Dictionary<string,ResourceNodeDefinition> resolved=new();
        private static ResourceNodeDefinition ForPlacement(string key, ResourceNodeDefinition original)
        {
            if(resolved.TryGetValue(key,out var ready) && ready!=null)return ready;
            var sources=original.Resources;
            if(sources==null || sources.Length==0)return null;
            ResourceNodeDefinition clone=null;
            for(int i=0;i<sources.Length;i++){
                var source=sources[i];
                var raw=source?.ResourceIdentifiableType;
                if(raw!=null && Starlight.Prism.Lib.SaveRegistry.IsRegistered(raw))continue;
                var canonical=Resolve(raw?.ReferenceId);
                if(canonical==null){
                    if(clone!=null)UnityEngine.Object.Destroy(clone);
                    if(warned.Add(key))ModEntry.LogInfo("[Recursos] Sin ID de guardado, se pospone "+key);
                    return null;
                }
                clone??=UnityEngine.Object.Instantiate(original);
                // Replace the entry itself. Never write through a shared array element.
                clone._resources[i]=new ResourceSpawnerDefinition.WeightedResourceEntry{
                    ResourceIdentifiableType=canonical,Weight=source.Weight,MinimumAmount=source.MinimumAmount};
            }
            return resolved[key]=clone??original;
        }
        private static readonly HashSet<string> warned=new();

        internal static void CheckSavedNodes()
        {
            var models=SceneContext.Instance?.GameModel?.resourceNodeSpawnerModels;
            if(models==null)return;
            foreach(var pair in models){
                if(pair.Key==null || !pair.Key.StartsWith("crbNode_",StringComparison.Ordinal))continue;
                var list=pair.Value?.resourcesToSpawn;
                if(list==null)continue;
                for(int i=list.Count-1;i>=0;i--){
                    var item=list[i];
                    if(item!=null && Starlight.Prism.Lib.SaveRegistry.IsRegistered(item))continue;
                    var valid=Resolve(item?.ReferenceId);
                    if(valid!=null)list[i]=valid;
                    else {
                        // Unregistered drops cannot be serialized. Keep the node and
                        // every valid roll, and let its next native cycle refill it.
                        list.RemoveAt(i);
                        ModEntry.LogInfo("[Recursos] Recurso sin ID omitido en "+pair.Key);
                    }
                }
            }
        }

        internal static void Discover()
        {
            var model=SceneContext.Instance?.GameModel;
            if(model==null || model.Pointer==indexed || Time.unscaledTime<scanAt || model.expectingPush)return;
            scanAt=Time.unscaledTime+2;
            var list=model.resourceNodeDefinitions?.items;
            if(list==null||list.Count==0)return;
            definitions.Clear();titles.Clear();resolved.Clear();warned.Clear();
            foreach(var definition in list)
            {
                if(definition==null || definition.NodePrefabObjects==null || definition.NodePrefabObjects.Length==0)continue;
                var prefabs=definition.NodePrefabs;
                if(prefabs==null||prefabs.Length==0||prefabs[0]==null)continue;
                var token=definition.ReferenceId;
                if(string.IsNullOrWhiteSpace(token))token=definition.name;
                var key=GrowerIds.NodePrefix+new string(token.Where(c=>char.IsLetterOrDigit(c)||c=='-'||c=='_').Take(59).ToArray());
                if(!GrowerIds.IsNode(key)||!definitions.TryAdd(key,definition))continue;
                string label=definition.name;
                var sources=definition.Resources;
                if(sources!=null&&sources.Length>0&&sources[0]?.ResourceIdentifiableType!=null)
                    label=sources[0].ResourceIdentifiableType.name;
                titles[key]=label.Replace("ResourceNode","").Replace("Definition","").Replace("Craft","").Trim('_',' ');
                if(titles[key].Equals("Sand",StringComparison.OrdinalIgnoreCase)||titles[key].Equals("SilkySand",StringComparison.OrdinalIgnoreCase))titles[key]="Silky Sand";
                if(titles[key].Length==0)titles[key]=definition.name;
                titles[key]=System.Text.RegularExpressions.Regex.Replace(titles[key],"(?<=[a-z])(?=[A-Z])"," ");
                SceneModelLibrary.TryAddIndexEntry(ConsumableCatalog.ZoneId,key,ConsumableCatalog.NaturalCategory);
            }
            if(definitions.Count!=0){
                indexed=model.Pointer;
                ModEntry.LogInfo("[Recursos] "+definitions.Count+" generadores nativos disponibles.");
            }
        }
        internal static GameObject Preview(string key){
            Discover();
            return definitions.TryGetValue(key,out var d)&&d!=null?d.NodePrefabs[0]?.gameObject:null;
        }
        internal static GameObject Root(string key,Vector3 pos,Quaternion rot,Vector3 scale){
            if(Preview(key)==null)return null;
            var go=new GameObject("SCS_"+key);
            go.transform.SetPositionAndRotation(pos,rot);
            go.transform.localScale=scale;
            return go;
        }

        internal static void Track(PlacedSceneModel p, GameObject go){
            if(string.IsNullOrEmpty(p.UniqueId))return;
            if(go==null){
                if(placed.GetValueOrDefault(p.UniqueId)==p){placed.Remove(p.UniqueId);order.Remove(p.UniqueId);}
                return;
            }
            if(!placed.ContainsKey(p.UniqueId))order.Add(p.UniqueId);
            placed[p.UniqueId]=p;
        }

        private static ResourceNodeDirector Director(Vector3 position){
            ResourceNodeDirector best=null;
            float distance=float.PositiveInfinity;
            var all=ResourceNodeDirector.AllResourceDirectors;
            if(all!=null)foreach(var d in all){
                if(d==null || !d.isActiveAndEnabled || d.NodeSpawners==null)continue;
                float ds=(d.transform.position-position).sqrMagnitude;
                if(ds<distance){distance=ds;best=d;}
            }
            return best;
        }

        // SR2MP may receive its initial resource packet before the corresponding CRB
        // world is constructed. Seed only an empty guest model. Live harvesting,
        // yields, shaking and respawns stay under native ResourceNode / SR2MP control.
        internal sealed record Seed(string Key,int Variant,int State,double Until,string[] Resources);
        internal static Dictionary<string,Seed> Seeds=new();
        internal static Dictionary<string,Seed> Snapshot(){
            var result=new Dictionary<string,Seed>();
            foreach(var (id,p) in placed){
                if(p.LinkedObject==null)continue;
                var model=p.LinkedObject.GetComponent<ResourceNodeSpawner>()?._model;
                if(model?.resourceNodeDefinition==null||!double.IsFinite(model.despawnAtWorldTime))continue;
                var resourceIds=new List<string>();
                if(model.resourcesToSpawn!=null)foreach(var item in model.resourcesToSpawn)
                    if(item!=null)resourceIds.Add(item.ReferenceId);
                result[id]=new(p.Key,model.resourceNodeVariantIndex,(int)model.nodeState,model.despawnAtWorldTime,resourceIds.ToArray());
            }
            return result;
        }

        private static void Update(PlacedSceneModel p){
            var go=p.LinkedObject;
            if(go==null||!go.activeInHierarchy||p.Editing||!definitions.TryGetValue(p.Key,out var def)||def==null)return;
            def=ForPlacement(p.Key,def);
            if(def==null)return;
            var scene=SceneContext.Instance;
            var spawner=go.GetComponent<ResourceNodeSpawner>();
            if(spawner==null){
                var director=Director(p.Position);
                if(director==null)return;
                go.SetActive(false);
                try{
                    go.transform.SetParent(director.transform,true);
                    spawner=go.AddComponent<ResourceNodeSpawner>();
                    spawner._id="crbNode_"+p.UniqueId;
                    spawner._resourceNodeDefinitions=new[]{def};
                }finally{go.SetActive(true);}
                if(spawner._model==null)scene.GameModel.RegisterResourceNodeSpawner(spawner);
                if(!director.NodeSpawners.Contains(spawner))director.RegisterNodeSpawner(spawner);
            }
            var model=spawner._model;
            if(model==null || spawner.HasAttachedNode || scene.TimeDirector==null)return;
            if(model.resourceNodeDefinition==null){
                if(!Multiplayer.IsClient){
                    spawner.SpawnNode(def);
                    SaveData.RanchNetwork.Changed();
                    return;
                }
                if(!Seeds.TryGetValue(p.UniqueId,out var seed)||seed.Key!=p.Key||!double.IsFinite(seed.Until)||
                    scene.TimeDirector.HasReached(seed.Until)||seed.Resources==null||seed.Resources.Length>100||
                    seed.Variant<0||seed.Variant>=def.NodePrefabs.Length||!Enum.IsDefined(typeof(ResourceNode.NodeState),seed.State))return;
                var resources=new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
                foreach(var resource in seed.Resources){
                    var type=Resolve(resource);
                    if(type==null)return;
                    resources.Add(type);
                }
                model.resourceNodeDefinition=def;
                model.resourceNodeVariantIndex=seed.Variant;
                model.nodeState=(ResourceNode.NodeState)seed.State;
                model.despawnAtWorldTime=seed.Until;
                model.resourcesToSpawn=resources;
            }
            if(model.resourceNodeDefinition==def && !scene.TimeDirector.HasReached(model.despawnAtWorldTime) &&
                model.resourceNodeVariantIndex>=0 && model.resourceNodeVariantIndex<def.NodePrefabs.Length &&
                model.nodeState!=ResourceNode.NodeState.DESPAWNING)
                spawner.CreateResourceNode(def.NodePrefabs[model.resourceNodeVariantIndex]);
        }
        internal static void Tick(){
            if(order.Count==0||Time.unscaledTime<tickAt || SceneContext.Instance?.GameModel==null||
                SceneContext.Instance.GameModel.expectingPush||Time.timeScale==0)return;
            tickAt=Time.unscaledTime+.12f;
            Discover();
            int count=Math.Min(order.Count,4);
            for(int i=0;i<count&&order.Count>0;i++){
                if(cursor>=order.Count)cursor=0;
                var id=order[cursor++];
                if(!placed.TryGetValue(id,out var p))continue;
                try{Update(p);}catch(Exception ex){ModEntry.LogErrorOnce("Recursos."+p.Key,ex);}
            }
        }
        internal static void Reset(){
            resolved.Clear();warned.Clear();definitions.Clear();titles.Clear();order.Clear();placed.Clear();Seeds.Clear();
            indexed=IntPtr.Zero;cursor=0;scanAt=tickAt=0;
        }
    }
}
