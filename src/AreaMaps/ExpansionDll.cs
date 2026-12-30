using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace SlimeCorralSpawn.AreaMaps
{
    internal static partial class ExpansionDll
    {
        internal const string Prefix = "CRB.Expansion.";
        private const string ResourceName = "CRB.Expansion.map.scs-map";

        internal const int MaxArchiveBytes = 256 * 1024 * 1024;

        internal static string Write(string directory, string id, byte[] archive, string fileName = null) =>
            WritePayload(directory,id,archive,fileName,ResourceName);

        internal const string MissionResource = "CRB.Missions.json";
        internal static string WritePayload(string directory,string id,byte[] archive,string fileName,string resource)
        {
            if (!Guid.TryParseExact(id, "N", out var guid) || archive == null ||
                archive.Length == 0 || archive.Length > MaxArchiveBytes)
                throw new InvalidDataException("La expansión está vacía o su identificador es inválido.");

            if(resource==ResourceName)
            using (var payload = new ZipArchive(new MemoryStream(archive, writable: false), ZipArchiveMode.Read))
                if (payload.Entries.Count != 1 || payload.Entries[0].FullName != "map.json")
                    throw new InvalidDataException("Solo se admite map.json en una DLL de expansión.");

            string assemblyName = (resource==MissionResource?"CRB.Missions.":Prefix) + guid.ToString("N");
            if (string.IsNullOrWhiteSpace(fileName)) fileName = assemblyName + ".dll";
            fileName = Path.GetFileName(fileName);
            if (string.IsNullOrEmpty(fileName)) fileName = assemblyName + ".dll";
            if (!fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) fileName += ".dll";
            var contentId = BlobContentId.FromHash(SHA256.HashData(archive));
            var metadata = new MetadataBuilder();
            metadata.AddModule(0, metadata.GetOrAddString(assemblyName + ".dll"),
                metadata.GetOrAddGuid(contentId.Guid), default, default);
            metadata.AddAssembly(metadata.GetOrAddString(assemblyName), new Version(1, 0, 0, 0),
                default, default, 0, AssemblyHashAlgorithm.None);
            metadata.AddTypeDefinition(TypeAttributes.NotPublic, default, metadata.GetOrAddString("<Module>"),
                default, MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
            metadata.AddManifestResource(ManifestResourceAttributes.Public, metadata.GetOrAddString(resource),
                default, 0);

            var resources = new BlobBuilder();
            resources.WriteInt32(archive.Length);
            resources.WriteBytes(archive);
            var pe = new ManagedPEBuilder(
                new PEHeaderBuilder(imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
                new MetadataRootBuilder(metadata), new BlobBuilder(), managedResources: resources,
                deterministicIdProvider: (System.Collections.Generic.IEnumerable<Blob> _) => contentId);
            var image = new BlobBuilder();
            pe.Serialize(image);

            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    image.WriteContentTo(stream);
                    stream.Flush(flushToDisk: true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return path;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal static Stream Open(string path)=>OpenPayload(path,ResourceName);
        internal static Stream OpenPayload(string path,string resource)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxArchiveBytes + 1024 * 1024L)
                throw new InvalidDataException("La DLL de expansión falta o supera el tamaño permitido.");
            using var input = info.OpenRead();
            using var pe = new PEReader(input);
            if (!pe.HasMetadata || pe.PEHeaders.CorHeader == null) throw new InvalidDataException("DLL de expansión inválida.");
            var metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly || metadata.MethodDefinitions.Count != 0 || metadata.TypeDefinitions.Count != 1 ||
                metadata.ManifestResources.Count != 1)
                throw new InvalidDataException("La DLL seleccionada no es una expansión de datos.");
            var entry = metadata.GetManifestResource(metadata.ManifestResources.First());
            var directory = pe.PEHeaders.CorHeader.ResourcesDirectory;
            if (!entry.Implementation.IsNil || entry.Offset != 0 || directory.Size < 5 ||
                !metadata.StringComparer.Equals(entry.Name, resource))
                throw new InvalidDataException("La DLL no incluye el mapa de Expansions.");
            var section = pe.GetSectionData(directory.RelativeVirtualAddress);
            if (section.Length < directory.Size) throw new InvalidDataException("El mapa de la DLL está incompleto.");
            var reader = section.GetReader(0, directory.Size);
            int size = reader.ReadInt32();
            if (size != reader.RemainingBytes || size <= 0 || size > MaxArchiveBytes)
                throw new InvalidDataException("El tamaño del mapa de la DLL es inválido.");
            return new MemoryStream(reader.ReadBytes(size), writable: false);
        }
    }
}
