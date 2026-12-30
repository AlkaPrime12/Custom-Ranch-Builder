using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>Deslizamiento sobre la cara: ↑/↓ a lo largo, ←/→ a lo ancho. Una lectura por frame.</summary>
    public static class PlacementHeightInput
    {
        public static float Offset { get; private set; }
        public static float Across { get; private set; }
        private static int _lastInputFrame = -1;

        private const float ModBuildSpeed = 5f;
        private const float GadgetSpeed = 1.35f;

        public static void Reset() { Offset = 0f; Across = 0f; }

        public static void TickModBuild() => TickInternal(ModBuildSpeed);

        public static void TickGadget() => TickInternal(GadgetSpeed);

        private static void TickInternal(float speed)
        {
            if (Time.frameCount == _lastInputFrame) return;
            _lastInputFrame = Time.frameCount;

            float along = 0f, across = 0f;
            if (InputHelper.GetKey(KeyCode.UpArrow)) along += 1f;
            if (InputHelper.GetKey(KeyCode.DownArrow)) along -= 1f;
            if (InputHelper.GetKey(KeyCode.RightArrow)) across += 1f;
            if (InputHelper.GetKey(KeyCode.LeftArrow)) across -= 1f;
            float step = speed * Time.deltaTime;
            if (along != 0f) Offset += along * step;
            if (across != 0f) Across += across * step;

            if (InputHelper.GetKeyDown(KeyCode.PageUp)) Offset += 0.25f;
            if (InputHelper.GetKeyDown(KeyCode.PageDown)) Offset -= 0.25f;
            if (InputHelper.GetKeyDown(KeyCode.Home)) { Offset = 0f; Across = 0f; }
        }
    }
}
