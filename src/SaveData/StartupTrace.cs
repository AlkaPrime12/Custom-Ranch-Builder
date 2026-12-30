using System;
using System.IO;
using System.Threading;

namespace SlimeCorralSpawn.SaveData
{
    // The main thread only publishes a stage. The timer never calls Unity or MelonLoader.
    internal static class StartupTrace
    {
        private sealed class Watch
        {
            internal long Beat = Environment.TickCount64;
            internal volatile string Stage = "inicio";
            internal long Reported;
            internal volatile string Detail = "cargando";
            internal volatile string LastEvent = "inicio";
            internal Timer Timer;
            internal readonly string Log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SlimeRancher2", "SlimeCorralSpawn", "CRB-carga.log");

            internal void Check(object state)
            {
                long beat = Interlocked.Read(ref Beat);
                long elapsed = Environment.TickCount64 - beat;
                if (elapsed < 6000 || current != this || Interlocked.Exchange(ref Reported, beat) == beat) return;
                string stage = Stage;
                if (beat != Interlocked.Read(ref Beat)) return;
                try { File.AppendAllText(Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} CRB {ModEntry.Version} | {elapsed} ms sin avance | {stage} | {Detail} | {LastEvent}{Environment.NewLine}"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
        }

        private static volatile Watch current;
        private static long began, stable;
        private static int frames;
        internal static bool Warming { get; private set; }
        internal static bool Active => current != null;
        private static float simulationStart, readyAt;
        internal static bool Waiting(float seconds) => Warming ||
            (current != null && UnityEngine.Time.time - readyAt < seconds);
        internal static void Milestone(string detail)
        {
            var watch = current;
            if (watch == null) return;
            watch.LastEvent = detail;
            ModEntry.LogInfo("[Carga] " + detail);
        }
        internal static void Reset()
        {
            var old = current;
            current = null;
            old?.Timer?.Dispose();
            began = stable = frames = 0;
            Warming = false;
            simulationStart = readyAt = 0;
        }
        internal static void Frame()
        {
            if (began != 0 && current == null) return;
            long now = Environment.TickCount64;
            if (began == 0)
            {
                if (!ModDataManager.IsSlotResolved || Il2Cpp.SceneContext.Instance == null) return;
                began = now;
                Warming = true;
                var w = new Watch();
                w.Timer = new Timer(w.Check, null, 2000, 2000);
                current = w;
            }
            var watch = current;
            if (watch != null && (UnityEngine.Time.frameCount & 7) == 0)
                watch.Detail = $"cuadro {UnityEngine.Time.frameCount}, t={UnityEngine.Time.time:F2}, escala={UnityEngine.Time.timeScale:F2}, mundo={CustomSlimes.OceanWorlds.Environment?.Name ?? "-"}";
            if (Warming)
            {
                Mark("espera del jugador y modelo");
                var scene = Il2Cpp.SceneContext.Instance;
                if (scene?.GameModel == null || scene.GameModel.expectingPush || scene.Player == null ||
                    !scene.Player.activeInHierarchy || Il2Cpp.SystemContext.Instance?.SceneLoader?.IsSceneLoadInProgress == true)
                {
                    stable = frames = 0;
                    return;
                }
                if (stable == 0) { stable = now; simulationStart = UnityEngine.Time.time; }
                // Loading screens count as wall time, but physics and actors are not ready yet.
                Warming = ++frames < 32 || UnityEngine.Time.time - simulationStart < 2.5f ||
                    (SceneBuilder.SceneBuilderManager.PrioritizingFloors && now - stable < 5000);
                if (!Warming)
                {
                    readyAt = UnityEngine.Time.time;
                    Milestone("Simulación lista. Activando los sistemas del mundo por etapas.");
                }
            }
            if (!Warming && now - began > 90000)
            {
                var old = current;
                current = null;
                old?.Timer?.Dispose();
            }
        }
        internal static void Mark(string stage)
        {
            var w = current;
            if (w == null) return;
            w.Stage = stage;
            Interlocked.Exchange(ref w.Beat, Environment.TickCount64);
        }
    }
}
