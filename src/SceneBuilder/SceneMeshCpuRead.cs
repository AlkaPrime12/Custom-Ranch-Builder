using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Lee el layout que Unity expone para mallas sin copia CPU. Solo se usa al
    /// exportar una selección con modelos que todavía no tienen respaldo.
    /// </summary>
    internal static class SceneMeshCpuRead
    {
        private const int MaxBytesPerMesh = 32 * 1024 * 1024;

        internal sealed class Data
        {
            public Vector3[] Positions;
            public Vector3[] Normals;
            public Vector2[] UV;
            public Vector2[] UV2;
            public Color32[] Colors;
            public int[][] Triangles;
        }

        internal static Data Copy(Mesh mesh)=>Copy(mesh,false);
        internal static Data Copy(Mesh mesh,bool geometryOnly)=>Copy(mesh,geometryOnly,false);
        internal static Data Copy(Mesh mesh,bool geometryOnly,bool chartUv)
            =>Decode(mesh,geometryOnly,chartUv,null);
        internal static Data Decode(Mesh mesh,bool geometryOnly,bool chartUv,Dictionary<int,byte[]> ready)
        {
            if (mesh == null || !SystemInfo.supportsAsyncGPUReadback) return null;
            try
            {
                int count = mesh.vertexCount;
                if (count is < 3 or > 1_500_000) return null;
                var streams = new Dictionary<int, byte[]>();
                int remaining = MaxBytesPerMesh;
                Layout? position = Attribute(VertexAttribute.Position, 3);
                if (!position.HasValue) return null;
                var data = new Data { Positions = ReadVector3(position.Value) };
                if(geometryOnly && chartUv){
                    // Missing/unsupported UV streams must not discard usable geometry.
                    try{if(Attribute(VertexAttribute.TexCoord0,2) is Layout mapUV)data.UV=ReadVector2(mapUV);}
                    catch(Exception){data.UV=null;}
                }
                if(!geometryOnly){
                if (Attribute(VertexAttribute.Normal, 3) is Layout normal) data.Normals = ReadVector3(normal);
                if (Attribute(VertexAttribute.TexCoord0, 2) is Layout uv) data.UV = ReadVector2(uv);
                if (Attribute(VertexAttribute.TexCoord1, 2) is Layout uv2) data.UV2 = ReadVector2(uv2);
                if (Attribute(VertexAttribute.Color, 3) is Layout color)
                {
                    data.Colors = new Color32[count];
                    for (int i = 0; i < count; i++)
                        data.Colors[i] = new Color32(ToByte(color.Read(i, 0)), ToByte(color.Read(i, 1)),
                            ToByte(color.Read(i, 2)), color.Dimension >= 4 ? ToByte(color.Read(i, 3)) : (byte)255);
                }

                }
                int subCount = mesh.subMeshCount;
                if (subCount is < 1 or > 4096) return null;
                data.Triangles = new int[subCount][];
                var sections = new SubMeshDescriptor[subCount];
                int lastIndex = 0;
                for (int s = 0; s < subCount; s++)
                {
                    var sub = mesh.GetSubMesh(s);
                    if (sub.topology != MeshTopology.Triangles || sub.indexStart < 0 || sub.indexCount < 0
                        || sub.indexCount % 3 != 0) return null;
                    sections[s] = sub;
                    lastIndex = Math.Max(lastIndex, checked(sub.indexStart + sub.indexCount));
                }
                if (lastIndex == 0) return null;
                int indexSize = mesh.indexFormat == IndexFormat.UInt32 ? 4 : 2;
                int byteCount = checked(lastIndex * indexSize);
                // An odd number of ushort indices can end two bytes before a 4-byte boundary.
                byte[] indices = ready!=null?ready[-1]:ReadBuffer(mesh.GetIndexBuffer(), byteCount, ref remaining);
                if(indices.Length<byteCount)return null;
                for (int s = 0; s < subCount; s++)
                {
                    var sub = sections[s];
                    var triangles = new int[sub.indexCount];
                    for (int j = 0; j < triangles.Length; j++)
                    {
                        var bytes = indices.AsSpan((sub.indexStart + j) * indexSize, indexSize);
                        uint raw = indexSize == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
                        long index = raw + (long)sub.baseVertex;
                        if (index < 0 || index >= count) return null;
                        triangles[j] = (int)index;
                    }
                    data.Triangles[s] = triangles;
                }
                return data;

                Layout? Attribute(VertexAttribute kind, int required)
                {
                    if (!mesh.HasVertexAttribute(kind)) return null;
                    int dimension = mesh.GetVertexAttributeDimension(kind);
                    if (dimension < required || dimension > 4) return null;
                    var format = mesh.GetVertexAttributeFormat(kind);
                    int width = ComponentWidth(format);
                    if (width == 0) return null;
                    int stream = mesh.GetVertexAttributeStream(kind);
                    int stride = mesh.GetVertexBufferStride(stream);
                    int offset = mesh.GetVertexAttributeOffset(kind);
                    if (offset < 0 || stride < offset + width * dimension) return null;
                    if (!streams.TryGetValue(stream, out var bytes))
                    {
                        int size = checked(stride * count);
                        bytes = ready!=null?ready[stream]:ReadBuffer(mesh.GetVertexBuffer(stream), size, ref remaining);
                        if(bytes.Length<size)return null;
                        streams.Add(stream, bytes);
                    }
                    return new Layout(bytes, count, stride, offset, dimension, width, format);
                }
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("SceneMeshCpuRead.Copy", ex);
                return null;
            }
        }

        private static byte[] ReadBuffer(GraphicsBuffer buffer, int size, ref int remaining)
        {
            if (buffer == null) throw new InvalidOperationException("La malla no tiene buffer gráfico.");
            try
            {
                if (size <= 0 || size > remaining || size > (long)buffer.count * buffer.stride)
                    throw new InvalidOperationException("El layout de la malla no se puede exportar.");
                int padded = (size + 3) & ~3;
                int requested = padded <= (long)buffer.count * buffer.stride ? padded : size;
                var request = AsyncGPUReadback.Request(buffer, requested, 0);
                request.WaitForCompletion();
                if (request.hasError || request.layerDataSize < size)
                    throw new InvalidOperationException("Unity no pudo leer el buffer de la malla.");
                var bytes = new byte[size];
                var pointer = request.GetDataRaw(0);
                if (pointer == IntPtr.Zero) throw new InvalidOperationException("El buffer gráfico está vacío.");
                Marshal.Copy(pointer, bytes, 0, size);
                remaining -= size;
                return bytes;
            }
            finally { buffer.Dispose(); }
        }

        private static Vector3[] ReadVector3(Layout input)
        {
            var data = new Vector3[input.Count];
            for (int i = 0; i < data.Length; i++)
                data[i] = new Vector3(input.Read(i, 0), input.Read(i, 1), input.Read(i, 2));
            return data;
        }

        private static Vector2[] ReadVector2(Layout input)
        {
            var data = new Vector2[input.Count];
            for (int i = 0; i < data.Length; i++) data[i] = new Vector2(input.Read(i, 0), input.Read(i, 1));
            return data;
        }

        private static byte ToByte(float value) => (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);

        private static int ComponentWidth(VertexAttributeFormat format) => format switch
        {
            VertexAttributeFormat.Float32 => 4,
            VertexAttributeFormat.Float16 or VertexAttributeFormat.UNorm16 or VertexAttributeFormat.SNorm16 => 2,
            VertexAttributeFormat.UNorm8 or VertexAttributeFormat.SNorm8 => 1,
            _ => 0,
        };

        private readonly record struct Layout(byte[] Bytes, int Count, int Stride, int Offset, int Dimension, int Width,
            VertexAttributeFormat Format)
        {
            public float Read(int vertex, int component)
            {
                var bytes = Bytes.AsSpan(vertex * Stride + Offset + component * Width, Width);
                float value = Format switch
                {
                    VertexAttributeFormat.Float32 => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
                    VertexAttributeFormat.Float16 => (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(bytes)),
                    VertexAttributeFormat.UNorm16 => BinaryPrimitives.ReadUInt16LittleEndian(bytes) / 65535f,
                    VertexAttributeFormat.SNorm16 => Math.Max(-1f, BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32767f),
                    VertexAttributeFormat.UNorm8 => bytes[0] / 255f,
                    VertexAttributeFormat.SNorm8 => Math.Max(-1f, unchecked((sbyte)bytes[0]) / 127f),
                    _ => float.NaN,
                };
                if (!float.IsFinite(value)) throw new InvalidOperationException("La malla tiene coordenadas inválidas.");
                return value;
            }
        }
    }
}
