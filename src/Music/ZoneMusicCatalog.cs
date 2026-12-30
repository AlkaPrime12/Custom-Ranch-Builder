using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppZoneDefinition = Il2CppMonomiPark.SlimeRancher.World.ZoneDefinition;
using Il2CppMusicDefinition = Il2CppMonomiPark.SlimeRancher.Audio.Music.MusicDefinition;
using Il2CppTimeMusicDefinition = Il2CppMonomiPark.SlimeRancher.Audio.Music.TimeMusicDefinition;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Qué zonas hay en el juego y qué música suena en cada una.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pedido de un usuario: <i>"¿podrías hacer que podamos definir una zona concreta para cambiarle la
    /// música?"</i>. Antes de poder cambiarla hay que poder VERLA, y para eso hay que saber dónde la
    /// guarda el juego.
    /// </para>
    /// <para>
    /// <b>Lo que mostró el volcado de la API.</b> Cada <see cref="Il2CppZoneDefinition"/> tiene un
    /// <c>_zoneMusic</c> de tipo <c>TimeMusicDefinition</c>, que a su vez no es una pista sino TRES:
    /// <c>_morning</c>, <c>_afternoonOptional</c> y <c>_night</c>. O sea que la música de una zona
    /// cambia con la hora del día, y cualquier interfaz que muestre "la música de esta zona" como un
    /// solo valor estaría mintiendo.
    /// </para>
    /// <para>
    /// Hay además un <c>_zoneMusicFirstTime</c>, que es lo que suena la primera vez que entrás — por eso
    /// una zona puede sonar distinta al descubrirla.
    /// </para>
    /// </remarks>
    public static class ZoneMusicCatalog
    {
        /// <summary>Una zona del juego con su música, tal como la declara el propio juego.</summary>
        public sealed class ZoneEntry
        {
            /// <summary>La definición del juego. Es lo que hay que tocar para cambiar la música.</summary>
            public Il2CppZoneDefinition Zone;

            /// <summary>Identificador interno y estable. Es lo que se persiste.</summary>
            public string ReferenceId = "";

            /// <summary>Nombre para mostrar. Cae al id interno si no hay uno legible.</summary>
            public string DisplayName = "";

            /// <summary>True si es una zona del rancho.</summary>
            public bool IsRanch;

            /// <summary>Música de mañana, tarde y noche. Cualquiera puede venir vacía.</summary>
            public string Morning = "—";

            /// <summary>Música de la tarde (el juego la marca como opcional).</summary>
            public string Afternoon = "—";

            /// <summary>Música de la noche.</summary>
            public string Night = "—";

            /// <summary>Música de la primera visita, si la zona tiene una distinta.</summary>
            public string FirstTime = "—";
        }

        private static readonly List<ZoneEntry> Entries = new List<ZoneEntry>();

        /// <summary>Zonas encontradas.</summary>
        public static IReadOnlyList<ZoneEntry> Zones => Entries;

        /// <summary>True si el catálogo ya se armó.</summary>
        public static bool Ready { get; private set; }

        /// <summary>
        /// Recorre las zonas del juego y anota su música. No reproduce ni carga nada.
        /// </summary>
        /// <remarks>
        /// Se buscan las <see cref="Il2CppZoneDefinition"/> con
        /// <c>Resources.FindObjectsOfTypeAll</c> y no con <c>FindObjectsOfType</c>: las definiciones son
        /// ScriptableObjects, no viven en la escena, y la segunda no los ve.
        /// </remarks>
        public static int Build()
        {
            Entries.Clear();
            Ready = false;

            try
            {
                var zonas = Resources.FindObjectsOfTypeAll<Il2CppZoneDefinition>();
                if (zonas == null) return 0;

                var vistos = new HashSet<string>(StringComparer.Ordinal);

                for (int i = 0; i < zonas.Length; i++)
                {
                    var z = zonas[i];
                    if (z == null) continue;

                    string refId = SafeRefId(z);
                    if (string.IsNullOrEmpty(refId) || !vistos.Add(refId)) continue;

                    var e = new ZoneEntry
                    {
                        Zone = z,
                        ReferenceId = refId,
                        DisplayName = SafeName(z, refId),
                    };

                    try { e.IsRanch = z._isRanchZone; } catch { }

                    LeerTramos(SafeTime(z, first: false), out e.Morning, out e.Afternoon, out e.Night);

                    var first = SafeTime(z, first: true);
                    if (first != null) e.FirstTime = NombreDe(SafeMusic(first, 0));

                    Entries.Add(e);
                }

                Entries.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));

                Ready = Entries.Count > 0;
                ModEntry.LogInfo($"[Musica] {Entries.Count} zonas del juego indexadas.");
                return Entries.Count;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("ZoneMusicCatalog.Build", ex);
                return 0;
            }
        }

        private static void LeerTramos(Il2CppTimeMusicDefinition tm, out string manana, out string tarde, out string noche)
        {
            manana = tarde = noche = "—";
            if (tm == null) return;

            manana = NombreDe(SafeMusic(tm, 0));
            tarde = NombreDe(SafeMusic(tm, 1));
            noche = NombreDe(SafeMusic(tm, 2));
        }

        /// <summary>Lee uno de los tres tramos. Cada acceso va aparte: cualquiera puede venir vacío.</summary>
        private static Il2CppMusicDefinition SafeMusic(Il2CppTimeMusicDefinition tm, int tramo)
        {
            try
            {
                return tramo switch
                {
                    0 => tm._morning,
                    1 => tm._afternoonOptional,
                    _ => tm._night,
                };
            }
            catch { return null; }
        }

        private static Il2CppTimeMusicDefinition SafeTime(Il2CppZoneDefinition z, bool first)
        {
            try { return first ? z._zoneMusicFirstTime : z._zoneMusic; }
            catch { return null; }
        }

        private static string NombreDe(Il2CppMusicDefinition m)
        {
            if (m == null) return "—";
            try { return string.IsNullOrEmpty(m.name) ? "—" : m.name; }
            catch { return "—"; }
        }

        private static string SafeRefId(Il2CppZoneDefinition z)
        {
            try { return z.ReferenceId ?? ""; }
            catch { return ""; }
        }

        /// <summary>
        /// Nombre legible de la zona.
        /// </summary>
        /// <remarks>
        /// Se prefiere el nombre del asset y no el traducido: el traducido cambia con el idioma del
        /// jugador, y acá hace falta algo que el usuario pueda reconocer y comparar con lo que ve en
        /// otras partes del mod.
        /// </remarks>
        private static string SafeName(Il2CppZoneDefinition z, string fallback)
        {
            try
            {
                string n = z.name;
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch { }

            return fallback;
        }

        /// <summary>Nombre legible de una zona que ya se tiene en la mano.</summary>
        /// <remarks>
        /// Si la zona esta en el catalogo se usa el nombre que ya se calculo; si no — por ejemplo la que
        /// devuelve el juego antes de indexar — se cae al nombre del asset. Asi el cartel en pantalla
        /// nunca queda vacio.
        /// </remarks>
        public static string PrettyName(Il2CppZoneDefinition z)
        {
            if (z == null) return "?";

            string refId = SafeRefId(z);
            var e = Find(refId);

            return e != null ? e.DisplayName : SafeName(z, refId);
        }

        /// <summary>Busca una zona por su id interno.</summary>
        public static ZoneEntry Find(string referenceId)
        {
            if (string.IsNullOrEmpty(referenceId)) return null;

            foreach (var e in Entries)
                if (string.Equals(e.ReferenceId, referenceId, StringComparison.Ordinal)) return e;

            return null;
        }

        /// <summary>Vacía el catálogo. Las definiciones pertenecen a la partida que se descarga.</summary>
        public static void Clear()
        {
            Entries.Clear();
            Ready = false;
        }
    }
}
