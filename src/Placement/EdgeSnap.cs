using System;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Encaje por BORDES: pega la pieza contra la de al lado en vez de redondear su centro.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUE LA GRILLA DEJABA LAS COSAS SUPERPUESTAS ★
    /// </para>
    /// <para>
    /// El ajuste anterior redondeaba el CENTRO de la pieza a una grilla fija del mundo:
    /// <c>Round(x / paso) * paso</c>. Eso solo funciona si todas las piezas miden exactamente el paso de
    /// la grilla, y no es el caso — los pisos, las plataformas y los props tienen cada uno su tamaño.
    /// </para>
    /// <para>
    /// Con un paso de 1 y una pieza de 3 de ancho, dos piezas contiguas quedan con sus centros a 1 de
    /// distancia: se superponen 2 unidades. Es exactamente lo que se ve en la foto, con los dos pisos
    /// montados uno sobre otro en vez de tocarse.
    /// </para>
    /// <para>
    /// <b>Lo que hace este encaje.</b> Mira las piezas que ya están alrededor y calcula las posiciones en
    /// las que el borde de la nueva quedaría PEGADO al borde de una vecina — a la derecha, a la
    /// izquierda, delante o detrás — alineando además el otro eje. De esas candidatas elige la más
    /// cercana a donde apunta el jugador. Así dos piezas de cualquier tamaño quedan flush, que es lo que
    /// uno espera al construir un piso.
    /// </para>
    /// <para>
    /// Si no hay ninguna vecina cerca, no inventa nada: devuelve false y quien llama usa la grilla de
    /// siempre. El encaje sirve para continuar algo que ya existe, no para la primera pieza.
    /// </para>
    /// </remarks>
    internal static class EdgeSnap
    {
        /// <summary>A qué distancia como máximo se considera que hay que pegar (en metros).</summary>
        /// <remarks>
        /// Generoso a propósito: apuntar a mano con la mira no es preciso, y el encaje tiene que
        /// "agarrar" para que se sienta magnético. Si fuera muy chico habría que clavar el punto exacto,
        /// que es justamente lo tedioso que esto viene a resolver.
        /// </remarks>
        internal const float SnapDistance = 2.5f;

        /// <summary>Cuántas vecinas se miran como mucho.</summary>
        private static readonly Collider[] Buffer = new Collider[64];

        /// <summary>
        /// Intenta pegar la pieza a una vecina. Devuelve false si no hay ninguna cerca.
        /// </summary>
        /// <param name="ghost">La pieza que se está colocando.</param>
        /// <param name="desired">Dónde apunta el jugador.</param>
        /// <param name="snapped">La posición pegada, si se encontró.</param>
        internal static bool TrySnap(GameObject ghost, Vector3 desired, out Vector3 snapped)
        {
            snapped = desired;
            LastPoint = null;

            if (ghost == null) return false;
            if (!TryGetFootprint(ghost, out Vector3 half, out Vector3 centerOffset)) return false;

            // ★ POR QUE SE MIDE CONTRA EL PUNTO Y NO CONTRA LA POSICION FINAL ★
            // Antes ganaba el candidato cuya POSICION quedara a menos de 2,5 m de donde apuntabas. Con un
            // piso de 12 m eso era imposible: apuntar al borde del vecino exige que el centro de la pieza
            // salte 6 m, o sea siempre mas de 2,5, y el encaje no disparaba nunca. Por eso las piezas
            // quedaban solapadas: no se pegaban, seguian al cursor.
            //
            // Ahora se mide la distancia de la mira al PUNTO AMARILLO, que es lo que el jugador esta
            // mirando. Apuntas al punto, la pieza va ahi. Y como los puntos son los mismos que dibuja el
            // overlay, lo que se ve y lo que pasa son la misma cosa.
            float umbral = Mathf.Max(SnapDistance, Mathf.Min(half.x, half.z));
            // Radio acotado: NeighbourIndex ya limita a 3 vecinas; no hace falta barrer medio rancho.
            float radio = Mathf.Min(8f, Mathf.Max(half.x, half.z) * 2f + umbral);

            var vecinas = NeighbourIndex.Near(desired, radio, ghost);
            if (vecinas.Count == 0) return false;

            float mejorDist = umbral;
            bool encontrado = false;
            Vector3 mejorCentro = desired;
            Vector3 mejorPunto = desired;

            for (int i = 0; i < vecinas.Count; i++)
            {
                Bounds b = vecinas[i].Box;

                // Una vecina desmesurada respecto de la pieza no es candidata: pegarse al borde de algo
                // enorme mandaria la pieza a decenas de metros de donde apunta el jugador.
                if (b.size.x > half.x * 24f && b.size.z > half.z * 24f) continue;

                // Los pisos planos SI son vecinas -- son lo que mas se encastra. Solo se descarta lo que
                // no tiene huella en el suelo.
                if (b.size.x < 0.05f && b.size.z < 0.05f) continue;

                float py = b.max.y;

                // Los CUATRO LADOS. La pieza queda pegada al borde y centrada en el otro eje: eso es lo
                // que hace que dos piezas iguales queden perfectamente alineadas, borde con borde.
                Probar(new Vector3(b.max.x, py, b.center.z), new Vector3(b.max.x + half.x, desired.y, b.center.z));
                Probar(new Vector3(b.min.x, py, b.center.z), new Vector3(b.min.x - half.x, desired.y, b.center.z));
                Probar(new Vector3(b.center.x, py, b.max.z), new Vector3(b.center.x, desired.y, b.max.z + half.z));
                Probar(new Vector3(b.center.x, py, b.min.z), new Vector3(b.center.x, desired.y, b.min.z - half.z));

                // Y las CUATRO ESQUINAS, para poder cerrar un rincon en L.
                Probar(new Vector3(b.max.x, py, b.max.z), new Vector3(b.max.x + half.x, desired.y, b.max.z + half.z));
                Probar(new Vector3(b.max.x, py, b.min.z), new Vector3(b.max.x + half.x, desired.y, b.min.z - half.z));
                Probar(new Vector3(b.min.x, py, b.max.z), new Vector3(b.min.x - half.x, desired.y, b.max.z + half.z));
                Probar(new Vector3(b.min.x, py, b.min.z), new Vector3(b.min.x - half.x, desired.y, b.min.z - half.z));

                void Probar(Vector3 punto, Vector3 centro)
                {
                    // La comparacion es en horizontal: la altura la decide el jugador aparte, y meterla
                    // en la distancia haria que una pieza elevada nunca encaje con la de abajo.
                    float dx = punto.x - desired.x;
                    float dz = punto.z - desired.z;
                    float d = Mathf.Sqrt((dx * dx) + (dz * dz));

                    if (d >= mejorDist) return;

                    mejorDist = d;
                    mejorCentro = centro;
                    mejorPunto = punto;
                    encontrado = true;
                }
            }

            if (!encontrado) return false;

            LastPoint = mejorPunto;

            // El desfase entre el pivote y el centro real de la malla se devuelve al final: todo el
            // calculo se hizo con el CENTRO de la huella, pero la posicion que se aplica es la del pivote.
            snapped = new Vector3(mejorCentro.x - centerOffset.x, desired.y, mejorCentro.z - centerOffset.z);
            return true;
        }

        /// <summary>El punto amarillo al que se pego la ultima vez, o <c>null</c>.</summary>
        /// <remarks>
        /// Lo lee el overlay para pintarlo naranja. Que salga de aca y no se recalcule aparte es lo que
        /// garantiza que el punto resaltado sea EXACTAMENTE el que agarro.
        /// </remarks>
        internal static Vector3? LastPoint { get; private set; }

        /// <summary>
        /// Mitad del tamaño horizontal de la pieza y desfase de su centro respecto del pivote.
        /// </summary>
        /// <remarks>
        /// El desfase importa: en muchos props de SR2 el pivote no está en el centro de la malla, así que
        /// pegar "por el pivote" dejaría la pieza corrida justo lo que mide ese desfase.
        /// </remarks>
        private static bool TryGetFootprint(GameObject ghost, out Vector3 half, out Vector3 centerOffset)
        {
            half = Vector3.zero;
            centerOffset = Vector3.zero;

            try
            {
                var rends = ghost.GetComponentsInChildren<Renderer>(true);
                if (rends == null || rends.Length == 0) return false;

                Bounds? total = null;
                foreach (var r in rends)
                {
                    if (r == null) continue;
                    if (total is null) total = r.bounds;
                    else { var b = total.Value; b.Encapsulate(r.bounds); total = b; }
                }

                if (total is null) return false;

                half = total.Value.extents;
                centerOffset = total.Value.center - ghost.transform.position;

                // Una pieza sin ancho no tiene bordes que pegar.
                return half.x > 0.01f && half.z > 0.01f;
            }
            catch { return false; }
        }

        /// <summary>¿Este collider pertenece al propio fantasma?</summary>
        private static bool EsParteDe(Collider col, GameObject root)
        {
            try
            {
                var t = col.transform;
                return t == root.transform || t.IsChildOf(root.transform);
            }
            catch { return false; }
        }
    }
}
