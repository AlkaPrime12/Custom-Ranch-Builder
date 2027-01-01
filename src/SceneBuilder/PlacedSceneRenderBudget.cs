using System;
using System.Collections.Generic;
using SlimeCorralSpawn.Placement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Un índice de instancias residentes: caja reutilizada por encaje, selección y nivel de detalle.</summary>
    internal static class PlacedSceneRenderBudget
    {
        private sealed class Resident
        {
            public PlacedSceneModel Model;
            public GameObject Root;
            public int Index;
            public bool HasBounds;
            public Bounds Bounds, Measured;
            public bool Resizing;
            public Vector3 MeasuredPosition;
            public Quaternion MeasuredRotation;
            public void RememberBounds(){
                Resizing=false;
                Measured=Bounds;
                MeasuredPosition=Model.Position;
                MeasuredRotation=Model.Rotation;
            }
            public Vector3 Min, Max;
            public Renderer[] Renderers;
            public ShadowCastingMode[] Shadows;
            public float ShadowDistance;
            public float DetailDistance;
            public bool ShadowsOff;
            public bool Hidden;
            public bool StreamHidden, Solid;
            public InstanceKey? Location;
            public List<Renderer> Suppressed;
            public (string,float,float)? Plane;
            public float Lift;
        }

        // Resolve coplanar floors in saved ID order, independent of client spawn order.
        static readonly Dictionary<(string,float,float),List<Resident>> planes=new();
        static bool Overlaps(Resident a,Resident b)=>
            a.Min.x<b.Max.x && a.Max.x>b.Min.x && a.Min.z<b.Max.z && a.Max.z>b.Min.z &&
            a.Min.y<=b.Max.y && a.Max.y>=b.Min.y && a.Location!=b.Location;

        // Only later, overlapping floors depend on the changed floor. Propagate
        // changes in saved ID order without sorting and writing every transform.
        static void Relevel(List<Resident> group,int start,Resident removed=null){
            var changed=new List<Resident>();
            if(removed!=null)changed.Add(removed);
            for(int i=start;i<group.Count;i++){
                var a=group[i];
                if(i!=start || removed!=null){
                    bool affected=false;
                    foreach(var prev in changed)if(Overlaps(a,prev)){affected=true;break;}
                    if(!affected)continue;
                }
                float lift=0;
                for(int j=0;j<i;j++){
                    var b=group[j];
                    if(Overlaps(a,b))lift=Math.Max(lift,b.Lift+.006f);
                }
                if(a.Lift!=lift){
                    if(a.Root)a.Root.transform.position=a.Model.Position+Vector3.up*lift;
                    a.Lift=lift;
                    changed.Add(a);
                }else if(i==start && removed==null)changed.Add(a);
            }
        }
        static void UpdatePlane(Resident e,bool add){
            if(e.Plane is {} old && planes.TryGetValue(old,out var prior)){
                int oldIndex=prior.IndexOf(e);
                if(oldIndex>=0)prior.RemoveAt(oldIndex);
                e.Plane=null;
                if(prior.Count==0)planes.Remove(old);
                else if(oldIndex>=0 && oldIndex<prior.Count)Relevel(prior,oldIndex,e);
                if(e.Lift!=0 && e.Root)e.Root.transform.position=e.Model.Position;
                e.Lift=0;
            }
            var p=e.Model;
            if(!add||!e.HasBounds)return;
            e.Min=e.Bounds.min;e.Max=e.Bounds.max;
            if(p.Key==null||!p.Key.StartsWith("cliffBase",StringComparison.OrdinalIgnoreCase)||
                Math.Abs(p.Rotation.x)+Math.Abs(p.Rotation.z)>.001f)return;
            var key=(p.NativeId??p.Key,p.Position.y,p.ScaleMul.y);
            if(!planes.TryGetValue(key,out var list))planes[key]=list=new();
            int start=0,end=list.Count;
            while(start<end){
                int mid=start+(end-start)/2;
                if(string.CompareOrdinal(list[mid].Model.UniqueId,p.UniqueId)<0)start=mid+1;else end=mid;
            }
            list.Insert(start,e);e.Plane=key;
            if(list.Count>1)Relevel(list,start);
        }

        readonly record struct InstanceKey(string Zone,string Key,string Native,Vector3 Position,Quaternion Rotation,Vector3 Scale);
        static readonly Dictionary<InstanceKey,List<Resident>> copies=new();
        static void Suppress(Resident e,bool hide){
            if(hide==(e.Suppressed!=null))return;
            if(hide){
                e.Suppressed=new();
                if(e.Root)foreach(var r in e.Root.GetComponentsInChildren<MeshRenderer>(true)){
                    if(r.forceRenderingOff && !e.Hidden)continue;
                    e.Suppressed.Add(r);r.forceRenderingOff=true;
                }
            }else{
                foreach(var r in e.Suppressed)if(r)r.forceRenderingOff=e.Hidden||e.StreamHidden;
                e.Suppressed=null;
            }
        }
        static void RemoveCopy(Resident e){
            if(e.Location is not {} id||!copies.TryGetValue(id,out var group))return;
            e.Location=null;group.Remove(e);Suppress(e,false);
            if(group.Count==0)copies.Remove(id);
            else Suppress(group[0],false);
        }
        static void IndexCopy(Resident e){
            var t=e.Root.transform;
            var q=t.rotation;
            if(q.w<0)q=new Quaternion(-q.x,-q.y,-q.z,-q.w);
            var id=new InstanceKey(e.Model.Zone,e.Model.Key,e.Model.NativeId,t.position,q,t.lossyScale);
            if(e.Location==id)return;
            RemoveCopy(e);
            if(!copies.TryGetValue(id,out var list))copies[id]=list=new();
            int at=list.Count;
            while(at>0 && string.CompareOrdinal(list[at-1].Model.UniqueId,e.Model.UniqueId)>0)at--;
            e.Location=id;list.Insert(at,e);
            if(at==0 && list.Count>1)Suppress(list[1],true);
            Suppress(e,at!=0);
        }

        private static readonly List<Resident> Residents = new();
        private static readonly Dictionary<int, Resident> ByRoot = new();
        private static int _cursor, _healthCursor;
        private static bool _hasViewpoint;
        private static Vector3 _viewpoint;
        private static Vector3 _lastPass;
        private static float _nextPass;
        private static int _remaining;

        // Keep picking in sync with the displayed transform until the mesh survey
        // catches up. Always use the last measured box to avoid cumulative inflation.
        internal static bool ShiftedBounds(int id)=>ByRoot.TryGetValue(id,out var e) && !e.Resizing;
        internal static void MoveBounds(PlacedSceneModel model,bool resized){
            if(!ByRoot.TryGetValue(model.LiveInstanceId,out var e) || !e.HasBounds)return;
            e.Resizing|=resized;
            var box=e.Measured;
            var offset=box.center-e.MeasuredPosition;
            if(!model.Rotation.Equals(e.MeasuredRotation)){
                var delta=model.Rotation*Quaternion.Inverse(e.MeasuredRotation);
                offset=delta*offset;
                var r=box.extents;
                var x=delta*new Vector3(r.x,0,0);
                var y=delta*new Vector3(0,r.y,0);
                var z=delta*new Vector3(0,0,r.z);
                static Vector3 Abs(Vector3 v)=>new(Math.Abs(v.x),Math.Abs(v.y),Math.Abs(v.z));
                box.extents=Abs(x)+Abs(y)+Abs(z);
            }
            box.center=model.Position+offset;
            e.Bounds=box;e.Min=box.min;e.Max=box.max;
        }

        internal static void RefreshBounds(PlacedSceneModel model)
        {
            if (!ByRoot.TryGetValue(model.LiveInstanceId, out var entry) ||
                !SceneBuilderManager.TryWorldBoundsOf(model.UniqueId, out var bounds)) return;
            IndexCopy(entry);
            entry.HasBounds = true;
            entry.Bounds = bounds;
            entry.RememberBounds();
            UpdatePlane(entry,true);
            if (entry.Renderers != null)
            {
                var size = bounds.size;
                float span = Math.Max(size.x, Math.Max(size.y, size.z));
                entry.ShadowDistance = span > 8f ? Math.Max(90f, span * 8f) : Math.Max(30f, span * 9f);
                entry.DetailDistance = span <= 2.5f && !entry.Solid ? Math.Max(45f, span * 33f) : 0f;
                Update(entry);
            }
            NeighbourIndex.Invalidate();
        }

        internal static int ResidentCount => Residents.Count;
        internal static bool SelectionBounds(int index,out Bounds bounds){
            var item=Residents[index];
            bounds=item.Bounds;
            return item.HasBounds && !item.Hidden && item.Suppressed==null && item.Root &&
                item.Root.activeInHierarchy && !item.Model.Editing;
        }
        internal static PlacedSceneModel ResidentAt(int index) => Residents[index].Model;
        internal static bool OverlapsPlot(int index,Vector3 min,Vector3 max)
        {
            var entry=Residents[index];
            return entry.HasBounds && Placement.GrassHider.Touches(entry.Min,entry.Max,min,max);
        }

        internal static bool TryBounds(int id, out Bounds bounds)
        {
            bounds = default;
            if (!ByRoot.TryGetValue(id, out var entry) || !entry.HasBounds) return false;
            bounds = entry.Bounds;
            return true;
        }

        internal static void Attach(PlacedSceneModel model, GameObject go)
        {
            var entry = new Resident { Model = model, Root = go, Index = Residents.Count };
            Residents.Add(entry);
            int rootId = go.GetInstanceID();
            model.LiveInstanceId = rootId;
            ByRoot[rootId] = entry;
            // Reattaching an unchanged streamed cell doesn't change its map.
            // Saved edits invalidate the chart separately, as does replacing a disk proxy.
            if (model.SurveyedFromDisk != model.BuiltFromDisk) CustomSlimes.WorldMapLayer.ModelAttached();
            NeighbourIndex.Invalidate();
            try
            {
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                bool terrain = model.WalkableTerrain == true;
                var detail = terrain ? null : new List<Renderer>();
                var shadow = terrain ? null : new List<ShadowCastingMode>();
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (!NeighbourIndex.TryRendererBounds(r, out var b)) continue;
                    if (entry.HasBounds) entry.Bounds.Encapsulate(b);
                    else { entry.Bounds = b; entry.HasBounds = true; }
                    if (!terrain && r is MeshRenderer && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
                    {
                        detail.Add(r);
                        shadow.Add(r.shadowCastingMode);
                    }
                }
                entry.RememberBounds();
                IndexCopy(entry);
                UpdatePlane(entry,true);
                if (terrain || !entry.HasBounds || detail.Count == 0) return;
                var size = entry.Bounds.size;
                float span = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                var info = SceneModelLibrary.FindModel(model.Zone, model.Key);
                if (SceneModelLibrary.IsFloorCategory(info)) return;
                entry.Solid = info != null && SceneModelLibrary.ShouldCollide(info);
                entry.Renderers = detail.ToArray();
                entry.Shadows = shadow.ToArray();
                // Piezas grandes (ruinas / acantilados): solo apagar sombras a lo lejos, NUNCA ocultar la malla.
                entry.ShadowDistance = span > 8f ? Mathf.Max(90f, span * 8f) : Mathf.Max(30f, span * 9f);
                if (span <= 2.5f && info != null && !entry.Solid)
                    entry.DetailDistance = Mathf.Max(45f, span * 33f);
                if (_hasViewpoint) Update(entry);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlacedSceneRenderBudget.Attach", ex); }
        }

        internal static void Detach(int rootId)
        {
            if (rootId == 0 || !ByRoot.Remove(rootId, out var entry)) return;
            RemoveCopy(entry);
            UpdatePlane(entry,false);
            int last = Residents.Count - 1;
            if (entry.Index != last)
            {
                Residents[entry.Index] = Residents[last];
                Residents[entry.Index].Index = entry.Index;
            }
            Residents.RemoveAt(last);
            NeighbourIndex.Invalidate();
        }

        internal static void SetHidden(int rootId, bool hide)
        {
            if (rootId == 0 || !ByRoot.TryGetValue(rootId, out var entry) || entry.Renderers == null) return;
            entry.StreamHidden = hide;
            if (entry.Hidden == hide) return;
            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                var renderer = entry.Renderers[i];
                if (renderer == null) continue;
                renderer.forceRenderingOff = hide || entry.Suppressed!=null;
            }
            entry.Hidden = hide;
            NeighbourIndex.Invalidate();
        }

        internal static void RestoreVisuals(int rootId)
        {
            if (!ByRoot.TryGetValue(rootId, out var entry) || entry.Renderers == null) return;
            if (!entry.Hidden && !entry.ShadowsOff && !entry.StreamHidden) return;
            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                var renderer = entry.Renderers[i];
                if (renderer == null) continue;
                if (entry.Hidden || entry.StreamHidden) renderer.forceRenderingOff = entry.Suppressed!=null;
                if (entry.ShadowsOff) renderer.shadowCastingMode = entry.Shadows[i];
            }
            entry.Hidden = false;
            entry.StreamHidden = false;
            entry.ShadowsOff = false;
        }

        internal static void Tick(Vector3 viewpoint)
        {
            _viewpoint = viewpoint;
            _hasViewpoint = true;
            // Unity equality crosses the IL2CPP boundary. Check liveness in small
            // batches instead of probing every root in the streaming and floor passes.
            int checks = Math.Min(Residents.Count, 12);
            while (checks-- > 0 && Residents.Count > 0)
            {
                if (_healthCursor >= Residents.Count) _healthCursor = 0;
                var resident = Residents[_healthCursor];
                if (resident.Root != null) { _healthCursor++; continue; }
                resident.Model.LinkedObject = null;
                SceneBuilderManager.RequestSpawnRebuild();
            }
            int count = Residents.Count;
            if (count == 0) return;
            float now = Time.realtimeSinceStartup;
            if (_remaining<=0 && ((_lastPass - viewpoint).sqrMagnitude >= 4f || now >= _nextPass))
            {
                _lastPass = viewpoint;
                _remaining = count;
                _nextPass = now + 1f;
            }
            if (_remaining <= 0) return;
            int budget = Math.Min(_remaining, Math.Min(count, Math.Max(32, count / 24)));
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 2000;
            for (int i = 0; i < budget && (i == 0 || System.Diagnostics.Stopwatch.GetTimestamp() < deadline); i++)
            {
                if (_cursor >= count) _cursor = 0;
                Update(Residents[_cursor++]);
                _remaining--;
            }
        }

        private static void Update(Resident entry)
        {
            if (entry.Renderers == null) return;
            // Same distance to the cached bounding box, without an IL2CPP call per resident.
            float distance2 = DistanceSquared(entry,_viewpoint,out var horizontal2);
            entry.StreamHidden = PlacedCellStreamer.HideSolid(horizontal2,entry.StreamHidden);
            float shadowDist = entry.ShadowDistance + (entry.ShadowsOff ? 0f : 5f);
            bool noShadow = distance2 > shadowDist * shadowDist;
            float detailDist = entry.DetailDistance + (entry.Hidden ? 0f : 7f);
            bool hidden = (entry.StreamHidden || (entry.DetailDistance > 0f && distance2 > detailDist * detailDist))
                && !CustomSlimes.WorldPortals.Previewing(entry.Model.Position);
            if (noShadow == entry.ShadowsOff && hidden == entry.Hidden) return;

            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                var r = entry.Renderers[i];
                if (r == null) continue;
                if (hidden != entry.Hidden) r.forceRenderingOff = hidden || entry.Suppressed!=null;
                if (noShadow != entry.ShadowsOff && entry.Shadows[i] != ShadowCastingMode.Off)
                    r.shadowCastingMode = noShadow ? ShadowCastingMode.Off : entry.Shadows[i];
            }
            if (hidden != entry.Hidden) NeighbourIndex.Invalidate();
            entry.Hidden = hidden;
            entry.ShadowsOff = noShadow;
        }

        static float DistanceSquared(Resident entry,Vector3 v,out float horizontal2){
            float dx=Math.Max(0f,Math.Max(entry.Min.x-v.x,v.x-entry.Max.x));
            float dy=Math.Max(0f,Math.Max(entry.Min.y-v.y,v.y-entry.Max.y));
            float dz=Math.Max(0f,Math.Max(entry.Min.z-v.z,v.z-entry.Max.z));
            horizontal2=dx*dx+dz*dz;
            return horizontal2+dy*dy;
        }

        internal static void CollectNear(Vector3 center, float radiusSquared, GameObject exclude, List<NeighbourIndex.Vecina> output)
        {
            foreach (var entry in Residents)
                if (!entry.Hidden && entry.Suppressed==null && entry.HasBounds && DistanceSquared(entry,center,out _)<=radiusSquared &&
                    entry.Root != null && entry.Root != exclude && entry.Root.activeInHierarchy)
                    output.Add(new NeighbourIndex.Vecina { Root = entry.Root, Box = entry.Bounds, Min = entry.Min, Max = entry.Max });
        }

        internal static PlacedSceneModel FindByRoot(GameObject root) =>
            root != null && ByRoot.TryGetValue(root.GetInstanceID(), out var entry) ? entry.Model : null;

        internal static PlacedSceneModel FindByRay(Ray ray, float limit,int liquid=0)
        {
            PlacedSceneModel found = null;
            var origin=ray.origin;
            var end=ray.GetPoint(limit);
            float minX=Math.Min(origin.x,end.x),maxX=Math.Max(origin.x,end.x);
            float minY=Math.Min(origin.y,end.y),maxY=Math.Max(origin.y,end.y);
            float minZ=Math.Min(origin.z,end.z),maxZ=Math.Max(origin.z,end.z);
            foreach (var entry in Residents)
            {
                if (entry.Hidden || entry.Suppressed!=null || !entry.HasBounds ||
                    entry.Max.x<minX || entry.Min.x>maxX || entry.Max.z<minZ || entry.Min.z>maxZ ||
                    entry.Max.y<minY || entry.Min.y>maxY || !entry.Bounds.IntersectRay(ray,out float distance) ||
                    distance>=limit || !entry.Root || !entry.Root.activeInHierarchy)continue;
                if(liquid!=0 && (entry.Model==null || !(liquid==1 ? SceneLiquids.IsWater(entry.Model.Key) : SceneLiquids.IsLava(entry.Model.Key))))continue;
                if(distance<=.001f || entry.Bounds.Contains(origin))continue;
                limit = distance;
                found = entry.Model;
            }
            return found;
        }

        internal static void Clear()
        {
            foreach(var e in Residents)Suppress(e,false);
            copies.Clear();
            planes.Clear();
            Residents.Clear();
            ByRoot.Clear();
            _cursor = _healthCursor = 0;
            _remaining = 0;
            _nextPass = 0f;
            _hasViewpoint = false;
        }
    }
}
