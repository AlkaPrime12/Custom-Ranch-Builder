using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppRegion = Il2CppMonomiPark.SlimeRancher.Regions.Region;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Dibuja las cajas de las regiones del juego, para ver dónde empieza y termina cada zona.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Por qué regiones y no zonas.</b> Una <c>ZoneDefinition</c> es un asset: no tiene forma ni
    /// posición. Lo que sí tiene límites reales es la <c>Region</c> — cada una expone un <c>Bounds</c>, y
    /// son justamente las celdas que el juego usa para decidir en qué zona estás (el
    /// <c>PlayerZoneTracker</c> reacciona a <c>OnRegionsChanged</c>). O sea que sus bordes SON los
    /// bordes donde cambia la música.
    /// </para>
    /// <para>
    /// La región donde está el jugador se pinta distinto: sin eso, un montón de cajas del mismo color no
    /// dice nada sobre dónde está uno parado.
    /// </para>
    /// </remarks>
    public static class ZoneBoundsOverlay
    {
        /// <summary>Si está encendido el dibujo.</summary>
        public static bool Enabled { get; private set; }

        /// <summary>Hasta qué distancia se dibujan cajas.</summary>
        /// <remarks>
        /// Las regiones cubren el mapa entero; sin tope se dibujarían cientos de cajas superpuestas y no
        /// se vería nada. Este radio deja ver la propia y las vecinas, que es lo que importa.
        /// </remarks>
        private const float MaxDistance = 90f;

        private static readonly List<Il2CppRegion> Regiones = new List<Il2CppRegion>();
        private static Texture2D _tex;
        private static float _proximaBusqueda;

        /// <summary>Enciende o apaga el dibujo.</summary>
        public static void Toggle()
        {
            Enabled = !Enabled;

            if (Enabled)
            {
                _proximaBusqueda = 0f;   // que rebusque ya, no dentro de unos segundos
                Refresh();
            }
            else
            {
                Regiones.Clear();
            }

            ModEntry.LogInfo(Enabled
                ? $"[Zonas] vista de limites encendida ({Regiones.Count} regiones)."
                : "[Zonas] vista de limites apagada.");
        }

        /// <summary>Vuelve a buscar las regiones de la escena.</summary>
        private static void Refresh()
        {
            Regiones.Clear();

            try
            {
                var todas = Resources.FindObjectsOfTypeAll<Il2CppRegion>();
                if (todas == null) return;

                for (int i = 0; i < todas.Length; i++)
                {
                    var r = todas[i];
                    if (r == null) continue;

                    // Las que están en un prefab y no en la escena no tienen posición útil: dibujarlas
                    // pondría cajas en el origen del mundo.
                    try
                    {
                        var go = r.gameObject;
                        if (go == null || !go.scene.IsValid() || string.IsNullOrEmpty(go.scene.name)) continue;
                    }
                    catch { continue; }

                    Regiones.Add(r);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ZoneBoundsOverlay.Refresh", ex); }
        }

        /// <summary>Dibuja. Lo llama el OnGUI global.</summary>
        public static void Draw()
        {
            if (!Enabled) return;

            var cam = ModEntry.GetMainCamera();
            if (cam == null) return;

            // Las regiones no se crean ni destruyen a cada rato, pero sí al cambiar de zona. Rebuscar
            // cada pocos segundos evita quedarse dibujando cajas de una escena ya descargada.
            if (Time.unscaledTime >= _proximaBusqueda)
            {
                _proximaBusqueda = Time.unscaledTime + 6f;
                Refresh();
            }

            if (Regiones.Count == 0) return;

            EnsureTex();

            Vector3 ojo;
            try { ojo = cam.transform.position; }
            catch { return; }

            int dibujadas = 0;

            // Dos pasadas: primero la region que te contiene y despues las vecinas. Con una sola pasada,
            // el tope podia gastarse en cajas lejanas y dejar sin dibujar justo la unica que importa.
            for (int pasada = 0; pasada < 2; pasada++)
            for (int i = 0; i < Regiones.Count; i++)
            {
                var r = Regiones[i];
                if (r == null) continue;

                Bounds b;
                try { b = r.Bounds; }
                catch { continue; }

                if (b.size.sqrMagnitude < 1f) continue;

                bool dentro = b.Contains(ojo);
                if (dentro != (pasada == 0)) continue;

                // ★ POR QUE SE DIBUJA TAN POCO ★
                // Con 260 m y hasta 24 cajas, la pantalla quedaba tapada de lineas: las regiones se
                // solapan y cubren el mapa entero, asi que "ver los limites" terminaba siendo ver una
                // maraña azul. Lo que sirve es la caja donde ESTAS parado y las que tenes al lado.
                if (!dentro && b.SqrDistance(ojo) > MaxDistance * MaxDistance) continue;

                DrawBox(cam, b, dentro
                    ? new Color(1f, 0.55f, 0.12f, 0.95f)    // donde estás parado
                    : new Color(0.35f, 0.85f, 1f, 0.45f));  // las vecinas

                if (++dibujadas > 4) break;   // tope: más que esto es una maraña ilegible
            }

            // El nombre de la zona: saber que hay un borde ahí no sirve si no se sabe de qué zona.
            var zona = MusicApplier.CurrentZone;

            if (zona != null)
            {
                string nombre;
                try { nombre = ZoneMusicCatalog.PrettyName(zona); }
                catch { nombre = zona.name; }

                var prevC = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.Label(new Rect(14f, Screen.height - 46f, 520f, 30f), new GUIContent(string.Format(Loc.T("mus_current_zone"), nombre)));
                GUI.color = prevC;
            }
        }

        private static void DrawBox(Camera cam, Bounds b, Color col)
        {
            Vector3 mn = b.min, mx = b.max;

            // Las ocho esquinas, en el orden en que las espera el listado de aristas de abajo.
            Vector3[] c =
            {
                new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z),
                new Vector3(mx.x, mn.y, mx.z), new Vector3(mn.x, mn.y, mx.z),
                new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z),
                new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z),
            };

            for (int i = 0; i < 4; i++)
            {
                DrawEdge(cam, c[i], c[(i + 1) % 4], col);               // suelo
                DrawEdge(cam, c[i + 4], c[((i + 1) % 4) + 4], col);     // techo
                DrawEdge(cam, c[i], c[i + 4], col);                     // columnas
            }
        }

        private static void DrawEdge(Camera cam, Vector3 a, Vector3 b, Color col)
        {
            Vector3 sa, sb;
            try { sa = cam.WorldToScreenPoint(a); sb = cam.WorldToScreenPoint(b); }
            catch { return; }

            // Detrás de la cámara las coordenadas se invierten y la línea cruzaría toda la pantalla.
            if (sa.z <= 0f || sb.z <= 0f) return;

            DrawLine(new Vector2(sa.x, Screen.height - sa.y), new Vector2(sb.x, Screen.height - sb.y), col);
        }

        private static void DrawLine(Vector2 a, Vector2 b, Color color)
        {
            Matrix4x4 m = GUI.matrix;
            Vector2 d = b - a;

            float largo = d.magnitude;
            if (largo < 0.5f || largo > 20000f) return;   // degenerada o disparada: no aporta nada

            var prev = GUI.color;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - 1f, largo, 2f), _tex);
            GUI.matrix = m;
            GUI.color = prev;
        }

        private static void EnsureTex()
        {
            if (_tex != null) return;

            _tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _tex.SetPixel(0, 0, Color.white);
            _tex.Apply(false, false);
        }

        /// <summary>Apaga y suelta todo al salir de la partida.</summary>
        public static void Reset()
        {
            Enabled = false;
            Regiones.Clear();
            _proximaBusqueda = 0f;
        }
    }
}
