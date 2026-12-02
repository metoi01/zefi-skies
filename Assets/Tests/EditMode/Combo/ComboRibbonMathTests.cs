using Bendrunner.Combo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Combo
{
    /// <summary>Gokkusagi kurdelesi dinlenme bicimi (RainbowTrail.RestOffset) sinirlari.</summary>
    public class ComboRibbonMathTests
    {
        private const float Flare = ComboTuning.TrailFlareMax, Rise = ComboTuning.TrailRiseMax, Amp = ComboTuning.TrailWaveAmpMax;

        [Test]
        public void RestOffset_StartsAtFlank_AndStaysWithinBounds()
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 head = RainbowTrail.RestOffset(0f, s, Flare, Rise, Amp, 1.3f);
                Assert.AreEqual(s * ComboTuning.TrailAttachX, head.x, 1e-5f, "bas govde yaninda");
                Assert.AreEqual(ComboTuning.TrailAttachY, head.y, 1e-5f, "basta dalga yok");
                for (float ph = 0f; ph < 6.3f; ph += 0.4f)
                    for (int i = 0; i <= 40; i++)
                    {
                        float u = i / 40f;
                        Vector3 o = RainbowTrail.RestOffset(u, s, Flare, Rise, Amp, ph);
                        Assert.AreEqual(0f, o.z);
                        Assert.GreaterOrEqual(o.x * s, ComboTuning.TrailAttachX - 1e-5f, "disa acilir, Pufo'nun ustune kapanmaz");
                        Assert.LessOrEqual(o.x * s, ComboTuning.TrailAttachX + Flare + 1e-5f);
                        Assert.GreaterOrEqual(o.y, ComboTuning.TrailAttachY - Amp - 1e-5f);
                        Assert.LessOrEqual(o.y, ComboTuning.TrailAttachY + Rise + Amp + 1e-5f);
                    }
            }
        }

        [Test]
        public void RestOffset_Rises_TailIsHigherThanHead_AndMirrored()
        {
            Vector3 tail = RainbowTrail.RestOffset(1f, 1f, Flare, Rise, 0f, 0f);
            Assert.AreEqual(ComboTuning.TrailAttachY + Rise, tail.y, 1e-5f, "kuyruk yukselir");
            Vector3 l = RainbowTrail.RestOffset(0.6f, -1f, Flare, Rise, Amp, 2f);
            Vector3 r = RainbowTrail.RestOffset(0.6f, 1f, Flare, Rise, Amp, 2f);
            Assert.AreEqual(-l.x, r.x, 1e-5f);
            Assert.AreEqual(l.y, r.y, 1e-5f);
        }

        [Test]
        public void RestOffset_WaveMovesWithPhase_ZeroAmpIsStill()
        {
            Vector3 a = RainbowTrail.RestOffset(0.8f, 1f, Flare, Rise, Amp, 0f);
            Vector3 b = RainbowTrail.RestOffset(0.8f, 1f, Flare, Rise, Amp, 1.5f);
            Assert.Greater(Mathf.Abs(a.y - b.y), 0.05f, "faz dalgayi tasir");
            Vector3 c = RainbowTrail.RestOffset(0.8f, 1f, Flare, Rise, 0f, 0f);
            Vector3 d = RainbowTrail.RestOffset(0.8f, 1f, Flare, Rise, 0f, 1.5f);
            Assert.AreEqual(c, d, "genlik 0 (ReducedMotion): dalga durur");
        }

        [Test]
        public void Budget_TwoRibbonsFitQuadBudget_WaveRateIsSlowerThanThreeHz()
        {
            Assert.LessOrEqual(ComboTuning.TrailRibbons * ComboTuning.TrailMaxSegments, ComboTuning.TrailMaxQuads);
            Assert.LessOrEqual(ComboTuning.TrailMaxQuads, 90);
            Assert.Less(ComboTuning.TrailWaveRate / (2f * Mathf.PI), 3f, "dalga fotosensitivite sinirinin altinda");
        }
    }
}
