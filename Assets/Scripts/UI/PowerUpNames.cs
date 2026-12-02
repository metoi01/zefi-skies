namespace Bendrunner.UI
{
    /// <summary>
    /// Guclendirici adlari (HUD toast'i). GECICI: UiStrings sinifindan ayri tutuluyor (metin cakismasi olmasin
    /// diye); ileride UiStrings'e tasinacak.
    /// </summary>
    public static class PowerUpNames
    {
        public const string Shield = "Shield";
        public const string DoubleCoins = "Double Coins";
        public const string HighJump = "High Jump";
        public const string Magnet = "Magnet";

        public static string For(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return Shield;
                case PowerUpKind.CoinsDoubled: return DoubleCoins;
                case PowerUpKind.HighJump: return HighJump;
                default: return Magnet;
            }
        }
    }
}
