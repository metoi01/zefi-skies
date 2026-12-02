using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    /// <summary>Yuz saf hesaplari: arkaya bakma fazi ve engel esigi, piruet secimi (2'de 1).</summary>
    public class PufoFaceMathTests
    {
        [Test]
        public void LookBackRate_GivesIntervalBetween12And20Seconds_AndComboMakesItFrequent()
        {
            float slow = 2f * Mathf.PI / PufoMath.LookBackRate(0f, 0f);
            float fast = 2f * Mathf.PI / PufoMath.LookBackRate(1f, 0f);
            Assert.AreEqual(20f, slow, 0.01f);
            Assert.AreEqual(12f, fast, 0.01f);
            for (float s = 0f; s <= 1f; s += 0.1f)
            {
                float iv = 2f * Mathf.PI / PufoMath.LookBackRate(s, 0f);
                Assert.That(iv, Is.InRange(12f - 1e-3f, 20f + 1e-3f));
            }
            Assert.Greater(PufoMath.LookBackRate(0.5f, 1f), PufoMath.LookBackRate(0.5f, 0f) * 1.5f, "kombo yuksekken daha sik");
        }

        [Test]
        public void LookSafe_RequiresDistantObstacle_ThresholdGrowsWithSpeed()
        {
            Assert.IsFalse(PufoMath.LookSafe(PufoTuning.LookStartMin - 0.1f, 0f));
            Assert.IsTrue(PufoMath.LookSafe(PufoTuning.LookStartMin + 0.1f, 0f));
            Assert.IsFalse(PufoMath.LookSafe(PufoTuning.LookStartMin + 0.1f, 1f), "hizliyken esik buyur");
            Assert.IsTrue(PufoMath.LookSafe(float.PositiveInfinity, 1f));
            Assert.Greater(PufoMath.LookSafeDistance(1f), PufoMath.LookSafeDistance(0f));
        }

        [Test]
        public void LookKeep_HasHysteresis_AbortBelowStart()
        {
            for (float s = 0f; s <= 1f; s += 0.25f)
            {
                Assert.Less(PufoMath.LookAbortDistance(s), PufoMath.LookSafeDistance(s));
                float mid = 0.5f * (PufoMath.LookAbortDistance(s) + PufoMath.LookSafeDistance(s));
                Assert.IsFalse(PufoMath.LookSafe(mid, s), "arada baslamaz");
                Assert.IsTrue(PufoMath.LookKeep(mid, s), "arada suren bakis surer");
                Assert.IsFalse(PufoMath.LookKeep(PufoMath.LookAbortDistance(s) - 0.1f, s), "yakinda kesilir");
            }
        }

        [Test]
        public void Pirouette_FirstJumpIsFlip_ThenExactlyOneInEveryPair()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                Assert.IsFalse(PufoMath.IsPirouette(seed, 0), "ilk ziplama takla");
                int firstInPair = 0;
                for (int k = 0; k < 40; k++)
                {
                    bool a = PufoMath.IsPirouette(seed, 1 + 2 * k), b = PufoMath.IsPirouette(seed, 2 + 2 * k);
                    Assert.AreNotEqual(a, b, "ikiliden tam biri piruet (seed " + seed + ", ikili " + k + ")");
                    if (a) firstInPair++;
                }
                Assert.That(firstInPair, Is.InRange(8, 32), "hangisi oldugu tohumlu rastgele (seed " + seed + ")");
            }
        }

        [Test]
        public void Pirouette_SameSeedSameSequence_DifferentSeedsDiffer()
        {
            int diff = 0;
            for (int i = 0; i < 30; i++)
            {
                Assert.AreEqual(PufoMath.IsPirouette(3, i), PufoMath.IsPirouette(3, i));
                if (PufoMath.IsPirouette(3, i) != PufoMath.IsPirouette(4, i)) diff++;
            }
            Assert.Greater(diff, 0);
        }

        [Test]
        public void TurnSide_IsPlusOrMinusOne_AndBothSidesOccur()
        {
            int plus = 0, minus = 0;
            for (int i = 0; i < 40; i++)
            {
                float s = PufoMath.TurnSide(7, i);
                Assert.IsTrue(s == 1f || s == -1f);
                if (s > 0f) plus++; else minus++;
            }
            Assert.Greater(plus, 5);
            Assert.Greater(minus, 5);
        }
    }
}
