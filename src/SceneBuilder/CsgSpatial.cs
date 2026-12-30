using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static partial class Csg
    {
        internal const string NoContact = "La pieza negativa no toca el sólido.";

        private struct Box
        {
            internal V3 Min, Max;
            internal Box(Poli p)
            {
                Min = Max = p.V[0].Pos;
                for (int i = 1; i < p.V.Count; i++) Include(p.V[i].Pos);
            }

            private void Include(V3 p)
            {
                Min = new V3(Math.Min(Min.X, p.X), Math.Min(Min.Y, p.Y), Math.Min(Min.Z, p.Z));
                Max = new V3(Math.Max(Max.X, p.X), Math.Max(Max.Y, p.Y), Math.Max(Max.Z, p.Z));
            }

            internal void Include(Box b) { Include(b.Min); Include(b.Max); }
            internal bool Overlaps(Box b, double e) =>
                Min.X <= b.Max.X + e && Max.X >= b.Min.X - e &&
                Min.Y <= b.Max.Y + e && Max.Y >= b.Min.Y - e &&
                Min.Z <= b.Max.Z + e && Max.Z >= b.Min.Z - e;

            internal bool Contains(V3 p) => Min.X <= p.X && p.X <= Max.X &&
                Min.Y <= p.Y && p.Y <= Max.Y && Min.Z <= p.Z && p.Z <= Max.Z;

            // All components of the fixed ray direction are positive.
            internal bool Hits(V3 p)
            {
                var a = Min - p;
                var b = Max - p;
                double enter = Math.Max(0, Math.Max(a.X, Math.Max(a.Y / Ray.Y, a.Z / Ray.Z)));
                return enter <= Math.Min(b.X, Math.Min(b.Y / Ray.Y, b.Z / Ray.Z));
            }
        }

        private static readonly V3 Ray = new V3(1, .387413563, .719320271);
        private sealed class Face
        {
            internal Poli Polygon;
            internal Box Bounds;
            internal V3 Center;
            internal Face(Poli p)
            {
                Polygon = p;
                Bounds = new Box(p);
                Center = (Bounds.Min + Bounds.Max) * .5;
            }
        }

        private sealed class Tree
        {
            private readonly Face[] _faces;
            private readonly int _start, _end;
            private readonly Tree _left, _right;
            internal readonly Box Bounds;

            internal Tree(Face[] faces, int start, int count)
            {
                _faces = faces;
                _start = start;
                _end = start + count;
                var box = faces[start].Bounds;
                for (int i = start + 1; i < _end; i++) box.Include(faces[i].Bounds);
                Bounds = box;
                if (count <= 8) return;
                V3 span = box.Max - box.Min;
                int axis = span.X >= span.Y && span.X >= span.Z ? 0 : span.Y >= span.Z ? 1 : 2;
                Array.Sort(faces, start, count, Axes[axis]);
                int half = count / 2;
                _left = new Tree(faces, start, half);
                _right = new Tree(faces, start + half, count - half);
            }

            private static readonly IComparer<Face>[] Axes =
            {
                Comparer<Face>.Create((a,b) => a.Center.X.CompareTo(b.Center.X)),
                Comparer<Face>.Create((a,b) => a.Center.Y.CompareTo(b.Center.Y)),
                Comparer<Face>.Create((a,b) => a.Center.Z.CompareTo(b.Center.Z))
            };

            internal void Contacts(Box area, List<Face> result, double eps)
            {
                if (!Bounds.Overlaps(area, eps)) return;
                if (_left != null)
                {
                    _left.Contacts(area, result, eps);
                    _right.Contacts(area, result, eps);
                    return;
                }
                for (int i = _start; i < _end; i++)
                    if (_faces[i].Bounds.Overlaps(area, eps)) result.Add(_faces[i]);
            }

            internal bool Inside(V3 point, List<double> hits, double eps)
            {
                if (!Bounds.Contains(point)) return false;
                hits.Clear();
                Intersect(point, hits);
                if (hits.Count <= 1) return hits.Count == 1;
                hits.Sort();
                int crossings = 1;
                for (int i = 1; i < hits.Count; i++)
                    if (hits[i] - hits[i - 1] > eps) crossings++;
                return (crossings & 1) != 0;
            }

            private void Intersect(V3 origin, List<double> hits)
            {
                if (!Bounds.Hits(origin)) return;
                if (_left != null)
                {
                    _left.Intersect(origin, hits);
                    _right.Intersect(origin, hits);
                    return;
                }
                for (int i = _start; i < _end; i++)
                {
                    var v = _faces[i].Polygon.V;
                    var e1 = v[1].Pos - v[0].Pos;
                    var e2 = v[2].Pos - v[0].Pos;
                    var h = V3.Cross(Ray, e2);
                    double det = V3.Dot(e1, h);
                    if (Math.Abs(det) < 1e-15) continue;
                    var s = origin - v[0].Pos;
                    double u = V3.Dot(s, h) / det;
                    if (u < -1e-9 || u > 1 + 1e-9) continue;
                    var q = V3.Cross(s, e1);
                    double w = V3.Dot(Ray, q) / det;
                    if (w < -1e-9 || u + w > 1 + 1e-9) continue;
                    double t = V3.Dot(e2, q) / det;
                    if (t > 0) hits.Add(t);
                }
            }
        }

        private static bool Straddles(Poli p, Plano plane, double eps, out bool coplanar)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            foreach (var v in p.V)
            {
                double d = V3.Dot(plane.N, v.Pos) - plane.W;
                lo = Math.Min(lo, d);
                hi = Math.Max(hi, d);
            }
            coplanar = lo >= -eps && hi <= eps;
            return lo <= eps && hi >= -eps;
        }

        private static Malla LocalBoolean(List<Poli> a, List<Poli> b, Op op, double eps, out string error)
        {
            error = null;
            var first = new Tree(a.ConvertAll(p => new Face(p)).ToArray(), 0, a.Count);
            var second = new Tree(b.ConvertAll(p => new Face(p)).ToArray(), 0, b.Count);
            bool cut = op == Op.Restar;
            if (cut && !first.Bounds.Overlaps(second.Bounds, eps)) { error = NoContact; return null; }
            var result = new List<Poli>(a.Count);
            var contacts = new List<Face>();
            var parts = new List<Poli>();
            var hits = new List<double>();
            var limit = new Limite();
            bool touched = false;
            int count = 0;

            void Split(Plano plane, Box range)
            {
                // Only the fragments that reach the finite cutter face need splitting.
                limit.Gastar(parts.Count);
                for (int i = parts.Count - 1; i >= 0; i--)
                {
                    var fragment = parts[i];
                    if (!new Box(fragment).Overlaps(range, eps)) continue;
                    if (!Straddles(fragment, plane, eps, out bool flat) || flat) continue;
                    parts[i] = parts[parts.Count - 1];
                    parts.RemoveAt(parts.Count - 1);
                    plane.Repartir(fragment, parts, parts, parts, parts, eps);
                }
            }

            void Clip(List<Poli> source, Tree other, bool interior)
            {
                foreach (var face in source)
                {
                    parts.Clear();
                    parts.Add(face);
                    contacts.Clear();
                    other.Contacts(new Box(face), contacts, eps);
                    limit.Gastar(contacts.Count);
                    foreach (var opposing in contacts)
                    {
                        var p = opposing.Polygon;
                        if (!Straddles(p, face.P, eps, out bool samePlane)) continue;
                        if (!samePlane) { Split(p.P, opposing.Bounds); continue; }
                        // Contact along a coincident face must be trimmed at its edges.
                        for (int i = 0; i < 3; i++)
                        {
                            var x = p.V[i].Pos;
                            var n = V3.Cross(p.P.N, p.V[(i + 1) % 3].Pos - x).Normalizado();
                            Split(new Plano(n, V3.Dot(n, x)), opposing.Bounds);
                        }
                    }
                    foreach (var fragment in parts)
                    {
                        V3 center = default;
                        foreach (var v in fragment.V) center += v.Pos;
                        center *= 1d / fragment.V.Count;
                        var delta = fragment.P.N * (eps * 2);
                        bool inside = other.Inside(center + (cut && !interior ? -delta : delta), hits, eps);
                        if (inside) touched = true;
                        if (inside != (interior && cut)) continue;
                        if (interior && !cut && other.Inside(center - delta, hits, eps)) continue;
                        // The original triangles remain in the tree until both passes finish.
                        var output = fragment;
                        if (interior && cut)
                        {
                            output = new Poli(new List<Vert>(fragment.V), fragment.P, fragment.Mat);
                            output.Invertir();
                        }
                        count += output.V.Count - 2;
                        if (count > MaxTriangulos) throw new InvalidOperationException("El corte generó demasiadas caras.");
                        result.Add(output);
                    }
                }
            }

            Clip(a, second, false);
            // A flat sheet can be punched through, but has no interior to cap.
            var size = first.Bounds.Max - first.Bounds.Min;
            if (!cut || Math.Min(size.X, Math.Min(size.Y, size.Z)) > eps) Clip(b, first, true);
            if (cut && !touched) { error = NoContact; return null; }
            if (result.Count == 0) { error = "El corte elimina toda la pieza."; return null; }
            return DePolis(result);
        }
    }
}
