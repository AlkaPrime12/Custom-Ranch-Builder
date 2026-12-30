using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.AreaMaps
{
    // Read only data DLLs. Unity objects and the active save are touched on the game thread.
    internal static class ExpansionDiscovery
    {
        private static Task<IReadOnlyList<AreaMapPackage>> _scan;
        private static readonly Queue<AreaMapPackage> Pending = new();
        private static readonly HashSet<string> Seen = new(StringComparer.OrdinalIgnoreCase);
        private static FileSystemWatcher _watcher;
        private static int _changed;
        private static float _rescanAt;
        private static string _slot;
        private static float _checkAt;

        internal static void Reset()
        {
            _watcher?.Dispose();
            _watcher = null;
            Seen.Clear();
            _rescanAt = 0;
            Pending.Clear();
            _scan = null;
            _slot = null;
            _checkAt = 0;
        }

        internal static void Begin(ModSaveData save, string slot)
        {
            Reset();
            _slot = slot;
            try
            {
                _watcher = new FileSystemWatcher(ExpansionDll.ModsDirectory, "*.dll")
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _watcher.Created += Changed;
                _watcher.Changed += Changed;
                _watcher.Renamed += Changed;
                _watcher.Deleted += Changed;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Expansions.Watcher", ex); }
            Scan(save);
        }

        private static void Changed(object sender, FileSystemEventArgs args) => Interlocked.Exchange(ref _changed, 1);

        private static void Scan(ModSaveData save)
        {
            var skip = new HashSet<string>(Seen, StringComparer.OrdinalIgnoreCase);
            foreach (var area in save.AreaZones) if (area != null) skip.Add(area.PackageId);
            if (save.DisabledExpansions != null) skip.UnionWith(save.DisabledExpansions);
            _scan = Task.Run(() => AreaMapService.ListExpansionsExcept(skip));
        }

        internal static void Tick()
        {
            if (_slot == null) return;
            if (Interlocked.Exchange(ref _changed, 0) != 0)
                _rescanAt = UnityEngine.Time.realtimeSinceStartup + 1.5f;
            if (_scan == null && _rescanAt > 0f && UnityEngine.Time.realtimeSinceStartup >= _rescanAt)
            {
                _rescanAt = 0f;
                if (_slot == ModDataManager.CurrentSlotId && ModDataManager.HasLoadedSlot())
                    Scan(ModDataManager.GetCurrentData());
            }
            if (_scan != null)
            {
                if (!_scan.IsCompleted) return;
                var ready = _scan;
                _scan = null;
                Marketplace.ExpansionsPanel.InvalidateCatalog();
                foreach (var map in ready.GetAwaiter().GetResult())
                    if (map.DllPath != null && map.ManifestOnly && map.HasWorldOrigin && Seen.Add(map.Id))
                        Pending.Enqueue(map);
            }
            if (Pending.Count == 0 || UnityEngine.Time.realtimeSinceStartup < _checkAt) return;
            _checkAt = UnityEngine.Time.realtimeSinceStartup + .3f;
            if (!Placement.RealPlotFactory.ContextReady() || NativeSceneLoader.Index == null ||
                UI.PlotsMenuUI.IsVisible || SceneBuilderTool.ToolOpen) return;
            if (_slot != ModDataManager.CurrentSlotId) { Reset(); return; }
            if (ModDataManager.PeekCurrentSlot() != _slot) return;
            var save = ModDataManager.GetCurrentData();
            var mapToPlace = Pending.Dequeue();
            if (save == null || !File.Exists(mapToPlace.DllPath) ||
                save.AreaZones.Any(a => string.Equals(a?.PackageId, mapToPlace.Id, StringComparison.OrdinalIgnoreCase)) ||
                save.DisabledExpansions?.Contains(mapToPlace.Id, StringComparer.OrdinalIgnoreCase) == true) return;
            bool es = Loc.Current == Loc.Lang.ES;
            try
            {
                var request = AreaMapService.Review(mapToPlace);
                if (request.SameMap != null) return;
                if (request.Existing.Count != 0)
                {
                    // Never remove or overlap an existing creation without the player's choice.
                    SceneBuilderTool.SetNotice(mapToPlace.Name + (es
                        ? " · Hay construcciones. Elegí cómo instalar en F5 → Expansions."
                        : " · Existing builds. Choose how to install in F5 → Expansions."), 10f);
                    ModEntry.LogInfo($"[Expansions] {mapToPlace.Name}: {request.Existing.Count} piezas en el área. Pendiente en F5.");
                    return;
                }
                AreaMapService.Install(request);
                SceneBuilderTool.SetNotice(mapToPlace.Name + (es ? " · Expansión instalada" : " · Expansion installed"), 6f);
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("Expansions.Auto:" + mapToPlace.Id, ex);
                SceneBuilderTool.SetNotice(mapToPlace.Name + " · " + ex.Message, 10f);
            }
        }
    }
}
