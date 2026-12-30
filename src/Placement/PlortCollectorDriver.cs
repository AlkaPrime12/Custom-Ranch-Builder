using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// LÓGICA v1.7.2 QUE SÍ ASPIRA — NO CAMBIAR (restaurada tras romperla).
    /// Mantiene el ciclo de recolección VANILLA (StartCollection + FixedUpdate). El juego aspira solo
    /// en su FixedUpdate, PERO sólo si:
    ///   1) el plot está 100% registrado/cableado (RegisterPlotForInit → RanchMetadata + región + silo
    ///      InitModel/SetModel/InitAmmo). Eso lo habilita el fix del crash en ApplySavedUpgrades.
    ///   2) pc.CollectPeriod es NO-CERO. En plots custom queda en 0 y el FixedUpdate NUNCA dispara
    ///      → no aspira. Por eso lo seteamos 1 vez (x3 = "aspira cada más tiempo", pedido del usuario).
    /// NO spamear pc.DoCollection() directo: eso saltea la registración/silo y NO funciona (probado).
    /// </summary>
    internal static class PlortCollectorDriver
    {
        private static float _nextTick;
        private static float _nextSiphon;
        private static int _manualDiag = 3;
        private const float TickInterval = 1.5f;          // registración/cableado (PESADO) — no más seguido
        private const float SiphonInterval = 0.25f;       // sifón + depósito (liviano) — suave
        private const float CollectPeriodFactor = 2f;     // x2: aspira MÁS SEGUIDO. Sólo tuning, NO la lógica.
        private static readonly System.Collections.Generic.HashSet<int> _periodTuned = new System.Collections.Generic.HashSet<int>();

        internal static void Update()
        {
            float now = Time.time;
            bool doReg = now >= _nextTick;
            bool doSiphon = !Starlight.Networking.Multiplayer.IsClient && now >= _nextSiphon;
            if (!doReg && !doSiphon) return;
            if (!RealPlotFactory.ContextReady()) return;
            if (doReg) _nextTick = now + TickInterval;
            if (doSiphon) _nextSiphon = now + SiphonInterval;

            // El turno de los lejanos se decide UNA vez para toda la pasada. Decidirlo por recolector
            // hacia que el primero se quedara con el turno y los demas se saltaran su ronda -- o sea, un
            // corral lejano cualquiera se atendia y el resto casi nunca.
            bool turnoLejanos = doSiphon && now >= _proximaLejana;
            if (turnoLejanos) _proximaLejana = now + 2f;

            Vector3 ojo = Vector3.zero;
            bool hayOjo = false;

            try
            {
                var cam = ModEntry.GetMainCamera();
                if (cam != null) { ojo = cam.transform.position; hayOjo = true; }
            }
            catch { }

            foreach (var pd in Plots.PlotData.GetAll())
            {
                // NO gatear por ContentReady/registración: un collector lejos del rancho NO registra en
                // RanchMetadata, pero IGUAL debe chupar (solo necesita pc + silo + región propia).
                if (pd?.LinkedObject == null) continue;
                Il2CppLandPlot lp = pd.GetLandPlot();
                if (lp == null || !Patches.GamePatches.IsOurLandPlot(lp)) continue;
                if (!CorralRegistrationHelper.HasUpgradeForPlot(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR))
                    continue;

                // === CABLEADO (pesado) — solo cada 1.5s, SIN bloquear por registración ===
                if (doReg)
                {
                    PlortCollectorHelper.WireForPlot(lp);          // refs del collector + región propia
                    CorralRegistrationHelper.EnsureCollectorSiloReady(lp);   // silo + InitAmmo (para el depósito)
                    CorralRegistrationHelper.EnsureCollectorRunning(lp);
                    // Intentar registrar (para metadata/drones) pero NO bloquear la función si falla.
                    if (!CorralRegistrationHelper.IsRegistered(lp))
                        CorralRegistrationHelper.RegisterPlotForInit(lp, pd.UniqueId);
                }

                var pcu = CorralRegistrationHelper.ResolveUpgrader(lp);   // tolerante: corral Y estanque
                var pc = CorralRegistrationHelper.ResolvePlortCollector(pcu, lp);
                if (pc == null) continue;

                try { if (pc._storage == null) continue; }   // el silo es lo único imprescindible para depositar
                catch { continue; }

                // ── BOTÓN MANUAL ──
                // El botón del juego solo abre una ventana (`_forceCollectUntil`) y confía en su FixedUpdate,
                // que en nuestros plots no llega a chupar: por eso se veía la animación y no pasaba nada.
                // Si la ventana está abierta, aplicamos el MISMO impulso del ciclo automático, sin tocarlo.
                if (PlortCollectorHelper.ManualRequested(pc))
                {
                    PlortCollectorHelper.PulseCollection(pc, true);
                    if (_manualDiag > 0) { _manualDiag--; try { ModEntry.LogInfo("[Plort] botón manual detectado → sifón aplicado."); } catch { } }
                }

                if (doReg)
                {
                    // CollectPeriod NO-CERO (1 vez): requisito del ciclo vanilla.
                    try
                    {
                        int pcid = pc.GetInstanceID();
                        if (_periodTuned.Add(pcid))
                        {
                            float cur = 0f; try { cur = pc.CollectPeriod; } catch { }
                            pc.CollectPeriod = Mathf.Max(cur, 1f) * CollectPeriodFactor;
                        }
                    }
                    catch { }
                    // OJO: MaintainCollection ya NO se llama acá por-tick (dejaba la animación SIEMPRE prendida
                    // aunque no haya plorts). Ahora la maneja ForceDeposit SOLO cuando hay plorts reales.
                }

                // === SIFÓN + DEPÓSITO + ANIMACIÓN (liviano) — cada 0.25s ===
                // Detecta plorts reales en el corral, los jala a la boquilla, los mete en los 2 slots, y
                // anima/cicla SOLO mientras hay plorts (como la vacaspiradora del jugador).
                if (doSiphon)
                {
                    bool cerca = true;

                    if (hayOjo)
                    {
                        try { cerca = (lp.transform.position - ojo).sqrMagnitude <= RadioAtencion * RadioAtencion; }
                        catch { cerca = true; }
                    }

                    if (cerca || turnoLejanos) PlortCollectorHelper.ForceDeposit(lp, pc);
                }
            }
        }

        /// <summary>Radio en el que un recolector se atiende a ritmo completo.</summary>
        /// <remarks>
        /// Generoso: cubre el rancho entero desde casi cualquier punto de el.
        /// </remarks>
        private const float RadioAtencion = 90f;

        private static float _proximaLejana;

    }
}
