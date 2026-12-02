using System;

namespace Bendrunner.Core.Input
{
    /// <summary>
    /// "Niyet tahmini" (YALNIZ gorsel): parmak yatay kayarken, kaydirma esigine varmadan once yon ve
    /// esige yakinlik (0..1). Olu bolge (InputTuning.IntentDeadPixels) altinda 0: dokunma titremesi egilme yapmaz.
    /// Komut ateslenince, parmak kalkinca ya da dikey baskinsa 0. Esik SwipeRecognizer ile aynidir.
    /// </summary>
    public sealed class LaneIntentTracker
    {
        private bool _active;
        private float _startX, _startY;

        public int Dir { get; private set; }
        public float Amount01 { get; private set; }

        /// <summary>Ornegi isler; (Dir, Amount01) anlamli degistiyse true (olay yayilmali).</summary>
        public bool Feed(PointerSample s, float screenW, float screenH, bool commandFired)
        {
            int dir = 0;
            float amount = 0f;
            switch (s.Phase)
            {
                case PointerPhase.Began:
                    _active = true;
                    _startX = s.X;
                    _startY = s.Y;
                    break;
                case PointerPhase.Moved:
                    if (commandFired) { _active = false; break; }
                    if (!_active) break;
                    float dx = s.X - _startX;
                    float ax = Math.Abs(dx);
                    float ay = Math.Abs(s.Y - _startY);
                    if (ax <= ay) break;
                    float dead = InputTuning.IntentDeadPixels;
                    float thr = InputTuning.SwipeThreshold(screenW, screenH);
                    if (thr <= dead || ax <= dead) break;
                    amount = Math.Min(1f, (ax - dead) / (thr - dead));
                    dir = dx > 0f ? 1 : -1;
                    break;
                default: // Ended, Canceled
                    _active = false;
                    break;
            }
            return Set(dir, amount);
        }

        private bool Set(int dir, float amount)
        {
            if (dir == 0) amount = 0f;
            bool changed = dir != Dir || Math.Abs(amount - Amount01) > 0.01f || (amount == 0f && Amount01 != 0f);
            if (!changed) return false;
            Dir = dir;
            Amount01 = amount;
            return true;
        }
    }
}
