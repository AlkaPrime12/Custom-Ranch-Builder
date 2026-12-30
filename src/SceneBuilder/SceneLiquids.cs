using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.World;
using Il2CppMonomiPark.SlimeRancher.Damage;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    internal static class SceneLiquids
    {
        private static readonly List<GameObject> Waiting = new();
        private static LiquidDefinition _water;
        private static float _nextLookup;

        internal static bool IsVolume(string key) => NativeSceneIndex.LiquidSourceKey(key) != key;
        internal static bool IsWater(string key) => NativeSceneIndex.LiquidSourceKey(key) == "WaterSurfacePond" || key == "WaterPlane" || key?.StartsWith("WaterPlane · ", StringComparison.Ordinal) == true;
        internal static bool IsLava(string key) => NativeSceneIndex.LiquidSourceKey(key) == "LavaPlane_Interactive" ||
            key?.StartsWith("LavaPlane_Interactive · ", StringComparison.Ordinal) == true;
        internal static bool IsSurface(string key) => IsWater(key) || IsLava(key);

        internal enum Shape { Plane, Box, Cylinder, Sphere }
        internal static Shape SelectedShape = Shape.Box;
        internal static string ShapeName(Shape shape) => Loc.T(shape switch
        {
            Shape.Plane => "liquid_plane", Shape.Box => "liquid_box",
            Shape.Cylinder => "liquid_cylinder", _ => "liquid_sphere"
        });

        internal static void Select(bool lava)
        {
            string zone = lava ? "zoneGorge_Area4" : "zoneConservatory_DigsiteExpansion";
            string key = lava ? "LavaPlane_Interactive" : "WaterSurfacePond";
            if (SelectedShape != Shape.Plane) key += "." + SelectedShape;
            SceneModelLibrary.TryAddIndexEntry(zone, key, "Agua");
            SceneBuilderTool.Start(SceneModelLibrary.FindExactModel(zone, key));
        }

        internal static GameObject CreateVolume(GameObject source, string key, bool placed)
        {
            var renderer = source.GetComponentInChildren<MeshRenderer>(true);
            if (renderer == null || renderer.sharedMaterial == null) return null;
            bool box = key.EndsWith(".Box", StringComparison.Ordinal);
            bool cylinder = key.EndsWith(".Cylinder", StringComparison.Ordinal);
            var template = SceneSolidTool.Template(box ? "solidBox" : cylinder ? "solidCylinder" : "solidSphere");
            var mesh = template.GetComponent<MeshFilter>().sharedMesh;
            var root = new GameObject("SCS_" + key);
            root.SetActive(false);
            try
            {
                // Keep a one-metre bounding box for the scaler. Unity cylinders are two metres high.
                var body = new GameObject("SCS_LiquidBody");
                body.transform.SetParent(root.transform, false);
                if (cylinder) body.transform.localScale = new Vector3(1f, .5f, 1f);
                var visual = new GameObject("SCS_LiquidVisual");
                visual.transform.SetParent(root.transform, false);
                visual.transform.localScale = body.transform.localScale;
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                visual.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
                if (!placed) return root;
                bool lava = IsLava(key);
                body.layer = lava ? 0 : 4;
                if (box)
                {
                    var trigger = body.AddComponent<BoxCollider>();
                    trigger.size = mesh.bounds.size;
                    trigger.isTrigger = true;
                }
                else
                {
                    // A convex hull follows non-uniform scale, including elongated spheres.
                    var hull = body.AddComponent<MeshCollider>();
                    hull.convex = true;
                    hull.sharedMesh = mesh;
                    hull.isTrigger = true;
                }
                var top = new GameObject("SCS_LiquidTop").transform;
                top.SetParent(body.transform, false);
                top.localPosition = Vector3.up * mesh.bounds.max.y;
                ApplyLiquid(body, top, lava);
                return root;
            }
            catch { UnityEngine.Object.Destroy(root); throw; }
        }

        // Source planes can contain ocean kill triggers. Never activate those,
        // or the gameplay volume on a thumbnail / moving preview.
        internal static void Configure(GameObject root, string key, bool placed)
        {
            foreach (var old in root.GetComponentsInChildren<Collider>(true))
                if (old != null) old.enabled = false;
            if (!placed) return;
            var filter = root.GetComponentInChildren<MeshFilter>(true);
            if (filter == null || filter.sharedMesh == null) return;
            bool lava = IsLava(key);
            var bounds = filter.sharedMesh.bounds;
            var volume = new GameObject("SCS_LiquidSurface");
            volume.transform.SetParent(filter.transform, false);
            volume.transform.localPosition = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            volume.layer = lava ? 0 : 4; // Vanilla lava triggers are Default, water sources are Water.
            float depth = 1.6f / Mathf.Max(.01f, Mathf.Abs(filter.transform.lossyScale.y));
            var trigger = volume.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(bounds.size.x, depth, bounds.size.z);
            trigger.center = Vector3.down * (.48f * depth);
            ApplyLiquid(volume, volume.transform, lava);
        }

        private static void ApplyLiquid(GameObject volume, Transform top, bool lava)
        {
            var buoyancy = volume.AddComponent<BuoyantSurface>();
            buoyancy.WaterTop = top;
            buoyancy._isShallow = false;
            if (lava) volume.AddComponent<LavaVolume>();
            else if (_water != null) AddSource(volume);
            else
            {
                volume.SetActive(false);
                Waiting.Add(volume);
            }
        }

        private static void AddSource(GameObject volume)
        {
            var source = volume.AddComponent<LiquidSourceSurface>();
            source.LiquidIdentifiableType = _water;
            source.DestroyOnVac = false;
            source.FillVac = false;
            source.DamageTarr = true;
            volume.SetActive(true);
        }

        internal static void ReadSource(Transform surface)
        {
            if (_water != null || surface.parent == null) return;
            var source = surface.parent.GetComponentInChildren<LiquidSourceSurface>(true);
            if (source != null && source.LiquidIdentifiableType != null && source.LiquidIdentifiableType.IsWater)
                _water = source.LiquidIdentifiableType;
        }

        internal static void Tick()
        {
            if (Waiting.Count == 0 || Time.realtimeSinceStartup < _nextLookup) return;
            _nextLookup = Time.realtimeSinceStartup + 2f;
            Waiting.RemoveAll(go => go == null);
            if (Waiting.Count == 0) return;
            if (_water == null)
                foreach (var definition in Resources.FindObjectsOfTypeAll<LiquidDefinition>())
                    if (definition != null && definition.IsWater) { _water = definition; break; }
            if (_water == null) return;
            foreach (var volume in Waiting) if (volume != null) AddSource(volume);
            Waiting.Clear();
        }

        internal static void Reset()
        {
            Waiting.Clear();
            _nextLookup = 0f;
            _water = null;
        }
    }
}
