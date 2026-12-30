using System;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Collections.Generic;
using Il2CppDynamicSDF = Il2CppMonomiPark.SlimeRancher.VFX.DynamicSDF;
using Il2CppDynamicSDFBrush = Il2CppMonomiPark.SlimeRancher.VFX.DynamicSDFBrush;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>Al colocar un plot, aplasta el PASTO del suelo debajo, en la forma (huella) del plot — con el MISMO
    /// sistema que usan los gadgets del juego: el DynamicSDF. El shader del pasto lee ese "campo" (SDF) y aplasta el
    /// pasto donde hay esferas. Metemos esferas cubriendo la huella. Además quita la vegetación (objetos) que
    /// colocó el jugador debajo. Se re-aplica cada vez que el plot aparece (colocar + recargar).</summary>
    public static class PlotVegetationClear
    {
        /// <summary>
        /// Pide hundir el pasto bajo una parcela. Se reintenta hasta que la parcela tenga mallas.
        /// </summary>
        /// <remarks>
        /// <para>
        /// ★ POR QUE HACE FALTA REINTENTAR ★
        /// </para>
        /// <para>
        /// Esto se llama JUSTO DESPUES de crear la parcela, y en ese instante la parcela todavia no tiene
        /// renderers: el juego arma su modelo mas tarde. Sin mallas no hay huella que calcular, asi que
        /// TryGetBounds devolvia false y la funcion se rendia EN SILENCIO. Dos intentos de arreglo se
        /// fueron investigando el SDF cuando el problema era que nunca se llegaba a mirarlo.
        /// </para>
        /// <para>
        /// Ahora la parcela entra en una cola y se reintenta cada frame hasta que aparezcan sus mallas.
        /// Y si se agota el plazo, se dice — un camino que se rinde en silencio hace perder pasadas
        /// enteras persiguiendo el sintoma equivocado.
        /// </para>
        /// </remarks>
        public static void ClearUnder(GameObject plotGo)
        {
            if (plotGo == null) return;

            // Si ya tiene mallas, se resuelve en el acto y no entra a la cola.
            if (TryGetBounds(plotGo, out Bounds b)) { Apply(plotGo, b); return; }

            _pending[plotGo] = Time.time + WaitSeconds;

            if (_diag > 0)
            {
                _diag--;
                try { ModEntry.LogInfo($"[Pasto] '{plotGo.name}' todavia no tiene mallas; se reintenta hasta {WaitSeconds:0}s."); }
                catch { }
            }
        }

        /// <summary>Cuanto se espera a que la parcela arme su modelo.</summary>
        private const float WaitSeconds = 12f;

        private static readonly Dictionary<GameObject, float> _pending = new Dictionary<GameObject, float>();
        private static readonly List<GameObject> _done = new List<GameObject>();

        /// <summary>Reintenta las parcelas en cola. Lo llama el Update del mod.</summary>
        internal static void Tick()
        {
            if (_pending.Count == 0) return;

            _done.Clear();

            foreach (var kv in _pending)
            {
                var go = kv.Key;

                if (go == null) { _done.Add(go); continue; }

                if (TryGetBounds(go, out Bounds b))
                {
                    Apply(go, b);
                    _done.Add(go);
                    continue;
                }

                if (Time.time >= kv.Value)
                {
                    _done.Add(go);
                    try { ModEntry.LogInfo($"[Pasto] '{go.name}' nunca mostro mallas en {WaitSeconds:0}s; se abandona."); }
                    catch { }
                }
            }

            foreach (var go in _done) _pending.Remove(go);
        }

        private static void Apply(GameObject plotGo, Bounds b)
        {
            try
            {
                // ★ EL QUE DE VERDAD APLASTA EL PASTO ★
                // El pasto es una capa del shader del suelo, no objetos. Lo unico que lo hunde es el
                // quad de interaccion con el entorno — el mismo que llevan los arboles y los gadgets.
                GrassFlatten.Apply(plotGo, b);

                // Y por si ademas hay matojos sueltos que sí son objetos (arbustos, flores).
                GrassHider.HideUnder(plotGo, b);
                try { SceneBuilder.SceneBuilderManager.RemovePlacedVegetationInBox(b); } catch { }  // vegetación del jugador
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlotVegetationClear.Apply", ex); }
        }

        /// <summary>Vacia la cola al cambiar de partida.</summary>
        internal static void Reset()
        {
            _pending.Clear();
            _done.Clear();
            _diag = 6;
        }

        /// <summary>Aplana el pasto en la huella metiendo esferas en el/los DynamicSDF (lo mismo que hacen los gadgets).</summary>
        private static void FlattenGrassSDF(Bounds foot)
        {
            var sdfs = FindAllSDFs();

            if (sdfs == null || sdfs.Count == 0)
            {
                // ANTES este return era MUDO. El log de una partida real no tenia ni una linea [Pasto]
                // pese a haber colocado dos parcelas, y eso fue lo que delato que la busqueda devolvia
                // cero: el diagnostico estaba DESPUES del return. Un camino que se rinde tiene que
                // decirlo, si no se investiga el sintoma equivocado.
                if (_diag > 0)
                {
                    _diag--;
                    try { ModEntry.LogInfo("[Pasto] no se encontro ningun DynamicSDF en la escena."); } catch { }
                }
                return;
            }

            const float r = 1.6f;          // radio de cada esfera
            const float step = 1.6f;       // separación (≈ radio → buena cobertura)
            const int maxSpheres = 240;    // tope de seguridad
            float y = foot.center.y - foot.extents.y + 0.3f;   // a ras del piso
            float minX = foot.center.x - foot.extents.x, maxX = foot.center.x + foot.extents.x;
            float minZ = foot.center.z - foot.extents.z, maxZ = foot.center.z + foot.extents.z;

            int touched = 0;
            for (int si = 0; si < sdfs.Count; si++)
            {
                var sdf = sdfs[si]; if (sdf == null) continue;

                // El SDF cubre un ÁREA concreta (_bounds). Si la huella del plot cae fuera, meterle esferas no
                // hace absolutamente nada — por eso "no desaparecía el pasto". Solo usamos los que la contienen.
                try
                {
                    var bb = sdf._bounds;
                    if (bb.size.sqrMagnitude > 0.001f)
                    {
                        var flatFoot = new Bounds(new Vector3(foot.center.x, bb.center.y, foot.center.z),
                                                  new Vector3(foot.size.x, bb.size.y, foot.size.z));
                        if (!bb.Intersects(flatFoot)) continue;
                    }
                }
                catch { }

                int added = 0;
                for (float x = minX; x <= maxX + 0.01f && added < maxSpheres; x += step)
                    for (float z = minZ; z <= maxZ + 0.01f && added < maxSpheres; z += step)
                    {
                        var p = new Vector3(x, y, z);
                        // (a) Camino inmediato: la esfera de este frame.
                        try { sdf.AddSphere(p, r); } catch { }
                        // (b) Camino PERSISTENTE: `_boundingSpheresToInclude` es la lista con la que el SDF se
                        //     reconstruye. AddSphere solo dura un frame; sin esto el pasto volvía enseguida.
                        try { sdf._boundingSpheresToInclude.Add(new BoundingSphere(p, r)); } catch { }
                        added++;
                    }

                // Forzar el recálculo: si no, el campo no se regenera hasta que algo más lo pida.
                try { sdf.requiresUpdate = true; } catch { }
                try { sdf._updateAlways = true; } catch { }
                if (added > 0) touched++;
            }

            if (_diag > 0)
            {
                _diag--;
                try { ModEntry.LogInfo($"[Pasto] huella {foot.size.x:0.0}x{foot.size.z:0.0} → {touched}/{sdfs.Count} DynamicSDF alcanzados."); }
                catch { }
            }
        }

        /// <summary>
        /// Cuelga del plot un <c>DynamicSDFBrush</c>, que es lo que usan los gadgets del juego.
        /// </summary>
        /// <remarks>
        /// <para>
        /// ★ LO QUE FALTABA, ENCONTRADO VOLCANDO LA API ★
        /// </para>
        /// <para>
        /// El mod ya metia esferas en el SDF y forzaba el recalculo, y aun asi el pasto volvia. El volcado
        /// mostro por que: los gadgets NO inyectan esferas. Llevan un componente
        /// <c>DynamicSDFBrush</c> con una lista de transforms que marcan su huella, y ese componente
        /// tiene su propio <c>Update()</c> que la vuelve a pintar.
        /// </para>
        /// <para>
        /// Esa es toda la diferencia. Una inyeccion a mano es de una sola vez: en cuanto el SDF se
        /// reconstruye — al recargar la zona, al recrearse su render texture — la huella del mod
        /// desaparece y el pasto vuelve. El pincel se re-aplica solo, para siempre, sin que nadie tenga
        /// que acordarse.
        /// </para>
        /// <para>
        /// Las esferas se siguen inyectando ademas del pincel: son el efecto INMEDIATO, para que el pasto
        /// se hunda en el mismo frame en que se coloca en vez de esperar al siguiente Update del pincel.
        /// </para>
        /// </remarks>
        private static void AttachBrush(GameObject plotGo, Bounds foot)
        {
            if (plotGo == null) return;

            try
            {
                // Si ya tiene pincel (plot recolocado, recarga) no se duplica.
                if (plotGo.GetComponentInChildren<Il2CppDynamicSDFBrush>(true) != null) return;

                // El SDF que cubre esta huella. Sin uno que la contenga, el pincel no tiene donde pintar.
                Il2CppDynamicSDF destino = null;
                var sdfs = FindAllSDFs();
                if (sdfs.Count == 0) return;

                for (int i = 0; i < sdfs.Count; i++)
                {
                    var sdf = sdfs[i];
                    if (sdf == null) continue;

                    try
                    {
                        var bb = sdf._bounds;
                        if (bb.size.sqrMagnitude <= 0.001f) continue;

                        var flat = new Bounds(new Vector3(foot.center.x, bb.center.y, foot.center.z),
                                              new Vector3(foot.size.x, bb.size.y, foot.size.z));
                        if (!bb.Intersects(flat)) continue;
                    }
                    catch { continue; }

                    destino = sdf;
                    break;
                }

                if (destino == null) return;

                // Un objeto propio para el pincel y sus marcas, colgado del plot: al borrar el plot se va
                // con el, y el pasto vuelve solo. Es el comportamiento correcto.
                var brushGo = new GameObject("SCS_SDFBrush");
                brushGo.transform.SetParent(plotGo.transform, false);

                // Marcas repartidas por la huella. Cada transform es un punto que el pincel pinta; su
                // escala define el tamano, igual que el radio de las esferas.
                const float step = 1.6f;
                const float radius = 1.6f;

                var marcas = new List<Transform>();
                float y = foot.center.y - foot.extents.y + 0.3f;

                for (float x = foot.center.x - foot.extents.x; x <= foot.center.x + foot.extents.x + 0.01f; x += step)
                {
                    for (float z = foot.center.z - foot.extents.z; z <= foot.center.z + foot.extents.z + 0.01f; z += step)
                    {
                        if (marcas.Count >= 240) break;   // mismo tope que las esferas

                        var m = new GameObject("mark");
                        m.transform.SetParent(brushGo.transform, false);
                        m.transform.position = new Vector3(x, y, z);
                        m.transform.localScale = Vector3.one * radius;
                        marcas.Add(m.transform);
                    }
                }

                if (marcas.Count == 0) { UnityEngine.Object.Destroy(brushGo); return; }

                var brush = brushGo.AddComponent<Il2CppDynamicSDFBrush>();
                brush._dynamicSDF = destino;
                brush._transforms = new Il2CppReferenceArray<Transform>(marcas.ToArray());
                brush._isEraser = false;   // se AGREGA a la huella, igual que AddSphere

                if (_diag > 0)
                {
                    try { ModEntry.LogInfo($"[Pasto] pincel SDF colgado del plot con {marcas.Count} marcas."); }
                    catch { }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlotVegetationClear.AttachBrush", ex); }
        }

        /// <summary>
        /// Todos los <c>DynamicSDF</c> de la escena, INCLUIDOS los que cuelgan de objetos inactivos.
        /// </summary>
        /// <remarks>
        /// <para>
        /// ★ POR QUE NO ALCANZA CON FindObjectsOfType ★
        /// </para>
        /// <para>
        /// En Unity 6, <c>FindObjectsOfType</c> devuelve SOLO objetos activos. Los SDF del pasto cuelgan
        /// de raices de zona que el juego mantiene desactivadas mientras streamea, asi que la busqueda
        /// devolvia cero y la funcion se rendia en silencio -- por eso el pasto nunca se hundia y en el
        /// log no habia ni una linea.
        /// </para>
        /// <para>
        /// <c>Resources.FindObjectsOfTypeAll</c> los encuentra igual. A cambio devuelve tambien assets y
        /// prefabs que no estan en ninguna escena, y esos hay que descartarlos: escribirles esferas no
        /// hace nada y peor, ensucia datos que el juego reutiliza.
        /// </para>
        /// </remarks>
        private static List<Il2CppDynamicSDF> FindAllSDFs()
        {
            var res = new List<Il2CppDynamicSDF>();

            try
            {
                var todos = Resources.FindObjectsOfTypeAll<Il2CppDynamicSDF>();
                if (todos == null) return res;

                for (int i = 0; i < todos.Length; i++)
                {
                    var sdf = todos[i];
                    if (sdf == null) continue;

                    try
                    {
                        var go = sdf.gameObject;
                        if (go == null) continue;

                        // Solo lo que vive en una escena cargada. Un prefab tiene scene.name vacio.
                        if (!go.scene.IsValid() || string.IsNullOrEmpty(go.scene.name)) continue;
                    }
                    catch { continue; }

                    res.Add(sdf);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("PlotVegetationClear.FindAllSDFs", ex); }

            return res;
        }

        private static int _diag = 6;

        private static bool TryGetBounds(GameObject go, out Bounds b)
        {
            b = default; bool has = false;
            try
            {
                var rends = go.GetComponentsInChildren<Renderer>(true);
                if (rends != null)
                    for (int i = 0; i < rends.Length; i++)
                    {
                        var r = rends[i]; if (r == null) continue;
                        if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                    }
            }
            catch { }
            return has;
        }
    }
}
