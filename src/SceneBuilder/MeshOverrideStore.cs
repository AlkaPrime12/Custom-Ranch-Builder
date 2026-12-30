using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Guarda mallas recortadas por UniqueId (agujeros CSG) en Documentos.</summary>
    internal static class MeshOverrideStore
    {
        private static string Root => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "SlimeRancher2", "SlimeCorralSpawn", "mesh_overrides");

        public static string PathFor(string uid, int filterIndex)
            => Path.Combine(Root, Sanitize(uid) + "_" + filterIndex + ".scmesh");

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "x";
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return s;
        }

        public static void Save(string uid, int filterIndex, Mesh mesh)
        {
            if (string.IsNullOrEmpty(uid) || mesh == null) return;
            try
            {
                Directory.CreateDirectory(Root);
                _edited?.Add(Sanitize(uid));
                var verts = mesh.vertices;
                var norms = mesh.normals;
                var uvs = mesh.uv;
                int sub = mesh.subMeshCount;
                using (var fs = File.Create(PathFor(uid, filterIndex)))
                using (var bw = new BinaryWriter(fs))
                {
                    bw.Write(1); // version
                    bw.Write(verts.Length);
                    for (int i = 0; i < verts.Length; i++)
                    {
                        bw.Write(verts[i].x); bw.Write(verts[i].y); bw.Write(verts[i].z);
                        Vector3 n = norms != null && i < norms.Length ? norms[i] : Vector3.up;
                        bw.Write(n.x); bw.Write(n.y); bw.Write(n.z);
                        Vector2 uv = uvs != null && i < uvs.Length ? uvs[i] : Vector2.zero;
                        bw.Write(uv.x); bw.Write(uv.y);
                    }
                    bw.Write(sub);
                    for (int s = 0; s < sub; s++)
                    {
                        int[] tris = mesh.GetTriangles(s);
                        bw.Write(tris.Length);
                        for (int i = 0; i < tris.Length; i++) bw.Write(tris[i]);
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MeshOverrideStore.Save", ex); }
        }

        public static Mesh Load(string uid, int filterIndex)
        {
            string path = PathFor(uid, filterIndex);
            if (!File.Exists(path)) return null;
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    int ver = br.ReadInt32();
                    if (ver != 1) return null;
                    int vc = br.ReadInt32();
                    if (vc <= 0 || vc > 2_000_000) return null;
                    var verts = new Vector3[vc];
                    var norms = new Vector3[vc];
                    var uvs = new Vector2[vc];
                    for (int i = 0; i < vc; i++)
                    {
                        verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                    }
                    int sub = br.ReadInt32();
                    var mesh = new Mesh { name = "override_" + uid };
                    if (vc > 65535)
                        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = verts;
                    mesh.normals = norms;
                    mesh.uv = uvs;
                    mesh.subMeshCount = Mathf.Max(1, sub);
                    for (int s = 0; s < sub; s++)
                    {
                        int tc = br.ReadInt32();
                        var tris = new int[tc];
                        for (int i = 0; i < tc; i++) tris[i] = br.ReadInt32();
                        if (tc >= 3) mesh.SetTriangles(tris, s, true);
                    }
                    mesh.RecalculateBounds();
                    return mesh;
                }
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("MeshOverrideStore.Load", ex);
                return null;
            }
        }

        // Index once per slot rather than testing a file for every mesh of every prop.
        private static HashSet<string> _edited;
        internal static void ResetIndex() => _edited = null;

        internal static bool HasOverrides(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return false;
            if (_edited == null)
            {
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(Root))
                    foreach (string file in Directory.EnumerateFiles(Root, "*.scmesh"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        int separator = name.LastIndexOf('_');
                        if (separator > 0 && int.TryParse(name.AsSpan(separator + 1), out _))
                            ids.Add(name.Substring(0, separator));
                    }
                _edited = ids;
            }
            return _edited.Count > 0 && _edited.Contains(Sanitize(uid));
        }

        public static void DeleteAll(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return;
            try
            {
                ResetIndex();
                if (!Directory.Exists(Root)) return;
                string prefix = Sanitize(uid) + "_";
                foreach (var f in Directory.GetFiles(Root, prefix + "*.scmesh"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        public static void ApplyTo(GameObject go, string uid)
        {
            if (go == null || !HasOverrides(uid)) return;
            var filters = go.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                var mesh = Load(uid, i);
                if (mesh == null || filters[i] == null) continue;
                filters[i].sharedMesh = mesh;
                var mc = filters[i].GetComponent<MeshCollider>();
                if (mc != null) mc.sharedMesh = mesh;
            }
        }
    }
}
