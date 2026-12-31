using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;

namespace SlimeCorralSpawn.SaveData
{
    // Default JSON escaping keeps frames ASCII. Never deserialize a peer's save or a type name.
    internal sealed class RanchPacket
    {
        public int Protocol {get;set;}=240;
        public string Session {get;set;}
        public string Ticket {get;set;}
        public int Rejected {get;set;}
        public Dictionary<string,string> Before {get;set;}
        public int Revision {get;set;}
        public bool Full {get;set;}
        public Dictionary<string,string> Rows {get;set;}=new();
        internal const int Slice=16000, MaxParts=2048;
        // Host snapshots contain only strings. No Unity or transport calls run on the worker.
        internal System.Threading.Tasks.Task<string[]> SplitSnapshot() =>
            System.Threading.Tasks.Task.Run(() => Split(MaxParts));
        internal static Dictionary<string,string> Diff(Dictionary<string,string> prior,Dictionary<string,string> next){
            var rows=new Dictionary<string,string>();
            foreach(var item in next)
                if(!prior.TryGetValue(item.Key,out var old)||old!=item.Value)rows.Add(item.Key,item.Value);
            foreach(var key in prior.Keys)if(!next.ContainsKey(key))rows.Add(key,null);
            return rows;
        }
        internal static void Merge(Dictionary<string,string> into, Dictionary<string,string> changes){
            foreach(var row in changes)if(row.Value==null)into.Remove(row.Key);else into[row.Key]=row.Value;
        }
        internal string[] Split(int max){
            string json=JsonSerializer.Serialize(this);
            int count=(json.Length+Slice-1)/Slice;
            if(count>max)throw new InvalidDataException("La escena supera el tamaño de red.");
            var parts=new string[count];
            for(int i=0;i<count;i++)parts[i]=json.Substring(i*Slice,Math.Min(Slice,json.Length-i*Slice));
            return parts;
        }
        internal sealed class Receiver
        {
            private int id,next,count;
            private readonly System.Text.StringBuilder buf=new();
            internal double At;
            internal RanchPacket Receive(int seq,int part,int length,string s,double now,int max){
                if(length<1 || length>max || part<0 || part>=length || s==null || s.Length>Slice ||
                    part<length-1 && s.Length!=Slice)throw new InvalidDataException("Fragmento inválido");
                if(part==0){buf.Clear();id=seq;next=0;count=length;}
                if(id!=seq || next!=part || count!=length || part!=0&&now-At>12)
                    throw new InvalidDataException("Secuencia incompleta");
                At=now;buf.Append(s);
                if(++next<count)return null;
                var p=JsonSerializer.Deserialize<RanchPacket>(buf.ToString());
                buf.Clear();
                if(p==null||p.Protocol!=240||p.Ticket?.Length>32||p.Session?.Length>32||p.Before?.Count>512||p.Revision<0||p.Rows==null||p.Rows.Count>100000)
                    throw new InvalidDataException("Paquete incompatible");
                return p;
            }
        }
    }
}
