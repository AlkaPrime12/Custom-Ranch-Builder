using SlimeCorralSpawn.AreaMaps;
using SlimeCorralSpawn.SceneBuilder;

if (args.Length < 2)
    throw new ArgumentException("Uso: PackExpansion <entrada.scs-map|entrada.dll> <salida.dll> [catalog.bin] [models]");

string input = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string models = args.Length > 3 ? args[3] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    "SlimeRancher2", "SlimeCorralSpawn", "scenebuilder_store", "models");
var index = NativeSceneIndex.Read(args.Length > 2 ? args[2] : null);
using var file = Path.GetExtension(input).Equals(".dll", StringComparison.OrdinalIgnoreCase)
    ? ExpansionDll.Open(input) : File.OpenRead(input);
var result = ExpansionArchive.Build(file, index, models);
string written = ExpansionDll.Write(Path.GetDirectoryName(output), result.Id, result.Bytes, Path.GetFileName(output));
Console.WriteLine($"OK {written} ({new FileInfo(written).Length} bytes). Referencias nativas: {result.Resolved}/{result.Total}");
