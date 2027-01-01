using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SlimeCorralSpawn.Placement;
using SlimeCorralSpawn.Plots;
using SlimeCorralSpawn.SaveData;
using SlimeCorralSpawn.SceneBuilder;
using SlimeCorralSpawn.Spawners;
using SlimeCorralSpawn.UI;
using UnityEngine;
using CompressionLevel = System.IO.Compression.CompressionLevel;

namespace SlimeCorralSpawn.AreaMaps
{
    internal sealed class AreaMapPackage
    {
        public int Version { get; set; } = 1;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool CustomWorld { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int WorldSky { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int WorldNightSky { get; set; }
        public List<MapDistrict> Districts {get;set;}=new();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int WorldSea { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int CloudTint { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int SunTint { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int MoonTint { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int SunSize { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int MoonSize { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public WeatherProfile Weather {get;set;}
        public string Id { get; set; }
        public string Name { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public WorldStory Story {get;set;}
        // Only Blank() creates studios. A downloaded manifest cannot request edit access.
        internal bool LocalStudio;
        internal bool TermsAccepted;
        public string Author { get; set; }
        public string Description { get; set; }
        public float[] Size { get; set; }
        /// <summary>Origen mundial exacto de la captura. Al instalar se vuelve a sumar → mismas coords.</summary>
        public float[] WorldOrigin { get; set; }
        public Dictionary<Guid,CustomSlimes.SlimeDesign> Species { get; set; }
        public Dictionary<string,CustomSlimes.SlimeDesign> LargoPages { get; set; }
        public ModSaveData Pieces { get; set; }
        [JsonIgnore] public int SpawnerCount => Pieces?.Spawners?.Count ?? 0;
        [JsonIgnore] public int PieceCount => SpawnerCount + Count(Pieces?.Plots) + Count(Pieces?.Structures) +
            Count(Pieces?.Strokes) + Count(Pieces?.Polygons) + Count(Pieces?.SceneModels) + Count(Pieces?.Encounters);
        [JsonIgnore] public bool HasWorldOrigin => WorldOrigin?.Length == 3 && WorldOrigin.All(float.IsFinite);
        [JsonIgnore] public int UnbundledModels { get; internal set; }
        private static int Count<T>(List<T> items) => items?.Count ?? 0;

        internal string SectionKey;
        internal float[] SectionOffset;
        internal float SectionAnchorY;
        internal bool ManifestOnly { get; set; }
        internal string DllPath { get; set; }
        internal string EmbeddedResource { get; set; }
        internal bool HasPortableSource => DllPath != null || EmbeddedResource != null;
        internal byte[] Archive { get; set; }
        internal List<string> PreparedModels { get; set; }
        internal int PreparedGeneration { get; set; }
        internal Task<string> SaveTask { get; set; }
    }

    internal static partial class AreaMapService
    {
        private const string Manifest = "map.json";
        private const string EmbeddedExpansionPrefix = "CRB.EmbeddedExpansion.";
        private const string StorePrefix = "scenestore/";
        internal const int MaxArchiveBytes = ExpansionDll.MaxArchiveBytes;
        private const int MaxManifestBytes = 32 * 1024 * 1024;
        private const int MaxPieces = 50_000;

        // Round-trip exacto de floats (sin recortar dígitos) → la zona vuelve al milímetro.
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            WriteIndented = false,
        };

        internal static ModSaveData SelectPieces(ModSaveData source,Bounds box)=>new ModSaveData
        {
            Plots = Select(source.Plots,p=>Contains(box,p.Position)),
            Structures = Select(source.Structures,p=>Contains(box,p.Position)),
            SceneModels = Select(source.SceneModels,p=>Contains(box,p.Position)),
            Spawners = Select(source.Spawners,p=>Contains(box,p.Position)),
            Encounters = Select(source.Encounters,p=>Contains(box,p.Position)),
            Strokes = Select(source.Strokes,p=>ContainsAny(box,p.Points)),
            Polygons = Select(source.Polygons,p=>ContainsAny(box,p.Verts))
        };

        public static AreaMapPackage Capture(Bounds box, Vector3 origin, string name)
        {
            if (!ModDataManager.HasLoadedSlot())
                throw new InvalidOperationException("No hay una partida cargada para copiar la zona.");
            ModSaveData source = ModDataManager.GetCurrentData();
            if (source == null)
                throw new InvalidOperationException("No hay una partida cargada para copiar la zona.");

            var pieces = SelectPieces(source,box);
            var package = new AreaMapPackage
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = string.IsNullOrWhiteSpace(name) ? "Zona " + DateTime.Now.ToString("dd-MM HH-mm-ss") : name.Trim(),
                Size = Array(box.size),
                WorldOrigin = Array(origin),
                Pieces = Clone(pieces),
            };
            if(CustomSlimes.MissionPacks.Capture(source.AreaZones,box,origin) is {} captured){
                package.Author="Sin firma";
                package.Story=captured.Publish(package.Id,package.Name,package.Author,null,false);
            }
            foreach(var e in package.Pieces.Encounters){e.Fed=0;e.Done=false;e.Dispensed=0;}
            Translate(package.Pieces, -origin, null);
            foreach (var point in BuildPositions(package.Pieces))
            {
                package.Size[0] = Math.Max(package.Size[0], Math.Abs(point.x) * 2f);
                package.Size[1] = Math.Max(package.Size[1], Math.Abs(point.y) * 2f);
                package.Size[2] = Math.Max(package.Size[2], Math.Abs(point.z) * 2f);
            }
            ValidateManifest(package);

            foreach (var piece in package.Pieces.SceneModels)
                if (MeshOverrideStore.HasOverrides(piece.UniqueId) || NeedsBundledAsset(piece.Zone, piece.Key) ||
                    (piece.Zone == SceneSolidTool.Zone && !SceneSolidTool.IsPrimitive(piece.Zone, piece.Key)))
                    throw new InvalidOperationException($"La pieza {piece.Key} tiene geometría editada localmente. Usá la pieza original o excluila para compartir sin copiar assets.");
            CustomSlimes.LargoBook.Capture(package);
            AttachNativeIds(package);
            return package;
        }

        private static void AttachNativeIds(AreaMapPackage package)
        {
            var resolver = new ExpansionArchive(NativeSceneLoader.Index, SceneModelStore.ModelsDir);
            foreach(var s in package.Pieces.Structures)if(s.Surface!=null){
                var a=GameSurfaces.Parse(s.Surface);
                if(a==null||NativeSceneLoader.Index?.Find(a.Zone,a.Key,a.Native)==null)throw new InvalidDataException("Textura no disponible");
            }
            foreach (var piece in package.Pieces.SceneModels)
            {
                piece.NativeId = resolver.Resolve(piece.Zone, piece.Key, piece.NativeId);
                foreach(var style in SceneFinish.Read(piece.Finish).Values){
                    if(style.Source?.StartsWith(GameSurfaces.Prefix)!=true)continue;
                    var a=GameSurfaces.Parse(style.Source);
                    if(a==null || NativeSceneLoader.Index?.Find(a.Zone,a.Key,a.Native)==null)
                        throw new InvalidDataException("Textura nativa no disponible: "+piece.Key);
                }
            }
        }

        internal static IReadOnlyList<AreaMapPackage> ListExpansions() => ListExpansionsExcept(null);

        internal static IReadOnlyList<AreaMapPackage> ListWorlds() => ListExpansionsExcept(null, true);
        internal static IReadOnlyList<AreaMapPackage> ListExpansionsExcept(HashSet<string> skip, bool? worlds = false)
        {
            var maps = new Dictionary<string, AreaMapPackage>(StringComparer.OrdinalIgnoreCase);
            var assembly = typeof(AreaMapService).Assembly;
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(EmbeddedExpansionPrefix, StringComparison.Ordinal)) continue;
                try
                {
                    using var stream = OpenEmbeddedExpansion(name);
                    var package = ReadManifest(stream);
                    package.EmbeddedResource = name;
                    maps[package.Id] = package;
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("Expansions:" + name, ex); }
            }

            string modsDirectory = ExpansionDll.ModsDirectory;
            var files = Directory.Exists(modsDirectory)
                ? Directory.EnumerateFiles(modsDirectory, "*.dll").OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                : Enumerable.Empty<string>();
            foreach (var file in files)
            {
                try
                {
                    using var stream = ExpansionDll.Open(file);
                    var package = ReadManifest(stream);
                    if (skip?.Contains(package.Id) == true) continue;
                    package.DllPath = file;
                    maps.TryAdd(package.Id, package);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or BadImageFormatException
                    or JsonException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
                {
                    if (Path.GetFileName(file).StartsWith(ExpansionDll.Prefix, StringComparison.OrdinalIgnoreCase))
                        ModEntry.LogErrorOnce("Expansions:" + Path.GetFileName(file), ex);
                }
            }
            return maps.Values.Where(p => !worlds.HasValue || p.CustomWorld == worlds).OrderBy(p => p.EmbeddedResource == null)
                .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Upgrade pre-ID installations in memory. Translate assigns the same ordinal
        // after plots and structures, even when a later edit removed another piece.
        internal static void RestoreNativeIds(ModSaveData save)
        {
            if (save.AreaZones == null || save.AreaZones.Count == 0 || save.SceneModels == null ||
                !save.SceneModels.Any(p => p?.NativeId == null && p?.UniqueId?.StartsWith("area_scene_", StringComparison.Ordinal) == true))
                return;
            var installed = ListExpansions();
            foreach (var area in save.AreaZones)
            {
                if (area == null) continue;
                var source = installed.FirstOrDefault(p => p.Id == area.PackageId)?.Pieces;
                if (source == null) continue;
                string prefix = "area_scene_" + area.Id + "_";
                foreach (var piece in save.SceneModels)
                {
                    if (piece?.NativeId != null || piece?.UniqueId?.StartsWith(prefix, StringComparison.Ordinal) != true ||
                        !int.TryParse(piece.UniqueId.Substring(prefix.Length), out int ordinal)) continue;
                    int i = ordinal - source.Plots.Count - source.Structures.Count - 1;
                    if ((uint)i >= (uint)source.SceneModels.Count) continue;
                    var original = source.SceneModels[i];
                    if (original.Zone == piece.Zone && original.Key == piece.Key) piece.NativeId = original.NativeId;
                }
            }
        }

        public static AreaMapPackage Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxArchiveBytes)
                throw new InvalidDataException("El archivo del mapa está vacío o supera los 256 MB.");
            using var stream = new MemoryStream(bytes, writable: false);
            var package = ReadManifest(stream);
            package.Archive = bytes;
            return package;
        }

        public static byte[] Write(AreaMapPackage package)
        {
            ValidateManifest(package);
            if (package.Archive != null) return package.Archive;
            if (package.HasPortableSource)
            {
                using var file = package.DllPath != null
                    ? ExpansionDll.Open(package.DllPath)
                    : OpenEmbeddedExpansion(package.EmbeddedResource);
                using var copy = new MemoryStream((int)file.Length);
                file.CopyTo(copy);
                return copy.ToArray();
            }

            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var entry = zip.CreateEntry(Manifest, CompressionLevel.Fastest).Open())
                    JsonSerializer.Serialize(entry, package, JsonOpts);
            }
            if (output.Length > MaxArchiveBytes) throw new IOException("El mapa supera los 256 MB.");
            return output.ToArray();
        }

        internal static string SaveExpansion(AreaMapPackage package, string title = null, string author = null, string description = null)
        {
            if(package.CustomWorld){
                if(!package.TermsAccepted || package.Story==null || package.HasPortableSource || package.Archive!=null)
                    throw new InvalidOperationException("Exportá el mundo desde Mundos y aceptá las condiciones.");
                package.TermsAccepted=false;
                package.Story.Validate(true);
                author=package.Author=package.Story.Creator;
                description=package.Description;
            }
            if(!package.CustomWorld && package.Story!=null){
                var credit=string.IsNullOrWhiteSpace(author)?package.Author:author;
                author=package.Author=string.IsNullOrWhiteSpace(credit)?"Sin firma":credit;
                package.Story=package.Story.Publish(package.Id,package.Name,author,description??package.Description,false);
            }
            using var source = new MemoryStream(Write(package), writable: false);
            var result = ExpansionArchive.Build(source, NativeSceneLoader.ExportIndex(), SceneModelStore.ModelsDir,
                title, author, description, manifest=>{
                    if(package.Story!=null)manifest["Story"]=JsonSerializer.SerializeToNode(package.Story,JsonOpts);
                    if(package.Districts.Count>0)manifest["Districts"]=JsonSerializer.SerializeToNode(MapDistrict.Fresh(package.Districts),JsonOpts);
                    if(package.WorldNightSky!=0)manifest["WorldNightSky"]=package.WorldNightSky;
                    if(package.Weather!=null)manifest["Weather"]=JsonSerializer.SerializeToNode(package.Weather,JsonOpts);
                    if(package.Species!=null)manifest["Species"]=JsonSerializer.SerializeToNode(package.Species,JsonOpts);
                    if(package.LargoPages!=null)manifest["LargoPages"]=JsonSerializer.SerializeToNode(package.LargoPages,JsonOpts);
                });
            using var packed = new MemoryStream(result.Bytes, writable: false);
            var manifest = ReadManifest(packed);
            using var input = new ZipArchive(packed, ZipArchiveMode.Read, leaveOpen: true);
            ValidateAssets(manifest, AssetEntries(input).ToList(), portable: true);
            string directory = ExpansionDll.ModsDirectory;
            string fileName = ExpansionFileName(manifest.Name, result.Id);
            // A title can match a different expansion or even the builder itself.
            if (!AvailableName(directory, fileName, result.Id))
                fileName = ExpansionDll.Prefix + result.Id + ".dll";
            if (!AvailableName(directory, fileName, result.Id))
                throw new IOException("Ya existe otra DLL con ese nombre. Elegí otro título.");
            string path = ExpansionDll.Write(directory, result.Id, result.Bytes, fileName);
            ModEntry.LogInfo($"[Mapa] {result.Resolved}/{result.Total} referencias nativas en {manifest.Name}.");
            package.DllPath = path;
            return path;
        }

        private static bool AvailableName(string directory, string name, string id)
        {
            string path = Path.Combine(directory, name);
            if (!File.Exists(path)) return true;
            try
            {
                using var stream = ExpansionDll.Open(path);
                return string.Equals(ReadManifest(stream).Id, id, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal sealed class Installation
        {
            internal AreaMapPackage Package;
            internal Vector3 Origin;
            internal string Slot;
            internal AreaSelection Existing;
            internal AreaZoneSaveEntry SameMap;
        }

        internal static Installation Review(AreaMapPackage package, Vector3? position = null)
        {
            ValidateManifest(package);
            if (!position.HasValue && !package.HasWorldOrigin)
                throw new InvalidOperationException("Este mapa no tiene origen mundial. Elegí una ubicación.");
            if (!ModDataManager.LoadForCurrentSlot() || !ModDataManager.HasLoadedSlot())
                throw new InvalidOperationException("No hay una partida cargada para colocar el mapa.");
            var save = ModDataManager.GetCurrentData();
            Vector3 origin = position ?? Point(package.WorldOrigin);
            if (!ValidVector(Array(origin))) throw new InvalidDataException("Ubicación inválida.");
            return new Installation
            {
                Slot = ModDataManager.CurrentSlotId,
                Package = package,
                Origin = origin,
                Existing = AreaSelection.InFootprint(save, origin.x, origin.z, package.Size[0], package.Size[2]),
                SameMap = save.AreaZones.FirstOrDefault(z => z?.PackageId == package.Id && ((z.SectionKey == package.SectionKey && AlmostSameOrigin(z.Origin, origin)) ||
                    (z.SectionKey == null && package.SectionOffset != null && AlmostSameOrigin(z.Origin, origin - Point(package.SectionOffset)))))
            };
        }

        internal static AreaZoneSaveEntry Install(Installation request, bool? replace = null)
        {
            var package = request.Package;
            var origin = request.Origin;
            var review = Review(package, origin);
            if (review.Slot != request.Slot || !review.Existing.SameAs(request.Existing) ||
                review.SameMap?.Id != request.SameMap?.Id)
                throw new InvalidOperationException("Cambió la partida o el contenido de la zona. Volvé a elegir dónde instalar.");
            if (review.Existing.Count > 0 && !replace.HasValue)
                throw new InvalidOperationException("Elegí si querés conservar las construcciones de la zona.");
            bool repair = replace != true && !package.CustomWorld && package.SectionKey == null;
            if (review.SameMap != null && replace != true && !repair) return review.SameMap;
            if (package.SectionKey != null && replace == true)
                throw new InvalidOperationException("Partial expansions can only be added without replacing existing builds.");
            var remove = replace == true ? review.Existing : null;

            if (package.Pieces.Structures.Any(s => UI.StructureManager.GetById(s.DefinitionId) == null))
                throw new InvalidDataException("La expansión incluye una estructura que esta versión del constructor no reconoce.");
            PrepareAssets(package);
            if (package.PreparedModels.Count != 0) SceneModelStore.IndexMapModels(package.PreparedModels);
            AttachNativeIds(package);
            if (package.Pieces?.SceneModels != null)
            {
                foreach (var scene in package.Pieces.SceneModels.Where(s => s != null && s.NativeId == null).DistinctBy(s => (s.Zone,s.Key)))
                {
                    if (scene == null || string.IsNullOrEmpty(scene.Key) || scene.NativeId != null) continue;
                    SceneModelLibrary.SeedFromDisk(scene.Zone, scene.Key, SceneModelLibrary.Classify(scene.Key));
                }
            }
            var missing = package.Pieces.SceneModels.Where(p => p.NativeId == null)
                .DistinctBy(p => (p.Zone,p.Key)).Where(p => !HasLocalAsset(p.Zone, p.Key))
                .Select(p => p.Key).Distinct(StringComparer.Ordinal).Take(6).ToArray();
            if (missing.Length > 0 && package.ManifestOnly)
                throw new InvalidDataException("Faltan referencias del juego para " + string.Join(", ", missing) + ". No se guardó una instalación incompleta.");
            if (missing.Length > 0)
                ModEntry.LogInfo("[AreaMap] se coloca igual; algunos assets se resuelven al vuelo: " + string.Join(", ", missing));

            var zone = new AreaZoneSaveEntry
            {
                Id = Guid.NewGuid().ToString("N"), PackageId = package.Id, SectionKey = package.SectionKey, Name = package.Name,
                CustomWorld = package.CustomWorld,
                EditionDescription = package.CustomWorld?package.Description:null,
                LocalStudio = package.LocalStudio,
                Story = (package.CustomWorld || package.Story!=null) && !package.LocalStudio?WorldStory.From(package):null,
                LockedSteps = package.Story?.Missions.Count??0,
                LockedStations = package.Story?.Stations.Select(s=>s.Id).ToArray()??System.Array.Empty<string>(),
                Districts=MapDistrict.Fresh(package.Districts), WorldSky = package.WorldSky, WorldNightSky = package.WorldNightSky, WorldSea = package.WorldSea,
                CloudTint=package.CloudTint, SunTint=package.SunTint, MoonTint=package.MoonTint,
                SunSize=package.SunSize,MoonSize=package.MoonSize,Weather=package.Weather?.Snapshot(),
                Origin = Array(origin), Size = package.Size, InstalledUtc = DateTime.UtcNow,
            };
            var data = Clone(package.Pieces);
            if (repair && review.SameMap != null) zone = review.SameMap;
            Translate(data, repair && review.SameMap != null ? Point(zone.Origin) : origin, zone.Id);
            if (repair) remove = AreaSelection.Repair(ModDataManager.GetCurrentData(), data, review.SameMap?.Id);
            ModDataManager.CommitArea(data, zone, remove);
            if (remove != null) RemoveFromWorld(remove);

            foreach (var plot in data.Plots) Plots.PlotData.RegisterFromSave(plot);
            foreach (var structure in data.Structures) UI.StructureManager.RegisterFromSave(structure);
            foreach (var stroke in data.Strokes) Placement.FreeDrawTool.RegisterFromSave(stroke);
            foreach (var polygon in data.Polygons) Placement.PolygonTool.RegisterFromSave(polygon);
            foreach (var scene in data.SceneModels) SceneBuilderManager.RegisterFromSave(scene);
            SceneBuilderManager.RequestSpawnRebuild();
            Spawners.SpawnerManager.AttachImported(data.Spawners);
            ModEntry.LogInfo($"[AreaMap] «{zone.Name}» en origen exacto ({origin.x:0.###}, {origin.y:0.###}, {origin.z:0.###}).");
            return zone;
        }

        public static IReadOnlyList<AreaZoneSaveEntry> InstalledZones() =>
            !ModDataManager.HasLoadedSlot()
                ? System.Array.Empty<AreaZoneSaveEntry>()
                : (IReadOnlyList<AreaZoneSaveEntry>)(ModDataManager.GetCurrentData()?.AreaZones ?? new List<AreaZoneSaveEntry>());

        internal static int RemoveInstallation(string packageId, string zoneId, bool buildsOnly = false)
        {
            if (string.IsNullOrEmpty(zoneId) || !ModDataManager.HasLoadedSlot() ||
                !InstalledZones().Any(z => z?.Id == zoneId && z.PackageId == packageId))
                throw new InvalidOperationException("La zona ya no está en esta partida.");
            var save = ModDataManager.GetCurrentData();
            var selection = buildsOnly ? AreaSelection.BuildsOnly(save, zoneId) :
                AreaSelection.ForInstallations(save, new HashSet<string>(StringComparer.Ordinal) { zoneId });
            if (buildsOnly && selection.Count == 0) return 0;
            ModDataManager.CommitArea(null, null, selection);
            RemoveFromWorld(selection);
            ModEntry.LogInfo($"[AreaMap] Zona {zoneId} eliminada por ID ({selection.Count} piezas).");
            return selection.Count;
        }

        /// <summary>Saca el mapa de la partida (piezas + zona) y, si es una DLL en Mods, la borra de la lista.</summary>
        public static int Uninstall(AreaMapPackage package, bool deleteDll)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            var zones = InstalledZones().Where(z => z?.PackageId == package.Id && !string.IsNullOrEmpty(z.Id))
                .Select(z => z.Id).ToHashSet(StringComparer.Ordinal);
            int removed = 0;
            if (zones.Count > 0)
            {
                var selection = AreaSelection.ForInstallations(ModDataManager.GetCurrentData(), zones);
                ModDataManager.CommitArea(null, null, selection);
                RemoveFromWorld(selection);
                removed = selection.Count;
            }

            if (deleteDll && !string.IsNullOrEmpty(package.DllPath) && string.IsNullOrEmpty(package.EmbeddedResource))
            {
                if (!ExpansionDll.TryDelete(package.DllPath))
                    throw new IOException("No se pudo borrar la DLL de Mods: " + Path.GetFileName(package.DllPath));
            }
            ModEntry.LogInfo($"[AreaMap] desinstalado «{package.Name}» ({removed} piezas). dll={(deleteDll ? "borrada" : "queda")}");
            return removed;
        }

        /// <summary>Vuelve a capturar lo que hay HOY en las dos esquinas originales y lo guarda como «Nombre 2».</summary>
        public static AreaMapPackage RecaptureProgress(AreaMapPackage source, string zoneId = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var installed = InstalledZones()
                .FirstOrDefault(z => z != null && z.SectionKey == null && (zoneId == null || z.Id == zoneId) &&
                    string.Equals(z.PackageId, source.Id, StringComparison.Ordinal));
            if (zoneId != null && installed == null) throw new InvalidOperationException("Select the installed area again.");
            if (!TryWorldBox(source, installed, out var box, out var origin))
                throw new InvalidOperationException("Este mapa no tiene las dos esquinas guardadas. Marcá de nuevo las esquinas para capturarlo.");
            string name = NextRevisionName(source.Name);
            var package = Capture(box, origin, name);
            package.Districts=MapDistrict.Fresh(installed?.Districts??source.Districts);
            package.Weather=(installed?.Weather??source.Weather)?.Snapshot();
            if(!source.CustomWorld && (installed?.Story??source.Story) is {} story)
                package.Story=story.Publish(package.Id,name,string.IsNullOrWhiteSpace(source.Author)?"Sin firma":source.Author,source.Description,false);
            if(source.CustomWorld){
                package.CustomWorld=true;
                package.Story=installed?.Story?.Snapshot()??WorldStory.From(source);
                package.WorldSky=installed?.WorldSky??source.WorldSky;
                package.WorldNightSky=installed?.WorldNightSky??source.WorldNightSky;
                package.WorldSea=installed?.WorldSea??source.WorldSea;
                package.CloudTint=installed?.CloudTint??source.CloudTint;
                package.SunTint=installed?.SunTint??source.SunTint;
                package.MoonTint=installed?.MoonTint??source.MoonTint;
                package.SunSize=installed?.SunSize??source.SunSize;
                package.MoonSize=installed?.MoonSize??source.MoonSize;
                package.Weather=(installed==null?source.Weather:installed.Weather)?.Snapshot();
                CustomSlimes.LargoBook.Capture(package);
            }
            package.Author = package.Story?.Creator??source.Author;
            package.Description = source.Description;
            return package;
        }

        internal static string NextRevisionName(string name)
        {
            name = string.IsNullOrWhiteSpace(name) ? "Zona" : name.Trim();
            var match = Regex.Match(name, @"^(.*?)(?:\s+(\d+))?$");
            string stem = match.Success && match.Groups[1].Value.Trim().Length > 0 ? match.Groups[1].Value.Trim() : name;
            int n = 2;
            if (match.Success && match.Groups[2].Success && int.TryParse(match.Groups[2].Value, out int current))
                n = current + 1;
            var taken = new HashSet<string>(ListExpansions().Select(p => p.Name ?? ""), StringComparer.OrdinalIgnoreCase);
            string candidate;
            do { candidate = stem + " " + n; n++; }
            while (taken.Contains(candidate));
            return candidate.Length > 96 ? candidate.Substring(0, 96) : candidate;
        }

        internal static bool TryWorldBox(AreaMapPackage source, AreaZoneSaveEntry installed, out Bounds box, out Vector3 origin)
        {
            box = default;
            origin = default;
            float[] o = installed?.Origin ?? source?.WorldOrigin;
            float[] s = installed?.Size ?? source?.Size;
            if (!ValidVector(o) || !ValidVector(s)) return false;
            origin = Point(o);
            var size = Point(s);
            if (size.x < 0.5f || size.z < 0.5f) return false;
            if (size.y < 1f) size.y = 40f;
            box = new Bounds(origin + new Vector3(0f, size.y * 0.5f, 0f), size);
            box.Expand(1.2f);
            return true;
        }

        internal static void RemoveFromWorld(AreaSelection selection)
        {
            foreach (var id in selection.Models) SceneBuilderManager.RemoveFromWorld(id);
            if (selection.Models.Count > 0) SceneBuilderManager.RequestSpawnRebuild();
            foreach (var id in selection.Plots)
            {
                var plot = PlotData.Find(id);
                try { if (plot?.LinkedObject != null) UnityEngine.Object.Destroy(plot.LinkedObject); } catch { }
                PlotData.Unregister(id);
            }
            foreach (var id in selection.Structures) StructureManager.DeleteStructure(id, persist: false);
            foreach (var spawner in SpawnerManager.All.ToList())
                if (spawner != null && selection.Spawners.Contains(spawner.Id))
                    SpawnerManager.Remove(spawner, persist: false);
            FreeDrawTool.RemoveFromWorld(selection.Strokes);
            PolygonTool.RemoveFromWorld(selection.Polygons);
        }

        internal static void PrepareAssets(AreaMapPackage package)
        {
            var cache = SceneModelStore.Cache;
            int generation = cache.Generation;
            if (package.PreparedModels != null && package.PreparedGeneration == generation) return;
            using Stream stream = package.Archive != null ? new MemoryStream(package.Archive, writable: false)
                : package.DllPath != null ? ExpansionDll.Open(package.DllPath)
                : package.EmbeddedResource != null ? OpenEmbeddedExpansion(package.EmbeddedResource)
                : new MemoryStream(Write(package), writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var assets = AssetEntries(zip).ToList();
            ValidateAssets(package, assets, portable: package.HasPortableSource);
            var models = new List<string>();
            lock (cache)
            {
                if (generation != cache.Generation)
                    throw new IOException("Se vació la caché durante la carga. Volvé a instalar la zona.");
                foreach (var (entry, path) in assets)
                {
                    using var data = entry.Open();
                    string installed = SceneModelStore.WriteMapAsset(path, data, entry.Length);
                    if (path.StartsWith("models/", StringComparison.Ordinal)) models.Add(installed);
                }
                package.PreparedGeneration = generation;
                package.PreparedModels = models;
            }
        }

        private static void ValidateAssets(AreaMapPackage package, List<(ZipArchiveEntry entry, string path)> assets, bool portable)
        {
            var expected = new HashSet<string>(package.Pieces.SceneModels.Select(p => p.Zone + "/" + p.Key), StringComparer.Ordinal);
            var included = new HashSet<string>(StringComparer.Ordinal);
            var dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var includedFiles = new HashSet<string>(assets.Select(a => a.path), StringComparer.OrdinalIgnoreCase);
            foreach (var (entry, path) in assets)
            {
                using var data = entry.Open();
                string reference = SceneStorePayload.ValidateWithDependencies(path, data, entry.Length, expected, dependencies);
                if (reference != null) included.Add(reference);
            }
            var missing = package.Pieces.SceneModels
                .Where(p => NeedsBundledAsset(p.Zone, p.Key) && !included.Contains(p.Zone + "/" + p.Key))
                .Select(p => p.Zone + "/" + p.Key).Distinct(StringComparer.Ordinal)
                .Concat(dependencies.Where(d => !includedFiles.Contains(d))).ToList();
            package.UnbundledModels = missing.Count;
            if (portable && missing.Count != 0)
                throw new InvalidDataException("Faltan recursos para recrear el mapa (" + missing.Count + "): " +
                    string.Join(", ", missing.Take(5)) + ". Abrí la zona original y volvé a capturarla.");
        }

        private static Stream OpenEmbeddedExpansion(string name)
        {
            if (!name.StartsWith(EmbeddedExpansionPrefix, StringComparison.Ordinal))
                throw new InvalidDataException("La expansión incluida tiene un nombre de recurso inválido.");
            var input = typeof(AreaMapService).Assembly.GetManifestResourceStream(name);
            if (input == null) throw new InvalidDataException("Falta el mapa incluido en el mod.");
            if (input.Length > 0 && input.Length <= MaxArchiveBytes) return input;
            input.Dispose();
            throw new InvalidDataException("El mapa incluido supera el tamaño permitido.");
        }

        private static AreaMapPackage ReadManifest(Stream input)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            var manifest = zip.GetEntry(Manifest);
            if (manifest == null || manifest.Length <= 0 || manifest.Length > MaxManifestBytes)
                throw new InvalidDataException("El mapa no tiene un manifiesto válido.");
            // Reject invalid paths, duplicate filenames and oversized entries on download.
            foreach (var _ in AssetEntries(zip)) { }
            using var raw = manifest.Open();
            using var contents = new MemoryStream((int)manifest.Length);
            CopyBounded(raw, contents, manifest.Length);
            contents.Position = 0;
            var package = JsonSerializer.Deserialize<AreaMapPackage>(contents, JsonOpts);
            ValidateManifest(package);
            if(package.CustomWorld && string.Equals(package.Id,CustomSlimes.OceanWorlds.Starter,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El identificador del estudio está reservado.");
            package.ManifestOnly = zip.Entries.Count == 1;
            return package;
        }

        private static IEnumerable<(ZipArchiveEntry entry, string path)> AssetEntries(ZipArchive zip)
        {
            if (zip.Entries.Count > MaxPieces) throw new InvalidDataException("Hay demasiados archivos en el mapa.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long bytes = 0;
            foreach (var entry in zip.Entries)
            {
                if (!seen.Add(entry.FullName)) throw new InvalidDataException("El mapa contiene archivos duplicados.");
                if (entry.FullName == Manifest) continue;
                if (!entry.FullName.StartsWith(StorePrefix, StringComparison.Ordinal))
                    throw new InvalidDataException("El archivo contiene datos que no son del mapa.");
                string path = entry.FullName.Substring(StorePrefix.Length);
                if (!SceneStorePayload.ValidPath(path) || entry.Length < 8)
                    throw new InvalidDataException("El mapa contiene un asset inválido.");
                bytes += entry.Length;
                if (bytes > MaxArchiveBytes) throw new InvalidDataException("Los assets descomprimidos superan los 256 MB.");
                yield return (entry, path);
            }
        }

        internal static void CopyBounded(Stream input, Stream output, long size)
        {
            var buffer = new byte[64 * 1024];
            long total = 0;
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > size) throw new InvalidDataException("Un asset declara un tamaño incorrecto.");
                output.Write(buffer, 0, read);
            }
            if (total != size) throw new InvalidDataException("El mapa tiene un archivo incompleto.");
        }

        internal static void ValidateNetwork(ModSaveData pieces,bool proposal)
        {
            var map=new AreaMapPackage{Id=Guid.Empty.ToString("N"),Name="CRB",Size=new float[]{1,1,1},Pieces=pieces};
            if(map.PieceCount!=0)ValidateManifest(map,true);
            pieces.RanchWeather?.Validate();
            if(pieces.AreaZones!=null)foreach(var z in pieces.AreaZones){if(z!=null)MapDistrict.Validate(z.Districts);z?.Weather?.Validate();z?.ValidateStory();}
            static bool Safe(string s)=>ValidKey(s)&&!s.Contains("..")&&!s.Contains('/')&&!s.Contains((char)92)&&!s.Contains(':');
            foreach(var s in pieces.Structures)if(s.Surface!=null){
                var a=GameSurfaces.Parse(s.Surface);
                if(a==null||!Safe(a.Zone)||!Safe(a.Key)||!Safe(a.Native))throw new InvalidDataException("Superficie inválida");
            }
            foreach(var m in pieces.SceneModels){
                if(!Safe(m.Zone)||!Safe(m.Key)||m.Finish?.Length>65536)throw new InvalidDataException("Modelo inválido");
                var styles=SceneFinish.Read(m.Finish);
                if(!styles.ContainsKey(-1)||styles.Count>512)throw new InvalidDataException("Acabado inválido");
                foreach(var style in styles.Values){
                    if(style==null)throw new InvalidDataException("Estilo vacío");
                    if(style.Source==null)continue;
                    if(style.Source.StartsWith(GameSurfaces.Prefix,StringComparison.Ordinal)){
                        var a=GameSurfaces.Parse(style.Source);
                        if(a==null||!Safe(a.Zone)||!Safe(a.Key)||!Safe(a.Native))throw new InvalidDataException("Textura inválida");
                    }else if(!style.Source.StartsWith("CRB.mat/",StringComparison.Ordinal) &&
                        (style.Source.Split((char)10).Length!=2||!style.Source.Split((char)10).All(Safe)))
                        throw new InvalidDataException("Material inválido");
                }
            }
            if(pieces.Encounters==null || proposal && pieces.Encounters.Count!=0 || pieces.Encounters.Any(e=>e?.Valid()!=true))
                throw new InvalidDataException("Cápsula o Gordo inválido.");
            foreach(var z in pieces.AreaZones)
                if(!ValidVector(z.Origin)||!ValidVector(z.Size))throw new InvalidDataException("Zona inválida");
            if(proposal && (pieces.Spawners.Any(b=>b.SceneGroup?.Length>256||b.MaxAlive<0||b.MaxAlive>100||b.IntervalSeconds<.1f||b.Radius<0||b.Radius>500)||
                pieces.Strokes.Any(x=>x.Width<=0||x.Width>100||x.Points.Length>30000)||
                pieces.Polygons.Any(x=>x.Verts.Length>12000||Math.Abs(x.Height)>1000)))
                throw new InvalidDataException("Edición fuera de límites");
        }
        private static void ValidateManifest(AreaMapPackage package,bool session=false)
        {
            if(package!=null)MapDistrict.Validate(package.Districts);
            package?.Weather?.Validate();
            if(package?.Story!=null){
                package.Story.Validate(true);
                if(package.Story.Creator!=package.Author)
                    throw new InvalidDataException("Créditos incompatibles con el mundo.");
            }
            if (package == null || package.Version != 1 || !Guid.TryParseExact(package.Id, "N", out _) ||
                string.IsNullOrWhiteSpace(package.Name) || package.Name.Length > 96 ||
                (package.Author?.Length ?? 0) > 80 || (package.Description?.Length ?? 0) > 2000 ||
                !ValidVector(package.Size) || package.Size.Any(value => value <= 0f || value > 100_000f))
                throw new InvalidDataException("El formato o las dimensiones del mapa son inválidos.");
            // Mapas nuevos recuerdan el origen. Los anteriores se pueden ubicar con la mira.
            if (package.WorldOrigin != null && !ValidVector(package.WorldOrigin))
                throw new InvalidDataException("El origen mundial del mapa es inválido.");
            var p = package.Pieces;
            if (p?.Plots == null || p.Structures == null || p.Strokes == null || p.Polygons == null ||
                p.SceneModels == null || p.Spawners == null || p.Encounters==null ||
                package.PieceCount == 0 || package.PieceCount > MaxPieces)
                throw new InvalidDataException("La selección está vacía o excede el máximo de 50.000 elementos.");
            var ids=new HashSet<string>();
            foreach(var e in p.Encounters){
                if(e?.Valid()!=true || !ids.Add(e.Id) || !session && (e.Done || e.Fed!=0 || e.Dispensed!=0) ||
                    !session && e.MissionId!=null && package.Story?.Missions.Exists(m=>m.LinkId==e.MissionId)!=true)
                    throw new InvalidDataException("Cápsula o Gordo inválido.");
            }
            if (p.Plots.Any(x => x == null || !ValidVector(x.Position) || !ValidRotation(x.Rotation) ||
                    (x.Scale != null && !ValidVector(x.Scale)) ||
                    !Enum.TryParse<Placement.PlotType>(x.PlotType, out var type) || !Enum.IsDefined(type) ||
                    !Enum.TryParse<Placement.PlotSize>(x.PlotSize, out var size) || !Enum.IsDefined(size)) ||
                p.Structures.Any(x => x == null || !ValidVector(x.Position) || !ValidRotation(x.Rotation) ||
                    !ValidKey(x.DefinitionId) || !ValidScale(x.Scale) || !float.IsFinite(x.SizeX) || !float.IsFinite(x.SizeZ)) ||
                p.SceneModels.Any(x => x == null || !ValidVector(x.Position) || !ValidRotation(x.Rotation) ||
                    (x.Scale3 == null ? !ValidScale(x.Scale) : !ValidVector(x.Scale3) ||
                        x.Scale3.Any(v => Math.Abs(v) < 0.001f || Math.Abs(v) > 100_000f)) ||
                    !ValidKey(x.Zone) || !ValidKey(x.Key) || (x.NativeId?.Length ?? 0) > 64) ||
                p.Spawners.Any(x => x == null || !ValidVector(x.Position) || !float.IsFinite(x.IntervalSeconds) ||
                    !float.IsFinite(x.Radius) || !float.IsFinite(x.Yaw) || !float.IsFinite(x.LaunchForce) ||
                    x.Ids == null || x.Ids.Count > 100 || x.Ids.Any(id => !ValidKey(id))) ||
                p.Strokes.Any(x => x == null || !ValidPoints(x.Points, 6) ||
                    (x.Normals != null && (!ValidPoints(x.Normals, 3) || x.Normals.Length > x.Points.Length)) ||
                    !float.IsFinite(x.Width) || !float.IsFinite(x.Lift)) ||
                p.Polygons.Any(x => x == null || !ValidPoints(x.Verts, 9) || !float.IsFinite(x.Height)))
                throw new InvalidDataException("El mapa contiene elementos incompatibles o coordenadas inválidas.");
        }

        private static bool HasBuiltInSource(string zone, string key) =>
            SceneSolidTool.IsPrimitive(zone, key) ||
            (ConsumableCatalog.IsConsumableZone(zone) && ConsumableCatalog.IsPortableNative(key));

        /// <summary>Solo geometría que el juego no puede dar (recortes / piezas rehorneadas). Lo demás se pide por Zone/Key.</summary>
        internal static bool NeedsBundledAsset(string zone, string key) =>
            !HasBuiltInSource(zone, key) &&
            !string.IsNullOrEmpty(zone) &&
            zone.StartsWith("zoneExpansion_", StringComparison.Ordinal);

        private static bool HasLocalAsset(string zone, string key)
        {
            if (HasBuiltInSource(zone, key)) return true;
            string baked = SceneModelStore.FindBakedPath(zone, key);
            return !string.IsNullOrEmpty(baked) && File.Exists(baked);
        }

        internal static IEnumerable<Vector3> BuildPositions(ModSaveData data)
        {
            var entries = data.Plots.Select(p => p?.Position).Concat(data.Structures.Select(p => p?.Position))
                .Concat(data.SceneModels.Select(p => p?.Position)).Concat(data.Spawners.Select(p => p?.Position))
                .Concat(data.Encounters.Select(p=>p?.Position))
                .Concat(data.Strokes.Select(p => p?.Points)).Concat(data.Polygons.Select(p => p?.Verts));
            foreach (var coordinates in entries)
            {
                if (coordinates == null) continue;
                for (int i = 0; i + 2 < coordinates.Length; i += 3)
                    yield return new Vector3(coordinates[i], coordinates[i + 1], coordinates[i + 2]);
            }
        }

        private static void Translate(ModSaveData data, Vector3 offset, string areaId)
        {
            int index = 0;
            foreach (var p in data.Plots)
            {
                Shift(p.Position, offset);
                if (areaId != null) p.PlotName=p.UniqueId = $"area_plot_{areaId}_{++index}";
                p.SiloContent ??= new List<SiloSlotEntry>();
            }
            foreach (var p in data.Structures)
            {
                Shift(p.Position, offset);
                if (areaId != null) p.UniqueId = $"area_structure_{areaId}_{++index}";
            }
            foreach (var p in data.SceneModels)
            {
                Shift(p.Position, offset);
                if (areaId != null) p.UniqueId = $"area_scene_{areaId}_{++index}";
            }
            foreach(var e in data.Encounters){
                Shift(e.Position,offset);
                e.Id=areaId==null?Guid.NewGuid().ToString("N"):$"area_encounter_{areaId}_{++index}";
            }
            foreach (var p in data.Spawners)
            {
                Shift(p.Position, offset);
                if (areaId != null) p.Id = $"area_spawner_{areaId}_{++index}";
            }
            foreach (var p in data.Strokes)
            {
                Shift(p.Points, offset);
                if (areaId != null) p.UniqueId = $"area_stroke_{areaId}_{++index}";
            }
            foreach (var p in data.Polygons)
            {
                Shift(p.Verts, offset);
                if (areaId != null) p.UniqueId = $"area_polygon_{areaId}_{++index}";
            }
        }

        internal static string ExpansionFileName(string name, string id)
        {
            var invalid = Path.GetInvalidFileNameChars();
            string stem = string.IsNullOrWhiteSpace(name) ? "" : name.Trim();
            var chars = stem.Where(c => c != '.' && System.Array.IndexOf(invalid, c) < 0).ToArray();
            stem = new string(chars).Trim();
            if (stem.Length > 80) stem = stem.Substring(0, 80).Trim();
            if (string.IsNullOrEmpty(stem))
                stem = ExpansionDll.Prefix + (id ?? "map");
            return stem + ".dll";
        }

        private static ModSaveData Clone(ModSaveData data) =>
            JsonSerializer.Deserialize<ModSaveData>(JsonSerializer.SerializeToUtf8Bytes(data, JsonOpts), JsonOpts);
        private static List<T> Select<T>(List<T> items, Func<T, bool> filter) where T : class =>
            items?.Where(x => x != null && filter(x)).ToList() ?? new List<T>();
        private static bool ValidKey(string x) => !string.IsNullOrWhiteSpace(x) && x.Length <= 512 && !x.Any(char.IsControl);
        private static bool ValidScale(float x) => float.IsFinite(x) && x > 0f && x <= 100_000f;
        private static bool ValidVector(float[] x) => x?.Length == 3 && x.All(float.IsFinite);
        private static bool ValidRotation(float[] x) => x?.Length == 4 && x.All(float.IsFinite);
        private static bool ValidPoints(float[] x, int min) => x != null && x.Length >= min && x.Length % 3 == 0 && x.All(float.IsFinite);
        private static Vector3 Point(float[] x) => new Vector3(x[0], x[1], x[2]);
        private static float[] Array(Vector3 point) => new[] { point.x, point.y, point.z };
        private static bool AlmostSameOrigin(float[] a, Vector3 b) =>
            ValidVector(a) &&
            Mathf.Abs(a[0] - b.x) < 0.001f &&
            Mathf.Abs(a[1] - b.y) < 0.001f &&
            Mathf.Abs(a[2] - b.z) < 0.001f;
        private static bool Contains(Bounds bounds, float[] x) => ValidVector(x) && bounds.Contains(Point(x));
        private static bool ContainsAny(Bounds bounds, float[] x)
        {
            if (x == null) return false;
            for (int i = 0; i + 2 < x.Length; i += 3)
                if (bounds.Contains(new Vector3(x[i], x[i + 1], x[i + 2]))) return true;
            return false;
        }
        private static void Shift(float[] x, Vector3 offset)
        {
            for (int i = 0; i + 2 < x.Length; i += 3)
            {
                x[i] += offset.x; x[i + 1] += offset.y; x[i + 2] += offset.z;
            }
        }
    }
}
