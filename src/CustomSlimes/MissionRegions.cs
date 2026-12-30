using System;
using System.Collections.Generic;
using System.Linq;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using UnityEngine;
using Il2CppMonomiPark.SlimeRancher.World;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class MissionRegions
    {
        internal const string BaseId="00000000000000000000000000000001";
        internal static bool Host=>!ModDataManager.IsGuest && !Multiplayer.IsClient;
        internal static Vector3 Origin(AreaZoneSaveEntry z)=>new(z.Origin[0],z.Origin[1],z.Origin[2]);
        internal static List<AreaZoneSaveEntry> Zones=>ModDataManager.GetCurrentData()?.AreaZones;
        internal static bool Contains(AreaZoneSaveEntry z,Vector3 p){
            if(z?.Origin?.Length!=3 || z.Size?.Length!=3 || z.VanillaMissions)return false;
            var d=p-Origin(z);
            return Math.Abs(d.x)<=z.Size[0]*.5f && Math.Abs(d.z)<=z.Size[2]*.5f && Math.Abs(d.y)<=z.Size[1]*.5f;
        }
        internal static AreaZoneSaveEntry At(Vector3 p){
            var world=OceanWorlds.Current(p);
            if(world!=null)return world;
            AreaZoneSaveEntry found=null, fallback=null;
            float best=float.MaxValue;
            if(Zones!=null)foreach(var z in Zones){
                if(z?.VanillaMissions==true){fallback=z;continue;}
                if(z==null || z.CustomWorld || !Contains(z,p))continue;
                float score=(Origin(z)-p).sqrMagnitude;
                if(score<best){best=score;found=z;}
            }
            return found??fallback;
        }
        internal static AreaZoneSaveEntry Vanilla(){
            var z=Zones.Find(a=>a.VanillaMissions);
            if(z==null && Host){
                z=new(){Id=Guid.NewGuid().ToString("N"),PackageId=BaseId,Name="Isla Arcoíris",VanillaMissions=true,
                    Origin=new float[3],Size=new float[]{1,1,1},Story=new(),InstalledUtc=DateTime.UtcNow};
                Zones.Add(z);
            }
            return z;
        }
        internal static AreaZoneSaveEntry Here=>OceanWorlds.PlayerPosition is Vector3 p?At(p):OceanWorlds.Environment;
        internal static AreaZoneSaveEntry Editing;
        internal static AreaZoneSaveEntry Current=>RanchNavigation.Active && Editing!=null?
            Zones.Find(z=>z.Id==Editing.Id):MissionStations.NearZone??Here;
        internal static bool CanAuthor=>Host && Current!=null;
        internal static Vector3 Local=>OceanWorlds.PlayerPosition.Value-Origin(Current);
        internal static string Kind(AreaZoneSaveEntry z)=>z.VanillaMissions?"Vanilla":z.CustomWorld?"World":"DLL";
        internal static AreaZoneSaveEntry Target(AreaZoneSaveEntry z,WorldMission m)=>
            m.TargetPackage==null?z:Zones.Find(t=>t.PackageId==m.TargetPackage);
        internal static int PartySize {
            get{
                int count=1;
                if(Multiplayer.IsActive)foreach(var peer in Multiplayer.Players)
                    if(!peer.IsLocal && peer.Object!=null)count++;
                return count;
            }
        }
        internal static bool Enough(WorldMission m)=>m?.MinPlayers is not >1 || PartySize>=m.MinPlayers.Value;
        // Local stories can gate a custom portal. Never lock the ranch, exits or vanilla regions.
        internal static string LockedBy(string package){
            if(package==null || Zones==null)return null;
            foreach(var z in Zones){
                if(z?.Story?.Missions==null || z.PackageId==package || !(z.VanillaMissions || z.LocalStudio))continue;
                for(int i=0;i<z.Story.Missions.Count;i++){
                    var m=z.Story.Missions[i];
                    if(m.UnlockWorld==package && !z.Done(i))return m.Subject;
                }
            }
            return null;
        }
        internal static string Missing(AreaZoneSaveEntry z,WorldMission m){
            if(!Enough(m))return (Loc.Native("Jugadores conectados  ","Players online  "))+PartySize+" / "+m.MinPlayers;
            if(m?.TargetPackage==null || m.TargetPackage=="vanilla" || Target(z,m)!=null)return null;
            return (Loc.Native("Descargá e instalá ","Download and install "))+m.TargetName+".dll";
        }
        internal static bool Arrived(AreaZoneSaveEntry z,WorldMission m,Vector3 p,GameObject player){
            if(!m.Reach)return false;
            if(m.TargetPackage=="vanilla"){
                var area=At(p);
                if(area!=null && !area.VanillaMissions || player==null)return false;
                var member=player.GetComponentInChildren<Il2CppMonomiPark.SlimeRancher.Regions.RegionMember>();
                if(member==null)return false;
                foreach(var zone in Il2Cpp.ZoneDirector.Zones(member))
                    if(zone!=null && zone.name==m.TargetName)return true;
                return false;
            }
            var target=Target(z,m);
            if(target==null)return false;
            if(m.TargetPackage!=null)return Contains(target,p);
            var d=p-Origin(z);
            return m.Arrived(d.x,d.y,d.z);
        }
    }
}
