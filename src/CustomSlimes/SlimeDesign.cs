using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SlimeCorralSpawn.CustomSlimes
{
    /// <summary>Portable values only. The library assigns a permanent key independently of the label.</summary>
    public sealed record SlimeDesign
    {
        public string Name { get; init; }
        public string Ears { get; init; }="Base";
        public string Wings { get; init; }="Base";
        public string Effect { get; init; }="Base";
        public string Hat { get; init; } = "";
        public string FaceWear { get; init; } = "";
        public bool Radiant { get; init; }
        public string Body { get; init; } = "Pink";
        public string Appearance { get; init; } = "Pink";
        public string Plort { get; init; } = "Pink";
        public bool CustomPlort { get; init; }
        // Preserve registered IDs of existing plorts and largos after switching to a stock product.
        public bool KeepPlortIds { get; init; }
        public string PlortName { get; init; } = "";
        public int PlortColor { get; init; } = 0xff85b6;
        public string Aura { get; init; } = "None";
        public int AuraColor { get; init; } = 0x75efff;
        public string Summary { get; init; } = "";
        public string Slimeology { get; init; } = "";
        public string Risks { get; init; } = "";
        public string Plortonomics { get; init; } = "";
        public string Diet { get; init; } = "Fruit";
        public int Top { get; init; } = 0xA7F5FF;
        public int Middle { get; init; } = 0x54B1EC;
        public int Bottom { get; init; } = 0x8054CA;
    }

    internal static class DesignStore
    {
        // Common native bases with ordinary diets. No special feeding mechanics or event actors.
        internal static readonly string[] Bases =
        {
            "Pink", "Cotton", "Tabby", "Phosphor", "Honey", "Rock", "Angler", "Batty",
            "Crystal", "Hunter", "Flutter", "Ringtail", "Saber", "Tangle", "Dervish", "Boom"
        };
        internal static readonly string[] EarChoices={"Base","None","Cotton","Tabby","Hunter","Saber"};
        internal static readonly string[] WingChoices={"Base","None","Phosphor","Batty","Flutter"};
        internal static readonly string[] Effects={"Base","None","Glow","Dervish","Crystal"};
        internal static readonly string[] Auras={"None","Phosphor","Crystal","Dervish","Boom","Flutter"};
        internal static readonly string[] Diets = { "Fruit", "Veggie", "Meat", "Nectar" };

        internal static SlimeDesign WithProduct(SlimeDesign target,SlimeDesign source)=>target with {
            CustomPlort=source.CustomPlort,Plort=source.Plort,PlortName=source.PlortName,
            PlortColor=source.PlortColor,Aura=source.Aura,AuraColor=source.AuraColor
        };
        internal static SlimeDesign Validate(SlimeDesign draft)
        {
            ArgumentNullException.ThrowIfNull(draft);
            string name = draft.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 32 ||
                name.IndexOfAny(new[] { '<', '>', '{', '}' }) >= 0)
                throw new ArgumentException("Invalid slime name.");
            foreach (char ch in name)
                if (char.IsControl(ch) || char.IsSurrogate(ch))
                    throw new ArgumentException("Invalid character in slime name.");
            if(Array.IndexOf(EarChoices,draft.Ears)<0 || Array.IndexOf(WingChoices,draft.Wings)<0 || Array.IndexOf(Effects,draft.Effect)<0)
                throw new ArgumentException("Invalid traits.");
            if (Array.IndexOf(Bases, draft.Body) < 0 || Array.IndexOf(Bases, draft.Appearance) < 0 ||
                Array.IndexOf(Bases, draft.Plort) < 0 || Array.IndexOf(Diets, draft.Diet) < 0 ||
                (uint)(draft.Top | draft.Middle | draft.Bottom) > 0xffffff)
                throw new ArgumentException("Invalid slime design.");
            if(Array.IndexOf(Auras,draft.Aura)<0 || (uint)(draft.AuraColor|draft.PlortColor)>0xffffff)
                throw new ArgumentException("Invalid plort settings.");
            string Clean(string text,int limit)
            {
                text=text?.Trim()??"";
                if(text.Length>limit || text.IndexOfAny(new[]{'<','>','{','}','\0'})>=0)
                    throw new ArgumentException("Invalid plort or Slimepedia text.");
                return text;
            }
            return draft with { Name=name,Hat=Clean(draft.Hat,200),FaceWear=Clean(draft.FaceWear,200),PlortName=Clean(draft.PlortName,32),Summary=Clean(draft.Summary,150),
                Slimeology=Clean(draft.Slimeology,480),Risks=Clean(draft.Risks,480),Plortonomics=Clean(draft.Plortonomics,480) };
        }

        // Prism sanitizes digits out of object names. Encode one nibble per letter, without collisions.
        internal static string Key(Guid id) => "Crb" + string.Create(32, id, (letters, value) =>
        {
            var hex = value.ToString("N");
            for (int i = 0; i < hex.Length; i++)
                letters[i] = (char)('a' + (hex[i] <= '9' ? hex[i] - '0' : hex[i] - 'a' + 10));
        });

        internal static Guid Write(string directory, SlimeDesign design, Guid? existing=null)
        {
            var clean = Validate(design);
            var id = existing??Guid.NewGuid();
            Directory.CreateDirectory(directory);
            string dest = Path.Combine(directory, id.ToString("N") + ".json");
            string tmp = dest + Guid.NewGuid().ToString("N")+".tmp";
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, clean);
                file.Flush(true);
            }
            File.Move(tmp, dest,existing.HasValue);
            return id;
        }

        internal static Dictionary<Guid, SlimeDesign> Read(string directory, Action<string, Exception> report)
        {
            var result = new Dictionary<Guid, SlimeDesign>();
            if (!Directory.Exists(directory)) return result;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id)) continue;
                try
                {
                    using var file = File.OpenRead(path);
                    if (file.Length > 16384) throw new InvalidDataException("Slime design too large.");
                    result.Add(id, Validate(JsonSerializer.Deserialize<SlimeDesign>(file)));
                }
                catch (Exception ex) { report(Path.GetFileName(path), ex); }
            }
            return result;
        }
    }
}
