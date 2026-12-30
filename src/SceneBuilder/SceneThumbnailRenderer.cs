using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>
    /// Miniaturas bajo demanda. La GUI solo consulta memoria y registra qué tarjetas siguen visibles.
    /// El acceso al disco y el render se reparten fuera de OnGUI.
    /// Carpeta: Documentos/SlimeRancher2/SlimeCorralSpawn/scenebuilder_thumbs/
    /// </summary>
    public static class SceneThumbnailRenderer
    {
        private const int Size = 110;
        private const int CaptureSize = 220; // supersample → downscale a Size
        // Layer Default: la 31 suele quedar fuera de Opaque Layer Mask de HDRP → silueta gris.
        // Escenario a y=6000 + farClip corto evita ver el rancho.
        private const int ThumbLayer = 0;
        private static readonly Vector3 Stage = new Vector3(0f, 6000f, 0f);

        private const int ThumbCacheVersion = 15;
        private static readonly Color CaptureBackground = new Color(0.10f, 0.12f, 0.15f, 1f);

        // Capa solo para el Volume de thumbs (≠ Default): evita heredar Volumes del rancho (UUM-77211).
        private const int ThumbVolumeLayer = 30;
        private const float ThumbFixedEv = 11f;
        private const int MaxPending = 96;
        private const int MaxCached = 256;
        private const float RequestLifetime = 0.8f;
        private const float RenderInterval = 0.14f;
        private const float RetryInterval = 0.75f;
        private const float FailureCooldown = 12f;
        private static float _nextRender;
        private static int _thumbFrame=-1, _generation;
        private static Task _write;

        private static string Dir => Path.Combine(SceneModelStore.Cache.Thumbnails, "v" + ThumbCacheVersion);

        private sealed class Request
        {
            public readonly string Key;
            public readonly SceneModelInfo Model;
            public readonly Func<GameObject> CustomSpawn;
            public float LastSeen, FirstSeen;
            public float RetryAt;
            public int Attempts;
            public bool DiskChecked;
            public Task<byte[]> Reading;

            public Request(string key, SceneModelInfo model, Func<GameObject> customSpawn, float now)
            {
                Key = key;
                Model = model;
                CustomSpawn = customSpawn;
                FirstSeen = LastSeen = now;
            }
        }

        private static readonly LinkedList<string> _recency = new LinkedList<string>();
        private static readonly Dictionary<string, (Texture2D Texture, LinkedListNode<string> Node)> _cache
            = new Dictionary<string, (Texture2D, LinkedListNode<string>)>();
        private static readonly Dictionary<string, float> _failedUntil = new Dictionary<string, float>();
        private static readonly List<Request> _requests = new List<Request>(MaxPending);
        private static readonly Dictionary<string, Request> _requested = new Dictionary<string, Request>();

        private static Camera _cam;
        private static Light _light;
        private static Light _fill;
        private static UnityEngine.Rendering.HighDefinition.HDAdditionalLightData _lightHD;
        private static UnityEngine.Rendering.HighDefinition.HDAdditionalLightData _fillHD;
        private static GameObject _rig;
        private static Volume _thumbVolume;
        private static VolumeProfile _thumbProfile;
        private static bool _thumbVolumeOk;
        private static Texture2D _hdrScratch;
        private const float SceneLux = 1250f;
        private const float PlotLux = 1350f;
        // Todas las light layers HDRP (UUM-14060: máscara rara = preview sin luz).
        private const int ThumbLightMask = -1;
        private static readonly List<Light> _worldDir = new List<Light>();
        private static readonly List<Light> _mutedLights = new List<Light>();
        private static float _nextLightScan;

        private static string KeyOf(SceneModelInfo m) => m.Zone + "/" + m.Key;
        private static string SafeFile(string key) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".sct";

        /// <summary>Devuelve la miniatura disponible o registra una tarjeta visible para el siguiente Tick.</summary>
        internal static bool Unavailable(SceneModelInfo m) =>
            m!=null && _failedUntil.TryGetValue(KeyOf(m),out float until) && Time.realtimeSinceStartup<until;

        internal static Texture2D Favorite(SceneModelInfo m)
        {
            var preset=SceneFavorites.Preset(m);
            if(preset==null)return Get(m);
            string key=KeyOf(m)+"/style/"+System.Text.Json.JsonSerializer.Serialize(preset);
            return GetOrRequest(key,null,()=>{
                var clone=SceneModelLibrary.Spawn(m,Stage,Quaternion.identity,1f,park:false);
                if(clone==null)return null;
                if(SceneFinish.Preview(clone,preset))return clone;
                UnityEngine.Object.Destroy(clone);
                return null;
            });
        }

        public static Texture2D Get(SceneModelInfo m)
        {
            return m != null ? GetOrRequest(KeyOf(m), m, null) : null;
        }

        internal static void Draw(Rect rect, Texture2D texture)
        {
            Color previous = GUI.color;
            try
            {
                GUI.color = Color.white;
                GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit);
            }
            finally { GUI.color = previous; }
        }

        /// <summary>Miniatura de un prefab del juego (plots, etc.). Misma cámara/capa que los modelos de escena.</summary>
        public static Texture2D GetCustom(string key, Func<GameObject> spawn)
        {
            if (string.IsNullOrEmpty(key) || spawn == null) return null;
            return GetOrRequest(key, null, spawn);
        }

        private static Texture2D GetOrRequest(string key, SceneModelInfo model, Func<GameObject> customSpawn)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                _recency.Remove(cached.Node);
                _recency.AddLast(cached.Node);
                return cached.Texture;
            }
            float now = Time.realtimeSinceStartup;
            if (_failedUntil.TryGetValue(key, out float until))
            {
                if (now < until) return null;
                _failedUntil.Remove(key);
            }
            if (_requested.TryGetValue(key, out var existing)) existing.LastSeen = now;
            else if (_requests.Count < MaxPending)
            {
                var request = new Request(key, model, customSpawn, now);
                _requests.Add(request);
                _requested.Add(key, request);
            }
            return null;
        }

        /// <summary>Un acceso a disco o un render espaciado. Se descartan las tarjetas de otras pestañas.</summary>
        public static void Tick()
        {
            if (_requests.Count == 0 || NativeSceneLoader.HeavyFrame) return;
            if(_thumbFrame==Time.frameCount)return;
            _thumbFrame=Time.frameCount;
            float now = Time.realtimeSinceStartup;
            for (int i = _requests.Count - 1; i >= 0; i--)
            {
                var request = _requests[i];
                if (now - request.LastSeen > RequestLifetime) Remove(request);
            }

            // Unity owns textures. Only file reads and decompression go to the pool.
            int reading=0;
            for(int i=_requests.Count-1;i>=0;i--){
                var card=_requests[i];
                if(card.Reading==null)continue;
                if(!card.Reading.IsCompleted){reading++;continue;}
                var job=card.Reading;
                card.Reading=null;
                card.DiskChecked=true;
                if(job.IsFaulted){ModEntry.LogErrorOnce("Thumb.Read",job.Exception);continue;}
                if(job.IsCanceled || job.Result==null)continue;
                if(now-card.LastSeen>.25f){Remove(card);continue;}
                var tex=UploadThumbnail(job.Result,Side(card.Key));
                if(tex==null)continue;
                Cache(card.Key,tex);
                Remove(card);
                return;
            }
            for(int i=0;i<_requests.Count && reading<3;i++){
                var card=_requests[i];
                if(card.DiskChecked || card.Reading!=null || now-card.LastSeen>.12f)continue;
                string path=Path.Combine(Dir,SafeFile(card.Key));
                int size=Side(card.Key);
                card.Reading=Task.Run(()=>ReadThumbnail(path,size));
                reading++;
            }
            if(reading>0)return;

            // Let the player scroll past cards without loading their source scenes.
            // Request the remaining visible cards together so one scene serves a whole page.
            if (now < _nextRender || (SceneBuilderTool.HasGhost && InputHelper.GetMouseButton(0))) return;
            if (!CustomSlimes.RanchScreen.Browsing && (SceneBuilderManager.PrioritizingFloors || NativeSceneLoader.Streaming)) return;
            foreach (var card in _requests)
            {
                if (card.Model == null || now - card.FirstSeen < .22f || now - card.LastSeen > .12f || now < card.RetryAt) continue;
                if (NativeSceneLoader.Index?.Find(card.Model.Zone,card.Model.Key) is { Prefab:true } prefab)
                {
                    if(NativeSceneLoader.Prefab(prefab,card.Model.Key)==null && now-card.FirstSeen<8f)card.RetryAt=now+.2f;
                    continue;
                }
                if (NativeSceneLoader.TrySource(card.Model.Zone, card.Model.Key, null, out var native, preview: true) && native == null)
                    card.RetryAt = now + .2f;
            }
            for (int i = 0; i < _requests.Count; i++)
            {
                var request = _requests[i];
                if (now < request.RetryAt || now - request.FirstSeen < .22f || now - request.LastSeen > .12f) continue;
                _nextRender = now + (Time.unscaledDeltaTime > 0.034f ? RenderInterval * 2f : RenderInterval);
                try
                {
                    if (Render(request)) Remove(request);
                    else if (++request.Attempts >= 6)
                    {
                        _failedUntil[request.Key] = now + FailureCooldown;
                        Remove(request);
                    }
                    else request.RetryAt = now + RetryInterval;
                }
                catch (Exception ex)
                {
                    _failedUntil[request.Key] = now + FailureCooldown;
                    Remove(request);
                    ModEntry.LogErrorOnce("Thumb.Render:" + request.Key, ex);
                }
                return;
            }
        }

        private static void Remove(Request request)
        {
            _requests.Remove(request);
            _requested.Remove(request.Key);
        }

        private static void Cache(string key, Texture2D texture)
        {
            if (_cache.Count >= MaxCached) Evict(_recency.First.Value);
            _cache.Add(key, (texture, _recency.AddLast(key)));
        }

        private static void Evict(string key)
        {
            if (!_cache.TryGetValue(key, out var cached)) return;
            _cache.Remove(key);
            _recency.Remove(cached.Node);
            if (cached.Texture != null) UnityEngine.Object.Destroy(cached.Texture);
        }

        public static bool HasWork => _requests.Count > 0;

        // ─────────────────────────── render ───────────────────────────
        private static bool Render(Request request)
        {
            EnsureRig();
            var clone = request.CustomSpawn != null
                ? request.CustomSpawn()
                : SceneModelLibrary.Spawn(request.Model, Stage, Quaternion.identity, 1f, park: false);
            if (clone == null) return false;
            try
            {
                clone.transform.SetParent(_rig.transform, true);
                clone.transform.position = Stage;
                clone.transform.rotation = Quaternion.identity;
                SceneModelLibrary.StripClone(clone, true);
                return Photograph(clone, request.Key);
            }
            finally
            {
                try { clone.SetActive(false); }
                finally { UnityEngine.Object.Destroy(clone); }
            }
        }

        private static bool Photograph(GameObject clone, string key)
        {
            IsolateClone(clone);
            MuteParticles(clone);
            try { clone.SetActive(true); } catch { }

            bool plotShot = Side(key)!=Size;
            if (plotShot) clone.transform.rotation = Quaternion.Euler(0f, 32f, 0f);
            if (!TryPreviewBounds(clone, out Bounds bounds))
                bounds = new Bounds(Stage, Vector3.one);

            var ext = bounds.extents;
            bool flat = !plotShot && ext.y < 0.22f * Mathf.Max(ext.x, ext.z);
            _cam.orthographic = true;
            _cam.transform.rotation = flat
                ? Quaternion.LookRotation(new Vector3(-0.32f, -1f, -0.42f), Vector3.up)
                : Quaternion.LookRotation(new Vector3(plotShot ? -1.58f : -0.65f, plotShot ? -0.84f : -0.40f, -1f), Vector3.up);
            FrameCameraToBounds(_cam, bounds, padding: 0.13f);
            FrameThumbLight(bounds.center, plotShot);
            _cam.nearClipPlane = 0.05f;
            float dist = Vector3.Distance(_cam.transform.position, bounds.center);
            float needFar = dist + bounds.extents.magnitude * 2.4f + 8f;
            _cam.farClipPlane = Mathf.Max(12f, needFar);

            var previous = RenderTexture.active;
            // RGB111110Float es el formato que HDRP suele aceptar en RT de preview; fallback DefaultHDR.
            var hi = AllocThumbRt(plotShot?768:CaptureSize);
            Texture2D tex = null;

            bool keep = false;
            try
            {
                _cam.targetTexture = hi;
                int side=Side(key);
                tex = new Texture2D(side, side, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                float lux = plotShot ? PlotLux : SceneLux;
                var pixels=ReadPhoto(hi, side, lux, plotShot);
                Analyze(pixels,side, out float luma, out float coverage, out float highlights, out bool corrupt);
                if (coverage > 0.005f && (highlights > 0.24f || luma < 39f))
                {
                    pixels=ReadPhoto(hi, side, lux * (highlights > 0.24f ? 0.28f : 1.8f), plotShot);
                    Analyze(pixels,side, out _, out coverage, out _, out corrupt);
                }

                if (coverage < 0.003f || corrupt)
                {
                    _cam.transform.rotation=Quaternion.LookRotation(new Vector3(.84f,-.54f,.72f),Vector3.up);
                    FrameCameraToBounds(_cam,bounds,.15f);
                    _cam.farClipPlane=Mathf.Max(12f,bounds.extents.magnitude*4f+10f);
                    FrameThumbLight(bounds.center,plotShot);
                    pixels=ReadPhoto(hi,side,lux,plotShot);
                    Analyze(pixels,side,out _,out coverage,out _,out corrupt);
                    if(coverage<.001f || corrupt)return false;
                }
                tex.SetPixels32(pixels);
                tex.Apply(false,true);
                Cache(key, tex);
                keep = true;
                SaveThumbnail(key,pixels,side);
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                _cam.targetTexture = null;
                _cam.orthographic = false;
                RenderTexture.ReleaseTemporary(hi);

                if (!keep && tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        private static RenderTexture AllocThumbRt(int CaptureSize)
        {
            try
            {
                var rt = RenderTexture.GetTemporary(CaptureSize, CaptureSize, 24, RenderTextureFormat.RGB111110Float);
                if (rt != null) return rt;
            }
            catch { }
            return RenderTexture.GetTemporary(CaptureSize, CaptureSize, 24, RenderTextureFormat.DefaultHDR);
        }

        private static Color32[] ReadPhoto(RenderTexture hi, int side, float lux, bool plotShot)
        {
            SetThumbLux(lux, plotShot);
            try
            {
                LightsOn(true);
                _cam.Render();
                // NO Graphics.Blit: en este HDRP aplasta el color a gris.
                // Leemos HDR a float → tonemap CPU (si Volume falló o quedó residual) → RGBA32.
                RenderTexture.active = hi;
                int CaptureSize=hi.width;
                EnsureHdrScratch(CaptureSize);
                _hdrScratch.ReadPixels(new Rect(0, 0, CaptureSize, CaptureSize), 0, 0, false);
                // Convertir una sola vez. GetPixels devuelve un array IL2CPP y la
                // conversión implícita a Color[] copia los datos.
                Color[] hdr = _hdrScratch.GetPixels();
                AutoToneMap(hdr,CaptureSize);
                return FramePixels(hdr,side,CaptureSize);
            }
            finally { LightsOn(false); }
        }

        private static void EnsureHdrScratch(int CaptureSize)
        {
            if (_hdrScratch != null && _hdrScratch.width == CaptureSize && _hdrScratch.height == CaptureSize)
                return;
            if (_hdrScratch != null) UnityEngine.Object.Destroy(_hdrScratch);
            // linear=true: valores HDR sin gamma extra al leer del RT.
            _hdrScratch = new Texture2D(CaptureSize, CaptureSize, TextureFormat.RGBAFloat, false, true);
            _hdrScratch.hideFlags = HideFlags.HideAndDontSave;
        }

        private static void AutoToneMap(Color[] pixels,int CaptureSize)
        {
            if (pixels == null || pixels.Length != CaptureSize * CaptureSize) return;

            var background = pixels[0];
            // HDRP puede entregar el clear ya expuesto. Si cae cerca de cero, un
            // umbral fijo también borraría los modelos oscuros junto con el fondo.
            float backgroundTolerance = Math.Clamp(BackgroundDistance(background, Color.black) * 0.06f,
                0.000002f, 0.022f);
            var luminance = new List<float>(pixels.Length / 4);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                var pixel = pixels[i];
                if (BackgroundDistance(pixel, background) <= backgroundTolerance) continue;
                float y = Luminance(pixel);
                if (y > 0.000001f && float.IsFinite(y)) luminance.Add(y);
            }

            luminance.Sort();
            float median = luminance.Count > 0 ? luminance[luminance.Count / 2] : 0.28f;
            float gain = Mathf.Clamp(0.32f / median, 0.002f, 512f);
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                if (BackgroundDistance(c, background) <= backgroundTolerance)
                {
                    pixels[i] = Color.clear;
                    continue;
                }

                // Comprimir la luminancia del HDR sin estirar cada canal hacia el blanco.
                float highlight = MathF.Max(c.r, MathF.Max(c.g, c.b));
                float scale = gain / (1f + MathF.Max(0f, highlight * gain - 0.38f));
                pixels[i] = new Color(Gamma(0.018f + c.r * scale), Gamma(0.018f + c.g * scale), Gamma(0.018f + c.b * scale), 1f);
            }
        }

        private static float BackgroundDistance(Color a, Color b) =>
            MathF.Abs(a.r - b.r) + MathF.Abs(a.g - b.g) + MathF.Abs(a.b - b.b);

        private static float Luminance(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
        private static float Gamma(float v)
        {
            if (!float.IsFinite(v)) return 0f;
            v = Math.Clamp(v, 0f, 1f);
            return v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;
        }

        private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);

        // Measure the visible silhouette, rather than the pivot or invisible bounds.
        // Sample in premultiplied alpha and write straight RGBA for Unity UI.
        private static Color32[] FramePixels(Color[] src,int Size,int CaptureSize)
        {
            int left=CaptureSize, right=-1, bottom=CaptureSize, top=-1;
            for(int i=0;i<src.Length;i++)
            {
                if(src[i].a==0)continue;
                int x=i%CaptureSize,y=i/CaptureSize;
                left=Math.Min(left,x); right=Math.Max(right,x);
                bottom=Math.Min(bottom,y); top=Math.Max(top,y);
            }
            var output=new Color32[Size*Size];
            if(right>=left)
            {
                float scale=Math.Max(right-left+1,top-bottom+1)/(Size*.88f);
                float sx=(left+right+1-Size*scale)*.5f, sy=(bottom+top+1-Size*scale)*.5f;
                for(int y=0;y<Size;y++)
                for(int x=0;x<Size;x++)
                {
                    float r=0,g=0,b=0;int hits=0;
                    for(int j=0;j<2;j++)
                    for(int i=0;i<2;i++)
                    {
                        int u=(int)MathF.Floor(sx+(x+.25f+i*.5f)*scale);
                        int v=(int)MathF.Floor(sy+(y+.25f+j*.5f)*scale);
                        if((uint)u>=CaptureSize||(uint)v>=CaptureSize)continue;
                        var p=src[v*CaptureSize+u];
                        if(p.a==0)continue;
                        r+=p.r;g+=p.g;b+=p.b;hits++;
                    }
                    if(hits>0)output[y*Size+x]=new Color32(ToByte(r/hits),ToByte(g/hits),ToByte(b/hits),(byte)((255*hits+2)/4));
                }
            }
            return output;
        }

        private static void EnsureRig()
        {
            if (_cam != null) return;
            _rig = new GameObject("SCS_ThumbRig");
            UnityEngine.Object.DontDestroyOnLoad(_rig);

            var camGo = new GameObject("SCS_ThumbCam");
            camGo.transform.SetParent(_rig.transform, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = CaptureBackground;
            _cam.fieldOfView = 32f;
            _cam.aspect = 1f;
            _cam.enabled = false;                 // solo renderiza cuando llamamos Render()
            _cam.allowHDR = true;
            _cam.allowMSAA = false;
            _cam.useOcclusionCulling = false;
            _cam.cullingMask = 1 << ThumbLayer;   // Default; el rancho queda fuera por farClip + y=6000
            try
            {
                var hd = camGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                // Solo nuestro Volume (capa 30): máscara 0 = sin exposición = HDR crudo quemado.
                try { hd.volumeLayerMask = 1 << ThumbVolumeLayer; } catch { }
                try { hd.clearColorMode = UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.ClearColorMode.Color; } catch { }
                try { hd.backgroundColorHDR = CaptureBackground; } catch { }
                try { hd.customRenderingSettings = true; } catch { }
                try
                {
                    var fs = hd.renderingPathCustomFrameSettings;
                    // Postprocess ON: exposición + tonemap HDRP viven ahí.
                    fs.SetEnabled(UnityEngine.Rendering.HighDefinition.FrameSettingsField.Postprocess, true);
                    try
                    {
                        fs.SetEnabled(UnityEngine.Rendering.HighDefinition.FrameSettingsField.ExposureControl, true);
                    }
                    catch { }
                    hd.renderingPathCustomFrameSettings = fs;
                    var overrideMask = hd.renderingPathCustomFrameSettingsOverrideMask;
                    overrideMask.mask[(uint)UnityEngine.Rendering.HighDefinition.FrameSettingsField.Postprocess] = true;
                    try
                    {
                        overrideMask.mask[(uint)UnityEngine.Rendering.HighDefinition.FrameSettingsField.ExposureControl] = true;
                    }
                    catch { }
                    hd.renderingPathCustomFrameSettingsOverrideMask = overrideMask;
                }
                catch { }
                EnsureThumbVolume(hd);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Thumb.HDCamData", ex); }

            // Luz direccional propia del escenario.
            var lightGo = new GameObject("SCS_ThumbLight");
            lightGo.transform.SetParent(_rig.transform, false);
            lightGo.transform.position = Stage + new Vector3(0, 50, 0);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Directional;
            _light.color = new Color(1f, 0.99f, 0.97f);
            _light.intensity = 1f;
            _light.shadows = LightShadows.None;
            _light.cullingMask = 1 << ThumbLayer;
            try { _light.renderingLayerMask = ThumbLightMask; } catch { }
            try
            {
                _lightHD = lightGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                try { _lightHD.intensity = SceneLux; } catch { }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Thumb.HDLightData", ex); }
            _light.enabled = false;   // apagada salvo durante el render manual

            var fillGo = new GameObject("SCS_ThumbFill");
            fillGo.transform.SetParent(_rig.transform, false);
            fillGo.transform.rotation = Quaternion.Euler(-20f, 140f, 0f);
            _fill = fillGo.AddComponent<Light>();
            _fill.type = LightType.Directional;
            _fill.color = new Color(0.92f, 0.95f, 1f);
            _fill.intensity = 0.35f;
            _fill.shadows = LightShadows.None;
            _fill.cullingMask = 1 << ThumbLayer;
            try { _fill.renderingLayerMask = ThumbLightMask; } catch { }
            try
            {
                _fillHD = fillGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                try { _fillHD.intensity = 180f; } catch { }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("Thumb.HDFillData", ex); }
            _fill.enabled = false;
        }

        /// <summary>
        /// Volume local Fixed Exposure (~EV 11) + Tonemap Neutral. Sin esto HDRP usa EV 0 (=1s) y quema todo.
        /// </summary>
        private static void EnsureThumbVolume(UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData hd)
        {
            if (_thumbVolumeOk && _thumbVolume != null) return;
            try
            {
                var volGo = new GameObject("SCS_ThumbVolume");
                volGo.transform.SetParent(_rig.transform, false);
                volGo.layer = ThumbVolumeLayer;
                volGo.transform.position = Stage;
                _thumbVolume = volGo.AddComponent<Volume>();
                try { _thumbVolume.isGlobal = true; } catch { }
                try { _thumbVolume.priority = 1000f; } catch { }

                _thumbProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _thumbProfile.hideFlags = HideFlags.HideAndDontSave;
                try { _thumbVolume.profile = _thumbProfile; } catch { }
                try { _thumbVolume.sharedProfile = _thumbProfile; } catch { }

                // Exposure Fixed
                try
                {
                    var exp = _thumbProfile.Add<UnityEngine.Rendering.HighDefinition.Exposure>(true);
                    if (exp != null)
                    {
                        try
                        {
                            exp.mode.overrideState = true;
                            exp.mode.value = UnityEngine.Rendering.HighDefinition.ExposureMode.Fixed;
                        }
                        catch { }
                        try
                        {
                            exp.fixedExposure.overrideState = true;
                            exp.fixedExposure.value = ThumbFixedEv;
                        }
                        catch { }
                    }
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("Thumb.Exposure", ex); }

                // Tonemap Neutral (sin bloom/DOF: no los agregamos al profile)
                try
                {
                    var tm = _thumbProfile.Add<UnityEngine.Rendering.HighDefinition.Tonemapping>(true);
                    if (tm != null)
                    {
                        try
                        {
                            tm.mode.overrideState = true;
                            tm.mode.value = UnityEngine.Rendering.HighDefinition.TonemappingMode.Neutral;
                        }
                        catch { }
                    }
                }
                catch (Exception ex) { ModEntry.LogErrorOnce("Thumb.Tonemap", ex); }

                try { hd.volumeLayerMask = 1 << ThumbVolumeLayer; } catch { }
                try { hd.volumeAnchorOverride = volGo.transform; } catch { }
                _thumbVolumeOk = true;
            }
            catch (Exception ex)
            {
                _thumbVolumeOk = false;
                ModEntry.LogErrorOnce("Thumb.Volume", ex);
            }
        }

        static void SetThumbLux(float keyLux, bool plotShot = false)
        {
            float fillLux = keyLux * (plotShot ? 0.43f : 0.25f);
            if (_lightHD != null) _lightHD.intensity = keyLux;
            else if (_light != null) _light.intensity = keyLux / SceneLux;
            if (_fillHD != null) _fillHD.intensity = fillLux;
            else if (_fill != null) _fill.intensity = fillLux / SceneLux;
        }

        static void IsolateClone(GameObject clone)
        {
            SetLayerRecursive(clone.transform, ThumbLayer);
            try
            {
                var lights = clone.GetComponentsInChildren<Light>(true);
                if (lights != null)
                    for (int i = 0; i < lights.Length; i++)
                        if (lights[i] != null) lights[i].enabled = false;
            }
            catch { }
            try
            {
                var rends = clone.GetComponentsInChildren<Renderer>(true);
                if (rends == null) return;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i];
                    if (r == null) continue;
                    // Light Layer 0 (bit0=1). Cualquier otra máscara = preview sin luz en HDRP.
                    try { r.renderingLayerMask = unchecked((uint)ThumbLightMask); } catch { }
                    try { r.lightProbeUsage = LightProbeUsage.Off; } catch { }
                    try { r.reflectionProbeUsage = ReflectionProbeUsage.Off; } catch { }
                    try { r.shadowCastingMode = ShadowCastingMode.Off; } catch { }
                    try { r.forceRenderingOff=false; r.enabled = true; } catch { }
                    try { if (!r.gameObject.activeSelf) r.gameObject.SetActive(true); } catch { }
                }
            }
            catch { }
        }

        static void MuteParticles(GameObject clone)
        {
            try
            {
                var ps = clone.GetComponentsInChildren<ParticleSystem>(true);
                if (ps == null) return;
                for (int i = 0; i < ps.Length; i++)
                {
                    if (ps[i] == null) continue;
                    try { ps[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); } catch { }
                    try { ps[i].gameObject.SetActive(false); } catch { }
                }
            }
            catch { }
        }

        /// <summary>AABB de renderers habilitados, sin ParticleSystem (inflan bounds → zoom infinito).</summary>
        static bool TryPreviewBounds(GameObject clone, out Bounds bounds)
        {
            bounds = default;
            try
            {
                var rends = clone.GetComponentsInChildren<Renderer>(true);
                if (rends == null || rends.Length == 0) return false;
                bool any = false;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (r is ParticleSystemRenderer) continue;
                    if (!any) { bounds = r.bounds; any = true; }
                    else bounds.Encapsulate(r.bounds);
                }
                return any && bounds.extents.sqrMagnitude > 1e-8f;
            }
            catch { return false; }
        }

        private static void FrameCameraToBounds(Camera camera, Bounds bounds, float padding)
        {
            Transform view = camera.transform;
            Vector3 extents = bounds.extents;
            float halfWidth = ProjectExtent(extents, view.right);
            float halfHeight = ProjectExtent(extents, view.up);
            float halfDepth = ProjectExtent(extents, view.forward);
            float halfSize = Mathf.Max(halfHeight, halfWidth / Mathf.Max(0.01f, camera.aspect));
            camera.orthographicSize = Mathf.Max(0.05f, halfSize * (1f + padding * 2f));
            view.position = bounds.center - view.forward * (halfDepth + 2f);
        }

        private static float ProjectExtent(Vector3 extent, Vector3 axis) =>
            extent.x * Mathf.Abs(axis.x) + extent.y * Mathf.Abs(axis.y) + extent.z * Mathf.Abs(axis.z);

        static void LightsOn(bool on)
        {
            if (on) MuteWorldSun();
            if (_light != null)
            {
                try { _light.renderingLayerMask = ThumbLightMask; } catch { }
                _light.enabled = on;
            }
            if (_fill != null)
            {
                try { _fill.renderingLayerMask = ThumbLightMask; } catch { }
                _fill.enabled = on;
            }
            if (!on) RestoreWorldSun();
        }

        static void MuteWorldSun()
        {
            _mutedLights.Clear();
            try
            {
                float now = Time.realtimeSinceStartup;
                if (now >= _nextLightScan)
                {
                    _nextLightScan = now + 5f;
                    _worldDir.Clear();
                    var all = UnityEngine.Object.FindObjectsOfType<Light>();
                    if (all != null)
                        foreach (var light in all)
                            if (light != null && light != _light && light != _fill && light.type == LightType.Directional)
                                _worldDir.Add(light);
                }
                // The engine can replace the active sun before the cached list is refreshed.
                MuteIfEnabled(RenderSettings.sun);
                foreach (var light in _worldDir) MuteIfEnabled(light);
            }
            catch { }
        }

        private static void MuteIfEnabled(Light light)
        {
            if (light == null || !light.enabled) return;
            _mutedLights.Add(light);
            light.enabled = false;
        }

        static void RestoreWorldSun()
        {
            foreach (var light in _mutedLights)
                if (light != null) { try { light.enabled = true; } catch { } }
            _mutedLights.Clear();
        }

        /// <summary>La key light sigue a la cámara (sin el sol del mundo) y un fill suave evita caras negras.</summary>
        static void FrameThumbLight(Vector3 target, bool plotShot)
        {
            if (_light == null || _cam == null) return;
            Vector3 toTarget = (target - _cam.transform.position).normalized;
            if (toTarget.sqrMagnitude < 0.0001f) toTarget = Vector3.down;
            Quaternion key = Quaternion.LookRotation(Quaternion.Euler(plotShot ? 3f : 18f, plotShot ? -10f : -30f, 0f) * toTarget);
            _light.transform.rotation = key;
            if (_fill != null)
                _fill.transform.rotation = Quaternion.LookRotation(Quaternion.Euler(plotShot ? -6f : -12f, 155f, 0f) * toTarget);
        }

        // HDRP puede entregar un fondo opaco. Medirlo por separado evita que el fondo oscuro oculte un modelo quemado.
        private static void Analyze(Color32[] pixels,int Size, out float luma, out float coverage, out float highlights, out bool corrupt)
        {
            luma = coverage = highlights = 0f;
            corrupt = true;
            if (pixels == null || pixels.Length != Size * Size) return;

            var corners = new[]
            {
                pixels[0], pixels[Size - 1], pixels[Size * (Size - 1)], pixels[pixels.Length - 1],
            };
            Color32 background = corners[0];
            int maxMatches = 0;
            foreach (var candidate in corners)
            {
                int matches = 0;
                foreach (var corner in corners) if (NearColor(candidate, corner)) matches++;
                if (matches > maxMatches) { maxMatches = matches; background = candidate; }
            }

            long sum = 0;
            int foreground = 0, sampled = 0, clipped = 0, magenta = 0;
            for (int i = 0; i < pixels.Length; i += 5)
            {
                var color = pixels[i];
                sampled++;
                if (color.a <= 20 || (maxMatches >= 2 && NearColor(color, background))) continue;
                foreground++;
                sum += (color.r * 299 + color.g * 587 + color.b * 114) / 1000;
                if (color.r >= 246 && color.g >= 246 && color.b >= 246) clipped++;
                if (color.r >= 244 && color.b >= 244 && color.g <= 16) magenta++;
            }
            if (foreground == 0) return;
            coverage = foreground / (float)sampled;
            luma = sum / (float)foreground;
            highlights = clipped / (float)foreground;
            corrupt = magenta > foreground * 0.55f;
        }

        private static bool NearColor(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) <= 21 && Math.Abs(a.a - b.a) <= 20;

        private static void SetLayerRecursive(Transform t, int layer)
        {
            try
            {
                t.gameObject.layer = layer;
                int n = t.childCount;
                for (int i = 0; i < n; i++)
                {
                    var c = t.GetChild(i);
                    if (c != null) SetLayerRecursive(c, layer);
                }
            }
            catch { }
        }

        /// <summary>Invalida SOLO las miniaturas de esas claves "zona/key" (las de la zona del jugador tras
        /// "Actualizar texturas"). Antes se borraban TODAS y había que re-renderizar miles sin necesidad.</summary>
        public static void InvalidateMatching(System.Collections.Generic.HashSet<string> keys)
        {
            if (keys == null || keys.Count == 0) { InvalidateAll(); return; }
            lock(SceneModelStore.Cache)_generation++;
            try
            {
                foreach (var ck in keys)
                {
                    if (string.IsNullOrEmpty(ck)) continue;
                    Evict(ck);
                    _failedUntil.Remove(ck);
                    if (_requested.TryGetValue(ck, out var request)) Remove(request);
                    try { string f = Path.Combine(Dir, SafeFile(ck)); if (File.Exists(f)) File.Delete(f); } catch { }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneThumbnailRenderer.InvalidateMatching", ex); }
        }

        internal static void ClearMemory()
        {
            lock(SceneModelStore.Cache)_generation++;
            while (_recency.First != null) Evict(_recency.First.Value);
            _failedUntil.Clear();
            _requests.Clear();
            _requested.Clear();
        }

        public static void InvalidateAll()
        {
            try
            {
                ClearMemory();
                try
                {
                    if (Directory.Exists(Dir))
                    {
                        foreach (var f in Directory.GetFiles(Dir, "*.sct")) File.Delete(f);
                        foreach (var f in Directory.GetFiles(Dir, "*.png")) File.Delete(f);   // limpiar formato viejo
                    }
                }
                catch { }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("SceneThumbnailRenderer.InvalidateAll", ex); }
        }

        // ─────────────────────────── disco ───────────────────────────
        // Persistencia RAW (RGBA gzip, "SCT1"). NO usa ImageConversion (EncodeToPNG/LoadImage están ROTOS en este
        // interop → antes NUNCA se cacheaba a disco y se re-renderizaba todo cada sesión: "demora mucho / no cargan").
        private static int Side(string key)=>key.StartsWith("plot",StringComparison.OrdinalIgnoreCase)?384:Size;
        internal static byte[] ReadThumbnail(string path,int Size)
        {
            try
            {
                if ((Size!=110 && Size!=384) || !File.Exists(path)) return null;
                byte[] raw = new byte[Size * Size * 4];
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    if (br.ReadUInt32() != 0x53435431u) return null;   // "SCT1"
                    if (br.ReadInt32() != Size || br.ReadInt32() != Size) return null;
                    using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
                    {
                        int offset = 0;
                        while (offset < raw.Length)
                        {
                            int received = gz.Read(raw, offset, raw.Length - offset);
                            if (received == 0) return null;
                            offset += received;
                        }
                        if (gz.ReadByte() != -1) return null;
                    }
                }
                return raw;
            }
            catch(IOException){return null;}
            catch(InvalidDataException){return null;}
            catch(UnauthorizedAccessException){return null;}
        }
        private static Texture2D UploadThumbnail(byte[] raw,int Size){
            Texture2D tex=null;
            try{
                tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.LoadRawTextureData(new Il2CppStructArray<byte>(raw));
                tex.Apply(false,true);
                return tex;
            }
            catch
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                return null;
            }
        }

        private static void SaveThumbnail(string key,Color32[] pixels,int side){
            var cache=SceneModelStore.Cache;
            if(cache.Paused || _write is { IsCompleted:false })return;
            int generation=_generation, diskGeneration=cache.Generation;
            string dir=Dir;
            _write=Task.Run(()=>{
                string temp=null;
                try{
                    Directory.CreateDirectory(dir);
                    var path=Path.Combine(dir,SafeFile(key));
                    temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    using(var file=File.Create(temp))
                    using(var writer=new BinaryWriter(file)){
                        writer.Write(0x53435431u);writer.Write(side);writer.Write(side);writer.Flush();
                        using var gzip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest,true);
                        gzip.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
                    }
                    lock(cache){
                        if(cache.Paused || diskGeneration!=cache.Generation || generation!=_generation)return;
                        File.Move(temp,path,true);temp=null;
                    }
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
                finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
            });
        }
    }
}
