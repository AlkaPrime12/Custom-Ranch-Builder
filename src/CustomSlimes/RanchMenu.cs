using System;
using Starlight;
using Starlight.Enums;
using Starlight.Storage;
using Starlight.Utils;
using UnityEngine;

namespace SlimeCorralSpawn.CustomSlimes
{
    // Starlight discovers StarlightMenu subclasses, injects them and owns the canvas + controller.
    public sealed class RanchMenu : StarlightMenu
    {
        public new static MenuIdentifier GetMenuIdentifier() =>
            new("crb.menu", StarlightMenuFont.Native, StarlightMenuTheme.Nature, "CustomRanchBuilder", true, true);

        public new static GameObject GetMenuRootObject()
        {
            var root = new GameObject("CustomRanchBuilderMenu");
            var rect = root.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            return root;
        }

        protected override bool inGameOnly => true;
        protected override void OnAwake()
        {
            // Pause through Starlight's scene loader only. The builder owns no vanilla
            // pause display handle for PauseMenuDirector to close on resume.
            openActions = new[] { MenuActions.PauseGameFalse, MenuActions.HideMenus, MenuActions.OverrideInput };
            closeActions = new[] { MenuActions.UnPauseGameFalse, MenuActions.UnHideMenus,
                MenuActions.DeOverrideInput, MenuActions.EnableInput };
        }

        protected override void OnOpen()
        {
            try
            {
                var font = StarlightMenuFont.Native.GetFontTheme();
                try { font = currentFontTheme ?? font; } catch (System.Collections.Generic.KeyNotFoundException) { }
                RanchScreen.Opened(this, currentTheme, font);
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("NativeMenu.Build", ex); RanchNavigation.Fail(); }
        }

        public override void OnCloseUIPressed() { if(!isOpen)return; if(!RanchScreen.Ready){Close();return;} RanchScreen.Back(); }
        protected override void OnClose() => RanchScreen.Closed();
        protected override void OnUpdate(){
            try{RanchScreen.Animate();}
            catch(Exception e){ModEntry.LogErrorOnce("NativeMenu.Update",e);RanchNavigation.Fail();}
        }
    }

    // Defer mode transitions until after Unity's current IMGUI or selectable callback.
    internal static class RanchNavigation
    {
        internal enum Source { Home, House, Tab, Draft, Scene, Browse, Finish, Groups, Maps, Brush, Naming, Intercom, MoveStation, Tone, MapNode }
        internal static Source From { get; private set; }
        private static Source? _open;
        private static Action _resume;
        private static int _frame;
        internal static bool Active { get; private set; }

        internal static bool Request(Source from)
        {
            if (Active || _open.HasValue) return true;
            try
            {
                if (MenuEUtil.GetMenu<RanchMenu>() == null || MenuEUtil.isAnyMenuOpen) return false;
                _open = from;
                return true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("NativeMenu.Request", ex); return false; }
        }

        internal static void AfterClose(Action resume)
        {
            UI.GameInputBlock.Want("crbNative",false);
            Active = false;MissionRegions.Editing=null;
            _resume = resume;
            _frame = Time.frameCount;
        }

        internal static void Reset()
        {
            UI.GameInputBlock.Want("crbNative",false);
            if (Active) MenuEUtil.GetMenu<RanchMenu>()?.Close();
            Active = false;
            _resume = null;
            _open = null;
            From = Source.Home;MissionRegions.Editing=null;
        }

        private static bool failed;
        internal static void Fail()=>failed=true;
        internal static bool Tick()
        {
            if(failed){
                failed=false;
                try{Reset();}finally{
                    if(PaintTool.Active)PaintTool.Stop();
                    ModEntry.ReleaseEverythingForPause();
                    RanchScreen.BuildOverlay.Reset();
                }
                return true;
            }
            if (Active)
            {
                var current = MenuEUtil.GetMenu<RanchMenu>();
                if (current == null || !current.isOpen) { Reset(); return false; }
                UI.GameInputBlock.Want("crbNative",true);
                UI.CursorGuard.Free();
                if(Application.isFocused && UI.PlotsMenuUI.Binding==null && !MenuEUtil.isAnyPopUpOpen &&
                    GamepadHelper.MenuHold){current.Close();return true;}
                // Open and Close cannot run in the same Starlight frame. Fail back on the next tick.
                if(From==Source.Brush && (InputHelper.GetKeyDown(KeyCode.Escape)||ModKeybinds.IsDown(ModAction.PaintTool))){
                    PaintTool.Stop();current.Close();return true;
                }
                if (!RanchScreen.Ready || (UI.PlotsMenuUI.Binding==null && !MenuEUtil.isAnyPopUpOpen && ModKeybinds.IsDown(ModAction.OpenMenu)))
                    current.Close();
                return true;
            }
            if (_resume != null)
            {
                if (!UI.CursorGuard.InGameplay) { _resume = null; return false; }
                if (_frame == Time.frameCount || Time.timeScale == 0f) return true;
                var next = _resume;
                _resume = null;
                next();
                return true;
            }
            if (!_open.HasValue) return false;
            From = _open.Value;
            _open = null;
            if (!UI.CursorGuard.InGameplay || Time.timeScale == 0f) return false;

            Gadgets.GadgetPlacementHelper.CloseEmptyGrid();
            if (From == Source.Draft)
            {
                if (!Spawners.SpawnerMenuUI.IsOpen) return false;
                Spawners.SpawnerMenuUI.SuspendForSlimes();
            }
            else if(From!=Source.Browse && From!=Source.Finish && From!=Source.Tone && From!=Source.Groups && From!=Source.Brush && From!=Source.Naming)
            {
                UI.PlotsMenuUI.CloseMenu();
                UI.PlotsMenuUI.ForceRestoreGameInput();
                if (SceneBuilder.SceneBuilderTool.ToolOpen) SceneBuilder.SceneBuilderTool.CloseEditor();
                if (SceneBuilder.SectionStampTool.Active) SceneBuilder.SectionStampTool.Cancel();
            }
            if(From!=Source.Brush && PaintTool.Active)PaintTool.Stop();
            if(From==Source.Brush){UI.GameInputBlock.Want("paint",false);UI.CursorGuard.Free();}
            UI.VirtualCursor.Tick(false);
            var menu = MenuEUtil.GetMenu<RanchMenu>();
            try
            {
                menu?.Open();
                Active = menu != null && menu.isOpen;
                if (Active) return true;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("NativeMenu.Open", ex); }
            if (From == Source.Draft) Spawners.SpawnerMenuUI.ResumeFromSlimes(null);
            else SceneBuilder.SceneBuilderTool.SetNotice(Loc.Native("Menú de Starlight no disponible","Starlight menu unavailable"));
            return true;
        }
    }
}
