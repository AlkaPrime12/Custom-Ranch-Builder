using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Addressables SOLO con clave conocida. Nunca Keys / AllLocations / probe.
    /// Sin espera activa: el handle queda pendiente y se completa en Tick().
    /// </summary>
    internal static class AddressablesSafe
    {
        public sealed class PendingLoad
        {
            public string Key;
            public object Handle;
            public Action<GameObject> OnOk;
            public Action OnFail;
            public float Deadline;
        }

        private static readonly Queue<PendingLoad> _pending = new Queue<PendingLoad>();
        private static readonly Dictionary<string, PendingLoad> _inFlight =
            new Dictionary<string, PendingLoad>(StringComparer.OrdinalIgnoreCase);

        private static Type _addrType;
        private static MethodInfo _loadAssetAsync;
        private static MethodInfo _loadLocationsAsync;
        private static MethodInfo _release;
        private static MethodInfo _releaseInstance;

        public static bool ProbeEnabled => false;

        private static bool EnsureType()
        {
            if (_addrType != null) return true;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        var t = asm.GetType("UnityEngine.AddressableAssets.Addressables", false)
                             ?? asm.GetType("Il2CppUnityEngine.AddressableAssets.Addressables", false);
                        if (t == null) continue;
                        _addrType = t;
                        break;
                    }
                    catch { }
                }
            }
            catch { }
            return _addrType != null;
        }

        /// <summary>Resuelve ubicaciones para UNA clave. Null si falla.</summary>
        public static object LoadResourceLocationsAsync(string key)
        {
            if (string.IsNullOrEmpty(key) || !EnsureType()) return null;
            try
            {
                if (_loadLocationsAsync == null)
                {
                    foreach (var m in _addrType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name != "LoadResourceLocationsAsync") continue;
                        if (m.GetParameters().Length >= 1) { _loadLocationsAsync = m; break; }
                    }
                }
                return _loadLocationsAsync?.Invoke(null, new object[] { key });
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("AddressablesSafe.Locations:" + key, ex); return null; }
        }

        /// <summary>Encola carga async de GameObject. Completa en Tick (sin busy-wait).</summary>
        public static bool RequestPrefab(string key, Action<GameObject> onOk, Action onFail = null)
        {
            if (string.IsNullOrEmpty(key) || onOk == null) { onFail?.Invoke(); return false; }
            if (_inFlight.ContainsKey(key)) return true; // ya en curso
            if (!EnsureType()) { onFail?.Invoke(); return false; }

            try
            {
                if (_loadAssetAsync == null)
                {
                    foreach (var m in _addrType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name != "LoadAssetAsync" || !m.IsGenericMethodDefinition) continue;
                        if (m.GetParameters().Length == 1) { _loadAssetAsync = m; break; }
                    }
                }
                if (_loadAssetAsync == null) { onFail?.Invoke(); return false; }

                var g = _loadAssetAsync.MakeGenericMethod(typeof(GameObject));
                var handle = g.Invoke(null, new object[] { key });
                if (handle == null) { onFail?.Invoke(); return false; }

                var p = new PendingLoad
                {
                    Key = key,
                    Handle = handle,
                    OnOk = onOk,
                    OnFail = onFail,
                    Deadline = Time.realtimeSinceStartup + 12f,
                };
                _inFlight[key] = p;
                _pending.Enqueue(p);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("AddressablesSafe.Request:" + key, ex);
                onFail?.Invoke();
                return false;
            }
        }

        public static void Tick()
        {
            int n = _pending.Count;
            if (n <= 0) return;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < n; i++)
            {
                if (_pending.Count == 0) break;
                var p = _pending.Dequeue();
                if (p == null || p.Handle == null)
                {
                    Fail(p);
                    continue;
                }

                bool done = false;
                bool ok = false;
                GameObject result = null;
                try
                {
                    var t = p.Handle.GetType();
                    var isDone = t.GetProperty("IsDone");
                    var status = t.GetProperty("Status");
                    var resProp = t.GetProperty("Result");
                    done = isDone == null || (bool)isDone.GetValue(p.Handle);
                    if (done)
                    {
                        object st = status?.GetValue(p.Handle);
                        ok = st != null && st.ToString().IndexOf("Succeeded", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (ok) result = resProp?.GetValue(p.Handle) as GameObject;
                    }
                }
                catch { done = true; ok = false; }

                if (!done)
                {
                    if (now > p.Deadline) { Release(p.Handle); Fail(p); }
                    else _pending.Enqueue(p);
                    continue;
                }

                _inFlight.Remove(p.Key);
                if (ok && result != null)
                {
                    try
                    {
                        SharedAssetResidency.RetainAddressableKey(p.Key, p.Handle);
                        p.OnOk?.Invoke(result);
                    }
                    catch
                    {
                        Release(p.Handle);
                        p.OnFail?.Invoke();
                    }
                }
                else
                {
                    Release(p.Handle);
                    Fail(p);
                }
            }
        }

        private static void Fail(PendingLoad p)
        {
            if (p == null) return;
            try { _inFlight.Remove(p.Key); } catch { }
            try { p.OnFail?.Invoke(); } catch { }
        }

        public static void Release(object handle)
        {
            if (handle == null || !EnsureType()) return;
            try
            {
                if (_release == null)
                    _release = _addrType.GetMethod("Release", BindingFlags.Public | BindingFlags.Static);
                _release?.Invoke(null, new object[] { handle });
            }
            catch { }
        }

        public static void ReleaseInstance(GameObject instance)
        {
            if (instance == null || !EnsureType()) return;
            try
            {
                if (_releaseInstance == null)
                    _releaseInstance = _addrType.GetMethod("ReleaseInstance", BindingFlags.Public | BindingFlags.Static);
                _releaseInstance?.Invoke(null, new object[] { instance });
            }
            catch
            {
                try { UnityEngine.Object.Destroy(instance); } catch { }
            }
        }
    }
}
