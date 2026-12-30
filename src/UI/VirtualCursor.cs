using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SlimeCorralSpawn.UI
{
    /// <summary>
    /// Puntero manejado con el stick, para poder usar los menús del mod con mando.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUÉ UN CURSOR VIRTUAL Y NO NAVEGACIÓN POR FOCO ★
    /// </para>
    /// <para>
    /// Lo "correcto" en teoría sería un modelo de foco: resaltar un botón, moverse con la cruceta,
    /// confirmar con A. El problema es que IMGUI no tiene foco. Cada botón del mod es una llamada suelta
    /// que pregunta <c>Rect.Contains(Event.current.mousePosition)</c>, y hay cientos repartidos por miles
    /// de líneas. Construir foco encima obligaría a reescribir toda la GUI, y cada pantalla nueva que se
    /// agregue en el futuro habría que acordarse de sumarla al orden de navegación — o queda inalcanzable
    /// con mando sin que nadie lo note.
    /// </para>
    /// <para>
    /// Mover el puntero REAL resuelve todo de una: cada botón que ya existe, y cada uno que se escriba
    /// después, funciona con mando sin tocar una línea. Es menos elegante y bastante más robusto.
    /// </para>
    /// <para>
    /// <b>Cómo se hace ver.</b> No alcanza con dibujar una flechita: IMGUI lee la posición del mouse del
    /// sistema. Así que se mueve el puntero de verdad con <c>WarpCursorPosition</c>, y el click se
    /// inyecta como un evento de estado del dispositivo mouse. De ese modo el juego y el mod ven un
    /// click normal, indistinguible del de un mouse físico.
    /// </para>
    /// </remarks>
    internal static class VirtualCursor
    {
        /// <summary>Velocidad del puntero, como fracción de la altura de pantalla por segundo.</summary>
        /// <remarks>
        /// Se escala con la pantalla a propósito: a 1080p una velocidad fija se siente bien, pero en la
        /// pantalla chica de una Steam Deck el mismo número cruza el menú de una punta a la otra de un
        /// tirón.
        /// </remarks>
        private const float SpeedFactor = 1.15f;

        /// <summary>Multiplicador del gatillo para movimiento fino.</summary>
        /// <remarks>
        /// Colocar props pide precisión. Mantener el gatillo izquierdo baja la velocidad a un cuarto, que
        /// es la diferencia entre poder alinear una cerca y no poder.
        /// </remarks>
        private const float PrecisionFactor = 0.25f;

        // El multijugador mantiene el mouse físico centrado. El panel y el raycast
        // comparten este punto y consumen el delta una sola vez por cuadro.
        private static int sceneFrame = -1;
        private static Vector2 scenePosition;
        private static bool sceneVisible, sceneStarted;
        internal static bool SceneVisible => sceneVisible && sceneFrame == Time.frameCount && Application.isFocused;
        internal static Vector2 ScenePosition => Active ? _pos : scenePosition;
        internal static void EndScenePointer() { sceneVisible = sceneStarted = false; sceneFrame = -1; }
        internal static bool Paused {
            get { try { return Il2Cpp.GameContext.Instance?.InputDirector?._paused?.Map?.enabled == true; }
                  catch { return false; } }
        }
        internal static void ScenePointer(bool free)
        {
            if (!Application.isFocused || Time.timeScale == 0 || CustomSlimes.RanchNavigation.Active || Paused)
            { EndScenePointer(); return; }
            if (!Starlight.Networking.Multiplayer.IsActive)
            { EndScenePointer(); CursorGuard.Set(free); return; }

            int frame = Time.frameCount;
            if (!sceneStarted) {
                var mouse = Mouse.current;
                scenePosition = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
                if (scenePosition == Vector2.zero || scenePosition.x < 0 || scenePosition.y < 0 ||
                    scenePosition.x >= Screen.width || scenePosition.y >= Screen.height)
                    scenePosition = new Vector2(Screen.width * .5f, Screen.height * .5f);
                sceneStarted = true;
            }
            if (free && sceneVisible && sceneFrame == frame - 1 && !Active)
                scenePosition += InputHelper.GetMouseDelta();
            scenePosition.x = Mathf.Clamp(scenePosition.x, 0, Screen.width - 1);
            scenePosition.y = Mathf.Clamp(scenePosition.y, 0, Screen.height - 1);
            sceneFrame = frame;
            sceneVisible = free;
        }

        private static Vector2 _pos;
        private static bool _hasPos;
        private static bool _clickHeld;

        /// <summary>True si el cursor virtual está tomando el control del puntero.</summary>
        internal static bool Active { get; private set; }

        /// <summary>Posición actual, en píxeles de pantalla (origen abajo-izquierda, como el mouse).</summary>
        internal static Vector2 Position => _pos;

        /// <summary>
        /// Lo llama el Update del mod. Solo hace algo si hay mando Y algún menú del mod abierto.
        /// </summary>
        /// <remarks>
        /// La condición de "algún menú abierto" es importante: si el cursor virtual moviera el puntero
        /// durante el juego normal, le estaría robando el control de la cámara al jugador.
        /// </remarks>
        internal static void Tick(bool menuAbierto)
        {
            if (!menuAbierto || !Application.isFocused || !GamepadHelper.Available || GamepadHelper.ChatBusy || (sceneStarted && (InputHelper.GetMouseDelta().sqrMagnitude > 0 || !Active) && GamepadHelper.LeftStick.sqrMagnitude < .001f && !GamepadHelper.Held(GamepadHelper.Btn.South)))
            {
                if (Active) Release();
                return;
            }

            try
            {
                var mouse = Mouse.current;
                if (mouse == null) return;

                if (!Active)
                {
                    Active = true;

                    // Se arranca desde donde esté el puntero para que no dé un salto al aparecer.
                    if (!_hasPos)
                    {
                        try { _pos = mouse.position.ReadValue(); }
                        catch { _pos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f); }
                        _hasPos = true;
                    }
                }

                var stick = GamepadHelper.LeftStick;

                if (stick.sqrMagnitude > 0.0001f)
                {
                    float speed = Screen.height * SpeedFactor;
                    if (GamepadHelper.LeftTrigger > 0.5f) speed *= PrecisionFactor;

                    _pos += stick * speed * Time.unscaledDeltaTime;
                    _pos.x = Mathf.Clamp(_pos.x, 0f, Screen.width - 1f);
                    _pos.y = Mathf.Clamp(_pos.y, 0f, Screen.height - 1f);

                    try { mouse.WarpCursorPosition(_pos); } catch { }
                }

                // El botón de abajo (A en Xbox) es el click izquierdo.
                bool quiereClick = GamepadHelper.Held(GamepadHelper.Btn.South);
                if (quiereClick != _clickHeld)
                {
                    _clickHeld = quiereClick;
                    EnviarClick(mouse, _pos, quiereClick);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("VirtualCursor.Tick", ex); }
        }

        /// <summary>
        /// Inyecta el estado del mouse para que IMGUI vea un click real.
        /// </summary>
        /// <remarks>
        /// Se encola un evento de estado del propio dispositivo mouse en vez de intentar fabricar un
        /// <c>Event</c> de IMGUI. La razón es que IMGUI construye sus eventos a partir del input nativo:
        /// un Event inventado no llegaría al bucle correcto. Yendo por el dispositivo, el click entra por
        /// el mismo camino que el de un mouse físico.
        /// </remarks>
        private static void EnviarClick(Mouse mouse, Vector2 pos, bool apretado)
        {
            try
            {
                var state = new MouseState { position = pos };
                state=state.WithButton(MouseButton.Left, apretado);
                InputSystem.QueueStateEvent(mouse, state);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("VirtualCursor.Click", ex); }
        }

        /// <summary>Suelta el control del puntero.</summary>
        private static void Release()
        {
            Active = false;

            // Si el menú se cierra con A apretado, hay que soltar el botón: si no, el juego queda
            // creyendo que hay un click mantenido para siempre.
            if (_clickHeld)
            {
                _clickHeld = false;
                try
                {
                    var mouse = Mouse.current;
                    if (mouse != null) EnviarClick(mouse, _pos, false);
                }
                catch { }
            }
        }

        /// <summary>Dibuja el puntero. Lo llama el OnGUI del mod, después de los menús.</summary>
        /// <remarks>
        /// Se dibuja uno propio porque el puntero del sistema puede estar oculto (el juego lo esconde
        /// mientras jugás) y porque con mando conviene que se vea más que un cursor de escritorio.
        /// </remarks>
        internal static void OnGUI()
        {
            if (!Active && !SceneVisible) return;

            // IMGUI tiene el origen arriba-izquierda; el mouse, abajo-izquierda.
            float x = ScenePosition.x;
            float y = Screen.height - ScenePosition.y;

            var tex = Texture2D.whiteTexture;
            Color prev = GUI.color;

            // Sombra primero, para que se vea sobre fondos claros y oscuros por igual.
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, 16f, 3f), tex);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, 3f, 16f), tex);

            GUI.color = _clickHeld ? new Color(0.45f, 0.95f, 0.70f) : Color.white;
            GUI.DrawTexture(new Rect(x, y, 14f, 2f), tex);
            GUI.DrawTexture(new Rect(x, y, 2f, 14f), tex);

            GUI.color = prev;
        }

        /// <summary>Se llama al salir de la partida.</summary>
        internal static void Reset()
        {
            EndScenePointer();
            Release();
            _hasPos = false;
        }
    }
}
