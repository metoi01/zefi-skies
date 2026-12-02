using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Combo;
using Bendrunner.Core.Score;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.ComboPlay
{
    /// <summary>
    /// Kombo PlayMode testleri (sahnesiz): UiRoot.Build + elle kurulan oyuncu/kamera/gok, ComboDirector.Install.
    /// Director Tick'i test surer (AutoTick false); carpan/Fever gerekirse test kancasindan.
    /// Batch'te WaitForEndOfFrame YOK: yalniz yield return null.
    /// </summary>
    public class ComboPlayTests
    {
        private const float Dt = 1f / 60f;

        private UiRoot _ui;
        private GameObject _root, _player, _cam;
        private SkyController _sky;
        private ComboDirector _d;
        private int _mult = 1;
        private bool _fever;
        private int _resetSubsBefore;

        private static int N(Delegate d) { return d == null ? 0 : d.GetInvocationList().Length; }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.timeScale = 1f;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            _resetSubsBefore = N(GameLogic.OnGameReset);
            _ui = UiRoot.Build();
            _ui.Session.Init(new InMemorySaveStore());
            _ui.IsPlaying = () => true;
            _root = new GameObject("ComboTestRoot");
            _player = new GameObject("ComboTestPlayer");
            _player.transform.position = new Vector3(0f, 0f, 4f);
            _cam = new GameObject("ComboTestCam", typeof(Camera));
            _cam.transform.position = new Vector3(0f, 5f, -4f);
            var skyGo = new GameObject("ComboTestSky");
            _sky = skyGo.AddComponent<SkyController>();
            _sky.AutoTick = false;
            _sky.Viewer = _cam.GetComponent<Camera>();
            _d = ComboDirector.Install(_root, _player.transform, _cam.GetComponent<Camera>(), _sky, null, _ui);
            _d.AutoTick = false;
            _mult = 1;
            _fever = false;
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            if (_player != null) UnityEngine.Object.DestroyImmediate(_player);
            if (_cam != null) UnityEngine.Object.DestroyImmediate(_cam);
            if (_sky != null) UnityEngine.Object.DestroyImmediate(_sky.gameObject);
            if (_ui != null) UnityEngine.Object.DestroyImmediate(_ui.gameObject);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        private void UseOverride()
        {
            _d.MultiplierOverride = () => _mult;
            _d.FeverOverride = () => _fever;
        }

        private void Run(int frames, Action perFrame = null)
        {
            for (int i = 0; i < frames; i++)
            {
                perFrame?.Invoke();
                _d.Tick(Dt);
            }
        }

        [Test]
        public void Trail_AppearsFromLevelTwo_AndStaysWithinQuadBudget()
        {
            UseOverride();
            int peak = 0;
            for (int m = 1; m <= 5; m++)
            {
                _mult = m;
                Run(120, () => { });
                for (int i = 0; i < 30; i++) { _d.Tick(Dt); peak = Mathf.Max(peak, _d.Trail.ActiveQuads); }
                int level = _d.Level;
                if (level < ComboTuning.TrailMinLevel) Assert.IsFalse(_d.Trail.Visible, "seviye " + level + ": iz yok");
                else Assert.IsTrue(_d.Trail.Visible, "seviye " + level + ": iz gorunur");
                Assert.LessOrEqual(_d.Trail.ActiveQuads, ComboTuning.TrailMaxQuads);
            }
            float lenL4 = _d.Trail.Length;
            _fever = true;
            Run(120);
            Assert.AreEqual(5, _d.Level);
            Assert.Greater(_d.Trail.Length, lenL4, "seviye 5 daha uzun");
            Assert.LessOrEqual(_d.Trail.ActiveQuads, 60, "quad butcesi");
            Assert.AreEqual(ComboTuning.TrailMaxQuads, _d.Trail.ActiveQuads, "seviye 5'te butce dolu (sinir baglayici)");
            Assert.LessOrEqual(peak, 60);
        }

        [Test]
        public void Trail_LengthAndWidth_GrowWithLevel()
        {
            UseOverride();
            _mult = 3; Run(180);
            float len2 = _d.Trail.Length, w2 = _d.Trail.StripeWidth;
            _mult = 5; _fever = true; Run(180);
            Assert.Greater(_d.Trail.Length, len2 * 2f);
            Assert.Greater(_d.Trail.StripeWidth, w2);
            Assert.Greater(_d.Trail.Alpha, 0.95f, "Fever'da parlak");
        }

        [Test]
        public void ThreeThousandFrames_NoNewObjects_NoGarbage()
        {
            UseOverride();
            _mult = 5; _fever = true;
            Run(120);
            int trails = RainbowTrail.TotalCreated, quads = QuadPool.TotalCreated;
            int objects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 3000; f++)
            {
                float x = Mathf.Sin(f * 0.02f) * 2f;
                _player.transform.position = new Vector3(x, (f % 90) < 30 ? 1.2f : 0f, 4f + f * 0.2f);
                _mult = (f % 600) < 500 ? 5 : 2;
                _d.Tick(Dt);
                Assert.LessOrEqual(_d.Trail.ActiveQuads, ComboTuning.TrailMaxQuads);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(trails, RainbowTrail.TotalCreated, "yeni iz nesnesi yok");
            Assert.AreEqual(quads, QuadPool.TotalCreated, "yeni quad yok");
            Assert.AreEqual(objects, UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            // Carpan degisiminde rozet "xN" genisligini bir kez olcer (kucuk dize); kare basina ayirma yok.
            Assert.Less(after - before, 16 * 1024, "3000 karede GC ayirmasi: " + (after - before) + " bayt");
        }

        [Test]
        public void OnGameReset_ResetsEverything()
        {
            UseOverride();
            _mult = 5; _fever = true;
            Run(180);
            Assert.IsTrue(_d.Trail.Visible);
            Assert.Greater(_d.Vignette.Alpha, 0f);
            Assert.Greater(_sky.ComboAmount, 0f);
            Assert.Greater(_d.Badge.Boost, 1.3f);

            GameLogic.OnGameReset?.Invoke();
            Assert.AreEqual(1, _d.ResetCount);
            Assert.AreEqual(0, _d.Level);
            Assert.AreEqual(0f, _d.State.Level01);
            Assert.IsFalse(_d.Trail.Visible);
            Assert.AreEqual(0, _d.Trail.ActiveQuads);
            Assert.AreEqual(0f, _d.Vignette.Alpha);
            Assert.AreEqual(0f, _sky.ComboAmount);
            Assert.AreEqual(1f, _d.Badge.Boost);
            Assert.AreEqual(0f, _d.Tint.Phase);
        }

        [Test]
        public void ReducedMotion_TrailIsStraightAndShort_VignetteOff()
        {
            UseOverride();
            _mult = 5; _fever = true;
            Run(180);
            // Normal: serit degisiminde iz gecikmeli kivrilir.
            _player.transform.position += new Vector3(2f, 0f, 0f);
            _d.Tick(Dt);
            int n = _d.Trail.SegmentCount;
            Assert.Greater(Mathf.Abs(_d.Trail.Point(n).x - _player.transform.position.x), 1f, "normalde kuyruk gecikir");

            _d.ReducedMotion = true;
            _d.Tick(Dt);
            _player.transform.position += new Vector3(-2f, 0f, 0f);
            _d.Tick(Dt);
            n = _d.Trail.SegmentCount;
            for (int i = 0; i <= n; i++)
                Assert.AreEqual(_player.transform.position.x, _d.Trail.Point(i).x, 1e-4f, "ReducedMotion: iz duz, gecikmesiz (nokta " + i + ")");
            Assert.LessOrEqual(_d.Trail.Length, ComboTuning.TrailLengthReduced + 1e-4f, "kisa");
            Assert.AreEqual(0f, _d.Vignette.Alpha, "vinyet kapali");
            Assert.AreEqual(0f, _d.Tint.PhaseRate, "faz donmez");
        }

        [Test]
        public void Trail_HeadStaysAttachedToPufo_WhenJumping()
        {
            UseOverride();
            _mult = 4; Run(120);
            _player.transform.position += new Vector3(0f, 1.8f, 0f);
            _d.Tick(Dt);
            Assert.AreEqual(_player.transform.position.y + ComboTuning.TrailHeight, _d.Trail.Point(0).y, 1e-4f);
            Assert.AreEqual(_player.transform.position.x, _d.Trail.Point(0).x, 1e-4f);
        }

        [UnityTest]
        public IEnumerator Badge_ScaleGrowsWithLevel_AndShrinksWithSpring()
        {
            RunSession s = _ui.Session;
            s.BeginRun();
            float prev = 0f;
            for (int m = 2; m <= 5; m++)
            {
                Assert.IsTrue(s.ReportNearMiss(100 + m, 0.3f, true));
                for (int i = 0; i < 90; i++) { _d.Tick(Dt); yield return null; }
                float scale = _ui.Hud.BadgeScaleNow;
                Assert.AreEqual(ComboBadge.TargetBoost(m - 1), _d.Badge.Boost, 0.03f, "carpan " + m);
                Assert.Greater(scale, prev, "rozet seviyeyle buyur");
                prev = scale;
            }
            Assert.AreEqual(ComboDirector.StepPitch(4), _d.LastNotePitch, 1e-4f, "perde yarim ton x seviye");
            Assert.Greater(_d.Badge.RingAlpha, 0.5f, "seviye 4'te halka");
            Assert.AreNotEqual((Color)Bendrunner.Core.Visual.Palette.CoinBody, _d.Badge.TextColor, "seviye 3+ renk kayar");

            s.ReportHit();   // carpan 1: rozet yayla kuculur
            _d.Tick(Dt);
            Assert.Greater(_d.Badge.Boost, 1.4f, "tek karede kuculmez");
            float last = _d.Badge.Boost;
            bool decreased = false;
            for (int i = 0; i < 120; i++) { _d.Tick(Dt); if (_d.Badge.Boost < last - 1e-4f) decreased = true; last = _d.Badge.Boost; }
            Assert.IsTrue(decreased);
            Assert.AreEqual(1f, _d.Badge.Boost, 0.02f);
        }

        [Test]
        public void Badge_ReducedMotion_NoPop_FixedColor()
        {
            UseOverride();
            _d.ReducedMotion = true;
            _mult = 5;
            _d.Tick(Dt);
            Assert.AreEqual(ComboBadge.TargetBoost(4), _d.Badge.Boost, 1e-4f, "tek adim, asma yok");
            Run(30);
            Assert.AreEqual(ComboBadge.TargetBoost(4), _d.Badge.Boost, 1e-4f);
            Assert.AreEqual((Color)Bendrunner.Core.Visual.Palette.CoinBody, _d.Badge.TextColor, "renk sabit");
            Assert.AreEqual(0f, _d.Badge.WaveAlpha, "dalga yok");
        }

        [Test]
        public void Vignette_DoesNotBlockRaycasts()
        {
            UseOverride();
            _mult = 5; _fever = true;
            Run(180);
            Assert.IsTrue(_d.Vignette.Image.enabled);
            Assert.IsFalse(_d.Vignette.Image.raycastTarget);
            Assert.AreEqual(0, _d.Vignette.Image.transform.GetSiblingIndex(), "HUD'un altinda (ilk cocuk)");
            EventSystem es = EventSystem.current;
            Assert.IsNotNull(es);
            foreach (Vector2 p in new[] { new Vector2(4f, 4f), new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), new Vector2(Screen.width - 4f, Screen.height - 4f) })
            {
                var hits = new List<RaycastResult>();
                es.RaycastAll(new PointerEventData(es) { position = p }, hits);
                foreach (RaycastResult h in hits) Assert.AreNotSame(_d.Vignette.Image.gameObject, h.gameObject, "vinyet vurusu " + p);
            }
        }

        [Test]
        public void SkyTint_LayersOverTheme_ThemeUnchanged()
        {
            UseOverride();
            Color32 themeTop = _sky.ThemeTop;
            _mult = 5; _fever = true;
            Run(240, () => _sky.Tick(Dt));
            Assert.Greater(_sky.ComboAmount, 0.2f);
            Assert.AreEqual(themeTop, _sky.ThemeTop, "tema katmani degismez");
            Assert.AreNotEqual(themeTop, _sky.TopBandColor, "gok kombo tonuna kayar");
        }

        [Test]
        public void NoSubscriptionLeak_InstallDestroyCycles()
        {
            int with = N(GameLogic.OnGameReset);
            Assert.Greater(with, _resetSubsBefore, "ComboDirector OnGameReset'e abone");
            UnityEngine.Object.DestroyImmediate(_root);
            _root = null;
            int without = N(GameLogic.OnGameReset);
            Assert.AreEqual(with - 1, without, "ComboDirector aboneligi kalkti");
            for (int i = 0; i < 5; i++)
            {
                var r = new GameObject("ComboCycle");
                ComboDirector.Install(r, _player.transform, _cam.GetComponent<Camera>(), _sky, null, _ui);
                Assert.AreEqual(without + 1, N(GameLogic.OnGameReset));
                UnityEngine.Object.DestroyImmediate(r);
            }
            Assert.AreEqual(without, N(GameLogic.OnGameReset), "5 kurulum/yikim sonrasi sizinti yok");
        }
    }
}
