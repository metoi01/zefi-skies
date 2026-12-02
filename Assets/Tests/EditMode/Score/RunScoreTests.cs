using System;
using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    public class RunScoreTests
    {
        private const double Eps = 1e-9;

        private FlowMeter _flow;
        private RunScore _run;

        [SetUp]
        public void SetUp()
        {
            _flow = new FlowMeter();
            _run = new RunScore(_flow);
        }

        private void StartFever(double now = 0)
        {
            for (int i = 0; i < ScoreTuning.FlowCapacityCoins; i++)
            {
                _flow.AddCoin(now);
            }
            Assert.IsTrue(_flow.FeverActive);
        }

        // KIRILIR: skor hizi hesaba katmazsa (yalniz dt ile artarsa iki oran esit cikar).
        [Test]
        public void Score_GrowsProportionallyToSpeed()
        {
            var slow = new RunScore(new FlowMeter());
            var fast = new RunScore(new FlowMeter());
            slow.Tick(1.0, 10f);
            fast.Tick(1.0, 30f);
            Assert.AreEqual(3.0, fast.Score / slow.Score, Eps);
            Assert.AreEqual(10.0 * ScoreTuning.DistancePointsPerMeter, slow.Score, Eps);
        }

        // KIRILIR: skor dt'ye dogrusal degilse (parcali ve tek adim ayni olmali).
        [Test]
        public void Score_IsIndependentOfTickSplitting()
        {
            var one = new RunScore(new FlowMeter());
            one.Tick(1.0, 12f);
            for (int i = 0; i < 100; i++) _run.Tick(0.01, 12f);
            Assert.AreEqual(one.Score, _run.Score, 1e-6);
            Assert.AreEqual(one.Distance, _run.Distance, 1e-6);
        }

        // KIRILIR: mesafe metre (hiz x sure) olarak birikmezse.
        [Test]
        public void Distance_AccumulatesMeters()
        {
            _run.Tick(2.0, 10f);
            _run.Tick(0.5, 20f);
            Assert.AreEqual(30.0, _run.Distance, Eps);
        }

        // KIRILIR: negatif/sifir/NaN girdi guard'i kalkarsa (skor geri gider ya da NaN olur).
        [Test]
        public void Tick_IgnoresNonPositiveAndNaNInput()
        {
            _run.Tick(-1.0, 10f);
            _run.Tick(1.0, -10f);
            _run.Tick(double.NaN, 10f);
            _run.Tick(1.0, float.NaN);
            _run.Tick(0.0, 10f);
            Assert.AreEqual(0.0, _run.Score, Eps);
            Assert.AreEqual(0.0, _run.Distance, Eps);
        }

        // KIRILIR: near-miss carpani artmazsa ya da MultiplierMax siniri (5) kalkarsa.
        [Test]
        public void NearMiss_RaisesMultiplierFromOneToFive_ThenCaps()
        {
            Assert.AreEqual(1, _run.NearMissMultiplier);
            for (int expected = 2; expected <= ScoreTuning.MultiplierMax; expected++)
            {
                _run.AddNearMiss();
                Assert.AreEqual(expected, _run.NearMissMultiplier);
            }
            _run.AddNearMiss();
            _run.AddNearMiss();
            Assert.AreEqual(ScoreTuning.MultiplierMax, _run.NearMissMultiplier);

            _run.Tick(1.0, 10f);
            Assert.AreEqual(10.0 * ScoreTuning.MultiplierMax, _run.Score, Eps);
        }

        // KIRILIR: OnHit carpani 1'e dondurmezse; ya da Fever'i bitirirse.
        [Test]
        public void OnHit_ResetsMultiplier_ButKeepsFever()
        {
            _run.AddNearMiss();
            _run.AddNearMiss();
            StartFever();
            Assert.AreEqual(3 * 2, _run.TotalMultiplier);

            _run.OnHit();
            Assert.AreEqual(1, _run.NearMissMultiplier);
            Assert.IsTrue(_flow.FeverActive, "OnHit Fever'i bitirmemeli");
            Assert.AreEqual(2, _run.TotalMultiplier);
        }

        // KIRILIR: OnHit sonrasi skor eski carpanla akmaya devam ederse.
        [Test]
        public void OnHit_StopsMultiplierEffectOnScore()
        {
            _run.AddNearMiss();
            _run.AddNearMiss(); // x3
            _run.OnHit();
            _run.Tick(1.0, 10f);
            Assert.AreEqual(10.0, _run.Score, Eps);
        }

        // KIRILIR: Fever (seviye 1) 2x uygulamazsa; sure bitince 1x'e donmezse (tam FeverDurationSeconds, now'a gore).
        [Test]
        public void Fever_DoublesScore_ForExactlyFeverDuration()
        {
            StartFever(now: 0);

            _flow.Tick(FlowFeverEdge(-0.001));
            double before = _run.Score;
            _run.Tick(1.0, 10f);
            Assert.AreEqual(10.0 * 2, _run.Score - before, Eps);

            _flow.Tick(FlowFeverEdge(0));
            before = _run.Score;
            _run.Tick(1.0, 10f);
            Assert.AreEqual(10.0, _run.Score - before, Eps, "sure dolunca 1x'e donmeli");
        }

        private static double FlowFeverEdge(double offset)
        {
            return ScoreTuning.FeverDurationSeconds + offset;
        }

        // KIRILIR: near-miss ve Fever carpanlari carpilmazsa (toplanir ya da biri atlanirsa).
        [Test]
        public void NearMissAndFever_Multiply()
        {
            _run.AddNearMiss();
            _run.AddNearMiss(); // x3
            StartFever();
            _run.Tick(1.0, 10f);
            Assert.AreEqual(10.0 * 3 * 2, _run.Score, Eps);
        }

        // KIRILIR: coin puani ya da toplam carpan coin'e uygulanmazsa.
        [Test]
        public void Coin_ScoresBasePointsTimesMultiplier()
        {
            _run.AddCoin();
            Assert.AreEqual(ScoreTuning.CoinPoints, _run.Score, Eps);
            Assert.AreEqual(1, _run.Coins);

            _run.AddNearMiss(); // x2
            _run.AddCoin();
            Assert.AreEqual(ScoreTuning.CoinPoints * 3, _run.Score, Eps);
            Assert.AreEqual(2, _run.Coins);
        }

        // KIRILIR: cift coin carpani uygulanmazsa; kapatinca geri donmezse; Coins sayaci cift sayarsa.
        [Test]
        public void DoubleCoins_DoublesCoinPoints_OnlyWhileOn()
        {
            _run.SetCoinsDoubled(true);
            _run.AddCoin();
            Assert.AreEqual(ScoreTuning.CoinPoints * ScoreTuning.DoubleCoinFactor, _run.Score, Eps);
            Assert.AreEqual(1, _run.Coins, "cift coin sayaci ikiye katlamaz");

            _run.SetCoinsDoubled(false);
            double before = _run.Score;
            _run.AddCoin();
            Assert.AreEqual(ScoreTuning.CoinPoints, _run.Score - before, Eps);
        }

        // KIRILIR: cift coin, near-miss ve Fever birlikte carpilmazsa.
        [Test]
        public void DoubleCoins_StackWithNearMissAndFever()
        {
            _run.AddNearMiss(); // x2
            StartFever();
            _run.SetCoinsDoubled(true);
            _run.AddCoin();
            Assert.AreEqual(
                ScoreTuning.CoinPoints * 2 * 2 * ScoreTuning.DoubleCoinFactor,
                _run.Score, Eps);
        }

        // KIRILIR: Fever seviye 1 carpani degisirse. Tasarim belgesi: Fever 2x (L2 3x, L3 4x: FeverBoostCoreTests).
        [Test]
        public void ScoreTuning_FeverMultiplier_IsTwo()
        {
            Assert.AreEqual(2, ScoreTuning.FeverMultiplier);
        }

        // KIRILIR: null FlowMeter kabul edilirse (Fever bilgisi olmadan sessizce yanlis skor).
        [Test]
        public void Constructor_RejectsNullFlow()
        {
            Assert.Throws<ArgumentNullException>(() => new RunScore(null));
        }
    }
}
