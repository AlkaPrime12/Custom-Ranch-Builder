using System;
using System.Collections.Generic;
using Il2Cpp;
using Starlight.Utils;
using UnityEngine;

namespace SlimeCorralSpawn
{
    // Starlight materializes the group on every access. Share it between the
    // plot restore, spawner picker and mission editor until Prism changes it.
    internal static class RanchItems
    {
        private static IdentifiableType[] snapshot;
        private static float retry;

        internal static void Reset()
        {
            snapshot = null;
            CustomSlimes.ModelLabels.Clear();
            retry = 0;
            Plots.ContentPersistence.ClearCache();
            CustomSlimes.MissionItems.ClearSpeakers();
        }

        internal static IdentifiableType[] All()
        {
            if (snapshot is { Length: > 0 } && retry == 0) return snapshot;
            if (Time.realtimeSinceStartup < retry) return snapshot ?? Array.Empty<IdentifiableType>();
            retry = Time.realtimeSinceStartup + 3f;
            try
            {
                var registered = LookupEUtil.identifiableTypes;
                if (registered is { Length: > 0 })
                {
                    retry = 0;
                    return snapshot = registered;
                }
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("RanchItems.Lookup", ex); }
            // A slot can start restoring before Starlight has its save director.
            if (snapshot is { Length: > 0 }) return snapshot;
            var loaded = new List<IdentifiableType>();
            foreach (var item in Resources.FindObjectsOfTypeAll<IdentifiableType>())
                if (item != null) loaded.Add(item);
            return snapshot = loaded.ToArray();
        }
    }
}
