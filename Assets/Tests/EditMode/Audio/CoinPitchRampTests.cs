using Bendrunner.Audio;
using NUnit.Framework;

namespace Bendrunner.Tests.Audio
{
    // Coin nota dizisi: majör pentatonik G4 A4 C5 D5 E5 merdiveni, sonra C5-E5 yaylanmasi (kisilarak), 2 sn alimsizlikta sifirlama.
    public class CoinPitchRampTests
    {
        [Test]
        public void FirstCoin_IsFirstNote_StepZero()
        {
            var ramp = new CoinPitchRamp();
            Assert.AreEqual(0, ramp.RegisterCoin(10.0));
            Assert.AreEqual(0, ramp.Step);
        }

        [Test]
        public void Scale_IsMajorPentatonic_G4_A4_C5_D5_E5()
        {
            double[] expected = { 392.00, 440.00, 523.25, 587.33, 659.26 };
            Assert.AreEqual(5, CoinPitchRamp.Steps);
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], CoinPitchRamp.FrequencyForStep(i), 0.01, "nota " + i);
        }

        [Test]
        public void Scale_StaysInsideOneOctave_AndAscends()
        {
            for (int i = 1; i < CoinPitchRamp.Steps; i++)
                Assert.Greater(CoinPitchRamp.FrequencyForStep(i), CoinPitchRamp.FrequencyForStep(i - 1));
            Assert.Less(CoinPitchRamp.FrequencyForStep(CoinPitchRamp.Steps - 1), 2.0 * CoinPitchRamp.FrequencyForStep(0));
        }

        [Test]
        public void ChainedCoins_ClimbOneDegreeEach()
        {
            var ramp = new CoinPitchRamp();
            for (int n = 0; n < CoinPitchRamp.Steps; n++)
                Assert.AreEqual(n, ramp.RegisterCoin(n * 0.5), "zincir " + n);
        }

        // KIRILIR: merdiven sonunda basa donus (eski C5 D5 E5 G5 A5 C5 D5... "didididi" dongusu) geri gelirse.
        [Test]
        public void SixthCoinAndBeyond_SettleIntoC5E5Sway_NoWrapToFirstNote()
        {
            var ramp = new CoinPitchRamp();
            int[] expected = { 0, 1, 2, 3, 4, 2, 4, 2, 4, 2, 4 };
            for (int n = 0; n < expected.Length; n++)
                Assert.AreEqual(expected[n], ramp.RegisterCoin(n * 0.4), "coin " + (n + 1));
        }

        [Test]
        public void Sway_NeverClimbsAboveTopNote_NorReturnsToFirstNote()
        {
            var ramp = new CoinPitchRamp();
            double top = CoinPitchRamp.FrequencyForStep(CoinPitchRamp.Steps - 1);
            for (int n = 0; n < 40; n++)
            {
                int step = ramp.RegisterCoin(n * 0.4);
                Assert.LessOrEqual(CoinPitchRamp.FrequencyForStep(step), top + 1e-9);
                if (n >= CoinPitchRamp.Steps) Assert.AreNotEqual(0, step, "zincirde ilk notaya donus yok (coin " + (n + 1) + ")");
            }
        }

        // KIRILIR: yaylanmada kisilma kaldirilirsa (uzun zincir hep ayni siddette "dit dit dit").
        [Test]
        public void LongChain_GetsQuieter_DownToFloor_ClimbStaysFull()
        {
            var ramp = new CoinPitchRamp();
            double prev = 0.0;
            for (int n = 0; n < 20; n++)
            {
                ramp.RegisterCoin(n * 0.4);
                if (n < CoinPitchRamp.Steps) Assert.AreEqual(0.0, ramp.LastGainDb, 1e-12, "merdiven tam ses (coin " + (n + 1) + ")");
                else Assert.LessOrEqual(ramp.LastGainDb, prev, "yaylanma kisiliyor (coin " + (n + 1) + ")");
                prev = ramp.LastGainDb;
            }
            Assert.AreEqual(-6.0, ramp.LastGainDb, 1e-9, "20. coin: en dusuk -6 dB");
            Assert.Less(CoinPitchRamp.GainDbForChainIndex(CoinPitchRamp.Steps), -1.0, "ilk yaylanma notasi kisik");
        }

        [Test]
        public void TwoSecondsAfterLastCoin_ResetsToFirstNote()
        {
            var ramp = new CoinPitchRamp();
            ramp.RegisterCoin(0.0);
            ramp.RegisterCoin(0.5);
            ramp.RegisterCoin(1.0);
            Assert.AreEqual(2, ramp.Step);

            Assert.AreEqual(0, ramp.RegisterCoin(3.5)); // son coin'den 2.5 sn sonra
        }

        [Test]
        public void ExactlyAtBoundary_Resets_JustBeforeBoundary_Chains()
        {
            var atBoundary = new CoinPitchRamp();
            atBoundary.RegisterCoin(5.0);
            atBoundary.RegisterCoin(5.5);
            atBoundary.RegisterCoin(7.5); // tam 2.0 sn: ilk nota
            Assert.AreEqual(0, atBoundary.Step);

            var justBefore = new CoinPitchRamp();
            justBefore.RegisterCoin(5.0);
            justBefore.RegisterCoin(5.5);
            justBefore.RegisterCoin(7.499); // 1.999 sn: devam
            Assert.AreEqual(2, justBefore.Step);
        }

        [Test]
        public void ResetWindow_IsMeasuredFromLastCoin_NotFromFirst()
        {
            var ramp = new CoinPitchRamp();
            // her biri onceki coin'den 1.5 sn sonra: toplam 6 sn gecse de zincir surer
            for (int n = 0; n < 5; n++) ramp.RegisterCoin(n * 1.5);
            Assert.AreEqual(4, ramp.Step);
        }

        [Test]
        public void TimeGoingBackwards_StartsOver()
        {
            var ramp = new CoinPitchRamp();
            ramp.RegisterCoin(100.0);
            ramp.RegisterCoin(100.5);
            ramp.RegisterCoin(1.0); // saat geri sardi (ornegin yeni oturum)
            Assert.AreEqual(0, ramp.Step);
        }

        [Test]
        public void Reset_ForgetsTheChain()
        {
            var ramp = new CoinPitchRamp();
            ramp.RegisterCoin(0.0);
            ramp.RegisterCoin(0.1);
            ramp.Reset();
            Assert.AreEqual(0, ramp.Step);
            Assert.AreEqual(0, ramp.RegisterCoin(0.2), "Reset sonrasi ilk coin yeniden ilk nota");
        }

        [Test]
        public void FrequencyForStep_RejectsOutOfRange()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => CoinPitchRamp.FrequencyForStep(-1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => CoinPitchRamp.FrequencyForStep(CoinPitchRamp.Steps));
        }
    }
}
