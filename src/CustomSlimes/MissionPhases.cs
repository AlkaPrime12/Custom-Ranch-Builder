using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.SaveData;
using Il2CppMonomiPark.SlimeRancher.World;
using Starlight.UI;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static int dialogueIndex;
        static WorldMission conversation;
        static int Phase(List<WorldMission> list,int index){
            int result=1;
            while(index>0 && list[index--].Continuation)result++;
            return result;
        }
        static int Minutes(AreaZoneSaveEntry z,WorldMission m){
            if(z.Pending!=m || !z.Accepted || z.Deadline<=0)return m.TimeLimit;
            var clock=Il2Cpp.SceneContext.Instance.TimeDirector;
            double now=clock.WorldTime();
            return Math.Max(0,(int)Math.Ceiling(60*(z.Deadline-now)/(clock.HoursFromNow(1)-now)));
        }
        static void DialoguePanel(AreaZoneSaveEntry z){
            var m=conversation;
            DisplayRancher(m,true);
            Text(T("Historia de fans · No oficial","Fan story · Unofficial"),0,349,1010,40,17);
            Box(0,-220,995,245,UIColor.AccentAlternate,40).color=new Color(.94f,.89f,.8f);
            var who=MissionItems.Speaker(m.RancherId);
            var nameplate=Box(-355,-94,310,62,UIColor.Accent,31);
            nameplate.color=who!=null && who.NameplateColor.a>.5f?who.NameplateColor:new Color(.19f,.54f,.82f);
            Text(m.Sender,-355,-94,280,56,24).color=Color.white;
            var body=Text(dialogueIndex==0?m.Message:m.Lines[dialogueIndex-1],0,-226,916,188,23,true);
            body.color=new Color(.16f,.26f,.34f);body.alignment=Il2CppTMPro.TextAlignmentOptions.TopLeft;
            body.richText=false;body.enableWordWrapping=true;
            bool last=dialogueIndex>=m.Lines.Length;
            Text((dialogueIndex+1)+" / "+(m.Lines.Length+1),-370,-395,201,58,22);
            Button(last?T("Ver misiones","Mission panel"):T("Siguiente","Next"),304,-391,393,61,()=>{
                if(!last){dialogueIndex++;Render(Page.Missions);return;}
                if(MissionRegions.Current==z && z.Pending==m && !z.Accepted)MissionLog.Read(z);
                conversation=null;OpenJournal();
            });
        }
        static void MissionOptions(AreaZoneSaveEntry z){
            var list=z.Story?.Missions??new List<WorldMission>();
            int index=editIndex<0?list.Count:editIndex;
            var m=letterDraft;
            int n=Math.Clamp(dialogueIndex,0,m.Lines.Length);
            void Change(WorldMission value){letterDraft=value;Render(Page.MissionEdit);}
            Text(T("Cuadro ","Text ")+(n+1)+" / "+(m.Lines.Length+1),-411,293,271,52,21);
            Button("<",-182,295,78,52,()=>{dialogueIndex=Math.Max(0,n-1);Render(Page.MissionEdit);},true);
            Button(">",-78,295,78,52,()=>{dialogueIndex=Math.Min(letterDraft.Lines.Length,n+1);Render(Page.MissionEdit);},true);
            Button(T("+ Texto","+ Text"),112,295,238,52,()=>{
                dialogueIndex=letterDraft.Lines.Length+1;
                Change(letterDraft with{Lines=letterDraft.Lines.Append("").ToArray()});
            });
            if(n>0)Button(T("Quitar texto","Remove text"),394,295,267,52,()=>{
                dialogueIndex=n-1;Change(letterDraft with{Lines=letterDraft.Lines.Where((x,i)=>i!=n-1).ToArray()});
            },true);
            Field(m.Sender,n==0?m.Message:m.Lines[n-1],162,164,420,x=>{
                if(n==0)letterDraft=letterDraft with{Message=x};
                else if(n<=letterDraft.Lines.Length)letterDraft=letterDraft with{Lines=letterDraft.Lines.Select((v,i)=>i==n-1?x:v).ToArray()};
            });
            if(index>0){
                Button(m.Continuation?T("Fase siguiente","Next phase"):T("Misión nueva","New mission"),-335,21,401,61,()=>{
                    var last=list[index-1];
                    Change(letterDraft with{Continuation=!m.Continuation,Requires=!m.Continuation?last.LinkId:null,
                        Sender=!m.Continuation?last.Sender:letterDraft.Sender,RancherId=!m.Continuation?last.RancherId:letterDraft.RancherId,
                        StationId=!m.Continuation?last.StationId:letterDraft.StationId});
                });
                var eligible=list.Take(index).Where(x=>x.LinkId!=null).ToList();
                var dep=eligible.FindIndex(x=>x.LinkId==m.Requires);
                Button(T("Requiere · ","Requires · ")+(dep<0?T("Orden de lista","List order"):eligible[dep].Subject),210,21,645,61,()=>{
                    Change(letterDraft with{Requires=dep+1>=eligible.Count?null:eligible[dep+1].LinkId});
                },true);
            }
            Button(T("Prioridad  ","Priority  ")+m.Priority,-337,-69,399,63,()=>Change(letterDraft with{Priority=(m.Priority+1)%4}));
            int min=m.MinPlayers??1;
            Button(T("Jugadores mínimos  ","Minimum players  ")+min,204,-69,604,63,()=>
                Change(letterDraft with{MinPlayers=min==16?null:min+1}),true);
            if(z.LocalStudio || z.VanillaMissions){
                var options=MissionRegions.Zones.Where(t=>t!=z && t.CustomWorld && t.PackageId!=m.TargetPackage && t.PackageId!=null).ToList();
                int idx=options.FindIndex(t=>t.PackageId==m.UnlockWorld);
                Button(T("Desbloquear mundo  ·  ","Unlock world  ·  ")+(idx<0?T("Ninguno","None"):options[idx].Name),
                    0,-298,1030,48,()=>Change(letterDraft with{UnlockWorld=idx+1<options.Count?options[idx+1].PackageId:null}),true);
            }
            Text(T("Minutos · 0 sin límite","Minutes · 0 unlimited"),-357,-155,343,61,21,true);
            SliderAt("Deadline",183,-155,697,0,1440,m.TimeLimit,x=>letterDraft=letterDraft with{TimeLimit=(int)x});
            Text(T("Al vencer se reinicia la fase. Los materiales entregados se consumen.","Expiry resets this phase. Deposited items are consumed."),0,-229,1030,64,18);
            Button(T("Volver al objetivo","Back to objective"),0,-366,626,65,()=>ShowLetter(LetterPage.Edit));
        }

        static void Destinations(AreaZoneSaveEntry z){
            var places=new List<(string label,string id,string name)>();
            foreach(var t in MissionRegions.Zones)
                if(t!=z && !t.VanillaMissions)places.Add((MissionRegions.Kind(t)+" · "+t.Name,t.PackageId,t.Name));
            var seen=new HashSet<string>();
            foreach(var zone in Resources.FindObjectsOfTypeAll<ZoneDefinition>()){
                if(zone==null || string.IsNullOrWhiteSpace(zone.name) || !seen.Add(zone.name))continue;
                string label=zone.name;
                try{label=zone.Name?.GetLocalizedString()??label;}catch{}
                places.Add(("Vanilla · "+label,"vanilla",zone.name));
            }
            void Choose(string id,string name,Vector3 p){
                letterDraft=letterDraft with{Reach=true,X=p.x,Y=p.y,Z=p.z,TargetPackage=id,TargetName=name,Needs=Array.Empty<WorldDemand>()};
                ShowLetter(LetterPage.Edit);
            }
            Button(T("Mi posición · ","My location · ")+z.Name,0,286,1040,65,()=>Choose(null,null,MissionRegions.Local));
            for(int i=choicePage*10;i<Math.Min(places.Count,choicePage*10+10);i++){
                var a=places[i];
                Button(a.label,i%2==0?-269:269,183-(i%10)/2*89,512,73,()=>Choose(a.id,a.name,Vector3.zero),true);
            }
            TurnPage((places.Count+9)/10,-284);
            Text(T("Elegir una visita reemplaza el pedido de objetos de esta fase.","Selecting a visit replaces the current phase’s item request."),0,-375,1072,70,19);
        }
    }
}
