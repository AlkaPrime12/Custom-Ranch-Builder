using System;
using System.Collections.Generic;
using System.Linq;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using Starlight.Utils;
using UnityEngine;
using Choice=SlimeCorralSpawn.CustomSlimes.MissionItems.Choice;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static int encounterTab,encounterPage,quantity,linked,filter;
        static Choice species,loot;
        static readonly Dictionary<string,int> podItems=new();
        static readonly HashSet<string> podPlans=new();
        static List<Choice> options;
        static AreaZoneSaveEntry editZone;
        static string deleting;
        static void OpenEncounters()=>OpenAreaPods(MissionRegions.Here,0);
        static void OpenAreaPods(AreaZoneSaveEntry z,int tab=1){
            editZone=z;
            quantity=1;linked=-1;filter=0;species=loot=null;podItems.Clear();podPlans.Clear();
            EncounterTab(tab);
        }
        static void EncounterTab(int tab){
            encounterTab=tab;encounterPage=0;deleting=null;
            options=new();
            if(tab==0){
                var seen=new HashSet<string>();
                foreach(var t in LookupEUtil.gordoTypes)
                    if(t!=null && !string.IsNullOrEmpty(t.ReferenceId) && t.prefab!=null &&
                        t.prefab.GetComponent<Il2Cpp.GordoEat>()!=null && seen.Add(t.ReferenceId))
                        options.Add(new(t.ReferenceId,MissionItems.Name(t,t.name),MissionItems.Icon(t),0));
            }
            if(tab==1)options=MissionItems.Catalog();
            if(tab==2)foreach(var g in Gadgets.GadgetFactory.GetCatalog()){
                if(g.Def==null || string.IsNullOrWhiteSpace(g.Id))continue;
                options.Add(new(g.Id,MissionItems.Name(g.Def,g.Display),g.Def.Icon,0));
            }
            Render(Page.Encounters);
        }

        static void EncounterPanel(){
            string[] titles={"Gordos",T("Contenido","Contents"),T("Planos","Blueprints"),T("Colocados","Placed")};
            void Refresh()=>Render(Page.Encounters);
            for(int i=0;i<4;i++){
                int index=i;
                Button(titles[i],(i-1.5f)*274,307,265,62,()=>EncounterTab(index),i!=encounterTab);
            }
            if(Multiplayer.IsClient || ModDataManager.IsGuest || !ModDataManager.HasLoadedSlot() || editZone!=null && !MissionRegions.Zones.Contains(editZone)){
                Text(T("Solo el anfitrión puede editar esta zona.","Only the host can edit this area."),0,40,1000,85);return;
            }
            var data=ModDataManager.GetCurrentData();
            bool placed=encounterTab==3,gordo=encounterTab==0;
            var list=placed?data.Encounters.FindAll(e=>WorldEncounters.Inside(e,editZone)):null;
            var choices=encounterTab==1 && filter!=0?options.FindAll(x=>x.Filter==filter):options;
            int pages=Math.Max(1,placed?(list.Count+4)/5:(choices.Count+8)/9);
            encounterPage=Math.Clamp(encounterPage,0,pages-1);
            void Advance(int delta){encounterPage=(encounterPage+delta+pages)%pages;deleting=null;Refresh();}
            Button("<",-492,215,98,52,()=>Advance(-1),true);
            Button(">",492,215,98,52,()=>Advance(1),true);
            Text((encounterPage+1)+" / "+pages,-337,215,166,50,20);
            if(encounterTab==1){
                string[] labels={T("Todo","All"),"Slimes",T("Comida","Food"),"Plorts",T("Recursos","Resources")};
                for(int i=0;i<labels.Length;i++){
                    int k=i;Button(labels[i],-184+i*135,215,128,50,()=>{filter=k;encounterPage=0;Refresh();},filter!=i);
                }
            }else Text(editZone?.Name??T("Isla Arcoíris","Rainbow Island"),83,215,642,48,22);
            if(placed){
                if(list.Count==0)Text(T("Esta zona está vacía.","Nothing placed here yet."),0,-50,950,56);
                for(int i=0;i<5 && encounterPage*5+i<list.Count;i++){
                    var e=list[encounterPage*5+i];int y=119-i*107;
                    var t=e.Gordo==null?null:WorldEncounters.Gordo(e.Gordo);
                    string name=e.Gordo==null?T("Cápsula","Pod"):MissionItems.Name(t,e.Gordo);
                    if(e.Item!=null)name+="  ·  "+e.Amount+" × "+MissionItems.Name(MissionItems.Resolve(e.Item),e.Item);
                    if(e.Blueprint!=null)name+="  +  "+(Gadgets.GadgetFactory.FindById(e.Blueprint)?.Display??e.Blueprint);
                    if(e.Items.Count+e.Blueprints.Length>0)name+="   ·   "+e.Items.Values.Sum()+" × "+titles[1]+"   +   "+e.Blueprints.Length+" × "+titles[2];
                    var m=e.MissionId==null?null:editZone?.Story?.Missions.Find(x=>x.LinkId==e.MissionId);
                    float distance=Vector3.Distance(OceanWorlds.PlayerPosition??Vector3.zero,WorldEncounters.At(e));
                    Text(name,-128,y+20,806,46,21,true);
                    Text($"{distance:0} m   "+(e.Done?"✓  ":"")+(m?.Subject??""),-128,y-24,806,43,18,true);
                    Button(deleting==e.Id?T("Confirmar","Confirm"):T("Quitar","Remove"),417,y,246,62,()=>{
                        if(deleting!=e.Id){deleting=e.Id;Refresh();return;}
                        if(!Multiplayer.IsClient && !ModDataManager.IsGuest && data==ModDataManager.GetCurrentData() && data.Encounters.Remove(e))
                            ModDataManager.ForceSave();
                        deleting=null;Refresh();
                    },deleting!=e.Id);
                }
                return;
            }
            for(int i=0;i<9 && encounterPage*9+i<choices.Count;i++){
                var item=choices[encounterPage*9+i];
                int x=(i%3-1)*365,y=124-i/3*95;
                bool selected=gordo?species?.Id==item.Id:encounterTab==1?podItems.ContainsKey(item.Id):podPlans.Contains(item.Id);
                Button("",x,y,350,85,()=>{
                    if(gordo)species=selected?null:item;
                    else if(encounterTab==1){
                        if(selected && loot?.Id==item.Id){podItems.Remove(item.Id);loot=null;}
                        else if(selected || podItems.Count<32){
                            loot=item;
                            if(selected)quantity=podItems[item.Id];
                            else podItems[item.Id]=quantity=1;
                        }
                    }else if(selected)podPlans.Remove(item.Id);
                    else if(podPlans.Count<64)podPlans.Add(item.Id);
                    Refresh();
                },!selected);
                if(item.Icon!=null)SpriteIcon(item.Icon,x-130,y,60);
                Text((selected && encounterTab==1?podItems[item.Id]+" × ":"")+item.Name,x+36,y,250,73,18);
            }
            if(choices.Count==0)Text(T("Sin opciones disponibles.","No options available."),0,21,920,60);
            if(!gordo){
                Text(loot?.Name??T("Sin contenido","No items"),-370,-163,341,48,20);
                if(loot!=null)SliderAt("PodAmount",-43,-163,230,1,20,quantity,x=>podItems[loot.Id]=quantity=(int)x);
                Text(titles[1]+" "+podItems.Count+"/32  ·  "+titles[2]+" "+podPlans.Count+"/64",248,-163,332,48,17);
                Button(T("Vaciar","Clear"),482,-163,118,48,()=>{podItems.Clear();podPlans.Clear();loot=null;Refresh();},true);
                var missions=editZone?.Story?.Missions;
                int n=missions?.Count??0;
                if(linked>=n)linked=-1;
                void Shift(int delta){linked=(linked+delta+n+2)%(n+1)-1;Refresh();}
                Button("<",-493,-241,92,51,()=>Shift(-1),true);
                Button(">",493,-241,92,51,()=>Shift(1),true);
                Text(linked<0?T("Sin misión  ·  Siempre visible","No mission  ·  Always visible"):
                    T("Al aceptar  ·  ","On acceptance  ·  ")+missions[linked].Subject,0,-241,855,61,21);
            }else Text(species?.Name??T("Elegí un Gordo","Choose a Gordo"),0,-202,999,65,26);
            Button(gordo?T("Colocar Gordo","Place Gordo"):T("Colocar cápsula","Place pod"),0,-337,920,69,PlaceEncounter);
            _status=Text(gordo?T("Apuntá al suelo. Clic o A confirma. Clic derecho o B cancela.","Aim at the ground. Click or A to confirm. Right click or B to cancel."):
                T("Elegí objetos y planos. Volvé a pulsar la selección para quitarla.","Choose items and blueprints. Click the active selection again to remove it."),0,-410,1085,56,18);
        }

        static void PlaceEncounter(){
            bool gordo=encounterTab==0;
            var cam=ModEntry.GetMainCamera();
            if(editZone!=MissionRegions.Here){
                _status.text=T("Entrá a esta zona para colocar la cápsula o el gordo.","Enter this area to place a pod or Gordo.");return;
            }
            if(Multiplayer.IsClient || ModDataManager.IsGuest || !ModDataManager.HasLoadedSlot() || cam==null ||
                OceanWorlds.PlayerPosition is not Vector3 pos || MissionRegions.At(pos)!=editZone)return;
            if(gordo?species==null:podPlans.Count+podItems.Count==0){
                _status.text=T("Elegí una especie o una recompensa.","Select a species or a reward.");return;
            }
            if(gordo){
                var id=species.Id;var area=editZone;
                Leave(()=>GordoPreview.Begin(id,area));return;
            }
            float yaw=cam.transform.eulerAngles.y;
            var at=pos+Quaternion.Euler(0,yaw,0)*Vector3.forward*(gordo?5:3);
            var data=ModDataManager.GetCurrentData();
            if(!Physics.Raycast(at+Vector3.up*2,Vector3.down,out var hit,8,-1,QueryTriggerInteraction.Ignore) ||
                hit.normal.y<.8f || MissionRegions.At(hit.point)!=editZone ||
                data.Encounters.Exists(x=>!x.Done && Vector3.Distance(WorldEncounters.At(x),hit.point)<(gordo || x.Gordo!=null?4:1.7f)) ||
                editZone?.Story?.Stations.Exists(s=>Vector3.Distance(MissionStations.At(editZone,s),hit.point)<4)==true){
                _status.text=T("Buscá una superficie libre y plana.","Find an open, level surface.");return;
            }
            var e=new Encounter{Position=new[]{hit.point.x,hit.point.y,hit.point.z},Yaw=yaw+180};
            if(gordo)e.Gordo=species.Id;
            else{
                e.Items=new(podItems);e.Blueprints=podPlans.ToArray();
                if(linked>=0){
                    var missions=editZone.Story.Missions;
                    if(missions[linked].LinkId==null){
                        if(!OceanWorlds.CanAuthor){_status.text=T("Misión de edición anterior sin enlace.","Legacy mission without a link.");return;}
                        missions[linked]=missions[linked] with{LinkId=Guid.NewGuid().ToString("N")};
                    }
                    e.MissionId=missions[linked].LinkId;
                }
            }
            if(!e.Valid())return;
            data.Encounters.Add(e);
            ModDataManager.ForceSave();
            _menu.Close();
        }
    }
}
