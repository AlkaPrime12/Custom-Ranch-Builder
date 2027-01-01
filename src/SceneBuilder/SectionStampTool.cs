using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using SlimeCorralSpawn.Gadgets;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.Themes;
using SlimeCorralSpawn.AreaMaps;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Herramienta Sección: dos esquinas → captura modelos colocados relativos al centro →
    /// se puede sellar/pegar en otro sitio (= zonas custom sin portar SR1).
    /// </summary>
    internal static class SectionStampTool
    {
        public static bool Active { get; private set; }
        public static bool PlaceMode { get; private set; }

        private static Vector3 _a, _b;
        private static bool _hasA, _hasB;
        private static GUIStyle _hud, _small;
        private static bool _styles;
        private static SectionStamp _clipboard;
        private static string _status = "";
        private static float _activateAt;
        private static float _showStatusUntil;
        private static bool _community;
        private static string _forcedName;
        private static AreaMapPackage _map;
        private static Task _prepareMap;
        private static Task<string> _saveMap;
        private static int _savingPieces;
        private static int _savingSpawners;
        private static GameObject _ghost;
        private static Material _ghostMat;

        public static Bounds? Box
        {
            get
            {
                if (!_hasA || !_hasB) return null;
                var c = (_a + _b) * 0.5f;
                var s = new Vector3(Mathf.Abs(_b.x - _a.x), Mathf.Abs(_b.y - _a.y) + (_community ? 40f : 20f), Mathf.Abs(_b.z - _a.z));
                if (s.x < 1f) s.x = 1f;
                if (s.z < 1f) s.z = 1f;
                return new Bounds(c, s);
            }
        }

        public static void BeginCapture(bool community = false, string forcedName = null)
        {
            Active = true; PlaceMode = false; _hasA = _hasB = false; _status = "";
            _community = community;
            _forcedName = forcedName;
            _map = null;
            _prepareMap = null;
            TakeInput();
            ModEntry.LogInfo("[Seccion] captura ON — free cam · click 1ra esquina, click 2da (aire OK), ENTER guarda, ESC cancela.");
        }

        /// <summary>Ubicación manual para otra zona y para archivos anteriores a WorldOrigin.</summary>
        public static void BeginMapPlacement(AreaMapPackage package)
        {
            if (package == null) return;
            _community = true;
            _map = package;
            _prepareMap = package.PreparedModels == null ? Task.Run(() => AreaMapService.PrepareAssets(package)) : null;
            Active = true;
            PlaceMode = true;
            _hasA = _hasB = false;
            _status = "";
            TakeInput();
        }

        private static void TakeInput()
        {
            _activateAt = Time.realtimeSinceStartup + 0.22f;
            UI.PlotsMenuUI.CloseMenu();
            UI.GameInputBlock.Want("SectionStamp", true, allowLook: true, allowMove: true);
            UI.CursorGuard.WantLock("SectionStamp", true);
            UI.CursorGuard.Lock();
            try { GadgetEditor.BeginExternalFreeCam(); } catch { }
        }

        public static void BeginPlace()
        {
            if (_clipboard == null || _clipboard.Parts == null || _clipboard.Parts.Count == 0)
            {
                SetStatus(Loc.T("section_empty"));
                return;
            }
            Active = true; PlaceMode = true; _status = "";
            _community = false; _map = null; _prepareMap = null;
            TakeInput();
        }

        public static void Cancel()
        {
            Active = false; PlaceMode = false; _hasA = _hasB = false;
            _community = false;
            _forcedName = null;
            _map = null;
            _prepareMap = null;
            DestroyGhost();
            try { GadgetEditor.EndExternalFreeCam(); } catch { }
            UI.GameInputBlock.Want("SectionStamp", false);
            UI.CursorGuard.WantLock("SectionStamp", false);
            try { UI.CursorGuard.Lock(); } catch { }
        }

        internal static void Update()
        {
            if (_saveMap != null && _saveMap.IsCompleted)
            {
                try
                {
                    string dll = _saveMap.GetAwaiter().GetResult();
                    Marketplace.ExpansionsPanel.NotifyLocalMapSaved();
                    SetStatus($"DLL en Mods: {System.IO.Path.GetFileName(dll)} · {_savingPieces} elementos · {_savingSpawners} spawners.");
                }
                catch (Exception ex)
                {
                    SetStatus(ex.Message);
                    Marketplace.ExpansionsPanel.NotifyCaptureFailed(ex.Message);
                }
                _saveMap = null;
            }
            if (!Active) return;
            var cam = ModEntry.GetMainCamera();
            if (cam == null) return;

            try
            {
                if (GadgetEditor.ExternalFreeCamOwned)
                    GadgetEditor.ExternalFreeCamTick(true);
            }
            catch { }

            if (InputHelper.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            if (_prepareMap != null)
            {
                if (!_prepareMap.IsCompleted) return;
                try { _prepareMap.GetAwaiter().GetResult(); }
                catch (Exception ex) { SetStatus(ex.Message); Cancel(); return; }
                _prepareMap = null;
                _activateAt = Time.realtimeSinceStartup + 0.15f;
            }
            if (Time.realtimeSinceStartup < _activateAt) return;

            var ray = cam.ScreenPointToRay(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            bool surface = Physics.Raycast(ray, out RaycastHit hit, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // Air click allowed (HubSelectTool 2.1 style): fallback 30 m along the look ray.
            Vector3 punto = surface ? hit.point : ray.origin + ray.direction * 30f;

            if (PlaceMode)
            {
                if (InputHelper.GetMouseButtonDown(0))
                {
                    if (_map != null)
                    {
                        if (!surface) { SetStatus("Apuntá a una superficie para ubicar la zona."); return; }
                        try
                        {
                            if (_map.SectionKey != null) punto.y -= _map.SectionAnchorY;
                            var request = AreaMapService.Review(_map, punto);
                            if (request.Existing.Count > 0)
                            {
                                Cancel();
                                Marketplace.ExpansionsPanel.ConfirmInstallation(request);
                                return;
                            }
                            var zone = AreaMapService.Install(request);
                            SetStatus($"«{zone.Name}» guardada. Cargando los modelos…");
                            Cancel();
                        }
                        catch (Exception ex) { SetStatus(ex.Message); }
                        return;
                    }
                    int n = StampAt(punto);
                    SetStatus(string.Format(Loc.T("section_placed"), n));
                    Cancel();
                }
                return;
            }

            if (InputHelper.GetMouseButtonDown(0))
            {
                if (!_hasA) { _a = punto; _hasA = true; }
                else { _b = punto; _hasB = true; }
            }
            if (_hasA && !_hasB) _b = punto;
            if (_hasA) UpdateGhostVolume();
            else DestroyGhost();

            if ((InputHelper.GetKeyDown(KeyCode.Return) || InputHelper.GetKeyDown(KeyCode.KeypadEnter)) && _hasA && _hasB)
            {
                if (_community)
                {
                    if (_saveMap != null) { SetStatus("Esperá a que termine de guardarse el mapa anterior."); return; }
                    try
                    {
                        var box = Box.Value;
                        var origin = new Vector3(box.center.x, Mathf.Min(_a.y, _b.y), box.center.z);
                        var package = AreaMapService.Capture(box, origin,
                            string.IsNullOrWhiteSpace(_forcedName) ? null : _forcedName);
                        _savingPieces = package.PieceCount;
                        _savingSpawners = package.SpawnerCount;
                        ModEntry.LogInfo($"[Mapa] capturado {_savingPieces} elementos · {_savingSpawners} spawners · slot={SaveData.ModDataManager.CurrentSlotId}");
                        _saveMap = package.SaveTask = Task.Run(() => AreaMapService.SaveExpansion(package));
                        Marketplace.ExpansionsPanel.OfferPublish(package);
                        Cancel();
                        #if !WORLDS_ONLY
                        if(!CustomSlimes.RanchScreen.RequestMaps(package,null))
#endif
                            UI.PlotsMenuUI.OpenExpansionsCreator();
                    }
                    catch (Exception ex) { SetStatus(ex.Message); }
                    return;
                }
                _clipboard = CaptureBox(Box.Value);
                SectionStampStore.SaveLast(_clipboard);
                SetStatus(string.Format(Loc.T("section_captured"), _clipboard.Parts.Count));
                Cancel();
            }
        }

        private static void UpdateGhostVolume()
        {
            var box = Box;
            if (!box.HasValue) { DestroyGhost(); return; }
            var b = box.Value;
            if (_ghost == null)
            {
                _ghost = new GameObject("SCS_SectionGhost");
                _ghost.hideFlags = HideFlags.HideAndDontSave;
                _ghost.AddComponent<MeshFilter>();
                var mr = _ghost.AddComponent<MeshRenderer>();
                _ghostMat = PlacementManager.CreateColoredMaterial(new Color(0.25f, 0.95f, 0.75f, 0.28f), true);
                mr.material = _ghostMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var mf = _ghost.GetComponent<MeshFilter>();
            if (mf != null) mf.mesh = PlacementManager.CreateBoxMesh(b.size);
            _ghost.transform.position = b.center;
            _ghost.transform.rotation = Quaternion.identity;
        }

        private static void DestroyGhost()
        {
            if (_ghost != null) { try { UnityEngine.Object.Destroy(_ghost); } catch { } _ghost = null; }
            if (_ghostMat != null) { try { UnityEngine.Object.Destroy(_ghostMat); } catch { } _ghostMat = null; }
        }

        private static void SetStatus(string text)
        {
            _status = text;
            _showStatusUntil = Time.realtimeSinceStartup + 8f;
        }

        internal static void OnGUI()
        {
            bool hasStatus = !string.IsNullOrEmpty(_status) && Time.realtimeSinceStartup < _showStatusUntil;
            if (!Active && !hasStatus) return;
            EnsureStyles();

            if(hasStatus)SceneBuilderTool.SetNotice(_status,Mathf.Max(.05f,_showStatusUntil-Time.realtimeSinceStartup));
            if (!Active) return;
            var cam = ModEntry.GetMainCamera();
            if (cam == null) return;

            var box = Box;
            if (!PlaceMode && box.HasValue) DrawBox(cam, box.Value);
            if (_map != null && _prepareMap == null)
            {
                var ray = cam.ScreenPointToRay(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
                if (Physics.Raycast(ray, out RaycastHit hit, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    var footprint = new Vector3(_map.Size[0], 0.5f, _map.Size[2]);
                    DrawBox(cam, new Bounds(hit.point + Vector3.up * 0.3f, footprint));
                }
            }

            string title = _map != null ? "COLOCAR ZONA · " + _map.Name :
                _community ? "CAPTURAR MAPA" : PlaceMode ? Loc.T("section_place_title") : Loc.T("section_cap_title");

            string step = PlaceMode
                ? Loc.T("section_place_hint")
                : (!_hasA ? Loc.T("section_step1") : Loc.T("section_step2"));
            if (_map != null) step = _prepareMap != null ? "Preparando los assets de la zona…" :
                "Clic en una superficie para instalar · Esc cancela";
            else if (_community) step = !_hasA
                ? "Free cam · clic (aire OK) 1ª esquina · Esc cancela"
                : !_hasB ? "Free cam · clic 2ª esquina (ghost 3D) · Esc cancela"
                : "Enter abre título, descripción y subida · Clic cambia la 2ª esquina";

            if (!PlaceMode && box.HasValue)
            {
                if(_community)
                {
                    if(_summaryBox!=box.Value || Time.realtimeSinceStartup>=_summaryUntil)
                    {
                        _summaryBox=box.Value;_summaryUntil=Time.realtimeSinceStartup+.65f;
                        var data=AreaMapService.SelectPieces(SaveData.ModDataManager.GetCurrentData(),box.Value);
                        int total=data.Plots.Count+data.Structures.Count+data.Polygons.Count+data.Strokes.Count+data.SceneModels.Count+data.Spawners.Count;
                        _summary=Loc.Native($"{total} elementos   ·   {data.Plots.Count} parcelas   ·   {data.Spawners.Count} generadores",
                            $"{total} items   ·   {data.Plots.Count} plots   ·   {data.Spawners.Count} spawners");
                    }
                    step+="\n"+_summary;
                }
                else step+="    "+CountInside(box.Value)+" "+Loc.Native("modelos","models");
            }
            CustomSlimes.RanchScreen.BuildOverlay.Show(title,step);
        }

        private static Bounds _summaryBox;
        private static float _summaryUntil;
        private static string _summary;
        public static int CountInside(Bounds box)
        {
            int n = 0;
            try
            {
                foreach (var p in SceneBuilderManager.AllPlaced())
                    if (p.Valid && box.Contains(new Vector3(p.Position.x, box.center.y, p.Position.z))) n++;
            }
            catch { }
            return n;
        }

        private static SectionStamp CaptureBox(Bounds box)
        {
            var stamp = new SectionStamp { Name = "Seccion_" + DateTime.Now.ToString("HHmmss"), Center = box.center };
            stamp.Parts = new List<SectionPart>();
            var shared = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            // 1) Piezas ya colocadas por el mod
            foreach (var p in SceneBuilderManager.AllPlaced())
            {
                if (!p.Valid) continue;
                if (!box.Contains(new Vector3(p.Position.x, box.center.y, p.Position.z))) continue;
                string zk = p.Zone + "/" + p.Key;
                if (!shared.ContainsKey(zk)) shared[zk] = shared.Count;
                stamp.Parts.Add(new SectionPart
                {
                    Zone = p.Zone,
                    Key = p.Key,
                    RelPos = p.Position - box.center,
                    Rotation = p.Rotation,
                    Scale = p.Scale,
                });
            }

            // 2) Escenografía vanilla viva dentro de la caja (sellar zona real → custom)
            try { CaptureVanillaInBox(box, stamp, shared); } catch (Exception ex) { ModEntry.LogErrorOnce("SectionStamp.Vanilla", ex); }

            stamp.UniqueModels = shared.Count;
            return stamp;
        }

        /// <summary>Captura MeshFilter/LODGroup del mundo vanilla dentro de la caja y los registra en el catálogo.</summary>
        private static void CaptureVanillaInBox(Bounds box, SectionStamp stamp, Dictionary<string, int> shared)
        {
            var rends = UnityEngine.Object.FindObjectsOfType<MeshRenderer>(true);
            if (rends == null) return;
            var seenGo = new HashSet<int>();
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i]; if (r == null) continue;
                var go = r.gameObject; if (go == null) continue;
                if (go.name != null && go.name.StartsWith("SCS", StringComparison.Ordinal)) continue;
                Vector3 pos = go.transform.position;
                if (!box.Contains(new Vector3(pos.x, box.center.y, pos.z))) continue;

                // Preferir raíz de LODGroup
                Transform root = go.transform;
                try { var lg = go.GetComponentInParent<LODGroup>(); if (lg != null) root = lg.transform; } catch { }
                int id; try { id = root.gameObject.GetInstanceID(); } catch { continue; }
                if (!seenGo.Add(id)) continue;

                string key = root.name;
                if (string.IsNullOrEmpty(key)) continue;
                int par = key.IndexOf('('); if (par > 0) key = key.Substring(0, par).Trim();
                string zone = "zoneSection";
                try
                {
                    var sc = root.gameObject.scene;
                    if (sc.IsValid() && !string.IsNullOrEmpty(sc.name)) zone = sc.name;
                }
                catch { }

                try { SceneModelLibrary.ParkLiveSample(zone, key, root); } catch { }

                string zk = zone + "/" + key;
                if (!shared.ContainsKey(zk)) shared[zk] = shared.Count;
                var t = root;
                float scl = 1f;
                try { scl = (t.lossyScale.x + t.lossyScale.y + t.lossyScale.z) / 3f; } catch { }
                stamp.Parts.Add(new SectionPart
                {
                    Zone = zone,
                    Key = key,
                    RelPos = t.position - box.center,
                    Rotation = t.rotation,
                    Scale = scl <= 0f ? 1f : scl,
                });
            }
        }

        private static int StampAt(Vector3 worldCenter)
        {
            if (_clipboard?.Parts == null) return 0;
            int n = 0;
            foreach (var part in _clipboard.Parts)
            {
                try
                {
                    var info = SceneModelLibrary.FindModel(part.Zone, part.Key);
                    if (info == null) continue;
                    Vector3 pos = worldCenter + part.RelPos;
                    if (SceneBuilderManager.PlaceAndSave(info, pos, part.Rotation, part.Scale) != null) n++;
                }
                catch { }
            }
            return n;
        }

        public static void EnsureClipboardLoaded()
        {
            if (_clipboard != null) return;
            _clipboard = SectionStampStore.LoadLast();
        }

        public static bool HasClipboard
        {
            get { EnsureClipboardLoaded(); return _clipboard != null && _clipboard.Parts != null && _clipboard.Parts.Count > 0; }
        }

        private static void DrawBox(Camera cam, Bounds b)
        {
            Color col = new Color(0.35f, 1f, 0.6f, 0.95f);
            Vector3 c = b.center, e = b.extents;
            var pts = new Vector3[8];
            int k = 0;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        pts[k++] = c + new Vector3(e.x * sx, e.y * sy, e.z * sz);

            int[,] edges = { {0,1},{0,2},{0,4},{1,3},{1,5},{2,3},{2,6},{3,7},{4,5},{4,6},{5,7},{6,7} };
            for (int i = 0; i < edges.GetLength(0); i++)
            {
                Vector3 p0 = cam.WorldToScreenPoint(pts[edges[i, 0]]);
                Vector3 p1 = cam.WorldToScreenPoint(pts[edges[i, 1]]);
                if (p0.z <= 0f || p1.z <= 0f) continue;
                Line(p0, p1, col, 2f);
            }
        }

        private static void Line(Vector3 aS, Vector3 bS, Color col, float th)
        {
            Vector2 a = new Vector2(aS.x, Screen.height - aS.y);
            Vector2 b = new Vector2(bS.x, Screen.height - bS.y);
            float len = Vector2.Distance(a, b);
            if (len < 0.5f || len > 6000f) return;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            var old = GUI.matrix;
            GUIUtility.RotateAroundPivot(ang, a);
            UIKit.Fill(new Rect(a.x, a.y - th * 0.5f, len, th), col);
            GUI.matrix = old;
        }

        private static void EnsureStyles()
        {
            if (_styles) return;
            _styles = true;
            _hud = new GUIStyle { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _hud.normal.textColor = Themes.SlimeTheme.Themed(Themes.SlimeTheme.TextWhite);
            _small = new GUIStyle { fontSize = 11, alignment = TextAnchor.MiddleLeft };
            _small.normal.textColor = Themes.SlimeTheme.Themed(Themes.SlimeTheme.TextLightPink);
        }
    }

    [Serializable]
    internal sealed class SectionStamp
    {
        public string Name;
        public Vector3 Center;
        public int UniqueModels;
        public List<SectionPart> Parts;
    }

    [Serializable]
    internal sealed class SectionPart
    {
        public string Zone;
        public string Key;
        public Vector3 RelPos;
        public Quaternion Rotation;
        public float Scale;
    }

    internal static class SectionStampStore
    {
        private static readonly System.Text.Json.JsonSerializerOptions Format =
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        private static string Path =>
            System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SlimeRancher2", "SlimeCorralSpawn", "sections", "last_section.json");

        public static void SaveLast(SectionStamp s)
        {
            if (s == null) return;
            try
            {
                string dir = System.IO.Path.GetDirectoryName(Path);
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string json = System.Text.Json.JsonSerializer.Serialize(new SectionStampDto(s), Format);
                SaveData.ModDataManager.AtomicWrite(Path, json);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SectionStampStore.Save", ex); }
        }

        public static SectionStamp LoadLast()
        {
            try
            {
                if (!System.IO.File.Exists(Path)) return null;
                var dto = System.Text.Json.JsonSerializer.Deserialize<SectionStampDto>(System.IO.File.ReadAllText(Path), Format);
                return dto?.ToStamp();
            }
            catch { return null; }
        }

        [Serializable]
        private class SectionStampDto
        {
            public string Name;
            public float cx, cy, cz;
            public int UniqueModels;
            public List<SectionPartDto> Parts;

            public SectionStampDto() { }
            public SectionStampDto(SectionStamp s)
            {
                Name = s.Name; cx = s.Center.x; cy = s.Center.y; cz = s.Center.z;
                UniqueModels = s.UniqueModels;
                Parts = new List<SectionPartDto>();
                if (s.Parts != null)
                    foreach (var p in s.Parts)
                        Parts.Add(new SectionPartDto(p));
            }

            public SectionStamp ToStamp()
            {
                var s = new SectionStamp
                {
                    Name = Name,
                    Center = new Vector3(cx, cy, cz),
                    UniqueModels = UniqueModels,
                    Parts = new List<SectionPart>()
                };
                if (Parts != null)
                    foreach (var p in Parts) s.Parts.Add(p.ToPart());
                return s;
            }
        }

        [Serializable]
        private class SectionPartDto
        {
            public string Zone, Key;
            public float px, py, pz, qx, qy, qz, qw, Scale;
            public SectionPartDto() { }
            public SectionPartDto(SectionPart p)
            {
                Zone = p.Zone; Key = p.Key; Scale = p.Scale;
                px = p.RelPos.x; py = p.RelPos.y; pz = p.RelPos.z;
                qx = p.Rotation.x; qy = p.Rotation.y; qz = p.Rotation.z; qw = p.Rotation.w;
            }
            public SectionPart ToPart() => new SectionPart
            {
                Zone = Zone, Key = Key, Scale = Scale,
                RelPos = new Vector3(px, py, pz),
                Rotation = new Quaternion(qx, qy, qz, qw)
            };
        }
    }
}
