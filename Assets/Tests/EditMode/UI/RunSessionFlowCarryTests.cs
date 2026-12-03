using System.Collections.Generic;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Flow gostergesi kosudan kosuya YARIYA DUSMUS tasinir (EndRun'da hesaplanir, bellekte tutulur, kayda yazilmaz).
    /// Gercek PlayerPrefs'e dokunmamak icin PrefsIsolation kullanilir.
    /// </summary>
    public class RunSessionFlowCarryTests
    {
        private readonly PrefsIsolation _iso = new PrefsIsolation();
        private readonly List<GameObject> _gos = new List<GameObject>();
        private RunSession _s;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _iso.Begin();
            _now = 100;
            _s = NewSession();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _gos) Object.DestroyImmediate(go);
            _gos.Clear();
            _iso.End();
        }

        private RunSession NewSession(ISaveStore store = null)
        {
            var go = new GameObject("RunSessionFlowCarryTest");
            _gos.Add(go);
            var s = go.AddComponent<RunSession>();
            s.Init(store, () => _now);
            s.IsPlaying = () => true;
            s.SpeedProvider = () => 10f;
            return s;
        }

        private void Coins(RunSession s, int n)
        {
            for (int i = 0; i < n; i++) { _now += 0.1; s.AddCoin(); }
        }

        private static float Fill(int coins) { return (float)coins / ScoreTuning.FlowCapacityCoins; }

        // KIRILIR: EndRun gostergeyi tasimazsa (Reset 0'a doner) ya da yari yerine tamamini tasirsa.
        [Test]
        public void NextRun_StartsAtHalfOfGauge()
        {
            _s.BeginRun();
            Coins(_s, 40);
            _s.EndRun();
            _s.BeginRun();
            Assert.AreEqual(Fill(20), _s.Fill01, 1e-6f);
            Assert.IsFalse(_s.FeverActive);
            Assert.AreEqual(0, _s.Coins, "coin sayaci ve skor sifirdan");
            Assert.AreEqual(0.0, _s.Score, 1e-9);
        }

        // KIRILIR: Fever'daki olum FlowCapacityCoins / 2 (37) tasimazsa; Fever, seviye ve kapasite yeni kosuda temiz olmali.
        [Test]
        public void DeathDuringFever_CarriesHalfCapacity_NoFeverLevelOrCooldown()
        {
            _s.BeginRun();
            Coins(_s, ScoreTuning.FlowCapacityCoins);
            Assert.IsTrue(_s.FeverActive);
            _s.EndRun();
            _s.BeginRun();
            Assert.AreEqual(Fill(37), _s.Fill01, 1e-6f);
            Assert.IsFalse(_s.FeverActive);
            Assert.AreEqual(0, _s.FeverLevel);
            Assert.AreEqual(ScoreTuning.FlowCapacityCoins, _s.FlowCapacity, "kapasite yine ilk deger");
            Coins(_s, 1); // bekleme yok: coin hemen dolar
            Assert.AreEqual(Fill(38), _s.Fill01, 1e-6f);
        }

        // KIRILIR: tasinan coin sonrasi ilk Fever (75 - tasinan) coin sonra baslamazsa.
        [Test]
        public void CarriedRun_FeverStartsAfterRemainingCoins()
        {
            _s.BeginRun();
            Coins(_s, 40);
            _s.EndRun();
            _s.BeginRun(); // 20 ile basladi
            Coins(_s, ScoreTuning.FlowCapacityCoins - 20 - 1);
            Assert.IsFalse(_s.FeverActive);
            Coins(_s, 1);
            Assert.IsTrue(_s.FeverActive);
        }

        // KIRILIR: tasima birikirse (ikinci olumde 40 ya da 20+kalan olurdu) ya da yeni kosu da Fever'dan olunce 75'e yaklasirsa.
        [Test]
        public void SecondDeath_HalvesAgain_DoesNotAccumulate()
        {
            _s.BeginRun();
            Coins(_s, 40);
            _s.EndRun();
            _s.BeginRun();                 // 20
            Coins(_s, 20);                 // 40
            _s.EndRun();
            _s.BeginRun();
            Assert.AreEqual(Fill(20), _s.Fill01, 1e-6f, "40'in yarisi; 20 + 20 birikmesi degil");
            _s.EndRun();                   // hic coin toplanmadan: 20 -> 10
            _s.BeginRun();
            Assert.AreEqual(Fill(10), _s.Fill01, 1e-6f);
        }

        [Test]
        public void RepeatedFeverDeaths_StayAtHalfCapacity_NeverAboveFirstCapacity()
        {
            for (int run = 0; run < 4; run++)
            {
                _s.BeginRun();
                Coins(_s, ScoreTuning.FlowCapacityCoins); // her kosuda Fever'a dolana dek coin (tasinanla da dolar)
                Assert.IsTrue(_s.FeverActive, "kosu " + run);
                _s.EndRun();
            }
            _s.BeginRun();
            Assert.AreEqual(Fill(37), _s.Fill01, 1e-6f);
            Assert.Less(_s.Fill01, 1f);
        }

        // KIRILIR: Fever sonrasi bekleme tasinirsa ya da bekleme icinde olunce gosterge dolu sayilirsa.
        [Test]
        public void DeathDuringCooldown_CarriesNothing()
        {
            _s.BeginRun();
            Coins(_s, ScoreTuning.FlowCapacityCoins);
            _now += ScoreTuning.FeverMaxTotalSeconds + 0.01;
            _s.Tick(0.016f); // Fever dogal bitti, bekleme basladi
            Assert.IsFalse(_s.FeverActive);
            _s.EndRun();
            _s.BeginRun();
            Assert.AreEqual(0f, _s.Fill01, 1e-6f);
            Coins(_s, 1); // yeni kosuda bekleme yok
            Assert.AreEqual(Fill(1), _s.Fill01, 1e-6f);
        }

        // KIRILIR: tekrar EndRun (etkisiz) tasimayi degistirirse; kosu surmezken cagri tasimayi sifirlarsa.
        [Test]
        public void SecondEndRunCall_IsNoOp_ForCarry()
        {
            _s.BeginRun();
            Coins(_s, 40);
            Assert.IsTrue(_s.EndRun());
            Assert.IsFalse(_s.EndRun());
            _s.BeginRun();
            Assert.AreEqual(Fill(20), _s.Fill01, 1e-6f);
        }

        // KIRILIR: yeni RunSession (ya da yeniden Init) tasinan degerle baslarsa; ayni depoyu kullansa bile 0 olmali.
        [Test]
        public void NewSession_AndReInit_StartAtZero()
        {
            _s.BeginRun();
            Coins(_s, 40);
            _s.EndRun();

            RunSession fresh = NewSession(); // ayni varsayilan (bellek) depo
            Assert.AreEqual(0f, fresh.Fill01, 1e-6f);
            fresh.BeginRun();
            Assert.AreEqual(0f, fresh.Fill01, 1e-6f);

            _s.Init(null, () => _now);
            _s.BeginRun();
            Assert.AreEqual(0f, _s.Fill01, 1e-6f, "Init sayaclari ve tasimayi sifirlar");
        }

        // KIRILIR: tasima kalici depoya yazilirsa (ek anahtar) ya da yeni oturum depodan okursa.
        [Test]
        public void Carry_IsNotWrittenToStore()
        {
            var plain = new RecordingStore();
            RunSession a = NewSession(plain);
            a.BeginRun();
            a.EndRun();             // 0 coin: tasima yok
            var carried = new RecordingStore();
            RunSession b = NewSession(carried);
            b.BeginRun();
            Coins(b, 40);
            b.EndRun();
            b.BeginRun();
            Assert.AreEqual(Fill(20), b.Fill01, 1e-6f);
            b.EndRun();

            CollectionAssert.AreEquivalent(plain.Keys, carried.Keys, "tasima ek anahtar yazmaz");
            RunSession c = NewSession(carried); // ayni depodan yeni oturum
            Assert.AreEqual(0f, c.Fill01, 1e-6f);
            c.BeginRun();
            Assert.AreEqual(0f, c.Fill01, 1e-6f);
        }

        private sealed class RecordingStore : ISaveStore
        {
            private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();
            public IEnumerable<string> Keys { get { return _ints.Keys; } }
            public int GetInt(string key, int defaultValue) { return _ints.TryGetValue(key, out int v) ? v : defaultValue; }
            public void SetInt(string key, int value) { _ints[key] = value; }
            public void Save() { }
        }
    }
}
