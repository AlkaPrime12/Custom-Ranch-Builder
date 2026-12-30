using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SlimeCorralSpawn
{
    /// <summary>
    /// Lectura del mando. Es a los gamepads lo que <see cref="InputHelper"/> es al teclado.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUE EXISTE ★ Pedido de un usuario de Steam Deck en Nexus: <i>"espero que agreguen soporte
    /// de mando pronto"</i>. En una Deck no hay teclado, asi que un mod cuyo menu se abre con F5 y se
    /// maneja con mouse es sencillamente inusable.
    /// </para>
    /// <para>
    /// Todo pasa por el Input System NUEVO. En Slime Rancher 2 el modulo viejo esta recortado del build:
    /// <c>UnityEngine.Input</c> lanza excepcion, y eso no da error de compilacion — revienta en runtime.
    /// </para>
    /// <para>
    /// Cada consulta va envuelta: si no hay mando conectado, <c>Gamepad.current</c> es null, y eso es el
    /// caso NORMAL para la mayoria de los jugadores, no un error.
    /// </para>
    /// </remarks>
    public static class GamepadHelper
    {
        // One device for the entire input frame, including when two pads are connected.
        private static int deviceFrame=-1;
        private static Gamepad device;
        private static Gamepad Current {
            get {
                int now=Time.frameCount;
                if(now!=deviceFrame){
                    device=Gamepad.current;
                    deviceFrame=now;
                }
                return device;
            }
        }

        private static Func<bool> chatTyping;
        private static bool checkedChat;
        internal static bool ChatBusy {
            get{
                if(!Starlight.Networking.Multiplayer.IsActive)return false;
                try{
                    if(!checkedChat){
                        checkedChat=true;
                        foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
                            var type=assembly.GetType("SR2MP.Components.UI.ChatOverlay",false);
                            if(type==null)continue;
                            var getter=type.GetMethod("get_IsTyping",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
                            if(getter!=null)chatTyping=getter.CreateDelegate<Func<bool>>();
                            break;
                        }
                    }
                    return chatTyping?.Invoke()??false;
                }catch(Exception ex){ModEntry.LogErrorOnce("Pad.Chat",ex);return true;}
            }
        }
        static float holdSince=-1;
        static int holdFrame=-1;
        internal static bool MenuHold {
            get {
                try {
                    var pad=Current;
                    int frame=Time.frameCount;
                    if(holdFrame==frame)return false;
                    if(frame-holdFrame>1)holdSince=-1;
                    holdFrame=frame;
                    if(pad==null || !pad.rightStickButton.isPressed || ChatBusy){holdSince=-1;return false;}
                    if(pad.rightStickButton.wasPressedThisFrame)holdSince=Time.unscaledTime;
                    if(holdSince<0 || Time.unscaledTime-holdSince<.5f)return false;
                    holdSince=-1;
                    return true;
                } catch {return false;}
            }
        }

        internal enum Family { Generic, Xbox, PlayStation, Nintendo }
        internal static Family Identify(string description){
            bool Is(string key)=>description?.Contains(key,StringComparison.OrdinalIgnoreCase)==true;
            if(Is("DualSense")||Is("DualShock")||Is("PlayStation")||Is("PS4")||Is("PS5"))return Family.PlayStation;
            if(Is("Switch")||Is("Nintendo")||Is("JoyCon")||Is("Joy-Con"))return Family.Nintendo;
            if(Is("XInput")||Is("Xbox")||Is("Steam Deck"))return Family.Xbox;
            return Family.Generic;
        }
        internal static Family Layout {
            get {
                try {return Current==null?Family.Generic:Identify(Current.layout+" "+Name);}
                catch {return Family.Generic;}
            }
        }
        /// <summary>¿Hay un mando conectado?</summary>
        public static bool Available
        {
            get { try { return Current != null; } catch { return false; } }
        }

        /// <summary>Nombre del mando conectado, para mostrarlo en Config.</summary>
        public static string Name
        {
            get
            {
                try { return Current?.displayName ?? "—"; }
                catch { return "—"; }
            }
        }

        // ── Sticks ────────────────────────────────────────────────────────────────────────────────────

        /// <summary>Stick izquierdo, ya con zona muerta aplicada.</summary>
        public static Vector2 LeftStick => ReadStick(true);

        /// <summary>Stick derecho, ya con zona muerta aplicada.</summary>
        public static Vector2 RightStick => ReadStick(false);

        /// <summary>
        /// Zona muerta. Sin esto el cursor virtual "flota" solo cuando el stick esta en reposo.
        /// </summary>
        /// <remarks>
        /// 0,18 es generoso a proposito: los sticks de la Steam Deck y los mandos usados rara vez
        /// vuelven exactamente a cero, y un cursor que se va solo es peor que uno un poco menos preciso.
        /// </remarks>
        private const float DeadZone = 0.18f;

        private static Vector2 ReadStick(bool izquierdo)
        {
            try
            {
                var gp = Current;
                if (gp == null) return Vector2.zero;

                var v = izquierdo ? gp.leftStick.ReadValue() : gp.rightStick.ReadValue();
                if (v.magnitude < DeadZone) return Vector2.zero;

                // Se re-escala desde el borde de la zona muerta para que el movimiento arranque suave
                // en vez de saltar de golpe a un 18% de velocidad.
                float m = Mathf.InverseLerp(DeadZone, 1f, v.magnitude);
                return v.normalized * m;
            }
            catch { return Vector2.zero; }
        }

        // ── Botones ───────────────────────────────────────────────────────────────────────────────────

        /// <summary>Botones que el mod usa. Los nombres son por POSICION, no por letra.</summary>
        /// <remarks>
        /// Sur/Este/Oeste/Norte en vez de A/B/X/Y a proposito: en un mando de Xbox el de abajo es la A y
        /// en uno de Nintendo es la B. Nombrar por posicion es lo unico que no miente en ningun mando.
        /// </remarks>
        public enum Btn
        {
            /// <summary>Abajo (A en Xbox). Confirmar / colocar.</summary>
            South,

            /// <summary>Derecha (B en Xbox). Cancelar / cerrar.</summary>
            East,

            /// <summary>Izquierda (X en Xbox).</summary>
            West,

            /// <summary>Arriba (Y en Xbox).</summary>
            North,

            /// <summary>Gatillo superior izquierdo.</summary>
            L1,

            /// <summary>Gatillo superior derecho.</summary>
            R1,

            /// <summary>Start / menu.</summary>
            Start,

            /// <summary>Select / view.</summary>
            Select,
        }

        private static ButtonControl Resolve(Gamepad gp, Btn b) => b switch
        {
            Btn.South => gp.buttonSouth,
            Btn.East => gp.buttonEast,
            Btn.West => gp.buttonWest,
            Btn.North => gp.buttonNorth,
            Btn.L1 => gp.leftShoulder,
            Btn.R1 => gp.rightShoulder,
            Btn.Start => gp.startButton,
            _ => gp.selectButton,
        };

        /// <summary>True solo en el frame en que se aprieta.</summary>
        public static bool Down(Btn b)
        {
            try
            {
                var gp = Current;
                return gp != null && Resolve(gp, b).wasPressedThisFrame;
            }
            catch { return false; }
        }

        /// <summary>True mientras esté apretado.</summary>
        public static bool Held(Btn b)
        {
            try
            {
                var gp = Current;
                return gp != null && Resolve(gp, b).isPressed;
            }
            catch { return false; }
        }

        /// <summary>True solo en el frame en que se suelta.</summary>
        public static bool Up(Btn b)
        {
            try
            {
                var gp = Current;
                return gp != null && Resolve(gp, b).wasReleasedThisFrame;
            }
            catch { return false; }
        }

        /// <summary>Cruceta como vector, solo en el frame del apretón.</summary>
        public static Vector2 DPadDown()
        {
            try
            {
                var gp = Current;
                if (gp == null) return Vector2.zero;

                float x = (gp.dpad.right.wasPressedThisFrame ? 1f : 0f) - (gp.dpad.left.wasPressedThisFrame ? 1f : 0f);
                float y = (gp.dpad.up.wasPressedThisFrame ? 1f : 0f) - (gp.dpad.down.wasPressedThisFrame ? 1f : 0f);
                return new Vector2(x, y);
            }
            catch { return Vector2.zero; }
        }

        /// <summary>Gatillos analógicos (0 a 1).</summary>
        public static float LeftTrigger => ReadTrigger(true);

        /// <summary>Gatillo derecho (0 a 1).</summary>
        public static float RightTrigger => ReadTrigger(false);

        private static float ReadTrigger(bool izquierdo)
        {
            try
            {
                var gp = Current;
                if (gp == null) return 0f;
                return izquierdo ? gp.leftTrigger.ReadValue() : gp.rightTrigger.ReadValue();
            }
            catch { return 0f; }
        }
    }
}
