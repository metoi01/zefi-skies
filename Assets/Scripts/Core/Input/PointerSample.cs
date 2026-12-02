namespace Bendrunner.Core.Input
{
    public enum PointerPhase
    {
        Began,
        Moved,
        Ended,
        Canceled
    }

    /// <summary>
    /// Tek bir parmak/fare olcumu. Koordinatlar piksel, Unity ekran koordinatidir:
    /// orijin sol-alt, Y yukari dogru artar. Time saniye (ornegin Time.realtimeSinceStartupAsDouble).
    /// </summary>
    public readonly struct PointerSample
    {
        public readonly PointerPhase Phase;
        public readonly float X;
        public readonly float Y;
        public readonly double Time;

        public PointerSample(PointerPhase phase, float x, float y, double time)
        {
            Phase = phase;
            X = x;
            Y = y;
            Time = time;
        }
    }
}
