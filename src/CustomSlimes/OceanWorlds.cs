using System;
using System.Linq;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.UI;
using UnityEngine;
using Controller = Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCharacterController;
using Object = UnityEngine.Object;
using OceanManager = Il2CppMonomiPark.SlimeRancher.VFX.OceanColorManager;

namespace SlimeCorralSpawn.CustomSlimes
{
    internal static class OceanWorlds
    {
        internal const string Starter = "4a1488f69b7745458c544b208dd774f1";
        private const float Radius = 360f;
        private static GameObject _sea;
        private static Mesh _seaMesh;
        private static Renderer _seaRenderer;
        private static Vector3 _previewOrigin;
        private static OceanManager _nativeOcean;
        private static Il2Cpp.ReflectionFollowCamera _reflection;
        private static bool _nativeCoverage;
        private const float IslandHeight=1.15f;
        private static float NativeWaterLevel {
            get {
                if(!_reflection)_reflection=Object.FindObjectOfType<Il2Cpp.ReflectionFollowCamera>();
                float y=_reflection?_reflection._waterLevel:0f;
                return float.IsFinite(y)?y:0f;
            }
        }
        // Raise the studio ocean for original starter islands without moving saved objects.
        internal static float IslandWater(float native,float floor){
            float height=floor-native;
            return Math.Abs(height-3.5f)<.1f ? floor-IslandHeight : native;
        }
        internal static float LevelFor(AreaZoneSaveEntry zone){
            float native=NativeWaterLevel;
            return zone is {CustomWorld:true,Origin:{Length:3}} ? IslandWater(native,zone.Origin[1]):native;
        }
        private static void LocateSea(Vector3 origin)
        {
            if(!_nativeOcean)_nativeOcean=Object.FindObjectOfType<OceanManager>();
            bool Covers(OceanManager.OceanMaterialGroup group){
                var tiles=group?.oceanRenderers;
                if(tiles==null)return false;
                foreach(var tile in tiles){
                    if(!tile || !tile.enabled || !tile.gameObject.activeInHierarchy)continue;
                    var b=tile.bounds;
                    if(origin.x>=b.min.x && origin.x<=b.max.x && origin.z>=b.min.z && origin.z<=b.max.z)return true;
                }
                return false;
            }
            float native=NativeWaterLevel,level=IslandWater(native,origin.y);
            _nativeCoverage=level==native && _nativeOcean && (Covers(_nativeOcean._oceanMaterialGroupLod0) ||
                Covers(_nativeOcean._oceanMaterialGroupLod1) || Covers(_nativeOcean._oceanMaterialGroupLod2) ||
                Covers(_nativeOcean._oceanMaterialGroupLod3));
            if(_sea){
                _sea.transform.position=new Vector3(origin.x,level-.05f,origin.z);
                ShowSea(InWorld);
            }
        }
        internal static void ShowSea(bool visible)
        {
            if(_seaRenderer!=null)_seaRenderer.enabled=visible&&!_nativeCoverage;
        }

        // Fixed world-space grid. Keep detail near the build area and extend the flat
        // outer strips to 16,384 units on each side without adding per-frame work.
        private static Mesh SeaMesh()
        {
            if(_seaMesh!=null)return _seaMesh;
            const int side=81;
            var points=new Vector3[side*side];
            var uv=new Vector2[points.Length];
            var triangles=new int[6*(side-1)*(side-1)];
            static float Axis(int index)
            {
                int offset=index-side/2, step=Math.Abs(offset);
                return step<=32?offset*16f:Math.Sign(offset)*(512f+248f*(step-32)*(step-32));
            }
            int cursor=0;
            for(int z=0;z<side;z++)
                for(int x=0;x<side;x++)
                {
                    int k=z*side+x;
                    var point=new Vector3(Axis(x),0f,Axis(z));
                    points[k]=point;
                    uv[k]=new Vector2(.5f-point.x/1200,.5f-point.z/1200);
                    if(x==side-1 || z==side-1)continue;
                    triangles[cursor++]=k;triangles[cursor++]=k+side;triangles[cursor++]=k+1;
                    triangles[cursor++]=k+1;triangles[cursor++]=k+side;triangles[cursor++]=k+side+1;
                }
            _seaMesh=new Mesh{name="CRB.FlatOcean",vertices=points,uv=uv,triangles=triangles};
            _seaMesh.RecalculateNormals();
            _seaMesh.RecalculateTangents();
            return _seaMesh;
        }
        private static float _next;
        private static Vector3? _destination;
        private static string _slot;
        private static float _deadline;
        internal static bool InWorld => _live != null;
        internal static int Sea => _live?.WorldSea ?? 0;
        internal static AreaZoneSaveEntry Environment => _live;
        internal static bool CanAuthor => _live is {Published:false} && !ModDataManager.IsGuest && !Starlight.Networking.Multiplayer.IsClient;
        internal static Vector3 LocalPosition => Player.Position-Origin(_live);
        internal static Vector3? PlayerPosition => Player==null ? null : Player.Position;
        private static Material _water;
        private static int _previewSea;
        internal static void SetSea(int rgb)
        {
            if(!CanAuthor)return;
            _previewSea=_live.WorldSea=rgb;
            PaintSea(rgb);
            ModDataManager.ForceSave();
        }
        private static void PaintSea(int rgb)
        {
            if(_sea==null)return;
            var renderer=_sea.GetComponent<Renderer>();
            var block=new MaterialPropertyBlock();
            if(rgb!=0 || _water==null)
            {
                var color=rgb==0?new Color(.04f,.44f,.66f):SlimeLibrary.ColorOf(rgb).linear;
                foreach(string prop in new[]{"_BaseColor","_Color","_WaterColor","_ShallowColor","_DeepColor","_WaterColorDeep","_WaterColorShallow","_TintColor","_SurfaceColor"})
                    block.SetColor(prop,color);
                if(_water!=null)
                {
                    var shader=_water.shader;
                    for(int i=0;i<shader.GetPropertyCount();i++)
                    {
                        if(shader.GetPropertyType(i)!=UnityEngine.Rendering.ShaderPropertyType.Color)continue;
                        var key=shader.GetPropertyName(i);
                        string lower=key.ToLowerInvariant();
                        if(lower.Contains("foam")||lower.Contains("specular")||lower.Contains("emiss"))continue;
                        var c=Color.Lerp(color,lower.Contains("deep")?Color.black:Color.white,lower.Contains("deep")?.32f:.08f);
                        c.a=_water.GetColor(key).a;
                        block.SetColor(key,c);
                    }
                }
            }
            if(rgb!=0)
            {
                var c=SlimeLibrary.ColorOf(rgb).linear;
                block.SetColor(Il2CppMonomiPark.SlimeRancher.VFX.OceanColorManager.OceanMaterialGroup.colorNearID,c);
                block.SetColor(Il2CppMonomiPark.SlimeRancher.VFX.OceanColorManager.OceanMaterialGroup.colorFarID,Color.Lerp(c,Color.black,.22f));
                block.SetColor(Il2CppMonomiPark.SlimeRancher.VFX.OceanColorManager.OceanMaterialGroup.colorWaveID,Color.Lerp(c,Color.white,.22f));
            }
            renderer.SetPropertyBlock(block);
        }
        internal static void ReceivePortal(WorldPortals.Connection link){
            if(link==null){if(WorldPortals.Ready)RemovePortal();return;}
            var place=ModDataManager.GetCurrentData().AreaZones.FirstOrDefault(z=>z.CustomWorld&&z.PackageId==link.Id);
            static bool Valid(float[] a,int n)=>a?.Length==n&&a.All(x=>float.IsFinite(x)&&Math.Abs(x)<100000);
            if(place==null||!Valid(link.Ranch,3)||!Valid(link.World,3)||!Valid(link.Direction,2))return;
            var fwd=new Vector3(link.Direction[0],0,link.Direction[1]);
            if(fwd.sqrMagnitude<.01f)return;
            fwd.Normalize();
            var ranch=new Vector3(link.Ranch[0],link.Ranch[1],link.Ranch[2]);
            var world=new Vector3(link.World[0],link.World[1],link.World[2]);
            if((world-Origin(place)).sqrMagnitude>32*32)return;
            _previewOrigin=Origin(place);_previewSea=place.WorldSea;
            if(!InWorld&&_sea!=null){LocateSea(_previewOrigin); PaintSea(_previewSea);}
            var previous=WorldPortals.Link;
            if(WorldPortals.Ready&&previous!=null&&previous.Id==link.Id&&previous.Ranch.SequenceEqual(link.Ranch)&&
                previous.World.SequenceEqual(link.World)&&previous.Direction.SequenceEqual(link.Direction)){
                WorldPortals.UpdateSky(SkyAt(place));
                return;
            }
            var map=new AreaMapPackage{Id=place.PackageId,Name=place.Name,CustomWorld=true,WorldSky=place.WorldSky,WorldNightSky=place.WorldNightSky,WorldSea=place.WorldSea};
            WorldPortals.Bind(map,ranch,-fwd,world,fwd);
            StructureManager.RefreshRestore();SceneBuilderManager.RequestSpawnRebuild();
        }
        internal static void RemovePortal()
        {
            WorldPortals.Clear();
            if(!InWorld)WorldSky.Restore();
            PlacedCellStreamer.DropDisallowed();
            SceneBuilderManager.RequestSpawnRebuild();
            if(!InWorld && _sea!=null)Object.Destroy(_sea);
        }
        internal static int Sky => SkyAt(_live);
        internal static int BlendSky(int day,int night,float hour){
            if(night==0)return day;
            float t=Math.Clamp((Math.Abs(hour-12)-4.5f)/3f,0,1);
            t=t*t*(3-2*t);
            return WorldChart.Blend(day==0?0x78cfff:day,night,t);
        }
        static int SkyAt(AreaZoneSaveEntry z)=>z==null?0:z.WorldNightSky==0?z.WorldSky:
            BlendSky(z.WorldSky,z.WorldNightSky,Il2Cpp.SceneContext.Instance?.TimeDirector?.CurrHour()??12);
        internal static void SetNight(int rgb){
            if(!CanAuthor)return;
            _live.WorldNightSky=rgb;
            WorldPortals.UpdateSky(Sky);
            ModDataManager.ForceSave();
        }
        internal static void SetSky(int rgb)
        {
            if (!CanAuthor) return;
            _live.WorldSky = rgb;
            WorldPortals.UpdateSky(Sky);
            WorldSky.Apply(ModEntry.GetMainCamera(), Sky);
            ModDataManager.ForceSave();
        }
        private static AreaZoneSaveEntry _live;
        private static Vector3? _home;
        private static Controller Player
        {
            get
            {
                var scene=Il2Cpp.SceneContext.Instance;
                if(scene==null)return null;
                var player=scene.Player;
                if(player==null || !player.activeInHierarchy)return null;
                return player.GetComponentInChildren<Controller>(true);
            }
        }
        private static Vector3 Origin(AreaZoneSaveEntry z) => new(z.Origin[0], z.Origin[1], z.Origin[2]);

        internal static bool Contains(AreaZoneSaveEntry zone, float x, float z) =>
            zone?.CustomWorld == true && zone.Origin?.Length == 3 &&
            Math.Abs(zone.Origin[0] - x) < Radius && Math.Abs(zone.Origin[2] - z) < Radius;

        internal static AreaZoneSaveEntry Current(Vector3 p) => ModDataManager.GetCurrentData()?.AreaZones?
            .FirstOrDefault(z => Contains(z,p.x,p.z));

        internal static bool Allows(Vector3 pos)
        {
            if (WorldPortals.Previewing(pos)) return true;
            if (_live != null)
                return Mathf.Abs(_live.Origin[0] - pos.x) < Radius && Mathf.Abs(_live.Origin[2] - pos.z) < Radius;
            var data = ModDataManager.GetCurrentData();
            if (data?.AreaZones == null) return true;
            foreach (var z in data.AreaZones)
            {
                if (z?.CustomWorld != true || z.Origin == null || z.Origin.Length != 3) continue;
                if (Mathf.Abs(z.Origin[0] - pos.x) < Radius && Mathf.Abs(z.Origin[2] - pos.z) < Radius)
                    return false;
            }
            return true;
        }

        internal static AreaMapPackage Blank(string id=Starter,string name="Ocean Studio")
        {
            var map = new AreaMapPackage
            {
                Name = name, Id = id, CustomWorld = true, LocalStudio=true,
                Size = new float[] { 512, 512, 512 }, Pieces = new ModSaveData()
            };
            map.Pieces.Structures.Add(new StructureSaveEntry
            {
                UniqueId = "starter", DefinitionId = "free_floor", Mat=(int)Themes.MatKind.Grass,
                Position = new float[3], Rotation = new float[] { 0, 0, 0, 1 }, Scale = 1, SizeX = 24, SizeZ = 24
            });
            return map;
        }

        internal static void Place(AreaMapPackage map)
        {
            if(Starlight.Networking.Multiplayer.IsClient)throw new InvalidOperationException("El anfitrión coloca los portales.");
            if(MissionRegions.LockedBy(map.Id) is string task)
                throw new InvalidOperationException((Loc.Native("Completá primero  ","Complete first  "))+task);
            var player = ReadyPlayer();
            if (Current(player.Position)!=null) throw new InvalidOperationException("Return to the ranch before placing another portal.");
            var place = Ensure(map, player.Position, remember: true);
            Vector3 fwd = player.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 ranch = Ground(player.Position + fwd * 4.2f, player.Position);
            Vector3 world = Origin(place) - fwd * 7f;
            world.y = Origin(place).y;
            map.WorldSky = place.WorldSky; map.WorldNightSky = place.WorldNightSky;
            _previewOrigin=Origin(place);
            _previewSea=place.WorldSea;
            if(_sea!=null)LocateSea(_previewOrigin);
            PaintSea(_previewSea);
            WorldPortals.Bind(map, ranch, -fwd, world, fwd);
            StructureManager.RefreshRestore();
            if (RanchNavigation.Active) Starlight.Utils.MenuEUtil.GetMenu<RanchMenu>()?.Close();
            SceneBuilderManager.RequestSpawnRebuild();
            PlotsMenuUI.Notify(Loc.Native("Portal listo. Caminá hacia la ventana.","Portal ready. Walk into the window."));
        }

        internal static void Visit(AreaMapPackage map)
        {
            if (map == null) { Go(null); return; }
            Place(map);
        }

        internal static void Go(AreaMapPackage map, Vector3? exit = null)
        {
            var player = ReadyPlayer();
            if(map!=null && MissionRegions.LockedBy(map.Id) is string required){
                PlotsMenuUI.Notify((Loc.Native("Completá primero  ","Complete first  "))+required);return;
            }
            WorldPortals.Arm();
            if(map!=null&&Starlight.Networking.Multiplayer.IsClient&&!InWorld)Remember(player.Position);
            if (map == null)
            {
                Warp(player, exit ?? Home());
                return;
            }
            var place = ModDataManager.GetCurrentData()?.AreaZones?.FirstOrDefault(z => z.CustomWorld && z.PackageId == map.Id)
                ?? throw new InvalidOperationException("Place the world portal again.");
            Warp(player, exit ?? (WorldPortals.TryWorldExit(out var land) ? land : Origin(place) + Vector3.up * 1.2f));
        }

        internal static AreaMapPackage Capture(string name)
        {
            if (Starlight.Networking.Multiplayer.IsClient || Player == null || Current(Player.Position) is not { } world || world!=_live)
                throw new InvalidOperationException("Visit a world first.");
            var origin = Origin(world);
            var map = AreaMapService.Capture(new Bounds(origin, Vector3.one * 512), origin, name);
            if (!map.Pieces.Structures.Any(s => s.DefinitionId == "free_floor" && s.Position.All(v => Math.Abs(v) < 0.1f)))
                throw new InvalidOperationException("Restore the starting floor before export.");
            map.CustomWorld = true;
            map.Story=world.Story?.Snapshot()??new WorldStory();
            if(world.Published)map.Story.Validate(true);
            map.Districts=MapDistrict.Fresh(world.Districts);
            map.WorldSky = world.WorldSky; map.WorldNightSky = world.WorldNightSky;
            map.WorldSea = world.WorldSea;
            map.CloudTint=world.CloudTint; map.SunTint=world.SunTint; map.MoonTint=world.MoonTint;
            map.SunSize=world.SunSize; map.MoonSize=world.MoonSize; map.Weather=world.Weather?.Snapshot();
            if(map.Weather!=null || map.Story.Missions.Count>0)LargoBook.Capture(map);
            map.WorldOrigin = null;
            return map;
        }

        private static Controller ReadyPlayer()
        {
            if (!ModDataManager.HasLoadedSlot() || !CursorGuard.InGameplay || Player == null)
                throw new InvalidOperationException("Load a save first.");
            return Player;
        }

        private static AreaZoneSaveEntry Ensure(AreaMapPackage map, Vector3 start, bool remember)
        {
            var data = ModDataManager.GetCurrentData();
            if (!map.CustomWorld || map.Size.Any(n => n > 512.1f) ||
                !map.Pieces.Structures.Any(s => s.DefinitionId == "free_floor" && s.Position.All(v => Math.Abs(v) < 0.1f)) ||
                AreaMapService.BuildPositions(map.Pieces).Any(p => Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > 256.1f || Mathf.Abs(p.y) > 256.1f))
                throw new InvalidOperationException("Outside world bounds.");
            var place = data.AreaZones.FirstOrDefault(z => z.CustomWorld && z.PackageId == map.Id);
            if (place == null)
            {
                // Persist the host's choice. Existing packages keep their exact saved coordinates.
                float elevation=NativeWaterLevel+IslandHeight;
                for (int i = 0; i < 256; i++)
                {
                    int ring=0,index=i;
                    while(index>=12+ring*6){index-=12+ring*6;ring++;}
                    float angle=(index+ring*.5f)*Mathf.PI*2/(12+ring*6);
                    float radius=15360+8192*ring;
                    var center = new Vector3(Mathf.Round(Mathf.Cos(angle)*radius),elevation,Mathf.Round(Mathf.Sin(angle)*radius));
                    if (data.AreaZones.Any(z => {
                        if(z?.Origin?.Length!=3)return false;
                        float dx=z.Origin[0]-center.x,dz=z.Origin[2]-center.z;
                        float gap=7544+(z.Size?.Length==3?Mathf.Max(z.Size[0],z.Size[2])*.5f:0);
                        gap=Mathf.Max(7800,gap);
                        return dx*dx+dz*dz<gap*gap;
                    })) continue;
                    var request = AreaMapService.Review(map, center);
                    if (request.Existing.Count != 0) continue;
                    place = AreaMapService.Install(request, false);
                    break;
                }
            }
            if (place == null) throw new InvalidOperationException("No free world slot.");
            if(place.Published==map.LocalStudio)
                throw new InvalidOperationException("El identificador ya pertenece a otro mundo.");
            if(place.Published && place.Story==null){
                place.Story=WorldStory.From(map);
                place.EditionDescription=map.Description;
                ModDataManager.ForceSave();
            }
            if (remember) Remember(start);
            return place;
        }

        private static void Remember(Vector3 start)
        {
            _home = start;
            ModDataManager.GetCurrentData().WorldReturn = new[] { start.x, start.y, start.z };
        }

        private static Vector3 Home()
        {
            var saved = ModDataManager.GetCurrentData()?.WorldReturn;
            if (saved is { Length: 3 }) return new Vector3(saved[0], saved[1], saved[2]);
            if (_home.HasValue) return _home.Value;
            if (WorldPortals.TryRanchExit(out var exit)) return exit;
            throw new InvalidOperationException(Loc.Native("Todavia no hay un punto de vuelta. Pone un portal primero.","No return point yet. Place a portal first."));
        }

        private static Vector3 Ground(Vector3 at, Vector3 fallback)
        {
            if (Physics.Raycast(at + Vector3.up * 6f, Vector3.down, out var hit, 14f, ~0, QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.55f)
                return hit.point;
            return fallback;
        }

        private static void Queue(Vector3 target)
        {
            _slot = ModDataManager.CurrentSlotId;
            _destination = target;
            _deadline = Time.realtimeSinceStartup + 8;
            if (RanchNavigation.Active) Starlight.Utils.MenuEUtil.GetMenu<RanchMenu>()?.Close();
            _next = 0;
        }

        private static void Warp(Controller player, Vector3 target)
        {
            Vector3 land = Gadgets.PlayerSafety.SafeLanding(target, target + Vector3.up * 1.2f);
            Move(player, land);
            Queue(land);
            ApplyBubble(land);
        }

        private static void Move(Controller player, Vector3 pos)
        {
            try { player.StopAbilitiesForTeleport(); } catch { }
            player.Position = pos;
            player.transform.position = pos;
            try
            {
                var cached = player.CachedTransform;
                if (cached != null) cached.position = pos;
            }
            catch { }
            Physics.SyncTransforms();
        }

        private static void ApplyBubble(Vector3 player)
        {
            var next = Current(player);
            if (ReferenceEquals(next,_live)) return;
            if(next!=null && next.Id==_live?.Id){
                _live=next;WorldSky.Apply(ModEntry.GetMainCamera(),Sky);PaintSea(Sea);WorldPortals.UpdateSky(Sky);return;
            }
            starterRoot=null;starterRetry=0;
            _live = next;
            WorldMapLayer.Close();
            MapNodes.Reset();
            WorldMapLayer.WorldChanged(next);
            BoxSelection.Cancel();
            SceneSelection.Clear();
            Physics.SyncTransforms();
            Placement.GardenDriver.WorldChanged();
            SurfaceGrass.PortalChanged();
            ShowSea(InWorld);
            var cam = ModEntry.GetMainCamera();
            if (_live != null) { if(!StartupTrace.Warming)WorldSky.Apply(cam, Sky); PaintSea(Sea); }
            else WorldSky.Restore();
            StructureManager.RefreshRestore();
            PlacedCellStreamer.DropDisallowed(player);
            // A saved position can be on the opposite side of the island from its portal.
            PlacedCellStreamer.PreloadAround(player, _live != null ? 80f : 140f);
            SceneBuilderManager.BeginTerrainArrival(player);
        }

        private static GameObject starterRoot;
        private static float starterRetry;
        private static void EnsureIsland(float now)
        {
            if(starterRoot || now<starterRetry)return;
            starterRetry=now+1;
            var origin=Origin(_live);
            foreach(var s in ModDataManager.GetCurrentData().Structures){
                if(s?.DefinitionId!="free_floor" || s.SizeX<24 || s.SizeZ<24 || s.SizeX>240 || s.SizeZ>240 ||
                    (s.SizeX!=24 || s.SizeZ!=24) && (!_live.LocalStudio || s.UniqueId!="area_structure_"+_live.Id+"_1") ||
                    s.Position is not {Length:3} p || Math.Abs(p[0]-origin.x)>.1f ||
                    Math.Abs(p[1]-origin.y)>.1f || Math.Abs(p[2]-origin.z)>.1f ||
                    !StructureManager.TryGetPlacement(s.UniqueId,out _,out _,out _,out var root) || !root)continue;
                if(root.transform.Find("CRB.NativeIsland")){starterRoot=root;return;}
                var floor=root.GetComponentInChildren<MeshRenderer>(true);
                if(!floor)return;
                var info=SceneModelLibrary.FindExactModel("zoneConservatory","areaFieldsHillFlat03");
                if(info==null)return;
                var source=SceneModelLibrary.SourceFor(info,out _);
                if(!source)return;
                var filter=source.GetComponentInChildren<MeshFilter>(true);
                var mesh=filter?filter.sharedMesh:null;
                var renderer=filter?filter.GetComponent<MeshRenderer>():null;
                if(!mesh || !renderer || !renderer.sharedMaterial)return;
                var b=mesh.bounds;
                if(b.size.x<.1f||b.size.y<.1f||b.size.z<.1f)return;
                // The saved floor remains the editable anchor and safety collider.
                // Reuse the game's actual flat-topped hill mesh without cloning its scripts.
                var scale=new Vector3(s.SizeX*1.25f/b.size.x,5f/b.size.y,s.SizeZ*1.25f/b.size.z);
                var island=new GameObject("CRB.NativeIsland");
                try{
                    island.layer=floor.gameObject.layer;
                    island.transform.SetParent(root.transform,false);
                    island.transform.localScale=scale;
                    island.transform.localPosition=new Vector3(-b.center.x*scale.x,.30f-b.max.y*scale.y,-b.center.z*scale.z);
                    island.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var display=island.AddComponent<MeshRenderer>();
                    display.sharedMaterials=renderer.sharedMaterials;
                    if(!string.IsNullOrEmpty(s.Surface)||s.Tint?.Length>=3||s.Mat!=(int)Themes.MatKind.Grass)
                        display.sharedMaterial=floor.sharedMaterial;
                    island.AddComponent<MeshCollider>().sharedMesh=mesh;
                    floor.enabled=false;
                    starterRoot=root;
                    StructureManager.RefreshFloor(root);
                }catch{Object.Destroy(island);throw;}
                return;
            }
            starterRetry=now+5;
        }

        static string knockoutSlot;
        static float recoverySince;
        internal static void Knockout(){
            if(!ModDataManager.HasLoadedSlot() || PlayerPosition is not Vector3 p || Current(p)==null)return;
            knockoutSlot=ModDataManager.CurrentSlotId;
            _destination=null;
            recoverySince=0;
        }
        static bool Recover(Controller player,float now){
            if(knockoutSlot==null)return false;
            if(knockoutSlot!=ModDataManager.CurrentSlotId){knockoutSlot=null;return false;}
            WorldPortals.Arm();
            if(Time.timeScale<=0 || Il2Cpp.SceneContext.Instance?.GameModel?.expectingPush!=false){
                recoverySince=0;return true;
            }
            if(recoverySince==0)recoverySince=now;
            if(now-recoverySince<1)return true;
            var state=player.GetComponentInParent<Il2Cpp.PlayerState>()??Object.FindObjectOfType<Il2Cpp.PlayerState>();
            if(state==null || state.GetCurrHealth()<=0){recoverySince=now;return true;}
            knockoutSlot=null;
            if(Current(player.Position)==null){ApplyBubble(player.Position);return false;}
            if(!WorldPortals.TryRanchExit(out var home)){
                if(ModDataManager.GetCurrentData()?.WorldReturn is not {Length:3} r)return false;
                home=new Vector3(r[0],r[1],r[2]);
            }
            if(!float.IsFinite(home.sqrMagnitude) || Current(home)!=null)return false;
            PlacedCellStreamer.PreloadAround(home,140);
            Warp(player,home);
            return true;
        }

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (!ModDataManager.HasLoadedSlot() || !CursorGuard.InGameplay)
            {
                recoverySince=0;
                if(!ModDataManager.HasLoadedSlot())knockoutSlot=null;
                _destination = null;
                WorldSky.Restore();
                _home = null;
                if (_live != null || WorldPortals.Ready || _sea != null)
                {
                    _live = null;
                    WorldPortals.Clear();
                    if (_sea != null) Object.Destroy(_sea);
                }
                return;
            }
            if (_slot != ModDataManager.CurrentSlotId)
            {
                if (_slot != null)
                {
                    _destination = _home = null;
                    _live = null;
                    WorldSky.Restore();
                    WorldPortals.Clear();
                }
                _slot = ModDataManager.CurrentSlotId;
                _next = 0;
            }
            var player = Player;
            if (player == null) return;
            if(Recover(player,now))return;
            // Explicit rescue on cold load only. Never move a connected player or edit the save.
            if (StartupTrace.Warming && _destination==null && !Starlight.Networking.Multiplayer.IsActive &&
                !ModDataManager.IsGuest && Application.isFocused && InputHelper.GetKey(KeyCode.F8) &&
                Current(player.Position)!=null && ModDataManager.GetCurrentData()?.WorldReturn is {Length:3} point)
            {
                var home=new Vector3(point[0],point[1],point[2]);
                if(float.IsFinite(home.sqrMagnitude) && Current(home)==null &&
                   Physics.Raycast(home+Vector3.up*2,Vector3.down,out var floor,6f,Physics.DefaultRaycastLayers,
                       QueryTriggerInteraction.Ignore) && floor.normal.y>.55f)
                {
                    var landing=floor.point+Vector3.up*.3f;
                    Move(player,landing);
                    ApplyBubble(landing);
                    PlacedCellStreamer.PreloadAround(landing,140f);
                    StartupTrace.Milestone("F8 - regreso al rancho");
                    _next=0;
                    return;
                }
            }
            if (_destination is Vector3 dest)
            {
                if (Time.timeScale != 0f || now > _deadline)
                {
                    _destination = null;
                    Vector3 land = Gadgets.PlayerSafety.SafeLanding(dest, dest);
                    if ((player.Position-land).sqrMagnitude > .0025f) Move(player, land);
                    ApplyBubble(land);
                }
                return;
            }
            if (Time.timeScale == 0f){
                if(ChartStartup.Active && Plots.PlotData.Registered && !RanchNetwork.AwaitingInitialState &&
                    !Il2Cpp.SceneContext.Instance.GameModel.expectingPush && now>=_next){
                    _next=now+.25f;
                    ApplyBubble(player.Position);
                }
                return;
            }
            if(WorldPortals.Link is { } link && now>=_next){
                var destination=ModDataManager.GetCurrentData()?.AreaZones?.FirstOrDefault(z=>z?.CustomWorld==true&&z.PackageId==link.Id);
                if(destination==null)RemovePortal();
                else{
                    WorldPortals.UpdateSky(SkyAt(destination));
                    if(_previewSea!=destination.WorldSea){
                        _previewSea=destination.WorldSea;
                        if(!InWorld)PaintSea(_previewSea);
                    }
                }
            }
            if(MapNodes.Placing)WorldPortals.Arm();
            else WorldPortals.Tick(player.Position);
            if (now < _next) return;
            _next = now + 0.4f;
            ApplyBubble(player.Position);
            // Restore collision and world membership first, before creating an HDRP volume or ocean.
            if (StartupTrace.Warming) return;
            if (_live != null){
                WorldSky.Apply(ModEntry.GetMainCamera(), Sky);
                try{EnsureIsland(now);}catch(Exception ex){ModEntry.LogErrorOnce("OceanWorlds.Island",ex);}
            }
            if (_live == null && !WorldPortals.Ready)
            {
                if (_sea != null) Object.Destroy(_sea);
                return;
            }
            var waterOrigin=InWorld?Origin(_live):_previewOrigin;
            LocateSea(waterOrigin);
            if (_live != null && !SceneBuilderTool.IsFreeCamActive && player.Position.y < LevelFor(_live) - 2.4f && !_destination.HasValue)
            {
                // Let SR2 own the knockout, inventory rules and ranch respawn.
                var state=Object.FindObjectOfType<Il2Cpp.PlayerState>();
                var death=Object.FindObjectOfType<Il2Cpp.PlayerDeathHandler>();
                if(state!=null && state.GetCurrHealth()>0 && death!=null && death._killOnTrigger!=null)
                {
                    _next=now+2;
                    state.Damage(new Il2CppMonomiPark.SlimeRancher.Damage.Damage {
                        Amount=Math.Max(state.GetMaxHealth(),state.GetCurrHealth()),
                        DamageSource=death._killOnTrigger, SourceObject=_nativeCoverage?_nativeOcean.gameObject:_sea
                    });
                }
                return;
            }
            if (_nativeCoverage) return;
            if (_sea == null)
            {
                _sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
                _sea.name = "CRB.WorldOcean";
                _sea.GetComponent<Collider>().enabled = false;
                _sea.GetComponent<MeshFilter>().sharedMesh=SeaMesh();
                var renderer = _seaRenderer = _sea.GetComponent<Renderer>();
                ShowSea(InWorld);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var ocean=_nativeOcean?._oceanMaterialGroupLod0;
                var water=ocean?.instanceMaterial;
                if(water==null)water=Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null &&
                    (m.name.Contains("SlimeSea", StringComparison.OrdinalIgnoreCase) ||
                     m.name.Contains("WaterSurface", StringComparison.OrdinalIgnoreCase)));
                _water=water;
                if(water!=null)renderer.sharedMaterial=water;
                PaintSea(InWorld?Sea:_previewSea);
            }
            _sea.transform.position=new Vector3(waterOrigin.x,IslandWater(NativeWaterLevel,waterOrigin.y)-.05f,waterOrigin.z);
        }
    }
}
