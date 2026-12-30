using System;
using UnityEngine;

namespace SlimeCorralSpawn
{
    /// <summary>
    /// Modo creativo BetterBuild-like: costo 0, fly solo a pedido (tecla F / bind), RMB sale.
    /// No entra en fly por accidente ni reutiliza teclas del juego.
    /// </summary>
    internal static class CreativeMode
    {
        private const string Pref = "scs_creative";
        private static int _on = -1;
        internal static bool? Shared;

        public static bool Enabled
        {
            get { if(Shared.HasValue)return Shared.Value; if (_on < 0) { try { _on = PlayerPrefs.GetInt(Pref, 0); } catch { _on = 0; } } return _on != 0; }
            set
            {
                if(Shared.HasValue)return;
                _on = value ? 1 : 0;
                try { PlayerPrefs.SetInt(Pref, _on); PlayerPrefs.Save(); } catch { }
                // Al activar creativo: costos a 0. Al desactivar: restaurar precios reales (no el modo test 1 NB).
                if (value)
                {
                    UI.StructureManager.DebugOneNewbuck = false;
                    Placement.PlotDefinitions.DebugOneNewbuck = false;
                    Houses.HouseManager.DebugOneNewbuck = false;
                }
            }
        }

        /// <summary>Costo efectivo: 0 en creativo, 1 en test, real en normal.</summary>
        public static int ApplyCost(int realCost)
        {
            if (Enabled) return 0;
            if (UI.StructureManager.DebugOneNewbuck) return 1;
            return realCost;
        }

        public static bool IsFree => Enabled;
    }
}
