using Bendrunner.Core.Motion;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    /// <summary>HISS A saf hesaplari: hazirlik-firlama isaret dizisi, inis genligi, havadaki hedefler, takla hiz profili.</summary>
    public class PufoFeelMathTests
    {
        private const float Dt = 1f / 60f;

        private static Spring Jelly() { return SpringPresets.Create(SpringPreset.JellyBody); }

        // Rig'in s yayi akisinin aynisi: hazirlik (hedef 0), dipte firlama, sonra havadaki hedef.
        private static float[] JumpStart(int frames, float airTarget = 0.25f)
        {
            Spring s = Jelly();
            var j = Jelly();
            PufoMath.BeginCrouch(s);
            bool crouch = true;
            var seq = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                if (crouch)
                {
                    s.Step(0f, Dt);
                    if (PufoMath.CrouchBottomed(s))
                    {
                        PufoMath.Launch(s, airTarget, PufoTuning.LaunchS, j.Mass, j.Stiffness, j.Damping);
                        crouch = false;
                    }
                }
                else s.Step(airTarget, Dt);
                seq[i] = s.Value;
            }
            return seq;
        }

        [Test]
        public void JumpStart_SignSequence_SquashFirstThenStretch()
        {
            float[] seq = JumpStart(20);
            Assert.Less(seq[0], 0f, "ilk karede ezilme (hazirlik)");
            int minIdx = 0, maxIdx = 0;
            for (int i = 0; i < seq.Length; i++)
            {
                if (seq[i] < seq[minIdx]) minIdx = i;
                if (seq[i] > seq[maxIdx]) maxIdx = i;
            }
            Assert.LessOrEqual(minIdx, 3, "hazirlik dibi ilk 4 karede (girdi gecikmesi hissi yok)");
            Assert.AreEqual(-PufoTuning.AnticipateS, seq[minIdx], 0.04f, "hazirlik dibi ~ -0,35");
            Assert.Greater(maxIdx, minIdx, "once ezilme sonra uzama");
            Assert.AreEqual(PufoTuning.LaunchS, seq[maxIdx], 0.03f, "firlama tepesi ~ +0,45");
            // isaret tek kez - den + ya doner
            int flips = 0;
            for (int i = 1; i < seq.Length; i++) if (Mathf.Sign(seq[i]) != Mathf.Sign(seq[i - 1])) flips++;
            Assert.AreEqual(1, flips, "isaret dizisi: - ... - + ... +");
            Assert.Greater(seq[5], 0.02f, "6. karede uzamis (kalkis kareleri ezilmeyi uzamaya cevirir)");
        }

        [Test]
        public void JumpStart_WithoutCrouchImpulse_HasNoSquash()
        {
            // Kontrol: durtu olmadan (dogrudan uzama hedefi) ilk kare negatif olmaz; testin olctugu sey hazirlik durtusu.
            Spring s = Jelly();
            s.Step(0.25f, Dt);
            Assert.GreaterOrEqual(s.Value, 0f);
        }

        private static (float min, float max) Land(float fallSpeed)
        {
            Spring s = Jelly();
            var j = Jelly();
            PufoMath.BeginLand(s, fallSpeed);
            bool land = true;
            float min = 0f, max = 0f;
            bool bottomed = false;
            for (int i = 0; i < 120; i++)
            {
                s.Step(0f, Dt);
                if (land && PufoMath.LandReboundPeaked(s)) { PufoMath.SetParams(s, j.Mass, j.Stiffness, j.Damping); land = false; }
                min = Mathf.Min(min, s.Value);
                if (s.Value < -0.1f) bottomed = true;
                if (bottomed) max = Mathf.Max(max, s.Value);
            }
            Assert.AreEqual(0f, s.Value, 0.03f, "yerlesir");
            return (min, max);
        }

        [Test]
        public void Landing_SquashGrowsWithFallSpeed_AndOvershoots()
        {
            var slow = Land(0f);
            var fast = Land(PufoTuning.LandRefSpeed);
            Assert.AreEqual(-PufoTuning.LandDepthMin, slow.min, 0.03f);
            Assert.AreEqual(-PufoTuning.LandDepthMax, fast.min, 0.03f);
            Assert.Less(fast.min, slow.min - 0.1f, "hizli dusus daha derin ezer");
            Assert.Greater(slow.max, 0.08f, "asma (toparlanma) gorunur");
            Assert.Greater(fast.max, slow.max, "asma da siddetle buyur");
        }

        [Test]
        public void LandDepth_IsMonotoneAndBounded()
        {
            float prev = 0f;
            for (float v = 0f; v <= 30f; v += 0.5f)
            {
                float d = PufoMath.LandDepth(v);
                Assert.GreaterOrEqual(d, prev);
                Assert.GreaterOrEqual(d, PufoTuning.LandDepthMin);
                Assert.LessOrEqual(d, PufoTuning.LandDepthMax);
                prev = d;
            }
            Assert.AreEqual(PufoTuning.LandDepthMin, PufoMath.LandDepth(-5f), 1e-6f);
        }

        [Test]
        public void AirStretch_RiseHangFall()
        {
            Assert.Greater(PufoMath.AirStretch(6f), 0.25f, "yukselirken uzar");
            Assert.Less(PufoMath.AirStretch(0f), 0f, "tepede yuvarlak, hafif genis");
            Assert.Greater(PufoMath.AirStretch(-6f), 0.15f, "duserken uzar");
            Assert.AreEqual(1f, PufoMath.Hang01(0f), 1e-6f);
            Assert.AreEqual(0f, PufoMath.Hang01(PufoTuning.HangBand), 1e-6f);
            Assert.AreEqual(PufoMath.Hang01(1f), PufoMath.Hang01(-1f), 1e-6f);
            float prev = 2f;
            for (float v = 0f; v < 4f; v += 0.1f) { float h = PufoMath.Hang01(v); Assert.LessOrEqual(h, prev); prev = h; }
        }

        [TestCase(1)]
        [TestCase(2)]
        public void FlipProfile_FastStartThenSlowsMonotone_NoOvershoot(int turns)
        {
            var s = new Spring(PufoTuning.FlipMass, PufoTuning.FlipStiffness, PufoTuning.FlipDamping);
            s.Impulse(PufoMath.FlipLaunchSpeed(turns));
            float target = 360f * turns;
            float prevV = float.MaxValue, max = 0f;
            float firstV = 0f;
            for (int i = 0; i < 90; i++)
            {
                s.Step(target, Dt);
                if (i == 0) firstV = s.Velocity;
                if (s.Value < target - 2f)
                    Assert.LessOrEqual(s.Velocity, prevV + 1e-3f, "acisal hiz yayla monoton yavaslar (kare " + i + ")");
                prevV = s.Velocity;
                max = Mathf.Max(max, s.Value);
            }
            Assert.Greater(firstV, 1000f * turns, "kalkista hizli");
            Assert.Less(max, target + 2f, "asma yok (tam turda durur)");
            Assert.AreEqual(target, s.Value, 1f);
        }

        [Test]
        public void ImpulseToPeakAbout_ReachesPeakAroundTarget()
        {
            const float target = 24f, peak = 60f;
            Spring s = SpringPresets.Create(SpringPreset.LightBouncy);
            s.Impulse(PufoMath.ImpulseToPeakAbout(s, target, peak));
            float max = 0f;
            for (int i = 0; i < 60; i++) { s.Step(target, Dt); max = Mathf.Max(max, s.Value); }
            Assert.AreEqual(peak, max, 3f);
            Assert.AreEqual(target, s.Value, 2f);
        }

        [Test]
        public void LandIntensity_IsMonotone01()
        {
            Assert.AreEqual(0f, VfxTuning.LandIntensity01(-3f));
            Assert.AreEqual(1f, VfxTuning.LandIntensity01(100f));
            Assert.Less(VfxTuning.LandIntensity01(5f), VfxTuning.LandIntensity01(9f));
        }
    }
}
