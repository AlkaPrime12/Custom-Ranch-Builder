using System;
using System.Text.Json;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class SceneFinish
    {
        internal record Original(MeshRenderer Renderer, Material[] Materials, MaterialPropertyBlock Block,MaterialPropertyBlock[] Slots);
        private static readonly Queue<PlacedSceneModel> Work=new();
        private static readonly Dictionary<PlacedSceneModel,(float time,int attempts)> Pending=new();
        private static readonly Dictionary<string,Material> Cache=new();
        private static readonly string[] Colors={"_BaseColor","_Color","_TintColor","_TopColor","_MainColor","_ColorTint","_BottomColor","_SideColor","_AlbedoColor","_ColorA","_ColorB"};
        internal static void Clear(){Work.Clear();Pending.Clear();Cache.Clear();ToneTextures.Clear();GameSurfaces.Clear();}
        internal static void Schedule(PlacedSceneModel p)
        {
            if(p==null)return;
            if(!Pending.ContainsKey(p))Work.Enqueue(p);
            Pending[p]=default;
        }

        internal static bool Commit(PlacedSceneModel p,string finish,int tint)
        {
            if(p==null || SceneBuilderManager.FindPlacedInternal(p.UniqueId)!=p)return false;
            var row=SaveData.ModDataManager.FinishTarget(p.UniqueId);
            if(row==null || row.Key!=p.Key || row.Zone!=p.Zone || row.NativeId!=p.NativeId)return false;
            if(row.Finish==finish && row.TintRgb==tint && p.Finish==finish && p.TintRgb==tint)return true;
            row.Finish=p.Finish=finish;
            row.TintRgb=p.TintRgb=tint;
            if(p.LiveInstanceId!=0)Schedule(p);
            SaveData.ModDataManager.QueueSceneSave();
            return true;
        }

        internal static void PaintPlaced(PlacedSceneModel p,int index,bool texture,string source,int tint)
        {
            var before=p.Finish;
            int oldTint=p.TintRgb;
            try{
                Paint(p,index,texture,source,tint);
                if(Commit(p,p.Finish,p.TintRgb))return;
            }catch(Exception e){ModEntry.LogErrorOnce("SceneFinish.Paint",e);}
            p.Finish=before;
            p.TintRgb=oldTint;
        }
        internal static string Id(SceneModelInfo model)=>model.Zone+"\n"+model.Key;

        internal record Style(string Source,int Tint){
            [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
            public ToneShift Shift {get;init;}
        }
        internal static ToneShift ToneOf(string finish)=>finish?.StartsWith(Prefix,StringComparison.Ordinal)==true &&
            Read(finish).TryGetValue(-1,out var global)?global?.Shift??default:default;
        static string Encode(Dictionary<int,Style> parts)=>parts.Count==1 && parts[-1].Shift==default
            ?parts[-1].Source:Prefix+JsonSerializer.Serialize(parts);
        internal static string Shifted(string finish,ToneShift value){
            var parts=Read(finish);
            parts[-1]=parts[-1] with{Shift=value};
            return Encode(parts);
        }
        internal static string Recolored(string finish,int tint){
            var parts=Read(finish);
            foreach(int key in new List<int>(parts.Keys))
                if(key>=0)parts[key]=parts[key] with{Tint=tint};
            return Encode(parts);
        }
        internal static void ShowTone(PlacedSceneModel p,ToneShift shift,int? previewTint=null){
            var parts=Read(p.Finish);
            parts[-1]=parts[-1] with{Shift=shift};
            Apply(p,parts,null,true,previewTint);
        }
        private const string Prefix="CRB.parts.1:";
        internal static Dictionary<int,Style> Read(string source)
        {
            if(source?.StartsWith(Prefix,StringComparison.Ordinal)==true){
                try{
                    var styles=JsonSerializer.Deserialize<Dictionary<int,Style>>(source.Substring(Prefix.Length))??new();
                    // Older part-only records can omit the default material.
                    if(!styles.TryGetValue(-1,out var baseline) || baseline==null)styles[-1]=new Style(null,0);
                    foreach(var part in styles)if(part.Value==null)styles.Remove(part.Key);
                    return styles;
                }
                catch(JsonException ex){ModEntry.LogErrorOnce("Finish.Read",ex);source=null;}
            }
            return new(){[-1]=new Style(source,0)};
        }
        // Preserve the old renderer keys. A separate range addresses individual submeshes.
        private const int Offset=1000000;
        internal static int Slot(int renderer,int material)=>Offset+renderer*4096+material;
        internal static List<(int Id,string Name)> Zones(GameObject root)
        {
            var result=new List<(int,string)>();
            if(root==null)return result;
            int index=0;
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true)){
                var mats=renderer.sharedMaterials;
                for(int k=0;k<mats.Length;k++){
                    if(mats[k]==null)continue;
                    string label=renderer.gameObject.name+" / "+mats[k].name;
                    result.Add((Slot(index,k),label.Replace("(Instance)","").Trim()));
                }
                index++;
            }
            return result;
        }
        private static Style Effective(Dictionary<int,Style> parts,int index,int tint)
        {
            if(index>=0 && parts.TryGetValue(index,out var exact))return exact;
            if(index>=Offset && parts.TryGetValue((index-Offset)/4096,out var legacy))return legacy;
            return new Style(parts[-1].Source,tint);
        }
        internal static int Tint(PlacedSceneModel p,int index)=>
            Effective(Read(p.Finish),index,p.TintRgb).Tint;
        internal static Material MapSurface(PlacedSceneModel p,int index,Material original){
            if(string.IsNullOrEmpty(p.Finish))return original;
            var style=Effective(Read(p.Finish),index,p.TintRgb);
            return style.Source==null?original:Resolve(style.Source)??original;
        }
        internal static void Paint(PlacedSceneModel p,int index,bool texture,string source,int tint)
        {
            if(index<0 && !(p.Finish?.StartsWith(Prefix,StringComparison.Ordinal)??false)){
                if(texture)p.Finish=source;else p.TintRgb=tint;
                return;
            }
            var parts=Read(p.Finish);
            if(index<0){
                if(texture)parts[-1]=parts[-1] with{Source=source};else p.TintRgb=tint;
                foreach(int k in new List<int>(parts.Keys)){
                    if(k<0)continue;
                    parts[k]=texture?parts[k] with {Source=source}:parts[k] with {Tint=tint};
                }
            }else{
                var old=Effective(parts,index,p.TintRgb);
                parts[index]=texture?old with {Source=source}:old with {Tint=tint};
            }
            p.Finish=Encode(parts);
        }
        private static bool Ready(Dictionary<int,Style> parts)
        {
            bool ready=true;
            foreach(var s in parts.Values)if(s.Source!=null && Resolve(s.Source)==null)ready=false;
            return ready;
        }
        internal static bool PreviewDraft(GameObject go,PlacedSceneModel p)
        {
            var parts=Read(p.Finish);
            if(!Ready(parts))return false;
            Apply(p,parts,go);
            return true;
        }
        internal static bool Preview(GameObject go,Style style)
        {
            var parts=Read(style.Source);
            if(!Ready(parts))return false;
            var p=new PlacedSceneModel{TintRgb=style.Tint,Finish=style.Source};
            Apply(p,parts,go);
            return true;
        }
        private static Material Resolve(string id)
        {
            if(id.StartsWith(GameSurfaces.Prefix,StringComparison.Ordinal))return GameSurfaces.Resolve(id);
            if(id.StartsWith("CRB.mat/",StringComparison.Ordinal) && Enum.TryParse<Themes.MatKind>(id.Substring(8),out var kind) && Array.IndexOf(PaintTool.MatOptions,kind)>=0)
                return Placement.PlacementManager.GetSharedMaterial(kind);
            if(Cache.TryGetValue(id,out var mat)&&mat!=null)return mat;
            var keys=id.Split('\n');
            if(keys.Length!=2)return null;
            var info=SceneModelLibrary.FindModel(keys[0],keys[1]);
            if(info==null)return null;
            var go=SceneModelLibrary.SourceFor(info,out _);
            if(go==null)return null;
            Material best=null;
            int size=-1;
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m=r.sharedMaterial;
                if(m==null || m.shader==null || m.renderQueue>=3000)continue;
                var mesh=r.GetComponent<MeshFilter>()?.sharedMesh;
                int score=mesh==null?0:mesh.vertexCount;
                if(score>size){size=score;best=m;}
            }
            if(best!=null)Cache[id]=best;
            return best;
        }

        internal static void RestoreClone(PlacedSceneModel parent,GameObject clone)
        {
            if(parent.Originals==null)return;
            var parts=clone.GetComponentsInChildren<MeshRenderer>(true);
            for(int i=0;i<parts.Length && i<parent.Originals.Length;i++)
            {
                var source=parent.Originals[i];
                parts[i].sharedMaterials=source.Materials;
                parts[i].SetPropertyBlock(source.Block.isEmpty?null:source.Block);
                for(int k=0;k<source.Slots.Length;k++)parts[i].SetPropertyBlock(source.Slots[k],k);
            }
        }

        internal static void Tick()
        {
            if(Work.Count==0)return;
            float now=Time.realtimeSinceStartup;
            long end=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/1600;
            int count=Math.Min(Work.Count,10);
            while(count-->0 && Work.TryDequeue(out var p))
            {
                if(!Pending.Remove(p,out var job))continue;
                if(p.LinkedObject==null || SceneBuilderManager.FindPlacedInternal(p.UniqueId)!=p)continue;
                if(job.time>now){Pending[p]=job;Work.Enqueue(p);continue;}
                if(p.Finish==null && p.TintRgb==0 && p.Originals==null)continue;
                try{
                    var material=Read(p.Finish);
                    bool ready=Ready(material);
                    if(!ready && job.attempts<90){
                        Pending[p]=(now+(job.attempts<10?.6f:5f),job.attempts+1);
                        Work.Enqueue(p);
                    }
                    if(ready || job.attempts==0)Apply(p,material);
                }catch(Exception e){ModEntry.LogErrorOnce("SceneFinish.Apply",e);}
                if(System.Diagnostics.Stopwatch.GetTimestamp()>=end)break;
            }
        }

        private static void Apply(PlacedSceneModel p,Dictionary<int,Style> styles,GameObject preview=null,bool draft=false,int? previewTint=null)
        {
            var shift=styles[-1].Shift;
            if(p.Originals==null)
            {
                var parts=new List<Original>();
                foreach(var r in (preview??p.LinkedObject).GetComponentsInChildren<MeshRenderer>(true))
                {
                    var block=new MaterialPropertyBlock();
                    r.GetPropertyBlock(block);
                    var mats=(Material[])r.sharedMaterials;
                    var slots=new MaterialPropertyBlock[mats.Length];
                    for(int i=0;i<mats.Length;i++){
                        var slot=new MaterialPropertyBlock();
                        r.GetPropertyBlock(slot,i);
                        if(!slot.isEmpty)slots[i]=slot;
                    }
                    parts.Add(new Original(r,mats,block,slots));
                }
                p.Originals=parts.ToArray();
            }
            for(int j=0;j<p.Originals.Length;j++)
            {
                var part=p.Originals[j];
                var r=part.Renderer;
                if(r==null)continue;
                var mats=part.Materials;
                r.SetPropertyBlock(part.Block.isEmpty?null:part.Block);
                for(int i=0;i<mats.Length;i++){
                    var m=mats[i];
                    if(m==null || shift==default)ToneTextures.Release(r,i);
                    r.SetPropertyBlock(part.Slots[i],i);
                    var style=Effective(styles,Slot(j,i),previewTint??p.TintRgb);
                    int tint=previewTint??style.Tint;
                    if(m==null || (tint==0 && style.Source==null && shift==default))continue;
                    var block=new MaterialPropertyBlock();
                    if(part.Slots[i]!=null)r.GetPropertyBlock(block,i);else r.GetPropertyBlock(block);
                    bool textured=false;
                    if(style.Source!=null || shift!=default){
                        var original=SceneModelStore.FindAlbedo(m);
                        var paint=style.Source==null?null:SceneModelStore.FindAlbedo(Resolve(style.Source));
                        var names=new List<string>();
                        foreach(var name in m.GetTexturePropertyNames()){
                            if(name=="_MainTex"||name=="_BaseMap"||name=="_BaseColorMap"||name=="_AlbedoMap"||
                                (original!=null&&m.GetTexture(name)==original)){
                                names.Add(name);
                                if(paint)block.SetTexture(name,paint);
                            }
                        }
                        if(shift!=default){
                            var input=paint?paint:original;
                            if(!paint)foreach(var name in names){
                                var custom=block.GetTexture(name);
                                if(custom){input=custom;break;}
                            }
                            textured=ToneTextures.Bind(r,i,input,shift,draft,names,block);
                            if(!textured)ToneTextures.Release(r,i);
                        }
                    }
                    if(tint==0 && shift==default){r.SetPropertyBlock(block,i);continue;}
                    var color=tint>0?CustomSlimes.SlimeLibrary.ColorOf(tint-1).linear:Color.white;
                    void Adjust(string key){
                        var c=tint>0?color:block.HasColor(key)?block.GetColor(key):m.GetColor(key);
                        if(shift!=default){
                            if(textured){
                                float spread=Math.Max(c.r,Math.Max(c.g,c.b))-Math.Min(c.r,Math.Min(c.g,c.b));
                                if(spread<.008f && tint==0)return;
                                c=(shift with{Lightness=0}).ChangeColor(c);
                            }else c=shift.ChangeColor(c);
                        }
                        block.SetColor(key,c);
                    }
                    foreach(var key in Colors)if(m.HasColor(key))Adjust(key);
                    var shader=m.shader;
                    if(shader==null){r.SetPropertyBlock(block,i);continue;}
                    for(int prop=0;prop<shader.GetPropertyCount();prop++)
                    {
                        if(shader.GetPropertyType(prop)!=UnityEngine.Rendering.ShaderPropertyType.Color)continue;
                        string key=shader.GetPropertyName(prop),name=key.ToLowerInvariant();
                        if(name.Contains("emiss")||name.Contains("specular")||name.Contains("rim")||name.Contains("shadow"))continue;
                        if((name.Contains("color")||name.Contains("tint")) && Array.IndexOf(Colors,key)<0)Adjust(key);
                    }
                    r.SetPropertyBlock(block,i);
                }
            }
            if(!draft && p.TintRgb==0 && p.Finish==null)p.Originals=null;
            if(!draft && p.WalkableTerrain==true)SurfaceGrass.FinishChanged(p);
        }
    }
}
