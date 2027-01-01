using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Security.Cryptography;
using SlimeCorralSpawn.SaveData;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldChart
    {
        internal static int SheetSize(string zone)=>zone.Contains("/base/@local/",StringComparison.Ordinal)?768:OverlaySize;
        internal static string Archive(string zone)=>PathFor("atlas12/"+zone)+".atlas";
        internal static (string hash,int[] rgb) LoadAtlas(string zone){
            try{
                using var file=File.OpenRead(Archive(zone));
                using var stream=new DeflateStream(file,CompressionMode.Decompress);
                using var reader=new BinaryReader(stream);
                string hash=Convert.ToHexString(reader.ReadBytes(32));
                int size=reader.ReadInt32();
                if(size!=SheetSize(zone) && size!=N)return default;
                var data=new int[size*size];
                stream.ReadExactlyCompat(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
                return(hash,data);
            }catch(Exception){return default;}
        }
        static void ReadExactlyCompat(this Stream input,Span<byte> target){
            while(!target.IsEmpty){
                int n=input.Read(target);
                if(n==0)throw new EndOfStreamException();
                target=target.Slice(n);
            }
        }
        internal static int[] Atlas(string zone,List<Footprint> pieces,float width,float height,Climate sky,bool overlay,
            Task<(string hash,int[] rgb)> preload){
            if(zone.EndsWith("/edit",StringComparison.Ordinal)){
                var preview=pieces.ConvertAll(p=>p with{EditorPreview=true});
                return Raster(preview,width,height,sky,true,overlay?SheetSize(zone):N);
            }
            var stamp=new System.Text.StringBuilder();
            stamp.Append(FormattableString.Invariant($"16|{width:R}|{height:R}|{sky}|{overlay}"));
            var seen=new HashSet<string>();
            foreach(var p in pieces){
                if(p.Source!=null){
                    if(seen.Add(p.Source))stamp.Append('|').Append(p.Source).Append('|').Append(p.Sea);
                }else stamp.Append('|').Append(p).Append('|').Append(p.Elevation).Append('|').Append(p.Depth);
                stamp.Append('|').Append((int)p.Style).Append('|').Append(p.Glow).Append(p.Adjacent).Append('|').Append(p.Sea);
                if(p.Indices!=null){
                    stamp.Append('/').Append(p.Indices.Length).Append(':').Append(p.Color).Append(':').Append(p.Cap).Append(':').Append(p.Fine).Append(p.Native).Append(p.Cover).Append(':').Append(Appearance(p));
                    if(p.Source==null){
                        stamp.Append(Convert.ToHexString(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(p.Points.AsSpan()))));
                        stamp.Append(Convert.ToHexString(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(p.Indices.AsSpan()))));
                    }
                }
            }
            var digest=SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stamp.ToString()));
            var cache=preload!=null?preload.GetAwaiter().GetResult():LoadAtlas(zone);
            int size=overlay?SheetSize(zone):N;
            if(cache.hash==Convert.ToHexString(digest)&&cache.rgb?.Length==size*size)return cache.rgb;
            var rgb=Raster(pieces,width,height,sky,true,size,!zone.Contains("/base/@local/",StringComparison.Ordinal));
            string dest=Archive(zone),temp=dest+Guid.NewGuid().ToString("N");
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using(var output=new DeflateStream(File.Create(temp),System.IO.Compression.CompressionLevel.Fastest)){
                    output.Write(digest);output.Write(BitConverter.GetBytes(size));
                    output.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(rgb.AsSpan()));
                }
                File.Move(temp,dest,true);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            finally{try{File.Delete(temp);}catch(Exception){}}
            return rgb;
        }
    }
    internal static partial class WorldMapLayer
    {
        static readonly Dictionary<string,Task<(string hash,int[] rgb)>> warm=new();
        static readonly Dictionary<string,List<WorldChart.Footprint>> ready=new();
        static string CacheId(AreaZoneSaveEntry z)=>ModDataManager.CurrentSlotId+(z.CustomWorld?"/world/":"/base/")+z.Id;
        internal static void Preload(ModSaveData data){
            warm.Clear();Dirty();
            if(data.AreaZones==null)return;
            foreach(var z in data.AreaZones){
                if(z==null||z.VanillaMissions||warm.Count>=4)continue;
                var key=CacheId(z);
                warm[key]=Task.Run(()=>WorldChart.LoadAtlas(key));
            }
        }
        static float prepareAt;
        static SurveyQueue preparing;
        // Survey the next area on the Unity thread while the worker rasterizes the last one.
        // Keep at most two pending sheets and never upload two textures in a single tick.
        static readonly Queue<(string key,int hash,int size,int generation,Task<Color32[]> pixels)> uploads=new();
        static readonly Dictionary<string,(int signature,Task<Color32[]> pixels)> prepared=new();
        static readonly System.Threading.SemaphoreSlim rasterSlot=new(1);
        static System.Threading.CancellationTokenSource session=new();
        static string TextureKey(string id,float w,float h)=>FormattableString.Invariant($"{id}/{w:R}/{h:R}");
        static float LandSpan(List<WorldChart.Footprint> parts){
            float extent=64;
            foreach(var p in parts)extent=Math.Max(extent,Math.Max(Math.Abs(p.X)+p.W*.5f,Math.Abs(p.Z)+p.D*.5f)+16);
            return Mathf.Min(768,Mathf.Ceil((extent+8)/8)*16);
        }
        static void ClearPreparation(){
            attachmentsPending=false;
            session.Cancel();session.Dispose();session=new();
            preparing=null;uploads.Clear();pendingZone=null;pendingPieces=null;
            prepared.Clear();pendingZones.Clear();requestedRevision=-1;
            ChartStartup.Reset();
        }
        internal static bool Prepared=>!attachmentsPending && requestedRevision==revision && preparing==null && uploads.Count==0 && pendingZones.Count==0;
        internal static void WorldChanged(AreaZoneSaveEntry next){
            if(next!=null&&HasChart(next))return;
            requestedRevision=-1;prepareAt=0;
        }
        static bool HasChart(AreaZoneSaveEntry z){
            var id=CacheId(z);
            if(!ready.TryGetValue(id,out var parts))return false;
            if(parts.Count==0)return true;
            float w=z.CustomWorld?LandSpan(parts):Mathf.Max(32,z.Size[0]+48);
            float h=z.CustomWorld?w:Mathf.Max(32,z.Size[2]+48);
            return charts.TryGetValue(TextureKey(id,w,h),out var entry)&&entry.tex&&entry.hash==Signature(parts);
        }
        static readonly Queue<AreaZoneSaveEntry> pendingZones=new();
        static int requestedRevision=-1;
        static AreaZoneSaveEntry pendingZone;
        static List<WorldChart.Footprint> pendingPieces;
        internal static void Dirty(){
            revision++;ready.Clear();areas=null;localTiles.Clear();prepareAt=0;
        }
        static bool attachmentsPending;
        static float lastAttachment;
        internal static void ModelAttached(){
            attachmentsPending=true;
            lastAttachment=Time.unscaledTime;
        }
        // Driven by restoration, attachment and editing. Never walk residents from the frame loop.
        internal static void PrepareCharts(float now){
            // Model attachments arrive in bursts. Capture one stable snapshot per burst.
            bool editing=RanchScreen.MapTarget!=null;
            if(attachmentsPending && !editing){
                if(now-lastAttachment<(ChartStartup.Active?.08f:.45f))return;
                attachmentsPending=false;
                Dirty();
            }
            if(Prepared)return;
            if(!ModDataManager.IsSlotResolved || !Plots.PlotData.Registered || RanchNetwork.AwaitingInitialState ||
                changed||expansionMap!=null||Time.timeScale==0&&!ChartStartup.Active&&RanchScreen.MapTarget==null||
                !editing && (SceneBuilder.NativeSceneLoader.HeavyFrame||SceneBuilder.SceneBuilderManager.PrioritizingFloors))return;
            if(uploads.TryPeek(out var job) && job.pixels.IsCompleted){
                uploads.Dequeue();
                if(job.pixels.IsFaulted)ModEntry.LogErrorOnce("Chart.Bake",job.pixels.Exception);
                if(job.generation==revision && requestedRevision==revision && job.pixels.IsCompletedSuccessfully)
                    Upload(job.key,job.pixels,job.hash,job.size);
                else if(prepared.TryGetValue(job.key,out var entry) && entry.pixels==job.pixels)
                    prepared.Remove(job.key);
                return;
            }
            if(uploads.Count>=2)return;
            if(requestedRevision!=revision){
                // Don't throw away partial surveys on each attachment during initial restoration.
                if(ChartStartup.Active && SceneBuilder.SceneBuilderManager.PendingSpawns>0 && !SceneBuilder.SceneBuilderManager.StartupReady)return;
                if(prepareAt==0)prepareAt=now+(ChartStartup.Active?.08f:.32f);
                if(now<prepareAt)return;
                requestedRevision=revision;
                pendingZones.Clear();preparing=null;pendingPieces=null;pendingZone=null;
                var preview=RanchScreen.MapTarget;
                if(preview!=null && !HasChart(preview))pendingZones.Enqueue(preview);
                foreach(var z in ChartAreas())
                    if(z!=null && z!=preview && !z.VanillaMissions && z.Origin?.Length==3 && z.Size?.Length==3 &&
                        (z.CustomWorld?z.Id==OceanWorlds.Environment?.Id:!OceanWorlds.InWorld) &&
                        !HasChart(z))pendingZones.Enqueue(z);
            }
            if(preparing==null){
                if(!pendingZones.TryDequeue(out pendingZone))return;
                var z=pendingZone;
                preparing=new SurveyQueue();
                pendingPieces=Capture(z,new Vector2(z.Origin[0],z.Origin[2]),preparing);
                return;
            }
            float dt=Time.unscaledDeltaTime;
            int divisor=ChartStartup.Active ? (dt<.016f?225:dt<.023f?310:dt<.034f?490:900) :
                dt>.024f || SceneBuilder.SceneBuilderManager.PendingSpawns>0 ? 2700 : dt<.016f?900:1600;
            if(!preparing.FinishSlice(divisor))return;
            preparing=null;
            var done=pendingZone;var parts=pendingPieces;
            pendingPieces=null;pendingZone=null;
            if(parts.Count==0)return;
            float w=done.CustomWorld?LandSpan(parts):Mathf.Max(32,done.Size[0]+48);
            float h=done.CustomWorld?w:Mathf.Max(32,done.Size[2]+48);
            var id=CacheId(done);
            int hash=Signature(parts);
            int size=done.CustomWorld?WorldChart.N:WorldChart.SheetSize(id);
            if(done==RanchScreen.MapTarget)id+="/edit";
            uploads.Enqueue((TextureKey(id,w,h),hash,size,revision,Bake(id,parts,w,h,!done.CustomWorld,hash)));
        }
        static Task<Color32[]> Bake(string id,List<WorldChart.Footprint> pieces,float w,float h,bool overlay,int signature){
            string key=TextureKey(id,w,h);
            if(prepared.TryGetValue(key,out var saved)&&saved.signature==signature&&!saved.pixels.IsFaulted)return saved.pixels;
            warm.Remove(id,out var preload);
            var token=session.Token;
            var task=Task.Run(async ()=>{
                await rasterSlot.WaitAsync(token).ConfigureAwait(false);
                try{
                    token.ThrowIfCancellationRequested();
                    // The animated sea and weather have their own UI layers.
                    var rgb=WorldChart.Atlas(id,pieces,w,h,default,overlay,preload);
                    token.ThrowIfCancellationRequested();
                    var pixels=new Color32[rgb.Length];
                    for(int i=0;i<rgb.Length;i++)if(rgb[i]!=0)
                        pixels[i]=new Color32{r=(byte)(rgb[i]>>16),g=(byte)(rgb[i]>>8),b=(byte)rgb[i],a=rgb[i]>>24==0?(byte)255:(byte)(rgb[i]>>24)};
                    return pixels;
                }finally{rasterSlot.Release();}
            },token);
            if(prepared.Count>=4)foreach(string old in prepared.Keys){prepared.Remove(old);break;}
            prepared[key]=(signature,task);
            return task;
        }
        static Texture2D Upload(string key,Task<Color32[]> task,int signature,int size){
            if(prepared.TryGetValue(key,out var item)&&item.pixels==task)prepared.Remove(key);
            if(charts.TryGetValue(key,out var prior)&&prior.hash==signature&&prior.tex)return prior.tex;
            var pixels=task.GetAwaiter().GetResult();
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            try{
                tex.SetPixels32(pixels);tex.Apply(true,true);
                Remember(key,tex,signature);
                return tex;
            }catch{UnityEngine.Object.Destroy(tex);throw;}
        }
    }
}
