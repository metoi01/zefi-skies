namespace Bendrunner.Core.Input
{
    /// <summary>Oyun kodunun gordugu tek girdi dili (ham Input'a bakilmaz).</summary>
    public enum InputCommand
    {
        None,
        LaneLeft,
        LaneRight,
        Jump,
        Slide,
        Tap,
        /// <summary>Depodaki guclendiriciyi etkinlestir: cift dokunma ya da E tusu (yalniz kosu surerken uretilir).</summary>
        UsePowerUp
    }
}
