using UnityEngine;

namespace SlimeCorralSpawn.Themes
{
    // Colores ya resueltos para el menú F5. No se pasan por la inversión de la paleta compartida.
    internal static class RanchMenuTheme
    {
        private const string ClassicPref = "scs_ui_classic";
        private static int _classic = -1;

        /// <summary>La GUI anterior (degradado crema, borde rosa, botones con barra). Config → Interfaz clásica.</summary>
        internal static bool Classic
        {
            get
            {
                if (_classic < 0)
                {
                    try { _classic = PlayerPrefs.GetInt(ClassicPref, 0); }
                    catch { _classic = 0; }
                }
                return _classic != 0;
            }
            set
            {
                _classic = value ? 1 : 0;
                try { PlayerPrefs.SetInt(ClassicPref, _classic); PlayerPrefs.Save(); } catch { }
            }
        }

        private static Color Pair(uint light, uint dark) => Rgb(SlimeTheme.DarkMode ? dark : light);
        private static Color Rgb(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        private static Color _accent=Rgb(0x288778);
        private static bool _night;
        internal static void ApplyBuilder(Color accent,bool dark)
        {
            if(_night==dark && _accent==accent)return;
            _night=dark;_accent=accent;
            SlimeTheme.RefreshPalette();
        }
        private static bool Night=>SlimeTheme.DarkMode||_night;
        internal static Color Shell=>Color.Lerp(Paper,_accent,.10f);
        internal static Color Paper=>Night?Rgb(0x1c2230):Rgb(0xfffbf0);
        internal static Color PaperTop=>Tile;
        internal static Color Tile=>Color.Lerp(Paper,_accent,Night?.17f:.10f);
        internal static Color Blush=>Color.Lerp(Paper,_accent,.23f);
        internal static Color Mint=>Color.Lerp(Paper,_accent,.16f);
        internal static Color Edge=>Color.Lerp(Paper,_accent,.28f);
        internal static Color Frame=>Color.Lerp(Paper,_accent,.45f);
        internal static Color Ink=>Night?Rgb(0xf3f5f7):Rgb(0x313541);
        internal static Color Muted=>Color.Lerp(Ink,Paper,.25f);
        internal static Color PinkInk=>TealInk;
        internal static Color TealInk=>Color.Lerp(Ink,_accent,.40f);
        internal static Color Rose=>Teal;
        internal static Color Teal=>Color.Lerp(Rgb(0x111d29),_accent,.54f);
        internal static Color Plum=>Color.Lerp(Rgb(0x322451),_accent,.29f);
        internal static Color Danger => Pair(0xa43950, 0x842f43);
        internal static Color OnAccent => Rgb(0xfff9f4);
        internal static bool Painting => Event.current.type == EventType.Repaint;
        internal static float Wave => Classic ? 0f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 1.15f);
        internal static float Bob => Classic ? 0f : Mathf.Sin(Time.unscaledTime * 2.1f) * 1.1f;

        internal static Rect Inset(Rect r, float d)
            => new Rect(r.x + d, r.y + d, r.width - 2f * d, r.height - 2f * d);

        internal static void Surface(Rect r, Color fill, Color edge, float radius = 10f, bool raised = false)
        {
            if (!Painting || r.width <= 0f || r.height <= 0f) return;
            if (Classic)
            {
                var prev = GUI.color;
                GUI.color = fill;
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                if (edge.a > 0f)
                {
                    GUI.color = edge;
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), Texture2D.whiteTexture);
                }
                GUI.color = prev;
                return;
            }
            if (raised)
                UICards.RoundRectRaw(new Rect(r.x, r.y + 2f, r.width, r.height),
                    new Color(0.08f, 0.04f, 0.12f, SlimeTheme.DarkMode ? 0.28f : 0.10f), radius);
            UICards.RoundRectRaw(r, fill, radius);
            if (raised && r.height < 90f)
            {
                UICards.TopSheen(r, Color.white, radius, 0.35f,
                    SlimeTheme.DarkMode ? 0.035f : 0.055f);
            }
            if (edge.a > 0f) UICards.RoundBorderRaw(r, edge, radius, raised ? 1.2f : 1f);
        }

        internal static void Panel(Rect r)
        {
            if (!Painting || r.width <= 0f || r.height <= 0f) return;
            if (Classic)
            {
                UIKit.Fill(new Rect(r.x + 7f, r.y + 9f, r.width, r.height), new Color(0f, 0f, 0f, 0.30f));
                Color top = Color.Lerp(Color.Lerp(SlimeTheme.BackgroundDark, Color.white, 0.10f), SlimeTheme.LightPink, 0.14f);
                Color bottom = Color.Lerp(Color.Lerp(SlimeTheme.BackgroundDark, Color.black, 0.05f), SlimeTheme.GlowCyan, 0.06f);
                UIKit.FillVGradient(r, top, bottom);
                SlimeDecor.Corner(r);
                Color border = SlimeTheme.PrimaryPink;
                UIKit.Fill(new Rect(r.x, r.y, r.width, 3f), border);
                UIKit.Fill(new Rect(r.x, r.yMax - 3f, r.width, 3f), border);
                UIKit.Fill(new Rect(r.x, r.y, 3f, r.height), border);
                UIKit.Fill(new Rect(r.xMax - 3f, r.y, 3f, r.height), border);
                UIKit.Fill(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, 1f), new Color(1f, 1f, 1f, 0.13f));
                return;
            }
            float radius=Mathf.Min(17f,r.height*.33f);
            UICards.RoundRectRaw(new Rect(r.x,r.y+4f,r.width,r.height),
                new Color(.05f,.08f,.13f,Night?.32f:.14f),radius);
            UICards.RoundRectRaw(r,Paper,radius);
            UICards.RoundBorderRaw(r,Edge,radius,1f);
        }

        // Es el color del texto, no un multiplicador sobre texto ya teñido en el GUIStyle.
        internal static void Label(Rect r, string text, GUIStyle style, Color ink, int minSize = 10)
        {
            if (!Painting || r.width <= 0f || r.height <= 0f) return;
            var content = new GUIContent(text);
            var oldInk = style.normal.textColor;
            var oldColor = GUI.color;
            int oldSize = style.fontSize;
            try
            {
                if (!style.wordWrap && minSize > 0)
                    while (style.fontSize > minSize && style.CalcSize(content).x > r.width)
                        style.fontSize--;
                GUI.color = Color.white;
                style.normal.textColor = ink;
                GUI.Label(r, content, style);
            }
            finally
            {
                style.fontSize = oldSize;
                style.normal.textColor = oldInk;
                GUI.color = oldColor;
            }
        }

        internal static float Luminance(Color color)
        {
            static float Linear(float v) => v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            return 0.2126f * Linear(color.r) + 0.7152f * Linear(color.g) + 0.0722f * Linear(color.b);
        }

        internal static Color ContrastText(Color background)
        {
            var dark = Rgb(0x181321);
            float l = Luminance(background);
            float onLight = (Luminance(OnAccent) + 0.05f) / (l + 0.05f);
            float onDark = (l + 0.05f) / (Luminance(dark) + 0.05f);
            return onLight >= onDark ? OnAccent : dark;
        }

        internal static void Mascot(Rect r)
        {
            if (!Painting || Classic) return;
            Surface(r, Blush, Frame, r.height * 0.5f);
            var body = new Rect(r.x + 7f, r.y + 11f, r.width - 14f, r.height - 17f);
            UICards.RoundRectRaw(body, Rgb(0xf4779d), 13f);
            UICards.RoundRectRaw(new Rect(body.center.x - 6, body.y - 4, 12, 14), Rgb(0xf4779d), 6f);
            UICards.RoundRectRaw(new Rect(body.x + 5, body.y + 4, 8, 3), Rgb(0xffc4d2), 2f);
            var face = Rgb(0x64233d);
            UICards.RoundRectRaw(new Rect(body.center.x - 8, body.center.y - 1, 3, 4), face, 2f);
            UICards.RoundRectRaw(new Rect(body.center.x + 5, body.center.y - 1, 3, 4), face, 2f);
            UICards.RoundRectRaw(new Rect(body.center.x - 3, body.center.y + 3, 6, 4), face, 2f);
        }
    }
}
