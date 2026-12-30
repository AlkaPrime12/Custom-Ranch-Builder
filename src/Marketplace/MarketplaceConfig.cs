using UnityEngine;

namespace SlimeCorralSpawn.Marketplace
{
    /// <summary>
    /// Configuración del Community Marketplace.
    ///
    /// ★ POLÍTICA ★ La función online arranca APAGADA. El mod no toca la red hasta que el jugador la enciende
    /// desde Config. Es lo que corresponde para publicar en Nexus: nada de tráfico silencioso, y el usuario
    /// decide. También hay un aviso de primera vez que explica qué se envía y qué se recibe.
    ///
    /// ★ SEGURIDAD ★ La clave que va acá es la `anon key` de Supabase, y hay que asumir que es PÚBLICA: cualquiera
    /// puede abrir el .dll con dnSpy y leerla. Por eso la protección NO puede estar en esconderla, sino en el
    /// servidor:
    ///   · Row Level Security: la anon key solo puede INSERT y SELECT. Nunca UPDATE/DELETE de filas ajenas.
    ///   · Likes y descargas por función RPC con límite por IP, no por UPDATE directo (si no, se inflan con curl).
    ///   · Límite de tamaño por archivo en Storage y validación del JSON al subir.
    ///   · Una columna `hidden` para poder moderar sin recompilar el mod.
    /// </summary>
    internal static class MarketplaceConfig
    {
        /// <summary>URL del proyecto Supabase (sin barra final). Se completa al desplegar el backend.</summary>
        public const string SupabaseUrl = "https://lohlddacpkwitheztvao.supabase.co";

        /// <summary>
        /// Clave PUBLISHABLE. Va en el DLL a propósito y hay que darla por pública: cualquiera abre el .dll con
        /// dnSpy y la lee. Lo que la hace segura es lo que tiene PERMITIDO hacer, definido en supabase_setup.sql:
        /// leer lo no oculto, insertar con contadores en cero, y nada más — sin UPDATE ni DELETE.
        /// La clave SECRETA no está acá ni puede estarlo: con ella cualquiera borraría la base entera.
        /// </summary>
        public const string SupabaseAnonKey = "sb_publishable_gD5ayf1JsScHWDCFKxS9vw_64IY8byU";

        public const string TableMaps = "community_maps";
        public const string BucketScenes = "community-scenes";
        public const string BucketAreas = "community-zones";
        public const int AreaPackageSchema = 1;
        public const int MaxAreaUploadBytes = 96 * 1024 * 1024;

        /// <summary>Elementos por página. 20 mantiene la respuesta chica y la grilla fluida.</summary>
        public const int PageSize = 20;

        /// <summary>Tope de subida. Una escena del Scene Builder son unos pocos cientos de KB; 8 MB deja margen
        /// para la miniatura sin permitir que alguien suba cualquier cosa.</summary>
        public const long MaxUploadBytes = 8L * 1024 * 1024;

        // ── opt-in del jugador ──
        private const string KeyEnabled = "crb_market_enabled";
        private const string KeySeenNotice = "crb_market_notice";

        private static int _enabled = -1;
        /// <summary>¿El jugador habilitó las funciones online? Por defecto NO.</summary>
        public static bool Enabled
        {
            get { if (_enabled < 0) { try { _enabled = PlayerPrefs.GetInt(KeyEnabled, 0); } catch { _enabled = 0; } } return _enabled != 0; }
            set { _enabled = value ? 1 : 0; try { PlayerPrefs.SetInt(KeyEnabled, _enabled); PlayerPrefs.Save(); } catch { } }
        }

        private static int _seen = -1;
        /// <summary>¿Ya se mostró el aviso de "esto se conecta a internet"?</summary>
        public static bool NoticeSeen
        {
            get { if (_seen < 0) { try { _seen = PlayerPrefs.GetInt(KeySeenNotice, 0); } catch { _seen = 0; } } return _seen != 0; }
            set { _seen = value ? 1 : 0; try { PlayerPrefs.SetInt(KeySeenNotice, _seen); PlayerPrefs.Save(); } catch { } }
        }

        /// <summary>True si hay backend configurado Y el jugador dio el OK. Todo el código de red pregunta esto
        /// antes de hacer nada.</summary>
        public static bool Ready =>
            Enabled && !string.IsNullOrEmpty(SupabaseUrl) && !string.IsNullOrEmpty(SupabaseAnonKey);
    }
}
