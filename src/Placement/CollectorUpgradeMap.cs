using System;
using Il2CppLandPlot = Il2Cpp.LandPlot;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Traduce "esta parcela quiere recolector de plorts" a la mejora CONCRETA que espera el juego.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ LA CAUSA DEL BUG, ENCONTRADA VOLCANDO LA API DEL JUEGO ★
    /// </para>
    /// <para>
    /// Reporte de Nexus (Dadayaka): <i>"los recolectores de plorts no aparecen en las parcelas custom de
    /// incinerador y estanque"</i>.
    /// </para>
    /// <para>
    /// La suposición era que esos prefabs no traen objeto recolector y por eso no había dónde
    /// engancharlo. Era falsa. El volcado del enum <c>LandPlot.Upgrade</c> mostró que el juego tiene
    /// <b>tres</b> mejoras distintas de recolector, no una:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><c>PLORT_COLLECTOR</c> (12) — el del corral.</description></item>
    ///   <item><description><c>PLORT_COLLECTOR_POND</c> (18) — el del estanque.</description></item>
    ///   <item><description><c>PLORT_COLLECTOR_INCINERATOR</c> (19) — el del incinerador.</description></item>
    /// </list>
    /// <para>
    /// El mod concedía siempre la 12. El estanque y el incinerador SÍ tienen su recolector en el prefab,
    /// pero colgado de la mejora 18 o 19: al conceder la 12, el <c>PlortCollectorUpgrader</c> no
    /// encontraba nada que activar y el recolector se quedaba invisible. No faltaba el objeto — se le
    /// estaba pidiendo la llave equivocada.
    /// </para>
    /// <para>
    /// Vale la pena anotar cómo se encontró: la hipótesis a ojo era la equivocada, y el volcado por
    /// reflexión sobre los ensamblados del juego lo resolvió en una pasada.
    /// </para>
    /// </remarks>
    internal static class CollectorUpgradeMap
    {
        /// <summary>
        /// Mejora de recolector que corresponde a un tipo de parcela.
        /// </summary>
        /// <returns>La mejora, o <c>NONE</c> si ese tipo de parcela no lleva recolector.</returns>
        internal static Il2CppLandPlot.Upgrade For(PlotType tipo) => tipo switch
        {
            PlotType.Pond => Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_POND,
            PlotType.Incinerator => Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_INCINERATOR,

            // El corral es el caso original y el único que funcionaba.
            PlotType.Corral => Il2CppLandPlot.Upgrade.PLORT_COLLECTOR,

            // Jardín, gallinero, silo y casa no tienen recolector de plorts. Devolver NONE y no
            // "por las dudas PLORT_COLLECTOR" es deliberado: conceder una mejora que la parcela no
            // admite es justamente lo que producía el bug al revés.
            _ => Il2CppLandPlot.Upgrade.NONE,
        };

        /// <summary>True si ese tipo de parcela puede llevar recolector.</summary>
        internal static bool Supports(PlotType tipo) => For(tipo) != Il2CppLandPlot.Upgrade.NONE;

        /// <summary>
        /// ¿Esta mejora es "un recolector de plorts", sea de la variante que sea?
        /// </summary>
        /// <remarks>
        /// Hace falta porque por todo el mod hay comprobaciones del estilo
        /// <c>HasUpgrade(PLORT_COLLECTOR)</c> que ahora tienen que reconocer las tres variantes. Si no,
        /// el recolector del estanque aparecería pero el mod no lo cablearía ni le guardaría el contenido.
        /// </remarks>
        internal static bool IsCollector(Il2CppLandPlot.Upgrade up)
            => up == Il2CppLandPlot.Upgrade.PLORT_COLLECTOR
            || up == Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_POND
            || up == Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_INCINERATOR;

        /// <summary>
        /// True si la parcela tiene CUALQUIERA de las tres variantes de recolector.
        /// </summary>
        /// <remarks>
        /// Es el reemplazo directo de <c>lp.HasUpgrade(PLORT_COLLECTOR)</c> en todo el mod.
        /// </remarks>
        internal static bool HasAnyCollector(Il2CppLandPlot lp)
        {
            if (lp == null) return false;

            return HasSafe(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR)
                || HasSafe(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_POND)
                || HasSafe(lp, Il2CppLandPlot.Upgrade.PLORT_COLLECTOR_INCINERATOR);
        }

        private static bool HasSafe(Il2CppLandPlot lp, Il2CppLandPlot.Upgrade up)
        {
            // HasUpgrade tira NRE si el modelo de la parcela todavía no está listo, y eso pasa de
            // verdad durante la carga.
            try { return lp.HasUpgrade(up); }
            catch { return false; }
        }
    }
}
