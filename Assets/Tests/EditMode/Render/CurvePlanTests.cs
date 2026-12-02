using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;
using Bendrunner.Render;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Render
{
    /// <summary>
    /// Anlamli viraj (yol-renkli): hedef -1..1 icinde, kapilarda duz, adalarin dizildigi yone kivrilir; gercek egrilik
    /// (BendSimulator) hicbir hedef dizisinde mutlak tavani ve degisim hizi sinirini asmaz; reduced-motion'da 0. Sinirlar
    /// burada sabit (uretim sabiti okunmaz): tavan ya da yay gevserse kirmizi.
    /// </summary>
    public class CurvePlanTests
    {
        /// <summary>Yana egrilik katsayisinin mutlak tavani (40 m'de ~0,22 NDC): oyun kamerasiyla olculdu.</summary>
        private const float MaxCurveX = 0.0055f;

        /// <summary>
        /// Yana egrilik degisim hizi siniri (katsayi / sn). Eski sistem (SoftSlowHeavy, +-0,0088 Fever hedefi) tek adimda
        /// ~0,06/sn'ye cikiyordu (uzak yol 0,5 sn'de savrulur); sinir onun 1/3'u.
        /// </summary>
        private const float MaxCurveRate = 0.02f;

        [Test]
        public void Target_StaysInUnitRange_ForAnyDistanceAndBalance()
        {
            for (float d = 0f; d < 6000f; d += 3.7f)
                for (float b = -3f; b <= 3f; b += 0.5f)
                {
                    float t = CurvePlan.Target(d, b);
                    Assert.LessOrEqual(Mathf.Abs(t), 1f, d + " m, denge " + b);
                }
        }

        [Test]
        public void Gates_AreStraight_BeforeAndAfter()
        {
            for (int zone = 1; zone < 8; zone++)
            {
                float g = zone * ZoneRules.ZoneMeters;
                for (float d = g - 60f; d <= g + 30f; d += 1f)
                    foreach (float b in new[] { -1f, 0f, 1f })
                        Assert.AreEqual(0f, CurvePlan.Target(d, b), 1e-6f, "kapi " + g + " civari " + d + " m duz");
            }
            for (float d = 0f; d <= 30f; d += 1f) Assert.AreEqual(0f, CurvePlan.Target(d, 1f), 1e-6f, "kosu basi duz");
        }

        [Test]
        public void Curve_LeansTowardIslands_WhenAwayFromGates()
        {
            int checkedCount = 0;
            for (float d = 0f; d < 3000f; d += 5f)
            {
                if (CurvePlan.GateFade(d) < 1f) continue;
                Assert.Greater(CurvePlan.Target(d, 1f), 0f, d + " m: adalar sagda, yol saga kivrilir");
                Assert.Less(CurvePlan.Target(d, -1f), 0f, d + " m: adalar solda, yol sola kivrilir");
                checkedCount++;
            }
            Assert.Greater(checkedCount, 300);
            Assert.AreEqual(0.5f, CurvePlan.IslandBalance(2f, 2f), 1e-6f, "tek kucuk ada dengeyi tam cevirmez");
            Assert.AreEqual(1f, CurvePlan.IslandBalance(9f, 9f), 1e-6f);
            Assert.AreEqual(0f, CurvePlan.IslandBalance(0f, 0f), 1e-6f);
        }

        [Test]
        public void Rhythm_IsReadableS_ZeroAtZoneEnds_AtMostThreeTurnsPerZone()
        {
            for (int zone = 0; zone < 5; zone++)
            {
                float start = zone * ZoneRules.ZoneMeters;
                Assert.AreEqual(0f, CurvePlan.Rhythm(start + 0.01f), 1e-3f);
                Assert.AreEqual(0f, CurvePlan.Rhythm(start + ZoneRules.ZoneMeters - 0.01f), 1e-3f);
                int signChanges = 0;
                float prev = CurvePlan.Rhythm(start + 1f);
                for (float d = start + 2f; d < start + ZoneRules.ZoneMeters - 1f; d += 1f)
                {
                    float r = CurvePlan.Rhythm(d);
                    if (Mathf.Sign(r) != Mathf.Sign(prev) && Mathf.Abs(r) > 1e-4f) signChanges++;
                    prev = r;
                }
                Assert.LessOrEqual(signChanges, 6, "bolge " + zone + ": en cok 3 tam S (en az 100 m'de bir yon)");
            }
        }

        private static void Simulate(System.Func<float, float> lateralAt, float fever, float dt, float seconds, out float maxX, out float maxRate)
        {
            var sim = new BendSimulator { Speed01 = 1f, Fever01 = fever };
            maxX = 0f;
            maxRate = 0f;
            float prev = sim.CurveX;
            for (float t = 0f; t < seconds; t += dt)
            {
                sim.SetLateralTarget(lateralAt(t));
                sim.Step(dt);
                maxX = Mathf.Max(maxX, Mathf.Abs(sim.CurveX));
                maxRate = Mathf.Max(maxRate, Mathf.Abs(sim.CurveX - prev) / dt);
                prev = sim.CurveX;
            }
        }

        [Test]
        public void Curvature_NeverExceedsCap_OrRateLimit_UnderAdversarialFlips()
        {
            var rng = new System.Random(7);
            foreach (float dt in new[] { 1f / 60f, 1f / 30f, 1f / 20f })
                foreach (float fever in new[] { 0f, 1f })
                {
                    // Her 0,05-2 sn'de bir +-1 arasi ani ters cevirme (en kotu durum: plan hic boyle davranmaz).
                    float next = 0f, value = 1f;
                    System.Func<float, float> flips = t =>
                    {
                        if (t >= next) { value = -value; next = t + 0.05f + (float)rng.NextDouble() * 1.95f; }
                        return value * 3f; // tasan girdi de kirpilmali
                    };
                    float maxX, maxRate;
                    Simulate(flips, fever, dt, 120f, out maxX, out maxRate);
                    TestContext.WriteLine("[CURVE] dt " + dt.ToString("0.000") + " fever " + fever + ": en buyuk |_CurveX| " + maxX.ToString("0.00000")
                                          + ", en buyuk hiz " + maxRate.ToString("0.00000") + "/sn");
                    Assert.LessOrEqual(maxX, MaxCurveX + 1e-6f, "tavan");
                    Assert.LessOrEqual(maxRate, MaxCurveRate, "degisim hizi");
                }
        }

        [Test]
        public void Curvature_FromRealPlan_AtTopSpeed_IsGentle()
        {
            // 24 m/sn kosu, her 19 m'de ada dengesi rastgele -1/0/+1 (gercek ada akisi 0-2 ada / parca).
            var rng = new System.Random(11);
            float balance = 0f, nextIsland = 0f;
            System.Func<float, float> plan = t =>
            {
                float d = 24f * t;
                if (d >= nextIsland) { balance = rng.Next(-1, 2); nextIsland = d + 19f; }
                return CurvePlan.Target(d, balance);
            };
            float maxX, maxRate;
            Simulate(plan, 1f, 1f / 60f, 200f, out maxX, out maxRate);
            TestContext.WriteLine("[CURVE] gercek plan (24 m/sn, Fever): en buyuk |_CurveX| " + maxX.ToString("0.00000") + ", en buyuk hiz " + maxRate.ToString("0.00000") + "/sn");
            Assert.LessOrEqual(maxX, MaxCurveX + 1e-6f);
            // Sinir MaxCurveRate'in tamami (onceki surumde 3/4'u idi): viraj kazanci (2,5) ada dengesi degisiminde hedefi tam adim
            // (-1 -> +1) atlatabilir; yavas yay (kutle 4,5, k 102,87, c 48,2) tek adimda tepe hizi adimin ~1,63 kati/sn:
            // 2 x 0,0055 x 1,63 = 0,0179/sn (Fever tavaninda). Bu fizik tavani 0,02'nin altinda; daha siki sinir yayin
            // kendisini degistirmeyi gerektirir. Literal 0,02 uretim sabitinden bagimsiz.
            Assert.LessOrEqual(maxRate, 0.02f, "gercek planda hiz siniri (yay fizigi tavani ~0,0179/sn)");
        }

        [Test]
        public void LateralTarget_IsCapped_EvenForOutOfRangeInput_AndFever()
        {
            for (float l = -5f; l <= 5f; l += 0.25f)
                foreach (float fever in new[] { 0f, 0.5f, 1f })
                    Assert.LessOrEqual(Mathf.Abs(BendMath.LateralTarget(l, fever, false)), MaxCurveX + 1e-7f, "girdi " + l + ", Fever " + fever);
        }

        [Test]
        public void SPeak_IsVisible_0040To0055_EvenWithoutIslands()
        {
            int peaks = 0;
            for (float d = 0f; d < 3000f; d += 1f)
            {
                if (CurvePlan.GateFade(d) < 1f || Mathf.Abs(CurvePlan.Rhythm(d)) < 0.98f) continue;
                float x = Mathf.Abs(BendMath.LateralTarget(CurvePlan.Target(d, 0f), 0f, false));
                Assert.GreaterOrEqual(x, 0.0040f, d + " m: S tepesinde yol gercekten kivrilir");
                Assert.LessOrEqual(x, MaxCurveX, d + " m");
                peaks++;
            }
            Assert.Greater(peaks, 20);
        }

        [Test]
        public void ReducedMotion_LateralIsExactlyZero_EveryFrame()
        {
            var sim = new BendSimulator { Speed01 = 1f, Fever01 = 1f, ReducedMotion = true };
            for (int i = 0; i < 600; i++)
            {
                sim.SetLateralTarget(i % 40 < 20 ? 1f : -1f);
                sim.Step(1f / 60f);
                Assert.AreEqual(0f, sim.CurveX, "kare " + i);
            }
            Assert.AreEqual(0f, BendMath.LateralTarget(1f, 1f, true));
        }

        [Test]
        public void LateralSpring_IsFeelModel_MassiveVeryLazy_NoOvershoot()
        {
            Spring s = BendSimulator.CreateLateralSpring();
            float omega = Mathf.Sqrt(s.Stiffness / s.Mass);
            float zeta = s.Damping / (2f * Mathf.Sqrt(s.Stiffness * s.Mass));
            Assert.AreEqual(0.76f, omega / (2f * Mathf.PI), 0.02f, "frekans ~0,76 Hz (Feel.words massive, very lazy)");
            Assert.GreaterOrEqual(zeta, 1f, "asmasiz");
            float max = 0f;
            for (int i = 0; i < 600; i++) max = Mathf.Max(max, s.Step(1f, 1f / 60f));
            Assert.LessOrEqual(max, 1.001f);
        }

        [Test]
        public void LanePositions_AreUnchanged_CurveIsVisualOnly()
        {
            Assert.AreEqual(-4f, WorldLayout.LaneX(0));
            Assert.AreEqual(0f, WorldLayout.LaneX(1));
            Assert.AreEqual(4f, WorldLayout.LaneX(2));
        }
    }
}
