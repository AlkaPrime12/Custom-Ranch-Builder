using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Weather;
using Il2CppMonomiPark.SlimeRancher.Weather.Activity;
using Il2CppMonomiPark.SlimeRancher.VFX.Weather;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.Spawners;
using Starlight.Networking;
using UnityEngine;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class WorldWeather
    {
        internal enum Family { Rain, SlimeRain, Thunder, Wind, Pollen, Other }
        internal sealed record Event(WeatherStateDefinition State,string Id,string Label,Family Kind,string Variant,int Rank,Sprite Icon)
        {
            internal bool Bolts=>Kind==Family.Thunder;
            internal bool Slimes=>Kind==Family.SlimeRain;
        }
        internal static string Title(Family family){
            return family switch {
                Family.Rain=>Loc.Native("Lluvia","Rain"),
                Family.SlimeRain=>Loc.Native("Lluvia de slimes","Slime rain"),
                Family.Thunder=>Loc.Native("Tormenta","Thunderstorm"),
                Family.Wind=>Loc.Native("Viento","Wind"),
                Family.Pollen=>Loc.Native("Polen","Pollen"),
                _=>Loc.Native("Otros","Other")
            };
        }
        static AreaZoneSaveEntry WeatherArea=>OceanWorlds.InWorld?OceanWorlds.Environment:
            MissionRegions.Here is {VanillaMissions:false,Weather:not null} area?area:null;
        internal static WeatherProfile Profile => WeatherArea is {} z?z.Weather:ModDataManager.GetCurrentData()?.RanchWeather;
        internal static string Scope => ModDataManager.CurrentSlotId+"|"+(WeatherArea?.Id??"ranch");
        internal static List<Event> Catalog(){
            var result=new List<Event>();
            foreach(var s in Starlight.Utils.LookupEUtil.weatherStateDefinitions){
                if(s==null||s.Activities==null||s.Activities.Count==0)continue;
                // Snow State contains only a Slimepedia unlock. Do not offer a no-op or grant discoveries.
                if(!s.Activities.ToArray().Any(x=>x.Activity!=null&&x.Activity.TryCast<UnlockPediaActivity>()==null))continue;
                Sprite icon=null;
                var name=string.IsNullOrWhiteSpace(s.StateName)?s.name:s.StateName;
                string tags=name+s.name;
                foreach(var m in s.Activities){
                    if(m.Activity==null)continue;
                    if(icon==null)icon=m.Activity.TryCast<UnlockPediaActivity>()?.Metadata?.Icon;
                    tags+=" "+m.Activity.name+" "+m.Activity.TryCast<RegionalVFXActivity>()?.WeatherVFX;
                }
                tags=tags.Replace(" ","").Replace("_","").ToUpperInvariant();
                var kind=tags.Contains("SLIMERAIN")||tags.Contains("RAINSLIME")?Family.SlimeRain:
                    tags.Contains("THUNDER")||tags.Contains("LIGHTNING")?Family.Thunder:
                    tags.Contains("POLLEN")?Family.Pollen:tags.Contains("RAIN")?Family.Rain:
                    tags.Contains("WIND")?Family.Wind:Family.Other;
                bool es=Loc.Current==Loc.Lang.ES;
                int rank=s.name.Contains("Heavy",StringComparison.OrdinalIgnoreCase)?2:s.name.Contains("Light",StringComparison.OrdinalIgnoreCase)?0:1;
                string variant=rank==0?(Loc.Native("Leve","Light")):rank==2?(Loc.Native("Intensa","Heavy")):(Loc.Native("Media","Medium"));
                if(kind==Family.SlimeRain){
                    variant=s.name.Replace("Slime Rain State ","");
                    rank=variant=="Fields"?0:1;
                    if(!es)variant=Loc.Native(variant,variant);
                    else variant=variant switch {"Sanctuary"=>"Santuario","Fields"=>"Campos","Strand"=>"Costa",
                        "Bluffs"=>"Acantilados","Valley"=>"Valle",_=>variant};
                }
                if(kind==Family.Other)variant=name;
                result.Add(new(s,s.name,Title(kind)+" · "+variant,kind,variant,rank,icon));
            }
            return result.GroupBy(x=>x.Id).Select(g=>g.First()).OrderBy(x=>x.Kind).ThenBy(x=>x.Rank).ThenBy(x=>x.Variant).ToList();
        }
        internal static WeatherVFXControl Control=>director!=null?director.VfxControl:WeatherVFXControl.Instance;
        static WeatherDirector director;
        static WeatherModel.ZoneWeatherParameters param;
        static string scope, active;
        static WeatherEdit current;
        static float next;
        sealed class Runner {
            internal AbstractActivity Task;
            internal SpawnActivity Spawner;
            internal bool Drop;
            internal float Due;
        }
        static readonly List<Runner> running=new();
        static readonly Dictionary<int,(Renderer Renderer,MaterialPropertyBlock Original)> tinted=new();
        static readonly Dictionary<int,(Light Light,Color Original)> lamps=new();
        static int[] colors;
        static MaterialPropertyBlock scratch;
        public static void Tint(LightningBolt __instance){
            if(current==null||current.Bolt<0||__instance==null)return;
            try{
                int rgb=current.Bolt;
                var c=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
                colors??=new[]{"_ColorLead","_ColorMain","_ColorEdges","_ColorFlash","_ColorFade","_EmissiveColor","_BaseColor","_Color"}.Select(Shader.PropertyToID).ToArray();
                var block=scratch??=new MaterialPropertyBlock();
                if(__instance._renderers!=null)foreach(var r in __instance._renderers){
                    if(r==null)continue;
                    int key=r.GetInstanceID();
                    if(!tinted.ContainsKey(key)){
                        var original=new MaterialPropertyBlock();
                        r.GetPropertyBlock(original);
                        tinted[key]=(r,original);
                    }
                    r.GetPropertyBlock(block);
                    for(int i=0;i<colors.Length;i++){
                        var color=(Color)c*(i==3?7f:i==2?1.2f:3f);
                        color.a=1;block.SetColor(colors[i],color);
                    }
                    r.SetPropertyBlock(block);
                }
                if(__instance._lightData!=null)foreach(var l in __instance._lightData)
                    if(l!=null&&l.GetComponent<Light>() is Light light){
                        lamps.TryAdd(light.GetInstanceID(),(light,light.color));light.color=c;
                    }
            }catch(Exception ex){ModEntry.LogErrorOnce("Lightning",ex);}
        }
        static void Stop(){
            current=null;active=scope=null;chosenSlime=null;rain=0;
            WeatherColors.Clear();
            foreach(var (r,original) in tinted.Values)if(r!=null)r.SetPropertyBlock(original);
            foreach(var (l,original) in lamps.Values)if(l!=null)l.color=original;
            tinted.Clear();lamps.Clear();
            foreach(var r in running){
                try{if(!ModEntry.Quitting&&director!=null&&r.Task!=null)r.Task.Stop(director,param,true);}
                catch(Exception ex){ModEntry.LogErrorOnce("Weather.Stop",ex);}
                if(r.Task!=null)Object.Destroy(r.Task);
            }
            running.Clear();
            try{
                if(!ModEntry.Quitting&&director!=null&&director.isActiveAndEnabled&&director._runningStates!=null&&UI.CursorGuard.InGameplay)
                    foreach(var state in director._runningStates){
                        var def=state.TryCast<WeatherStateDefinition>();
                        if(def==null)continue;
                        foreach(var m in def.Activities)
                            if(m.Activity?.TryCast<RegionalVFXActivity>()!=null)m.Activity.Run(director,m.Intensity,param,true);
                    }
            }catch(Exception ex){ModEntry.LogErrorOnce("Weather.Restore",ex);}
            director=null;
        }
        internal static void Reset(){
            next=0;
            if(active!=null)Stop();
            scratch=null;
        }
        internal static void Refresh(){next=0;}
        internal static void Forget(string reference){
            if(!ModDataManager.HasLoadedSlot())return;
            var data=ModDataManager.GetCurrentData();
            bool changed=false;
            void Sweep(WeatherProfile p){
                if(p?.Events==null)return;
                foreach(var (key,edit) in p.Events.ToArray())if(edit?.Slime==reference){
                    p.Events[key]=edit with{Slime=null};changed=true;
                }
            }
            Sweep(data.RanchWeather);
            foreach(var world in data.AreaZones)if(world!=null && !world.Published)Sweep(world.Weather);
            if(changed){Refresh();ModDataManager.ForceSave();}
        }
        static float rain;
        static bool localOnly;
        static bool guest;
        static float Distance(WeatherDirector d,Vector3 pos){
            var sdf=d.ZoneSDF;
            if(!OceanWorlds.InWorld&&sdf!=null&&sdf.SDFInitialized&&sdf.sdfAsset!=null)return sdf.GetDistance(pos);
            return Vector3.Distance(d.transform.position,pos)+10000;
        }
        static bool CurrentZone()=>director.VfxControl.CurrentZoneSDF==null||director.ZoneSDF==director.VfxControl.CurrentZoneSDF;
        static Il2Cpp.SlimeDefinition chosenSlime;
        static void KeepRain(){
            var control=director.VfxControl?._rainControl;
            if(control==null||rain<=0)return;
            WeatherColors.Apply(control,current.Rain,current.Puddle);
            if(localOnly && control._areaMaskingMultiplier<.95f){
                control.SetRainValues(rain);
                control.SetWetnessValues(rain);
            }
        }
        internal static float Shower=>current!=null && OceanWorlds.InWorld?rain:0;
        internal static int LensColor=>current?.Lens>=0?current.Lens:current?.Rain>=0?current.Rain:0xbceaff;
        internal static int RunoffColor=>current?.Rain>=0?current.Rain:0x87c8ee;
        internal static void Tick(){
            if(!UI.CursorGuard.InGameplay||!ModDataManager.HasLoadedSlot()){if(active!=null)Stop();return;}
            if(StartupTrace.Waiting(1.5f) && active==null)return;
            WeatherColors.Drain();
            if(Time.unscaledTime<next)return;
            if(tinted.Count>40)foreach(var key in tinted.Where(x=>x.Value.Renderer==null).Select(x=>x.Key).ToArray())tinted.Remove(key);
            if(lamps.Count>40)foreach(var key in lamps.Where(x=>x.Value.Light==null).Select(x=>x.Key).ToArray())lamps.Remove(key);
            next=Time.unscaledTime+.5f;
            var p=Profile;
            var id=p?.Active;
            if(id==null||p.Events==null||!p.Events.TryGetValue(id,out var edit)||edit==null){if(active!=null)Stop();return;}
            var requested=string.IsNullOrEmpty(edit.Slime)?null:SpawnerCatalog.Find(edit.Slime)?.Slime;
            if(active==id&&current==edit&&scope==Scope&&director!=null&&director.isActiveAndEnabled&&director.VfxControl!=null&&
                guest==Multiplayer.IsClient&&chosenSlime==requested&&(localOnly||CurrentZone())){
                KeepRain();
                return;
            }
            if(active!=null)Stop();
            next=Time.unscaledTime+2f;
            var states=Catalog();
            var ev=states.Find(x=>x.Id==id);
            if(ev==null)return;
            var cam=ModEntry.GetMainCamera();
            if(cam==null)return;
            director=Object.FindObjectsOfType<WeatherDirector>().Where(d=>d!=null&&d.isActiveAndEnabled&&d.VfxControl!=null)
                .OrderBy(d=>d.ZoneSDF!=null&&d.VfxControl.CurrentZoneSDF==d.ZoneSDF?0:1)
                .ThenBy(d=>Distance(d,cam.transform.position)).FirstOrDefault();
            if(director==null)return;
            param=new WeatherModel.ZoneWeatherParameters{WindDirection=new Vector3(45,0,30)};
            if(StartupTrace.Active)StartupTrace.Milestone("Clima "+id);
            current=edit;active=id;scope=Scope;rain=0;
            localOnly=WeatherArea!=null;guest=Multiplayer.IsClient;chosenSlime=requested;
            var entries=ev.State.Activities.ToArray().ToList();
            // Some storms contain only lightning. Pair them with the matching native rain VFX
            // so raindrop color, wetness and dressing have the same lifetime as the storm.
            if(ev.Bolts&&!entries.Any(x=>x.Activity?.TryCast<RegionalVFXActivity>()?.WeatherVFX.ToString()=="RAIN")){
                var shower=states.Find(x=>x.Kind==Family.Rain&&x.Rank==ev.Rank);
                if(shower!=null)entries.AddRange(shower.State.Activities.ToArray().Where(x=>
                    x.Activity?.TryCast<RegionalVFXActivity>()?.WeatherVFX.ToString()=="RAIN"));
            }
            // Sanctuary contains only visuals. Borrow a real native slime drop activity for it.
            if(ev.Slimes&&!entries.Any(x=>x.Activity?.TryCast<SpawnActorActivity>()!=null)){
                var source=states.FirstOrDefault(x=>x.Slimes&&x.State.Activities.ToArray().Any(y=>y.Activity?.TryCast<SpawnActorActivity>()!=null));
                if(source!=null)entries.Add(source.State.Activities.ToArray().First(x=>x.Activity?.TryCast<SpawnActorActivity>()!=null));
            }
            bool replaced=false;
            foreach(var m in entries){
                if(m.Activity==null)continue;
                var visual=m.Activity.TryCast<RegionalVFXActivity>()!=null||m.Activity.TryCast<RegionalWindVFXActivity>()!=null;
                if(!visual&&guest)continue;
                if(ev.Slimes&&m.Activity.TryCast<SpawnActorActivity>()!=null&&
                   (replaced||(!string.IsNullOrEmpty(edit.Slime)&&requested==null)))continue;
                if(m.Activity.TryCast<PlayMusicActivity>()!=null||m.Activity.TryCast<UnlockPediaActivity>()!=null)continue;
                var a=Object.Instantiate(m.Activity);
                try{
                    var actor=a.TryCast<SpawnActorActivity>();
                    bool drop=ev.Slimes&&actor!=null;
                    if(drop&&requested!=null)actor.ActorType=requested;
                    if(a.TryCast<RegionalVFXActivity>()?.WeatherVFX.ToString()=="RAIN")rain=Mathf.Clamp01(m.Intensity*edit.Intensity/100f);
                    a.Run(director,Mathf.Clamp01(m.Intensity*edit.Intensity/100f),param,true);
                    if(drop&&requested!=null)replaced=true;
                    running.Add(new Runner{Task=a,Drop=drop,Spawner=localOnly?a.TryCast<SpawnActivity>():null,Due=Time.time+1+running.Count*.35f});
                }catch(Exception ex){Object.Destroy(a);ModEntry.LogErrorOnce("Weather.Run."+m.Activity.name,ex);}
            }
            KeepRain();
            next=Time.unscaledTime+.5f;
        }
        internal static void FixedTick(){
            if(current==null||director==null||!director.isActiveAndEnabled||Multiplayer.IsClient!=guest||!UI.CursorGuard.InGameplay)return;
            for(int i=running.Count-1;i>=0;i--){
                var r=running[i];
                try{
                    if(r.Spawner==null){r.Task.OnFixedUpdate(director);continue;}
                    if(Time.time<r.Due||Multiplayer.IsClient)continue;
                    // Custom worlds are outside the native zone SDF. Keep the native spawn and RT hooks.
                    var range=r.Spawner.SecondsBetweenSpawns;
                    r.Due=Time.time+Mathf.Clamp(Random.Range(range.Min,range.Max)*100f/current.Intensity,r.Drop?1f:3f,90f);
                    var cam=ModEntry.GetMainCamera();
                    if(cam==null)continue;
                    var center=Il2Cpp.SceneContext.Instance?.Player?.transform.position??cam.transform.position;
                    // Retry nearer the player on small islands. Never drop into the sea or on a trigger.
                    for(int trial=0;trial<4;trial++){
                        var offset=Random.insideUnitCircle*(16f-trial*4f);
                        var origin=center+new Vector3(offset.x,24,offset.y);
                        if(!Physics.Raycast(origin,Vector3.down,out var hit,65,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                            || hit.normal.y<.4f || hit.point.y<center.y-25f)continue;
                        // Use the concrete native methods. Ranching Together gates these by simulation owner.
                        var point=hit.point+Vector3.up*(r.Drop?13f:.1f);
                        if(r.Task.TryCast<SpawnActorActivity>() is {} actor)actor.Spawn(point,Quaternion.identity);
                        else if(r.Task.TryCast<SpawnTemporaryObjectActivity>() is {} temp)temp.Spawn(point,Quaternion.identity);
                        else if(r.Task.TryCast<SpawnTangleStalkActivity>() is {} stalk)stalk.Spawn(point,Quaternion.identity);
                        else r.Spawner.Spawn(point,Quaternion.identity);
                        break;
                    }
                }catch(Exception ex){
                    ModEntry.LogErrorOnce("Weather.Step",ex);
                    running.RemoveAt(i);
                    try{r.Task.Stop(director,param,true);}catch{}
                    Object.Destroy(r.Task);
                }
            }
        }
    }
}
