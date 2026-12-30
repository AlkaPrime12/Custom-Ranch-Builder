using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SlimeCorralSpawn.Marketplace
{
    internal sealed class AreaPublisherSession
    {
        public Guid UserId { get; init; }
        public string AccessToken { get; init; }
        public DateTimeOffset ExpiresAt { get; init; }
        public bool Ready => ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(15);
    }

    internal static partial class MarketplaceApi
    {
        private static readonly HttpClient AreaHttp = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
        })
        {
            Timeout = TimeSpan.FromSeconds(120),
        };

        private const string AreaColumns = "id,title,description,author,downloads,likes,created_at,scene_url,file_size," +
            "builder_area_schema,builder_area_owner,builder_area_pieces,builder_area_spawners,builder_area_sha256";

        private static HttpRequestMessage AreaRequest(HttpMethod method, string path, AreaPublisherSession session = null)
        {
            if (!MarketplaceConfig.Ready)
                throw new InvalidOperationException("Activá la conexión del Hub. / Enable the Hub connection.");
            var request = new HttpRequestMessage(method, MarketplaceConfig.SupabaseUrl.TrimEnd('/') + path);
            request.Headers.TryAddWithoutValidation("apikey", MarketplaceConfig.SupabaseAnonKey);
            if (session != null)
            {
                if (!session.Ready) throw new InvalidOperationException("La sesión del creador venció. / Creator session expired.");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            }
            return request;
        }

        private static async Task<byte[]> ReadAreaResponseAsync(HttpResponseMessage response, int limit, CancellationToken cancellation)
        {
            var size = response.Content.Headers.ContentLength;
            if (size.HasValue && (size.Value < 0 || size.Value > limit))
                throw new InvalidDataException("El archivo supera el límite del Hub. / Hub file size limit exceeded.");
            await using var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            using var target = size.HasValue ? new MemoryStream((int)size.Value) : new MemoryStream();
            byte[] buffer = new byte[65536];
            while (true)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(), cancellation).ConfigureAwait(false);
                if (read == 0) break;
                if (target.Length + read > limit)
                    throw new InvalidDataException("El archivo supera el límite del Hub. / Hub file size limit exceeded.");
                target.Write(buffer, 0, read);
            }
            return target.ToArray();
        }

        private static void RequireOk(HttpResponseMessage response, string action)
        {
            if (response.IsSuccessStatusCode) return;
            int status = (int)response.StatusCode;
            throw new InvalidOperationException(action + " · HTTP " + status);
        }

        private static async Task RequireAreaSchemaAsync(HttpResponseMessage response, string action)
        {
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                try
                {
                    byte[] body = await ReadAreaResponseAsync(response, 4096, CancellationToken.None).ConfigureAwait(false);
                    using var data = JsonDocument.Parse(body);
                    if (data.RootElement.TryGetProperty("code", out var code) && code.GetString() == "42703"
                        && data.RootElement.TryGetProperty("message", out var message)
                        && (message.GetString()?.Contains("builder_area_", StringComparison.Ordinal) ?? false))
                        throw new InvalidOperationException("Al Hub le falta la migración de mapas de comunidad. Por ahora usá el catálogo del mod.");
                }
                catch (JsonException) { }
                catch (InvalidDataException) { }
            }
            RequireOk(response, action);
        }

        private static string AreaListPath => "/rest/v1/" + MarketplaceConfig.TableMaps + "?select=" + AreaColumns +
            "&hidden=eq.false&builder_area_schema=eq." + MarketplaceConfig.AreaPackageSchema;

        internal static async Task<List<CommunityMap>> ListAreasAsync(int page, MarketSort sort, string search)
        {
            int offset = checked(Math.Max(0, page) * MarketplaceConfig.PageSize);
            var path = new StringBuilder(AreaListPath).Append("&order=").Append(sort.Column()).Append(",id.asc")
                .Append("&limit=").Append(MarketplaceConfig.PageSize + 1).Append("&offset=").Append(offset);
            string query = search?.Trim();
            if (!string.IsNullOrEmpty(query))
                path.Append("&title=ilike.").Append(Uri.EscapeDataString("*" + query + "*"));
            using var request = AreaRequest(HttpMethod.Get, path.ToString());
            using var response = await AreaHttp.SendAsync(request).ConfigureAwait(false);
            await RequireAreaSchemaAsync(response, "Catálogo de mapas / Map catalog").ConfigureAwait(false);
            byte[] body = await ReadAreaResponseAsync(response, 2 * 1024 * 1024, CancellationToken.None).ConfigureAwait(false);
            return JsonSerializer.Deserialize<List<CommunityMap>>(body, Json) ?? new List<CommunityMap>();
        }

        internal static async Task<AreaPublisherSession> SignInAreaPublisherAsync(string email, string password)
        {
            using var request = AreaRequest(HttpMethod.Post, "/auth/v1/token?grant_type=password");
            request.Content = new StringContent(JsonSerializer.Serialize(new { email, password }), Encoding.UTF8, "application/json");
            using var response = await AreaHttp.SendAsync(request).ConfigureAwait(false);
            RequireOk(response, "Ingreso del creador / Creator sign-in");
            byte[] responseData = await ReadAreaResponseAsync(response, 64 * 1024, CancellationToken.None).ConfigureAwait(false);
            using var info = JsonDocument.Parse(responseData);
            var root = info.RootElement;
            var user = root.GetProperty("user");
            if (!user.TryGetProperty("app_metadata", out var metadata)
                || !metadata.TryGetProperty("crb_zone_publisher", out var approved)
                || (approved.ValueKind != JsonValueKind.True
                    && (approved.ValueKind != JsonValueKind.String || approved.GetString() != "true")))
                throw new InvalidOperationException("La cuenta no tiene permiso de publicación. / This account cannot publish maps.");
            return new AreaPublisherSession
            {
                UserId = user.GetProperty("id").GetGuid(),
                AccessToken = root.GetProperty("access_token").GetString(),
                ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt64()),
            };
        }

        private static string AreaKey(Guid owner, Guid id) => $"{owner:D}/{id:D}.scs-map";
        private static string PublicAreaPath(string key) => "/storage/v1/object/public/" + MarketplaceConfig.BucketAreas + "/" + key;

        private static string Checksum(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

        internal static async Task<byte[]> DownloadAreaAsync(CommunityMap map)
        {
            if (map == null || map.builder_area_schema != MarketplaceConfig.AreaPackageSchema
                || !Guid.TryParse(map.id, out var id) || !Guid.TryParse(map.builder_area_owner, out var owner))
                throw new InvalidDataException("Ficha del mapa inválida. / Invalid map listing.");
            string key = AreaKey(owner, id);
            if (map.scene_url != key || map.file_size <= 0 || map.file_size > MarketplaceConfig.MaxAreaUploadBytes)
                throw new InvalidDataException("Paquete del Hub inválido. / Invalid Hub package.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            using var request = AreaRequest(HttpMethod.Get, PublicAreaPath(key));
            using var response = await AreaHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            RequireOk(response, "Descarga del mapa / Map download");
            byte[] data = await ReadAreaResponseAsync(response, checked((int)map.file_size), timeout.Token).ConfigureAwait(false);
            if (data.LongLength != map.file_size || !string.Equals(Checksum(data), map.builder_area_sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El archivo descargado está incompleto o cambió. / Download integrity check failed.");
            return data;
        }

        internal static async Task PublishAreaAsync(AreaPublisherSession session, Guid id, string title,
            string description, string author, int pieces, int spawners, byte[] bytes)
        {
            if (session == null || !session.Ready)
                throw new InvalidOperationException("Ingresá como creador. / Sign in as a creator.");
            if (bytes == null || bytes.Length == 0 || bytes.Length > MarketplaceConfig.MaxAreaUploadBytes)
                throw new InvalidOperationException("El Hub admite paquetes de hasta 96 MB. / The Hub accepts packages up to 96 MB.");
            string key = AreaKey(session.UserId, id);
            string hash = Checksum(bytes);
            string listing = AreaListPath + "&id=eq." + id.ToString("D") + "&limit=1";
            using (var request = AreaRequest(HttpMethod.Get, listing, session))
            using (var response = await AreaHttp.SendAsync(request).ConfigureAwait(false))
            {
                await RequireAreaSchemaAsync(response, "Preparación de la publicación / Preparing publication").ConfigureAwait(false);
                byte[] body = await ReadAreaResponseAsync(response, 64 * 1024, CancellationToken.None).ConfigureAwait(false);
                var available = JsonSerializer.Deserialize<List<CommunityMap>>(body, Json);
                if (available is { Count: > 0 })
                {
                    if (available[0].builder_area_sha256 == hash && available[0].scene_url == key) return;
                    throw new InvalidOperationException("Ya existe una publicación para ese mapa. / This map already has a listing.");
                }
            }

            using (var request = AreaRequest(HttpMethod.Post, "/storage/v1/object/" + MarketplaceConfig.BucketAreas + "/" + key, session))
            {
                request.Content = new ByteArrayContent(bytes);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                using var response = await AreaHttp.SendAsync(request).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    if (response.StatusCode != HttpStatusCode.Conflict && response.StatusCode != HttpStatusCode.BadRequest)
                        RequireOk(response, "Subida del mapa / Map upload");
                    // Un reintento puede encontrar el archivo de un envío anterior. Verificarlo antes de crear la ficha.
                    using var check = AreaRequest(HttpMethod.Get, PublicAreaPath(key), session);
                    using var replay = await AreaHttp.SendAsync(check).ConfigureAwait(false);
                    RequireOk(replay, "Subida del mapa / Map upload");
                    byte[] previous = await ReadAreaResponseAsync(replay, bytes.Length, CancellationToken.None).ConfigureAwait(false);
                    if (previous.Length != bytes.Length || Checksum(previous) != hash)
                        throw new InvalidOperationException("Ya existe otro archivo para ese mapa. / A different file exists for this map.");
                }
            }

            using var insert = AreaRequest(HttpMethod.Post, "/rest/v1/" + MarketplaceConfig.TableMaps, session);
            insert.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
            string json = JsonSerializer.Serialize(new
            {
                id, title, description, author, scene_url = key,
                category = "custom-zone", file_size = bytes.LongLength,
                builder_area_schema = MarketplaceConfig.AreaPackageSchema,
                builder_area_owner = session.UserId,
                builder_area_pieces = pieces, builder_area_spawners = spawners, builder_area_sha256 = hash,
            });
            insert.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var published = await AreaHttp.SendAsync(insert).ConfigureAwait(false);
            RequireOk(published, "Creación de la ficha / Creating the listing");
        }

        internal static async Task CountAreaDownloadAsync(Guid id)
        {
            using var request = AreaRequest(HttpMethod.Post, "/rest/v1/rpc/crb_area_download");
            request.Content = new StringContent(JsonSerializer.Serialize(new { p_map_id = id }), Encoding.UTF8, "application/json");
            using var response = await AreaHttp.SendAsync(request).ConfigureAwait(false);
        }
    }
}
