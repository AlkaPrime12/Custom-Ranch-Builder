using System;
using System.Collections.Generic;
using System.IO;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal sealed class SceneDiskCache
    {
        private readonly string _pauseFile;
        internal readonly string Store, Thumbnails;
        internal bool Paused { get; private set; }
        internal int Generation { get; private set; }

        internal SceneDiskCache(string root)
        {
            Store = Path.Combine(root, "scenebuilder_store");
            Thumbnails = Path.Combine(root, "scenebuilder_thumbs");
            _pauseFile = Path.Combine(root, "index", "manual_cache.flag");
            Paused = File.Exists(_pauseFile);
        }

        internal void Resume()
        {
            if (!Paused) return;
            File.Delete(_pauseFile);
            Paused = false;
        }

        internal int Clear()
        {
            lock (this)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_pauseFile));
                File.WriteAllText(_pauseFile, "1");
                Paused = true;
                Generation++;
                int models = 0;
                var errors = new List<Exception>();
                foreach (var path in Files())
                {
                    try
                    {
                        File.Delete(path);
                        if (path.EndsWith(".scsm", StringComparison.OrdinalIgnoreCase)) models++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        errors.Add(ex);
                    }
                }
                if (errors.Count > 0) throw new AggregateException(errors);
                return models;
            }
        }

        private IEnumerable<string> Files()
        {
            if (RegularDirectory(Store))
            {
                foreach (string name in new[] { "index.dat", "index.dat.tmp" })
                    yield return Path.Combine(Store, name);
                foreach (var (folder, extension) in new[] { ("models", ".scsm"), ("mats", ".scmat"), ("tex", ".scstex") })
                {
                    var dir = Path.Combine(Store, folder);
                    if (!RegularDirectory(dir)) continue;
                    foreach (string path in Directory.EnumerateFiles(dir))
                        if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
                            path.EndsWith(extension + ".tmp", StringComparison.OrdinalIgnoreCase))
                            yield return path;
                }
            }
            if (!RegularDirectory(Thumbnails)) yield break;
            foreach (var file in ThumbnailFiles(Thumbnails)) yield return file;
            foreach (string dir in Directory.EnumerateDirectories(Thumbnails, "v*"))
                if (int.TryParse(Path.GetFileName(dir).Substring(1), out _) && RegularDirectory(dir))
                    foreach (var file in ThumbnailFiles(dir)) yield return file;
        }

        private static IEnumerable<string> ThumbnailFiles(string dir)
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".sct", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    (name.StartsWith("cache_v", StringComparison.Ordinal) && name.EndsWith(".marker", StringComparison.Ordinal)))
                    yield return file;
            }
        }

        private static bool RegularDirectory(string path)
        {
            if (!Directory.Exists(path)) return false;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("No se pudo limpiar una carpeta redirigida: " + path);
            return true;
        }
    }
}
