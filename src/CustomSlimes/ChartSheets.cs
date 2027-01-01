using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldChart
    {
        // A sheet is local map pixels, never a mesh or a texture from the game.
        // Removing, moving or painting a model only changes its own cache key.
        static readonly object sheetLock=new();
        static string Root=>AppContext.GetData("CustomRanchBuilder.ChartDirectory") as string ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CustomRanchBuilder","Charts2610");
        static string PathFor(string key)=>Path.Combine(Root,Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key))));
        // Sampled albedo can arrive after the first mesh survey. Keep the placement
        // key stable for unloaded objects but replace an equally detailed stale sheet.
        static uint Appearance(Footprint p,uint stamp=2166136261u){
            static uint Add(uint value,int sample)=>unchecked((value^(uint)sample)*16777619u);
            static uint Pattern(uint value,int[] pixels){
                value=Add(value,pixels?.Length??-1);
                if(pixels!=null)foreach(var sample in pixels)value=Add(value,sample);
                return value;
            }
            stamp=Add(Add(Add(stamp,p.Color),p.Cap),(int)p.Style);
            stamp=Add(stamp,(p.SnowTop?1:0)|(p.Cover?2:0)|(p.Stone?4:0)|(p.Crystal?8:0)|(p.Floor?16:0)|(p.Thin?32:0)|(p.Meadow?64:0));
            return Pattern(Pattern(stamp,p.Pattern),p.TopPattern);
        }
        static Dictionary<int,(float y,int color)> BestSheet(List<Footprint> group,float w,float h,int n,
            Action<Footprint,Dictionary<int,(float y,int color)>> project){
            var first=group[0];
            if(first.Source==null){
                var path=Sheet(first,w,h,n);
                var saved=ReadSheet(path,n*n);
                if(saved!=null)return saved;
                saved=new();project(first,saved);
                FinishProjection(group,saved,n,w,h);
                if(path!=null)SaveSheet(path,saved);
                return saved;
            }
            string file=PathFor(FormattableString.Invariant($"v15|{first.Source}|{w:R}|{h:R}|{n}|{first.Sea:R}"))+".layer";
            long score=0;
            uint appearance=2166136261u;
            foreach(var p in group)if(p.Indices!=null){
                score+=p.Indices.Length;
                appearance=Appearance(p,appearance);
            }
            if(score!=0 && first.Fine)score+=100000000L;
            if(score!=0 && first.Native)score+=1000000000L;
            score=Math.Min(score,int.MaxValue);
            long tag=(score<<32)|appearance;
            lock(sheetLock){
                var prior=ReadSheet(file,n*n,true,out long best);
                if(prior!=null && ((best>>32)>score || best==tag))return prior;
                var result=new Dictionary<int,(float,int)>();
                // A saved transform has no silhouette. Wait for its first real survey.
                if(score==0){
                    // A distant streamed-out model may only have its pre-update outline.
                    string legacy=PathFor(FormattableString.Invariant($"{first.Source}|{w:R}|{h:R}|{n}|{first.Sea:R}"))+".layer";
                    string previous=PathFor(FormattableString.Invariant($"v12|{first.Source}|{w:R}|{h:R}|{n}|{first.Sea:R}"))+".layer";
                    string v13=PathFor(FormattableString.Invariant($"v13|{first.Source}|{w:R}|{h:R}|{n}|{first.Sea:R}"))+".layer";
                    string v14=PathFor(FormattableString.Invariant($"v14|{first.Source}|{w:R}|{h:R}|{n}|{first.Sea:R}"))+".layer";
                    var cached=ReadSheet(v14,n*n,true,out _)??ReadSheet(v13,n*n,true,out _)??ReadSheet(previous,n*n,true,out _)??ReadSheet(legacy,n*n,true,out _);
                    if(cached!=null)return cached;
                    // Never persist an estimate as a surveyed mesh.
                    if(first.EditorPreview)project(first,result);
                    return result;
                }
                foreach(var p in group)if(p.Indices!=null)project(p,result);
                FinishProjection(group,result,n,w,h);
                if(result.Count==0 && prior!=null)return prior;
                if(result.Count>0)SaveSheet(file,result,tag);
                return result;
            }
        }
        static string Sheet(Footprint p,float width,float height,int n){
            if(p.Points==null && p.W*p.D<25)return null;
            try{
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                float[] meta={width,height,n,p.X,p.Z,p.W,p.D,p.Angle,p.Color,p.Cap,p.Depth,p.Elevation,p.Sea,
                    p.Stone?1:0,p.Tree?1:0,p.Round?1:0,p.Points?.Length??0,p.Bush?1:0,p.Crown,p.Meadow?11:10,p.Floor?1:0,p.Crystal?1:0,p.Hill?1:0,(int)p.Style};
                hash.AppendData(MemoryMarshal.AsBytes(meta.AsSpan()));
                if(p.Points!=null)hash.AppendData(MemoryMarshal.AsBytes(p.Points.AsSpan()));
                if(p.Indices!=null)hash.AppendData(MemoryMarshal.AsBytes(p.Indices.AsSpan()));
                if(p.UV!=null)hash.AppendData(MemoryMarshal.AsBytes(p.UV.AsSpan()));
                if(p.Pattern!=null)hash.AppendData(MemoryMarshal.AsBytes(p.Pattern.AsSpan()));
                if(p.TopPattern!=null)hash.AppendData(MemoryMarshal.AsBytes(p.TopPattern.AsSpan()));
                return Path.Combine(Root,Convert.ToHexString(hash.GetHashAndReset())+".map");
            }catch(Exception){return null;}
        }
        static Dictionary<int,(float y,int color)> ReadSheet(string path,int limit)=>ReadSheet(path,limit,false,out _);
        static Dictionary<int,(float y,int color)> ReadSheet(string path,int limit,bool ranked,out long rank){
            rank=0;
            if(path==null || !File.Exists(path))return null;
            try{
                using var input=new BinaryReader(File.OpenRead(path));
                if(ranked)rank=input.ReadInt64();
                int count=input.ReadInt32();
                if(count<0 || count>limit || input.BaseStream.Length!=input.BaseStream.Position+12L*count)return null;
                var cells=new Dictionary<int,(float,int)>(count);
                for(int i=0;i<count;i++){
                    int k=input.ReadInt32();float h=input.ReadSingle();int c=input.ReadInt32();
                    if(k<0 || k>=limit || !float.IsFinite(h) || c<1 || (c>>24) is not (0 or 1 or 2 or 4 or 9))return null;
                    cells[k]=(h,c);
                }
                return cells;
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        static void SaveSheet(string path,Dictionary<int,(float y,int color)> cells,long rank=0){
            string temp=path+Guid.NewGuid().ToString("N");
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var output=new BinaryWriter(File.Create(temp))){
                    if(rank>0)output.Write(rank);
                    output.Write(cells.Count);
                    foreach(var pair in cells){
                        output.Write(pair.Key);output.Write(pair.Value.y);output.Write(pair.Value.color);
                    }
                }
                File.Move(temp,path,true);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
