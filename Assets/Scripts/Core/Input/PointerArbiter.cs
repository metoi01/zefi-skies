namespace Bendrunner.Core.Input
{
    /// <summary>
    /// Unity Input.simulateMouseWithTouches dokunusu fare olarak da bildirir (cift tetik).
    /// Dokunma varken fare orneklerini yok sayar.
    /// </summary>
    public static class PointerArbiter
    {
        public static bool Accept(bool fromTouch, int activeTouchCount)
        {
            return fromTouch || activeTouchCount <= 0;
        }
    }
}
