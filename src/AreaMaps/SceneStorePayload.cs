using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace SlimeCorralSpawn.AreaMaps
{
    // Community archives are untrusted. Check the complete binary records before they reach
    // the native mesh/texture builders, which assume valid, locally baked data.
    internal static class SceneStorePayload
    {
        internal static bool ValidPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length > 272 || path.Contains('\\')) return false;
            int slash = path.IndexOf('/');
            if (slash < 0 || slash != path.LastIndexOf('/')) return false;
            string file = path.Substring(slash + 1);
            if (file.Length == 0 || file.Length > 240 || file[0] == '.' || file.EndsWith(' ') ||
                file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            string device = file.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) ||
                device.StartsWith("LPT", StringComparison.Ordinal)) && "123456789¹²³".Contains(device[3]))) return false;
            return path.Substring(0, slash) switch
            {
                "models" => file.EndsWith(".scsm", StringComparison.Ordinal),
                "mats" => file.EndsWith(".scmat", StringComparison.Ordinal),
                "tex" => file.EndsWith(".scstex", StringComparison.Ordinal),
                _ => false,
            };
        }

        internal static string Validate(string path, Stream input, long length, HashSet<string> expectedModels) =>
            ValidateWithDependencies(path, input, length, expectedModels, null);

        internal static string ValidateWithDependencies(string path, Stream input, long length,
            HashSet<string> expectedModels, HashSet<string> dependencies)
        {
            if (!ValidPath(path)) throw new InvalidDataException("Ruta de asset inválida.");
            using var reader = new CheckedReader(input, length);
            switch (path.Substring(0, path.IndexOf('/')))
            {
                case "models": return Model(path, reader, expectedModels, dependencies);
                case "mats": Material(reader, dependencies); return null;
                default: Texture(reader); return null;
            }
        }

        private static string Model(string path, CheckedReader r, HashSet<string> expected, HashSet<string> dependencies)
        {
            if (r.Int() != 0x53434D32) throw Invalid();
            int version = r.Int();
            if (version != 3 && version != 4) throw Invalid();
            string zone = r.String(), key = r.String();
            string reference = zone + "/" + key;
            string file = zone + "__" + key;
            foreach (char c in Path.GetInvalidFileNameChars()) file = file.Replace(c, '_');
            file = file.Replace('/', '_');
            if (!expected.Contains(reference) || !string.Equals(path, "models/" + file + ".scsm", StringComparison.Ordinal))
                throw new InvalidDataException("El mapa incluye un modelo ajeno a la selección.");
            r.String(); // Category
            r.Floats(3);
            int meshes = r.Flag() ? r.Count(10_000, 1) : 0;
            for (int i = 0; i < meshes; i++)
            {
                r.Floats(10);
                int vertices = r.Count(1_500_000, 1);
                r.Floats(vertices * 3);
                if (r.Flag()) r.Floats(vertices * 3);
                if (r.Flag()) r.Floats(vertices * 2);
                if (r.Flag()) r.Skip((long)vertices * 4);
                if (r.Flag()) r.Floats(vertices * 2);
                int subs = r.Count(4096);
                for (int s = 0; s < subs; s++)
                {
                    int indices = r.Count(24_000_000);
                    if (indices % 3 != 0) throw Invalid();
                    for (int j = 0; j < indices; j++)
                        if ((uint)r.Int() >= (uint)vertices) throw Invalid();
                    AddDependency(dependencies, "mats/", r.String(), ".scmat");
                }
            }
            int lights = version >= 4 ? r.Count(4096) : 0;
            for (int i = 0; i < lights; i++)
            {
                r.Floats(7);
                r.Int();
                r.Floats(8);
            }
            if (meshes + lights == 0) throw Invalid();
            r.End();
            return reference;
        }

        private static void Material(CheckedReader r, HashSet<string> dependencies)
        {
            if (r.Int() != 0x53434D54 || r.Int() != 2) throw Invalid();
            r.String(); // Shader
            r.Int(); // Render queue
            ReadNamed(r, 0, false); // Keywords
            ReadNamed(r, 1, false); // Floats
            ReadNamed(r, 4, false); // Colors
            ReadNamed(r, 4, false); // Vectors
            ReadNamed(r, 4, true, dependencies); // Textures + tiling
            AddDependency(dependencies, "tex/", r.String(), ".scstex");
            r.End();
        }

        private static void ReadNamed(CheckedReader r, int floats, bool texture, HashSet<string> dependencies = null)
        {
            int count = r.Count(4096);
            for (int i = 0; i < count; i++)
            {
                r.String();
                if (texture) AddDependency(dependencies, "tex/", r.String(), ".scstex");
                r.Floats(floats);
            }
        }

        private static void AddDependency(HashSet<string> dependencies, string directory, string key, string extension)
        {
            if (dependencies == null || string.IsNullOrEmpty(key)) return;
            foreach (char invalid in Path.GetInvalidFileNameChars()) key = key.Replace(invalid, '_');
            dependencies.Add(directory + key.Replace('/', '_') + extension);
        }

        private static void Texture(CheckedReader r)
        {
            int magic = r.Int();
            if (magic != 0x53545831 && magic != 0x53545832) throw Invalid();
            int width = r.Count(4096, 1), height = r.Count(4096, 1);
            if (magic == 0x53545832) r.Flag();
            using var payload = new GZipStream(r.Input, CompressionMode.Decompress, leaveOpen: true);
            AreaMapService.CopyBounded(payload, Stream.Null, (long)width * height * 4);
        }

        private static InvalidDataException Invalid() => new InvalidDataException("Un asset del mapa está dañado o usa un formato incompatible.");

        private sealed class CheckedReader : IDisposable
        {
            private readonly BinaryReader _reader;
            private readonly byte[] _buffer = new byte[8192];
            private long _remaining;

            internal CheckedReader(Stream stream, long length)
            {
                _reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
                _remaining = length;
            }

            internal Stream Input => _reader.BaseStream;
            internal int Int() { Take(4); return _reader.ReadInt32(); }
            private int Byte() { Take(1); return _reader.ReadByte(); }
            internal bool Flag()
            {
                int value = Byte();
                if (value > 1) throw Invalid();
                return value == 1;
            }
            internal int Count(int max, int min = 0)
            {
                int value = Int();
                if (value < min || value > max) throw Invalid();
                return value;
            }
            internal string String()
            {
                int length = 0;
                for (int shift = 0; shift < 21; shift += 7)
                {
                    int next = Byte();
                    length |= (next & 127) << shift;
                    if ((next & 128) == 0)
                    {
                        if (length > 4096) throw Invalid();
                        Take(length);
                        var bytes = _reader.ReadBytes(length);
                        if (bytes.Length != length) throw Invalid();
                        var value = Encoding.UTF8.GetString(bytes);
                        if (value.IndexOf('\0') >= 0) throw Invalid();
                        return value;
                    }
                }
                throw Invalid();
            }
            internal void Floats(int count)
            {
                Take((long)count * 4);
                for (int i = 0; i < count; i++)
                    if (!float.IsFinite(_reader.ReadSingle())) throw Invalid();
            }
            internal void Skip(long count)
            {
                Take(count);
                while (count > 0)
                {
                    int read = _reader.Read(_buffer, 0, (int)Math.Min(count, _buffer.Length));
                    if (read == 0) throw Invalid();
                    count -= read;
                }
            }
            internal void End() { if (_remaining != 0 || Input.ReadByte() != -1) throw Invalid(); }
            private void Take(long count)
            {
                if (count < 0 || count > _remaining) throw Invalid();
                _remaining -= count;
            }
            public void Dispose() => _reader.Dispose();
        }
    }
}
