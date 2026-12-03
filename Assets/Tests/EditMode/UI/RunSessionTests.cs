using System;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    public class RunSessionTests
    {
        private GameObject _go;
        private RunSession _s;
        private InMemorySaveStore _store;
        private double _now;
        private int _finishedCount;
        private RunResult _lastFinished;

        [SetUp]
        public void SetUp()
        {
            _now = 100;
            _finishedCount = 0;
            _store = new InMemorySaveStore();
            _go = new GameObject("RunSessionTest");
            _s = _go.AddComponent<RunSession>();
            Configure(_s, _store);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
        }

        private void Configure(RunSession s, ISaveStore store)
        {
            s.Init(store, () => _now);
            s.IsPlaying = () => true;
            s.SpeedProvider = () => 10f;
            s.RunFinished += r => { _finishedCount++; _lastFinished = r; };
        }

        [Test]
        public void Coin_ArtirirSkoruVeFlowu()
        {
            _s.BeginRun();
            _s.AddCoin();

            Assert.AreEqual(1, _s.Coins);
            Assert.AreEqual(ScoreTuning.CoinPoints, _s.Score, 1e-9);
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, _s.Fill01, 1e-6f);
        }

        [Test]
        public void Coin_KosuSurmuyorkenSayilmaz()
        {
            _s.AddCoin();
            Assert.AreEqual(0, _s.Coins);
            Assert.AreEqual(0f, _s.Fill01);
        }

        // Cift coin sayaci ve kaydi da +2 yapar (gercekten kazanilan coin); puan yine x2, Flow tek coin.
        // Mutasyon: RunSession.AddCoin'deki CoinsDoubledCount dongusu kaldirilirsa Coins 1 kalir -> KIRMIZI.
        [Test]
        public void CiftCoin_SayiyiVePuaniIkiyeKatlar_FlowTekCoin()
        {
            _s.BeginRun();
            _s.SetCoinsDoubled(true);
            _s.AddCoin();

            Assert.AreEqual(2, _s.Coins);
            Assert.AreEqual(ScoreTuning.CoinPoints * ScoreTuning.DoubleCoinFactor, _s.Score, 1e-9);
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, _s.Fill01, 1e-6f);

            _s.SetCoinsDoubled(false);
            _s.AddCoin();
            Assert.AreEqual(3, _s.Coins);
        }

        private void FillFlow()
        {
            for (int i = 0; i < ScoreTuning.FlowCapacityCoins; i++)
            {
                _now += 0.1;
                _s.AddCoin();
            }
        }

        [Test]
        public void Fever_BesSaniyeSonraBiter()
        {
            _s.BeginRun();
            FillFlow();
            Assert.IsTrue(_s.FeverActive);
            Assert.AreEqual(ScoreTuning.FeverDurationSeconds, _s.FeverRemaining, 1e-6);

            _now += ScoreTuning.FeverDurationSeconds - 0.1;
            _s.Tick(0.016f);
            Assert.IsTrue(_s.FeverActive, "5 sn dolmadan Fever bitmemeli");

            _now += 0.1;
            _s.Tick(0.016f);
            Assert.IsFalse(_s.FeverActive);
            Assert.AreEqual(0f, _s.Fill01);
        }

        [Test]
        public void NearMiss_CarpaniArtirir_OnHitSifirlar()
        {
            _s.BeginRun();
            Assert.IsTrue(_s.ReportNearMiss(1, 0.3f, true));
            Assert.IsTrue(_s.ReportNearMiss(2, 0.3f, true));
            Assert.AreEqual(3, _s.NearMissMultiplier);

            _s.ReportHit();
            Assert.AreEqual(ScoreTuning.BaseMultiplier, _s.NearMissMultiplier);
        }

        [Test]
        public void NearMiss_AyniEngelTekSayilir_GecilmeyenSayilmaz()
        {
            _s.BeginRun();
            Assert.IsFalse(_s.ReportNearMiss(7, 0.3f, false));
            Assert.IsTrue(_s.ReportNearMiss(7, 0.3f, true));
            Assert.IsFalse(_s.ReportNearMiss(7, 0.3f, true));
            Assert.AreEqual(2, _s.NearMissMultiplier);
        }

        [Test]
        public void Tick_OynanmiyorkenIlerlemez()
        {
            _s.BeginRun();
            _s.IsPlaying = () => false;
            _s.Tick(1f);
            Assert.AreEqual(0.0, _s.Distance);

            _s.IsPlaying = () => true;
            _s.Tick(1f);
            Assert.AreEqual(10.0, _s.Distance, 1e-9);
        }

        // KIRILIR: yeni-rekor mantigi bozulursa (ornegin her kosuda NewBest ya da hic).
        [Test]
        public void SubmitRun_RekorYalnizBirKezNewBest()
        {
            _s.BeginRun();
            _s.Tick(1f);
            _s.AddCoin();

            Assert.IsTrue(_s.EndRun());
            Assert.AreEqual(1, _finishedCount);
            Assert.IsTrue(_lastFinished.NewBestScore);
            Assert.IsTrue(_lastFinished.NewBestDistance);

            Assert.IsFalse(_s.EndRun(), "ikinci EndRun etkisiz olmali");
            Assert.AreEqual(1, _finishedCount, "RunFinished tek kez yayinlanmali");
            Assert.AreEqual((int)_s.Score, _s.BestScore);
        }

        [Test]
        public void IkinciKosuda_EskiRekorKorunur()
        {
            _s.BeginRun();
            _s.Tick(5f); // 50 m
            _s.EndRun();
            int best = _s.BestScore;
            Assert.Greater(best, 0);

            _s.BeginRun();
            _s.Tick(1f); // 10 m: daha dusuk
            _s.EndRun();

            Assert.IsFalse(_lastFinished.NewBestScore);
            Assert.AreEqual(2, _finishedCount);
            Assert.AreEqual(best, _s.BestScore);
            Assert.AreEqual(best, _lastFinished.BestScore);
        }

        [Test]
        public void YenidenBaslama_TumSayaclariSifirlar()
        {
            _s.BeginRun();
            FillFlow();
            _s.ReportNearMiss(1, 0.3f, true);
            _s.Tick(2f);
            _s.EndRun();

            _s.BeginRun();
            Assert.AreEqual(0.0, _s.Score);
            Assert.AreEqual(0.0, _s.Distance);
            Assert.AreEqual(0, _s.Coins);
            // Flow gostergesi sifirlanmaz, yariya duser: Fever'dayken biten kosu FlowCapacityCoins / 2 tasir (bkz. RunSessionFlowCarryTests).
            Assert.AreEqual((ScoreTuning.FlowCapacityCoins / 2) / (float)ScoreTuning.FlowCapacityCoins, _s.Fill01, 1e-6f);
            Assert.IsFalse(_s.FeverActive);
            Assert.AreEqual(ScoreTuning.BaseMultiplier, _s.NearMissMultiplier);
        }

        [Test]
        public void EndRun_KosuBaslamadanKayitYazmaz()
        {
            Assert.IsFalse(_s.EndRun());
            Assert.AreEqual(0, _finishedCount);
            Assert.AreEqual(0, _store.SaveCount);
        }

        [Test]
        public void SesTercihi_KalicidirYeniOturumdaYuklenir()
        {
            Assert.IsTrue(_s.SoundOn);
            _s.SetSoundOn(false);

            var go2 = new GameObject("RunSessionTest2");
            try
            {
                var s2 = go2.AddComponent<RunSession>();
                s2.Init(_store, () => _now);
                Assert.IsFalse(s2.SoundOn);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go2);
            }
        }
    }
}
