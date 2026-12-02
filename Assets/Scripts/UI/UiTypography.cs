namespace Bendrunner.UI
{
    /// <summary>
    /// Tipografik hiyerarsi TEK yerde. Her deger bir FONT PIKSELI KATI (k): yazi boyutu = 11 x k kanvas birimi
    /// (HudFonts.Size). 1080 genislikli tuvalde 1 font pikseli k birim; dunya sanat pikseli 6 birimdir.
    /// Sira (buyukten kucuge): menu basligi > buyuk dugme/skor > baslik/toast > coin/deger > kucuk dugme/alt yazi > etiket.
    /// </summary>
    public static class UiTypography
    {
        public const int MenuTitle = 12;    // 132: "Zefi Skies" (kivrik, krem + konturlu)
        public const int ButtonBig = 9;     // 99: Play, Resume, Again
        public const int Score = 9;         // 99: HUD skoru (en buyuk sayi)
        public const int Heading = 8;       // 88: panel basliklari (Run over, Paused)
        public const int Toast = 8;         // 88: SPEED!
        public const int Coin = 7;          // 77: HUD coin sayisi
        public const int Value = 7;         // 77: oyun sonu degerleri
        public const int Record = 7;        // 77: New record!
        public const int ButtonSmall = 6;   // 66: Sound, Exit, Menu
        public const int Caption = 6;       // 66: Best, x2 Close
        public const int Label = 5;         // 55: FLOW / FEVER, satir etiketleri

        /// <summary>Baslik yayi: tum yazinin kapsadigi aci (derece). Kemer: orta yuksek, uclar asagida.</summary>
        public const float TitleBendDegrees = 34f;

        /// <summary>Baslik harflerinin yay teget acisina orani (CurvedText.LetterTilt): 0 = harfler dik, kemer yalniz dikey konum (secildi: egik piksel harf kenarda tirtik uretir, 1 ve 0,5 ile karsilastirildi).</summary>
        public const float TitleLetterTilt = 0f;

        public static readonly int[] All =
        {
            MenuTitle, ButtonBig, Score, Heading, Toast, Coin, Value, Record, ButtonSmall, Caption, Label
        };
    }
}
