using Bendrunner.Core.Chunks;

namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Guclendirici magazasi sayilarinin TEK yeri. Asagidaki sayilar "denge ayari"dir: olcumle degisir
    /// (ortalama kosu coin'i icin FeverBalanceTests bot olcumune bakin); yapimci ayarlar.
    /// Satin alma 1 adettir; depoda en cok PowerUpInventory.MaxPerKind adet durur.
    /// </summary>
    public static class ShopTuning
    {
        /// <summary>Denge ayari: Miknatis (7 sn) fiyati, coin.</summary>
        public const int MagnetPrice = 150;

        /// <summary>Denge ayari: Cift Coin (8 sn) fiyati, coin.</summary>
        public const int CoinsDoubledPrice = 250;

        /// <summary>Denge ayari: Yuksek ziplama / "Jump" (6 sn) fiyati, coin.</summary>
        public const int JumpPrice = 200;

        /// <summary>Denge ayari: Kalkan / "Invincible" (5 sn) fiyati, coin.</summary>
        public const int InvinciblePrice = 300;

        /// <summary>Bir turun fiyati (coin); bilinmeyen tur icin int.MaxValue (satin alinamaz).</summary>
        public static int Price(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return InvinciblePrice;
                case PowerUpKind.CoinsDoubled: return CoinsDoubledPrice;
                case PowerUpKind.HighJump: return JumpPrice;
                case PowerUpKind.Magnet: return MagnetPrice;
                default: return int.MaxValue;
            }
        }
    }
}
