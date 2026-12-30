using System;

namespace SlimeCorralSpawn.SaveData
{
    /// <summary>Agrupa ráfagas de colocación sin perder el guardado si se alcanza el cooldown.</summary>
    internal struct SceneSaveSchedule
    {
        private bool _pending;
        private double _at, _deadline;

        internal void MarkDirty(double now)
        {
            if (!_pending) _deadline = now + 5.0;
            _pending = true;
            _at = Math.Min(now + 0.6, _deadline);
        }

        internal bool CanAttempt(double now, double lastSave)
        {
            if (!_pending || now < _at || now - lastSave < 5.0) return false;
            _at = now + 1.0; // limitar reintentos ante un fallo transitorio de disco
            return true;
        }

        internal void Clear() => _pending = false;
    }
}
