using System;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Drone;
using UnityEngine;
using Path = Il2CppSystem.Collections.Generic.LinkedList<Il2CppMonomiPark.SlimeRancher.Drone.RanchDroneNavNode>;
using Point = System.Numerics.Vector3;

namespace SlimeCorralSpawn.Patches
{
    // Temporary waypoints belong to a single flight. The saved graph stays untouched.
    internal static class ExpansionDroneRoutes
    {
        private static int frame = -1, remaining, thread;
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            thread = Environment.CurrentManagedThreadId;
            var method = AccessTools.DeclaredMethod(typeof(DroneNavPathfindUtil), nameof(DroneNavPathfindUtil.GeneratePathNodes));
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(ExpansionDroneRoutes), nameof(AfterPath)) { priority = Priority.Last });
        }

        private static bool NearBuild(Vector3 a, Vector3 b)
        {
            var zones = SaveData.ModDataManager.GetCurrentData()?.AreaZones;
            if (zones == null) return false;
            foreach (var z in zones)
            {
                if (z == null || z.VanillaMissions || z.Origin?.Length != 3 || z.Size?.Length != 3) continue;
                if (Intersects(a.x,b.x,z.Origin[0],z.Size[0]) && Intersects(a.z,b.z,z.Origin[2],z.Size[2])) return true;
            }
            return false;
        }

        internal static bool Intersects(float a, float b, float center, float size) =>
            Math.Min(a,b) <= center + size * .5f + 12f && Math.Max(a,b) >= center - size * .5f - 12f;

        private static Vector3 Unity(Point p) => new(p.X,p.Y,p.Z);
        private static Point Coordinates(Vector3 v) => new(v.x,v.y,v.z);

        internal static void AfterPath(Vector3 __2, Vector3 __3, LayerMask __4, float __5, ref Path __result)
        {
            try
            {
                if (Environment.CurrentManagedThreadId != thread || SaveData.ModDataManager.IsGuest ||
                    !SaveData.ModDataManager.IsSlotResolved || !NearBuild(__2,__3)) return;
                int current = Time.frameCount;
                if (current != frame) { frame = current; remaining = 32; }
                if (remaining <= 0 || __4.value == 0) return;
                bool Blocked(Vector3 a, Vector3 b) =>
                    remaining-- <= 0 || DroneNavPathfindUtil.PathIsBlocked(a,b,__4);

                // Respect an existing clear route, including an empty direct flight.
                if (__result != null)
                {
                    if (__result.Count > 8) return;
                    var previous = __2;
                    bool clear = true;
                    for (var node = __result.First; node != null; node = node.Next)
                    {
                        var next = node.Value.Position;
                        if (Blocked(previous,next)) { clear=false; break; }
                        previous = next;
                    }
                    if (clear && !Blocked(previous,__3)) return;
                }
                bool Visible(Point a, Point b)
                {
                    Vector3 start = Unity(a), end = Unity(b);
                    if (Blocked(start,end) || remaining-- <= 0) return false;
                    Vector3 delta = end - start;
                    return !Physics.SphereCast(start,.32f,delta.normalized,out _,delta.magnitude,__4.value,QueryTriggerInteraction.Ignore);
                }
                if (!TryFlight(Coordinates(__2),Coordinates(__3),__5,Visible,out var via)) return;
                var route = new Path();
                for (int i=0; i<via.Length; i++)
                    route.AddLast(new RanchDroneNavNode(-1-i,Unity(via[i])));
                __result = route;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ExpansionDroneRoutes",ex); }
        }

        internal static bool TryFlight(Point start, Point end, float maxSquared, Func<Point,Point,bool> visible, out Point[] via)
        {
            via = null;
            float span = Point.Distance(start,end);
            if (!float.IsFinite(span) || span < 1f || span > 150f || !(maxSquared > 0f)) return false;
            var horizontal = new Point(end.X-start.X,0,end.Z-start.Z);
            if (horizontal.LengthSquared() < .25f) return false;
            var side = Point.Normalize(new Point(-horizontal.Z,0,horizontal.X));
            float limit = MathF.Sqrt(maxSquared);
            for (int i=0; i<5; i++)
            {
                float y = Math.Max(start.Y,end.Y) + (i switch { 0=>2.5f, 1=>6f, 4=>12f, _=>3f });
                var shift = i==2 ? side*5f : i==3 ? side*-5f : Point.Zero;
                var a = new Point(start.X,y,start.Z)+shift;
                var b = new Point(end.X,y,end.Z)+shift;
                if (Point.DistanceSquared(start,a)>maxSquared || Point.DistanceSquared(b,end)>maxSquared ||
                    Point.Distance(a,b)>limit*12f) continue;
                if (!visible(start,a) || !visible(a,b) || !visible(b,end)) continue;
                int steps = Math.Max(1,(int)MathF.Ceiling(Point.Distance(a,b)/limit));
                via = new Point[steps+1];
                for (int k=0;k<=steps;k++) via[k]=Point.Lerp(a,b,(float)k/steps);
                return true;
            }
            return false;
        }
    }
}
