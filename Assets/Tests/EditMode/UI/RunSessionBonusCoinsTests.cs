using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// RunSession.AddBonusCoins (hediye coin'leri). Coin sayaci ve skor n kadar artar, Cift Coin CARPMAZ,
    /// Flow toplam en cok +1 coin esdegeri (Fill01 +1/FlowCapacityCoins) kazanir; normal coin Flow'a +1/coin aynen.
    /// </summary>
    public class RunSessionBonusCoinsTests
    {
        private GameObject _go;
        private RunSession _s;
        private double _now;
        private const float OneCoin = 1f / ScoreTuning.FlowCapacityCoins;

        [SetUp]
        public void SetUp()
        {
            _now = 100;
            _go = new GameObject("RunSessionBonusTest");
            _s = _go.AddComponent<RunSession>();
            _s.Init(new InMemorySaveStore(), () => _now);
            _s.IsPlaying = () => true;
            _s.SpeedProvider = () => 10f;
            _s.BeginRun();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
        }

        [Test]
        public void Gem_Five_CoinsPlusFive_FlowAtMostOneCoin_ScoreUnmultiplied()
        {
            _s.AddBonusCoins(5);
            Assert.AreEqual(5, _s.Coins);
            Assert.AreEqual(OneCoin, _s.Fill01, 1e-5f, "Flow +1 coin esdegeri (0,1), 0,5 degil");
            Assert.AreEqual(5 * ScoreTuning.CoinPoints, _s.Score, 1e-9);
        }

        [Test]
        public void CoinRain_Ten_NoFever_CoinsPlusTen()
        {
            _s.AddBonusCoins(ScoreTuning.FlowCapacityCoins);
            Assert.AreEqual(ScoreTuning.FlowCapacityCoins, _s.Coins);
            Assert.IsFalse(_s.FeverActive, "hediye Fever'i bir anda doldurmaz");
            Assert.AreEqual(OneCoin, _s.Fill01, 1e-5f);
        }

        [Test]
        public void DoubleCoins_DoNotMultiplyBonusCoins_ButStillDoubleNormalCoins()
        {
            _s.SetCoinsDoubled(true);
            _s.AddBonusCoins(5);
            Assert.AreEqual(5, _s.Coins, "hediye coin'i carpilmaz (hep 5)");
            _s.AddBonusCoins(10);
            Assert.AreEqual(15, _s.Coins);
            _s.AddCoin();
            Assert.AreEqual(17, _s.Coins, "normal coin Cift Coin ile +2 (pozitif kontrol)");
        }

        [Test]
        public void NormalCoins_StillOneFlowCoinEach()
        {
            for (int i = 1; i <= 3; i++)
            {
                _s.AddCoin();
                Assert.AreEqual(i * OneCoin, _s.Fill01, 1e-5f, i + ". coin");
            }
        }

        [Test]
        public void Bonus_AddsExactlyOneFlowCoin_OnTopOfExistingStreak()
        {
            for (int i = 0; i < 4; i++) _s.AddCoin();
            _s.AddBonusCoins(10);
            Assert.AreEqual(5 * OneCoin, _s.Fill01, 1e-5f, "4 coin + hediye = 5 coin esdegeri");
            Assert.IsFalse(_s.FeverActive);
            Assert.AreEqual(14, _s.Coins);
        }

        [Test]
        public void Bonus_NotRunning_OrNonPositive_DoesNothing()
        {
            _s.AddBonusCoins(0);
            _s.AddBonusCoins(-3);
            Assert.AreEqual(0, _s.Coins);
            Assert.AreEqual(0f, _s.Fill01);
            _s.AddBonusCoins(2);
            _s.EndRun();
            int coins = _s.Coins;
            double score = _s.Score;
            _s.AddBonusCoins(5);
            Assert.IsFalse(_s.Running);
            Assert.AreEqual(coins, _s.Coins, "kosu bitti: coin eklenmez");
            Assert.AreEqual(score, _s.Score, 1e-9);
        }
    }
}
