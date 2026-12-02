using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Fever Boost gercek Level sahnesinde: Flow coin olayiyla (CollisionDetection.CollidedCoin -&gt; RunSession) dolar,
    /// seviye 1 -&gt; 2 -&gt; 3 coin'le yigilir, carpan skora yansir, HUD etiketi, gokkusagi seridi, hiz yayi, FOV butcesi
    /// (&lt;= 14 derece), hareketi azalt, kare basi GC = 0 (pozitif kontrollu). Dunya temasi IsolateFromWorld ile kapali
    /// (gercek coin/engel testin olaylariyla yarismasin); dokunulmazlik sahnesiz FeverPlayTests'te.
    /// </summary>
    public class FeverScenePlayTests
    {
        private GameObject _coin;
        private int _started, _levelUps, _ended;
        private System.Action<int> _onStart, _onLevel;
        private System.Action _onEnd;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            _started = _levelUps = _ended = 0;
            _onStart = l => _started++;
            _onLevel = l => _levelUps++;
            _onEnd = () => _ended++;
            FeverEvents.FeverStarted += _onStart;
            FeverEvents.FeverLevelUp += _onLevel;
            FeverEvents.FeverEnded += _onEnd;
            yield return LoadScene("Level");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            FeverEvents.FeverStarted -= _onStart;
            FeverEvents.FeverLevelUp -= _onLevel;
            FeverEvents.FeverEnded -= _onEnd;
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
            _coin = new GameObject("FeverTestCoin");
            return w;
        }

        private void Coins(GameWiring w, int n)
        {
            _coin.transform.position = w.Player.player.transform.position + Vector3.up;
            for (int i = 0; i < n; i++) CollisionDetection.CollidedCoin?.Invoke(_coin);
        }

        // KIRILIR (mutasyon): yigma kaldirilirsa (L2/L3 gelmez), carpan seviyeye bagli degilse, HUD etiketi/serit/hiz
        // seviyeyi izlemezse ya da Fever bitince seviye ve hiz donmezse.
        [UnityTest, Timeout(180000)]
        public IEnumerator Coins_FillFlow_LevelsStack_ScoreAndVisualsFollow()
        {
            GameWiring w = Prepare();
            RunSession s = w.Ui.Session;
            yield return Frames(30);
            Assert.AreEqual(0, s.FeverLevel);

            Coins(w, ScoreTuning.FlowCapacityCoins);
            Assert.AreEqual(1, s.FeverLevel, "Flow doldu: Fever L1");
            Assert.AreEqual(1, _started);
            yield return Frames(3);
            Assert.AreEqual(1, w.Player.Fever.Level);
            Assert.AreEqual(1, w.Vfx.FeverLevel);
            Assert.AreEqual(UiStrings.Fever, w.Ui.Hud.FlowString); Assert.AreEqual("x2", w.Ui.Hud.MultString, "carpan yazisi");
            yield return Frames(60);
            Assert.IsTrue(w.Vfx.Ribbon.Visible, "gokkusagi seridi");
            float widthL1 = w.Vfx.Ribbon.Width;

            double before = s.Score;
            Coins(w, 1);
            Assert.AreEqual(ScoreTuning.CoinPoints * 2 * s.NearMissMultiplier, s.Score - before, 1e-6, "L1 coin x2");
            int half = ScoreTuning.FeverRefillCoins / 2;
            Coins(w, half - 1); // yarim dolum
            yield return Frames(30);
            // HUD gercek zamanla (unscaled) ilerler; batch'te kareler hizli: bar yayini elle 1 sn ilerlet.
            for (int k = 0; k < 60; k++) w.Ui.Hud.Tick(1f / 60f);
            Assert.AreEqual(0.5f, s.FeverRefill01, 0.03f);
            Assert.AreEqual(s.FeverRefill01, w.Ui.Hud.BarFillNow, 0.08f, "HUD bari Fever'da sonraki seviyeye ilerleme");
            double remainingBefore = s.FeverRemaining;
            Coins(w, ScoreTuning.FeverRefillCoins - half); // dolum tamam
            Assert.AreEqual(2, s.FeverLevel, "boost katlandi: L2");
            Assert.AreEqual(remainingBefore + ScoreTuning.FeverLevelUpExtendSeconds, s.FeverRemaining, 0.05, "bitis +3 sn");
            yield return Frames(3);
            Assert.AreEqual(UiStrings.Fever, w.Ui.Hud.FlowString); Assert.AreEqual("x3", w.Ui.Hud.MultString, "carpan yazisi");

            Coins(w, ScoreTuning.FeverRefillCoins);
            Assert.AreEqual(3, s.FeverLevel, "L3");
            Assert.AreEqual(2, _levelUps);
            before = s.Score;
            Coins(w, 1);
            Assert.AreEqual(ScoreTuning.CoinPoints * 4 * s.NearMissMultiplier, s.Score - before, 1e-6, "L3 coin x4");
            yield return Frames(90);
            Assert.AreEqual(UiStrings.Fever, w.Ui.Hud.FlowString); Assert.AreEqual("x4", w.Ui.Hud.MultString, "carpan yazisi");
            Assert.Greater(w.Vfx.Ribbon.Width, widthL1 + 0.6f, "serit seviyeyle kalinlasti (0,8 -> 1,5 m)");
            Assert.Greater(w.Vfx.Ribbon.Length, 1.9f, "serit seviyeyle uzadi");
            Assert.AreEqual(0.20f, w.Player.Fever.SpeedBoost, 0.01f, "L3 hiz +%20");

            yield return WaitUntil(() => s.FeverLevel == 0, "Fever dogal bitis", 22 * 60);
            Assert.AreEqual(1, _ended, "FeverEnded bir kez");
            yield return Frames(120);
            Assert.AreEqual(0f, w.Player.Fever.SpeedBoost, 0.01f, "hiz dondu");
            Assert.AreEqual(UiStrings.Flow, w.Ui.Hud.FlowString);
            Assert.IsNull(w.Ui.Hud.MultString, "Fever bitince carpan gizli");
        }

        // KIRILIR: Fever FOV payi hiz + kayma payini asarsa (toplam > 14) ya da hic uygulanmazsa.
        [UnityTest, Timeout(180000)]
        public IEnumerator FovBudget_NeverAbove14_FeverUsesOnlyHeadroom()
        {
            GameWiring w = Prepare();
            CameraJuice j = w.Vfx.Juice;
            Camera cam = w.GameCamera;
            yield return Frames(20);

            // Dusuk hiz: butce bos, Fever L3 payi uygulanir (pozitif kontrol).
            Coins(w, ScoreTuning.FlowCapacityCoins + 2 * ScoreTuning.FeverRefillCoins);
            Assert.AreEqual(3, w.Ui.Session.FeverLevel);
            float maxFever = 0f, maxTotal = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                maxFever = Mathf.Max(maxFever, j.FeverFovOffset);
                maxTotal = Mathf.Max(maxTotal, cam.fieldOfView - j.BaseFov);
            }
            Assert.Greater(maxFever, 2f, "dusuk hizda Fever FOV payi var");

            // En kotu durum: tam hiz (+10) + kayma (+5 -> kalan) + Fever: toplam <= 14.
            w.Player.DebugSetRunSeconds(10000f);
            for (int i = 0; i < 360; i++)
            {
                if (i % 45 == 0) InputManager.Inject(InputCommand.Slide);
                yield return null;
                float total = cam.fieldOfView - j.BaseFov;
                maxTotal = Mathf.Max(maxTotal, total);
                Assert.LessOrEqual(j.TotalFovBoost, CameraJuice.MaxTotalFovBoost + 1e-3f, "toplam FOV butcesi");
                Assert.LessOrEqual(total, CameraJuice.MaxTotalFovBoost + 1e-3f, "kamera FOV'u");
            }
            Debug.Log("[FEVER] FOV tepe artis " + maxTotal.ToString("0.000") + " derece, Fever payi tepe " + maxFever.ToString("0.000"));
            Assert.Greater(maxTotal, 12f, "pozitif kontrol: tam hiz + kayma butceyi zorladi");
        }

        // KIRILIR: hareketi azaltta FOV nabzi / yanip sonme / hareketli iz kareleri cikarsa ya da serit (iz) kaybolursa.
        [UnityTest, Timeout(180000)]
        public IEnumerator ReducedMotion_NoFovNoBlinkNoSquares_RibbonStays()
        {
            GameWiring w = Prepare();
            MotionSettings.Set(true, persist: false);
            yield return Frames(10);
            Coins(w, ScoreTuning.FlowCapacityCoins + ScoreTuning.FeverRefillCoins); // L2
            float maxFov = 0f, minBlink = 1f;
            int squares = 0;
            yield return Frames(60, () =>
            {
                maxFov = Mathf.Max(maxFov, w.Vfx.Juice.FeverFovOffset);
                squares = Mathf.Max(squares, w.Vfx.Pool.ActiveOfTag(VfxTag.Fever));
            });
            Assert.IsTrue(w.Vfx.Ribbon.Visible, "hareketi azalt: iz (serit) var");
            Assert.AreEqual(1f, w.Vfx.Ribbon.Alpha, 0.01f);
            yield return WaitUntil(() => w.Player.Fever.Warning, "bitis uyarisi", 16 * 60);
            yield return Frames(40, () => minBlink = Mathf.Min(minBlink, w.Player.Fever.Blink01));
            Assert.AreEqual(0f, maxFov, 1e-4f, "FOV nabzi yok");
            Assert.AreEqual(0, squares, "hareketli iz kareleri yok");
            Assert.AreEqual(1f, minBlink, 1e-4f, "yanip sonme yok");
        }

        // KIRILIR: Fever (L3, serit + iz + HUD + kamera) kare basi yonetilen bellek ayirirsa.
        [UnityTest, Timeout(180000)]
        public IEnumerator FeverL3_NoGcPerFrame_PositiveControl()
        {
            GameWiring w = Prepare();
            yield return Frames(60);
            var off = new List<long>();
            var fever = new List<long>();
            var control = new List<long>();
            object keep = null;
            // Taban ayni skor hizinda: HUD skor metni tam sayi degistikce dizi uretir (var olan HUD davranisi). Taban near-miss
            // x4 ile (Fever'siz), Fever L3 near-miss x1 ile (x4): ikisinde de skor ayni hizda degisir, fark yalniz Fever.
            RunSession s = w.Ui.Session;
            for (int id = 1; id <= 3; id++) s.ReportNearMiss(970000 + id, 0.3f, true);
            Assert.AreEqual(4, s.TotalMultiplier, "taban x4");
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 120; i++) { yield return null; off.Add(rec.LastValue); }
                s.ReportHit();
                Coins(w, ScoreTuning.FlowCapacityCoins + 2 * ScoreTuning.FeverRefillCoins);
                Assert.AreEqual(4, s.TotalMultiplier, "Fever L3 x4");
                for (int i = 0; i < 30; i++) yield return null; // olay/ilk kare isinmasi disarida
                for (int i = 0; i < 240; i++) { yield return null; fever.Add(rec.LastValue); }
                for (int i = 0; i < 120; i++) { keep = new byte[4096]; yield return null; control.Add(rec.LastValue); }
            }
            Assert.AreEqual(3, w.Ui.Session.FeverLevel);
            long mOff = Median(off), mFever = Median(fever), mControl = Median(control);
            Debug.Log("[FEVER] GC kare basi medyan: Fever'siz " + mOff + " B, Fever L3 " + mFever + " B, pozitif kontrol " + mControl + " B" + (keep != null ? "" : "!"));
            Assert.Greater(mControl, mOff, "pozitif kontrol: olcer tahsisi goruyor");
            // Pay 8 B: skor buyudukce HUD skor dizisi bir hane (2 B) uzar (olculdu: 436 -> 438 B). En kucuk yonetilen
            // nesne bile 16 B'nin ustunde oldugundan Fever'in kendi kare basi tahsisi bu payi asardi.
            Assert.LessOrEqual(mFever, mOff + 8, "Fever kare basi tahsis etmez");
        }

        private static long Median(List<long> v)
        {
            var c = new List<long>(v);
            c.Sort();
            return c.Count == 0 ? 0 : c[c.Count / 2];
        }
    }
}
