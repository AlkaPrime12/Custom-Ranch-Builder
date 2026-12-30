using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Starlight.Saving;

namespace SlimeCorralSpawn.SaveData
{
    // Starlight embeds this recovery copy in the host's game. The sidecar remains authoritative.
    public sealed class RanchCheckpoint : RootSave
    {
        [StoreInSave] public string Slot;
        [StoreInSave] public string Payload;
        const int MaxBytes=16*1024*1024;
        internal static RanchCheckpoint Pack(string slot,ModSaveData data){
            using var stream=new MemoryStream();
            using(var zip=new DeflateStream(stream,CompressionLevel.Fastest,true))
            using(var writer=new Utf8JsonWriter(zip)){
                JsonSerializer.Serialize(writer,data);
                writer.Flush();
                if(writer.BytesCommitted>MaxBytes)return null;
            }
            if(stream.Length>1024*1024)return null;
            return new RanchCheckpoint{Slot=slot,Payload=Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length)};
        }
        internal ModSaveData Restore(string slot){
            if(string.IsNullOrEmpty(slot) || slot!=Slot || Payload==null || Payload.Length>1400000)return null;
            using var zip=new DeflateStream(new MemoryStream(Convert.FromBase64String(Payload)),CompressionMode.Decompress);
            using var json=new MemoryStream();
            byte[] buffer=new byte[8192];
            int count;
            while((count=zip.Read(buffer,0,buffer.Length))>0){
                if(json.Length+count>MaxBytes)return null;
                json.Write(buffer,0,count);
            }
            json.Position=0;
            return JsonSerializer.Deserialize<ModSaveData>(json);
        }
    }
}
