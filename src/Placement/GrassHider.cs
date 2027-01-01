using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    // Only hide vegetation owned by the builder. Plot restoration never edits saved scenery.
    internal static class GrassHider
    {
        /// <summary>Palabras que delatan a un objeto de vegetación.</summary>
        /// <remarks>
        /// Se mira el nombre del objeto Y el del shader de su material. El nombre solo no alcanza: mucha
        /// vegetación se llama por su especie (<c>Bush_A</c>, <c>Fern</c>) y no lleva "grass" en ningún
        /// lado, pero casi toda comparte los shaders de follaje.
        /// </remarks>
        private static readonly string[] Pistas =
        {
            "grass", "pasto", "veget", "foliage", "folli", "bush", "shrub", "fern", "tuft",
            "weed", "flower", "plant", "clover", "scatter", "detail", "sprout", "leaf", "leaves",
        };

        /// <summary>Tamaño máximo de algo que se considere vegetación.</summary>
        /// <remarks>
        /// Sin tope, un árbol entero o una pared con "leaf" en el nombre entrarían en el filtro y
        /// desaparecerían medio decorado. Un matojo de pasto no pasa de un par de unidades.
        /// </remarks>
        private const float MaxTamano = 6f;



        private static readonly Dictionary<GameObject,(Vector3 Min,Vector3 Max)> plots = new();
        private static readonly Dictionary<SceneBuilder.PlacedSceneModel,List<Renderer>> hidden = new();

        internal static bool Overlap(float min,float max,float lo,float hi) => min<=hi && max>=lo;

        internal static bool Touches(Vector3 min,Vector3 max,Vector3 lo,Vector3 hi) =>
            Overlap(min.x,max.x,lo.x,hi.x) && Overlap(min.z,max.z,lo.z,hi.z) && Overlap(min.y,max.y,lo.y,hi.y);

        static bool Covered(Vector3 min,Vector3 max)
        {
            foreach (var plot in plots.Values)
                if (Touches(min,max,plot.Min,plot.Max)) return true;
            return false;
        }

        static void Restore(List<Renderer> list)
        {
            foreach(var r in list)
                try { if(r) r.enabled=true; } catch { }
        }

        internal static void Track(SceneBuilder.PlacedSceneModel piece,bool attached)
        {
            if (hidden.Remove(piece,out var prior)) Restore(prior);
            if (!attached || plots.Count==0 || piece.WalkableTerrain==true ||
                !SceneBuilder.PlacedSceneRenderBudget.TryBounds(piece.LiveInstanceId,out var b) ||
                !Covered(b.min,b.max)) return;
            Hide(piece);
        }

        static void Hide(SceneBuilder.PlacedSceneModel piece)
        {
            try
            {
                if (!piece.LinkedObject) return;
                foreach (var r in piece.LinkedObject.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r || !r.enabled) continue;
                    var b=r.bounds;
                    var size=b.size;
                    if(size.x>MaxTamano || size.y>MaxTamano || size.z>MaxTamano ||
                        !Covered(b.center,b.center) || !PareceVegetacion(r,r.gameObject)) continue;
                    if(!hidden.TryGetValue(piece,out var list)) hidden[piece]=list=new();
                    r.enabled=false;
                    list.Add(r);
                }
            }
            catch(Exception ex) { ModEntry.LogErrorOnce("GrassHider.Hide",ex); }
        }

        internal static void HideUnder(GameObject plotGo, Bounds bounds)
        {
            if(!plotGo)return;
            if(plots.ContainsKey(plotGo)) RestoreFor(plotGo);
            bounds.Expand(new Vector3(1.2f,6f,1.2f));
            var min=bounds.min;
            var max=bounds.max;
            plots[plotGo]=(min,max);
            // Use resident bounds before crossing into Unity. Late arrivals use Track.
            for(int i=0;i<SceneBuilder.PlacedSceneRenderBudget.ResidentCount;i++)
            {
                var piece=SceneBuilder.PlacedSceneRenderBudget.ResidentAt(i);
                if(piece.WalkableTerrain==true ||
                    !SceneBuilder.PlacedSceneRenderBudget.OverlapsPlot(i,min,max) ||
                    SceneBuilder.PlacedCellStreamer.IsParked(piece))continue;
                Hide(piece);
            }
        }

        internal static void RestoreFor(GameObject plotGo)
        {
            if(!plotGo || !plots.Remove(plotGo) || hidden.Count==0)return;
            // Two plots may cover the same plant. Only expose it after the last one moves.
            foreach(var piece in new List<SceneBuilder.PlacedSceneModel>(hidden.Keys))
                Track(piece,true);
        }

        private static bool PareceVegetacion(Renderer r, GameObject go)
        {
            string nombre;
            try { nombre = go.name ?? ""; }
            catch { return false; }

            if (Coincide(nombre)) return true;

            // El shader es la segunda pista, y a menudo la buena: la vegetación comparte material aunque
            // cada pieza se llame distinto.
            try
            {
                var mat = r.sharedMaterial;
                if (mat == null) return false;

                var sh = mat.shader;
                if (sh != null && Coincide(sh.name ?? "")) return true;

                return Coincide(mat.name ?? "");
            }
            catch { return false; }
        }

        private static bool Coincide(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return false;

            for (int i = 0; i < Pistas.Length; i++)
                if (texto.IndexOf(Pistas[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;

            return false;
        }

        /// <summary>Suelta todo al cambiar de partida.</summary>
        internal static void Reset()
        {
            foreach(var list in hidden.Values)Restore(list);
            hidden.Clear();
            plots.Clear();
        }
    }
}
