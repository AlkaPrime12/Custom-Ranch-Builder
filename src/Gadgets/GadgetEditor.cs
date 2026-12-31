using System;
using UnityEngine;
using HarmonyLib;
using Il2CppGadget = Il2CppMonomiPark.SlimeRancher.World.Gadget;
using Il2CppSRChar = Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCharacterController;
using Gizmo = SlimeCorralSpawn.Placement.GizmoDragProjection;

namespace SlimeCorralSpawn.Gadgets
{
    internal static class GadgetEditor
    {
        private static GameObject _editing;
        private static GameObject _hovered;
        private static int _mode;
        private static float _height;

        private static int _dragAxis = -1;
        private static Gizmo.Session _gizmoSession;
        private static Vector2 _dragPointer;
        private static bool _dragFromPad;
        private static bool _editAiming;
        private static bool _editRmbLooking;
        private static float _editRmbStarted;
        private static Vector2 _editRmbPosition;
        private static Vector3 _savedPos;
        private static Quaternion _savedRot;
        private static Vector3 _savedScale;
        private static Vector3 _baselinePos;
        private static bool _firstMove;
        private static bool _hideUI;
        // Free cam = NOCLIP del jugador: muevo al JUGADOR (freeze del KCC + transform), la cámara del juego
        // lo sigue sola (no peleamos con Cinemachine). Al salir, teleport a la posición inicial.
        private static bool _freeCam;
        private static GameObject _playerGo;
        private static Il2CppSRChar _charCtrl;
        private static Vector3 _savedPlayerPos;
        private static Quaternion _savedPlayerRot;
        private static Quaternion _savedCameraRot;
        private static float _savedVertical;
        private static Vector3 _savedPlanar;
        private static Vector3 _flyPos;
        private static float _flyYaw, _flyPitch;
        private static bool _airMode;
        /// <summary>Único gadget candidato: el más cercano al jugador (prompt y R).</summary>
        private static GameObject _hoverAlways;
        private static readonly Collider[] _nearBuf = new Collider[64];
        private const float NearGadgetRange = 8f;

        private const float ScaleSpeed = 0.6f;
        private const float HeightSpeed = 4f;
        private const float FreeCamSpeed = 11f;
        private const float AirPlaceDist = 8f;    // si no hay suelo, se coloca a esta distancia frente a la cámara

        private static Texture2D _tex;

        private static GUIStyle _keyStyle;
        private static GUIStyle _hintStyle;
        private static GUIStyle _labelStyle;
        private static bool _stylesReady;

        private static Color Pink => new Color(0.94f, 0.36f, 0.52f);
        private static Color Beige => new Color(0.96f, 0.92f, 0.82f);
        private static Color DarkBg => new Color(0.10f, 0.10f, 0.14f, 0.88f);

        /// <summary>Cache de Camera.main (el menú artefacto del juego cambia el tag MainCamera).</summary>
        private static Camera GetMainCam()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            return _mainCam;
        }
        private static Camera _mainCam;
        private static int _hoverFrame;

        internal static bool IsEditing => _editing != null;
        internal static bool CursorUnlocked => IsEditing && !_editAiming;
        internal static bool FreeCamActive => _freeCam;

        private const string PrefShowNearPrompt = "scs_gadget_near_prompt";
        private static int _showNearPrompt = -1;
        private static float _hoverPromptSince;
        /// <summary>Cartel [R] solo sobre el gadget más cercano. R sigue editando; E lo muestra si está apagado.</summary>
        internal static bool ShowNearGadgetPrompt
        {
            get { if (_showNearPrompt < 0) { try { _showNearPrompt = PlayerPrefs.GetInt(PrefShowNearPrompt, 1); } catch { _showNearPrompt = 1; } } return _showNearPrompt != 0; }
            set { _showNearPrompt = value ? 1 : 0; try { PlayerPrefs.SetInt(PrefShowNearPrompt, _showNearPrompt); PlayerPrefs.Save(); } catch { } }
        }

        internal static void Update()
        {
            try
            {
                try { if (Time.timeScale == 0f && !_freeCam) return; } catch { }
                if (!Placement.RealPlotFactory.ContextReady()) { ForceStopAll(); return; }

                // Shift+Escape: limpieza de emergencia.
                if (InputHelper.GetKey(KeyCode.LeftShift) && InputHelper.GetKeyDown(KeyCode.Escape)) { ForceStopAll(); return; }

                // R y el cursor no pueden pertenecer a la vez a un gadget y al editor de escena.
                if (SceneBuilder.SceneBuilderTool.IsActive || PaintTool.Active || CustomSlimes.RanchNavigation.Active)
                {
                    if (_editing != null) StopEdit();
                    _hovered = null;
                    return;
                }

                // Un solo candidato cada 3 frames: el gadget más cercano al jugador, no todos ni el de la mira.
                if (++_hoverFrame >= 3)
                {
                    _hoverFrame = 0;
                    _hoverAlways = _freeCam ? null : FindNearestGadget();
                }

                // Hide UI toggle ([Tab])
                if (InputHelper.GetKeyDown(KeyCode.Tab)) _hideUI = !_hideUI;

                if (UI.PlotsMenuUI.IsVisible || Spawners.SpawnerMenuUI.IsOpen || GadgetPlacementHelper.IsPlacingGadget())
                {
                    if (_editing != null) StopEdit();
                    if (_freeCam && !ExternalFreeCamOwned) ExitFreeCam();
                    if (!UI.PlotsMenuUI.IsVisible && GadgetPlacementHelper.IsPlacingGadget())
                        GadgetPlacementHelper.OnPlacementEnded();
                    return;
                }

                if (_editing == null && _hoverAlways != null && InputHelper.GetKeyDown(KeyCode.R))
                {
                    EnterEdit(_hoverAlways);
                    if (_editing != null) return;
                }

                // Toggle modo aire/ground ([H])
                if (InputHelper.GetKeyDown(KeyCode.H)) _airMode = !_airMode;

                // === EDICIÓN DE GADGET ===
                if (_editing == null)
                {
                    _hovered = _hoverAlways;
                    return;
                }

                Transform t;
                try { t = _editing.transform; } catch { StopEdit(); return; }
                if (t == null) { StopEdit(); return; }

                if (InputHelper.GetKeyDown(KeyCode.Escape)) { StopEdit(); return; }
                if (HandleEditCamera()) return;
                if (ModKeybinds.IsDown(ModAction.ConfirmEdit)) { StopEdit(); return; }
                if (InputHelper.GetKeyDown(KeyCode.Alpha1)) SetEditMode(0);
                if (InputHelper.GetKeyDown(KeyCode.Alpha2)) SetEditMode(1);
                if (InputHelper.GetKeyDown(KeyCode.Alpha3)) SetEditMode(2);
                if (InputHelper.GetKeyDown(KeyCode.R) || GamepadHelper.Down(GamepadHelper.Btn.Select))
                {
                    _editAiming = !_editAiming;
                    _dragAxis = -1;
                }
                if (InputHelper.GetKeyDown(KeyCode.F))
                {
                    ToggleFreeCam();
                    _editAiming = _freeCam || _mode == 2;
                    _dragAxis = -1;
                }
                ApplyEditInput();
                if (!Application.isFocused) { _dragAxis = -1; return; }
                if (_freeCam) FreeCamMove(_editAiming);

                float dt = Time.deltaTime;

                if (_mode == 0)
                {
                    if (_firstMove) _firstMove = false;
                    else MoveGadget(t, dt);
                }
                else if (_mode == 1)
                {
                    HandleGizmoDrag(t);
                }
                else // mode 2 = freehand (colocación libre con mira)
                {
                    if (_firstMove) _firstMove = false;
                    else FreehandMoveGadget(t, dt);
                }

                if (InputHelper.GetKey(KeyCode.KeypadPlus) || InputHelper.GetKey(KeyCode.Equals))
                    t.localScale *= (1f + ScaleSpeed * dt);
                if (InputHelper.GetKey(KeyCode.KeypadMinus) || InputHelper.GetKey(KeyCode.Minus))
                    t.localScale *= Mathf.Max(0.05f, 1f - ScaleSpeed * dt);
                if (InputHelper.GetKeyDown(KeyCode.Home))
                    t.localScale = _savedScale;

                // CLAVE persistencia: el juego guarda el gadget desde su MODELO, no desde el transform suelto.
                // Sincronizamos el modelo con la nueva pose para que el move/rotación QUEDEN guardados.
                SyncGadgetModel(t);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GadgetEditor.Update", ex); }
        }

        // ---- Entrada/Salida ----

        private static void EnterEdit(GameObject go)
        {
            _editRmbLooking = false;
            if (_freeCam) ExitFreeCam();
            if (go == null) { StopEdit(); return; }
            var tr = go.transform;
            if (tr == null) { StopEdit(); return; }
            _savedPos = tr.position;
            _savedRot = tr.rotation;
            _savedScale = tr.localScale;
            _baselinePos = tr.position;
            _firstMove = true;
            _height = 0f;
            _editing = go;
            SetEditMode(0);
            ApplyEditInput();
        }

        private static void StopEdit()
        {
            _editRmbLooking = false;
            if (_editing == null && !_freeCam) return;
            _editing = null;
            _hovered = null;
            SetEditMode(0);
            _height = 0f;
            if (_freeCam) ExitFreeCam();
            UI.GameInputBlock.Want("gadgetEditor", false);
            UI.CursorGuard.WantLock("GadgetEditor", false);
            if (!SceneBuilder.SceneBuilderTool.IsActive && !UI.PlotsMenuUI.IsVisible && !Spawners.SpawnerMenuUI.IsOpen)
                UI.CursorGuard.Lock();
        }

        /// <summary>Sale de edición restaurando el gadget a su posición original (cancelar).</summary>
        private static void CancelEdit()
        {
            if (_editing == null) return;
            try
            {
                var tr = _editing.transform;
                if (tr != null)
                {
                    tr.position = _savedPos;
                    tr.rotation = _savedRot;
                    tr.localScale = _savedScale;
                }
            }
            catch { }
            StopEdit();
        }

        private static void SetEditMode(int mode)
        {
            _mode = mode;
            _dragAxis = -1;
            _editAiming = mode == 2;
        }

        private static void ApplyEditInput()
        {
            bool focused = Application.isFocused;
            bool aim = _editAiming || _editRmbLooking;
            UI.GameInputBlock.Want("gadgetEditor", true, focused && aim && !_freeCam, allowMove: focused && !_freeCam);
            UI.CursorGuard.WantLock("GadgetEditor", focused && aim);
            if (focused) UI.CursorGuard.Set(!aim);
        }

        private static bool HandleEditCamera()
        {
            if (InputHelper.GetMouseButtonDown(1))
            {
                _editRmbStarted = Time.unscaledTime;
                _editRmbPosition = InputHelper.GetMousePosition();
                _editRmbLooking = false;
            }
            if (InputHelper.GetMouseButton(1) &&
                (Time.unscaledTime - _editRmbStarted >= .16f ||
                 (InputHelper.GetMousePosition() - _editRmbPosition).sqrMagnitude > 36f))
            {
                _editRmbLooking = true;
                _dragAxis = -1;
                _gizmoSession.Clear();
                ApplyEditInput();
                return true;
            }
            if (!InputHelper.GetMouseButtonUp(1)) return false;
            bool looking = _editRmbLooking;
            _editRmbLooking = false;
            if (!looking) { CancelEdit(); return true; }
            ApplyEditInput();
            return false;
        }

        /// <summary>Sale de la camara libre dejando al jugador donde esta volando.</summary>
        /// <remarks>
        /// ★ EL REPORTE DE LOS "BACKROOMS" ★
        ///
        /// Antes esto descongelaba al jugador y ya. Volando se atraviesan paredes, asi que si en ese
        /// momento estabas dentro de un acantilado o bajo el terreno, quedabas encerrado en la geometria
        /// sin forma de salir — la partida, perdida.
        ///
        /// Ahora se comprueba primero que el sitio sea habitable, y si no lo es se busca uno que lo sea.
        /// El ultimo recurso es el punto desde el que despegaste: estabas parado ahi, asi que se puede
        /// estar de pie ahi.
        /// </remarks>
        internal static void ExitFreeCamKeepPosition()
        {
            _freeCam = false;

            if (_charCtrl != null)
            {
                try
                {
                    Vector3 donde = _charCtrl.Position;
                    Vector3 seguro = PlayerSafety.SafeLanding(donde, _savedPlayerPos);

                    if ((seguro - donde).sqrMagnitude > 0.0001f)
                    {
                        try { _charCtrl.StopAbilitiesForTeleport(); } catch { }
                        _charCtrl.Position = seguro;

                        var tr = _charCtrl.CachedTransform;
                        if (tr != null) tr.position = seguro;
                    }
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("GadgetEditor.SafeLanding", ex); }

                RestoreLook();
                try { _charCtrl.SetFreeze(false); } catch { }
            }

            _charCtrl = null;
            _playerGo = null;
        }

        internal static void ToggleFreeCam()
        {
            if (_freeCam) ExitFreeCam();
            else EnterFreeCam();
        }

        // ── Free cam manejado desde AFUERA (Scene Tool) ──
        // El Scene Tool enciende el vuelo a pedido y decide cuándo recibe input.
        internal static bool ExternalFreeCamOwned;

        internal static void FocusMapNode(Vector3 at){
            if(!ExternalFreeCamOwned || !_freeCam)return;
            _flyPos=at;_flyPitch=38;
        }
        internal static void BeginExternalFreeCam()
        {
            if (_editing != null) StopEdit();
            if (!_freeCam) EnterFreeCam();
            ExternalFreeCamOwned = _freeCam;
        }

        internal static void EndExternalFreeCam()
        {
            if (!ExternalFreeCamOwned) return;
            ExternalFreeCamOwned = false;
            if (_freeCam) ExitFreeCam();   // teleporta de regreso a la pose previa a entrar
        }

        /// <summary>Con el cursor libre, el vuelo mantiene pose y posición sin consumir el puntero.</summary>
        internal static bool ExternalFreeCamTick(bool aiming)
        {
            if (!_freeCam || _charCtrl == null) { EndExternalFreeCam(); return false; }
            FreeCamMove(aiming);
            return true;
        }

        private static void EnterFreeCam()
        {
            // NOCLIP DEL JUGADOR: obtener el GameObject del jugador y su KCC (SRCharacterController).
            try { var sc = Il2Cpp.SceneContext.Instance; if (sc != null) _playerGo = sc.Player; }
            catch { _playerGo = null; }

            _charCtrl = null;
            try
            {
                if (_playerGo != null) _charCtrl = _playerGo.GetComponent<Il2CppSRChar>();
                if (_charCtrl == null && _playerGo != null) _charCtrl = _playerGo.GetComponentInChildren<Il2CppSRChar>(true);
            }
            catch { }
            if (_charCtrl == null) { try { _charCtrl = UnityEngine.Object.FindObjectOfType<Il2CppSRChar>(); } catch { } }

            if (_charCtrl == null)
            {
                _playerGo = null;
                ModEntry.Instance?.LoggerInstance.Msg("[FreeCam] No se encontró SRCharacterController; no se activa.");
                return;   // no activar en estado roto
            }

            // Guardar pose inicial para teleportar de regreso al salir.
            try { _savedPlayerPos = _charCtrl.Position; }
            catch { _savedPlayerPos = _playerGo != null ? _playerGo.transform.position : Vector3.zero; }
            try { _savedPlayerRot = _charCtrl.Rotation; } catch { _savedPlayerRot = Quaternion.identity; }
            // La pose del jugador puede no incluir el pitch de la cámara.
            _savedCameraRot = _savedPlayerRot;
            try { var camera = GetMainCam(); if (camera != null) _savedCameraRot = camera.transform.rotation; } catch { }
            var angles = _savedCameraRot.eulerAngles;
            _savedPlanar = Quaternion.Euler(0,angles.y,0)*Vector3.forward;
            _savedVertical = Mathf.DeltaAngle(0,angles.x);
            var look=_charCtrl._cameraController;
            if(look!=null){
                var dir=Vector3.ProjectOnPlane(look._planarDirection,Vector3.up);
                if(dir.sqrMagnitude>.0001f)_savedPlanar=dir.normalized;
                if(float.IsFinite(look._targetVerticalAngle))_savedVertical=look._targetVerticalAngle;
            }
            _flyYaw = angles.y;
            _flyPitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), -89f, 89f);

            // Congelar el KCC: sin gravedad ni movimiento por input → volamos moviendo Position nosotros.
            try { _charCtrl.SetFreeze(true); } catch { }

            _flyPos = _savedPlayerPos;
            _freeCam = true;
        }

        /// <summary>Llamado cuando el juego se pausa (menú Escape). Sale de freecam si está activa.</summary>
        internal static void OnGamePaused()
        {
            _dragAxis = -1;
            if (Time.timeScale == 0f && SceneBuilder.SceneBuilderTool.IsActive)
                SceneBuilder.SceneBuilderTool.SuspendInput();
            if (ExternalFreeCamOwned) EndExternalFreeCam();
            else if (_freeCam) ExitFreeCam();
        }

        internal static bool IsFreeCamActive() => _freeCam;

        /// <summary>
        /// ELIMINADA a propósito. Antes esto hacía dos cosas brutales para "cerrar el menú de pausa":
        ///   1) <c>Time.timeScale = 1f</c> — DES-PAUSABA el juego a la fuerza. Pero en SR2 las tiendas (santuario,
        ///      dron cuántico…) también pausan: al des-pausarlas por debajo, su interfaz quedaba abierta con el
        ///      juego corriendo y su estado interno roto.
        ///   2) Buscaba cualquier Canvas con "Pause" en el nombre y lo desactivaba — apagar la UI del juego a mano.
        /// Resultado reportado: click derecho dentro de CUALQUIER menú lo rompía, y después Escape abría la pausa
        /// en vez de cerrar lo que había, sin forma de salir salvo con Espacio.
        ///
        /// El mod NO tiene por qué cerrar menús del juego. Al salir del free cam basta con salir del free cam;
        /// de su propio menú se encarga el juego, como sin el mod.
        /// </summary>
        internal static void TryClosePauseMenu()
        {
            // Intencionalmente vacío. No tocar el timeScale ni los Canvas del juego.
        }

        private static void ExitFreeCam()
        {
            _freeCam = false;
            if (_charCtrl != null)
            {
                try { _charCtrl.StopAbilitiesForTeleport(); } catch { }
                try { _charCtrl.Position = _savedPlayerPos; } catch { }
                try { var tr = _charCtrl.CachedTransform; if (tr != null) tr.position = _savedPlayerPos; } catch { }
                RestoreLook();
                try { _charCtrl.SetFreeze(false); } catch { }
            }
            _charCtrl = null;
            _playerGo = null;
        }

        /// <summary>Escribe la posición de vuelo tanto en el KCC (Position) como en el transform, para ganar la
        /// "carrera" contra el motor congelado (que puede re-imponer su posición). Se llama en Update y LateUpdate.</summary>
        private static void ApplyFlyPos()
        {
            if (_charCtrl == null) return;
            try { _charCtrl.Position = _flyPos; } catch { }
            try { var tr = _charCtrl.CachedTransform; if (tr != null) tr.position = _flyPos; } catch { }
        }

        // ---- Modo Mover ----

        /// <summary>Sincroniza el GadgetModel (lo que el juego SERIALIZA al guardar) con el transform editado,
        /// para que la posición/rotación nuevas persistan al recargar. Sin esto, el juego restaura el gadget en
        /// su posición ORIGINAL (la del modelo, que no se actualiza al mover solo el transform).</summary>
        private static void SyncGadgetModel(Transform t)
        {
            if (_editing == null || t == null) return;
            try
            {
                var g = _editing.GetComponent<Il2CppGadget>();
                if (g == null) return;
                var model = g.GetModel();
                if (model == null) return;
                try { model.SetTransform(t); } catch { }
                try { model.lastPosition = t.position; } catch { }
                try { model.eulerRotation = t.eulerAngles; } catch { }
                // Escala: la mayoría de modelos no tienen campo scale propio; SetTransform lo maneja si puede
            }
            catch { }
        }

        // ---- Modo Mover ----

        /// <summary>Mueve el gadget: flechas del teclado + arrastre de flechitas 3D.</summary>
        private static void MoveGadget(Transform t, float dt)
        {
            try
            {
                Vector3 move = Vector3.zero;
                if (InputHelper.GetKey(KeyCode.UpArrow))    move += Vector3.forward;
                if (InputHelper.GetKey(KeyCode.DownArrow))  move -= Vector3.forward;
                if (InputHelper.GetKey(KeyCode.RightArrow)) move += Vector3.right;
                if (InputHelper.GetKey(KeyCode.LeftArrow))  move -= Vector3.right;
                if (InputHelper.GetKey(KeyCode.E)) move.y += 1f;
                if (InputHelper.GetKey(KeyCode.Q)) move.y -= 1f;
                if (InputHelper.GetKey(KeyCode.PageUp))   move.y += 1f;
                if (InputHelper.GetKey(KeyCode.PageDown)) move.y -= 1f;

                if (move.sqrMagnitude > 0.001f)
                    _baselinePos += move.normalized * HeightSpeed * dt;

                t.position = _baselinePos;

                HandleArrowDrag(t);
            }
            catch { }
        }

        /// <summary>Modo colocación libre (freehand): el gadget sigue el rayo de la cámara como antes.</summary>
        private static void FreehandMoveGadget(Transform t, float dt)
        {
            try
            {
                var cam = GetMainCam();
                if (cam == null) return;
                Vector2 pointer = _editAiming ? new Vector2(Screen.width / 2f, Screen.height / 2f) : InputHelper.GetMousePosition();
                var ray = cam.ScreenPointToRay(new Vector3(pointer.x, pointer.y, 0f));

                if (InputHelper.GetKey(KeyCode.UpArrow)) _height += HeightSpeed * dt;
                if (InputHelper.GetKey(KeyCode.DownArrow)) _height -= HeightSpeed * dt;

                Vector3 basePos;
                RaycastHit hit;
                bool hitGround = Physics.Raycast(ray, out hit, 20f, ~0, QueryTriggerInteraction.Ignore);
                bool self = false;
                if (hitGround) { try { self = hit.collider != null && hit.collider.transform.IsChildOf(t); } catch { } }

                if (_airMode)
                    basePos = ray.origin + ray.direction * AirPlaceDist;
                else if (hitGround && !self)
                    basePos = hit.point;
                else if (hitGround && self)
                    basePos = t.position;
                else
                    basePos = ray.origin + ray.direction * AirPlaceDist;

                _baselinePos = basePos;
                _baselinePos.y += _height;
                t.position = _baselinePos;
            }
            catch { }
        }

        private static void HandleArrowDrag(Transform t)
        {
            float delta = UpdateGizmoDrag(t, false);
            if (_dragAxis < 0 || delta == 0f) return;
            // Session.Axis ya está en mundo (Local del objeto al Begin).
            _baselinePos += _gizmoSession.Axis * delta;
            t.position = _baselinePos;
        }

        // ---- Gizmo Rotación ----

        private static void HandleGizmoDrag(Transform t)
        {
            float delta = UpdateGizmoDrag(t, true);
            if (_dragAxis >= 0 && delta != 0f)
                t.Rotate(_gizmoSession.Axis, delta, Space.World);
        }

        private static float UpdateGizmoDrag(Transform t, bool rotate)
        {
            if (_editAiming) return 0f;
            var cam = GetMainCam();
            if (_dragAxis >= 0)
            {
                bool held = _dragFromPad ? GamepadHelper.Held(GamepadHelper.Btn.South) : InputHelper.GetMouseButton(0);
                if (!held) { _dragAxis = -1; _gizmoSession.Clear(); return 0f; }
                Vector2 next = _dragFromPad ? UI.VirtualCursor.Position : InputHelper.GetMousePosition();
                float delta = _gizmoSession.Tick(cam, next);
                _dragPointer = next;
                return delta;
            }

            bool padClick = UI.VirtualCursor.Active && GamepadHelper.Down(GamepadHelper.Btn.South);
            if (!padClick && (!InputHelper.GetMouseButtonDown(0) ||
                (UI.VirtualCursor.Active && GamepadHelper.Held(GamepadHelper.Btn.South)))) return 0f;
            _dragFromPad = padClick;
            _dragPointer = padClick ? UI.VirtualCursor.Position : InputHelper.GetMousePosition();
            Quaternion space = t.rotation; // Local como el editor
            _dragAxis = Gizmo.PickAxis(cam, t.position, GizmoRadius(t) * (rotate ? 1f : 2f),
                _dragPointer, rotate, space);
            if (_dragAxis < 0) { _gizmoSession.Clear(); return 0f; }
            Vector3 axis = space * Gizmo.Axis(_dragAxis);
            _gizmoSession = rotate
                ? Gizmo.BeginRotate(cam, t.position, axis, _dragPointer)
                : Gizmo.BeginMove(cam, t.position, axis, _dragPointer);
            return 0f;
        }

        // ---- FreeCam = NOCLIP del jugador (volar) ----

        private static void FreeCamMove(bool aiming)
        {
            if (_charCtrl == null) { ExitFreeCam(); return; }
            if (!aiming || !Application.isFocused || CustomSlimes.RanchNavigation.Active) return;

            Vector2 mouse = aiming ? InputHelper.GetMouseDelta() : Vector2.zero;
            Vector2 stick = aiming ? GamepadHelper.RightStick : Vector2.zero;
            _flyYaw += mouse.x * 0.25f + stick.x * 135f * Time.deltaTime;
            _flyPitch -= mouse.y * 0.25f + stick.y * 135f * Time.deltaTime;
            _flyPitch = Mathf.Clamp(_flyPitch, -89f, 89f);
            ApplyFlyRotation();

            // Dirección de vuelo relativa a la cámara del juego (que sigue al jugador rotado).
            var horizontal=Quaternion.Euler(0,_flyYaw,0);
            var fwd=Quaternion.Euler(_flyPitch,_flyYaw,0)*Vector3.forward;
            var right=horizontal*Vector3.right;

            Vector3 move = Vector3.zero;
            if (InputHelper.GetKey(KeyCode.W)) move += fwd;
            if (InputHelper.GetKey(KeyCode.S)) move -= fwd;
            if (InputHelper.GetKey(KeyCode.A)) move -= right;     // izquierda
            if (InputHelper.GetKey(KeyCode.D)) move += right;     // derecha
            if (InputHelper.GetKey(KeyCode.Space)) move += Vector3.up;
            Vector2 travel = GamepadHelper.LeftStick;
            move += right * travel.x + fwd * travel.y +
                Vector3.up * (GamepadHelper.RightTrigger - GamepadHelper.LeftTrigger);

            if (move.sqrMagnitude > 0.0001f)
            {
                float spd = FreeCamSpeed * Time.deltaTime;
                if (InputHelper.GetKey(KeyCode.LeftShift)) spd *= 3f;   // turbo
                // Acumulo en MI variable (no re-leo el getter: el motor congelado podía devolver la pos vieja
                // = "no se movía"). Escribo la pos cada Update y la RE-IMPONGO en LateUpdate (gana el render).
                _flyPos += Vector3.ClampMagnitude(move, 1f) * spd;
            }

            ApplyFlyPos();
        }

        private static void RestoreLook()
        {
            try{
                var body=Quaternion.Euler(0,_savedPlayerRot.eulerAngles.y,0);
                _charCtrl.Rotation=body;
                if(_charCtrl.CachedTransform!=null)_charCtrl.CachedTransform.rotation=body;
                var look=_charCtrl._cameraController;
                if(look==null)return;
                look.SetRotation(Quaternion.LookRotation(_savedPlanar,Vector3.up));
                look._planarDirection=_savedPlanar;
                look._targetVerticalAngle=_savedVertical;
                var e=_savedCameraRot.eulerAngles;
                if(look.Transform!=null)look.Transform.rotation=Quaternion.Euler(e.x,e.y,0);
            }catch(Exception ex){ModEntry.LogErrorOnce("FreeCam.Restore",ex);}
        }

        private static void ApplyFlyRotation()
        {
            _flyYaw=Mathf.Repeat(_flyYaw,360f);
            var body=Quaternion.Euler(0,_flyYaw,0);
            try {
                _charCtrl.Rotation=body;
                var look=_charCtrl._cameraController;
                if(look==null)return;
                look._planarDirection=body*Vector3.forward;
                look._targetVerticalAngle=_flyPitch;
                if(look.Transform!=null)look.Transform.rotation=Quaternion.Euler(_flyPitch,_flyYaw,0);
            }catch(Exception ex){ModEntry.LogErrorOnce("FreeCam.Look",ex);}
        }

        /// <summary>Re-imponer la pos de vuelo + freeze DESPUÉS del LateUpdate del juego (corre después → gana
        /// la carrera por el frame que se renderiza; si no, el motor congelado pisaba nuestra posición).</summary>
        internal static void OnLateUpdateStatic()
        {
            if (!_freeCam) return;
            if (_charCtrl == null) { _freeCam = false; return; }
            try { _charCtrl.SetFreeze(true); } catch { }
            ApplyFlyRotation();
            ApplyFlyPos();
        }

        private static GameObject FindNearestGadget()
        {
            Vector3 origin = Vector3.zero;
            bool haveOrigin = false;
            try
            {
                var sc = Il2Cpp.SceneContext.Instance;
                if (sc != null && sc.Player != null)
                {
                    origin = sc.Player.transform.position;
                    haveOrigin = true;
                }
            }
            catch { }
            if (!haveOrigin)
            {
                var cam = GetMainCam();
                if (cam == null) return null;
                origin = cam.transform.position;
            }

            int n = 0;
            try
            {
                n = Physics.OverlapSphereNonAlloc(origin, NearGadgetRange, _nearBuf, ~0, QueryTriggerInteraction.Collide);
            }
            catch { return null; }

            GameObject best = null;
            float bestD = NearGadgetRange * NearGadgetRange;
            for (int i = 0; i < n; i++)
            {
                var col = _nearBuf[i];
                if (col == null) continue;
                Il2CppGadget g = null;
                try { g = col.GetComponentInParent<Il2CppGadget>(); } catch { }
                if (g == null) continue;
                GameObject go = null;
                try { go = g.gameObject; } catch { }
                if (go == null || go == _editing) continue;

                float d = bestD;
                try { d = (go.transform.position - origin).sqrMagnitude; }
                catch { continue; }
                try
                {
                    float cd = (col.ClosestPoint(origin) - origin).sqrMagnitude;
                    if (cd < d) d = cd;
                }
                catch { }
                if (d < bestD) { bestD = d; best = go; }
            }

            if (best == null) return null;
            // Histéresis: no saltar de cartel si el actual sigue cerca y el nuevo no gana por ~0.75 m.
            if (_hoverAlways != null && _hoverAlways != best)
            {
                try
                {
                    if (_hoverAlways)
                    {
                        float keep = (_hoverAlways.transform.position - origin).sqrMagnitude;
                        if (keep <= NearGadgetRange * NearGadgetRange && keep < bestD + 0.56f)
                            return _hoverAlways;
                    }
                }
                catch { }
            }
            return best;
        }

        /// <summary>Fuerza limpieza total del editor (Shift+Escape).</summary>
        private static void ForceStopAll()
        {
            if (ExternalFreeCamOwned) EndExternalFreeCam();
            else if (_freeCam) ExitFreeCam();
            UI.GameInputBlock.Want("gadgetEditor", false);
            UI.CursorGuard.WantLock("GadgetEditor", false);
            _editing = null;
            _hovered = null;
            _freeCam = false;
            _charCtrl = null;
            _playerGo = null;
            SetEditMode(0);
            _height = 0f;
            _airMode = false;
            _mainCam = null;
            UI.CursorGuard.Free();
        }

        // ---- Styles ----

        private static void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _keyStyle = new GUIStyle { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _keyStyle.normal.textColor = new Color(0.15f, 0.15f, 0.2f);

            _hintStyle = new GUIStyle { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _hintStyle.normal.textColor = Beige;

            _labelStyle = new GUIStyle { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _labelStyle.normal.textColor = new Color(0.85f, 0.80f, 0.70f);
        }

        // ---- HUD ----

        internal static void DrawHud()
        {
            try { if (Time.timeScale == 0f && !_freeCam) return; } catch { }
            if (SceneBuilder.SceneBuilderTool.IsActive || UI.PlotsMenuUI.IsVisible || Spawners.SpawnerMenuUI.IsOpen) return;
            EnsureStyles();
            try
            {
                float cx = Screen.width / 2f;
                if (_editing != null)
                {
                    Transform t = null; try { t = _editing.transform; } catch { }
                    if (t != null && Event.current.type == EventType.Repaint) DrawGizmo(t);
                    if (_editAiming) DrawReticle(cx, Screen.height / 2f);

                    if (!_hideUI)
                    {
                        // ★ EL MISMO CARTEL QUE LAS PARCELAS ★
                        // Editar un gadget y colocar una parcela son la misma clase de tarea — apuntar,
                        // ajustar, confirmar — y hasta ahora se veian como dos mods distintos. Comparten
                        // cartel: el modo a la izquierda como pastilla, las teclas como fichas.
                        string modo = Loc.T(_airMode ? "gadget_air" : "gadget_ground");

                        string nombre;
                        try { nombre = _editing.name ?? Loc.T("gadget_edit"); }
                        catch { nombre = Loc.T("gadget_edit"); }

                        // Los nombres del juego vienen con "(Clone)" pegado: es ruido para el jugador.
                        int clon = nombre.IndexOf("(Clone)", StringComparison.Ordinal);
                        if (clon > 0) nombre = nombre.Substring(0, clon);

                        string sub = _mode == 0 ? Loc.T("gadget_move_hint")
                                   : _mode == 1 ? Loc.T("gadget_rotate_hint")
                                                : Loc.T("gadget_freehand_hint");

                        if (_freeCam) sub = Loc.T("gadget_freecam_on") + "   ·   " + sub;

                        var controles = new[]
                        {
                            new Placement.PlacementHud.Control("1 / 2 / 3", Loc.T("gadget_modes")),
                            new Placement.PlacementHud.Control("H", modo),
                            new Placement.PlacementHud.Control("F", Loc.T("gadget_freecam_key")),
                            new Placement.PlacementHud.Control(GamepadHelper.Available ? "R / View" : "R", Loc.T("st_cursor_free")),
                            new Placement.PlacementHud.Control(Loc.T("key_esc"), Loc.T("act_cancel")),
                        };

                        // El estado es "modo aire / modo suelo", no valido/invalido: aca no hay nada que
                        // pueda no caber, y una pastilla roja donde nada esta mal solo asusta.
                        Placement.PlacementHud.Draw(nombre, sub, true, modo, modo, controles);
                    }
                    GUI.color = Color.white;
                    return;
                }
                if (_freeCam)
                {
                    // Si el Scene Tool posee el free cam, NO dibujamos este HUD (el Scene Tool tiene su propia
                    // barra abajo → si no, se superponían dos menús).
                    if (!_hideUI && !ExternalFreeCamOwned)
                    {
                        CustomSlimes.RanchScreen.BuildOverlay.Show(Loc.T("gadget_freecam_hud"));
                    }
                    GUI.color = Color.white;
                    return;
                }
                // Cartel [R]: un solo gadget (el más cercano). Se puede apagar en Opciones; E lo muestra igual.
                var promptTarget = _hovered ?? _hoverAlways;
                bool holdPeek = InputHelper.GetKey(KeyCode.E);
                if (promptTarget == null) _hoverPromptSince = 0f;
                else if (_hoverPromptSince <= 0f) _hoverPromptSince = Time.unscaledTime;
                bool lingerOk = promptTarget != null && (Time.unscaledTime - _hoverPromptSince) >= 0.12f;
                bool showPrompt = !_hideUI && promptTarget != null &&
                    (holdPeek || (ShowNearGadgetPrompt && lingerOk));
                if (showPrompt)
                {
                    Vector3 sp = Vector3.zero;
                    try { sp = GetMainCam().WorldToScreenPoint(promptTarget.transform.position); } catch { }
                    if (sp.z <= 0.15f) { GUI.color = Color.white; return; }
                    CustomSlimes.RanchScreen.BuildOverlay.Prompt("R   "+Loc.T("gadget_edit"));
                }
                GUI.color = Color.white;
            }
            catch { }
        }

        private static void DrawGizmo(Transform t)
        {
            var cam = GetMainCam();
            if (cam == null || _mode == 2) return;
            Vector3 center = t.position;
            float radius = GizmoRadius(t) * (_mode == 0 ? 2f : 1f);
            for (int i = 0; i < 3; i++)
            {
                bool active = _dragAxis == i;
                Color col = i == 0 ? new Color(0.95f, 0.35f, 0.4f) :
                            i == 1 ? new Color(0.45f, 0.90f, 0.50f) : new Color(0.45f, 0.60f, 0.98f);
                col.a = active ? 1f : 0.8f;
                float width = active ? Gizmo.ActiveStroke : Gizmo.Stroke;
                Vector3 axis = t.rotation * Gizmo.Axis(i); // Local
                if (_mode == 0) DrawArrow(cam, center, axis, col, radius, width);
                else DrawCircle(cam, center, axis, col, radius, width);
            }
        }

        private static void DrawArrow(Camera cam, Vector3 center, Vector3 axis, Color col, float len, float width)
        {
            if (!Gizmo.ProjectArrow(cam, center, axis, len, out var from, out var to)) return;
            Vector2 a = Gizmo.GuiPoint(from), b = Gizmo.GuiPoint(to);
            Gizmo.ArrowHead(a, b, out var aHead, out var bHead);
            DrawLine(a, b, col, width);
            DrawLine(b, aHead, col, width);
            DrawLine(b, bHead, col, width);
        }

        /// <summary>Mira para orientar la cámara o posicionar a mano alzada.</summary>
        private static void DrawReticle(float cx, float cy)
        {
            Fill(new Rect(cx - 9f, cy - 1.5f, 18f, 3f), Beige);
            Fill(new Rect(cx - 1.5f, cy - 9f, 3f, 18f), Beige);
            GUI.color = Color.white;
        }

        private static void DrawCircle(Camera cam, Vector3 center, Vector3 axis, Color col, float r, float width)
        {
            Gizmo.RingBasis(axis, out var u, out var v);
            Vector3 first = Gizmo.RingPoint(cam, center, u, v, r, 0), prev = first;
            for (int i = 1; i <= Gizmo.RingSegments; i++)
            {
                var next = i == Gizmo.RingSegments ? first : Gizmo.RingPoint(cam, center, u, v, r, i);
                if (Gizmo.Visible(prev) && Gizmo.Visible(next))
                    DrawLine(Gizmo.GuiPoint(prev), Gizmo.GuiPoint(next), col, width);
                prev = next;
            }
        }

        private static float GizmoRadius(Transform t)
        {
            float r = 1.3f;
            try
            {
                var rend = t.GetComponentInChildren<Renderer>();
                if (rend != null) r = Mathf.Clamp(rend.bounds.extents.magnitude * 1.2f, 0.8f, 6f);
            }
            catch { }
            return r;
        }

        private static void DrawLine(Vector2 a, Vector2 b, Color color, float width)
        {
            if (_tex == null) { _tex = new Texture2D(1, 1); _tex.SetPixel(0, 0, Color.white); _tex.Apply(); }
            Matrix4x4 m = GUI.matrix;
            Vector2 d = b - a;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float len = d.magnitude;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2f, len, width), _tex);
            GUI.matrix = m;
            GUI.color = Color.white;
        }

        private static void Fill(Rect r, Color c) { Color p = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = p; }

        private static void DrawBorder(Rect r, Color c, float w)
        {
            Fill(new Rect(r.x, r.y, r.width, w), c);
            Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            Fill(new Rect(r.x, r.y, w, r.height), c);
            Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }
    }
}
