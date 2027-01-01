using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppTMPro;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SaveData;
using Starlight.UI;
using Starlight.UI.Blueprints;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static Task<IReadOnlyList<AreaMapPackage>> _worlds;
        private static bool _loadingWorlds;
#if WORLDS_ONLY
        private static int _offset;
#endif
        private static int _environmentTab;
        static bool nightSky;
        private static string _worldName="",studioName="",studioDescription="";
        static int studioWidth=24,studioDepth=24;
        static bool browseWorlds;
        private static void NewStudio(){
            Box(0,207,1084,228,UIColor.AccentAlternate,24);
#if !WORLDS_ONLY
            LaterArt(_panel,0,-420,207,151,151);
#endif
            Text(T("Estudio de creación","Creation studio"),94,257,817,59,29,true);
            void Dimension(string name,int x,bool horizontal){
                var value=Text("",x,164,231,58,20);
                void Step(int step){
                    ref int size=ref (horizontal?ref studioWidth:ref studioDepth);
                    size=Math.Clamp(size+step,24,240);
                    value.text=name+"  "+size+" m";
                }
                Step(0);
                Button("−",x-150,164,60,55,()=>Step(-12),true);
                Button("+",x+150,164,60,55,()=>Step(12),true);
            }
            Dimension(T("Ancho","Width"),-124,true);
            Dimension(T("Largo","Depth"),291,false);
            var nameInput=Field(T("Nombre","Name"),studioName,22,65,64,v=>studioName=v);
            var descriptionInput=Field(T("Descripción","Description"),studioDescription,-89,119,1000,v=>studioDescription=v);
            Button("Aa",-300,22,76,57,()=>Keys(nameInput),true);
            Button("Aa",-300,-89,76,57,()=>Keys(descriptionInput),true);
            _status=Text(T("Nombre de 3 a 64 caracteres · Descripción opcional","Use 3–64 characters for the name · Description optional"),0,-195,1040,60,19,true);
            Button(T("Crear y colocar portal","Create and place portal"),0,-269,772,68,()=>{
                if(OceanWorlds.InWorld || Starlight.Networking.Multiplayer.IsClient)return;
                var name=(nameInput.text??studioName).Trim();
                if(!WorldStory.Valid(name,64) || name.Length<3){
                    _status.text=T("Escribí al menos tres caracteres","Enter at least three characters");return;
                }
                var studio=OceanWorlds.Blank(Guid.NewGuid().ToString("N"),name);
                studio.Pieces.Structures[0].SizeX=studioWidth;
                studio.Pieces.Structures[0].SizeZ=studioDepth;
                studio.Description=(descriptionInput.text??studioDescription).Trim();
                OceanWorlds.Place(studio);
                studioName=studioDescription="";
                studioWidth=studioDepth=24;
            });
        }
        static string StudioSize(string id){
            var data=ModDataManager.GetCurrentData();
            var z=data?.AreaZones.Find(a=>a.PackageId==id && a.CustomWorld);
            if(z==null)return "24 × 24";
            var floor=data.Structures.Find(s=>s.DefinitionId=="free_floor" && s.UniqueId?.StartsWith("area_structure_"+z.Id+"_")==true);
            return floor==null?"":$"{floor.SizeX} × {floor.SizeZ}";
        }
        private static void OpenWorlds()
        {
            mapEdit=null;browseWorlds=false;
            _offset=BrowserMemory.State.At("worlds").Page;
            _worlds=Task.Run(AreaMapService.ListWorlds);
            Render(Page.Worlds);
        }

        private static void Worlds()
        {
            bool guest=Starlight.Networking.Multiplayer.IsClient;
            bool inside=OceanWorlds.InWorld && !browseWorlds;
            if(!inside && OceanWorlds.InWorld)Button(T("Mundo actual","Current world"),-426,295,233,62,OpenWorlds,true);
            else if(!inside || OceanWorlds.CanAuthor)Button(T("Clima","Weather"),inside?76:-467,295,inside?102:155,62,OpenWeather,true);
            if(WorldPortals.Ready&&!guest&&!browseWorlds)Button(T("Quitar portal","Remove portal"),inside?361:0,-394,inside?356:295,55,()=>{OceanWorlds.RemovePortal();Render(Page.Worlds);},true);
            if(!inside)Button(T("Misiones","Missions"),-210,295,303,62,OpenJournal,true);
            if(!OceanWorlds.InWorld && !guest)Button(T("+ Nuevo mundo","+ New world"),159,295,263,62,()=>Render(Page.NewStudio));
            else if(!inside && guest)Text(T("Solo anfitrión","Host only"),159,295,257,60,20,false,UIColor.TextCategory);
            _status=inside?Text("",-194,-394,699,55,19,true):
                Text(MissionPacks.Status??"",-340,-394,385,58,16,true);
            Button(T("Volver al rancho","Return to ranch"),428,295,241,62,()=>OceanWorlds.Go(null),true);
            if(inside)
            {
                _loadingWorlds=false;
                _status.text="";
                var z=OceanWorlds.Environment;
                Button(T("Misiones","Missions"),215,295,152,62,OpenJournal);
                if(OceanWorlds.CanAuthor){
                    Button(T("Editar mapa","Edit map"),-444,-394,199,55,()=>EditMap(z),true);
                    Button(T("+ Nodo","+ Map node"),-239,-394,195,55,()=>OpenNodePicker(z),true);
                }
                Button(T("Otros mundos","All worlds"),19,-394,294,55,()=>{browseWorlds=true;Render(Page.Worlds);},true);
                if(!guest)Button(z.Published?T("Exportar nueva versión","Export new version"):T("Exportar DLL de mundo","Export world DLL"),0,-288,1081,64,BeginPublication);
                if(!OceanWorlds.CanAuthor){WorldDetails(z);return;}
                var labels=new[]{T("Cielo","Sky"),T("Mar","Sea"),T("Nubes","Clouds"),T("Sol","Sun"),T("Luna","Moon")};
                for(int i=0;i<labels.Length;i++){
                    int pick=i;
                    Button(labels[i],-490+i*114,295,107,62,()=>{_environmentTab=pick;Render(Page.Worlds);},i!=_environmentTab);
                }
                int rgb=_environmentTab switch {1=>z.WorldSea,2=>z.CloudTint,3=>z.SunTint,4=>z.MoonTint,_=>nightSky?z.WorldNightSky:z.WorldSky};
                if(rgb==0)rgb=_environmentTab switch {0=>nightSky?0x243360:0x78CFFF,1=>0x087EA5,3=>0xFFDD89,_=>0xFFFFFF};
                int size=_environmentTab==3?z.SunSize:z.MoonSize;
                if(size==0)size=100;
                if(_environmentTab>=3)
                {
                    size=Math.Clamp(size,25,300);
                    Text(T("Tamaño %","Size %"),-408,-75,232,48,21,true);
                    var diameter=Text(size.ToString(),-212,-75,109,48,23);
                    SliderAt("Diameter",250,-78,525,25,300,size,v=>{size=(int)v;diameter.text=size.ToString();});
                }
                void SaveColor(int value)
                {
                    if(!OceanWorlds.CanAuthor || OceanWorlds.Environment!=z)return;
                    switch(_environmentTab)
                    {
                        case 1: OceanWorlds.SetSea(value);break;
                        case 2:z.CloudTint=value;break;
                        case 3:z.SunTint=value;z.SunSize=value==0?0:size;break;
                        case 4:z.MoonTint=value;z.MoonSize=value==0?0:size;break;
                        default:if(nightSky)OceanWorlds.SetNight(value);else OceanWorlds.SetSky(value);break;
                    }
                    WorldSky.Apply(ModEntry.GetMainCamera(),OceanWorlds.Sky);
                    if(_environmentTab>=2)ModDataManager.ForceSave();
                    Render(Page.Worlds);
                }
                bool sky=_environmentTab==0;
                if(sky){
                    for(int n=0;n<2;n++){
                        bool night=n==1;
                        int swatch=night?z.WorldNightSky:z.WorldSky;
                        int x=night?-244:-448;
                        Button(night?T("Noche","Night"):T("Día","Day"),x,181,191,56,()=>{nightSky=night;Render(Page.Worlds);},night!=nightSky);
                        Box(x,127,180,29,UIColor.Accent,10).color=SlimeLibrary.ColorOf(swatch==0?(night?z.WorldSky==0?0x78cfff:z.WorldSky:0x78cfff):swatch);
                    }
                }
                var preview=Box(-346,sky?22:77,390,sky?134:251,UIColor.AccentAlternate,24);
                preview.color=SlimeLibrary.ColorOf(rgb);
                var hex=_environmentTab>=3?null:Text("#"+rgb.ToString("X6"),-346,-88,390,50,26);
                var channels=new UnityEngine.UI.Slider[3];
                for(int i=0;i<3;i++)
                {
                    int shift=16-8*i;
                    int y=168-88*i;
                    Text("RGB"[i].ToString(),-48,y,60,44,26);
                    channels[i]=SliderAt("Sky"+i,260,y,523,0,255,(rgb>>shift)&255,v=>{
                        rgb=(rgb & ~(255<<shift))|((int)v<<shift);
                        preview.color=SlimeLibrary.ColorOf(rgb);
                        if(hex!=null)hex.text="#"+rgb.ToString("X6");
                    });
                }
                if(guest){Text(T("El anfitrión ajusta el entorno","The host sets the environment"),0,-166,980,65,23);return;}
                Button(T("Restablecer","Reset"),-280,-166,520,65,()=>SaveColor(0),true);
                Button(T("Aplicar color","Apply color"),280,-166,520,65,()=>SaveColor(Math.Max(rgb,1)));
                int[] palette={0xffb388,0xffdd89,0x86e2c3,0x78cfff,0x087ea5,0xa196ef,0x354875,0xffffff};
                for(int i=0;i<palette.Length;i++){
                    int value=palette[i],x=-469+134*i;
                    Button("",x,-227,124,43,()=>{
                        for(int j=0;j<3;j++)channels[j].value=(value>>(16-j*8))&255;
                    },true);
                    Box(x,-227,100,23,UIColor.Accent,10).color=SlimeLibrary.ColorOf(value);
                }
                return;
            }
            _loadingWorlds=!_worlds.IsCompleted;
            if(_loadingWorlds){Text(T("Buscando mundos…","Finding worlds…"),0,62,880,55,25);return;}
            if(!_worlds.IsCompletedSuccessfully){_status.text=_worlds.Exception?.GetBaseException().Message;return;}
            var worlds=new List<AreaMapPackage>{OceanWorlds.Blank()};
            var zones=ModDataManager.GetCurrentData()?.AreaZones;
            if(zones!=null)foreach(var zone in zones)
                if(zone is {CustomWorld:true,LocalStudio:true} && zone.PackageId!=OceanWorlds.Starter)
                    worlds.Add(OceanWorlds.Blank(zone.PackageId,zone.Name));
            worlds.AddRange(_worlds.Result);
            int pages=(worlds.Count+3)/4;
            _offset=Math.Clamp(_offset,0,pages-1);BrowserMemory.State.At("worlds").Page=_offset;
            for(int j=0;j<4;j++)
            {
                int index=_offset*4+j;
                if(index>=worlds.Count)break;
                var map=worlds[index];
                int y=175-j*142;
                Box(0,y,1090,129,UIColor.AccentAlternate,19);
                #if !WORLDS_ONLY
                LaterArt(_panel,map.LocalStudio?4:0,-490,y,72,72);
#endif
                Text(map.Name,-146,y+32,551,37,22,true);
                Text(map.LocalStudio?T("Estudio de creación","Creation studio"):map.Description??"", -146,y-4,551,34,17,true);
                Text(map.LocalStudio?StudioSize(map.Id):(map.Story?.Creator??map.Author??"")+"   /   "+map.PieceCount+T(" elementos"," pieces"),-146,y-40,551,32,16,true,UIColor.TextCategory);
                if(guest)Text(WorldPortals.Link?.Id==map.Id?T("Portal activo","Active portal"):T("Solo anfitrión","Host only"),349,y,370,54,20,false,UIColor.TextCategory);
                else if(MissionRegions.LockedBy(map.Id) is string needed)
                    Text(T("Requiere  ","Requires  ")+needed,349,y,370,56,17).richText=false;
                else{
                    var local=zones?.Find(z=>z is {CustomWorld:true,Published:false} && z.PackageId==map.Id);
                    if(local!=null)Button(T("Editar mapa","Edit map"),230,y,194,61,()=>EditMap(local),true);
                    if(!OceanWorlds.InWorld)Button(T("Colocar portal","Place portal"),local==null?349:437,y,local==null?347:205,61,()=>OceanWorlds.Place(map));
                }
            }
            int shown=Math.Min(4,worlds.Count-_offset*4);
            if(shown<=2)WorldOverview(worlds,zones,shown,guest);
            if(pages>1)
            {
                PageArrow("<",-478,-391,110,54,()=>{_offset=(_offset+pages-1)%pages;Render(Page.Worlds);});
                PageNumber(($"{_offset+1} / {pages}"),-300,-391,178,50);
                PageArrow(">",478,-391,110,54,()=>{_offset=(_offset+1)%pages;Render(Page.Worlds);});
            }
        }
        private static void WorldOverview(List<AreaMapPackage> worlds,List<AreaZoneSaveEntry> zones,int shown,bool guest){
            int studios=worlds.FindAll(w=>w.LocalStudio).Count;
            int models=0,missions=0;
            var data=ModDataManager.GetCurrentData();
            if(zones!=null)foreach(var z in zones){
                if(z?.CustomWorld!=true)continue;
                missions+=z.MissionPacks?.Length??0;
                if(data?.SceneModels!=null)foreach(var item in data.SceneModels)
                    if(item?.Position?.Length==3 && OceanWorlds.Contains(z,item.Position[0],item.Position[2]))models++;
            }
            int top=shown==1?49:-81;
            Text(T("Tus mundos","Your worlds"),-292,top,498,47,26,true,UIColor.TextCategory);
            Text(WorldPortals.Ready?T("Portal activo","Portal active"):T("Sin portal activo","No active portal"),335,top,409,44,19,false,UIColor.TextCategory);
            void Stat(int x,int art,string title,string value){
                Box(x,top-92,347,110,UIColor.AccentAlternate,20).raycastTarget=false;
#if !WORLDS_ONLY
                LaterArt(_panel,art,x-113,top-92,72,72);
#endif
                Text(value,x+44,top-72,211,49,29,true);
                Text(title,x+44,top-116,218,38,17,true,UIColor.TextCategory);
            }
            Stat(-370,0,T("Estudios","Local studios"),studios.ToString());
            Stat(0,3,T("Modelos colocados","Placed models"),models.ToString());
            Stat(370,10,T("Packs de misiones","Mission packs"),missions.ToString());
            int y=top-(shown==1?258:213);
            Box(0,y,1090,shown==1?156:102,UIColor.AccentAlternate,21).raycastTarget=false;
            Text(WorldPortals.Ready?T("Viajar por el portal","Travel through the portal"):T("Cómo entrar","Getting there"),-180,y+21,644,43,22,true);
            Text(guest?T("Usá el portal que coloque el anfitrión.","Use the portal placed by the host."):
                WorldPortals.Ready?T("Cruzá el portal del rancho para visitar el mundo.","Walk through the ranch portal to visit the world."):
                T("Elegí un mundo, colocá el portal y cruzalo.","Choose a world, place a portal and walk through it."),-180,y-22,644,40,17,true,UIColor.TextCategory);
            Button(T("Actualizar lista","Refresh list"),349,y,315,60,OpenWorlds,true);
        }
    }
}
