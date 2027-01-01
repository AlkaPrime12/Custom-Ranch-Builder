using HarmonyLib;
using UnityEngine;
using Il2CppGadget = Il2CppMonomiPark.SlimeRancher.World.Gadget;
using Il2CppGadgetItem = Il2CppMonomiPark.SlimeRancher.Player.PlayerItems.GadgetItem;

namespace SlimeCorralSpawn.Gadgets
{
    public static class GadgetPlacementHelper
    {
        private static Il2CppGadgetItem _activeItem;
        private static float _appliedSurplus;
        private static int _heightFrame = -1;
        private static bool _loggedNeedConfig;

        public static float ManualHeightOffset => Placement.PlacementHeightInput.Offset;
        public static bool CustomActive => ModSettings.CustomGadgetPlacement;

        public static void SetActiveItem(Il2CppGadgetItem item) => _activeItem = item;

        internal static void CloseEmptyGrid()
        {
            try
            {
                var items=Il2Cpp.SceneContext.Instance?.Player?.GetComponentInChildren<Il2CppMonomiPark.SlimeRancher.Player.PlayerItems.PlayerItemController>(true);
                if(!items || !items._playerState || items._playerState.InVacMode || items._playerState.GadgetModeActive?.Value!=true || !items.GadgetItem ||
                    items.GadgetItem.HasHeldGadget() || items.GadgetItem._holdingPickedUpGadget)return;
                items.ToggleItem(default);
                OnPlacementEnded();
            }
            catch(System.Exception ex){ModEntry.LogErrorOnce("Gadget.CloseGrid",ex);}
        }

        public static void Tick()
        {
            if(InputHelper.GetKeyDown(KeyCode.Escape) && !GadgetEditor.IsEditing && !SceneBuilder.SceneBuilderTool.IsActive &&
                !CustomSlimes.RanchNavigation.Active && Time.timeScale>0) CloseEmptyGrid();
            if (!CustomActive)
            {
                if (!_loggedNeedConfig && _activeItem != null)
                {
                    try
                    {
                        if (_activeItem.IsPlaceholderVisible)
                        {
                            _loggedNeedConfig = true;
                            ModEntry.Instance?.LoggerInstance.Msg("[SCS] Activa 'Colocación custom de gadgets' en F5 → Config.");
                        }
                    }
                    catch { }
                }
                return;
            }

            var item = GetActiveGadgetItem();
            if (item == null) return;
            ForcePlacementValid(item);
        }

        public static bool IsPlacingGadget()
        {
            if (!CustomActive) return false;
            var item = GetActiveGadgetItem();
            return item != null;
        }

        public static void ForcePlacementValid(Il2CppGadgetItem item)
        {
            if (!CustomActive || item == null) return;
            try
            {
                var tr = Traverse.Create(item);
                tr.Field("_isPlacementValid").SetValue(true);
                tr.Field("_isPlacementBlocked").SetValue(false);
            }
            catch
            {
                try { AccessTools.Method(item.GetType(), "SetGadgetPlacementValidity")?.Invoke(item, new object[] { true }); }
                catch { }
            }
        }

        /// <summary>Una sola vez por frame: input + offset incremental (no acumular Y varias veces).</summary>
        public static void ApplyHeightEndOfFrame(Il2CppGadgetItem item)
        {
            if (!CustomActive || item == null) return;
            if (Time.frameCount == _heightFrame) return;
            _heightFrame = Time.frameCount;

            Placement.PlacementHeightInput.TickGadget();

            float off = ManualHeightOffset;
            try
            {
                var g = item.GetPlaceholderGadget();
                if (g == null) return;

                var p = g.transform.position;
                if (Mathf.Abs(off) < 0.0001f)
                {
                    if (_appliedSurplus > 0.0001f)
                    {
                        p.y -= _appliedSurplus;
                        g.transform.position = p;
                        _appliedSurplus = 0f;
                    }
                    return;
                }

                float increment = off - _appliedSurplus;
                if (Mathf.Abs(increment) > 0.00001f)
                {
                    p.y += increment;
                    g.transform.position = p;
                }
                _appliedSurplus = off;
            }
            catch { }
        }

        public static void OnPlacementEnded()
        {
            Placement.PlacementHeightInput.Reset();
            _appliedSurplus = 0f;
            _activeItem = null;
            _heightFrame = -1;
        }

        public static Il2CppGadgetItem GetActiveGadgetItem()
        {
            if (_activeItem != null && IsPlaceholderVisible(_activeItem)) return _activeItem;
            if (!ReferenceEquals(_activeItem, null)) OnPlacementEnded();
            return null;
        }

        internal static bool IsPlaceholderVisible(Il2CppGadgetItem item)
        {
            try
            {
                if (!item || !item.isActiveAndEnabled || !item.IsPlaceholderVisible || !item.HasHeldGadget()) return false;
                var gadget = item.GetPlaceholderGadget();
                return gadget && gadget.gameObject.activeInHierarchy;
            }
            catch { return false; }
        }

        public static void DrawHud()
        {
            if (Time.timeScale <= 0 || GadgetEditor.FreeCamActive || SceneBuilder.SceneBuilderTool.IsActive || !IsPlacingGadget()) return;
            CustomSlimes.RanchScreen.BuildOverlay.Show(string.Format(Loc.T("gadget_height_hud"), ManualHeightOffset.ToString("+0.0;-0.0;0.0")));
        }
    }
}
