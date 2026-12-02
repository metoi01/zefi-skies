namespace Bendrunner.Theme
{
    /// <summary>
    /// Tema ve hiz hissi ayarlari. Hiz ONERILERI yapimci kararidir: DifficultyCurve ve PlayerTuning
    /// degismez; buradaki Suggested* sabitleri yalniz belgedir, kodda kullanilmaz.
    /// </summary>
    public static class ThemeTuning
    {
        /// <summary>Her tema bu kadar metre surer (10 m/sn'de 60 sn, 24 m/sn'de 25 sn).</summary>
        public const float MetersPerTheme = 600f;

        /// <summary>
        /// Gecis bolgesi: temanin son bu kadar metresinde hedef karisim 0 -> 1 mesafeyle ilerler
        /// (10 m/sn'de ~9 sn, 24 m/sn'de ~4 sn). Gercek karisim bu hedefi SoftSlowHeavy yayiyla izler.
        /// </summary>
        public const float TransitionMeters = 90f;

        /// <summary>Karisim bu kadar basamaga yuvarlanir; gok dokusu, bulut atlasi ve dunya mesh'leri yalniz basamak degisince yeniden boyanir.</summary>
        public const int BlendSteps = 16;

        /// <summary>Hiz kilometre taslari (Speed01): seviye 1..4.</summary>
        public static readonly float[] SpeedMilestones = { 0.25f, 0.5f, 0.75f, 1f };

        /// <summary>Speed01 kayan nokta payi: 1,0'a "neredeyse" varis da sayilir.</summary>
        public const float MilestoneEpsilon = 1e-4f;

        // ---- Hiz hissi ONERISI (yapimci karari) ----
        // Su an: 10 -> 24 m/sn, 180 sn smoothstep (DifficultyCurve). Smoothstep ilk ve son 30 sn'de neredeyse
        // duz: oyuncu ilk dakikada hizlanmayi pek hissetmez, sonra 3. dakikada tavana yapisir.
        // Oneri: rampa 210 sn (aralik 150-240), tavan 26 m/sn (aralik 24-28). Daha uzun rampa orta oyunu
        // uzatir, hafif yuksek tavan gec oyunda "hala hizlaniyor" hissi verir. Hissi kilometre taslari
        // (25/50/75/100) ve 600 m'de bir tema degisimi tasir: her ~40-60 sn yeni bir sey olur.
        public const float SuggestedRampSeconds = 210f;
        public const float SuggestedMaxSpeed = 26f;
    }
}
