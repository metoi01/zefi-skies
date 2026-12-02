using UnityEngine;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Ekran renk kaymasi mantigi (saf C#). Girdi: yayla yumusatilmis seviye (ComboState.SmoothLevel, 0..5).
    /// - Faz: gokkusagi dongusu; seviyeye bagli SABIT hizla ilerler (tur/sn, sure/ease degil), ust sinir
    ///   ComboTuning.MaxPhaseRevPerSec. Basamaklanir (PhaseSteps): doku yalniz basamakta boyanir.
    /// - Karisim (gok/bulut) ve vinyet opakligi yumusak seviyeden tabloyla; yani SoftSlowHeavy yayini izler.
    /// - ReducedMotion: faz donmez, ton soluk (ReducedTintFactor), vinyet kapali; seviye zaten tek adim.
    /// Fotosensitivite: ekran geneli tonun ani sicramasi yok (yay + basamak), titresim yok (tek yonlu yavas faz).
    /// </summary>
    public sealed class ComboTint
    {
        /// <summary>Faz (0..1, dongusel).</summary>
        public float Phase { get; private set; }

        /// <summary>Son Update'te uygulanan faz hizi (tur/sn).</summary>
        public float PhaseRate { get; private set; }

        /// <summary>Basamaklanmis kombo tonu (gok/bulut bu renge karisir).</summary>
        public Color32 TintColor { get; private set; } = ComboPalette.Red;

        /// <summary>Gok karisim miktari (0..1, TintSteps basamakli).</summary>
        public float SkyAmount { get; private set; }

        /// <summary>Bulut karisim miktari (0..1, TintSteps basamakli).</summary>
        public float CloudAmount { get; private set; }

        /// <summary>Vinyet opakligi (0..1).</summary>
        public float VignetteAlpha { get; private set; }

        public void Update(float smoothLevel, float dt, bool reducedMotion)
        {
            float level = Mathf.Clamp(smoothLevel, 0f, ComboTuning.MaxLevel);
            PhaseRate = reducedMotion ? 0f : RateFor(level);
            if (dt > 0f) Phase = Wrap(Phase + PhaseRate * Mathf.Min(dt, 0.1f));

            float sky = Table(ComboTuning.TintAmount, level);
            if (reducedMotion) sky *= ComboTuning.ReducedTintFactor;
            SkyAmount = Quantize(sky);
            CloudAmount = Quantize(sky * ComboTuning.CloudTintFactor);
            VignetteAlpha = reducedMotion ? 0f : Table(ComboTuning.VignetteAlpha, level);

            int step = Mathf.RoundToInt(Phase * ComboTuning.PhaseSteps) % ComboTuning.PhaseSteps;
            TintColor = ComboPalette.Sample(step / (float)ComboTuning.PhaseSteps);
        }

        /// <summary>Tema rengi + kombo tonu (gok ust bandinin olculen etkin rengi; testler icin).</summary>
        public Color32 EffectiveSky(Color32 theme)
        {
            return Color32.Lerp(theme, TintColor, SkyAmount);
        }

        public void Reset()
        {
            Phase = 0f;
            PhaseRate = 0f;
            SkyAmount = 0f;
            CloudAmount = 0f;
            VignetteAlpha = 0f;
            TintColor = ComboPalette.Sample(0f);
        }

        /// <summary>Seviyeye bagli faz hizi (tur/sn), fotosensitivite sinirina kiskacli.</summary>
        public static float RateFor(float level)
        {
            return Mathf.Min(Table(ComboTuning.PhaseRevPerSec, level), ComboTuning.MaxPhaseRevPerSec);
        }

        /// <summary>Indeksi seviye olan tablodan kesirli seviyede dogrusal okuma.</summary>
        public static float Table(float[] table, float level)
        {
            float x = Mathf.Clamp(level, 0f, table.Length - 1);
            int i = Mathf.Min((int)x, table.Length - 2);
            return Mathf.Lerp(table[i], table[i + 1], x - i);
        }

        public static float Quantize(float amount)
        {
            return Mathf.Round(Mathf.Clamp01(amount) * ComboTuning.TintSteps) / ComboTuning.TintSteps;
        }

        private static float Wrap(float x) { return x - Mathf.Floor(x); }
    }
}
