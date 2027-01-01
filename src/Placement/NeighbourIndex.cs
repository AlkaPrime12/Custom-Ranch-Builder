using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Las piezas del mod que hay cerca, con su caja. Fuente única para el encaje y para los puntos.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUÉ NO SE USAN COLLIDERS ★
    /// </para>
    /// <para>
    /// Tanto el encaje como los puntos buscaban vecinas con <c>Physics.OverlapSphere</c>. Eso funciona
    /// para las parcelas, que traen collider del juego, pero <b>los modelos de escena del mod no tienen
    /// ninguno</b>: son mallas horneadas que se dibujan y ya. Por eso al apuntar a un modelo no aparecía
    /// ni un punto — no es que el filtro fuera corto, es que la física no veía nada que filtrar.
    /// </para>
    /// <para>
    /// Acá las vecinas salen de lo que el propio mod colocó, y la caja de sus <c>Renderer</c>. Un renderer
    /// existe siempre — si se ve, se puede medir — así que el encaje funciona igual con parcelas, con
    /// modelos de escena y con lo que se agregue después.
    /// </para>
    /// <para>
    /// La lista se rehace cada pocos décimos de segundo y no cada frame: recorrer los objetos colocados
    /// en cada dibujo del OnGUI se nota, y las piezas no aparecen ni desaparecen tan rápido.
    /// </para>
    /// </remarks>
    internal static class NeighbourIndex
    {
        /// <summary>Cuánto vale la lista antes de rehacerla.</summary>
        private const float CacheSegundos = 0.4f;

        /// <summary>Máximo de vecinas que se usan para encaje / puntos (las más cercanas).</summary>
        internal const int MaxNearest = 3;

        /// <summary>Una vecina: su objeto raíz y su caja en el mundo.</summary>
        internal struct Vecina
        {
            internal GameObject Root;
            internal Bounds Box;
            internal Vector3 Min, Max;
        }

        private static readonly List<Vecina> Cache = new List<Vecina>();
        private static readonly List<Vecina> Result = new List<Vecina>();
        private static float _cacheHasta;
        private static Vector3 _cacheCentro;
        private static float _cacheRadio;
        private static GameObject _cacheExclusion;

        /// <summary>
        /// Devuelve las piezas del mod dentro de <paramref name="radio"/> de <paramref name="centro"/>.
        /// </summary>
        /// <remarks>
        /// Se excluye <paramref name="excluir"/> y todos sus hijos: el fantasma que se está colocando no
        /// es vecino de sí mismo, y sin esta exclusión se pegaría a su propia caja y no se movería.
        /// </remarks>
        internal static List<Vecina> Near(Vector3 centro, float radio, GameObject excluir)
        {
            // El centro se compara con holgura (5 m) a proposito. Con un umbral chico, mover el
            // fantasma rehacia la lista a cada paso y las vecinas entraban y salian: los puntos
            // parpadeaban y parecian moverse con la pieza. La lista solo tiene que cambiar cuando te
            // vas de verdad a otro lado.
            bool sirve = Time.unscaledTime < _cacheHasta
                && radio + 5f <= _cacheRadio && excluir == _cacheExclusion
                && (centro - _cacheCentro).sqrMagnitude < 25f;

            if (!sirve) Rebuild(centro, Mathf.Max(14f, radio) + 5f, excluir);

            Result.Clear();
            float r2 = radio * radio;
            Span<float> best = stackalloc float[MaxNearest];
            foreach (var item in Cache)
            {
                float dx = Math.Max(0f, Math.Max(item.Min.x - centro.x, centro.x - item.Max.x));
                float dy = Math.Max(0f, Math.Max(item.Min.y - centro.y, centro.y - item.Max.y));
                float dz = Math.Max(0f, Math.Max(item.Min.z - centro.z, centro.z - item.Max.z));
                float d = dx * dx + dy * dy + dz * dz;
                if (d > r2 || (Result.Count == MaxNearest && d >= best[MaxNearest - 1])) continue;
                if (Result.Count < MaxNearest) Result.Add(default);
                int index = Result.Count - 1;
                while (index > 0 && d < best[index - 1])
                {
                    best[index] = best[index - 1];
                    Result[index] = Result[index - 1];
                    index--;
                }
                best[index] = d;
                Result[index] = item;
            }
            return Result;
        }

        private static void Rebuild(Vector3 centro, float radio, GameObject excluir)
        {
            Cache.Clear();
            _cacheHasta = Time.unscaledTime + CacheSegundos;
            _cacheCentro = centro;
            _cacheRadio = radio;
            _cacheExclusion = excluir;

            float r2 = radio * radio;

            try
            {
                SceneBuilder.PlacedSceneRenderBudget.CollectNear(centro, r2, excluir, Cache);
                foreach (var plot in Plots.PlotData.AllPlots())
                    Add(plot?.LinkedObject, centro, r2, excluir);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("NeighbourIndex.Rebuild", ex); }
        }

        private static void Add(GameObject go, Vector3 centro, float r2, GameObject excluir)
        {
            if (go == null) return;

            try
            {
                if (excluir != null)
                {
                    var t = go.transform;
                    if (t == excluir.transform || t.IsChildOf(excluir.transform)) return;
                }

                if (!TryBounds(go, out Bounds b)) return;

                // Se mide contra el BORDE de la vecina, no contra su centro: un piso grande tiene el
                // centro lejos aunque lo tengas pegado a los pies, y medir por el centro lo dejaba
                // fuera justo cuando mas se lo necesita.
                if (b.SqrDistance(centro) > r2) return;

                Cache.Add(new Vecina { Root = go, Box = b, Min = b.min, Max = b.max });
            }
            catch { }
        }

        /// <summary>Caja que envuelve todos los renderers visibles del objeto.</summary>
        /// <remarks>
        /// Se saltan los renderers apagados a propósito: <see cref="GrassHider"/> apaga vegetación y
        /// <c>VanillaPlotHider</c> apaga parcelas del juego, y contar esas cajas daría una huella mayor
        /// que lo que el jugador ve — o sea, puntos de encaje flotando en el aire.
        /// </remarks>
        internal static bool TryBounds(GameObject go, out Bounds b)
        {
            b = default;

            try
            {
                var rends = go.GetComponentsInChildren<Renderer>(false);
                if (rends == null || rends.Length == 0) return false;

                bool primero = true;

                for (int i = 0; i < rends.Length; i++)
                {
                    if (!TryRendererBounds(rends[i], out var rb)) continue;
                    if (primero) { b = rb; primero = false; }
                    else b.Encapsulate(rb);
                }

                return !primero;
            }
            catch { return false; }
        }

        internal static bool TryRendererBounds(Renderer renderer, out Bounds bounds)
        {
            bounds = default;
            // Partículas en espacio mundo (p. ej. el pasto) no definen la huella de una pieza.
            if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer) return false;
            bounds = renderer.bounds;
            Vector3 size = bounds.size;
            return size.sqrMagnitude >= 0.0001f && size.x <= 500f && size.y <= 500f && size.z <= 500f;
        }

        internal static void Invalidate() => _cacheHasta = 0f;

        /// <summary>Tira la caché al cambiar de partida.</summary>
        internal static void Reset()
        {
            Cache.Clear();
            Result.Clear();
            _cacheExclusion = null;
            Invalidate();
        }
    }
}
