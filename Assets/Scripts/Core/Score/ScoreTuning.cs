namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Skor cekirdeginin TUM sayilari burada. Degerler oneridir; ayarlanabilir.
    /// Baska hicbir dosyada sihirli sayi yok.
    /// </summary>
    public static class ScoreTuning
    {
        // --- Puan (yapimci ayarlar) ---
        public const double CoinPoints = 10;               // bir coin'in taban puani
        public const double DistancePointsPerMeter = 1;    // metre basina taban puan

        // --- Carpanlar (yapimci ayarlar) ---
        public const int BaseMultiplier = 1;               // near-miss yokken (ve vurusta) carpan
        public const int MultiplierStep = 1;               // her near-miss'te +1
        public const int MultiplierMax = 5;                // near-miss carpani ust siniri
        public const int FeverMultiplier = 2;              // Fever seviye 1 carpani (FeverMultiplierFor(1))
        // Toplam carpan tavani. Bugunku sabitlerle hic devreye girmez (en buyuk near-miss 5 x en buyuk Fever 4 = 20): zararsiz
        // emniyet; ileride carpan buyurse skor patlamasin diye durur.
        public const int TotalMultiplierCap = 20;
        public const int DoubleCoinFactor = 2;             // cift coin guclendiricisi

        // --- Flow / Fever (yapimci ayarlar) ---
        // Denge (bot coin dizileriyle olculdu; FeverBalanceTests): guclu bot ~5 coin/sn topluyor,
        // seriler cok uzun (medyan 60-100 coin). Kademeli kapasite: ilk Fever FlowCapacityCoins (75), ikinci
        // FlowCapacitySecondCoins (110), sonra her Fever'da +FlowCapacityStepCoins (10), en cok FlowCapacityMaxCoins (115):
        // 75, 110, 115. Olumde / yeni kosuda ilk degere doner. Ilk kapasite 100 -> 75: coin koreografisinde coin'ler risk
        // yolunda (yay, kacis); coin izleyen botla ilk Fever 100'de hedefin (15-35 sn) disinda kaldi (FeverBalanceTests).
        // Hedef (bot olcumu): tipik oyuncu (coin %50) ilk Fever ~35-60 sn, guclu oyuncu 15-35 sn; Fever'da <= %30, aralik >= 25 sn.
        public const int FlowCapacityCoins = 75;           // ilk Fever icin coin sayisi
        public const int FlowCapacitySecondCoins = 110;    // ikinci Fever icin coin sayisi
        public const int FlowCapacityStepCoins = 10;       // her Fever'dan sonra kapasite artisi
        public const int FlowCapacityMaxCoins = 115;       // kapasite tavani
        public const double CoinStreakGapSeconds = 1.5;    // iki coin arasi bundan uzunsa seri kopar
        // Seri koparsa gosterge bu oranda kalir, kopus basina tek sefer. Ayar: 1,0 = erime yok (0,75 ve
        // periyodik erime seriyi kaciran oyuncuda Fever'i neredeyse imkansiz kiliyordu: sira atlayan bot ilk 60 sn'de %0).
        public const float FlowStreakBreakKeep = 1.0f;
        public const double FeverDurationSeconds = 8;      // Fever ilk suresi

        // --- Fever Boost (seviye 1..3, yigilan odul, emek ister) ---
        public const int FeverMaxLevel = 3;                 // Fever seviyesi 1..3
        public const int FeverRefillCoins = 44;             // Fever'da bir sonraki seviye icin ust uste coin (40: guclu botta L3 %23,5)
        public const double FeverLevelUpExtendSeconds = 3;  // seviye atlayinca bitis +3 sn (tavana dek)
        public const double FeverMaxTotalSeconds = 20;      // bir Fever'in toplam suresi tavani (yenilemeler dahil)
        public const double FlowCooldownSeconds = 6;        // Fever bitince Flow kilidi (bu surede dolum yok)
        public const double FeverMaxLevelBonusPoints = 500; // seviye 3'te gosterge yeniden dolunca sabit puan (carpansiz)
        public const double FeverWarningSeconds = 1;        // bitisten once yanip sonme uyarisi

        /// <summary>Fever skor carpani: seviye 0 -> 1, 1 -> 2, 2 -> 3, 3 -> 4 (FeverMaxLevel'de kiskac).</summary>
        public static int FeverMultiplierFor(int level)
        {
            if (level <= 0) return 1;
            if (level > FeverMaxLevel) level = FeverMaxLevel;
            return FeverMultiplier + (level - 1);
        }

        /// <summary>Fever hiz artisi (oran, hedef): seviye 0 -> 0, 1 -> 0,10, 2 -> 0,15, 3+ -> 0,20.</summary>
        public static float FeverSpeedBoostFor(int level)
        {
            if (level <= 0) return 0f;
            if (level == 1) return 0.10f;
            if (level == 2) return 0.15f;
            return 0.20f;
        }

        // --- Near-miss (yapimci ayarlar) ---
        public const float NearMissThreshold = 0.6f;       // birim; bu mesafe ve alti (>0) near-miss

        // --- Kayit ---
        public const int SaveSchemaVersion = 1;            // kalici veri sema surumu
        public const int SoundOnDefault = 1;               // kayit yokken ses acik
    }
}
