using System;
using UnityEngine;
using SlimeCorralSpawn.Themes;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// El cartel de abajo mientras colocás algo: qué es, si cabe, y qué teclas hay.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Qué cambió y por qué.</b> Antes era un rectángulo negro con cuatro renglones del mismo tamaño y
    /// del mismo color. Todo pesaba igual, así que había que leerlo entero para encontrar el único dato
    /// que cambia de un instante a otro — <i>si la pieza entra ahí o no</i>. Ahora eso es una pastilla de
    /// color a la izquierda, que se ve sin leer.
    /// </para>
    /// <para>
    /// Los controles van como fichas separadas y no como una frase corrida: una lista de teclas es una
    /// tabla, no un párrafo, y en una frase hay que rastrear cuál de las palabras es la tecla.
    /// </para>
    /// <para>
    /// Y usa el tema del mod en vez de negro sobre negro: el menú, el editor de escena y esto son la misma
    /// herramienta, y hasta ahora no lo parecían.
    /// </para>
    /// </remarks>
    internal static class PlacementHud
    {
        private static GUIStyle _titulo;
        private static GUIStyle _estado;
        private static GUIStyle _tecla;
        private static GUIStyle _desc;
        private static int _temaVisto = -1;

        /// <summary>Una tecla y qué hace.</summary>
        internal struct Control
        {
            internal string Tecla;
            internal string Que;

            internal Control(string tecla, string que) { Tecla = tecla; Que = que; }
        }

        /// <summary>Dibuja el cartel. Devuelve su rectángulo por si hay que apilar algo encima.</summary>
        /// <param name="titulo">Qué se está colocando.</param>
        /// <param name="subtitulo">Detalle: tamaño, precio, escala… o vacío.</param>
        /// <param name="ok">Si la posición actual sirve.</param>
        /// <param name="estadoOk">Texto cuando sirve.</param>
        /// <param name="estadoMal">Texto cuando no.</param>
        /// <param name="controles">Las teclas, en el orden en que conviene leerlas.</param>
        internal static Rect Draw(string titulo, string subtitulo, bool ok,
                                  string estadoOk, string estadoMal, Control[] controles)
        {
            if(Event.current.type!=EventType.Repaint)return default;
            var line=new System.Text.StringBuilder(subtitulo);
            if(controles!=null)foreach(var control in controles)
            {
                if(line.Length>0)line.Append("     ");
                line.Append(control.Tecla).Append("  ").Append(control.Que);
            }
            CustomSlimes.RanchScreen.BuildOverlay.Show(titulo+"    /    "+(ok?estadoOk:estadoMal),line.ToString());
            return default;
        }

        /// <summary>La mira central, del color del estado.</summary>
        /// <remarks>
        /// Se pinta del mismo color que la pastilla a propósito: mientras apuntás estás mirando el centro
        /// de la pantalla, no el cartel de abajo. Así el "no cabe" llega sin bajar la vista.
        /// </remarks>
        internal static void DrawCrosshair(bool ok)
        {
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            Color c = ok ? new Color(0.35f, 1f, 0.5f, 0.95f) : new Color(1f, 0.35f, 0.35f, 0.95f);

            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(cx - 12f, cy - 1.5f, 24f, 3f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 1.5f, cy - 12f, 3f, 24f), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static void EnsureStyles()
        {
            // Los estilos guardan colores ya resueltos; si cambia el tema hay que rehacerlos o quedan
            // con los del tema anterior.
            if (_titulo != null && _temaVisto == SlimeTheme.Version) return;
            _temaVisto = SlimeTheme.Version;

            _titulo = new GUIStyle
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
            };
            _titulo.normal.textColor = SlimeTheme.Themed(SlimeTheme.TextWhite);

            _desc = new GUIStyle
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
            };
            _desc.normal.textColor = SlimeTheme.Themed(SlimeTheme.TextLightPink);

            _estado = new GUIStyle
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };

            _tecla = new GUIStyle
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
        }
    }
}
