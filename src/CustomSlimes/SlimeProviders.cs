using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using SlimeCorralSpawn.Spawners;
using Starlight.Managers;
using Starlight.Prism.Lib;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Read only the providers Starlight has already loaded. Their assemblies stay separate.
    internal static class SlimeProviders
    {
        internal const string Peculiar = "at.thatfinn.peculiarslimes";
        internal const string Maker = "com.you.customslimes2";
        internal static readonly List<(string Source, SpawnEntry Slime, SlimeDesign Template)> Items = new();
        private static readonly HashSet<string> Seen = new(StringComparer.OrdinalIgnoreCase);

        internal static void Refresh()
        {
            Items.Clear();
            Seen.Clear();
            try
            {
                var expansion = StarlightPackageManager.GetExpansionV1FromID(Peculiar);
                if (expansion?.IsLoaded == true)
                {
                    string tag = ContentNames.TagFor(Peculiar);
                    foreach (string name in new[] { "Stone", "Wood", "PrinceRupert", "Rainbow" })
                    {
                        string legacy = "SlimeDefinition.Modded" + name;
                        Add("Peculiar Slimes", SpawnerCatalog.Find(legacy + tag) ?? SpawnerCatalog.Find(legacy));
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Slimes.Peculiar", ex); }

            try
            {
                var expansion = StarlightPackageManager.GetExpansionV1FromID(Maker);
                if (expansion?.IsLoaded == true) ReadMaker(expansion.GetType().Assembly);
                else
                {
                    // Some builds register the editor as a Melon mod independently of TypesExpansion.
                    var editor = StarlightPackageManager.GetAllPackageAssemblies()
                        .Find(a => a.GetName().Name == "CustomSlimes2");
                    if (editor != null) ReadMaker(editor);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Slimes.Maker", ex); }

            foreach (var entry in SpawnerCatalog.Slimes)
                if (entry.IsCustom && SlimeLibrary.Label(entry.RefId) == null)
                    Add("Prism", entry);
        }

        private static void Add(string source, SpawnEntry entry)
        {
            if (entry?.Slime == null || entry.IsLargo || !Seen.Add(entry.RefId)) return;
            entry.IsCustom = true;
            Items.Add((source, entry, null));
        }

        // Customslimesupdate.dll exposes CustomSlimes2.Store.Config. Read templates from it;
        // its own Create method still targets Prism V01, which is obsolete on SR2 1.3.
        private static void ReadMaker(Assembly assembly)
        {
            var store = assembly.GetType("CustomSlimes2.Store", true);
            var config = store.GetField("Config")?.GetValue(null);
            if (config == null) return;
            var find = assembly.GetType("CustomSlimes2.NewTypes")?.GetMethod("DefFor", new[] { typeof(string) });
            foreach (string list in new[] { "types", "mine" })
            {
                if (config.GetType().GetField(list)?.GetValue(config) is not IEnumerable entries) continue;
                foreach (var e in entries)
                {
                    if (e == null) continue;
                    string Field(string field) => e.GetType().GetField(field)?.GetValue(e) as string;
                    var id = Field("id");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    var name = Field("displayName");
                    if (string.IsNullOrWhiteSpace(name)) name = id;
                    if (list == "types" && find != null)
                    {
                        try
                        {
                            var type = find.Invoke(null, new object[] { id }) as Il2Cpp.SlimeDefinition;
                            if (type != null && SaveRegistry.IsRegistered(type))
                            {
                                Add("Custom Slimes 2", SpawnerCatalog.AddCustom(type, name));
                                continue;
                            }
                        }
                        catch (Exception ex) { ModEntry.LogErrorOnce("Slimes.DefFor", ex); }
                    }
                    var behavior = Field("actsLike");
                    var body = BaseName(string.IsNullOrEmpty(behavior) || list == "mine" ? Field("baseId") : behavior);
                    var draft = new SlimeDesign
                    {
                        Name = name, Body = body, Appearance = list == "mine" ? body : BaseName(Field("looksLike")),
                        Plort = BaseName(Field("plortLooksLike")),
                        Diet = Field("diet")?.ToLowerInvariant() switch
                        {
                            "meat" => "Meat", "veggie" or "veggies" => "Veggie", "nectar" => "Nectar", _ => "Fruit"
                        },
                        Top = Rgb(Field(list == "mine" ? "tint" : "topColor"), 0xffffff),
                        Middle = Rgb(Field(list == "mine" ? "tint" : "middleColor"), 0xa0a0a0),
                        Bottom = Rgb(Field(list == "mine" ? "tint2" : "bottomColor"), 0x605070)
                    };
                    Items.Add(("Custom Slimes 2", null, draft));
                }
            }
        }

        private static string BaseName(string input) =>
            Array.Find(DesignStore.Bases, b => input?.Contains(b, StringComparison.OrdinalIgnoreCase) == true) ?? "Pink";

        private static int Rgb(string raw, int fallback)
        {
            var hex = raw?.Trim().TrimStart('#');
            return hex?.Length is 6 or 8 && int.TryParse(hex.AsSpan(0, 6), NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out var rgb) ? rgb : fallback;
        }
    }
}
