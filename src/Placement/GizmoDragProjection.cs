using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Gizmos runtime al estilo del Scene view de Unity: pick en pantalla + arrastre 3D
    /// (Camera.ScreenPointToRay + Plane.Raycast). Sin UnityEditor.Handles.
    /// </summary>
    internal static class GizmoDragProjection
    {
        internal const int RingSegments = 56;
        internal const float Stroke = 5f;
        internal const float ActiveStroke = 8f;
        private const float MinDepth = 0.02f;

        internal enum SessionKind { None, Move, Rotate, Scale }

        /// <summary>Sesión de arrastre 3D: reemplaza el viejo Drag.Delta en píxeles.</summary>
        internal struct Session
        {
            internal SessionKind Kind;
            internal Vector3 Pivot;
            internal Vector3 Axis;
            internal Vector3 PlaneNormal;
            internal Vector3 ProjectedAxis;
            internal Vector3 PrevHit;
            internal Vector2 LastPointer,ScreenDirection;
            internal float PixelsPerSize;
            internal bool HasHit;
            internal float Size; // tamaño a lo largo del eje (scale)

            internal bool Active => Kind != SessionKind.None;

            internal void Clear()
            {
                Kind = SessionKind.None;
                HasHit = false;
                Size = 0f;
            }

            /// <summary>Devuelve delta mundo (move), grados (rotate) o delta de tamaño mundo (scale).</summary>
            internal float Tick(Camera cam, Vector2 screenPointer)
            {
                if (Kind == SessionKind.None || cam == null) return 0f;
                if(Kind==SessionKind.Scale){
                    float travel=Vector2.Dot(screenPointer-LastPointer,ScreenDirection);
                    LastPointer=screenPointer;
                    if(!float.IsFinite(travel))return 0;
                    return Size*(Mathf.Pow(2f,Mathf.Clamp(travel/PixelsPerSize,-2f,2f))-1f);
                }
                if (!TryHit(cam, screenPointer, out Vector3 hit)){HasHit=false;return 0f;}
                if (!HasHit)
                {
                    PrevHit = hit;
                    HasHit = true;
                    return 0f;
                }

                float delta = 0f;
                if (Kind == SessionKind.Move)
                {
                    if (ProjectedAxis.sqrMagnitude > 0.0001f)
                        delta = Vector3.Dot(hit - PrevHit, ProjectedAxis);
                }
                else if (Kind == SessionKind.Rotate)
                {
                    Vector3 from = PrevHit - Pivot;
                    Vector3 to = hit - Pivot;
                    if (from.sqrMagnitude > 0.0001f && to.sqrMagnitude > 0.0001f)
                        delta = Vector3.SignedAngle(from, to, Axis);
                }

                PrevHit = hit;
                return delta;
            }

            private bool TryHit(Camera cam, Vector2 screenPointer, out Vector3 hit)
            {
                hit = default;
                Ray ray = cam.ScreenPointToRay(new Vector3(screenPointer.x, screenPointer.y, 0f));
                var plane = new Plane(PlaneNormal, Pivot);
                if (!plane.Raycast(ray, out float enter) || enter < 0f) return false;
                hit = ray.GetPoint(enter);
                return true;
            }
        }

        internal static Session BeginMove(Camera cam, Vector3 pivot, Vector3 axis, Vector2 screenPointer)
        {
            Vector3 planeNormal = (cam.transform.position - pivot);
            if (planeNormal.sqrMagnitude < 0.0001f) planeNormal = cam.transform.forward;
            else planeNormal.Normalize();

            // A plane containing the camera ray becomes singular on distant handles.
            Vector3 projected = Vector3.ProjectOnPlane(axis, planeNormal);
            if (projected.sqrMagnitude < 0.0001f) projected = axis;
            else projected.Normalize();

            var s = new Session
            {
                Kind = SessionKind.Move,
                Pivot = pivot,
                Axis = axis.normalized,
                PlaneNormal = planeNormal,
                ProjectedAxis = projected,
                HasHit = false
            };
            s.Tick(cam, screenPointer); // seed PrevHit
            return s;
        }

        internal static Session BeginRotate(Camera cam, Vector3 pivot, Vector3 axis, Vector2 screenPointer)
        {
            Vector3 n = axis.normalized;
            if (n.sqrMagnitude < 0.0001f) n = Vector3.up;
            var s = new Session
            {
                Kind = SessionKind.Rotate,
                Pivot = pivot,
                Axis = n,
                PlaneNormal = n,
                ProjectedAxis = Vector3.zero,
                HasHit = false
            };
            s.Tick(cam, screenPointer);
            return s;
        }

        /// <summary>Scale a lo largo de un eje de cara. Size = longitud actual en ese eje (mundo).</summary>
        internal static Session BeginScaleFace(Camera cam, Vector3 pivot, Vector3 axis, float size, Vector2 screenPointer)
        {
            var center=cam.WorldToScreenPoint(pivot+axis*(size*.5f));
            var face=cam.WorldToScreenPoint(pivot+axis*size);
            Vector2 diff=center.z>cam.nearClipPlane && face.z>cam.nearClipPlane
                ? (XY(face)-XY(center))*2 : new Vector2(Vector3.Dot(axis,cam.transform.right),Vector3.Dot(axis,cam.transform.up))*80;
            if(diff.sqrMagnitude<16 || (diff.magnitude<Mathf.Clamp(Screen.height*.04f,34,66)*2 &&
                Mathf.Abs(Vector3.Dot(axis.normalized,cam.transform.forward))>.985f))
                diff=Vector2.zero;
            return new Session{
                Kind=SessionKind.Scale,Pivot=pivot,Axis=axis.normalized,Size=Mathf.Max(.05f,size),
                LastPointer=screenPointer,ScreenDirection=Direction(diff,cam,axis),
                PixelsPerSize=Mathf.Clamp(diff.magnitude*.64f,72f,Mathf.Clamp(Screen.height*.14f,120f,220f))
            };
        }

        /// <summary>ScaleAround (SetScaleFrom): deja fija la cara opuesta al handle.</summary>
        internal static void ScaleAround(ref Vector3 position, Quaternion rotation, ref Vector3 localScale,
            Vector3 worldPivotOpposite, Vector3 newLocalScale)
        {
            Vector3 oldScale = localScale;
            float sx = Mathf.Abs(oldScale.x) > 0.00001f ? newLocalScale.x / oldScale.x : 1f;
            float sy = Mathf.Abs(oldScale.y) > 0.00001f ? newLocalScale.y / oldScale.y : 1f;
            float sz = Mathf.Abs(oldScale.z) > 0.00001f ? newLocalScale.z / oldScale.z : 1f;
            Vector3 ratio = new Vector3(sx, sy, sz);

            // InverseTransformPoint sin Transform real.
            Vector3 local = Quaternion.Inverse(rotation) * (worldPivotOpposite - position);
            Vector3 scaledLocal = Vector3.Scale(local, ratio);
            // TransformPoint(local - scaledLocal) con la escala antigua: el pivote queda fijo.
            Vector3 delta = rotation * (local - scaledLocal);
            position += delta;
            localScale = newLocalScale;
        }

        internal static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;
        internal static Vector3 Axis(int index, Quaternion space) => space * Axis(index);

        internal static void RingBasis(Vector3 axis, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            v = Vector3.Cross(axis, u).normalized;
        }

        internal static Vector3 RingPoint(Camera camera, Vector3 center, Vector3 u, Vector3 v, float radius, int segment)
        {
            float angle = segment * (2f * Mathf.PI / RingSegments);
            return camera.WorldToScreenPoint(center + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
        }

        internal static bool Visible(Vector3 p) => p.z > MinDepth;
        private static Vector2 XY(Vector3 p) => new Vector2(p.x, p.y);
        internal static Vector2 GuiPoint(Vector3 p) => new Vector2(p.x, Screen.height - p.y);

        internal static bool ProjectArrow(Camera camera, Vector3 center, Vector3 axis, float radius, out Vector3 start, out Vector3 end)
        {
            start = camera.WorldToScreenPoint(center);
            end = camera.WorldToScreenPoint(center + axis * radius);
            return Visible(start) && Visible(end) && (XY(end) - XY(start)).sqrMagnitude > 16f;
        }

        internal static void ArrowHead(Vector2 start, Vector2 end, out Vector2 a, out Vector2 b)
        {
            Vector2 shaft = end - start;
            float length = shaft.magnitude;
            float tip = Mathf.Min(16f, length * 0.55f);
            Vector2 dir = shaft / length, normal = new Vector2(-dir.y, dir.x) * (tip * 0.55f);
            a = end - dir * tip + normal;
            b = end - dir * tip - normal;
        }

        internal static int PickAxis(Camera camera, Vector3 center, float radius, Vector2 pointer, bool rotate)
            => PickAxis(camera, center, radius, pointer, rotate, Quaternion.identity);

        internal static int PickAxis(Camera camera, Vector3 center, float radius, Vector2 pointer, bool rotate, Quaternion space)
        {
            if (camera == null) return -1;
            int best = -1;
            float hitPx = Mathf.Clamp(Screen.height * 0.019f, 14f, 28f);
            float bestDistance = hitPx * hitPx;
            Vector3 screenCenter = camera.WorldToScreenPoint(center);
            Vector3 view = !rotate ? default : camera.orthographic ? camera.transform.forward : (center - camera.transform.position).normalized;
            float bestDepth = float.PositiveInfinity;
            for (int i = 0; i < 3; i++)
            {
                Vector3 axis = Axis(i, space);
                if (!rotate)
                {
                    if (!ProjectArrow(camera, center, axis, radius, out var from, out var to)) continue;
                    Vector2 start = XY(from), end = XY(to), shaft = end - start;
                    ArrowHead(start, end, out var a, out var b);
                    float distance = Mathf.Min(DistanceSquared(pointer, start + shaft * 0.18f, end, out _),
                        Mathf.Min(DistanceSquared(pointer, end, a, out _), DistanceSquared(pointer, end, b, out _)));
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = i;
                    continue;
                }

                RingBasis(axis, out var u, out var v);
                Vector3 prev = RingPoint(camera, center, u, v, radius, 0);
                for (int seg = 1; seg <= RingSegments; seg++)
                {
                    Vector3 next = RingPoint(camera, center, u, v, radius, seg == RingSegments ? 0 : seg);
                    if (Visible(prev) && Visible(next))
                    {
                        Vector2 start = XY(prev), end = XY(next), edge = end - start;
                        float distance = DistanceSquared(pointer, start, end, out float fraction);
                        float depth = Mathf.Lerp(prev.z, next.z, fraction);
                        if (edge.sqrMagnitude > 0.01f && (distance < bestDistance - 0.25f ||
                            (best >= 0 && distance <= bestDistance && depth < bestDepth)))
                        {
                            best = i;
                            bestDistance = distance;
                            bestDepth = depth;
                        }
                    }
                    prev = next;
                }
            }
            return best;
        }

        private static float DistanceSquared(Vector2 point, Vector2 a, Vector2 b, out float fraction)
        {
            Vector2 edge = b - a;
            float len = edge.sqrMagnitude;
            fraction = len > 0.0001f ? Mathf.Clamp01(Vector2.Dot(point - a, edge) / len) : 0f;
            return (point - (a + edge * fraction)).sqrMagnitude;
        }

        /// <summary>6 caras del AABB local (0=+X 1=-X 2=+Y 3=-Y 4=+Z 5=-Z).</summary>
        internal static int PickScaleHandle(Camera camera, Vector3 center, Vector3 extents, Quaternion space, Vector2 pointer)
        {
            if (camera == null) return -1;
            int best = -1;
            float hitPx = Mathf.Clamp(Screen.height * 0.022f, 16f, 34f);
            float bestDistance = hitPx * hitPx;
            for (int i = 0; i < 6; i++)
            {
                Vector3 screen = HandleScreen(camera,center,extents,space,i);
                if (!Visible(screen)) continue;
                float d = (pointer - XY(screen)).sqrMagnitude;
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = i;
            }
            return best;
        }

        static Vector2 Direction(Vector2 delta,Camera camera,Vector3 axis)=>
            delta.sqrMagnitude>.04f?delta.normalized:(Vector3.Dot(axis,camera.transform.forward)>0?Vector2.up:Vector2.down);
        internal static Vector3 HandleScreen(Camera camera,Vector3 center,Vector3 extents,Quaternion space,int handle){
            var origin=camera.WorldToScreenPoint(center);
            var point=camera.WorldToScreenPoint(ScaleHandleWorld(center,extents,space,handle));
            Vector2 diff=XY(point)-XY(origin);
            float gap=Mathf.Clamp(Screen.height*.04f,34,66);
            if(diff.sqrMagnitude>=gap*gap)return point;
            var axis=ScaleHandleAxis(space,handle);
            if(diff.sqrMagnitude<4 || Mathf.Abs(Vector3.Dot(axis.normalized,camera.transform.forward))>.985f)
                diff=Vector2.zero;
            var p=XY(origin)+Direction(diff,camera,axis)*gap;
            return new Vector3(p.x,p.y,point.z);
        }
        internal static float Radius(Camera cam,Vector3 center,float value){
            float depth=cam.WorldToScreenPoint(center).z;
            float size=cam.orthographic?cam.orthographicSize:depth*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f);
            return Mathf.Max(.35f,value,size*.14f);
        }
        internal static Vector3 ScaleHandleAxis(Quaternion space, int handle)
            => Axis(handle / 2, space) * ((handle & 1) == 0 ? 1f : -1f);

        internal static Vector3 ScaleHandleWorld(Vector3 center, Vector3 extents, Quaternion space, int handle)
        {
            Vector3 axis = Axis(handle / 2);
            float len = Vector3.Dot(extents, axis);
            return center + space * (axis * (((handle & 1) == 0) ? len : -len));
        }

        /// <summary>Cara opuesta al handle (pivot fijo al escalar).</summary>
        internal static Vector3 ScaleOppositePivot(Vector3 center, Vector3 extents, Quaternion space, int handle)
        {
            int opposite = handle ^ 1;
            return ScaleHandleWorld(center, extents, space, opposite);
        }
    }
}
