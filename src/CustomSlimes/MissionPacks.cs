using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SaveData;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    // A data-only PE with a separate resource type. Mission packs must never be
    // auto-installed as empty terrain or load executable code into the game.
    internal static class MissionPacks
    {
        internal sealed record Pack(string Id,string Package,string Place,WorldStory Story);
        static Task<List<Pack>> scan;
        static List<AreaZoneSaveEntry> loaded;
        static int count;
        static string[] layout;
        static bool SameZones(List<AreaZoneSaveEntry> zones){
            if(layout==null || layout.Length!=zones.Count)return false;
            for(int i=0;i<layout.Length;i++)if(layout[i]!=zones[i].Id)return false;
            return true;
        }
        internal static string Status;
        internal static WorldStory Capture(List<AreaZoneSaveEntry> zones,Bounds box,Vector3 origin){
            var result=new WorldStory();
            foreach(var z in zones){
                if(z.Story==null || z.Origin?.Length!=3)continue;
                var shift=MissionRegions.Origin(z)-origin;
                foreach(var s in z.Story.Stations){
                    if(!box.Contains(MissionStations.At(z,s)))continue;
                    result.Stations.Add(s with{X=s.X+shift.x,Y=s.Y+shift.y,Z=s.Z+shift.z});
                }
                foreach(var m in z.Story.Missions){
                    if(!result.Stations.Exists(s=>s.Id==m.StationId))continue;
                    result.Missions.Add(m.Reach && m.TargetPackage==null?
                        m with{X=m.X+shift.x,Y=m.Y+shift.y,Z=m.Z+shift.z}:m);
                }
            }
            if(result.Stations.Count==0)return null;
            result.Validate(false);
            return result;
        }
        internal static string Export(AreaZoneSaveEntry z){
            var story=z.Story.Snapshot();
            story.Validate(false);
            if(story.Missions.Count==0)throw new InvalidDataException("Agregá una misión.");
            string id=Guid.NewGuid().ToString("N");
            var pack=new Pack(id,z.PackageId,z.Name,story);
            byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(pack);
            if(bytes.Length>4000000)throw new InvalidDataException("El paquete supera 4 MB.");
            var path=ExpansionDll.WritePayload(ExpansionDll.ModsDirectory,id,bytes,"CRB.Missions."+id+".dll",ExpansionDll.MissionResource);
            // Do not import our own release back over the author's editable copy.
            z.MissionPacks=z.MissionPacks.Append(id).ToArray();
            ModDataManager.ForceSave();
            return path;
        }
        static List<Pack> Scan(string dir){
            var result=new List<Pack>();
            foreach(var path in Directory.EnumerateFiles(dir,"CRB.Missions.*.dll").OrderBy(x=>x)){
                try{
                    if(new FileInfo(path).Length>4100000)continue;
                    using var input=ExpansionDll.OpenPayload(path,ExpansionDll.MissionResource);
                    var p=JsonSerializer.Deserialize<Pack>(input);
                    if(p==null || !Guid.TryParseExact(p.Id,"N",out _) || !Guid.TryParseExact(p.Package,"N",out _) ||
                        !WorldStory.Valid(p.Place,96) || p.Story==null)continue;
                    p.Story.Validate(false);
                    result.Add(p);
                }catch(Exception e){ModEntry.LogErrorOnce("MissionPack."+Path.GetFileName(path),e);}
            }
            return result;
        }
        internal static bool Merge(AreaZoneSaveEntry z,Pack p){
            if(z.PackageId!=p.Package || z.MissionPacks.Contains(p.Id))return false;
            var story=z.Story?.Snapshot()??new WorldStory();
            foreach(var s in p.Story.Stations)
                if(!story.Stations.Any(t=>t.Id==s.Id))story.Stations.Add(s);
            var locks=new List<string>();
            foreach(var m in p.Story.Missions){
                if(story.Missions.Any(t=>m.LinkId!=null?t.LinkId==m.LinkId:t.Subject==m.Subject && t.StationId==m.StationId))continue;
                var entry=m.LinkId==null?m with{LinkId=Guid.NewGuid().ToString("N")}:m;
                story.Missions.Add(entry);locks.Add(entry.LinkId);
            }
            story.Validate(z.Published);
            z.Story=story;
            z.LockedLinks=z.LockedLinks.Concat(locks).Distinct().ToArray();
            z.LockedStations=z.LockedStations.Concat(p.Story.Stations.Select(s=>s.Id)).Distinct().ToArray();
            z.MissionPacks=z.MissionPacks.Append(p.Id).ToArray();
            return true;
        }
        internal static void Sync(List<AreaZoneSaveEntry> zones){
            if(loaded!=zones || count!=zones.Count || !SameZones(zones)){
                layout=zones.Select(a=>a.Id).ToArray();
                loaded=zones;count=zones.Count;
                var dir=ExpansionDll.ModsDirectory;
                scan=Task.Run(()=>Scan(dir));
            }
            if(scan==null || !scan.IsCompleted)return;
            var done=scan;scan=null;Status=null;
            bool changed=false;
            foreach(var p in done.GetAwaiter().GetResult()){
                try{
                    var z=p.Package==MissionRegions.BaseId?MissionRegions.Vanilla():zones.Find(x=>x.PackageId==p.Package);
                    if(z==null){Status="DLL requerida / Required DLL · "+p.Place+".dll";ModEntry.LogInfo(Status);continue;}
                    changed|=Merge(z,p);
                }catch(Exception e){ModEntry.LogErrorOnce("Missions."+p.Id,e);}
            }
            count=zones.Count;layout=zones.Select(a=>a.Id).ToArray();
            if(changed)ModDataManager.ForceSave();
        }
    }
}
