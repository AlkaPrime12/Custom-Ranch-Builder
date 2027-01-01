using System;
using System.Linq;
using System.Collections.Generic;
using SlimeCorralSpawn.SaveData;
using Starlight.UI;
using UnityEngine;
using Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        enum LetterPage { Edit,Stations,SelectStation,Speaker,Items,Options,Destinations }
        static LetterPage letterPage;
        static List<MissionItems.Choice> choices;
        static int choicePage,itemTab,itemCount;
        static string stationName,stationEdit,moveOffer;
        static float stationScale=1;
        static bool AtStation=>RanchNavigation.From==RanchNavigation.Source.Intercom;
        static string EditorTitle()=>letterPage switch{
            LetterPage.Stations or LetterPage.SelectStation=>"Intercom",
            LetterPage.Speaker=>T("Personajes","Characters"),
            LetterPage.Items=>T("Pedido","Delivery"),
            _=>T("Editar misión","Edit mission")
        };
        static void BackLetter(){
            if(letterPage==LetterPage.Edit || letterPage==LetterPage.Stations)Render(Page.Missions);
            else ShowLetter(LetterPage.Edit);
        }
        static void ShowLetter(LetterPage view){
            letterPage=view;choicePage=0;confirmDrop=false;
            if(view==LetterPage.Speaker)choices=MissionItems.Speakers();
            if(view==LetterPage.Items){choices=MissionItems.Catalog();itemTab=0;itemCount=1;}
            if(view==LetterPage.Stations || view==LetterPage.SelectStation){
                moveOffer=stationEdit=null;stationScale=1;stationName="Intercom "+MissionRegions.Current?.Name+" "+((MissionRegions.Current?.Story?.Stations.Count??0)+1);
            }
            Render(Page.MissionEdit);
        }
        static void TurnPage(int pages,int y){
            if(pages<2)return;
            PageArrow("<",-183,y,92,51,()=>{choicePage=(choicePage+pages-1)%pages;Render(Page.MissionEdit);},true);
            PageNumber((choicePage+1)+" / "+pages,0,y,200,48,20);
            PageArrow(">",183,y,92,51,()=>{choicePage=(choicePage+1)%pages;Render(Page.MissionEdit);},true);
        }
        static void EditStationFromScene(){
            var z=MissionRegions.Zones.Find(t=>t.Id==MissionStations.MoveZone);
            var s=z?.Story?.Stations.Find(t=>t.Id==MissionStations.MoveStation);
            if(s==null || !MissionRegions.Host){OpenWorlds();return;}
            MissionRegions.Editing=z;journalZone=z.Id;
            letterPage=LetterPage.Stations;stationEdit=null;moveOffer=s.Id;
            choicePage=z.Story.Stations.IndexOf(s)/5;stationName=s.Name;stationScale=s.Scale;
            Render(Page.MissionEdit);
            _status.text=T("Intercom protegido. Aceptá para moverlo o ajustar su tamaño.","Protected intercom. Accept to move or resize.");
        }
        static void StationsPanel(AreaZoneSaveEntry z){
            bool select=letterPage==LetterPage.SelectStation;
            var list=z.Story?.Stations??new List<WorldStation>();
            Field(T("Nombre","Name"),stationName,296,56,110,x=>stationName=x);
            Button(stationEdit==null?T("+ Colocar frente a mí","+ Place in front of me"):T("Mover aquí y renombrar","Move here and rename"),
                -270,218,532,60,()=>{
                if(!MissionRegions.CanAuthor || z!=MissionRegions.Current)return;
                if(!WorldStory.Valid(stationName,110) || (stationEdit==null && list.Count>=WorldStory.Limit)){
                    _status.text=T("Revisá el nombre y el límite de 24.","Check name and limit of 24.");return;
                }
                var cam=ModEntry.GetMainCamera();
                if(cam==null || OceanWorlds.PlayerPosition is not Vector3 pos)return;
                float yaw=cam.transform.eulerAngles.y+180;
                var rotation=Quaternion.Euler(0,yaw,0);
                var at=pos-rotation*Vector3.forward*3f-rotation*Vector3.right*1.45f;
                if(!Physics.Raycast(at+Vector3.up*2,Vector3.down,out var hit,8f,-1,QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(at+rotation*Vector3.right*2.9f*stationScale+Vector3.up*2,Vector3.down,out var second,8f,-1,QueryTriggerInteraction.Ignore) ||
                    hit.normal.y<.8f || second.normal.y<.8f || Math.Abs(second.point.y-hit.point.y)>.45f){
                    _status.text=T("Buscá suelo plano para las dos terminales.","Find level ground for both terminals.");return;
                }
                if(!z.VanillaMissions && (MissionRegions.At(hit.point)!=z || MissionRegions.At(second.point)!=z)){
                    _status.text=T("Colocá ambas terminales en la zona elegida.","Place both terminals inside the selected area.");return;
                }
                var p=MissionRegions.Local+hit.point-pos;
                var station=new WorldStation(stationEdit??Guid.NewGuid().ToString("N"),stationName.Trim(),p.x,p.y,p.z,yaw){Scale=stationScale};
                if(!station.Valid() || list.Exists(s=>s.Id!=station.Id && (MissionStations.At(z,s)-hit.point).sqrMagnitude<16)){
                    _status.text=T("Dejá espacio dentro del mundo.","Leave room inside the world.");return;
                }
                z.Story??=new WorldStory();
                if(stationEdit==null)z.Story.Stations.Add(station);
                else list[list.FindIndex(s=>s.Id==stationEdit)]=station;
                ModDataManager.ForceSave();
                if(select){letterDraft=letterDraft with{StationId=station.Id};ShowLetter(LetterPage.Edit);}
                else ShowLetter(LetterPage.Stations);
            });
            if(stationEdit!=null){
                Button(T("Cancelar","Cancel"),133,218,216,60,()=>ShowLetter(letterPage),true);
                SliderAt("Scale",402,218,252,60,160,(int)(100*stationScale),x=>stationScale=x/100f);
            }
            else Text(T("Buzón solo durante las entregas","Mailbox during deliveries only"),274,218,514,64,19);
            for(int i=choicePage*5;i<Math.Min(list.Count,choicePage*5+5);i++){
                var s=list[i];int y=122-i%5*78;
                Button(s.Name,select?0:-164,y,select?1072:744,64,()=>{
                    if(select){letterDraft=letterDraft with{StationId=s.Id};ShowLetter(LetterPage.Edit);}
                    else{stationEdit=s.Id;stationName=s.Name;stationScale=s.Scale;Render(Page.MissionEdit);}
                },s.Id!=(select?letterDraft.StationId:stationEdit)).richText=false;
                if(!select)Button(moveOffer==s.Id?T("Aceptar","Accept"):T("Quitar","Remove"),385,y,304,64,()=>{
                    if(!MissionRegions.CanAuthor || z!=MissionRegions.Current)return;
                    if(moveOffer==s.Id || z.LockedStations.Contains(s.Id) || z.Story.Missions.Exists(m=>m.StationId==s.Id)){
                        if(moveOffer==s.Id){stationEdit=s.Id;stationName=s.Name;stationScale=s.Scale;moveOffer=null;Render(Page.MissionEdit);return;}
                        moveOffer=s.Id;Render(Page.MissionEdit);
                        _status.text=T("Intercom protegido. Aceptá para moverlo o ajustar su tamaño.","Protected intercom. Accept to move or resize.");return;
                    }
                    list.Remove(s);ModDataManager.ForceSave();ShowLetter(letterPage);
                },true);
            }
            TurnPage((list.Count+4)/5,-284);
            _status=Text(select?T("Elegí un intercom o colocá uno.","Choose or place an intercom."):
                T("F junto al intercom abre el mensaje. Dispará al círculo de la otra terminal.","Press F at the intercom. Shoot deliveries into the other terminal’s circle."),0,-375,1065,92,20);
        }
        static void ChooseItem(bool speaker){
            if(!speaker){
                var tabs=new[]{T("Todos","All"),"Slimes",T("Comida","Food"),"Plorts",T("Objetos","Items")};
                for(int i=0;i<tabs.Length;i++){
                    int tab=i;
                    Button(tabs[i],-432+216*i,299,202,52,()=>{itemTab=tab;choicePage=0;Render(Page.MissionEdit);},tab!=itemTab);
                }
                Text(T("Cantidad","Amount"),-400,223,255,54,20);
                SliderAt("ItemCount",131,223,750,1,99,itemCount,x=>itemCount=(int)x);
            }
            var filtered=choices.Where(c=>speaker || itemTab==0 || c.Filter==itemTab).ToList();
            for(int i=choicePage*12;i<Math.Min(filtered.Count,choicePage*12+12);i++){
                var c=filtered[i];int x=-405+270*(i%4),y=(speaker?214:90)-i%12/4*129;
                Button("",x,y,256,118,()=>{
                    if(speaker){
                        letterDraft=letterDraft with{Sender=c.Name,RancherId=c.Id};ShowLetter(LetterPage.Edit);return;
                    }
                    var needs=letterDraft.Needs.ToList();
                    int ix=needs.FindIndex(n=>n.Item==c.Id);
                    var request=new WorldDemand(c.Id,itemCount);
                    if(ix>=0)needs[ix]=request;
                    else if(needs.Count<3)needs.Add(request);
                    else{_status.text=T("Quitá un objeto del pedido.","Remove an item first.");return;}
                    letterDraft=letterDraft with{Reach=false,TargetPackage=null,TargetName=null,Needs=needs.ToArray()};Render(Page.MissionEdit);
                },!letterDraft.Needs.Any(n=>n.Item==c.Id)).richText=false;
                SpriteIcon(c.Icon,x,y+25,54);
                Text(c.Name,x,y-31,242,47,18).raycastTarget=false;
            }
            TurnPage((filtered.Count+11)/12,speaker?-188:-267);
            if(!speaker){
                for(int j=0;j<letterDraft.Needs.Length;j++){
                    var n=letterDraft.Needs[j];var t=MissionItems.Resolve(n.Item);
                    int x=-411+264*j;
                    Button("     "+n.Amount+"   ×   "+T("Quitar","Remove"),x,-345,249,64,()=>{
                        letterDraft=letterDraft with{Needs=letterDraft.Needs.Where(v=>v!=n).ToArray()};Render(Page.MissionEdit);
                    },true);SpriteIcon(MissionItems.Icon(t),x-94,-345,42);
                }
                Button(T("Listo","Done"),403,-345,266,64,()=>ShowLetter(LetterPage.Edit));
            }
            _status=Text(filtered.Count==0?T("Sin resultados cargados","No loaded results"):speaker?"":T("Elegí hasta tres tipos. Repetí para actualizar la cantidad.","Choose up to three types. Select again to change the quantity."),0,-411,1076,44,18);
        }
        static void DisplayRancher(WorldMission letter,bool call=false){
            var r=MissionItems.Speaker(letter.RancherId);
            if(r==null){Text(letter.Sender,-345,32,365,120,24);return;}
            var bg=call?Box(0,100,1040,431,UIColor.AccentAlternate,26):Box(-345,8,384,449,UIColor.AccentAlternate,26);
            var sprite=r.GetDefaultBackground();
            if(sprite!=null){bg.sprite=sprite;bg.color=Color.white;bg.type=UnityEngine.UI.Image.Type.Simple;}
            bg.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            try{
                CallArt.Warm(letter);
                awaitingSpeaker=CallArt.Loading();
                if(ShowSpeaker(r,bg,call?dialogueIndex:0))return;
            }catch(Exception ex){ModEntry.LogErrorOnce("Intercom.Art",ex);}
            var icon=r.GetIcon();
            if(icon!=null){
                SpriteIcon(icon,call?0:-345,call?100:8,call?294:220);
                return;
            }
            ModEntry.LogInfo("[Intercom] Sin arte disponible para "+letter.Sender);
            Text(letter.Sender,call?0:-345,call?100:8,355,90,25);
        }
    }
}
