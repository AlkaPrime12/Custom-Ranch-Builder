using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppZoneDefinition = Il2CppMonomiPark.SlimeRancher.World.ZoneDefinition;
using Il2CppTimeMusicDefinition = Il2CppMonomiPark.SlimeRancher.Audio.Music.TimeMusicDefinition;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Cambia qué música suena en una zona, usando música del propio juego.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Cómo funciona.</b> Cada <c>ZoneDefinition</c> apunta a un <c>TimeMusicDefinition</c> con sus
    /// tres tramos horarios. Cambiar la música de una zona es apuntar ese campo al bloque de otra zona.
    /// Se reutiliza un bloque entero y no una pista suelta a propósito: así la zona conserva su ciclo
    /// día/noche en vez de sonar igual a toda hora.
    /// </para>
    /// <para>
    /// <b>Por qué se guarda el original.</b> Las <c>ZoneDefinition</c> son ScriptableObjects: no son
    /// copias por partida, son los assets del juego. Un cambio ahí sobrevive a salir al menú y entrar a
    /// otra partida, y en algunos casos hasta a reiniciar. Sin guardar el valor original, un jugador que
    /// prueba el sistema se queda con la música cambiada para siempre y sin forma de volver atrás — eso
    /// sí sería romper el juego.
    /// </para>
    /// <para>
    /// Por eso se restaura TODO al salir de la partida, y hay un botón para revertir una zona sola.
    /// </para>
    /// </remarks>
    public static class ZoneMusicOverride
    {
        /// <summary>Valor original por zona, para poder deshacer.</summary>
        private static readonly Dictionary<string, Il2CppTimeMusicDefinition> Copies = new();
        private static void ReleaseCopy(string key)
        {
            if(Copies.Remove(key,out var copy) && copy!=null)UnityEngine.Object.Destroy(copy);
        }
        private static readonly Dictionary<string, Il2CppTimeMusicDefinition> Originals =
            new Dictionary<string, Il2CppTimeMusicDefinition>(StringComparer.Ordinal);

        /// <summary>Qué zona está sonando con la música de qué otra.</summary>
        private static readonly Dictionary<string, string> Applied =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Cambios activos ahora mismo.</summary>
        public static int ActiveCount => Applied.Count;

        /// <summary>Id de la zona cuya música está usando <paramref name="zoneRefId"/>, o vacío.</summary>
        public static string GetSourceFor(string zoneRefId)
            => Applied.TryGetValue(zoneRefId ?? "", out var src) ? src : "";

        /// <summary>
        /// Hace que <paramref name="targetRefId"/> suene con la música de <paramref name="sourceRefId"/>.
        /// </summary>
        /// <returns>True si se aplicó.</returns>
        public static bool Apply(string targetRefId, string sourceRefId)
        {
            var target = ZoneMusicCatalog.Find(targetRefId);
            var source = ZoneMusicCatalog.Find(sourceRefId);

            if (target?.Zone == null || source?.Zone == null) return false;

            try
            {
                // El original se guarda la PRIMERA vez, no en cada cambio: si no, encadenar dos cambios
                // guardaría como "original" la música ya modificada y el deshacer no volvería a nada.
                if (!Originals.ContainsKey(targetRefId))
                    Originals[targetRefId] = target.Zone._zoneMusic;

                var cycle=source.Zone._zoneMusic;
                if(cycle==null)return false;
                // A source can itself be edited or reverted later.
                var owned=Copies.ContainsKey(sourceRefId);
                var next=owned?UnityEngine.Object.Instantiate(cycle):cycle;
                target.Zone._zoneMusic=next;
                ReleaseCopy(targetRefId);
                if(owned)Copies[targetRefId]=next;
                Applied[targetRefId] = sourceRefId;

                ModEntry.LogInfo($"[Musica] '{target.DisplayName}' ahora suena con la musica de '{source.DisplayName}'.");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("ZoneMusicOverride.Apply", ex);
                return false;
            }
        }

        /// <summary>Devuelve una zona a su música original.</summary>
        public static bool Revert(string zoneRefId)
        {
            if (string.IsNullOrEmpty(zoneRefId)) return false;
            if (!Originals.TryGetValue(zoneRefId, out var original)) return false;

            var target = ZoneMusicCatalog.Find(zoneRefId);
            if (target?.Zone == null) return false;

            try
            {
                target.Zone._zoneMusic = original;
                ReleaseCopy(zoneRefId);
                Originals.Remove(zoneRefId);
                Applied.Remove(zoneRefId);

                ModEntry.LogInfo($"[Musica] '{target.DisplayName}' vuelve a su musica original.");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("ZoneMusicOverride.Revert", ex);
                return false;
            }
        }

        /// <summary>Franja horaria de la musica de una zona.</summary>
        public enum Slot
        {
            /// <summary>Manana.</summary>
            Morning,

            /// <summary>Tarde (el juego la marca como opcional).</summary>
            Afternoon,

            /// <summary>Noche.</summary>
            Night,

            /// <summary>Las tres a la vez: suena lo mismo sin importar la hora.</summary>
            All,
        }

        /// <summary>
        /// Pone una pista concreta del juego en una franja horaria de una zona.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Es lo que faltaba respecto de copiar el bloque de otra zona: ahi se heredaba el ciclo entero.
        /// Aca se elige la cancion y CUANDO suena — o <see cref="Slot.All"/> para que suene siempre la
        /// misma, que es lo que uno quiere cuando pone su tema favorito.
        /// </para>
        /// <para>
        /// Las zonas pueden compartir un ciclo. Se edita una copia para preservar el original.
        /// </remarks>
        public static bool SetTrack(string zoneRefId, string trackName, Slot slot)
        {
            var zona = ZoneMusicCatalog.Find(zoneRefId);
            var pista = GameMusicCatalog.Find(trackName);

            if (zona?.Zone == null || pista?.Definition == null) return false;

            try
            {
                var tm = zona.Zone._zoneMusic;
                if (tm == null) return false;

                // El original completo se guarda ANTES del primer cambio. Si no, encadenar dos cambios
                // guardaria como "original" algo ya modificado y revertir no volveria a nada.
                if (!Originals.ContainsKey(zoneRefId)) Originals[zoneRefId] = tm;

                if(!Copies.TryGetValue(zoneRefId,out var own) || own!=tm)
                {
                    tm=UnityEngine.Object.Instantiate(tm);
                    zona.Zone._zoneMusic=tm;
                    ReleaseCopy(zoneRefId);
                    Copies[zoneRefId]=tm;
                }
                if (slot == Slot.Morning || slot == Slot.All) tm._morning = pista.Definition;
                if (slot == Slot.Afternoon || slot == Slot.All) tm._afternoonOptional = pista.Definition;
                if (slot == Slot.Night || slot == Slot.All) tm._night = pista.Definition;

                Applied[zoneRefId] = trackName;

                ModEntry.LogInfo($"[Musica] '{zona.DisplayName}' → '{trackName}' ({slot}).");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("ZoneMusicOverride.SetTrack", ex);
                return false;
            }
        }

        /// <summary>
        /// Deshace TODOS los cambios. Se llama al salir de la partida.
        /// </summary>
        /// <remarks>
        /// No es opcional. Los assets que se tocan son del juego, no de la partida: dejarlos cambiados
        /// significaría que otra partida — o el juego sin el mod — suene distinto sin explicación.
        /// </remarks>
        public static void RevertAll()
        {
            if (Originals.Count == 0) return;

            int n = 0;

            foreach (var kv in Originals)
            {
                var target = ZoneMusicCatalog.Find(kv.Key);
                if (target?.Zone == null) continue;

                try { target.Zone._zoneMusic = kv.Value; n++; }
                catch { }
            }

            foreach(var key in Originals.Keys)ReleaseCopy(key);
            Originals.Clear();
            Applied.Clear();

            if (n > 0) ModEntry.LogInfo($"[Musica] {n} zona(s) devueltas a su musica original.");
        }
    }
}
