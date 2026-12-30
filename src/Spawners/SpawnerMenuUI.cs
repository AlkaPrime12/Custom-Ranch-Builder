using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.Themes;
using Ranch = SlimeCorralSpawn.Themes.RanchMenuTheme;

namespace SlimeCorralSpawn.Spawners
{
    /// <summary>
    /// Menú del SLIMESPAWNER: se abre desde el Scene Builder y desde el menú F5.
    /// Paso 1: elegir el tipo de spawner (Slime / Gallinas).
    /// Paso 2: configurar frecuencia, máximo, radio, re-spawn automático y QUÉ criaturas spawnea (con los
    ///         iconos VANILLA del juego), y colocarlo donde estés mirando.
    /// </summary>
    internal static class SpawnerMenuUI
    {
        private enum Page { Pick, Config, List }

        public static bool IsOpen { get; private set; }
        private static Page _page = Page.Pick;
        private static PlacedSpawner _draft;
        private static float _scroll;
        // Cuando está activo, la grilla sirve para elegir el COMPAÑERO del largo (selección única).
        private static bool _largoPick;
        private static PlacedSpawner _editTarget;
        /// <summary>Primer click armado del botón "quitar criaturas" (confirmación en dos pasos).</summary>
        private static bool _clearArmed;
        private static bool _useMinutes = true;
        private static float _openT;

        private static GUIStyle _title, _label, _small, _btn, _tiny, _right;
        private static bool _styles;
        private static int _styleVersion = -1;

        public static void Open()=>CustomSlimes.RanchScreen.RequestGroup(null);
        public static void OpenEdit(PlacedSpawner s)
        {
            if(s!=null)CustomSlimes.RanchScreen.RequestGroup(s);
        }

        internal static void Forget(string id)
        {
            if(_draft==null)return;
            _draft.Ids.RemoveAll(x=>string.Equals(x,id,System.StringComparison.OrdinalIgnoreCase));
            if(_draft.LargoWith==id)_draft.LargoWith=null;
        }

        internal static void SuspendForSlimes()
        {
            IsOpen = false;
            UI.GameInputBlock.Want("spawnerMenu", false);
        }

        internal static void ResumeFromSlimes(string selected)
        {
            if (_draft == null) return;
            if (selected != null)
            {
                if (!_draft.Ids.Contains(selected)) _draft.Ids.Add(selected);
                _largoPick = false;
            }
            _page = Page.Config;
            IsOpen = true;
            UI.CursorGuard.Free();
            UI.GameInputBlock.Want("spawnerMenu", true);
        }

        public static void Close()
        {
            IsOpen = false; _draft = null; _largoPick = false; _editTarget = null;
            UI.GameInputBlock.Want("spawnerMenu", false);

            // ★ EL CURSOR QUE QUEDABA PUESTO ★
            // Mientras el menu esta abierto el cursor se libera en CADA frame desde OnGUI, pero al
            // cerrarlo no lo devolvia nadie: quedaba suelto en pleno juego y la camara no respondia.
            // Se declara que ya no lo necesitamos y se vuelve a la mira -- CursorGuard solo bloquea si
            // estamos dentro de la partida, asi que cerrar el menu al salir al menu principal es seguro.
            UI.CursorGuard.WantLock("spawnerMenu", false);
            UI.CursorGuard.Lock();
        }

        private static void EnsureStyles()
        {
            if (_styles && _styleVersion == SlimeTheme.Version) return;
            _styles = true; _styleVersion = SlimeTheme.Version;
            Color txt = Ranch.Ink;
            Color txt2 = Ranch.Muted;

            _title = new GUIStyle { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = txt;
            _label = new GUIStyle { fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _label.normal.textColor = txt;
            _small = new GUIStyle { fontSize = 11, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _small.normal.textColor = txt2;
            _btn = new GUIStyle { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _btn.normal.textColor = txt;
            // OJO: bajo Il2Cpp el constructor de copia `new GUIStyle(otro)` NO existe (resuelve al .ctor(IntPtr)
            // y no compila) → cada variante se construye a mano.
            _tiny = new GUIStyle { fontSize = 9, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _tiny.normal.textColor = txt2;
            _right = new GUIStyle { fontSize = 11, alignment = TextAnchor.MiddleRight };
            _right.normal.textColor = txt2;
        }

        public static void OnGUI()
        {
            if (!IsOpen) return;
            EnsureStyles();
            // El menú F5 se cierra al abrir esto y al cerrarse RE-BLOQUEA el cursor → el diálogo quedaba sin
            // puntero. Lo forzamos libre mientras esté abierto.
            UI.CursorGuard.Free();
            // Y se le corta el input al juego: con el menú abierto no se mueve la cámara, no se aspira y —sobre
            // todo— no se tiran cosas del inventario con el click.
            UI.GameInputBlock.Want("spawnerMenu", true);

            if (Event.current.type == EventType.Repaint && !Ranch.Classic)
                _openT = Mathf.Min(1f, _openT + Time.unscaledDeltaTime * 7.5f);
            else if (Ranch.Classic) _openT = 1f;
            float pop = Ranch.Classic ? 1f : Mathf.SmoothStep(0.96f, 1f, _openT);

            float w = Mathf.Min(700f, Screen.width - 60f);
            float h = Mathf.Min(620f, Screen.height - 80f);
            Rect panel = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            var oldMatrix = GUI.matrix;
            if (!Ranch.Classic)
            {
                Vector3 pivot = new Vector3(panel.center.x, panel.center.y, 0f);
                GUI.matrix = Matrix4x4.TRS(pivot, Quaternion.identity, new Vector3(pop, pop, 1f))
                           * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
            }

            // Fondo oscurecido: deja claro que es un diálogo modal.
            UIKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.45f * _openT));
            Ranch.Surface(panel, Ranch.Shell, Ranch.Frame, 18f, raised: true);
            if (Event.current.type == EventType.Repaint && !Ranch.Classic)
            {
                SlimeDecor.ConstructionPaper(panel);
                SlimeDecor.Wander(new Rect(panel.x + 24f, panel.yMax - 36f, panel.width - 48f, 24f));
            }

            float x = panel.x + 20f, y = panel.y + 16f, iw = panel.width - 40f;

            Ranch.Surface(new Rect(x - 5f, y - 5f, iw + 10f, 39f), Ranch.Blush, Ranch.Edge, 12f);
            try
            {
                Ranch.Label(new Rect(x + 6f, y, iw - 52f, 28f), Loc.T("spw_title"), _title, Ranch.PinkInk);
                if (RanchButton(new Rect(panel.xMax - 48f, y, 28f, 26f), "×", _btn))
                { Close(); return; }
                y += 41f;

                switch (_page)
                {
                    case Page.Pick: DrawPick(x, ref y, iw, panel); break;
                    case Page.Config: DrawConfig(x, ref y, iw, panel); break;
                    case Page.List: DrawList(x, ref y, iw, panel); break;
                }
            }
            catch (System.Exception) { }
            finally { GUI.matrix = oldMatrix; }
        }

        // ───────────────────────── paso 1: qué spawner ─────────────────────────

        private static void DrawPick(float x, ref float y, float w, Rect panel)
        {
            GUI.Label(new Rect(x, y, w, 18f), new GUIContent(Loc.T("spw_pick_hint")), _small);
            y += 26f;

            float cardW = (w - 16f) / 2f;
            DrawKindCard(new Rect(x, y, cardW, 130f), SpawnKind.Slime, Loc.T("spw_slime"), Loc.T("spw_slime_desc"));
            DrawKindCard(new Rect(x + cardW + 16f, y, cardW, 130f), SpawnKind.Animal, Loc.T("spw_hen"), Loc.T("spw_hen_desc"));
            y += 142f;

            if (RanchButton(new Rect(x, y, w, 30f),
                $"{Loc.T("spw_manage")}  ({SpawnerManager.Count})", _btn, Ranch.Teal))
            { _page = Page.List; _scroll = 0f; }
            y += 36f;

            // Los spawners son invisibles en el mundo. Este toggle dibuja su marcador (posición, radio y flecha
            // de disparo) para poder encontrarlos y ajustarlos. Está también en Config del menú F5.
            if (UIKit.ClickableBoxSmall(new Rect(x, y, w, 28f),
                (SpawnerManager.ShowMarkers ? "[X] " : "[  ] ") + Loc.T("spw_visible"),
                SpawnerManager.ShowMarkers, _small,
                SpawnerManager.ShowMarkers ? SlimeTheme.GlowCyan : (Color?)null))
                SpawnerManager.ShowMarkers = !SpawnerManager.ShowMarkers;
            y += 34f;

            // Quitar las criaturas que creó el mod (las del juego NO se tocan: se distinguen por su marca).
            // Doble click de confirmación, como el borrado de dibujos.
            string clearLbl = _clearArmed
                ? Loc.T("spw_clear_confirm")
                : $"{Loc.T("spw_clear")}  ({SpawnerManager.CountSpawned()})";
            if (UIKit.ClickableBoxSmall(new Rect(x, y, w, 30f), clearLbl, _clearArmed, _btn,
                _clearArmed ? SlimeTheme.InvalidRed : (Color?)null))
            {
                if (_clearArmed) { SpawnerManager.RemoveAllSpawned(); _clearArmed = false; }
                else _clearArmed = true;
            }
        }

        private static void DrawKindCard(Rect r, SpawnKind kind, string title, string desc)
        {
            var list = SpawnerCatalog.For(kind);
            bool hover = r.Contains(Event.current.mousePosition);
            if (hover) r.y -= 3f;
            Ranch.Surface(r, hover ? Ranch.Mint : Ranch.Tile, hover ? Ranch.Teal : Ranch.Edge, 13f, raised: true);

            // Muestra de iconos VANILLA de lo que este spawner puede producir.
            float ix = r.x + 10f, iy = r.y + 10f;
            for (int i = 0; i < list.Count && i < 5; i++)
            {
                DrawEntryIcon(new Rect(ix, iy, 38f, 38f), list[i]);
                ix += 42f;
            }

            GUI.Label(new Rect(r.x + 10f, r.y + 56f, r.width - 20f, 22f), new GUIContent(title), _label);
            GUI.Label(new Rect(r.x + 10f, r.y + 78f, r.width - 20f, 40f), new GUIContent(desc), _small);

            if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                _editTarget = null;
                _draft = new PlacedSpawner { Kind = kind, IntervalSeconds = 180f };
                _useMinutes = true;
                // Arranca con las 3 primeras criaturas marcadas: así se puede colocar de una sin configurar nada.
                for (int i = 0; i < list.Count && i < 3; i++) _draft.Ids.Add(list[i].RefId);
                _page = Page.Config;
                _scroll = 0f;
            }
        }

        // ───────────────────────── paso 2: configuración ─────────────────────────

        private static void DrawConfig(float x, ref float y, float w, Rect panel)
        {
            if (_draft == null) { _page = Page.Pick; return; }
            if (_editTarget != null && !SpawnerManager.All.Contains(_editTarget))
            { _draft = _editTarget = null; _page = Page.List; return; }

            GUI.Label(new Rect(x, y, w, 20f), new GUIContent(
                _draft.Kind == SpawnKind.Slime ? Loc.T("spw_slime") : Loc.T("spw_hen")), _label);
            if (_draft.Kind == SpawnKind.Slime &&
                RanchButton(new Rect(x + w * 0.53f, y - 4f, w * 0.47f, 26f), "+ " + Loc.T("slime_new"), _btn, Ranch.Teal))
                CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Draft);
            y += 26f;

            DrawInterval(x, ref y, w);
            IntSlider(x, ref y, w, Loc.T("spw_max"), ref _draft.MaxAlive, 1, 30);
            Slider(x, ref y, w, Loc.T("spw_radius"), $"{_draft.Radius:0.0} m", ref _draft.Radius, 2f, 30f);

            float halfW = (w - 8f) / 2f;
            if (UIKit.ClickableBoxSmall(new Rect(x, y, halfW, 26f),
                (_draft.RespawnIfEmpty ? "[X] " : "[  ] ") + Loc.T("spw_refill"), _draft.RespawnIfEmpty, _small,
                _draft.RespawnIfEmpty ? SlimeTheme.SlimeGreen : (Color?)null))
                _draft.RespawnIfEmpty = !_draft.RespawnIfEmpty;

            // RADIANTE: solo tiene sentido en slimes (las gallinas no tienen apariencia radiante).
            bool anyRadiant = false;
            if (_draft.Kind == SpawnKind.Slime)
                foreach (var id in _draft.Ids) { var en = SpawnerCatalog.Find(id); if (en != null && en.CanRadiant) { anyRadiant = true; break; } }
            if (anyRadiant)
            {
                if (UIKit.ClickableBoxSmall(new Rect(x + halfW + 8f, y, halfW, 26f),
                    (_draft.Radiant ? "[X] " : "[  ] ") + Loc.T("spw_radiant"), _draft.Radiant, _small,
                    _draft.Radiant ? SlimeTheme.AccentPurple : (Color?)null))
                    _draft.Radiant = !_draft.Radiant;
            }
            y += 32f;

            // ── LARGO ──
            // Los largos NO están en la grilla (son cientos de mezclas sin miniatura). Acá se activa el modo y
            // se elige CON QUIÉN se mezclan: el juego resuelve la combinación real con su propia tabla.
            if (_draft.Kind == SpawnKind.Slime)
            {
                bool largoOn = !string.IsNullOrEmpty(_draft.LargoWith);
                if (UIKit.ClickableBoxSmall(new Rect(x, y, halfW, 26f),
                    Loc.T("spw_largo") + (largoOn ? ": " + Loc.T("spw_yes") : ": " + Loc.T("spw_no")), largoOn, _small,
                    largoOn ? SlimeTheme.AccentPurple : (Color?)null))
                {
                    if (largoOn) { _draft.LargoWith = null; _largoPick = false; }
                    else
                    {
                        var baseList = SpawnerCatalog.Slimes;
                        _draft.LargoWith = baseList.Count > 0 ? baseList[0].RefId : null;
                        _largoPick = true;
                    }
                }
                if (largoOn)
                {
                    var partner = SpawnerCatalog.Find(_draft.LargoWith);
                    if (UIKit.ClickableBoxSmall(new Rect(x + halfW + 8f, y, halfW, 26f),
                        Loc.T("spw_largo_with") + ": " + (partner != null ? partner.Display : "?"), _largoPick, _small,
                        _largoPick ? SlimeTheme.GlowCyan : (Color?)null))
                        _largoPick = !_largoPick;
                }
                y += 32f;
            }

            GUI.Label(new Rect(x, y, w, 18f), new GUIContent(
                _largoPick ? Loc.T("spw_pick_partner") : $"{Loc.T("spw_which")}  ({_draft.Ids.Count})"), _label);
            y += 22f;

            // Grilla de criaturas con su ICONO VANILLA. Multi-selección.
            var list = SpawnerCatalog.For(_draft.Kind);
            float gridBottom = panel.yMax - 58f;
            Rect clip = new Rect(x, y, w, Mathf.Max(60f, gridBottom - y));
            const float cell = 62f, gap = 6f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((clip.width + gap) / (cell + gap)));
            int rows = (list.Count + cols - 1) / cols;
            float contentH = rows * (cell + gap);

            UIKit.HandleManualScroll(clip, ref _scroll, contentH);
            GUI.BeginClip(clip);
            for (int i = 0; i < list.Count; i++)
            {
                int col = i % cols, row = i / cols;
                Rect c = new Rect(col * (cell + gap), row * (cell + gap) - _scroll, cell, cell);
                if (c.yMax < 0 || c.y > clip.height) continue;   // fuera de vista: no dibujar

                var e = list[i];
                bool on = _largoPick ? (e.RefId == _draft.LargoWith) : _draft.Ids.Contains(e.RefId);
                bool hoverCell = c.Contains(Event.current.mousePosition);
                if (hoverCell) c.y -= 2f;
                var cellFill = on ? Ranch.Mint : hoverCell ? Ranch.Blush : Ranch.Tile;
                Ranch.Surface(c, cellFill, on ? Ranch.Teal : (hoverCell ? Ranch.Frame : Ranch.Edge), 10f, on || hoverCell);

                DrawEntryIcon(new Rect(c.x + 8f, c.y + 4f, cell - 16f, cell - 22f), e);
                GUI.Label(new Rect(c.x, c.yMax - 16f, c.width, 14f), new GUIContent(Shorten(e.Display)), _tiny);

                if (c.Contains(Event.current.mousePosition) &&
                    Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    Event.current.Use();
                    if (_largoPick) { _draft.LargoWith = e.RefId; _largoPick = false; }
                    else if (on) _draft.Ids.Remove(e.RefId);
                    else _draft.Ids.Add(e.RefId);
                }
            }
            GUI.EndClip();
            UIKit.DrawScrollbar(clip, _scroll, contentH);

            // Botonera inferior.
            float by = panel.yMax - 46f;
            if (UIKit.ClickableBoxSmall(new Rect(x, by, w * 0.28f, 32f), Loc.T("spw_back"), false, _btn))
            { _page = _editTarget != null ? Page.List : Page.Pick; _editTarget = _draft = null; return; }

            bool canPlace = _draft.Ids.Count > 0;
            Rect pr = new Rect(x + w * 0.30f, by, w * 0.70f, 32f);
            string okLabel = !canPlace ? Loc.T("spw_pick_one") : (_editTarget != null ? Loc.T("spw_save") : Loc.T("spw_place"));
            if (RanchButton(pr, okLabel, _btn, canPlace ? Ranch.Teal : (Color?)null, canPlace))
            {
                if (_editTarget != null)
                {
                    _editTarget.IntervalSeconds = SpawnerManager.ClampInterval(_draft.IntervalSeconds);
                    _editTarget.NextSpawn = UnityEngine.Time.time + 1f;
                    _editTarget.MaxAlive = _draft.MaxAlive;
                    _editTarget.Radius = _draft.Radius;
                    _editTarget.RespawnIfEmpty = _draft.RespawnIfEmpty;
                    _editTarget.Radiant = _draft.Radiant;
                    _editTarget.LargoWith = _draft.LargoWith;
                    _editTarget.Ids = _draft.Ids;
                    SpawnerManager.Save();
                    _editTarget = _draft = null; _page = Page.List; _scroll = 0f;
                }
                else PlaceDraft();
            }
        }

        /// <summary>Pasa al MODO DE COLOCACIÓN: cierra este menú y deja el marcador verde pegado al cursor, con
        /// gizmos de mover/rotar y la línea que previsualiza hacia dónde salen disparados. El spawner recién se
        /// crea cuando el jugador hace click ahí (así se puede afinar la posición y el ángulo antes).</summary>
        private static void PlaceDraft()
        {
            var d = _draft;
            _draft = null;
            IsOpen = false;              // cerramos el diálogo pero NO reseteamos el borrador
            _largoPick = false; _editTarget = null;
            // Soltar el bloqueo de input: para colocar hace falta mover la free cam. Sin esto quedaba trabada
            // (y el cursor forzado libre por el menú, que es justo lo que no queremos al empezar a colocar).
            UI.GameInputBlock.Want("spawnerMenu", false);
            d.IntervalSeconds = SpawnerManager.ClampInterval(d.IntervalSeconds);
            SpawnerPlaceTool.Begin(d);
        }

        // ───────────────────────── lista de spawners colocados ─────────────────────────

        private static void DrawList(float x, ref float y, float w, Rect panel)
        {
            var all = SpawnerManager.All;
            if (all.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, 20f), new GUIContent(Loc.T("spw_none")), _small);
                y += 26f;
            }

            Rect clip = new Rect(x, y, w, Mathf.Max(60f, panel.yMax - 58f - y));
            float rowH = 54f, contentH = all.Count * (rowH + 6f);
            UIKit.HandleManualScroll(clip, ref _scroll, contentH);
            GUI.BeginClip(clip);
            PlacedSpawner toRemove = null, toEdit = null;
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                Rect r = new Rect(0, i * (rowH + 6f) - _scroll, clip.width, rowH);
                if (r.yMax < 0 || r.y > clip.height) continue;

                Ranch.Surface(r, Ranch.Tile, Ranch.Edge, 9f);
                var first = s.Ids.Count > 0 ? SpawnerCatalog.Find(s.Ids[0]) : null;
                if (first != null) DrawEntryIcon(new Rect(r.x + 6f, r.y + 7f, 40f, 40f), first);

                float btns = 178f;   // ON/OFF + EDITAR + BORRAR
                GUI.Label(new Rect(r.x + 54f, r.y + 6f, r.width - btns - 60f, 18f), new GUIContent(
                    (s.Kind == SpawnKind.Slime ? Loc.T("spw_slime") : Loc.T("spw_hen")) + "  —  " + string.Format(Loc.T("spw_types"), s.Ids.Count) +
                    (string.IsNullOrEmpty(s.LargoWith) ? "" : "  ·  " + Loc.T("spw_largo"))), _label);
                GUI.Label(new Rect(r.x + 54f, r.y + 26f, r.width - btns - 60f, 24f), new GUIContent(
                    $"{Loc.T("spw_freq")}: {SpawnerManager.FormatInterval(s.IntervalSeconds)} · {Loc.T("spw_max")}: {s.MaxAlive} · " +
                    $"{Loc.T("spw_radius")}: {s.Radius:0.0}m · {Loc.T("spw_alive")}: {Spawners.SpawnerManager.CountAliveReal(s)}"
                    + FaltaTexto(s)), _small);

                float bx = r.xMax - btns;
                if (UIKit.ClickableBoxSmall(new Rect(bx, r.y + 12f, 52f, 28f),
                    s.Enabled ? Loc.T("on_label") : Loc.T("off_label"), s.Enabled, _small, s.Enabled ? SlimeTheme.SlimeGreen : (Color?)null))
                { s.Enabled = !s.Enabled; SpawnerManager.Save(); }

                // EDITAR: abre la misma pantalla de configuración con los valores de ESTE spawner.
                if (UIKit.ClickableBoxSmall(new Rect(bx + 56f, r.y + 12f, 62f, 28f),
                    Loc.T("spw_edit"), false, _small, SlimeTheme.GlowCyan))
                { toEdit = s; }

                if (UIKit.ClickableBoxSmall(new Rect(bx + 122f, r.y + 12f, 56f, 28f),
                    Loc.T("spw_del"), false, _small, SlimeTheme.InvalidRed))
                    toRemove = s;
            }
            GUI.EndClip();
            UIKit.DrawScrollbar(clip, _scroll, contentH);
            if (toRemove != null) SpawnerManager.Remove(toRemove);
            if (toEdit != null) OpenEdit(toEdit);

            if (UIKit.ClickableBoxSmall(new Rect(x, panel.yMax - 46f, w * 0.4f, 32f), Loc.T("spw_back"), false, _btn))
                _page = Page.Pick;
        }

        // ───────────────────────── util ─────────────────────────

        private static bool RanchButton(Rect rect, string text, GUIStyle style, Color? accent = null, bool enabled = true)
        {
            var e = Event.current;
            bool hover = enabled && rect.Contains(e.mousePosition);
            var color = accent ?? (hover ? Ranch.Blush : Ranch.Tile);
            if (hover && accent.HasValue) color = Color.Lerp(color, Ranch.Paper, 0.1f);
            Ranch.Surface(rect, color, hover ? Ranch.Frame : Ranch.Edge, 9f, raised: enabled);
            Ranch.Label(rect, text, style, accent.HasValue ? Ranch.ContrastText(color) : Ranch.Ink);
            if (!hover || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            return true;
        }

        /// <summary>Dibuja el icono VANILLA recortando su sub-rect del atlas.
        /// IMPORTANTE: NO se usa GUI.DrawTextureWithTexCoords — ese overload CRASHEA el juego bajo Il2Cpp
        /// (confirmado con volcados de crash). El recorte se hace con un BeginGroup + DrawTexture escalado.</summary>
        private static void DrawEntryIcon(Rect r, SpawnEntry e)
        {
            if (e == null) return;
            if (e.IconTex == null)
            {
                // Sin icono: un círculo del color del propio tipo (también vanilla: IdentifiableType.color).
                Color c = SlimeTheme.PrimaryPink;
                try { if (e.Type != null) c = e.Type.color; } catch { }
                UIKit.Fill(r, new Color(c.r, c.g, c.b, 0.85f));
                return;
            }
            try
            {
                GUI.BeginGroup(r);
                float dw = r.width / Mathf.Max(0.0001f, e.IconUv.width);
                float dh = r.height / Mathf.Max(0.0001f, e.IconUv.height);
                float dx = -e.IconUv.x * dw;
                float dy = -(1f - (e.IconUv.y + e.IconUv.height)) * dh;   // el V de la textura va al revés que el Y de la GUI
                GUI.DrawTexture(new Rect(dx, dy, dw, dh), e.IconTex);
                GUI.EndGroup();
            }
            catch { try { GUI.EndGroup(); } catch { } }
        }

        private static string Shorten(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            // Los nombres traen "Slime"/"Hen" al final; en una celda de 62px solo entra lo distintivo.
            s = s.Replace(" Slime", "").Replace(" Largo", "+");
            return s.Length <= 9 ? s : s.Substring(0, 8) + "…";
        }

        private static void Slider(float x, ref float y, float w, string label, string value, ref float v, float min, float max)
        {
            GUI.Label(new Rect(x, y, w * 0.6f, 18f), new GUIContent(label), _small);
            GUI.Label(new Rect(x + w * 0.6f, y, w * 0.4f, 18f), new GUIContent(value), _right);
            y += 18f;
            v = DragBar(new Rect(x, y, w, 14f), v, min, max);
            y += 22f;
        }

        private static void IntSlider(float x, ref float y, float w, string label, ref int v, int min, int max)
        {
            float f = v;
            Slider(x, ref y, w, label, v.ToString(), ref f, min, max);
            v = Mathf.RoundToInt(f);
        }

        /// <summary>Barra arrastrable hecha a mano (GUI.HorizontalSlider da problemas de estilo/skin acá).</summary>
        private static float DragBar(Rect r, float v, float min, float max)
        {
            float t = Mathf.InverseLerp(min, max, v);
            Ranch.Surface(r, Ranch.Paper, Ranch.Edge, 7f);
            Ranch.Surface(new Rect(r.x, r.y, r.width * t, r.height), Ranch.Teal, Color.clear, 7f);
            Ranch.Surface(new Rect(r.x + r.width * t - 6f, r.y - 2f, 12f, r.height + 4f), Ranch.Blush, Ranch.Rose, 6f);

            var e = Event.current;
            bool dragging = e.type == EventType.MouseDrag || e.type == EventType.MouseDown;
            if (dragging && e.button == 0 && new Rect(r.x - 4, r.y - 8, r.width + 8, r.height + 16).Contains(e.mousePosition))
            {
                float nt = Mathf.Clamp01((e.mousePosition.x - r.x) / Mathf.Max(1f, r.width));
                v = Mathf.Lerp(min, max, nt);
                e.Use();
            }
            return v;
        }

        private static void DrawInterval(float x, ref float y, float w)
        {
            GUI.Label(new Rect(x, y, w * 0.52f, 18f), new GUIContent(Loc.T("spw_freq")), _small);
            GUI.Label(new Rect(x + w * 0.52f, y, w * 0.48f, 18f),
                new GUIContent(SpawnerManager.FormatInterval(_draft.IntervalSeconds)), _right);
            y += 18f;

            float chipW = (w - 8f) * 0.5f;
            if (UnitChip(new Rect(x, y, chipW, 24f), Loc.T("spw_unit_sec"), !_useMinutes))
            {
                if (_useMinutes) _draft.IntervalSeconds = Mathf.Clamp(_draft.IntervalSeconds, 10f, 1800f);
                _useMinutes = false;
                if (_draft.IntervalSeconds > 180f) _draft.IntervalSeconds = 180f;
            }
            if (UnitChip(new Rect(x + chipW + 8f, y, chipW, 24f), Loc.T("spw_unit_min"), _useMinutes))
            {
                if (!_useMinutes)
                    _draft.IntervalSeconds = Mathf.Max(60f, Mathf.Round(_draft.IntervalSeconds / 60f) * 60f);
                _useMinutes = true;
            }
            y += 28f;
            GUI.Label(new Rect(x, y, w, 16f), new GUIContent(Loc.T("spw_freq_hint")), _tiny);
            y += 18f;

            if (_useMinutes)
            {
                float minutes = Mathf.Clamp(_draft.IntervalSeconds / 60f, 1f, 30f);
                minutes = DragBar(new Rect(x, y, w, 14f), minutes, 1f, 30f);
                _draft.IntervalSeconds = Mathf.Round(minutes) * 60f;
            }
            else
            {
                float seconds = Mathf.Clamp(_draft.IntervalSeconds, 10f, 180f);
                seconds = DragBar(new Rect(x, y, w, 14f), seconds, 10f, 180f);
                _draft.IntervalSeconds = Mathf.Round(seconds);
            }
            y += 22f;
        }

        private static bool UnitChip(Rect r, string text, bool on)
        {
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            Ranch.Surface(r, on ? Ranch.Teal : hover ? Ranch.Blush : Ranch.Tile,
                on || hover ? Ranch.Frame : Ranch.Edge, 9f, on);
            Ranch.Label(r, text, _btn, on ? Ranch.OnAccent : Ranch.Ink);
            if (!hover || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            return true;
        }

        /// <summary>Cuenta atras en tiempo real, o vacio si no aplica.</summary>
        private static string FaltaTexto(PlacedSpawner s)
        {
            if (s == null || !s.Enabled) return "";

            float sec = SpawnerManager.SecondsUntilNext(s);
            if (sec < 0f) return "";
            if (sec <= 0.2f) return "  ·  " + Loc.T("spw_now");
            return "  ·  " + Loc.T("spw_next") + ": " + SpawnerManager.FormatInterval(Mathf.Max(1f, sec));
        }
    }
}
