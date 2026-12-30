using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SlimeCorralSpawn.Marketplace
{
    /// <summary>
    /// Acceso a Supabase: listar, buscar, descargar y publicar. TODO asíncrono — este tipo nunca toca Unity ni
    /// bloquea el hilo principal; los resultados vuelven por <see cref="AsyncTaskQueue"/>.
    ///
    /// Nada se ejecuta si <see cref="MarketplaceConfig.Ready"/> es false (backend sin configurar, o el jugador
    /// no activó las funciones online).
    /// </summary>
    internal static partial class MarketplaceApi
    {
        private static HttpClient _http;
        private static HttpClient Http
        {
            get
            {
                if (_http != null) return _http;
                _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                _http.DefaultRequestHeaders.Add("apikey", MarketplaceConfig.SupabaseAnonKey);
                _http.DefaultRequestHeaders.Add("Authorization", "Bearer " + MarketplaceConfig.SupabaseAnonKey);
                return _http;
            }
        }

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>Trae una página del listado. Devuelve lista vacía ante cualquier fallo: la UI muestra
        /// "sin resultados" en vez de romperse.</summary>
        public static async Task<List<CommunityMap>> ListAsync(int page, MarketSort sort,
                                                               string search = null, string category = null)
        {
            var empty = new List<CommunityMap>();
            if (!MarketplaceConfig.Ready) return empty;

            try
            {
                int from = page * MarketplaceConfig.PageSize;
                int to = from + MarketplaceConfig.PageSize - 1;

                var q = new StringBuilder();
                q.Append(MarketplaceConfig.SupabaseUrl)
                 .Append("/rest/v1/").Append(MarketplaceConfig.TableMaps)
                 .Append("?select=*")
                 .Append("&hidden=eq.false")          // moderación: lo oculto no se lista
                 .Append("&order=").Append(sort.Column());

                if (!string.IsNullOrWhiteSpace(search))
                    q.Append("&title=ilike.*").Append(Uri.EscapeDataString(search.Trim())).Append('*');
                if (!string.IsNullOrWhiteSpace(category) && category != "all")
                    q.Append("&category=eq.").Append(Uri.EscapeDataString(category));

                using (var req = new HttpRequestMessage(HttpMethod.Get, q.ToString()))
                {
                    // Paginación por rango: el servidor devuelve solo esa franja, no la tabla entera.
                    req.Headers.Add("Range", from + "-" + to);
                    using (var res = await Http.SendAsync(req).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode) return empty;
                        string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return JsonSerializer.Deserialize<List<CommunityMap>>(body, Json) ?? empty;
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MarketplaceApi.List", ex); return empty; }
        }

        /// <summary>Descarga un archivo (escena o miniatura). null si falla.</summary>
        public static async Task<byte[]> DownloadAsync(string url)
        {
            if (!MarketplaceConfig.Ready || string.IsNullOrEmpty(url)) return null;
            try
            {
                using (var res = await Http.GetAsync(url).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) return null;
                    return await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MarketplaceApi.Download", ex); return null; }
        }

        /// <summary>Sube un archivo al bucket y devuelve su URL pública (o null).</summary>
        public static async Task<string> UploadAsync(string path, byte[] data, string contentType)
        {
            if (!MarketplaceConfig.Ready || data == null) return null;
            if (data.LongLength > MarketplaceConfig.MaxUploadBytes)
            {
                ModEntry.LogInfo("[Market] archivo demasiado grande (" + (data.LongLength / 1024) + " KB) — no se sube.");
                return null;
            }
            try
            {
                string url = MarketplaceConfig.SupabaseUrl + "/storage/v1/object/" +
                             MarketplaceConfig.BucketScenes + "/" + path;
                using (var content = new ByteArrayContent(data))
                {
                    content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                    using (var res = await Http.PostAsync(url, content).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode) return null;
                        return MarketplaceConfig.SupabaseUrl + "/storage/v1/object/public/" +
                               MarketplaceConfig.BucketScenes + "/" + path;
                    }
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MarketplaceApi.Upload", ex); return null; }
        }

        /// <summary>Publica los metadatos de una construcción ya subida a Storage.</summary>
        public static async Task<bool> PublishAsync(CommunityMap map)
        {
            if (!MarketplaceConfig.Ready || map == null) return false;
            try
            {
                string url = MarketplaceConfig.SupabaseUrl + "/rest/v1/" + MarketplaceConfig.TableMaps;
                string body = JsonSerializer.Serialize(map, Json);
                using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    req.Headers.Add("Prefer", "return=minimal");
                    using (var res = await Http.SendAsync(req).ConfigureAwait(false))
                        return res.IsSuccessStatusCode;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MarketplaceApi.Publish", ex); return false; }
        }

        /// <summary>
        /// Suma un like o una descarga. Va por FUNCIÓN RPC del servidor, no por UPDATE directo: con UPDATE
        /// abierto en la anon key, cualquiera podría poner un millón de likes desde fuera del juego con curl.
        /// La función del backend aplica su propio límite.
        /// </summary>
        public static async Task<bool> BumpAsync(string id, bool like)
        {
            if (!MarketplaceConfig.Ready || string.IsNullOrEmpty(id)) return false;
            try
            {
                string fn = like ? "bump_like" : "bump_download";
                string url = MarketplaceConfig.SupabaseUrl + "/rest/v1/rpc/" + fn;
                using (var content = new StringContent("{\"map_id\":\"" + id + "\"}", Encoding.UTF8, "application/json"))
                using (var res = await Http.PostAsync(url, content).ConfigureAwait(false))
                    return res.IsSuccessStatusCode;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("MarketplaceApi.Bump", ex); return false; }
        }

        /// <summary>Carpeta local de descargas.</summary>
        public static string DownloadsDir
        {
            get
            {
                string d = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SlimeRancher2", "CustomRanchBuilder", "Downloads");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
    }
}
