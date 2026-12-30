using UnityEngine;
using Character = Il2CppMonomiPark.SlimeRancher.Player.CharacterController.SRCharacterController;

namespace SlimeCorralSpawn.SceneBuilder
{
    /// <summary>Temporary footing while a saved custom surface is loading around an arrival.</summary>
    internal static class TerrainLandingGuard
    {
        private const float WaitSeconds = 10f;
        private const float ProbeInterval = 0.14f;
        private const float SupportWidth = 8f;
        private static Vector3 _destination;
        private static float _until;
        private static float _nextProbe;
        private static bool _hasDestination;
        private static bool _confirmedGround;
        private static BoxCollider _support;

        internal static void BeginArrival(Vector3 destination)
        {
            if (_hasDestination && Time.realtimeSinceStartup < _until &&
                (_destination - destination).sqrMagnitude < 16f) return;
            Clear();
            _destination = destination;
            _hasDestination = true;
            _until = Time.realtimeSinceStartup + WaitSeconds;
        }

        internal static void Tick(float now, float initialLoadStarted, bool hasPendingTerrain)
        {
            bool loading = _hasDestination ? now < _until : now - initialLoadStarted < WaitSeconds;
            if (!loading || Gadgets.GadgetEditor.FreeCamActive)
            {
                RemoveSupport();
                return;
            }
            if (_confirmedGround || (!hasPendingTerrain && _support == null) || now < _nextProbe) return;
            _nextProbe = now + ProbeInterval;

            var player = Il2Cpp.SceneContext.Instance?.Player;
            if (player == null) return;
            var character = player.GetComponentInChildren<Character>();
            if (character == null || !character.isActiveAndEnabled) return;
            Vector3 position = character.Position;
            if (_hasDestination && (position - _destination).sqrMagnitude > 32f * 32f)
            {
                RemoveSupport();
                return;
            }

            if (HasGround(character, position))
            {
                _confirmedGround = true;
                RemoveSupport();
                return;
            }
            if (_support != null || !hasPendingTerrain || character.BaseVelocity.y > 1.5f ||
                !SceneBuilderManager.HasPendingTerrainNear(position)) return;

            int layer = SceneModelLibrary.SolidLayer();
            if (layer < 0) return;
            var platform = new GameObject("SCS_TerrainLoadSupport") { hideFlags = HideFlags.HideAndDontSave, layer = layer };
            platform.transform.position = position - Vector3.up * 0.32f;
            _support = platform.AddComponent<BoxCollider>();
            _support.size = new Vector3(SupportWidth, 0.3f, SupportWidth);
            Physics.SyncTransforms();
            if (!character.IsColliderValidForCollisions(_support)) RemoveSupport();
        }

        private static bool HasGround(Character character, Vector3 position)
        {
            var ray = new Ray(position + Vector3.up * 0.45f, Vector3.down);
            foreach (var hit in Physics.RaycastAll(ray, 1.35f, character.CollisionLayers.value, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider == _support || hit.normal.y < 0.4f) continue;
                if (character.IsColliderValidForCollisions(hit.collider)) return true;
            }
            return false;
        }

        private static void RemoveSupport()
        {
            if (_support != null)
            {
                _support.enabled = false;
                Object.Destroy(_support.gameObject);
            }
            _support = null;
        }

        internal static void Clear()
        {
            RemoveSupport();
            _hasDestination = false;
            _confirmedGround = false;
            _until = _nextProbe = 0f;
        }
    }
}
