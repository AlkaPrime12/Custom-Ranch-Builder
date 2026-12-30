using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Operaciones booleanas sobre mallas: unir, restar e intersectar. Motor de arbol BSP en doble precision.
    /// </summary>
    internal static partial class Csg
    {
        /// <summary>Tope de triangulos por operando.</summary>
        internal const int MaxTriangulos = 160000;

        /// <summary>Profundidad maxima del arbol. Corta recursiones patologicas (geometria degenerada).</summary>
        private const int MaxProfundidad = 300;
        private const int MaxClasificaciones = 4_000_000;

        private sealed class Limite
        {
            private int _restantes = MaxClasificaciones;

            public void Gastar(int cantidad)
            {
                _restantes -= cantidad;
                if (_restantes < 0) throw new InvalidOperationException("La selección creó demasiadas caras intermedias.");
            }
        }

        // ── Vector en doble precision ────────────────────────────────────────────────────────────────

        internal struct V3
        {
            public double X, Y, Z;
            public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
            public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static V3 operator -(V3 a) => new V3(-a.X, -a.Y, -a.Z);
            public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
            public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            public double Largo2 => X * X + Y * Y + Z * Z;
            public V3 Normalizado() { double l = Math.Sqrt(Largo2); return l > 1e-300 ? new V3(X / l, Y / l, Z / l) : new V3(0, 0, 0); }
            public static V3 Lerp(V3 a, V3 b, double t) => new V3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        }

        /// <summary>
        /// Malla gestionada: posiciones, normales, uv, triangulos y el material de cada triangulo. No tiene nada de
        /// Unity: se puede mandar a otro hilo.
        /// </summary>
        internal sealed class Malla
        {
            public V3[] P;
            public V3[] N;
            public double[] UV;      // 2 por vertice
            public int[] T;          // 3 por triangulo
            public int[] Mat;        // 1 por triangulo: indice en la tabla de materiales del trabajo
            public string Nombre;    // para los motivos de rechazo

            public int Triangulos => T != null ? T.Length / 3 : 0;
        }

        /// <summary>Resultado listo para convertir en Mesh: arrays planos de float, submallas por material.</summary>
        internal sealed class Resultado
        {
            public float[] P, N, UV;          // 3, 3 y 2 por vertice
            public List<int[]> Sub;           // triangulos de cada submalla
            public List<int> Slots;           // material (indice en la tabla del trabajo) de cada submalla
            public double CX, CY, CZ;         // centro propio restado a los vertices (el objeto va ahi)
            public int Vertices, Triangulos;
            public string Diagnostico;
        }

        // ── BSP ──────────────────────────────────────────────────────────────────────────────────────

        private struct Vert
        {
            public V3 Pos, Nor;
            public double U, V;
            public Vert(V3 p, V3 n, double u, double v) { Pos = p; Nor = n; U = u; V = v; }
            public Vert Invertido() => new Vert(Pos, -Nor, U, V);
            public Vert Lerp(Vert o, double t) => new Vert(V3.Lerp(Pos, o.Pos, t), V3.Lerp(Nor, o.Nor, t), U + (o.U - U) * t, V + (o.V - V) * t);
        }

        private sealed class Plano
        {
            public V3 N;
            public double W;

            public Plano(V3 n, double w) { N = n; W = w; }

            public static Plano DesdeTriangulo(V3 a, V3 b, V3 c)
            {
                var n = V3.Cross(b - a, c - a).Normalizado();
                return new Plano(n, V3.Dot(n, a));
            }

            public bool Valido() => N.Largo2 > 0.5;

            public void Invertir() { N = -N; W = -W; }

            public void Repartir(Poli p, List<Poli> coplanarFrente, List<Poli> coplanarDetras,
                                 List<Poli> frente, List<Poli> detras, double eps)
            {
                const int COPLANAR = 0, FRENTE = 1, DETRAS = 2, CRUZA = 3;

                int tipoPoli = 0;
                Span<int> tipos = p.V.Count <= 32 ? stackalloc int[p.V.Count] : new int[p.V.Count];
                for (int i = 0; i < p.V.Count; i++)
                {
                    double t = V3.Dot(N, p.V[i].Pos) - W;
                    int tipo = (t < -eps) ? DETRAS : (t > eps) ? FRENTE : COPLANAR;
                    tipoPoli |= tipo;
                    tipos[i] = tipo;
                }

                switch (tipoPoli)
                {
                    case COPLANAR:
                        (V3.Dot(N, p.P.N) > 0 ? coplanarFrente : coplanarDetras).Add(p);
                        break;
                    case FRENTE: frente.Add(p); break;
                    case DETRAS: detras.Add(p); break;
                    default:
                    {
                        var f = new List<Vert>(p.V.Count + 1);
                        var d = new List<Vert>(p.V.Count + 1);
                        for (int i = 0; i < p.V.Count; i++)
                        {
                            int j = (i + 1) % p.V.Count;
                            int ti = tipos[i], tj = tipos[j];
                            Vert vi = p.V[i], vj = p.V[j];
                            if (ti != DETRAS) f.Add(vi);
                            if (ti != FRENTE) d.Add(vi);
                            if ((ti | tj) == CRUZA)
                            {
                                double t = (W - V3.Dot(N, vi.Pos)) / V3.Dot(N, vj.Pos - vi.Pos);
                                var v = vi.Lerp(vj, t);
                                f.Add(v); d.Add(v);
                            }
                        }
                        // Los pedazos heredan el plano y el material del poligono original.
                        if (f.Count >= 3) frente.Add(new Poli(f, p.P, p.Mat));
                        if (d.Count >= 3) detras.Add(new Poli(d, p.P, p.Mat));
                        break;
                    }
                }
            }
        }

        private sealed class Poli
        {
            public List<Vert> V;
            public Plano P;
            public int Mat;

            public Poli(List<Vert> v, int mat)
            {
                V = v; Mat = mat;
                P = Plano.DesdeTriangulo(v[0].Pos, v[1].Pos, v[2].Pos);
            }

            public Poli(List<Vert> v, Plano plano, int mat)
            {
                V = v; Mat = mat;
                P = new Plano(plano.N, plano.W);
            }

            public void Invertir()
            {
                V.Reverse();
                for (int i = 0; i < V.Count; i++) V[i] = V[i].Invertido();
                P.Invertir();
            }
        }

        private sealed class Nodo
        {
            private Plano _plano;
            private Nodo _frente, _detras;
            private readonly List<Poli> _polis = new List<Poli>();
            private readonly double _eps;
            private readonly Limite _limite;

            public Nodo(List<Poli> polis, double eps, Limite limite)
            {
                _eps = eps;
                _limite = limite;
                if (polis != null && polis.Count > 0) Construir(polis);
            }

            public void Construir(List<Poli> polis, int prof = 0)
            {
                if (polis == null || polis.Count == 0) return;
                if (prof > MaxProfundidad) throw new InvalidOperationException("La geometría es demasiado compleja para esta operación.");
                _limite.Gastar(polis.Count);
                if (_plano == null) _plano = new Plano(polis[0].P.N, polis[0].P.W);

                var frente = new List<Poli>();
                var detras = new List<Poli>();
                for (int i = 0; i < polis.Count; i++) _plano.Repartir(polis[i], _polis, _polis, frente, detras, _eps);

                if (frente.Count > 0) { if (_frente == null) _frente = new Nodo(null, _eps, _limite); _frente.Construir(frente, prof + 1); }
                if (detras.Count > 0) { if (_detras == null) _detras = new Nodo(null, _eps, _limite); _detras.Construir(detras, prof + 1); }
            }

            public void Invertir()
            {
                for (int i = 0; i < _polis.Count; i++) _polis[i].Invertir();
                _plano?.Invertir();
                _frente?.Invertir();
                _detras?.Invertir();
                var t = _frente; _frente = _detras; _detras = t;
            }

            public List<Poli> Recortar(List<Poli> polis)
            {
                if (_plano == null || polis.Count == 0) return new List<Poli>(polis);
                _limite.Gastar(polis.Count);
                var frente = new List<Poli>();
                var detras = new List<Poli>();
                for (int i = 0; i < polis.Count; i++) _plano.Repartir(polis[i], frente, detras, frente, detras, _eps);
                if (_frente != null) frente = _frente.Recortar(frente);
                if (_detras != null) detras = _detras.Recortar(detras);
                else detras.Clear();
                frente.AddRange(detras);
                return frente;
            }

            public void RecortarContra(Nodo otro)
            {
                var recortados = otro.Recortar(_polis);
                _polis.Clear();
                _polis.AddRange(recortados);
                _frente?.RecortarContra(otro);
                _detras?.RecortarContra(otro);
            }

            public List<Poli> Todos()
            {
                var r = new List<Poli>(_polis);
                if (_frente != null) r.AddRange(_frente.Todos());
                if (_detras != null) r.AddRange(_detras.Todos());
                return r;
            }
        }

        // ── API ──────────────────────────────────────────────────────────────────────────────────────

        internal enum Op { Union, Restar, Intersectar }

        /// <summary>Combina dos mallas que ya estan en el mismo marco. Null + motivo si no se pudo.</summary>
        internal static Malla Combinar(Malla a, Malla b, Op op, double eps, out string motivo)
        {
            motivo = null;
            try
            {
                if (a == null || b == null) { motivo = "falta una de las dos mallas"; return null; }
                var pa = APolis(a, out string ma);
                if (pa == null) { motivo = ma; return null; }
                var pb = APolis(b, out string mb);
                if (pb == null) { motivo = mb; return null; }

                // Curved surfaces (including a plain sphere) can require one BSP
                // level per face. Split only at actual triangle contacts instead.
                if (op == Op.Restar || (op == Op.Union && pa.Count + pb.Count > 256))
                    return LocalBoolean(pa, pb, op, eps, out motivo);

                var limite = new Limite();
                var na = new Nodo(pa, eps, limite);
                var nb = new Nodo(pb, eps, limite);

                switch (op)
                {
                    case Op.Union:
                        na.RecortarContra(nb);
                        nb.RecortarContra(na);
                        nb.Invertir(); nb.RecortarContra(na); nb.Invertir();
                        na.Construir(nb.Todos());
                        break;
                    case Op.Restar:
                        na.Invertir();
                        na.RecortarContra(nb);
                        nb.RecortarContra(na);
                        nb.Invertir(); nb.RecortarContra(na); nb.Invertir();
                        na.Construir(nb.Todos());
                        na.Invertir();
                        break;
                    case Op.Intersectar:
                        na.Invertir();
                        nb.RecortarContra(na);
                        nb.Invertir();
                        na.RecortarContra(nb);
                        nb.RecortarContra(na);
                        na.Construir(nb.Todos());
                        na.Invertir();
                        break;
                }

                var salida = na.Todos();
                if (salida.Count == 0) { motivo = "el resultado quedo vacio (¿las piezas no se tocan?)"; return null; }
                int triangles = 0;
                foreach (var polygon in salida) triangles += Math.Max(0, polygon.V.Count - 2);
                if (triangles > MaxTriangulos) { motivo = "el resultado supera el límite de triángulos"; return null; }
                return DePolis(salida);
            }
            catch (Exception ex)
            {
                motivo = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
        }

        /// <summary>Tolerancia para dos (o mas) mallas: crece con la diagonal del volumen que ocupan.</summary>
        internal static double ToleranciaPara(double diagonal) => Math.Max(1e-5, diagonal * 1e-7);

        /// <summary>
        /// Copia de la malla con los vertices corridos a lo largo de sus normales. Desempata caras coplanares al
        /// RESTAR: medio milimetro no se ve y vuelve inequivoco el corte.
        /// </summary>
        internal static Malla Inflada(Malla m, double cantidad)
        {
            if (m == null || cantidad <= 0) return m;
            var r = new Malla { P = new V3[m.P.Length], N = m.N, UV = m.UV, T = m.T, Mat = m.Mat, Nombre = m.Nombre };
            for (int i = 0; i < m.P.Length; i++) r.P[i] = m.P[i] + m.N[i].Normalizado() * cantidad;
            return r;
        }

        private static List<Poli> APolis(Malla m, out string motivo)
        {
            motivo = null;
            if (m.P == null || m.T == null || m.T.Length < 3) { motivo = "'" + m.Nombre + "' no tiene triangulos"; return null; }
            if (m.Triangulos > MaxTriangulos)
            {
                motivo = "'" + m.Nombre + "' tiene " + m.Triangulos.ToString("N0") + " triangulos (tope " + MaxTriangulos.ToString("N0") + ")";
                return null;
            }

            bool hayN = m.N != null && m.N.Length == m.P.Length;
            bool hayUv = m.UV != null && m.UV.Length == m.P.Length * 2;
            var polis = new List<Poli>(m.T.Length / 3);
            for (int i = 0, t = 0; i + 2 < m.T.Length; i += 3, t++)
            {
                int i0 = m.T[i], i1 = m.T[i + 1], i2 = m.T[i + 2];
                if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                var v = new List<Vert>(3)
                {
                    V(m, i0, hayN, hayUv), V(m, i1, hayN, hayUv), V(m, i2, hayN, hayUv)
                };
                var p = new Poli(v, m.Mat != null && t < m.Mat.Length ? m.Mat[t] : 0);
                if (!p.P.Valido()) continue;
                polis.Add(p);
            }
            if (polis.Count == 0) { motivo = "'" + m.Nombre + "': todos los triangulos eran degenerados"; return null; }
            return polis;
        }

        private static Vert V(Malla m, int i, bool hayN, bool hayUv) =>
            new Vert(m.P[i], hayN ? m.N[i] : new V3(0, 1, 0), hayUv ? m.UV[i * 2] : 0, hayUv ? m.UV[i * 2 + 1] : 0);

        /// <summary>Poligonos → malla gestionada (abanico; los poligonos del BSP son convexos).</summary>
        private static Malla DePolis(List<Poli> polis)
        {
            int nv = 0, nt = 0;
            foreach (var p in polis) { if (p.V.Count < 3) continue; nv += p.V.Count; nt += p.V.Count - 2; }
            var m = new Malla { P = new V3[nv], N = new V3[nv], UV = new double[nv * 2], T = new int[nt * 3], Mat = new int[nt] };
            int iv = 0, it = 0, itri = 0;
            foreach (var p in polis)
            {
                if (p.V.Count < 3) continue;
                int b = iv;
                for (int k = 0; k < p.V.Count; k++, iv++)
                {
                    m.P[iv] = p.V[k].Pos; m.N[iv] = p.V[k].Nor;
                    m.UV[iv * 2] = p.V[k].U; m.UV[iv * 2 + 1] = p.V[k].V;
                }
                for (int k = 2; k < p.V.Count; k++)
                {
                    m.T[it++] = b; m.T[it++] = b + k - 1; m.T[it++] = b + k;
                    m.Mat[itri++] = p.Mat;
                }
            }
            return m;
        }

        /// <summary>
        /// Suelda, recentra y parte por material. Todo gestionado: corre en el mismo hilo que la booleana.
        /// </summary>
        internal static Resultado Finalizar(Malla m, double eps, out string motivo)
        {
            motivo = null;
            if (m == null || m.T == null || m.T.Length < 3) { motivo = "el resultado no tiene caras"; return null; }

            int crudos = m.P.Length;
            double q = Math.Max(eps * 2, 1e-6), q2 = q * q;

            // ── Soldar ── dos vertices se funden si coinciden en posicion, miran para el mismo lado, tienen el mismo
            // uv y vienen del mismo material. Fundir por posicion sola redondearia las aristas vivas.
            var celdas = new Dictionary<long, List<int>>(crudos);
            var remap = new int[crudos];
            var vertMat = new int[crudos];
            for (int t = 0; t < m.Mat.Length; t++) { vertMat[m.T[t * 3]] = m.Mat[t]; vertMat[m.T[t * 3 + 1]] = m.Mat[t]; vertMat[m.T[t * 3 + 2]] = m.Mat[t]; }

            var nP = new List<V3>(crudos); var nN = new List<V3>(crudos); var nU = new List<double>(crudos * 2); var nM = new List<int>(crudos);
            for (int i = 0; i < crudos; i++)
            {
                var p = m.P[i];
                long clave = Celda(p, q);
                if (!celdas.TryGetValue(clave, out var lista)) { lista = new List<int>(2); celdas[clave] = lista; }
                int hallado = -1;
                for (int k = 0; k < lista.Count; k++)
                {
                    int j = lista[k];
                    if ((nP[j] - p).Largo2 > q2) continue;
                    if (nM[j] != vertMat[i]) continue;
                    if (V3.Dot(nN[j].Normalizado(), m.N[i].Normalizado()) < 0.999) continue;
                    if (Math.Abs(nU[j * 2] - m.UV[i * 2]) > 1e-4 || Math.Abs(nU[j * 2 + 1] - m.UV[i * 2 + 1]) > 1e-4) continue;
                    hallado = j; break;
                }
                if (hallado >= 0) { remap[i] = hallado; continue; }
                remap[i] = nP.Count;
                lista.Add(nP.Count);
                nP.Add(p); nN.Add(m.N[i]); nU.Add(m.UV[i * 2]); nU.Add(m.UV[i * 2 + 1]); nM.Add(vertMat[i]);
            }

            // ── Triangulos por material, sin astillas ──
            var porMat = new Dictionary<int, List<int>>();
            var todos = new List<int>(m.T.Length);
            for (int t = 0; t < m.Mat.Length; t++)
            {
                int a = remap[m.T[t * 3]], b = remap[m.T[t * 3 + 1]], c = remap[m.T[t * 3 + 2]];
                if (a == b || b == c || a == c) continue;
                if (V3.Cross(nP[b] - nP[a], nP[c] - nP[a]).Largo2 <= q2 * q2) continue;
                if (!porMat.TryGetValue(m.Mat[t], out var l)) { l = new List<int>(); porMat[m.Mat[t]] = l; }
                l.Add(a); l.Add(b); l.Add(c);
                todos.Add(a); todos.Add(b); todos.Add(c);
            }
            if (todos.Count < 3) { motivo = "el resultado no tiene caras utiles"; return null; }

            // ── Recentrar en su propia caja: el objeto queda con un pivot util ──
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (var p in nP)
            {
                if (p.X < minX) minX = p.X; if (p.Y < minY) minY = p.Y; if (p.Z < minZ) minZ = p.Z;
                if (p.X > maxX) maxX = p.X; if (p.Y > maxY) maxY = p.Y; if (p.Z > maxZ) maxZ = p.Z;
            }
            var r = new Resultado
            {
                CX = (minX + maxX) * 0.5, CY = (minY + maxY) * 0.5, CZ = (minZ + maxZ) * 0.5,
                Vertices = nP.Count, Triangulos = todos.Count / 3,
                P = new float[nP.Count * 3], N = new float[nP.Count * 3], UV = new float[nP.Count * 2],
                Sub = new List<int[]>(), Slots = new List<int>()
            };
            for (int i = 0; i < nP.Count; i++)
            {
                r.P[i * 3] = (float)(nP[i].X - r.CX); r.P[i * 3 + 1] = (float)(nP[i].Y - r.CY); r.P[i * 3 + 2] = (float)(nP[i].Z - r.CZ);
                var n = nN[i].Normalizado();
                r.N[i * 3] = (float)n.X; r.N[i * 3 + 1] = (float)n.Y; r.N[i * 3 + 2] = (float)n.Z;
                r.UV[i * 2] = (float)nU[i * 2]; r.UV[i * 2 + 1] = (float)nU[i * 2 + 1];
            }
            var slots = new List<int>(porMat.Keys);
            slots.Sort();
            foreach (var s in slots) { r.Slots.Add(s); r.Sub.Add(porMat[s].ToArray()); }

            bool cerrada = EsCerrada(nP, todos, q);
            r.Diagnostico = crudos + "→" + nP.Count + " vertices, " + r.Triangulos + " triangulos, " + slots.Count + " material(es), " +
                            (cerrada ? "malla CERRADA" : "malla con aristas sueltas (normal si hay uniones en T; si se ven huecos, es esto)");
            return r;
        }

        private static long Celda(V3 p, double q)
        {
            long x = (long)Math.Round(p.X / q), y = (long)Math.Round(p.Y / q), z = (long)Math.Round(p.Z / q);
            return unchecked(x * 73856093L ^ y * 19349663L ^ z * 83492791L);
        }

        /// <summary>
        /// True si cada arista (por POSICION, sin mirar normales ni material) la usan un numero par de triangulos.
        /// </summary>
        /// <remarks>Se mira por posicion porque la soldadura deja separados a proposito los vertices de las aristas vivas
        /// y de los cambios de material. Un BSP puede dejar uniones en T (un lado partido y el otro no): esas aristas no
        /// casan aunque la superficie este cerrada, asi que un "no" es una pista, no una prueba.</remarks>
        private static bool EsCerrada(List<V3> pos, List<int> tris, double q)
        {
            try
            {
                var id = new Dictionary<long, int>(pos.Count);
                var canon = new int[pos.Count];
                for (int i = 0; i < pos.Count; i++)
                {
                    long c = Celda(pos[i], q);
                    if (!id.TryGetValue(c, out int k)) { k = id.Count; id[c] = k; }
                    canon[i] = k;
                }
                var aristas = new Dictionary<long, int>(tris.Count);
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Contar(aristas, canon[tris[i]], canon[tris[i + 1]]);
                    Contar(aristas, canon[tris[i + 1]], canon[tris[i + 2]]);
                    Contar(aristas, canon[tris[i + 2]], canon[tris[i]]);
                }
                foreach (var kv in aristas) if ((kv.Value & 1) != 0) return false;
                return true;
            }
            catch { return false; }
        }

        private static void Contar(Dictionary<long, int> d, int a, int b)
        {
            if (a == b) return;
            long clave = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            d[clave] = d.TryGetValue(clave, out int n) ? n + 1 : 1;
        }
    }
}
