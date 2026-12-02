using System.Collections;
using System.Collections.Generic;
using Bendrunner.Audio;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Fever sesleri gercek Level sahnesinde (FeverBridge -> AudioDirector): Flow dolunca FeverStart 1 kez, her seviye
    /// atlamada FeverLevelUp 1 kez, dogal bitiste FeverEnd 1 kez; baslangic/bitis icin cift ses yok (olaylara ses baglanmadi,
    /// yalniz FeverBridge kenar yoklamasi); ses kapaliyken hicbiri calmaz; FeverBridge kapaninca abonelik kalmaz.
    /// Her istek AudioDirector.PlayRequested ile sayilir (RepeatInterval ile atlananlar da gorunur: cift istek yakalanir).
    /// </summary>
    public class FeverAudioWiringTests
    {
        private GameObject _coin;
        private double _t;
        private readonly List<(SfxId id, bool played)> _log = new List<(SfxId, bool)>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            _log.Clear();
            yield return LoadScene("Level");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_coin != null) Object.Destroy(_coin);
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private GameWiring Prepare()
        {
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            IsolateFromWorld(w);
            _coin = new GameObject("FeverAudioTestCoin");
            _t = Time.timeAsDouble;
            w.Ui.Session.Clock = () => _t;                 // Fever suresini elle ilerletmek icin
            w.Audio.Clock = () => _t;                      // RepeatInterval da ayni saatten
            w.Audio.PlayRequested = (t, id, pitch, played) => _log.Add((id, played));
            return w;
        }

        private void Coins(GameWiring w, int n)
        {
            _coin.transform.position = w.Player.player.transform.position + Vector3.up;
            for (int i = 0; i < n; i++) CollisionDetection.CollidedCoin?.Invoke(_coin);
        }

        private int Requests(SfxId id)
        {
            int n = 0;
            foreach (var e in _log) if (e.id == id) n++;
            return n;
        }

        private int Played(SfxId id)
        {
            int n = 0;
            foreach (var e in _log) if (e.id == id && e.played) n++;
            return n;
        }

        // KIRILIR (mutasyon): FeverBridge'te FeverLevelUp aboneligi kaldirilirsa (LevelUp 0), Fever olaylarina ikinci bir
        // ses baglanirsa (Start/End 2), seviye 3 yeniden dolumda ses calmazsa ya da bitis sesi gelmezse.
        [UnityTest, Timeout(180000)]
        public IEnumerator FeverSounds_StartOnce_LevelUpPerLevel_EndOnce_NoDoubles()
        {
            GameWiring w = Prepare();
            RunSession s = w.Ui.Session;
            yield return Frames(30);
            _log.Clear();
            Assert.IsTrue(w.Audio.IsEnabled && !w.Audio.IsLocked, "ses acik ve kilitsiz");

            Coins(w, ScoreTuning.FlowCapacityCoins);
            yield return Frames(3);
            Assert.AreEqual(1, s.FeverLevel);
            Assert.AreEqual(1, Requests(SfxId.FeverStart), "FeverStart istegi tam 1");
            Assert.AreEqual(1, Played(SfxId.FeverStart), "FeverStart 1 kez calindi");
            Assert.AreEqual(0, Requests(SfxId.FeverLevelUp), "ilk Fever seviye atlama sesi vermez");

            _t += 1.0;
            Coins(w, ScoreTuning.FeverRefillCoins);
            yield return Frames(3);
            Assert.AreEqual(2, s.FeverLevel);
            Assert.AreEqual(1, Requests(SfxId.FeverLevelUp), "L2: FeverLevelUp istegi 1");
            Assert.AreEqual(1, Played(SfxId.FeverLevelUp), "L2: ses 1 kez calindi");

            _t += 1.0;
            Coins(w, ScoreTuning.FeverRefillCoins);
            yield return Frames(3);
            Assert.AreEqual(3, s.FeverLevel);
            Assert.AreEqual(2, Requests(SfxId.FeverLevelUp), "L3: ikinci seviye atlama sesi");
            Assert.AreEqual(2, Played(SfxId.FeverLevelUp));

            Assert.AreEqual(0, Requests(SfxId.FeverEnd), "bitis henuz yok");
            _t += 60.0;                                    // Fever suresi kosu icinde dolar
            yield return Frames(5);
            Assert.AreEqual(0, s.FeverLevel, "Fever bitti");
            Assert.AreEqual(1, Requests(SfxId.FeverEnd), "FeverEnd istegi tam 1");
            Assert.AreEqual(1, Played(SfxId.FeverEnd));
            Assert.AreEqual(1, Requests(SfxId.FeverStart), "bitise dek FeverStart hala 1");
            yield return Frames(30);
            Assert.AreEqual(1, Requests(SfxId.FeverStart));
            Assert.AreEqual(2, Requests(SfxId.FeverLevelUp));
            Assert.AreEqual(1, Requests(SfxId.FeverEnd));
        }

        // KIRILIR: ses kapaliyken Fever sesi calarsa (Played > 0) ya da kapali ses, bridge yoluyla aciga donerse.
        [UnityTest, Timeout(180000)]
        public IEnumerator FeverSounds_SoundOff_Silent()
        {
            GameWiring w = Prepare();
            RunSession s = w.Ui.Session;
            yield return Frames(30);
            w.Audio.SetEnabled(false);
            _log.Clear();
            int playedBefore = w.Audio.PlayedCount;

            Coins(w, ScoreTuning.FlowCapacityCoins);
            yield return Frames(3);
            _t += 1.0;
            Coins(w, ScoreTuning.FeverRefillCoins);
            yield return Frames(3);
            Assert.AreEqual(2, s.FeverLevel, "Fever ilerledi (oyun sesten bagimsiz)");
            _t += 60.0;
            yield return Frames(5);
            Assert.AreEqual(0, s.FeverLevel);

            Assert.AreEqual(0, Played(SfxId.FeverStart) + Played(SfxId.FeverLevelUp) + Played(SfxId.FeverEnd), "ses kapali: hicbiri calmadi");
            Assert.AreEqual(playedBefore, w.Audio.PlayedCount, "ses kapali: oynatma sayaci artmadi");
            Assert.AreEqual(1, Requests(SfxId.FeverLevelUp), "istek yine de yapildi (sessiz kapi AudioDirector'da)");
        }

        // KIRILIR: FeverBridge OnDisable'da FeverLevelUp aboneligini birakmazsa (sizinti: kapali kopru ses ister).
        [UnityTest, Timeout(180000)]
        public IEnumerator FeverBridge_Disabled_LeavesNoSubscription()
        {
            GameWiring w = Prepare();
            yield return Frames(10);
            _log.Clear();

            FeverEvents.RaiseFeverLevelUp(2);
            Assert.AreEqual(1, Requests(SfxId.FeverLevelUp), "etkin kopru: seviye atlama sesi istenir");

            _log.Clear();
            w.Fever.enabled = false;
            FeverEvents.RaiseFeverLevelUp(2);
            Assert.AreEqual(0, Requests(SfxId.FeverLevelUp), "kapali kopru abone degil");

            w.Fever.enabled = true;
            _log.Clear();
            FeverEvents.RaiseFeverLevelUp(3);
            Assert.AreEqual(1, Requests(SfxId.FeverLevelUp), "yeniden etkin: tek abonelik (cift degil)");
        }
    }
}
