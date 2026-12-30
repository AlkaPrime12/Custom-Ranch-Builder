using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Restar caja/cilindro de una malla: descarta triángulos cuyo centroide cae dentro del cutter
    /// y recorta los que cruzan el borde (clip contra planos exteriores del volumen).
    /// Conserva UVs de los vértices originales.
    /// </summary>
    internal static class ConvexMeshCut
    {
        private struct Vtx
        {
            public Vector3 P;
            public Vector2 Uv;
            public Vector3 N;
        }

        public static Mesh SubtractBox(Mesh src, Vector3 boxCenter, Vector3 boxHalf, Quaternion boxRot)
        {
            if (src == null) return null;
            Vector3[] axes = { boxRot * Vector3.right, boxRot * Vector3.up, boxRot * Vector3.forward };
            // Planos hacia AFUERA del caja.
            var planes = new Plane[6];
            for (int a = 0; a < 3; a++)
            {
                planes[a * 2] = new Plane(axes[a], boxCenter + axes[a] * boxHalf[a]);
                planes[a * 2 + 1] = new Plane(-axes[a], boxCenter - axes[a] * boxHalf[a]);
            }
            bool Inside(Vector3 p)
            {
                for (int i = 0; i < 6; i++)
                    if (planes[i].GetDistanceToPoint(p) > 0.0001f) return false;
                return true;
            }
            return Cut(src, Inside, planes);
        }

        public static Mesh SubtractCylinder(Mesh src, Vector3 center, Vector3 axis, float radius, float halfHeight)
        {
            if (src == null) return null;
            axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.up;
            Vector3 right = Vector3.Cross(axis, Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up).normalized;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            Vector3 forward = Vector3.Cross(axis, right).normalized;
            const int Sides = 10;
            var planes = new Plane[Sides + 2];
            planes[0] = new Plane(axis, center + axis * halfHeight);
            planes[1] = new Plane(-axis, center - axis * halfHeight);
            for (int i = 0; i < Sides; i++)
            {
                float ang = i * Mathf.PI * 2f / Sides;
                Vector3 n = (Mathf.Cos(ang) * right + Mathf.Sin(ang) * forward).normalized;
                planes[2 + i] = new Plane(n, center + n * radius);
            }
            bool Inside(Vector3 p)
            {
                Vector3 rel = p - center;
                float h = Vector3.Dot(rel, axis);
                if (Mathf.Abs(h) > halfHeight + 0.0001f) return false;
                return (rel - axis * h).magnitude <= radius + 0.0001f;
            }
            return Cut(src, Inside, planes);
        }

        private static Mesh Cut(Mesh src, System.Func<Vector3, bool> inside, Plane[] outwardPlanes)
        {
            var srcVerts = src.vertices;
            var srcUv = src.uv;
            var srcNorm = src.normals;
            bool hasUv = srcUv != null && srcUv.Length == srcVerts.Length;
            bool hasN = srcNorm != null && srcNorm.Length == srcVerts.Length;

            var outV = new List<Vtx>(srcVerts.Length);
            var map = new Dictionary<long, int>();
            int subCount = Mathf.Max(1, src.subMeshCount);
            var subTris = new List<int>[subCount];
            for (int s = 0; s < subCount; s++) subTris[s] = new List<int>();

            for (int s = 0; s < subCount; s++)
            {
                int[] tris;
                try { tris = src.GetTriangles(s); }
                catch { continue; }
                for (int t = 0; t < tris.Length; t += 3)
                {
                    if (t + 2 >= tris.Length) break;
                    var tri = new Vtx[3];
                    for (int k = 0; k < 3; k++)
                    {
                        int i = tris[t + k];
                        if (i < 0 || i >= srcVerts.Length) { tri = null; break; }
                        tri[k] = new Vtx
                        {
                            P = srcVerts[i],
                            Uv = hasUv ? srcUv[i] : Vector2.zero,
                            N = hasN ? srcNorm[i] : Vector3.up
                        };
                    }
                    if (tri == null) continue;

                    bool i0 = inside(tri[0].P), i1 = inside(tri[1].P), i2 = inside(tri[2].P);
                    if (i0 && i1 && i2) continue;
                    if (!i0 && !i1 && !i2)
                    {
                        EmitFan(tri, outV, subTris[s], map);
                        continue;
                    }

                    // Recortar la parte exterior: empezar con el triángulo y quedarnos
                    // con la unión de clips "fuera de cada plano" no sirve; en su lugar
                    // clip secuencial al complementario = mantener lado FUERA de cada plano
                    // solo para vértices que cruzan, via clip al interior invertido.
                    // Práctico: clip contra el volumen (mantener FUERA = distancia>0 a algún plano
                    // se logra clipando el polígono al complementary con OR de fragmentos).
                    var frags = new List<List<Vtx>> { new List<Vtx> { tri[0], tri[1], tri[2] } };
                    var kept = new List<List<Vtx>>();
                    foreach (var frag in frags)
                    {
                        // Partir el frag: la parte fuera del cutter = frag menos la parte dentro.
                        // Clip al INTERIOR (AND half-spaces distance<=0), luego el exterior es
                        // frag original recortado por planos uno a uno manteniendo distance>=0
                        // pero solo emitimos si el centroide del resultado queda fuera.
                        var outsidePoly = new List<Vtx>(frag);
                        // Alternativa robusta: emitir el polígono clipado manteniendo verts con !inside
                        // e intersecciones en aristas.
                        outsidePoly = ClipOutsideVolume(frag, inside, outwardPlanes);
                        if (outsidePoly != null && outsidePoly.Count >= 3)
                            kept.Add(outsidePoly);
                    }
                    for (int k = 0; k < kept.Count; k++)
                        EmitFan(kept[k], outV, subTris[s], map);
                }
            }

            if (outV.Count < 3) return null;
            var mesh = new Mesh { name = (src.name ?? "mesh") + "_cut" };
#if UNITY_2019_1_OR_NEWER
            mesh.indexFormat = outV.Count > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
#endif
            var pos = new Vector3[outV.Count];
            var uv = new Vector2[outV.Count];
            var nrm = new Vector3[outV.Count];
            for (int i = 0; i < outV.Count; i++)
            { pos[i] = outV[i].P; uv[i] = outV[i].Uv; nrm[i] = outV[i].N; }
            mesh.vertices = pos;
            mesh.uv = uv;
            mesh.normals = nrm;
            mesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++)
                if (subTris[s].Count >= 3) mesh.SetTriangles(subTris[s].ToArray(), s, true);
            mesh.RecalculateBounds();
            try { mesh.RecalculateNormals(); } catch { }
            try { mesh.RecalculateTangents(); } catch { }
            return mesh;
        }

        /// <summary>Mantiene la porción del polígono fuera del volumen convexo.</summary>
        private static List<Vtx> ClipOutsideVolume(List<Vtx> poly, System.Func<Vector3, bool> inside, Plane[] outward)
        {
            // Clip secuencial: para cada plano exterior, conservar el lado distance >= 0 (fuera/en el plano).
            // Eso es la intersección de semiespacios exteriores = vacío. Incorrecto para unión.
            // En su lugar: clasificar aristas y armar polígono solo con puntos !inside + cortes.
            var result = new List<Vtx>();
            for (int i = 0; i < poly.Count; i++)
            {
                var cur = poly[i];
                var nxt = poly[(i + 1) % poly.Count];
                bool cIn = inside(cur.P);
                bool nIn = inside(nxt.P);
                if (!cIn) result.Add(cur);
                if (cIn != nIn)
                {
                    // Intersección con la frontera: interpolar hasta el borde (búsqueda en arista).
                    float t = EdgeExit(cur.P, nxt.P, inside);
                    result.Add(Lerp(cur, nxt, t));
                }
            }
            return result.Count >= 3 ? result : null;
        }

        private static float EdgeExit(Vector3 a, Vector3 b, System.Func<Vector3, bool> inside)
        {
            // Bisección: encontrar cruce inside/outside.
            float lo = 0f, hi = 1f;
            bool aIn = inside(a);
            for (int i = 0; i < 12; i++)
            {
                float mid = (lo + hi) * 0.5f;
                Vector3 p = Vector3.Lerp(a, b, mid);
                if (inside(p) == aIn) lo = mid; else hi = mid;
            }
            return (lo + hi) * 0.5f;
        }

        private static Vtx Lerp(Vtx a, Vtx b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Vtx
            {
                P = Vector3.Lerp(a.P, b.P, t),
                Uv = Vector2.Lerp(a.Uv, b.Uv, t),
                N = Vector3.Normalize(Vector3.Lerp(a.N, b.N, t))
            };
        }

        private static void EmitFan(Vtx[] tri, List<Vtx> outV, List<int> tris, Dictionary<long, int> map)
            => EmitFan(new List<Vtx> { tri[0], tri[1], tri[2] }, outV, tris, map);

        private static void EmitFan(List<Vtx> poly, List<Vtx> outV, List<int> tris, Dictionary<long, int> map)
        {
            if (poly == null || poly.Count < 3) return;
            int i0 = Add(poly[0], outV, map);
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                int i1 = Add(poly[i], outV, map);
                int i2 = Add(poly[i + 1], outV, map);
                if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
            }
        }

        private static int Add(Vtx v, List<Vtx> outV, Dictionary<long, int> map)
        {
            long key = Quant(v.P);
            if (map.TryGetValue(key, out int idx)) return idx;
            idx = outV.Count;
            outV.Add(v);
            map[key] = idx;
            return idx;
        }

        private static long Quant(Vector3 p)
        {
            int x = Mathf.RoundToInt(p.x * 500f);
            int y = Mathf.RoundToInt(p.y * 500f);
            int z = Mathf.RoundToInt(p.z * 500f);
            return ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
        }
    }
}
