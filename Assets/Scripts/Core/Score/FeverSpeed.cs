using System;
using Bendrunner.Core.Chunks;

namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Fever hiz sinirlari (saf C#). Gecilebilirlik kaniti (PassabilityRules) hizlari v_lo..min(1,3 v, 35,1) araliginda
    /// yapar: Fever artisi bu sinirin USTUNE cikamaz. v_taban = egri (tasarim) hizi; BoostPad zaten 1,3 x verirse Fever
    /// o anda ek hiz vermez. Var olan hizi (BoostPad, test SpeedFactor) hic azaltmaz.
    /// </summary>
    public static class FeverSpeed
    {
        /// <summary>Fever'li hizin ust siniri: min(BoostFactor x v_taban, VHi) = min(1,3 v, 35,1).</summary>
        public static float Cap(float designSpeed)
        {
            return Math.Min(PassabilityTuning.BoostFactor * designSpeed, PassabilityTuning.VHi);
        }

        /// <summary>
        /// baseSpeed: Fever'siz hiz (egri x carpanlar). boost: Fever yay degeri (oran, 0..0,2).
        /// Sonuc = min(baseSpeed x (1 + boost), max(baseSpeed, Cap(designSpeed))).
        /// </summary>
        public static float Apply(float baseSpeed, float designSpeed, float boost)
        {
            if (!(boost > 0f)) return baseSpeed;
            float boosted = baseSpeed * (1f + boost);
            float cap = Math.Max(baseSpeed, Cap(designSpeed));
            return boosted < cap ? boosted : cap;
        }
    }
}
