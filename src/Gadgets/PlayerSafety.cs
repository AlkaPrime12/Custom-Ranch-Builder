using System;
using UnityEngine;

namespace SlimeCorralSpawn.Gadgets
{
    /// <summary>
    /// Aterrizaje seguro al salir del vuelo libre (cápsula + anillos, portado de 2.1).
    /// Evita quedar atrapado en geometría ("backrooms").
    /// </summary>
    internal static class PlayerSafety
    {
        private const float Radio = 0.45f;
        private const float MediaAltura = 0.9f;
        private const float AlcanceAbajo = 400f;
        private const float AlcanceArriba = 60f;

        public static Vector3 SafeLanding(Vector3 deseado, Vector3 respaldo)
        {
            try
            {
                if (Libre(deseado) && TieneSueloCerca(deseado)) return deseado;

                Vector3 p;
                if (SueloDebajo(deseado, out p) && Libre(p)) return p;

                for (float dy = 2f; dy <= AlcanceArriba; dy += 2f)
                {
                    Vector3 arriba = deseado + Vector3.up * dy;
                    if (!Libre(arriba)) continue;
                    if (SueloDebajo(arriba, out p) && Libre(p)) return p;
                    return arriba;
                }

                for (float r = 3f; r <= 40f; r += 3f)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI * 0.25f;
                        Vector3 cand = deseado + new Vector3(Mathf.Cos(a) * r, 1.5f, Mathf.Sin(a) * r);
                        if (!Libre(cand)) continue;
                        if (SueloDebajo(cand, out p) && Libre(p)) return p;
                    }
                }

                ModEntry.LogInfo("[Safety] no se encontro suelo cerca — volviendo al punto de partida.");
                return respaldo;
            }
            catch (Exception ex)
            {
                ModEntry.LogErrorOnce("PlayerSafety.SafeLanding", ex);
                return respaldo;
            }
        }

        private static bool Libre(Vector3 p)
        {
            try
            {
                Vector3 a = p + Vector3.up * (Radio + 0.05f);
                Vector3 b = p + Vector3.up * (MediaAltura * 2f - Radio);
                return !Physics.CheckCapsule(a, b, Radio, ~0, QueryTriggerInteraction.Ignore);
            }
            catch { return true; }
        }

        private static bool SueloDebajo(Vector3 p, out Vector3 res)
        {
            res = p;
            try
            {
                RaycastHit hit;
                if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out hit, AlcanceAbajo, ~0,
                                    QueryTriggerInteraction.Ignore))
                {
                    res = hit.point + Vector3.up * 0.15f;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TieneSueloCerca(Vector3 p)
        {
            try
            {
                return Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out _, AlcanceAbajo, ~0,
                                       QueryTriggerInteraction.Ignore);
            }
            catch { return true; }
        }
    }
}
