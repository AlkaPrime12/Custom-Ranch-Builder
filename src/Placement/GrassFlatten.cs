using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Hunde el pasto bajo una parcela, con el mismo sistema que usa el juego.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ QUE HUNDE EL PASTO, DE VERDAD ★
    /// </para>
    /// <para>
    /// El pasto del rancho no es un objeto: es una capa del shader del suelo
    /// (<c>Paintlight/Triplanar/BaseTopDetail TexOverlay TopOverlay</c>). No hay renderers que apagar ni
    /// <c>DynamicSDF</c> en escena.
    /// </para>
    /// <para>
    /// El diagnóstico bajo el jugador dio el nombre exacto: <c>PS Grass Pushdown</c>, con shader
    /// <c>EnvironmentInteraction/EnvInt_GrassPushdown_A</c>. Es un <b>sistema de partículas</b>: emite
    /// partículas que se escriben en el búfer de interacción con el entorno, y el shader del suelo lee ese
    /// búfer para aplastar el pasto. Por eso clonar el quad no servía — el quad
    /// (<c>EnvInt_BillboardQuad</c>) es otra cosa, la sombra de contacto, y encima es un billboard: sus
    /// bounds giran con la cámara, que es por qué al escalarlo salía <c>16.3 x 1.0</c> en vez de un
    /// cuadrado.
    /// </para>
    /// <para>
    /// <b>Cómo se hace acá.</b> Se clona el sistema de partículas del juego, se lo aparca en el centro de
    /// la parcela y se le agranda el tamaño de partícula hasta cubrir la huella. Emitiendo en bucle, la
    /// mancha de aplastado se mantiene mientras la parcela exista.
    /// </para>
    /// </remarks>
    internal static class GrassFlatten
    {
        /// <summary>Shader que delata al emisor de aplastado de pasto.</summary>
        private const string ShaderPushdown = "GrassPushdown";

        /// <summary>Cuánto se pasa la mancha del borde de la parcela.</summary>
        /// <remarks>
        /// La partícula se desvanece en sus bordes: una del tamaño exacto deja un anillo de pasto en pie
        /// justo en el perímetro, que es donde más se nota.
        /// </remarks>
        private const float Margen = 1.5f;

        private static readonly Dictionary<GameObject, GameObject> Puestos =
            new Dictionary<GameObject, GameObject>();

        private static GameObject _donante;
        private static bool _sinDonante;
        private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<ParticleSystemRenderer> candidates;
        private static GameObject fallback;
        private static int cursor;
        internal static bool Prepare()
        {
            if (_donante || _sinDonante) return true;
            FindDonante();
            return _donante || _sinDonante;
        }
        private static int _diag = 3;
        private static int _diagPuesto = 3;

        /// <summary>Pone (o reajusta) el emisor que aplasta el pasto bajo una parcela.</summary>
        internal static bool Apply(GameObject plotGo, Bounds huella)
        {
            if (plotGo == null) return false;

            // Recolocar en vez de duplicar: esto corre al colocar Y al recargar la partida, y dos
            // emisores encima no aplastan más — solo cuestan el doble.
            if (Puestos.TryGetValue(plotGo, out var previo) && previo != null)
            {
                Ajustar(previo, huella);
                return true;
            }

            var donante = _donante;
            if (donante == null) return false;

            GameObject clon;

            try
            {
                clon = UnityEngine.Object.Instantiate(donante);
                if (clon == null) return false;

                clon.name = "SCS_GrassPushdown";
                clon.transform.SetParent(plotGo.transform, true);
                clon.SetActive(true);
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("GrassFlatten.Instantiate", ex);
                return false;
            }

            Ajustar(clon, huella);
            Puestos[plotGo] = clon;

            return true;
        }

        /// <summary>Aparca el emisor sobre la parcela y le da el tamaño de la huella.</summary>
        private static void Ajustar(GameObject clon, Bounds huella)
        {
            try
            {
                var t = clon.transform;

                // Un poco por encima del suelo de la parcela. Por debajo, el propio suelo lo taparía.
                t.position = new Vector3(huella.center.x, huella.min.y + 0.15f, huella.center.z);
                t.rotation = Quaternion.identity;
                t.localScale = Vector3.one;

                // La partícula tiene que tapar la huella entera, y la huella es rectangular: se toma el
                // lado mayor, porque una partícula redonda que cubra el lado corto deja las puntas fuera.
                float lado = Mathf.Max(huella.size.x, huella.size.z) * Margen;

                var sistemas = clon.GetComponentsInChildren<ParticleSystem>(true);
                int tocados = 0;

                for (int i = 0; sistemas != null && i < sistemas.Length; i++)
                {
                    var ps = sistemas[i];
                    if (ps == null) continue;

                    try
                    {
                        var main = ps.main;

                        // En espacio del mundo: si simulara en local, mover la parcela arrastraría la
                        // mancha y quedaría un rastro en vez de una huella quieta.
                        main.simulationSpace = ParticleSystemSimulationSpace.World;
                        main.startSize = new ParticleSystem.MinMaxCurve(lado);
                        main.startLifetimeMultiplier = 6f;
                        // Velocidad cero: la particula se queda donde nace. Es lo que convierte un
                        // rastro (el original sigue al jugador) en una mancha quieta sobre la parcela.
                        // Tambien vuelve inofensiva la forma del emisor, que no se puede apagar bajo
                        // Il2Cpp: sin velocidad, disperse como disperse, no se va a ningun lado.
                        main.startSpeed = new ParticleSystem.MinMaxCurve(0f);
                        main.loop = true;
                        main.playOnAwake = true;

                        // Emisión constante y lenta: alcanza para que la mancha nunca se apague, sin
                        // amontonar cientos de partículas encima.
                        var em = ps.emission;
                        em.enabled = true;
                        em.rateOverTime = new ParticleSystem.MinMaxCurve(3f);
                        em.rateOverDistance = new ParticleSystem.MinMaxCurve(0f);

                        ps.Clear(true);
                        ps.Play(true);
                        tocados++;
                    }
                    catch { }
                }

                // Los renderers de un clon de algo apagado nacen apagados, y lo que no se dibuja no
                // escribe nada en el búfer de interacción — o sea, no aplasta nada.
                var rends = clon.GetComponentsInChildren<Renderer>(true);

                for (int k = 0; rends != null && k < rends.Length; k++)
                {
                    var rr = rends[k];
                    if (rr == null) continue;

                    try { rr.enabled = true; rr.gameObject.SetActive(true); }
                    catch { }
                }

                if (_diagPuesto > 0)
                {
                    _diagPuesto--;
                    ModEntry.LogInfo($"[Pasto] emisor puesto: huella {huella.size.x:0.0}x{huella.size.z:0.0}, particula {lado:0.0}, {tocados} sistema(s).");
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GrassFlatten.Ajustar", ex); }
        }

        /// <summary>Busca el emisor de aplastado del juego, para copiarlo.</summary>
        /// <remarks>
        /// Se identifica por el shader y no por el nombre del objeto: el nombre puede cambiar entre
        /// versiones del juego, el shader es lo que define qué escribe en el búfer.
        /// </remarks>
        private static GameObject FindDonante()
        {
            if (_donante != null) return _donante;
            if (_sinDonante) return null;

            try
            {
                if(candidates==null)
                {
                    candidates=Resources.FindObjectsOfTypeAll<ParticleSystemRenderer>();
                    cursor=0;
                    if(candidates!=null)return null;
                }
                if(candidates!=null)
                {
                    long deadline=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/5000;
                    int first=cursor;
                    int stop=Math.Min(first+48,candidates.Length);
                    while(cursor<stop)
                    {
                        if(cursor>first && cursor%4==0 && System.Diagnostics.Stopwatch.GetTimestamp()>=deadline)return null;
                        var r=candidates[cursor++];
                        if (r == null) continue;

                        string sh;
                        try { sh = r.sharedMaterial?.shader?.name ?? ""; }
                        catch { continue; }

                        if (sh.IndexOf(ShaderPushdown, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        GameObject go;
                        try { go = r.gameObject; }
                        catch { continue; }

                        if (go == null) continue;

                        bool enEscena;
                        try { enEscena = go.scene.IsValid() && !string.IsNullOrEmpty(go.scene.name); }
                        catch { enEscena = false; }

                        if (enEscena) { _donante = go; break; }

                        if(!fallback)fallback=go;
                    }

                    if(!_donante && cursor<candidates.Length)return null;
                    if(!_donante)_donante=fallback;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GrassFlatten.FindDonante", ex); }
            candidates=null;
            fallback=null;

            if (_donante == null)
            {
                _sinDonante = true;

                if (_diag > 0)
                {
                    _diag--;
                    ModEntry.LogInfo($"[Pasto] no hay ningun emisor con shader '{ShaderPushdown}' del que copiar.");
                }
            }
            else
            {
                ModEntry.LogInfo($"[Pasto] emisor donante: '{_donante.name}'.");
            }

            return _donante;
        }

        /// <summary>Quita el emisor de una parcela que se borra.</summary>
        internal static void RemoveFor(GameObject plotGo)
        {
            if (plotGo == null) return;
            if (!Puestos.TryGetValue(plotGo, out var clon)) return;

            try { if (clon != null) UnityEngine.Object.Destroy(clon); }
            catch { }

            Puestos.Remove(plotGo);
        }

        /// <summary>Suelta todo al cambiar de partida.</summary>
        internal static void Reset()
        {
            Puestos.Clear();
            _donante = fallback = null;
            candidates=null;
            cursor=0;
            _sinDonante = false;
            _diag = 3;
            _diagPuesto = 3;
        }
    }
}
