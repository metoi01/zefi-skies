namespace Bendrunner.Audio
{
    /// <summary>Ses onceligi: kalabalikta once dusuk olan susar/kisilir.</summary>
    public enum SfxPriority
    {
        Low,      // coin, tik: sik ve kucuk
        Medium,   // ziplama, egilme, near-miss: oyuncu eylemi
        High      // guclendirici, Fever, rekor, oyun sonu: olay
    }

    /// <summary>
    /// Ust uste binen sesler icin karar (saf; AudioDirector kullanir). Kurallar:
    ///  - "Belirgin" ses: son ProminentSeconds icinde baslamis ve hala calan ses.
    ///  - Belirgin ses sayisi MaxProminent'e ulastiysa: Low calmaz, Medium/High CrowdGain ile kisik calar.
    ///  - Belirgin bir High ses varken Low/Medium CrowdGain ile kisik calar (olay sesi one ciksin).
    ///  - Son RepeatInterval icinde bir Medium/High ses basladiysa Low (coin, tik) calmaz: farkli sesler de ust uste
    ///    "di-dit" diye 6 Hz'den sik vurmasin (coin zinciri bir sonraki coin'de surer).
    ///  - Ayni ses (SfxId) RepeatInterval'dan sik calmaz (duyulan tekrar &lt;= 1 / RepeatInterval Hz). Coin kendi zincirinde.
    /// </summary>
    public static class SfxMix
    {
        public const int MaxProminent = 3;
        /// <summary>Bir sesin "belirgin" sayildigi sure (sn): olay seslerinin ilk vurusu ve govdesi bu surede.</summary>
        public const double ProminentSeconds = 0.25;
        /// <summary>Kalabalikta kisma carpani (-6 dB).</summary>
        public const float CrowdGain = 0.5f;
        /// <summary>Ayni sesin en sik tekrar araligi (sn): 6 Hz.</summary>
        public const double RepeatInterval = 1.0 / 6.0;

        public static SfxPriority PriorityOf(SfxId id)
        {
            switch (id)
            {
                case SfxId.Coin:
                case SfxId.Click:
                    return SfxPriority.Low;
                case SfxId.Jump:
                case SfxId.Slide:
                case SfxId.NearMiss:
                    return SfxPriority.Medium;
                default:
                    return SfxPriority.High;
            }
        }

        /// <summary>
        /// Yeni ses icin kazanc carpani: 0 = calma, CrowdGain = kisik, 1 = tam.
        /// prominent: su an belirgin ses sayisi; highProminent: aralarinda High var mi;
        /// sinceLoudStart: en son baslayan Medium/High sesin yasi (sn; yoksa sonsuz).
        /// </summary>
        public static float Decide(SfxPriority priority, int prominent, bool highProminent, double sinceLoudStart = double.PositiveInfinity)
        {
            if (priority == SfxPriority.Low && sinceLoudStart < RepeatInterval - 1e-9) return 0f;
            if (prominent >= MaxProminent)
                return priority == SfxPriority.Low ? 0f : CrowdGain;
            if (highProminent && priority != SfxPriority.High) return CrowdGain;
            return 1f;
        }
    }
}
