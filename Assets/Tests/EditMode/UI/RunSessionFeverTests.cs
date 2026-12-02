using System.Collections.Generic;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>Fever Boost oturum baglantisi: olaylar (Started/LevelUp/Ended), seviye 3 bonusu, carpanin skora yansimasi, HUD etiketi.</summary>
    public class RunSessionFeverTests
    {
        private GameObject _go;
        private RunSession _s;
        private double _now;
        private readonly List<string> _events = new List<string>();
        private System.Action<int> _onStart, _onLevel;
        private System.Action _onEnd;

        [SetUp]
        public void SetUp()
        {
            _now = 100;
            _events.Clear();
            _go = new GameObject("RunSessionFeverTest");
            _s = _go.AddComponent<RunSession>();
            _s.Init(new InMemorySaveStore(), () => _now);
            _s.IsPlaying = () => true;
            _s.SpeedProvider = () => 10f;
            _onStart = l => _events.Add("start" + l);
            _onLevel = l => _events.Add("level" + l);
            _onEnd = () => _events.Add("end");
            FeverEvents.FeverStarted += _onStart;
            FeverEvents.FeverLevelUp += _onLevel;
            FeverEvents.FeverEnded += _onEnd;
        }

        [TearDown]
        public void TearDown()
        {
            FeverEvents.FeverStarted -= _onStart;
            FeverEvents.FeverLevelUp -= _onLevel;
            FeverEvents.FeverEnded -= _onEnd;
            Object.DestroyImmediate(_go);
        }

        private void Coins(int n)
        {
            for (int i = 0; i < n; i++) { _now += 0.1; _s.AddCoin(); }
        }

        // KIRILIR: olaylar yayilmazsa / yanlis seviyeyle yayilirsa; yigma kaldirilirsa (level2/level3 gelmez).
        [Test]
        public void Events_StartLevelUpEnd_InOrder()
        {
            _s.BeginRun();
            Coins(ScoreTuning.FlowCapacityCoins);
            Assert.AreEqual(1, _s.FeverLevel);
            Coins(ScoreTuning.FeverRefillCoins);
            Assert.AreEqual(2, _s.FeverLevel);
            Coins(ScoreTuning.FeverRefillCoins);
            Assert.AreEqual(3, _s.FeverLevel);
            _now += ScoreTuning.FeverMaxTotalSeconds + 0.01;
            _s.Tick(0.016f);
            Assert.AreEqual(0, _s.FeverLevel);
            CollectionAssert.AreEqual(new[] { "start1", "level2", "level3", "end" }, _events);
        }

        // KIRILIR: seviye 3 yeniden dolumunda sabit bonus verilmezse, carpanla buyurse ya da olay yayilmazsa.
        [Test]
        public void MaxLevelRefill_GivesFlatBonus()
        {
            _s.BeginRun();
            Coins(ScoreTuning.FlowCapacityCoins + 2 * ScoreTuning.FeverRefillCoins); // L3
            Coins(ScoreTuning.FeverRefillCoins - 1);
            double before = _s.Score;
            _now += 0.1;
            _s.AddCoin(); // son coin: L3te dolum
            double coinPart = ScoreTuning.CoinPoints * ScoreTuning.FeverMultiplierFor(3);
            Assert.AreEqual(coinPart + ScoreTuning.FeverMaxLevelBonusPoints, _s.Score - before, 1e-6);
            Assert.AreEqual(1, _s.FeverMaxLevelBonuses);
            Assert.AreEqual(3, _s.FeverLevel);
            Assert.AreEqual("level3", _events[_events.Count - 1]);
        }

        // KIRILIR: seviye carpani mesafe skoruna yansimazsa.
        [Test]
        public void LevelMultiplier_AppliesToDistanceScore()
        {
            _s.BeginRun();
            Coins(ScoreTuning.FlowCapacityCoins + ScoreTuning.FeverRefillCoins); // L2
            Assert.AreEqual(3, _s.TotalMultiplier);
            double before = _s.Score;
            _s.Tick(1f); // 10 m x 1 puan x 3
            Assert.AreEqual(30.0, _s.Score - before, 1e-6);
        }

        // KIRILIR: olumde / yeniden baslamada FeverEnded yayilirsa (ses kurali: yalniz dogal bitiste).
        [Test]
        public void EndRunOrReset_DoesNotRaiseEnded()
        {
            _s.BeginRun();
            Coins(ScoreTuning.FlowCapacityCoins);
            _s.EndRun();
            _s.BeginRun();
            Assert.AreEqual(0, _s.FeverLevel);
            CollectionAssert.DoesNotContain(_events, "end");
        }

        // KIRILIR: etiket seviyenin carpanini gostermezse ya da ASCII disi karakter icerirse.
        [Test]
        public void HudLabel_ShowsMultiplier()
        {
            Assert.AreEqual("x2", UiStrings.FeverMultiplierLabel(1));
            Assert.AreEqual("x3", UiStrings.FeverMultiplierLabel(2));
            Assert.AreEqual("x4", UiStrings.FeverMultiplierLabel(3));
            Assert.AreEqual("x4", UiStrings.FeverMultiplierLabel(7));
            Assert.AreSame(UiStrings.FeverMultiplierLabel(2), UiStrings.FeverMultiplierLabel(2), "onbellekli (karede ayirma yok)");
        }
    }
}
