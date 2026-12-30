using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.Themes;

namespace SlimeCorralSpawn
{
    /// <summary>
    /// Herramienta de PINTAR / MATERIAL (F7 activa).
    ///  - E: abre el menú de COLOR (rueda cromática HSV + brillo + colores recientes). El color pinta
    ///       plots, estructuras, casas, suelos.
    ///  - Q: abre el menú de MATERIAL (madera/piedra/granito/…) — sólo aplica a ESTRUCTURAS/Free Build/Casas.
    ///  - Click IZQ: aplica lo seleccionado a lo que mires. F7/Esc: salir.
    /// </summary>
    public static class PaintTool
    {
        public static bool Active { get; private set; }

        /// <summary>Material actualmente seleccionado (lo usa Free Draw para el bloque).</summary>
        public static Themes.MatKind CurrentMaterial => _mat;

        /// <summary>Cambia el material activo desde otra herramienta (el selector del HUD de Draw Floor /
        /// Irregular Shape). Es el MISMO material que usan todas las herramientas de construcción.</summary>
        public static void SetMaterial(Themes.MatKind m) { _mat = m;_surface=null; }

        /// <summary>Materiales ofrecidos en el selector rápido de los HUD de dibujo (los más usados para suelos).</summary>
        public static readonly Themes.MatKind[] QuickMats =
        {
            Themes.MatKind.Wood, Themes.MatKind.Planks, Themes.MatKind.Stone, Themes.MatKind.Cobblestone,
            Themes.MatKind.Brick, Themes.MatKind.Marble, Themes.MatKind.Sandstone, Themes.MatKind.Concrete,
            Themes.MatKind.Slate, Themes.MatKind.Grass, Themes.MatKind.Dirt, Themes.MatKind.Snow,
        };

        /// <summary>Color actualmente seleccionado (lo usa Free Draw como color del trazo).</summary>
        public static Color CurrentColor => _color;

        private enum Picker { None, Color, Material }
        private enum Mode { Color, Material }
        private static Picker _picker = Picker.None;
        private static Mode _mode = Mode.Color;

        private static Color _color = new Color(0.94f, 0.36f, 0.52f);
        private static float _value = 1f;                 // brillo (V de HSV)
        private static MatKind _mat = MatKind.Wood;
        private static readonly List<Color> _recents = new List<Color>();

        private static Texture2D _wheel;
        private static GUIStyle _title, _label, _small;
        private static bool _stylesReady;
        private static float _suppressClickUntil;   // ignora el click que cerró un menú (no pinta al seleccionar)

        internal static IReadOnlyList<Color> RecentColours=>_recents;
        internal static void ChooseColour(Color colour)
        {
            PointerFree=false;UI.GameInputBlock.Want("paint",false);
            _color=colour;PushRecent(colour);
            Color.RGBToHSV(colour,out _,out _,out _value);
            _mode=Mode.Color;_picker=Picker.None;_suppressClickUntil=Time.time+.3f;
        }
        private static string _surface;
        internal static void ChooseSurface(string id){
            if(id!=null && id.StartsWith("CRB.mat/",System.StringComparison.Ordinal) &&
               System.Enum.TryParse<MatKind>(id.Substring(8),out var kind) && System.Array.IndexOf(MatOptions,kind)>=0){
                ChooseMaterial(kind);return;
            }
            ChooseMaterial(_mat);_surface=id;
        }
        internal static void ChooseMaterial(MatKind material)
        {
            PointerFree=false;UI.GameInputBlock.Want("paint",false);
            _surface=null;_mat=material;_mode=Mode.Material;_picker=Picker.None;_suppressClickUntil=Time.time+.3f;
        }
        internal static readonly MatKind[] MatOptions = {
            MatKind.Wood, MatKind.DarkWood, MatKind.Planks, MatKind.Bark,
            MatKind.Log, MatKind.Stone, MatKind.Cobblestone, MatKind.Slate,
            MatKind.Flagstone, MatKind.StoneBrick, MatKind.CobbleRound, MatKind.Limestone,
            MatKind.Basalt, MatKind.Granite, MatKind.Marble, MatKind.Sandstone,
            MatKind.Concrete, MatKind.Plaster, MatKind.Brick, MatKind.RoofTile,
            MatKind.Ceramic, MatKind.Gravel, MatKind.Asphalt, MatKind.Metal,
            MatKind.Iron, MatKind.Gold, MatKind.Copper, MatKind.Glass,
            MatKind.Carpet, MatKind.Fabric, MatKind.Thatch, MatKind.Grass,
            MatKind.Dirt, MatKind.Snow,
            MatKind.Lava, MatKind.Ice, MatKind.Sand, MatKind.Rust,
            MatKind.Cardboard, MatKind.Mud, MatKind.Cork, MatKind.Checker,
            MatKind.Oak, MatKind.Walnut, MatKind.Bamboo, MatKind.Travertine,
            MatKind.Obsidian, MatKind.WhiteBrick, MatKind.Terracotta, MatKind.CorrugatedMetal,
            MatKind.DiamondPlate, MatKind.Chrome, MatKind.Bronze, MatKind.Brass,
            MatKind.Gunmetal, MatKind.GreenMarble, MatKind.BlackMarble, MatKind.PinkGranite,
            MatKind.RedSandstone, MatKind.Adobe, MatKind.PebbleMosaic, MatKind.Terrazzo,
            MatKind.SubwayTile, MatKind.CinderBlock, MatKind.Wicker, MatKind.Leather,
            MatKind.Denim, MatKind.Burlap, MatKind.Moss, MatKind.Driftwood,
            MatKind.Coal, MatKind.Crystal, MatKind.Mirror
        };
        private static readonly string[] MatNames = {
            "Madera", "Madera Osc.", "Tablones", "Corteza",
            "Leños", "Piedra", "Adoquín", "Pizarra",
            "Losa", "Sillería", "Canto rod.", "Caliza",
            "Basalto", "Granito", "Mármol", "Arenisca",
            "Hormigón", "Revoque", "Ladrillo", "Tejas",
            "Cerámica", "Grava", "Asfalto", "Metal",
            "Hierro", "Oro", "Cobre", "Vidrio",
            "Alfombra", "Tela", "Paja", "Pasto",
            "Tierra", "Nieve",
            "Lava", "Hielo", "Arena", "Óxido",
            "Cartón", "Barro", "Corcho", "Damero",
            "Roble", "Nogal", "Bambú", "Travertino",
            "Obsidiana", "Ladrillo Bl.", "Terracota", "Chapa",
            "Diamante", "Cromo", "Bronce", "Latón",
            "Pavonado", "Mármol Vrd", "Mármol Ngr", "Granito Rsa",
            "Arenisca R", "Adobe", "Mosaico", "Terrazo",
            "Azulejo", "Bloque", "Mimbre", "Cuero",
            "Vaquero", "Arpillera", "Musgo", "Madera Fl.",
            "Carbón", "Cristal", "Espejo"
        };

        internal static bool PointerFree {get;private set;}
        internal static Texture2D Wheel=>_wheel!=null?_wheel:_wheel=BuildWheel(256);
        internal static string Hex(Color c){
            Color32 b=c;
            return $"{b.r:X2}{b.g:X2}{b.b:X2}";
        }
        internal static void Stop(){
            Active=false;PointerFree=false;_picker=Picker.None;
            UI.GameInputBlock.Want("paint",false);
            UI.CursorGuard.WantLock("paint",false);
            UI.CursorGuard.Set(Time.timeScale==0 || !UI.CursorGuard.InGameplay);
        }
        public static void Toggle(){
            if(Active){Stop();return;}
            if(SceneBuilder.SceneBuilderTool.IsActive)SceneBuilder.SceneBuilderTool.CloseEditor();
            Placement.RemoveTool.Stop();
            Placement.FloorBuilder.Cancel();
            Active=true;PointerFree=false;_suppressClickUntil=Time.time+.22f;
        }

        public static void UpdateStatic()
        {
            if (Placement.FreeDrawTool.Active || Placement.PolygonTool.Active){if(Active)Stop();return;}   // no pintar en Free Draw / polígono
            if (InputHelper.GetKeyDown(ModKeybinds.Get(ModAction.PaintTool))) Toggle();
            if (!Active) return;
            if(InputHelper.GetKeyDown(KeyCode.Escape)){Stop();return;}
            if(InputHelper.GetKeyDown(KeyCode.Tab) || InputHelper.GetMouseButtonDown(1)){
                PointerFree=!PointerFree;
                _suppressClickUntil=Time.time+.15f;
            }
            UI.GameInputBlock.Want("paint",PointerFree);
            UI.CursorGuard.Set(PointerFree);
            // Abrir menús con E / Q (sólo si no hay ninguno abierto, para no romper el buscador al tipear).
            if (_picker == Picker.None)
            {
                #if !WORLDS_ONLY
                if(InputHelper.GetKeyDown(KeyCode.E) && CustomSlimes.RanchScreen.OpenPalette(false))return;
                if(InputHelper.GetKeyDown(KeyCode.Q) && CustomSlimes.RanchScreen.OpenPalette(true))return;
#else
                if (InputHelper.GetKeyDown(KeyCode.E)) _picker = Picker.Color;
                if (InputHelper.GetKeyDown(KeyCode.Q)) _picker = Picker.Material;
#endif
            }

            if (_picker != Picker.None)
            {
                // Menú abierto: cursor libre para clickear la GUI.
                UI.CursorGuard.Free();
                if (_picker == Picker.Material) CaptureSearchTyping();   // buscador hecho a mano (sin GUI.TextField)
                if (InputHelper.GetKeyDown(KeyCode.Escape)) _picker = Picker.None;
                return;
            }

            // Modo pintar/aplicar: mira FPS.
            if(PointerFree)return;
            UI.CursorGuard.Lock();
            // Toggle rápido PINTAR <-> TEXTURA con R (sin abrir menú).
            if (InputHelper.GetKeyDown(KeyCode.R)) _mode = _mode == Mode.Material ? Mode.Color : Mode.Material;
            // El click que acaba de cerrar un menú NO debe pintar (esperás a clickear de nuevo).
            if (InputHelper.GetMouseButtonDown(0) && Time.time >= _suppressClickUntil && !CustomSlimes.RanchScreen.BuildOverlay.Over(InputHelper.GetMousePosition())) ApplyAimed();

        }

        private static void ApplyAimed()
        {
            try
            {
                Camera cam = ModEntry.GetMainCamera();
                if (cam == null) return;
                Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f, 0f));
                if (!Physics.Raycast(ray, out var hit, 60f)) return;
                bool isStructure;
                GameObject root = FindOurRoot(hit.collider != null ? hit.collider.gameObject : null, out isStructure);
                if (root == null) return;

                if (_mode == Mode.Material)
                {
                    if (!isStructure) return;   // material SÓLO en estructuras/casas/free build
                    if(_surface!=null){
                        UI.StructureManager.SetStructurePaint(root,-1,null,true,_surface);return;
                    }
                    ApplyMaterial(root, _mat);
                    UI.StructureManager.SetStructurePaint(root, (int)_mat, null, true);   // persiste
                }
                else
                {
                    Recolor(root, _color);
                    PushRecent(_color);
                    if (isStructure)
                        UI.StructureManager.SetStructurePaint(root, -1, new[] { _color.r, _color.g, _color.b, _color.a }, false);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PaintTool.ApplyAimed", ex); }
        }

        // ---- Reconocer lo nuestro: plots (SCP_), estructuras (SCS_Structure_), suelos, casas ----
        private static GameObject FindOurRoot(GameObject go, out bool isStructure)
        {
            isStructure = false;
            if (go == null) return null;
            Transform t = go.transform;
            while (t != null)
            {
                string n = t.name;
                if (n != null)
                {
                    if (n.StartsWith("SCS_Structure_")) { isStructure = true; return t.gameObject; }
                    if (n.StartsWith("SCP_") || n.StartsWith("RealPlot_") || n.StartsWith("PlotFloor_")) return t.gameObject;
                }
                t = t.parent;
            }
            return null;
        }

        private static void Recolor(GameObject root, Color c)
        {
            var rends = SafeRenderers(root);
            if (rends == null) return;
            foreach (var r in rends)
            {
                if (r == null) continue;
                try
                {
                    var mats = r.materials;
                    if (mats == null) continue;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i]; if (m == null) continue;
                        // Si es VIDRIO (transparente), conservar su baja opacidad => se puede PINTAR vidrio de color
                        // sin volverlo opaco.
                        Color cc = c;
                        bool transp = false;
                        try { transp = m.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.Transparent; } catch { }
                        if (transp) { float a = 0.35f; try { if (m.color.a > 0.01f) a = m.color.a; } catch { } cc.a = a; }
                        try { m.color = cc; } catch { }
                        try { m.SetColor("_BaseColor", cc); } catch { }
                        try { m.SetColor("_Color", cc); } catch { }
                        try { m.SetColor("_UnlitColor", cc); } catch { }
                        try { m.SetColor("_MainColor", cc); } catch { }
                        try { m.SetColor("_TintColor", cc); } catch { }
                    }
                    r.materials = mats;
                }
                catch { }
            }
        }

        private static void ApplyMaterial(GameObject root, MatKind kind)
        {
            Themes.TextureFactory.EnsureMaterialReady(kind);
            var rends = SafeRenderers(root);
            if (rends == null) return;
            foreach (var r in rends)
            {
                if (r == null) continue;
                try
                {
                    var mats = r.materials;
                    if (mats == null) continue;
                    // REEMPLAZA el material por uno NUEVO y limpio (no modifica el anterior). Así no se
                    // "stackea" brillo/opacidad al repetir, ni queda la transparencia del vidrio pegada.
                    for (int i = 0; i < mats.Length; i++)
                        mats[i] = Placement.PlacementManager.CreateTexturedMaterial(Color.white, kind);
                    r.materials = mats;
                }
                catch { }
            }
        }

        private static Renderer[] SafeRenderers(GameObject root)
        {
            try { return root.GetComponentsInChildren<Renderer>(true); } catch { return null; }
        }
        private static void SetCol(Material m, string p, Color c) { try { if (m.HasProperty(p)) m.SetColor(p, c); } catch { } }
        private static void SetTex(Material m, string p, Texture t) { try { if (m.HasProperty(p)) m.SetTexture(p, t); } catch { } }
        private static void SetF(Material m, string p, float v) { try { if (m.HasProperty(p)) m.SetFloat(p, v); } catch { } }

        private static void PushRecent(Color c)
        {
            for (int i = 0; i < _recents.Count; i++)
                if (Approx(_recents[i], c)) { _recents.RemoveAt(i); break; }
            _recents.Insert(0, c);
            while (_recents.Count > 10) _recents.RemoveAt(_recents.Count - 1);
        }
        private static bool Approx(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f;

        // ================= GUI =================
        public static void OnGUIStatic()
        {
            if (!Active) return;
            EnsureStyles();

            // Mira (color o material activo).
            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            Color prev = GUI.color;
            GUI.color = _mode == Mode.Material ? new Color(0.85f, 0.7f, 0.45f) : _color;
            GUI.DrawTexture(new Rect(cx - 13, cy - 13, 26, 26), Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, 0.9f);
            GUI.DrawTexture(new Rect(cx - 15, cy - 1, 30, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 1, cy - 15, 2, 30), Texture2D.whiteTexture);
            GUI.color = prev;

            string paintMode=_mode==Mode.Material?Loc.T("paint_material")+"   "+(SceneBuilder.GameSurfaces.Parse(_surface)?.Material??NameOf(_mat)):Loc.T("paint_paint");
            CustomSlimes.RanchScreen.BuildOverlay.Show(paintMode,Loc.Native("Tab cursor    ·    E color    ·    Q material    ·    Esc salir","Tab cursor    ·    E color    ·    Q material    ·    Esc exit"),3,_mode==Mode.Material?1:0,
                i=>{
                    if(i==2){Stop();return;}
                    _mode=i==0?Mode.Color:Mode.Material;
#if !WORLDS_ONLY
                    CustomSlimes.RanchScreen.OpenPalette(i==1);
#endif
                });
            if (_picker == Picker.Color) DrawColorPicker();
            else if (_picker == Picker.Material) DrawMaterialPicker();
        }

        private static void DrawColorPicker()
        {
            float pw = 360, ph = 430;
            Rect panel = new Rect(Screen.width / 2f - pw / 2f, Screen.height / 2f - ph / 2f, pw, ph);
            Fill(panel, new Color(0.13f, 0.11f, 0.17f, 0.97f));
            Fill(new Rect(panel.x, panel.y, pw, 34), new Color(0.20f, 0.16f, 0.28f, 1f));
            GUI.Label(new Rect(panel.x + 14, panel.y + 7, pw - 20, 22), new GUIContent(Loc.T("color_title")), _title);

            // Rueda.
            float wsz = 220;
            Rect wheelRect = new Rect(panel.x + (pw - wsz) / 2f, panel.y + 46, wsz, wsz);
            if (_wheel == null) _wheel = BuildWheel(160);
            GUI.DrawTexture(wheelRect, _wheel);
            // marcador del color actual sobre la rueda.
            Color.RGBToHSV(_color, out float ch, out float cs, out _);
            float ang = ch * Mathf.PI * 2f;
            Vector2 mk = new Vector2(
                wheelRect.center.x + Mathf.Cos(ang) * cs * wsz / 2f,
                wheelRect.center.y - Mathf.Sin(ang) * cs * wsz / 2f);
            Fill(new Rect(mk.x - 5, mk.y - 5, 10, 10), Color.white);
            Fill(new Rect(mk.x - 3, mk.y - 3, 6, 6), _color);

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && wheelRect.Contains(e.mousePosition))
            {
                float dx = e.mousePosition.x - wheelRect.center.x;
                float dy = wheelRect.center.y - e.mousePosition.y;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (wsz / 2f);
                if (r <= 1f)
                {
                    float hue = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f)); if (hue < 0) hue += 1f;
                    _color = Color.HSVToRGB(hue, Mathf.Clamp01(r), _value);
                    e.Use();
                }
            }

            // Slider de brillo.
            float sy = wheelRect.yMax + 16;
            GUI.Label(new Rect(panel.x + 16, sy - 2, 80, 20), new GUIContent(Loc.T("color_brightness")), _small);
            Rect slid = new Rect(panel.x + 80, sy, pw - 100, 18);
            Fill(slid, new Color(0.25f, 0.25f, 0.3f, 1f));
            float nv = HandleSlider(slid, _value);
            if (nv != _value) { _value = nv; Color.RGBToHSV(_color, out float h2, out float s2, out _); _color = Color.HSVToRGB(h2, s2, _value); }
            Fill(new Rect(slid.x + _value * (slid.width - 6), slid.y - 2, 6, 22), Color.white);

            // Muestra + RGB.
            sy += 30;
            Fill(new Rect(panel.x + 16, sy, 40, 40), _color);
            GUI.Label(new Rect(panel.x + 66, sy + 2, pw - 70, 20),
                new GUIContent(string.Format(Loc.T("color_rgb"), (int)(_color.r * 255), (int)(_color.g * 255), (int)(_color.b * 255))), _label);
            // Confirmar = lo agrega a recientes y cierra.
            Rect ok = new Rect(panel.x + 66, sy + 22, 120, 26);
            if (Button(ok, Loc.T("color_use"), new Color(0.3f, 0.7f, 0.4f))) { PushRecent(_color); _mode = Mode.Color; _picker = Picker.None; _suppressClickUntil = Time.time + 0.3f; }

            // Recientes.
            sy += 56;
            GUI.Label(new Rect(panel.x + 16, sy, pw, 20), new GUIContent(Loc.T("color_recent")), _small);
            sy += 22;
            float swx = panel.x + 16;
            for (int i = 0; i < _recents.Count && i < 10; i++)
            {
                Rect sw = new Rect(swx, sy, 28, 28);
                Fill(new Rect(sw.x - 1, sw.y - 1, 30, 30), Color.white);
                Fill(sw, _recents[i]);
                if (e.type == EventType.MouseDown && e.button == 0 && sw.Contains(e.mousePosition))
                { _color = _recents[i]; Color.RGBToHSV(_color, out _, out _, out _value); _mode = Mode.Color; e.Use(); }
                swx += 32;
            }
        }

        private static string _matSearch = "";

        // Campo de texto hecho a mano (GUI.TextField crashea en este Il2CppInterop por ReadOnlySpan).
        private static void CaptureSearchTyping()
        {
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++)
                if (InputHelper.GetKeyDown(k)) _matSearch += (char)('a' + (int)(k - KeyCode.A));
            if (InputHelper.GetKeyDown(KeyCode.Space)) _matSearch += " ";
            if (InputHelper.GetKeyDown(KeyCode.Backspace) && _matSearch.Length > 0)
                _matSearch = _matSearch.Substring(0, _matSearch.Length - 1);
        }

        private static void DrawMaterialPicker()
        {
            int cols = 6, cw = 74, ch = 64, pad = 12;
            // Filtrar por el buscador (por nombre o id).
            string q = (_matSearch ?? "").Trim().ToLowerInvariant();
            var filt = new List<int>();
            for (int i = 0; i < MatOptions.Length; i++)
                if (q.Length == 0 || MatNames[i].ToLowerInvariant().Contains(q) || MatOptions[i].ToString().ToLowerInvariant().Contains(q))
                    filt.Add(i);

            int rows = Mathf.Max(1, (filt.Count + cols - 1) / cols);
            float pw = cols * cw + pad * 2 + 4;
            float ph = 34 + 32 + rows * (ch + 8) + 12;
            Rect panel = new Rect(Screen.width / 2f - pw / 2f, Screen.height / 2f - ph / 2f, pw, ph);
            Fill(panel, new Color(0.13f, 0.11f, 0.17f, 0.97f));
            Fill(new Rect(panel.x, panel.y, pw, 34), new Color(0.20f, 0.16f, 0.28f, 1f));
            GUI.Label(new Rect(panel.x + 14, panel.y + 7, pw - 20, 22), new GUIContent(Loc.T("mat_title")), _title);

            // Caja de búsqueda.
            Rect sb = new Rect(panel.x + 14, panel.y + 40, pw - 28, 24);
            Fill(new Rect(sb.x - 2, sb.y - 2, sb.width + 4, sb.height + 4), new Color(0.28f, 0.24f, 0.34f));
            Fill(sb, new Color(0.10f, 0.09f, 0.13f));
            string shown = string.IsNullOrEmpty(_matSearch) ? Loc.T("mat_search_ph") : _matSearch + "_";
            GUI.Label(new Rect(sb.x + 6, sb.y + 1, sb.width - 10, 22), new GUIContent(shown), _small);

            Event e = Event.current;
            TextureFactory.BeginThumbFrame();
            float gx0 = panel.x + pad, gy = panel.y + 74;
            int col = 0;
            for (int k = 0; k < filt.Count; k++)
            {
                int i = filt[k];
                Rect cell = new Rect(gx0 + col * cw, gy, cw - 6, ch);
                var tex = TextureFactory.GetThumb(MatOptions[i]);   // miniatura barata; null = aún no warm
                bool sel = _mat == MatOptions[i] && _mode == Mode.Material;
                Fill(new Rect(cell.x - 2, cell.y - 2, cell.width + 4, cell.height + 4), sel ? new Color(0.4f, 0.85f, 0.5f) : new Color(0.25f, 0.22f, 0.3f));
                if (tex != null) GUI.DrawTexture(new Rect(cell.x, cell.y, cell.width, 44), tex);
                else Fill(new Rect(cell.x, cell.y, cell.width, 44), new Color(0.18f, 0.16f, 0.22f));
                GUI.Label(new Rect(cell.x, cell.y + 44, cell.width, 18), new GUIContent(MatNames[i]), _small);
                if (e.type == EventType.MouseDown && e.button == 0 && cell.Contains(e.mousePosition))
                { _mat = MatOptions[i]; _mode = Mode.Material; _picker = Picker.None; _matSearch = ""; _suppressClickUntil = Time.time + 0.3f; e.Use(); }
                col++;
                if (col >= cols) { col = 0; gy += ch + 8; }
            }
        }

        // ----- helpers GUI -----
        private static float HandleSlider(Rect r, float v)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            { v = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width); e.Use(); }
            return v;
        }

        private static bool Button(Rect r, string text, Color bg)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Fill(r, hover ? Color.Lerp(bg, Color.white, 0.2f) : bg);
            Color prev = GUI.color; GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 3, r.width, r.height), new GUIContent(text), _small);
            GUI.color = prev;
            bool clicked = Event.current.type == EventType.MouseDown && Event.current.button == 0 && hover;
            if (clicked) Event.current.Use();
            return clicked;
        }

        private static void Fill(Rect r, Color c) { Color p = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = p; }

        private static Texture2D BuildWheel(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            float c = (size - 1) / 2f;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / c;
                    if (r <= 1f)
                    {
                        float hue = Mathf.Atan2(dy, dx) / (Mathf.PI * 2f); if (hue < 0) hue += 1f;
                        px[y * size + x] = Color.HSVToRGB(hue, Mathf.Clamp01(r), 1f);
                    }
                    else px[y * size + x] = new Color(0, 0, 0, 0);
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        internal static string NameOf(MatKind k)
        {
            for (int i = 0; i < MatOptions.Length; i++) if (MatOptions[i] == k) return MatNames[i];
            return k.ToString();
        }

        private static void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;
            _title = new GUIStyle { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = new Color(0.96f, 0.92f, 0.82f);
            _label = new GUIStyle { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            _label.normal.textColor = new Color(0.96f, 0.94f, 0.88f);
            _small = new GUIStyle { fontSize = 12, alignment = TextAnchor.MiddleCenter };
            _small.normal.textColor = new Color(0.85f, 0.84f, 0.80f);
        }
    }
}
