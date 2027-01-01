using System;
using System.Collections.Generic;
using System.Linq;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.Spawners;
using Starlight.UI;
using UnityEngine;
using Family=SlimeCorralSpawn.CustomSlimes.WorldWeather.Family;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        static List<WorldWeather.Event> _events;
        static WorldWeather.Event _picked;
        static string _weatherScope;
        static WeatherEdit _weatherDraft;
        static readonly Dictionary<Family,WorldWeather.Event> _variants=new();
        enum TintTarget { Drops, Puddles, Lens, Lightning }
        static TintTarget _target;

        static string EditingScope=>mapEdit==null?WorldWeather.Scope:ModDataManager.CurrentSlotId+"|edit|"+mapEdit.Id;
        static WeatherProfile EditingWeather=>mapEdit==null?WorldWeather.Profile:mapEdit.Weather;
        static void OpenWeather(){
            if(OceanWorlds.InWorld && !OceanWorlds.CanAuthor){OpenWorlds();return;}
            _weatherScope=EditingScope;
            _events=WorldWeather.Catalog();
            _variants.Clear();
            var profile=EditingWeather;
            foreach(var group in _events.GroupBy(x=>x.Kind)){
                int preferred=group.Key==Family.Thunder?2:group.Key==Family.SlimeRain?0:1;
                _variants[group.Key]=group.FirstOrDefault(x=>x.Id==profile?.Active)
                    ??group.FirstOrDefault(x=>profile?.Events?.ContainsKey(x.Id)==true)
                    ??group.FirstOrDefault(x=>x.Rank==preferred)??group.First();
            }
            PickEvent(_events.Find(x=>x.Id==profile?.Active)??_variants.Values.FirstOrDefault());
        }

        static void PickEvent(WorldWeather.Event e){
            if(e!=null)_variants[e.Kind]=e;
            _picked=e;
            _target=e?.Bolts==true?TintTarget.Lightning:TintTarget.Drops;
            _weatherDraft=e==null?new():EditingWeather?.Events?.GetValueOrDefault(e.Id)??new();
            Render(Page.Weather);
        }

        enum WeatherAction { Stop, Activate, Save }
        static void CommitWeather(WeatherAction action){
            if(Starlight.Networking.Multiplayer.IsClient||_weatherScope!=EditingScope||_picked==null)return;
            var data=ModDataManager.GetCurrentData();
            if(data==null)return;
            var profile=EditingWeather?.Snapshot()??new WeatherProfile();
            if(action==WeatherAction.Stop)profile.Active=null;
            else{
                if(_picked.Slimes&&_weatherDraft.Slime!=null&&SpawnerCatalog.Find(_weatherDraft.Slime)?.Slime==null){
                    _status.text=T("Elegí un slime disponible","Choose an available slime");return;
                }
                profile.Events[_picked.Id]=_weatherDraft;
                if(action==WeatherAction.Activate)profile.Active=_picked.Id;
            }
            profile.Validate();
            if(mapEdit!=null){
                if(!CanEditMap())return;
                mapEdit.Weather=profile;
            }else if(!OceanWorlds.InWorld && MissionRegions.Here is {VanillaMissions:false,Weather:not null} region){
                region.Weather=profile;
            }else if(OceanWorlds.InWorld){
                if(!OceanWorlds.CanAuthor)return;
                OceanWorlds.Environment.Weather=profile;
            }else data.RanchWeather=profile;
            ModDataManager.ForceSave();
            if(mapEdit==null || mapEdit==MissionRegions.Here)WorldWeather.Refresh();
            Render(Page.Weather);
            if(action==WeatherAction.Save)_status.text=T("Guardado","Saved")+"  /  "+_picked.Label;
        }

        static void WeatherPanel(){
            if(_picked==null||_weatherScope!=EditingScope){
                Button(T("Actualizar","Refresh"),0,-94,320,63,OpenWeather);
                Text(T("Esperando eventos del juego","Waiting for weather events"),0,0,980,65);return;
            }
            bool guest=Starlight.Networking.Multiplayer.IsClient;
            var live=_events.Find(x=>x.Id==EditingWeather?.Active);
            Text(mapEdit?.Name??(OceanWorlds.InWorld?T("Clima del mundo","World weather"):T("Clima del rancho","Ranch weather")),
                -340,301,407,44,22,true,UIColor.TextCategory);
            int step=_variants.Count>5?91:109, row=0;
            foreach(var ev in _variants.Values){
                int y=264-step/2-row++*step;
                Button("",-341,y,407,step-11,()=>PickEvent(ev),ev.Kind!=_picked.Kind);
                SpriteIcon(ev.Icon,-495,y,57);
                Text(WorldWeather.Title(ev.Kind),-302,y+15,309,38,21,true);
                Text(ev.Variant,-302,y-18,309,32,17,true,UIColor.TextCategory);
            }
            Box(217,25,653,604,UIColor.AccentAlternate,24).raycastTarget=false;
            var variants=_events.Where(x=>x.Kind==_picked.Kind).ToArray();
            void Cycle(int delta){
                int index=Array.IndexOf(variants,_picked);
                PickEvent(variants[(index+delta+variants.Length)%variants.Length]);
            }
            if(variants.Length>1){
                Button("<",-51,260,66,58,()=>Cycle(-1),true);
                Button(">",485,260,66,58,()=>Cycle(1),true);
            }
            Text(_picked.Slimes?T("Zona de origen","Region"):T("Variante","Variant"),217,284,443,36,16,false,UIColor.TextCategory);
            Text(_picked.Variant,217,248,445,42,24);
            Text(T("Intensidad %","Intensity %"),23,167,188,54,18,true);
            bool ready=false;
            SliderAt("WeatherIntensity",324,167,380,1,100,_weatherDraft.Intensity,v=>{
                if(ready)_weatherDraft=_weatherDraft with{Intensity=(int)v};
            }).interactable=!guest;
            ready=true;
            if(_picked.Kind==Family.Rain||_picked.Bolts)WeatherPalette(guest);
            else if(_picked.Slimes)WeatherSpecies(guest);
            else{
                SpriteIcon(_picked.Icon,217,4,113);
                Text(WorldWeather.Title(_picked.Kind),217,-91,565,50,25);
                if(!guest)Button(T("Restablecer","Reset"),217,-192,340,54,()=>{_weatherDraft=new();Render(Page.Weather);},true);
            }

            if(!guest){
                Button(T("Detener","Stop"),-341,-334,406,63,()=>CommitWeather(WeatherAction.Stop),true);
                Button(T("Guardar","Save"),49,-334,316,63,()=>CommitWeather(WeatherAction.Save),true);
                Button(T("Activar","Activate"),384,-334,316,63,()=>CommitWeather(WeatherAction.Activate));
            }else Text(T("Solo el anfitrión puede aplicar cambios","Only the host can apply changes"),0,-333,1030,65,20);
            _status=Text(live==null?T("Clima automático","Automatic weather"):T("Activo   /   ","Active   /   ")+live.Label,0,-415,1076,49,20,false,UIColor.TextCategory);
        }

        static void WeatherPalette(bool guest){
            int n=_picked.Bolts?4:3;
            for(int i=0;i<n;i++){
                var channel=(TintTarget)i;
                string label=channel==TintTarget.Drops?T("Gotas","Raindrops"):
                    channel==TintTarget.Puddles?T("Charcos","Puddles"):channel==TintTarget.Lens?T("Lente","Lens"):T("Rayos","Lightning");
                Button(label,-84+(i+.5f)*602/n,77,602/n-10,55,()=>{_target=channel;Render(Page.Weather);},_target!=channel);
            }
            int value=_target switch { TintTarget.Lightning=>_weatherDraft.Bolt,TintTarget.Puddles=>_weatherDraft.Puddle,TintTarget.Lens=>_weatherDraft.Lens,_=>_weatherDraft.Rain };
            int rgb=value>=0?value:_target switch { TintTarget.Lightning=>0xfff4db,TintTarget.Puddles=>0x176694,_=>0x99daff };
            var swatch=Box(6,-44,158,128,UIColor.Accent,18);
            var hex=Text("",6,-138,177,45,18);
            void Paint(int v){
                swatch.color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
                hex.text=v<0?T("Original","Default"):"#"+v.ToString("X6");
            }
            void Set(int v){
                _weatherDraft=_target switch {
                    TintTarget.Lightning=>_weatherDraft with{Bolt=v},
                    TintTarget.Puddles=>_weatherDraft with{Puddle=v},
                    TintTarget.Lens=>_weatherDraft with{Lens=v},
                    _=>_weatherDraft with{Rain=v}
                };
                Paint(v);
            }
            Paint(value);
            bool ready=false;
            for(int k=0;k<3;k++){
                int shift=16-k*8,y=-11-k*75;
                Text("RGB"[k].ToString(),125,y,42,42,20);
                SliderAt("Weather"+_target+k,334,y,357,0,255,(rgb>>shift)&255,v=>{
                    if(!ready)return;
                    rgb=(rgb&~(255<<shift))|((int)v<<shift);
                    Set(rgb);
                }).interactable=!guest;
            }
            ready=true;
            if(!guest){
                Button(T("Color original","Default color"),67,-231,285,47,()=>{Set(-1);Render(Page.Weather);},true);
                Button(T("Restablecer todo","Reset all"),368,-231,285,47,()=>{_weatherDraft=new();Render(Page.Weather);},true);
            }
        }

        static void WeatherSpecies(bool guest){
            var options=SpawnerCatalog.Slimes.Where(e=>e.Slime!=null).OrderBy(e=>e.Display).ToList();
            var chosen=options.Find(e=>e.RefId==_weatherDraft.Slime);
            var own=options.Where(e=>e.IsCustom).ToList();
            var game=options.Where(e=>!e.IsCustom).ToList();
            void Select(SpawnEntry e){
                if(guest)return;
                _weatherDraft=_weatherDraft with{Slime=e?.RefId};
                Render(Page.Weather);
            }
            Text(T("Qué slimes caen","Slimes to drop"),217,82,573,47,21);
            Button(T("Zona","Region"),12,21,188,52,()=>Select(null),_weatherDraft.Slime!=null);
            Button(T("Del juego","Game"),217,21,194,52,()=>Select(game.FirstOrDefault()),chosen?.IsCustom!=false);
            Button(T("Mis slimes","My slimes")+"  "+own.Count,422,21,196,52,()=>{
                if(own.Count>0)Select(own[0]);
                else _status.text=T("Creá un slime y registralo primero","Create and register a slime first");
            },chosen?.IsCustom!=true);
            if(chosen==null){
                SpriteIcon(_picked.Icon,217,-91,102);
                Text(_weatherDraft.Slime==null?T("Mezcla de la zona","Regional mix"):T("Slime no disponible","Slime unavailable"),217,-190,570,55,21);
                return;
            }
            var choices=chosen.IsCustom?own:game;
            int current=choices.IndexOf(chosen);
            Icon(chosen,217,-87,108);
            if(!guest&&choices.Count>1){
                Button("<",-42,-112,68,56,()=>Select(choices[(current+choices.Count-1)%choices.Count]),true);
                Button(">",476,-112,68,56,()=>Select(choices[(current+1)%choices.Count]),true);
            }
            Text(chosen.Display,217,-178,461,60,22);
            Text((current+1)+" / "+choices.Count,217,-229,440,33,17,false,UIColor.TextCategory);
        }
    }
}
