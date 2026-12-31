using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SlimeCorralSpawn.SceneBuilder
{
    // A material override is scoped to a renderer slot. Never mutate the game's texture.
    internal static class ToneTextures
    {
        readonly record struct Key(int Id,ToneShift Shift,bool Draft);
        readonly record struct Slot(int Id,int Index);
        sealed class Sheet{
            internal Key Key;
            internal Texture Source;
            internal Texture2D Result;
            internal readonly Dictionary<Slot,(MeshRenderer renderer,string[] names)> Users=new();
            internal int Width,Height,Failures;
        }
        static readonly Dictionary<Key,Sheet> sheets=new();
        static readonly Dictionary<Slot,Sheet> owners=new();
        // Keep the last uploaded texture visible while its replacement is being converted.
        static readonly Dictionary<Slot,Sheet> visible=new();
        static readonly Queue<Sheet> work=new();
        static readonly Queue<Sheet> cleanup=new();
        static readonly Queue<(Sheet sheet,Slot slot)> apply=new();
        static readonly Dictionary<int,(Color32[] pixels,int w,int h)> samples=new();
        static Task<Color32[]> conversion;
        static Sheet active;
        static float nextCheck;
        internal static void Clear(){
            foreach(var sheet in sheets.Values)if(sheet.Result)Object.Destroy(sheet.Result);
            sheets.Clear();owners.Clear();visible.Clear();work.Clear();cleanup.Clear();apply.Clear();samples.Clear();active=null;conversion=null;
        }
        internal static void EndPreview()=>samples.Clear();
        internal static void Release(MeshRenderer r,int index){
            if(!r)return;
            var slot=new Slot(r.GetInstanceID(),index);
            if(owners.Remove(slot,out var prior))prior.Users.Remove(slot);
            if(visible.Remove(slot,out var shown))shown.Users.Remove(slot);
        }
        static void Show(Slot slot,Sheet sheet){
            if(visible.TryGetValue(slot,out var old) && old!=sheet)old.Users.Remove(slot);
            visible[slot]=sheet;
        }
        internal static bool Bind(MeshRenderer renderer,int index,Texture source,ToneShift shift,bool preview,
            List<string> names,MaterialPropertyBlock block){
            if(!source || names.Count==0 || source.dimension!=UnityEngine.Rendering.TextureDimension.Tex2D)return false;
            var key=new Key(source.GetInstanceID(),shift,preview);
            var slot=new Slot(renderer.GetInstanceID(),index);
            if(!sheets.TryGetValue(key,out var sheet)){
                sheet=new Sheet{Source=source,Key=key};
                sheets.Add(key,sheet);
                work.Enqueue(sheet);cleanup.Enqueue(sheet);
            }
            if(sheet.Failures>=3)return false;
            visible.TryGetValue(slot,out var current);
            if(owners.TryGetValue(slot,out var old) && old!=current && old!=sheet)old.Users.Remove(slot);
            owners[slot]=sheet;
            sheet.Users[slot]=(renderer,names.ToArray());
            if(sheet.Result){
                Show(slot,sheet);
                foreach(string name in names)block.SetTexture(name,sheet.Result);
            }else if(current!=null && current.Key.Id==key.Id && current.Result){
                foreach(string name in names)block.SetTexture(name,current.Result);
            }else if(visible.Remove(slot,out var other) && other!=sheet)other.Users.Remove(slot);
            return true;
        }
        static bool Alive(Sheet s)=>sheets.TryGetValue(s.Key,out var current)&&current==s && s.Users.Count>0;
        static void Clean(){
            if(cleanup.Count==0 || Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.15f;
            int count=Math.Min(12,cleanup.Count);
            while(count-->0){
                var sheet=cleanup.Dequeue();
                foreach(var item in sheet.Users){
                    if(item.Value.renderer)continue;
                    sheet.Users.Remove(item.Key);
                    if(owners.TryGetValue(item.Key,out var owner)&&owner==sheet)owners.Remove(item.Key);
                    if(visible.TryGetValue(item.Key,out var shown)&&shown==sheet)visible.Remove(item.Key);
                }
                if(sheet.Users.Count>0){cleanup.Enqueue(sheet);continue;}
                sheets.Remove(sheet.Key);
                if(sheet.Result)Object.Destroy(sheet.Result);
                sheet.Result=null;sheet.Source=null;
            }
        }
        static void Retry(Sheet sheet,Exception e){
            if(!Alive(sheet))return;
            if(++sheet.Failures<3)work.Enqueue(sheet);
            else ModEntry.LogErrorOnce("Tone.Texture",e);
        }
        internal static void Tick(){
            Clean();
            for(int i=0;i<24 && apply.TryDequeue(out var job);i++){
                if(!owners.TryGetValue(job.slot,out var requested)||requested!=job.sheet)continue;
                if(!job.sheet.Users.TryGetValue(job.slot,out var user)|| !user.renderer || !job.sheet.Result)continue;
                var block=new MaterialPropertyBlock();
                user.renderer.GetPropertyBlock(block,job.slot.Index);
                foreach(var key in user.names)block.SetTexture(key,job.sheet.Result);
                user.renderer.SetPropertyBlock(block,job.slot.Index);
                Show(job.slot,job.sheet);
            }
            if(apply.Count>0)return;
            if(conversion!=null){
                if(!conversion.IsCompleted)return;
                var s=active;var task=conversion;conversion=null;active=null;
                if(task.IsFaulted){Retry(s,task.Exception);return;}
                if(!Alive(s)||!s.Source)return;
                s.Result=new Texture2D(s.Width,s.Height,TextureFormat.RGBA32,!s.Key.Draft){
                    wrapMode=s.Source.wrapMode,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};
                s.Result.SetPixels32(task.Result);s.Result.Apply(!s.Key.Draft,true);
                foreach(var slot in s.Users.Keys)apply.Enqueue((s,slot));
            }
            for(int j=0;j<32 && work.TryDequeue(out var sheet);j++){
                if(!Alive(sheet)||!sheet.Source)continue;
                var k=sheet.Key;
                if(!k.Draft || !samples.TryGetValue(k.Id,out var sample)){
                    Texture2D copy=null;
                    try{
                        copy=SceneModelStore.CaptureTextureBlit(sheet.Source,false,true,k.Draft?192:1024);
                        if(!copy)throw new InvalidOperationException("Albedo unavailable");
                        sample=((Color32[])copy.GetPixels32(),copy.width,copy.height);
                    }catch(Exception e){Retry(sheet,e);return;}
                    finally{if(copy)Object.Destroy(copy);}
                    if(k.Draft && samples.Count<80)samples[k.Id]=sample;
                }
                sheet.Width=sample.w;sheet.Height=sample.h;
                active=sheet;
                conversion=Task.Run(()=>{
                    var pixels=sample.pixels;
                    var result=k.Draft?new Color32[pixels.Length]:pixels;
                    for(int i=0;i<pixels.Length;i++)result[i]=k.Shift.Change(pixels[i]);
                    return result;
                });
                break;
            }
        }
    }
}
