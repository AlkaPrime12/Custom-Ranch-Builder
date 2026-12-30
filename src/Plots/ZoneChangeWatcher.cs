using System;
using UnityEngine;

namespace SlimeCorralSpawn.Plots
{
    /// <summary>
    /// Avisa cuando el jugador cambia de zona, para guardar el contenido antes de que se descargue.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ EL REPORTE DE NEXUS ★
    /// </para>
    /// <para>
    /// <i>"Cuando salgo del conservatorio, los jardines custom pierden sus cultivos y los silos su
    /// contenido"</i> (Dadayaka).
    /// </para>
    /// <para>
    /// Ya hay dos defensas: no capturar de una parcela que no está viva, y no pisar contenido guardado
    /// con una captura vacía. Pero quedaba un hueco de tiempo: si plantabas algo y salías caminando en
    /// los segundos siguientes, la última captura buena era anterior a lo que acababas de hacer.
    /// </para>
    /// <para>
    /// Cruzar el límite de zona ocurre <b>antes</b> de que el juego descargue la región — el
    /// <c>ZoneMusicController</c> ya sabe la zona nueva mientras el rancho sigue en pie. Ese es el
    /// instante exacto para guardar, y es lo que hace esto.
    /// </para>
    /// </remarks>
    internal static class ZoneChangeWatcher
    {
        /// <summary>Cada cuánto se pregunta por la zona.</summary>
        /// <remarks>
        /// No hace falta mirar cada frame: cruzar una zona lleva su tiempo y la consulta, aunque barata,
        /// se paga en cada frame de todos modos. Medio segundo llega de sobra y no cuesta nada.
        /// </remarks>
        private const float CadaSegundos = 0.5f;

        private static string _zonaActual = "";
        private static float _proximaMirada;

        /// <summary>Lo llama el Update del mod.</summary>
        internal static void Tick()
        {
            if (Time.unscaledTime < _proximaMirada) return;
            _proximaMirada = Time.unscaledTime + CadaSegundos;

            string zona;

            try
            {
                var z = Music.MusicApplier.CurrentZone;
                zona = z != null ? (z.ReferenceId ?? z.name ?? "") : "";
            }
            catch { return; }

            if (string.IsNullOrEmpty(zona)) return;
            if (string.Equals(zona, _zonaActual, StringComparison.Ordinal)) return;

            // La primera lectura no es un cambio: es enterarse de dónde estabas. Tratarla como cambio
            // dispararía una captura al entrar a la partida, cuando las parcelas todavía se están armando.
            bool primera = string.IsNullOrEmpty(_zonaActual);
            _zonaActual = zona;

            if (primera) return;

            try { PlotData.CaptureAllNow(); }
            catch (Exception ex) { ModEntry.LogErrorOnce("ZoneChangeWatcher.Capture", ex); }

            try
            {
                var player = Il2Cpp.SceneContext.Instance?.Player;
                if (player != null)
                    SceneBuilder.PlacedCellStreamer.PreloadAround(player.transform.position, 140f, trimImmediately: false);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ZoneChangeWatcher.Stream", ex); }

            try
            {
                Deferred.Run(PlotData.RestoreAllLinked, 18);
                Deferred.Run(PlotData.RestoreAllLinked, 50);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("ZoneChangeWatcher.Restore", ex); }
        }

        /// <summary>Olvida la zona al salir de la partida.</summary>
        internal static void Reset()
        {
            _zonaActual = "";
            _proximaMirada = 0f;
        }
    }
}
