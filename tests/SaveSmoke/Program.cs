using System.Reflection;
using System.Runtime.Loader;
using System.IO.Compression;
using System.Text.Json;
using SlimeCorralSpawn.SaveData;

var schedule = new SceneSaveSchedule();
schedule.MarkDirty(10);
if (schedule.CanAttempt(10, 0) || schedule.CanAttempt(10.5, 6) || schedule.CanAttempt(10.8, 6))
    throw new Exception("Una colocación escribió de inmediato o dentro del cooldown.");
if (!schedule.CanAttempt(11, 6) || schedule.CanAttempt(11.5, 6) || !schedule.CanAttempt(12, 6))
    throw new Exception("El guardado pendiente no se reintentó con la cadencia esperada.");
schedule.Clear();
if (schedule.CanAttempt(30, 12)) throw new Exception("El guardado ya publicado se volvió a intentar.");
for (double t = 20; t < 25; t += 0.25)
{
    schedule.MarkDirty(t);
    if (schedule.CanAttempt(t, 12)) throw new Exception("La ráfaga no se agrupó.");
}
schedule.MarkDirty(25);
if (!schedule.CanAttempt(25, 12)) throw new Exception("Una ráfaga continua pospuso indefinidamente el guardado.");
Console.WriteLine("OK: guardado diferido, cooldown, reintento y plazo durante colocación continua.");

if (args.Length is < 1 or > 2) throw new ArgumentException("Indicar CustomRanchBuilder.dll y, opcionalmente, un mapa .scs-map");
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var writer = assembly.GetType("SlimeCorralSpawn.SaveData.ModDataManager", throwOnError: true)!
    .GetMethod("AtomicWrite", BindingFlags.Static | BindingFlags.NonPublic)!;

void Write(string path, string value, bool preserveBackup = false) =>
    writer.Invoke(null, new object[] { path, value, preserveBackup });

var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "crb-save-smoke-" + Guid.NewGuid().ToString("N")));
try
{
    var file = Path.Combine(directory.FullName, "test.json");
    Write(file, "{\"version\":1}");
    Write(file, "{\"version\":2}");
    if (File.ReadAllText(file) != "{\"version\":2}" || File.ReadAllText(file + ".bak") != "{\"version\":1}")
        throw new Exception("No se conservó la generación previa.");

    File.WriteAllText(file, "{invalid");
    Write(file, "{\"version\":3}", preserveBackup: true);
    if (File.ReadAllText(file) != "{\"version\":3}" || File.ReadAllText(file + ".bak") != "{\"version\":1}")
        throw new Exception("La recuperación invalidó el backup previo.");

    using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        bool failed = false;
        try { Write(file, "{\"version\":4}"); }
        catch (TargetInvocationException ex) when (ex.InnerException is IOException or UnauthorizedAccessException) { failed = true; }
        if (!failed) throw new Exception("La escritura bloqueada no informó error.");
    }
    if (File.ReadAllText(file) != "{\"version\":3}" || Directory.GetFiles(directory.FullName, "*.tmp").Length != 0)
        throw new Exception("Una publicación fallida dejó el slot o un temporal inconsistente.");

    Console.WriteLine("OK: creación, reemplazo con backup, recuperación y reemplazo bloqueado.");
}
finally { directory.Delete(recursive: true); }

if (args.Length == 2)
{
    var area = assembly.GetType("SlimeCorralSpawn.AreaMaps.AreaMapService", throwOnError: true)!;
    object package = area.GetMethod("Read")!.Invoke(null, new object[] { File.ReadAllBytes(args[1]) })!;
    int pieceCount = (int)package.GetType().GetProperty("PieceCount")!.GetValue(package)!;
    int spawners = (int)package.GetType().GetProperty("SpawnerCount")!.GetValue(package)!;
    if (pieceCount <= 0 || spawners > pieceCount) throw new Exception("Conteo de selección inválido.");

    using var archive = ZipFile.OpenRead(args[1]);
    using var manifest = JsonDocument.Parse(archive.GetEntry("map.json")!.Open());
    var expected = manifest.RootElement.GetProperty("Pieces").GetProperty("SceneModels").EnumerateArray()
        .Select(piece => $"{piece.GetProperty("Zone").GetString()}/{piece.GetProperty("Key").GetString()}")
        .ToHashSet(StringComparer.Ordinal);
    var validate = assembly.GetType("SlimeCorralSpawn.AreaMaps.SceneStorePayload", throwOnError: true)!
        .GetMethod("Validate", BindingFlags.NonPublic | BindingFlags.Static)!;
    var embedded = new HashSet<string>(StringComparer.Ordinal);
    foreach (var item in archive.Entries)
    {
        const string prefix = "scenestore/";
        if (!item.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
        using var stream = item.Open();
        if (validate.Invoke(null, new object[] { item.FullName.Substring(prefix.Length), stream, item.Length, expected }) is string model)
            embedded.Add(model);
    }
    Console.WriteLine($"OK: .scs-map válido, {pieceCount} elementos, {spawners} spawners, {embedded.Count}/{expected.Count} modelos propios.");
    foreach (var missing in expected.Except(embedded).OrderBy(x => x))
        Console.WriteLine("Depende de la instalación: " + missing);
}
