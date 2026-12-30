using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Residencia compartida: un recurso (malla/textura/handle Addressable) se mantiene vivo mientras
    /// haya consumidores. No fija zonas enteras; no clona por instancia.
    /// </summary>
    internal static class SharedAssetResidency
    {
        private static readonly Dictionary<int, int> _meshRefs = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> _texRefs = new Dictionary<int, int>();
        private static readonly Dictionary<string, int> _keyRefs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, object> _handles = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public static void RetainMesh(Mesh m)
        {
            if (m == null) return;
            try
            {
                int id = m.GetInstanceID();
                _meshRefs.TryGetValue(id, out int n);
                _meshRefs[id] = n + 1;
                try { m.hideFlags |= HideFlags.DontUnloadUnusedAsset; } catch { }
            }
            catch { }
        }

        public static void ReleaseMesh(Mesh m)
        {
            if (m == null) return;
            try
            {
                int id = m.GetInstanceID();
                if (!_meshRefs.TryGetValue(id, out int n)) return;
                n--;
                if (n <= 0) _meshRefs.Remove(id);
                else _meshRefs[id] = n;
            }
            catch { }
        }

        public static void RetainTexture(Texture t)
        {
            if (t == null) return;
            try
            {
                int id = t.GetInstanceID();
                _texRefs.TryGetValue(id, out int n);
                _texRefs[id] = n + 1;
                try { t.hideFlags |= HideFlags.DontUnloadUnusedAsset; } catch { }
            }
            catch { }
        }

        public static void ReleaseTexture(Texture t)
        {
            if (t == null) return;
            try
            {
                int id = t.GetInstanceID();
                if (!_texRefs.TryGetValue(id, out int n)) return;
                n--;
                if (n <= 0) _texRefs.Remove(id);
                else _texRefs[id] = n;
            }
            catch { }
        }

        /// <summary>Retiene un handle Addressable por clave conocida. Nunca enumera Keys/AllLocations.</summary>
        public static void RetainAddressableKey(string key, object handle)
        {
            if (string.IsNullOrEmpty(key)) return;
            _keyRefs.TryGetValue(key, out int n);
            _keyRefs[key] = n + 1;
            if (handle != null) _handles[key] = handle;
        }

        public static void ReleaseAddressableKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!_keyRefs.TryGetValue(key, out int n)) return;
            n--;
            if (n > 0) { _keyRefs[key] = n; return; }
            _keyRefs.Remove(key);
            if (_handles.TryGetValue(key, out var h))
            {
                _handles.Remove(key);
                try { AddressablesSafe.Release(h); } catch { }
            }
        }

        public static string Resumen() =>
            $"residencia: {_meshRefs.Count} mallas, {_texRefs.Count} tex, {_keyRefs.Count} addr keys";

        public static void Clear()
        {
            foreach (var kv in _handles)
            {
                try { AddressablesSafe.Release(kv.Value); } catch { }
            }
            _meshRefs.Clear();
            _texRefs.Clear();
            _keyRefs.Clear();
            _handles.Clear();
        }
    }
}
