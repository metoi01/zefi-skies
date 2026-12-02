using Bendrunner.Core.Motion;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Vfx
{
    // Saf mantik: havuz yuvalari, faz birikimi, parilti basamagi, FOV/yalpa/sarsinti hesaplari.
    public class VfxLogicTests
    {
        // ---- SlotPool: ayirma / geri verme siniri ----

        [Test]
        public void SlotPool_RentsUpToCapacityThenRefuses()
        {
            var pool = new SlotPool(5);
            for (int i = 0; i < 5; i++) Assert.IsTrue(pool.TryRent(out _), "kira " + i);
            Assert.AreEqual(5, pool.ActiveCount);
            Assert.AreEqual(0, pool.FreeCount);
            Assert.IsFalse(pool.TryRent(out int id));
            Assert.AreEqual(-1, id);
            Assert.AreEqual(5, pool.ActiveCount, "dolu havuz buyumez");
        }

        [Test]
        public void SlotPool_ReturnFreesSlotForReuse()
        {
            var pool = new SlotPool(3);
            pool.TryRent(out int a);
            pool.TryRent(out int b);
            pool.TryRent(out int c);
            Assert.IsTrue(pool.Return(b));
            Assert.AreEqual(2, pool.ActiveCount);
            Assert.IsTrue(pool.TryRent(out int d));
            Assert.AreEqual(b, d, "geri verilen yuva yeniden kullanilir");
            Assert.AreEqual(3, pool.ActiveCount);
            Assert.AreNotEqual(a, c);
        }

        [Test]
        public void SlotPool_DoubleOrInvalidReturnIsIgnored()
        {
            var pool = new SlotPool(2);
            pool.TryRent(out int a);
            Assert.IsTrue(pool.Return(a));
            Assert.IsFalse(pool.Return(a), "cift geri verme");
            Assert.IsFalse(pool.Return(-1));
            Assert.IsFalse(pool.Return(99));
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(2, pool.FreeCount, "bos sayi kapasiteyi asmaz");
        }

        [Test]
        public void SlotPool_ActiveListStaysDenseAndConsistent()
        {
            var pool = new SlotPool(8);
            var ids = new int[8];
            for (int i = 0; i < 8; i++) pool.TryRent(out ids[i]);
            pool.Return(ids[0]);
            pool.Return(ids[7]);
            pool.Return(ids[3]);
            Assert.AreEqual(5, pool.ActiveCount);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < pool.ActiveCount; i++)
            {
                int id = pool.ActiveAt(i);
                Assert.IsTrue(pool.IsActive(id));
                Assert.IsTrue(seen.Add(id), "tekrarsiz");
            }
            Assert.IsFalse(pool.IsActive(ids[0]));
            Assert.IsFalse(pool.IsActive(ids[3]));
            Assert.IsFalse(pool.IsActive(ids[7]));
        }

        [Test]
        public void SlotPool_ReturnAllAndPeak()
        {
            var pool = new SlotPool(6);
            for (int i = 0; i < 6; i++) pool.TryRent(out _);
            pool.ReturnAll();
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(6, pool.FreeCount);
            Assert.AreEqual(6, pool.PeakActive);
        }

        // ---- StridePhase: toz fazi hizla orantili ----

        private static int StepsOver(float speed, float seconds, float dt, float stride)
        {
            var ph = new StridePhase();
            int total = 0;
            int frames = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < frames; i++) total += ph.Advance(speed * dt, stride);
            return total;
        }

        [Test]
        public void StridePhase_StepCountIsProportionalToSpeed()
        {
            int slow = StepsOver(10f, 6f, 1f / 60f, DustPuff.FootStride);
            int fast = StepsOver(20f, 6f, 1f / 60f, DustPuff.FootStride);
            Assert.AreEqual(20, slow, 1);          // 10 m/sn * 6 sn / 3 m
            Assert.AreEqual(40, fast, 1);
            Assert.AreEqual(2.0f, fast / (float)slow, 0.1f);
        }

        [Test]
        public void StridePhase_CarriesRemainderAcrossFrames()
        {
            var ph = new StridePhase();
            Assert.AreEqual(0, ph.Advance(1f, 3f));
            Assert.AreEqual(0, ph.Advance(1f, 3f));
            Assert.AreEqual(1, ph.Advance(1.5f, 3f), "toplam 3,5 m: bir adim tamam");
            Assert.AreEqual(0.5f / 3f, ph.Phase, 1e-5f, "kalan tasinir");
        }

        [Test]
        public void StridePhase_IgnoresZeroOrNegativeDistance()
        {
            var ph = new StridePhase();
            Assert.AreEqual(0, ph.Advance(0f, 3f));
            Assert.AreEqual(0, ph.Advance(-5f, 3f));
            Assert.AreEqual(0, ph.Advance(5f, 0f));
            Assert.AreEqual(0f, ph.Phase);
        }

        // ---- Parilti basamagi ----

        [Test]
        public void CoinSparkle_StepsMapToGrowingSparkle()
        {
            Assert.AreEqual(5, CoinSparkleLogic.Steps);
            int prevCount = 0, prevCore = 0, prevPx = 0;
            for (int s = 0; s < CoinSparkleLogic.Steps; s++)
            {
                int n = CoinSparkleLogic.SparkCount(s);
                Assert.That(n, Is.InRange(6, 8), "kare sayisi 6-8");
                Assert.GreaterOrEqual(n, prevCount);
                Assert.Greater(CoinSparkleLogic.CorePx(s), prevCore, "merkez her basamakta 1 piksel buyur");
                Assert.GreaterOrEqual(CoinSparkleLogic.SparkPx(s), prevPx);
                prevCount = n;
                prevCore = CoinSparkleLogic.CorePx(s);
                prevPx = CoinSparkleLogic.SparkPx(s);
            }
            Assert.AreEqual(4, CoinSparkleLogic.CorePx(0), "ilk pirilti 4 ic piksel");
            Assert.AreEqual(1, CoinSparkleLogic.CorePx(1) - CoinSparkleLogic.CorePx(0));
        }

        [Test]
        public void CoinSparkle_StepIsClamped()
        {
            Assert.AreEqual(CoinSparkleLogic.CorePx(4), CoinSparkleLogic.CorePx(99));
            Assert.AreEqual(CoinSparkleLogic.CorePx(0), CoinSparkleLogic.CorePx(-3));
            Assert.AreEqual(8, CoinSparkleLogic.SparkCount(99));
        }

        // ---- Hiz cizgisi yogunlugu, piksel boyu ----

        [Test]
        public void SpeedLineRate_ZeroBelowThresholdAndMonotonic()
        {
            Assert.AreEqual(0f, VfxMath.SpeedLineRate(0f));
            Assert.AreEqual(0f, VfxMath.SpeedLineRate(VfxMath.SpeedLineThreshold));
            float prev = 0f;
            for (float s = 0.2f; s <= 1f; s += 0.2f)
            {
                float r = VfxMath.SpeedLineRate(s);
                Assert.Greater(r, prev);
                prev = r;
            }
            Assert.AreEqual(VfxMath.SpeedLineMaxRate, VfxMath.SpeedLineRate(1f), 1e-3f);
            Assert.AreEqual(VfxMath.SpeedLineMaxRate, VfxMath.SpeedLineRate(5f), 1e-3f, "kirpilir");
        }

        [Test]
        public void PixelWorldSize_PerspectiveGrowsWithDepth_OrthoIsConstant()
        {
            float near = VfxMath.PixelWorldSize(5f, 60f, 320);
            float far = VfxMath.PixelWorldSize(10f, 60f, 320);
            Assert.AreEqual(2f, far / near, 1e-4f);
            // 10 m, 60 derece: yukseklik 2*10*tan(30) = 11,547 m / 320 px
            Assert.AreEqual(11.547f / 320f, far, 1e-4f);
            Assert.AreEqual(VfxMath.PixelWorldSize(3f, 40f, 320, true, 1.6f), VfxMath.PixelWorldSize(30f, 90f, 320, true, 1.6f), 1e-6f);
            Assert.AreEqual(3.2f / 320f, VfxMath.PixelWorldSize(1f, 60f, 320, true, 1.6f), 1e-6f);
        }

        [Test]
        public void VfxRng_IsDeterministicAndInRange()
        {
            var a = new VfxRng(7);
            var b = new VfxRng(7);
            for (int i = 0; i < 100; i++)
            {
                float x = a.Next01();
                Assert.AreEqual(x, b.Next01());
                Assert.That(x, Is.InRange(0f, 0.99999f));
            }
        }

        // ---- Kamera: FOV hedefi, sarsinti, yalpa ----

        [Test]
        public void FovTarget_MapsSpeedTo60Through70_AndReducedMotionHoldsBase()
        {
            Assert.AreEqual(60f, CameraJuiceMath.FovTarget(60f, 0f, false), 1e-4f);
            Assert.AreEqual(65f, CameraJuiceMath.FovTarget(60f, 0.5f, false), 1e-4f);
            Assert.AreEqual(70f, CameraJuiceMath.FovTarget(60f, 1f, false), 1e-4f);
            Assert.AreEqual(70f, CameraJuiceMath.FovTarget(60f, 9f, false), 1e-4f, "kirpilir");
            Assert.AreEqual(60f, CameraJuiceMath.FovTarget(60f, 1f, true), 1e-4f, "ReducedMotion: sabit");
        }

        [Test]
        public void PixelAngle_IsFovOverInternalHeight()
        {
            Assert.AreEqual(60f / 320f, CameraJuiceMath.PixelAngleDegrees(60f, 320), 1e-5f);
        }

        private static float PeakOf(SpringPreset preset, float peak)
        {
            Spring s = SpringPresets.Create(preset);
            s.Impulse(CameraJuiceMath.ImpulseForPeak(s, peak));
            float max = 0f;
            for (int i = 0; i < 300; i++)
            {
                float v = s.Step(0f, 1f / 240f);
                if (Mathf.Abs(v) > Mathf.Abs(max)) max = v;
            }
            return max;
        }

        [Test]
        public void ImpulseForPeak_ReachesRequestedPeak_ForCameraSprings()
        {
            Assert.AreEqual(1.5f, PeakOf(SpringPreset.SnappyBouncy, 1.5f), 0.03f, "yalpa +-1,5 derece");
            Assert.AreEqual(-1.5f, PeakOf(SpringPreset.SnappyBouncy, -1.5f), 0.03f);
            float px = CameraJuiceMath.PixelAngleDegrees(60f, 320);
            Assert.AreEqual(px, PeakOf(SpringPreset.Firm, px), px * 0.05f, "sarsinti 1 ic piksel");
        }
    }
}
