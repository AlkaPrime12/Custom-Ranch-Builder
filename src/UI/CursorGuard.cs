using System;
using UnityEngine;

namespace SlimeCorralSpawn.UI
{
    /// <summary>
    /// Punto ÚNICO por el que el mod toca el cursor, con red de seguridad por frame.
    ///
    /// ★ Los dos bugs que arregla ★
    ///
    /// 1. "Me quedé en el menú principal sin cursor". Varias herramientas hacían
    ///    <c>Cursor.lockState = Locked</c> al cerrarse para devolverle la mira al jugador. Si eso pasaba
    ///    mientras salías al menú (ModEntry cierra las herramientas al cambiar de escena), el menú quedaba
    ///    con el cursor bloqueado y no se podía clickear NADA — ni siquiera para salir del juego.
    ///
    /// 2. El mismo bloqueo podía quedar pegado dentro de la partida si una herramienta moría sin cerrarse
    ///    (excepción a mitad de camino, cambio de escena, recarga de partida).
    ///
    /// La regla es asimétrica a propósito: LIBERAR el cursor siempre es seguro, BLOQUEARLO solo tiene
    /// sentido dentro de la partida y solo si alguna herramienta del mod lo está pidiendo activamente.
    ///
    /// Por eso esto no es solo un par de helpers: <see cref="Tick"/> corre CADA FRAME y, si el cursor está
    /// bloqueado sin que nadie del mod lo haya pedido, lo libera. Aunque una herramienta futura se olvide de
    /// limpiar, el jugador nunca se queda sin poder clickear.
    /// </summary>
    internal static class CursorGuard
    {
        /// <summary>¿Estamos dentro de la partida? Fuera de ella (menú principal, pantalla de carga, cambio de
        /// escena) el mod NO debe bloquear el cursor.</summary>
        public static bool InGameplay
        {
            get { try { return Placement.RealPlotFactory.ContextReady(); } catch { return false; } }
        }

        // ── Quién está pidiendo el cursor bloqueado ────────────────────────────────────────────────────────
        // Es un conjunto de nombres, no un booleano: si dos herramientas lo piden, se suelta recién cuando
        // ambas lo sueltan. El watchdog usa esto para saber si un bloqueo es legítimo o quedó huérfano.

        private static readonly System.Collections.Generic.HashSet<string> _lockers =
            new System.Collections.Generic.HashSet<string>();

        /// <summary>Una herramienta declara que quiere la mira de juego (cursor bloqueado) mientras esté activa.</summary>
        public static void WantLock(string who, bool want)
        {
            try
            {
                if (want) _lockers.Add(who);
                else _lockers.Remove(who);
            }
            catch { }
        }

        public static bool AnyoneWantsLock => _lockers.Count > 0;

        /// <summary>Bloquea el cursor (mira de juego). NO hace nada fuera de la partida.</summary>
        public static void Lock()
        {
            if (!InGameplay) return;
            try
            {
                if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.visible) Cursor.visible = false;
            }
            catch { }
        }

        /// <summary>Libera el cursor. Siempre seguro: si algo salió mal, que el jugador pueda clickear.</summary>
        public static void Free()
        {
            try
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }
            catch { }
        }

        public static void Set(bool free) { if (free) Free(); else Lock(); }

        /// <summary>
        /// WATCHDOG. Corre cada frame desde el Update del mod.
        ///
        /// Solo actúa en el caso peligroso: cursor BLOQUEADO fuera de la partida. Ahí lo libera siempre, sin
        /// importar quién crea que lo tiene tomado — estar en el menú principal sin poder clickear es un
        /// callejón sin salida y ninguna herramienta del mod tiene una razón válida para provocarlo.
        ///
        /// Dentro de la partida NO se mete: ahí el juego bloquea el cursor por su cuenta todo el tiempo
        /// (es el modo normal de juego) y desbloquearlo por nuestra cuenta rompería el control de la cámara.
        /// </summary>
        internal static void Tick()
        {
            try
            {
                if (InGameplay) return;

                // Fuera de la partida: nadie del mod debería tener el cursor tomado.
                if (_lockers.Count > 0) _lockers.Clear();

                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Free();
                    if (!_avisado)
                    {
                        _avisado = true;
                        ModEntry.LogInfo("[Cursor] estaba bloqueado fuera de la partida — liberado por el watchdog.");
                    }
                }
                else _avisado = false;
            }
            catch { }
        }

        private static bool _avisado;

        /// <summary>Red de seguridad para el cambio de escena: se sueltan todos los pedidos y, si no estamos en
        /// partida, se libera el cursor. Se llama desde OnSceneWasLoaded y OnApplicationQuit.</summary>
        public static void ReleaseIfOutsideGameplay()
        {
            try { _lockers.Clear(); } catch { }
            if (InGameplay) return;
            Free();
        }

        /// <summary>Suelta TODO y libera, pase lo que pase. Para salidas de emergencia (cambio de partida).</summary>
        public static void ForceRelease()
        {
            try { _lockers.Clear(); } catch { }
            Free();
        }
    }
}
