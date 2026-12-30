using System;
using System.Linq;
using SlimeCorralSpawn.SaveData;
using Starlight.UI;
using Starlight.Enums;
using Starlight.Utils;
using Starlight.UI.Blueprints;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static float nextRefresh;
        static int shownMinutes;
        static string journalZone;
        static int letterIndex,editIndex,journalStep,journalSize;
        static bool confirmVisit,journalAccepted,confirmDrop,journalWaiting;
        static string journalCounts;
        static WorldMission letterDraft;
        static AreaZoneSaveEntry journalInstance;

        internal static RectTransform WorldHeading(RectTransform parent,string name){
            var theme=MenuEUtil.GetTheme(StarlightMenuTheme.Nature);
            var font=MenuFonts.ForLanguage(StarlightMenuFont.Native.GetFontTheme());
            var bar=new PanelUIBlueprintV01{Name="CRB.WorldName",Size=new(634,56),
                CornerRadius=28,CustomColor=new Color(.86f,.31f,.52f)}.Render(theme,font,parent);
            bar.anchorMin=bar.anchorMax=bar.pivot=new Vector2(.5f,1);
            bar.anchoredPosition=new Vector2(0,-20);
            bar.GetComponent<UnityEngine.UI.Image>().raycastTarget=false;
            var tmp=Label(name,580,53,32,false,UIColor.TextGeneral).Render(theme,font,bar).GetComponent<Il2CppTMPro.TextMeshProUGUI>();
            tmp.raycastTarget=false;tmp.color=Color.white;tmp.richText=false;
            return bar;
        }

        internal static RectTransform MissionMarker(RectTransform parent, bool intercom=false){
            var palette=MenuEUtil.GetTheme(StarlightMenuTheme.Nature);
            var font=MenuFonts.ForLanguage(StarlightMenuFont.Native.GetFontTheme());
            var pin=new PanelUIBlueprintV01{Name=intercom?"CRB.IntercomPin":"CRB.Mission",Size=new(39,39),
                CornerRadius=19,CustomColor=intercom?new Color(.34f,.9f,.88f):new Color(1f,.79f,.28f)}.Render(palette,font,parent);
            pin.anchoredPosition=Vector2.zero;
            pin.GetComponent<UnityEngine.UI.Image>().raycastTarget=false;
            var label=Label(intercom?"i":"!",36,36,28,false,UIColor.TextGeneral).Render(palette,font,pin);
            label.GetComponent<Il2CppTMPro.TextMeshProUGUI>().raycastTarget=false;
            return pin;
        }

        const string FanNoticeKey="CRB.FanStories.1";
        static bool showFanNotice;
        static int lastPartySize;
        static void StoryNotice(){
            Text(T("Historias de fans","Fan stories"),0,277,1044,70,32);
            Text(T("Las misiones, historias y diálogos de Custom Ranch Builder son creaciones de fans para ampliar el juego después de la aventura. No forman parte del canon. Monomi Park no los aprobó ni los respalda.",
                "Custom Ranch Builder stories, missions and dialogue are unofficial fan creations that extend post-game play. They are outside the official canon and have no approval or endorsement from Monomi Park."),0,135,990,178,22).enableWordWrapping=true;
            Text(T("Creá historias originales y aptas para todos. Pedí permiso y acreditá a otros autores. Evitá el acoso, los intercambios comerciales y las copias de contenido de otros juegos.",
                "Write original, family-friendly stories. Ask permission and credit other creators. Avoid harassment, commercial exchanges and copies of content from other games."),0,-20,990,133,20).enableWordWrapping=true;
            Text(T("Contenido no oficial de fans sujeto a la política de Monomi Park. Parte de los materiales pertenece a Monomi Park, LLC. © Monomi Park LLC.",
                "Unofficial fan content subject to the Fan Content Policy. Some materials belong to Monomi Park, LLC. © Monomi Park LLC."),0,-145,990,99,18).enableWordWrapping=true;
            Button(T("Política de fans","Fan Content Policy"),-255,-248,486,58,()=>Application.OpenURL("https://www.slimerancher.com/fan-content-policy/"),true);
            Button(T("Código de conducta","Code of Conduct"),255,-248,486,58,()=>Application.OpenURL("https://www.slimerancher.com/community-code-of-conduct/"),true);
            Button(T("Volver","Back"),-255,-354,486,65,()=>{showFanNotice=false;Render(Page.Missions);},true);
            Button(T("Entendido · Crear","Got it · Create"),255,-354,486,65,()=>{
                PlayerPrefs.SetInt(FanNoticeKey,1);PlayerPrefs.Save();showFanNotice=false;EditLetter(-1);
            });
        }
        static void OpenJournal(){
            showFanNotice=false;
            conversation=null;
            var z=MissionRegions.Current??(!AtStation?MissionRegions.Vanilla():null);
            if(z==null){if(AtStation)_menu.Close();else if(_status!=null)_status.text=T("No hay misiones en esta zona.","No missions in this area.");return;}
            journalZone=z.Id;
            MissionRegions.Editing=z;
            letterIndex=z.Step;
            Render(Page.Missions);
        }

        static void RefreshJournal(){
            if(Time.unscaledTime<nextRefresh)return;
            nextRefresh=Time.unscaledTime+.25f;
            var z=MissionRegions.Current;
            if(z==null || z.Id!=journalZone){OpenWorlds();return;}
            if(conversation!=null || showFanNotice)return;
            if(lastPartySize!=MissionRegions.PartySize){Render(Page.Missions);return;}
            if(journalWaiting!=(z.ReadyAt>0) || journalCounts!=string.Join(",",z.Delivered) || journalStep!=z.Step || journalSize!=(z.Story?.Missions.Count??0) || journalAccepted!=z.Accepted)
                OpenJournal();
            else if(journalInstance!=z || (z.Accepted && z.Deadline>0 && Minutes(z,z.Pending)!=shownMinutes))Render(Page.Missions);
        }

        static string DistanceText(WorldMission m){
            if(m.TargetPackage!=null)return T("Descubrir","Discover")+" · "+m.TargetName;
            var delta=new Vector3(m.X,m.Y,m.Z)-MissionRegions.Local;
            string direction=Math.Abs(delta.x)>Math.Abs(delta.z)?
                (delta.x>0?T("Este","East"):T("Oeste","West")):(delta.z>0?T("Norte","North"):T("Sur","South"));
            return direction+"  ·  "+Math.Round(delta.magnitude)+" m    /    "+T("Radio","Radius")+"  "+m.Radius+" m";
        }

        static void JournalPanel(){
            var z=MissionRegions.Current;
            if(z==null || z.Id!=journalZone){OpenWorlds();return;}
            journalInstance=z;lastPartySize=MissionRegions.PartySize;
            if(showFanNotice && MissionRegions.CanAuthor && !AtStation){StoryNotice();return;}
            shownMinutes=z.Accepted?Minutes(z,z.Pending):0;
            if(conversation!=null){DialoguePanel(z);return;}
            bool author=MissionRegions.CanAuthor && !AtStation;
            journalWaiting=z.ReadyAt>0;journalCounts=string.Join(",",z.Delivered);
            var list=z.Story?.Missions;
            journalStep=z.Step;journalSize=list?.Count??0;journalAccepted=z.Accepted;
            int visible=author || AtStation?journalSize:Math.Min(journalSize,z.Completed+(journalWaiting?0:1));
            if(!author && !AtStation)for(int i=0;i<journalSize;i++)if(z.Active(i)||z.Done(i)||i==z.Step && !journalWaiting)visible=i+1;
            var station=z.Story?.Stations.Find(s=>s.Id==MissionStations.Near);
            if(AtStation && (station==null || z.Pending==null || z.Pending.StationId!=station.Id)){
                Text(station?.Name??"Intercom",0,180,1070,78,30);
                Text(journalWaiting?T("Esperando el próximo mensaje","Waiting for next message"):
                    T("Sin mensajes nuevos acá.","No new messages here."),0,45,1040,94,23);
                return;
            }
            if(AtStation){
                letterIndex=z.Step;
                var choices=Enumerable.Range(0,journalSize).Where(i=>list[i].StationId==station.Id && z.Selectable(i)).ToArray();
                int index=Array.IndexOf(choices,z.Step);
                if(choices.Length>1){
                    void Pick(int delta){
                        conversation=null;dialogueIndex=0;
                        MissionLog.Select(z,choices[(index+delta+choices.Length)%choices.Length]);
                        OpenJournal();
                    }
                    Button("<",172,293,84,58,()=>Pick(-1),true);
                    Text((index+1)+" / "+choices.Length,356,293,246,58,21);
                    Button(">",494,293,84,58,()=>Pick(1),true);
                }
                if(z.Accepted)Button(T("Ver diálogo","Replay call"),-345,-320,376,62,()=>{
                    conversation=z.Pending;dialogueIndex=0;Render(Page.Missions);
                });
            }
            if(author){
                Button("Intercom",-119,291,210,58,()=>ShowLetter(LetterPage.Stations),true);
                Button("DLL",69,291,132,58,()=>{
                    try{var path=MissionPacks.Export(z);Text(System.IO.Path.GetFileName(path),40,247,920,32,15);}
                    catch(Exception ex){Text(ex.Message,0,247,1020,32,15);}
                },true);
            }
            Text(z.Name+"  "+z.FinishedCount+"/"+journalSize,-387,293,298,58,18,true,UIColor.TextCategory);
            if(author && journalSize<WorldStory.Limit)
                Button(T("+ Misión / fase","+ Mission / phase"),363,291,348,58,()=>EditLetter(-1));
            if(visible==0){
                Box(0,0,1074,369,UIColor.AccentAlternate,22);
                Text(author?T("Tu primera misión","Your first mission"):T("No hay mensajes","No messages"),0,76,904,68,32);
                Text(author?T("Colocá un intercom sobre terreno plano. Después elegí un personaje y creá un mensaje, un destino o un pedido.",
                    "Place an intercom on level ground. Choose a character and create a message, destination or delivery."):
                    T("Este mundo no tiene misiones.","This world has no missions."),0,-39,831,127,22);
                return;
            }
            letterIndex=Math.Clamp(letterIndex,0,visible-1);
            int start=letterIndex/5*5;
            if(AtStation)DisplayRancher(z.Pending);
            else for(int i=start;i<Math.Min(start+5,visible);i++){
                int pick=i;
                var m=list[i];
                if(!author && !z.Done(i) && !z.Active(i) && i!=z.Step)continue;
                string state=z.Done(i)?T("Hecha","Done"):z.Active(i)?T("Activa","Active"):
                    i==z.Step?T("Nuevo","New"):T("Borrador","Draft");
                Button((i+1)+"   /   "+state+"\n"+m.Subject,-345,178-(i-start)*100,392,88,()=>{
                    letterIndex=pick;Render(Page.Missions);
                },i!=letterIndex).richText=false;
            }
            if(!AtStation && visible>5){
                Button("<",-499,-324,84,54,()=>{letterIndex=start>0?start-5:visible-1;Render(Page.Missions);},true);
                Text((start/5+1)+" / "+((visible+4)/5),-345,-324,184,54,19);
                Button(">",-192,-324,84,54,()=>{letterIndex=start+5<visible?start+5:0;Render(Page.Missions);},true);
            }
            var letter=list[letterIndex];
            Box(210,-23,659,499,UIColor.AccentAlternate,22);
            var assigned=z.Story.Stations.Find(s=>s.Id==letter.StationId);
            bool locked=letterIndex==z.Step && !author && !AtStation && !z.Accepted && assigned!=null;
            var sender=MissionItems.Speaker(letter.RancherId);
            if(sender!=null)SpriteIcon(sender.GetIcon(),-73,170,66);
            Text(letter.Sender+"   "+new string('!',letter.Priority)+(letter.Continuation?T(" · Fase "," · Phase ")+Phase(list,letterIndex):"")+
                (letter.TimeLimit>0?"   ·   "+Minutes(z,letter)+" min":"")+
                (letter.MinPlayers>1?"   ·   "+letter.MinPlayers+T("+ jugadores","+ players"):""),242,174,515,43,19,true,UIColor.TextCategory);
            Text(letter.Subject,210,111,588,75,26,true);
            var body=Text(locked?T("Acercate al intercom y pulsá F para escuchar el mensaje.","Press F at the intercom to hear the message."):letter.Message,210,-58,588,239,20,true);
            body.enableWordWrapping=true;
            body.richText=false;
            body.alignment=Il2CppTMPro.TextAlignmentOptions.TopLeft;
            bool order=letter.Needs.Length>0;
            if(order && !locked){
                for(int j=0;j<letter.Needs.Length;j++){
                    var n=letter.Needs[j];int x=210+(2*j-letter.Needs.Length+1)*103;
                    int got=z.Done(letterIndex)?n.Amount:z.Active(letterIndex)?z.CountAt(letterIndex,j):0;
                    SpriteIcon(MissionItems.Icon(MissionItems.Resolve(n.Item)),x-53,-222,53);
                    Text(got+" / "+n.Amount,x+29,-222,115,48,19);
                }
            }else Text(letter.Reach && !locked?DistanceText(letter):assigned?.Name??T("Mensaje","Message"),210,-220,589,45,19,true,UIColor.TextCategory);
            if(letterIndex==z.Step && MissionRegions.Missing(z,letter) is string missing)
                Text(missing,210,-320,657,62,19);
            else if(letterIndex==z.Step && journalWaiting)
                Text(T("Esperando el próximo mensaje","Waiting for next message"),210,-320,657,62,19);
            else if(letterIndex==z.Step && !z.Accepted){
                if(assigned!=null && !AtStation)
                    Text(T("Abrí el intercom","Visit intercom")+"  ·  "+assigned.Name,210,-320,657,62,19);
                else Button(letter.Reach || order?T("Aceptar misión","Accept mission"):T("Marcar como leído","Mark as read"),210,-320,657,62,()=>{
                    if(MissionRegions.Current!=z || z.Pending!=letter)return;
                    conversation=letter;dialogueIndex=0;
                    Render(Page.Missions);
                });
            }else if(letterIndex==z.Step && z.CanSubmit()){
                if(AtStation)
                    Button(T("Entregar materiales","Submit materials"),210,-320,657,62,()=>{MissionLog.Submit(z);OpenJournal();});
                else Text(T("Confirmá con F en el intercom","Press F at the intercom to confirm"),210,-320,657,62,19);
            }else if(letterIndex==z.Step && z.WaitForExit)Text(T("Salí del destino y volvé a entrar.","Leave the destination and return."),210,-320,660,55,19);
            else if(letterIndex==z.Step)Text(order?T( "Dejá los materiales en el buzón de ","Leave supplies in the mailbox at ")+assigned?.Name:
                T("Buscá el signo ! en el mapa (M)","Look for ! on the map (M)"),210,-320,660,55,19);
            else if(z.FinishedCount==journalSize)Text(T("Misiones completadas","All missions complete"),210,-320,660,55,21);
            if(author){
                if(!z.Protected(letterIndex))Button(T("Editar","Edit"),376,-401,324,53,()=>EditLetter(letterIndex),true);
                if(!z.Published && z.LockedSteps==0 && z.LockedLinks.Length==0)Button(T("Reiniciar prueba","Restart test"),38,-401,317,53,()=>{
                    if(MissionRegions.CanAuthor && MissionRegions.Current==z){
                        z.RestartStory();ModDataManager.ForceSave();OpenJournal();
                    }
                },true);
            }
        }

        static void EditLetter(int index){
            var z=MissionRegions.Current;
            if(!MissionRegions.CanAuthor || z.Id!=journalZone)return;
            if(index<0 && PlayerPrefs.GetInt(FanNoticeKey,0)==0){
                showFanNotice=true;Render(Page.Missions);return;
            }
            editIndex=index;confirmDrop=confirmVisit=false;
            letterDraft=index<0?new WorldMission{LinkId=Guid.NewGuid().ToString("N")}:z.Story.Missions[index];
            letterDraft=letterDraft with{LinkId=letterDraft.LinkId??Guid.NewGuid().ToString("N")};
            dialogueIndex=0;
            ShowLetter(LetterPage.Edit);
        }

        static void MissionEditor(){
            if(!MissionRegions.CanAuthor || MissionRegions.Current.Id!=journalZone){OpenWorlds();return;}
            var z=MissionRegions.Current;
            if(letterPage==LetterPage.Stations || letterPage==LetterPage.SelectStation){StationsPanel(z);return;}
            if(letterPage==LetterPage.Options){MissionOptions(z);return;}
            if(letterPage==LetterPage.Destinations){Destinations(z);return;}
            if(letterPage!=LetterPage.Edit){ChooseItem(letterPage==LetterPage.Speaker);return;}
            var s=z.Story?.Stations.Find(t=>t.Id==letterDraft.StationId);
            Button(letterDraft.RancherId==null?T("Elegir personaje","Choose character"):letterDraft.Sender,-273,298,529,65,()=>ShowLetter(LetterPage.Speaker),true);
            SpriteIcon(MissionItems.Speaker(letterDraft.RancherId)?.GetIcon(),-490,298,58);
            Button(s?.Name??T("Elegir intercom","Choose intercom"),274,298,529,65,()=>ShowLetter(LetterPage.SelectStation),true).richText=false;
            Field(T("Asunto","Subject"),letterDraft.Subject,218,56,64,x=>letterDraft=letterDraft with{Subject=x});
            Field(T("Mensaje","Message"),letterDraft.Message,97,151,420,x=>letterDraft=letterDraft with{Message=x});
            bool order=letterDraft.Needs.Length>0;
            Button(T("Solo mensaje","Message only"),-363,-32,345,58,()=>{
                letterDraft=letterDraft with{Reach=false,TargetPackage=null,TargetName=null,Needs=Array.Empty<WorldDemand>()};Render(Page.MissionEdit);
            },letterDraft.Reach || order);
            Button(T("Descubrir lugar","Discover place"),0,-32,345,58,()=>ShowLetter(LetterPage.Destinations),!letterDraft.Reach);
            Button(T("Entrega","Delivery"),363,-32,345,58,()=>ShowLetter(LetterPage.Items),!order);
            if(letterDraft.TargetPackage!=null)Text(DistanceText(letterDraft),0,-116,1041,64,20);
            else if(letterDraft.Reach){
                Text(T("Radio en metros","Radius in meters"),-360,-116,354,56,20,true);
                SliderAt("MissionRadius",186,-116,705,2,30,letterDraft.Radius,x=>letterDraft=letterDraft with{Radius=(int)x});
            }else if(order){
                for(int j=0;j<letterDraft.Needs.Length;j++){
                    var n=letterDraft.Needs[j];int x=(j-1)*344;var item=MissionItems.Resolve(n.Item);
                    SpriteIcon(MissionItems.Icon(item),x-128,-116,54);
                    Text(n.Amount+" × "+MissionItems.Name(item,n.Item),x+36,-116,246,69,17);
                }
            }else Text(T("La misión termina al leer el mensaje.","Reading the message completes the mission."),0,-116,1041,64,20);
            if(editIndex>0 || (editIndex<0 && z.Story?.Missions.Count>0)){
                Text(T("Espera previa\nminutos de juego","Wait before mission\nin-game minutes"),-371,-208,337,67,19);
                SliderAt("DelayMinutes",185,-208,698,0,1440,letterDraft.DelayMinutes,x=>letterDraft=letterDraft with{DelayMinutes=(int)x});
            }else Text(T("La primera misión está disponible al entrar.","First mission available on arrival."),0,-208,1012,46,19);
            Button(T("Fases · diálogo · cooperativo","Phases · dialogue · co-op"),-277,-287,524,57,()=>ShowLetter(LetterPage.Options),true);
            _status=Text(order?T("Entrega con confirmación","Delivery with confirmation"):letterDraft.Reach?T("Visita, sin materiales","Visit, no items"):T("Solo lectura","Read only"),0,-335,1060,32,16);
            if(!order){
                Button(T("Detectar pedido","Detect items"),273,-287,507,57,()=>{
                    var catalog=MissionItems.Catalog().ToDictionary(x=>x.Id,x=>x.Name);
                    var suggested=MissionSuggestion.Parse(letterDraft.Message,catalog);
                    if(suggested==null){ShowLetter(LetterPage.Items);return;}
                    letterDraft=letterDraft with{Needs=suggested,Reach=false,TargetName=null,TargetPackage=null};
                    Render(Page.MissionEdit);
                },true);
            }else Text(T("Pedido · ","Order · ")+letterDraft.Needs.Length,272,-287,499,49,19);
            if(editIndex>=0)Button(confirmDrop?T("Confirmar borrado","Confirm deletion"):T("Eliminar","Delete"),-314,-382,443,65,()=>{
                if(!confirmDrop){confirmDrop=true;Render(Page.MissionEdit);return;}
                SaveLetter(true);
            },true);
            Button(T("Guardar misión","Save mission"),242,-382,592,65,()=>SaveLetter(false));
        }

        static void SaveLetter(bool remove){
            var z=MissionRegions.Current;
            if(!MissionRegions.CanAuthor || z.Id!=journalZone)return;
            z.Story??=new WorldStory();
            var list=z.Story.Missions;
            if(editIndex>=0 && z.Protected(editIndex))return;
            if(!remove && letterDraft.Reach && letterDraft.TargetPackage==null && letterDraft.Message.Any(char.IsDigit) &&
                !confirmVisit){
                confirmVisit=true;
                _status.text=T("Es una visita. Guardá otra vez para confirmar.","Visit only. Save again to confirm.");return;
            }
            if(remove && ((editIndex+1<list.Count && list[editIndex+1].Continuation) ||
                list.Any(t=>t.Requires!=null && t.Requires==list[editIndex].LinkId))){
                _status.text=T("Otra fase depende de ésta.","Another phase depends on this one.");return;
            }
            if(remove && list[editIndex].LinkId is string link && ModDataManager.GetCurrentData().Encounters.Exists(e=>e.MissionId==link)){
                _status.text=T("Quitá primero las cápsulas vinculadas.","Remove linked pods first.");return;
            }
            if(remove)list.RemoveAt(editIndex);
            else{
                var m=letterDraft with{ConfirmDelivery=letterDraft.Needs.Length>0,Sender=letterDraft.Sender.Trim(),Subject=letterDraft.Subject.Trim(),Message=letterDraft.Message.Trim()};
                if(!WorldStory.Valid(m.Sender,48)||!WorldStory.Valid(m.Subject,64)||!WorldStory.Valid(m.Message,420)){
                    _status.text=T("Completá el remitente, asunto y mensaje.","Enter sender, subject and message.");return;
                }
                if(m.RancherId==null || !z.Story.Stations.Exists(s=>s.Id==m.StationId)){
                    _status.text=T("Elegí un personaje y un intercom.","Choose a character and intercom.");return;
                }
                if(m.UnlockWorld!=null && (m.UnlockWorld==z.PackageId || m.UnlockWorld==m.TargetPackage ||
                    list.Where((_,i)=>i!=editIndex).Any(x=>x.TargetPackage==m.UnlockWorld) ||
                    MissionRegions.Zones.Any(t=>t.PackageId==m.UnlockWorld && t.Story?.Missions.Any(x=>x.UnlockWorld==z.PackageId)==true))){
                    _status.text=T("Elegí un mundo que no necesites para llegar a esta fase.","Choose a world that isn't needed to reach this phase.");return;
                }
                if(m.Lines.Any(x=>string.IsNullOrWhiteSpace(x))){_status.text=T("Completá los diálogos.","Complete the dialogue.");return;}
                try{m.Validate();}catch(Exception ex){_status.text=ex.Message;return;}
                if(editIndex>=0)list[editIndex]=m;
                else if(list.Count<WorldStory.Limit)list.Add(m);
            }
            if(editIndex>=0)z.EditedMission(editIndex,remove);
            ModDataManager.ForceSave();
            letterIndex=editIndex<0?list.Count-1:editIndex;
            Render(Page.Missions);
        }
    }
}
