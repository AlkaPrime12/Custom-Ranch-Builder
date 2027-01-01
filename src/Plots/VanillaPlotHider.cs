using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;

namespace SlimeCorralSpawn.Plots
{
    /// <summary>
    /// Oculta las parcelas ORIGINALES del juego, dejando visibles solo las que colocó el jugador.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pedido de un usuario en Nexus (Dadayaka): <i>"me gustaría poder ocultar las parcelas
    /// existentes... con las parcelas custom de este mod sería genial poder quitarlas y colocarlas
    /// donde yo quiera"</i>.
    /// </para>
    /// <para>
    /// <b>Oculta, no destruye.</b> Es la diferencia que hace que esto sea seguro. Una parcela del juego
    /// guarda su contenido, sus mejoras y su estado en la partida; destruirla sería irreversible y
    /// podría corromper el guardado. Acá solo se apagan sus <i>renderers</i>: la parcela sigue
    /// existiendo, sigue funcionando y sigue guardándose. Se deja de ver, nada más — y al apagar la
    /// opción vuelve a aparecer intacta.
    /// </para>
    /// <para>
    /// Los colliders se dejan encendidos a propósito. Si se apagaran, el jugador atravesaría una
    /// parcela que sigue estando ahí, y las cosas colocadas encima quedarían flotando o caerían al
    /// vacío. Invisible pero sólido es lo predecible.
    /// </para>
    /// </remarks>
    public static class VanillaPlotHider
    {
        private const string PrefKey = "scs_hide_vanilla_plots";
        private static int _enabled = -1;

        /// <summary>Si están ocultas las parcelas del juego.</summary>
        internal static bool? Shared;
        public static bool Enabled
        {
            get
            {
                if(Shared.HasValue)return Shared.Value;
                if (_enabled < 0)
                {
                    try { _enabled = PlayerPrefs.GetInt(PrefKey, 0); } catch { _enabled = 0; }
                }
                return _enabled != 0;
            }
            set
            {
                if(Shared.HasValue)return;
                _enabled = value ? 1 : 0;
                try { PlayerPrefs.SetInt(PrefKey, _enabled); PlayerPrefs.Save(); } catch { }
                Apply(true);
            }
        }

        public static void Toggle() => Enabled = !Enabled;

        /// <summary>Renderers que apagamos nosotros, para poder devolverlos exactamente como estaban.</summary>
        /// <remarks>
        /// Se recuerdan en vez de "encender todo" al desactivar la opción: si un renderer ya venía apagado
        /// por el juego (una mejora no comprada, una pieza oculta), encenderlo mostraría algo que no
        /// corresponde. Solo se revierte lo que apagamos.
        /// </remarks>
        private static readonly List<Renderer> Hidden = new List<Renderer>();

        private static float _nextScan;
        private static readonly HashSet<int> PlacedRoots = new();

        /// <summary>Lo llama el Update del mod. Barato: solo actúa cada par de segundos.</summary>
        internal static void Tick()
        {
            if (!Enabled && Hidden.Count == 0) return;
            if (Time.time < _nextScan) return;

            // Cada 2 s alcanza: las parcelas del juego aparecen al cargar una zona, no a cada frame.
            _nextScan = Time.time + 2f;
            Apply(false);
        }

        /// <summary>Aplica el estado actual. <paramref name="forzar"/> revierte de inmediato al apagarse.</summary>
        private static void Apply(bool forzar)
        {
            try
            {
                if (!Enabled)
                {
                    if (Hidden.Count > 0 || forzar) Restaurar();
                    return;
                }

                var plots = UnityEngine.Object.FindObjectsOfType<Il2CppLandPlot>();
                if (plots == null) return;

                PlacedRoots.Clear();
                foreach (var pd in PlotData.AllPlots())
                    if (pd?.LinkedObject != null) PlacedRoots.Add(pd.LinkedObject.GetInstanceID());
                Hidden.RemoveAll(r=>r==null || r.enabled);
                foreach (var lp in plots)
                {
                    if (lp == null) continue;
                    if (EsDelMod(lp)) continue;   // las del jugador NO se tocan
                    if (EsVistaPrevia(lp)) continue;   // el ghost de colocacion tampoco

                    Renderer[] rends;
                    try { rends = lp.GetComponentsInChildren<Renderer>(false); }
                    catch { continue; }
                    if (rends == null) continue;

                    foreach (var r in rends)
                    {
                        if (r == null || !r.enabled || r.GetComponentInParent<Il2CppLandPlot>(true)!=lp) continue;
                        bool scenery=false;
                        for(var t=r.transform;t!=null && t!=lp.transform;t=t.parent){
                            var key=t.name.ToLowerInvariant();
                            if(key.Contains("fence")||key.Contains("pillar")||key.Contains("rail")||
                               key.Contains("post")||key.Contains("stone")){scenery=true;break;}
                        }
                        if(scenery)continue;
                        r.enabled = false;
                        Hidden.Add(r);
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("VanillaPlotHider.Apply", ex); }
        }

        /// <summary>
        /// ¿Es el fantasma de colocación y no una parcela del mundo?
        /// </summary>
        /// <remarks>
        /// El fantasma se crea clonando una parcela existente, así que a los ojos de este barrido parece
        /// una parcela más — y una que todavía no está registrada como del jugador, o sea justo lo que
        /// esto oculta. Si se lo tragara, colocar con las parcelas ocultas sería a ciegas.
        /// </remarks>
        private static bool EsVistaPrevia(Il2CppLandPlot lp)
        {
            try
            {
                var go = lp.gameObject;
                if (go == null) return false;

                // El nombre es la marca fiable: lo pone el propio mod al crear el clon.
                return go.name.IndexOf("GhostPreview", StringComparison.OrdinalIgnoreCase) >= 0
                    || (go.transform.root != null
                        && go.transform.root.name.IndexOf("GhostPreview", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { return false; }
        }

        private static void Restaurar()
        {
            foreach (var r in Hidden)
            {
                try { if (r != null) r.enabled = true; } catch { }
            }
            Hidden.Clear();
        }

        /// <summary>¿Esta parcela la colocó el jugador con el mod?</summary>
        /// <remarks>
        /// Se compara contra los objetos que el mod registró. Equivocarse acá tiene consecuencias
        /// asimétricas: ocultar por error una parcela del jugador es un susto ("¿dónde está mi corral?"),
        /// así que ante la duda NO se oculta.
        /// </remarks>
        private static bool EsDelMod(Il2CppLandPlot lp)
        {
            try
            {
                var go = lp.gameObject;
                if (go == null) return true;   // ante la duda, no tocar

                for (var t=go.transform; t!=null; t=t.parent)
                    if (PlacedRoots.Contains(t.gameObject.GetInstanceID())) return true;
            }
            catch { return true; }

            return false;
        }

        /// <summary>Se llama al salir de la partida: los renderers pertenecen a la escena que se descarga.</summary>
        internal static void Reset()
        {
            Hidden.Clear();
            _nextScan = 0f;
        }
    }
}
