using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
using Starlight.Networking;
using SlimeCorralSpawn.CustomSlimes;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SceneBuilder;
using Rows=System.Collections.Generic.Dictionary<string,string>;

namespace SlimeCorralSpawn.SaveData
{
    internal static class RanchNetwork
    {
        private static readonly Dictionary<string,RanchPacket.Receiver> incoming=new();
        private static readonly Queue<RanchPacket> inbox=new();
        private static Rows confirmed=new(),sent;
        private static bool dirty,sendFull,live,guest,subscribed;
        private static double next,check,requestAt,deadline;
        private static int revision,seq,index;
        private static string[] frames;
        private static System.Threading.Tasks.Task<string[]> encoding;
        private static string slot,session,ticket,receipt;
        private static int rejected;
        private static double audit,noticeUntil;
        private static string notice;
        internal static bool ReadOnly {get;private set;}
        internal static bool AwaitingInitialState=>Multiplayer.IsClient && (!live || !guest || revision==0);
        internal static void SetReadOnly(bool locked){
            if(!Multiplayer.IsActive||Multiplayer.IsClient)return;
            ReadOnly=locked;Changed();
        }
        internal static void Refresh(){
            if(!live)return;
            if(guest){Request(-1,session??"");check=Now+5;}
            else sendFull=true;
        }
        private static void Report(string message){notice=message;noticeUntil=Now+6;}
        internal static string Status(bool es){
            if(!Multiplayer.IsActive)return "";
            if(Now<noticeUntil)return notice;
            if(!live||guest&&revision==0)return Loc.Native("Recibiendo rancho","Joining ranch");
            if(frames!=null)return (Loc.Native("Enviando ","Sending "))+(100*index/frames.Length)+"%";
            if(guest && ReadOnly)return Loc.Native("Solo lectura","Read only");
            if(sent!=null)return Loc.Native("Confirmando...","Confirming...");
            if(inbox.Count!=0||incoming.Count!=0)return Loc.Native("Recibiendo...","Receiving...");
            if(dirty || encoding!=null)return Loc.Native("Actualizando...","Updating...");
            return (guest?(Loc.Native("Invitado","Guest")):(Loc.Native("Anfitrión","Host")))+"   /   "+revision;
        }
        private static bool Editable(string k)=>k.Length>1 && k[0] is 'm' or 's' or 'b' or 'd' or 'g';
        private static bool Equal(Rows a,Rows b,string k)=>a.GetValueOrDefault(k)==b.GetValueOrDefault(k);
        internal static void Changed(){if(live)dirty=true;}
        private static double Now=>Time.realtimeSinceStartupAsDouble;
        private static void End(){
            bool wasGuest=guest;ReadOnly=false;session=ticket=receipt=null;rejected=0;audit=noticeUntil=0;
            // A departing host's last snapshot may still be serializing. Drop it
            // without clearing its dictionary or sending frames in the next session.
            live=guest=dirty=sendFull=false;confirmed=new();sent=null;revision=0;
            if(encoding!=null){
                _=encoding.ContinueWith(t=>{_ = t.Exception;},System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                encoding=null;
            }
            next=deadline=check=requestAt=0;slot=null;incoming.Clear();inbox.Clear();frames=null;
            CustomSlimes.MissionLog.ClearReceipts();
            RanchActors.Reset();
            ModDataManager.ExitGuest();
            if(wasGuest){RanchSession.End();LargoBook.EndShared();SlimeLibrary.EndShared();SpeciesLargos.Shared(null);}
        }
        [MultiplayerSync(SyncMode.Host), MethodImpl(MethodImplOptions.NoInlining)]
        private static void Request(int have,string world){
            if(Multiplayer.IsActive && Multiplayer.IsHost && !Multiplayer.Caller.IsLocal && (have!=revision || world!=session))
                sendFull=true;
        }
        [MultiplayerSync(SyncMode.Host), MethodImpl(MethodImplOptions.NoInlining)]
        private static void Edit(int id,int n,int count,string data){
            if(Multiplayer.IsActive && Multiplayer.IsHost && !Multiplayer.Caller.IsLocal)
                Read(id,n,count,data,16);
        }
        [MultiplayerSync, MethodImpl(MethodImplOptions.NoInlining)]
        private static void Publish(int id,int n,int count,string data){
            if(Multiplayer.IsClient && Multiplayer.Caller.IsHost)Read(id,n,count,data,RanchPacket.MaxParts);
        }
        private static void Read(int id,int n,int count,string data,int max){
            if(!live)return;
            string player=Multiplayer.Caller.Id;
            if(string.IsNullOrEmpty(player))return;
            try{
                if(!incoming.TryGetValue(player,out var r)){
                    if(incoming.Count>=16)return;
                    incoming[player]=r=new();
                }
                var p=r.Receive(id,n,count,data,Now,max);
                if(p==null)return;
                incoming.Remove(player);
                if(inbox.Count<16)inbox.Enqueue(p);
                else if(guest)Resync();else sendFull=true;
            }catch(Exception e){
                incoming.Remove(player);if(guest)Resync();
                ModEntry.LogErrorOnce("CRB.Packet",e);
            }
        }
        private static void Resync(){
            revision=0;sent=null;ticket=null;frames=null;check=0;inbox.Clear();incoming.Clear();
            Report("Resincronizando...");
        }
        // Scene entries dominate large saves. Compare their mutable arrays before reusing the wire value.
        private sealed class SavedModel{
            private string value,key,zone,native,finish,uid;
            internal string WireKey {get;private set;}
            private int tint;
            private float scale;
            private float[] pos,rot,size;
            private static bool Same(float[] a,float[] b)=>a==null?b==null:b!=null&&a.AsSpan().SequenceEqual(b);
            internal string Encode(SceneModelSaveEntry e){
                if(value!=null && uid==e.UniqueId && key==e.Key && zone==e.Zone && native==e.NativeId &&
                   tint==e.TintRgb && finish==e.Finish && scale==e.Scale && Same(pos,e.Position) &&
                   Same(rot,e.Rotation) && Same(size,e.Scale3))return value;
                if(WireKey==null || uid!=e.UniqueId)WireKey="m"+e.UniqueId;
                uid=e.UniqueId;key=e.Key;zone=e.Zone;native=e.NativeId;tint=e.TintRgb;finish=e.Finish;scale=e.Scale;
                pos=e.Position?.ToArray();rot=e.Rotation?.ToArray();size=e.Scale3?.ToArray();
                return value=JsonSerializer.Serialize(e);
            }
        }
        private static readonly ConditionalWeakTable<SceneModelSaveEntry,SavedModel> cache=new();
        internal static string ModelRow(SceneModelSaveEntry model)=>cache.GetValue(model,static _=>new SavedModel()).Encode(model);
        private static Rows Capture(ModSaveData data){
            var rows=new Rows(data.SceneModels.Count + data.Structures.Count + data.Plots.Count);
            void Add<T>(string kind,IEnumerable<T> items,Func<T,string> key){
                foreach(var x in items)if(x!=null){
                    var id=key(x);
                    if(!string.IsNullOrWhiteSpace(id))rows[kind+id]=JsonSerializer.Serialize(x);
                }
            }
            foreach(var model in data.SceneModels){
                if(string.IsNullOrEmpty(model?.UniqueId))continue;
                var saved=cache.GetValue(model,static _=>new SavedModel());
                string value=saved.Encode(model);
                rows[saved.WireKey]=value;
            }
            Add("s",data.Structures,x=>x.UniqueId);
            Add("p",data.Plots,x=>x.UniqueId);Add("b",data.Spawners,x=>x.Id);
            Add("d",data.Strokes,x=>x.UniqueId);Add("g",data.Polygons,x=>x.UniqueId);
            Add("z",data.AreaZones,x=>x.Id);
            Add("e",data.Encounters,x=>x.Id);
            if(!guest){
                rows["cLock"]=ReadOnly?"1":"0";RanchSession.Capture(data,rows);
                rows["cLargos"]=SpeciesLargos.Enabled?"1":"0";
                foreach(var entry in SlimeLibrary.Designs)
                    rows["v"+entry.Key.ToString("N")]=JsonSerializer.Serialize(entry.Value);
                foreach(var item in LargoBook.Items)if(item.Def!=null)
                    rows["l"+item.Def.ReferenceId]=JsonSerializer.Serialize(LargoBook.Read(item));
            }else foreach(var pair in confirmed)if(pair.Key[0] is 'v' or 'l' or 'c')rows[pair.Key]=pair.Value;
            return rows;
        }
        private static bool SameVector(float[] a,float[] b) =>
            a==null ? b==null : b!=null && a.AsSpan().SequenceEqual(b);

        private static void Apply(ModSaveData data,Rows changes,bool proposal){
            if(changes.Count==0)return;
            var remove=new AreaSelection();var add=new ModSaveData();
            foreach(var pair in changes){
                if(pair.Key.Length<2||pair.Key.Length>520||pair.Key.Any(char.IsControl))throw new InvalidDataException("ID");
                var id=pair.Key[1..];
                void Put<T>(HashSet<string> keys,List<T> list,Func<T,string> key){
                    keys.Add(id);
                    if(pair.Value==null)return;
                    var x=JsonSerializer.Deserialize<T>(pair.Value);
                    if(x==null||key(x)!=id)throw new InvalidDataException("ID inconsistente");
                    list.Add(x);
                }
                switch(pair.Key[0]){
                    case 'c' when !proposal && id is "Lock" or "Largos" or "Rules" or "Permits" or "Disabled" or "Portal" or "Nodes" or "Weather" or "Types" or "Fruit":break;
                    case 'l' when !proposal:break;
                    case 'v' when !proposal && Guid.TryParseExact(id,"N",out _):break;
                    case 'm':Put(remove.Models,add.SceneModels,x=>x.UniqueId);break;
                    case 's':Put(remove.Structures,add.Structures,x=>x.UniqueId);break;
                    case 'b':Put(remove.Spawners,add.Spawners,x=>x.Id);break;
                    case 'e' when !proposal:Put(remove.Encounters,add.Encounters,x=>x.Id);break;
                    case 'd':Put(remove.Strokes,add.Strokes,x=>x.UniqueId);break;
                    case 'g':Put(remove.Polygons,add.Polygons,x=>x.UniqueId);break;
                    case 'p' when !proposal:Put(remove.Plots,add.Plots,x=>x.UniqueId);break;
                    case 'z' when !proposal:Put(remove.Zones,add.AreaZones,x=>x.Id);break;
                    default:throw new InvalidDataException("Solo el anfitrión puede modificar parcelas o mundos.");
                }
            }
            AreaMapService.ValidateNetwork(add,proposal);
            if(!proposal){
                if(changes.TryGetValue("cLock",out var locked))ReadOnly=locked=="1";
                if(changes.TryGetValue("cLargos",out var enabled))SpeciesLargos.Shared(enabled=="1");
                foreach(var row in changes)if(row.Key[0]=='v'&&row.Value!=null)
                    SlimeLibrary.SharedDesign(Guid.ParseExact(row.Key[1..],"N"),JsonSerializer.Deserialize<SlimeDesign>(row.Value));
                foreach(var row in changes)if(row.Key[0]=='l')
                    LargoBook.Shared(row.Key[1..],row.Value==null?null:JsonSerializer.Deserialize<SlimeDesign>(row.Value));
            }
            var copy=data.CopyForAreaEdit();
            void Patch<T>(List<T> list,HashSet<string> ids,List<T> extra,Func<T,string> key){
                if(ids.Count==0)return;
                list.RemoveAll(x=>x!=null&&ids.Contains(key(x)));list.AddRange(extra);
            }
            Patch(copy.SceneModels,remove.Models,add.SceneModels,x=>x.UniqueId);
            Patch(copy.Structures,remove.Structures,add.Structures,x=>x.UniqueId);
            Patch(copy.Plots,remove.Plots,add.Plots,x=>x.UniqueId);
            Patch(copy.Spawners,remove.Spawners,add.Spawners,x=>x.Id);
            Patch(copy.Encounters,remove.Encounters,add.Encounters,x=>x.Id);
            Patch(copy.Strokes,remove.Strokes,add.Strokes,x=>x.UniqueId);
            Patch(copy.Polygons,remove.Polygons,add.Polygons,x=>x.UniqueId);
            Patch(copy.AreaZones,remove.Zones,add.AreaZones,x=>x.Id);
            // Py8 owns the live purchase menu, silo pointers and active crop.
            // A delta in contents/upgrades must not destroy the plot under that UI.
            if(!proposal && add.Plots.Count!=0){
                foreach(var entry in add.Plots){
                    var prior=data.Plots.Find(x=>x?.UniqueId==entry.UniqueId);
                    if(prior==null || prior.PlotType!=entry.PlotType || prior.PlotSize!=entry.PlotSize ||
                        !SameVector(prior.Position,entry.Position) || !SameVector(prior.Rotation,entry.Rotation) ||
                        !SameVector(prior.Scale,entry.Scale))continue;
                    if(Plots.PlotData.UpdateSnapshot(entry))remove.Plots.Remove(entry.UniqueId);
                }
            }
            bool modelsChanged=remove.Models.Count!=0;
            foreach(var x in add.SceneModels)
                if(SceneBuilderManager.TryUpdateFinish(x))remove.Models.Remove(x.UniqueId);
            AreaMapService.RemoveFromWorld(remove);
            bool chartChanged=modelsChanged||remove.Structures.Count!=0||remove.Polygons.Count!=0||
                changes.ContainsKey("cPortal")||remove.Zones.Any(id=>{
                    var before=data.AreaZones.Find(x=>x?.Id==id);
                    var after=copy.AreaZones.Find(x=>x?.Id==id);
                    return before==null||after==null||before.CustomWorld!=after.CustomWorld||
                        before.VanillaMissions!=after.VanillaMissions||!SameVector(before.Origin,after.Origin)||
                        !SameVector(before.Size,after.Size) ||
                        !MapDistrict.Same(before.Districts,after.Districts);
                });
            ModDataManager.ReplaceCurrentData(copy,chartChanged);
            if(remove.Plots.Count!=0)WorldMapLayer.PlotsChanged();
            if(!proposal)RanchSession.Apply(copy,changes);
            foreach(var x in add.Plots)Plots.PlotData.RegisterFromSave(x);
            foreach(var x in add.Structures)UI.StructureManager.RegisterFromSave(x);
            foreach(var x in add.Strokes)Placement.FreeDrawTool.RegisterFromSave(x);
            foreach(var x in add.Polygons)Placement.PolygonTool.RegisterFromSave(x);
            foreach(var x in add.SceneModels)if(remove.Models.Contains(x.UniqueId))SceneBuilderManager.RegisterFromSave(x);
            if(remove.Models.Count!=0)SceneBuilderManager.RequestSpawnRebuild();
            if(add.Spawners.Count>0)Spawners.SpawnerManager.AttachImported(add.Spawners);
            if(proposal)ModDataManager.Save();
        }
        private static void Accept(RanchPacket p,ModSaveData data){
            if(!guest){
                if(p.Full||p.Session!=session||p.Revision>revision||p.Revision<1||
                   !Guid.TryParseExact(p.Ticket,"N",out _)||p.Before==null||p.Rows.Count>512){
                    sendFull=true;return;
                }
                // Compare the actual host values, including edits that have not been flushed yet.
                var current=Capture(data);
                var accepted=new Rows();receipt=p.Ticket;rejected=0;dirty=true;
                foreach(var pair in p.Rows){
                    var k=pair.Key;
                    if(ReadOnly||!Editable(k)||!p.Before.ContainsKey(k)){rejected++;continue;}
                    if(Equal(current,p.Rows,k))continue;
                    if(Equal(current,p.Before,k))accepted.Add(k,pair.Value);
                    else rejected++;
                }
                try{Apply(data,accepted,true);}
                catch{rejected=p.Rows.Count;sendFull=true;throw;}
                return;
            }
            if(!Guid.TryParseExact(p.Session,"N",out _) || p.Before!=null){Resync();return;}
            bool same=p.Session==session;
            if(same&&p.Revision<revision)return;
            if(!p.Full&&(!same||revision==0||p.Revision!=revision+1)){Resync();return;}
            var actual=Capture(data);
            var expected=p.Full?new Rows():new Rows(confirmed);
            RanchPacket.Merge(expected,p.Rows);
            var visible=new Rows(expected);
            bool ack=ticket!=null&&p.Ticket==ticket;
            bool pending=false;
            if(same && revision!=0 && expected.GetValueOrDefault("cLock")!="1"){
                // A peer's update is not an acknowledgement of our own transaction.
                // Keep local edits made after send, even on the very same object.
                foreach(var pair in RanchPacket.Diff(confirmed,actual)){
                    var k=pair.Key;
                    if(!Editable(k))continue;
                    bool inFlight=sent!=null&&sent.ContainsKey(k);
                    if(inFlight&&ack&&p.Rejected>0&&!Equal(sent,expected,k))continue;
                    if(inFlight&&ack&&Equal(sent,actual,k))continue;
                    if(!inFlight&&!Equal(confirmed,expected,k)){
                        if(!Equal(actual,expected,k))Report("Conflicto · prevalece anfitrión");
                        continue;
                    }
                    if(pair.Value==null)visible.Remove(k);else visible[k]=pair.Value;
                    pending|=!Equal(visible,expected,k);
                }
                // A rapid undo can put the local object back at its original value.
                if(sent!=null)foreach(var k in sent.Keys){
                    if(!Equal(actual,confirmed,k)||Equal(actual,sent,k))continue;
                    if(ack&&p.Rejected>0&&!Equal(sent,expected,k))continue;
                    if(actual.TryGetValue(k,out string value))visible[k]=value;else visible.Remove(k);
                    pending|=!Equal(visible,expected,k);
                }
            }
            if(!same && revision!=0)WorldMapLayer.ResetCharts();
            Apply(data,RanchPacket.Diff(actual,visible),false);
            if(ack&&p.Rejected>0)Report("Conflictos: "+p.Rejected);
            if(ack||!same){ticket=null;sent=null;}
            confirmed=expected;revision=p.Revision;session=p.Session;dirty=pending;
        }
        private static void Propose(Rows delta){
            // Limit per transaction, not per creation. Remaining objects follow their acknowledgement.
            int count=Math.Min(512,delta.Count);
            while(count>0){
                var batch=delta.Take(count).ToDictionary(x=>x.Key,x=>x.Value);
                var previous=batch.Keys.ToDictionary(k=>k,k=>confirmed.GetValueOrDefault(k));
                var p=new RanchPacket{Session=session,Revision=revision,Ticket=Guid.NewGuid().ToString("N"),Before=previous,Rows=batch};
                try{Send(p);}
                catch(InvalidDataException)when(count>1){count/=2;continue;}
                ticket=p.Ticket;sent=batch;deadline=Now+15;return;
            }
        }
        private static void Send(RanchPacket p){
            if(!guest && (p.Full || p.Rows.Count>=256))encoding=p.SplitSnapshot();
            else frames=p.Split(guest?16:RanchPacket.MaxParts);
            index=0;seq++;
        }
        private static void Flush(){
            for(int i=0;i<2 && frames!=null;i++){
                if(guest)Edit(seq,index,frames.Length,frames[index]);
                else Publish(seq,index,frames.Length,frames[index]);
                if(++index==frames.Length)frames=null;
            }
        }
        internal static void Tick(){
            if(!Multiplayer.IsInstalled || !Multiplayer.IsActive){
                if(subscribed){Multiplayer.SessionEnded-=End;subscribed=false;}
                if(live||ModDataManager.IsGuest)End();
                return;
            }
            if(!subscribed){Multiplayer.SessionEnded+=End;subscribed=true;}
            if(live && (guest!=Multiplayer.IsClient || !guest&&slot!=ModDataManager.CurrentSlotId))End();
            if(!UI.CursorGuard.InGameplay)return;
            if(!SlimeLibrary.Ready)return;
            if(Multiplayer.IsClient){
                if(live&&!ModDataManager.IsGuest)Resync();
                ModDataManager.EnterGuest();
            }
            else if(!ModDataManager.HasLoadedSlot())return;
            if(!live){
                live=true;guest=Multiplayer.IsClient;slot=ModDataManager.CurrentSlotId;
                session=guest?null:Guid.NewGuid().ToString("N");sendFull=!guest;dirty=true;audit=Now+4;
            }
            double now=Now;
            try{
                if(encoding!=null){
                    if(!encoding.IsCompleted)return;
                    var job=encoding;encoding=null;
                    frames=job.GetAwaiter().GetResult();
                }
                if(frames!=null){Flush();return;}
                if(inbox.Count>0&&(guest||receipt==null)){
                    Accept(inbox.Dequeue(),ModDataManager.GetCurrentData());
                }
                if(guest && sent!=null && now>deadline)Resync();
                if(guest && now>=check){
                    if(incoming.Count==0)Request(revision,session??"");check=now+(revision==0?2:5);
                }
                if(now>=audit){
                    audit=now+4;
                    if(guest && incoming.Values.Any(r=>now-r.At>12)){Resync();return;}
                    if(!guest)dirty=true;
                }
                if(now<next||guest&&(revision==0||sent!=null))return;
                if(now>deadline+15 && !guest){
                    foreach(var peer in incoming.Where(kv=>now-kv.Value.At>12).Select(kv=>kv.Key).ToList())incoming.Remove(peer);
                    deadline=now;
                }
                bool full=!guest&&sendFull&&now>=requestAt;
                if(!dirty&&!full)return;
                next=now+.16;
                var current=Capture(ModDataManager.GetCurrentData());dirty=false;
                var delta=RanchPacket.Diff(confirmed,current);
                if(guest){
                    var denied=delta.Keys.Where(k=>ReadOnly||!Editable(k)).ToList();
                    foreach(var key in denied)delta.Remove(key);
                    if(denied.Count!=0){
                        Apply(ModDataManager.GetCurrentData(),RanchPacket.Diff(current,WithChanges(confirmed,delta)),false);
                        current=WithChanges(confirmed,delta);
                    }
                    if(delta.Count==0)return;
                    Propose(delta);
                }else{
                    if(!full&&delta.Count==0&&receipt==null)return;
                    int nextRevision=revision+(delta.Count!=0||revision==0||receipt!=null?1:0);
                    Send(new RanchPacket{Session=session,Ticket=receipt,Rejected=rejected,Full=full,Revision=nextRevision,Rows=full?current:delta});
                    receipt=null;rejected=0;
                    if(full){sendFull=false;requestAt=now+2;}
                    revision=nextRevision;confirmed=current;
                }
                Flush();
            }catch(Exception e){
                frames=null;if(guest)Resync();else sendFull=true;
                next=now+2;ModEntry.LogErrorOnce("CRB.Network",e);
            }
        }
        private static Rows WithChanges(Rows current,Rows diff){
            var result=new Rows(current);RanchPacket.Merge(result,diff);return result;
        }
    }
}
