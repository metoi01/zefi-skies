using Bendrunner.Core.Chunks;
using UnityEngine;

namespace Bendrunner.Render
{
    /// <summary>
    /// Yana kivrim (_CurveX) hedefinin anlami (yol-renkli). Eskiden LateralBend her 1,5 parcada (28,5 m) tohumlu rastgele
    /// -1..1 secerdi: viraj hicbir seye bakmiyordu ("sag sola donuyor, bir anlami yok"). Simdi hedef saf bir planin ciktisi:
    ///   1. Ritim: her biyomda bolge basinda ve sonunda sifirdan gecen yavas S (bolgede SPerZone tam S; sakin/canli donusumlu).
    ///   2. Adalar: onumuzdeki adalarin yan dengesi (-1 sol .. +1 sag) yonu belirler: yol adalarin dizildigi yone kivrilir,
    ///      ada kumesi virajin icinde kalir.
    ///   3. Kapilar: bolge kapisindan GateStraightBefore once ve GateStraightAfter sonra yol duz (kapi kemeri tam karsidan okunur),
    ///      aralarinda GateRamp boyunca dogrusal acilir.
    /// Cikti -1..1 (BendMath.LateralTarget ile katsayiya cevrilir ve LateralMax'a kirpilir); gecis BendSimulator'in yayinda.
    /// Yalniz gorsel: serit x, carpisma ve fizik bu degeri hic okumaz.
    /// </summary>
    public static class CurvePlan
    {
        /// <summary>Bolge basina tam S sayisi (biyom sirasi): Sabah 2 (300 m'lik genis S), Nane 3, Gun batimi 2, Alacakaranlik 3, Gece 2.</summary>
        public static readonly int[] SPerZone = { 2, 3, 2, 3, 2 };

        /// <summary>Ada dengesinin payi; kalan ritmin (0,6: adalar varsa yonu onlar belirler).</summary>
        public const float IslandWeight = 0.6f;

        public const float GateStraightBefore = 60f;
        public const float GateStraightAfter = 30f;
        public const float GateRamp = 40f;

        /// <summary>Ada dengesine bakilan pencere: oyuncunun bu kadar onunden ...</summary>
        public const float IslandWindowNear = 25f;

        /// <summary>... bu kadar onune kadar (m).</summary>
        public const float IslandWindowFar = 120f;

        /// <summary>Tek kucuk ada dengeyi tam cevirmesin: payda en az bu (olcek toplami).</summary>
        public const float IslandMinWeight = 4f;

        /// <summary>Bolge icindeki ritim (-1..1): sin(2 pi n (d - bolge basi) / ZoneMeters), n = SPerZone[biyom].</summary>
        public static float Rhythm(float runDistance)
        {
            float zone = Mathf.Floor(runDistance / ZoneRules.ZoneMeters);
            float local = runDistance - zone * ZoneRules.ZoneMeters;
            int biome = ((int)zone % SPerZone.Length + SPerZone.Length) % SPerZone.Length;
            return Mathf.Sin(2f * Mathf.PI * SPerZone[biome] * local / ZoneRules.ZoneMeters);
        }

        /// <summary>Kapi yakininda 0, uzakta 1 (dogrusal rampa).</summary>
        public static float GateFade(float runDistance)
        {
            float zone = Mathf.Floor(runDistance / ZoneRules.ZoneMeters);
            float after = runDistance - zone * ZoneRules.ZoneMeters;
            float before = ZoneRules.ZoneMeters - after;
            float a = Mathf.Clamp01((after - GateStraightAfter) / GateRamp);
            float b = Mathf.Clamp01((before - GateStraightBefore) / GateRamp);
            return Mathf.Min(a, b);
        }

        /// <summary>Ada yan dengesi: signedWeight = toplam(isaret(x) x olcek), weight = toplam(olcek).</summary>
        public static float IslandBalance(float signedWeight, float weight)
        {
            return Mathf.Clamp(signedWeight / Mathf.Max(weight, IslandMinWeight), -1f, 1f);
        }

        /// <summary>
        /// Karisimin kazanci: ritim ve ada dengesi yonu belirler, kazanc genligi doyurur (S tepesinde adasiz da hedef ~1).
        /// Onceki surumde kazancsiz karisim (ada dengesi tipik 0,2-0,3) yolu neredeyse duz birakiyordu.
        /// </summary>
        public const float Gain = 2.5f;

        /// <summary>Hedef (-1..1).</summary>
        public static float Target(float runDistance, float islandBalance)
        {
            float raw = (1f - IslandWeight) * Rhythm(runDistance) + IslandWeight * Mathf.Clamp(islandBalance, -1f, 1f);
            return Mathf.Clamp(raw * Gain, -1f, 1f) * GateFade(runDistance);
        }
    }
}
