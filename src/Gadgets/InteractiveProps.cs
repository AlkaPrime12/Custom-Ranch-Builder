using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Gadgets
{
    /// <summary>
    /// Charms / barreras / props interactivos: alias y vía de colocación.
    /// No asume IdentifiableType hasta confirmar componentes; clasifica por nombre+zona.
    /// </summary>
    internal static class InteractiveProps
    {
        // Alias reportados por jugadores (Ruinas / Labyrinth / Sanctuary).
        private static readonly string[] CharmHints =
        {
            "charm", "totem", "reliqu", "idol", "amulet", "trinket", "hang", "ornament"
        };

        private static readonly string[] BarrierHints =
        {
            "barrier", "slimebarrier", "forcefield", "contain", "penwall", "corralwall",
            "sanctuary", "roomdoor", "roomgate", "gatefield", "slimefence", "containment"
        };

        private static readonly HashSet<string> _knownFunctional = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _visualOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public enum PropKind { Decor, Charm, BarrierVisual, BarrierFunctional }

        public static PropKind Classify(string zone, string key)
        {
            if (string.IsNullOrEmpty(key)) return PropKind.Decor;
            string s = key.ToLowerInvariant();
            string z = (zone ?? "").ToLowerInvariant();

            string zk = zone + "/" + key;
            if (_knownFunctional.Contains(zk)) return PropKind.BarrierFunctional;
            if (_visualOnly.Contains(zk)) return PropKind.BarrierVisual;

            bool charm = false;
            for (int i = 0; i < CharmHints.Length; i++)
                if (s.Contains(CharmHints[i])) { charm = true; break; }

            bool barrier = false;
            for (int i = 0; i < BarrierHints.Length; i++)
                if (s.Contains(BarrierHints[i])) { barrier = true; break; }

            if (barrier)
            {
                // Colisión sólida por defecto (santuario / vallas). MarkVisualOnly si no contienen.
                return PropKind.BarrierFunctional;
            }
            if (charm || z.Contains("labyrinth") || z.Contains("ruin"))
            {
                if (charm) return PropKind.Charm;
            }
            return PropKind.Decor;
        }

        /// <summary>Marca tras prueba in-game: la barrera SÍ contiene slimes fuera de su zona.</summary>
        public static void MarkFunctional(string zone, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _knownFunctional.Add(zone + "/" + key);
            _visualOnly.Remove(zone + "/" + key);
        }

        public static void MarkVisualOnly(string zone, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _visualOnly.Add(zone + "/" + key);
        }

        /// <summary>Categoría de menú forzada para que charms/barreras no se pierdan en Props.</summary>
        public static string MenuCategoryOverride(string zone, string key, string fallback)
        {
            var k = Classify(zone, key);
            switch (k)
            {
                case PropKind.Charm: return "Reliquias";
                case PropKind.BarrierFunctional:
                case PropKind.BarrierVisual: return "Vallas";
                default: return fallback;
            }
        }

        public static string StatusLabel(PropKind k)
        {
            switch (k)
            {
                case PropKind.Charm: return Loc.T("prop_charm");
                case PropKind.BarrierFunctional: return Loc.T("prop_barrier_ok");
                case PropKind.BarrierVisual: return Loc.T("prop_barrier_visual");
                default: return "";
            }
        }

        public static bool IsBarrier(string zone, string key)
        {
            var k = Classify(zone, key);
            return k == PropKind.BarrierFunctional || k == PropKind.BarrierVisual;
        }

        /// <summary>Quita triggers y pone cajas sólidas. MeshCollider de malla no legible no cocina
        /// y el slime se cuela; las cajas usan Renderer.bounds, que sí existen.</summary>
        public static void HardenIfBarrier(GameObject go, string zone, string key)
        {
            if (go == null || !IsBarrier(zone, key)) return;
            try
            {
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                {
                    if (col == null) continue;
                    col.isTrigger = false;
                    col.enabled = true;
                    var meshCol = col.TryCast<MeshCollider>();
                    if (meshCol != null)
                    {
                        bool readable = true;
                        int verts = 0;
                        try { var m = meshCol.sharedMesh; if (m != null) { readable = m.isReadable; verts = m.vertexCount; } } catch { readable = false; }
                        if (!readable || verts < 3) meshCol.enabled = false;
                    }
                }
                SceneBuilder.SceneModelLibrary.AddColliders(go);
                SceneBuilder.SceneModelLibrary.AddBarrierHulls(go);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("InteractiveProps.Harden", ex); }
        }
    }
}
