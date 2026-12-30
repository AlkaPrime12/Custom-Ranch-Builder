using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Esconde el pasto y los matorrales que quedan debajo de una parcela.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ POR QUÉ ESTE CAMINO Y NO EL SDF ★
    /// </para>
    /// <para>
    /// Tres intentos se fueron detrás del <c>DynamicSDF</c>, con la idea de que el pasto se aplasta solo
    /// si uno mete esferas en el campo que lee su shader. El registro del juego lo desmintió de la forma
    /// más simple posible: <b>no hay ni un solo DynamicSDF en la escena</b>. El sistema existe en el
    /// código, pero el pasto del rancho no pasa por ahí.
    /// </para>
    /// <para>
    /// Así que se hace lo que sí se controla: los matojos son objetos con su propio <c>Renderer</c>, y un
    /// renderer se puede apagar. Se apagan los que caen dentro de la huella de la parcela y se recuerda
    /// cuáles fueron, para volver a encenderlos si la parcela se borra. No se destruye nada: destruir
    /// objetos del mundo sería irreversible y rompería el guardado del juego.
    /// </para>
    /// <para>
    /// <b>Esto NO es lo que hunde el pasto del rancho.</b> De eso se encarga <see cref="GrassFlatten"/>:
    /// el pasto es una capa del shader del suelo, no objetos. Acá solo caen los arbustos sueltos que
    /// quedan dentro de la huella, y que no haya ninguno es lo normal.
    /// </para>
    /// </remarks>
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



        private static readonly List<Renderer> Candidatos = new List<Renderer>();
        private static bool _construida;

        /// <summary>Lo que se apagó, por parcela, para poder devolverlo.</summary>
        private static readonly Dictionary<GameObject, List<Renderer>> Apagados =
            new Dictionary<GameObject, List<Renderer>>();

        private static int _diag = 4;

        /// <summary>
        /// Apaga la vegetación que cae dentro de la huella de la parcela.
        /// </summary>
        /// <param name="plotGo">La parcela, para poder deshacerlo si se borra.</param>
        /// <param name="huella">Su caja en el mundo.</param>
        /// <returns>Cuántos objetos se escondieron.</returns>
        internal static int HideUnder(GameObject plotGo, Bounds huella)
        {
            if (plotGo == null) return 0;

            // Un poco más ancha que la parcela y bastante más alta: el pasto que asoma justo en el borde
            // se ve peor que el que está en el medio, y algunos matojos nacen por encima del suelo.
            var caja = new Bounds(huella.center, huella.size);
            caja.Expand(new Vector3(1.2f, 6f, 1.2f));

            EnsureCandidatos();

            List<Renderer> lista;

            if (!Apagados.TryGetValue(plotGo, out lista))
            {
                lista = new List<Renderer>();
                Apagados[plotGo] = lista;
            }

            int n = 0;

            for (int i = 0; i < Candidatos.Count; i++)
            {
                var r = Candidatos[i];
                if (r == null) continue;

                try
                {
                    if (!r.enabled) continue;

                    var b = r.bounds;
                    if (!caja.Contains(b.center)) continue;

                    // La parcela y sus hijos NO: apagarlos borraría la parcela misma.
                    var t = r.transform;
                    if (t == plotGo.transform || t.IsChildOf(plotGo.transform)) continue;

                    r.enabled = false;
                    lista.Add(r);
                    n++;
                }
                catch { }
            }

            if (n > 0)
            {
                ModEntry.LogInfo($"[Pasto] {n} objeto(s) de vegetacion escondidos bajo '{plotGo.name}'.");
            }
            else if (_diag > 0)
            {
                // Ya se sabe por que: el pasto del rancho no es un objeto, es una capa del shader del
                // suelo — de eso se encarga GrassFlatten. Aca solo caen arbustos sueltos, y que no haya
                // ninguno bajo una parcela es lo normal, no un fallo.
                _diag--;
                ModEntry.LogInfo("[Pasto] no hay arbustos sueltos bajo esta parcela (el pasto lo hunde el emisor).");
            }

            return n;
        }

        /// <summary>Vuelve a encender lo que se escondió por una parcela.</summary>
        /// <remarks>
        /// Se llama al borrar la parcela. Si esto faltara, borrar y volver a poner iría dejando calvas
        /// permanentes en el rancho — un daño invisible hasta que ya es tarde.
        /// </remarks>
        internal static void RestoreFor(GameObject plotGo)
        {
            if (plotGo == null) return;
            if (!Apagados.TryGetValue(plotGo, out var lista)) return;

            int n = 0;

            for (int i = 0; i < lista.Count; i++)
            {
                var r = lista[i];
                if (r == null) continue;

                try { r.enabled = true; n++; }
                catch { }
            }

            Apagados.Remove(plotGo);

            if (n > 0) ModEntry.LogInfo($"[Pasto] {n} objeto(s) devueltos al borrar '{plotGo.name}'.");
        }

        /// <summary>Arma la lista de candidatos. UNA vez por partida.</summary>
        /// <remarks>
        /// ★ POR QUE YA NO SE REHACE CADA 20 SEGUNDOS ★
        ///
        /// Esto recorre TODOS los renderers de la escena — decenas de miles — y con el rancho cargado el
        /// registro reporta 3.400 objetos de vegetacion solo entre los que pasan el filtro. Repetirlo cada
        /// veinte segundos era un tiron periodico a cambio de casi nada: los matojos del rancho no
        /// aparecen ni desaparecen durante la partida.
        ///
        /// Lo peor que puede pasar con la lista vieja es que un arbusto nacido despues no se esconda. Eso
        /// no se nota; un tiron cada veinte segundos, si.
        /// </remarks>
        private static void EnsureCandidatos()
        {
            if (_construida) return;
            _construida = true;

            Candidatos.Clear();

            try
            {
                // FindObjectsOfTypeAll y no FindObjectsOfType: en Unity 6 el segundo se salta lo que está
                // desactivado, y buena parte de la vegetación lo está mientras la región duerme.
                var todos = Resources.FindObjectsOfTypeAll<Renderer>();
                if (todos == null) return;

                for (int i = 0; i < todos.Length; i++)
                {
                    var r = todos[i];
                    if (r == null) continue;

                    try
                    {
                        var go = r.gameObject;

                        // Los que viven en un prefab y no en la escena no están en el mundo: apagarlos no
                        // cambiaría nada visible y sí ensuciaría el asset.
                        if (go == null || !go.scene.IsValid() || string.IsNullOrEmpty(go.scene.name)) continue;

                        // Only vegetation attached to a placed builder model may be hidden.
                        // A vanilla mesh can share a foliage material with a post or stone fence.
                        bool ours=false;
                        for(var t=go.transform;t!=null;t=t.parent)
                            if(SceneBuilder.PlacedSceneRenderBudget.FindByRoot(t.gameObject)!=null){ours=true;break;}
                        if(!ours)continue;
                        var b = r.bounds;
                        if (b.size.x > MaxTamano || b.size.y > MaxTamano || b.size.z > MaxTamano) continue;

                        if (!PareceVegetacion(r, go)) continue;

                        Candidatos.Add(r);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GrassHider.EnsureCandidatos", ex); }

            ModEntry.LogInfo($"[Pasto] {Candidatos.Count} objeto(s) de vegetacion en la escena.");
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
            Candidatos.Clear();
            Apagados.Clear();
            _construida = false;
            _diag = 4;
        }
    }
}
