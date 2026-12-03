namespace Bendrunner.UI
{
    /// <summary>
    /// Oyun ici TUM metinler tek yerde (Ingilizce). Yalniz ASCII: piksel yazi tipinin ASCII takimi yeter,
    /// Turkce karakter (c g i I o s u noktali/kuyruklu) bu dosyada OLMAZ (UiStringsTests denetler).
    /// Bicim dizileri ("Best: {0}") string.Format ile doldurulur; sayilar UiKit.FormatInt ile.
    /// </summary>
    public static class UiStrings
    {
        public const string Title = "Zefi Skies";

        // --- Menu
        public const string Play = "Play";
        public const string SoundOn = "Sound: On";
        public const string SoundOff = "Sound: Off";
        public const string BestFormat = "Best: {0}";
        public const string Exit = "Exit";
        public const string Shop = "Shop";

        // --- Magaza (guclendirici satin alma)
        public const string Back = "Back";
        public const string Buy = "Buy";
        public const string BuyMax = "Max";
        public const string Selected = "Selected";
        public const string OwnedFormat = "Owned: {0}";
        // Ipucu uc durum: hic esya yok + hicbirine yetmiyor (Empty), hic esya yok + alinabilir (Buy), esya var (Select).
        // Uzun olan (Empty) elle iki dengeli satira bolunur: telefonda (390 px) kendiliginden kirilsa son satir tek kelime kalirdi
        // (ShopViewTests her olcekte satirlari ve yetim kelimeyi olcer).
        public const string ShopHintEmpty = "Collect coins in a run\nto buy power-ups";
        public const string ShopHintBuy = "Buy a power-up to start";
        public const string ShopHintSelect = "Tap one you own to pick it";
        public const string ShopUseInfo = "Use in a run: double-tap or E";
        public const string EffectMagnet = "Pulls coins to you";
        public const string EffectDoubleCoins = "Coins count twice";
        public const string EffectHighJump = "Jump much higher";
        public const string EffectShield = "Ignore obstacles";

        // --- HUD
        public const string Flow = "FLOW";
        public const string Fever = "FEVER";
        public const string SpeedToast = "SPEED!";
        public const string NearMissFormat = "x{0} Close";

        // --- Grumbo (sersemleme): ekran alt kenari tek satir
        public const string GrumboClose = "Grumbo is close!";
        public const string GrumboShookOff = "Shook him off!";
        /// <summary>Oyun sonu basligi, Grumbo yakaladiysa (RunSession.LastEndCause == Caught).</summary>
        public const string GrumboCaught = "Grumbo caught you!";

        // --- Guclendirici adlari
        public const string PowerShield = "Shield";
        public const string PowerDoubleCoins = "Double Coins";
        public const string PowerHighJump = "High Jump";
        public const string PowerMagnet = "Magnet";

        // --- Oyun sonu
        public const string RunOver = "Run over";
        public const string Score = "Score";
        public const string Distance = "Distance";
        public const string Coins = "Coins";
        public const string NewRecord = "New record!";
        public const string Again = "Again";
        public const string DistanceFormat = "{0} m";

        // --- Duraklat
        public const string Paused = "Paused";
        public const string Resume = "Resume";
        public const string Menu = "Menu";
        public const string Music = "Music";
        public const string Sfx = "SFX";
        public const string VolumePercentFormat = "{0}%";

        /// <summary>Oyun sonu basligi nedene gore: Caught -> "Grumbo caught you!", digerleri "Run over".</summary>
        public static string RunOverTitle(Bendrunner.Core.Chase.RunEndCause cause)
        {
            return cause == Bendrunner.Core.Chase.RunEndCause.Caught ? GrumboCaught : RunOver;
        }

        public static string SoundLabel(bool on)
        {
            return on ? SoundOn : SoundOff;
        }

        /// <summary>Ses seviyesi (0..1) yuzde metni: 0,7 -> "70%".</summary>
        public static string VolumePercent(float volume01)
        {
            return string.Format(VolumePercentFormat, (int)System.Math.Round(volume01 * 100f));
        }

        public static string Best(int best)
        {
            return string.Format(BestFormat, UiKit.FormatInt(best));
        }

        /// <summary>Magaza kartindaki adet: 3 -> "Owned: 3".</summary>
        public static string Owned(int count)
        {
            return string.Format(OwnedFormat, UiKit.FormatInt(count));
        }

        /// <summary>Magaza kartinin tek satirlik etki metni.</summary>
        public static string Effect(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return EffectShield;
                case PowerUpKind.CoinsDoubled: return EffectDoubleCoins;
                case PowerUpKind.HighJump: return EffectHighJump;
                default: return EffectMagnet;
            }
        }

        public static string NearMiss(int multiplier)
        {
            return string.Format(NearMissFormat, multiplier);
        }

        // Fever Boost: HUD carpan yazisi ("FEVER" FlowLabel'da kucuk, carpan ayri ve skor boyutunda). L1 x2, L2 x3, L3 x4.
        // Onbellekli: karede ayirma yok.
        public const string FeverMultiplierFormat = "x{0}";
        private static readonly string[] FeverMultiplierLabels =
        {
            string.Format(FeverMultiplierFormat, 1),
            string.Format(FeverMultiplierFormat, Bendrunner.Core.Score.ScoreTuning.FeverMultiplierFor(1)),
            string.Format(FeverMultiplierFormat, Bendrunner.Core.Score.ScoreTuning.FeverMultiplierFor(2)),
            string.Format(FeverMultiplierFormat, Bendrunner.Core.Score.ScoreTuning.FeverMultiplierFor(3))
        };

        /// <summary>Fever carpan yazisi: 1 -> "x2", 2 -> "x3", 3 -> "x4" (0 -> "x1").</summary>
        public static string FeverMultiplierLabel(int level)
        {
            if (level < 0) level = 0;
            if (level >= FeverMultiplierLabels.Length) level = FeverMultiplierLabels.Length - 1;
            return FeverMultiplierLabels[level];
        }

        public static string DistanceMeters(int meters)
        {
            return string.Format(DistanceFormat, UiKit.FormatInt(meters));
        }
    }
}
