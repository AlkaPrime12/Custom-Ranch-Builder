using System;
using System.Collections.Generic;
using UnityEngine;
using Il2CppLandPlot = Il2Cpp.LandPlot;
using Il2CppSiloStorage = Il2Cpp.SiloStorage;
using Il2CppGardenCatcher = Il2Cpp.GardenCatcher;
using Il2CppIdentifiableType = Il2Cpp.IdentifiableType;

namespace SlimeCorralSpawn.Plots
{
    public static class ContentPersistence
    {
        public const string RoleFeeder = "Feeder";
        public const string RoleCollector = "Collector";

        private static Dictionary<string, Il2CppIdentifiableType> _idCache;

        public static void CaptureContent(Il2CppLandPlot lp, PlotData pd)
        {
            if (lp == null || pd == null) return;

            // ★ EL BUG DE "PIERDO LOS CULTIVOS AL SALIR DEL CONSERVATORIO" ★
            //
            // Reporte de Nexus (Dadayaka): "cuando salgo del conservatorio los jardines custom pierden sus
            // cultivos y los silos su contenido".
            //
            // La causa: la captura corre cada 5 segundos y tambien al cambiar de escena. Cuando el jugador
            // se va, el juego DESCARGA la zona y destruye los cultivos ANTES de que el mod deje de capturar.
            // Esa ultima captura lee un jardin ya vacio y pisa el dato bueno con vacio. Al volver, se
            // restaura ese vacio: el cultivo desaparecio sin que el jugador tocara nada.
            //
            // La proteccion es no capturar de una parcela que no esta viva. Un objeto de una zona que se
            // descarga deja de estar activo en la jerarquia, y ese es el momento exacto en el que sus datos
            // dejan de ser confiables.
            if (!ParcelaViva(lp)) return;

            try
            {
                try
                {
                    // Mismo criterio que ya usaba el silo un poco mas abajo: NUNCA pisar un cultivo conocido
                    // con "ninguno". Si el jugador de verdad cosecho y dejo el cantero vacio, la proxima
                    // captura con la parcela viva lo va a registrar igual.
                    var crop = lp.GetAttachedCropId();
                    string nuevo = (crop != null) ? crop.name : null;

                    if (!string.IsNullOrEmpty(nuevo)) pd.GardenCropId = nuevo;
                    else if (string.IsNullOrEmpty(pd.GardenCropId)) pd.GardenCropId = null;
                }
                catch (Exception e) { ModEntry.LogErrorOnce("Content.captureGarden", e); }

                try
                {
                    int prevCount = pd.SiloContent != null ? pd.SiloContent.Count : 0;
                    var captured = CaptureSilos(lp);
                    // Nunca pisar contenido guardado con una captura vacía.
                    if (captured != null && captured.Count > 0)
                        pd.SiloContent = captured;
                    else if (prevCount == 0)
                        pd.SiloContent = captured ?? new List<PlotData.SiloSlotData>();
                }
                catch (Exception e) { ModEntry.LogErrorOnce("Content.captureSilo", e); }

                Placement.FeederSpeedHelper.CaptureFromPlot(lp, pd);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Content.Capture", ex); }
        }

        /// <summary>
        /// ¿La parcela está viva y sus datos son confiables?
        /// </summary>
        /// <remarks>
        /// Al descargarse una zona, el juego desactiva sus objetos antes de destruirlos. Mientras eso pasa,
        /// la parcela todavía existe y responde, pero su contenido ya se fue — leerla ahí devuelve vacío y
        /// ese vacío es mentira. <c>activeInHierarchy</c> es la señal barata y confiable de que el objeto
        /// sigue formando parte del mundo activo.
        /// </remarks>
        private static bool ParcelaViva(Il2CppLandPlot lp)
        {
            try
            {
                var go = lp.gameObject;
                return go != null && go.activeInHierarchy;
            }
            catch
            {
                // Si ni siquiera se puede consultar, por definición no es un buen momento para capturar.
                return false;
            }
        }

        private static List<PlotData.SiloSlotData> CaptureSilos(Il2CppLandPlot lp)
        {
            var slots = new List<PlotData.SiloSlotData>();

            // Preferir el SiloStorage cableado en el componente (mismo que usa el juego al depositar).
            if (Placement.CorralRegistrationHelper.HasUpgradeForPlot(lp, Il2CppLandPlot.Upgrade.FEEDER))
            {
                var fu = lp.GetComponent<Il2Cpp.FeederUpgrader>();
                var sf = Placement.CorralRegistrationHelper.ResolveSlimeFeeder(fu, lp);
                Il2CppSiloStorage feederSilo = null;
                try { feederSilo = sf?._storage; } catch { }
                if (feederSilo != null)
                    AppendSiloSlots(feederSilo, RoleFeeder, slots);
            }

            if (Placement.CorralRegistrationHelper.HasUpgradeForPlot(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR))
            {
                var pcu = lp.GetComponent<Il2Cpp.PlortCollectorUpgrader>();
                var pc = Placement.CorralRegistrationHelper.ResolvePlortCollector(pcu, lp);
                Il2CppSiloStorage collectorSilo = null;
                try { collectorSilo = pc?._storage; } catch { }
                if (collectorSilo != null)
                    AppendSiloSlots(collectorSilo, RoleCollector, slots);
            }

            if (slots.Count > 0) return slots;
            return CaptureSilosByScan(lp);
        }

        private static void AppendSiloSlots(Il2CppSiloStorage silo, string role, List<PlotData.SiloSlotData> slots)
        {
            if (silo == null) return;
            int n = 0;
            try { n = silo.AmmoSlotDefinitions != null ? silo.AmmoSlotDefinitions.Length : 0; } catch { n = 0; }
            for (int i = 0; i < n; i++)
            {
                Il2CppIdentifiableType id = null;
                int count = 0;
                try { id = silo.GetSlotIdentifiable(i); } catch { }
                try { count = silo.GetSlotCount(i); } catch { }
                if (id != null && count > 0)
                    slots.Add(new PlotData.SiloSlotData
                    {
                        Role = role,
                        StorageIdx = 0,
                        Slot = i,
                        Id = id.name,
                        Count = count
                    });
            }
        }

        private static List<PlotData.SiloSlotData> CaptureSilosByScan(Il2CppLandPlot lp)
        {
            var slots = new List<PlotData.SiloSlotData>();
            var silos = lp.GetComponentsInChildren<Il2CppSiloStorage>(true);
            if (silos == null) return slots;

            var fu = lp.GetComponent<Il2Cpp.FeederUpgrader>();
            var pcu = lp.GetComponent<Il2Cpp.PlortCollectorUpgrader>();
            GameObject feederHint = ResolveFeederHint(lp, fu);
            GameObject collectorHint = ResolveCollectorHint(lp, pcu);

            for (int s = 0; s < silos.Length; s++)
            {
                var silo = silos[s];
                if (silo == null) continue;

                string role = ClassifySiloRole(silo, feederHint, collectorHint);

                int n = 0;
                try { n = silo.AmmoSlotDefinitions != null ? silo.AmmoSlotDefinitions.Length : 0; } catch { n = 0; }
                for (int i = 0; i < n; i++)
                {
                    Il2CppIdentifiableType id = null;
                    int count = 0;
                    try { id = silo.GetSlotIdentifiable(i); } catch { }
                    try { count = silo.GetSlotCount(i); } catch { }
                    if (id != null && count > 0)
                        slots.Add(new PlotData.SiloSlotData
                        {
                            Role = role,
                            StorageIdx = s,
                            Slot = i,
                            Id = id.name,
                            Count = count
                        });
                }
            }
            return slots;
        }

        // El GO del componente real (vía resolución robusta) es mejor hint que el campo del upgrader,
        // que puede estar sin asignar hasta que Apply corre.
        private static GameObject ResolveFeederHint(Il2CppLandPlot lp, Il2Cpp.FeederUpgrader fu)
        {
            try { var sf = Placement.CorralRegistrationHelper.ResolveSlimeFeeder(fu, lp); if (sf != null) return sf.gameObject; } catch { }
            try { if (fu?.Feeder != null) return fu.Feeder; } catch { }
            return null;
        }

        private static GameObject ResolveCollectorHint(Il2CppLandPlot lp, Il2Cpp.PlortCollectorUpgrader pcu)
        {
            try { var pc = Placement.CorralRegistrationHelper.ResolvePlortCollector(pcu, lp); if (pc != null) return pc.gameObject; } catch { }
            try { if (pcu?.Collector != null) return pcu.Collector; } catch { }
            return null;
        }

        private static string ClassifySiloRole(Il2CppSiloStorage silo, GameObject feederHint, GameObject collectorHint)
        {
            if (silo?.transform == null) return null;

            float feederDist = feederHint != null
                ? (silo.transform.position - feederHint.transform.position).sqrMagnitude
                : float.MaxValue;
            float collectorDist = collectorHint != null
                ? (silo.transform.position - collectorHint.transform.position).sqrMagnitude
                : float.MaxValue;

            if (feederDist == float.MaxValue && collectorDist == float.MaxValue)
                return null;
            return feederDist <= collectorDist ? RoleFeeder : RoleCollector;
        }

        public static void RestoreContent(Il2CppLandPlot lp, PlotData pd)
        {
            if (lp == null || pd == null) return;
            try
            {
                if (!string.IsNullOrEmpty(pd.GardenCropId))
                {
                    try
                    {
                        bool already = false;
                        try { already = lp.GetAttachedCropId() != null; } catch { already = false; }
                        if (!already)
                        {
                            var garden = lp.GetComponentInChildren<Il2CppGardenCatcher>(true);
                            var crop = Lookup(pd.GardenCropId);
                            if (garden != null && crop != null)
                            {
                                // Plant() consumes a newly deposited item and emits a purchase/plant
                                // event. On restore attach the actual grower once, as SR2MP does.
                                if(lp._model!=null && lp._attached==null && lp.gameObject.activeInHierarchy)
                                {
                                    Placement.GardenDriver.EnsureCatcherWired(lp);
                                    var slots=garden.Plantable;
                                    if(slots!=null)foreach(var seed in slots)
                                    {
                                        if(seed==null || seed.IdentType!=crop)continue;
                                        var prefab=lp._model.HasUpgrade(Il2CppLandPlot.Upgrade.DELUXE_GARDEN)
                                            && seed.DeluxePlantedPrefab!=null?seed.DeluxePlantedPrefab:seed.PlantedPrefab;
                                        if(prefab==null)continue;
                                        var grower=UnityEngine.Object.Instantiate(prefab,lp.transform);
                                        try{lp.Attach(grower,true,false);}
                                        catch{if(lp._attached!=grower)UnityEngine.Object.Destroy(grower);throw;}
                                        Placement.CorralRegistrationHelper.EnsureGardenWired(lp);
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception e) { ModEntry.LogErrorOnce("Content.restoreGarden", e); }
                }

                if (pd.SiloContent != null && pd.SiloContent.Count > 0)
                {
                    try
                    {
                        var unresolved = RestoreToWiredSilos(lp, pd.SiloContent);
                        if (unresolved.Count != 0) RestoreByScan(lp, unresolved);
                    }
                    catch (Exception e) { ModEntry.LogErrorOnce("Content.restoreSilo", e); }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Content.Restore", ex); }
        }

        private static List<PlotData.SiloSlotData> RestoreToWiredSilos(Il2CppLandPlot lp, List<PlotData.SiloSlotData> slots)
        {
            var unresolved = new List<PlotData.SiloSlotData>();
            Il2CppSiloStorage feederSilo = null;
            Il2CppSiloStorage collectorSilo = null;

            if (Placement.CorralRegistrationHelper.HasUpgradeForPlot(lp, Il2CppLandPlot.Upgrade.FEEDER))
            {
                var fu = lp.GetComponent<Il2Cpp.FeederUpgrader>();
                var sf = Placement.CorralRegistrationHelper.ResolveSlimeFeeder(fu, lp);
                try { feederSilo = sf?._storage; } catch { }
            }
            if (Placement.CorralRegistrationHelper.HasUpgradeForPlot(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR))
            {
                var pcu = lp.GetComponent<Il2Cpp.PlortCollectorUpgrader>();
                var pc = Placement.CorralRegistrationHelper.ResolvePlortCollector(pcu, lp);
                try { collectorSilo = pc?._storage; } catch { }
            }

            foreach (var slot in slots)
            {
                if (slot == null || slot.Count <= 0) continue;
                Il2CppSiloStorage silo = null;
                if (slot.Role == RoleFeeder) silo = feederSilo;
                else if (slot.Role == RoleCollector) silo = collectorSilo;
                if (silo == null) unresolved.Add(slot);
                else RestoreSlot(silo, slot);
            }
            return unresolved;
        }

        private static int RestoreByScan(Il2CppLandPlot lp, List<PlotData.SiloSlotData> slots)
        {
            var silos = lp.GetComponentsInChildren<Il2CppSiloStorage>(true);
            if (silos == null || silos.Length == 0) return 0;

            var fu = lp.GetComponent<Il2Cpp.FeederUpgrader>();
            var pcu = lp.GetComponent<Il2Cpp.PlortCollectorUpgrader>();
            GameObject feederHint = ResolveFeederHint(lp, fu);
            GameObject collectorHint = ResolveCollectorHint(lp, pcu);

            int restored = 0;
            foreach (var slot in slots)
            {
                if (slot == null || slot.Count <= 0) continue;
                var silo = ResolveSiloForRestore(silos, slot, feederHint, collectorHint);
                if (silo == null) continue;
                restored += RestoreSlot(silo, slot);
            }
            return restored;
        }

        private static int RestoreSlot(Il2CppSiloStorage silo, PlotData.SiloSlotData slot)
        {
            if (silo == null || slot == null || slot.Count <= 0) return 0;
            // Una ranura con el mismo tipo puede tener menos unidades que el snapshot. La presencia
            // del mismo tipo en otra ranura no dice nada sobre la que se está restaurando.
            int current = 0;
            try
            {
                if (slot.Slot < 0 || silo.AmmoSlotDefinitions == null || slot.Slot >= silo.AmmoSlotDefinitions.Length)
                    return 0;
                current = silo.GetSlotCount(slot.Slot);
                var existing = silo.GetSlotIdentifiable(slot.Slot);
                if (current > 0 && (existing == null || !string.Equals(existing.name, slot.Id, StringComparison.Ordinal)))
                    return 0;
            }
            catch { return 0; }
            int toAdd = slot.Count - current;
            if (toAdd <= 0) return 0;
            var id = Lookup(slot.Id);
            if (id == null) return 0;
            try { return silo.MaybeAddAsResource(id, slot.Slot, toAdd, false) ? toAdd : 0; } catch { return 0; }
        }

        private static Il2CppSiloStorage ResolveSiloForRestore(Il2CppSiloStorage[] silos,
            PlotData.SiloSlotData slot, GameObject feederHint, GameObject collectorHint)
        {
            if (!string.IsNullOrEmpty(slot.Role))
            {
                GameObject hint = slot.Role == RoleFeeder ? feederHint : collectorHint;
                if (hint != null)
                {
                    Il2CppSiloStorage best = null;
                    float bestDist = float.MaxValue;
                    foreach (var s in silos)
                    {
                        if (s == null || s.transform == null) continue;
                        float d = (s.transform.position - hint.transform.position).sqrMagnitude;
                        if (d < bestDist) { bestDist = d; best = s; }
                    }
                    if (best != null) return best;
                }
            }

            if (slot.StorageIdx >= 0 && slot.StorageIdx < silos.Length)
                return silos[slot.StorageIdx];
            return null;
        }

        private static Il2CppIdentifiableType Lookup(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            try
            {
                if (_idCache == null || _idCache.Count == 0)
                {
                    _idCache = new Dictionary<string, Il2CppIdentifiableType>();
                    var all = Resources.FindObjectsOfTypeAll<Il2CppIdentifiableType>();
                    if (all != null)
                        foreach (var it in all)
                        {
                            if (it == null) continue;
                            string nm = null; try { nm = it.name; } catch { }
                            if (!string.IsNullOrEmpty(nm) && !_idCache.ContainsKey(nm)) _idCache[nm] = it;
                        }
                }
                return _idCache.TryGetValue(name, out var v) ? v : null;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Content.Lookup", ex); return null; }
        }

        public static void ClearCache() => _idCache = null;
    }
}
