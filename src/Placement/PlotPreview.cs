using System;
using UnityEngine;
using SlimeCorralSpawn.SceneBuilder;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Miniatura del plot para la ficha de compra. No instancia el prefab vivo (LandPlot.Awake
    /// rompe el modelo). Copia sólo mallas desde un corral ya puesto o desde GetPlotPrefab.
    /// </summary>
    internal static class PlotPreview
    {
        public static Texture2D Get(PlotType type)
        {
            try
            {
                var id = RealPlotManager.ToRealId(type);
                return SceneThumbnailRenderer.GetCustom("plotv7/" + id, () => BuildVisual(type, id));
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("PlotPreview.Get." + type, ex);
                return null;
            }
        }

        internal static GameObject BuildVisual(PlotType type, Il2Cpp.LandPlot.Id id)
        {
            GameObject prefab=null;
            try { prefab=Il2Cpp.GameContext.Instance?.LookupDirector?.GetPlotPrefab(id); } catch { }
            var clone=prefab!=null?VisualCopy(prefab):null;
            if(clone==null)
            {
                var live=RealPlotManager.FindVisualSource(id);
                if(live!=null)clone=VisualCopy(live);
            }
            if(clone==null)return null;
            clone.name = "SCS_PlotThumb_" + id;
            clone.hideFlags = HideFlags.HideAndDontSave;
            return clone;
        }

        private static GameObject VisualCopy(GameObject src)
        {
            var root = new GameObject("SCS_PlotThumb");
            int meshes = 0;
            CopyNode(src.transform, root.transform, ref meshes);
            if (meshes == 0)
            {
                try { UnityEngine.Object.DestroyImmediate(root); } catch { }
                return null;
            }
            return root;
        }

        private static void CopyNode(Transform src, Transform dst, ref int meshes)
        {
            dst.localPosition = src.localPosition;
            dst.localRotation = src.localRotation;
            dst.localScale = src.localScale;
            string n = src.name ?? "";
            bool lodSkip = n.IndexOf("LOD1", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("LOD2", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("LOD3", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!lodSkip)
            {
                var mf = src.GetComponent<MeshFilter>();
                var mr = src.GetComponent<MeshRenderer>();
                if (mf != null && mr != null && mf.sharedMesh != null && mr.enabled)
                {
                    dst.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var copy = dst.gameObject.AddComponent<MeshRenderer>();
                    copy.sharedMaterials = mr.sharedMaterials;
                    copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    meshes++;
                }
                else
                {
                    var smr = src.GetComponent<SkinnedMeshRenderer>();
                    if (smr != null && smr.sharedMesh != null && smr.enabled)
                    {
                        var baked = new Mesh();
                        try { smr.BakeMesh(baked); }
                        catch { baked = smr.sharedMesh; }
                        dst.gameObject.AddComponent<MeshFilter>().sharedMesh = baked;
                        var copy = dst.gameObject.AddComponent<MeshRenderer>();
                        copy.sharedMaterials = smr.sharedMaterials;
                        copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        meshes++;
                    }
                }
            }

            for (int i = 0; i < src.childCount; i++)
            {
                var childSrc = src.GetChild(i);
                if (childSrc == null || !childSrc.gameObject.activeSelf) continue;
                var child = new GameObject(childSrc.name);
                child.transform.SetParent(dst, false);
                CopyNode(childSrc, child.transform, ref meshes);
            }
        }
    }
}
