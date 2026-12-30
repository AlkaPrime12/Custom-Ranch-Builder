using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.Marketplace
{
    /// <summary>Una construcción publicada. Refleja 1:1 la tabla `community_maps` de Supabase.</summary>
    [Serializable]
    public class CommunityMap
    {
        public string id { get; set; }
        public string title { get; set; }
        public string description { get; set; }
        public string author { get; set; }
        public string version { get; set; }
        public int downloads { get; set; }
        public int likes { get; set; }
        public string created_at { get; set; }
        public string preview_url { get; set; }
        public string scene_url { get; set; }
        public List<string> tags { get; set; } = new List<string>();
        public string category { get; set; }
        public long file_size { get; set; }
        public string game_version { get; set; }
        /// <summary>Moderación: se puede ocultar una publicación desde el backend sin recompilar el mod.</summary>
        public bool hidden { get; set; }
        public int? builder_area_schema { get; set; }
        public string builder_area_owner { get; set; }
        public int builder_area_pieces { get; set; }
        public int builder_area_spawners { get; set; }
        public string builder_area_sha256 { get; set; }

        /// <summary>Tamaño legible para la tarjeta ("340 KB").</summary>
        public string SizeText =>
            file_size >= 1048576 ? $"{file_size / 1048576f:0.0} MB" : $"{Math.Max(1, file_size / 1024)} KB";

        /// <summary>Fecha corta para la tarjeta. Si no se puede interpretar, se muestra tal cual vino.</summary>
        public string DateText
        {
            get
            {
                try { return DateTime.Parse(created_at).ToString("dd/MM/yyyy"); }
                catch { return created_at ?? ""; }
            }
        }
    }

    /// <summary>Cómo ordenar el listado. El nombre de la columna es el que entiende Supabase en `?order=`.</summary>
    public enum MarketSort { Recent, Downloads, Likes }

    internal static class MarketSortExt
    {
        public static string Column(this MarketSort s) => s switch
        {
            MarketSort.Downloads => "downloads.desc",
            MarketSort.Likes => "likes.desc",
            _ => "created_at.desc",
        };
    }
}
