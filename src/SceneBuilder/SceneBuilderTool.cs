using System;
using System.Collections.Generic;
using UnityEngine;
using SlimeCorralSpawn.Gadgets;
using Gizmo = SlimeCorralSpawn.Placement.GizmoDragProjection;

namespace SlimeCorralSpawn.SceneBuilder
{
    public enum ToolMode { Placement, Continuous, Delete }
    public static class SceneBuilderTool
    {
        public enum Mode { Free, Move, Rotate, Scale }
        private static Mode _mode = Mode.Free;

        /// <summary>Modo actual del gizmo (Libre/Mover/Rotar/Escala), para que la GUI resalte el botón activo.</summary>
        public static Mode CurrentMode => _mode;
        /// <summary>Cambia el modo del gizmo desde un botón de la GUI (mismo efecto que las teclas 1/2/3/4).</summary>
        public static void SetGizmoMode(Mode m)
        {
            if (_selected != null || SceneSelection.HasAny) SetMode(m);
        }

        public static bool SnapEnabled => _snap;
        public static void ToggleSnap() => _snap = !_snap;

        public static ToolMode CurrentToolMode { get; private set; } = ToolMode.Placement;
        public static bool ContinuousMode => CurrentToolMode == ToolMode.Continuous;
        public static bool DeleteMode => CurrentToolMode == ToolMode.Delete;

        // Cursor para catálogo/gizmos; R o Select alterna la mira. Mantener el botón derecho permite mirar.
        private static bool _lookLock;
        public static bool LookLock => _lookLock;
        /// <summary>Mira activa (cursor oculto + mouse-look). Se activa al elegir un modelo (apuntar) y con R.
        /// En vuelo se mira mientras se mantiene pulsado el botón derecho.</summary>
        public static bool LookActive => _lookLock || _rmbLook;
        /// <summary>Cursor libre (para clickear GUI/mundo) = cuando NO estás apuntando.</summary>
        public static bool CursorUnlocked => !LookActive;

        internal static int LiquidFilter {get;private set;}
        internal static void RemoveLiquid(bool lava)
        {
            int filter=lava?2:1;
            if(LiquidFilter==filter && DeleteMode){SetToolMode(ToolMode.Placement);return;}
            if(!DeleteMode)ToggleDeleteMode();
            SceneSelection.Clear();
            LiquidFilter=filter;
            SetCursorUnlocked(true);
        }
        public static void SetToolMode(ToolMode mode)
        {
            LiquidFilter=0;
            if (mode == ToolMode.Delete && CurrentToolMode == ToolMode.Delete)
            {
                if (_ghost != null) Cancel();
            }
            CurrentToolMode = mode;
        }

        private static SceneModelInfo _selected;
        private static GameObject _ghost;
        private static Quaternion _rot = Quaternion.identity;
        private static float _scale = 1f;
        private static Vector3 _scaleMul = Vector3.one;
        private static Quaternion _gizmoSpace = Quaternion.identity;
        private static int _scaleHandle = -1;
        private static bool _rmbLook;
        private static float _startTime;
        private static Vector3 _pos;
        private static Vector3 _frozen;
        private static bool _snap = true;
        // Deslizamiento sobre la cara (flechas). No empujan hacia fuera de la pared.
        private static float _slideAlong;   // arriba/abajo sobre el plano
        private static float _slideAcross;  // izquierda/derecha sobre el plano
        private static Vector3 _footprint = Vector3.one;
        private static Renderer[] _ghostRenderers;
        private static Vector3 _ghostBaseScale = Vector3.one;

        // El gizmo se toma con el cursor real (o virtual con mando), sin capturar ni recentrar el puntero.
        private static Vector3 _gizWorldCenter;    // centro del objeto en el mundo (ancla de anillos/flechas)
        private static Bounds _scaleBounds;
        private static float _gizWorldRadius = 1f; // radio en UNIDADES DE MUNDO (se proyecta solo, gira con la vista)
        private static int _drag;                  // 0 nada, 1=X rojo, 2=Y verde, 3=Z azul
        private static Gizmo.Session _gizmoSession;
        private static Vector2 _dragPointer;
        private static bool _dragFromPad;
        private static bool _quickSelection;
        private static bool _groupFreeDragging;
        private static bool _bodyDragPending;     // Roblox-style: click en el asset → arrastrar al mover el mouse
        private static Vector2 _bodyDragStart;
        private static Plane _groupDragPlane;
        private static Vector3 _groupFreeOffset;
        private const float BodyDragThreshSq = 16f; // ~4 px
        private static bool _alignToSurface = true; // T: pegar a la normal (decal)
        private static Vector3 _surfaceNormal = Vector3.up;
        private static float _yaw;                 // yaw libre alrededor de la normal

        private static Texture2D _tex;
        private static GUIStyle _hint, _hintSmall;
        private static bool _styles;

        // ── Herramienta de escena: seleccionar/mover/borrar lo YA colocado ──
        private static bool _toolOpen;                       // el editor Scene Tool está abierto (free cam + GUI nueva)
        private static string _editUid;                      // uid del colocado en edición (null = colocación nueva del catálogo)
        private static Vector3 _editOrigPos;
        private static Quaternion _editOrigRot = Quaternion.identity;
        private static float _editOrigScale = 1f;
        private static Vector3 _editOrigScaleMul = Vector3.one;
        private static SceneBuilderManager.PlacedRef _hoverRef;   // colocado bajo la mira (para resaltar/agarrar)
        // Undo de gestos de grupo: snap al empezar el drag, push al soltar.
        private static Dictionary<string, SceneSelection.Snap> _gestureBefore;
        private static bool _gestureActive;

        public static bool IsActive => _selected != null || _toolOpen || _quickSelection || SceneSelection.HasAny;
        /// <summary>El editor Scene Tool completo está abierto (con free cam + catálogo). Distinto de una
        /// colocación rápida desde el menú F5 (que tiene ghost pero NO abre el editor).</summary>
        public static bool ToolOpen => _toolOpen;
        /// <summary>Hay un modelo elegido/agarrado con ghost activo (mostrar los botones de modo/gizmo).</summary>
        public static bool HasGhost => _selected != null;
        /// <summary>Key del modelo seleccionado (para la info del panel).</summary>
        public static string SelectedKey => _selected != null ? _selected.Key : "";
        /// <summary>Escala actual del ghost (para la info del panel).</summary>
        public static float CurrentScale => _scale;

        /// <summary>Atajo GLOBAL (tecla configurable en Config → Keybinds, ex-SceneDeleteTool): abre la
        /// herramienta directo en modo Borrar, sin pasar por el menú. Llamado siempre desde ModEntry.</summary>
        public static void CheckGlobalHotkey()
        {
            if (SaveData.ModDataManager.IsGuest && SaveData.RanchNetwork.ReadOnly) { return; }
            if (IsActive || Placement.PlacementManager.IsPlacing || UI.StructureManager.IsPlacing) return;
            if (ModKeybinds.IsDown(ModAction.DeleteSceneModel))
            {
                StartSceneTool();
                SetToolMode(ToolMode.Delete);
            }
        }

        /// <summary>Empieza a COLOCAR un modelo del catálogo (ghost siguiendo la mira). Si el editor Scene Tool
        /// está abierto, se queda abierto (al colocar volvés al catálogo); si se llama suelto desde el menú F5,
        /// es una colocación rápida (al colocar se cierra).</summary>
        // Aviso efímero en pantalla (por qué un click "no hizo nada"). Lo dibuja SceneToolGUI/el HUD.
        public static string Notice { get; private set; }
        private static float _noticeUntil;
        public static bool NoticeActive => !string.IsNullOrEmpty(Notice) && Time.realtimeSinceStartup < _noticeUntil;
        public static void SetNotice(string msg, float secs = 3.5f)
        { Notice = msg; _noticeUntil = Time.realtimeSinceStartup + secs; }

        private static SceneFinish.Style _preset;
        private static PlacedSceneModel _draft;
        internal static PlacedSceneModel Draft=>_draft;
        internal static GameObject PreviewObject=>_ghost;
        private static float _nextFinish;
        private static bool _finishPending,_initialAim;
        internal static void UpdateDraft()
        {
            if(_draft==null)return;
            _preset=new SceneFinish.Style(_draft.Finish,_draft.TintRgb);
            _finishPending=true;
            _nextFinish=0;
        }
        public static void Start(SceneModelInfo info)=>Start(info,false);
        internal static void Start(SceneModelInfo info,bool favorite)
        {
            if (SaveData.ModDataManager.IsGuest && SaveData.RanchNetwork.ReadOnly) { return; }
            if (info == null) return;
            ClearGhostOnly();
            _quickSelection = false;
            if (DeleteMode) SetToolMode(ToolMode.Placement);
            _editUid = null;
            _selected = info;
            _preset=favorite?SceneFavorites.Preset(info):null;
            _draft=new PlacedSceneModel{Zone=info.Zone,Key=info.Key,Finish=_preset?.Source,TintRgb=_preset?.Tint??0};
            _finishPending=_preset!=null;_initialAim=true;
            _nextFinish=0;
            NativeSceneLoader.Prioritize(info);
            _rot = Quaternion.identity; _scale = 1f; _scaleMul = Vector3.one;
            if (SceneLiquids.IsVolume(info.Key))
            {
                _scaleMul = info.Key.EndsWith(".Sphere", StringComparison.Ordinal)
                    ? Vector3.one * 4f : new Vector3(8f, 2f, 8f);
                _scale = (_scaleMul.x + _scaleMul.y + _scaleMul.z) / 3f;
            }
            else if (SceneLiquids.IsSurface(info.Key))
            {
                // Start with a roughly eight-metre surface for each native mesh.
                _scale = info.Key == "WaterSurfacePond" ? 8f : SceneLiquids.IsWater(info.Key) ? .12f : .42f;
                _scaleMul = info.Key == "WaterSurfacePond" ? new Vector3(_scale, 1f, _scale) : Vector3.one * _scale;
            }
            _slideAlong = 0f; _slideAcross = 0f;
            _yaw = 0f; _surfaceNormal = Vector3.up; _gizmoSession.Clear();
            SceneSelection.Clear();
            SetMode(Mode.Free);
            // En Scene Tool conservamos el puntero y el catálogo. R alterna la mira.
            // Colocás con click izquierdo. Click derecho cancela. En el editor, además, registramos "reciente".
            SetCursorUnlocked(_toolOpen);
            if (_toolOpen) try { SceneToolGUI.PushRecent(info); } catch { }   // recientes (Fase 4)
            _startTime = Time.unscaledTime;
        }

        /// <summary>Abre la HERRAMIENTA DE ESCENA. El vuelo NO se activa solo (pedido Nexus / creativo):
        /// sólo con la tecla de fly a pedido. Cursor libre para el catálogo.</summary>
        public static void StartSceneTool()
        {
            if (SaveData.ModDataManager.IsGuest && SaveData.RanchNetwork.ReadOnly) { return; }
            try { UI.PlotsMenuUI.CloseMenu(); } catch { } // mutex: no F5 + Scene Tool a la vez
            ClearGhostOnly();
            _editUid = null;
            _toolOpen = true;
            _quickSelection = false;
            _startTime = Time.unscaledTime;
            _gizmoSession.Clear();
            SceneToolGUI.OpenModels();
            // NO BeginExternalFreeCam aquí: entrar al tool no debe meter fly por accidente.
            SetCursorUnlocked(true);   // cursor libre para clickear el catálogo de una
        }

        public static void OpenEditor()
        {
            StartSceneTool();
        }

        public static void CloseEditor()
        {
            ExitSceneTool();
        }

        /// <summary>Destruye solo el ghost/selección actual, SIN cerrar el editor (para volver al catálogo).</summary>
        private static void ClearGhostOnly()
        {
            if (_ghost != null) { try { UnityEngine.Object.Destroy(_ghost); } catch { } _ghost = null; }
            _ghostRenderers = null;
            _selected = null;
            _preset=null;_draft=null;_initialAim=false;_finishPending=false;
            if (_editUid != null) SceneBuilderManager.CancelPlacementEdit(_editUid);
            _editUid = null;
            _drag = 0;
            _scaleHandle = -1;
            _gizmoSession.Clear();
        }

        public static void Cancel()
        {
            ClearGhostOnly();
            if (!_toolOpen) ReleaseEditorInput();
        }

        public static void ToggleContinuousMode()
        {
            if (CurrentToolMode == ToolMode.Delete) return;
            SetToolMode(CurrentToolMode == ToolMode.Continuous ? ToolMode.Placement : ToolMode.Continuous);
        }

        public static void ToggleDeleteMode()
        {
            bool enteringDelete = CurrentToolMode != ToolMode.Delete;
            if (enteringDelete && _selected != null)
            {
                // Soltar lo que se estuviera agarrando/colocando antes de entrar a Borrar (son fases distintas).
                if (_editUid != null) RestoreEdited(); else Cancel();
            }
            else if (!enteringDelete && _ghost != null) Cancel();
            SetToolMode(enteringDelete ? ToolMode.Delete : ToolMode.Placement);
        }

        /// <summary>Alterna entre apuntar con cámara y usar el puntero, sin cambiar el modo del objeto.</summary>
        public static void ToggleCursorUnlock() => SetCursorUnlocked(_lookLock);
        private static void SetCursorUnlocked(bool free)
        {
            _drag = 0;
            _lookLock = !free;
            ApplyCursor();
        }

        private static bool OtherMenuOwnsPointer => CustomSlimes.RanchNavigation.Active || UI.PlotsMenuUI.IsVisible ||
            Spawners.SpawnerMenuUI.IsOpen || Spawners.SpawnerPlaceTool.Active;

        private static void ApplyCursor()
        {
            bool otherMenu = OtherMenuOwnsPointer;
            bool focused = Application.isFocused;
            bool flying = GadgetEditor.ExternalFreeCamOwned;
            bool aim = LookActive && !otherMenu && focused && !GamepadHelper.ChatBusy;
            // El catálogo no debe congelar al personaje: WASD sigue andando. La mirada nativa
            // sólo cuando se apunta (cursor oculto). Colocar spawners tiene su propio puntero.
            bool block = IsActive && (!Spawners.SpawnerPlaceTool.Active || flying);
            UI.GameInputBlock.Want("sceneBuilder", block, aim && !flying, allowMove: block && aim && !flying && !SceneToolGUI.Typing);
            UI.CursorGuard.WantLock("sceneBuilder", aim);
            if (!otherMenu && focused) UI.VirtualCursor.ScenePointer(!aim);
            else if (!Spawners.SpawnerPlaceTool.Active) UI.VirtualCursor.EndScenePointer();
        }

        private static void ReleaseEditorInput()
        {
            UI.GameInputBlock.Want("sceneBuilder", false);
            UI.CursorGuard.WantLock("sceneBuilder", false);
            if (!OtherMenuOwnsPointer) { UI.VirtualCursor.EndScenePointer(); UI.CursorGuard.Lock(); }
        }

        internal static void SuspendInput()
        {
            BoxSelection.Cancel();
            EndGroupGesture();
            UI.VirtualCursor.EndScenePointer();
            _drag = 0;
            _scaleHandle = -1;
            ClearBodyDrag(endGesture: false);
            _rmbLook = false;
            _lookLock = false;
        }

        public static void ExitSceneTool()
        {
            SuspendInput();
            SetToolMode(ToolMode.Placement);
            _toolOpen = false;
            _quickSelection = false;
            _rmbLook = false;
            _lookLock = false;
            SceneSelection.Clear();
            ClearGhostOnly();
            try { GadgetEditor.EndExternalFreeCam(); } catch { }   // teleporta de regreso a la pose previa
            ReleaseEditorInput();
        }

        /// <summary>Punto de pantalla para apuntar/colocar/agarrar: el centro si estás MIRANDO (cursor oculto),
        /// o el cursor real del mouse si el cursor está libre.</summary>
        private static Vector2 ReferenceScreenPoint()
            => LookActive ? new Vector2(Screen.width / 2f, Screen.height / 2f) : InputHelper.GetMousePosition();

        private static void SetMode(Mode m)
        {
            EndGroupGesture();
            if (m != Mode.Free && _mode == Mode.Free){
                _frozen = _pos;
                if(_initialAim){
                    var cam=ModEntry.GetMainCamera();
                    if(cam!=null)_frozen=_pos=cam.transform.position+cam.transform.forward*8f;
                    _initialAim=false;
                }
            }   // congelar al salir de LIBRE
            _mode = m;
            _drag = 0;
            ClearBodyDrag(endGesture: false);
            _scaleHandle = -1;
            _gizmoSession.Clear();
            if (m!=Mode.Free) SetCursorUnlocked(true);
        }

        public static void UpdateStatic()
        {
            if(CustomSlimes.MapNodes.Placing){
                ApplyCursor();
                CustomSlimes.MapNodes.Placement();
                return;
            }
            if (SaveData.ModDataManager.IsGuest && SaveData.RanchNetwork.ReadOnly) { if (IsActive) ExitSceneTool(); return; }
            if (_selected == null && !_toolOpen && !_quickSelection && !SceneSelection.HasAny) return;
            if(_rmbLook && (!InputHelper.GetMouseButton(1) || OtherMenuOwnsPointer || !Application.isFocused || GamepadHelper.ChatBusy)){
                _rmbLook=false;_lookLock=false;
            }
            ApplyCursor();
            if (Spawners.SpawnerPlaceTool.Active && !Spawners.SpawnerMenuUI.IsOpen &&
                !UI.PlotsMenuUI.IsVisible && Application.isFocused && GadgetEditor.ExternalFreeCamOwned)
            {
                _drag = 0;
                GadgetEditor.ExternalFreeCamTick(!Spawners.SpawnerPlaceTool.PointerFree);
                return;
            }
            if (OtherMenuOwnsPointer || !Application.isFocused || UI.VirtualCursor.Paused || GamepadHelper.ChatBusy) {
                if(_gestureActive || _drag!=0 || _scaleHandle>=0 || _bodyDragPending || _groupFreeDragging)
                    SuspendInput();
                return;
            }
            Camera cam = ModEntry.GetMainCamera();
            if (cam == null) { _drag = 0; return; }

            if(_ghost!=null && _finishPending && _draft!=null && Time.unscaledTime>=_nextFinish){
                _nextFinish=Time.unscaledTime+.35f;
                try{_finishPending=!SceneFinish.PreviewDraft(_ghost,_draft);}
                catch(Exception e){_finishPending=false;ModEntry.LogErrorOnce("Preview.Finish",e);}
            }
            if (_toolOpen && SceneToolGUI.Typing) return;
            if (_toolOpen && (InputHelper.GetKeyDown(KeyCode.F) || InputHelper.GetKeyDown(KeyCode.F6)))
            {
                ToggleFreeCam();
                return;
            }
            bool padBack = GamepadHelper.Down(GamepadHelper.Btn.East);
            if (_toolOpen && _selected==null && GadgetEditor.ExternalFreeCamOwned &&
                (InputHelper.GetKeyDown(KeyCode.Escape) || padBack))
            {
                SetCursorUnlocked(true);
                return;
            }

            // Ctrl+R/T/Y/D antes de R/T sueltos (cursor / align).
            if (!SceneToolGUI.Typing && InputHelper.CtrlHeld)
            {
                if (InputHelper.GetKeyDown(KeyCode.D)) { DuplicateNow(); return; }
                if (InputHelper.GetKeyDown(KeyCode.R)) { RotateSelection90(); return; }
                if (InputHelper.GetKeyDown(KeyCode.T)) { FlipSelectionX(); return; }
            }
            else if (InputHelper.GetKeyDown(KeyCode.R) || (!Starlight.Networking.Multiplayer.IsActive && GamepadHelper.Down(GamepadHelper.Btn.Select)) ||
                     (Starlight.Networking.Multiplayer.IsActive && GamepadHelper.Down(GamepadHelper.Btn.West) && !GamepadHelper.ChatBusy))
                ToggleCursorUnlock();

            bool looking=HandleRmb();
            ApplyCursor();
            if (_toolOpen && GadgetEditor.ExternalFreeCamOwned) GadgetEditor.ExternalFreeCamTick(LookActive);
            if(looking)return;

            // SELECCIÓN (herramienta de escena, sin nada agarrado todavía): elegir un modelo colocado.
            if (_selected == null)
            {
                UpdateSelectMode(cam);
                return;
            }
            if (InputHelper.CtrlHeld && InputHelper.GetMouseButtonDown(0) && !PointerOverUI())
            {
                var hit = PickPlaced(cam, ReferenceScreenPoint());
                if (hit.Valid)
                {
                    BeginWorldSelection(hit);
                    return;
                }
            }

            // Right mouse only controls the camera. Escape or Back cancels placement.
            // ── MANDO ──
            // Equivalencias de la herramienta de escena, para poder construir sin teclado (pedido de un
            // usuario de Steam Deck en Nexus). Se SUMAN a las teclas, no las reemplazan: quien juega con
            // teclado no nota ningun cambio.
            //
            // Se tocan los mismos campos que las teclas (_rot, _scale, slides) en vez de duplicar la
            // logica, para que el resultado sea identico venga de donde venga la orden.
            if (GamepadHelper.Available)
            {
                if (padBack) { DropGhost(); return; }   // B suelta el ghost
                // A sigue confirmando, salvo cuando el puntero está sobre UI o toma un eje del gizmo.
                if (GamepadHelper.Down(GamepadHelper.Btn.South) && _drag == 0 &&
                    !PointerOverUI(true) && !TryBeginPadDrag(cam)) { DoPlace(); return; }

                // Gatillos superiores: girar. Mismo paso continuo que Q/Z.
                float giro = 0f;
                if (GamepadHelper.Held(GamepadHelper.Btn.L1)) giro += 1f;
                if (GamepadHelper.Held(GamepadHelper.Btn.R1)) giro -= 1f;
                if (giro != 0f)
                {
                    _yaw += giro * 90f * Time.deltaTime;
                    Vector3 up = _alignToSurface && _mode == Mode.Free ? _surfaceNormal : Vector3.up;
                    _rot = Quaternion.AngleAxis(_yaw, up) * (_alignToSurface && _mode == Mode.Free
                        ? Quaternion.FromToRotation(Vector3.up, up) : Quaternion.identity);
                }

                var rs = LookActive ? Vector2.zero : GamepadHelper.RightStick;

                // Vertical del stick derecho: escala. Multiplicativo, igual que la rueda del mouse, para
                // que se sienta suave tanto en un prop chico como en una montana.
                if (Mathf.Abs(rs.y) > 0.01f)
                {
                    float factor = 1f + (rs.y * 0.9f * Time.deltaTime);
                    _scaleMul *= factor;
                    _scaleMul = ClampScaleMul(_scaleMul);
                    _scale = (_scaleMul.x + _scaleMul.y + _scaleMul.z) / 3f;
                }

                // Stick derecho horizontal: deslizar a lo ancho de la cara.
                if (Mathf.Abs(rs.x) > 0.01f) _slideAcross += rs.x * 4f * Time.deltaTime;

                var dp = GamepadHelper.DPadDown();
                if (dp.y > 0.5f) ToggleContinuousMode();
                if (dp.y < -0.5f) ToggleDeleteMode();
                if (Mathf.Abs(dp.x) > 0.5f) _snap = !_snap;

                if (GamepadHelper.Down(GamepadHelper.Btn.North)) _rot = Quaternion.identity;   // Y endereza
            }

            if (InputHelper.GetKeyDown(KeyCode.Escape)) { DropGhost(); return; }
            // Supr / X: borrar el original sólo al confirmar la eliminación.
            if (_editUid != null && (InputHelper.GetKeyDown(KeyCode.Delete) || InputHelper.GetKeyDown(KeyCode.X)))
            {
                Placement.UndoStack.PushSceneModelRemoved(_selected.Zone, _selected.Key, _editOrigPos, _editOrigRot, _editOrigScaleMul);
                SceneBuilderManager.RemovePlaced(_editUid);
                if (_toolOpen) BackToCatalog(); else Cancel();
                return;
            }

            // Cambio de modo.
            if (InputHelper.GetKeyDown(KeyCode.Alpha1) || InputHelper.GetKeyDown(KeyCode.Keypad1)) SetMode(Mode.Move);
            if (InputHelper.GetKeyDown(KeyCode.Alpha2) || InputHelper.GetKeyDown(KeyCode.Keypad2)) SetMode(Mode.Rotate);
            if (InputHelper.GetKeyDown(KeyCode.Alpha3) || InputHelper.GetKeyDown(KeyCode.Keypad3)) SetMode(Mode.Free);
            if (InputHelper.GetKeyDown(KeyCode.Alpha4) || InputHelper.GetKeyDown(KeyCode.Keypad4)) SetMode(Mode.Scale);

            if (InputHelper.GetKeyDown(KeyCode.C)) ToggleContinuousMode();
            // E no borra mientras colocás (el ghost ya usa Q/Z para girar). Solo en exploración.
            if (InputHelper.GetKeyDown(KeyCode.B)) _snap = !_snap;
            if (!InputHelper.CtrlHeld && InputHelper.GetKeyDown(KeyCode.T)) _alignToSurface = !_alignToSurface;
            if (InputHelper.GetKeyDown(KeyCode.Backspace))
            { _yaw = 0f; _rot = _alignToSurface ? Quaternion.FromToRotation(Vector3.up, _surfaceNormal) : Quaternion.identity; }
            // Escala GRADUAL: cada muesca cambia ~6% del tamaño actual (multiplicativo → suave en chico y en grande).
            float scroll = InputHelper.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                float factor = 1f + Mathf.Sign(scroll) * 0.06f;
                _scaleMul = ClampScaleMul(Vector3.Scale(_scaleMul, Vector3.one * factor));
                _scale = (_scaleMul.x + _scaleMul.y + _scaleMul.z) / 3f;
            }

            // Q/Z: yaw alrededor de la normal de la superficie (o up mundo si align off).
            float qe = 0f;
            if (InputHelper.GetKey(KeyCode.Q)) qe += 1f;
            if (InputHelper.GetKey(KeyCode.Z)) qe -= 1f;
            if (qe != 0f && _mode == Mode.Free)
            {
                _yaw += qe * 90f * Time.deltaTime;
                Vector3 upAxis = _alignToSurface ? _surfaceNormal : Vector3.up;
                _rot = Quaternion.AngleAxis(_yaw, upAxis) *
                       (_alignToSurface ? Quaternion.FromToRotation(Vector3.up, upAxis) : Quaternion.identity);
            }
            else if (qe != 0f)
                _rot = Quaternion.AngleAxis(qe * 90f * Time.deltaTime, Vector3.up) * _rot;

            EnsureGhost();
            if (_ghost == null) return;


            // Flechas en LIBRE: deslizan SOBRE la cara (no empujan hacia fuera).
            if (_mode == Mode.Free)
            {
                float slideSpeed = 4f * Time.deltaTime;
                if (InputHelper.GetKey(KeyCode.UpArrow)) _slideAlong += slideSpeed;
                if (InputHelper.GetKey(KeyCode.DownArrow)) _slideAlong -= slideSpeed;
                if (InputHelper.GetKey(KeyCode.RightArrow)) _slideAcross += slideSpeed;
                if (InputHelper.GetKey(KeyCode.LeftArrow)) _slideAcross -= slideSpeed;
            }

            // Posición base.
            if (_mode == Mode.Free && !_initialAim && PointerOverUI())
            {
                // mouse sobre la GUI → NO recalcular la posición (el ghost queda donde estaba, no se dispara).
            }
            else if (_mode == Mode.Free)
            {
                Vector2 rp = _initialAim && PointerOverUI()?new Vector2(Screen.width*.5f,Screen.height*.5f):ReferenceScreenPoint();
                _initialAim=false;
                Ray ray = cam.ScreenPointToRay(new Vector3(rp.x, rp.y, 0f));
                bool hitSurface = false;
                Vector3 hitPoint = default;
                Vector3 hitNormal = Vector3.up;
                if (Placement.SurfaceContact.Aim(ray,out var hit,300f,_ghost.transform))
                { hitPoint = hit.point; hitNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : Vector3.up; hitSurface = true; }
                else if (Placement.SurfaceContact.Aim(new Ray(cam.transform.position + cam.transform.forward * 22f + Vector3.up * 100f,
                                         Vector3.down), out var down, 400f,_ghost.transform))
                { hitPoint = down.point; hitNormal = down.normal.sqrMagnitude > 0.0001f ? down.normal.normalized : Vector3.up; hitSurface = true; }
                else { hitPoint = cam.transform.position + cam.transform.forward * 18f; hitSurface = false; }

                if (hitSurface) _surfaceNormal = hitNormal;
                if (_alignToSurface && hitSurface)
                    _rot = Quaternion.AngleAxis(_yaw, _surfaceNormal) * Quaternion.FromToRotation(Vector3.up, _surfaceNormal);

                var tt = _ghost.transform;
                tt.rotation = _rot;
                tt.localScale = Vector3.Scale(_ghostBaseScale, _scaleMul);
                tt.position = hitPoint;
                Vector3 n = (_alignToSurface && hitSurface) ? _surfaceNormal : Vector3.up;
                if (hitSurface)
                {
                    // OBB local → la cara toca el hit. El AABB mundo mandaba vigas rotadas metros lejos.
                    _pos = Placement.SurfaceContact.StickToHit(tt, hitPoint, n);
                    tt.position = _pos;
                    Placement.SurfaceContact.SlideAxes(n, cam, out Vector3 across, out Vector3 along);
                    _pos += across * _slideAcross + along * _slideAlong;
                }
                else
                {
                    Placement.SurfaceContact.SlideAxes(Vector3.up, cam, out Vector3 across, out Vector3 along);
                    _pos = hitPoint + across * _slideAcross + along * _slideAlong;
                }
            }
            else
            {
                if (_mode == Mode.Move && InputHelper.GetKey(KeyCode.UpArrow)) _frozen.y += 2.5f * Time.deltaTime;
                if (_mode == Mode.Move && InputHelper.GetKey(KeyCode.DownArrow)) _frozen.y -= 2.5f * Time.deltaTime;
                if (_mode == Mode.Move && InputHelper.GetKey(KeyCode.RightArrow)) _frozen += cam.transform.right * (2.5f * Time.deltaTime);
                if (_mode == Mode.Move && InputHelper.GetKey(KeyCode.LeftArrow)) _frozen -= cam.transform.right * (2.5f * Time.deltaTime);
                _pos = _frozen;
            }

            // Aplicar transform del fantasma. Sin EdgeSnap: el imán alejaba la pieza de la cara apuntada.
            var t = _ghost.transform;
            t.rotation = _rot;
            t.localScale = Vector3.Scale(_ghostBaseScale, _scaleMul);
            t.position = _pos;
            Placement.SnapPointsOverlay.ActivePoint = null;

            // ENTER: confirmar/terminar (colocar). El click está ocupado por el gizmo, así que Enter finaliza.
            if (InputHelper.GetKeyDown(KeyCode.Return) || InputHelper.GetKeyDown(KeyCode.KeypadEnter))
            { DoPlace(); return; }

            bool overUI = PointerOverUI();   // no interactuar con el mundo si el mouse está sobre la GUI nueva
            if (_mode != Mode.Free)
            {
                Bounds bounds = GhostBounds();
                _gizmoSpace = _rot;
                // Preferir OBB orientado al ghost; AABB mundo desvía el gizmo en piezas rotadas.
                Quaternion inverse = Quaternion.Inverse(_gizmoSpace);
                Bounds orientedProbe = default;
                bool haveProbe = false;
                SceneSelection.GrowOrientedBounds(_ghostRenderers, inverse, ref orientedProbe, ref haveProbe);
                if (haveProbe)
                {
                    _gizWorldCenter = _gizmoSpace * orientedProbe.center;
                    _gizWorldRadius = Gizmo.Radius(cam,_gizWorldCenter, orientedProbe.extents.magnitude * 1.05f);
                    bounds = new Bounds(_gizWorldCenter, orientedProbe.size);
                }
                else
                {
                    _gizWorldCenter = bounds.center;
                    _gizWorldRadius = Gizmo.Radius(cam,_gizWorldCenter, bounds.extents.magnitude * 1.05f);
                }
                if (_mode == Mode.Scale)
                {
                    _scaleBounds = bounds;
                    RunScaleGizmo(cam, _scaleBounds, t);
                }
                else
                {
                    bool rotate = _mode == Mode.Rotate;
                    float delta = UpdateGizmoDrag(cam, rotate);
                    if (_drag != 0 && Mathf.Abs(delta) > 0.0001f)
                    {
                        Vector3 axis = _gizmoSession.Axis;
                        if (rotate)
                        {
                            _rot = Quaternion.AngleAxis(delta, axis) * _rot;
                            t.rotation = _rot; t.position = _frozen;
                            _frozen = _gizmoSession.Pivot + Quaternion.AngleAxis(delta, axis) * (_frozen - _gizmoSession.Pivot);
                            _gizmoSpace = _rot;
                        }
                        else
                        {
                            // Session.Tick ya da magnitud a lo largo del eje proyectado.
                            _frozen += axis * delta;
                        }
                        _pos = _frozen; t.position = _pos;
                        if (!rotate) _gizWorldCenter += axis * delta;
                    }
                }
            }
            else // LIBRE: apuntá con la mira central y [Click] coloca. (En MOVER/ROTAR NO se coloca.)
            {
                if (Time.unscaledTime - _startTime > 0.25f && InputHelper.GetMouseButtonDown(0) && !overUI)
                    DoPlace();
            }
        }

        /// <summary>True si el mouse está sobre la GUI nueva del editor (solo relevante con el cursor libre) → no
        /// hay que colocar/agarrar en el mundo cuando el jugador está clickeando un botón/tarjeta.</summary>
        private static bool PointerOverUI(bool pad = false)
            => _toolOpen && CursorUnlocked && SceneToolGUI.ContainsScreenPoint(PointerPosition(pad));

        private static Vector2 PointerPosition(bool pad)
            => pad && UI.VirtualCursor.Active ? UI.VirtualCursor.Position : InputHelper.GetMousePosition();

        private static bool TryBeginPadDrag(Camera cam)
        {
            if (!_toolOpen || LookActive || _mode == Mode.Free || _ghost == null || !UI.VirtualCursor.Active)
                return false;
            Bounds bounds = GhostBounds();
            _gizWorldCenter = bounds.center;
            _gizWorldRadius = Gizmo.Radius(cam,_gizWorldCenter, bounds.extents.magnitude * 1.05f);
            BeginGizmoDrag(cam, _mode == Mode.Rotate, true);
            return _drag != 0;
        }

        private static void BeginGizmoDrag(Camera cam, bool rotate, bool pad)
        {
            _dragPointer = PointerPosition(pad);
            _drag = Gizmo.PickAxis(cam, _gizWorldCenter, _gizWorldRadius, _dragPointer, rotate, _gizmoSpace) + 1;
            _dragFromPad = pad;
            if (_drag <= 0) { _gizmoSession.Clear(); return; }
            Vector3 axis = Gizmo.Axis(_drag - 1, _gizmoSpace);
            _gizmoSession = rotate
                ? Gizmo.BeginRotate(cam, _gizWorldCenter, axis, _dragPointer)
                : Gizmo.BeginMove(cam, _gizWorldCenter, axis, _dragPointer);
        }

        private static float UpdateGizmoDrag(Camera cam, bool rotate)
        {
            if (LookActive) return 0f;
            if (_drag != 0)
            {
                bool held = _dragFromPad ? GamepadHelper.Held(GamepadHelper.Btn.South) : InputHelper.GetMouseButton(0);
                if (!held) { _drag = 0; _gizmoSession.Clear(); return 0f; }
                Vector2 next = PointerPosition(_dragFromPad);
                float delta = _gizmoSession.Tick(cam, next);
                _dragPointer = next;
                return delta;
            }

            // A ya se procesó arriba; el MouseDown sintético no debe volver a iniciar el gesto.
            if ((!InputHelper.GetMouseButtonDown(0) && !BoxSelection.CanGrab) || PointerOverUI() ||
                (_toolOpen && UI.VirtualCursor.Active && GamepadHelper.Held(GamepadHelper.Btn.South))) return 0f;
            BeginGizmoDrag(cam, rotate, false);
            return 0f; // ignorar el movimiento anterior al click
        }

        private static float ExtentAlong(Bounds b, Vector3 axis)
        {
            Vector3 a = axis.normalized;
            Vector3 e = b.extents;
            return 2f * (Mathf.Abs(a.x) * e.x + Mathf.Abs(a.y) * e.y + Mathf.Abs(a.z) * e.z);
        }

        private static bool MatchesFilter(string key)=>LiquidFilter==0 || (LiquidFilter==1?SceneLiquids.IsWater(key):SceneLiquids.IsLava(key));
        private static void DoPlace()
        {
            if (CurrentToolMode == ToolMode.Delete)
            {
                if (_hoverRef.Valid && _hoverRef.UniqueId != null && MatchesFilter(_hoverRef.Key))
                {
                    // Ctrl+Z: guardamos lo necesario para volver a colocarlo tal cual estaba.
                    Placement.UndoStack.PushSceneModelRemoved(_hoverRef.Zone, _hoverRef.Key,
                        _hoverRef.Position, _hoverRef.Rotation, _hoverRef.Scale <= 0f ? 1f : _hoverRef.Scale);
                    SceneBuilderManager.RemovePlaced(_hoverRef.UniqueId);
                    ModEntry.Instance?.LoggerInstance.Msg($"[SceneTool] Modelo borrado: {_hoverRef.Key}");
                    _hoverRef = default;
                }
                return;
            }

            var placedGo = SceneBuilderManager.PlaceAndSave(_selected, _pos, _rot, _scaleMul, _editUid, _preset);
            if (placedGo == null)
            {
                ModEntry.LogInfo($"[SceneTool] NO se pudo colocar '{_selected.Key}' en {_pos}.");
                SetNotice(Loc.T("st_loading"));
                return; // el ghost se reintenta: Addressables / disco pueden tardar un instante
            }
            string newUid = SceneBuilderManager.UidOf(placedGo);
            ModDiagnostics.Log($"[SceneTool] colocado '{_selected.Key}' en {_pos} (x{_scale:0.00}).");

            // Ctrl+Z: colocar es una acción; mover/rotar otro registro es otra distinta.
            if (_editUid != null)
                Placement.UndoStack.PushSceneModelMoved(newUid, _selected.Key,
                                                        _editOrigPos, _editOrigRot, _editOrigScaleMul);
            else
                Placement.UndoStack.PushSceneModelPlaced(newUid, _selected.Key);

            if (_editUid != null)
            {
                // Terminaste de re-ubicar un objeto que agarraste → volvés a explorar (sigue el editor abierto).
                if (_toolOpen) BackToCatalog(); else Cancel();
            }
            else if (ContinuousMode)
            {
                // MODO CONTINUO: el ghost NO desaparece, seguís colocando copias. El _startTime evita doble-place.
                _startTime = Time.unscaledTime;
            }
            else if (_toolOpen)
            {
                // Colocaste 1 sin continuo → volvé al catálogo con el cursor LIBRE para elegir el siguiente.
                BackToCatalog();
            }
            else
            {
                BeginWorldSelection(new SceneBuilderManager.PlacedRef { Valid = true, UniqueId = newUid });
            }
        }

        internal static void BeginWorldSelection(SceneBuilderManager.PlacedRef target)
        {
            if (!target.Valid || string.IsNullOrEmpty(target.UniqueId)) return;
            ClearGhostOnly();
            _quickSelection = false;
            _toolOpen = true;
            SetToolMode(ToolMode.Placement);
            SceneSelection.Replace(target);
            CustomSlimes.RanchScreen.BuildOverlay.EditSelection();
            SetMode(Mode.Move);
            SetCursorUnlocked(true);
            _startTime = Time.unscaledTime;
        }

        internal static void BeginBoxSelection(System.Collections.Generic.List<string> ids,bool add)
        {
            if(ids.Count==0){if(!add)SceneSelection.Clear();return;}
            ClearGhostOnly();
            _quickSelection=false;_toolOpen=true;
            SetToolMode(ToolMode.Placement);
            SceneSelection.SetGroup(ids,add);
            CustomSlimes.RanchScreen.BuildOverlay.EditSelection();
            SetMode(Mode.Move);SetCursorUnlocked(true);_startTime = Time.unscaledTime;
        }

        internal static SceneBuilderManager.PlacedRef PickPlaced(Camera cam, Vector2 point)
        {
            Ray ray = cam.ScreenPointToRay(new Vector3(point.x, point.y, 0f));
            bool click=InputHelper.GetMouseButtonDown(0) || GamepadHelper.Down(GamepadHelper.Btn.South);
            if(click)Physics.SyncTransforms();
            var current=CustomSlimes.OceanWorlds.Current(cam.transform.position);
            if(current==null)current=CustomSlimes.OceanWorlds.Environment;
            float nearest=500f;
            SceneBuilderManager.PlacedRef picked=default;
            void Consider(RaycastHit hit){
                if(hit.distance>=nearest)return;
                var result=SceneBuilderManager.FindPlacedByTransform(hit.transform);
                if(!result.Valid)result=UI.StructureManager.FindPlacedByTransform(hit.transform);
                if(!result.Valid || CustomSlimes.OceanWorlds.Current(result.Position)!=current)return;
                picked=result;nearest=hit.distance;
            }
            if(click){
                foreach(var hit in Physics.RaycastAll(ray,nearest,~0,QueryTriggerInteraction.Ignore))Consider(hit);
            }else if(Physics.Raycast(ray,out var closest,nearest,~0,QueryTriggerInteraction.Ignore))Consider(closest);
            var bounds=SceneBuilderManager.FindPlacedByRayBounds(ray,0,nearest);
            if(bounds.Valid && CustomSlimes.OceanWorlds.Current(bounds.Position)==current && (!picked.Valid ||
                SceneModelLibrary.FindModel(bounds.Zone,bounds.Key) is {} info && !SceneModelLibrary.ShouldCollide(info)))return bounds;
            return picked;
        }

        /// <summary>Vuelve al catálogo del editor: destruye el ghost, deja el editor abierto y libera el cursor
        /// para poder elegir otro modelo (o agarrar/borrar lo colocado).</summary>
        private static void BackToCatalog()
        {
            ClearGhostOnly();
            SetCursorUnlocked(true);   // vuelve el cursor para elegir otro modelo del catálogo
        }

        /// <summary>Soltar el ghost/edición actual (Esc o click derecho tap). NUNCA cierra el editor.</summary>
        private static void DropGhost()
        {
            if (_editUid != null) RestoreEdited();     // edición: vuelve a su lugar original
            else if (_toolOpen) BackToCatalog();        // colocación en el editor: vuelve al catálogo
            else Cancel();                              // colocación rápida (F5): cierra la colocación
        }

        // ── Herramienta de escena: elegir / agarrar / soltar un colocado ──
        private static void UpdateSelectMode(Camera cam)
        {
            if(_drag!=0 || _scaleHandle>=0 || _groupFreeDragging || _bodyDragPending){
                BoxSelection.Cancel();
                if(SceneSelection.HasAny && UpdateGroupEdit(cam))return;
                if(!SceneSelection.HasAny)SuspendInput();
                if(!InputHelper.GetMouseButtonDown(0))return;
            }
            if(BoxSelection.Pending(false)){
                if(SceneSelection.HasAny && BoxSelection.CanGrab && UpdateGroupEdit(cam) && (_drag!=0 || _scaleHandle>=0)){
                    BoxSelection.Cancel();return;
                }
                BoxSelection.Update(cam,false);
                return;
            }
#if !WORLDS_ONLY
            if(!SceneToolGUI.Typing && InputHelper.CtrlHeld && InputHelper.GetKeyDown(KeyCode.U) && SceneSelection.HasAny){
                CustomSlimes.RanchScreen.OpenTone();
                return;
            }
#endif
            // Explorando (sin ghost): el CLICK DERECHO (o Esc) SALE del editor. (Con ghost, el click derecho lo
            // cancela primero → recién el siguiente sale. Así: 1er click der cancela, 2do sale.)
            if (InputHelper.GetKeyDown(KeyCode.Escape) ||
                GamepadHelper.Down(GamepadHelper.Btn.East)) { ExitSceneTool(); return; }
            if (_toolOpen && !SceneToolGUI.Typing && !SceneSelection.HasAny &&
                InputHelper.GetKeyDown(KeyCode.E)) ToggleDeleteMode();

            bool overUI = PointerOverUI();
            _hoverRef = default;
            if (!overUI && (_drag==0 && _scaleHandle<0 && !_groupFreeDragging) && (DeleteMode || InputHelper.GetMouseButtonDown(0) || _selected!=null)) _hoverRef = LiquidFilter==0 ? PickPlaced(cam, ReferenceScreenPoint()) :
                SceneBuilderManager.FindPlacedByRayBounds(cam.ScreenPointToRay(ReferenceScreenPoint()),LiquidFilter);
            bool click = Time.unscaledTime - _startTime > 0.2f && InputHelper.GetMouseButtonDown(0) && !overUI;
            bool modifySelection = click && InputHelper.CtrlHeld && _hoverRef.Valid && CurrentToolMode != ToolMode.Delete;
            // Gizmos / arrastre del cuerpo (Roblox) consumen el gesto antes de re-seleccionar.
            if (!modifySelection && !DeleteMode && SceneSelection.HasAny && UpdateGroupEdit(cam)) return;
            if(click && !DeleteMode && CursorUnlocked && !SceneToolGUI.Typing &&
                (!_hoverRef.Valid || InputHelper.CtrlHeld)){
                BoxSelection.Start(false,_hoverRef);
                return;
            }
            if (Time.unscaledTime - _startTime > 0.2f && InputHelper.GetMouseButtonDown(0) && !overUI)
            {
                if (CurrentToolMode == ToolMode.Delete)
                {
                    if (LiquidFilter==0 && CustomSlimes.MissionStations.Protect(cam.ScreenPointToRay(ReferenceScreenPoint()),
                        _hoverRef.Valid?Vector3.Distance(cam.transform.position,_hoverRef.Position)+1:120))return;
                    if (_hoverRef.Valid && MatchesFilter(_hoverRef.Key))
                    {
                        if(SceneBuilderManager.FindPlacedInternal(_hoverRef.UniqueId)!=null)
                            Placement.UndoStack.PushSceneModelRemoved(_hoverRef.Zone,_hoverRef.Key,_hoverRef.Position,_hoverRef.Rotation,_hoverRef.ScaleMul);
                        else Placement.BuildHistory.Removed(UI.StructureManager.GetSnapshot(_hoverRef.UniqueId));
                        ModEntry.Instance?.LoggerInstance.Msg($"[SceneTool] Modelo borrado: {_hoverRef.Key}");
                        SceneSelection.Remove(_hoverRef.UniqueId);
                        SceneSelection.Clear();
                        _hoverRef = default;
                    }
                }
                else if (_hoverRef.Valid)
                {
                    if (InputHelper.CtrlHeld) SceneSelection.Toggle(_hoverRef);
                    else
                    {
                        // Roblox: click en uno ya seleccionado conserva el grupo; si es otro, reemplaza.
                        if (!SceneSelection.Contains(_hoverRef.UniqueId))
                            SceneSelection.Replace(_hoverRef);
                        if(_mode==Mode.Move || _mode==Mode.Free)ArmBodyDragPending();
                    }
                    CustomSlimes.RanchScreen.BuildOverlay.EditSelection();
                    SetCursorUnlocked(true);
                }
                else if (!InputHelper.CtrlHeld)
                {
                    SceneSelection.Clear();
                    ClearBodyDrag(endGesture: false);
                }
            }
        }

        private static bool HandleRmb()
        {
            if(!InputHelper.GetMouseButton(1))return false;
            if(!_rmbLook){
                _rmbLook=true;_lookLock=false;
                if(_drag!=0 || _scaleHandle>=0)EndGroupGesture();
                _drag=0;_scaleHandle=-1;
                ClearBodyDrag(endGesture:true);
                _gizmoSession.Clear();
            }
            return true;
        }

        private static int lastDuplicateFrame=-1;
        internal static void DuplicateNow()
        {
            if(lastDuplicateFrame==Time.frameCount)return;
            lastDuplicateFrame=Time.frameCount;
            // Multiselección gana: copias in-place, selección pasa a las copias, modo Mover.
            if (SceneSelection.HasAny)
            {
                var created = SceneSelection.Duplicate(Vector3.zero);
                if (created.Count == 0 && !SceneBuilderManager.HasDupPending)
                {
                    SetNotice(Loc.T("st_loading"));
                    return;
                }
                Placement.UndoStack.PushCustom(Loc.T("undo_dup"), () =>
                {
                    SceneBuilderManager.CancelDupBatch(created);
                    for (int i = 0; i < created.Count; i++) SceneSelection.Remove(created[i]);
                });
                SetMode(Mode.Move);
                return;
            }
            if (_selected != null && _ghost != null)
            {
                var go = SceneBuilderManager.PlaceAndSave(_selected, _pos, _rot, _scaleMul, null,_preset);
                if (go == null) { SetNotice(Loc.T("st_loading")); return; }
                string uid = SceneBuilderManager.UidOf(go);
                Placement.UndoStack.PushSceneModelPlaced(uid, _selected.Key);
                _startTime = Time.unscaledTime;
                ModDiagnostics.Log($"[SceneTool] duplicado '{_selected.Key}' en {_pos}.");
            }
        }

        // Gizmo clicks are handled before picking another item so the group survives a drag.
        private static bool UpdateGroupEdit(Camera cam)
        {
            if (SceneToolGUI.Typing) return true;
            if (InputHelper.GetKeyDown(KeyCode.Alpha1) || InputHelper.GetKeyDown(KeyCode.Keypad1)) SetMode(Mode.Move);
            if (InputHelper.GetKeyDown(KeyCode.Alpha2) || InputHelper.GetKeyDown(KeyCode.Keypad2)) SetMode(Mode.Rotate);
            if (InputHelper.GetKeyDown(KeyCode.Alpha3) || InputHelper.GetKeyDown(KeyCode.Keypad3)) SetMode(Mode.Free);
            if (InputHelper.GetKeyDown(KeyCode.Alpha4) || InputHelper.GetKeyDown(KeyCode.Keypad4)) SetMode(Mode.Scale);
            if (InputHelper.GetKeyDown(KeyCode.Delete) || InputHelper.GetKeyDown(KeyCode.X))
            {
                DeleteSelection();
                return true;
            }
            if (!SceneSelection.TryCentroid(out var aabbCenter, out var rot, out var bounds)) return false;
            // Ancla OBB: centro/radio reales, no AABB mundo hinchado.
            if (SceneSelection.TryOrientedBounds(rot, out var obbCenter, out var obbExtents))
            {
                _gizWorldCenter = obbCenter;
                _gizWorldRadius = Gizmo.Radius(cam,_gizWorldCenter, obbExtents.magnitude * 1.05f);
                bounds = new Bounds(obbCenter, obbExtents * 2f);
            }
            else
            {
                _gizWorldCenter = aabbCenter;
                _gizWorldRadius = Gizmo.Radius(cam,_gizWorldCenter, bounds.extents.magnitude * 1.05f);
            }
            _gizmoSpace = rot;
            _frozen = _gizWorldCenter;
            Vector3 center = _gizWorldCenter;

            // Arrastre del cuerpo ya activo (Move/Free): tiene prioridad sobre re-pick del gizmo.
            if ((_mode == Mode.Move || _mode == Mode.Free) &&
                (_groupFreeDragging || _bodyDragPending) &&
                UpdateBodyDrag(cam, center))
                return true;

            if (_mode == Mode.Free)
                return UpdateBodyDrag(cam, center);

            if (_mode == Mode.Scale)
            {
                _scaleBounds = bounds;
                bool wasScaling = _scaleHandle >= 0;
                RunGroupScaleGizmo(cam, _scaleBounds);
                if (!wasScaling && _scaleHandle >= 0) BeginGroupGesture();
                if (wasScaling && _scaleHandle < 0) EndGroupGesture();
                return _scaleHandle >= 0;
            }

            // Move / Rotate: ejes del gizmo primero; en Move, click en el mesh = arrastre libre (Roblox).
            bool rotate = _mode == Mode.Rotate;
            bool wasDrag = _drag != 0;
            float delta = UpdateGizmoDrag(cam, rotate);
            if (!wasDrag && _drag != 0) BeginGroupGesture();
            if (_drag != 0 && Mathf.Abs(delta) > 0.0001f)
            {
                Vector3 axis = _gizmoSession.Axis;
                if (rotate) SceneSelection.ApplyRotate(_gizmoSession.Pivot, axis, delta);
                else SceneSelection.ApplyMove(axis * delta);
            }
            if (wasDrag && _drag == 0) EndGroupGesture();
            if (_drag != 0) return true;

            if (_mode == Mode.Move) return UpdateBodyDrag(cam, center);
            return false;
        }

        private static void ArmBodyDragPending()
        {
            _bodyDragPending = true;
            _bodyDragStart = InputHelper.GetMousePosition();
            _groupFreeDragging = false;
        }

        private static void ClearBodyDrag(bool endGesture)
        {
            if (endGesture && _groupFreeDragging) EndGroupGesture();
            _groupFreeDragging = false;
            _bodyDragPending = false;
        }

        /// <summary>
        /// Como Roblox Studio: LMB sobre el asset (o el grupo) y arrastrar en el plano de la cámara.
        /// Ctrl+click no entra acá; los ejes del gizmo se resuelven antes.
        /// </summary>
        private static bool UpdateBodyDrag(Camera cam, Vector3 center)
        {
            if (_mode != Mode.Move && _mode != Mode.Free) return false;

            if (!InputHelper.GetMouseButton(0))
            {
                if (_groupFreeDragging || _bodyDragPending)
                    ClearBodyDrag(endGesture: true);
                return false;
            }

            if (PointerOverUI() && !_groupFreeDragging && !_bodyDragPending) return false;

            Vector2 rp = ReferenceScreenPoint();
            Ray ray = cam.ScreenPointToRay(new Vector3(rp.x, rp.y, 0f));

            if (_groupFreeDragging)
            {
                var plane = _groupDragPlane;
                if (!plane.Raycast(ray, out float dist)) return true;
                Vector3 point = ray.GetPoint(dist);
                SceneSelection.ApplyMove(point + _groupFreeOffset - center);
                return true;
            }

            if (_bodyDragPending)
            {
                Vector2 cur = InputHelper.GetMousePosition();
                if ((cur - _bodyDragStart).sqrMagnitude < BodyDragThreshSq)
                    return true; // aún es click de selección; no muevas hasta que arrastre

                _groupDragPlane = new Plane(cam.transform.forward,center);
                var initial=cam.ScreenPointToRay(new Vector3(_bodyDragStart.x,_bodyDragStart.y,0));
                if(!_groupDragPlane.Raycast(initial,out var start) || !_groupDragPlane.Raycast(ray,out var dist))return true;
                _groupFreeOffset=center-initial.GetPoint(start);
                _groupFreeDragging = true;
                _bodyDragPending = false;
                BeginGroupGesture();
                SceneSelection.ApplyMove(ray.GetPoint(dist)+_groupFreeOffset-center);
                return true;
            }

            // MouseDown sobre un seleccionado → armar pending (gizmo ya falló el pick).
            if (InputHelper.GetMouseButtonDown(0))
            {
                if (_hoverRef.Valid && SceneSelection.Contains(_hoverRef.UniqueId))
                {
                    ArmBodyDragPending();
                    return true;
                }
            }

            return false;
        }

        private static void BeginGroupGesture()
        {
            if (_gestureActive) return;
            SceneSelection.Snapshot();
            _gestureBefore = SceneSelection.CopySnap();
            _gestureActive = _gestureBefore != null && _gestureBefore.Count > 0;
        }

        private static void EndGroupGesture()
        {
            if (!_gestureActive || _gestureBefore == null) { _gestureActive = false; return; }
            SceneSelection.Snapshot();
            var after = SceneSelection.CopySnap();
            bool changed = false;
            foreach (var kv in _gestureBefore)
            {
                if (!after.TryGetValue(kv.Key, out var n)) { changed = true; break; }
                if ((n.Pos - kv.Value.Pos).sqrMagnitude > 0.00001f ||
                    Quaternion.Angle(n.Rot, kv.Value.Rot) > 0.05f ||
                    (n.ScaleMul - kv.Value.ScaleMul).sqrMagnitude > 0.00001f)
                { changed = true; break; }
            }
            if (changed)
                Placement.UndoStack.PushSelectionTransform(Loc.T("undo_move"), _gestureBefore, after);
            _gestureBefore = null;
            _gestureActive = false;
        }

        private static Vector3 ClampScaleMul(Vector3 m)
        {
            float Axis(float v)
            {
                float a = Mathf.Abs(v);
                if (a < 0.001f) a = 0.001f;
                if (a > 1000f) a = 1000f;
                return v < 0f ? -a : a;
            }
            return new Vector3(Axis(m.x), Axis(m.y), Axis(m.z));
        }

        private static void RotateSelection90()
        {
            if (SceneSelection.HasAny)
            {
                BeginGroupGesture();
                if (!SceneSelection.TryCentroid(out _, out var rot, out _)) rot = _gizmoSpace;
                Vector3 pivot = _gizWorldCenter.sqrMagnitude > 0.0001f ? _gizWorldCenter
                    : (SceneSelection.TryOrientedBounds(rot, out var c, out _) ? c : Vector3.zero);
                if (pivot.sqrMagnitude < 0.0001f && SceneSelection.TryCentroid(out pivot, out _, out _)) { }
                SceneSelection.Rotate90(pivot, rot * Vector3.up);
                EndGroupGesture();
                return;
            }
            if (_ghost != null)
            {
                _rot = Quaternion.AngleAxis(90f, Vector3.up) * _rot;
                _yaw += 90f;
            }
        }

        private static void FlipSelectionX()
        {
            if (SceneSelection.HasAny)
            {
                BeginGroupGesture();
                Quaternion space = _gizmoSpace;
                if (space == Quaternion.identity)
                    SceneSelection.TryCentroid(out _, out space, out _);
                Vector3 pivot = _gizWorldCenter;
                if (pivot.sqrMagnitude < 0.0001f)
                    SceneSelection.TryCentroid(out pivot, out _, out _);
                SceneSelection.FlipX(pivot, space);
                EndGroupGesture();
                return;
            }
            if (_ghost != null)
            {
                _scaleMul.x = _scaleMul.x == 0f ? -1f : -_scaleMul.x;
                _scaleMul = ClampScaleMul(new Vector3(Mathf.Abs(_scaleMul.x) < 0.001f ? -1f : _scaleMul.x, _scaleMul.y, _scaleMul.z));
                // Allow negative X for mirror: ClampScaleMul forces positive — re-apply sign.
                float sx = Mathf.Abs(_scaleMul.x) < 0.001f ? 1f : Mathf.Abs(_scaleMul.x);
                _scaleMul = new Vector3(-sx, Mathf.Clamp(_scaleMul.y, 0.001f, 1000f), Mathf.Clamp(_scaleMul.z, 0.001f, 1000f));
                _scale = (Mathf.Abs(_scaleMul.x) + _scaleMul.y + _scaleMul.z) / 3f;
            }
        }

        private static void DeleteSelection()
        {
            var uids = new List<string>();
            for (int i = 0; i < SceneSelection.Uids.Count; i++) uids.Add(SceneSelection.Uids[i]);
            var pack = new List<(string zone, string key, Vector3 pos, Quaternion rot, Vector3 mul)>();
            var structures = new List<SaveData.StructureSaveEntry>();
            for (int i = 0; i < uids.Count; i++)
            {
                var structure = UI.StructureManager.GetSnapshot(uids[i]);
                if (structure != null) { structures.Add(structure); continue; }
                if (!SceneBuilderManager.TryGet(uids[i], out var pos, out var rot, out var mul, out _)) continue;
                SceneBuilderManager.TryMeta(uids[i], out var zone, out var key);
                pack.Add((zone, key, pos, rot, mul));
            }
            SceneSelection.Clear();
            for (int i = 0; i < uids.Count; i++) SceneSelection.Remove(uids[i]);
            Placement.UndoStack.PushCustom(Loc.T("undo_delete"), () =>
            {
                foreach (var structure in structures)
                {
                    UI.StructureManager.RegisterFromSave(structure);
                    SaveData.ModDataManager.SaveStructure(structure, defer: true);
                }
                for (int i = 0; i < pack.Count; i++)
                {
                    var info = SceneModelLibrary.FindModel(pack[i].zone, pack[i].key);
                    if (info != null) SceneBuilderManager.PlaceAndSave(info, pack[i].pos, pack[i].rot, pack[i].mul, null);
                }
            });
        }

        private static void RunScaleGizmo(Camera cam, Bounds bounds, Transform ghost)
        {
            float delta = UpdateScaleDrag(cam, bounds);
            if (_scaleHandle < 0 || Mathf.Abs(delta) < 0.0001f) return;
            Vector3 axis = Gizmo.ScaleHandleAxis(_gizmoSpace, _scaleHandle);
            float size = Mathf.Max(0.15f, _gizmoSession.Size > 0f ? _gizmoSession.Size
                : Vector3.Dot(bounds.extents, Gizmo.Axis(_scaleHandle / 2)) * 2f);
            float factor = Mathf.Clamp((size + delta) / size, 0.001f, 1000f);
            // Anti-spike de un frame; no es tope de tamaño final.
            factor = Mathf.Clamp(factor, .25f, 4f);

            Vector3 oldMul = _scaleMul;
            Vector3 newMul = oldMul;
            Vector3 local = Quaternion.Inverse(_gizmoSpace) * axis;
            float ax = Mathf.Abs(local.x), ay = Mathf.Abs(local.y), az = Mathf.Abs(local.z);
            if (ax >= ay && ax >= az) newMul.x = oldMul.x * factor;
            else if (ay >= az) newMul.y = oldMul.y * factor;
            else newMul.z = oldMul.z * factor;
            newMul = ClampScaleMul(newMul);

            Vector3 opposite = _gizmoSession.Pivot;
            if (ghost != null)
            {
                Vector3 pos = _frozen;
                Vector3 scale = oldMul;
                Gizmo.ScaleAround(ref pos, _rot, ref scale, opposite, newMul);
                _scaleMul = scale;
                ghost.localScale = Vector3.Scale(_ghostBaseScale, _scaleMul);
                _frozen = pos; _pos = _frozen; ghost.position = _pos;
            }
            else _scaleMul = newMul;
            _scale = (_scaleMul.x + _scaleMul.y + _scaleMul.z) / 3f;
            _gizmoSession.Size = Mathf.Max(0.05f, size * factor);
        }

        private static void RunGroupScaleGizmo(Camera cam, Bounds bounds)
        {
            float delta = UpdateScaleDrag(cam, bounds);
            if (_scaleHandle < 0 || Mathf.Abs(delta) < 0.0001f) return;
            Vector3 axis = Gizmo.ScaleHandleAxis(_gizmoSpace, _scaleHandle);
            float size = Mathf.Max(0.15f, _gizmoSession.Size > 0f ? _gizmoSession.Size
                : Vector3.Dot(bounds.extents, Gizmo.Axis(_scaleHandle / 2)) * 2f);
            float factor = Mathf.Clamp((size + delta) / size, 0.001f, 1000f);
            factor = Mathf.Clamp(factor, .25f, 4f);
            Vector3 opposite = _gizmoSession.Pivot;
            SceneSelection.ApplyScaleFace(opposite, axis, factor);
            _gizmoSession.Size = Mathf.Max(0.05f, size * factor);
        }

        private static float UpdateScaleDrag(Camera cam, Bounds bounds)
        {
            if (LookActive) return 0f;
            if (_scaleHandle >= 0)
            {
                bool held = _dragFromPad ? GamepadHelper.Held(GamepadHelper.Btn.South) : InputHelper.GetMouseButton(0);
                if (!held) { _scaleHandle = -1; _gizmoSession.Clear(); return 0f; }
                Vector2 next = PointerPosition(_dragFromPad);
                float delta = _gizmoSession.Tick(cam, next);
                _dragPointer = next;
                return delta;
            }
            if ((!InputHelper.GetMouseButtonDown(0) && !BoxSelection.CanGrab) || PointerOverUI()) return 0f;
            _dragPointer = PointerPosition(false);
            _scaleHandle = Gizmo.PickScaleHandle(cam, bounds.center, bounds.extents, _gizmoSpace, _dragPointer);
            _dragFromPad = false;
            if (_scaleHandle < 0) return 0f;
            Vector3 axis = Gizmo.ScaleHandleAxis(_gizmoSpace, _scaleHandle);
            float size = Mathf.Max(0.15f, Vector3.Dot(bounds.extents, Gizmo.Axis(_scaleHandle / 2)) * 2f);
            Vector3 opposite = Gizmo.ScaleOppositePivot(bounds.center, bounds.extents, _gizmoSpace, _scaleHandle);
            _gizmoSession = Gizmo.BeginScaleFace(cam, opposite, axis, size, _dragPointer);
            return 0f;
        }

        private static void PickUp(SceneBuilderManager.PlacedRef r)
        {
            var info = SceneModelLibrary.FindModel(r.Zone, r.Key);
            if (info == null || !SceneBuilderManager.BeginPlacementEdit(r.UniqueId)) return;
            _editUid = r.UniqueId;
            var placed=SceneBuilderManager.FindPlacedInternal(_editUid);
            _draft=new PlacedSceneModel{Zone=r.Zone,Key=r.Key,Finish=placed?.Finish,TintRgb=placed?.TintRgb??0};
            UpdateDraft();
            _editOrigPos = r.Position; _editOrigRot = r.Rotation;
            _editOrigScaleMul = r.ScaleMul.sqrMagnitude > 0.00001f
                ? r.ScaleMul : Vector3.one * (r.Scale <= 0f ? 1f : r.Scale);
            _editOrigScale = (_editOrigScaleMul.x + _editOrigScaleMul.y + _editOrigScaleMul.z) / 3f;
            _selected = info;
            NativeSceneLoader.Prioritize(info);
            _rot = r.Rotation; _scale = _editOrigScale; _scaleMul = _editOrigScaleMul;
            _frozen = r.Position; _pos = r.Position;
            SetMode(Mode.Move);   // agarrado en modo MOVER
            _startTime = Time.unscaledTime;
        }

        /// <summary>Suelta el modelo agarrado devolviéndolo a su lugar original (cancelar edición) y sigue en selección.</summary>
        private static void RestoreEdited()
        {
            if (_toolOpen) BackToCatalog(); else Cancel();   // vuelve a explorar (editor abierto) con cursor libre
        }

        private static Bounds GhostBounds()
        {
            try
            {
                if (_ghostRenderers != null && _ghostRenderers.Length > 0)
                {
                    Bounds b = _ghostRenderers[0].bounds;
                    for (int i = 1; i < _ghostRenderers.Length; i++)
                        if (_ghostRenderers[i] != null) b.Encapsulate(_ghostRenderers[i].bounds);
                    return b;
                }
            }
            catch { }
            return new Bounds(_pos, _footprint);
        }

        /// <summary>AABB en el mundo de un objeto colocado (para engancharse borde a borde con él).</summary>
        private static bool TryWorldBounds(GameObject go, out Bounds b)
        {
            b = default; bool has = false;
            try
            {
                var rends = go.GetComponentsInChildren<Renderer>(true);
                if (rends != null)
                    for (int i = 0; i < rends.Length; i++)
                    {
                        var r = rends[i]; if (r == null) continue;
                        if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                    }
            }
            catch { }
            return has;
        }

        // Modelos cuyo fallo de ghost ya se reportó (una línea por modelo, no spam por frame).
        private static readonly System.Collections.Generic.HashSet<string> _ghostFailReported =
            new System.Collections.Generic.HashSet<string>();
        // Cooldown por clave: un ghost vacío no debe Spawn() cada frame (Addressables a lo loco).
        private static readonly System.Collections.Generic.Dictionary<string, float> _ghostRetryAt =
            new System.Collections.Generic.Dictionary<string, float>();

        private static void EnsureGhost()
        {
            if (_ghost != null || _selected == null) return;
            string ckSel = _selected.Zone + "/" + _selected.Key;
            if (_ghostRetryAt.TryGetValue(ckSel, out float retryAt) && Time.realtimeSinceStartup < retryAt)
                return;
            _ghost = SceneModelLibrary.Spawn(_selected, _pos, Quaternion.identity, 1f, park: false);
            if (_ghost == null)
            {
                // Sin ghost NO se puede colocar (todo el flujo depende de él) → el modelo queda "seleccionado"
                // en el HUD pero nada responde. Antes esto pasaba EN SILENCIO. Ahora se reporta el motivo exacto.
                _ghostRetryAt[ckSel] = Time.realtimeSinceStartup + 0.4f;
                if(Time.time-_startTime>8f && _ghostFailReported.Add(ckSel)){
                    SetNotice(Loc.Native("Modelo aún no disponible. Podés elegir otro.","Model still loading. You can pick another."));
                    ModEntry.LogInfo($"[Ghost] Waiting for geometry: {ckSel}");
                }
                return;
            }

            // Un ghost SIN renderers es igual de inútil que no tener ghost: se ve vacío y no se puede encuadrar.
            // Pasa con mallas no legibles (vallas). Lo reportamos y lo tratamos como fallo.
            Renderer[] probe = null;
            try { probe = _ghost.GetComponentsInChildren<Renderer>(true); } catch { }
            if (probe == null || probe.Length == 0)
            {
                _ghostRetryAt[ckSel] = Time.realtimeSinceStartup + 0.4f;
                if (_ghostFailReported.Add(ckSel))
                {
                    try { ModEntry.LogInfo($"[Ghost] el ghost de '{ckSel}' salió VACÍO — se reintenta desde disco/Addressables."); }
                    catch { }
                }
                try { UnityEngine.Object.Destroy(_ghost); } catch { }
                _ghost = null;
                _ghostRenderers = null;
                return;
            }
            _ghostRetryAt.Remove(ckSel);
            _ghostFailReported.Remove(ckSel);
            // El ghost NO debe morir al cruzar límites de zona (el streaming de SR2 descarga escenas → antes el
            // ghost "desaparecía" al moverte mucho). DontDestroyOnLoad lo mantiene vivo hasta colocar/cancelar.
            try { UnityEngine.Object.DontDestroyOnLoad(_ghost); } catch { }
            _ghostBaseScale = _ghost.transform.localScale;
            try
            {
                var cols = _ghost.GetComponentsInChildren<Collider>(true);
                if (cols != null) foreach (var c in cols) if (c != null) c.enabled = false;
            }
            catch { }
            try
            {
                _ghostRenderers = _ghost.GetComponentsInChildren<Renderer>(true);
                if (_ghostRenderers != null && _ghostRenderers.Length > 0)
                {
                    Bounds b = _ghostRenderers[0].bounds;
                    for (int i = 1; i < _ghostRenderers.Length; i++)
                        if (_ghostRenderers[i] != null) b.Encapsulate(_ghostRenderers[i].bounds);
                    var s = b.size;
                    _footprint = new Vector3(Mathf.Max(0.5f, s.x), Mathf.Max(0.5f, s.y), Mathf.Max(0.5f, s.z));
                }
            }
            catch { _footprint = Vector3.one; _ghostRenderers = null; }
        }

        // ─────────────────────────── OnGUI ───────────────────────────
        // SOLO dibuja los overlays FUNCIONALES del mundo 3D (mira central + gizmo). Todo el texto/paneles del
        // editor los dibuja SceneToolGUI (la GUI nueva). Para la colocación rápida desde el F5 (editor NO abierto)
        // se muestra una hint bar mínima abajo.
        public static void OnGUIStatic()
        {
            // Sin puntos de imán: la pieza se pega a la cara de la mira (OBB), no a bordes vecinos.

            if (_selected == null && !_toolOpen && !SceneSelection.HasAny) return;
            EnsureStyles();
            if (_tex == null) { _tex = new Texture2D(1, 1); _tex.SetPixel(0, 0, Color.white); _tex.Apply(); }

            // Mira central: solo cuando el cursor está BLOQUEADO (apuntando). Con el cursor libre, el puntero del
            // SO ya hace de mira.
            if (!CursorUnlocked)
            {
                bool del = CurrentToolMode == ToolMode.Delete;
                float rx = Screen.width / 2f, ry = Screen.height / 2f;
                Color rc = del && _hoverRef.Valid ? new Color(0.95f, 0.35f, 0.35f)
                         : _hoverRef.Valid ? new Color(0.45f, 0.95f, 0.55f)
                         : Color.white;
                Fill(new Rect(rx - 8, ry - 1, 16, 2), rc);
                Fill(new Rect(rx - 1, ry - 8, 2, 16), rc);
            }

            DrawSelectionBoxes();

            // Gizmo 3D anclado al objeto (rojo=X, verde=Y, azul=Z). En ROTAR = 3 anillos; en MOVER = 3 flechas.
            bool giz = (_selected != null && _ghost != null) || SceneSelection.HasAny;
            if (giz && _mode != Mode.Free && Event.current.type == EventType.Repaint)
            {
                Camera camR = ModEntry.GetMainCamera();
                if (camR != null)
                {
                    if (_mode == Mode.Scale)
                    {
                        DrawScaleHandles(camR, _scaleBounds);
                    }
                    else if (_mode == Mode.Rotate)
                    {
                        DrawRing3D(camR, Gizmo.Axis(0, _gizmoSpace), AxisCol(0.95f, 0.35f, 0.40f, _drag == 1));
                        DrawRing3D(camR, Gizmo.Axis(1, _gizmoSpace), AxisCol(0.45f, 0.90f, 0.50f, _drag == 2));
                        DrawRing3D(camR, Gizmo.Axis(2, _gizmoSpace), AxisCol(0.45f, 0.60f, 0.98f, _drag == 3));
                    }
                    else
                    {
                        DrawArrow3D(camR, Gizmo.Axis(0, _gizmoSpace), AxisCol(0.95f, 0.35f, 0.40f, _drag == 1));
                        DrawArrow3D(camR, Gizmo.Axis(1, _gizmoSpace), AxisCol(0.45f, 0.90f, 0.50f, _drag == 2));
                        DrawArrow3D(camR, Gizmo.Axis(2, _gizmoSpace), AxisCol(0.45f, 0.60f, 0.98f, _drag == 3));
                    }
                    Vector3 cS = camR.WorldToScreenPoint(_gizWorldCenter);
                    if (cS.z > 0f) Fill(new Rect(cS.x - 3, Screen.height - cS.y - 3, 6, 6), Color.white);
                }
            }

            // Hint bar SOLO para la colocación rápida desde el F5 (editor NO abierto → sin la GUI nueva).
            if (_quickSelection)
            {
                DrawHintBar(string.Format(Loc.T("sbt_selection_count"), SceneSelection.Count),
                    Loc.T("sbt_selection_hint"));
            }
            else if (!_toolOpen && _selected != null)
            {
                string modeName = _mode == Mode.Free ? Loc.T("sbt_mode_free") : _mode == Mode.Move ? Loc.T("sbt_mode_move") : _mode == Mode.Rotate ? Loc.T("sbt_mode_rotate") : Loc.T("sbt_mode_scale");
                string edit = _editUid != null ? Loc.T("sbt_editing") : "";
                string l1 = string.Format(Loc.T("sbt_l1"), edit, _selected.Key, _scale.ToString("0.0"), modeName, _snap ? Loc.T("on_label") : Loc.T("off_label"));
                string del = _editUid != null ? Loc.T("sbt_del") : "";
                string exit = IsFreeCamActive ? Loc.T("sbt_fly_cursor") : _editUid != null ? Loc.T("sbt_drop") : Loc.T("sbt_exit");
                string l2 = (_mode == Mode.Rotate ? Loc.T("sbt_hint_rotate") : _mode == Mode.Move ? Loc.T("sbt_hint_move") : _mode == Mode.Scale ? Loc.T("sbt_hint_scale") : Loc.T("sbt_hint_free")) + del + exit;
                DrawHintBar(l1, l2);
            }
        }

        private static void DrawHintBar(string l1, string l2)=>CustomSlimes.RanchScreen.BuildOverlay.Show(l1,l2);

        private static Color AxisCol(float r,float g,float b,bool active)=>new Color(r,g,b,active?1f:.7f);
        private static Vector3 AxisVec(int drag) => Gizmo.Axis(drag - 1, _gizmoSpace);

        private static void DrawScaleHandles(Camera cam, Bounds b)
        {
            if (b.size.sqrMagnitude < 0.0001f) return;
            for (int i = 0; i < 6; i++)
            {
                Vector3 s = Gizmo.HandleScreen(cam,b.center,b.extents,_gizmoSpace,i);
                if (s.z <= 0.02f) continue;
                float px = Mathf.Clamp(Screen.height*.008f,8f,13f);
                Color col = (i / 2) == 0 ? AxisCol(0.95f, 0.35f, 0.40f, _scaleHandle == i)
                          : (i / 2) == 1 ? AxisCol(0.45f, 0.90f, 0.50f, _scaleHandle == i)
                                         : AxisCol(0.45f, 0.60f, 0.98f, _scaleHandle == i);
                Fill(new Rect(s.x - px, Screen.height - s.y - px, px * 2f, px * 2f), col);
            }
        }

        private static void DrawSelectionBoxes()
        {
            if (!SceneSelection.HasAny || Event.current.type != EventType.Repaint) return;
            Camera cam = ModEntry.GetMainCamera();
            if (cam == null) return;
            Color selected = new Color(0.25f, 0.85f, 0.95f, 0.95f);
            Color negative = new Color(1f, 0.35f, 0.24f, 0.95f);
            if(SceneSelection.Count>12){
                if(SceneSelection.TryCentroid(out _,out _,out var group))DrawAabb(cam,group,selected);
                return;
            }
            foreach (string uid in SceneSelection.Uids)
            {
                if (SceneSelection.TryWorldBoundsOf(uid, out var bounds))
                    DrawAabb(cam, bounds, SceneSolidTool.IsNegative(uid) ? negative : selected);
            }
        }

        private static readonly int[] BoxEdges={0,1,1,2,2,3,3,0,4,5,5,6,6,7,7,4,0,4,1,5,2,6,3,7};
        private static readonly Vector3[] BoxCorners=new Vector3[8];
        private static void DrawAabb(Camera cam, Bounds b, Color col)
        {
            Vector3 min=b.min,max=b.max;
            var e=BoxEdges;
            var p=BoxCorners;
            for(int i=0;i<8;i++)
                p[i]=cam.WorldToScreenPoint(new Vector3((i&3) is 1 or 2?max.x:min.x,i<4?min.y:max.y,(i&2)==0?min.z:max.z));
            for (int i = 0; i < e.Length; i += 2)
            {
                Vector3 a = p[e[i]];
                Vector3 c = p[e[i+1]];
                if (a.z <= 0.02f || c.z <= 0.02f) continue;
                DrawLine(new Vector2(a.x, Screen.height - a.y), new Vector2(c.x, Screen.height - c.y), col, 2f);
            }
        }

        /// <summary>Dibuja el anillo 3D de un eje: círculo del mundo (radio _gizWorldRadius) proyectado a GUI.</summary>
        private static void DrawRing3D(Camera cam, Vector3 axis, Color col)
        {
            Gizmo.RingBasis(axis, out var u, out var v);
            float width = col.a == 1f ? Gizmo.ActiveStroke : Gizmo.Stroke;
            Vector3 first = Gizmo.RingPoint(cam, _gizWorldCenter, u, v, _gizWorldRadius, 0), prev = first;
            for (int i = 1; i <= Gizmo.RingSegments; i++)
            {
                var next = i == Gizmo.RingSegments ? first : Gizmo.RingPoint(cam, _gizWorldCenter, u, v, _gizWorldRadius, i);
                if (Gizmo.Visible(prev) && Gizmo.Visible(next))
                    DrawLine(Gizmo.GuiPoint(prev), Gizmo.GuiPoint(next), col, width);
                prev = next;
            }
        }

        /// <summary>Dibuja la flecha 3D de un eje del mundo (centro → centro+eje*radio) proyectada a GUI, con punta.</summary>
        private static void DrawArrow3D(Camera cam, Vector3 axis, Color col)
        {
            if (!Gizmo.ProjectArrow(cam, _gizWorldCenter, axis, _gizWorldRadius, out var start, out var end)) return;
            Vector2 a = Gizmo.GuiPoint(start), b = Gizmo.GuiPoint(end);
            Gizmo.ArrowHead(a, b, out var headA, out var headB);
            float width = col.a == 1f ? Gizmo.ActiveStroke : Gizmo.Stroke;
            DrawLine(a, b, col, width);
            DrawLine(b, headA, col, width);
            DrawLine(b, headB, col, width);
        }

        private static void DrawLine(Vector2 a, Vector2 b, Color color, float width)
        {
            var box=CustomSlimes.RanchScreen.BuildOverlay.DockBounds;
            var delta=b-a;
            float lo=0,hi=1;
            bool Axis(float origin,float move,float min,float max){
                if(Mathf.Abs(move)<.0001f)return origin>=min&&origin<=max;
                float x=(min-origin)/move,y=(max-origin)/move;
                lo=Mathf.Max(lo,Mathf.Min(x,y));hi=Mathf.Min(hi,Mathf.Max(x,y));return lo<hi;
            }
            if(box.width==0||!Axis(a.x,delta.x,box.xMin,box.xMax)||!Axis(a.y,delta.y,box.yMin,box.yMax)){
                RawLine(a,b,color,width);return;
            }
            if(lo>0)RawLine(a,a+delta*lo,color,width);
            if(hi<1)RawLine(a+delta*hi,b,color,width);
        }
        private static void RawLine(Vector2 a, Vector2 b, Color color, float width)
        {
            Matrix4x4 m = GUI.matrix;
            Vector2 d = b - a;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(ang, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2f, d.magnitude, width), _tex);
            GUI.matrix = m;
            GUI.color = Color.white;
        }

        private static void Fill(Rect r, Color c) { if(CustomSlimes.RanchScreen.BuildOverlay.DockBounds.Overlaps(r))return; Color p = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = p; }

        private static void EnsureStyles()
        {
            if (_styles) return; _styles = true;
            _hint = new GUIStyle { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _hint.normal.textColor = new Color(0.98f, 0.94f, 0.86f);
            _hintSmall = new GUIStyle { fontSize = 11, alignment = TextAnchor.MiddleLeft };
            _hintSmall.normal.textColor = new Color(0.78f, 0.80f, 0.88f);
        }

        // ── zona/categoría activas para el catálogo de la GUI (override manual del jugador) ──
        private static string _activeZone;       // null = automático (zona más poblada)
        private static string _activeCategory;   // null = todas las categorías

        public static string GetActiveZone()
        {
            var zones = SceneModelLibrary.GetZones();
            if (!string.IsNullOrEmpty(_activeZone) && zones.Contains(_activeZone)) return _activeZone;
            string best = SceneModelLibrary.DefaultZone();
            if (!string.IsNullOrEmpty(best)) return best;
            return zones.Count > 0 ? zones[0] : "";   // nunca null (rompía GetCategories con SortedDictionary)
        }

        public static void SetZone(string zone) { _activeZone = zone; _activeCategory = null; }

        public static string GetActiveCategory() => _activeCategory;
        public static void SetActiveCategory(string cat) { _activeCategory = cat; }

        /// <summary>Free cam (vuelo estilo Unturned): delega al noclip probado del editor de gadgets.</summary>
        public static void ToggleFreeCam()
        {
            if (!_toolOpen) return;
            if (GadgetEditor.ExternalFreeCamOwned)
            {
                GadgetEditor.EndExternalFreeCam();
                SetCursorUnlocked(true);
                return;
            }

            GadgetEditor.BeginExternalFreeCam();
            if (GadgetEditor.FreeCamActive) SetCursorUnlocked(true);
            else GadgetEditor.EndExternalFreeCam();
        }

        public static bool IsFreeCamActive => GadgetEditor.ExternalFreeCamOwned && GadgetEditor.FreeCamActive;
    }
}
