using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SceneBuilder;
using UnityEngine;
using Theme = SlimeCorralSpawn.Themes.RanchMenuTheme;

namespace SlimeCorralSpawn.Marketplace
{
    internal static class ExpansionsPanel
    {
        private enum Tab { Catalog, Local, Creator }
        private static Tab _tab;
        private static string _search = "";
        private static IReadOnlyList<AreaMapPackage> _installed = Array.Empty<AreaMapPackage>();
        private static IReadOnlyList<AreaMapPackage> _local = Array.Empty<AreaMapPackage>();
        private static bool _busy;
        private static bool _catalogDirty = true;
        private static bool _localDirty = true;
        private static string _status = "";
        private static bool _error;
        private static string _title = "", _author = "", _description = "";
        private static AreaMapPackage _selected;
        private static string _confirmDeleteId, _confirmZoneId;
        private static AreaMapService.Installation _pendingInstall;
        private static GUIStyle _titleStyle, _bodyStyle, _wrapStyle, _buttonStyle;
        private static bool _pointerEnabled;
        private static string _focusedField = "";
        private static bool _selectAll;

        public static void ClearTextFocus()
        {
            _pendingInstall = null;
            _confirmZoneId = _confirmDeleteId = null;
            _focusedField = "";
            _selectAll = false;
        }

        internal static void InvalidateCatalog() => _catalogDirty = _localDirty = true;

        public static void NotifyLocalMapSaved()
        {
            _localDirty = true;
            _catalogDirty = true;
            if (!string.IsNullOrEmpty(_selected?.DllPath))
                Status(T("DLL en Mods: ", "DLL in Mods: ") + Path.GetFileName(_selected.DllPath));
        }

        internal static void NotifyCaptureFailed(string message) => Status(message, true);

        /// <summary>Abre el creador con los datos de la última captura local.</summary>
        public static void OfferPublish(AreaMapPackage package)
        {
            if (package == null) return;
            _tab = Tab.Creator;
            _selected = package;
            _title = string.IsNullOrWhiteSpace(package.Name) ? "Mi mapa" : package.Name.Trim();
            if (_title.Length > 80) _title = _title.Substring(0, 80);
            if (string.IsNullOrWhiteSpace(_author)) _author = "AlkaPrime";
            _description = "";
            _focusedField = "description";
            _selectAll = false;
            Status(package.SaveTask is { IsCompleted: false }
                ? T("Generando la DLL en Mods…", "Building the DLL in Mods…")
                : "");
        }

        private static string T(string es,string en)=>Loc.Native(es,en);

        private static void Styles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _bodyStyle = new GUIStyle { fontSize = 13, alignment = TextAnchor.MiddleLeft };
            _wrapStyle = new GUIStyle { fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _buttonStyle = new GUIStyle
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
        }

        private static bool Button(Rect rect, string label, Color fill, bool available = true)
        {
            var e = Event.current;
            bool hover = available && _pointerEnabled && rect.Contains(e.mousePosition);
            Theme.Surface(rect, hover ? Color.Lerp(fill, Theme.Tile, .14f) : fill, Theme.Edge, 7, true);
            Color ink = available ? Theme.ContrastText(fill) : Theme.Muted;
            Theme.Label(rect, label, _buttonStyle, ink, 9);
            if (!hover || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            _focusedField = "";
            _selectAll = false;
            return true;
        }

        private static void Status(string text, bool error = false)
        {
            _status = text;
            _error = error;
        }

        private static void Run<TValue>(string pending, Func<Task<TValue>> operation, Action<TValue> done)
        {
            if (_busy) return;
            _busy = true;
            Status(pending);
            _ = Task.Run(async () =>
            {
                try
                {
                    TValue result = await operation().ConfigureAwait(false);
                    AsyncTaskQueue.Post(() =>
                    {
                        _busy = false;
                        try { done(result); }
                        catch (Exception ex) { Status(ex.Message, true); }
                    });
                }
                catch (Exception ex)
                {
                    AsyncTaskQueue.Post(() => { _busy = false; Status(ex.Message, true); });
                }
            });
        }

        public static void Draw(float x, ref float y, float width, bool pointerEnabled = true)
        {
            _pointerEnabled = pointerEnabled;
            Styles();
            if (_pendingInstall != null)
            {
                DrawInstallationChoice(x, ref y, width);
                return;
            }
            var hero = new Rect(x, y, width, 78);
            Theme.Surface(hero, Theme.Mint, Theme.Edge, 10, true);
            Theme.Label(new Rect(x + 13, y + 8, width - 25, 24), "Expansions", _titleStyle, Theme.TealInk);
            Theme.Label(new Rect(x + 13, y + 34, width - 25, 36),
                T("Las DLL de Mods se colocan al entrar. Si hay construcciones, pulsá Instalar para elegir.",
                  "Maps in Mods load on entry. If there are existing builds, choose Install to review."),
                _wrapStyle, Theme.Muted);
            y += 89;

            float tabWidth = (width - 12) / 3;
            for (int i = 0; i < 3; i++)
            {
                var view = (Tab)i;
                string title = i == 0 ? T("Instaladas", "Installed") : i == 1 ? T("Mis mapas", "My maps") : T("Creador", "Creator");
                var tabRect = new Rect(x + i * (tabWidth + 6), y, tabWidth, 32);
                if (Button(tabRect, title, _tab == view ? Theme.Teal : Theme.Tile, !_busy))
                {
                    _tab = view;
                    ClearTextFocus();
                    if (_tab == Tab.Catalog) _catalogDirty = true;
                    if (_tab != Tab.Catalog) _localDirty = true;
                }
            }
            y += 42;
            if (!string.IsNullOrWhiteSpace(_status))
            {
                Theme.Label(new Rect(x + 4, y, width - 8, 35), _status, _wrapStyle, _error ? Theme.PinkInk : Theme.TealInk);
                y += 39;
            }
            switch (_tab)
            {
                case Tab.Catalog:
                    if (_catalogDirty && !_busy) RefreshCatalog();
                    DrawCatalog(x, ref y, width);
                    break;
                case Tab.Local:
                    if (_localDirty && !_busy) RefreshLocal();
                    DrawLocal(x, ref y, width);
                    break;
                case Tab.Creator:
                    if (_localDirty && !_busy) RefreshLocal();
                    DrawCreator(x, ref y, width);
                    break;
            }
        }

        private static void DrawCatalog(float x, ref float y, float width)
        {
            float half = (width - 6) / 2;
            if (Button(new Rect(x, y, half, 30), T("Actualizar", "Refresh"), Theme.Tile, !_busy))
                RefreshCatalog();
            DrawExpansionsFolderButton(new Rect(x + half + 6, y, half, 30));
            y += 38;
            _search = TextEntry(new Rect(x, y, width, 30), "expansion_search", _search, 96, false,
                T("Buscar mapas instalados", "Search installed maps"));
            y += 39;
            foreach (var package in _installed)
            {
                if (!package.Name.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                DrawExpansionCard(x, ref y, width, package);
            }
            foreach (var zone in AreaMapService.InstalledZones().ToArray())
            {
                if (zone?.CustomWorld == true) continue;
                if (zone == null || _installed.Any(p => p.Id == zone.PackageId) ||
                    !(zone.Name ?? "").Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                Theme.Label(new Rect(x + 4, y, width - 8, 24), zone.Name, _titleStyle, Theme.Ink);
                y += 27;
                DrawRemoveZone(x, ref y, width, zone);
            }
            if (_installed.Count == 0 && !_busy)
            {
                Theme.Label(new Rect(x + 4, y, width - 8, 35),
                    T("Todavía no hay DLL de mapas en Mods.", "There are no map DLLs in Mods yet."), _wrapStyle, Theme.Muted);
                y += 40;
            }
        }

        private static void RefreshCatalog()
        {
            _catalogDirty = false;
            Run(T("Leyendo las expansiones de Mods…", "Reading expansions from Mods…"),
                () => Task.FromResult(AreaMapService.ListExpansions()), maps => { _installed = maps; Status(""); });
        }

        private static string Counts(int pieces, int spawners) =>
            pieces + T(" elementos", " elements") + "  ·  " + spawners + " spawners";

        private static void DrawExpansionCard(float x, ref float y, float width, AreaMapPackage package)
        {
            string info = Counts(package.PieceCount, package.SpawnerCount);
            if (!string.IsNullOrWhiteSpace(package.Author)) info += "  ·  " + package.Author;
            bool confirm = _confirmDeleteId == package.Id;
            float height = confirm ? 118f : 108f;
            Theme.Surface(new Rect(x, y, width, height), Theme.Tile, Theme.Edge, 8, true);
            Theme.Label(new Rect(x + 10, y + 6, width - 52, 24), package.Name, _titleStyle, Theme.Ink);
            Theme.Label(new Rect(x + 10, y + 30, width - 20, 22), info, _bodyStyle, Theme.Muted);

            var xRect = new Rect(x + width - 36, y + 8, 26, 26);
            if (Button(xRect, "X", confirm ? Theme.Danger : Theme.Rose, !_busy))
            {
                _confirmZoneId = null;
                if (!confirm) _confirmDeleteId = package.Id;
                else
                {
                    _confirmDeleteId = null;
                    UninstallMap(package);
                }
            }

            float half = (width - 26) / 2f;
            float by = y + 56;
            if (Button(new Rect(x + 8, by, half, 30), T("Instalar", "Install"), Theme.Teal, !_busy))
                BeginPlacement(package);
            if (Button(new Rect(x + 14 + half, by, half, 30), T("Re-guardar la zona", "Re-save zone"), Theme.Mint, !_busy))
                ResaveZone(package);

            if (confirm)
            {
                Theme.Label(new Rect(x + 10, y + 88, width - 20, 22),
                    T("X otra vez: saca el mapa de la partida y de la lista.",
                      "X again: removes the map from the save and the list."),
                    _wrapStyle, Theme.PinkInk);
            }
            y += height + 8;
            if (!confirm && package.HasWorldOrigin)
            {
                if (Button(new Rect(x, y, width, 28), T("Ubicar en otro lugar", "Place somewhere else"), Theme.Tile, !_busy))
                    BeginPlacement(package, chooseLocation: true);
                y += 35;
            }
            if (!confirm)
                foreach (var zone in AreaMapService.InstalledZones().ToArray())
                    if (zone?.PackageId == package.Id) DrawRemoveZone(x, ref y, width, zone);
        }

        private static void DrawRemoveZone(float x, ref float y, float width, SaveData.AreaZoneSaveEntry zone)
        {
            if (string.IsNullOrEmpty(zone.Id)) return;
            string location = zone.Origin?.Length == 3 ? $" · {zone.Origin[0]:0.#}, {zone.Origin[1]:0.#}, {zone.Origin[2]:0.#}" : "";
            Theme.Label(new Rect(x + 4, y, width - 8, 22), T("Instalación", "Installation") + location, _bodyStyle, Theme.Ink);
            y += 25f;
            bool builds = _confirmZoneId == "build/" + zone.Id;
            bool whole = _confirmZoneId == zone.Id;
            if (!builds && !whole)
            {
                if (Button(new Rect(x, y, width, 29), T("Borrar estructuras y spawners", "Remove builds and spawners"), Theme.Rose, !_busy))
                { _confirmDeleteId = null; _confirmZoneId = "build/" + zone.Id; }
                y += 33f;
                if (Button(new Rect(x, y, width, 29), T("Borrar zona", "Delete zone"), Theme.Tile, !_busy))
                { _confirmDeleteId = null; _confirmZoneId = zone.Id; }
                y += 36f;
                return;
            }

            string detail = builds
                ? T("Quita las construcciones y los spawners de esta copia. Conserva las parcelas y la DLL.",
                    "Removes this copy’s builds and spawners. Keeps plots and DLL.")
                : T("Quita toda esta copia, incluidas parcelas y spawners. Conserva la DLL.",
                    "Removes this entire copy, including plots and spawners. Keeps the DLL.");
            Theme.Label(new Rect(x + 4, y, width - 8, 52), detail, _wrapStyle, Theme.Ink);
            y += 54f;
            if (Button(new Rect(x, y, width * .62f, 29), T("Confirmar borrado", "Confirm removal"), Theme.Danger, !_busy))
            {
                _confirmZoneId = null;
                try
                {
                    int n = AreaMapService.RemoveInstallation(zone.PackageId, zone.Id, builds);
                    Status(T($"Se quitaron {n} piezas de esta copia. Se conservó la DLL.",
                             $"Removed {n} pieces from this copy. Kept the DLL."));
                }
                catch (Exception ex) { Status(ex.Message, true); }
            }
            if (Button(new Rect(x + width * .64f, y, width * .36f, 29),
                T("Cancelar", "Cancel"), Theme.Tile, !_busy)) _confirmZoneId = null;
            y += 36f;
        }

        private static void UninstallMap(AreaMapPackage package)
        {
            if (package == null) return;
            try
            {
                bool deleteDll = !string.IsNullOrEmpty(package.DllPath) && string.IsNullOrEmpty(package.EmbeddedResource);
                int n = AreaMapService.Uninstall(package, deleteDll);
                if (_selected?.Id == package.Id) _selected = null;
                if (deleteDll)
                {
                    _installed = _installed.Where(p => p.Id != package.Id).ToList();
                    _local = _local.Where(p => p.Id != package.Id).ToList();
                }
                _catalogDirty = true;
                _localDirty = true;
                Status(deleteDll
                    ? T("Mapa desinstalado y DLL borrada (", "Map uninstalled and DLL deleted (") + n + T(" piezas).", " pieces).")
                    : T("Mapa sacado de la partida (", "Map removed from the save (") + n + T(" piezas).", " pieces)."));
            }
            catch (Exception ex) { Status(ex.Message, true); }
        }

        private static void ResaveZone(AreaMapPackage package)
        {
            if (package == null) return;
            try
            {
                if (AreaMapService.TryWorldBox(package,
                    AreaMapService.InstalledZones().FirstOrDefault(z => z != null && z.PackageId == package.Id),
                    out _, out _))
                {
                    var captured = AreaMapService.RecaptureProgress(package);
                    _selected = captured;
                    _title = captured.Name;
                    if (_title.Length > 80) _title = _title.Substring(0, 80);
                    _author = string.IsNullOrWhiteSpace(captured.Author) ? _author : captured.Author;
                    _tab = Tab.Creator;
                    captured.SaveTask = Task.Run(() => AreaMapService.SaveExpansion(captured, captured.Name, captured.Author, captured.Description));
                    OfferPublish(captured);
                    Status(T("Re-guardando «", "Re-saving “") + captured.Name + T("» con tu progreso…", "” with your progress…"));
                    _catalogDirty = true;
                    _localDirty = true;
                    return;
                }
            }
            catch (Exception ex) { Status(ex.Message, true); return; }

            string next = AreaMapService.NextRevisionName(package.Name);
            SectionStampTool.BeginCapture(true, next);
            Status(T("Marcá las dos esquinas otra vez para guardar «", "Mark the two corners again to save “") + next + "».");
        }

        private static bool MapRow(float x, ref float y, float width, string title, string info, string description, string action)
        {
            bool detail = !string.IsNullOrWhiteSpace(description);
            float height = detail ? 95 : 64;
            Theme.Surface(new Rect(x, y, width, height), Theme.Tile, Theme.Edge, 8, true);
            float actionWidth = Math.Min(155, width * .44f);
            Theme.Label(new Rect(x + 10, y + 5, width - 18, 23), title, _titleStyle, Theme.Ink);
            Theme.Label(new Rect(x + 10, y + 29, width - (detail ? 18 : actionWidth + 28), 24), info, _bodyStyle, Theme.Muted);
            if (detail)
            {
                string excerpt = description.Replace('\n', ' ').Replace('\r', ' ');
                if (excerpt.Length > 150) excerpt = excerpt.Substring(0, 147) + "…";
                Theme.Label(new Rect(x + 10, y + 51, width - actionWidth - 28, 34), excerpt, _wrapStyle, Theme.Ink);
            }
            bool clicked = Button(new Rect(x + width - actionWidth - 8, y + height - 40, actionWidth, 31),
                action, Theme.Teal, !_busy);
            y += height + 9;
            return clicked;
        }

        private static void DrawLocal(float x, ref float y, float width)
        {
            DrawLocalActions(x, ref y, width);
            foreach (var package in _local)
                DrawExpansionCard(x, ref y, width, package);
            if (_local.Count == 0 && !_busy)
            {
                Theme.Label(new Rect(x + 4, y, width - 8, 45),
                    T("Marcá dos esquinas (free cam, aire OK) para guardar tu primer mapa.",
                        "Mark two corners (free cam, air OK) to save your first map."), _wrapStyle, Theme.Muted);
                y += 51;
            }
        }

        private static void DrawLocalActions(float x, ref float y, float width)
        {
            if (Button(new Rect(x, y, width, 36), T("Capturar mapa con dos esquinas", "Capture map between two corners"), Theme.Teal, !_busy))
            {
                _selected = null;
                SectionStampTool.BeginCapture(true);
            }
            y += 43;
            float half = (width - 6) / 2;
            if (Button(new Rect(x, y, half, 30), T("Actualizar biblioteca", "Refresh library"), Theme.Tile, !_busy))
                RefreshLocal();
            DrawExpansionsFolderButton(new Rect(x + half + 6, y, half, 30));
            y += 39;
        }

        private static void DrawExpansionsFolderButton(Rect rect)
        {
            if (!Button(rect, T("Carpeta de expansiones", "Expansions folder"), Theme.Tile, !_busy))
                return;
            OpenModsFolder();
        }

        internal static void OpenModsFolder()
        {
            try
            {
                string folder = Directory.CreateDirectory(ExpansionDll.ModsDirectory).FullName;
                using var explorer = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception ex) { Status(ex.Message, true); }
        }

        private static void RefreshLocal()
        {
            _localDirty = false;
            Run(T("Leyendo mapas guardados…", "Reading saved maps…"),
                () => Task.FromResult(AreaMapService.ListExpansions()), maps => { _local = maps; Status(""); });
        }

        internal static void BeginPlacement(AreaMapPackage package, bool chooseLocation = false)
        {
            if (package == null) return;
            chooseLocation = chooseLocation || !package.HasWorldOrigin;
            var pick = package;
            Run(T("Preparando los assets del mapa…", "Preparing map assets…"), () => Task.Run(() =>
            {
                AreaMapService.PrepareAssets(pick);
                return pick;
            }), ready =>
            {
                try
                {
                    if (chooseLocation)
                    {
                        SectionStampTool.BeginMapPlacement(ready);
                        return;
                    }
                    var request = AreaMapService.Review(ready);
                    if (request.Existing.Count > 0) ConfirmInstallation(request);
                    else CompleteInstallation(request, null);
                }
                catch (Exception ex) { Status(ex.Message, true); }
            });
        }

        internal static void ConfirmInstallation(AreaMapService.Installation request)
        {
#if !WORLDS_ONLY
            if(CustomSlimes.RanchScreen.RequestMaps(request.Package,request))return;
#endif
            UI.PlotsMenuUI.OpenExpansionsCreator();
            ClearTextFocus();
            _confirmDeleteId = null;
            _pendingInstall = request;
            Status("");
        }

        private static void DrawInstallationChoice(float x, ref float y, float width)
        {
            var request = _pendingInstall;
            var existing = request.Existing;
            string question = T($"Hay {existing.Count} elementos del mod en el área marcada, a cualquier altura. ¿Qué querés hacer?",
                $"There are {existing.Count} mod items in this footprint across all heights. What would you like to do?");
            if (existing.Strokes.Count + existing.Polygons.Count > 0)
                question += T(" Se incluyen trazos y polígonos completos con puntos dentro del área.",
                    " This includes entire strokes and polygons with points in the area.");
            Theme.Surface(new Rect(x, y, width, 123), Theme.Mint, Theme.Edge, 10, true);
            Theme.Label(new Rect(x + 12, y + 7, width - 24, 25), request.Package.Name, _titleStyle, Theme.TealInk);
            Theme.Label(new Rect(x + 12, y + 33, width - 24, 84), question, _wrapStyle, Theme.Ink);
            y += 133;
            string keep = request.SameMap != null
                ? T("Conservar la instalación actual", "Keep current installation")
                : T("Instalar y conservar lo que hay", "Install and keep existing items");
            if (Button(new Rect(x, y, width, 38), keep, Theme.Teal))
                CompleteInstallation(request, false);
            y += 46;
            if (Button(new Rect(x, y, width, 38),
                T($"Quitar {existing.Count} elementos e instalar", $"Remove {existing.Count} items and install"), Theme.Danger))
                CompleteInstallation(request, true);
            y += 46;
            if (Button(new Rect(x, y, width, 35), T("Cancelar", "Cancel"), Theme.Tile))
                _pendingInstall = null;
            y += 43;
        }

        private static void CompleteInstallation(AreaMapService.Installation request, bool? replace)
        {
            _pendingInstall = null;
            try
            {
                var zone = AreaMapService.Install(request, replace);
                Status(zone == request.SameMap
                    ? T("Se conservó la instalación de ", "Kept the installation of ") + zone.Name
                    : T("Zona guardada. Cargando los modelos de ", "Area saved. Loading models for ") + zone.Name);
                _localDirty = true;
            }
            catch (Exception ex) { Status(ex.Message, true); }
        }

        internal static void OpenCreator()
        {
            _tab = Tab.Creator;
            UI.PlotsMenuUI.OpenExpansionsCreator();
        }

        private static void DrawCreator(float x, ref float y, float width)
        {
            Theme.Label(new Rect(x + 4, y, width - 8, 40),
                _selected != null
                    ? T("Podés editar el título y generar la DLL de nuevo para compartirla.",
                        "You can edit the title and rebuild the DLL to share it.")
                    : T("Marcá dos esquinas y pulsá Enter para generar la DLL en Mods.",
                        "Mark two corners and press Enter to build the DLL in Mods."),
                _wrapStyle, Theme.Ink);
            y += 46;
            DrawLocalActions(x, ref y, width);

            if (_selected == null)
            {
                foreach (var package in _local)
                {
                    if (MapRow(x, ref y, width, package.Name, Counts(package.PieceCount, package.SpawnerCount), "",
                        T("Elegir mapa", "Choose map")))
                    {
                        _selected = package;
                        _title = package.Name?.Trim() ?? "";
                        if (_title.Length > 80) _title = _title.Substring(0, 80);
                        if (string.IsNullOrWhiteSpace(_author)) _author = "AlkaPrime";
                        _description = "";
                    }
                }
                if (_local.Count == 0 && !_busy)
                {
                    Theme.Label(new Rect(x + 4, y, width - 8, 40),
                        T("Todavía no tenés mapas. Capturá uno primero.",
                            "You have no maps yet. Capture one first."), _wrapStyle, Theme.Muted);
                    y += 46;
                }
                return;
            }

            _title = Input(x, ref y, width, "title", T("Título del mapa", "Map title"), _title, 80);
            _author = Input(x, ref y, width, "author", T("Autor", "Author"), _author, 40);
            _description = Input(x, ref y, width, "description", T("Descripción", "Description"), _description, 2000, false, 86);

            float half = (width - 6) / 2;
            if (Button(new Rect(x, y, half, 35), T("Cambiar mapa", "Choose another"), Theme.Tile, !_busy))
                _selected = null;

            bool saving = _selected?.SaveTask is { IsCompleted: false };
            if (Button(new Rect(x + half + 6, y, half, 35), T("Generar DLL", "Build DLL"), Theme.Teal,
                !_busy && !saving && _selected != null && _title.Trim().Length >= 3))
            {
                var package = _selected;
                string title = _title.Trim(), author = _author.Trim(), description = _description.Trim();
                Run(T("Generando la DLL…", "Building the DLL…"),
                    () => Task.FromResult(AreaMapService.SaveExpansion(package, title, author, description)),
                    path =>
                    {
                        _catalogDirty = true;
                        _localDirty = true;
                        Status(T("DLL en Mods: ", "DLL in Mods: ") + Path.GetFileName(path));
                    });
            }
            if (saving)
                Theme.Label(new Rect(x, y + 37, width, 20), T("Guardando la captura…", "Saving the capture…"), _bodyStyle, Theme.Muted);
            y += saving ? 59 : 43;
        }

        private static string Input(float x, ref float y, float width, string key, string label, string value, int limit, bool secret = false, float boxHeight = 30)
        {
            Theme.Label(new Rect(x + 3, y, width - 6, 20), label, _bodyStyle, Theme.Muted);
            value = TextEntry(new Rect(x, y + 20, width, boxHeight), key, value, limit, secret, "");
            y += 24 + boxHeight;
            return value;
        }

        private static string TextEntry(Rect rect, string key, string value, int limit, bool secret, string hint)
        {
            var e = Event.current;
            bool focused = _focusedField == key;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (_pointerEnabled && rect.Contains(e.mousePosition))
                {
                    _focusedField = key;
                    _selectAll = false;
                    focused = true;
                    e.Use();
                }
                else if (focused)
                {
                    _focusedField = "";
                    _selectAll = false;
                    focused = false;
                }
            }
            if (focused && !_busy && e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    _focusedField = "";
                    _selectAll = false;
                    e.Use();
                }
                else if ((e.control || e.command) && e.keyCode == KeyCode.A)
                {
                    _selectAll = true;
                    e.Use();
                }
                else if ((e.control || e.command) && e.keyCode == KeyCode.V)
                {
                    try
                    {
                        string prefix = _selectAll ? "" : value;
                        string pasted = (GUIUtility.systemCopyBuffer ?? "").Replace('\r', ' ').Replace('\n', ' ');
                        value = prefix + pasted.Substring(0, Math.Min(limit - prefix.Length, pasted.Length));
                        _selectAll = false;
                    }
                    catch { }
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Backspace || e.keyCode == KeyCode.Delete)
                {
                    if (_selectAll) value = "";
                    else if (value.Length > 0)
                    {
                        int step = value.Length > 1 && char.IsSurrogatePair(value, value.Length - 2) ? 2 : 1;
                        value = value.Substring(0, value.Length - step);
                    }
                    _selectAll = false;
                    e.Use();
                }
                else if (!e.control && !e.command && e.character != '\0' && !char.IsControl(e.character))
                {
                    if (_selectAll) value = "";
                    if (value.Length < limit) value += e.character;
                    _selectAll = false;
                    e.Use();
                }
            }
            Theme.Surface(rect, focused && _selectAll ? Theme.Blush : Theme.Tile, focused ? Theme.Teal : Theme.Edge, 7);
            if (Theme.Painting)
            {
                string shown = secret ? new string('*', value.Length) : value;
                if (focused && (int)(Time.unscaledTime * 2) % 2 == 0) shown += "|";
                string caption = shown.Length == 0 && !focused ? hint : shown;
                var content = new Rect(rect.x + 8, rect.y + 4, rect.width - 16, rect.height - 8);
                bool wrap = rect.height > 40f;
                if (!wrap)
                {
                    while (caption.Length > 1 && _bodyStyle.CalcSize(new GUIContent(caption)).x > content.width)
                        caption = caption.Substring(Math.Max(1, caption.Length / 8));
                }
                Theme.Label(content, caption, wrap ? _wrapStyle : _bodyStyle, shown.Length == 0 ? Theme.Muted : Theme.Ink);
            }
            return value;
        }
    }
}
