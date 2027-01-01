using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Un modelo único del mundo del juego, listo para el catálogo de SceneBuilder.
    /// Un "modelo" = todos los objetos de escena que comparten nombre base (rockFields04, rockFields07… → "rockFields").
    /// </summary>
    public class SceneModelInfo
    {
        public string Key;          // nombre base, ej "rockFields"
        public string Zone;         // raíz de zona, ej "zoneConservatory"
        public string Category;     // categoría clasificada, ej "Piedras"
        public int Count;           // cuántas instancias hay en el mundo (info)
        public Transform Sample;    // una instancia viva (fuente para clonar/preview en fases 2-3)
        internal string MenuIdentity;
        internal string MenuFamily, MenuZone, MenuLabel;
        internal string DisplayName => MenuLabel ?? Key;
        public string SamplePath;   // ruta de la muestra (debug)
        public bool ParkQueued;     // ya está en la cola de auto-parking (evita re-encolar)
    }

    /// <summary>
    /// FASE 1 — Descubrimiento del catálogo de modelos de escena, PEREZOSO y PRESUPUESTADO (sin lag).
    ///
    /// Filosofía idéntica al resto del mod (TextureFactory.WarmStep / WarmLitTemplate): el trabajo pesado
    /// (recorrer la jerarquía completa del mundo) se hace en pequeños pasos por frame, solo cuando estamos
    /// en el rancho, mediante un BFS RESUMIBLE. No clona ni retiene GameObjects todavía (eso es Fase 2):
    /// solo arma un índice {zona → categoría → modelos únicos} para validar con un dump (F9) antes de
    /// construir menú/preview/colocación.
    /// </summary>
    public static class SceneModelLibrary
    {
        // Presupuesto: cuántos nodos de la jerarquía visitamos por frame. Bajo = cero hitch.
        private const int NodesPerFrame = 110;

        // Catálogo: clave "zona/base" → info. Acumulativo entre zonas (mundo abierto con streaming).
        private static readonly Dictionary<string, SceneModelInfo> _catalog = new Dictionary<string, SceneModelInfo>();

        // Estado del BFS resumible.
        private struct Node { public Transform T; public string Zone; }
        private static readonly Queue<Node> _queue = new Queue<Node>();
        private static bool _scanActive;
        private static float _nextScanStart;
        private static int _scannedThisPass;

        /// <summary>Marca el catálogo para re-escanear (nueva zona/escena cargada). No borra lo ya conocido.</summary>
        public static void MarkDirty() { _nextScanStart = 0f; _failedUntil.Clear(); }

        // ─────────────────────────── API de lectura (fases 2-4) ───────────────────────────
        public static IReadOnlyDictionary<string, SceneModelInfo> Catalog => _catalog;
        public static int Count => _catalog.Count;

        // Agregado CACHEADO (zona → categoría → modelos). Antes cada método recorría los MILES de modelos del
        // catálogo, y el menú los llamaba varias veces por frame → laggeaba muchísimo con 4000+. Ahora se
        // reconstruye solo cuando el catálogo CRECE (throttle 0.5 s) y las consultas son O(1)/O(k).
        private static readonly SortedDictionary<string, SortedDictionary<string, List<SceneModelInfo>>> _agg
            = new SortedDictionary<string, SortedDictionary<string, List<SceneModelInfo>>>(StringComparer.OrdinalIgnoreCase);
        private static List<string> _aggZones = new List<string>();
        private static bool _aggDirty = true;
        private static float _aggBuilt = -999f;
        private static int _aggregateRevision;

        internal static int AggregateRevision
        {
            get { RebuildAggIfNeeded(); return _aggregateRevision; }
        }

        private static void MarkAggDirty() => _aggDirty = true;

        // Source IDs still point to the exact scene. Display each visual only
        // once, in its own biome even if another scene borrows or recolors it.
        private static readonly (string zone, string[] tags)[] Biomes =
        {
            ("labyrinth", new[] { "labyrinth", "laby", "terrarium", "labvalley" }),
            ("dreamland", new[] { "dreamland", "sanctuary", "slumber" }),
            ("conservatory", new[] { "conservatory", "ranchhouse", "greenhouse" }),
            ("fields", new[] { "fields", "rainbowfield" }),
            ("ember", new[] { "gorge", "embervalley", "lava", "magma", "volcan" }),
            ("starlight", new[] { "strand", "starlight" }),
            (Bluffs, new[] { "bluffs", "powderfall", "glacier", "snow", "auroraice", "icebush", "iceshard", "icefireflower" }),
        };
        private static readonly Dictionary<string, string> Home = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<string>> MenuGroups = new();
        private static readonly Dictionary<(string, string, string[]), List<string>> Ordered = new();
        private static readonly Dictionary<string, int> ZoneCounts = new();
        private static readonly List<string> Empty = new();

        private static string HomeZone(string key)
        {
            if (Home.TryGetValue(key, out var cached)) return cached;
            foreach (var (zone, tags) in Biomes)
                foreach (string tag in tags)
                    if (key.Contains(tag, StringComparison.OrdinalIgnoreCase)) return Home[key] = zone;
            return Home[key] = null;
        }

        internal const string AllZones = "allZones";
        internal const string Bluffs = "bluffs";
        private static bool _reportedBluffs;
        private const string Transitions = "transitions";
        internal const string AllCategories = "*";
        private static readonly Dictionary<string, List<SceneModelInfo>> WholeZone = new();
        private static readonly List<string> Unfiltered = new() { AllCategories };
        private static readonly Dictionary<string, SceneModelInfo> Representatives = new(StringComparer.Ordinal);

        private static string Family(string key)
        {
            // The suffix is a stable save key for a different material or mesh.
            int suffix = key.LastIndexOf(" · ", StringComparison.Ordinal);
            return suffix > 0 && suffix + 11 == key.Length ? key.Substring(0, suffix) : key;
        }

        private static bool IsTransition(string zone) =>
            zone.Contains("Transition", StringComparison.OrdinalIgnoreCase) ||
            zone.Contains("Entrance", StringComparison.OrdinalIgnoreCase) ||
            zone.Contains("Entry", StringComparison.OrdinalIgnoreCase) ||
            zone.EndsWith("Gate", StringComparison.OrdinalIgnoreCase) ||
            zone.EndsWith("Hallway", StringComparison.OrdinalIgnoreCase);

        internal static string MenuOwner(SceneModelInfo model)
        {
            if (model.MenuZone != null) return model.MenuZone;
            return model.MenuZone = IsTransition(model.Zone) ? Transitions : ZoneGroupId(model.Zone);
        }

        // Only prefer a biome if this visual is actually present in that biome.
        // A copied model in a transition must never displace its original.
        private static int Rank(SceneModelInfo model)
        {
            string owner = MenuOwner(model);
            if (owner == Transitions) return 3;
            if (owner == HomeZone(model.MenuFamily)) return 0;
            if (owner == "zoneNativeProps") return 2;
            return 1;
        }

        private static bool Prefer(SceneModelInfo model, SceneModelInfo old)
        {
            int cmp = SceneLiquids.IsSurface(old.Key).CompareTo(SceneLiquids.IsSurface(model.Key));
            if (cmp == 0) cmp = Rank(model).CompareTo(Rank(old));
            if (cmp == 0) cmp = model.Key.Length.CompareTo(old.Key.Length);
            if (cmp == 0) cmp = string.CompareOrdinal(model.Key, old.Key);
            if (cmp == 0) cmp = string.CompareOrdinal(model.Zone, old.Zone);
            return cmp < 0;
        }

        internal static SceneModelInfo Representative(SceneModelInfo info)
        {
            if (info?.MenuIdentity == null) return info;
            return Representatives.GetValueOrDefault(info.MenuIdentity, info);
        }

        private static void AddToMenu(string zone, SceneModelInfo model)
        {
            if (!WholeZone.TryGetValue(zone, out var all)) WholeZone[zone] = all = new();
            all.Add(model);
            ZoneCounts[zone] = all.Count;
            if (!_agg.TryGetValue(zone, out var cats))
                _agg[zone] = cats = new SortedDictionary<string, List<SceneModelInfo>>(StringComparer.OrdinalIgnoreCase);
            if (!cats.TryGetValue(model.Category, out var models))
                cats[model.Category] = models = new List<SceneModelInfo>();
            models.Add(model);
        }

        private static int _visibleCount;
        internal static int VisibleCount { get { RebuildAggIfNeeded(); return _visibleCount; } }

        private static void RebuildAggIfNeeded()
        {
            if (!_aggDirty || (_aggZones.Count > 0 && Time.realtimeSinceStartup - _aggBuilt < .5f)) return;
            if (_nativeCursor != null && _aggZones.Count > 0) return;
            _aggDirty = false;
            _aggBuilt = Time.realtimeSinceStartup;
            _agg.Clear();
            MenuGroups.Clear();
            ZoneCounts.Clear();
            WholeZone.Clear();
            Ordered.Clear();
            var index = NativeSceneLoader.Index;
            Representatives.Clear();
            var nativeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var families = new Dictionary<string, List<SceneModelInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in _catalog.Values)
            {
                if (m == null) continue;
                m.MenuFamily ??= Family(m.Key);
                m.MenuLabel = NaturalNodes.IsNode(m.Zone,m.Key)?NaturalNodes.Title(m.Key):null;
                var source = index?.Find(m.Zone, m.Key);
                string fingerprint = source?.Fingerprint;
                if (source != null) nativeKeys.Add(m.Key);
                // Ignore the scene-specific classification of the same visual.
                // Preserve independent interactive, solid and grower definitions.
                m.MenuIdentity = SceneLiquids.IsVolume(m.Key) ? "liquid/" + m.Key :
                    !string.IsNullOrEmpty(fingerprint) ? "id/" + fingerprint :
                    ConsumableCatalog.IsConsumableZone(m.Zone) || m.Zone == SceneSolidTool.Zone
                        ? m.Zone + "/" + m.Key : "name/" + m.Key;
                if (!Representatives.TryGetValue(m.MenuIdentity, out var other) || Prefer(m, other))
                    Representatives[m.MenuIdentity] = m;
            }
            foreach (var m in Representatives.Values)
            {
                var source = index?.Find(m.Zone, m.Key);
                if (source == null && nativeKeys.Contains(m.Key) && m.Zone != SceneSolidTool.Zone &&
                    !ConsumableCatalog.IsConsumableZone(m.Zone)) continue;
                // A name is not an origin. Only identical visuals share a representative.
                string owner = MenuOwner(m);
                AddToMenu(owner, m);
                AddToMenu(AllZones, m);
                if (source == null) continue;
                if (!families.TryGetValue(m.MenuFamily, out var variants))
                    families[m.MenuFamily] = variants = new List<SceneModelInfo>();
                variants.Add(m);
            }
            foreach (var variants in families.Values)
            {
                if (variants.Count == 1) { variants[0].MenuLabel = variants[0].MenuFamily; continue; }
                variants.Sort((a,b) => string.CompareOrdinal(a.MenuIdentity, b.MenuIdentity));
                for (int i = 0; i < variants.Count; i++)
                    variants[i].MenuLabel = $"[{i + 1}] {variants[i].MenuFamily}";
            }
            foreach (var pair in _agg)
            {
                WholeZone[pair.Key].Sort((a,b) => string.CompareOrdinal(a.DisplayName, b.DisplayName));
                var groups = MenuGroups[pair.Key] = new List<string> { AllCategories };
                foreach (string group in Groups)
                    foreach (var cat in pair.Value.Keys)
                        if (GroupOf(cat) == group) { groups.Add(group); break; }
                foreach (var list in pair.Value.Values)
                    list.Sort((a, b) => a.Key == b.Key ? string.CompareOrdinal(a.Zone, b.Zone) : string.CompareOrdinal(a.Key, b.Key));
            }
            _visibleCount = ZoneCounts.GetValueOrDefault(AllZones);
            _aggZones = new List<string>();
            if (_agg.ContainsKey(AllZones)) _aggZones.Add(AllZones);
            // Reserve the snow region while the incremental catalog is still being filled.
            if (!_nativeSeeded || _agg.ContainsKey(Bluffs)) _aggZones.Add(Bluffs);
            foreach (var (id, _) in ZoneMap)
                if (id != Bluffs && _agg.ContainsKey(id)) _aggZones.Add(id);
            if (_nativeSeeded && !_reportedBluffs)
            {
                _reportedBluffs = true;
                ModEntry.LogInfo($"[Catalog] Powderfall Bluffs: {ZoneCounts.GetValueOrDefault(Bluffs)} modelos únicos en el menú.");
            }
            foreach (string id in _agg.Keys)
                if (!_aggZones.Contains(id)) _aggZones.Add(id);
            _aggregateRevision++;
        }

        // ── Unificación de zonas (display) ── mapea las raíces internas del juego (gully, george, gorge, etc.) a
        // las 7 zonas REALES. Solo afecta el MENÚ (agregación + nombres visibles); la identidad de cada modelo y la
        // carga a disco siguen usando su Zone cruda. Portado del build nuevo, funciones puras (no tocan la carga).
        private static readonly (string id, string[] keys)[] ZoneMap =
        {
            ("conservatory", new[]{ "gully", "dentransition", "poolstransition", "digsitetransition", "archwaytransition", "conservat", "hobsonranch", "playerranch", "ranch" }),
            ("fields",       new[]{ "fields", "rainbow" }),
            ("ember",        new[]{ "gorge", "ember", "lavadepths" }),
            ("starlight",    new[]{ "starlight", "strand", "beach", "coast" }),
            (Bluffs,         new[]{ "bluffs", "powderfall", "powder", "tundra", "snow", "frost" }),
            ("labyrinth",    new[]{ "labyrinth", "grey", "gray", "maze" }),
            ("dreamland",    new[]{ "dreamland", "dream", "sanctuary", "nimble", "slumber" }),
        };

        public static string ZoneGroupId(string zone)
        {
            if (string.IsNullOrEmpty(zone)) return "other";
            if (zone == AllZones || zone == Transitions) return zone;
            if (zone.StartsWith("zoneBluffs", StringComparison.OrdinalIgnoreCase) ||
                zone.StartsWith("zonePowderfall", StringComparison.OrdinalIgnoreCase)) return Bluffs;
            if (ConsumableCatalog.IsConsumableZone(zone)) return ConsumableCatalog.MenuZoneId;
            string z = zone.ToLowerInvariant();
            foreach (var (id, keys) in ZoneMap)
                foreach (var k in keys)
                    if (z.Contains(k)) return id;
            return zone;
        }

        public static string ZoneDisplay(string groupId)
        {
            switch (groupId)
            {
                case AllZones: return Loc.T("zone_all");
                case Transitions: return Loc.T("zone_transitions");
                case "conservatory": return Loc.T("zone_conservatory");
                case "fields":       return Loc.T("zone_fields");
                case "ember":        return Loc.T("zone_ember");
                case "starlight":    return Loc.T("zone_starlight");
                case Bluffs:       return Loc.T("zone_bluffs");
                case "labyrinth":    return Loc.T("zone_labyrinth");
                case "dreamland":    return Loc.T("zone_dreamland");
                case "consumables":  return Loc.T("zone_consumables");
                case SceneSolidTool.Zone: return Loc.T("zone_solids");
                case "zoneNativeGadgets": return Loc.Current == Loc.Lang.ES ? "Gadgets decorativos" : "Decorative gadgets";
                case "zoneNativeProps": return Loc.Current == Loc.Lang.ES ? "Otros modelos nativos" : "Other native models";
                default:             return PrettyInternal(groupId);
            }
        }

        private static string PrettyInternal(string zone)
        {
            if (string.IsNullOrEmpty(zone)) return zone;
            string s = zone.StartsWith("zone", StringComparison.OrdinalIgnoreCase) ? zone.Substring(4) : zone;
            s = s.Replace("_", " ").Trim();
            if (s.IndexOf("Transition", StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T("zone_transitions");
            return s.Length == 0 ? zone : s;
        }

        /// <summary>Nombre de zona legible (traducido) para el menú. Acepta id de grupo o raíz interna legacy.</summary>
        public static string PrettyZone(string zone)
        {
            return ZoneDisplay(!string.IsNullOrEmpty(zone) && IsTransition(zone) ? Transitions : ZoneGroupId(zone));
        }

        // ── Compat con el build nuevo (la GUI/manager nuevos los llaman) sin cambiar la carga de modelos VIEJA ──
        // LastSpawnOwned queda false → el manager nuevo no dispara el swap disco→vivo (el viejo no lo tenía).
        /// <summary>True si el ÚLTIMO Spawn salió de la copia PROPIA de disco (aproximada) en vez de la instancia
        /// VIVA del juego. El manager lo usa para marcar BuiltFromDisk y cambiarla sola al material VIVO cuando la
        /// zona cargue → es lo que antes había que forzar a mano con "Actualizar texturas".</summary>
        public static bool LastSpawnOwned { get; private set; }
        // ── DIAG [MatCmp]: compara el MATERIAL del clon VIVO contra el RECONSTRUIDO de disco ────────────────────
        // Se llama en el swap disco→vivo, el único instante en que ambos existen a la vez. Como el [Verify] ya
        // probó que los .scmat/.scstex están TODOS en disco, el problema tiene que estar en cómo se RE-APLICAN al
        // reconstruir. Esto vuelca, propiedad por propiedad, qué textura/valor difiere → fix dirigido, sin adivinar.
        private static int _matCmpDiag = 4;
        private static readonly HashSet<string> _matCmpDone = new HashSet<string>();

        internal static void CompareLiveVsDisk(GameObject live, GameObject disk)
        {
            if (_matCmpDiag <= 0 || live == null || disk == null) return;
            try
            {
                string k = null; try { k = live.name; } catch { }
                if (k != null) { if (_matCmpDone.Contains(k)) return; _matCmpDone.Add(k); }

                Renderer lr = null, dr = null;
                try { var a = live.GetComponentsInChildren<Renderer>(true); if (a != null && a.Length > 0) lr = a[0]; } catch { }
                try { var b = disk.GetComponentsInChildren<Renderer>(true); if (b != null && b.Length > 0) dr = b[0]; } catch { }
                if (lr == null || dr == null) return;
                Material lm = null, dm = null;
                try { lm = lr.sharedMaterial; } catch { }
                try { dm = dr.sharedMaterial; } catch { }
                if (lm == null || dm == null) return;
                _matCmpDiag--;

                string ls = "?", ds = "?";
                try { ls = lm.shader != null ? lm.shader.name : "null"; } catch { }
                try { ds = dm.shader != null ? dm.shader.name : "null"; } catch { }
                ModDiagnostics.Log($"[MatCmp] '{k}' shader vivo='{ls}' disco='{ds}' {(ls == ds ? "IGUAL" : "¡DISTINTO!")}");

                // TEXTURAS: recorrer las propiedades de textura del shader vivo y comparar una por una.
                try
                {
                    var names = lm.GetTexturePropertyNames();
                    int same = 0, missing = 0, sizeDiff = 0;
                    foreach (var pn in names)
                    {
                        Texture lt = null, dt = null;
                        try { lt = lm.GetTexture(pn); } catch { }
                        try { if (dm.HasProperty(pn)) dt = dm.GetTexture(pn); } catch { }
                        if (lt == null && dt == null) continue;
                        if (lt != null && dt == null)
                        {
                            missing++;
                            if (missing <= 4) ModDiagnostics.Log($"[MatCmp]   FALTA textura en disco: {pn} (vivo {lt.width}x{lt.height})");
                            continue;
                        }
                        if (lt != null && dt != null)
                        {
                            if (lt.width != dt.width || lt.height != dt.height)
                            { sizeDiff++; if (sizeDiff <= 4) ModDiagnostics.Log($"[MatCmp]   tamano distinto: {pn} vivo={lt.width}x{lt.height} disco={dt.width}x{dt.height}"); }
                            else same++;
                        }
                    }
                    ModDiagnostics.Log($"[MatCmp]   texturas: iguales={same} faltantes={missing} tamanoDistinto={sizeDiff}");
                }
                catch { }

                // Keywords: si difieren, el shader toma otro camino (features prendidas/apagadas) → se ve distinto.
                try
                {
                    string lk = string.Join("|", lm.shaderKeywords), dk = string.Join("|", dm.shaderKeywords);
                    if (lk != dk)
                    {
                        ModDiagnostics.Log($"[MatCmp]   keywords VIVO =[{lk}]");
                        ModDiagnostics.Log($"[MatCmp]   keywords DISCO=[{dk}]  ¡DISTINTO!");
                    }
                    else ModDiagnostics.Log("[MatCmp]   keywords IGUALES");
                }
                catch { }

                // renderQueue: si no coincide, puede dibujarse en el orden equivocado (transparencias raras).
                try { if (lm.renderQueue != dm.renderQueue) ModDiagnostics.Log($"[MatCmp]   renderQueue vivo={lm.renderQueue} disco={dm.renderQueue}  ¡DISTINTO!"); } catch { }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.CompareLiveVsDisk", ex); }
        }
        // Compensación de ramp por altura del build nuevo: NO-OP → los modelos se ven EXACTAMENTE como en el viejo.
        internal static void ApplyHeightRampOffset(GameObject go, float deltaY) { }

        public static List<string> GetZones()
        {
            ConsumableCatalog.RegisterIndex();
            SceneSolidTool.RegisterIndex();
            RebuildAggIfNeeded();
            return _aggZones;
        }

        internal static List<string> GetGroups(string zone)
        {
            RebuildAggIfNeeded();
            return MenuGroups.GetValueOrDefault(zone, Empty);
        }

        internal static List<string> CategoriesIn(string zone, string group, string[] order)
        {
            RebuildAggIfNeeded();
            if (group == AllCategories && order.Length!=0) return Unfiltered;
            if (Ordered.TryGetValue((zone, group, order), out var list)) return list;
            if (!_agg.TryGetValue(zone, out var cats)) return Empty;
            list = new List<string>();
            if(order.Length==0)list.Add(AllCategories);
            foreach (string c in order) if (cats.ContainsKey(c) && GroupOf(c) == group) list.Add(c);
            foreach (string c in cats.Keys) if ((group==AllCategories || GroupOf(c)==group) && !list.Contains(c)) list.Add(c);
            return Ordered[(zone, group, order)] = list;
        }

        private static readonly List<SceneModelInfo> _emptyModels = new List<SceneModelInfo>();

        public static List<SceneModelInfo> GetModels(string zone, string category)
        {
            RebuildAggIfNeeded();
            if (category == AllCategories) return WholeZone.GetValueOrDefault(zone, _emptyModels);
            if (_agg.TryGetValue(zone, out var cats) && cats.TryGetValue(category, out var list))
                return list;
            return _emptyModels;
        }

        internal static IEnumerable<SceneModelInfo> EnumerateZoneModels(string zone)
        {
            RebuildAggIfNeeded();
            if (string.IsNullOrEmpty(zone) || !_agg.TryGetValue(zone, out var categories)) yield break;
            foreach (var models in categories.Values)
                foreach (var model in models) yield return model;
        }

        /// <summary>Cuántos modelos únicos hay en una zona.</summary>
        public static int CountInZone(string zone)
        {
            RebuildAggIfNeeded();
            return ZoneCounts.GetValueOrDefault(zone);
        }

        /// <summary>Cuántos hay en una zona+categoría (para los contadores del menú).</summary>
        public static int CountInZoneCategory(string zone, string category)
        {
            RebuildAggIfNeeded();
            return (_agg.TryGetValue(zone, out var cats) && cats.TryGetValue(category, out var l)) ? l.Count : 0;
        }

        /// <summary>Abrir en una zona real y mantener la vista global como opción.</summary>
        public static string DefaultZone()
        {
            RebuildAggIfNeeded();
            if (ZoneCounts.ContainsKey("fields")) return "fields";
            string best = null; int bestN = -1;
            foreach (var z in _aggZones)
            {
                if (z == AllZones) continue;
                int n = CountInZone(z);
                if (n == 0) continue;
                if (n > bestN) { bestN = n; best = z; }
            }
            return best;
        }

        public static SceneModelInfo FindModel(string zone, string key)
        {
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return null;
            var info = FindExactModel(zone, key);
            if (info != null) return info;
            // Resolve by exact native ID while the UI is still being populated.
            if (NativeSceneLoader.Index?.Find(zone, key) != null)
            {
                TryAddIndexEntry(zone, key, Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, Classify(key)));
                return FindExactModel(zone, key);
            }
            if (ConsumableCatalog.IsConsumableZone(zone)) return ConsumableCatalog.ResolveSaved(key);
            if (SceneSolidTool.IsPrimitive(zone, key))
            {
                SceneSolidTool.RegisterIndex();
                return FindExactModel(zone, key);
            }
            // Fallback: saves viejos guardaron la key fusionada (ej "rockFields") antes de separar variantes.
            // Buscar la primera variante cuya key empiece con la guardada (ej "rockFields04").
            SceneModelInfo best = null;
            foreach (var m in _catalog.Values)
                if (m.Zone == zone && m.Key.StartsWith(key, StringComparison.Ordinal))
                {
                    if (best == null || string.CompareOrdinal(m.Key, best.Key) < 0) best = m;
                }
            return best;
        }

        internal static SceneModelInfo FindExactModel(string zone, string key) =>
            _catalog.TryGetValue(zone + "/" + key, out var info) ? info : null;

        // ─────────────────────────── clonado (spawn de un modelo) ───────────────────────────
        // Raíz INACTIVA persistente donde instanciamos + limpiamos antes de activar. Estar bajo un padre
        // inactivo evita que corran los Awake/OnEnable de la lógica del juego del clon (region members, etc.)
        // hasta que lo dejamos limpio. DontDestroyOnLoad para reutilizarla entre escenas.
        private static Transform _staging;

        private static Transform Staging()
        {
            if (_staging != null) return _staging;
            var go = new GameObject("SCS_SceneBuilder_Staging");
            go.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(go);
            _staging = go.transform;
            return _staging;
        }

        // Copias persistentes (inactivas, DontDestroyOnLoad) de los modelos que el jugador usó, para poder
        // spawnearlos aunque su zona ya no esté cargada (guardado/restauración entre zonas).
        private static readonly Dictionary<string, GameObject> _parked = new Dictionary<string, GameObject>();

        private static string ParkKey(SceneModelInfo info) => info.Zone + "/" + info.Key;

        /// <summary>Si hay Sample vivo y aún no hay copia persistente, crea una (inactiva). No lagea: 1 Instantiate.</summary>
        private static void EnsureParked(SceneModelInfo info)
        {
            try
            {
                if (info == null || !Alive(info.Sample) || NativeSceneLoader.Index?.Find(info.Zone, info.Key) != null) return;
                string k = ParkKey(info);
                if (_parked.TryGetValue(k, out var existing) && existing != null) return;
                var copy = UnityEngine.Object.Instantiate(info.Sample.gameObject, Staging());
                StripLogic(copy);
                copy.name = "SCSPark_" + info.Key;   // queda inactivo bajo Staging (DontDestroyOnLoad)
                _parked[k] = copy;
                // NOTA: acá NO horneamos a disco. Hornear el catálogo entero (miles de modelos) lagea y es
                // inútil. Solo se hornea lo que el jugador COLOCA (SceneBuilderManager.PlaceAndSave) o lo que
                // guarda a mano con el botón (SaveDetectedToDisk) → rápido y persiste entre sesiones.
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.EnsureParked", ex); }
        }

        /// <summary>Aparca una copia viva de un modelo que NO se puede hornear a disco (malla no legible: vallas y
        /// similares). Lo llama el store cuando agota los reintentos de horneado. Así el modelo sigue siendo
        /// colocable el resto de la sesión aunque te alejes de su zona.</summary>
        internal static void ParkFromLive(string zone, string key)
        {
            var info = FindModel(zone, key);
            if (info == null) return;
            if (!Alive(info.Sample)) { QueueLiveLookup(info); return; }
            EnsureParked(info);
        }

        // ─────────────────── hooks para persistencia en disco (SceneModelStore) ───────────────────
        /// <summary>Raíz inactiva DontDestroyOnLoad donde el store reconstruye los modelos horneados.</summary>
        public static Transform StagingRoot() => Staging();

        /// <summary>Crea (si falta) una entrada de catálogo desde el disco, sin instancia viva. Así el menú
        /// muestra TODO lo detectado en sesiones anteriores aunque su zona no esté cargada.</summary>
        public static void SeedFromDisk(string zone, string key, string category)
        {
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return;
            string ckey = zone + "/" + key;
            if (_catalog.ContainsKey(ckey)) return;
            _catalog[ckey] = new SceneModelInfo
            {
                Key = key,
                Zone = zone,
                // La categoría persistida en index.dat/.scsm se IGNORA a propósito: es puramente
                // organizativa (se deriva del nombre) y quedó congelada con la clasificación vieja,
                // donde p.ej. las montañas caían en "Suelos". Reclasificar acá hace que las
                // subcategorías nuevas apliquen a todo lo ya guardado sin re-hornear nada.
                Category = ConsumableCatalog.IsConsumableZone(zone) ? ConsumableCatalog.Category(key) :
                    zone == SceneSolidTool.Zone && !string.IsNullOrEmpty(category) ? category :
                    Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, Classify(key)),
                Count = 0,
                Sample = null,
                SamplePath = null,
                ParkQueued = true,   // ya persistido: no re-encolar para hornear
            };
            MarkAggDirty();
        }

        /// <summary>Registra una copia persistente reconstruida desde disco como fuente spawneable.</summary>
        public static void InstallParked(string zone, string key, GameObject go)
        {
            if (go == null || string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return;
            string ckey = zone + "/" + key;
            // Reemplazar la copia anterior (compartida) por la nueva (propia): destruir la vieja para no filtrar.
            if (_parked.TryGetValue(ckey, out var old) && old != null && old != go)
                { try { UnityEngine.Object.Destroy(old); } catch { } }
            _parked[ckey] = go;
            if (_catalog.TryGetValue(ckey, out var info)) info.ParkQueued = true;
        }

        /// <summary>True si ya hay copia persistente (en memoria) de ese modelo.</summary>
        public static bool IsParked(string zone, string key)
            => _parked.TryGetValue(zone + "/" + key, out var g) && g != null;

        internal static bool NativeCatalogReady => _nativeSeeded;

        internal static void SaveNativeCatalog()
        {
            if (!_nativeSeeded) return;
            _aggBuilt = -999f;
            RebuildAggIfNeeded();
            IEnumerable<SceneModelInfo> Visible()
            {
                if (!_agg.TryGetValue(AllZones, out var cats)) yield break;
                foreach (var list in cats.Values)
                    foreach (var model in list) yield return model;
            }
            NativeSceneLoader.SaveCatalog(Visible());
        }

        public static int SaveDetectedToDisk()
        {
            int n = 0;
            try
            {
                SceneModelStore.Cache.Resume();
                ResetAutoBake();
                // Solo lo CARGADO ahora (Sample VIVO). Se encola para hornear EN SEGUNDO PLANO (sin freeze).
                foreach (var info in _catalog.Values)
                {
                    if (info == null || SceneModelStore.HasBaked(info.Zone, info.Key)) continue;
                    if (!NativeSceneLoader.TryRetained(info, out var obj))
                    {
                        if (!Alive(info.Sample)) continue;
                        obj = info.Sample.gameObject;
                    }
                    SceneModelStore.QueueBake(info, obj, placed: true);
                    n++;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.SaveDetectedToDisk", ex); }
            ModEntry.LogInfo($"[Store] Guardar zonas: {n} modelos encolados (en segundo plano).");
            return n;
        }

        /// <summary>Botón "Actualizar texturas": re-captura (con cámara) las texturas de TODO lo cargado, EN
        /// SEGUNDO PLANO (sin freeze). Al terminar aplica a lo colocado + previews (ApplyTextureRefresh).</summary>
        public static int RefreshTexturesLoaded()
        {
            int n = 0;
            try
            {
                if (SceneModelStore.Working) return 0;
                SceneModelStore.BeginTextureRefresh();
                // SOLO re-capturar lo que está COLOCADO (lo que puede tener texturas rotas), no las miles del catálogo.
                // Antes re-capturaba TODO lo cargado (cientos/miles) → tardaba un montón y aplicaba recién al final.
                var placed = SceneBuilderManager.PlacedKeys();
                foreach (var ck in placed)
                {
                    int i = ck.IndexOf('/'); if (i <= 0) continue;
                    var info = FindModel(ck.Substring(0, i), ck.Substring(i + 1));
                    if (info == null || !Alive(info.Sample)) continue;   // su zona debe estar cargada (sample vivo)
                    SceneModelStore.QueueRefreshMaterialsOf(info.Sample.gameObject, ck);
                    n++;
                }
                if (SceneModelStore.Working) SceneModelStore.RequestRefreshApply();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.RefreshTexturesLoaded", ex); }
            ModEntry.LogInfo($"[Store] Actualizar texturas: {n} modelos encolados (en segundo plano).");
            return n;
        }

        /// <summary>Aplica las texturas nuevas a lo YA colocado + previews (lo llama el store al terminar el
        /// refresh en segundo plano): tira las copias propias viejas, re-spawnea lo colocado, regenera miniaturas.</summary>
        public static void ApplyTextureRefresh(HashSet<string> refreshed)
        {
            try
            {
                if (refreshed == null || refreshed.Count == 0)
                {
                    ModEntry.LogInfo("[Store] Refresh: nada cambió — no-op.");
                    return;
                }

                SceneBuilderManager.RespawnMatching(refreshed);
                ModEntry.LogInfo($"[Store] {refreshed.Count} modelo(s) con dependencias actualizadas, en cola de validación.");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.ApplyTextureRefresh", ex); }
        }

        internal static int WipeDownloadedAssets()
        {
            try
            {
                int count = SceneModelStore.DeleteAll();
                ModEntry.LogInfo($"[Store] Caché vaciada ({count} modelos). Guardado automático en pausa.");
                return count;
            }
            finally
            {
                NativeSceneLoader.Reset();
                OwnedAssetCache.Limpiar();
                ClearParkedCopies();
                SceneThumbnailRenderer.ClearMemory();
                _autoBakeIntentados.Clear();
                _autoBakeKeys.Clear();
                _failedUntil.Clear();
                _ghostReported.Clear();
                ResetLiveLookups();
                var removed = new List<string>();
                foreach (var pair in _catalog)
                {
                    var info = pair.Value;
                    if (info.ParkQueued && !Alive(info.Sample) && info.SamplePath == null)
                        removed.Add(pair.Key);
                    info.ParkQueued = false;
                }
                foreach (var key in removed)
                {
                    _catalog.Remove(key);
                }
                _nativeCursor?.Dispose();
                _nativeCursor = null;
                _nativeSeeded = false;
                _reportedBluffs = false;
                _aggBuilt = -999f;
                MarkAggDirty();
                SceneBuilderManager.RespawnAll();
                SceneBuilderManager.RequestSpawnRebuild();
            }
        }

        /// <summary>Hornea a disco un modelo aunque no hayas visitado su zona (vivo, parked o Addressables).</summary>
        internal static bool EnsureExported(string zone, string key)
        {
            if (SceneSolidTool.IsPrimitive(zone, key)) return true;
            if (ConsumableCatalog.IsConsumableZone(zone) && ConsumableCatalog.IsPortableNative(key)) return true;
            if (SceneModelStore.HasUsableBake(zone, key)) return true;
            var info = FindModel(zone, key);
            if (info == null)
            {
                SeedFromDisk(zone, key, Classify(key));
                info = FindModel(zone, key);
            }
            if (info == null) return false;

            GameObject src = SceneBuilderManager.FindLiveObject(zone, key, out var scale);
            bool destroy = false;
            if (src == null)
            {
                try { src = SourceFor(info, out _); } catch { src = null; }
                scale = Vector3.one;
            }
            if (src == null)
            {
                var indexed = CatalogIndex.Find(zone, key) ?? CatalogIndex.FindByKey(key)
                    ?? new CatalogIndex.Entry { Zone = zone, Key = key, Address = key, InternalId = key };
                var prefab = VerifiedPrefabCache.GetBlocking(indexed);
                if (prefab != null)
                {
                    src = UnityEngine.Object.Instantiate(prefab);
                    src.SetActive(true);
                    destroy = true;
                }
            }
            if (src == null) return false;
            try { SceneModelStore.BakeToDiskOnly(info, src, scale, forExport: true); }
            finally
            {
                if (destroy && src != null) { try { UnityEngine.Object.Destroy(src); } catch { } }
            }
            return SceneModelStore.HasUsableBake(zone, key);
        }

        /// <summary>Destruye copias parkeadas (en memoria) y las saca del registro. SourceFor las rehace bajo
        /// demanda: desde la instancia viva (zona cargada) o desde disco con la textura nueva.
        /// Si <paramref name="onlyKeys"/> es null borra TODAS; si no, solo las de esas claves "zona/key"
        /// (para "Actualizar texturas": no tocar las copias de zonas que no se re-capturaron).</summary>
        private static void ClearParkedCopies(HashSet<string> onlyKeys = null)
        {
            try
            {
                if (onlyKeys == null)
                {
                    foreach (var kv in _parked)
                        if (kv.Value != null) { try { UnityEngine.Object.Destroy(kv.Value); } catch { } }
                    _parked.Clear();
                    return;
                }
                var toRemove = new List<string>();
                foreach (var kv in _parked)
                    if (onlyKeys.Contains(kv.Key))
                    {
                        if (kv.Value != null) { try { UnityEngine.Object.Destroy(kv.Value); } catch { } }
                        toRemove.Add(kv.Key);
                    }
                foreach (var k in toRemove) _parked.Remove(k);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.ClearParkedCopies", ex); }
        }

        /// <summary>True si el Transform sigue VIVO (no destruido). CLAVE: en Il2Cpp comparar con null NO respeta
        /// de forma fiable el "fake-null" de Unity para objetos ya destruidos (p. ej. al descargarse una zona
        /// lejana) → un Sample colgado hacía que clonar/hornear diera basura. Verificamos accediendo al gameObject.</summary>
        internal static bool Alive(Transform t)
        {
            try { return t != null && t.gameObject != null; }
            catch { return false; }
        }

        private static bool HasVisibleRenderer(GameObject go)
        {
            if (go == null) return false;
            try
            {
                var rends = go.GetComponentsInChildren<Renderer>(true);
                if (rends == null) return false;
                for (int i = 0; i < rends.Length; i++)
                    if (rends[i] != null && rends[i].enabled) return true;
            }
            catch { }
            return false;
        }

        /// <summary>La referencia nativa del mapa identifica una variante concreta. Las partidas
        /// anteriores pueden resolverla por zona y clave cuando no hay una copia local o una muestra viva.</summary>
        private const string NativeTemplate = "CRB.NativeSceneTemplate";
        // Templates belong to CRB, remain inactive, and are keyed by the exact native variant.
        // Prepare once instead of enumerating LODs and building mesh colliders on every copy.
        private static readonly HashSet<int> SolidTemplates=new();
        internal static void ForgetSolidTemplates()=>SolidTemplates.Clear();
        private static bool PrepareSolidTemplate(GameObject src,SceneModelInfo info)
        {
            if(IsBush(info) || SceneLiquids.IsSurface(info.Key) ||
               Gadgets.InteractiveProps.IsBarrier(info.Zone,info.Key))return false;
            int id=src.GetInstanceID();
            if(SolidTemplates.Contains(id))return true;
            EnsurePlacedColliders(src,info);
            if(!HasSolidCollider(src))return false;
            SolidTemplates.Add(id);
            return true;
        }
        internal static GameObject SourceFor(SceneModelInfo info, out string address, string nativeId = null)
        {
            address = null;
            LastSpawnOwned = false;
            if (info == null) return null;
            string ck = ParkKey(info);

            if (ConsumableCatalog.IsConsumableZone(info.Zone))
            {
                var crop = ConsumableCatalog.Source(info.Key, out address);
                if (crop != null || ConsumableCatalog.IsKnown(info.Key)) return crop;
                // Las versiones antiguas guardaban algunos props decorativos en esta zona.
                var legacyProp = SceneModelStore.ReconstructNow(info.Zone, info.Key);
                LastSpawnOwned = legacyProp != null;
                return legacyProp;
            }
            if (SceneSolidTool.IsPrimitive(info.Zone, info.Key))
            {
                LastSpawnOwned = true;
                return SceneSolidTool.Template(info.Key);
            }

            var source = NativeSceneLoader.Index?.Find(info.Zone, info.Key, nativeId) ??
                NativeSceneLoader.Index?.Find(info.Zone, info.Key);
            if (source?.Prefab == true)
            {
                var prefabSource = NativeSceneLoader.Prefab(source, info.Key);
                if (prefabSource != null)
                {
                    address = VerifiedPrefabCache.LastKey ?? source.Guid;
                    return prefabSource;
                }
                if (!SceneModelStore.HasBaked(info.Zone, info.Key)) return null;
            }
            if (NativeSceneLoader.TrySource(info.Zone, info.Key, nativeId, out var original))
            {
                address = NativeTemplate;
                return original;
            }
            if (Alive(info.Sample) && HasVisibleRenderer(info.Sample.gameObject))
                return info.Sample.gameObject;
            if (_parked.TryGetValue(ck, out var owned) && owned != null && HasVisibleRenderer(owned))
            { LastSpawnOwned = true; return owned; }

            var reconstructed = SceneModelStore.ReconstructNow(info.Zone, info.Key);
            if (reconstructed != null && HasVisibleRenderer(reconstructed))
            { _parked[ck] = reconstructed; LastSpawnOwned = true; return reconstructed; }

            var indexed = CatalogIndex.Find(info.Zone, info.Key) ?? CatalogIndex.FindByKey(info.Key);
            if (indexed == null)
            {
                indexed = new CatalogIndex.Entry
                {
                    Zone = info.Zone, Key = info.Key, Address = info.Key, InternalId = info.Key
                };
            }
            var prefab = VerifiedPrefabCache.GetOrRequest(indexed);
            if (prefab != null && HasVisibleRenderer(prefab))
            {
                address = VerifiedPrefabCache.LastKey ?? indexed.InternalId ?? indexed.Address ?? info.Key;
                return prefab;
            }

            QueueLiveLookup(info);
            DumpGhostFailure(info, ck);
            return null;
        }

        // Modelos cuyo fallo de ghost ya se reportó (una línea por modelo, no spam por frame).
        private static readonly HashSet<string> _ghostReported = new HashSet<string>();
        /// <summary>Modelo → momento hasta el que NO se vuelve a intentar el camino caro. Evita repetir el
        /// barrido de escena por cada modelo roto en cada frame.</summary>
        private static readonly Dictionary<string, float> _failedUntil = new Dictionary<string, float>();

        /// <summary>Cuando NO se puede dar un ghost, decir EXACTAMENTE en qué eslabón se cortó. Sin esto, clickear
        /// una valla simplemente no hacía nada y no había forma de saber por qué.</summary>
        private static void DumpGhostFailure(SceneModelInfo info, string ck)
        {
            try
            {
                if (!_ghostReported.Add(ck)) return;
                bool baked = SceneModelStore.HasBaked(info.Zone, info.Key);
                bool zoneLoaded = false;
                try
                {
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        var sc = SceneManager.GetSceneAt(i);
                        if (sc.isLoaded && ZoneGroupId(sc.name) == ZoneGroupId(info.Zone)) { zoneLoaded = true; break; }
                    }
                }
                catch { }
                ModEntry.LogInfo($"[Ghost] SIN FUENTE (aún) para '{info.Zone}/{info.Key}' (cat={info.Category}) → " +
                                 $"enDisco={baked} zonaCargada={zoneLoaded}. Se reintenta por Addressables/disco; no hay que visitar la zona.");
            }
            catch { }
        }

        // Legacy saves may name a mesh which has no catalog ID. Never enumerate
        // all Unity renderers synchronously for each failed placement retry.
        private static readonly Queue<SceneModelInfo> LiveRequests = new();
        private static readonly HashSet<string> LiveQueued = new(StringComparer.Ordinal);
        private static IEnumerator<Transform> _liveSearch;

        internal static void ResetLiveLookups()
        {
            _liveSearch?.Dispose();
            _liveSearch = null;
            LiveRequests.Clear();
            LiveQueued.Clear();
            _failedUntil.Clear();
        }

        private static void QueueLiveLookup(SceneModelInfo info)
        {
            string id = ParkKey(info);
            if (_failedUntil.TryGetValue(id, out float until) && Time.realtimeSinceStartup < until) return;
            if (LiveQueued.Add(id)) LiveRequests.Enqueue(info);
        }

        private static IEnumerable<Transform> SearchZone(SceneModelInfo info)
        {
            var stack = new Stack<Transform>();
            string wanted = ZoneGroupId(info.Zone);
            int scenes = SceneManager.sceneCount;
            bool indexed = NativeSceneLoader.Index?.ContainsZone(info.Zone) == true;
            for (int i = 0; i < scenes && i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || !scene.name.StartsWith("zone", StringComparison.OrdinalIgnoreCase)) continue;
                bool sameBiome = ZoneGroupId(scene.name) == wanted;
                if (!indexed && !sameBiome) continue;
                var roots = scene.GetRootGameObjects();
                foreach (var root in roots)
                {
                    if (root == null) continue;
                    string name = root.name;
                    if (!name.StartsWith("zone", StringComparison.OrdinalIgnoreCase)) continue;
                    if (indexed ? name != info.Zone : ZoneGroupId(name) != wanted) continue;
                    stack.Push(root.transform);
                }
                yield return null;
                while (stack.TryPop(out var node))
                {
                    if (node == null) continue;
                    string name = node.name;
                    if (name.StartsWith("SCS", StringComparison.Ordinal)) continue;
                    if (string.Equals(BaseKey(name), info.Key, StringComparison.OrdinalIgnoreCase) &&
                        node.GetComponentInChildren<MeshRenderer>(true) != null)
                    {
                        var lod = node.GetComponentInParent<LODGroup>();
                        yield return lod != null ? lod.transform : node;
                    }
                    int count = node.childCount;
                    for (int j = 0; j < count; j++)
                    {
                        if ((j & 31) == 0 && j != 0)
                        {
                            yield return null;
                            if (node == null || j >= node.childCount) break;
                            count = node.childCount;
                        }
                        stack.Push(node.GetChild(j));
                    }
                    yield return null;
                }
            }
        }

        private static void TickLiveLookup()
        {
            if (!LiveRequests.TryPeek(out var info)) return;
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 4000;
            try
            {
                _liveSearch ??= SearchZone(info).GetEnumerator();
                while (_liveSearch.MoveNext())
                {
                    var candidate = _liveSearch.Current;
                    if (!ReferenceEquals(candidate, null) && candidate != null && HasVisibleRenderer(candidate.gameObject))
                    {
                        info.Sample = candidate;
                        EnsureParked(info);
                        SceneBuilderManager.RequestSpawnRebuild();
                        break;
                    }
                    if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline) return;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.SearchZone", ex); }
            _liveSearch?.Dispose();
            _liveSearch = null;
            LiveRequests.Dequeue();
            string id = ParkKey(info);
            LiveQueued.Remove(id);
            if (!Alive(info.Sample)) _failedUntil[id] = Time.realtimeSinceStartup + 120f;
        }

        /// <summary>Encola el respaldo. Leer mallas, capturar texturas y escribir el archivo no es parte de colocar.</summary>
        public static void EnsureOwnedCopy(SceneModelInfo info)
        {
            if (info == null || !Alive(info.Sample)) return;
            if (SceneModelStore.HasBaked(info.Zone, info.Key)) return;
            SceneModelStore.QueueBake(info, info.Sample.gameObject, placed: true);
        }

        /// <summary>Hornea YA si hay muestra viva (captura de mapa). No bloquea si no hay geometría.</summary>
        internal static void BakeNowIfLive(SceneModelInfo info, bool forExport = false)
        {
            if (info != null && Alive(info.Sample))
                SceneModelStore.BakeToDiskOnly(info, info.Sample.gameObject, forExport: forExport);
        }

        /// <summary>True si HAY una instancia VIVA del modelo (su zona está cargada) → se puede clonar el material real.</summary>
        public static bool HasLiveSample(string zone, string key)
        {
            var info = FindModel(zone, key);
            return info != null && Alive(info.Sample);
        }

        /// <summary>Todo lo que está en el catálogo se puede elegir. La geometría se resuelve al spawnear
        /// (disco, Addressables, instancia viva) — no hay que visitar la zona ni pulsar Guardar.</summary>
        public static bool CanSpawn(SceneModelInfo info) =>
            info != null && !string.IsNullOrEmpty(info.Key);

        // Categorías que NO deben tener colisión al colocarse (plantas/agua): atravesables, como en el juego base.
        // Las ESTRUCTURAS, suelos, piedras, etc. SÍ llevan colisión (podés caminarlas/chocarlas).
        // OJO: al subdividir la vegetación en Arboles/Arbustos/Flores/Pasto/… la categoría "Vegetacion" dejó de
        // existir como subcategoría (ahora es un GRUPO), así que esto se resuelve por GRUPO — si no, todas las
        // plantas nuevas pasarían a tener colisión.
        private static readonly HashSet<string> NoCollisionCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Agua" };

        // Terreno caminable: carga PRIMERO y se hidrata aunque el jugador todavía no exista
        // (si no, al entrar a una zona custom te caes por el mapa). Incluye montañas/acantilados.
        private static readonly HashSet<string> FloorCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Suelos", "Caminos", "Plataformas", "Arena",
            "Montanas", "Acantilados", "Cuevas", "Escaleras", "Puentes"
        };

        /// <summary>True si el modelo es piso/montaña/terreno donde el jugador puede pararse.</summary>
        public static bool IsFloorCategory(SceneModelInfo info) => IsWalkableTerrain(info);

        /// <summary>Pisos, montañas, acantilados, cuevas, puentes y keys típicas de terreno.</summary>
        public static bool IsWalkableTerrain(SceneModelInfo info) => IsWalkableTerrain(info, info?.Key);

        internal static bool IsWalkableTerrain(SceneModelInfo info, string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            string cat = string.IsNullOrEmpty(info?.Category) ? Classify(key) : info.Category;
            if (NoCollisionCategories.Contains(cat) || GroupOf(cat) == "Vegetacion") return false;
            if (FloorCategories.Contains(cat)) return true;
            if (string.Equals(GroupOf(cat), "Terreno", StringComparison.OrdinalIgnoreCase)) return true;
            string s = key.ToLowerInvariant();
            return s.Contains("hill") || s.Contains("plane") || s.Contains("ground") ||
                   s.Contains("cliff") || s.StartsWith("area") || s.Contains("mtn") ||
                   s.Contains("mountain") || s.Contains("floor") || s.Contains("terrain") ||
                   s.Contains("mound") || s.Contains("ledge") || s.Contains("cave");
        }

        internal static bool IsBush(SceneModelInfo info) =>
            info != null && (string.Equals(info.Category, "Arbustos", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(info.Key) && string.Equals(Classify(info.Key), "Arbustos", StringComparison.OrdinalIgnoreCase)));

        /// <summary>Determina qué modelos conservan colisión al colocarse.</summary>
        public static bool ShouldCollide(SceneModelInfo info)
        {
            if (info == null) return true;
            if (Gadgets.InteractiveProps.IsBarrier(info.Zone, info.Key)) return true;
            if (ConsumableCatalog.IsConsumableZone(info.Zone)) return true;
            string cat = string.IsNullOrEmpty(info.Category) ? Classify(info.Key) : info.Category;
            if (NoCollisionCategories.Contains(cat)) return false;
            if (string.Equals(cat, "Arboles", StringComparison.OrdinalIgnoreCase) || IsBush(info)) return true;
            return !string.Equals(GroupOf(cat), "Vegetacion", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Clona el modelo en pos/rot, sin lógica de juego. Devuelve el clon o null.
        /// park=false para miniaturas. addColliders=true para lo COLOCADO de verdad (para que sea sólido:
        /// muchos suelos/props del juego no traen collider propio → hay que agregarles MeshCollider).</summary>
        public static GameObject Spawn(SceneModelInfo info, Vector3 pos, Quaternion rot, float scale,
                                       bool park = true, bool addColliders = false, bool activate = true,
                                       bool deferAdoption = false, Vector3 scaleMul = default, string nativeId = null)
        {
            GameObject clone = null;
            try
            {
                if (info == null) return null;
                if(park && addColliders && NaturalNodes.IsNode(info.Zone,info.Key)){
                    LastSpawnOwned=false;
                    return NaturalNodes.Root(info.Key,pos,rot,scaleMul.sqrMagnitude>.00001f?scaleMul:Vector3.one*scale);
                }
                var src = SourceFor(info, out string address, nativeId);
                if (src == null) return null;
                if (SceneLiquids.IsVolume(info.Key))
                {
                    clone = SceneLiquids.CreateVolume(src, info.Key, park);
                    if (clone == null) return null;
                    clone.transform.SetPositionAndRotation(pos, rot);
                    clone.transform.localScale = scaleMul.sqrMagnitude > .00001f ? scaleMul : Vector3.one * scale;
                    if (activate) clone.SetActive(true);
                    return clone;
                }

                // Instanciar BAJO la raíz inactiva → el clon nace inactivo → sus scripts no corren Awake.
                bool readySolid=addColliders && address==NativeTemplate && PrepareSolidTemplate(src,info);
                clone = UnityEngine.Object.Instantiate(src, Staging());
                clone.SetActive(false);
                bool grower = addColliders && ConsumableCatalog.IsConsumableZone(info.Zone) && !LastSpawnOwned;
                if (!grower && address != NativeTemplate) StripLogic(clone, forceLod0: false);  // LOD nativo en colocados; ForceLOD solo miniaturas
                if (address != NativeTemplate && !grower && !ConsumableCatalog.IsConsumableZone(info.Zone))
                    RestoreVisuals(clone, info.Key);
                if (address != null && address != NativeTemplate) VerifiedPrefabCache.Track(address, clone);
                else if (address == null && park && !grower && !LastSpawnOwned && !NaturalNodes.IsNode(info.Zone,info.Key))
                {
                    if (deferAdoption) SceneBuilderManager.DeferAssetAdoption(clone);
                    else OwnedAssetCache.Adoptar(clone);
                }
                if (address != NativeTemplate) ClearLightmaps(clone);

                var t = clone.transform;
                t.SetParent(null, true);              // sacar de staging al mundo (mantiene escala del prop)
                t.SetPositionAndRotation(pos,rot);
                Vector3 mul = scaleMul.sqrMagnitude > 0.00001f
                    ? scaleMul
                    : Vector3.one * (scale > 0f ? scale : 1f);
                if (Mathf.Abs(mul.x - 1f) > 0.001f || Mathf.Abs(mul.y - 1f) > 0.001f || Mathf.Abs(mul.z - 1f) > 0.001f)
                    t.localScale = Vector3.Scale(t.localScale, mul);
                clone.name = "SCS_" + info.Key;
                if (addColliders)
                {
                    if(!readySolid)EnsurePlacedColliders(clone, info);
                    if (Gadgets.InteractiveProps.IsBarrier(info.Zone, info.Key))
                        Gadgets.InteractiveProps.HardenIfBarrier(clone, info.Zone, info.Key);
                }
                else if(address==NativeTemplate && SolidTemplates.Contains(src.GetInstanceID()))
                    foreach(var col in clone.GetComponentsInChildren<Collider>(true))if(col!=null)col.enabled=false;
                if (grower) SceneCropHarvest.Register(clone);
                if (SceneLiquids.IsSurface(info.Key)) SceneLiquids.Configure(clone, info.Key, park);
                if (activate) clone.SetActive(true);
                // Snapshot the original, not the placed clone with the player's scale applied.
                if (address == null && park && !ConsumableCatalog.IsConsumableZone(info.Zone) && !LastSpawnOwned && !SceneModelStore.HasBaked(info.Zone, info.Key))
                    SceneModelStore.QueueBake(info, src, placed: true);
                return clone;
            }
            catch (Exception ex)
            {
                if (clone != null) UnityEngine.Object.Destroy(clone);
                ModEntry.LogErrorOnce("SceneModelLibrary.Spawn:" + info?.Key, ex);
                return null;
            }
        }

        private static Il2CppKinematicCharacterController.KinematicCharacterMotor _playerMotor;

        private static int maskFrame=-1, checkedLayers, solidLayers;
        private static bool IsSolidLayer(int layer)
        {
            int frame=Time.frameCount;
            if(frame!=maskFrame){checkedLayers=solidLayers=0;maskFrame=frame;}
            int bit=1<<layer;
            if((checkedLayers & bit)==0)
            {
                if(CheckLayer(layer))solidLayers|=bit;
                checkedLayers|=bit;
            }
            return (solidLayers & bit)!=0;
        }

        private static bool CheckLayer(int layer)
        {
            if (layer == 2) return false; // Ignore Raycast
            if (_playerMotor == null || !_playerMotor.isActiveAndEnabled)
            {
                _playerMotor = null;
                var context = Il2Cpp.SceneContext.Instance;
                var player = context != null ? context.Player : null;
                if (player != null && player.scene.isLoaded)
                {
                    try { _playerMotor = player.GetComponentInChildren<Il2CppKinematicCharacterController.KinematicCharacterMotor>(); }
                    catch (Il2CppInterop.Runtime.Il2CppException)
                    {
                        // La instancia nativa puede invalidarse durante la descarga de la escena.
                        // Mientras no hay motor, la validación usa las capas del juego.
                    }
                }
            }
            int playerLayer = LayerMask.NameToLayer("Player");
            if (_playerMotor != null)
            {
                int mask = _playerMotor.CollidableLayers.value;
                if (mask != 0 && (mask & (1 << layer)) == 0) return false;
                var capsule = _playerMotor.Capsule;
                if (capsule != null) playerLayer = capsule.gameObject.layer;
            }
            int actorLayer = LayerMask.NameToLayer("Actor");
            return (playerLayer < 0 || !Physics.GetIgnoreLayerCollision(playerLayer, layer)) &&
                (actorLayer < 0 || !Physics.GetIgnoreLayerCollision(actorLayer, layer));
        }

        internal static int SolidLayer()
        {
            if (IsSolidLayer(0)) return 0;
            int actorStatic = LayerMask.NameToLayer("ActorStatic");
            return actorStatic >= 0 && IsSolidLayer(actorStatic) ? actorStatic : -1;
        }

        private static bool IsSolidCollider(Collider col, Transform root)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            if (col.TryCast<MeshCollider>() is MeshCollider meshCollider && meshCollider.sharedMesh == null) return false;
            if (!IsSolidLayer(col.gameObject.layer)) return false;
            for (var t = col.transform; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        internal static bool HasSolidCollider(GameObject go)
        {
            if (go == null) return false;
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                if (IsSolidCollider(col, go.transform)) return true;
            return false;
        }

        /// <summary>Respeta los colliders físicos del prefab. Si no existen, reconstruye la colisión
        /// usando sólo la geometría principal, sin triggers ni copias de la misma forma en cada LOD.</summary>
        internal static void AddColliders(GameObject go,bool checkedEmpty=false)
        {
            try
            {
                if (go == null || (!checkedEmpty && HasSolidCollider(go))) return;
                var root = go.transform;
                int solidLayer = SolidLayer();
                if (solidLayer < 0) return;
                HashSet<int> otherLods = null;
                foreach (var group in go.GetComponentsInChildren<LODGroup>(true))
                {
                    if (group == null) continue;
                    var lods = group.GetLODs();
                    if (lods.Length < 2) continue;
                    var main = new HashSet<int>();
                    foreach (var renderer in lods[0].renderers)
                        if (renderer != null) main.Add(renderer.gameObject.GetInstanceID());
                    if (main.Count == 0) continue;
                    otherLods ??= new HashSet<int>();
                    for (int i = 1; i < lods.Length; i++)
                        foreach (var renderer in lods[i].renderers)
                            if (renderer != null && !main.Contains(renderer.gameObject.GetInstanceID()))
                                otherLods.Add(renderer.gameObject.GetInstanceID());
                }

                var filters = go.GetComponentsInChildren<MeshFilter>(true);
                foreach (var mf in filters)
                {
                    if (mf == null) continue;
                    if (otherLods?.Contains(mf.gameObject.GetInstanceID()) == true) continue;
                    var mesh = mf.sharedMesh;
                    if (mesh == null || mesh.vertexCount < 3 || mesh.subMeshCount == 0 ||
                        mesh.GetTopology(0) != MeshTopology.Triangles) continue;
                    bool active = true;
                    for (var t = mf.transform; t != null && t != root; t = t.parent)
                    {
                        if (!t.gameObject.activeSelf) { active = false; break; }
                    }
                    if (!active) continue;
                    AddMeshCollision(mf, mesh, solidLayer);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.AddColliders", ex); }
        }

        internal static void EnsurePlacedColliders(GameObject go, SceneModelInfo info)
        {
            if (go == null || HasSolidCollider(go)) return;
            if(info?.Key=="gadgetPlacementFloor"){
                int mask=Il2CppMonomiPark.SlimeRancher.World.GadgetGroundedHelpers.GROUNDED_CHECK_RAY_MASK &
                    Il2CppMonomiPark.SlimeRancher.Player.PlayerItems.GadgetItem.TARGETING_RAY_MASK &
                    Il2CppMonomiPark.SlimeRancher.Player.PlayerItems.GadgetItem.CAN_PLACE_CHECK_RAY_MASK;
                int layer=SolidLayer();
                int terrain=LayerMask.NameToLayer("ActorStatic");
                if(terrain>=0 && (mask&(1<<terrain))!=0 && IsSolidLayer(terrain))layer=terrain;
                if(layer>=0){
                    go.layer=layer;
                    go.AddComponent<MeshCollider>().sharedMesh=go.GetComponent<MeshFilter>().sharedMesh;
                    return;
                }
            }
            if (IsBush(info))
            {
                // En los arbustos, las hojas son láminas y su malla no encierra volumen.
                AddBarrierHulls(go);
                return;
            }
            AddColliders(go,checkedEmpty:true);
            if (info != null && (ConsumableCatalog.IsConsumableZone(info.Zone) ||
                string.Equals(info.Category, "Arboles", StringComparison.OrdinalIgnoreCase)) && !HasSolidCollider(go))
                AddBarrierHulls(go);
        }

        private static void AddMeshCollision(MeshFilter filter, Mesh mesh, int solidLayer)
        {
            var target = filter.gameObject;
            GameObject child = null;
            MeshCollider collider = null;
            try
            {
                if (target.layer != solidLayer)
                {
                    // El layer de render de la fuente no tiene por qué participar en la física.
                    child = new GameObject("SCS_Collision");
                    child.layer = solidLayer;
                    child.transform.SetParent(filter.transform, false);
                    target = child;
                }
                // This nest decoration has no CPU mesh or cooked collision data in SR2.
                // Keep the original renderer and use the mesh's local bounds for contact.
                if (!mesh.isReadable && mesh.name == "nestChicken_rocks01")
                {
                    var bounds = mesh.bounds;
                    var box = target.AddComponent<BoxCollider>();
                    box.center = bounds.center;
                    box.size = Vector3.Max(bounds.size, Vector3.one * .05f);
                    return;
                }
                collider = target.AddComponent<MeshCollider>();
                // Unity requiere isReadable cuando las opciones difieren de las predeterminadas.
                // Con los defaults también se puede reutilizar la cocción nativa de la misma malla.
                collider.sharedMesh = mesh;
                if (collider.sharedMesh != null) return;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.MeshCollision:" + mesh.name, ex); }
            if (child != null) UnityEngine.Object.Destroy(child);
            else if (collider != null) UnityEngine.Object.Destroy(collider);
        }

        /// <summary>Cajas AABB por renderer: no necesitan malla legible. Mínimo 0.25 m de espesor
        /// para que un slime no se cuele por una valla fina.</summary>
        internal static void AddBarrierHulls(GameObject go)
        {
            if (go == null) return;
            try
            {
                int solidLayer = SolidLayer();
                if (solidLayer < 0) return;
                var root = go.transform;
                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    var ch = root.GetChild(i);
                    if (ch != null && ch.name == "SCS_BarrierBox")
                        UnityEngine.Object.Destroy(ch.gameObject);
                }

                const float MinThick = 0.25f;
                int added = 0;
                var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
                Bounds total = default;
                bool hasTotal = false;
                for (int i = 0; i < renderers.Length && added < 24; i++)
                {
                    var r = renderers[i];
                    if (r == null || !r.enabled) continue;
                    bool active = true;
                    for (var t = r.transform; t != null && t != root; t = t.parent)
                    {
                        if (!t.gameObject.activeSelf) { active = false; break; }
                    }
                    if (!active) continue;
                    Bounds world;
                    try { world = r.bounds; } catch { continue; }
                    if (world.size.sqrMagnitude < 0.0001f) continue;
                    if (hasTotal) total.Encapsulate(world);
                    else { total = world; hasTotal = true; }

                    Bounds local = WorldAabbToLocal(world, root);
                    Vector3 size = local.size;
                    if (size.x < MinThick) size.x = MinThick;
                    if (size.y < MinThick) size.y = MinThick;
                    if (size.z < MinThick) size.z = MinThick;
                    var boxGo = new GameObject("SCS_BarrierBox");
                    boxGo.layer = solidLayer;
                    boxGo.transform.SetParent(root, false);
                    boxGo.transform.localPosition = local.center;
                    boxGo.transform.localRotation = Quaternion.identity;
                    var box = boxGo.AddComponent<BoxCollider>();
                    box.isTrigger = false;
                    box.size = size;
                    added++;
                }

                if (added == 0 && hasTotal)
                {
                    Bounds local = WorldAabbToLocal(total, root);
                    Vector3 size = local.size;
                    if (size.x < MinThick) size.x = MinThick;
                    if (size.y < MinThick) size.y = MinThick;
                    if (size.z < MinThick) size.z = MinThick;
                    var boxGo = new GameObject("SCS_BarrierBox");
                    boxGo.layer = solidLayer;
                    boxGo.transform.SetParent(root, false);
                    boxGo.transform.localPosition = local.center;
                    var box = boxGo.AddComponent<BoxCollider>();
                    box.isTrigger = false;
                    box.size = size;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.AddBarrierHulls", ex); }
        }

        private static Bounds WorldAabbToLocal(Bounds world, Transform root)
        {
            Vector3 c = world.center, e = world.extents;
            var local = new Bounds(root.InverseTransformPoint(world.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = c;
                p.x += (i & 1) == 0 ? -e.x : e.x;
                p.y += (i & 2) == 0 ? -e.y : e.y;
                p.z += (i & 4) == 0 ? -e.z : e.z;
                local.Encapsulate(root.InverseTransformPoint(p));
            }
            return local;
        }

        private static bool Fence(string key) =>
            key.Contains("fence", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("pillar", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("stonepost", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("railpost", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("railing", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("areaRail", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("barrier", StringComparison.OrdinalIgnoreCase);

        // Some scene objects start hidden until the parent animator or a streamed
        // LOD controller turns them on. Only touch the inactive private copy.
        internal static void RestoreVisuals(GameObject clone, string key)
        {
            if(clone==null||clone.activeInHierarchy)return;
            bool fence = Fence(key);
            MeshRenderer first = null;
            bool visible = false;
            foreach (var renderer in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null || renderer.sharedMaterial == null) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount == 0) continue;
                first ??= renderer;
                if (fence)
                {
                    renderer.forceRenderingOff = false;
                    renderer.enabled = true;
                    if (renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    for (var t = renderer.transform; t != null; t = t.parent)
                    {
                        t.gameObject.layer = 0;
                        if (t == clone.transform) break;
                        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    }
                }
                if (!renderer.enabled || renderer.forceRenderingOff) continue;
                bool active = true;
                for (var t = renderer.transform; t != null && t != clone.transform; t = t.parent)
                    if (!t.gameObject.activeSelf) { active = false; break; }
                if (active) { visible = true; if (!fence) return; }
            }
            if (fence)
                foreach (var lod in clone.GetComponentsInChildren<LODGroup>(true))
                    if (lod != null) lod.ForceLOD(0);
            if (visible || first == null) return;
            first.enabled = true;
            first.forceRenderingOff = false;
            for (var t = first.transform; t != null && t != clone.transform; t = t.parent)
                t.gameObject.SetActive(true);
        }

        internal static void ClearLightmaps(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                if (renderer != null) { renderer.lightmapIndex = -1; renderer.realtimeLightmapIndex = -1; }
        }

        internal static void StripClone(GameObject go, bool forceLod0 = true)
        {
            if (go != null) StripLogic(go, forceLod0);
        }

        /// <summary>Quita TODA la lógica de juego del clon (MonoBehaviours: region members, colliders de
        /// gameplay, animadores-script) dejando solo lo visual (MeshFilter/MeshRenderer/LODGroup) + colliders.</summary>
        /// <param name="forceLod0">Solo miniaturas: fija LOD0. En colocados se conservan transiciones LOD nativas.</param>
        private static void StripLogic(GameObject clone, bool forceLod0 = false)
        {
            // ★ QUE NUNCA SE MUEVAN ★
            // Los props del juego pueden traer Rigidbody / Joint. Al clonarlos, la FÍSICA se hacía cargo de
            // ellos: caían, se hundían un poco en el suelo o los empujaba un slime, y al recargar aparecían
            // corridos respecto de donde los dejaste. Un modelo de decoración no necesita física: se le quita
            // el cuerpo rígido (o, si por algo no se puede, se lo deja cinemático y congelado).
            try
            {
                var joints = clone.GetComponentsInChildren<Joint>(true);
                if (joints != null) foreach (var j in joints) if (j != null) UnityEngine.Object.DestroyImmediate(j);
            }
            catch { }
            try
            {
                var bodies = clone.GetComponentsInChildren<Rigidbody>(true);
                if (bodies != null)
                    foreach (var rb in bodies)
                    {
                        if (rb == null) continue;
                        try { UnityEngine.Object.DestroyImmediate(rb); }
                        catch
                        {
                            try { rb.isKinematic = true; rb.detectCollisions = true; rb.constraints = RigidbodyConstraints.FreezeAll; }
                            catch { }
                        }
                    }
            }
            catch { }

            try
            {
                // A grouped prefab can point at renderers outside the cloned branch.
                // Do not let a clone's LOD controller cull original scenery.
                foreach(var group in clone.GetComponentsInChildren<LODGroup>(true)){
                    if(group==null)continue;
                    var levels=group.GetLODs();
                    bool external=false;
                    for(int i=0;i<levels.Length;i++){
                        var level=levels[i];
                        var kept=new List<Renderer>();
                        var refs=level.renderers;
                        if(refs==null)continue;
                        foreach(var r in refs){
                            if(r!=null && r.transform.IsChildOf(clone.transform))kept.Add(r);
                            else external=true;
                        }
                        if(kept.Count==refs.Length)continue;
                        level.renderers=kept.ToArray();
                        levels[i]=level;
                    }
                    if(external)group.SetLODs(levels);
                }
            }
            catch(Exception ex){ModEntry.LogErrorOnce("SceneModelLibrary.LOD",ex);}
            try
            {

                // Miniaturas: ForceLOD(0) evita crossfade. Colocados: conservar LOD/sombras nativos.
                if (forceLod0)
                {
                    try
                    {
                        var lods = clone.GetComponentsInChildren<LODGroup>(true);
                        if (lods != null)
                            foreach (var lg in lods)
                            {
                                if (lg == null) continue;
                                try { lg.fadeMode = LODFadeMode.None; } catch { }
                                try { lg.animateCrossFading = false; } catch { }
                                try { lg.ForceLOD(0); } catch { }
                            }
                    }
                    catch { }
                }

                var behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
                if (behaviours != null)
                    foreach (var b in behaviours)
                    {
                        if (b == null) continue;
                        // PRESERVAR la data de luz HDRP (es MonoBehaviour pero NO es lógica de juego): sin ella las
                        // luces reconstruidas/clonadas no alumbran bien en HDRP.
                        try
                        {
                            string tn = b.GetIl2CppType().Name;
                            // Data HDRP de luz/cámara/material: sin ella el preview y las luces salen grises.
                            if (tn == "HDAdditionalLightData" || tn == "HDAdditionalCameraData" ||
                                tn == "HDAdditionalMaterialData") continue;
                        }
                        catch { }
                        try { UnityEngine.Object.DestroyImmediate(b); }
                        catch { try { b.enabled = false; UnityEngine.Object.Destroy(b); } catch { } }
                    }
            }
            catch { }
        }

        // ─────────────────────────── UPDATE (presupuestado) ───────────────────────────
        /// <summary>Llamar desde ModEntry.OnUpdate SOLO cuando ranchReady. Avanza el escaneo un poco por frame.</summary>
        // Retroceso del escaneo: 25 s mientras siga descubriendo modelos, hasta 180 s cuando ya no aparece nada.
        private static int _idleScans;
        private static int _catalogBefore;
        private static float ScanInterval() => Mathf.Min(180f, 25f + _idleScans * 25f);

        private static bool _indexSeeded;

        /// <summary>Añade una entrada de índice/offline si no existe. Devuelve true si era nueva.</summary>
        internal static bool TryAddIndexEntry(string zone, string key, string category)
        {
            if (string.IsNullOrEmpty(zone) || string.IsNullOrEmpty(key)) return false;
            string ckey = zone + "/" + key;
            if (_catalog.ContainsKey(ckey)) return false;
            var idx = CatalogIndex.Find(zone, key);
            if (idx != null && !string.IsNullOrEmpty(idx.ExcludeReason) &&
                NativeSceneLoader.Index?.Find(zone, key) == null)
                return false; // El índice viejo no puede ocultar un modelo nativo validado.
            _catalog[ckey] = new SceneModelInfo
            {
                Key = key,
                Zone = zone,
                Category = string.IsNullOrEmpty(category) ? "Props" : category,
                Count = 0,
                Sample = null,
                SamplePath = "offline",
            };
            MarkAggDirty();
            return true;
        }

        /// <summary>Aparca una copia desde un transform vivo (sección / streaming).</summary>
        internal static void ParkLiveSample(string zone, string key, Transform sample)
        {
            if (sample == null || string.IsNullOrEmpty(key)) return;
            var info = FindModel(zone, key);
            if (info == null)
            {
                TryAddIndexEntry(zone, key, Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, Classify(key)));
                info = FindModel(zone, key);
            }
            if (info == null) return;
            info.Sample = sample;
            EnsureParked(info);
        }

        /// <summary>Inyecta entradas del índice offline (sin visitar zonas).</summary>
        private static void SeedFromIndexOnce()
        {
            if (_indexSeeded) return;
            _indexSeeded = true;
            try
            {
                CatalogIndex.EnsureLoaded();
                int n = CatalogIndex.SeedCatalog((zone, key, cat) =>
                {
                    string category = Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, cat);
                    TryAddIndexEntry(zone, key, category);
                });
                if (n > 0) { MarkAggDirty(); ModEntry.LogInfo($"[Index] sembrados {n} modelos en catalogo frio."); }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.SeedFromIndex", ex); }
        }

        private static IEnumerator<(string Zone, string Key)> _nativeCursor;
        private static bool _nativeSeeded;

        // Generic names like Post, Base and Stand are valid meshes in the native index.
        private static bool IsNativeHelper(string key)
        {
            string name = Family(key);
            return name.StartsWith("nodeSlime", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Proxy", StringComparison.OrdinalIgnoreCase) ||
                   (IsNoise(name) && !NoiseExact.Contains(name)) ||
                   name.ToLowerInvariant() is "cube" or "blank" or "emptymesh" or "quad";
        }

        private static void SeedNative()
        {
            var index = NativeSceneLoader.Index;
            if (_nativeSeeded || index == null) return;
            _nativeCursor ??= index.Entries.GetEnumerator();
            bool browser=CustomSlimes.RanchScreen.Browsing || UI.PlotsMenuUI.IsVisible;
            long end = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency /
                (browser ? 700 : SceneBuilderManager.PendingSpawns>0 ? 5000 : 2100);
            do
            {
                if (!_nativeCursor.MoveNext())
                {
                    _nativeCursor.Dispose();
                    _nativeCursor = null;
                    _nativeSeeded = true;
                    _aggBuilt = -999f;
                    MarkAggDirty();
                    return;
                }
                var (zone, key) = _nativeCursor.Current;
                var source = index.Find(zone, key);
                bool functional = source.Prefab || SceneLiquids.IsSurface(key) || Fence(key);
                // Native entries already have real renderer references. Do not prune whole
                // gameplay subtrees by name here, as they contain usable building parts.
                if (!functional && (source.Fingerprint.Length == 0 || IsNativeHelper(key))) continue;
                TryAddIndexEntry(zone, key, Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, Classify(key)));
            } while (System.Diagnostics.Stopwatch.GetTimestamp() < end);
        }

        public static void Tick()
        {
            try
            {
                if(NativeSceneLoader.HeavyFrame)return;
                SeedFromIndexOnce();
                SeedNative();
                TickLiveLookup();
                SceneLiquids.Tick();
                ConsumableCatalog.Tick();
                SceneSolidTool.RegisterIndex();
                // En frames ya pesados NO escaneamos el mundo (evita compounding de lag al entrar). El store sí
                // avanza (es barato: manifiesto + trabajo presupuestado).
                bool heavy = Time.unscaledDeltaTime > 0.033f;
                bool catalogOpen = UI.PlotsMenuUI.IsVisible || SceneBuilderTool.ToolOpen;
                if (!heavy && !catalogOpen && SceneBuilderManager.PendingSpawns == 0)
                {
                    if (!_scanActive)
                    {
                        // Arranca un pase nuevo cada tanto (o cuando MarkDirty puso _nextScanStart=0).
                        if (Time.realtimeSinceStartup >= _nextScanStart)
                        {
                            _catalogBefore = _catalog.Count;
                            BeginScan();
                            if (!_scanActive) _nextScanStart = Time.realtimeSinceStartup + (_nativeSeeded ? 180f : ScanInterval());
                        }
                    }
                    if (_scanActive)
                    {
                        _scannedThisPass = 0;
                        int nodeLimit = NodesPerFrame;
                        long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 2000;
                        while (_queue.Count > 0 && _scannedThisPass < nodeLimit &&
                               System.Diagnostics.Stopwatch.GetTimestamp() < deadline)
                            Step();

                        if (_queue.Count == 0)
                        {
                            // Pase completo. Si NO apareció nada nuevo, el catálogo ya está estable y no tiene
                            // sentido volver a recorrer todo el árbol de la escena cada 25 s: se espacia cada vez
                            // más (hasta 3 minutos). Cualquier zona que se streamee después llama a MarkDirty(),
                            // que resetea el retroceso y vuelve a escanear enseguida.
                            _scanActive = false;
                            if (_catalog.Count > _catalogBefore)
                            {
                                _idleScans = 0;
                                // Catalogo nuevo (cambio de zona): vale la pena volver a barrer.
                                ResetAutoBake();
                            }
                            else _idleScans++;
                            _nextScanStart = Time.realtimeSinceStartup + ScanInterval();
                        }
                    }
                }

                // AUTO-GUARDADO DE ZONA (en 2do plano, presupuestado): a medida que caminás por una zona, todo lo
                // que se detecta con muestra VIVA se hornea a disco solo. Así los modelos de zonas que el jugador
                // "no tenía guardadas" quedan guardados y NO desaparecen al irse / reiniciar, y se pueden colocar
                // desde cualquier otra zona. Sin esto solo persistía lo colocado a mano o el botón "Guardar zonas".
                if (!heavy && !catalogOpen) AutoBakeStep();

                // Persistencia en disco: indexar lo guardado + avanzar el trabajo en segundo plano (presupuestado).
                SceneModelStore.Tick();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.Tick", ex); }
        }

        // ── Auto-guardado de la zona actual (background, sin lag) ──────────────────────────────────────────────
        // Recorre el catálogo de a poco (cursor incremental) y encola el horneado de lo que tiene Sample VIVO y
        // todavía no está en disco. Usa la MISMA cola presupuestada del store (7 ms/frame) → no traba el juego.
        private static readonly List<string> _autoBakeKeys = new List<string>();
        private static int _autoBakeCursor;
        private static float _autoBakeThrottle;
        /// <summary>Modelos que ya se intentaron hornear en esta sesión. Un modelo que falla NO se reintenta
        /// en cada vuelta del catálogo: eso era trabajo de GPU infinito sin resultado.</summary>
        private static readonly HashSet<string> _autoBakeIntentados = new HashSet<string>();
        private static int _autoBakeVuelta;
        private static int _autoBakeEncoladosVuelta;
        private static bool _autoBakeDormido;

        private static float _autoBakeCalm;   // segundos de calma tras terminar de colocar (el bake espera)
        public static bool AutoBakeEnabled = true;

        private static void AutoBakeStep()
        {
            if (!AutoBakeEnabled || SceneModelStore.Cache.Paused) return;

            // En "Equipo modesto" no se hornea de fondo: capturar texturas con una camara es
            // justamente lo que satura la VRAM de una Steam Deck y congela la carga.
            if (!PerformanceMode.AllowBackgroundBake) return;

            if (_autoBakeDormido) return;   // ya se revisó todo el catálogo y no queda nada por hornear
            // PRIORIDAD ABSOLUTA: primero aparece TODO lo que colocó el jugador. El horneado del resto de la zona
            // NO arranca hasta que no quede ni un solo pendiente Y hayan pasado unos segundos de calma (si no, el
            // bake le robaba tiempo al spawn y se sentía "carga lenta y después hornea").
            if (SceneBuilderManager.PendingSpawns > 0) { _autoBakeCalm = 0f; return; }
            if ((_autoBakeCalm += Time.deltaTime) < 8f) return;   // 8 s de calma tras terminar de colocar
            // Y tampoco mientras el juego va con tirones: el horneado es trabajo de fondo, nunca prioritario.
            if (Time.deltaTime > 0.033f) { _autoBakeCalm = 4f; return; }
            // Mantener la cola ALIMENTADA (antes esperábamos a que se vaciara del todo → guardaba lentísimo y
            // muchos modelos detectados nunca llegaban a disco). El store igual la procesa con su presupuesto.
            if (SceneModelStore.WorkPending > 60) return;
            if ((_autoBakeThrottle += Time.deltaTime) < 0.25f) return;  // ~4 revisiones/seg
            _autoBakeThrottle = 0f;

            if (_autoBakeCursor >= _autoBakeKeys.Count)
            {
                // ★ POR QUÉ EL BARRIDO TIENE QUE PODER TERMINAR ★
                //
                // Bugs reportados en Nexus: "el juego se congela al cargar cualquier partida" (Steam Deck) y
                // "al descargar texturas desaparece el mapa construido". Los dos salen de acá.
                //
                // Esto recorría el catálogo (miles de modelos) en BUCLE INFINITO. Todo lo que no se puede
                // hornear — mallas ilegibles, modelos cuya captura de textura falla — se volvía a encolar en
                // CADA vuelta, y cada intento hace Camera.Render() + ReadPixels(). Resultado: trabajo de GPU
                // constante para siempre, sin que se guardara nada nuevo. En una máquina con VRAM holgada solo
                // se siente como calor; en una Steam Deck satura la memoria antes de terminar de cargar.
                //
                // Ahora cada vuelta arranca solo con lo que NO se intentó todavía, y si una vuelta entera no
                // encoló nada nuevo el barrido se apaga hasta que aparezca catálogo nuevo (cambio de zona).
                if (_autoBakeVuelta > 0 && _autoBakeEncoladosVuelta == 0)
                {
                    if (!_autoBakeDormido)
                    {
                        _autoBakeDormido = true;
                        try { ModEntry.LogInfo($"[Store] auto-guardado al dia: {_autoBakeIntentados.Count} modelos revisados, nada nuevo por hornear."); } catch { }
                    }
                    return;
                }

                _autoBakeKeys.Clear();
                _autoBakeKeys.AddRange(_catalog.Keys);
                _autoBakeCursor = 0;
                _autoBakeVuelta++;
                _autoBakeEncoladosVuelta = 0;
            }

            int checkBudget = 600;   // revisar bastantes por pasada (barato: HasBaked es un lookup en memoria)
            int queued = 0;
            while (_autoBakeCursor < _autoBakeKeys.Count && checkBudget-- > 0 && queued < 40)
            {
                var k = _autoBakeKeys[_autoBakeCursor++];
                if (!_catalog.TryGetValue(k, out var info) || info == null) continue;
                if (NativeSceneLoader.Index?.Find(info.Zone, info.Key) != null || SceneModelStore.HasBaked(info.Zone, info.Key)) continue;
                if (!Alive(info.Sample)) continue;                              // su zona no está cargada → no se puede
                if (!_autoBakeIntentados.Add(k)) continue;                      // ya se intentó esta sesión
                try { SceneModelStore.QueueBake(info, info.Sample.gameObject); queued++; _autoBakeEncoladosVuelta++; } catch { }
            }
        }

        /// <summary>Vuelve a habilitar el auto-guardado: hay catálogo nuevo que sí vale la pena revisar
        /// (cambio de zona, carga forzada). Sin esto el barrido queda dormido tras la 1ª vuelta.</summary>
        public static void ResetAutoBake()
        {
            _autoBakeDormido = false;
            _autoBakeCursor = int.MaxValue;   // fuerza rearmar la lista en el próximo paso
            _autoBakeEncoladosVuelta = 1;     // que la vuelta siguiente no cuente como vacía de entrada
        }

        private static readonly List<SceneModelInfo> CountedLive = new();
        private static void BeginScan()
        {
            _queue.Clear();
            // Reiniciar conteos: cada pase recuenta desde cero (si no, Count se infla en cada re-escaneo).
            foreach (var m in CountedLive) m.Count = 0;
            CountedLive.Clear();
            int scenes = 0;
            try { scenes = SceneManager.sceneCount; } catch { return; }

            for (int i = 0; i < scenes; i++)
            {
                Scene sc;
                try { sc = SceneManager.GetSceneAt(i); } catch { continue; }
                if (!sc.isLoaded) continue;

                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<GameObject> roots;
                try { roots = sc.GetRootGameObjects(); } catch { continue; }
                if (roots == null) continue;

                for (int r = 0; r < roots.Length; r++)
                {
                    var go = roots[r];
                    if (go == null) continue;
                    string name = null;
                    try { name = go.name; } catch { }
                    if (string.IsNullOrEmpty(name)) continue;
                    // Solo raíces de zona del juego (zoneConservatory, zoneFields, zoneFields_Area1, …).
                    if (!name.StartsWith("zone", StringComparison.OrdinalIgnoreCase)) continue;
                    // Saltar zonas "proxy" (solo contienen mallas LOD placeholder, no sirven).
                    if (name.IndexOf("Proxy", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (NativeSceneLoader.Index?.ContainsZone(name) == true) continue;
                    _queue.Enqueue(new Node { T = go.transform, Zone = name });
                }
            }
            _scanActive = _queue.Count > 0;
        }

        private static void Step()
        {
            _scannedThisPass++;
            StepQueue(_queue, false);
        }

        /// <summary>Un paso del BFS sobre <paramref name="q"/>. Si <paramref name="park"/>, aparca cada
        /// modelo capturado en el acto (para que sobreviva a la descarga de su escena → force-load de zonas lejanas).</summary>
        private static void StepQueue(Queue<Node> q, bool park)
        {
            var node = q.Dequeue();
            var t = node.T;
            if (t == null) return;

            string nodeName = null;
            try { nodeName = t.name; } catch { }
            if (string.IsNullOrEmpty(nodeName)) return;

            // PODA: subárboles dinámicos / de juego / FX → ni se recorren (más rápido + catálogo limpio).
            if (IsPrunedSubtree(nodeName)) return;

            // 1º: ¿es la RAÍZ de un prop con niveles de detalle? (tiene LODGroup) → unidad COMPLETA.
            // Capturamos ESTE objeto (con su LODGroup + todos los LODx dentro) y NO descendemos: así
            // "cliffCurved01B (19)" entra una sola vez en vez de un montón de "..._LOD0/_LOD1" sueltos.
            bool hasLod = false;
            try { hasLod = t.GetComponent<LODGroup>() != null; } catch { }
            if (hasLod)
            {
                var info = Record(t, nodeName, node.Zone);
                if (info != null && (park || LooksUnbakeable(t))) EnsureParked(info);
                return;
            }

            // 2º: malla directa con nombre propio (props sin LOD: rocas, vallas, etc.) → unidad completa.
            bool hasMesh = false;
            try { hasMesh = t.GetComponent<MeshRenderer>() != null; } catch { }
            if (hasMesh && !IsNoise(nodeName))
            {
                var info = Record(t, nodeName, node.Zone);
                if (info != null && (park || LooksUnbakeable(t))) EnsureParked(info);
                return;
            }

            // Contenedor (Sector, Main Nav, Rocks, Solid Filler, cell…): descender a los hijos.
            int n = 0;
            try { n = t.childCount; } catch { return; }
            for (int i = 0; i < n; i++)
            {
                Transform c = null;
                try { c = t.GetChild(i); } catch { }
                if (c != null) q.Enqueue(new Node { T = c, Zone = node.Zone });
            }
        }

        private static SceneModelInfo Record(Transform t, string rawName, string zone)
        {
            if (IsNoise(rawName)) return null;
            string key = BaseKey(rawName);
            if (string.IsNullOrEmpty(key)) return null;
            string ckey = zone + "/" + key;
            if (!_catalog.TryGetValue(ckey, out var info))
            {
                string cat = Gadgets.InteractiveProps.MenuCategoryOverride(zone, key, Classify(key));
                info = new SceneModelInfo
                {
                    Key = key,
                    Zone = zone,
                    Category = cat,
                    Count = 0,
                    Sample = t,
                    SamplePath = SafePath(t),
                };
                _catalog[ckey] = info;
                try { CatalogIndex.ObserveLive(zone, key, cat, 0, 0); } catch { }
                MarkAggDirty();
            }
            if (info.Count++ == 0) CountedLive.Add(info);
            // Refrescar SIEMPRE a la instancia viva más reciente (la anterior pudo descargarse por streaming).
            info.Sample = t;
            info.SamplePath = SafePath(t);
            return info;
        }

        // ─────────────────── force-scan de zonas lejanas (opt-in, ver SceneForceLoader) ───────────────────
        // Cola separada: SceneForceLoader carga una escena lejana, la escanea+aparca acá, y la descarga.
        // Aparcar EN EL ACTO es clave: al descargar la escena el Sample vivo muere, pero la copia persistente
        // (DontDestroyOnLoad) sobrevive → el modelo queda spawneable/visible en el menú sin la zona cargada.
        private static readonly Queue<Node> _forceQueue = new Queue<Node>();

        /// <summary>Encola las raíces de una escena recién force-cargada para escanear+aparcar.
        /// OJO: acá NO filtramos por prefijo "zone" — cuando cargamos una escena a propósito, sus objetos
        /// raíz NO se llaman "zoneX" (se llaman "cell…", "Sector", etc.); la escena que la contiene sí. Por eso
        /// etiquetamos la Zone con el NOMBRE DE LA ESCENA y encolamos TODAS las raíces (es escenografía del juego).</summary>
        public static void ForceScanBegin(Scene sc)
        {
            try
            {
                if (!sc.isLoaded) return;
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<GameObject> roots;
                try { roots = sc.GetRootGameObjects(); } catch { return; }
                if (roots == null) { ModEntry.LogInfo($"[ForceScan] {sc.name}: 0 roots"); return; }
                string zone = sc.name;
                int enq = 0;
                for (int r = 0; r < roots.Length; r++)
                {
                    var go = roots[r];
                    if (go == null) continue;
                    string name = null;
                    try { name = go.name; } catch { }
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.IndexOf("Proxy", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    _forceQueue.Enqueue(new Node { T = go.transform, Zone = zone });
                    enq++;
                }
                ModEntry.LogInfo($"[ForceScan] {zone}: {roots.Length} roots, {enq} encoladas");
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.ForceScanBegin", ex); }
        }

        /// <summary>Procesa hasta <paramref name="budget"/> nodos del force-scan. Devuelve true si terminó (cola vacía).</summary>
        public static bool ForceScanStep(int budget)
        {
            try
            {
                int done = 0;
                while (_forceQueue.Count > 0 && done < budget)
                {
                    done++;
                    StepQueue(_forceQueue, true);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneModelLibrary.ForceScanStep", ex); _forceQueue.Clear(); }
            return _forceQueue.Count == 0;
        }

        // ─────────────────────────── clasificación / nombres ───────────────────────────
        /// <summary>Nombre base: quita sufijo " (12)" y dígitos finales. "areaFieldsPlane03 (5)" → "areaFieldsPlane".</summary>
        public static string BaseKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            // Quitar SOLO el sufijo de instancia " (N)" de Unity (mismas copias del mismo prefab).
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            if (p > 0 && name.EndsWith(")", StringComparison.Ordinal)) name = name.Substring(0, p);
            // Quitar sufijo de nivel de detalle "_LOD0"/"_LOD01"/"_LOD".
            int lod = name.IndexOf("_LOD", StringComparison.OrdinalIgnoreCase);
            if (lod > 0) name = name.Substring(0, lod);
            // NO quitar el número de VARIANTE (rockFields04 ≠ rockFields09, mtnRock01B ≠ mtnRock03B): son
            // mallas distintas y el jugador quiere todas.
            return name.Trim();
        }

        // Contenedores/objetos dinámicos o de juego cuyo subárbol ENTERO se poda (no scenery estático).
        private static readonly string[] PruneContains =
        {
            "(Clone)", "Proxy", "Weather", "Pollen", "PortalCard", "Drone",
            "VineGrowable", "VineClump", "VineBones", "treasurePod", "ResourceNode",
            "nodeCrate", "nodeChicken", "nestPlain", "nestStony", "gordo",
            "SpawnJoint", "Interaction", "Barrier", "Animator", "FX Shroom",
            "SCS_", "SCSPark",   // nuestros propios objetos (plots/estructuras/modelos colocados)
        };
        private static readonly string[] PruneExact =
        {
            "Loot", "Resources", "Slimes", "Colliders", "FX", "Build Sites",
        };

        private static bool IsPrunedSubtree(string name)
        {
            for (int i = 0; i < PruneExact.Length; i++)
                if (string.Equals(name, PruneExact[i], StringComparison.Ordinal)) return true;
            for (int i = 0; i < PruneContains.Length; i++)
                if (name.IndexOf(PruneContains[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // Nombres exactos de mallas que son basura (marcadores/estados invisibles, primitivas de blockout).
        private static readonly HashSet<string> NoiseExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cube", "blank", "body", "surface", "emptymesh", "readymesh", "multiplymesh",
            "stand", "post", "box", "ring", "sprout", "dirt", "glow", "shine", "mesh",
            "eyes", "plort", "attachment", "boots", "base", "basemultiply", "quad",
            "full size", "pollen mesh",
        };

        /// <summary>Objetos que NO queremos en el catálogo (helpers invisibles, luces, colliders sueltos, etc.).</summary>
        private static bool IsNoise(string name)
        {
            string s = name.ToLowerInvariant();
            if (NoiseExact.Contains(s)) return true;
            // No excluir "light"/"decal" por nombre: una lámpara visible con malla debe figurar en el menú.
            return s.Contains("collider") || s.Contains("collision") || s.Contains("trigger") ||
                   s.Contains("volume") || s.Contains("occlusion") ||
                   s.Contains("occluder") || s.Contains("reflection") || s.Contains("probe") ||
                   s.Contains("spawner") || s.Contains("marker") || s.Contains("waypoint") ||
                   s.Contains("audio") || s.Contains("sound") || s.Contains("vfx") ||
                   s.Contains("particle") ||
                   (s.Contains("blocker") && !s.Contains("sanctuary") && !s.Contains("barrier") && !s.Contains("slime")) ||
                   s.Contains("_fakerig") || s.Contains("wingarm") || s.Contains("arm_l") ||
                   s.Contains("arm_r") || s.Contains("bone_") || s.Contains("fx ");
        }

        private static bool LooksUnbakeable(Transform t)
        {
            if (t == null) return false;
            try
            {
                var filters = t.GetComponentsInChildren<MeshFilter>(true);
                if (filters == null) return false;
                for (int i = 0; i < filters.Length; i++)
                {
                    var mesh = filters[i] != null ? filters[i].sharedMesh : null;
                    if (mesh == null) continue;
                    bool readable = true;
                    try { readable = mesh.isReadable; } catch { }
                    if (!readable) return true;
                    int vc = 0;
                    try { vc = mesh.vertexCount; } catch { }
                    if (vc == 0) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Categoría por palabra clave. Orden = específico → general (el orden importa MUCHO).</summary>
        // ── CATEGORÍAS EN DOS NIVELES ──────────────────────────────────────────────────────────────────────
        // Antes había una sola lista y "Suelos" se tragaba TODO lo que empezara con "area" o tuviera "hill":
        // las montañas terminaban mezcladas con los pisos. Ahora Classify devuelve una SUBcategoría específica
        // y GroupOf la mete en uno de 6 grupos grandes → el catálogo se navega Grupo → Subcategoría.
        public static readonly string[] Groups =
        { "Terreno", "Vegetacion", "Rocas", "Estructuras", "Ruinas", "Decoracion" };

        private static readonly Dictionary<string, string> _subToGroup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Terreno
            { "Suelos", "Terreno" }, { "Montanas", "Terreno" }, { "Acantilados", "Terreno" },
            { "Cuevas", "Terreno" }, { "Arena", "Terreno" }, { "Agua", "Terreno" },
            // Vegetación
            { "Arboles", "Vegetacion" }, { "Arbustos", "Vegetacion" }, { "Flores", "Vegetacion" },
            { "Pasto", "Vegetacion" }, { "Hongos", "Vegetacion" }, { "Coral", "Vegetacion" },
            { "Musgo", "Vegetacion" }, { "Enredaderas", "Vegetacion" },
            { "Zanahorias", "Vegetacion" }, { "Vegetales de suelo", "Vegetacion" }, { ConsumableCatalog.NaturalCategory, "Vegetacion" },
            { "Huertos", "Vegetacion" }, { "Comida", "Vegetacion" }, { "Kits", "Vegetacion" },
            // Rocas
            { "Piedras", "Rocas" }, { "Rocas grandes", "Rocas" }, { "Cristales", "Rocas" },
            // Estructuras
            { "Muros", "Estructuras" }, { "Puentes", "Estructuras" }, { "Vallas", "Estructuras" },
            { "Arcos", "Estructuras" }, { "Puertas", "Estructuras" }, { "Escaleras", "Estructuras" },
            { "Plataformas", "Estructuras" }, { "Techos", "Estructuras" }, { "Pilares", "Estructuras" },
            { "Edificios", "Estructuras" }, { "Tuberias", "Estructuras" },
            // Ruinas
            { "Ruinas", "Ruinas" }, { "Estatuas", "Ruinas" }, { "Reliquias", "Ruinas" },
            // Decoración
            { "Luces", "Decoracion" }, { "Caminos", "Decoracion" }, { "Props", "Decoracion" },
        };

        /// <summary>Grupo grande al que pertenece una subcategoría (para el catálogo de 2 niveles).</summary>
        public static string GroupOf(string subCategory)
        {
            if (string.IsNullOrEmpty(subCategory)) return "Decoracion";
            return _subToGroup.TryGetValue(subCategory, out var g) ? g : "Decoracion";
        }

        public static string Classify(string key)
        {
            string s = key.ToLowerInvariant();

            if (SceneLiquids.IsSurface(key)) return "Agua";
            // ── ESTRUCTURAS (lo más específico primero) ──
            if (s.Contains("bridge")) return "Puentes";
            if (s.Contains("stair") || s.Contains("step") || s.Contains("ramp")) return "Escaleras";
            if (s.Contains("roof")) return "Techos";
            if (s.Contains("door") || s.Contains("gate")) return "Puertas";
            if (s.Contains("pillar") || s.Contains("column") || s.Contains("beam") || s.Contains("drum")) return "Pilares";
            if (s.Contains("platform") || s.Contains("deck")) return "Plataformas";
            if (s.Contains("pipe") || s.Contains("tube")) return "Tuberias";

            // Vallas / cercas.
            if (Fence(key)) return "Vallas";

            // Luces (lámparas/apliques visibles). OJO: "light" solo se filtra como ruido; "lamp" es modelo.
            if (s.Contains("lamp") || s.Contains("sconce") || s.Contains("lantern") ||
                s.Contains("chandelier")) return "Luces";

            // Caminos / pisos de baldosa.
            if (s.Contains("path") || s.Contains("road") || s.Contains("floor") ||
                s.Contains("cobble")) return "Caminos";

            // Arcos.
            if (s.Contains("arch")) return "Arcos";

            // Ruinas / laberinto (subdividido: estatuas y reliquias van aparte).
            if (s.Contains("statue") || s.Contains("monument") || s.Contains("idol") ||
                s.Contains("effigy") || s.Contains("obelisk")) return "Estatuas";
            if (s.Contains("relic") || s.Contains("shrine") || s.Contains("altar") ||
                s.Contains("totem") || s.Contains("artifact")) return "Reliquias";
            if (s.Contains("ruin") || s.Contains("laby") || s.Contains("pillardrum") ||
                s.Contains("temple")) return "Ruinas";

            // ── VEGETACIÓN (subdividida) ──
            if (s.Contains("tree") || s.Contains("trunk") || s.Contains("stump") || s.Contains("palm")) return "Arboles";
            if (s.Contains("mushroom") || s.Contains("shroom")) return "Hongos";
            if (s.Contains("flower") || s.Contains("bloom") || s.Contains("petal")) return "Flores";
            if (s.Contains("grass") || s.Contains("weed") || s.Contains("lilypad")) return "Pasto";
            if (s.Contains("moss") || s.Contains("lichen")) return "Musgo";
            if (s.Contains("vine") || s.Contains("ivy") || s.Contains("root") || s.Contains("overgrown")) return "Enredaderas";
            if (s.Contains("coral") || s.Contains("reef") || s.Contains("seaweed") || s.Contains("kelp") ||
                s.Contains("shell") || s.Contains("anemone")) return "Coral";
            if (s.Contains("bush") || s.Contains("fern") || s.Contains("shrub") || s.Contains("plant") ||
                s.Contains("foliage") || s.Contains("leaf") || s.Contains("flora") || s.Contains("pop")) return "Arbustos";

            // ── TERRENO: montañas y acantilados van APARTE de los suelos ──
            if (s.Contains("mtn") || s.Contains("mountain") || s.Contains("magmahill") ||
                s.Contains("hill") || s.Contains("mound") || s.Contains("peak")) return "Montanas";
            if (s.Contains("cliff") || s.Contains("crag") || s.Contains("ledge")) return "Acantilados";
            if (s.Contains("cave") || s.Contains("stal") || s.Contains("tunnel")) return "Cuevas";

            // ── ROCAS ──
            if (s.Contains("crystal") || s.Contains("gem") || s.Contains("quartz")) return "Cristales";
            if (s.Contains("boulder") || s.Contains("bigrock")) return "Rocas grandes";
            if (s.Contains("rock") || s.Contains("stone") || s.Contains("geyser") || s.Contains("pebble")) return "Piedras";

            // ── ESTRUCTURAS (resto) ──
            if (s.Contains("wall") || s.Contains("block")) return "Muros";
            if (s.Contains("greenhouse") || s.Contains("house") || s.Contains("capsule") ||
                s.Contains("building") || s.Contains("hut")) return "Edificios";

            // ── TERRENO (suelos planos de verdad) ──
            if (s.Contains("sand") || s.Contains("beach") || s.Contains("dune")) return "Arena";
            if (s.StartsWith("area") || s.Contains("ground") || s.Contains("plane") ||
                s.Contains("terrain") || s.Contains("donut") || s.StartsWith("flat")) return "Suelos";

            // Agua.
            if (s.Contains("water") || s.Contains("pond") || s.Contains("waterfall")) return "Agua";

            // Todo lo demás (muebles, tech, cajas, herramientas, botes, decoración suelta…).
            return "Props";
        }

        private static string SafePath(Transform t)
        {
            try
            {
                var sb = new System.Text.StringBuilder(t.name);
                var p = t.parent;
                int guard = 0;
                while (p != null && guard++ < 12) { sb.Insert(0, p.name + "/"); p = p.parent; }
                return sb.ToString();
            }
            catch { return t != null ? t.name : "?"; }
        }

        // ─────────────────────────── DUMP INCREMENTAL (F9) ───────────────────────────
        // Claves ya volcadas en F9 anteriores → el próximo F9 muestra SOLO lo nuevo (zonas/carpetas recién
        // exploradas). El primer F9 vuelca todo (nada estaba marcado aún).
        private static readonly HashSet<string> _dumpedKeys = new HashSet<string>();

        public static void DumpToLog()
        {
            var log = ModEntry.Instance?.LoggerInstance;
            if (log == null) return;

            // Recolectar SOLO lo que no se volcó antes (y marcarlo como volcado).
            var news = new List<SceneModelInfo>();
            foreach (var kv in _catalog)
                if (_dumpedKeys.Add(kv.Key)) news.Add(kv.Value);

            log.Msg("════════ SceneBuilder — modelos NUEVOS (desde el último F9) ════════");
            log.Msg($"Nuevos: {news.Count}   ·   Total catálogo: {_catalog.Count}   (escaneo: {_scanActive}, cola: {_queue.Count})");

            if (news.Count == 0)
            {
                log.Msg("(nada nuevo — caminá por zonas/carpetas no visitadas y volvé a apretar F9)");
                log.Msg("════════ fin ════════");
                return;
            }

            // Agrupar los nuevos por Zona → Categoría, ordenado.
            var byZone = new SortedDictionary<string, SortedDictionary<string, List<SceneModelInfo>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in news)
            {
                if (!byZone.TryGetValue(m.Zone, out var cats))
                { cats = new SortedDictionary<string, List<SceneModelInfo>>(StringComparer.OrdinalIgnoreCase); byZone[m.Zone] = cats; }
                if (!cats.TryGetValue(m.Category, out var list))
                { list = new List<SceneModelInfo>(); cats[m.Category] = list; }
                list.Add(m);
            }

            foreach (var zkv in byZone)
            {
                log.Msg($"── ZONA: {zkv.Key} ──");
                foreach (var ckv in zkv.Value)
                {
                    ckv.Value.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
                    log.Msg($"   [{ckv.Key}]  ({ckv.Value.Count})");
                    foreach (var m in ckv.Value)
                        log.Msg($"        {m.Key}  x{m.Count}   ({m.SamplePath})");
                }
            }
            log.Msg("════════ fin (nuevos) ════════");
        }
    }
}
