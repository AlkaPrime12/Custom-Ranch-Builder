using UnityEngine;

namespace SlimeCorralSpawn.Themes
{
    /// <summary>Decoraciones estilo Slime Rancher: manchas, gotas, slimes que caminan, luces, stickers.
    /// Todo con texturas cacheadas (un blob + un splat). Se pinta en marcos y orillas para no tapar texto.</summary>
    public static class SlimeDecor
    {
        static readonly Color Honey = new Color(0.98f, 0.78f, 0.22f, 1f);
        static readonly Color Lime = new Color(0.42f, 0.84f, 0.28f, 1f);
        static readonly Color Grape = new Color(0.66f, 0.40f, 0.88f, 1f);
        static readonly Color Tabby = new Color(0.95f, 0.62f, 0.22f, 1f);
        static readonly Color Cotton = new Color(0.98f, 0.78f, 0.90f, 1f);
        static readonly Color Boom = new Color(0.22f, 0.22f, 0.26f, 1f);
        static readonly Color Phosphor = new Color(0.55f, 0.95f, 0.62f, 1f);
        static readonly Color Puddle = new Color(0.94f, 0.36f, 0.52f, 1f);

        static readonly Color[] Palette =
        {
            new Color(0.94f, 0.36f, 0.52f, 1f),
            new Color(0.13f, 0.70f, 0.78f, 1f),
            Honey, Lime, Grape, Tabby, Cotton, Phosphor
        };

        static Texture2D _blob;
        static Texture2D _splat;

        static Texture2D Blob()
        {
            if (_blob != null) return _blob;
            _blob = MakeWobble(96, 7, 0.78f, 0.20f, 0.18f);
            return _blob;
        }

        static Texture2D Splat()
        {
            if (_splat != null) return _splat;
            _splat = MakeWobble(96, 21, 0.55f, 0.42f, 0.28f);
            return _splat;
        }

        static Texture2D MakeWobble(int s, int seed, float min, float span, float fall)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[s * s];
            var rnd = new System.Random(seed);
            float[] wob = new float[24];
            for (int i = 0; i < wob.Length; i++) wob[i] = min + (float)rnd.NextDouble() * span;
            float half = s / 2f;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float t = (ang + Mathf.PI) / (2f * Mathf.PI) * wob.Length;
                    int i0 = ((int)t) % wob.Length;
                    int i1 = (i0 + 1) % wob.Length;
                    float edge = Mathf.Lerp(wob[i0], wob[i1], t - Mathf.Floor(t));
                    float a = Mathf.Clamp01((edge - d) / fall);
                    a *= a;
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }

        static void DrawBlob(Rect r, Color tint)
        {
            var prev = GUI.color;
            GUI.color = SlimeTheme.Themed(tint);
            GUI.DrawTexture(r, Blob(), ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        static void DrawSplat(Rect r, Color tint)
        {
            var prev = GUI.color;
            GUI.color = SlimeTheme.Themed(tint);
            GUI.DrawTexture(r, Splat(), ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        static void FillRaw(Rect r, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        static Color Tint(Color c, float a) => new Color(c.r, c.g, c.b, a);
        static Color Pick(int i) => Palette[i % Palette.Length];
        static float T => Time.unscaledTime;

        public static void Drop(float cx, float cy, float radius, Color tint)
            => DrawBlob(new Rect(cx - radius, cy - radius, radius * 2f, radius * 2f), tint);

        public static void Corner(Rect panel)
        {
            float t = T;
            float breathe = 1f + 0.05f * Mathf.Sin(t * 0.9f);
            float s = Mathf.Clamp(Mathf.Min(panel.width, panel.height) * 0.55f, 70f, 140f) * breathe;
            var pink = SlimeTheme.PrimaryPink;
            var cyan = SlimeTheme.GlowCyan;
            float b2 = 1f + 0.06f * Mathf.Sin(t * 1.1f + 1.7f);
            DrawBlob(new Rect(panel.xMax - s * 0.62f, panel.yMax - s * 0.62f, s, s), Tint(pink, 0.22f));
            DrawBlob(new Rect(panel.x - s * 0.42f, panel.y - s * 0.42f, s * 0.78f * b2, s * 0.78f * b2), Tint(cyan, 0.18f));
            DrawBlob(new Rect(panel.xMax - s * 0.50f, panel.y - s * 0.44f, s * 0.70f, s * 0.70f), Tint(Honey, 0.16f));
            DrawBlob(new Rect(panel.x - s * 0.44f, panel.yMax - s * 0.52f, s * 0.86f * b2, s * 0.86f * b2), Tint(pink, 0.18f));
            float sl = s * 0.58f * (1f + 0.07f * Mathf.Sin(t * 0.7f + 0.4f));
            DrawBlob(new Rect(panel.x - sl * 0.55f, panel.y + panel.height * 0.38f, sl, sl), Tint(cyan, 0.14f));
            DrawBlob(new Rect(panel.xMax - sl * 0.48f, panel.y + panel.height * 0.62f, sl * 0.95f, sl * 0.95f), Tint(Lime, 0.14f));
            Splats(panel, t, pink, cyan);
            EdgeDrips(panel, pink, cyan);
            FallingDrops(panel, t, pink, cyan);
            Bubbles(panel, t);
        }

        static void Splats(Rect p, float t, Color a, Color b)
        {
            float[,] sp =
            {
                { 0.06f, 0.16f, 7.5f }, { 0.93f, 0.24f, 6.5f }, { 0.10f, 0.55f, 5.8f },
                { 0.90f, 0.47f, 7.0f }, { 0.15f, 0.86f, 6.2f }, { 0.86f, 0.79f, 8.0f },
                { 0.50f, 0.05f, 5.5f }, { 0.42f, 0.95f, 6.0f }, { 0.28f, 0.08f, 4.8f },
                { 0.72f, 0.12f, 5.2f }, { 0.04f, 0.72f, 6.4f }, { 0.96f, 0.68f, 5.6f },
            };
            for (int i = 0; i < sp.GetLength(0); i++)
            {
                float pulse = 0.88f + 0.14f * Mathf.Sin(t * 1.2f + i * 0.9f);
                float r = sp[i, 2] * pulse;
                DrawSplat(new Rect(p.x + p.width * sp[i, 0] - r, p.y + p.height * sp[i, 1] - r, r * 2.2f, r * 2f),
                    Tint((i % 2 == 0) ? a : b, 0.16f));
            }
        }

        static void FallingDrops(Rect p, float t, Color a, Color b)
        {
            float[] fx = { 0.10f, 0.22f, 0.37f, 0.51f, 0.64f, 0.79f, 0.91f };
            float[] spd = { 0.14f, 0.09f, 0.17f, 0.11f, 0.08f, 0.15f, 0.07f };
            for (int i = 0; i < fx.Length; i++)
            {
                float ph = Mathf.Repeat(t * spd[i] + i * 0.41f, 1f);
                float y = Mathf.Lerp(p.y + 4f, p.yMax - 6f, ph * ph);
                float stretch = 1f + ph * 2.1f;
                float w = 6.5f, hgt = 9f * stretch;
                float alpha = 0.22f * Mathf.Sin(ph * Mathf.PI);
                DrawBlob(new Rect(p.x + p.width * fx[i] - w * 0.5f, y - hgt * 0.5f, w, hgt),
                    Tint((i % 2 == 0) ? a : b, alpha));
            }
        }

        static void Bubbles(Rect p, float t)
        {
            float[] bx = { 0.18f, 0.34f, 0.52f, 0.68f, 0.84f };
            float[] spd = { 0.055f, 0.04f, 0.07f, 0.048f, 0.062f };
            float[] rad = { 5.5f, 7.5f, 4.5f, 6.5f, 5f };
            for (int i = 0; i < bx.Length; i++)
            {
                float ph = Mathf.Repeat(t * spd[i] + i * 0.37f, 1f);
                float by = Mathf.Lerp(p.yMax - 10f, p.y + 24f, ph);
                float alpha = 0.14f * Mathf.Sin(ph * Mathf.PI);
                float wob = Mathf.Sin(t * 1.3f + i) * 8f;
                DrawBlob(new Rect(p.x + p.width * bx[i] + wob - rad[i], by - rad[i], rad[i] * 2f, rad[i] * 2f),
                    Tint(Pick(i + 2), alpha));
            }
        }

        static void EdgeDrips(Rect p, Color a, Color b)
        {
            float t = T;
            float[] xs = { 0.12f, 0.28f, 0.44f, 0.58f, 0.72f, 0.86f };
            for (int i = 0; i < xs.Length; i++)
            {
                float px = p.x + p.width * xs[i];
                float wob = 0.5f + 0.5f * Mathf.Sin(t * 1.6f + i);
                Color c = (i % 2 == 0) ? a : b;
                DrawBlob(new Rect(px - 5f, p.y - 2f, 10f, 16f + wob * 7f), Tint(c, 0.22f));
                float px2 = p.x + p.width * (1f - xs[i]);
                DrawBlob(new Rect(px2 - 5f, p.yMax - 14f - wob * 5f, 10f, 16f + wob * 6f),
                    Tint((i % 2 == 0) ? b : a, 0.18f));
            }
        }

        /// <summary>Manchones bien visibles en un panel plano (esquinas, orillas, brochazos).</summary>
        public static void PaintStains(Rect p)
        {
            if (p.width < 40f || p.height < 30f) return;
            float t = T;
            float[,] sp =
            {
                { 0.03f, 0.08f, 38f }, { 0.97f, 0.07f, 32f }, { 0.06f, 0.94f, 46f },
                { 0.95f, 0.92f, 40f }, { 0.16f, 0.03f, 22f }, { 0.80f, 0.97f, 26f },
                { 0.01f, 0.42f, 28f }, { 0.99f, 0.55f, 24f }, { 0.50f, 0.98f, 34f },
                { 0.32f, 0.04f, 16f }, { 0.62f, 0.05f, 14f }, { 0.90f, 0.20f, 20f },
                { 0.12f, 0.22f, 18f }, { 0.88f, 0.78f, 22f }, { 0.22f, 0.88f, 20f },
                { 0.08f, 0.68f, 16f }, { 0.93f, 0.36f, 18f }, { 0.40f, 0.02f, 12f },
            };
            for (int i = 0; i < sp.GetLength(0); i++)
            {
                float pulse = 0.94f + 0.08f * Mathf.Sin(t * 0.65f + i * 1.1f);
                float r = sp[i, 2] * pulse;
                float a = 0.28f + (i % 4) * 0.06f;
                var rect = new Rect(p.x + p.width * sp[i, 0] - r, p.y + p.height * sp[i, 1] - r, r * 2.2f, r * 1.75f);
                if ((i % 3) == 0) DrawSplat(rect, Tint(Pick(i), a));
                else DrawBlob(rect, Tint(Pick(i), a));
            }
            DrawSplat(new Rect(p.x + p.width * 0.08f, p.yMax - 34f, p.width * 0.42f, 28f), Tint(Puddle, 0.30f));
            DrawSplat(new Rect(p.x + p.width * 0.52f, p.yMax - 24f, p.width * 0.36f, 20f), Tint(SlimeTheme.GlowCyan, 0.26f));
            DrawBlob(new Rect(p.x + p.width * 0.70f, p.yMax - 18f, p.width * 0.22f, 14f), Tint(Honey, 0.22f));
            LongDrips(p);
        }

        static void LongDrips(Rect p)
        {
            float t = T;
            float[] xs = { 0.07f, 0.19f, 0.31f, 0.48f, 0.63f, 0.77f, 0.91f };
            for (int i = 0; i < xs.Length; i++)
            {
                float len = 18f + 14f * (0.5f + 0.5f * Mathf.Sin(t * 1.4f + i));
                float x = p.x + p.width * xs[i];
                DrawBlob(new Rect(x - 4.5f, p.y - 1f, 9f, len), Tint(Pick(i), 0.34f));
                Drop(x, p.y + len - 2f, 5.5f, Tint(Pick(i), 0.40f));
            }
        }

        public static void FramePaint(Rect p)
        {
            if (p.width < 24f) return;
            DrawSplat(new Rect(p.x - 6f, p.y - 6f, 48f, 40f), Tint(Puddle, 0.38f));
            DrawSplat(new Rect(p.xMax - 40f, p.y - 8f, 44f, 36f), Tint(Honey, 0.32f));
            DrawSplat(new Rect(p.x - 8f, p.yMax - 36f, 52f, 44f), Tint(SlimeTheme.GlowCyan, 0.36f));
            DrawSplat(new Rect(p.xMax - 44f, p.yMax - 34f, 48f, 40f), Tint(Lime, 0.32f));
            Drop(p.x + p.width * 0.5f, p.yMax - 10f, 12f, Tint(Grape, 0.28f));
            DrawBlob(new Rect(p.x + 8f, p.yMax - 26f, 64f, 20f), Tint(Puddle, 0.24f));
            Tape(p.x + 10f, p.y + 6f, 54f, 12f, 18f, Tint(Cotton, 0.55f));
            Tape(p.xMax - 58f, p.yMax - 16f, 48f, 11f, -14f, Tint(Honey, 0.50f));
        }

        public static void Sparkles(Rect r)
        {
            if (r.width < 20f) return;
            float t = T;
            float[,] sp =
            {
                { 0.14f, 0.28f }, { 0.28f, 0.62f }, { 0.41f, 0.22f }, { 0.55f, 0.70f },
                { 0.67f, 0.30f }, { 0.78f, 0.58f }, { 0.88f, 0.24f }, { 0.33f, 0.80f },
                { 0.08f, 0.50f }, { 0.61f, 0.48f },
            };
            for (int i = 0; i < sp.GetLength(0); i++)
            {
                float tw = 0.20f + 0.80f * Mathf.Max(0f, Mathf.Sin(t * 2.4f + i * 1.5f));
                float s = 2.4f + (i % 3);
                Star(r.x + r.width * sp[i, 0], r.y + r.height * sp[i, 1], s, new Color(1f, 0.95f, 0.72f, tw * 0.85f));
            }
        }

        static void Star(float cx, float cy, float s, Color c)
        {
            FillRaw(new Rect(cx - s, cy - 0.8f, s * 2f, 1.6f), c);
            FillRaw(new Rect(cx - 0.8f, cy - s, 1.6f, s * 2f), c);
            FillRaw(new Rect(cx - s * 0.65f, cy - s * 0.65f, s * 1.3f, 1.2f), c);
        }

        public static void MiniSlime(Rect r, Color body, float bounce, float alpha = 1f)
        {
            if (r.width < 8f || r.height < 8f || alpha < 0.04f) return;
            var bodyR = new Rect(r.x, r.y + Mathf.Max(0f, bounce), r.width, Mathf.Max(6f, r.height - bounce));
            DrawBlob(bodyR, Tint(body, 0.95f * alpha));
            DrawBlob(new Rect(bodyR.x + bodyR.width * 0.16f, bodyR.y + bodyR.height * 0.10f,
                bodyR.width * 0.40f, bodyR.height * 0.34f), new Color(1f, 1f, 1f, 0.42f * alpha));
            var face = new Color(0.26f, 0.10f, 0.16f, 0.95f * alpha);
            float eye = Mathf.Max(2.4f, bodyR.width * 0.13f);
            UICards.RoundRectRaw(new Rect(bodyR.center.x - eye * 2.2f, bodyR.center.y - eye * 0.15f, eye, eye * 1.2f), face, eye * 0.5f);
            UICards.RoundRectRaw(new Rect(bodyR.center.x + eye * 0.8f, bodyR.center.y - eye * 0.15f, eye, eye * 1.2f), face, eye * 0.5f);
            UICards.RoundRectRaw(new Rect(bodyR.center.x - eye * 0.75f, bodyR.center.y + eye * 0.95f, eye * 1.5f, eye * 0.55f), face, eye * 0.4f);
            DrawBlob(new Rect(bodyR.center.x - 3f, bodyR.y - 6f, 6f, 9f), Tint(body, 0.85f * alpha));
        }

        public static void Wander(Rect lane)
        {
            if (lane.width < 40f) return;
            float t = T;
            WalkOnce(lane, t, 0f, 11f, 8.5f, SlimeTheme.PrimaryPink, 26f, false);
            WalkOnce(lane, t, 4.2f, 14f, 7.2f, SlimeTheme.GlowCyan, 22f, true);
            WalkOnce(lane, t, 8.0f, 16f, 6.4f, Honey, 20f, false);
            WalkOnce(lane, t, 1.6f, 18f, 9.0f, Lime, 18f, true);
        }

        static void WalkOnce(Rect lane, float t, float delay, float period, float walk, Color body, float size, bool reverse)
        {
            float local = Mathf.Repeat(t - delay, period);
            if (local > walk) return;
            float u = local / walk;
            float fade = Mathf.Sin(u * Mathf.PI);
            if (fade < 0.06f) return;
            float x = reverse
                ? Mathf.Lerp(lane.xMax - size * 0.15f, lane.x - size, u)
                : Mathf.Lerp(lane.x - size, lane.xMax - size * 0.15f, u);
            float bob = (1f - Mathf.Abs(Mathf.Sin(u * 20f))) * 3.6f;
            MiniSlime(new Rect(x, lane.y + 1f, size, lane.height - 2f), body, bob, fade);
            if (u > 0.10f)
            {
                float dir = reverse ? 1f : -1f;
                Drop(x + dir * size * 0.75f, lane.yMax - 5f, 2.8f, Tint(body, 0.28f * fade));
                Drop(x + dir * size * 1.15f, lane.yMax - 4f, 2.1f, Tint(body, 0.18f * fade));
                Drop(x + dir * size * 1.55f, lane.yMax - 5.5f, 1.7f, Tint(body, 0.12f * fade));
            }
        }

        public static void Peek(Rect bar)
        {
            if (bar.width < 40f) return;
            PeekAt(bar, 0f, 16f, 3.4f, Honey, 72f);
            PeekAt(bar, 7f, 19f, 3.0f, Grape, bar.width * 0.42f);
            PeekAt(bar, 12f, 22f, 2.6f, Cotton, bar.width * 0.70f);
        }

        static void PeekAt(Rect bar, float delay, float period, float dur, Color body, float xOff)
        {
            float local = Mathf.Repeat(T - delay, period);
            if (local > dur) return;
            float u = local / dur;
            float rise = Mathf.Sin(u * Mathf.PI);
            MiniSlime(new Rect(bar.x + xOff, bar.y - 10f + (1f - rise) * 18f, 22f, 22f), body, 1f - rise, rise);
        }

        /// <summary>Goo que envuelve el cascarón del menú (esquinas y costados).</summary>
        public static void ShellGoo(Rect menu)
        {
            float t = T;
            float s = 92f + 6f * Mathf.Sin(t * 0.8f);
            DrawSplat(new Rect(menu.x - 28f, menu.y - 24f, s, s * 0.9f), Tint(Puddle, 0.42f));
            DrawSplat(new Rect(menu.xMax - s + 26f, menu.y - 22f, s * 0.95f, s * 0.85f), Tint(Honey, 0.36f));
            DrawSplat(new Rect(menu.x - 30f, menu.yMax - s + 28f, s * 1.05f, s), Tint(SlimeTheme.GlowCyan, 0.40f));
            DrawSplat(new Rect(menu.xMax - s + 22f, menu.yMax - s + 26f, s, s * 0.95f), Tint(Lime, 0.38f));
            DrawBlob(new Rect(menu.x - 18f, menu.y + menu.height * 0.28f, 44f, 54f), Tint(Grape, 0.28f));
            DrawBlob(new Rect(menu.xMax - 26f, menu.y + menu.height * 0.52f, 48f, 58f), Tint(Tabby, 0.26f));
            DrawBlob(new Rect(menu.x + menu.width * 0.38f, menu.yMax - 22f, 90f, 28f), Tint(Puddle, 0.32f));
            DrawBlob(new Rect(menu.x + menu.width * 0.62f, menu.yMax - 18f, 70f, 22f), Tint(Phosphor, 0.24f));
        }

        /// <summary>Cinta washi inclinada (sticker de papel).</summary>
        static void Tape(float x, float y, float w, float h, float tiltDeg, Color c)
        {
            var prev = GUI.matrix;
            try
            {
                GUIUtility.RotateAroundPivot(tiltDeg, new Vector2(x + w * 0.5f, y + h * 0.5f));
                FillRaw(new Rect(x, y, w, h), SlimeTheme.Themed(c));
                FillRaw(new Rect(x, y, w, 1.2f), new Color(1f, 1f, 1f, 0.28f));
            }
            finally { GUI.matrix = prev; }
        }

        static void Heart(float cx, float cy, float s, Color c, float a)
        {
            DrawBlob(new Rect(cx - s * 0.95f, cy - s * 0.45f, s * 0.95f, s * 0.85f), Tint(c, a));
            DrawBlob(new Rect(cx - s * 0.05f, cy - s * 0.45f, s * 0.95f, s * 0.85f), Tint(c, a));
            DrawBlob(new Rect(cx - s * 0.55f, cy - s * 0.05f, s * 1.1f, s * 0.95f), Tint(c, a));
        }

        static void Flower(float cx, float cy, float s, Color petal, Color center)
        {
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f * Mathf.Deg2Rad + T * 0.15f;
                Drop(cx + Mathf.Cos(ang) * s * 0.55f, cy + Mathf.Sin(ang) * s * 0.55f, s * 0.42f, Tint(petal, 0.72f));
            }
            Drop(cx, cy, s * 0.38f, Tint(center, 0.90f));
        }

        static void GrassTuft(float x, float y, float h, Color c)
        {
            for (int i = 0; i < 4; i++)
            {
                float wob = Mathf.Sin(T * 2.2f + i) * 2.2f;
                FillRaw(new Rect(x + i * 3.2f + wob * 0.15f, y - h + i * 1.1f, 2.1f, h - i * 1.8f), SlimeTheme.Themed(Tint(c, 0.55f)));
            }
            Drop(x + 5f, y - 2f, 6f, Tint(c, 0.35f));
        }

        static void Plort(float cx, float cy, float r, Color c, float a)
        {
            DrawBlob(new Rect(cx - r, cy - r, r * 2f, r * 2f), Tint(c, a));
            DrawBlob(new Rect(cx - r * 0.35f, cy - r * 0.45f, r * 0.7f, r * 0.55f), new Color(1f, 1f, 1f, 0.45f * a));
        }

        static void Lights(Rect bar)
        {
            int n = 9;
            float t = T;
            for (int i = 0; i < n; i++)
            {
                float u = (i + 0.5f) / n;
                float swing = Mathf.Sin(t * 1.7f + i * 0.9f) * 3.5f;
                float x = bar.x + bar.width * u + swing;
                float hang = 7f + (i % 3) * 3.5f;
                FillRaw(new Rect(x, bar.y, 1.3f, hang), new Color(0.35f, 0.28f, 0.22f, 0.45f));
                float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(t * 3.2f + i * 1.1f));
                Drop(x, bar.y + hang, 5.2f, Tint(Pick(i), 0.55f + 0.35f * pulse));
            }
        }

        static void Stitch(Rect r)
        {
            var c = SlimeTheme.Themed(Tint(Puddle, 0.28f));
            DashH(r.x + 8f, r.y + 3f, r.width - 16f, c);
            DashH(r.x + 8f, r.yMax - 4f, r.width - 16f, c);
            DashV(r.x + 3f, r.y + 8f, r.height - 16f, c);
            DashV(r.xMax - 4f, r.y + 8f, r.height - 16f, c);
        }

        static void DashH(float x, float y, float w, Color c)
        {
            for (float i = 0; i < w; i += 8f)
                FillRaw(new Rect(x + i, y, 4.5f, 1.4f), c);
        }

        static void DashV(float x, float y, float h, Color c)
        {
            for (float i = 0; i < h; i += 8f)
                FillRaw(new Rect(x, y + i, 1.4f, 4.5f), c);
        }

        static void Speckles(Rect p)
        {
            // Puntitos de papel, posiciones fijas.
            float[,] sp =
            {
                { 0.07f, 0.12f }, { 0.18f, 0.31f }, { 0.29f, 0.08f }, { 0.41f, 0.44f },
                { 0.53f, 0.19f }, { 0.64f, 0.37f }, { 0.76f, 0.11f }, { 0.88f, 0.28f },
                { 0.11f, 0.58f }, { 0.23f, 0.71f }, { 0.35f, 0.63f }, { 0.48f, 0.80f },
                { 0.61f, 0.69f }, { 0.73f, 0.84f }, { 0.85f, 0.61f }, { 0.93f, 0.75f },
                { 0.15f, 0.90f }, { 0.44f, 0.93f }, { 0.67f, 0.51f }, { 0.81f, 0.42f },
            };
            for (int i = 0; i < sp.GetLength(0); i++)
            {
                float s = 1.6f + (i % 3) * 0.7f;
                FillRaw(new Rect(p.x + p.width * sp[i, 0], p.y + p.height * sp[i, 1], s, s),
                    SlimeTheme.Themed(Tint(Pick(i), 0.18f)));
            }
        }

        static void Sleeping(Rect viewport)
        {
            float bob = 1.2f + Mathf.Sin(T * 1.4f) * 1.1f;
            var r = new Rect(viewport.x + 10f, viewport.yMax - 34f - bob, 30f, 26f);
            MiniSlime(r, Cotton, 0.4f, 0.95f);
            float z = 0.55f + 0.45f * Mathf.Sin(T * 2.0f);
            Drop(r.xMax + 2f, r.y - 4f, 3.2f, Tint(Cotton, 0.45f * z));
            Drop(r.xMax + 9f, r.y - 12f, 4.2f, Tint(Cotton, 0.35f * z));
            Drop(r.xMax + 16f, r.y - 20f, 5.0f, Tint(Cotton, 0.25f * z));
        }

        static void Climb(Rect viewport)
        {
            float t = T;
            ClimbOnce(viewport, t, 0f, 13f, 9f, Phosphor, true);
            ClimbOnce(viewport, t, 6.5f, 17f, 8f, Tabby, false);
        }

        static void ClimbOnce(Rect viewport, float t, float delay, float period, float walk, Color body, bool up)
        {
            float local = Mathf.Repeat(t - delay, period);
            if (local > walk) return;
            float u = local / walk;
            float fade = Mathf.Sin(u * Mathf.PI);
            if (fade < 0.07f) return;
            float y = up
                ? Mathf.Lerp(viewport.yMax - 24f, viewport.y + 8f, u)
                : Mathf.Lerp(viewport.y + 8f, viewport.yMax - 24f, u);
            float x = viewport.x + 4f + Mathf.Sin(u * 12f) * 3f;
            MiniSlime(new Rect(x, y, 20f, 20f), body, (1f - Mathf.Abs(Mathf.Sin(u * 16f))) * 2f, fade * 0.9f);
        }

        static void FloatPlorts(Rect viewport)
        {
            float t = T;
            for (int i = 0; i < 7; i++)
            {
                float ph = Mathf.Repeat(t * (0.04f + i * 0.007f) + i * 0.19f, 1f);
                float x = viewport.xMax - 22f + Mathf.Sin(t * 0.9f + i) * 6f;
                float y = Mathf.Lerp(viewport.yMax - 10f, viewport.y + 12f, ph);
                float a = 0.55f * Mathf.Sin(ph * Mathf.PI);
                Plort(x, y, 5.5f + (i % 3), Pick(i + 1), a);
            }
        }

        /// <summary>Decoración de fondo del panel de construcción (detrás del contenido).</summary>
        public static void ConstructionPaper(Rect viewport)
        {
            if (viewport.width < 40f) return;
            PaintStains(viewport);
            Speckles(viewport);
            Stitch(viewport);
            Lights(new Rect(viewport.x + 8f, viewport.y + 2f, viewport.width - 28f, 8f));
            Tape(viewport.x + 14f, viewport.y + 8f, 62f, 13f, -16f, Tint(Honey, 0.62f));
            Tape(viewport.xMax - 78f, viewport.y + 10f, 56f, 12f, 12f, Tint(Cotton, 0.58f));
            Tape(viewport.x + 18f, viewport.yMax - 20f, 70f, 12f, 8f, Tint(Phosphor, 0.40f));
            Flower(viewport.x + 28f, viewport.y + 36f, 11f, Puddle, Honey);
            Flower(viewport.xMax - 36f, viewport.yMax - 48f, 10f, Lime, Cotton);
            Heart(viewport.xMax - 28f, viewport.y + 32f, 11f, Puddle, 0.55f);
            Heart(viewport.x + 36f, viewport.yMax - 42f, 9f, Grape, 0.40f);
        }

        /// <summary>Capa de frente: slimes, plorts, pasto. Se dibuja DESPUÉS del contenido, en orillas.</summary>
        public static void RanchOverlay(Rect menu, Rect viewport)
        {
            if (menu.width < 40f) return;
            if (viewport.width > 40f)
            {
                LongDrips(new Rect(viewport.x + 6f, viewport.y - 2f, viewport.width - 30f, 26f));
                Sleeping(viewport);
                Climb(viewport);
                FloatPlorts(viewport);
                Wander(new Rect(viewport.x + 48f, viewport.yMax - 30f, viewport.width - 80f, 26f));
                Peek(new Rect(viewport.x + 40f, viewport.y - 6f, viewport.width - 80f, 20f));
            }
            GrassTuft(menu.x + 14f, menu.yMax - 6f, 16f, Lime);
            GrassTuft(menu.x + 34f, menu.yMax - 5f, 13f, new Color(0.28f, 0.62f, 0.28f, 1f));
            GrassTuft(menu.x + 58f, menu.yMax - 7f, 15f, Lime);
            GrassTuft(menu.xMax - 148f, menu.yMax - 6f, 14f, Lime);
            Wander(new Rect(menu.x + 16f, menu.yMax - 38f, menu.width - 150f, 28f));
        }
    }
}
