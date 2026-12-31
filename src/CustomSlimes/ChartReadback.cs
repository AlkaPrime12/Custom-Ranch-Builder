using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class WorldMapLayer
    {
        // Requests own their staging resources until the GPU signals completion.
        // Only managed copies survive the frame in which GetDataRaw is valid.
        sealed class Transfer {
            internal AsyncGPUReadbackRequest Request;
            internal GraphicsBuffer Buffer;
            internal RenderTexture Target;
            internal int Size;
            internal Action<byte[]> Complete;
        }
        static readonly List<Transfer> transfers=new();
        static readonly HashSet<int> readingMeshes=new(),readingColors=new();
        static bool retrySurvey;
        static int epoch;
        static void PollTransfers(){
            for(int i=transfers.Count-1;i>=0;i--){
                var t=transfers[i];
                if(!t.Request.done && !t.Request.hasError)continue;
                transfers.RemoveAt(i);
                byte[] bytes=null;
                try{
                    if(!t.Request.hasError && t.Request.layerDataSize>=t.Size){
                        var ptr=t.Request.GetDataRaw(0);
                        if(ptr!=IntPtr.Zero){bytes=new byte[t.Size];Marshal.Copy(ptr,bytes,0,t.Size);}
                    }
                    if(bytes==null)ModEntry.LogErrorOnce("Chart.Readback",new InvalidOperationException("No se pudo leer la geometría o textura. Se usará la representación alternativa."));
                }catch(Exception ex){ModEntry.LogErrorOnce("Chart.Readback",ex);}
                finally{
                    t.Buffer?.Dispose();
                    if(t.Target)RenderTexture.ReleaseTemporary(t.Target);
                    t.Complete(bytes);
                }
            }
        }
        static void QueueMesh(Mesh mesh,int id){
            if(!SystemInfo.supportsAsyncGPUReadback){meshCopies[id]=null;return;}
            retrySurvey=true;
            if(readingMeshes.Contains(id)||transfers.Count>=12)return;
            readingMeshes.Add(id);
            int pending=0,version=epoch,remaining=32*1024*1024;
            bool failed=false;
            var data=new Dictionary<int,byte[]>();
            void Submit(int slot,GraphicsBuffer buffer){
                try{
                    int size=checked(buffer.count*buffer.stride);
                    if(size<=0||size>remaining){failed=true;return;}
                    remaining-=size;
                    transfers.Add(new Transfer{Buffer=buffer,Size=size,Request=AsyncGPUReadback.Request(buffer,size,0),
                        Complete=bytes=>{
                            if(version!=epoch)return;
                            if(bytes==null)failed=true;else data[slot]=bytes;
                            if(--pending!=0)return;
                            readingMeshes.Remove(id);
                            var copy=failed||!mesh?null:SceneMeshCpuRead.Decode(mesh,true,true,data);
                            meshCopies[id]=copy;
                            copiedVertices+=copy?.Positions.Length??0;
                        }});
                    pending++;buffer=null;
                }finally{buffer?.Dispose();}
            }
            try{
                int pos=mesh.GetVertexAttributeStream(VertexAttribute.Position);
                Submit(pos,mesh.GetVertexBuffer(pos));
                if(mesh.HasVertexAttribute(VertexAttribute.TexCoord0)){
                    int uv=mesh.GetVertexAttributeStream(VertexAttribute.TexCoord0);
                    if(uv!=pos)Submit(uv,mesh.GetVertexBuffer(uv));
                }
                Submit(-1,mesh.GetIndexBuffer());
            }catch(Exception e){failed=true;ModEntry.LogErrorOnce("Chart.Mesh",e);}
            if(pending==0){readingMeshes.Remove(id);meshCopies[id]=null;}
        }
        static void QueueColor(Texture2D texture,int id){
            if(!SystemInfo.supportsAsyncGPUReadback){patterns[id]=null;return;}
            retrySurvey=true;
            if(readingColors.Contains(id)||transfers.Count>=12)return;
            int version=epoch;
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(16,16,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            try{
                Graphics.Blit(texture,rt);
                transfers.Add(new Transfer{Target=rt,Size=1024,Request=AsyncGPUReadback.Request(rt,0,TextureFormat.RGBA32),
                    Complete=bytes=>{
                        if(version!=epoch)return;
                        readingColors.Remove(id);
                        if(bytes==null){patterns[id]=null;return;}
                        var colors=new int[256];
                        for(int i=0;i<256;i++)colors[i]=bytes[4*i]<<16|bytes[4*i+1]<<8|bytes[4*i+2];
                        patterns[id]=colors;
                    }});
                readingColors.Add(id);rt=null;
            }catch(Exception ex){patterns[id]=null;ModEntry.LogErrorOnce("Chart.Color",ex);}
            finally{RenderTexture.active=previous;if(rt)RenderTexture.ReleaseTemporary(rt);}
        }
    }
}
