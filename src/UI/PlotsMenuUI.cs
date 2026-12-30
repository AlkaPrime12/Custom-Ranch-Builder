using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.Themes;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.Plots;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.Houses;
using Ranch = SlimeCorralSpawn.Themes.RanchMenuTheme;
using Il2CppSRCameraController = Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCameraController;

namespace SlimeCorralSpawn.UI
{
    public static class PlotsMenuUI
    {
        public static bool IsVisible { get; private set; }

        private static float menuReveal = 0f;
        private static string _notice;
        private static float _noticeUntil;

        internal static void Notify(string msg)
        {
            _notice = msg;
            _noticeUntil = Time.unscaledTime + 4.2f;
        }

        // ── ESCALA DEL MENÚ (botón de agrandar/achicar, abajo a la derecha) ──────────────────────────────────
        // Multiplica el ancho del panel Y el cuerpo de letra de todos los estilos → el contenido se adapta.
        // Persiste en PlayerPrefs como el resto de las opciones.
        private const float BaseMenuWidth = 520f;
        private static readonly float[] ScaleSteps = { 0.85f, 1.00f, 1.15f, 1.30f, 1.50f };
        private static int _scaleIdx = -1;
        public static float UiScale
        {
            get
            {
                if (_scaleIdx < 0)
                {
                    try { _scaleIdx = Mathf.Clamp(PlayerPrefs.GetInt("scs_ui_scale", 1), 0, ScaleSteps.Length - 1); }
                    catch { _scaleIdx = 1; }
                }
                return ScaleSteps[_scaleIdx];
            }
        }
        private static void CycleScale(int dir)
        {
            _scaleIdx = Mathf.Clamp(_scaleIdx + dir, 0, ScaleSteps.Length - 1);
            try { PlayerPrefs.SetInt("scs_ui_scale", _scaleIdx); PlayerPrefs.Save(); } catch { }
            stylesReady = false;    // los estilos se reconstruyen con el nuevo cuerpo de letra
        }

        private static float menuWidth => Mathf.Min(BaseMenuWidth * UiScale, Screen.width - 24f);

        private static int selectedPlotIndex = -1;
        private static PlotSize selectedSize = PlotSize.Size1x1;
        private static bool showPurchasePanel;
        private static bool showEditPanel;
        private static string editingPlotUniqueId;
        private static int cachedBalance = -1;

        internal enum MenuTab { Plots, Houses, Structures, FreeBuild, Scene, Music, Expansions, Config, Slimes }
        internal static readonly (MenuTab Page, string Key, string Icon)[] MenuTabs = {
            (MenuTab.Scene, "tab_scene", "scene"), (MenuTab.Plots, "tab_plots", "cart"),
            (MenuTab.Houses, "tab_houses", "prefab"), (MenuTab.Structures, "tab_struct", "wall"),
            (MenuTab.FreeBuild, "tab_free", "brush"), (MenuTab.Music, "tab_music", "music"),
            (MenuTab.Expansions, "tab_hub", "deco"), (MenuTab.Config, "tab_config", "settings"),
            (MenuTab.Slimes, "tab_slimes", "deco")
        };
        private static MenuTab currentTab = MenuTab.Scene;   // Escena primero (es lo principal del mod)
        private static StructureCategory structCat = StructureCategory.Wall;

        // Estado del tab SceneBuilder (zona / categoría seleccionadas).
        private static string scbZone;
        private static string scbCat;
        private static bool _scbFavMode;      // mostrando FAVORITOS en vez de una zona
        private static bool _scbZoneOpen;     // desplegable de zonas abierto
        private static bool _scbDeleteOpen;   // popup de confirmación de "Reiniciar catálogo/texturas"
        // Animación de hover de las tarjetas del catálogo (una sola tarjeta activa → estado mínimo, 0 lag).
        private static string _scbHoverKey;
        private static float _scbHoverT;
        // Tutorial inicial: se muestra la primera vez que se abre el menú (F5). El botón
        // "No volver a mostrar" persiste entre partidas y cierres del juego (PlayerPrefs).
        private static bool _scbTutOpen;
        private static int _scbTutPage;
        private static bool _scbTutShownSession;
        private const string ScbTutHideKey = "scs_scb_tutorial_hide";
        private const string FbUnlockKey = "scs_fb_unlock";
        private const int ScbTutPages = 12;
        private static int _fbUnlock = -1;
        private static bool ScbTutHidden
        {
            get { try { return PlayerPrefs.GetInt(ScbTutHideKey, 0) != 0; } catch { return false; } }
            set { try { PlayerPrefs.SetInt(ScbTutHideKey, value ? 1 : 0); PlayerPrefs.Save(); } catch { } }
        }
        internal static bool FreeBuildUnlocked
        {
            get
            {
                if (_fbUnlock < 0) { try { _fbUnlock = PlayerPrefs.GetInt(FbUnlockKey, 0); } catch { _fbUnlock = 0; } }
                return _fbUnlock != 0;
            }
            set
            {
                _fbUnlock = value ? 1 : 0;
                try { PlayerPrefs.SetInt(FbUnlockKey, _fbUnlock); PlayerPrefs.Save(); } catch { }
            }
        }

        internal static void OpenTutorial()
        {
            _scbTutOpen = true;
            _scbTutPage = 0;
            _scbTutShownSession = true;
        }

        private static void MaybeOpenFirstRunTutorial()
        {
            if (_scbTutShownSession || ScbTutHidden) return;
            OpenTutorial();
        }

        private static readonly StructureCategory[] CatOrder = {
            StructureCategory.Wall, StructureCategory.HalfWall, StructureCategory.Door, StructureCategory.Window,
            StructureCategory.Floor, StructureCategory.Roof, StructureCategory.Stairs, StructureCategory.Fence,
            StructureCategory.Pillar, StructureCategory.Bridge, StructureCategory.Decoration
        };
        private static string CatName(int i) => Loc.T("cat_" + CatOrder[i].ToString());
        private static float scrollOffset;
        private static float detailScrollOffset;
        private static float scrollContentHeight;
        private static float detailContentHeight;
        private static Rect scrollClipRect;
        private static bool pointerEnabled;

        private static GUIStyle titleStyle;
        private static GUIStyle subtitleStyle;
        private static GUIStyle headerStyle;
        private static GUIStyle labelStyle;
        private static GUIStyle smallLabelStyle;
        private static GUIStyle tooltipStyle;
        private static GUIStyle priceStyle;
        private static GUIStyle tabStyle;
        private static GUIStyle buyStyle;
        private static GUIStyle bodyWrapStyle;   // texto del tutorial (con salto de línea automático)
        private static GUIStyle cardNameStyle;   // nombre centrado de las tarjetas del catálogo
        private static bool stylesReady;

        private static string tooltipText;
        private static string _packStatus;
        private static float _packStatusUntil;
        private static int _selectedPackIndex;
        private static List<ModPackManager.PackEntry> _packList = new List<ModPackManager.PackEntry>();
        private static float _packListRefresh;
        private static bool _packRenameMode;
        private static bool _packRenameFocused;
        private static string _packRenameDraft = "";
        private enum ConfigView { Main, Keybinds }
        private static ConfigView _configView;
        private static ModAction? _rebindAction;
        private static int _clearStage;   // 0=idle, 1="¿seguro?", 2="¿REALMENTE seguro?"
        private static int _wipeAssetsStage;

        public static void ToggleMenu()
        {
            #if !WORLDS_ONLY
            if(IsVisible){CloseMenu();return;}
            if(!Spawners.SpawnerMenuUI.IsOpen && !Spawners.SpawnerPlaceTool.Active)
                CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Home);
#else
            if (!IsVisible && !Spawners.SpawnerMenuUI.IsOpen && !Spawners.SpawnerPlaceTool.Active &&
                CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Home)) return;
            IsVisible = !IsVisible;
            if (IsVisible)
            {
                // Mutex: F5 y Scene Tool no pueden estar abiertos juntos (thumbs + GUI duplicadas).
                try { if (SceneBuilder.SceneBuilderTool.ToolOpen) SceneBuilder.SceneBuilderTool.CloseEditor(); } catch { }
                if (SceneBuilder.SectionStampTool.Active) SceneBuilder.SectionStampTool.Cancel();
                showPurchasePanel = false;
                showEditPanel = false;
                selectedPlotIndex = -1;
                editingPlotUniqueId = null;
                // NO reseteamos currentTab/structCat: el menú recuerda dónde estabas.
                MaybeOpenFirstRunTutorial();
            }
            else CloseMenu();
#endif
        }

        internal static void OpenPage(MenuTab page)
        {
            OpenMenu();
            currentTab = page;
            selectedPlotIndex = -1;
            scrollOffset = scrollContentHeight = 0f;
            if (page == MenuTab.Config) RefreshPackList();
        }

        public static void OpenMenu()
        {
#if !WORLDS_ONLY
            CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Home);
#else
            try { if (SceneBuilder.SceneBuilderTool.ToolOpen) SceneBuilder.SceneBuilderTool.CloseEditor(); } catch { }
            if (SceneBuilder.SectionStampTool.Active) SceneBuilder.SectionStampTool.Cancel();
            IsVisible = true;
            showPurchasePanel = false;
            showEditPanel = false;
            MaybeOpenFirstRunTutorial();
#endif
        }

        /// <summary>Abre F5 en Comunidad → Creador (ficha de título/descripción/subida).</summary>
        internal static void OpenExpansionsCreator()
        {
            OpenMenu();
            currentTab = MenuTab.Expansions;
            scrollOffset = scrollContentHeight = 0f;
            _scbTutOpen = false;
        }

        public static void CloseMenu()
        {
            IsVisible = false;
            _scbTutOpen = false;
            _scbDeleteOpen = false;
            Marketplace.ExpansionsPanel.ClearTextFocus();
        }

        public static void UpdateStatic()
        {
#if !WORLDS_ONLY
            if (ModKeybinds.IsDown(ModAction.OpenMenu)) ToggleMenu();
#else
            menuReveal = Mathf.Lerp(menuReveal, IsVisible ? 1f : 0f, Time.unscaledDeltaTime * 14f);

            if (ModKeybinds.IsDown(ModAction.OpenMenu))
                ToggleMenu();

            ApplyMenuInputState();

            if (IsVisible)
                cachedBalance = EconomyHelper.GetNewbucks();

            UpdateKeybindCapture();
#endif
        }

        // === Estado de input mientras el menú está abierto ===
        // Cámara: se DESACTIVA el SRCameraController real (forzar la rotación no alcanzaba).
        // Cursor: libre con el menú abierto; al cerrar se restaura a BLOQUEADO (gameplay),
        // lo que arregla el bug de cursor que quedaba al cerrar.
        private static bool _wasVisible;
        private static Il2CppSRCameraController _camCtrl;
        private static bool _cameraWasEnabled;
        private static int _nextCameraProbe;

        private static void ApplyMenuInputState()
        {
            bool open = IsVisible;
            if (open != _wasVisible)
            {
                _wasVisible = open;
                SetCameraFrozen(open);
                SetCursorFree(open);
            }
            else if (open)
            {
                SetCameraFrozen(true);   // re-imponer por si el juego lo reactiva
                SetCursorFree(true);
            }
        }

        /// <summary>Devuelve el input del juego SIEMPRE, sin depender de si el menú está abierto. La usa el
        /// mod al pausar y al salir al menú principal: si el freeze quedaba puesto, el jugador no podía ni
        /// navegar el menú de pausa.</summary>
        public static void ForceRestoreGameInput()
        {
            if (!_frozenApplied) return;
            try { SetCameraFrozen(false); } catch { }
        }

        private static bool _frozenApplied;

        private static void SetCameraFrozen(bool frozen)
        {
            try
            {
                if (!frozen)
                {
                    if (!_frozenApplied) return;
                    _frozenApplied = false;
                    GameInputBlock.Want("plotsMenu", false);
                    if (_camCtrl != null && _cameraWasEnabled) _camCtrl.enabled = true;
                    _camCtrl = null;
                    _nextCameraProbe = 0;
                    return;
                }

                _frozenApplied = true;
                GameInputBlock.Want("plotsMenu", frozen);
                if (_camCtrl == null && Time.frameCount >= _nextCameraProbe)
                {
                    _nextCameraProbe = Time.frameCount + 60;
                    _camCtrl = ModEntry.GetMainCamera()?.GetComponentInParent<Il2CppSRCameraController>()
                        ?? Il2Cpp.SceneContext.Instance?.Player?.GetComponentInChildren<Il2CppSRCameraController>(true)
                        ?? UnityEngine.Object.FindObjectOfType<Il2CppSRCameraController>();
                    _cameraWasEnabled = _camCtrl != null && _camCtrl.enabled;
                }
                if (_camCtrl != null && _camCtrl.enabled) _camCtrl.enabled = false;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlotsMenuUI.SetCameraFrozen", ex); }
        }

        private static void SetCursorFree(bool free)
        {
            try
            {
                // Por CursorGuard: si el menu se cierra justo al salir al menu principal, bloquear
                // aca dejaba el juego sin cursor y sin forma de clickear nada.
                UI.CursorGuard.WantLock("PlotsMenu", false);
                if (free) UI.CursorGuard.Free();
                else if (!SceneBuilder.SceneBuilderTool.IsActive && !Gadgets.GadgetEditor.IsEditing &&
                    !Spawners.SpawnerMenuUI.IsOpen && !Spawners.SpawnerPlaceTool.Active)
                    UI.CursorGuard.Lock();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlotsMenuUI.SetCursorFree", ex); }
        }

        /// <summary>Re-impone el freeze en LateUpdate por si el controlador se reactiva en su Update.</summary>
        public static void OnLateUpdateStatic()
        {
            if (IsVisible) SetCameraFrozen(true);
        }

        private static int _stylesThemeVersion = -1;
        private static bool _stylesClassic;

        private static void DrawFooter(Rect menuRect)
        {
            var box = new Rect(menuRect.xMax - 122f, menuRect.yMax - 36f, 110f, 28f);
            if (Ranch.Classic) UIKit.Fill(box, SlimeTheme.BackgroundButton);
            else Ranch.Surface(box, Ranch.Paper, Ranch.Edge, 14f);
            var minus = new Rect(box.x + 2f, box.y + 2f, 28f, 24f);
            var plus = new Rect(box.xMax - 30f, box.y + 2f, 28f, 24f);
            if (MenuButton(minus, "−", Ranch.Blush, tabStyle, enabled: _scaleIdx > 0)) CycleScale(-1);
            if (MenuButton(plus, "+", Ranch.Mint, tabStyle, enabled: _scaleIdx < ScaleSteps.Length - 1)) CycleScale(1);
            if (Ranch.Classic)
            {
                GUI.Label(new Rect(minus.xMax, box.y, plus.x - minus.xMax, box.height),
                    new GUIContent(Mathf.RoundToInt(UiScale * 100f) + "%"), tabStyle);
                GUI.Label(new Rect(menuRect.x + 18f, box.y, box.x - menuRect.x - 26f, box.height),
                    new GUIContent("Made by ALKA."), smallLabelStyle);
            }
            else
            {
                Ranch.Label(new Rect(minus.xMax, box.y, plus.x - minus.xMax, box.height),
                    Mathf.RoundToInt(UiScale * 100f) + "%", tabStyle, Ranch.Ink);
                Ranch.Label(new Rect(menuRect.x + 18f, box.y, box.x - menuRect.x - 26f, box.height),
                    "Made by ALKA.", smallLabelStyle, Ranch.Muted);
            }
            if (PointerOver(box)) tooltipText = Loc.T("cfg_ui_scale_tip");
        }

        private static void InitStyles()
        {
            if (stylesReady && _stylesThemeVersion == SlimeTheme.Version && _stylesClassic == Ranch.Classic) return;
            stylesReady = true;
            _stylesThemeVersion = SlimeTheme.Version;
            _stylesClassic = Ranch.Classic;
            try
            {
                BuildStyles();
                // ESCALA DEL MENÚ: el cuerpo de letra acompaña al ancho del panel → el contenido se adecua al
                // tamaño elegido con el botón de abajo a la derecha.
                float k = UiScale;
                if (k != 1f)
                {
                    GUIStyle[] all = { titleStyle, subtitleStyle, headerStyle, labelStyle, smallLabelStyle, tooltipStyle,
                                       priceStyle, tabStyle, buyStyle, bodyWrapStyle, cardNameStyle };
                    foreach (var s in all)
                        if (s != null && s.fontSize > 0) s.fontSize = Mathf.Max(8, Mathf.RoundToInt(s.fontSize * k));
                }
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("PlotsMenuUI.InitStyles", ex);
                titleStyle ??= new GUIStyle();
                subtitleStyle ??= new GUIStyle();
                headerStyle ??= new GUIStyle();
                labelStyle ??= new GUIStyle();
                smallLabelStyle ??= new GUIStyle();
                tooltipStyle ??= new GUIStyle();
                priceStyle ??= new GUIStyle();
                tabStyle ??= new GUIStyle();
                buyStyle ??= new GUIStyle();
                bodyWrapStyle ??= new GUIStyle();
                cardNameStyle ??= new GUIStyle();
            }
        }

        private static void BuildStyles()
        {
            Color ink = Ranch.Classic ? SlimeTheme.Themed(SlimeTheme.TextWhite) : Ranch.Ink;
            Color muted = Ranch.Classic ? SlimeTheme.Themed(SlimeTheme.TextLightPink) : Ranch.Muted;
            Color head = Ranch.Classic ? SlimeTheme.Themed(SlimeTheme.GlowCyan) : Ranch.TealInk;

            titleStyle = new GUIStyle();
            titleStyle.fontSize = 24;
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.alignment = TextAnchor.MiddleLeft;
            titleStyle.normal.textColor = head;

            subtitleStyle = new GUIStyle();
            subtitleStyle.fontSize = 12;
            subtitleStyle.alignment = TextAnchor.MiddleLeft;
            subtitleStyle.normal.textColor = muted;

            headerStyle = new GUIStyle();
            headerStyle.fontSize = 15;
            headerStyle.fontStyle = FontStyle.Bold;
            headerStyle.alignment = TextAnchor.MiddleLeft;
            headerStyle.normal.textColor = head;

            labelStyle = new GUIStyle();
            labelStyle.fontSize = 13;
            labelStyle.alignment = TextAnchor.MiddleLeft;
            labelStyle.clipping = TextClipping.Clip;
            labelStyle.normal.textColor = ink;

            smallLabelStyle = new GUIStyle();
            smallLabelStyle.fontSize = 11;
            smallLabelStyle.alignment = TextAnchor.MiddleLeft;
            smallLabelStyle.clipping = TextClipping.Clip;
            smallLabelStyle.normal.textColor = muted;

            tooltipStyle = new GUIStyle();
            tooltipStyle.fontSize = 11;
            tooltipStyle.wordWrap = true;
            tooltipStyle.normal.textColor = muted;

            priceStyle = new GUIStyle();
            priceStyle.fontSize = 14;
            priceStyle.fontStyle = FontStyle.Bold;
            priceStyle.alignment = TextAnchor.MiddleRight;
            priceStyle.normal.textColor = SlimeTheme.Themed(SlimeTheme.SlimeGreen);

            tabStyle = new GUIStyle();
            tabStyle.fontSize = 12;
            tabStyle.fontStyle = FontStyle.Bold;
            tabStyle.alignment = TextAnchor.MiddleCenter;
            tabStyle.clipping = TextClipping.Clip;
            tabStyle.normal.textColor = ink;

            buyStyle = new GUIStyle();
            buyStyle.fontSize = 16;
            buyStyle.fontStyle = FontStyle.Bold;
            buyStyle.alignment = TextAnchor.MiddleCenter;
            buyStyle.normal.textColor = Ranch.Classic
                ? SlimeTheme.Themed(SlimeTheme.CreamText) : Ranch.OnAccent;

            bodyWrapStyle = new GUIStyle();
            bodyWrapStyle.fontSize = 14;
            bodyWrapStyle.wordWrap = true;
            bodyWrapStyle.alignment = TextAnchor.UpperLeft;
            bodyWrapStyle.normal.textColor = ink;

            cardNameStyle = new GUIStyle();
            cardNameStyle.fontSize = 11;
            cardNameStyle.fontStyle = FontStyle.Bold;
            cardNameStyle.alignment = TextAnchor.MiddleCenter;
            cardNameStyle.clipping = TextClipping.Clip;
            cardNameStyle.normal.textColor = ink;
        }

        public static void OnGUIStatic()
        {
            if (!IsVisible && menuReveal < 0.005f) return;
            if (IsVisible) SetCursorFree(true);
            InitStyles();

            bool modal = _scbTutOpen || _scbDeleteOpen;
            if (modal)
            {
                var te = Event.current;
                var panel = _scbDeleteOpen ? ScbDeletePanelRect() : ScbTutPanelRect();
                if ((te.type == EventType.MouseDown || te.type == EventType.MouseUp || te.type == EventType.ScrollWheel)
                    && !panel.Contains(te.mousePosition))
                    te.Use();
            }

            pointerEnabled = IsVisible && !modal;
            tooltipText = null;
            float width = menuWidth;
            float marginY = Mathf.Clamp(Screen.height * 0.04f, 10f, 42f);
            Rect menuRect = new Rect(Mathf.Lerp(-width - 18f, 12f, menuReveal), marginY, width, Screen.height - 2f * marginY);
            DrawBackground(menuRect);
            DrawTitleBar(menuRect);
            DrawFooter(menuRect);
            float contentY = DrawTabs(menuRect.x + 12f, menuRect.y + 65f, menuRect.width - 24f) + 10f;
            var viewport = new Rect(menuRect.x + 10f, contentY, menuRect.width - 20f, menuRect.yMax - contentY - 44f);
            if (Ranch.Classic) UIKit.FillVGradient(viewport, SlimeTheme.BackgroundPanel,
                Color.Lerp(SlimeTheme.BackgroundPanel, Color.black, 0.06f));
            else Ranch.Surface(viewport, Ranch.Paper, Ranch.Edge, 12f);
            if (viewport.height > 14f)
            {
                scrollClipRect = new Rect(viewport.x + 6f, viewport.y + 5f, viewport.width - 25f, viewport.height - 10f);
                Rect rail = new Rect(scrollClipRect.xMax + 1f, scrollClipRect.y, 17f, scrollClipRect.height);
                bool detail = showPurchasePanel || showEditPanel;
                ref float offset = ref (detail ? ref detailScrollOffset : ref scrollOffset);
                ref float height = ref (detail ? ref detailContentHeight : ref scrollContentHeight);
                HandleManualScroll(viewport, rail, ref offset, height);

                bool framePointer = pointerEnabled;
                pointerEnabled = PointerOver(scrollClipRect);
                GUI.BeginClip(scrollClipRect);
                float start = 5f - offset;
                float sy = start;
                const float relX = 5f;
                float contentW = scrollClipRect.width - 2f * relX;
                try
                {
                    if (showPurchasePanel) DrawPurchasePanel(relX, ref sy, contentW);
                    else if (showEditPanel) DrawEditPanel(relX, ref sy, contentW);
                    else
                        switch (currentTab)
                        {
                            case MenuTab.Plots: DrawPlotsTab(relX, ref sy, contentW); break;
                            case MenuTab.Houses: DrawHousesTab(relX, ref sy, contentW); break;
                            case MenuTab.Structures: DrawStructuresTab(relX, ref sy, contentW); break;
                            case MenuTab.FreeBuild: DrawFreeBuildTab(relX, ref sy, contentW); break;
                            case MenuTab.Scene: DrawSceneBuilderTab(relX, ref sy, contentW); break;
                            case MenuTab.Music: DrawMusicTab(relX, ref sy, contentW); break;
                            case MenuTab.Expansions: Marketplace.ExpansionsPanel.Draw(relX, ref sy, contentW, pointerEnabled); break;
                            case MenuTab.Config: DrawConfigTab(relX, ref sy, contentW); break;
                        }
                }
                finally
                {
                    GUI.EndClip();
                    pointerEnabled = framePointer;
                }
                height = sy - start + 10f;
                offset = Mathf.Clamp(offset, 0f, Mathf.Max(0f, height - rail.height));
                DrawScrollbar(rail, offset, height);

                if (!detail && (showPurchasePanel || showEditPanel))
                    detailScrollOffset = detailContentHeight = 0f;
            }


            if (!string.IsNullOrEmpty(_notice) && Time.unscaledTime < _noticeUntil)
                DrawNoticeBanner(menuRect);
            else _notice = null;

            if (tooltipText != null && !_scbTutOpen && !_scbDeleteOpen)
                DrawTooltip();

            pointerEnabled = IsVisible;
            DrawSceneTutorial();      // modal, encima de todo (si está abierto)
            DrawSceneDeletePopup();   // popup de confirmación de reinicio
        }

        // ── MUSICA POR ZONA ──────────────────────────────────────────────────────────────────────────
        // Pedido de un usuario: poder cambiarle la musica a una zona concreta.
        //
        // Lo que se muestra sale del propio juego: cada ZoneDefinition apunta a un TimeMusicDefinition
        // con TRES tramos (manana / tarde / noche), asi que mostrar "la musica de la zona" como un solo
        // valor seria mentir -- por eso se listan los tres.

        private static string _musicSelZone;      // zona que se esta editando
        private static bool _musicPickSource;     // eligiendo de que zona tomar la musica

        /// <summary>Sub-pestana dentro de Musica.</summary>
        private enum MusicPage { Zones, Tracks, Custom }
        private static MusicPage _musicPage = MusicPage.Zones;

        /// <summary>Eligiendo una cancion concreta para la zona abierta.</summary>
        private static bool _musicPickTrack;

        /// <summary>Franja horaria a la que se le va a asignar la cancion elegida.</summary>
        private static Music.ZoneMusicOverride.Slot _musicSlot = Music.ZoneMusicOverride.Slot.All;

        private static void DrawMusicTab(float x, ref float y, float w)
        {
            // Tres cosas distintas bajo el mismo techo: que suena en cada zona, que pistas TIENE el
            // juego, y la musica propia del jugador. Mezclarlas en una sola lista seria ilegible.
            string[] subs = { Loc.T("mus_page_zones"), Loc.T("mus_page_tracks"), Loc.T("mus_page_custom") };
            MusicPage[] paginas = { MusicPage.Zones, MusicPage.Tracks, MusicPage.Custom };
            float sw = (w - 10f) / 3f;

            for (int i = 0; i < 3; i++)
            {
                if (MenuButton(new Rect(x + (sw + 5f) * i, y, sw, 30f), subs[i],
                    _musicPage == paginas[i] ? Ranch.Rose : Ranch.Tile, tabStyle))
                    _musicPage = paginas[i];
            }

            y += 36f;

            // Estos dos van fuera de las sub-pestanas a proposito: sirven igual estes donde estes, y
            // esconderlos dentro de una sola pagina era justamente lo que hacia que no se encontraran.
            if (MenuButton(new Rect(x, y, w * 0.38f - 4f, 32f), Loc.T("mus_apply_now"), Ranch.Mint, tabStyle))
                Music.MusicApplier.RefreshCurrentZone();

            if (ToggleRow(new Rect(x + w * 0.38f + 4f, y, w * 0.62f - 4f, 32f),
                Loc.T("mus_show_bounds"), Music.ZoneBoundsOverlay.Enabled))
                Music.ZoneBoundsOverlay.Toggle();
            y += 38f;

            if (_musicPage == MusicPage.Tracks) { DrawMusicTracks(x, ref y, w); return; }
            if (_musicPage == MusicPage.Custom) { DrawMusicCustom(x, ref y, w); return; }

            if (!Music.ZoneMusicCatalog.Ready)
            {
                UICards.SectionHeader(new Rect(x, y, w, 25f), Loc.T("mus_title"), headerStyle, SlimeTheme.GlowCyan);
                y += 30f;

                if (MenuButton(new Rect(x, y, w, 36f), Loc.T("mus_scan"), Ranch.Teal, tabStyle, "music"))
                    Music.ZoneMusicCatalog.Build();
                y += 44f;

                DrawNote(x, ref y, w, Loc.T("mus_scan_hint"));
                return;
            }

            UICards.SectionHeader(new Rect(x, y, w, 25f),
                $"{Loc.T("mus_title")}  ({Music.ZoneMusicCatalog.Zones.Count})", headerStyle, SlimeTheme.GlowCyan);
            y += 30f;

            if (Music.ZoneMusicOverride.ActiveCount > 0)
            {
                GUI.Label(new Rect(x, y, w, 20),
                    new GUIContent($"{Music.ZoneMusicOverride.ActiveCount} {Loc.T("mus_changed")}"), labelStyle);
                y += 24f;
            }

            // Elegir UNA cancion del juego y en que franja horaria suena.
            if (_musicPickTrack && !string.IsNullOrEmpty(_musicSelZone))
            {
                DrawTrackPicker(x, ref y, w);
                return;
            }

            // Elegir de que zona tomar la musica.
            if (_musicPickSource && !string.IsNullOrEmpty(_musicSelZone))
            {
                var destino = Music.ZoneMusicCatalog.Find(_musicSelZone);
                GUI.Label(new Rect(x, y, w, 20),
                    new GUIContent($"{Loc.T("mus_pick_for")} {destino?.DisplayName ?? "?"}"), labelStyle);
                y += 26f;

                if (ClickableBox(new Rect(x, y, w, 28), "◄ " + Loc.T("mus_back"), SlimeTheme.BackgroundButton, labelStyle))
                    _musicPickSource = false;
                y += 34f;

                foreach (var z in Music.ZoneMusicCatalog.Zones)
                {
                    if (z.ReferenceId == _musicSelZone) continue;   // tomar su propia musica no hace nada

                    if (ClickableBox(new Rect(x, y, w, 28), z.DisplayName, SlimeTheme.BackgroundButton, labelStyle))
                    {
                        Music.ZoneMusicOverride.Apply(_musicSelZone, z.ReferenceId);
                        _musicPickSource = false;
                    }
                    y += 32f;
                }

                return;
            }

            // Lista de zonas.
            foreach (var z in Music.ZoneMusicCatalog.Zones)
            {
                bool abierta = _musicSelZone == z.ReferenceId;
                string src = Music.ZoneMusicOverride.GetSourceFor(z.ReferenceId);
                bool cambiada = !string.IsNullOrEmpty(src);

                string etiqueta = (abierta ? "▼ " : "► ") + z.DisplayName + (cambiada ? "  ★" : "");

                if (ClickableBox(new Rect(x, y, w, 30), etiqueta,
                    cambiada ? SlimeTheme.BackgroundButtonActive : SlimeTheme.BackgroundButton, labelStyle))
                    _musicSelZone = abierta ? null : z.ReferenceId;
                y += 34f;

                if (!abierta) continue;

                // Los TRES tramos: la musica de una zona cambia con la hora del dia.
                GUI.Label(new Rect(x + 14, y, w - 20, 20), new GUIContent($"{Loc.T("mus_morning")}: {z.Morning}"), labelStyle);
                y += 22f;
                GUI.Label(new Rect(x + 14, y, w - 20, 20), new GUIContent($"{Loc.T("mus_afternoon")}: {z.Afternoon}"), labelStyle);
                y += 22f;
                GUI.Label(new Rect(x + 14, y, w - 20, 20), new GUIContent($"{Loc.T("mus_night")}: {z.Night}"), labelStyle);
                y += 22f;

                if (z.FirstTime != "—")
                {
                    GUI.Label(new Rect(x + 14, y, w - 20, 20), new GUIContent($"{Loc.T("mus_first")}: {z.FirstTime}"), labelStyle);
                    y += 22f;
                }

                if (cambiada)
                {
                    var origen = Music.ZoneMusicCatalog.Find(src);
                    GUI.Label(new Rect(x + 14, y, w - 20, 20),
                        new GUIContent($"{Loc.T("mus_using")} {origen?.DisplayName ?? src}"), labelStyle);
                    y += 24f;

                    if (ClickableBox(new Rect(x + 14, y, w - 28, 28), Loc.T("mus_revert"), SlimeTheme.BackgroundButton, labelStyle))
                        Music.ZoneMusicOverride.Revert(z.ReferenceId);
                    y += 34f;
                }
                // Dos caminos distintos, y la diferencia importa: copiar una zona trae su ciclo
                // dia/noche entero; elegir una cancion la fija en la franja que uno diga.
                if (ClickableBox(new Rect(x + 14, y, (w - 34f) * 0.5f, 28f), Loc.T("mus_pick_track"), SlimeTheme.BackgroundButtonActive, labelStyle))
                {
                    _musicPickTrack = true;
                    if (!Music.GameMusicCatalog.Ready) Music.GameMusicCatalog.Build();
                }

                if (ClickableBox(new Rect(x + 20f + ((w - 34f) * 0.5f), y, (w - 34f) * 0.5f, 28f), Loc.T("mus_change"), SlimeTheme.BackgroundButton, labelStyle))
                    _musicPickSource = true;
                y += 34f;

                y += 6f;
            }
        }

        /// <summary>
        /// Elegir una cancion del juego para la zona abierta, y decir en que franja suena.
        /// </summary>
        /// <remarks>
        /// El selector de franja va ARRIBA de la lista y no abajo: se elige primero el cuando y despues
        /// el que, porque al tocar una cancion se aplica en el acto y ya no hay vuelta atras que dar.
        /// </remarks>
        private static void DrawTrackPicker(float x, ref float y, float w)
        {
            var destino = Music.ZoneMusicCatalog.Find(_musicSelZone);

            GUI.Label(new Rect(x, y, w, 22f),
                new GUIContent($"{Loc.T("mus_pick_for")} {destino?.DisplayName ?? "?"}"), headerStyle);
            y += 28f;

            if (ClickableBox(new Rect(x, y, w, 28f), "◄ " + Loc.T("mus_back"), SlimeTheme.BackgroundButton, labelStyle))
                _musicPickTrack = false;
            y += 34f;

            // Las cuatro franjas. "Siempre" es la que casi todos quieren: poner un tema y que suene.
            var slots = new[]
            {
                Music.ZoneMusicOverride.Slot.All,
                Music.ZoneMusicOverride.Slot.Morning,
                Music.ZoneMusicOverride.Slot.Afternoon,
                Music.ZoneMusicOverride.Slot.Night,
            };

            string[] nombres = { Loc.T("mus_slot_all"), Loc.T("mus_morning"), Loc.T("mus_afternoon"), Loc.T("mus_night") };
            float sw = w / 4f;

            for (int i = 0; i < 4; i++)
            {
                if (ClickableBox(new Rect(x + (sw * i), y, sw - 3f, 26f), nombres[i],
                    _musicSlot == slots[i] ? SlimeTheme.BackgroundButtonActive : SlimeTheme.BackgroundButton, labelStyle))
                    _musicSlot = slots[i];
            }

            y += 34f;

            if (!Music.GameMusicCatalog.Ready)
            {
                if (ClickableBox(new Rect(x, y, w, 32f), Loc.T("mus_scan_tracks"), SlimeTheme.BackgroundButtonActive, labelStyle))
                    Music.GameMusicCatalog.Build();
                y += 40f;
                return;
            }

            GUI.Label(new Rect(x, y, w, 20f), new GUIContent(Loc.T("mus_pick_hint")), labelStyle);
            y += 26f;

            foreach (var t in Music.GameMusicCatalog.All)
            {
                // Escuchar antes de decidir: un nombre como "Music_Rainbow_Night" no dice como suena.
                if (ClickableBox(new Rect(x, y, 40f, 26f), "▶", SlimeTheme.BackgroundButton, labelStyle))
                    Music.MusicApplier.PlayNow(t.Definition);

                if (ClickableBox(new Rect(x + 46f, y, w - 46f, 26f), t.Name, SlimeTheme.BackgroundButton, labelStyle))
                {
                    Music.ZoneMusicOverride.SetTrack(_musicSelZone, t.Name, _musicSlot);
                    Music.MusicApplier.RefreshCurrentZone();   // que se oiga ya, no en la proxima zona
                    _musicPickTrack = false;
                }

                y += 30f;
            }
        }

        /// <summary>Todas las pistas del juego, para saber que hay disponible.</summary>
        private static void DrawMusicTracks(float x, ref float y, float w)
        {
            if (!Music.GameMusicCatalog.Ready)
            {
                if (ClickableBox(new Rect(x, y, w, 34f), Loc.T("mus_scan_tracks"), SlimeTheme.BackgroundButtonActive, labelStyle))
                    Music.GameMusicCatalog.Build();
                y += 42f;
                return;
            }

            GUI.Label(new Rect(x, y, w, 22),
                new GUIContent($"{Loc.T("mus_page_tracks")}  ({Music.GameMusicCatalog.All.Count})"), headerStyle);
            y += 28f;

            GUI.Label(new Rect(x, y, w, 20f), new GUIContent(Loc.T("mus_listen_hint")), labelStyle);
            y += 26f;

            foreach (var t in Music.GameMusicCatalog.All)
            {
                // Una lista que solo se lee no sirve de mucho: aca cada fila se puede escuchar.
                if (ClickableBox(new Rect(x, y, w, 26f),
                    "▶  " + (string.IsNullOrEmpty(t.Priority) ? t.Name : $"{t.Name}   ·   {t.Priority}"),
                    SlimeTheme.BackgroundButton, labelStyle))
                    Music.MusicApplier.PlayNow(t.Definition);

                y += 30f;
            }
        }

        /// <summary>Musica propia del jugador, desde archivos de una carpeta.</summary>
        private static void DrawMusicCustom(float x, ref float y, float w)
        {
            GUI.Label(new Rect(x, y, w, 22), new GUIContent(Loc.T("mus_page_custom")), headerStyle);
            y += 28f;

            GUI.Label(new Rect(x, y, w, 36f), new GUIContent(Loc.T("mus_custom_hint")), labelStyle);
            y += 42f;

            GUI.Label(new Rect(x, y, w, 20f), new GUIContent(Music.CustomAudioLibrary.Folder), labelStyle);
            y += 26f;

            // Sin esto habia que copiar la ruta a mano desde el cartel de arriba y pegarla en el
            // explorador — con el juego en pantalla completa, imposible.
            if (ClickableBox(new Rect(x, y, w, 30f), "📂  " + Loc.T("mus_open_folder"), SlimeTheme.BackgroundButtonActive, labelStyle))
                Music.CustomAudioLibrary.OpenFolder();
            y += 38f;

            if (ClickableBox(new Rect(x, y, w * 0.5f - 3f, 30f), Loc.T("mus_refresh"), SlimeTheme.BackgroundButtonActive, labelStyle))
                Music.CustomAudioLibrary.Refresh();

            if (ClickableBox(new Rect(x + (w * 0.5f) + 3f, y, w * 0.5f - 3f, 30f), Loc.T("mus_stop"), SlimeTheme.BackgroundButton, labelStyle))
                Music.CustomAudioLibrary.Stop();
            y += 38f;

            if (!string.IsNullOrEmpty(Music.CustomAudioLibrary.NowPlaying))
            {
                GUI.Label(new Rect(x, y, w, 20f),
                    new GUIContent($"♪ {Music.CustomAudioLibrary.NowPlaying}"), labelStyle);
                y += 26f;
            }

            // Volumen: sin esto la musica propia entra pisando la del juego y no hay forma de bajarla.
            GUI.Label(new Rect(x, y, w * 0.4f, 20f),
                new GUIContent($"{Loc.T("mus_volume")}: {(int)(Music.CustomAudioLibrary.Volume * 100f)}%"), labelStyle);

            if (ClickableBox(new Rect(x + (w * 0.55f), y, 40f, 24f), "−", SlimeTheme.BackgroundButton, labelStyle))
                Music.CustomAudioLibrary.Volume -= 0.1f;

            if (ClickableBox(new Rect(x + (w * 0.55f) + 46f, y, 40f, 24f), "+", SlimeTheme.BackgroundButton, labelStyle))
                Music.CustomAudioLibrary.Volume += 0.1f;
            y += 32f;

            var files = Music.CustomAudioLibrary.AllFiles;

            if (files.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, 40f), new GUIContent(Loc.T("mus_custom_empty")), labelStyle);
                y += 46f;
                return;
            }

            foreach (var f in files)
            {
                string nombre = System.IO.Path.GetFileNameWithoutExtension(f);

                if (ClickableBox(new Rect(x, y, w, 28f), "▶  " + nombre, SlimeTheme.BackgroundButton, labelStyle))
                    Music.CustomAudioLibrary.Play(f);
                y += 32f;
            }
        }

        private static float DrawTabs(float x, float y, float w)
        {
            const float gap = 5f, row = 33f;
            int columns = w >= 450f ? 5 : 3;
            float tabW = (w - gap * (columns - 1)) / columns;
            for (int i = 0; i < MenuTabs.Length; i++)
            {
                var item = MenuTabs[i];
                var rect = new Rect(x + (i % columns) * (tabW + gap), y + (i / columns) * (row + gap), tabW, row);
                bool active = currentTab == item.Page;
                string text = Loc.T(item.Key);
                if (PointerOver(rect)) tooltipText = text;
                bool clicked;
                if (Ranch.Classic)
                    clicked = UIKit.ClickableBoxSmall(rect, text, active, tabStyle,
                        active ? SlimeTheme.BackgroundButtonActive : (Color?)null);
                else
                    clicked = MenuButton(rect, text, active ? Ranch.Rose : Ranch.Tile, tabStyle,
                        tabW >= 94f ? item.Icon : null);
                if (clicked && !active)
                {
                    #if !WORLDS_ONLY
                    if(item.Page==MenuTab.Scene && CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Scene))continue;
#endif
                    if (item.Page == MenuTab.Slimes)
                    {
                        if (!CustomSlimes.RanchNavigation.Request(CustomSlimes.RanchNavigation.Source.Tab))
                            Notify("Starlight 5 · " + Loc.T("tab_slimes") + " unavailable");
                        continue;
                    }
                    if (currentTab == MenuTab.Expansions && item.Page != currentTab)
                        Marketplace.ExpansionsPanel.ClearTextFocus();
                    currentTab = item.Page;
                    selectedPlotIndex = -1;
                    showPurchasePanel = false;
                    showEditPanel = false;
                    scrollOffset = scrollContentHeight = 0f;
                    if (item.Page == MenuTab.Config)
                        RefreshPackList();
                }
            }
            int rows = (MenuTabs.Length + columns - 1) / columns;
            return y + rows * (row + gap) - gap;
        }

        private static void DrawConfigTab(float x, ref float y, float w)
        {
            if (_configView == ConfigView.Keybinds)
            {
                DrawKeybindsTab(x, ref y, w);
                return;
            }

            UICards.SectionHeader(new Rect(x, y, w, 27f), Loc.T("cfg_title"), headerStyle, SlimeTheme.PrimaryPink);
            y += 34f;

            float labelW = w * 0.39f;
            Rect langRect = new Rect(x + labelW, y, w - labelW, 33f);
            if (Ranch.Classic) GUI.Label(new Rect(x + 10f, y, labelW - 13f, 33f), new GUIContent(Loc.T("cfg_lang")), labelStyle);
            else Ranch.Label(new Rect(x + 10f, y, labelW - 13f, 33f), Loc.T("cfg_lang"), labelStyle, Ranch.Ink);
            if (MenuButton(langRect, $"◄  {Loc.LangNames[(int)Loc.Current]}  ►", Ranch.Mint, tabStyle))
                Loc.Cycle();
            if (PointerOver(langRect)) tooltipText = Loc.T("cfg_lang_hint");
            y += 40f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_dark_mode"), SlimeTheme.DarkMode))
                SlimeTheme.ToggleDarkMode();
            y += 38f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_classic_ui"), Ranch.Classic))
            {
                Ranch.Classic = !Ranch.Classic;
                stylesReady = false;
            }
            y += 38f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("spw_visible"), Spawners.SpawnerManager.ShowMarkers))
                Spawners.SpawnerManager.ShowMarkers = !Spawners.SpawnerManager.ShowMarkers;
            y += 38f;

            var snapRect = new Rect(x, y, w, 33f);
            if (ToggleRow(snapRect, Loc.T("cfg_snap_dots"), Placement.SnapPointsOverlay.Visible))
                Placement.SnapPointsOverlay.Visible = !Placement.SnapPointsOverlay.Visible;
            if (PointerOver(snapRect)) tooltipText = Loc.T("cfg_snap_dots_tip");
            y += 38f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_diag"), ModDiagnostics.Enabled))
                ModDiagnostics.Enabled = !ModDiagnostics.Enabled;
            y += 38f;

            // Ocultar parcelas del juego: pedido de un usuario para poder rearmar el rancho a gusto.
            // OCULTA, no destruye: la parcela sigue existiendo y guardandose.
            Rect hideRect = new Rect(x, y, w, 33f);
            if (ToggleRow(hideRect, Loc.T("cfg_hide_plots"), Plots.VanillaPlotHider.Enabled))
                Plots.VanillaPlotHider.Toggle();
            if (PointerOver(hideRect)) tooltipText = Loc.T("cfg_hide_plots_hint");
            y += 44f;

            UICards.SectionHeader(new Rect(x, y, w, 25f), Loc.T("cfg_perf"), headerStyle, SlimeTheme.GlowCyan);
            y += 30f;

            Rect perfRect = new Rect(x, y, w, 34f);
            if (MenuButton(perfRect, $"◄  {PerformanceMode.CurrentName}  ►", Ranch.Mint, tabStyle))
                PerformanceMode.Cycle();
            if (PointerOver(perfRect)) tooltipText = Loc.T("cfg_perf_hint");
            y += 39f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_owned_assets"), SceneBuilder.OwnedAssetCache.Enabled))
                SceneBuilder.OwnedAssetCache.Enabled = !SceneBuilder.OwnedAssetCache.Enabled;
            y += 38f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_placed_stream"), SceneBuilder.PlacedCellStreamer.Enabled))
                SceneBuilder.PlacedCellStreamer.Enabled = !SceneBuilder.PlacedCellStreamer.Enabled;
            y += 44f;

            UICards.SectionHeader(new Rect(x, y, w, 25f), Loc.T("cfg_options"), headerStyle, SlimeTheme.PrimaryPink);
            y += 30f;

            Rect costRect = new Rect(x, y, w, 40);
            if (ClickableBox(costRect, CreativeMode.Enabled ? Loc.T("cfg_creative_on") : (StructureManager.DebugOneNewbuck ? Loc.T("cfg_cost_test") : Loc.T("cfg_cost_real")), SlimeTheme.BackgroundButton, labelStyle))
            {
                // Ciclo: real → test 1 NB → creativo 0 → real
                if (CreativeMode.Enabled)
                {
                    CreativeMode.Enabled = false;
                    StructureManager.DebugOneNewbuck = false;
                    PlotDefinitions.DebugOneNewbuck = false;
                    Houses.HouseManager.DebugOneNewbuck = false;
                }
                else if (StructureManager.DebugOneNewbuck)
                {
                    CreativeMode.Enabled = true;
                }
                else
                {
                    StructureManager.DebugOneNewbuck = true;
                    PlotDefinitions.DebugOneNewbuck = true;
                    Houses.HouseManager.DebugOneNewbuck = true;
                }
            }
            y += 46f;

            if (ToggleRow(new Rect(x, y, w, 33f), Loc.T("cfg_hide_edit_hud"), Gadgets.GadgetEditor.ShowNearGadgetPrompt))
                Gadgets.GadgetEditor.ShowNearGadgetPrompt = !Gadgets.GadgetEditor.ShowNearGadgetPrompt;
            y += 38f;

            Rect wipeRect = new Rect(x, y, w, 36f);
            string wipeLabel = _wipeAssetsStage > 0 ? Loc.T("cfg_wipe_assets_sure") : Loc.T("cfg_wipe_assets");
            if (MenuButton(wipeRect, wipeLabel, _wipeAssetsStage > 0 ? Ranch.Danger : Ranch.Rose, tabStyle))
            {
                if (_wipeAssetsStage == 0) _wipeAssetsStage = 1;
                else
                {
                    _wipeAssetsStage = 0;
                    ClearSceneAssets();
                }
            }
            if (PointerOver(wipeRect)) tooltipText = Loc.T("cfg_wipe_assets_hint");
            y += 40f;

            if (MenuButton(new Rect(x, y, w, 33f), Loc.T("cfg_show_tut"), Ranch.Mint, tabStyle))
                OpenTutorial();
            y += 44f;

            UICards.SectionHeader(new Rect(x, y, w, 25f), Loc.T("cfg_pad"), headerStyle, SlimeTheme.GlowCyan);
            y += 30f;
            string padTxt = GamepadHelper.Available
                    ? $"{Loc.T("cfg_pad_ok")}: {GamepadHelper.Name}" : Loc.T("cfg_pad_none");
            if (Ranch.Classic) GUI.Label(new Rect(x + 7f, y, w - 14f, 22f), new GUIContent(padTxt), labelStyle);
            else Ranch.Label(new Rect(x + 7f, y, w - 14f, 22f), padTxt, labelStyle, Ranch.Ink);
            y += 25f;
            DrawNote(x, ref y, w, Loc.T("cfg_pad_help"));
            Rect keysBtn = new Rect(x, y, w, 40);
            if (MenuButton(keysBtn, Loc.T("cfg_keybinds_btn"), Ranch.Teal, tabStyle))
            {
                _configView = ConfigView.Keybinds;
                scrollOffset = 0f;
            }
            y += 48f;

            DrawNote(x, ref y, w, Loc.T("cfg_keys"));
            UICards.SectionHeader(new Rect(x, y, w, 25f), Loc.T("cfg_save_title"), headerStyle, SlimeTheme.PrimaryPink);
            y += 31f;

            Rect vanillaRect = new Rect(x, y, w, 36);
            if (MenuButton(vanillaRect, Loc.T("cfg_vanilla_prep"), Ranch.Rose, tabStyle, "save"))
            {
                SaveData.VanillaSavePrep.Prepare();
                SetPackStatus(SaveData.VanillaSavePrep.LastStatus);
            }
            if (PointerOver(vanillaRect)) tooltipText = Loc.T("cfg_vanilla_hint");
            y += 42f;

            GUI.Label(new Rect(x + 4, y, w - 8, 22), new GUIContent(Loc.T("credits_aidanamite")), smallLabelStyle);
            y += 26f;

            RefreshPackListIfStale();

            Rect folderRect = new Rect(x, y, w, 36);
            if (ClickableBox(folderRect, Loc.T("cfg_open_folder"), SlimeTheme.BackgroundButtonActive, labelStyle))
                ModPackManager.OpenImportsFolder();
            y += 42f;

            Rect backupRect = new Rect(x, y, w * 0.48f, 36);
            if (ClickableBox(backupRect, Loc.T("cfg_backup_now"), SlimeTheme.BackgroundButton, smallLabelStyle))
            {
                string p = ModPackManager.CreateBackup(null);
                RefreshPackList();
                SetPackStatus(p != null ? Loc.T("cfg_pack_ok") + ModPackManager.GetDisplayName(FindPackByPath(p)) : Loc.T("cfg_pack_fail"));
            }
            Rect exportRect = new Rect(x + w * 0.52f, y, w * 0.48f, 36);
            if (ClickableBox(exportRect, Loc.T("cfg_export"), SlimeTheme.BackgroundButton, smallLabelStyle))
            {
                string p = ModPackManager.ExportCurrent(null);
                RefreshPackList();
                SetPackStatus(p != null ? Loc.T("cfg_pack_ok") + ModPackManager.GetDisplayName(FindPackByPath(p)) : Loc.T("cfg_pack_fail"));
            }
            y += 42f;

            if (_packList.Count > 0)
            {
                var entry = _packList[Mathf.Clamp(_selectedPackIndex, 0, _packList.Count - 1)];
                string display = ModPackManager.GetDisplayName(entry);
                string kindHint = entry.Kind == "backup" ? Loc.T("cfg_kind_backup") : Loc.T("cfg_kind_import");

                GUI.Label(new Rect(x, y, w, 18), new GUIContent(Loc.T("cfg_selected_save")), smallLabelStyle);
                y += 22f;

                Rect prevBtn = new Rect(x, y, w * 0.12f, 36);
                Rect selRect = new Rect(x + w * 0.14f, y, w * 0.72f, 36);
                Rect nextBtn = new Rect(x + w * 0.88f, y, w * 0.12f, 36);
                if (ClickableBox(prevBtn, "◄", SlimeTheme.BackgroundButton, labelStyle))
                    _selectedPackIndex = (_selectedPackIndex - 1 + _packList.Count) % _packList.Count;
                Fill(selRect, SlimeTheme.BackgroundButtonActive);
                GUI.Label(new Rect(selRect.x + 6, selRect.y + 4, selRect.width - 12, selRect.height - 8),
                    new GUIContent(display + "\n" + kindHint), smallLabelStyle);
                if (ClickableBox(nextBtn, "►", SlimeTheme.BackgroundButton, labelStyle))
                    _selectedPackIndex = (_selectedPackIndex + 1) % _packList.Count;
                y += 42f;

                if (_packRenameMode)
                {
                    GUI.Label(new Rect(x, y, w, 18), new GUIContent(Loc.T("cfg_rename_hint")), smallLabelStyle);
                    y += 22f;
                    // Campo a mano — GUI.TextField crashea nativo en Unity 6 Il2Cpp (ReadOnlySpan).
                    Rect renameField = new Rect(x, y, w * 0.62f, 32);
                    DrawPackRenameField(renameField);
                    if (ClickableBox(new Rect(x + w * 0.64f, y, w * 0.34f, 32), Loc.T("cfg_rename_ok"), SlimeTheme.BackgroundButton, smallLabelStyle))
                    {
                        bool ok = ModPackManager.RenamePack(entry.Path, _packRenameDraft);
                        RefreshPackList();
                        _packRenameMode = false;
                        _packRenameFocused = false;
                        SetPackStatus(ok ? Loc.T("cfg_rename_done") : Loc.T("cfg_pack_fail"));
                    }
                    y += 38f;
                }
                else
                {
                    Rect renameRect = new Rect(x, y, w, 32);
                    if (ClickableBox(renameRect, Loc.T("cfg_rename"), SlimeTheme.BackgroundButton, smallLabelStyle))
                    {
                        _packRenameDraft = display;
                        _packRenameMode = true;
                        _packRenameFocused = true;
                    }
                    y += 38f;
                }

                Rect restoreRect = new Rect(x, y, w, 36);
                if (ClickableBox(restoreRect, Loc.T("cfg_restore"), SlimeTheme.BackgroundButtonActive, labelStyle))
                {
                    bool ok = ModPackManager.RestoreBackup(entry.Path);
                    SetPackStatus(ok ? Loc.T("cfg_reload_hint") : Loc.T("cfg_pack_fail"));
                }
                y += 42f;

                Rect mergeRect = new Rect(x, y, w * 0.48f, 36);
                if (ClickableBox(mergeRect, Loc.T("cfg_import_merge"), SlimeTheme.BackgroundButton, smallLabelStyle))
                {
                    bool ok = ModPackManager.ImportPack(entry.Path, replaceAll: false);
                    SetPackStatus(ok ? Loc.T("cfg_reload_hint") : Loc.T("cfg_pack_fail"));
                }
                Rect replaceRect = new Rect(x + w * 0.52f, y, w * 0.48f, 36);
                if (ClickableBox(replaceRect, Loc.T("cfg_import_replace"), SlimeTheme.BackgroundButton, smallLabelStyle))
                {
                    bool ok = ModPackManager.ImportPack(entry.Path, replaceAll: true);
                    SetPackStatus(ok ? Loc.T("cfg_reload_hint") : Loc.T("cfg_pack_fail"));
                }
                y += 42f;
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 36), new GUIContent(Loc.T("cfg_no_saves")), smallLabelStyle);
                y += 42f;
            }

            GUI.Label(new Rect(x + 4, y, w - 8, 56), new GUIContent(Loc.T("cfg_pack_hint")), smallLabelStyle);
            y += 60f;

            // ── ZONA PELIGROSA: CLEAR ALL (doble confirmación) ──────────────
            y += 6f;
            Color cRed = new Color(0.80f, 0.16f, 0.20f);
            Color cRedHi = new Color(0.95f, 0.28f, 0.32f);
            GUI.Label(new Rect(x, y, w, 22), new GUIContent(Loc.T("cfg_clear_title")), headerStyle);
            y += 28f;

            if (_clearStage == 0)
            {
                if (ClickableBox(new Rect(x, y, w, 40), Loc.T("cfg_clear_btn"), cRed, labelStyle))
                    _clearStage = 1;
                y += 44f;
                GUI.Label(new Rect(x + 4, y, w - 8, 40),
                    new GUIContent(Loc.T("cfg_clear_hint")),
                    smallLabelStyle);
                y += 44f;
            }
            else if (_clearStage == 1)
            {
                GUI.Label(new Rect(x, y, w, 24), new GUIContent(Loc.T("cfg_clear_sure")), labelStyle);
                y += 30f;
                if (ClickableBox(new Rect(x, y, w * 0.48f, 40), Loc.T("cfg_clear_yes"), cRedHi, labelStyle)) _clearStage = 2;
                if (ClickableBox(new Rect(x + w * 0.52f, y, w * 0.48f, 40), Loc.T("btn_cancel"), SlimeTheme.BackgroundButton, labelStyle)) _clearStage = 0;
                y += 46f;
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 24), new GUIContent(Loc.T("cfg_clear_really")), labelStyle);
                y += 30f;
                if (ClickableBox(new Rect(x, y, w * 0.48f, 40), Loc.T("cfg_clear_yes_all"), cRed, labelStyle))
                {
                    int n = ExecuteClearAll();
                    _clearStage = 0;
                    SetPackStatus(string.Format(Loc.T("cfg_clear_done"), n));
                }
                if (ClickableBox(new Rect(x + w * 0.52f, y, w * 0.48f, 40), Loc.T("btn_cancel"), SlimeTheme.BackgroundButton, labelStyle)) _clearStage = 0;
                y += 46f;
            }

            if (!string.IsNullOrEmpty(_packStatus) && Time.realtimeSinceStartup < _packStatusUntil)
                DrawNote(x, ref y, w, _packStatus);
        }

        /// <summary>Borra TODO el contenido custom (plots, estructuras, trazos, polígonos) de la escena y del
        /// save, al instante. Devuelve cuántos plots+estructuras había. Sirve para limpiar de cero (incluida la
        /// contaminación vieja entre saves).</summary>
        internal static int ExecuteClearAll()
        {
            int n = 0;
            try { n += Plots.PlotData.Count; } catch { }
            try { n += StructureManager.PlacedCount; } catch { }

            try { Plots.PlotData.DestroyAndClearAll(); } catch { }
            try { StructureManager.DestroyAndClearAll(); } catch { }
            try { Placement.FreeDrawTool.DestroyAndClearAll(); } catch { }
            try { Placement.PolygonTool.DestroyAndClearAll(); } catch { }

            try { SaveData.ModDataManager.WipeAllCustomData(); } catch { }

            // Limpiar estado en memoria de los sistemas dependientes (registro, luces, jardines).
            try { Placement.CorralRegistrationHelper.ClearRegistrationState(); } catch { }
            try { Placement.StructureLightHelper.Reset(); } catch { }
            try { Placement.GardenDriver.Reset(); } catch { }
            return n;
        }

        private static void DrawKeybindsTab(float x, ref float y, float w)
        {
            GUI.Label(new Rect(x, y, w, 22), new GUIContent(Loc.T("cfg_keybinds_title")), headerStyle);
            y += 30f;

            Rect back = new Rect(x, y, w, 34);
            if (ClickableBox(back, Loc.T("cfg_back"), SlimeTheme.BackgroundButton, labelStyle))
            {
                _configView = ConfigView.Main;
                _rebindAction = null;
            }
            y += 42f;

            if (_rebindAction.HasValue)
            {
                GUI.Label(new Rect(x, y, w, 40), new GUIContent(Loc.T("cfg_keybind_press")), labelStyle);
                y += 44f;
            }

            foreach (ModAction action in new[] { ModAction.OpenMenu, ModAction.PaintTool, ModAction.RemoveTool, ModAction.ConfirmEdit, ModAction.DeleteSceneModel })
            {
                string label = ModKeybinds.Label(action);
                string key = _rebindAction == action ? "..." : ModKeybinds.KeyName(ModKeybinds.Get(action));
                Rect row = new Rect(x, y, w, 38);
                if (ClickableBox(row, $"{label}:  [{key}]", SlimeTheme.BackgroundButton, labelStyle))
                    _rebindAction = action;
                y += 44f;
            }

            y += 8f;
            Rect reset = new Rect(x, y, w, 36);
            if (ClickableBox(reset, Loc.T("cfg_keybind_reset"), SlimeTheme.BackgroundButton, labelStyle))
            {
                ModKeybinds.ResetDefaults();
                _rebindAction = null;
            }
            y += 40f;
        }

        internal static ModAction? Binding { get=>_rebindAction; set=>_rebindAction=value; }
        internal static void UpdateKeybindCapture()
        {
            if (!_rebindAction.HasValue || (!IsVisible && !CustomSlimes.RanchNavigation.Active)) return;
            if (InputHelper.GetKeyDown(KeyCode.Escape))
            {
                _rebindAction = null;
                return;
            }
            for (KeyCode k = KeyCode.F1; k <= KeyCode.F12; k++)
            {
                if (InputHelper.GetKeyDown(k))
                {
                    ModKeybinds.Set(_rebindAction.Value, k);
                    _rebindAction = null;
                    return;
                }
            }
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++)
            {
                if (InputHelper.GetKeyDown(k))
                {
                    ModKeybinds.Set(_rebindAction.Value, k);
                    _rebindAction = null;
                    return;
                }
            }
            for (KeyCode k = KeyCode.Alpha0; k <= KeyCode.Alpha9; k++)
            {
                if (InputHelper.GetKeyDown(k))
                {
                    ModKeybinds.Set(_rebindAction.Value, k);
                    _rebindAction = null;
                    return;
                }
            }
            KeyCode[] extras = { KeyCode.Return, KeyCode.Space, KeyCode.Tab, KeyCode.Backspace,
                KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
                KeyCode.PageUp, KeyCode.PageDown, KeyCode.Home, KeyCode.End,
                KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Minus, KeyCode.Equals,
                KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.Backslash,
                KeyCode.Semicolon, KeyCode.Quote, KeyCode.LeftControl, KeyCode.LeftAlt,
                KeyCode.LeftShift, KeyCode.RightShift, KeyCode.KeypadPlus, KeyCode.KeypadMinus,
                KeyCode.KeypadEnter, KeyCode.KeypadPeriod, KeyCode.KeypadDivide, KeyCode.KeypadMultiply };
            foreach (var k in extras)
            {
                if (InputHelper.GetKeyDown(k))
                {
                    ModKeybinds.Set(_rebindAction.Value, k);
                    _rebindAction = null;
                    return;
                }
            }
        }

        private static void ClearSceneAssets()
        {
            try
            {
                int n = SceneBuilder.SceneModelLibrary.WipeDownloadedAssets();
                SetPackStatus(string.Format(Loc.T("cfg_wipe_assets_done"), n));
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("ClearSceneAssets", ex);
                SetPackStatus(Loc.T("cfg_wipe_assets_failed") + " " + ex.GetBaseException().Message);
            }
        }

        private static void SetPackStatus(string msg)
        {
            _packStatus = msg;
            _packStatusUntil = Time.realtimeSinceStartup + 6f;
        }

        /// <summary>Campo de texto a mano (sin GUI.TextField — crash nativo Il2Cpp).</summary>
        private static void DrawPackRenameField(Rect sr)
        {
            Fill(sr, SlimeTheme.BackgroundInput);
            var e = Event.current;
            if (e != null && e.type == EventType.MouseDown && e.button == 0)
                _packRenameFocused = sr.Contains(e.mousePosition);

            if (_packRenameFocused && e != null && e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Backspace)
                {
                    if (!string.IsNullOrEmpty(_packRenameDraft) && _packRenameDraft.Length > 0)
                        _packRenameDraft = _packRenameDraft.Substring(0, _packRenameDraft.Length - 1);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    _packRenameFocused = false;
                    e.Use();
                }
                else
                {
                    char c = e.character;
                    if (c != '\0' && !char.IsControl(c) && (_packRenameDraft?.Length ?? 0) < 48)
                    {
                        _packRenameDraft = (_packRenameDraft ?? "") + c;
                        e.Use();
                    }
                }
            }

            string shown = _packRenameDraft ?? "";
            string caret = _packRenameFocused && ((int)(Time.realtimeSinceStartup * 2f) % 2 == 0) ? "|" : "";
            GUI.Label(new Rect(sr.x + 6, sr.y, sr.width - 12, sr.height),
                new GUIContent(shown + caret), smallLabelStyle);
        }

        private static void RefreshPackList()
        {
            _packListRefresh = Time.realtimeSinceStartup;
            try { _packList = ModPackManager.ListPacks(); }
            catch { _packList = new List<ModPackManager.PackEntry>(); }
            if (_packList.Count == 0)
                _selectedPackIndex = 0;
            else if (_selectedPackIndex >= _packList.Count)
                _selectedPackIndex = 0;
        }

        private static void RefreshPackListIfStale()
        {
            if (Time.realtimeSinceStartup - _packListRefresh > 2f)
                RefreshPackList();
        }

        private static ModPackManager.PackEntry FindPackByPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            foreach (var p in _packList)
                if (p != null && p.Path == path) return p;
            return new ModPackManager.PackEntry { Path = path, FileName = System.IO.Path.GetFileName(path), Label = System.IO.Path.GetFileNameWithoutExtension(path) };
        }

        /// <summary>Color de acento por tipo de plot → cada tarjeta se identifica de un vistazo.</summary>
        private static Color PlotAccent(string icon)
        {
            // Paleta PASTEL (tipo Slimepedia): tonos suaves, nada chillón — los saturados rompían la estética cute.
            switch (icon)
            {
                case "corral": return new Color(0.96f, 0.62f, 0.72f);
                case "garden": return new Color(0.62f, 0.85f, 0.64f);
                case "coop":   return new Color(0.98f, 0.82f, 0.55f);
                case "silo":   return new Color(0.70f, 0.76f, 0.92f);
                case "incin":  return new Color(0.96f, 0.66f, 0.56f);
                case "pond":   return new Color(0.60f, 0.84f, 0.92f);
                default:       return new Color(0.95f, 0.70f, 0.80f);
            }
        }

        private static void DrawPlotsTab(float x, ref float y, float w)
        {
            string balanceTxt = cachedBalance < 0 ? Loc.T("newbucks_nogame") : string.Format(Loc.T("newbucks_balance"), cachedBalance);
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(balanceTxt), priceStyle);
            y += 26f;

            // Encabezado de sección con acento (antes era un texto suelto).
            Themes.UICards.SectionHeader(new Rect(x, y, w, 24), Loc.T("hdr_plots_buy"), headerStyle, SlimeTheme.GlowCyan);
            y += 30f;
            if (!Placement.GardenPlantableStore.Ready)
                DrawNote(x, ref y, w, Loc.T("garden_unlock_need"));

            // TARJETAS: icono del tipo de plot + nombre + tamaño + precio con moneda (antes: lista de botones planos).
            for (int i = 0; i < PlotDefinitions.AllPlots.Length; i++)
            {
                var plot = PlotDefinitions.AllPlots[i];
                if (plot.IsHouse) continue;
                bool isSelected = selectedPlotIndex == i;
                int cost = PlotDefinitions.GetCost(plot.Type, selectedSize);
                string name = Loc.PlotName(plot.Type);

                Rect card = new Rect(x, y, w, 46);
                string ic = Themes.UICards.GuessIcon(plot.Type.ToString() + " " + name);
                Color accent = PlotAccent(ic);
                if (Themes.UICards.Row(card, ic, name, selectedSize.ToString().Replace("Size", ""), cost.ToString(),
                                       accent, isSelected, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
                {
                    selectedPlotIndex = i;
                    showPurchasePanel = true;
                }

                if (PointerOver(card))
                    tooltipText = plot.Description;

                y += 51f;
            }

            y += 10f;
            DrawPlacedPlotsList(x, ref y, w);
        }

        private static void DrawHousesTab(float x, ref float y, float w)
        {
            UICards.SectionHeader(new Rect(x, y, w, 26f), Loc.T("hdr_houses"), headerStyle, SlimeTheme.PrimaryPink);
            y += 34f;

            // ── PREFABS DE CASAS ──
            Rect selRect = new Rect(x, y, w, 40f);
            if (MenuButton(selRect, Loc.T("prefab_select_save"), Ranch.Teal, tabStyle, "save"))
            {
                CloseMenu();
                Placement.PrefabTool.StartSelection();
            }
            if (PointerOver(selRect))
                tooltipText = Loc.T("prefab_select_tip");
            y += 46f;

            // Toggle: mostrar/ocultar los consejos on-screen de prefabs (persiste entre partidas).
            bool pfHidden = Placement.PrefabTool.HintsHidden;
            if (ToggleRow(new Rect(x, y, w, 31f), Loc.T("pf_hints_toggle"), !pfHidden))
                Placement.PrefabTool.HintsHidden = !pfHidden;
            y += 38f;

            var prefabs = SaveData.PrefabManager.List();
            GUI.Label(new Rect(x, y, w, 20), new GUIContent($"{Loc.T("prefab_saved_list")}  ({prefabs.Count})"), headerStyle);
            y += 26f;
            if (prefabs.Count == 0)
            {
                GUI.Label(new Rect(x + 4, y, w - 8, 20), new GUIContent(Loc.T("prefab_none_yet")), smallLabelStyle);
                y += 24f;
            }
            else
            {
                for (int i = 0; i < prefabs.Count; i++)
                {
                    var p = prefabs[i];
                    Rect row = new Rect(x, y, w - 44f, 46f);
                    if (UICards.Row(row, "prefab", p.Name, $"{p.Parts.Count} {Loc.T("prefab_pieces")}", p.Price.ToString(),
                        SlimeTheme.PrimaryPink, false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
                    {
                        CloseMenu();
                        Placement.PrefabTool.StartPlacement(p);
                    }
                    if (PointerOver(row))
                        tooltipText = Loc.T("prefab_place_tip");
                    Rect del = new Rect(x + w - 38f, y + 4f, 38f, 38f);
                    if (MenuButton(del, "×", Ranch.Blush, tabStyle))
                        SaveData.PrefabManager.Delete(p.Name);
                    y += 51f;
                }
            }

            y += 10f;
            Rect closeRect = new Rect(x, y, w, 40);
            if (ClickableBox(closeRect, Loc.T("prefab_open_folder"), SlimeTheme.BackgroundButton, smallLabelStyle))
                SaveData.PrefabManager.OpenFolder();
            y += 44f;
        }

        /// <summary>Fila de botones de categoría (estilo Sims): Muros, Puertas, Ventanas, Pisos, etc.</summary>
        /// <summary>Paleta por categoría de bloque: cada chip tiene su color → se distinguen de un vistazo.</summary>
        private static Color CatColor(int i)
        {
            // PASTEL suave (misma familia que los plots): distinguen sin gritar ni ensuciar el panel crema.
            Color[] pal = {
                new Color(0.96f, 0.66f, 0.73f),   // Walls
                new Color(0.94f, 0.76f, 0.63f),   // Half Walls
                new Color(0.78f, 0.72f, 0.95f),   // Doors
                new Color(0.64f, 0.85f, 0.95f),   // Windows
                new Color(0.68f, 0.88f, 0.72f),   // Floors
                new Color(0.97f, 0.80f, 0.56f),   // Roofs
                new Color(0.74f, 0.82f, 0.96f),   // Stairs
                new Color(0.86f, 0.79f, 0.65f),   // Fences
                new Color(0.90f, 0.72f, 0.90f),   // Pillars
                new Color(0.66f, 0.86f, 0.86f),   // Bridges
                new Color(0.98f, 0.72f, 0.84f),   // Decoration
            };
            return pal[i % pal.Length];
        }

        // Borrar-lo-dibujado necesita confirmación (1er click arma, 2do borra).
        private static bool _eraseArmed;

        private static void DrawStructCategoryRow(float x, ref float y, float w)
        {
            int perRow = 3;
            float bw = (w - (perRow - 1) * 4f) / perRow;
            for (int i = 0; i < CatOrder.Length; i++)
            {
                int col = i % perRow;
                if (i > 0 && col == 0) y += 28f;
                Rect r = new Rect(x + col * (bw + 4f), y, bw, 26f);
                bool active = structCat == CatOrder[i];
                // CHIP con color propio por categoría + icono → antes eran todos rectángulos beige iguales.
                string cname = CatName(i);
                if (Themes.UICards.Chip(r, cname, Themes.UICards.GuessIcon(CatOrder[i].ToString() + " " + cname),
                                        CatColor(i), active, tabStyle, pointerEnabled))
                { structCat = CatOrder[i]; }
            }
            y += 32f;
        }

        private static void DrawStructuresTab(float x, ref float y, float w)
        {
            UICards.SectionHeader(new Rect(x, y, w, 26f), Loc.T("hdr_structures"), headerStyle, SlimeTheme.PrimaryPink);
            y += 34f;

            // CAMBIAR MATERIAL: activa el pincel (apuntás a una estructura y click izq aplica; Q = material, E = color).
            Rect matRect = new Rect(x, y, w, 42);
            if (ClickableBox(matRect, PaintTool.Active ? Loc.T("material_on") : Loc.T("btn_changemat"), SlimeTheme.BackgroundButtonActive, labelStyle))
            { if (!PaintTool.Active) PaintTool.Toggle(); CloseMenu(); }
            if (PointerOver(matRect))
                tooltipText = Loc.T("tip_paint", "Aim at a structure and left-click. Q = material · E = color · R = Paint/Texture.");
            y += 50f;

            DrawStructCategoryRow(x, ref y, w);

            var defs = StructureManager.StructureDefinitions;
            int shown = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                var s = defs[i];
                if (s.Category != structCat) continue;
                shown++;
                bool isSelected = selectedPlotIndex == i + 200;
                int cost = StructureManager.GetCost(s);
                string name = Loc.StructName(s.Id);
                string iconKey = s.Id + " " + name;

                Rect btnRect = new Rect(x, y, w, 42f);
                if (UICards.Row(btnRect, UICards.GuessIcon(iconKey), name, "", cost.ToString(),
                    UICards.Swatch(iconKey), isSelected, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
                {
                    selectedPlotIndex = i + 200;
                    showPurchasePanel = true;
                }
                if (PointerOver(btnRect)) tooltipText = s.Description;
                y += 47f;
            }
            if (shown == 0)
            {
                GUI.Label(new Rect(x + 8, y, w - 16, 20), new GUIContent(Loc.T("no_items_cat")), smallLabelStyle);
                y += 24f;
            }
        }

        // Orden preferido de subcategorías DENTRO de cada grupo grande.
        private static readonly string[] ScbCatOrder =
            { "Suelos", "Montanas", "Acantilados", "Cuevas", "Arena", "Agua",
              "Arboles", "Arbustos", "Flores", "Pasto", "Hongos", "Musgo", "Enredaderas", "Coral",
              "Piedras", "Rocas grandes", "Cristales",
              "Muros", "Edificios", "Puentes", "Vallas", "Arcos", "Puertas",
              "Escaleras", "Plataformas", "Techos", "Pilares", "Tuberias",
              "Ruinas", "Estatuas", "Reliquias",
              "Luces", "Caminos", "Props" };

        /// <summary>Grupo grande seleccionado en el catálogo de 2 niveles del tab Scene Builder.</summary>
        private static string scbGroup;
        /// <summary>Primer click armado del botón "quitar criaturas del mod" (confirmación en dos pasos).</summary>
        private static bool _spwClearArmed;

        /// <summary>Indicador de carga animado (3 puntos que laten) para las miniaturas que aún no se renderizaron.</summary>
        private static void DrawLoadingDots(Rect area)
        {
            Fill(area, new Color(0.06f, 0.07f, 0.10f, 0.9f));
            float cx = area.x + area.width / 2f, cy = area.y + area.height / 2f;
            float t = Time.realtimeSinceStartup * 3f;
            for (int i = 0; i < 3; i++)
            {
                float a = 0.35f + 0.55f * (0.5f + 0.5f * Mathf.Sin(t - i * 0.7f));
                Fill(new Rect(cx - 10 + i * 8, cy - 2, 4, 4), new Color(0.55f, 0.75f, 0.95f, a));
            }
        }

        /// <summary>Nombre de categoría traducido para mostrar (la key interna sigue en español).</summary>
        internal static string ScbCatDisplay(string cat)
        {
            if (cat == SceneBuilder.SceneModelLibrary.AllCategories) return Loc.T("st_filter_all");
            if(cat==SceneBuilder.ConsumableCatalog.NaturalCategory)return Loc.Native("Recursos naturales","Natural resources");
            string t = Loc.T("scbcat_" + cat);
            return (string.IsNullOrEmpty(t) || t.StartsWith("scbcat_")) ? cat : t;
        }

        /// <summary>Nombre de grupo grande traducido (Terreno / Vegetación / Rocas / …).</summary>
        internal static string ScbGroupDisplay(string grp)
        {
            if (grp == SceneBuilder.SceneModelLibrary.AllCategories) return Loc.T("st_filter_all");
            string t = Loc.T("scbgrp_" + grp);
            return (string.IsNullOrEmpty(t) || t.StartsWith("scbgrp_")) ? grp : t;
        }

        // Nombres de zona legibles: compartidos con el Scene Tool vía SceneModelLibrary.PrettyZone
        // (una sola fuente de verdad para el diccionario español, en vez de dos copias).
        private static string PrettyZone(string zone) => SceneBuilder.SceneModelLibrary.PrettyZone(zone);

        private static void DrawSceneBuilderTab(float x, ref float y, float w)
        {
            int totalModels = SceneBuilder.SceneModelLibrary.VisibleCount;
            var zones = SceneBuilder.SceneModelLibrary.GetZones();
            if (Ranch.Classic)
            {
                UIKit.Fill(new Rect(x, y, w, 52f), SlimeTheme.BackgroundButton);
                UIKit.Fill(new Rect(x, y, 4f, 52f), SlimeTheme.GlowCyan);
                GUI.Label(new Rect(x + 14f, y + 3f, w - 52f, 26f),
                    new GUIContent(string.Format(Loc.T("scb_title"), totalModels, zones.Count - (zones.Contains(SceneBuilder.SceneModelLibrary.AllZones) ? 1 : 0))), headerStyle);
                GUI.Label(new Rect(x + 14f, y + 29f, w - 24f, 18f), new GUIContent(Loc.T("scb_help")), smallLabelStyle);
            }
            else
            {
                Ranch.Surface(new Rect(x, y, w, 52f), Ranch.Mint, Color.clear, 10f);
                if (Ranch.Painting)
                    UICards.IconRaw(new Rect(x + 10f, y + 9f, 19f, 19f), "scene", Ranch.TealInk);
                Ranch.Label(new Rect(x + 36f, y + 3f, w - 76f, 26f),
                    string.Format(Loc.T("scb_title"), totalModels, zones.Count - (zones.Contains(SceneBuilder.SceneModelLibrary.AllZones) ? 1 : 0)), headerStyle, Ranch.Ink);
                Ranch.Label(new Rect(x + 12f, y + 29f, w - 24f, 18f), Loc.T("scb_help"), smallLabelStyle, Ranch.TealInk);
            }
            Rect help = new Rect(x + w - 32f, y + 5f, 24f, 24f);
            if (PointerOver(help)) tooltipText = Loc.T("scb_tut_title");
            if (MenuButton(help, "?", Ranch.Teal, tabStyle))
            { _scbTutOpen = true; _scbTutPage = 0; }
            y += 60f;

            // Guardar modelos añade recursos cargados al catálogo local; las construcciones se guardan aparte.
            if (!string.IsNullOrEmpty(_packStatus) && Time.realtimeSinceStartup < _packStatusUntil)
                DrawNote(x, ref y, w, _packStatus);
            float bw2 = (w - 8f) / 2f;
            Rect saveBtn = new Rect(x, y, bw2, 32f);
            Rect texBtn = new Rect(x + bw2 + 8f, y, bw2, 32f);
            if (MenuButton(saveBtn, Loc.T("scb_save_btn"), Ranch.Blush, tabStyle, bw2 >= 168f ? "save" : null))
                SceneBuilder.SceneModelLibrary.SaveDetectedToDisk();
            if (MenuButton(texBtn, Loc.T("scb_tex_btn"), Ranch.Mint, tabStyle))
                SceneBuilder.SceneModelLibrary.RefreshTexturesLoaded();
            y += 38f;

            bool caching = SceneBuilder.NativeSceneLoader.Saving;
            string caption = caching ? Loc.T("scb_cache_stop") : Loc.T("scb_cache_all");
            if (SceneBuilder.SceneModelLibrary.NativeCatalogReady &&
                MenuButton(new Rect(x, y, w, 32f), caption, Ranch.Blush, tabStyle))
            {
                if (caching) SceneBuilder.NativeSceneLoader.CancelSave();
                else SceneBuilder.SceneModelLibrary.SaveNativeCatalog();
            }
            if (SceneBuilder.SceneModelLibrary.NativeCatalogReady) y += 38f;
            if (SceneBuilder.NativeSceneLoader.Total > 0)
            {
                string progress = string.Format(Loc.T("scb_cache_progress"), SceneBuilder.NativeSceneLoader.Processed,
                    SceneBuilder.NativeSceneLoader.Total, SceneBuilder.NativeSceneLoader.Saved);
                DrawNote(x, ref y, w, progress);
            }

            float shapeWidth = (w - 12f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var shape = (SceneBuilder.SceneLiquids.Shape)i;
                string label = SceneBuilder.SceneLiquids.ShapeName(shape);
                if (MenuButton(new Rect(x + i * (shapeWidth + 4), y, shapeWidth, 27f), label,
                    SceneBuilder.SceneLiquids.SelectedShape == shape ? Ranch.Teal : Ranch.Tile, smallLabelStyle))
                    SceneBuilder.SceneLiquids.SelectedShape = shape;
            }
            y += 31f;
            GUI.Label(new Rect(x + 2, y, w - 4, 20), new GUIContent(Loc.T("liquid_scale")), smallLabelStyle);
            y += 22f;
            if (MenuButton(new Rect(x, y, bw2, 30f), Loc.T("scb_water"), Ranch.Teal, tabStyle))
            { CloseMenu(); SceneBuilder.SceneLiquids.Select(false); }
            if (MenuButton(new Rect(x + bw2 + 8f, y, bw2, 30f), Loc.T("scb_lava"), Ranch.Rose, tabStyle))
            { CloseMenu(); SceneBuilder.SceneLiquids.Select(true); }
            y += 36f;

            // Herramienta de escena: agarrar / mover / rotar / borrar lo YA colocado apuntando con la mira.
            if (MenuButton(new Rect(x, y, w, 33f), Loc.T("scb_tool_btn"), Ranch.Plum, tabStyle, "shape"))
            { SceneBuilder.SceneBuilderTool.StartSceneTool(); CloseMenu(); }
            y += 39f;

            if (MenuButton(new Rect(x, y, w, 35f), $"{Loc.T("spw_btn")}  ({Spawners.SpawnerManager.Count})",
                Ranch.Teal, tabStyle, "deco"))
            { CloseMenu(); Spawners.SpawnerMenuUI.Open(); }
            y += 42f;

            // Quitar las criaturas creadas por el mod (dos clicks para confirmar). No toca las del juego.
            string spwClear = _spwClearArmed
                ? Loc.T("spw_clear_confirm")
                : $"{Loc.T("spw_clear")}  ({Spawners.SpawnerManager.CountSpawned()})";
            if (MenuButton(new Rect(x, y, w, 28f), spwClear,
                _spwClearArmed ? Ranch.Danger : Ranch.Blush, smallLabelStyle, "trash"))
            {
                if (_spwClearArmed) { Spawners.SpawnerManager.RemoveAllSpawned(); _spwClearArmed = false; }
                else _spwClearArmed = true;
            }
            y += 32f;

            // Botón modo borrar escena: apuntás y click para borrar modelos colocados (mismo editor unificado).
            if (MenuButton(new Rect(x, y, w, 28f), Loc.T("scb_del_tool_btn"), Ranch.Blush, smallLabelStyle, "trash"))
            {
                SceneBuilder.SceneBuilderTool.StartSceneTool();
                SceneBuilder.SceneBuilderTool.SetToolMode(SceneBuilder.ToolMode.Delete);
                CloseMenu();
            }
            y += 32f;
            if (MenuButton(new Rect(x, y, w, 28f), Loc.T("zone_solids"), Ranch.Teal, smallLabelStyle, "shape"))
            {
                SceneBuilder.SceneBuilderTool.StartSceneTool();
                SceneBuilder.SceneToolGUI.OpenSolids();
                CloseMenu();
            }
            y += 36f;
            if (SceneBuilder.SceneModelStore.Working)
            {
                int wd = SceneBuilder.SceneModelStore.WorkDone, wt = SceneBuilder.SceneModelStore.WorkTotal;
                Rect bar = new Rect(x, y + 20f, w, 5f);
                Ranch.Surface(bar, Ranch.Shell, Color.clear, 3f);
                float frac = wt > 0 ? Mathf.Clamp01(wd / (float)wt) : 0f;
                Ranch.Surface(new Rect(bar.x, bar.y, bar.width * frac, bar.height), Ranch.Teal, Color.clear, 3f);
                Ranch.Label(new Rect(x + 4f, y, w - 8f, 18f), string.Format(Loc.T("scb_working"), wd, wt),
                    smallLabelStyle, Ranch.TealInk);
                y += 32f;
            }
            else
            {
                string tip = string.Format(Loc.T("scb_save_tip"), SceneBuilder.SceneModelStore.BakedCount);
                float textH = Mathf.Ceil(tooltipStyle.CalcHeight(new GUIContent(tip), w - 16f));
                Ranch.Label(new Rect(x + 8f, y, w - 16f, textH), tip, tooltipStyle, Ranch.Muted);
                if (PointerOver(saveBtn)) tooltipText = tip;
                y += textH + 8f;
            }
            UICards.SectionHeader(new Rect(x, y, w, 25f),
                string.Format(Loc.T("scb_builds"), SceneBuilder.SceneBuilderManager.Count), headerStyle, SlimeTheme.GlowCyan);
            y += 30f;

            if (zones.Count == 0)
            {
                string scanning = Loc.T("scb_scanning");
                float messageH = Mathf.Ceil(tooltipStyle.CalcHeight(new GUIContent(scanning), w - 16f));
                Ranch.Label(new Rect(x + 8f, y + 4f, w - 16f, messageH), scanning, tooltipStyle, Ranch.Muted);
                y += messageH + 10f;
                return;
            }

            // ── Selector de ZONA: barra CLICKEABLE (con ▼) que despliega la lista + flechas para ir rápido ──
            if (string.IsNullOrEmpty(scbZone) || !zones.Contains(scbZone))
            { scbZone = SceneBuilder.SceneModelLibrary.DefaultZone() ?? zones[0]; scbCat = null; }
            float yAtSelector = y;
            void ChooseZone(string id)
            {
                scbZone = id;
                scbGroup = SceneBuilder.SceneModelLibrary.AllCategories;
                scbCat = null;
                _scbFavMode = _scbZoneOpen = false;
                scrollOffset = Mathf.Max(0f, yAtSelector + scrollOffset - 6f);
            }
            int zi = zones.IndexOf(scbZone);
            Rect zPrev = new Rect(x, y, 34, 34);
            Rect zName = new Rect(x + 38, y, w - 76, 34);
            Rect zNext = new Rect(x + w - 34, y, 34, 34);
            if (MenuButton(zPrev, "◄", Ranch.Tile, tabStyle, enabled: !_scbFavMode))
                ChooseZone(zones[(zi - 1 + zones.Count) % zones.Count]);
            string zoneLabel = _scbFavMode
                ? $"{Loc.T("scb_fav_zone")}  ({SceneBuilder.SceneFavorites.Count})   {(_scbZoneOpen ? "▲" : "▼")}"
                : $"{PrettyZone(scbZone)}  ({SceneBuilder.SceneModelLibrary.CountInZone(scbZone)})   {(_scbZoneOpen ? "▲" : "▼")}";
            if (MenuButton(zName, zoneLabel, _scbZoneOpen ? Ranch.Rose : Ranch.Mint, tabStyle))
                _scbZoneOpen = !_scbZoneOpen;
            if (MenuButton(zNext, "►", Ranch.Tile, tabStyle, enabled: !_scbFavMode))
                ChooseZone(zones[(zi + 1) % zones.Count]);
            y += 38f;

            if (MenuButton(new Rect(x, y, w, 28f), Loc.T("st_vegetables"),
                scbZone == SceneBuilder.ConsumableCatalog.MenuZoneId && scbCat == SceneBuilder.ConsumableCatalog.VegetableCategory
                    ? Ranch.Rose : Ranch.Mint, tabStyle))
            {
                scbZone = SceneBuilder.ConsumableCatalog.MenuZoneId;
                scbGroup = "Vegetacion";
                scbCat = SceneBuilder.ConsumableCatalog.VegetableCategory;
                _scbZoneOpen = false;
                _scbFavMode = false;
            }
            y += 34f;

            // ── Desplegable: lista de ZONAS + FAVORITOS separado abajo (más fácil que las flechas una por una) ──
            if (_scbZoneOpen)
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    bool sel = !_scbFavMode && zones[i] == scbZone;
                    if (y + 26f < 0 || y > scrollClipRect.height) { y += 28f; continue; }
                    Rect zr = new Rect(x, y, w, 26);
                    if (ClickableBox(zr, $"{PrettyZone(zones[i])}  ({SceneBuilder.SceneModelLibrary.CountInZone(zones[i])})",
                        sel ? SlimeTheme.PrimaryPink : SlimeTheme.BackgroundButton, smallLabelStyle))
                        ChooseZone(zones[i]);
                    y += 28f;
                }
                Fill(new Rect(x, y + 2, w, 2), SlimeTheme.GlowCyan); y += 8f;   // separador
                Rect fr = new Rect(x, y, w, 28);
                if (ClickableBox(fr, $"{Loc.T("scb_fav_zone")}  ({SceneBuilder.SceneFavorites.Count})",
                    _scbFavMode ? SlimeTheme.PrimaryPink : new Color(0.55f, 0.20f, 0.32f, 0.95f), labelStyle))
                { _scbFavMode = true; _scbZoneOpen = false; }
                y += 32f;
                DrawSceneResetButton(x, ref y, w);
                return;   // con el desplegable abierto no dibujamos la grilla (más claro)
            }

            // ── Modelos: FAVORITOS, o zona + categoría ──
            IReadOnlyList<SceneBuilder.SceneModelInfo> models;
            if (_scbFavMode)
            {
                models = SceneBuilder.SceneFavorites.View();
                GUI.Label(new Rect(x, y, w, 18), new GUIContent($"{Loc.T("scb_fav_zone")}:  ({models.Count})"), headerStyle);
                y += 24f;
            }
            else
            {
                var groupsHere = SceneBuilder.SceneModelLibrary.GetGroups(scbZone);
                if (groupsHere.Count == 0)
                {
                    DrawNote(x, ref y, w, Loc.T(SceneBuilder.SceneModelLibrary.NativeCatalogReady ? "st_empty" : "zone_loading"));
                    DrawSceneResetButton(x, ref y, w);
                    return;
                }
                if (string.IsNullOrEmpty(scbGroup) || !groupsHere.Contains(scbGroup)) scbGroup = groupsHere[0];

                // El nivel 1 va dentro de su PROPIO panel (rótulo + barra lateral + fondo tenue) para que se
                // distinga de un vistazo de la fila de subcategorías que va debajo.
                int gRows = (groupsHere.Count + 2) / 3;
                float gBoxH = 22f + gRows * 34f + 5f;
                Rect gBox = new Rect(x, y, w, gBoxH);
                if (Ranch.Classic)
                {
                    UIKit.Fill(gBox, new Color(SlimeTheme.GlowCyan.r, SlimeTheme.GlowCyan.g, SlimeTheme.GlowCyan.b, 0.10f));
                    UIKit.Fill(new Rect(gBox.x, gBox.y, 3f, gBox.height), SlimeTheme.GlowCyan);
                    GUI.Label(new Rect(x + 8f, y + 2f, w - 16f, 18f), new GUIContent(Loc.T("st_group_hdr")), smallLabelStyle);
                }
                else
                {
                    Ranch.Surface(gBox, Ranch.Mint, Color.clear, 9f);
                    Ranch.Label(new Rect(x + 8f, y + 2f, w - 16f, 18f), Loc.T("st_group_hdr"), smallLabelStyle, Ranch.TealInk);
                }
                y += 22f;

                int gPerRow = 3;
                float gcw = (w - 12f - (gPerRow - 1) * 4f) / gPerRow;
                for (int i = 0; i < groupsHere.Count; i++)
                {
                    int col = i % gPerRow;
                    Rect gr = new Rect(x + 6f + col * (gcw + 4f), y, gcw, 30);
                    bool gActive = groupsHere[i] == scbGroup;
                    if (MenuButton(gr, ScbGroupDisplay(groupsHere[i]), gActive ? Ranch.Teal : Ranch.Tile, tabStyle))
                    { scbGroup = groupsHere[i]; scbCat = null; }
                    if (col == gPerRow - 1 || i == groupsHere.Count - 1) y += 34f;
                }
                y += 8f;

                // Flecha ▼ del grupo activo hacia sus subcategorías.
                float arrowX = x + w * 0.5f;
                for (int r = 0; r < 6; r++)
                    Fill(new Rect(arrowX - (6 - r), y + r, (6 - r) * 2f, 1f), SlimeTheme.GlowCyan);
                y += 10f;

                // ── NIVEL 2: subcategorías del grupo elegido ──
                var ordered = SceneBuilder.SceneModelLibrary.CategoriesIn(scbZone, scbGroup, ScbCatOrder);
                if (ordered.Count == 0) { y += 6f; DrawSceneResetButton(x, ref y, w); return; }
                if (string.IsNullOrEmpty(scbCat) || !ordered.Contains(scbCat)) scbCat = ordered[0];

                int perRow = 3;
                float cw = (w - (perRow - 1) * 4f) / perRow;
                for (int i = 0; scbGroup != SceneBuilder.SceneModelLibrary.AllCategories && i < ordered.Count; i++)
                {
                    int col = i % perRow;
                    Rect cr = new Rect(x + col * (cw + 4f), y, cw, 30);
                    bool active = ordered[i] == scbCat;
                    int cCount = SceneBuilder.SceneModelLibrary.CountInZoneCategory(scbZone, ordered[i]);
                    if (MenuButton(cr, $"{ScbCatDisplay(ordered[i])} {cCount}", active ? Ranch.Rose : Ranch.Tile, smallLabelStyle))
                        scbCat = ordered[i];
                    if (col == perRow - 1 || i == ordered.Count - 1) y += 34f;
                }
                y += 6f;
                models = SceneBuilder.SceneModelLibrary.GetModels(scbZone, scbCat);
                GUI.Label(new Rect(x, y, w, 18), new GUIContent($"{ScbCatDisplay(scbCat)}:  ({models.Count})"), headerStyle);
                y += 24f;
            }

            if (models.Count == 0)
            {
                GUI.Label(new Rect(x + 8, y, w - 16, 20), new GUIContent(Loc.T(_scbFavMode ? "scb_fav_empty" : "scb_empty")), smallLabelStyle);
                y += 24f; DrawSceneResetButton(x, ref y, w); return;
            }

            // ── Grilla de tarjetas (estilo Sims) con botón de FAVORITO (corazón dibujado por código) ──
            int cols = w >= 328f ? 3 : 2;
            const float gap = 8f;
            float cardW = (w - (cols - 1) * gap) / cols;
            float thumbH = cardW;             // miniatura cuadrada
            const float nameH = 24f;
            float cardH = thumbH + nameH;
            string hoverFrame = null;

            var (first, end) = SceneBuilder.SceneToolGUI.VisibleModelRange(models.Count, cols, y, cardH, gap, scrollClipRect.height);
            for (int i = first; i < end; i++)
            {
                int col = i % cols, row = i / cols;
                float cx = x + col * (cardW + gap);
                float cy = y + row * (cardH + gap);
                var m = models[i];
                string mkey = m.Zone + "/" + m.Key;
                Rect card = new Rect(cx, cy, cardW, cardH);
                bool hover = PointerOver(card);
                if (hover) hoverFrame = mkey;
                float a = (mkey == _scbHoverKey) ? _scbHoverT : 0f;

                Rect favBtn = new Rect(card.xMax - 30f, card.y + 7f, 23f, 23f);
                bool overFav = PointerOver(favBtn);
                if (Ranch.Painting)
                {
                    Rect ic = new Rect(card.x + 5f, card.y + 5f, card.width - 10f, thumbH - 6f);
                    bool fav = SceneBuilder.SceneFavorites.Is(m);
                    if (Ranch.Classic)
                    {
                        UIKit.FillVGradient(card,
                            Color.Lerp(SlimeTheme.BackgroundButton, SlimeTheme.BackgroundButtonHover, 0.4f + a * 0.6f),
                            Color.Lerp(SlimeTheme.BackgroundButton, Color.black, 0.10f));
                        UIKit.Fill(new Rect(ic.x - 1, ic.y - 1, ic.width + 2, ic.height + 2), new Color(0f, 0f, 0f, 0.28f));
                        Texture2D texC = SceneBuilder.SceneThumbnailRenderer.Get(m);
                        if (texC != null) SceneBuilder.SceneThumbnailRenderer.Draw(ic, texC);
                        else DrawLoadingDots(ic);
                        var prevC = GUI.color;
                        GUI.color = UIKit.AutoText(SlimeTheme.BackgroundButton);
                        GUI.Label(new Rect(card.x + 6f, card.yMax - nameH, card.width - 12f, nameH),
                            new GUIContent(m.DisplayName), cardNameStyle);
                        GUI.color = prevC;
                        UIKit.DrawCardBorder(card, Color.Lerp(SlimeTheme.PrimaryPink, SlimeTheme.GlowCyan, a), 1f);
                        UIKit.Fill(favBtn, new Color(0f, 0f, 0f, overFav ? 0.6f : (fav ? 0.5f : 0.3f)));
                        DrawHeart(new Rect(favBtn.x + 5f, favBtn.y + 6f, 13f, 11f),
                            fav ? new Color(0.98f, 0.35f, 0.45f) : SlimeTheme.Themed(SlimeTheme.TextLightPink));
                    }
                    else
                    {
                        Ranch.Surface(card, Color.Lerp(Ranch.Tile, Ranch.Mint, a), hover ? Ranch.TealInk : Ranch.Edge, 10f, false);
                        Texture2D tex = SceneBuilder.SceneThumbnailRenderer.Get(m);
                        if (tex != null) SceneBuilder.SceneThumbnailRenderer.Draw(Ranch.Inset(ic, 3f), tex);
                        else DrawLoadingDots(ic);

                        Ranch.Label(new Rect(card.x + 6f, card.yMax - nameH, card.width - 12f, nameH),
                            m.DisplayName, cardNameStyle, Ranch.Ink);
                        Ranch.Surface(favBtn, fav ? Ranch.Rose : overFav ? Ranch.Blush : Ranch.Tile, Ranch.Frame, 11f);
                        DrawHeart(new Rect(favBtn.x + 5f, favBtn.y + 6f, 13f, 11f), fav ? Ranch.OnAccent : Ranch.PinkInk);
                    }
                }

                if (Tap(overFav)) SceneBuilder.SceneFavorites.Toggle(m);
                else if (!overFav && Tap(hover)) { SceneBuilder.SceneBuilderTool.Start(m); CloseMenu(); }
            }

            int rowsTotal = (models.Count + cols - 1) / cols;
            y += rowsTotal * (cardH + gap);

            // Suavizado del hover (solo en Repaint → no se acelera con múltiples eventos por frame).
            if (Event.current.type == EventType.Repaint)
            {
                if (hoverFrame != _scbHoverKey) { _scbHoverKey = hoverFrame; _scbHoverT = 0f; }
                else _scbHoverT = Mathf.MoveTowards(_scbHoverT, _scbHoverKey != null ? 1f : 0f, Time.deltaTime * 8f);
            }

            y += 8f;
            DrawSceneResetButton(x, ref y, w);
        }

        /// <summary>Botón "Reiniciar catálogo/texturas" al FONDO del tab; abre el popup de confirmación.</summary>
        private static void DrawSceneResetButton(float x, ref float y, float w)
        {
            Rect delBtn = new Rect(x, y, w, 26);
            if (MenuButton(delBtn, Loc.T("scb_del_btn"), Ranch.Blush, smallLabelStyle, "settings"))
                _scbDeleteOpen = true;
            y += 30f;
        }

        // Corazón dibujado por CÓDIGO (sin unicode): un mini-bitmap de celdas rellenas.
        private static readonly string[] HeartRows = { " ## ## ", "#######", "#######", " ##### ", "  ###  ", "   #   " };
        private static void DrawHeart(Rect area, Color col)
        {
            int hc = 7, hr = 6;
            float cwd = area.width / hc, chd = area.height / hr;
            for (int r = 0; r < hr; r++)
                for (int c = 0; c < hc; c++)
                    if (HeartRows[r][c] == '#')
                        UICards.RoundRectRaw(new Rect(area.x + c * cwd, area.y + r * chd, cwd + 0.6f, chd + 0.6f), col, 0f);
        }

        private static Rect SceneModalRect(float width, float height)
        {
            float w = Mathf.Min(width, Screen.width - 24f);
            float h = Mathf.Min(height, Screen.height - 24f);
            float rightOfMenu = menuWidth + 26f;
            float x = Screen.width - rightOfMenu >= w + 12f
                ? (rightOfMenu + Screen.width - w) * 0.5f
                : (Screen.width - w) * 0.5f;
            return new Rect(x, (Screen.height - h) * 0.5f, w, h);
        }

        private static Rect ScbDeletePanelRect() => SceneModalRect(460f, 226f);
        private static Rect ScbTutPanelRect() => SceneModalRect(560f, 360f);

        private static void DrawSceneDeletePopup()
        {
            if (!_scbDeleteOpen) return;
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));
            Rect p = ScbDeletePanelRect();
            DrawBackground(p);

            var title = new Rect(p.x + 12f, p.y + 12f, p.width - 24f, 37f);
            Ranch.Surface(title, Ranch.Blush, Color.clear, 9f);
            float px = p.x + 20f, pcw = p.width - 40f;
            Ranch.Label(new Rect(px, title.y, pcw, title.height), Loc.T("scb_del_title"), titleStyle, Ranch.PinkInk);
            float by = p.yMax - 50f;
            Ranch.Label(new Rect(px, title.yMax + 10f, pcw, by - title.yMax - 16f), Loc.T("scb_del_q"), bodyWrapStyle, Ranch.Ink);
            float bw = (pcw - 8f) * 0.5f;
            Rect no = new Rect(px, by, bw, 34f);
            Rect yes = new Rect(no.xMax + 8f, by, bw, 34f);
            if (MenuButton(no, Loc.T("scb_del_no"), Ranch.Tile, tabStyle))
                _scbDeleteOpen = false;
            if (MenuButton(yes, Loc.T("scb_del_yes"), Ranch.Danger, tabStyle))
            { ClearSceneAssets(); _scbDeleteOpen = false; }
        }

        private static void DrawSceneTutorial()
        {
            if (!_scbTutOpen) return;

            // Fondo atenuado (los clics fuera del panel ya se consumieron al inicio de OnGUIStatic).
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));

            Rect panel = ScbTutPanelRect();
            DrawBackground(panel);

            float px = panel.x + 20f, pcw = panel.width - 40f;
            var title = new Rect(panel.x + 12f, panel.y + 12f, panel.width - 24f, 38f);
            Ranch.Surface(title, Ranch.Mint, Color.clear, 9f);

            Ranch.Label(new Rect(px, title.y, pcw - 41f, title.height), Loc.T("scb_tut_title"), titleStyle, Ranch.Ink);
            Ranch.Label(new Rect(panel.xMax - 55f, title.y, 35f, title.height),
                string.Format(Loc.T("scb_tut_page"), _scbTutPage + 1, ScbTutPages), tabStyle, Ranch.TealInk);

            int page = Mathf.Clamp(_scbTutPage, 0, ScbTutPages - 1);
            float by = panel.yMax - 49f;
            Ranch.Label(new Rect(px, title.yMax + 10f, pcw, by - title.yMax - 53f),
                Loc.T("scb_tut_p" + (page + 1)), bodyWrapStyle, Ranch.Ink);
            bool hidden = ScbTutHidden;
            if (ToggleRow(new Rect(px, by - 39f, pcw, 31f), Loc.T("scb_tut_hide"), hidden))
                ScbTutHidden = !hidden;

            float bw = (pcw - 8f) * 0.5f;
            Rect nextBtn = new Rect(panel.xMax - 20f - bw, by, bw, 32);
            Rect prevBtn = new Rect(px, by, bw, 32);
            if (page > 0 && MenuButton(prevBtn, Loc.T("scb_tut_prev"), Ranch.Tile, tabStyle))
                _scbTutPage = page - 1;
            bool last = page >= ScbTutPages - 1;
            if (MenuButton(nextBtn, last ? Loc.T("scb_tut_close") : Loc.T("scb_tut_next"), Ranch.Rose, tabStyle))
            {
                if (last) _scbTutOpen = false; else _scbTutPage = page + 1;
            }
        }

        private static void DrawFreeBuildTab(float x, ref float y, float w)
        {
            Themes.UICards.SectionHeader(new Rect(x, y, w, 26f), Loc.T("hdr_freebuild"), headerStyle, SlimeTheme.PrimaryPink);
            y += 34f;
            DrawNote(x, ref y, w, Loc.T("fb_legacy_banner"));
            DrawNote(x, ref y, w, Loc.T("fb_legacy_detail"));
            if (!FreeBuildUnlocked)
            {
                if (MenuButton(new Rect(x, y, w, 36f), Loc.T("fb_unlock"), Ranch.Blush, tabStyle))
                    FreeBuildUnlocked = true;
                y += 42f;
                return;
            }
            DrawNote(x, ref y, w, Loc.T("free_grid_scale"));

            // ── HERRAMIENTAS como tarjetas con icono (antes: 4 botones planos iguales) ──
            Rect floorRect = new Rect(x, y, w, 46);
            if (Themes.UICards.Row(floorRect, "floor", Loc.T("btn_drawfloor"), Loc.T("fb_sub_floor"), "",
                                   new Color(0.35f, 0.75f, 0.88f), false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
            {
                PlacementManager.CancelIfPlacing();
                FloorBuilder.Start();
                CloseMenu();
            }
            if (PointerOver(floorRect))
                tooltipText = Loc.T("tip_floor", "Choose 2 corners with your aim; cost depends on area (1x1 ≈ 25 NB).");
            y += 51f;

            Rect drawRect = new Rect(x, y, w, 46);
            if (Themes.UICards.Row(drawRect, "brush", Loc.T("btn_freedraw"), Loc.T("fb_sub_draw"), "",
                                   new Color(0.55f, 0.72f, 0.95f), false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
            {
                PlacementManager.CancelIfPlacing();
                FloorBuilder.Cancel();
                FreeDrawTool.Start();
                CloseMenu();
            }
            if (PointerOver(drawRect))
                tooltipText = Loc.T("tip_freedraw", "Hold L-CLICK and sweep on a surface: leaves a flat stroke. Material = PaintTool's (F7).");
            y += 51f;

            Rect polyRect = new Rect(x, y, w, 46);
            if (Themes.UICards.Row(polyRect, "shape", Loc.T("btn_polygon"), Loc.T("fb_sub_shape"), "",
                                   new Color(0.62f, 0.55f, 0.92f), false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
            {
                PlacementManager.CancelIfPlacing();
                FloorBuilder.Cancel();
                PolygonTool.Start();
                CloseMenu();
            }
            if (PointerOver(polyRect))
                tooltipText = Loc.T("tip_polygon", "Click points to outline any shape, ENTER to fill it. Material = PaintTool's.");
            y += 51f;

            // BORRAR LO DIBUJADO: botón rojo con icono de papelera (pedido explícito).
            Rect eraseRect = new Rect(x, y, w, 46);
            if (Themes.UICards.Row(eraseRect, "trash", Loc.T("fb_erase_drawn"), Loc.T("fb_erase_sub"), "",
                                   SlimeTheme.InvalidRed, _eraseArmed, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
            {
                if (!_eraseArmed) _eraseArmed = true;      // 1er click: arma (evita borrar sin querer)
                else
                {
                    _eraseArmed = false;
                    try { StructureManager.DeleteAllDrawn(); } catch (Exception ex) { ModEntry.LogErrorOnce("EraseDrawn", ex); }
                }
            }
            if (PointerOver(eraseRect))
                tooltipText = _eraseArmed ? Loc.T("fb_erase_confirm") : Loc.T("fb_erase_tip");
            y += 51f;

            Rect rmRect = new Rect(x, y, w, 46);
            if (Themes.UICards.Row(rmRect, "trash", Loc.T("btn_remove"), Loc.T("fb_sub_remove"), "",
                                   new Color(0.92f, 0.45f, 0.32f), false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
            {
                PlacementManager.CancelIfPlacing();
                FloorBuilder.Cancel();
                RemoveTool.Start();
                CloseMenu();
            }
            if (PointerOver(rmRect))
                tooltipText = Loc.T("tip_remove", "Aim at a structure/floor/plot and click to break it. Esc/R-Click = exit.");
            y += 56f;

            Themes.UICards.SectionHeader(new Rect(x, y, w, 24), Loc.T("hdr_blocks"), headerStyle, SlimeTheme.PrimaryPink);
            y += 30f;

            DrawStructCategoryRow(x, ref y, w);

            var defs = StructureManager.StructureDefinitions;
            for (int i = 0; i < defs.Count; i++)
            {
                var s = defs[i];
                if (s.Category != structCat) continue;
                if (s.Id != null && s.Id.StartsWith("free_")) continue;   // defs internas (free_floor/free_cube)
                Rect btnRect = new Rect(x, y, w, 44);
                string sname = Loc.StructName(s.Id);
                // MUESTRA del material: el icono se tiñe con el color real del material (madera/piedra/mármol…)
                // → se distinguen de un vistazo en vez de ser todas filas beige iguales.
                Color sw = Themes.UICards.Swatch(s.Id + " " + sname);
                if (Themes.UICards.Row(btnRect, Themes.UICards.GuessIcon(s.Id + " " + sname), sname, Loc.CatName(s.Category),
                                       StructureManager.GetCost(s).ToString(), sw, false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
                {
                    StructureManager.StartPlacement(s, true);   // freeMode = true
                    PlacementManager.StartPlacement(0, PlotType.Empty, PlotSize.Size1x1, StructureManager.GetCost(s));
                    CloseMenu();
                }
                if (PointerOver(btnRect)) tooltipText = s.Description;
                y += 49f;
            }

            // Editor: lista de lo construido con borrar.
            y += 6f;
            Fill(new Rect(x, y, w, 2), SlimeTheme.BorderSubtle);
            y += 10f;
            GUI.Label(new Rect(x, y, w, 22), new GUIContent(Loc.T("hdr_your_builds")), headerStyle);
            y += 28f;

            var placed = StructureManager.GetPlaced();
            if (placed.Count == 0)
            {
                GUI.Label(new Rect(x + 10, y, w - 20, 20), new GUIContent(Loc.T("no_builds_yet")), smallLabelStyle);
                y += 25f;
            }
            else
            {
                foreach (var kv in placed)
                {
                    Rect row = new Rect(x, y, w - 70, 34);
                    Ranch.Surface(row, Ranch.Tile, Ranch.Edge, 8f);
                    Ranch.Label(new Rect(row.x + 8f, row.y, row.width - 16f, row.height), kv.Value, labelStyle, Ranch.Ink);
                    Rect del = new Rect(x + w - 64, y, 64, 34);
                    if (ClickableBox(del, Loc.T("delete_build_btn"), SlimeTheme.InvalidRed, smallLabelStyle))
                        StructureManager.DeleteStructure(kv.Key);
                    y += 38f;
                }
            }

            y += 10f;
            Rect closeRect = new Rect(x, y, w, 40);
            if (ClickableBox(closeRect, Loc.T("btn_close"), SlimeTheme.DarkPink, labelStyle))
                CloseMenu();
            y += 44f;
        }

        private static void DrawPlacedPlotsList(float x, ref float y, float w)
        {
            y += 6f;
            Themes.UICards.SectionHeader(new Rect(x, y, w, 24), Loc.T("hdr_your_plots"), headerStyle, SlimeTheme.PrimaryPink);
            y += 30f;

            var placedPlots = ModDataManager.GetAllPlots();
            if (placedPlots.Count == 0)
            {
                GUI.Label(new Rect(x + 10, y, w - 20, 20), new GUIContent(Loc.T("no_plots_yet")), smallLabelStyle);
                y += 25f;
            }
            else
            {
                for (int i = 0; i < placedPlots.Count; i++)
                {
                    var entry = placedPlots[i];
                    PlotType parsedType;
                    Enum.TryParse(entry.PlotType, out parsedType);
                    var def = PlotDefinitions.GetByType(parsedType);
                    string typeName = def != null ? Loc.PlotName(def.Type) : entry.PlotType;
                    string sizeLabel = entry.PlotSize.Replace("Size", "");

                    Rect plotRect = new Rect(x, y, w, 44);
                    string ic2 = Themes.UICards.GuessIcon(entry.PlotType + " " + typeName);
                    // Tarjeta con icono + nombre + "tamaño · nivel". El nivel se muestra como subtítulo legible.
                    if (Themes.UICards.Row(plotRect, ic2, typeName, $"{sizeLabel}  ·  Lv.{entry.UpgradeLevel}", "",
                                           PlotAccent(ic2), false, labelStyle, smallLabelStyle, priceStyle, pointerEnabled))
                    {
                        editingPlotUniqueId = entry.UniqueId;
                        showEditPanel = true;
                    }
                    y += 49f;
                }
            }

            y += 10f;
            Rect closeRect = new Rect(x, y, w, 40);
            if (ClickableBox(closeRect, Loc.T("btn_close"), SlimeTheme.DarkPink, labelStyle))
                CloseMenu();
            y += 44f;
        }

        private static void DrawPurchasePanel(float x, ref float y, float w)
        {
            if (selectedPlotIndex >= 0 && selectedPlotIndex < 100)
            {
                DrawPlotPurchasePanel(x, ref y, w);
            }
            else if (selectedPlotIndex >= 100 && selectedPlotIndex < 200)
            {
                DrawHousePurchasePanel(x, ref y, w);
            }
            else if (selectedPlotIndex >= 200)
            {
                DrawStructurePurchasePanel(x, ref y, w);
            }
        }

        private static void DrawPlotPurchasePanel(float x, ref float y, float w)
        {
            if (selectedPlotIndex < 0 || selectedPlotIndex >= PlotDefinitions.AllPlots.Length) { showPurchasePanel = false; return; }
            PlotDefinition plot = PlotDefinitions.AllPlots[selectedPlotIndex];
            int cost = PlotDefinitions.GetCost(plot.Type, selectedSize);

            GUI.Label(new Rect(x, y, w, 30), new GUIContent(string.Format(Loc.T("buy_prefix"), Loc.PlotName(plot.Type))), titleStyle);
            y += 35f;

            float previewH = Mathf.Min(208f, w * 0.72f);
            Rect preview = new Rect(x, y, w, previewH);
            if (Ranch.Painting)
            {
                Ranch.Surface(preview, Ranch.Shell, Ranch.Frame, 14f, true);
                if (!Ranch.Classic) SlimeDecor.FramePaint(preview);
                var thumb = PlotPreview.Get(plot.Type);
                Rect inner = Ranch.Inset(preview, 8f);
                if (thumb != null) GUI.DrawTexture(inner, thumb, ScaleMode.ScaleToFit);
                else DrawLoadingDots(inner);
            }
            y += previewH + 12f;

            GUI.Label(new Rect(x + 10, y, w - 20, 40), new GUIContent(plot.Description), tooltipStyle);
            y += 45f;
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("size_prefix"), PlotDefinitions.GetSizeLabel(selectedSize))), subtitleStyle);
            y += 25f;
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("cost_prefix"), cost)), priceStyle);
            y += 35f;
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(Loc.T("choose_size")), headerStyle);
            y += 25f;

            int columns = Mathf.Max(1, Mathf.Min(plot.Sizes.Length, Mathf.FloorToInt((w + 5f) / 80f)));
            float sizeBtnW = (w - (columns - 1) * 5f) / columns;
            for (int i = 0; i < plot.Sizes.Length; i++)
            {
                PlotSize size = plot.Sizes[i];
                bool isActive = selectedSize == size;
                int sizeCost = PlotDefinitions.GetCost(plot.Type, size);
                string label = $"{PlotDefinitions.GetSizeLabel(size)} ({sizeCost})";
                Rect sizeRect = new Rect(x + (i % columns) * (sizeBtnW + 5f), y + (i / columns) * 37f, sizeBtnW, 32f);
                if (ClickableBoxSmall(sizeRect, label, isActive))
                    selectedSize = size;
            }
            y += (plot.Sizes.Length + columns - 1) / columns * 37f + 5f;

            Fill(new Rect(x, y, w, 2), SlimeTheme.BorderSubtle);
            y += 10f;

            DrawBuyButton(x, y, w, cost);
            y += 60f;

            Rect backRect = new Rect(x, y, w, 40);
            if (ClickableBox(backRect, Loc.T("back_btn"), SlimeTheme.BackgroundButton, labelStyle))
                showPurchasePanel = false;
            y += 42f;
        }

        private static void DrawHousePurchasePanel(float x, ref float y, float w)
        {
            int houseIdx = selectedPlotIndex - 100;
            if (houseIdx < 0 || houseIdx >= HouseManager.HouseDefinitions.Count) { showPurchasePanel = false; return; }
            var house = HouseManager.HouseDefinitions[houseIdx];

            GUI.Label(new Rect(x, y, w, 30), new GUIContent(string.Format(Loc.T("buy_prefix"), Loc.StructName(house.Id))), titleStyle);
            y += 35f;
            GUI.Label(new Rect(x + 10, y, w - 20, 40), new GUIContent(house.Description), tooltipStyle);
            y += 45f;
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("size_prefix"), PlotDefinitions.GetSizeLabel(house.Size))), subtitleStyle);
            y += 25f;
            int houseCost = HouseManager.GetCost(house);
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("cost_prefix"), houseCost)), priceStyle);
            y += 35f;

            Fill(new Rect(x, y, w, 2), SlimeTheme.BorderSubtle);
            y += 10f;

            Rect buyRect = new Rect(x, y, w, 50);
            bool buyClicked = MenuButton(buyRect, string.Format(Loc.T("purchase_btn"), houseCost), Ranch.Rose, buyStyle);
            y += 60f;

            if (buyClicked)
            {
                PurchaseHouse(house);
                return;
            }

            Rect backRect = new Rect(x, y, w, 40);
            if (ClickableBox(backRect, Loc.T("back_btn"), SlimeTheme.BackgroundButton, labelStyle))
                showPurchasePanel = false;
            y += 42f;
        }

        private static void DrawStructurePurchasePanel(float x, ref float y, float w)
        {
            int structIdx = selectedPlotIndex - 200;
            var defs = StructureManager.StructureDefinitions;
            if (structIdx < 0 || structIdx >= defs.Count) { showPurchasePanel = false; return; }
            var s = defs[structIdx];

            GUI.Label(new Rect(x, y, w, 30), new GUIContent(string.Format(Loc.T("buy_prefix"), Loc.StructName(s.Id))), titleStyle);
            y += 35f;
            GUI.Label(new Rect(x + 10, y, w - 20, 40), new GUIContent(s.Description), tooltipStyle);
            y += 45f;
            int structCost = StructureManager.GetCost(s);
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("cost_prefix"), structCost)), priceStyle);
            y += 35f;

            Fill(new Rect(x, y, w, 2), SlimeTheme.BorderSubtle);
            y += 10f;

            Rect buyRect = new Rect(x, y, w, 50);
            bool buyClicked = MenuButton(buyRect, string.Format(Loc.T("purchase_btn"), structCost), Ranch.Rose, buyStyle);
            y += 60f;

            if (buyClicked)
            {
                PurchaseStructure(s);
                return;
            }

            Rect backRect = new Rect(x, y, w, 40);
            if (ClickableBox(backRect, Loc.T("back_btn"), SlimeTheme.BackgroundButton, labelStyle))
                showPurchasePanel = false;
            y += 42f;
        }

        private static void DrawBuyButton(float x, float y, float w, int cost)
        {
            Rect buyRect = new Rect(x, y, w, 50);
            bool afford = EconomyHelper.CanAfford(cost);
            if (MenuButton(buyRect, string.Format(Loc.T("purchase_btn"), cost), afford ? Ranch.Rose : Ranch.Danger, buyStyle))
            {
                var plot = PlotDefinitions.AllPlots[selectedPlotIndex];
                PurchasePlot(plot, selectedSize);
            }
        }

        private static void DrawEditPanel(float x, ref float y, float w)
        {
            if (string.IsNullOrEmpty(editingPlotUniqueId)) { showEditPanel = false; return; }
            var plots = ModDataManager.GetAllPlots();
            var entry = plots.Find(p => p.UniqueId == editingPlotUniqueId);
            if (entry == null) { showEditPanel = false; return; }

            PlotType parsedType;
            Enum.TryParse(entry.PlotType, out parsedType);
            var def = PlotDefinitions.GetByType(parsedType);
            string typeName = def != null ? Loc.PlotName(def.Type) : entry.PlotType;

            GUI.Label(new Rect(x, y, w, 30), new GUIContent(string.Format(Loc.T("edit_panel_title"), typeName)), titleStyle);
            y += 35f;
            GUI.Label(new Rect(x, y, w, 20), new GUIContent(string.Format(Loc.T("level_label"), entry.UpgradeLevel, def?.MaxUpgrades ?? 5)), subtitleStyle);
            y += 35f;

            if (def != null && entry.UpgradeLevel < def.MaxUpgrades)
            {
                int upgradeCost = PlotDefinitions.GetUpgradeCost(def);
                Rect upgradeRect = new Rect(x, y, w, 35);
                if (ClickableBox(upgradeRect, string.Format(Loc.T("upgrade_btn"), upgradeCost), SlimeTheme.SlimeGreen, labelStyle))
                    UpgradePlot(editingPlotUniqueId);
                y += 42f;
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 20), new GUIContent(Loc.T("max_level")), subtitleStyle);
                y += 25f;
            }

            Rect moveRect = new Rect(x, y, w, 35);
            if (ClickableBox(moveRect, Loc.T("move_plot_btn"), SlimeTheme.AccentPurple, labelStyle))
                StartMovingPlot(editingPlotUniqueId);
            y += 42f;

            Rect deleteRect = new Rect(x, y, w, 35);
            if (ClickableBox(deleteRect, Loc.T("delete_plot_btn"), SlimeTheme.InvalidRed, labelStyle))
                DeletePlot(editingPlotUniqueId);
            y += 50f;

            Rect backRect = new Rect(x, y, w, 40);
            if (ClickableBox(backRect, Loc.T("back_btn"), SlimeTheme.BackgroundButton, labelStyle))
                showEditPanel = false;
            y += 42f;
        }

        private static void DrawTooltip()
        {
            if (!Ranch.Painting) return;
            Vector2 mp = Event.current.mousePosition;
            float w = Mathf.Min(350f, Screen.width - 16f);
            float h = Mathf.Min(Screen.height - 16f, Mathf.Ceil(tooltipStyle.CalcHeight(new GUIContent(tooltipText), w - 24f)) + 16f);
            float left = Mathf.Clamp(mp.x + 16f, 8f, Screen.width - w - 8f);
            float top = mp.y + 16f + h <= Screen.height - 8f ? mp.y + 16f : Mathf.Max(8f, mp.y - h - 10f);
            Rect tr = new Rect(left, top, w, h);
            Ranch.Surface(tr, Ranch.Tile, Ranch.Frame, 9f, true);
            Ranch.Label(new Rect(tr.x + 12f, tr.y + 8f, w - 24f, h - 16f), tooltipText, tooltipStyle, Ranch.Ink);
        }

        private static void Fill(Rect rect, Color color)
        {
            if (!Ranch.Painting) return;
            Color prev = GUI.color;
            GUI.color = SlimeTheme.Themed(color);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static bool PointerOver(Rect rect) => pointerEnabled && rect.Contains(Event.current.mousePosition);

        private static bool Tap(bool hover)
        {
            var e = Event.current;
            if (!hover || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            return true;
        }

        private static void HandleManualScroll(Rect viewport, Rect rail, ref float offset, float contentHeight)
        {
            float limit = Mathf.Max(0f, contentHeight - rail.height);
            if (PointerOver(viewport) && Event.current.type == EventType.ScrollWheel)
            {
                offset += Event.current.delta.y * 24f;
                Event.current.Use();
            }
            else if (limit > 0f && PointerOver(rail))
            {
                float mouseY = Event.current.mousePosition.y;
                if (Tap(true))
                {
                    // Los extremos avanzan por páginas para que el mando pueda alcanzar cualquier fila
                    // incluso cuando saltar a un píxel del riel equivale a muchos modelos.
                    Rect track = ScrollTrack(rail);
                    if (mouseY < track.y) offset -= rail.height * 0.8f;
                    else if (mouseY > track.yMax) offset += rail.height * 0.8f;
                    else
                    {
                        float thumbHeight = ScrollThumbHeight(track, rail.height, contentHeight);
                        float travel = Mathf.Max(1f, track.height - thumbHeight);
                        offset = limit * (mouseY - track.y - thumbHeight * 0.5f) / travel;
                    }
                }
            }
            offset = Mathf.Clamp(offset, 0f, limit);
        }

        private static Rect ScrollTrack(Rect rail)
        {
            float cap = Mathf.Min(20f, rail.height * 0.25f);
            return new Rect(rail.x, rail.y + cap, rail.width, rail.height - 2f * cap);
        }

        private static float ScrollThumbHeight(Rect track, float visibleHeight, float contentHeight)
            => Mathf.Clamp(track.height * visibleHeight / contentHeight, Mathf.Min(18f, track.height), track.height);

        private static void DrawScrollbar(Rect rail, float offset, float contentHeight)
        {
            float limit = contentHeight - rail.height;
            if (limit <= 0f || !Ranch.Painting) return;
            Rect track = ScrollTrack(rail);
            float h = ScrollThumbHeight(track, rail.height, contentHeight);
            float y = track.y + (track.height - h) * (offset / limit);
            bool hover = PointerOver(track);
            if (Ranch.Classic)
            {
                Fill(new Rect(track.x + 5f, track.y, 6f, track.height), SlimeTheme.BackgroundButton);
                Fill(new Rect(track.x + 5f, y, 6f, h), hover ? SlimeTheme.GlowCyan : SlimeTheme.PrimaryPink);
            }
            else
            {
                Ranch.Surface(new Rect(track.x + 4f, track.y, 8f, track.height), hover ? Ranch.Blush : Ranch.Shell, Ranch.Edge, 4f);
                Ranch.Surface(new Rect(track.x + 4f, y, 8f, h), hover ? Ranch.Rose : Ranch.Frame, Color.clear, 4f);
            }
            var up = new Rect(rail.x, rail.y, rail.width, track.y - rail.y);
            var down = new Rect(rail.x, track.yMax, rail.width, rail.yMax - track.yMax);
            if (Ranch.Classic)
            {
                GUI.Label(up, new GUIContent("▲"), tabStyle);
                GUI.Label(down, new GUIContent("▼"), tabStyle);
            }
            else
            {
                Ranch.Label(up, "▲", tabStyle, PointerOver(up) ? Ranch.PinkInk : Ranch.Muted);
                Ranch.Label(down, "▼", tabStyle, PointerOver(down) ? Ranch.PinkInk : Ranch.Muted);
            }
        }

        private static void DrawBackground(Rect rect)
        {
            if (!Ranch.Painting) return;
            Ranch.Panel(rect);
        }

        private static void DrawNoticeBanner(Rect menu)
        {
            if (string.IsNullOrEmpty(_notice)) return;
            float h = 52f;
            Rect r = new Rect(menu.x + 12f, menu.yMax - 98f, menu.width - 24f, h);
            if (Ranch.Classic)
            {
                UIKit.Fill(new Rect(r.x, r.y, 5f, r.height), SlimeTheme.PrimaryPink);
                UIKit.FillVGradient(r, SlimeTheme.BackgroundPanel,
                    Color.Lerp(SlimeTheme.BackgroundPanel, Color.black, 0.08f));
                GUI.Label(Ranch.Inset(r, 8f), new GUIContent(_notice), tooltipStyle);
            }
            else
            {
                Ranch.Surface(r, Ranch.Blush, Ranch.Rose, 12f, true);
                Ranch.Label(Ranch.Inset(r, 8f), _notice, tooltipStyle, Ranch.PinkInk);
            }
        }

        private static void DrawTitleBar(Rect menu)
        {
            if (Ranch.Classic)
            {
                Rect titleRect = new Rect(menu.x, menu.y, menu.width, 60f);
                UIKit.FillVGradient(titleRect, SlimeTheme.BackgroundPanel,
                    Color.Lerp(SlimeTheme.BackgroundPanel, SlimeTheme.PrimaryPink, 0.14f));
                Fill(new Rect(titleRect.x, titleRect.y, 6f, titleRect.height), SlimeTheme.PrimaryPink);
                Fill(new Rect(titleRect.x, titleRect.yMax - 4f, titleRect.width, 4f), SlimeTheme.BackgroundButtonActive);
                SlimeDecor.Drop(titleRect.xMax - 34f, titleRect.y + 20f, 16f,
                    new Color(SlimeTheme.PrimaryPink.r, SlimeTheme.PrimaryPink.g, SlimeTheme.PrimaryPink.b, 0.16f));
                SlimeDecor.Drop(titleRect.xMax - 60f, titleRect.y + 40f, 9f,
                    new Color(SlimeTheme.GlowCyan.r, SlimeTheme.GlowCyan.g, SlimeTheme.GlowCyan.b, 0.14f));
                GUI.Label(new Rect(titleRect.x + 18f, titleRect.y + 8f, titleRect.width - 80f, 30f),
                    new GUIContent(Loc.T("menu_title")), titleStyle);
                GUI.Label(new Rect(titleRect.x + 18f, titleRect.y + 35f, titleRect.width - 80f, 20f),
                    new GUIContent(Loc.T("menu_subtitle")), subtitleStyle);
                Rect closeC = new Rect(titleRect.xMax - 34f, titleRect.y + 8f, 26f, 26f);
                var prevAlign = subtitleStyle.alignment;
                subtitleStyle.alignment = TextAnchor.MiddleRight;
                GUI.Label(new Rect(titleRect.x, titleRect.y + 8f, titleRect.width - 44f, 20f),
                    new GUIContent("v" + ModEntry.Version), subtitleStyle);
                subtitleStyle.alignment = prevAlign;
                if (PointerOver(closeC)) tooltipText = Loc.T("btn_close");
                if (MenuButton(closeC, "×", Ranch.Tile, tabStyle))
                {
                    CloseMenu();
                    pointerEnabled = false;
                }
                return;
            }

            Rect head = new Rect(menu.x + 9f, menu.y + 8f, menu.width - 18f, 49f);
            Ranch.Surface(head, Ranch.Blush, Color.clear, 12f);
            if (Ranch.Painting)
            {
                Ranch.Surface(new Rect(head.x+16,head.y+10,7,head.height-20),Ranch.Teal,Color.clear,3);
            }
            Rect close = new Rect(head.xMax - 35f, head.y + 7f, 28f, 28f);
            Rect version = new Rect(close.x - 71f, close.y + 3f, 64f, 22f);
            Ranch.Surface(version, Ranch.Tile, Ranch.Frame, 11f);
            Ranch.Label(version, "v" + ModEntry.Version, tabStyle, Ranch.PinkInk);

            float tx = head.x + 33f;
            Ranch.Label(new Rect(tx, head.y, version.x - tx - 4f, 30f), Loc.T("menu_title"), titleStyle, Ranch.Ink, 12);
            Ranch.Label(new Rect(tx, head.y + 27f, close.x - tx - 3f, 20f), Loc.T("menu_subtitle"), subtitleStyle, Ranch.TealInk);
            if (PointerOver(close)) tooltipText = Loc.T("btn_close");
            if (MenuButton(close, "×", Ranch.Tile, tabStyle))
            {
                CloseMenu();
                pointerEnabled = false;
            }
        }

        private static bool ClickableBox(Rect rect, string text, Color bgColor, GUIStyle textStyle)
        {
            Color fill = bgColor == SlimeTheme.BackgroundButton ? Ranch.Tile
                : bgColor == SlimeTheme.BackgroundButtonHover ? Ranch.Blush
                : bgColor == SlimeTheme.PrimaryPink || bgColor == SlimeTheme.DarkPink ? Ranch.Rose
                : bgColor == SlimeTheme.BackgroundButtonActive || bgColor == SlimeTheme.GlowCyan ? Ranch.Teal
                : bgColor == SlimeTheme.InvalidRed ? Ranch.Danger
                : bgColor == SlimeTheme.AccentPurple ? Ranch.Plum
                : SlimeTheme.Themed(bgColor);
            return MenuButton(rect, text, fill, textStyle);
        }

        private static bool MenuButton(Rect rect, string text, Color fill, GUIStyle style, string icon = null, bool enabled = true)
        {
            bool hover = enabled && PointerOver(rect);
            if (Ranch.Classic)
            {
                if (!Ranch.Painting) return Tap(hover);
                Color bg = fill == Ranch.Rose ? SlimeTheme.DarkPink
                    : fill == Ranch.Teal ? SlimeTheme.BackgroundButtonActive
                    : fill == Ranch.Mint ? SlimeTheme.BackgroundButtonHover
                    : fill == Ranch.Plum ? SlimeTheme.AccentPurple
                    : fill == Ranch.Blush ? SlimeTheme.LightPink
                    : fill == Ranch.Danger ? SlimeTheme.InvalidRed
                    : SlimeTheme.BackgroundButton;
                if (!enabled) bg = Color.Lerp(bg, SlimeTheme.BackgroundPanel, 0.45f);
                Fill(new Rect(rect.x, rect.yMax - 1f, rect.width, 3f), new Color(0f, 0f, 0f, 0.18f));
                UIKit.FillVGradient(rect, Color.Lerp(bg, Color.white, hover ? 0.22f : 0.11f),
                    Color.Lerp(bg, Color.black, 0.10f));
                Fill(new Rect(rect.x, rect.y, rect.width, 1f), new Color(1f, 1f, 1f, hover ? 0.24f : 0.12f));
                Fill(new Rect(rect.x, rect.y, 3f, rect.height), hover ? SlimeTheme.GlowCyan : SlimeTheme.PrimaryPink);
                if (hover) Fill(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), SlimeTheme.GlowCyan);
                float inset = rect.width >= 48f ? 10f : 3f;
                float left = rect.x + inset;
                if (icon != null)
                {
                    UICards.IconRaw(new Rect(left, rect.center.y - 8f, 16f, 16f), icon, UIKit.AutoText(bg));
                    left += 20f;
                }
                var prev = GUI.color;
                GUI.color = UIKit.AutoText(bg);
                GUI.Label(new Rect(left, rect.y, rect.xMax - inset - left, rect.height), new GUIContent(text), style);
                GUI.color = prev;
                return false;
            }
            if (!Ranch.Painting) return Tap(hover);
            bool plain = fill == Ranch.Tile || fill == Ranch.Blush || fill == Ranch.Mint;
            Color face = !enabled ? Ranch.Shell : !hover ? fill
                : plain ? Ranch.Blush : Color.Lerp(fill, Color.white, 0.09f);
            Color ink = !enabled ? Ranch.Muted : plain ? Ranch.Ink : Ranch.ContrastText(face);
            Ranch.Surface(rect, face, hover ? Ranch.Frame : plain || !enabled ? Ranch.Edge : Color.clear,
                8f, hover || !plain);
            float insetR = rect.width >= 48f ? 10f : 3f;
            float leftR = rect.x + insetR;
            if (icon != null)
            {
                UICards.IconRaw(new Rect(leftR, rect.center.y - 8f, 16f, 16f), icon, plain ? Ranch.PinkInk : ink);
                leftR += 20f;
            }
            var content = new Rect(leftR, rect.y, rect.xMax - insetR - leftR, rect.height);
            Ranch.Label(content, text, style, ink);
            return false;
        }

        private static bool ToggleRow(Rect rect, string text, bool active)
        {
            if (Ranch.Classic)
                return UIKit.ClickableBoxSmall(rect, (active ? "[X]  " : "[  ]  ") + text, active, labelStyle);
            bool hover = PointerOver(rect);
            if (!Ranch.Painting) return Tap(hover);
            Ranch.Surface(rect, hover ? Ranch.Blush : Ranch.Tile, hover ? Ranch.Frame : Ranch.Edge, 8f);
            Ranch.Label(new Rect(rect.x + 10f, rect.y, rect.width - 61f, rect.height), text, labelStyle, Ranch.Ink);
            Rect track = new Rect(rect.xMax - 46f, rect.center.y - 9f, 35f, 18f);
            Ranch.Surface(track, active ? Ranch.Teal : Ranch.Shell, active ? Color.clear : Ranch.Edge, 9f);
            float knobX = active ? track.xMax - 15f : track.x + 3f;
            Ranch.Surface(new Rect(knobX, track.y + 3f, 12f, 12f), active ? Ranch.OnAccent : Ranch.Muted, Color.clear, 6f);
            return false;
        }

        private static void DrawNote(float x, ref float y, float w, string text)
        {
            float h = Mathf.Ceil(tooltipStyle.CalcHeight(new GUIContent(text), w - 16f));
            if (Ranch.Classic) GUI.Label(new Rect(x + 8f, y, w - 16f, h), new GUIContent(text), tooltipStyle);
            else Ranch.Label(new Rect(x + 8f, y, w - 16f, h), text, tooltipStyle, Ranch.Muted);
            y += h + 8f;
        }

        private static bool ClickableBoxSmall(Rect rect, string text, bool active)
            => Ranch.Classic
                ? UIKit.ClickableBoxSmall(rect, text, active, tabStyle)
                : MenuButton(rect, text, active ? Ranch.Teal : Ranch.Tile, tabStyle);

        internal static void PurchasePlot(PlotDefinition plot, PlotSize size)
        {
            int cost = PlotDefinitions.GetCost(plot.Type, size);
            if (!EconomyHelper.CanAfford(cost))
            {
                Notify(string.Format(Loc.T("buy_no_money"), EconomyHelper.GetNewbucks(), cost));
                ModEntry.Instance.LoggerInstance.Msg($"No te alcanza para {plot.Name} ({cost} Newbucks).");
                return;
            }
            ModEntry.Instance.LoggerInstance.Msg($"A colocar: {plot.Name} ({size}) — se cobrará {cost} al colocar");
            PlacementManager.StartPlacement(plot.Id, plot.Type, size, cost);
            CloseMenu();
        }

        private static void PurchaseHouse(HouseDefinition house)
        {
            int cost = HouseManager.GetCost(house);
            if (!EconomyHelper.CanAfford(cost))
            {
                Notify(string.Format(Loc.T("buy_no_money"), EconomyHelper.GetNewbucks(), cost));
                ModEntry.Instance.LoggerInstance.Msg($"No te alcanza para {house.Name} ({cost} Newbucks).");
                return;
            }
            ModEntry.Instance.LoggerInstance.Msg($"A colocar casa: {house.Name} — se cobrará {cost} al colocar");
            PlacementManager.StartPlacement(6, PlotType.House, house.Size, cost, house.Id);
            CloseMenu();
        }

        internal static void PurchaseStructure(StructureDefinition s)
        {
            int cost = StructureManager.GetCost(s);
            if (!EconomyHelper.CanAfford(cost))
            {
                Notify(string.Format(Loc.T("buy_no_money"), EconomyHelper.GetNewbucks(), cost));
                ModEntry.Instance.LoggerInstance.Msg($"No te alcanza para {s.Name} ({cost} Newbucks).");
                return;
            }
            ModEntry.Instance.LoggerInstance.Msg($"A colocar estructura: {s.Name}");
            StructureManager.StartPlacement(s);
            // Disparar el modo de colocación (ghost + confirmar con click). El cobro se hace al colocar.
            PlacementManager.StartPlacement(0, PlotType.Empty, PlotSize.Size1x1, cost);
            CloseMenu();
        }

        internal static void UpgradePlot(string uniqueId)
        {
            if (string.IsNullOrEmpty(uniqueId)) return;
            var plots = ModDataManager.GetAllPlots();
            var entry = plots.Find(p => p.UniqueId == uniqueId);
            if (entry == null) return;

            PlotData plotData = PlotData.Find(uniqueId);
            if (plotData == null)
            {
                ModEntry.Instance.LoggerInstance.Error($"[SlimeCorralSpawn] No se encontro PlotData para '{entry.PlotName}' (uid={uniqueId}). No se aplica mejora.");
                return;
            }

            PlotType parsedType;
            Enum.TryParse(entry.PlotType, out parsedType);
            int upgradeCost = PlotDefinitions.GetUpgradeCost(PlotDefinitions.GetByType(parsedType));
            if (!EconomyHelper.TrySpend(upgradeCost))
            {
                Notify(string.Format(Loc.T("upgrade_no_money"), EconomyHelper.GetNewbucks(), upgradeCost));
                ModEntry.Instance.LoggerInstance.Msg($"Mejora bloqueada: Newbucks insuficientes ({upgradeCost}).");
                return;
            }

            plotData.UpgradePlot();
            ModEntry.Instance.LoggerInstance.Msg($"Mejorada parcela a nivel {plotData.UpgradeLevel} (uid={uniqueId})");
        }

        internal static void StartMovingPlot(string uniqueId)
        {
            if (string.IsNullOrEmpty(uniqueId)) return;
            var plots = ModDataManager.GetAllPlots();
            var entry = plots.Find(p => p.UniqueId == uniqueId);
            if (entry == null) return;

            PlotType plotType;
            PlotSize plotSize;
            Enum.TryParse(entry.PlotType, out plotType);
            Enum.TryParse(entry.PlotSize, out plotSize);
            PlacementManager.MovePlot(uniqueId,plotType,plotSize);
            CloseMenu();
        }

        internal static void DeletePlot(string uniqueId, bool showConfirm = true)
        {
            if (string.IsNullOrEmpty(uniqueId)) return;
            var plots = ModDataManager.GetAllPlots();
            var entry = plots.Find(p => p.UniqueId == uniqueId);
            if (entry == null) return;

            Placement.BuildHistory.Removed(entry);
            var root=PlotData.Find(uniqueId)?.LinkedObject;
            if(root!=null)
            {
                Placement.GrassHider.RestoreFor(root);Placement.GrassFlatten.RemoveFor(root);
                UnityEngine.Object.Destroy(root);
            }
            ModDataManager.RemovePlot(uniqueId);
            PlotData.Unregister(uniqueId);
            ModEntry.LogInfo($"Parcela eliminada: {entry.PlotName} (uid={uniqueId})");
            showEditPanel = false;
            editingPlotUniqueId = null;
        }
    }
}
