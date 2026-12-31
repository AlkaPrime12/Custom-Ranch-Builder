using SlimeCorralSpawn.CustomSlimes;

string dir = Path.Combine(Path.GetTempPath(), "crb-slimes-" + Guid.NewGuid().ToString("N"));
var design = new SlimeDesign { Name = "Ámbar", Hat="TestHat", FaceWear="TestGlasses", Appearance = "Honey", Body = "Tabby", Diet = "Meat", Plort = "Rock", Top = 0xfee0aa };
var a = DesignStore.Write(dir, design);
var b = DesignStore.Write(dir, design with { Name = "Nube", Bottom = 0 });
var errors = 0;
var bad = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json");
File.WriteAllText(bad, "{");
File.WriteAllText(bad + ".tmp", "ignored");
var loaded = DesignStore.Read(dir, (_, _) => errors++);
if (loaded.Count != 2 || loaded[a] != design || loaded[b].Bottom != 0 || errors != 1)
    throw new Exception("Failed round trip or error isolation.");
var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var id in loaded.Keys.Append(Guid.Empty).Append(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")))
{
    var key = DesignStore.Key(id);
    if (key != DesignStore.Key(Guid.Parse(id.ToString("N"))) || !keys.Add(key) ||
        key.Any(c => !(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')))
        throw new Exception("Invalid Prism key.");
}
foreach (var invalid in new[] { design with { Hat=new string('x',201) }, design with { Name = " " }, design with { Name = "<b>xx" },
                               design with { Diet = "Unknown" }, design with { Top = -1 }, design with { Body = "" } })
{
    try { DesignStore.Validate(invalid); throw new Exception("Invalid design accepted."); }
    catch (ArgumentException) { }
}
foreach (var file in Directory.GetFiles(dir)) File.Delete(file);
Directory.Delete(dir);
Console.WriteLine("OK: slime library round trip, unique Prism keys, corrupt input isolation, validation.");
