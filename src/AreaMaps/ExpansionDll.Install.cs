using System;
using System.IO;
using MelonLoader.Utils;

namespace SlimeCorralSpawn.AreaMaps
{
    internal static partial class ExpansionDll
    {
        internal static string ModsDirectory => MelonEnvironment.ModsDirectory;

        internal static bool TryDelete(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string full = Path.GetFullPath(path);
                string mods = Path.GetFullPath(ModsDirectory);
                string file = Path.GetFileName(full);
                if (string.IsNullOrEmpty(file) ||
                    !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    return false;
                string modsPrefix = mods.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!full.StartsWith(modsPrefix, StringComparison.OrdinalIgnoreCase)) return false;
                if (!File.Exists(full)) return true;
                try { using var probe = Open(full); }
                catch { return false; }
                File.Delete(full);
                return !File.Exists(full);
            }
            catch { return false; }
        }
    }
}
