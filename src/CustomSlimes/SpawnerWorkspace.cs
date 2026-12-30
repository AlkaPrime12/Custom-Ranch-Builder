using System;
using System.Collections.Generic;
using SlimeCorralSpawn.Spawners;
using Starlight.UI;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static partial class RanchScreen
    {
        private static PlacedSpawner _targetGroup,_groupDraft,_requestedGroup;
        private static int _groupOffset,_speciesOffset;
        private static bool _chooseLargo;
        private static string _removeGroup;
        private static Page _spawnReturn;

        internal static bool RequestGroup(PlacedSpawner source)
        {
            if(!RanchNavigation.Request(RanchNavigation.Source.Groups))return false;
            _requestedGroup=source;
            return true;
        }
        private static void BeginGroup(SpawnKind kind,PlacedSpawner source=null,SpawnEntry seed=null)
        {
            _targetGroup=source;
            _groupDraft=new PlacedSpawner {Kind=kind};
            if(source!=null)
            {
                CopySettings(source,_groupDraft);
                for(int i=0;i<_groupDraft.Ids.Count;i++)
                    _groupDraft.Ids[i]=SpawnerCatalog.Find(_groupDraft.Ids[i])?.RefId??_groupDraft.Ids[i];
            }
            if(seed!=null)
            {
                _groupDraft.Ids.Add(seed.RefId);
                _groupDraft.Radiant=seed.CanRadiant && SlimeLibrary.Label(seed.RefId)!=null;
            }
            _spawnReturn=seed==null?Page.Groups:_page;
            _chooseLargo=false;
            _speciesOffset=0;
            Render(Page.Spawn);
        }

        private static void CopySettings(PlacedSpawner source,PlacedSpawner destination)
        {
            destination.Ids=new List<string>(source.Ids);
            destination.IntervalSeconds=SpawnerManager.ClampInterval(source.IntervalSeconds);
            destination.MaxAlive=source.MaxAlive;
            destination.Radius=source.Radius;
            destination.Radiant=source.Radiant;
            destination.RespawnIfEmpty=source.RespawnIfEmpty;
            destination.LargoWith=source.LargoWith;
        }

        private static void Groups()
        {
            var groups=SpawnerManager.All;
            int pages=Math.Max(1,(groups.Count+5)/6);
            _groupOffset=Math.Clamp(_groupOffset,0,pages-1);
            Button("+ Slimes",-366,288,345,66,()=>BeginGroup(SpawnKind.Slime));
            Button(T("+ Animales","+ Animals"),0,288,345,66,()=>BeginGroup(SpawnKind.Animal));
            Button(T("Marcadores","Markers")+"  "+Loc.T(SpawnerManager.ShowMarkers?"on_label":"off_label"),366,288,345,66,
                ()=>{SpawnerManager.ShowMarkers=!SpawnerManager.ShowMarkers;Render(Page.Groups);},true);
            if(groups.Count==0)Text(T("Elegí una especie para crear el primer grupo.","Choose a species to create the first group."),0,0,907,95,25);
            for(int i=0;i<6 && _groupOffset*6+i<groups.Count;i++)
            {
                var s=groups[_groupOffset*6+i];
                int y=186-i*96;
                Box(0,y,1094,85,UIColor.AccentAlternate);
                var first=s.Ids.Count==0?null:SpawnerCatalog.Find(s.Ids[0]);
                if(first!=null)Icon(first,-493,y,64);
                string title=first?.Display??T("Grupo","Group");
                Text(title+(s.Ids.Count>1?"  +"+(s.Ids.Count-1):""),-208,y+16,480,40,23,true);
                Text($"{SpawnerManager.FormatInterval(s.IntervalSeconds)}    /    {s.Radius:0.#} m    /    {SpawnerManager.CountAliveReal(s)} • {s.MaxAlive}",-208,y-20,480,34,18,true,UIColor.TextCategory);
                Button(Loc.T(s.Enabled?"on_label":"off_label"),115,y,119,52,()=>{s.Enabled=!s.Enabled;SpawnerManager.Save();Render(Page.Groups);},!s.Enabled);
                Button(T("Editar","Edit"),264,y,146,52,()=>BeginGroup(s.Kind,s));
                Button(_removeGroup==s.Id?T("¿Seguro?","Sure?"):T("Borrar","Delete"),441,y,172,52,()=>{
                    if(_removeGroup==s.Id){SpawnerManager.Remove(s);_removeGroup=null;}else _removeGroup=s.Id;
                    Render(Page.Groups);
                },true);
            }
            void StepGroup(int d){_removeGroup=null;_groupOffset=(_groupOffset+pages+d)%pages;Render(Page.Groups);}
            PageArrow("<",-206,-390,130,52,()=>StepGroup(-1),true);
            PageNumber($"{_groupOffset+1} / {pages}",0,-390,210,54,23);
            PageArrow(">",206,-390,130,52,()=>StepGroup(1),true);
        }

        private static void Spawner()
        {
            var s=_groupDraft;
            var list=SpawnerCatalog.For(s.Kind);
            int pages=Math.Max(1,(list.Count+11)/12);
            _speciesOffset=Math.Clamp(_speciesOffset,0,pages-1);
            Text(_chooseLargo?T("Combinar con","Combine with"):T("Especies","Species")+"   "+s.Ids.Count,-290,289,529,54,27,true,UIColor.TextCategory);
            Box(65,-8,2,661,UIColor.Accent,0);
            for(int i=0;i<12 && _speciesOffset*12+i<list.Count;i++)
            {
                var entry=list[_speciesOffset*12+i];
                int x=-451+i%3*200,y=167-i/3*140;
                bool picked=_chooseLargo?s.LargoWith==entry.RefId:s.Ids.Contains(entry.RefId);
                Button("",x,y,187,128,()=>{
                    if(_chooseLargo){s.LargoWith=entry.RefId;_chooseLargo=false;}
                    else if(!s.Ids.Remove(entry.RefId))s.Ids.Add(entry.RefId);
                    Render(Page.Spawn);
                },!picked);
                Icon(entry,x,y+19,74);
                if(picked)Text("+",x+68,y+40,26,32,23);
                Text(entry.Display,x,y-39,172,42,17);
            }
            void Turn(int d){_speciesOffset=(_speciesOffset+pages+d)%pages;Render(Page.Spawn);}
            PageArrow("<",-462,-366,134,54,()=>Turn(-1),true);
            PageNumber($"{_speciesOffset+1} / {pages}",-252,-366,200,52,20);
            PageArrow(">",-42,-366,134,54,()=>Turn(1),true);
            Text(T("Intervalo en segundos","Interval in seconds"),322,290,431,43,21,true);
            SliderAt("Interval",326,232,410,10,1800,(int)s.IntervalSeconds,v=>s.IntervalSeconds=v);
            Text(Loc.T("spw_max"),322,163,431,43,21,true);
            SliderAt("Limit",326,105,410,1,30,s.MaxAlive,v=>s.MaxAlive=(int)v);
            Text(Loc.T("spw_radius")+" (m)",322,36,431,43,21,true);
            SliderAt("Radius",326,-21,410,2,30,(int)s.Radius,v=>s.Radius=v);
            Button(T("Reponer","Refill")+"  "+Loc.T(s.RespawnIfEmpty?"on_label":"off_label"),213,-106,213,59,()=>{s.RespawnIfEmpty=!s.RespawnIfEmpty;Render(Page.Spawn);},!s.RespawnIfEmpty);
            bool radiant=s.Ids.Exists(id=>SpawnerCatalog.Find(id)?.CanRadiant==true);
            if(radiant)Button(T("Radiante","Radiant")+"  "+Loc.T(s.Radiant?"on_label":"off_label"),438,-106,214,59,()=>{s.Radiant=!s.Radiant;Render(Page.Spawn);},!s.Radiant);
            if(s.Kind==SpawnKind.Slime)
            {
                string partner=SpawnerCatalog.Find(s.LargoWith)?.Display;
                Button(_chooseLargo?T("Cancelar","Cancel"):"Largo   "+(partner??"+"),271,-182,325,57,()=>{_chooseLargo=!_chooseLargo;Render(Page.Spawn);},true);
                if(partner!=null)Button("X",495,-182,95,57,()=>{s.LargoWith=null;_chooseLargo=false;Render(Page.Spawn);},true);
            }
            _status=Text("",324,-268,448,82,19);
            Button(_targetGroup==null?Loc.T("spw_place"):Loc.T("spw_save"),325,-365,440,73,()=>{
                if(s.Ids.Count==0){_status.text=Loc.T("spw_pick_one");return;}
                if(_chooseLargo){_status.text=T("Elegí una mezcla o cancelá.","Pick a partner or cancel.");return;}
                if(!radiant)s.Radiant=false;
                if(_targetGroup==null){Leave(()=>SpawnerPlaceTool.Begin(s));return;}
                if(!SpawnerManager.All.Contains(_targetGroup)){Render(Page.Groups);return;}
                CopySettings(s,_targetGroup);_targetGroup.NextSpawn=Time.time+1f;
                SpawnerManager.Save();Render(Page.Groups);
            });
        }
    }
}
