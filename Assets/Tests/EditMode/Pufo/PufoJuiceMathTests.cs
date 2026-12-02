using Bendrunner.Core.Motion;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    // Canlilik katmaninin saf hesaplari (sahne gerektirmez).
    public class PufoJuiceMathTests
    {
        [TestCase(0f, 0f)]
        [TestCase(179f, 179f)]
        [TestCase(180f, -180f)]
        [TestCase(360f, 0f)]
        [TestCase(725f, 5f)]
        [TestCase(-190f, 170f)]
        [TestCase(-720f, 0f)]
        public void WrapTurn_FoldsIntoHalfOpenRange(float input, float expected)
        {
            Assert.AreEqual(expected, PufoMath.WrapTurn(input), 1e-3f);
        }

        [Test]
        public void SettleTurn_RoundsCoastPointToNearestTurnWithForwardBias()
        {
            // durgun: 350 derece -> 360; 100 derece, bias 0,25 -> 0 (yalniz 0,278 tur + 0,5 + 0,25 = 1,03 -> 360)
            Assert.AreEqual(360f, PufoMath.SettleTurn(350f, 0f, 1f, 10f, 0f), 1e-3f);
            Assert.AreEqual(0f, PufoMath.SettleTurn(100f, 0f, 1f, 10f, 0f), 1e-3f);
            // ileri bias: 100 derece (0,278 tur) ileri turu secer
            Assert.AreEqual(360f, PufoMath.SettleTurn(100f, 0f, 1f, 10f, 0.25f), 1e-3f);
            // kayma: hiz v * m / c ileri atar
            Assert.AreEqual(720f, PufoMath.SettleTurn(300f, 3000f, 1f, 10f, 0f), 1e-3f);
        }

        [Test]
        public void SettleTurn_ResultIsAlwaysAWholeTurn()
        {
            for (float a = -900f; a < 900f; a += 37f)
            {
                float t = PufoMath.SettleTurn(a, a * 3f, 0.45f, 13f, PufoTuning.TurnSettleBias);
                Assert.AreEqual(0f, Mathf.Repeat(t, 360f) % 360f, 1e-3f, "aci " + a);
            }
        }

        [Test]
        public void BankPeak_SignFollowsDirectionAndCapsAtMax()
        {
            Assert.Less(PufoMath.BankPeak(1), 0f, "saga gidince govde saga yatar (Z negatif)");
            Assert.Greater(PufoMath.BankPeak(-1), 0f);
            Assert.AreEqual(-PufoTuning.BankDegPerLane, PufoMath.BankPeak(1), 1e-4f);
            Assert.AreEqual(-PufoTuning.BankMaxDeg, PufoMath.BankPeak(2), 1e-4f);
            Assert.AreEqual(PufoTuning.BankMaxDeg, PufoMath.BankPeak(-2), 1e-4f);
            Assert.AreEqual(0f, PufoMath.BankPeak(0));
        }

        [Test]
        public void BankPeak_StaysInSpecRange()
        {
            Assert.GreaterOrEqual(Mathf.Abs(PufoMath.BankPeak(1)), 12f);
            Assert.LessOrEqual(Mathf.Abs(PufoMath.BankPeak(2)), 18f);
        }

        [Test]
        public void YawPeak_TurnsTowardTravel()
        {
            Assert.Greater(PufoMath.YawPeak(1), 0f);
            Assert.Less(PufoMath.YawPeak(-2), 0f);
        }

        [Test]
        public void RunLean_MapsSpeedToZeroToTenDegrees()
        {
            Assert.AreEqual(0f, PufoMath.RunLean(0f), 1e-5f);
            Assert.AreEqual(10f, PufoMath.RunLean(1f), 1e-5f);
            Assert.AreEqual(10f, PufoMath.RunLean(5f), 1e-5f);
            Assert.AreEqual(0f, PufoMath.RunLean(-1f), 1e-5f);
            Assert.Less(PufoMath.RunLean(0.3f), PufoMath.RunLean(0.6f));
        }

        [Test]
        public void RollRate_GrowsWithSpeedAndIsPositive()
        {
            Assert.Greater(PufoMath.RollRate(0f), 0f);
            Assert.Less(PufoMath.RollRate(0f), PufoMath.RollRate(1f));
            Assert.AreEqual(PufoMath.RollRate(1f), PufoMath.RollRate(9f), 1e-3f);
        }

        [Test]
        public void SupportHeight_UprightIsHalfHeight_RolledOnSideIsHalfWidth()
        {
            var half = new Vector3(0.54f, 0.6f, 0.54f);
            Assert.AreEqual(0.6f, PufoMath.SupportHeight(Quaternion.identity, half), 1e-5f);
            Assert.AreEqual(0.54f, PufoMath.SupportHeight(Quaternion.Euler(0f, 0f, 90f), half), 1e-4f);
            Assert.AreEqual(0.54f, PufoMath.SupportHeight(Quaternion.Euler(90f, 0f, 0f), half), 1e-4f);
        }

        [Test]
        public void SupportHeight_NeverBelowSmallestHalfAxis()
        {
            var half = new Vector3(0.7f, 0.4f, 0.7f); // basik govde
            for (float a = 0f; a < 360f; a += 15f)
                Assert.GreaterOrEqual(PufoMath.SupportHeight(Quaternion.Euler(a, 0f, a * 0.5f), half), 0.4f - 1e-4f);
        }

        [Test]
        public void ImpulseToPeak_FirstPeakHitsRequestedValueBothSigns()
        {
            Spring s = SpringPresets.Create(PufoTuning.BankPreset);
            foreach (float peak in new[] { 14f, -14f, 18f, -8f })
            {
                float dv = PufoMath.ImpulseToPeak(s, peak);
                Assert.AreEqual(Mathf.Sign(peak), Mathf.Sign(dv));
                var copy = new Spring(s.Mass, s.Stiffness, s.Damping, 0f);
                copy.Impulse(dv);
                float extreme = 0f;
                for (int i = 0; i < 120; i++)
                {
                    float v = copy.Step(0f, 1f / 120f);
                    if (Mathf.Abs(v) > Mathf.Abs(extreme)) extreme = v;
                }
                Assert.AreEqual(peak, extreme, Mathf.Abs(peak) * 0.03f, "tepe " + peak);
            }
        }

        [Test]
        public void ImpulseToPeak_ZeroPeakIsZeroAndDoesNotMutate()
        {
            Spring s = SpringPresets.Create(SpringPreset.LightBouncy, 3f);
            s.Impulse(1f);
            Assert.AreEqual(0f, PufoMath.ImpulseToPeak(s, 0f));
            PufoMath.ImpulseToPeak(s, 10f);
            Assert.AreEqual(3f, s.Value);
            Assert.AreEqual(1f, s.Velocity);
        }

        [Test]
        public void IdleGaze_StaysInRangeAndIsOftenZero()
        {
            int zero = 0, total = 0;
            for (float p = 0f; p < 6.28f; p += 0.05f)
            for (float q = 0f; q < 6.28f; q += 0.4f)
            {
                float g = PufoMath.IdleGaze(p, q);
                Assert.That(g, Is.InRange(-1f, 1f));
                total++;
                if (Mathf.Abs(g) < 1e-4f) zero++;
            }
            Assert.Greater(zero / (float)total, 0.5f, "arada bir bakar, cogu zaman ileri bakar");
        }

        [Test]
        public void ShadowScale_ShrinksWithHeightAndClamps()
        {
            Assert.AreEqual(1f, PufoMath.ShadowScale(0f), 1e-5f);
            Assert.Less(PufoMath.ShadowScale(1f), PufoMath.ShadowScale(0.5f));
            Assert.AreEqual(PufoTuning.ShadowMinScale, PufoMath.ShadowScale(100f), 1e-5f);
            Assert.AreEqual(1f, PufoMath.ShadowScale(-3f), 1e-5f);
        }

        [Test]
        public void EyeSurfaceZ_MatchesRestAndRecedesAtTheSide()
        {
            Assert.AreEqual(0.395f, PufoMath.EyeSurfaceZ(0.225f), 1e-4f);
            Assert.Less(PufoMath.EyeSurfaceZ(0.30f), 0.395f);
            Assert.Greater(PufoMath.EyeSurfaceZ(0.15f), 0.395f);
            Assert.IsFalse(float.IsNaN(PufoMath.EyeSurfaceZ(2f)));
        }

        [Test]
        public void PuffScale_IsOnePlusGrowTimesAmount()
        {
            Assert.AreEqual(1f, PufoMath.PuffScale(0f));
            Assert.AreEqual(1f + PufoTuning.PuffGrow, PufoMath.PuffScale(1f), 1e-5f);
            Assert.AreEqual(1.35f, PufoMath.PuffScale(1f), 1e-5f);
        }
    }
}
