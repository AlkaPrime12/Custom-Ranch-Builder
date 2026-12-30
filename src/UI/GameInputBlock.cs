using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CharacterInput = Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCharacterInput;
using InputDirector = Il2CppMonomiPark.SlimeRancher.Input.InputDirector;

namespace SlimeCorralSpawn.UI
{
    /// <summary>
    /// Retiene el mapa de juego sin tocar UI/pausa. Cada dueño puede dejar pasar mirada y/o movimiento
    /// (WASD) mientras el resto de acciones (vacpack, saltar menús, etc.) sigue cortado.
    /// </summary>
    internal static class GameInputBlock
    {
        private struct Policy
        {
            public bool Look;
            public bool Move;
        }

        private sealed class ActionState
        {
            public InputAction Action;
            public bool Suppressed;
        }

        private static readonly Dictionary<string, Policy> _owners = new Dictionary<string, Policy>();
        private static readonly List<ActionState> _actions = new List<ActionState>();
        private static readonly HashSet<IntPtr> _lookActions = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _moveActions = new HashSet<IntPtr>();
        private static InputActionMap _map;
        private static bool _lookResolved;
        private static bool _moveResolved;
        private static bool _allowLook;
        private static bool _allowMove;
        private static int _nextLookProbe;
        private static int _nextPolicyAudit;
        public static bool Blocked => _owners.Count != 0;

        public static void Want(string who, bool want, bool allowLook = false, bool allowMove = false)
        {
            bool changed;
            if (!want) changed = _owners.Remove(who);
            else
            {
                var policy = new Policy { Look = allowLook, Move = allowMove };
                changed = !_owners.TryGetValue(who, out var previous)
                    || previous.Look != policy.Look
                    || previous.Move != policy.Move;
                if (changed) _owners[who] = policy;
            }
            if (!want && !changed) return;
            if (!Blocked) { RestoreGameActions(); return; }
            Refresh(changed);
        }

        private static void Refresh(bool changed)
        {
            try
            {
                // No volver a habilitar gameplay debajo de la pausa o una UI del juego.
                if (Time.timeScale == 0f) return;
                var director = Il2Cpp.GameContext.Instance?.InputDirector;
                var map = director?._mainGame?.Map;
                if (map == null) return;
                if (_map == null || _map.Pointer != map.Pointer)
                {
                    DiscardMap();
                    _map = map;
                    var actions = map.actions;
                    for (int i = 0; i < actions.Count; i++)
                        _actions.Add(new ActionState { Action = actions[i] });
                    changed = true;
                }

                bool allowLook = true;
                bool allowMove = true;
                foreach (var policy in _owners.Values)
                {
                    allowLook &= policy.Look;
                    allowMove &= policy.Move;
                }
                if ((allowLook && !_lookResolved || allowMove && !_moveResolved)
                    && (changed || Time.frameCount >= _nextLookProbe))
                {
                    _nextLookProbe = Time.frameCount + 60;
                    if (ResolveKeepActions(director, allowLook, allowMove)) changed = true;
                }
                if (!changed && ((_allowLook || _allowMove) ? Time.frameCount < _nextPolicyAudit : !map.enabled)) return;
                _nextPolicyAudit = Time.frameCount + 15;
                foreach (var state in _actions)
                {
                    bool keep = (allowLook && (_lookActions.Contains(state.Action.Pointer) || NameLooks(state.Action, true)))
                             || (allowMove && (_moveActions.Contains(state.Action.Pointer) || NameMoves(state.Action)));
                    if (keep)
                    {
                        if (state.Suppressed) state.Action.Enable();
                        state.Suppressed = false;
                    }
                    else if (state.Action.enabled)
                    {
                        state.Action.Disable();
                        state.Suppressed = true;
                    }
                }
                _allowLook = allowLook && _lookResolved;
                _allowMove = allowMove && _moveResolved;
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GameInputBlock.Refresh", ex); }
        }

        private static bool ResolveKeepActions(InputDirector director, bool wantLook, bool wantMove)
        {
            var input = Il2Cpp.SceneContext.Instance?.Player?.GetComponentInChildren<CharacterInput>(true);
            var controller = director.InputActionController;
            if (input == null || controller == null) return false;
            var actions = new Il2CppSystem.Collections.Generic.List<InputAction>();
            bool progressed = false;
            if (wantLook && !_lookResolved
                && input._lookHorizontal != null && input._lookVertical != null)
            {
                controller.GetInputActionFromEvent(input._lookHorizontal, actions);
                AddTo(_lookActions, actions);
                actions.Clear();
                controller.GetInputActionFromEvent(input._lookVertical, actions);
                AddTo(_lookActions, actions);
                actions.Clear();
                progressed = _lookResolved = _lookActions.Count != 0;
            }
            if (wantMove && !_moveResolved
                && input._moveHorizontal != null && input._moveVertical != null)
            {
                controller.GetInputActionFromEvent(input._moveHorizontal, actions);
                AddTo(_moveActions, actions);
                actions.Clear();
                controller.GetInputActionFromEvent(input._moveVertical, actions);
                AddTo(_moveActions, actions);
                progressed = (_moveResolved = _moveActions.Count != 0) || progressed;
            }
            return progressed;
        }

        private static bool NameLooks(InputAction action, bool look)
        {
            try
            {
                string n = action?.name;
                if (string.IsNullOrEmpty(n)) return false;
                if (look) return n.IndexOf("Look", System.StringComparison.OrdinalIgnoreCase) >= 0
                               || n.IndexOf("Camera", System.StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { }
            return false;
        }

        private static bool NameMoves(InputAction action)
        {
            try
            {
                string n = action?.name;
                if (string.IsNullOrEmpty(n)) return false;
                return n.IndexOf("Move", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Jump", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Sprint", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Walk", System.StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { }
            return false;
        }

        private static void AddTo(HashSet<IntPtr> set, Il2CppSystem.Collections.Generic.List<InputAction> actions)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (action != null) set.Add(action.Pointer);
            }
        }

        private static void RestoreGameActions()
        {
            try
            {
                var map = Il2Cpp.GameContext.Instance?.InputDirector?._mainGame?.Map;
                if (Time.timeScale != 0f && CursorGuard.InGameplay && map != null && _map != null && map.Pointer == _map.Pointer)
                    foreach (var state in _actions)
                        if (state.Suppressed) state.Action.Enable();
            }
            catch (Exception ex) { ModEntry.LogErrorOnce("GameInputBlock.Restore", ex); }
            finally { DiscardMap(); }
        }

        private static void DiscardMap()
        {
            _map = null;
            _actions.Clear();
            _lookActions.Clear();
            _moveActions.Clear();
            _lookResolved = _moveResolved = _allowLook = _allowMove = false;
            _nextLookProbe = _nextPolicyAudit = 0;
        }

        public static void ReleaseAll()
        {
            _owners.Clear();
            if (_map != null) RestoreGameActions();
        }
    }
}
