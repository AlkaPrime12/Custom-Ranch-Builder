using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Adopta mallas/materiales/texturas de lo colocado por identidad de ORIGEN (no por instancia).
    /// Una copia compartida sostiene mil clones del mismo prop; kill-switch vuelve al comportamiento 2.0.3.
    /// </summary>
    internal static class OwnedAssetCache
    {
        private const string Key = "scs_owned_assets";
        private static int _on = -1;

        public static bool Enabled
        {
            get { if (_on < 0) { try { _on = PlayerPrefs.GetInt(Key, 1); } catch { _on = 1; } } return _on != 0; }
            set { _on = value ? 1 : 0; try { PlayerPrefs.SetInt(Key, _on); PlayerPrefs.Save(); } catch { } }
        }

        private const int MaxTexturas = 512;

        private static readonly Dictionary<int, Mesh> _mallas = new Dictionary<int, Mesh>();
        private static readonly Dictionary<int, Material> _materiales = new Dictionary<int, Material>();
        private static readonly Dictionary<int, Texture> _texturas = new Dictionary<int, Texture>();
        private static readonly HashSet<int> _imposibles = new HashSet<int>();

        private static int _mallasNoLegibles;
        private static int _texturasFallidas;
        private static bool _techoAvisado;

        public static int MallasPropias => _mallas.Count;
        public static int MaterialesPropios => _materiales.Count;
        public static int TexturasPropias => _texturas.Count;

        public static string Resumen()
        {
            if (!Enabled) return "assets propios: APAGADO";
            return $"assets propios: {_mallas.Count} mallas, {_materiales.Count} materiales, {_texturas.Count} texturas " +
                   $"(sin copiar: {_mallasNoLegibles} mallas no legibles, {_texturasFallidas} texturas)";
        }

        public static void Adoptar(GameObject clon)
        {
            if (clon == null || !Enabled) return;

            try
            {
                var filtros = clon.GetComponentsInChildren<MeshFilter>(true);
                if (filtros != null)
                {
                    for (int i = 0; i < filtros.Length; i++)
                    {
                        var mf = filtros[i]; if (mf == null) continue;
                        try
                        {
                            var m = mf.sharedMesh;
                            if (m != null) mf.sharedMesh = MallaPropia(m);
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("OwnedAssetCache.Mallas", ex); }

            try
            {
                foreach (var collider in clon.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (collider == null) continue;
                    var source = collider.sharedMesh;
                    if (source == null) continue;
                    var owned = MallaPropia(source);
                    if (owned != null && owned != source) collider.sharedMesh = owned;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("OwnedAssetCache.Colision", ex); }

            try
            {
                var rends = clon.GetComponentsInChildren<Renderer>(true);
                if (rends != null)
                {
                    for (int i = 0; i < rends.Length; i++)
                    {
                        var r = rends[i]; if (r == null) continue;
                        try { AdoptarMateriales(r); } catch { }
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("OwnedAssetCache.Materiales", ex); }
        }

        private static void AdoptarMateriales(Renderer r)
        {
            var mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) return;

            bool cambio = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                var propio = MaterialPropio(m);
                if (!ReferenceEquals(propio, m)) { mats[i] = propio; cambio = true; }
            }
            if (cambio) r.sharedMaterials = mats;
        }

        private static Mesh MallaPropia(Mesh origen)
        {
            int id;
            try { id = origen.GetInstanceID(); } catch { return origen; }

            if (_mallas.TryGetValue(id, out var ya) && ya != null) return ya;
            if (_imposibles.Contains(id)) return origen;

            bool legible = false;
            try { legible = origen.isReadable; } catch { }
            if (!legible)
            {
                _imposibles.Add(id);
                _mallasNoLegibles++;
                SharedAssetResidency.RetainMesh(origen);
                return origen;
            }

            try
            {
                var copia = UnityEngine.Object.Instantiate(origen);
                if (copia == null || copia.vertexCount == 0)
                {
                    try { if (copia != null) UnityEngine.Object.Destroy(copia); } catch { }
                    _imposibles.Add(id); _mallasNoLegibles++;
                    SharedAssetResidency.RetainMesh(origen);
                    return origen;
                }
                copia.hideFlags = HideFlags.HideAndDontSave;
                _mallas[id] = copia;
                return copia;
            }
            catch { _imposibles.Add(id); _mallasNoLegibles++; return origen; }
        }

        private static Material MaterialPropio(Material origen)
        {
            int id;
            try { id = origen.GetInstanceID(); } catch { return origen; }

            if (_materiales.TryGetValue(id, out var ya) && ya != null) return ya;

            try
            {
                var copia = new Material(origen);
                if (copia == null) return origen;
                copia.hideFlags = HideFlags.HideAndDontSave;
                AdoptarTexturasDe(copia);
                _materiales[id] = copia;
                return copia;
            }
            catch { return origen; }
        }

        private static void AdoptarTexturasDe(Material mat)
        {
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> ids = null;
            try { ids = mat.GetTexturePropertyNameIDs(); } catch { }
            if (ids == null) return;

            for (int i = 0; i < ids.Length; i++)
            {
                try
                {
                    int prop = ids[i];
                    var t = mat.GetTexture(prop);
                    if (t == null) continue;
                    var propia = TexturaPropia(t, EsMapaDeDatos(mat, prop));
                    if (propia != null && !ReferenceEquals(propia, t)) mat.SetTexture(prop, propia);
                }
                catch { }
            }
        }

        private static bool EsMapaDeDatos(Material mat, int prop)
        {
            try
            {
                var sh = mat.shader;
                if (sh == null) return false;
                int n = sh.GetPropertyCount();
                for (int i = 0; i < n; i++)
                {
                    string nombre = sh.GetPropertyName(i);
                    if (string.IsNullOrEmpty(nombre)) continue;
                    if (UnityEngine.Shader.PropertyToID(nombre) != prop) continue;

                    string x = nombre.ToLowerInvariant();
                    return x.Contains("normal") || x.Contains("bump") || x.Contains("nrm")
                        || x.Contains("mask") || x.Contains("metallic") || x.Contains("specular")
                        || x.Contains("smooth") || x.Contains("occlusion") || x.Contains("_ao");
                }
            }
            catch { }
            return false;
        }

        private static Texture TexturaPropia(Texture origen, bool lineal)
        {
            int id;
            try { id = origen.GetInstanceID(); } catch { return origen; }

            if (_texturas.TryGetValue(id, out var ya) && ya != null) return ya;
            if (_imposibles.Contains(id)) return origen;

            if (_texturas.Count >= MaxTexturas)
            {
                if (!_techoAvisado)
                {
                    _techoAvisado = true;
                    try
                    {
                        ModEntry.LogInfo($"[Propios] techo de {MaxTexturas} texturas propias alcanzado. Las que " +
                                         "sigan se comparten con el juego (residencia compartida).");
                    }
                    catch { }
                }
                SharedAssetResidency.RetainTexture(origen);
                return origen;
            }

            try
            {
                // allowUniform: las máscaras legítimas pueden ser planas; HasVariation estricto las descartaba.
                var copia = SceneModelStore.CaptureTextureBlit(origen, lineal, allowUniform: true);
                if (copia == null)
                {
                    _imposibles.Add(id); _texturasFallidas++;
                    SharedAssetResidency.RetainTexture(origen);
                    return origen;
                }
                copia.hideFlags = HideFlags.HideAndDontSave;
                _texturas[id] = copia;
                return copia;
            }
            catch { _imposibles.Add(id); _texturasFallidas++; return origen; }
        }

        public static void Limpiar()
        {
            foreach (var kv in _mallas) { try { if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value); } catch { } }
            foreach (var kv in _materiales) { try { if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value); } catch { } }
            foreach (var kv in _texturas) { try { if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value); } catch { } }
            _mallas.Clear(); _materiales.Clear(); _texturas.Clear(); _imposibles.Clear();
            _mallasNoLegibles = 0; _texturasFallidas = 0; _techoAvisado = false;
            SharedAssetResidency.Clear();
        }
    }
}
