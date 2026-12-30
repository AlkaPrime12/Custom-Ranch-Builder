using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppMusicDefinition = Il2CppMonomiPark.SlimeRancher.Audio.Music.MusicDefinition;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Todas las pistas de música del juego, para poder elegir cualquiera y no solo las de otra zona.
    /// </summary>
    /// <remarks>
    /// <para>
    /// La primera versión solo dejaba copiar el bloque de música de otra zona. Servía, pero limitaba:
    /// solo se podían usar las combinaciones que el juego ya tenía armadas, y no se veía qué pistas
    /// existen en total.
    /// </para>
    /// <para>
    /// Esto lista las <c>MusicDefinition</c> sueltas — cada canción por separado — para poder poner
    /// cualquiera en cualquier zona y en el tramo horario que se quiera.
    /// </para>
    /// <para>
    /// Se buscan con <c>Resources.FindObjectsOfTypeAll</c> porque son ScriptableObjects: no viven en
    /// ninguna escena y <c>FindObjectsOfType</c> no los ve.
    /// </para>
    /// </remarks>
    public static class GameMusicCatalog
    {
        /// <summary>Una pista del juego.</summary>
        public sealed class Track
        {
            /// <summary>La definición del juego.</summary>
            public Il2CppMusicDefinition Definition;

            /// <summary>Nombre del asset, que es lo que ve el jugador.</summary>
            public string Name = "";

            /// <summary>Prioridad con la que el juego la encola.</summary>
            public string Priority = "";
        }

        private static readonly List<Track> Tracks = new List<Track>();

        /// <summary>Pistas encontradas, ordenadas por nombre.</summary>
        public static IReadOnlyList<Track> All => Tracks;

        /// <summary>True si ya se buscaron.</summary>
        public static bool Ready { get; private set; }

        /// <summary>Recorre las pistas del juego. No reproduce ni carga audio.</summary>
        public static int Build()
        {
            Tracks.Clear();
            Ready = false;

            try
            {
                var defs = Resources.FindObjectsOfTypeAll<Il2CppMusicDefinition>();
                if (defs == null) return 0;

                var vistos = new HashSet<string>(StringComparer.Ordinal);

                for (int i = 0; i < defs.Length; i++)
                {
                    var d = defs[i];
                    if (d == null) continue;

                    string nombre;
                    try { nombre = d.name ?? ""; }
                    catch { continue; }

                    if (string.IsNullOrEmpty(nombre) || !vistos.Add(nombre)) continue;

                    string prio = "";
                    try { prio = d._priority.ToString(); }
                    catch { }

                    Tracks.Add(new Track { Definition = d, Name = nombre, Priority = prio });
                }

                Tracks.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

                Ready = Tracks.Count > 0;
                ModEntry.LogInfo($"[Musica] {Tracks.Count} pistas del juego encontradas.");
                return Tracks.Count;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("GameMusicCatalog.Build", ex);
                return 0;
            }
        }

        /// <summary>Busca una pista por nombre.</summary>
        public static Track Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            foreach (var t in Tracks)
                if (string.Equals(t.Name, name, StringComparison.Ordinal)) return t;

            return null;
        }

        /// <summary>Vacía el catálogo.</summary>
        public static void Clear()
        {
            Tracks.Clear();
            Ready = false;
        }
    }
}
