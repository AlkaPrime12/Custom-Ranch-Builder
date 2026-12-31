using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SlimeCorralSpawn.SaveData
{
    // Coordenadas locales al mundo. El progreso nunca se publica en el manifiesto.
    public sealed record WorldStation(string Id,string Name,float X,float Y,float Z,float Yaw)
    {
        public float Scale {get;init;}=1;
        internal bool Valid()=> Scale is >=.6f and <=1.6f && Guid.TryParseExact(Id,"N",out _) && WorldStory.Valid(Name,110) &&
            Math.Abs(X)<=10000 && Math.Abs(Y)<=10000 && Math.Abs(Z)<=10000 && float.IsFinite(Yaw);
    }
    public sealed record WorldDemand(string Item,int Amount);
    public sealed record WorldMission
    {
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string LinkId {get;init;}
        public string Sender {get;init;}="";
        public string StationId {get;init;}
        public string RancherId {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? MinPlayers {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string UnlockWorld {get;init;}
        public bool ConfirmDelivery {get;init;}
        public bool Continuation {get;init;}
        public int Priority {get;init;}
        public int TimeLimit {get;init;}
        public string Requires {get;init;}
        public string TargetPackage {get;init;}
        public string TargetName {get;init;}
        public string[] Lines {get;init;}=Array.Empty<string>();
        public int DelayMinutes {get;init;}
        public WorldDemand[] Needs {get;init;}=Array.Empty<WorldDemand>();
        public string Subject {get;init;}="";
        public string Message {get;init;}="";
        public bool Reach {get;init;}
        public float X {get;init;}
        public float Y {get;init;}
        public float Z {get;init;}
        public int Radius {get;init;}=5;
        internal void Validate(){
            bool legacy=StationId==null && RancherId==null && DelayMinutes==0 && Needs?.Length==0;
            if((!legacy && (!Guid.TryParseExact(StationId,"N",out _) || !WorldStory.Valid(RancherId,128))) ||
               MinPlayers is <1 or >16 || (UnlockWorld!=null && (!Guid.TryParseExact(UnlockWorld,"N",out _) || UnlockWorld==TargetPackage)) ||
               TimeLimit is <0 or >10080 || Priority is <0 or >3 ||
               Lines==null || Lines.Any(x=>!WorldStory.Valid(x,420)) || Lines.Sum(x=>(long)x.Length)>128000 ||
               (TargetPackage!=null && (!Reach || (TargetPackage!="vanilla" && !Guid.TryParseExact(TargetPackage,"N",out _)) || !WorldStory.Valid(TargetName,128))) ||
               DelayMinutes<0 || DelayMinutes>1440 || Needs==null || Needs.Length>3 ||
               (Reach && Needs.Length!=0) || Needs.Any(n=>n==null || !WorldStory.Valid(n.Item,200) || n.Amount<1 || n.Amount>99) ||
               Needs.Select(n=>n.Item).Distinct().Count()!=Needs.Length || !WorldStory.Valid(Sender,48) || !WorldStory.Valid(Subject,64) || !WorldStory.Valid(Message,420)
               || Radius<2 || Radius>30 || !Inside(X) || !Inside(Y) || !Inside(Z))
                throw new InvalidDataException("Misión inválida. Revisá los textos y el destino.");
            bool Inside(float f)=>float.IsFinite(f) && Math.Abs(f)<=10000;
        }
        internal bool Arrived(float x,float y,float z)=>
            Reach && (x-X)*(x-X)+(y-Y)*(y-Y)+(z-Z)*(z-Z)<=Radius*Radius;
    }

    public sealed class WorldStory
    {
        public const int Limit=24;
        public string OriginalId {get;set;}
        public string OriginalName {get;set;}
        public string Creator {get;set;}
        public string Description {get;set;}
        public List<string> Contributors {get;set;}=new();
        public List<WorldStation> Stations {get;set;}=new();
        public List<WorldMission> Missions {get;set;}=new();

        internal static bool Valid(string s,int length)=>!string.IsNullOrWhiteSpace(s) &&
            s.Length<=length && !s.Any(c=>char.IsControl(c) && c!='\n' && c!='\r');
        internal void Validate(bool published){
            if(Missions==null || Missions.Count>Limit || Missions.Any(m=>m==null) ||
               Contributors==null || Contributors.Count>64 || Contributors.Any(x=>!Valid(x,80)) ||
               (Description?.Length??0)>2000 || (Creator?.Length??0)>80 || (OriginalName?.Length??0)>96 ||
               (published && (!Guid.TryParseExact(OriginalId,"N",out _) ||
                 !Valid(OriginalName,96) || !Valid(Creator,80))))
                throw new InvalidDataException("Créditos o misiones inválidos.");
            if(Stations==null || Stations.Count>Limit || Stations.Any(s=>s==null || !s.Valid()) ||
               Stations.Select(s=>s.Id).Distinct().Count()!=Stations.Count)
                throw new InvalidDataException("Intercom inválido.");
            var links=new HashSet<string>();
            foreach(var m in Missions){
                if((m.Requires!=null && !links.Contains(m.Requires)) || (m.Continuation && m==Missions[0]))
                    throw new InvalidDataException("Falta una fase o misión anterior.");
                if(m.LinkId!=null && (!Guid.TryParseExact(m.LinkId,"N",out _) || !links.Add(m.LinkId)))
                    throw new InvalidDataException("Identificador de misión inválido.");
                m.Validate();
                if(m.StationId!=null && !Stations.Exists(s=>s.Id==m.StationId))
                    throw new InvalidDataException("Falta el intercom de la misión.");
            }
        }
        internal WorldStory Snapshot()=>new(){
            OriginalId=OriginalId,OriginalName=OriginalName,Creator=Creator,Description=Description,
            Contributors=new(Contributors),Stations=new(Stations),
            Missions=Missions.Select(m=>m with{Needs=m.Needs.ToArray(),Lines=m.Lines.ToArray()}).ToList()
        };

        internal WorldStory Publish(string id,string name,string by,string description,bool revision){
            var copy=Snapshot();
            if(!Valid(by,80))throw new InvalidDataException("Falta el nombre del autor.");
            if(!revision){
                copy.OriginalId=id;copy.OriginalName=name;copy.Creator=by;copy.Description=description;
            }else if(!string.Equals(by,Creator,StringComparison.OrdinalIgnoreCase) &&
                      !copy.Contributors.Contains(by,StringComparer.OrdinalIgnoreCase))copy.Contributors.Add(by);
            copy.Validate(true);
            return copy;
        }

        internal static WorldStory From(AreaMaps.AreaMapPackage map){
            map.Story?.Validate(true);
            var story=map.Story?.Snapshot()??new WorldStory {
                OriginalId=map.Id,OriginalName=map.Name,
                Creator=string.IsNullOrWhiteSpace(map.Author)?"Sin firma / Uncredited":map.Author,
                Description=map.Description
            };
            story.Validate(true);
            return story;
        }
    }

    public sealed class Encounter
    {
        public string Id {get;set;}=Guid.NewGuid().ToString("N");
        public float[] Position {get;set;}
        public float Yaw {get;set;}
        public string Gordo {get;set;}
        public int Fed {get;set;}
        public bool Done {get;set;}
        public string MissionId {get;set;}
        public string Blueprint {get;set;}
        public string Item {get;set;}
        public int Amount {get;set;}=1;
        public int Dispensed {get;set;}
        public Dictionary<string,int> Items {get;set;}=new();
        public string[] Blueprints {get;set;}=Array.Empty<string>();
        internal IEnumerable<KeyValuePair<string,int>> Rewards(){
            if(Item!=null)yield return new(Item,Amount);
            foreach(var reward in Items)yield return reward;
        }
        internal IEnumerable<string> Plans(){
            if(Blueprint!=null)yield return Blueprint;
            foreach(var id in Blueprints)yield return id;
        }
        internal static bool ValidId(string id)=>Guid.TryParseExact(id,"N",out _) ||
            id is {Length:>=49 and <=53} && id.StartsWith("area_encounter_",StringComparison.Ordinal) &&
            Guid.TryParseExact(id.Substring(15,32),"N",out _) && id[47]=='_' && int.TryParse(id[48..],out int i) && i>0;
        internal bool Valid()=>ValidId(Id) && Position?.Length==3 && Position.All(float.IsFinite) &&
            float.IsFinite(Yaw) && Fed>=0 && Amount is >=1 and <=20 && Dispensed>=0 && Items is {Count:<=32} &&
            Blueprints is {Length:<=64} && Items.All(p=>WorldStory.Valid(p.Key,200) && p.Key!=Item && p.Value is >=1 and <=20) &&
            Blueprints.All(p=>WorldStory.Valid(p,200) && p!=Blueprint) && Blueprints.Distinct().Count()==Blueprints.Length &&
            Dispensed<=Rewards().Sum(p=>p.Value) && (Gordo!=null
                ? WorldStory.Valid(Gordo,200) && Item==null && Blueprint==null && MissionId==null && Items.Count+Blueprints.Length==0
                : (Item!=null || Blueprint!=null || Items.Count+Blueprints.Length>0) && (Item==null || WorldStory.Valid(Item,200)) &&
                (Blueprint==null || WorldStory.Valid(Blueprint,200)) && (MissionId==null || Guid.TryParseExact(MissionId,"N",out _)));
        internal bool Available(AreaZoneSaveEntry zone){
            if(MissionId==null)return true;
            int index=zone?.Story?.Missions?.FindIndex(m=>m.LinkId==MissionId)??-1;
            return index>=0 && (zone.Done(index) || zone.Active(index));
        }
    }

    public sealed partial class AreaZoneSaveEntry
    {
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public WorldStory Story {get;set;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string EditionDescription {get;set;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int Completed {get;set;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Accepted {get;set;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool LocalStudio {get;set;}
        public int[] Delivered {get;set;}=Array.Empty<int>();
        public double Deadline {get;set;}
        public bool WaitForExit {get;set;}
        public bool VanillaMissions {get;set;}
        public string[] LockedLinks {get;set;}=Array.Empty<string>();
        internal bool Protected(int i)=>i>=0 && (i<LockedSteps || LockedLinks.Contains(Story.Missions[i].LinkId));
        public int LockedSteps {get;set;}
        public string[] LockedStations {get;set;}=Array.Empty<string>();
        public string[] MissionPacks {get;set;}=Array.Empty<string>();
        public double ReadyAt {get;set;}
        [JsonIgnore] internal bool Published => CustomWorld && !LocalStudio && PackageId!=CustomSlimes.OceanWorlds.Starter;
        // Completed remains the contiguous prefix for saves made before parallel orders.
        public sealed record Progress(bool Accepted,int[] Delivered,double Deadline,bool WaitForExit,double ReadyAt);
        public int? Selected {get;set;}
        public HashSet<int> Finished {get;set;}=new();
        public Dictionary<int,Progress> Parked {get;set;}=new();
        [JsonIgnore] internal int Step=>Selected??Completed;
        [JsonIgnore] internal int FinishedCount=>Completed+Finished.Count;
        internal bool Done(int i)=>i>=0 && (i<Completed || Finished.Contains(i));
        internal bool Active(int i)=>i==Step?Accepted:Parked.TryGetValue(i,out var p)&&p.Accepted;
        internal int CountAt(int i,int j)=>i==Step?Delivered[j]:Parked[i].Delivered[j];
        internal bool Unlocked(int i){
            if(i<0 || Story?.Missions==null || i>=Story.Missions.Count || Done(i))return false;
            var m=Story.Missions[i];
            if(i>0 && (m.Continuation || m.DelayMinutes>0) && !Done(i-1))return false;
            return m.Requires==null || Done(Story.Missions.FindIndex(x=>x.LinkId==m.Requires));
        }
        internal bool Selectable(int i)=>Unlocked(i) && (i==Step?ReadyAt==0:!Parked.TryGetValue(i,out var p)||p.ReadyAt==0);
        internal int ForStation(string station){
            if(Pending?.StationId==station && Pending!=null)return Step;
            int first=-1;
            for(int i=0;i<(Story?.Missions.Count??0);i++){
                if(Story.Missions[i].StationId!=station || !Selectable(i))continue;
                if(Active(i))return i;
                if(first<0)first=i;
            }
            return first;
        }
        internal bool SwitchTo(int i){
            if(!Selectable(i))return false;
            if(i!=Step){
                if(Accepted || ReadyAt>0)Parked[Step]=new(Accepted,Delivered,Deadline,WaitForExit,ReadyAt);
                Restore(i);
            }
            return true;
        }
        void Restore(int i){
            Selected=i==Completed?null:i;
            Parked.Remove(i,out var state);
            Accepted=state?.Accepted??false;Delivered=state?.Delivered??Array.Empty<int>();
            Deadline=state?.Deadline??0;WaitForExit=state?.WaitForExit??false;ReadyAt=state?.ReadyAt??0;
        }
        [JsonIgnore] internal WorldMission Pending => ReadyAt==0 && Unlocked(Step)?Story.Missions[Step]:null;
        internal bool ReadMission(int expected){
            if(expected!=Step || Accepted || Pending==null)return false;
            if(Pending.Reach || Pending.Needs.Length>0){
                Accepted=true;Delivered=new int[Pending.Needs.Length];
            }else Finish();
            return true;
        }
        internal bool Visit(float x,float y,float z){
            if(WaitForExit || !Accepted || Pending?.Arrived(x,y,z)!=true)return false;
            Finish();
            return true;
        }
        internal bool TrackArrival(bool here){
            if(!Accepted || Pending?.Reach!=true)return false;
            if(WaitForExit){if(!here)WaitForExit=false;return false;}
            return here && Visit(Pending.X,Pending.Y,Pending.Z);
        }
        internal bool CanSubmit()=>Accepted && Pending?.Needs.Length>0 && Pending.Needs.All(n=>Requested(n.Item)<0);
        internal bool Submit(string station,int step){
            if(step!=Step || !CanSubmit() || Pending.StationId!=station)return false;
            Finish();return true;
        }
        internal bool Expire(double now){
            if(!Accepted || Deadline<=0 || now<Deadline)return false;
            Deadline=0;WaitForExit=false;Accepted=false;
            Delivered=Array.Empty<int>();
            return true;
        }
        void Finish(){
            int next=Step+1;
            Finished.Add(Step);
            while(Finished.Remove(Completed))Completed++;
            Restore(Unlocked(next) && (Story.Missions[next].Continuation || Story.Missions[next].DelayMinutes>0)?next:Completed);
        }
        internal void EditedMission(int index,bool removed){
            // Preserve progress on other orders even when removing an earlier row.
            int current=Step;
            if(current!=index && (Accepted || ReadyAt>0))
                Parked[current]=new(Accepted,Delivered,Deadline,WaitForExit,ReadyAt);
            Parked.Remove(index);
            Finished.Remove(index);
            if(removed){
                int Shift(int i)=>i>index?i-1:i;
                Finished=Finished.Select(Shift).ToHashSet();
                Parked=Parked.ToDictionary(kv=>Shift(kv.Key),kv=>kv.Value);
                current=Shift(current);
                if(index<Completed)Completed--;
                while(Finished.Remove(Completed))Completed++;
            }else if(index<Completed){
                for(int i=index+1;i<Completed;i++)Finished.Add(i);
                Completed=index;
            }
            foreach(int i in Parked.Keys.ToArray())if(!Unlocked(i))Parked.Remove(i);
            Restore(Unlocked(current)?current:Completed);
        }
        internal void RestartStory(){
            Selected=null;Finished.Clear();Parked.Clear();
            Deadline=0;WaitForExit=false;Completed=0;Accepted=false;ReadyAt=0;Delivered=Array.Empty<int>();
        }
        internal int Requested(string id){
            if(!Accepted || Pending==null)return -1;
            var needs=Pending.Needs;
            for(int i=0;i<needs.Length;i++)
                if(needs[i].Item==id && Delivered[i]<needs[i].Amount)return i;
            return -1;
        }
        internal bool Deposit(string station,int step,string id){
            if(step!=Step || Pending?.StationId!=station)return false;
            int i=Requested(id);
            if(i<0)return false;
            Delivered[i]++;
            if(!Pending.ConfirmDelivery && CanSubmit())Finish();
            return true;
        }
        internal bool Release(double now){
            if(ReadyAt<=0 || !(now>=ReadyAt))return false;
            ReadyAt=0;
            return true;
        }
        internal void ValidateStory(){
            Story?.Validate(Published);
            int total=Story?.Missions.Count??0;
            if(Finished==null || Parked==null || Finished.Any(i=>i<=Completed || i>=total) ||
                (Step!=total && !Unlocked(Step)) || (Step==total && Completed!=total))
                throw new InvalidDataException("Selección inválida.");
            foreach(var (i,p) in Parked){
                if(p==null || i==Step || !Unlocked(i) || !double.IsFinite(p.Deadline) || !double.IsFinite(p.ReadyAt) ||
                   p.Deadline<0 || p.ReadyAt<0 || p.Delivered==null)throw new InvalidDataException("Progreso inválido.");
                var m=Story.Missions[i];
                if(p.Accepted?(p.ReadyAt!=0 || (!m.Reach && m.Needs.Length==0) || p.Delivered.Length!=m.Needs.Length ||
                   p.Delivered.Where((n,j)=>n<0 || n>m.Needs[j].Amount).Any() || (p.WaitForExit && !m.Reach) ||
                   (p.Deadline>0 && m.TimeLimit==0)):(p.ReadyAt==0 || m.DelayMinutes==0 || p.Delivered.Length!=0))
                    throw new InvalidDataException("Pedido inválido.");
            }
            if(!double.IsFinite(Deadline) || Deadline<0 || (Deadline>0 && (!Accepted || Pending?.TimeLimit is not >0)) ||
               (WaitForExit && (!Accepted || Pending?.Reach!=true)) || LockedSteps<0 || LockedSteps>(Story?.Missions.Count??0) ||
               LockedLinks==null || LockedStations==null || MissionPacks==null ||
               EditionDescription?.Length>2000 || Completed<0 || Completed>(Story?.Missions.Count??0) || !double.IsFinite(ReadyAt) || ReadyAt<0 ||
                (ReadyAt>0 && (Step==0 || Step>=Story.Missions.Count || Story.Missions[Step].DelayMinutes==0)) ||
                (Accepted && (Pending==null || (!Pending.Reach && Pending.Needs.Length==0))) ||
                Delivered==null || Delivered.Length!=(Accepted?Pending.Needs.Length:0) ||
                Delivered.Where((n,i)=>n<0 || n>Pending.Needs[i].Amount).Any() ||
                (Delivered.Length>0 && !Pending.ConfirmDelivery && Pending.Needs.All(n=>Requested(n.Item)<0)))
                throw new InvalidDataException("Progreso de misión inválido.");
        }
    }
}
