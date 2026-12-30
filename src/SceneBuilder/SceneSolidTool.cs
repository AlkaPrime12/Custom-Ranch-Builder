using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class SceneSolidTool
    {
        internal const string Zone = "zoneSolids";
        private const int MaxOperands = 8;
        private const int MaxInputTriangles = 100000;
        private static readonly string[] ShapeKeys = { "solidBox", "solidCylinder", "solidSphere", "gadgetPlacementFloor" };
        private static readonly PrimitiveType[] ShapeTypes = { PrimitiveType.Cube, PrimitiveType.Cylinder, PrimitiveType.Sphere, PrimitiveType.Cylinder };
        private static readonly GameObject[] Templates = new GameObject[4];
        private static Material _shapeMaterial;
        private static readonly HashSet<string> Negative = new(StringComparer.Ordinal);
        private static bool _indexed;
        private static Job _pending;

        internal static int NegativeCount => Negative.Count;
        internal static bool Busy => _pending != null;
        internal static bool SelectionNegative => SceneSelection.Count == 1 && IsNegative(SceneSelection.Uids[0]);
        internal static bool IsNegative(string id) => Negative.Contains(id);
        internal static void Forget(string id) => Negative.Remove(id);

        private sealed class Operand
        {
            public PlacedSceneModel Entry;
            public GameObject Object;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public bool Negative, Primitive;
            public List<Csg.Malla> Meshes = new();
        }

        private sealed class Job
        {
            public Vector3 Origin;
            public readonly List<Operand> Operands = new();
            public readonly List<Material> Materials = new();
            public Task<(Csg.Resultado Mesh, string Error)> Work;
        }

        internal static void RegisterIndex()
        {
            if (_indexed) return;
            _indexed = true;
            foreach (string key in ShapeKeys)
                SceneModelLibrary.TryAddIndexEntry(Zone, key, "Formas");
        }

        internal static bool IsPrimitive(string zone, string key) => zone == Zone && Array.IndexOf(ShapeKeys, key) >= 0;

        internal static GameObject Template(string key)
        {
            int i = Array.IndexOf(ShapeKeys, key);
            if (i < 0) return null;
            if (Templates[i] != null) return Templates[i];
            var template = GameObject.CreatePrimitive(ShapeTypes[i]);
            template.name = key;
            template.SetActive(false);
            template.transform.SetParent(SceneModelLibrary.StagingRoot(), false);
            foreach (var collider in template.GetComponents<Collider>())
                UnityEngine.Object.Destroy(collider);
            if (ShapeTypes[i] == PrimitiveType.Sphere)
                template.GetComponent<MeshFilter>().sharedMesh = CreateSphere();

            if (_shapeMaterial == null)
            {
                var shader = Shader.Find("HDRP/Lit");
                if (shader != null)
                {
                    _shapeMaterial = new Material(shader) { name = "SCS Solid Clay" };
                    _shapeMaterial.SetColor("_BaseColor", new Color(0.48f, 0.65f, 0.64f));
                    _shapeMaterial.SetFloat("_Smoothness", 0.32f);
                }
            }
            if (_shapeMaterial != null) template.GetComponent<MeshRenderer>().sharedMaterial = _shapeMaterial;
            if(key=="gadgetPlacementFloor"){
                var filter=template.GetComponent<MeshFilter>();
                var pad=UnityEngine.Object.Instantiate(filter.sharedMesh);
                var vertices=pad.vertices;
                for(int v=0;v<vertices.Length;v++){
                    var p=vertices[v];vertices[v]=new Vector3(p.x*4.8f,p.y*.11f+.11f,p.z*4.8f);
                }
                pad.vertices=vertices;pad.RecalculateBounds();
                filter.sharedMesh=pad;
                if(_shapeMaterial!=null){
                    var material=new Material(_shapeMaterial);
                    material.SetColor("_BaseColor",new Color(.11f,.56f,.62f));
                    template.GetComponent<MeshRenderer>().sharedMaterial=material;
                }
            }
            Templates[i] = template;
            return template;
        }

        private static Mesh CreateSphere()
        {
            const int rings = 8, sectors = 16, stride = sectors + 1;
            var positions = new Vector3[(rings + 1) * stride];
            var normals = new Vector3[positions.Length];
            var uvs = new Vector2[positions.Length];
            var triangles = new List<int>(6 * sectors * (rings - 1));
            for (int ring = 0; ring <= rings; ring++)
            {
                float phi = Mathf.PI * ring / rings;
                for (int sector = 0; sector <= sectors; sector++)
                {
                    float theta = Mathf.PI * 2f * sector / sectors;
                    int a = ring * stride + sector;
                    var n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    normals[a] = n;
                    positions[a] = n * 0.5f;
                    uvs[a] = new Vector2((float)sector / sectors, 1f - (float)ring / rings);
                    if (ring == rings || sector == sectors) continue;
                    if (ring > 0)
                    {
                        triangles.Add(a);
                        triangles.Add(a + 1);
                        triangles.Add(a + stride);
                    }
                    if (ring < rings - 1)
                    {
                        triangles.Add(a + 1);
                        triangles.Add(a + stride + 1);
                        triangles.Add(a + stride);
                    }
                }
            }
            var mesh = new Mesh { name = "SCS Solid Sphere" };
            mesh.vertices = new Il2CppStructArray<Vector3>(positions);
            mesh.normals = new Il2CppStructArray<Vector3>(normals);
            mesh.uv = new Il2CppStructArray<Vector2>(uvs);
            mesh.subMeshCount = 1;
            mesh.SetTriangles(new Il2CppStructArray<int>(triangles.ToArray()), 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static void PlaceShape(int index)
        {
            RegisterIndex();
            var info = SceneModelLibrary.FindModel(Zone, ShapeKeys[index]);
            SceneBuilderTool.Start(info);
        }

        internal static void ToggleNegative()
        {
            if (Busy || SceneSelection.Count != 1)
            {
                Notice("Seleccioná una pieza colocada para marcarla como negativa.");
                return;
            }
            string id = SceneSelection.Uids[0];
            if (Negative.Remove(id)) Notice("La pieza vuelve a ser sólida.");
            else
            {
                Negative.Add(id);
                Notice("Pieza negativa. Seleccionala junto al sólido y tocá Unir / cortar.");
            }
        }

        internal static void Reset()
        {
            _pending = null;
            Negative.Clear();
        }

        internal static void Begin()
        {
            if (Busy) return;
            if (SceneSelection.Count < 2 || SceneSelection.Count > MaxOperands)
            {
                Notice("Seleccioná de 2 a 8 piezas con Ctrl + clic.");
                return;
            }

            try
            {
                var job = new Job();
                if (!SceneSelection.TryCentroid(out job.Origin, out _, out var bounds)) return;
                int triangles = 0;
                bool hasPositive = false;
                foreach (var id in SceneSelection.Uids)
                {
                    var entry = SceneBuilderManager.FindPlacedInternal(id);
                    if (entry == null || entry.LinkedObject == null ||
                        ConsumableCatalog.IsConsumableZone(entry.Zone) || SceneLiquids.IsSurface(entry.Key) || Gadgets.InteractiveProps.IsBarrier(entry.Zone, entry.Key))
                    {
                        Notice("Usá piezas geométricas colocadas. Los cultivos y barreras funcionales se conservan.");
                        return;
                    }

                    var p = new Operand
                    {
                        Entry = entry, Object = entry.LinkedObject, Position = entry.Position,
                        Rotation = entry.Rotation, Scale = entry.ScaleMul, Negative = Negative.Contains(id),
                        Primitive = IsPrimitive(entry.Zone, entry.Key)
                    };
                    if (!ReadOperand(p, job, ref triangles, out string error))
                    {
                        Notice(error);
                        return;
                    }
                    job.Operands.Add(p);
                    hasPositive |= !p.Negative;
                }

                if (!hasPositive)
                {
                    Notice("Dejá al menos una pieza sólida en la selección.");
                    return;
                }

                double eps = Csg.ToleranciaPara(bounds.size.magnitude);
                job.Work = Task.Run(() => Combine(job.Operands, eps));
                _pending = job;
                Notice("Calculando geometría…");
            }
            catch (Exception ex) { ReportFailure(ex); }
        }

        private static bool ReadOperand(Operand operand, Job job, ref int total, out string error)
        {
            var root = operand.Object;
            var ignored = new HashSet<int>();
            foreach (var lod in root.GetComponentsInChildren<LODGroup>())
            {
                var levels = lod.GetLODs();
                if (levels.Length < 2) continue;
                var best = new HashSet<int>();
                foreach (var renderer in levels[0].renderers)
                    if (renderer != null) best.Add(renderer.GetInstanceID());
                for (int level = 1; level < levels.Length; level++)
                    foreach (var renderer in levels[level].renderers)
                        if (renderer != null && !best.Contains(renderer.GetInstanceID()))
                            ignored.Add(renderer.GetInstanceID());
            }

            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (source == null || renderer == null || !renderer.enabled || ignored.Contains(renderer.GetInstanceID()))
                    continue;

                for (int s = 0; s < source.subMeshCount; s++)
                {
                    if (source.GetTopology(s) != MeshTopology.Triangles)
                    {
                        error = "La operación necesita mallas de triángulos.";
                        return false;
                    }
                    total += (int)source.GetIndexCount(s) / 3;
                }
                if (total > MaxInputTriangles || source.vertexCount > MaxInputTriangles * 3)
                {
                    error = "La selección supera los 100.000 triángulos. Probá con menos piezas.";
                    return false;
                }

                var data = source.isReadable ? CopyReadable(source) : SceneMeshCpuRead.Copy(source);
                if (data?.Positions == null || data.Triangles == null)
                {
                    error = "No se pudo leer la malla de " + operand.Entry.Key + ".";
                    return false;
                }

                var matrix = filter.transform.localToWorldMatrix;
                var normalMatrix = matrix.inverse.transpose;
                bool mirrored = matrix.determinant < 0f;
                int count = data.Positions.Length;
                var part = new Csg.Malla
                {
                    Nombre = operand.Entry.Key,
                    P = new Csg.V3[count],
                    N = data.Normals?.Length == count ? new Csg.V3[count] : null,
                    UV = new double[count * 2]
                };
                for (int i = 0; i < count; i++)
                {
                    var position = matrix.MultiplyPoint3x4(data.Positions[i]) - job.Origin;
                    part.P[i] = new Csg.V3(position.x, position.y, position.z);
                    if (part.N != null)
                    {
                        var n = normalMatrix.MultiplyVector(data.Normals[i]).normalized;
                        part.N[i] = new Csg.V3(n.x, n.y, n.z);
                    }
                    if (data.UV?.Length == count)
                    {
                        part.UV[2 * i] = data.UV[i].x;
                        part.UV[2 * i + 1] = data.UV[i].y;
                    }
                }

                var indices = new List<int>();
                var slots = new List<int>();
                var sourceMaterials = renderer.sharedMaterials;
                for (int s = 0; s < data.Triangles.Length; s++)
                {
                    var tris = data.Triangles[s];
                    if (tris == null || tris.Length == 0) continue;
                    Material material = s < sourceMaterials.Length ? sourceMaterials[s] : renderer.sharedMaterial;
                    if (material == null)
                    {
                        error = "Una pieza tiene una submalla sin material.";
                        return false;
                    }
                    int slot = job.Materials.FindIndex(m => m == material);
                    if (slot < 0) { slot = job.Materials.Count; job.Materials.Add(material); }
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        if (Csg.V3.Cross(part.P[b] - part.P[a], part.P[c] - part.P[a]).Largo2 < 1e-18) continue;
                        indices.Add(a);
                        indices.Add(mirrored ? c : b);
                        indices.Add(mirrored ? b : c);
                        slots.Add(slot);
                    }
                }
                if (slots.Count == 0) continue;
                part.T = indices.ToArray();
                part.Mat = slots.ToArray();
                operand.Meshes.Add(part);
            }

            error = "La pieza " + operand.Entry.Key + " no tiene una superficie sólida utilizable.";
            return operand.Meshes.Count > 0;
        }

        private static SceneMeshCpuRead.Data CopyReadable(Mesh mesh)
        {
            var data = new SceneMeshCpuRead.Data
            {
                Positions = mesh.vertices, Normals = mesh.normals, UV = mesh.uv,
                Triangles = new int[mesh.subMeshCount][]
            };
            for (int s = 0; s < data.Triangles.Length; s++) data.Triangles[s] = mesh.GetTriangles(s);
            return data;
        }

        // Solo datos gestionados en el worker. Unity, texturas y guardado se resuelven en Tick.
        private static (Csg.Resultado Mesh, string Error) Combine(List<Operand> operands, double eps)
        {
            Csg.Malla solid = null;
            bool cutting = operands.Exists(p => p.Negative);
            foreach (var operand in operands)
            {
                if (operand.Negative) continue;
                foreach (var mesh in operand.Meshes)
                {
                    if (!cutting && Math.Abs(SignedVolume(mesh)) < eps * eps * eps)
                        return (null, "Una pieza es plana o tiene volumen nulo.");
                    solid = solid == null ? mesh : Csg.Combinar(solid, mesh, Csg.Op.Union, eps, out _);
                    if (solid == null || solid.Triangulos > Csg.MaxTriangulos)
                        return (null, "La unión supera el límite de geometría o contiene una malla inválida.");
                }
            }

            foreach (var operand in operands)
            {
                if (!operand.Negative) continue;
                bool touched = false;
                foreach (var cutter in operand.Meshes)
                {
                    if (Math.Abs(SignedVolume(cutter)) < eps * eps * eps)
                        return (null, "Una pieza negativa es plana o tiene volumen nulo.");
                    if (operand.Primitive)
                    {
                        // El pincel básico adopta el material del sólido. Un negativo con
                        // material propio conserva su material y UV en las caras interiores.
                        int slot = solid.Mat[0];
                        Array.Fill(cutter.Mat, slot);
                    }
                    var difference = Csg.Combinar(solid, cutter, Csg.Op.Restar, eps, out string why);
                    if (difference == null && why == Csg.NoContact) continue;
                    if (difference == null) return (null, why);
                    touched = true;
                    solid = difference;
                    if (solid.Triangulos > Csg.MaxTriangulos) return (null, "El corte supera el límite de geometría.");
                }
                if (!touched)
                    return (null, "Una pieza negativa no atraviesa el volumen sólido. Acercala antes de cortar.");
            }

            var result = Csg.Finalizar(solid, eps, out string error);
            return (result, error);
        }

        private static double SignedVolume(Csg.Malla mesh)
        {
            double volume = 0;
            var reference = mesh.P[mesh.T[0]];
            for (int i = 0; i < mesh.T.Length; i += 3)
            {
                var a = mesh.P[mesh.T[i]] - reference;
                var b = mesh.P[mesh.T[i + 1]] - reference;
                var c = mesh.P[mesh.T[i + 2]] - reference;
                volume += Csg.V3.Dot(a, Csg.V3.Cross(b, c));
            }
            return volume / 6d;
        }

        internal static void Tick()
        {
            if (_pending == null || !_pending.Work.IsCompleted) return;
            var job = _pending;
            _pending = null;
            try
            {
                var (result, error) = job.Work.GetAwaiter().GetResult();
                if (result == null)
                {
                    Notice(error ?? "No se pudo calcular el sólido.");
                    return;
                }
                foreach (var p in job.Operands)
                {
                    var current = SceneBuilderManager.FindPlacedInternal(p.Entry.UniqueId);
                    if (current != p.Entry || p.Object == null || current.LinkedObject != p.Object ||
                        current.Position != p.Position || current.Rotation != p.Rotation || current.ScaleMul != p.Scale)
                    {
                        Notice("Una pieza cambió mientras se calculaba. Seleccionalas y volvé a aplicar.");
                        return;
                    }
                }
                Commit(job, result);
            }
            catch (Exception ex) { ReportFailure(ex); }
        }

        private static void Commit(Job job, Csg.Resultado result)
        {
            bool cut = job.Operands.Exists(p => p.Negative);
            string key = (cut ? "Corte " : "Union ") + Guid.NewGuid().ToString("N")[..10];
            var info = new SceneModelInfo { Zone = Zone, Key = key, Category = "Resultados", Count = 1 };
            var root = new GameObject("SCS_SolidBake");
            root.SetActive(false);
            var mesh = new Mesh { name = key };
            try
            {
                var positions = new Vector3[result.Vertices];
                var normals = new Vector3[result.Vertices];
                var uvs = new Vector2[result.Vertices];
                for (int i = 0; i < positions.Length; i++)
                {
                    positions[i] = new Vector3(result.P[3 * i], result.P[3 * i + 1], result.P[3 * i + 2]);
                    normals[i] = new Vector3(result.N[3 * i], result.N[3 * i + 1], result.N[3 * i + 2]);
                    uvs[i] = new Vector2(result.UV[2 * i], result.UV[2 * i + 1]);
                }
                mesh.indexFormat = result.Vertices > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.vertices = new Il2CppStructArray<Vector3>(positions);
                mesh.normals = new Il2CppStructArray<Vector3>(normals);
                mesh.uv = new Il2CppStructArray<Vector2>(uvs);
                mesh.subMeshCount = result.Sub.Count;
                var materials = new Il2CppReferenceArray<Material>(result.Sub.Count);
                for (int s = 0; s < result.Sub.Count; s++)
                {
                    mesh.SetTriangles(new Il2CppStructArray<int>(result.Sub[s]), s);
                    materials[s] = job.Materials[result.Slots[s]];
                }
                mesh.RecalculateBounds();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                root.AddComponent<MeshRenderer>().sharedMaterials = materials;
                SceneModelStore.BakeToDiskOnly(info, root);
                if (!SceneModelStore.HasBaked(Zone, key))
                {
                    Notice("No se pudo guardar el sólido. Las piezas originales siguen disponibles.");
                    return;
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(mesh);
            }

            var center = job.Origin + new Vector3((float)result.CX, (float)result.CY, (float)result.CZ);
            var placed = SceneBuilderManager.PlaceAndSave(info, center, Quaternion.identity, 1f);
            var reference = placed != null ? SceneBuilderManager.FindPlacedByTransform(placed.transform) : default;
            if (!reference.Valid || !SceneModelLibrary.HasSolidCollider(placed))
            {
                if (reference.Valid) SceneBuilderManager.RemovePlaced(reference.UniqueId);
                Notice("La colisión del resultado no se pudo crear. Las piezas originales siguen disponibles.");
                return;
            }

            SceneModelLibrary.TryAddIndexEntry(Zone, key, info.Category);
            var output = SceneBuilderManager.FindPlacedInternal(reference.UniqueId);
            var originals = new List<PlacedSceneModel>(job.Operands.Count);
            foreach (var p in job.Operands)
            {
                originals.Add(p.Entry);
                SceneBuilderManager.RemovePlaced(p.Entry.UniqueId);
            }
            SceneSelection.Replace(reference);
            Placement.UndoStack.PushCustom(cut ? "Cortar sólido" : "Unir sólidos", () =>
            {
                SceneSelection.Clear();
                SceneBuilderManager.RemovePlaced(output.UniqueId);
                foreach (var entry in originals) SceneBuilderManager.RestoreSolidOperand(entry);
            }, () =>
            {
                SceneSelection.Clear();
                foreach (var entry in originals) SceneBuilderManager.RemovePlaced(entry.UniqueId);
                SceneBuilderManager.RestoreSolidOperand(output);
            });
            Notice(cut ? "Corte guardado." : "Unión guardada.");
        }

        private static void ReportFailure(Exception ex)
        {
            ModEntry.LogErrorOnce("SceneSolidTool", ex);
            Notice("No se pudo combinar la selección. Las piezas originales siguen disponibles.");
        }

        private static void Notice(string text) => SceneBuilderTool.SetNotice(text, 5f);
    }
}
