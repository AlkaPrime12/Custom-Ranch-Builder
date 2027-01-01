using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Il2CppMonomiPark.SlimeRancher.VFX.Weather;

namespace SlimeCorralSpawn.SceneBuilder
{
    // One world grid for the whole build. The nearest solid surface owns the
    // sample, even where multiple models, rotated floors or zones overlap.
    internal static class SurfaceGrass
    {
        private const int Width = 16;
        private const float Radius = 58f;
        private static readonly Dictionary<(int X, int Z), Tile> Tiles = new();
        private static readonly List<(int X, int Z)> Retired = new();
        private static readonly Queue<Tile> Pending = new();
        private static readonly List<Tile> Work = new();
        private static readonly Stack<Tile> Pool = new();
        private static Tile _building;
        private static readonly Stack<Batch> FreeBatches = new();
        private static readonly List<(Vector3 Min,Vector3 Max)>[] exclusionsByRow = new List<(Vector3,Vector3)>[Width];
        private static float _refreshAt, _lastHeight;
        private const float Step = 1.16f;
        private static readonly Dictionary<int, Layer> Surfaces = new();
        private static readonly Dictionary<int, Layer> Layers = new();
        // Index floors and grass by cached renderer bounds. Walking only queries the
        // current tile. Oversized items use a single entry rather than thousands of buckets.
        private readonly record struct Patch(Vector3 Min,Vector3 Max,int X,int Z,int EndX,int EndZ);
        private static readonly Dictionary<PlacedSceneModel,Patch> Tufts = new();
        private static readonly Dictionary<(int,int),HashSet<PlacedSceneModel>> TuftCells=new();
        private static readonly HashSet<PlacedSceneModel> LargeTufts=new();
        private static Patch Coverage(Vector3 min,Vector3 max,float pad){
            static int Cell(float v)=>(int)Math.Floor(Math.Clamp(v,-1e6f,1e6f)/(Width*Step));
            return new Patch(min,max,Cell(min.x-pad),Cell(min.z-pad),Cell(max.x+pad),Cell(max.z+pad));
        }
        private static void IndexPatch<T>(T piece,Patch patch,bool add,
            Dictionary<(int,int),HashSet<T>> cells,HashSet<T> large){
            if((long)patch.EndX-patch.X>8 || (long)patch.EndZ-patch.Z>8){
                if(add)large.Add(piece);else large.Remove(piece);
                return;
            }
            for(int x=patch.X;x<=patch.EndX;x++)for(int z=patch.Z;z<=patch.EndZ;z++){
                if(add){
                    if(!cells.TryGetValue((x,z),out var set))cells[(x,z)]=set=new();
                    set.Add(piece);
                }else if(cells.TryGetValue((x,z),out var set) && set.Remove(piece) && set.Count==0)
                    cells.Remove((x,z));
            }
        }
        private static readonly Dictionary<PlacedSceneModel,Patch> Floors = new();
        private static readonly Dictionary<(int,int),HashSet<PlacedSceneModel>> FloorCells=new();
        private static readonly HashSet<PlacedSceneModel> LargeFloors=new();
        private static readonly HashSet<PlacedSceneModel> UnknownBounds = new();
        private static readonly Dictionary<int,Patch> Structures = new();
        private static readonly Dictionary<(int,int),HashSet<int>> StructureCells = new();
        private static readonly HashSet<int> LargeStructures = new();
        private static readonly uint[] rows = new uint[Width];
        private static readonly List<Bounds> Exclusions = new();
        private static readonly string[] Textures = { "_TopOverlay", "_TopTexture", "_TopDetailTexture", "_DetailMaskTexture" };
        private static readonly string[] Ramps = { "_TopRampLowerColor", "_TopRampUpperColor", "_TopRampUpperLower" };
        private static Vector3 _center;
        private static Mesh _mesh;
        private static Material _grass;
        private static float _nextScan, _nextLookup;
        private static Il2CppArrayBase<Il2Cpp.DecoInstanceManager> candidates;
        private static int candidateIndex;
        private static int _cursor;
        private static bool _hasFloors, _dirty;

        private sealed class Layer {
            internal Material Grass;
            internal Mesh Mesh;
            internal int Batches;
            internal bool Retired;
            internal void Retire(){
                Retired=true;
                if(Batches==0 && Grass)UnityEngine.Object.Destroy(Grass);
            }
        }
        // Published tiles keep the mesh/material pair they were built with until the
        // replacement is ready. Changing from the fallback to the meadow pass must not
        // blank every existing draw while new samples are still queued.
        private static void SwitchPass(Mesh mesh,Material shader){
            if(mesh==_mesh && shader==_grass)return;
            foreach(var layer in Layers.Values)layer.Retire();
            Layers.Clear();Surfaces.Clear();
            candidates=null;
            _mesh=mesh;_grass=shader;
            _dirty=true;_refreshAfter=0;
        }

        // Double-buffer a small patch at a time. Other patches remain visible while
        // the camera moves. Each draw is at most 256 matrices (Unity limit 1023).
        private sealed class Batch
        {
            internal int Count;
            internal readonly Il2CppStructArray<Matrix4x4> Matrices = new(Width * Width);
        }

        private sealed class Tile
        {
            internal int X, Z;
            internal List<Matrix4x4> Wet = new(), PendingWet = new();
            internal float Distance, LastBuilt;
            internal bool Ready, NeedsRefresh;
            internal Dictionary<Layer, Batch> Front = new(), Back = new();

            internal void Add(Layer layer, Matrix4x4 matrix)
            {
                if (!Back.TryGetValue(layer, out var batch))
                {
                    if (!FreeBatches.TryPop(out batch)) batch = new Batch();
                    Back.Add(layer, batch);
                    layer.Batches++;
                }
                batch.Matrices[batch.Count++] = matrix;
            }

            internal void Commit()
            {
                (Front, Back) = (Back, Front);
                (Wet, PendingWet) = (PendingWet, Wet);
                PendingWet.Clear();
                Release(Back);
                LastBuilt = Time.realtimeSinceStartup;
                Ready = true;
            }
        }

        private static void Release(Dictionary<Layer, Batch> data)
        {
            foreach (var pair in data)
            {
                if(--pair.Key.Batches==0 && pair.Key.Retired)pair.Key.Retire();
                var batch=pair.Value;
                batch.Count = 0;
                if(FreeBatches.Count<128)FreeBatches.Push(batch);
            }
            data.Clear();
        }

        // Invalidate only the cells touched by a move, paint or streamed instance.
        // Keep their published batches visible until the new samples are ready.
        private static bool localChanges;
        private static float localDue;
        internal static bool NearGrid(int x,int z,int endX,int endZ,int cx,int cz) =>
            x<=cx+6 && endX>=cx-6 && z<=cz+6 && endZ>=cz-6;

        private static void Invalidate(Patch patch)
        {
            const float side=Width*Step;
            int cx=(int)Math.Floor(_center.x/side), cz=(int)Math.Floor(_center.z/side);
            if (!NearGrid(patch.X,patch.Z,patch.EndX,patch.EndZ,cx,cz)) return;
            if (!localChanges) localDue=Time.realtimeSinceStartup+.25f;
            localChanges=true;
            for (int x=Math.Max(cx-6,patch.X); x<=Math.Min(cx+6,patch.EndX); x++)
                for (int z=Math.Max(cz-6,patch.Z); z<=Math.Min(cz+6,patch.EndZ); z++)
                    if (Tiles.TryGetValue((x,z),out var tile)) tile.NeedsRefresh=true;
        }

        internal static void FinishChanged(PlacedSceneModel piece)
        {
            bool tracked = Floors.TryGetValue(piece, out var patch);
            bool unknown = UnknownBounds.Contains(piece);
            if (piece.LiveInstanceId != 0 && (tracked || unknown) != Eligible(piece)) Track(piece, true);
            else if (tracked) Invalidate(patch);
            else if (unknown) FloorAdded();
        }

        internal static void Track(PlacedSceneModel piece, bool attached)
        {
            if (piece.Key == null) return;
            Placement.GrassHider.Track(piece,attached);
            if(UnknownBounds.Remove(piece))FloorAdded();
            if(Floors.Remove(piece,out var floor)){
                IndexPatch(piece,floor,false,FloorCells,LargeFloors);
                Invalidate(floor);
            }
            if(Tufts.Remove(piece,out var old)){
                IndexPatch(piece,old,false,TuftCells,LargeTufts);
                Invalidate(old);
            }
            if (attached && piece.WalkableTerrain == true && Eligible(piece))
            {
                if (PlacedSceneRenderBudget.TryBounds(piece.LiveInstanceId, out var bounds)){
                    var patch=Coverage(bounds.min,bounds.max,1f);
                    Floors[piece]=patch;
                    IndexPatch(piece,patch,true,FloorCells,LargeFloors);
                    _hasFloors=true;
                    Invalidate(patch);
                }else { UnknownBounds.Add(piece); FloorAdded(); }
                return;
            }
            if (attached && piece.Key.Contains("Grass", StringComparison.OrdinalIgnoreCase))
            {
                if(PlacedSceneRenderBudget.TryBounds(piece.LiveInstanceId,out var b)){
                    b.Expand(new Vector3(.45f,1f,.45f));
                    var patch=Coverage(b.min,b.max,.5f);
                    Tufts[piece]=patch;
                    IndexPatch(piece,patch,true,TuftCells,LargeTufts);
                    Invalidate(patch);
                }
            }
        }

        private static float _refreshAfter;
        internal static void PortalChanged()
        {
            Pending.Clear();Work.Clear();Surfaces.Clear();
            _building=null;_cursor=0;
            foreach(var tile in Tiles.Values){
                Release(tile.Front);Release(tile.Back);
                tile.PendingWet.Clear();tile.Wet.Clear();tile.Ready=false;
                Pool.Push(tile);
            }
            Tiles.Clear();
            candidates=null;
            _nextLookup=_nextScan=_refreshAfter=0;
            localChanges=false;
            _hasFloors=_dirty=true;
        }
        internal static void FloorAdded()
        {
            _hasFloors = _dirty = true;
            _refreshAfter = Time.realtimeSinceStartup + .4f;
        }
        internal static void AddStructure(int id,GameObject root)
        {
            Bounds? bounds=null;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer) continue;
                if (bounds is {} combined) { combined.Encapsulate(renderer.bounds); bounds=combined; }
                else bounds=renderer.bounds;
            }
            if (bounds is not {} b) return;
            var patch=Coverage(b.min,b.max,1f);
            Structures[id]=patch;
            IndexPatch(id,patch,true,StructureCells,LargeStructures);
            _hasFloors=true;
            Invalidate(patch);
        }

        internal static void RemoveStructure(int id)
        {
            if (!Structures.Remove(id,out var patch)) return;
            IndexPatch(id,patch,false,StructureCells,LargeStructures);
            Invalidate(patch);
        }

        internal static void ClearStructures()
        {
            if (Structures.Count==0) return;
            Structures.Clear(); StructureCells.Clear(); LargeStructures.Clear();
            FloorAdded();
        }

        private static bool MayCover(int x, int z, float height)
        {
            if (UnknownBounds.Count != 0) return true;
            if (StructureCells.TryGetValue((x,z),out var structures))
                foreach (int id in structures)
                {
                    var b=Structures[id];
                    if(b.Max.y>=height-70f && b.Min.y<=height+25f)return true;
                }
            const float side = Width * Step;
            float left = x * side - 1f, back = z * side - 1f;
            foreach (int id in LargeStructures)
            {
                var b=Structures[id];
                if (b.Max.x>=left && b.Min.x<=left+side+2f && b.Max.z>=back && b.Min.z<=back+side+2f &&
                    b.Max.y>=height-70f && b.Min.y<=height+25f) return true;
            }
            if(FloorCells.TryGetValue((x,z),out var near))
                foreach(var piece in near){
                    var b=Floors[piece];
                    if(b.Max.y>=height-70f && b.Min.y<=height+25f)return true;
                }
            foreach (var piece in LargeFloors){
                var b=Floors[piece];
                if (b.Max.x >= left && b.Min.x <= left + side + 2f &&
                    b.Max.z >= back && b.Min.z <= back + side + 2f &&
                    b.Max.y >= height - 70f && b.Min.y <= height + 25f) return true;
            }
            return false;
        }

        private static bool Eligible(PlacedSceneModel piece)
        {
            string key = piece.Key;
            if (string.IsNullOrEmpty(key) || key.Contains("water", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("snow", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("lava", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("magma", StringComparison.OrdinalIgnoreCase)) return false;
            if(CustomSlimes.WorldChart.Sandy(CustomSlimes.WorldChart.SandKind(key.ToLowerInvariant())))return false;
            if (IsHill(key)||GrassName(key)||GrassName(piece.Finish)) return true;
            return SceneModelLibrary.Classify(key) is "Suelos" or "Montanas" or "Acantilados";
        }

        internal static bool GrassName(string name) => !string.IsNullOrEmpty(name) &&
            (name.Contains("grass",StringComparison.OrdinalIgnoreCase) ||
             name.Contains("meadow",StringComparison.OrdinalIgnoreCase) ||
             name.Contains("turf",StringComparison.OrdinalIgnoreCase) ||
             name.Contains("moss",StringComparison.OrdinalIgnoreCase)) &&
            !name.Contains("tuft",StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("cluster",StringComparison.OrdinalIgnoreCase);

        private static bool IsHill(string key) =>
            key.StartsWith("cliffBase",StringComparison.OrdinalIgnoreCase) ||
            key.Contains("hill", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("flat", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("mountain", StringComparison.OrdinalIgnoreCase);

        // Vanilla grass is drawn by DecoInstanceManager in a separate scene
        // branch. Borrow its small grass pass and wind / pushdown shader only.
        // No decorative prefab, flowers, saved geometry or per-blade objects.
        private static bool Prepare(float now)
        {
            if (_mesh != null && _grass != null && _mesh!=blades) return true;
            if (now < _nextLookup) return _mesh!=null && _grass!=null;
            if (candidates == null)
            {
                candidates = Resources.FindObjectsOfTypeAll<Il2Cpp.DecoInstanceManager>();
                candidateIndex = 0;
            }
            int stop = Math.Min(candidateIndex + 6, candidates.Length);
            while (candidateIndex < stop)
                if (UsePass(candidates[candidateIndex++])) { candidates = null; return true; }
            if (candidateIndex < candidates.Length) return _mesh != null && _grass != null;
            candidates = null;
            _nextLookup = now + 15f;
            NativeSceneLoader.RequestGrassPass();
            if(!CustomSlimes.OceanWorlds.InWorld)return false;
            var grass=Placement.PlacementManager.GetSharedMaterial(Themes.MatKind.Grass);
            if(!grass)return false;
            if(blades==null)blades=MakeBlades();
            SwitchPass(blades,grass);
            return true;
        }

        // Double-sided tufts use the same batches and exclusions until the native meadow pass loads.
        static Mesh blades;
        static Mesh MakeBlades(){
            var v=new List<Vector3>();
            var uv=new List<Vector2>();
            var triangles=new List<int>();
            for(int i=0;i<28;i++){
                float angle=i*2.39996f;
                var dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                var origin=dir*(.075f*Mathf.Sqrt(i));
                var side=new Vector3(-dir.z,0,dir.x)*(.022f+.005f*(i%4));
                var tip=origin+dir*.092f+Vector3.up*(.18f+.033f*(i%5));
                for(int sign=-1;sign<=1;sign+=2){
                    int start=v.Count;
                    v.Add(origin-side*sign);v.Add(origin+side*sign);v.Add(tip);
                    uv.Add(new(0,0));uv.Add(new(1,0));uv.Add(new(.5f,1));
                    triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
                }
            }
            var mesh=new Mesh{name="CRB.StudioGrass"};
            mesh.vertices=v.ToArray();mesh.uv=uv.ToArray();mesh.triangles=triangles.ToArray();
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            return mesh;
        }
        internal static void Observe(Transform root)
        {
            if (root == null || (_mesh != null && _mesh!=blades && _grass != null)) return;
            foreach (var manager in root.GetComponentsInChildren<Il2Cpp.DecoInstanceManager>(true))
                if (UsePass(manager)) return;
        }

        private static bool UsePass(Il2Cpp.DecoInstanceManager manager)
        {
            if (manager == null) return false;
            var mesh = manager.decoMesh;
            if (mesh == null || !mesh.name.StartsWith("mesh_grassFields", StringComparison.OrdinalIgnoreCase)) return false;
            var mat = manager.decoMaterial;
            if (mat == null || !mat.HasProperty("_GrassPushdownStrength") || !mat.HasProperty("_TopOverlay")) return false;
            SwitchPass(mesh,mat);
            return true;
        }

        private static Layer Gradient(Material floor)
        {
            int key = floor != null ? floor.GetInstanceID() : 0;
            if (Layers.TryGetValue(key, out var layer) && layer.Grass!=null) return layer;
            if (floor != null && (!floor.HasProperty("_TopOverlay") || floor.GetTexture("_TopOverlay") == null))
                return null;
            var material = new Material(_grass) { enableInstancing = true };
            if (floor != null)
            {
                // The top overlay is a world-space gradient. Preserve its UV scale
                // and offset as well as the floor's ramp, including custom variants.
                foreach (string name in Textures)
                {
                    if (!floor.HasProperty(name) || !material.HasProperty(name)) continue;
                    var texture = floor.GetTexture(name);
                    if (texture == null) continue;
                    material.SetTexture(name, texture);
                    material.SetTextureScale(name, floor.GetTextureScale(name));
                    material.SetTextureOffset(name, floor.GetTextureOffset(name));
                }
                foreach (string name in Ramps)
                    if (floor.HasProperty(name) && material.HasProperty(name)) material.SetVector(name, floor.GetVector(name));
                foreach (string name in new[] { "_TopperRamp", "_TopOverlayDetailMask", "_EnableVertexColorMasking" })
                    if (floor.HasProperty(name) && material.HasProperty(name)) material.SetFloat(name, floor.GetFloat(name));
            }
            else if (_mesh != blades)
            {
                // An unpainted floor has no overlay to replace the donor biome's
                // blue grass. Retint only the cloned pass, keeping ramp intensity.
                foreach (var name in Ramps)
                {
                    if (name == "_TopRampUpperLower" || !material.HasProperty(name)) continue;
                    var c = material.GetVector(name);
                    if (c.z <= c.y && c.y > c.x) continue;
                    float luma = .2126f*c.x + .7152f*c.y + .0722f*c.z;
                    if (!(luma > 0f)) continue;
                    material.SetVector(name, new Vector4(.52f*luma, 1.19f*luma, .53f*luma, c.w));
                }
            }
            return Layers[key] = new Layer { Grass = material, Mesh = _mesh };
        }

        private static Layer SurfaceMaterial(MeshRenderer renderer)
        {
            if (renderer == null) return null;
            var first = renderer.sharedMaterial;
            if (first != null && Gradient(first) is Layer layer) return layer;
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material != first && Gradient(material) is Layer other) return other;
            return null;
        }

        private static Layer Floor(in RaycastHit hit)
        {
            int id = hit.colliderInstanceID;
            if (Surfaces.TryGetValue(id, out var layer)) return layer;
            var collider = hit.collider;
            if (collider == null) return null;
            for (var t = collider.transform; t != null; t = t.parent)
            {
                var go = t.gameObject;
                var piece = PlacedSceneRenderBudget.FindByRoot(go);
                if (piece != null)
                {
                    if (!Eligible(piece)) break;
                    layer = SurfaceMaterial(collider.GetComponent<MeshRenderer>());
                    if (layer == null)
                        foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true))
                            if ((layer = SurfaceMaterial(renderer)) != null) break;
                    // Several HillFlat LODs bake the ground colour and expose no overlay.
                    if (layer == null && (IsHill(piece.Key)||GrassName(piece.Key)||GrassName(piece.Finish)||
                        SceneModelLibrary.Classify(piece.Key)=="Suelos" && !piece.Key.Contains("sand",StringComparison.OrdinalIgnoreCase)))
                        layer = Gradient(null);
                    break;
                }
                if (Structures.ContainsKey(go.GetInstanceID()))
                {
                    layer=SurfaceMaterial(collider.GetComponent<MeshRenderer>())??Gradient(null);
                    break;
                }
            }
            return Surfaces[id] = layer;
        }

        private static readonly List<int> UnusedLayers=new();
        private static void RetireUnusedLayers(){
            UnusedLayers.Clear();
            foreach(var item in Layers)if(item.Value.Batches==0)UnusedLayers.Add(item.Key);
            foreach(int id in UnusedLayers){
                Layers[id].Retire();
                Layers.Remove(id);
            }
        }

        private static void Begin(Vector3 eye)
        {
            _center = new Vector3(Mathf.Round(eye.x / Step) * Step, eye.y, Mathf.Round(eye.z / Step) * Step);
            Surfaces.Clear();
            RetireUnusedLayers();
            Exclusions.Clear();
            foreach (var plot in Plots.PlotData.AllPlots())
            {
                if (plot == null) continue;
                float plotSide = Mathf.Max(1f, Mathf.Max(plot.Scale.x, plot.Scale.z)) + .8f;
                float reach=Radius+Width*Step+plotSide*.5f;
                if (Math.Abs(plot.Position.x-eye.x)>reach || Math.Abs(plot.Position.z-eye.z)>reach || !plot.LinkedObject)continue;
                Exclusions.Add(new Bounds(plot.Position, new Vector3(plotSide, 5f, plotSide)));
            }
            bool refresh = _dirty || Math.Abs(eye.y - _lastHeight) > 7f;
            if (refresh) _lastHeight = eye.y;
            _nextScan = Time.realtimeSinceStartup + 15f;
            _dirty = localChanges = false;
            const float side = Width * Step;
            int x0 = Mathf.FloorToInt(eye.x / side), z0 = Mathf.FloorToInt(eye.z / side);
            Pending.Clear();
            Retired.Clear();
            foreach (var pair in Tiles)
            {
                float dx = (pair.Key.X + .5f) * side - eye.x, dz = (pair.Key.Z + .5f) * side - eye.z;
                pair.Value.Distance=dx*dx+dz*dz;
                if (dx * dx + dz * dz > (Radius + 2*side) * (Radius + 2*side)) Retired.Add(pair.Key);
            }
            foreach (var key in Retired)
            {
                var old = Tiles[key];
                old.Ready = false;
                old.Wet.Clear();old.PendingWet.Clear();
                Release(old.Front);
                Release(old.Back);
                Tiles.Remove(key);
                Pool.Push(old);
            }
            var work = Work;
            work.Clear();
            for (int x = x0 - 4; x <= x0 + 4; x++)
                for (int z = z0 - 4; z <= z0 + 4; z++)
                {
                    float dx = (x + .5f) * side - eye.x, dz = (z + .5f) * side - eye.z;
                    float distance = dx * dx + dz * dz;
                    if (distance > Radius * Radius) continue;
                    if (!refresh && Tiles.TryGetValue((x,z),out var ready) && ready.Ready && !ready.NeedsRefresh)continue;
                    if (!MayCover(x, z, eye.y))
                    {
                        if (Tiles.Remove((x, z), out var empty))
                        {
                            empty.Wet.Clear();empty.PendingWet.Clear();
                            Release(empty.Front);
                            Release(empty.Back);
                            empty.Ready = false;
                            Pool.Push(empty);
                        }
                        continue;
                    }
                    if (!Tiles.TryGetValue((x, z), out var tile))
                    {
                        if (!Pool.TryPop(out tile)) tile = new Tile();
                        tile.X = x;
                        tile.Z = z;
                        Tiles.Add((x, z), tile);
                    }
                    tile.Distance = distance;
                    if (refresh || tile.NeedsRefresh) tile.Ready = false;
                    tile.NeedsRefresh=false;
                    if (!tile.Ready) work.Add(tile);
                }
            work.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var tile in work) Pending.Enqueue(tile);
        }

        // Give new tiles priority. Refresh settled grass progressively instead of
        // resampling the entire 58 m disk in a burst every six seconds.
        private static void RefreshOne(float now)
        {
            _refreshAt = now + 1.2f;
            Tile oldest = null;
            foreach (var tile in Tiles.Values)
                if (tile.Ready && tile.Distance <= Radius * Radius && now - tile.LastBuilt >= 20f &&
                    (oldest == null || tile.LastBuilt < oldest.LastBuilt)) oldest = tile;
            if (oldest != null) Pending.Enqueue(oldest);
        }

        // Each bit represents one possible sample. Include jitter and a small seam margin.
        internal static uint SampleMask(float min,float max)
        {
            if (!(min<=max) || max<-.2f || min>(Width-1)*Step+.2f) return 0;
            int first=(int)MathF.Ceiling(Math.Max(0,min-.2f)/Step);
            int last=Math.Min(Width-1,(int)MathF.Floor(Math.Min(Width*Step,max+.2f)/Step));
            return first>last ? 0 : ((1u<<(last-first+1))-1u)<<first;
        }

        private static void Cover(Patch patch,float x,float z)
        {
            if(patch.Max.y<_center.y-70f || patch.Min.y>_center.y+25f)return;
            uint mask=SampleMask(patch.Min.x-x,patch.Max.x-x);
            if(mask==0)return;
            uint lines=SampleMask(patch.Min.z-z,patch.Max.z-z);
            while (lines!=0)
            {
                rows[System.Numerics.BitOperations.TrailingZeroCount(lines)] |= mask;
                lines &= lines-1;
            }
        }

        private static void PrepareTile()
        {
            foreach (var row in exclusionsByRow) row?.Clear();
            float side = Width * Step;
            float x = _building.X * side, z = _building.Z * side;
            if(UnknownBounds.Count!=0) Array.Fill(rows,0xffffu);
            else
            {
                Array.Clear(rows);
                var key=(_building.X,_building.Z);
                if(FloorCells.TryGetValue(key,out var floors))
                    foreach(var piece in floors) Cover(Floors[piece],x,z);
                foreach(var piece in LargeFloors) Cover(Floors[piece],x,z);
                if(StructureCells.TryGetValue(key,out var structures))
                    foreach(int id in structures) Cover(Structures[id],x,z);
                foreach(int id in LargeStructures) Cover(Structures[id],x,z);
            }
            bool any = false;
            foreach (uint row in rows) if (row != 0) { any = true; break; }
            if (!any) return;
            void ExcludeBox(Vector3 min,Vector3 max)
            {
                uint lines=SampleMask(min.z-z,max.z-z);
                while(lines!=0)
                {
                    int row=System.Numerics.BitOperations.TrailingZeroCount(lines);
                    if(rows[row]!=0)(exclusionsByRow[row]??=new()).Add((min,max));
                    lines &= lines-1;
                }
            }
            foreach (var box in Exclusions)
            {
                var min = box.min;
                var max = box.max;
                if (max.x >= x - .1f && min.x <= x + side && max.z >= z - .1f && min.z <= z + side)
                    ExcludeBox(min,max);
            }
            void Exclude(HashSet<PlacedSceneModel> set){
                foreach(var piece in set){
                    var patch=Tufts[piece];
                    if(patch.Max.x>=x-.5f && patch.Min.x<=x+side+.5f && patch.Max.z>=z-.5f && patch.Min.z<=z+side+.5f)
                        ExcludeBox(patch.Min,patch.Max);
                }
            }
            if(TuftCells.TryGetValue((_building.X,_building.Z),out var nearby))Exclude(nearby);
            if(LargeTufts.Count!=0)Exclude(LargeTufts);
        }

        // Reuse the exposed grass hits, including their roof, plot and slope tests.
        // Only the game's wetness and rain dressing shader control when a puddle is visible.
        private static class RainDressing
        {
            const int Limit=40;
            static WeatherSetDressing source;
            static readonly List<WeatherSetDressing> pool=new();
            static readonly List<Matrix4x4> nearby=new();
            static GameObject root;
            static float next,lookup;
            static int cursor;
            internal static void Hide(){
                if(root!=null && root.activeSelf)root.SetActive(false);
                nearby.Clear();cursor=0;
            }
            internal static void Reset(){
                CustomSlimes.RainEffects.Reset();
                if(root!=null)UnityEngine.Object.Destroy(root);
                root=null;source=null;pool.Clear();nearby.Clear();
                next=lookup=0;cursor=0;
            }
            static bool FindSource(float now){
                if(source!=null)return true;
                if(now<lookup)return false;
                lookup=now+15;
                foreach(var d in Resources.FindObjectsOfTypeAll<WeatherSetDressing>()){
                    if(d==null||!d.name.StartsWith("Weather_Rain_Puddle_",StringComparison.Ordinal)||
                       d.transform.childCount!=0||d.weatherIntensityFloat==null)continue;
                    var mat=d.GetComponent<MeshRenderer>()?.sharedMaterial;
                    if(mat==null||mat.shader==null||mat.shader.name is not ("NewRainPuddle" or "Shader Graphs/RainWeatherPuddleSG"))continue;
                    if(d.GetComponent<MeshFilter>()?.sharedMesh==null||d.GetComponents<Component>().Length!=4)continue;
                    source=d;return true;
                }
                return false;
            }
            // Keep the exact WeatherSetDressing component, its scripted float, mesh and material.
            // A bounded pool avoids instantiating thousands of weather objects per expansion.
            static float DistanceToEye(Matrix4x4 m,Vector3 eye){
                float x=m.m03-eye.x,y=m.m13-eye.y,z=m.m23-eye.z;
                return x*x+y*y+z*z;
            }
            internal static void Draw(Camera camera,Dictionary<(int X,int Z),Tile>.ValueCollection tiles,float now){
                if(NativeSceneLoader.HeavyFrame)return;
                if(now>=next && (cursor>=Math.Min(nearby.Count,Limit)||root==null||source==null)){
                    int id=RainVFXControl.globalWetnessIntensityID;
                    next=now+.45f;
                    if(id==0||Shader.GetGlobalFloat(id)<=.001f){
                        if(root!=null&&root.activeSelf)root.SetActive(false);
                        nearby.Clear();cursor=0;return;
                    }
                    if(!FindSource(now))return;
                    nearby.Clear();
                    var eye=camera.transform.position;
                    foreach(var tile in tiles)foreach(var m in tile.Wet){
                        if(DistanceToEye(m,eye)<26*26)nearby.Add(m);
                    }
                    nearby.Sort((a,b)=>DistanceToEye(a,eye).CompareTo(DistanceToEye(b,eye)));
                    if(root==null){root=new GameObject("CRB.Rain");pool.Clear();}
                    root.SetActive(true);
                    CustomSlimes.RainEffects.Survey(nearby,root.transform);
                    cursor=0;
                }
                if(root==null||!root.activeSelf||source==null)return;
                CustomSlimes.RainEffects.Flow(camera);
                int count=Math.Min(nearby.Count,Limit);
                for(int n=0;cursor<Math.Max(count,pool.Count)&&n<5;n++,cursor++){
                    int i=cursor;
                    if(i>=count){if(pool[i]!=null)pool[i].gameObject.SetActive(false);continue;}
                    var m=nearby[i];
                    var pos=(Vector3)m.GetColumn(3);
                    // Keep a decal off overhangs, removed surfaces and holes while grass tiles refresh.
                    if(!Physics.Raycast(pos+Vector3.up*24,Vector3.down,out var hit,24.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||
                       Mathf.Abs(hit.point.y-pos.y)>.08f||Floor(hit)==null){
                        if(i<pool.Count&&pool[i]!=null)pool[i].gameObject.SetActive(false);
                        continue;
                    }
                    while(pool.Count<i)pool.Add(null);
                    bool create=i>=pool.Count||pool[i]==null;
                    var d=create?UnityEngine.Object.Instantiate(source,pos,m.rotation*Quaternion.Euler(90,0,0),root.transform):pool[i];
                    if(i==pool.Count)pool.Add(d);else pool[i]=d;
                    if(create){
                        d.name="CRB.RainPatch";
                        d.maskByWeatherType=false; // Exposure already tested, including plots outside the vanilla SDF.
                        d.masked=false;
                    }
                    d.transform.SetPositionAndRotation(pos,m.rotation*Quaternion.Euler(90,0,0));
                    d.transform.localScale=m.lossyScale;
                    if(!d.gameObject.activeSelf)d.gameObject.SetActive(true);
                    CustomSlimes.WeatherColors.Dressing(d);
                    d.UpdateIntensity(d.weatherIntensityFloat.Value);
                    if(create){cursor++;break;}
                }
            }
        }

        private static void Sample(int cell)
        {
            int x = _building.X * Width + cell % Width, z = _building.Z * Width + cell / Width;
            var point = new Vector3(x * Step, _center.y + 24f, z * Step);
            uint seed = unchecked((uint)(x * 73856093 ^ z * 19349663));
            seed ^= seed >> 13;
            point.x += ((seed & 255) / 255f - .5f) * .18f;
            point.z += (((seed >> 8) & 255) / 255f - .5f) * .18f;
            if (!Physics.Raycast(point, Vector3.down, out var hit, 91f, Physics.DefaultRaycastLayers,
                                 QueryTriggerInteraction.Ignore) || hit.normal.y < .70f) return;
            var contact=hit.point;
            if(exclusionsByRow[cell/Width] is {} exclusions)
                foreach(var box in exclusions)
                    if(contact.x>=box.Min.x && contact.x<=box.Max.x && contact.z>=box.Min.z && contact.z<=box.Max.z &&
                       contact.y>=box.Min.y && contact.y<=box.Max.y)return;
            var layer = Floor(hit); // Resolve a Unity collider only on the first hit per scan.
            if (layer == null) return;
            var rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) *
                           Quaternion.AngleAxis((seed >> 16) % 360, Vector3.up);
            if (hit.normal.y>.975f && seed%11==0 && _building.PendingWet.Count<24)
                _building.PendingWet.Add(Matrix4x4.TRS(hit.point+hit.normal*.014f,rotation,Vector3.one*(1.35f+(seed%101)*.009f)));
            float size = .75f + ((seed >> 12) & 63) * .003f;
            _building.Add(layer, Matrix4x4.TRS(hit.point - hit.normal * .025f, rotation, Vector3.one * size));
        }

        internal static void Tick()
        {
            if (!_hasFloors) return;
            var camera = ModEntry.GetMainCamera();
            if (camera == null) return;
            float now = Time.realtimeSinceStartup;
            var eye = camera.transform.position;
            if (SceneBuilderManager.PrioritizingFloors) return;
            bool busy=NativeSceneLoader.HeavyFrame && Time.frameCount%4!=0;
            bool light = Time.unscaledDeltaTime > .024f;
            float movement = (eye - _center).sqrMagnitude;
            bool refreshDue = ((_dirty && now >= _refreshAfter) || (localChanges && now >= localDue)) && (!light || Pending.Count == 0);
            if (!busy && _building == null && (refreshDue || movement > 8f * 8f || (now >= _nextScan && Pending.Count == 0)))
                Begin(eye);
            if (!busy && _building == null && Pending.Count == 0 && now >= _refreshAt) RefreshOne(now);
            if (Tiles.Count==0) { RainDressing.Hide(); return; }
            if (busy || !Prepare(now)) return;
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / (light ? 7000 : 3500);
            for (int n = 0; n < 160 && System.Diagnostics.Stopwatch.GetTimestamp() < deadline; n++)
            {
                if (_building == null)
                {
                    if (!Pending.TryDequeue(out _building)) break;
                    PrepareTile();
                }
                // Skip empty rows and holes without issuing physics queries.
                int row=_cursor/Width;
                uint bits=rows[row] & (uint.MaxValue<<(_cursor%Width));
                if (bits==0) _cursor=(row+1)*Width;
                else
                {
                    _cursor=row*Width+System.Numerics.BitOperations.TrailingZeroCount(bits);
                    Sample(_cursor++);
                }
                if (_cursor < Width * Width) continue;
                _building.Commit();
                _building = null;
                _cursor = 0;
                if (refreshDue || movement > 64f) break;
            }
            try{RainDressing.Draw(camera,Tiles.Values,now);}
            catch(Exception ex){ModEntry.LogErrorOnce("Rain.Puddle",ex);}
        }

        // Draw calls last one frame. Keep submitting finished batches while F5 pauses simulation.
        internal static void Draw(){
            if(Tiles.Count==0)return;
            var camera=ModEntry.GetMainCamera();
            if(!camera)return;
            foreach (var tile in Tiles.Values)
                if(tile.Distance<=(Radius+Step*Width)*(Radius+Step*Width))foreach (var item in tile.Front)
                    if (item.Value.Count > 0 && item.Key.Grass && item.Key.Mesh)
                        Graphics.DrawMeshInstanced(item.Key.Mesh, 0, item.Key.Grass, item.Value.Matrices, item.Value.Count, null,
                            ShadowCastingMode.Off, true, 0, camera, LightProbeUsage.Off, null);
        }

        internal static void Reset()
        {
            foreach(var tile in Tiles.Values){Release(tile.Front);Release(tile.Back);}
            foreach(var layer in Layers.Values)layer.Retire();
            Layers.Clear();
            RainDressing.Reset();
            Tiles.Clear(); Pool.Clear(); Pending.Clear(); Retired.Clear(); Work.Clear();
            _building = null;
            if(blades!=null)UnityEngine.Object.Destroy(blades);
            candidates=null;
            blades=null;
            _mesh = null;
            _grass = null;
            _cursor = 0;
            _nextScan = _nextLookup = _refreshAt = _refreshAfter = _lastHeight = 0;
            FreeBatches.Clear(); Array.Clear(exclusionsByRow);
            _hasFloors = _dirty = localChanges = false;
            Tufts.Clear();TuftCells.Clear();LargeTufts.Clear();
            Floors.Clear();FloorCells.Clear();LargeFloors.Clear();
            UnknownBounds.Clear();
            Structures.Clear();StructureCells.Clear();LargeStructures.Clear();
            Surfaces.Clear();
            Exclusions.Clear();
        }
    }
}
