using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Dibuja los puntos a los que se va a pegar la pieza, sobre los bordes de las vecinas.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pedido con dibujo: los círculos amarillos en los bordes de cada modelo, el naranja en el centro.
    /// </para>
    /// <para>
    /// <b>Para qué sirve de verdad.</b> El encaje por bordes ya funciona, pero es invisible: el jugador
    /// apunta, la pieza salta a su sitio, y no hay forma de saber POR QUÉ saltó ahí ni qué otras
    /// opciones había. Mostrar los puntos convierte una magia impredecible en algo que se puede apuntar
    /// a propósito — que es exactamente lo que se pidió.
    /// </para>
    /// <para>
    /// Se dibuja el punto que está activo en un color distinto, así se ve cuál de todos agarró.
    /// </para>
    /// </remarks>
    internal static class SnapPointsOverlay
    {
        /// <summary>Radio en píxeles del círculo dibujado.</summary>
        private const float DotRadius = 7f;

        /// <summary>Hasta qué distancia del jugador se muestran puntos.</summary>
        /// <remarks>
        /// Sin tope, en un rancho grande se dibujarían cientos de círculos y la pantalla sería ilegible.
        /// </remarks>
        /// <remarks>
        /// Se bajo a 8 m + tope de 3 vecinas (NeighbourIndex.MaxNearest): solo lo que tenés delante.
        /// </remarks>
        private const float MaxShowDistance = 8f;

        private static readonly Collider[] Buffer = new Collider[48];
        private static readonly List<Vector3> Points = new List<Vector3>();
        private static Texture2D _dot;
        private static int _diag = 3;
        private static int _diagOk = 3;

        /// <summary>Si se dibujan los puntos.</summary>
        /// <remarks>
        /// El encaje sigue funcionando con esto apagado: se apaga el DIBUJO, no el comportamiento. Quien
        /// ya sabe donde encastra cada pieza prefiere la pantalla limpia.
        /// </remarks>
        internal static bool Visible { get; set; } = true;

        /// <summary>Punto al que el encaje se está pegando ahora, o <c>null</c>.</summary>
        internal static Vector3? ActivePoint { get; set; }

        /// <summary>Dibuja los puntos alrededor del fantasma. Lo llama el OnGUI de la colocación.</summary>
        internal static void Draw(GameObject ghost)
        {
            if (!Visible) return;
            if (ghost == null) return;

            var cam = ModEntry.GetMainCamera();
            if (cam == null) return;

            CollectPoints(ghost);

            if (Points.Count == 0)
            {
                // Un overlay que no dibuja nada es indistinguible de uno roto. Si no hay vecinas se
                // dice UNA vez, para no tener que adivinar si el problema es la camara o los filtros.
                if (_diag > 0)
                {
                    _diag--;
                    try { ModEntry.LogInfo("[Grilla] no hay piezas vecinas cerca a las que pegarse."); } catch { }
                }
                return;
            }

            if (_diagOk > 0)
            {
                _diagOk--;
                try { ModEntry.LogInfo($"[Grilla] {Points.Count} puntos de encaje visibles."); } catch { }
            }

            EnsureDot();

            var prev = GUI.color;

            foreach (var p in Points)
            {
                Vector3 sp;
                try { sp = cam.WorldToScreenPoint(p); }
                catch { continue; }

                // Detrás de la cámara: WorldToScreenPoint devuelve z negativo y las coordenadas se
                // invierten, así que dibujarlo pondría círculos fantasma al otro lado de la pantalla.
                if (sp.z <= 0f) continue;

                float x = sp.x - DotRadius;
                float y = Screen.height - sp.y - DotRadius;

                bool activo = ActivePoint.HasValue && (ActivePoint.Value - p).sqrMagnitude < 0.01f;

                GUI.color = activo
                    ? new Color(1f, 0.55f, 0.12f, 0.95f)    // el que agarró: naranja
                    : new Color(1f, 0.92f, 0.20f, 0.55f);   // los demás: amarillo tenue

                GUI.DrawTexture(new Rect(x, y, DotRadius * 2f, DotRadius * 2f), _dot);
            }

            GUI.color = prev;
        }

        /// <summary>Junta los puntos de encaje de las piezas cercanas.</summary>
        /// <remarks>
        /// Son los MISMOS que calcula <see cref="EdgeSnap"/>: los cuatro lados y las cuatro esquinas de
        /// cada vecina. Si se calcularan distinto, el jugador vería puntos donde la pieza no se pega, que
        /// es peor que no mostrar nada.
        /// </remarks>
        private static void CollectPoints(GameObject ghost)
        {
            Points.Clear();

            Vector3 center;
            try { center = ghost.transform.position; }
            catch { return; }

            // La MISMA fuente que usa el encaje. Antes cada uno buscaba por su lado — el encaje por
            // fisica y esto tambien — y ninguno de los dos veia los modelos de escena, que no tienen
            // collider. Compartir la fuente garantiza ademas que no se dibuje un punto donde la pieza
            // no se pega, que seria peor que no dibujar nada.
            var vecinas = NeighbourIndex.Near(center, MaxShowDistance, ghost);

            // La huella de la pieza decide qué vecina tiene sentido: no se puede encastrar un panel con
            // una colina, y dibujar puntos en su borde solo llena la pantalla de anillos inalcanzables.
            bool hayGhost = NeighbourIndex.TryBounds(ghost, out Bounds gb);
            float refX = hayGhost ? Mathf.Max(gb.size.x, 0.5f) : 0.5f;
            float refZ = hayGhost ? Mathf.Max(gb.size.z, 0.5f) : 0.5f;

            for (int i = 0; i < vecinas.Count; i++)
            {
                Bounds b = vecinas[i].Box;

                // Los pisos planos SI son vecinas: son lo que mas se encastra. Solo se descarta lo que
                // no tiene huella en el suelo.
                if (b.size.x < 0.05f && b.size.z < 0.05f) continue;
                if (b.size.x > refX * 10f || b.size.z > refZ * 10f) continue;

                // ★ LA ALTURA: FIJA A LA VECINA, NO AL FANTASMA ★
                // Se probo dibujar a la altura del fantasma y estaba mal: los puntos seguian a la pieza
                // que uno mueve, cuando lo que tienen que hacer es quedarse QUIETOS marcando los bordes
                // de lo que ya esta colocado. Ahora van sobre la cara superior de cada vecina, que es un
                // sitio fijo del mundo. Las colinas -- que era lo que mandaba anillos al cielo -- ya no
                // llegan hasta aca: las descarta el filtro de tamaño de arriba.
                float y = b.max.y;

                // Centros de los cuatro lados.
                Points.Add(new Vector3(b.center.x, y, b.max.z));
                Points.Add(new Vector3(b.center.x, y, b.min.z));
                Points.Add(new Vector3(b.max.x, y, b.center.z));
                Points.Add(new Vector3(b.min.x, y, b.center.z));

                // Y las cuatro esquinas, que son las que usa el encaje para cerrar un rincon en L.
                Points.Add(new Vector3(b.max.x, y, b.max.z));
                Points.Add(new Vector3(b.max.x, y, b.min.z));
                Points.Add(new Vector3(b.min.x, y, b.max.z));
                Points.Add(new Vector3(b.min.x, y, b.min.z));

                // 3 vecinas × 8 puntos = 24. Tope duro por si el índice crece.
                if (Points.Count >= NeighbourIndex.MaxNearest * 8) return;
            }
        }

        private static void EnsureDot()
        {
            if (_dot != null) return;

            // Círculo dibujado a mano: una textura de 16×16 con alfa radial. Es más barato que traer un
            // sprite y no depende de que el juego tenga uno disponible.
            const int size = 16;
            _dot = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };

            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    // Anillo, no disco: se ve el punto sin tapar lo que hay debajo.
                    float a = (d < r && d > r - 3f) ? 1f : 0f;
                    _dot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            _dot.Apply(false, false);
        }
    }
}
