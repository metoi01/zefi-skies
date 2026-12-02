using System;

namespace Bendrunner.Core.Input
{
    /// <summary>
    /// Tek parmaklik kaydirma/dokunma tanıyıcı. Parmak hareketi basina en cok 1 komut verir.
    /// Y ekseni piksel ve Unity ekran koordinatidir: yukari = Y artar.
    /// </summary>
    public sealed class SwipeRecognizer
    {
        bool _active;
        bool _fired;
        float _startX;
        float _startY;
        double _startTime;

        public InputCommand Feed(PointerSample s, float screenW, float screenH)
        {
            switch (s.Phase)
            {
                case PointerPhase.Began:
                    _active = true;
                    _fired = false;
                    _startX = s.X;
                    _startY = s.Y;
                    _startTime = s.Time;
                    return InputCommand.None;

                case PointerPhase.Moved:
                {
                    if (!_active || _fired) return InputCommand.None;
                    float dx = s.X - _startX;
                    float dy = s.Y - _startY;
                    float ax = Math.Abs(dx);
                    float ay = Math.Abs(dy);
                    // Baskin eksen kazanir; esit olursa dikey (kasitli, belgelenmis).
                    bool horizontal = ax > ay;
                    float dominant = horizontal ? ax : ay;
                    if (dominant < InputTuning.SwipeThreshold(screenW, screenH)) return InputCommand.None;

                    _fired = true;
                    if (horizontal) return dx > 0f ? InputCommand.LaneRight : InputCommand.LaneLeft;
                    return dy > 0f ? InputCommand.Jump : InputCommand.Slide;
                }

                case PointerPhase.Ended:
                {
                    if (!_active) return InputCommand.None;
                    _active = false;
                    if (_fired) return InputCommand.None;

                    float dx = s.X - _startX;
                    float dy = s.Y - _startY;
                    bool quick = s.Time - _startTime <= InputTuning.TapMaxSeconds;
                    bool still = dx * dx + dy * dy < InputTuning.TapSlopPixels * InputTuning.TapSlopPixels;
                    return quick && still ? InputCommand.Tap : InputCommand.None;
                }

                default: // Canceled
                    _active = false;
                    return InputCommand.None;
            }
        }
    }
}
