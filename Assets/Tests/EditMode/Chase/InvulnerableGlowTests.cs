using Bendrunner.Core.Chase;
using Bendrunner.UI;
using NUnit.Framework;

namespace Bendrunner.Tests.Chase
{
    /// <summary>Dokunulmazlik konturu dalgasi ve fotosensitivite sinirlari.</summary>
    public class InvulnerableGlowTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void Wave_StartsAtZero_PeaksAtHalfPeriod_0_8Hz_NoJump()
        {
            var g = new InvulnerableGlow();
            g.Reset();
            g.Pluck();
            float prev = g.Tick(true, Dt, false), max = 0f, tMax = 0f, step = 0f;
            Assert.Less(prev, 0.01f, "sicrama yok: 0'dan baslar");
            for (int i = 2; i <= 72; i++)
            {
                float w = g.Tick(i * Dt < ChaseTuning.InvulnerableSeconds, Dt, false);
                if (w > max) { max = w; tMax = i * Dt; }
                step = System.Math.Max(step, System.Math.Abs(w - prev));
                prev = w;
            }
            float f = 1f / (2f * tMax);
            Assert.AreEqual(InvulnerableGlow.GlowFrequency, f, 0.1f, "frekans ~0,8 Hz (yarim periyotta tepe)");
            Assert.Greater(max, 0.6f);
            Assert.Less(step, 0.1f, "kare basi degisim kucuk (yanip sonme yok)");
        }

        [Test]
        public void ReducedMotion_SteadyTone_NoWave()
        {
            var g = new InvulnerableGlow();
            g.Reset();
            g.Pluck();
            float first = g.Tick(true, Dt, true);
            for (int i = 0; i < 60; i++) Assert.AreEqual(first, g.Tick(true, Dt, true), 1e-6f);
            Assert.AreEqual(0.5f, first, 1e-5f, "sabit hafif ton");
            Assert.AreEqual(0f, g.Tick(false, Dt, true), 1e-6f, "dokunulmazlik bitince yok");
        }

        [Test]
        public void Photosensitivity_Under3Hz_AmplitudeAtMost15_BandAreaUnder20Percent()
        {
            Assert.Less(InvulnerableGlow.GlowFrequency, 3f);
            Assert.LessOrEqual(InvulnerableGlow.GlowBrightnessAmplitude, 0.15f);
            // HUD bandi ekranin en cok 10/320'si (%3,1): buyuk alan (> %25) parlaklik degisimi yok.
            Assert.Less((float)ChaseTuning.EdgeMaxInternalPixels / ChaserEdge.InternalHeight, 0.2f);
        }
    }
}
