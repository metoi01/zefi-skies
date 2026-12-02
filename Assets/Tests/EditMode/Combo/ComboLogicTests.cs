using Bendrunner.Combo;
using Bendrunner.Core.Visual;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Combo
{
    public class ComboStateTests
    {
        private const float Dt = 1f / 60f;

        [TestCase(1, false, 0)]
        [TestCase(2, false, 1)]
        [TestCase(3, false, 2)]
        [TestCase(4, false, 3)]
        [TestCase(5, false, 4)]
        [TestCase(1, true, 1)]
        [TestCase(2, true, 2)]
        [TestCase(3, true, 3)]
        [TestCase(4, true, 4)]
        [TestCase(5, true, 5)]
        public void MapLevel_DesignTable(int multiplier, bool fever, int expected)
        {
            Assert.AreEqual(expected, ComboState.MapLevel(multiplier, fever));
        }

        [TestCase(0, false, 0)]
        [TestCase(-3, true, 0)]
        [TestCase(9, false, 5)]
        [TestCase(9, true, 5)]
        public void MapLevel_ClampsToRange(int multiplier, bool fever, int expected)
        {
            Assert.AreEqual(expected, ComboState.MapLevel(multiplier, fever));
        }

        [Test]
        public void Fever_AddsOneLevel_AtEveryMultiplierBelowCap()
        {
            for (int m = 1; m <= 4; m++)
                Assert.AreEqual(ComboState.MapLevel(m, false) + 1, ComboState.MapLevel(m, true), "carpan " + m);
        }

        [Test]
        public void Drop_OnHit_IsSmoothed_NoJump_NoUndershoot()
        {
            var s = new ComboState();
            for (int i = 0; i < 240; i++) s.Update(5, true, Dt, false);
            Assert.AreEqual(5, s.Level);
            Assert.Greater(s.Level01, 0.98f);

            float prev = s.Level01;
            s.Update(1, true, Dt, false);   // carpma: carpan 1, Fever surer -> seviye 1
            Assert.AreEqual(1, s.Level);
            Assert.Greater(s.Level01, 0.95f, "dusus tek karede olmamali");
            float minSeen = 1f;
            for (int i = 0; i < 180; i++)
            {
                s.Update(1, true, Dt, false);
                Assert.LessOrEqual(s.Level01, prev + 0.005f, "dusus monoton olmali (yay yerlesirken en cok %0,5 geri sekme)");
                Assert.Less(prev - s.Level01, 0.06f, "karede en cok %6 dusus");
                prev = s.Level01;
                minSeen = Mathf.Min(minSeen, s.Level01);
            }
            Assert.AreEqual(0.2f, s.Level01, 0.02f, "3 sn sonra seviye 1'e yerlesir");
            Assert.Greater(minSeen, 0.2f - 0.03f, "hedefin altina sarkma yok (asmasiz yay)");
        }

        [Test]
        public void Rise_IsSmoothed_AndFlagsMultiplierRise()
        {
            var s = new ComboState();
            s.Update(1, false, Dt, false);
            s.Update(2, false, Dt, false);
            Assert.IsTrue(s.RoseFromMultiplier);
            Assert.AreEqual(1, s.Level);
            Assert.Less(s.Level01, 0.05f);
            s.Update(2, false, Dt, false);
            Assert.IsFalse(s.RoseFromMultiplier, "yalniz kenarda");
            s.Update(2, true, Dt, false);
            Assert.IsFalse(s.RoseFromMultiplier, "Fever artisi carpan artisi degil");
            Assert.AreEqual(2, s.Level);
        }

        [Test]
        public void ReducedMotion_SnapsInOneStep()
        {
            var s = new ComboState();
            s.Update(5, false, Dt, true);
            Assert.AreEqual(0.8f, s.Level01, 1e-5f);
            s.Update(1, false, Dt, true);
            Assert.AreEqual(0f, s.Level01, 1e-5f);
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            var s = new ComboState();
            for (int i = 0; i < 60; i++) s.Update(5, true, Dt, false);
            s.Reset();
            Assert.AreEqual(0, s.Level);
            Assert.AreEqual(0f, s.Level01);
            Assert.AreEqual(1, s.Multiplier);
            Assert.IsFalse(s.Fever);
        }
    }

    public class ComboPaletteTests
    {
        [Test]
        public void Palette_HasSixOrSevenPastelColors()
        {
            Assert.That(ComboPalette.Count, Is.InRange(6, 7));
            Assert.AreEqual(ComboPalette.Count, ComboPalette.Names.Length);
            foreach (Color32 c in ComboPalette.Colors)
            {
                Color.RGBToHSV(c, out float h, out float s, out float v);
                Assert.That(s, Is.InRange(0.2f, 0.5f), "doygunluk pastel olmali: " + c);
                Assert.GreaterOrEqual(v, 0.85f, "parlaklik yuksek olmali: " + c);
                // Mürekkep konturlu HUD/engel okunurlugu: pastel ton Ink ile en az 7:1 kontrast.
                Assert.GreaterOrEqual(Palette.ContrastRatio(c, Palette.Ink), 7f, "Ink kontrasti: " + c);
            }
        }

        [Test]
        public void Palette_RunsRedToViolet_InHueOrder()
        {
            float prev = -30f;
            foreach (Color32 c in ComboPalette.Colors)
            {
                Color.RGBToHSV(c, out float h, out _, out _);
                float deg = h * 360f;
                if (deg > 330f) deg -= 360f;   // kirmizi 0 civari
                Assert.Greater(deg, prev, "ton sirasi kirmizi -> mor");
                prev = deg;
            }
            Assert.Greater(prev, 240f, "son renk mor");
        }

        [Test]
        public void Sample_IsCyclic_AndHitsKeyColors()
        {
            Assert.AreEqual(ComboPalette.Red, ComboPalette.Sample(0f));
            Assert.AreEqual(ComboPalette.Red, ComboPalette.Sample(1f));
            Assert.AreEqual(ComboPalette.Green, ComboPalette.Sample(3f / ComboPalette.Count));
        }
    }

    public class ComboTintTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void PhaseRate_NeverExceedsQuarterTurnPerSecond()
        {
            for (float level = -1f; level <= 8f; level += 0.05f)
                Assert.LessOrEqual(ComboTint.RateFor(level), 0.25f, "seviye " + level);
            foreach (float r in ComboTuning.PhaseRevPerSec) Assert.LessOrEqual(r, ComboTuning.MaxPhaseRevPerSec);
            Assert.LessOrEqual(ComboTuning.MaxPhaseRevPerSec, 0.25f);
        }

        [Test]
        public void PhaseAdvance_MeasuredOverTenSeconds_IsSlow_AndOnlyFromLevelThree()
        {
            var t = new ComboTint();
            for (int i = 0; i < 600; i++) t.Update(2f, Dt, false);
            Assert.AreEqual(0f, t.Phase, 1e-6f, "seviye 2'de ekran tonu yok");
            Assert.AreEqual(0f, t.SkyAmount);

            float turns = 0f, prev = t.Phase;
            for (int i = 0; i < 600; i++)
            {
                t.Update(5f, Dt, false);
                float d = t.Phase - prev;
                if (d < 0f) d += 1f;
                turns += d;
                prev = t.Phase;
            }
            Assert.LessOrEqual(turns / 10f, 0.25f + 1e-4f);
            Assert.Greater(turns, 0.3f, "seviye 5'te faz gercekten doner");
        }

        [Test]
        public void ReducedMotion_FreezesPhase_FadesTint_DisablesVignette()
        {
            var t = new ComboTint();
            var n = new ComboTint();
            for (int i = 0; i < 300; i++) { t.Update(5f, Dt, true); n.Update(5f, Dt, false); }
            Assert.AreEqual(0f, t.Phase, 1e-6f);
            Assert.AreEqual(0f, t.VignetteAlpha);
            Assert.Greater(n.VignetteAlpha, 0.05f);
            Assert.LessOrEqual(t.SkyAmount, n.SkyAmount * ComboTuning.ReducedTintFactor + 1f / ComboTuning.TintSteps);
            Assert.Greater(t.SkyAmount, 0f, "soluk ama var");
        }

        [Test]
        public void Vignette_OnlyFromLevelFour_AndSubtle()
        {
            var t = new ComboTint();
            t.Update(3f, Dt, false);
            Assert.AreEqual(0f, t.VignetteAlpha);
            t.Update(5f, Dt, false);
            Assert.That(t.VignetteAlpha, Is.InRange(0.05f, 0.15f), "~%10 opaklik");
        }
    }

    /// <summary>
    /// Fotosensitivite: ekran geneli ton (gok ust bandi = en buyuk alan) ardisik karelerde ve her 1 sn'lik
    /// pencerede sinirli degisir. WCAG 2.3.1 "genel parlama": goreli parlaklikta >= %10'luk zit degisim cifti;
    /// burada degisim hicbir pencerede %10'a ULASMAZ ve saniyede 3'ten fazla yon degistirmez.
    /// </summary>
    public class ComboPhotosensitivityTests
    {
        private const float Dt = 1f / 60f;
        private const float MaxPerFrame = 0.01f;
        private const float MaxWindowSwing = 0.1f;
        private const int MaxReversalsPerSecond = 3;
        private const float ReversalThreshold = 0.02f;

        private static float[] Simulate(System.Func<int, (int mult, bool fever)> input, int frames, bool reduced)
        {
            var state = new ComboState();
            var tint = new ComboTint();
            var lum = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                var (m, fever) = input(f);
                state.Update(m, fever, Dt, reduced);
                tint.Update(state.SmoothLevel, Dt, reduced);
                lum[f] = ComboPalette.Luminance(tint.EffectiveSky(Palette.SkyTop));
            }
            return lum;
        }

        private static void AssertSafe(float[] lum, string what)
        {
            for (int i = 1; i < lum.Length; i++)
                Assert.LessOrEqual(Mathf.Abs(lum[i] - lum[i - 1]), MaxPerFrame, what + ": kare " + i);

            int window = 60;
            for (int s = 0; s + window <= lum.Length; s += 6)
            {
                float lo = 1f, hi = 0f;
                int reversals = 0, dir = 0;
                float anchor = lum[s];
                for (int i = s; i < s + window; i++)
                {
                    lo = Mathf.Min(lo, lum[i]); hi = Mathf.Max(hi, lum[i]);
                    float d = lum[i] - anchor;
                    if (Mathf.Abs(d) >= ReversalThreshold)
                    {
                        int nd = d > 0 ? 1 : -1;
                        if (dir != 0 && nd != dir) reversals++;
                        dir = nd;
                        anchor = lum[i];
                    }
                }
                Assert.Less(hi - lo, MaxWindowSwing, what + ": 1 sn pencerede parlaklik salinimi (kare " + s + ")");
                Assert.LessOrEqual(reversals, MaxReversalsPerSecond, what + ": saniyede yon degisimi (kare " + s + ")");
            }
        }

        [Test]
        public void InstantJump_ZeroToFive_AndBack_IsGradual()
        {
            float[] lum = Simulate(f => f < 60 ? (1, false) : f < 360 ? (5, true) : (1, false), 720, false);
            AssertSafe(lum, "0->5->0");
        }

        [Test]
        public void WorstCaseToggling_AtSeveralRates_StaysBelowFlashLimits()
        {
            foreach (int period in new[] { 2, 4, 6, 10, 20, 30, 60 })
            {
                float[] lum = Simulate(f => (f / period) % 2 == 0 ? (1, false) : (5, true), 900, false);
                AssertSafe(lum, "her " + period + " karede 0<->5");
            }
        }

        [Test]
        public void SteadyLevelFive_PhaseCycle_IsSlow()
        {
            float[] lum = Simulate(f => (5, true), 60 * 40, false);
            AssertSafe(lum, "seviye 5, 40 sn faz dongusu");
        }

        [Test]
        public void ReducedMotion_SingleStep_IsSmallAndFaint()
        {
            float[] lum = Simulate(f => f < 30 ? (1, false) : (5, true), 120, true);
            float step = Mathf.Abs(lum[119] - lum[0]);
            Assert.Less(step, 0.05f, "ReducedMotion tek adim soluk olmali");
            for (int i = 31; i < 120; i++) Assert.AreEqual(lum[30], lum[i], 1e-6f, "ReducedMotion'da ton sabit kalir");
        }

        [Test]
        public void Vignette_AlphaChange_PerFrame_IsBounded()
        {
            var state = new ComboState();
            var tint = new ComboTint();
            float prev = 0f;
            for (int f = 0; f < 600; f++)
            {
                bool hi = (f / 3) % 2 == 0;
                state.Update(hi ? 5 : 1, hi, Dt, false);
                tint.Update(state.SmoothLevel, Dt, false);
                Assert.LessOrEqual(Mathf.Abs(tint.VignetteAlpha - prev), 0.01f, "kare " + f);
                prev = tint.VignetteAlpha;
            }
        }
    }
}
