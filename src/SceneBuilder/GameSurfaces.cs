using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UI;
using Il2CppTMPro;

namespace SlimeCorralSpawn.SceneBuilder
{
    // Store only a stable address. The receiver resolves the slot in its own game.
    internal static class GameSurfaces
    {
        internal const string Prefix="CRB.asset/";
        internal record Address(string Zone,string Key,string Native,int Renderer,int Slot,string Material);
        internal record Sample(string Source,string Label);
        private sealed class Shelf
        {
            internal readonly List<Sample> Items=new();
            internal readonly HashSet<string> Seen=new(StringComparer.Ordinal);
            internal readonly Queue<Address> Retry=new();
            internal IEnumerator<(string Zone,string Key)> Cursor;
            internal bool Finished;internal readonly Dictionary<Address,int> Attempts=new();
        }
        private static readonly Dictionary<string,Shelf> shelves=new();
        private static readonly Dictionary<string,Material> resident=new();
        private static readonly Queue<string> fifo=new();
        private static string[] zones=Array.Empty<string>();
        private static int z;
        private static int frame=-1;
        private static float due,lastPump;
        private static string zone=>zones.Length==0?"":zones[z];
        private static Shelf Current{
            get{
                if(!shelves.TryGetValue(zone,out var shelf))shelves[zone]=shelf=new();
                return shelf;
            }
        }
        internal static string Region=>zone;
        internal static IReadOnlyList<string> Regions {get{EnsureZones();return zones;}}
        internal static string RegionLabel(string value)=>value==""?(Loc.Current==Loc.Lang.ES?"Todas las zonas":"All zones"):SceneModelLibrary.PrettyZone(value);
        internal static void Restore(string region){
            EnsureZones();
            z=Math.Max(0,Array.IndexOf(zones,region));
        }
        internal static string Title=>RegionLabel(zone);
        internal static int Count=>Current.Items.Count;
        internal static bool More=>!Current.Finished || Current.Retry.Count!=0;
        internal static void Change(int delta){
            EnsureZones();
            if(zones.Length>0)z=(z+delta+zones.Length)%zones.Length;
            due=Time.unscaledTime+.15f;
        }
        internal static void Clear(){
            shelves.Clear();resident.Clear();fifo.Clear();zones=Array.Empty<string>();z=0;due=0;
        }
        private static void EnsureZones(){
            if(zones.Length==0 && NativeSceneLoader.Index!=null)
                zones=new[]{""}.Concat(NativeSceneLoader.Index.ZoneNames.OrderBy(x=>x,StringComparer.Ordinal)).ToArray();
        }
        private static void Cache(string id,Material m){
            if(!resident.ContainsKey(id))fifo.Enqueue(id);
            resident[id]=m;
            while(fifo.Count>128)resident.Remove(fifo.Dequeue());
        }
        private static GameObject Request(Address a,bool preview){
            var src=NativeSceneLoader.Index?.Find(a.Zone,a.Key,a.Native);
            if(src==null)return null;
            if(src.Prefab)return NativeSceneLoader.Prefab(src,a.Key);
            NativeSceneLoader.TrySource(a.Zone,a.Key,a.Native,out var go,preview);
            return go;
        }
        private static string Name(Material m)=>m.name.Replace("(Instance)","").Trim();
        internal static Address Parse(string id){
            if(id==null||!id.StartsWith(Prefix,StringComparison.Ordinal)||id.Length>2500)return null;
            try{
                var a=JsonSerializer.Deserialize<Address>(id[Prefix.Length..]);
                return a!=null && !string.IsNullOrEmpty(a.Key) && !string.IsNullOrEmpty(a.Zone) &&
                    !string.IsNullOrEmpty(a.Native) && a.Renderer>=0 && a.Slot>=0?a:null;
            }catch(JsonException){return null;}
        }
        internal static Material Resolve(string id){
            if(id.StartsWith("CRB.mat/",StringComparison.Ordinal) && Enum.TryParse<Themes.MatKind>(id[8..],out var kind))
                return Placement.PlacementManager.GetSharedMaterial(kind);
            if(resident.TryGetValue(id,out var m)&&m!=null)return m;
            var a=Parse(id);if(a==null)return null;
            var go=Request(a,false);if(go==null)return null;
            var rs=go.GetComponentsInChildren<MeshRenderer>(true);
            if(a.Renderer>=rs.Length)return null;
            var slots=rs[a.Renderer].sharedMaterials;
            if(a.Slot>=slots.Length || slots[a.Slot]==null || Name(slots[a.Slot])!=a.Material)return null;
            m=slots[a.Slot];Cache(id,m);return m;
        }
        private static Texture Albedo(Material m){
            if(m==null||m.shader==null||m.renderQueue>=3000)return null;
            bool Useful(Texture t){
                if(t==null || t.dimension!=UnityEngine.Rendering.TextureDimension.Tex2D || t.width<8 || t.height<8)return false;
                string key=t.name.ToLowerInvariant();
                return !(key.Contains("normal")||key.Contains("mask")||key.Contains("bump")||key.Contains("roughness")||key.Contains("noise"));
            }
            var tex=SceneModelStore.FindAlbedo(m);
            if(Useful(tex))return tex;
            foreach(string prop in m.GetTexturePropertyNames()){
                string key=prop.ToLowerInvariant();
                if(key.Contains("normal")||key.Contains("mask")||key.Contains("rough")||key.Contains("occl")||key.Contains("bump"))continue;
                if(Useful(tex=m.GetTexture(prop)))return tex;
            }
            return null;
        }
        private static void Add(Shelf shelf,Address a,GameObject go){
            var rs=go.GetComponentsInChildren<MeshRenderer>(true);
            for(int j=0;j<rs.Length;j++){
                var slots=rs[j].sharedMaterials;
                for(int k=0;k<slots.Length;k++){
                    var m=slots[k];var t=Albedo(m);if(t==null)continue;
                    var name=Name(m);
                    if(!shelf.Seen.Add(a.Zone+"|"+name+"|"+t.name))continue;
                    var id=Prefix+JsonSerializer.Serialize(a with{Renderer=j,Slot=k,Material=name});
                    Cache(id,m);
                    shelf.Items.Add(new Sample(id,name.Replace("_"," ")));
                }
            }
        }
        internal static void Pump(int wanted){
            if(frame==Time.frameCount || Time.unscaledTime<due)return;
            EnsureZones();
            var shelf=Current;
            if(shelf.Items.Count==0){
                foreach(var kind in new[]{Themes.MatKind.Stone,Themes.MatKind.Slate,Themes.MatKind.Wood})
                    shelf.Items.Add(new Sample("CRB.mat/"+kind,kind.ToString()));
            }
            if(NativeSceneLoader.Index==null)return;
            frame=Time.frameCount;
            if(Time.unscaledDeltaTime>.045f && Time.unscaledTime-lastPump<.18f){due=Time.unscaledTime+.18f;return;}
            lastPump=Time.unscaledTime;due=Time.unscaledTime+.085f;
            if(shelf.Items.Count>=wanted+4)return;
            shelf.Cursor??=NativeSceneLoader.Index.Entries.Where(p=>zone.Length==0 || p.Zone==zone)
                .OrderBy(p=>{
                    var k=p.Key.ToLowerInvariant();
                    return k.Contains("mountain")||k.Contains("cliff")||k.Contains("rock")||k.Contains("stone")||k.Contains("wood")||k.Contains("plank")?0:1;
                }).GetEnumerator();
            Address a=null;
            if(shelf.Retry.Count>0){
                var old=shelf.Retry.Dequeue();var loaded=Request(old,true);
                if(loaded!=null){Add(shelf,old,loaded);return;}
                shelf.Attempts.TryGetValue(old,out int tries);if(tries<10){shelf.Attempts[old]=tries+1;shelf.Retry.Enqueue(old);}else shelf.Attempts.Remove(old);
                if(shelf.Retry.Count>=8||shelf.Finished)return;
            }
            for(int i=0;i<48&&!shelf.Finished;i++){
                if(!shelf.Cursor.MoveNext()){shelf.Finished=true;break;}
                var pair=shelf.Cursor.Current;
                if(zone.Length!=0 && pair.Zone!=zone)continue;
                var src=NativeSceneLoader.Index.Find(pair.Zone,pair.Key);
                if(src==null)continue;
                a=new(pair.Zone,pair.Key,src.Id,0,0,"");break;
            }
            if(a==null)return;
            var go=SceneModelLibrary.FindModel(a.Zone,a.Key)?.Sample?.gameObject ?? Request(a,true);
            if(go!=null)Add(shelf,a,go);
            else shelf.Retry.Enqueue(a);
        }
        internal static Sample Get(int i)=>i>=0 && i<Count?Current.Items[i]:null;
        internal sealed class Tiles
        {
            private readonly List<(int index,RawImage image,TextMeshProUGUI label)> cells=new();
            internal TextMeshProUGUI Counter;
            internal int First;
            internal void Clear(){cells.Clear();Counter=null;}
            internal void Add(int index,RawImage image,TextMeshProUGUI label){
                cells.Add((index,image,label));image.raycastTarget=false;
            }
            internal void Tick(){
                if(Counter==null || cells.Count==0)return;
                Pump(First+cells.Count);
                var str=$"{First/8+1}   /   {Math.Max(1,(Count+7)/8)}"+(More?"  +":"");
                if(Counter.text!=str)Counter.text=str;
                foreach(var cell in cells){
                    if(cell.image==null || cell.image.color.a>0)continue;
                    var sample=Get(cell.index);
                    if(sample==null){
                        if(!More)cell.label.text="—";
                        continue;
                    }
                    var tex=Albedo(Resolve(sample.Source));if(tex==null){cell.label.text=sample.Label;continue;}
                    cell.image.texture=tex;cell.image.color=Color.white;cell.label.text=sample.Label;break;
                }
            }
        }
    }
}
