using System;
using System.Runtime.CompilerServices;
using SlimeCorralSpawn.SaveData;
using Starlight.Networking;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    // La bandeja se deriva de la zona replicada. Cada solicitud se comprueba
    // contra el jugador de la sesión en el anfitrión, nunca contra coordenadas enviadas.
    internal static class MissionLog
    {
        static string lastZone,lastSlot,notice;
        static string lastMission;
        static bool waiting,started;
        static string armedStation;
        static void CheckStationInput()
        {
            var near=MissionStations.Near;
            if(!started || near==null || !Free || Time.timeScale<=0 || !Application.isFocused ||
                StartupTrace.Warming || MissionRegions.Current is not {} world ||
                OceanWorlds.PlayerPosition is not Vector3 p || !MissionStations.InRange(world,near,p)){
                armedStation=null;
                return;
            }
            // Require a fresh press after arrival, after tabbing back in or after closing a menu.
            if(!MissionStations.UsingButton()){armedStation=near;return;}
            if(armedStation!=near)return;
            armedStation=null;
            int target=world.ForStation(near);
            if(target>=0 && target!=world.Step)Select(world,target);
            RanchNavigation.Request(RanchNavigation.Source.Intercom);
        }
        internal static void Select(AreaZoneSaveEntry z,int step){
            if(z!=MissionRegions.Current || !z.Selectable(step) || z.Story.Missions[step].StationId!=MissionStations.Near)return;
            if(Multiplayer.IsActive && Multiplayer.IsClient)RequestSelect(z.Id,step);
            else if(z.SwitchTo(step)){
                ModDataManager.ForceSave();
                MissionStations.RefreshSelection(z);
            }
        }
        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestSelect(string zone,int step){
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal || !ModDataManager.HasLoadedSlot())return;
            var player=Multiplayer.Caller.Object;
            var z=MissionRegions.Zones.Find(t=>t.Id==zone);
            if(player!=null && z!=null && z.Selectable(step) && z.Story.Missions[step].StationId is string station &&
                MissionStations.InRange(z,station,player.transform.position) && z.SwitchTo(step))ModDataManager.ForceSave();
        }
        static bool Free=>!RanchNavigation.Active && !UI.VirtualCursor.Paused && !SceneBuilder.SceneBuilderTool.ToolOpen && !UI.PlotsMenuUI.IsVisible;
        static int lastStep;
        static bool accepted;
        static float next,until;
        internal static string Notice => StartupTrace.Warming ? null : Free && MissionStations.Near==null && (MapNodes.Prompt??WorldEncounters.Prompt)!=null ? MapNodes.Prompt??WorldEncounters.Prompt : notice!=null && Time.unscaledTime<until ? notice:null;
        internal static void Persist(AreaZoneSaveEntry z,int previous){
            if(z.Done(previous) && z.Step==previous+1 && z.Pending is {DelayMinutes:>0} mission){
                var td=Il2Cpp.SceneContext.Instance.TimeDirector;
                z.ReadyAt=td.HoursFromNow(mission.DelayMinutes/60f);
            }
            if(previous==z.Step)ModDataManager.Save();
            else ModDataManager.ForceSave();
        }
        static string T(string es,string en)=>Loc.Native(es,en);

        internal static void Read(AreaZoneSaveEntry world)
        {
            if(world==null || world!=MissionRegions.Current || world.Pending==null)return;
            int step=world.Step;
            if(Multiplayer.IsActive && Multiplayer.IsClient)RequestRead(world.Id,step,world.Pending.Subject,world.Pending.StationId??"");
            else if(OceanWorlds.PlayerPosition is Vector3 p && (world.Pending.StationId!=null || MissionRegions.At(p)==world) &&
                    MissionStations.InRange(world,world.Pending.StationId,p) && Accept(world,step,p,Il2Cpp.SceneContext.Instance.Player))Persist(world,step);
        }

        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestRead(string zone,int step,string subject,string station)
        {
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal ||
               !ModDataManager.HasLoadedSlot())return;
            var player=Multiplayer.Caller.Object;
            if(player==null)return;
            var world=MissionRegions.Zones.Find(z=>z.Id==zone);
            if(station=="" && MissionRegions.At(player.transform.position)!=world)return;
            if(world!=null && world.Id==zone && world.Pending!=null && world.Pending.Subject==subject && (world.Pending.StationId??"")==station &&
               MissionStations.InRange(world,world.Pending.StationId,player.transform.position) &&
               Accept(world,step,player.transform.position,player))Persist(world,step);
        }

        // RT allows native catchers only on the peer that owns the shot.
        // Guests report one native deposit, never a replacement progress snapshot.
        static readonly System.Collections.Generic.HashSet<(string,string)> receipts=new();
        static readonly System.Collections.Generic.Queue<(string,string)> recent=new();
        internal static void ClearReceipts(){receipts.Clear();recent.Clear();}
        internal static void ReportDelivery(AreaZoneSaveEntry z,string station,string item){
            if(Multiplayer.IsActive && Multiplayer.IsClient && z.Requested(item)>=0)
                RequestDelivery(z.Id,z.Step,station,item,Guid.NewGuid().ToString("N"));
        }
        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestDelivery(string zone,int step,string station,string item,string token){
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal ||
               !ModDataManager.HasLoadedSlot() || !Guid.TryParseExact(token,"N",out _) ||
               string.IsNullOrEmpty(item) || item.Length>200)return;
            var player=Multiplayer.Caller.Object;
            if(player==null)return;
            var p=player.transform.position;
            var z=MissionRegions.Zones.Find(t=>t.Id==zone);
            if(z==null || z.Id!=zone || z.Step!=step || z.Pending?.StationId!=station || !MissionRegions.Enough(z.Pending) || z.Requested(item)<0)return;
            var target=z.Story.Stations.Find(s=>s.Id==station);
            if(target==null || (MissionStations.At(z,target)-p).sqrMagnitude>32*32)return;
            var receipt=(Multiplayer.Caller.Id,token);
            if(!receipts.Add(receipt))return;
            recent.Enqueue(receipt);
            if(recent.Count>1024)receipts.Remove(recent.Dequeue());
            if(z.Deposit(station,step,item))Persist(z,step);
        }

        static bool Accept(AreaZoneSaveEntry z,int step,Vector3 p,GameObject player){
            var m=z.Pending;
            if(m==null || MissionRegions.Missing(z,m)!=null)return false;
            bool inside=m.Reach && MissionRegions.Arrived(z,m,p,player);
            if(!z.ReadMission(step))return false;
            if(z.Step==step && z.Accepted){
                z.WaitForExit=inside;
                if(m.TimeLimit>0)z.Deadline=Il2Cpp.SceneContext.Instance.TimeDirector.HoursFromNow(m.TimeLimit/60f);
            }
            return true;
        }
        internal static void Submit(AreaZoneSaveEntry z){
            if(!MissionRegions.Enough(z.Pending) || !z.CanSubmit() || z.Pending.StationId!=MissionStations.Near)return;
            int step=z.Step;
            if(Multiplayer.IsActive && Multiplayer.IsClient)RequestSubmit(z.Id,step,z.Pending.StationId);
            else if(OceanWorlds.PlayerPosition is Vector3 p && MissionStations.InRange(z,z.Pending.StationId,p)
                    && z.Submit(z.Pending.StationId,step))Persist(z,step);
        }
        [MultiplayerSync(SyncMode.Host),MethodImpl(MethodImplOptions.NoInlining)]
        static void RequestSubmit(string zone,int step,string station){
            if(!Multiplayer.IsActive || !Multiplayer.IsHost || Multiplayer.Caller.IsLocal || !ModDataManager.HasLoadedSlot())return;
            var player=Multiplayer.Caller.Object;
            var z=MissionRegions.Zones.Find(t=>t.Id==zone);
            if(player!=null && z!=null && MissionStations.InRange(z,station,player.transform.position) && MissionRegions.Enough(z.Pending) && z.Submit(station,step))Persist(z,step);
        }
        static void Visit(AreaZoneSaveEntry z,Vector3 p,GameObject player){
            int step=z.Step;
            if(!MissionRegions.Enough(z.Pending))return;
            bool inside=MissionRegions.Arrived(z,z.Pending,p,player);
            if(!inside && Multiplayer.IsActive)foreach(var peer in Multiplayer.Players){
                if(peer.IsLocal || peer.Object==null)continue;
                if(MissionRegions.Arrived(z,z.Pending,peer.Object.transform.position,peer.Object)){inside=true;break;}
            }
            bool waiting=z.WaitForExit;
            if(z.TrackArrival(inside))Persist(z,step);
            else if(waiting!=z.WaitForExit)ModDataManager.Save();
        }

        internal static void Tick()
        {
            float now=Time.unscaledTime;
            CheckStationInput();
            bool node=MapNodes.Prompt!=null;
            MapNodes.Tick(started && Free && MissionStations.Near==null && !StartupTrace.Warming);
            WorldEncounters.Input(!node && started && Free && MissionStations.Near==null && !StartupTrace.Warming);
            if(started)WorldEncounters.Dispense();
            if(now<next)return;
            next=now+.25f;
            if(!UI.CursorGuard.InGameplay || !ModDataManager.HasLoadedSlot()){
                if(started){MissionStations.Reset();WorldEncounters.Reset();started=false;}
                lastZone=null;lastMission=null;notice=null;return;
            }
            if(Time.timeScale==0)return;
            started=true;
            if(StartupTrace.Warming)return;
            MissionStations.Tick();
            try{WorldEncounters.Tick();}catch(Exception ex){ModEntry.LogErrorOnce("Encounters",ex);}
            if(!Multiplayer.IsClient && !ModDataManager.IsGuest && ModDataManager.GetCurrentData()?.AreaZones is {} zones){
                var td=Il2Cpp.SceneContext.Instance?.TimeDirector;
                MissionPacks.Sync(zones);
                if(td!=null){
                    double clock=td.WorldTime();
                    foreach(var z in zones){
                        if(z==null)continue;
                        if(z.Parked.Count>0){
                            bool dirty=false;
                            foreach(var i in new System.Collections.Generic.List<int>(z.Parked.Keys)){
                                if(!z.Parked.TryGetValue(i,out var other))continue;
                                if((other.ReadyAt>0 && clock>=other.ReadyAt) || (other.Deadline>0 && clock>=other.Deadline)){
                                    z.Parked.Remove(i);dirty=true;continue;
                                }
                                if(!other.Accepted || !z.Story.Missions[i].Reach || OceanWorlds.PlayerPosition is not Vector3 here)continue;
                                int original=z.Step;
                                if(!z.SwitchTo(i))continue;
                                try{Visit(z,here,Il2Cpp.SceneContext.Instance.Player);}
                                finally{z.SwitchTo(original);}
                                dirty|=z.Done(i);
                            }
                            if(dirty)ModDataManager.ForceSave();
                        }
                        if(z.Release(clock) || z.Expire(clock))ModDataManager.ForceSave();
                        if(z.Accepted && z.Pending?.Reach==true && OceanWorlds.PlayerPosition is Vector3 p)
                            Visit(z,p,Il2Cpp.SceneContext.Instance.Player);
                    }
                }
            }

            var world=MissionRegions.Current;
            if(world==null){lastZone=null;lastMission=null;notice=null;return;}
            bool same=lastZone==world.Id && lastSlot==ModDataManager.CurrentSlotId;
            if(!same)notice=null;
            if(RanchNavigation.Active || UI.VirtualCursor.Paused)return;
            var m=world.Pending;
            if(same && lastStep==world.Step && accepted==world.Accepted && m?.Subject==lastMission && waiting==(world.ReadyAt>0))return;
            bool done=same && world.Done(lastStep);
            lastZone=world.Id;lastSlot=ModDataManager.CurrentSlotId;
            waiting=world.ReadyAt>0;lastMission=m?.Subject;lastStep=world.Step;accepted=world.Accepted;
            var station=world.Story?.Stations.Find(s=>s.Id==m?.StationId);
            notice=waiting?(done?T("Misión completada","Mission complete"):null):m==null?(done?T("Misiones del mundo completadas","World missions complete"):null):
                (world.Accepted?T("Misión activa","Active mission"):T("Mensaje nuevo","New message"))+
                "  -  "+m.Subject+"\n"+(station?.Name??T("Mundos  /  Misiones","Worlds  /  Missions"));
            if(MissionRegions.Missing(world,m) is string missing)notice=missing;
            until=now+6;
        }
    }
}
