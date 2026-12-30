using UnityEngine;

namespace SlimeCorralSpawn.Marketplace
{
    /// <summary>
    /// Configuration for the optional community marketplace.
    /// This module is excluded from the 2.4.0 build. Online access must be
    /// enabled by the player and requires a separately configured backend.
    /// </summary>
    internal static class MarketplaceConfig
    {
        /// <summary>Backend URL without a trailing slash. Empty in this source release.</summary>
        public const string SupabaseUrl = "";

        /// <summary>Public backend key. Empty in this source release.</summary>
        public const string SupabaseAnonKey = "";

        public const string TableMaps = "community_maps";
        public const string BucketScenes = "community-scenes";
        public const string BucketAreas = "community-zones";
        public const int AreaPackageSchema = 1;
        public const int MaxAreaUploadBytes = 96 * 1024 * 1024;

        /// <summary>Maximum number of items on a marketplace page.</summary>
        public const int PageSize = 20;

        /// <summary>Maximum upload size for a scene and its thumbnail.</summary>
        public const long MaxUploadBytes = 8L * 1024 * 1024;

        // Online access requires a player opt-in.
        private const string KeyEnabled = "crb_market_enabled";
        private const string KeySeenNotice = "crb_market_notice";

        private static int _enabled = -1;
        /// <summary>Whether the player enabled online features. Defaults to false.</summary>
        public static bool Enabled
        {
            get { if (_enabled < 0) { try { _enabled = PlayerPrefs.GetInt(KeyEnabled, 0); } catch { _enabled = 0; } } return _enabled != 0; }
            set { _enabled = value ? 1 : 0; try { PlayerPrefs.SetInt(KeyEnabled, _enabled); PlayerPrefs.Save(); } catch { } }
        }

        private static int _seen = -1;
        /// <summary>Whether the online access notice has been shown.</summary>
        public static bool NoticeSeen
        {
            get { if (_seen < 0) { try { _seen = PlayerPrefs.GetInt(KeySeenNotice, 0); } catch { _seen = 0; } } return _seen != 0; }
            set { _seen = value ? 1 : 0; try { PlayerPrefs.SetInt(KeySeenNotice, _seen); PlayerPrefs.Save(); } catch { } }
        }

        /// <summary>True only when the backend is configured and the player opted in.</summary>
        public static bool Ready =>
            Enabled && !string.IsNullOrEmpty(SupabaseUrl) && !string.IsNullOrEmpty(SupabaseAnonKey);
    }
}
