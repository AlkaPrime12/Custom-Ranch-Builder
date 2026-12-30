using UnityEngine;

namespace SlimeCorralSpawn
{
    /// <summary>
    /// Cuánto trabajo por frame se permite el mod. Lo elige el jugador en Config.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUÉ EXISTE ★ Vienen de dos reportes de Nexus que en realidad son el mismo problema visto
    /// desde equipos distintos:
    /// </para>
    /// <para>
    /// <i>"al entrar a un área grande construida con el mod bajan los FPS"</i> (Hunterslime450) — el
    /// modo de carga rápida gastaba 55 ms por frame, o sea más de tres veces el presupuesto de 60 fps.
    /// Eso es deliberado: hace que lo construido aparezca casi instantáneo. Pero el precio es un tirón
    /// visible, y no todo el mundo prefiere ese canje.
    /// </para>
    /// <para>
    /// <i>"el juego se congela al cargar cualquier partida"</i> (Steam Deck, luego aclaró: <i>"es porque
    /// la Deck casi no tiene VRAM"</i>) — ahí el mismo trabajo directamente no entra.
    /// </para>
    /// <para>
    /// No hay un número que sirva para las dos máquinas, así que se elige. El valor por defecto es
    /// Equilibrado y no Rápido: los FPS bajos los sufre todo el mundo, mientras que esperar unos
    /// segundos más a que aparezcan los modelos solo se nota al entrar.
    /// </para>
    /// </remarks>
    public static class PerformanceMode
    {
        public enum Level
        {
            /// <summary>Para equipos con poca memoria (Steam Deck, portátiles). El mod casi no trabaja de fondo.</summary>
            Modesto = 0,

            /// <summary>Por defecto. Carga sin tirones perceptibles.</summary>
            Equilibrado = 1,

            /// <summary>Todo aparece casi al instante, a costa de un tirón al entrar.</summary>
            Rapido = 2,
        }

        private const string Key = "scs_perf_mode";
        private static int _cur = -1;

        public static Level Current
        {
            get
            {
                if (_cur < 0)
                {
                    int def = (int)Level.Equilibrado;
                    try
                    {
                        // Deck / poca VRAM: default Modesto la primera vez (sin pisar elección del jugador).
                        if (!PlayerPrefs.HasKey(Key) && SystemInfo.graphicsMemorySize > 0 && SystemInfo.graphicsMemorySize < 3072)
                            def = (int)Level.Modesto;
                    }
                    catch { }
                    try { _cur = PlayerPrefs.GetInt(Key, def); } catch { _cur = def; }
                    if (_cur < 0 || _cur > 2) _cur = def;
                }
                return (Level)_cur;
            }
            set
            {
                _cur = (int)value;
                try { PlayerPrefs.SetInt(Key, _cur); PlayerPrefs.Save(); } catch { }
            }
        }

        /// <summary>Pasa al siguiente nivel, dando la vuelta.</summary>
        public static void Cycle() => Current = (Level)(((int)Current + 1) % 3);

        /// <summary>Nombre traducido del nivel actual.</summary>
        public static string CurrentName => Loc.T(Current switch
        {
            Level.Modesto => "perf_low",
            Level.Rapido => "perf_fast",
            _ => "perf_balanced",
        });

        // ── Lo que cada nivel decide ────────────────────────────────────────────────────────────────

        /// <summary>Segundos por frame para hacer aparecer los modelos colocados, durante la carga inicial.</summary>
        /// <remarks>
        /// 55 ms era el valor único de antes y es el que provoca la caída de FPS reportada. Se conserva
        /// solo en Rápido, para quien prefiera ese canje.
        /// </remarks>
        public static float SpawnBudgetFrontLoad => Current switch
        {
            Level.Modesto => 0.008f,
            Level.Rapido => 0.055f,
            _ => 0.016f,
        };

        /// <summary>Segundos por frame pasada la ventana inicial.</summary>
        public static float SpawnBudgetNormal => Current switch
        {
            Level.Modesto => 0.004f,
            Level.Rapido => 0.020f,
            _ => 0.010f,
        };

        /// <summary>Cuántos modelos como máximo se hacen aparecer en un frame.</summary>
        /// <remarks>
        /// En Rápido no hay tope real (4000): es lo que hace que un rancho entero aparezca de golpe, y
        /// también lo que puede quedarse sin memoria en un equipo modesto.
        /// </remarks>
        public static int SpawnCapFrontLoad => Current switch
        {
            Level.Modesto => 12,
            Level.Rapido => 4000,
            _ => 120,
        };

        /// <summary>
        /// Si el mod puede hornear modelos a disco en segundo plano.
        /// </summary>
        /// <remarks>
        /// El horneado captura texturas con una cámara, que es justo lo que satura la VRAM de una Deck.
        /// En Modesto se apaga: el jugador conserva lo que ya tenga guardado, pero no se hornea más.
        /// </remarks>
        public static bool AllowBackgroundBake => Current != Level.Modesto;
    }
}
