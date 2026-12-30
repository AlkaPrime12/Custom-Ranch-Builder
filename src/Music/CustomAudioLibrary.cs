using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SlimeCorralSpawn.Music
{
    /// <summary>
    /// Música propia del jugador: archivos de audio de una carpeta, reproducidos dentro del juego.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Cómo se usa.</b> El jugador deja sus archivos en la carpeta que indica <see cref="Folder"/> y
    /// aparecen en la lista. Formatos: <c>.mp3</c>, <c>.ogg</c> y <c>.wav</c>.
    /// </para>
    /// <para>
    /// <b>Sobre Spotify y YouTube.</b> No están, y no es por falta de ganas. Spotify no permite
    /// reproducir su audio fuera de su propio reproductor: su SDK entrega control remoto, no la pista.
    /// Y YouTube prohíbe expresamente descargar el audio — los bots de Discord que "ponen YouTube" lo
    /// hacen con herramientas externas que violan esos términos, y meter eso en un mod publicado en
    /// Nexus es pedirle problemas a quien lo instala y a quien lo publica.
    /// </para>
    /// <para>
    /// Lo que sí funciona igual de bien: bajarse la canción una vez y dejar el archivo en la carpeta.
    /// El resultado para el jugador es el mismo, sin depender de la red ni de nada externo.
    /// </para>
    /// </remarks>
    public static class CustomAudioLibrary
    {
        /// <summary>Carpeta donde el jugador deja su música.</summary>
        public static string Folder
        {
            get
            {
                try
                {
                    return Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                        "SlimeRancher2", "SlimeCorralSpawn", "musica");
                }
                catch { return "musica"; }
            }
        }

        private static readonly List<string> Files = new List<string>();
        private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private static AudioSource _source;
        private static string _playing = "";

        /// <summary>Archivos encontrados (rutas completas).</summary>
        public static IReadOnlyList<string> AllFiles => Files;

        /// <summary>Nombre del archivo que suena ahora, o vacío.</summary>
        public static string NowPlaying => _playing;

        /// <summary>Extensiones que Unity puede reproducir sin ayuda externa.</summary>
        private static readonly string[] Extensions = { "*.mp3", "*.ogg", "*.wav" };

        /// <summary>Relee la carpeta. Crea la carpeta si no existe, para que el jugador la encuentre.</summary>
        public static int Refresh()
        {
            Files.Clear();

            try
            {
                string dir = Folder;
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                    ModEntry.LogInfo($"[Musica] carpeta creada: {dir}");
                    return 0;
                }

                foreach (string patron in Extensions)
                {
                    foreach (string f in Directory.GetFiles(dir, patron))
                        Files.Add(f);
                }

                Files.Sort(StringComparer.OrdinalIgnoreCase);
                ModEntry.LogInfo($"[Musica] {Files.Count} archivo(s) propios en {dir}");
                return Files.Count;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("CustomAudioLibrary.Refresh", ex);
                return 0;
            }
        }

        /// <summary>
        /// Reproduce un archivo. Si ya estaba cargado, arranca en el acto.
        /// </summary>
        /// <remarks>
        /// La carga es asíncrona: decodificar un MP3 lleva su tiempo y hacerlo en el hilo principal
        /// congelaría el juego varios segundos. El clip se cachea para que la segunda vez sea inmediata.
        /// </remarks>
        public static void Play(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            if (Cache.TryGetValue(path, out var cached) && cached != null)
            {
                StartClip(path, cached);
                return;
            }

            try { MelonLoader.MelonCoroutines.Start(LoadAndPlay(path)); }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.Play", ex); }
        }

        private static IEnumerator LoadAndPlay(string path)
        {
            // El tipo importa: pedirle a Unity que decodifique un MP3 como WAV devuelve un clip mudo.
            AudioType tipo = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".ogg" => AudioType.OGGVORBIS,
                ".wav" => AudioType.WAV,
                _ => AudioType.MPEG,
            };

            UnityWebRequest req = null;

            try { req = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace("\\", "/"), tipo); }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.Request", ex); yield break; }

            yield return req.SendWebRequest();

            AudioClip clip = null;

            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                    clip = DownloadHandlerAudioClip.GetContent(req);
                else
                    ModEntry.LogInfo($"[Musica] no se pudo leer '{Path.GetFileName(path)}': {req.error}");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.GetContent", ex); }

            if (clip == null) yield break;

            Cache[path] = clip;
            StartClip(path, clip);
        }

        private static void StartClip(string path, AudioClip clip)
        {
            try
            {
                EnsureSource();
                if (_source == null) return;

                _source.clip = clip;
                _source.loop = true;
                _source.Play();
                _playing = Path.GetFileNameWithoutExtension(path);

                ModEntry.LogInfo($"[Musica] sonando: {_playing}");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.StartClip", ex); }
        }

        /// <summary>Corta la música propia.</summary>
        public static void Stop()
        {
            try
            {
                if (_source != null) _source.Stop();
                _playing = "";
            }
            catch { }
        }

        /// <summary>Volumen de 0 a 1.</summary>
        public static float Volume
        {
            get { try { return _source != null ? _source.volume : 0.6f; } catch { return 0.6f; } }
            set { try { EnsureSource(); if (_source != null) _source.volume = Mathf.Clamp01(value); } catch { } }
        }

        /// <summary>
        /// Crea el reproductor si hace falta.
        /// </summary>
        /// <remarks>
        /// Va en su propio objeto marcado <c>DontDestroyOnLoad</c>: si colgara de la escena, la música se
        /// cortaría al cambiar de zona, que es justo lo contrario de lo que se busca. Y sin espacialidad
        /// (<c>spatialBlend = 0</c>) para que suene igual en toda la zona y no según dónde esté el objeto.
        /// </remarks>
        private static void EnsureSource()
        {
            if (_source != null) return;

            try
            {
                var go = new GameObject("SCS_MusicPlayer");
                UnityEngine.Object.DontDestroyOnLoad(go);

                _source = go.AddComponent<AudioSource>();
                _source.spatialBlend = 0f;
                _source.volume = 0.6f;
                _source.playOnAwake = false;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.EnsureSource", ex); }
        }

        /// <summary>
        /// Abre la carpeta de musica en el explorador de Windows.
        /// </summary>
        /// <remarks>
        /// Copiar la ruta a mano desde un cartel dentro del juego es tedioso y facil de equivocar. Se
        /// crea la carpeta antes de abrirla: si no existe, el explorador tira un error en vez de mostrar
        /// nada, que para el jugador se ve como si el boton estuviera roto.
        /// </remarks>
        public static void OpenFolder()
        {
            try
            {
                string dir = Folder;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true,
                });

                ModEntry.LogInfo($"[Musica] carpeta abierta: {dir}");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("CustomAudioLibrary.OpenFolder", ex); }
        }

        /// <summary>Corta y libera al salir de la partida.</summary>
        public static void Reset()
        {
            Stop();
            Cache.Clear();
        }
    }
}
