using System;
using UnityEngine;
using Il2CppZoneMusicController = Il2CppMonomiPark.SlimeRancher.Audio.Music.ZoneMusicController;
using Il2CppMusicController = Il2CppMonomiPark.SlimeRancher.Audio.Music.MusicController;
using Il2CppMusicDefinition = Il2CppMonomiPark.SlimeRancher.Audio.Music.MusicDefinition;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Hace que un cambio de música se OIGA, en vez de quedar guardado esperando la próxima zona.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Por qué hace falta.</b> Cambiar <c>_zoneMusic</c> de una <c>ZoneDefinition</c> cambia el dato,
    /// pero no la música que ya está sonando: el <c>ZoneMusicController</c> decide qué suena UNA vez, al
    /// entrar a la zona, y después no vuelve a mirar. Por eso el jugador cambiaba la música y no pasaba
    /// nada — el cambio estaba bien, faltaba avisarle a quien reproduce.
    /// </para>
    /// <para>
    /// <b>Cómo se avisa.</b> Se le hace creer al controlador que el jugador salió y volvió a entrar a la
    /// zona (<c>DoZoneExit</c> + <c>DoZoneEntry</c>). Es el mismo camino que recorre el juego solo al
    /// cruzar un límite, así que la transición suena igual de bien y no deja nada a medias.
    /// </para>
    /// </remarks>
    public static class MusicApplier
    {
        private static Il2CppZoneMusicController _zoneCtl;
        private static Il2CppMusicController _musicCtl;

        /// <summary>Busca los controladores en la escena. Devuelve false si todavía no existen.</summary>
        private static bool Ensure()
        {
            try
            {
                if (_zoneCtl == null)
                {
                    // FindObjectsOfTypeAll y no FindObjectOfType: en Unity 6 el segundo se salta los
                    // objetos inactivos, y estos controladores viven en escenas que pueden estar
                    // suspendidas mientras el menú está abierto.
                    var todos = Resources.FindObjectsOfTypeAll<Il2CppZoneMusicController>();
                    if (todos != null && todos.Length > 0) _zoneCtl = todos[0];
                }

                if (_musicCtl == null)
                {
                    var todos = Resources.FindObjectsOfTypeAll<Il2CppMusicController>();
                    if (todos != null && todos.Length > 0) _musicCtl = todos[0];
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MusicApplier.Ensure", ex); }

            return _zoneCtl != null || _musicCtl != null;
        }

        /// <summary>Zona en la que está el jugador ahora, o null.</summary>
        public static Il2CppMonomiPark.SlimeRancher.World.ZoneDefinition CurrentZone
        {
            get
            {
                try { return Ensure() && _zoneCtl != null ? _zoneCtl._currentZone : null; }
                catch { return null; }
            }
        }

        /// <summary>
        /// Vuelve a evaluar la música de la zona en la que está el jugador.
        /// </summary>
        /// <returns>True si se pudo reevaluar.</returns>
        public static bool RefreshCurrentZone()
        {
            if (!Ensure() || _zoneCtl == null) return false;

            try
            {
                var zona = _zoneCtl._currentZone;
                if (zona == null)
                {
                    ModEntry.LogInfo("[Musica] el juego todavia no sabe en que zona estas; no se reevalua.");
                    return false;
                }

                _zoneCtl.DoZoneExit(zona);
                _zoneCtl.DoZoneEntry(zona);

                ModEntry.LogInfo("[Musica] musica de la zona actual reevaluada.");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("MusicApplier.RefreshCurrentZone", ex);
                return false;
            }
        }

        /// <summary>
        /// Pone a sonar una pista del juego en el acto, sin tocar ninguna zona.
        /// </summary>
        /// <remarks>
        /// Sirve para escuchar antes de elegir: leer un nombre como <c>Music_EmberValley_Night</c> no dice
        /// nada. Se encola en la cola del propio juego, así que respeta prioridades y la transición es la
        /// normal — no dos músicas pisándose.
        /// </remarks>
        public static bool PlayNow(Il2CppMusicDefinition def)
        {
            if (def == null) return false;
            if (!Ensure() || _musicCtl == null) return false;

            try
            {
                _musicCtl.Queue(def, true);
                ModEntry.LogInfo($"[Musica] sonando ahora: {def.name}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("MusicApplier.PlayNow", ex);
                return false;
            }
        }

        /// <summary>Suelta las referencias al salir de la partida.</summary>
        public static void Reset()
        {
            _zoneCtl = null;
            _musicCtl = null;
        }
    }
}
