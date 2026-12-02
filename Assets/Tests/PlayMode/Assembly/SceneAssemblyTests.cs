using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Audio;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Montaj testleri: GERCEK Menu/Level sahneleri (SceneBuilder ciktisi) yuklenir.
    /// Kare suresi sabit (Time.captureDeltaTime = 1/60): 20 sn kosu ~1200 kare, hizli ve deterministik adim.
    /// Kosu sonucu gercek PlayerPrefs'e yazilmaz (oturum bellek deposuyla yeniden kurulur).
    /// </summary>
    public class SceneAssemblyTests
    {
        /// <summary>Bilinen zararsiz uyari/hata metinleri (icerir). Bos tutulur; eklenen her satir gerekceli olmali.</summary>
        private static readonly string[] AllowedLogFragments =
        {
        };

        private readonly List<string> _badLogs = new List<string>();
        private bool _prevReduced;
        private Func<bool> _invincible;
        private int _wouldBeHits;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = Dt;
            Time.timeScale = 1f;
            _prevReduced = MotionSettings.ReducedMotion;
            MotionSettings.Set(false, persist: false);
            _badLogs.Clear();
            _wouldBeHits = 0;
            Application.logMessageReceived += OnLog;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            if (_invincible != null) CollisionDetection.CheckInvincible -= _invincible;
            _invincible = null;
            MotionSettings.Set(_prevReduced, persist: false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            foreach (string allowed in AllowedLogFragments)
                if (condition.Contains(allowed)) return;
            _badLogs.Add(type + ": " + condition);
        }

        private void AssertNoBadLogs()
        {
            Assert.IsEmpty(_badLogs, "Beklenmeyen uyari/hata: " + string.Join(" | ", _badLogs));
            LogAssert.NoUnexpectedReceived();
        }

        // Guvenlik agi: engel tetiklenince olum yerine sayac (bot testleri olumsuz, deterministik 20 sn).
        private void EnableSafetyNet()
        {
            _invincible = () => { _wouldBeHits++; return true; };
            CollisionDetection.CheckInvincible += _invincible;
        }

        private static IEnumerator Die(GameWiring w)
        {
            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "carpismayla olum", 240);
        }

        // ---------------------------------------------------------------- (a)

        [UnityTest]
        public IEnumerator Level_Loads_WithExpectedComponents_AndNoWarnings()
        {
            yield return LoadScene("Level");
            yield return Frames(30);

            GameWiring w = FindWiring();
            Assert.IsNotNull(w.Ui, "UiRoot kuruldu");
            Assert.AreSame(UiRoot.Instance, w.Ui);
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<EventSystem>(), "EventSystem");
            Assert.IsNotNull(w.Player, "PlayerController");
            Assert.IsNotNull(w.Player.GetComponent<CharacterController>(), "CharacterController");
            Assert.IsNotNull(w.Player.GetComponent<CollisionDetection>(), "CollisionDetection");
            Assert.IsTrue(w.Pufo != null && w.Pufo.IsBuilt, "Pufo kuruldu");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PufoRig>(FindObjectsSortMode.None).Length, "tek Pufo");
            Assert.AreEqual(w.Player.transform, w.Pufo.transform.parent, "Pufo oyuncunun cocugu");
            Assert.Greater(w.World.ActiveChunks.Count, 1, "Dunya parcalari");
            Assert.AreEqual(CloudField.MaxClouds, w.Clouds.CloudCount, "20 bulut");
            Assert.IsNotNull(w.Sky.SkyTexture, "Gok dokusu");
            Assert.IsNotNull(w.Pixel.Texture, "Piksel RT");
            Assert.AreEqual(w.Pixel.Texture, w.GameCamera.targetTexture);
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<GameLogic>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<InputManager>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<PowerUpsManager>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<BendController>());
            Assert.IsNotNull(w.Audio.catalog, "Ses katalogu");
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<NearMissSensor>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<FeverBridge>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<LateralBend>());
            // Tema, efekt ve hiz etiketi baglantilari (ayrintisi WiringTests).
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<Bendrunner.Theme.ThemeDirector>(), "ThemeDirector");
            Assert.IsNotNull(w.Theme, "GameWiring.Theme");
            Assert.IsTrue(w.Vfx != null && w.Vfx.IsSetUp, "VfxDirector kuruldu");
            Assert.IsNotNull(w.Toast, "HIZ! etiketi");
            Assert.Greater(w.Ui.Canvas.sortingOrder, PixelRenderer.CanvasSortingOrder, "HUD piksel goruntunun ustunde");

            // Eksik (silinmis) script referansi yok: bos bilesen yuvasi tasiyan nesne bulunmaz.
            foreach (var go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var c in go.GetComponents<Component>())
                    Assert.IsNotNull(c, "Eksik script: " + go.name);
            }

            // Shader derlemede ve calisma aninda bulunur; dunya malzemesi yedege dusmedi.
            Assert.IsNotNull(Shader.Find("Bendrunner/PixelToon"), "PixelToon shader");
            Assert.AreEqual("Bendrunner/PixelToonPlain", WorldMaterials.Plain.shader.name); // yol/ada kontursuz tek pas
            Assert.AreEqual("Bendrunner/PixelToon", WorldMaterials.Outlined.shader.name);

            // Otomatik baslatma + ayaklar yolda (y = 0)
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "Kosu basladi");
            Assert.AreEqual(0f, w.Player.transform.position.y, 0.02f, "Ayaklar y = 0");
            Assert.IsTrue(w.Ui.Hud.IsShown, "HUD gorunur");

            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (b)

        [UnityTest]
        public IEnumerator BotRun_20Seconds_ScoresAdvancesAndStreams()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            EnableSafetyNet();
            var bot = new RunnerBot(w.World, w.Player);

            float z0 = w.Player.transform.position.z;
            float firstMaxChunk = MaxChunkStart(w.World);
            float lastRun = w.Player.RunSeconds;
            int increases = 0;

            for (int i = 0; i < 1200; i++)
            {
                bot.Step();
                yield return null;
                if (w.Player.RunSeconds > lastRun) increases++;
                lastRun = w.Player.RunSeconds;
            }

            TestContext.Out.WriteLine("[bot] z " + (w.Player.transform.position.z - z0).ToString("0") + " m, skor " +
                      w.Ui.Session.Score.ToString("0") + ", coin " + w.Ui.Session.Coins + ", komut " + bot.Commands +
                      ", engel temasi (ag) " + _wouldBeHits + ", donus " + w.Lateral.Turns);

            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            Assert.Greater(w.Ui.Session.Score, 0.0, "Skor > 0");
            Assert.Greater(w.Player.RunSeconds, 19f, "RunSeconds ~20 sn");
            Assert.Greater(increases, 1150, "RunSeconds her karede artar");
            Assert.Greater(w.Player.transform.position.z - z0, 180f, "Oyuncu ilerledi (~10 m/sn)");
            Assert.Greater(MaxChunkStart(w.World), firstMaxChunk + 100f, "Dunya yeni parca uretti");
            Assert.Greater(w.Lateral.Turns, 0, "Yol yana kivrildi");
            Assert.Greater(bot.Commands, 0, "Bot oynadi");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (c)

        [UnityTest]
        public IEnumerator Death_GameOver_Restart_TenCycles_NoSubscriberLeak()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(5);
            Dictionary<string, int> before = SnapshotSubscribers();

            for (int cycle = 0; cycle < 10; cycle++)
            {
                yield return Die(w);
                yield return Frames(3);
                Assert.IsTrue(w.Ui.GameOver.IsShown, "Oyun sonu paneli gorunur (dongu " + cycle + ")");
                Assert.IsFalse(w.Ui.Hud.IsShown, "HUD gizli");
                Assert.IsTrue(w.Pufo.State == PufoState.Hit || w.Pufo.State == PufoState.Cheer, "Pufo carpisma (ya da rekor sevinci) pozu: " + w.Pufo.State);

                int builds = w.World.BuildCount;
                int restarts = w.RestartsFromUi;
                w.Ui.GameOver.RestartButton.Press(); // UiRoot.RestartRequested -> GameLogic.RestartRun
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "Tekrar -> Playing (dongu " + cycle + ")");
                Assert.AreEqual(restarts + 1, w.RestartsFromUi);
                yield return Frames(2);
                Assert.AreEqual(builds + 1, w.World.BuildCount, "Dunya yenilendi");
                Assert.AreEqual(4f, w.Player.transform.position.z, 1.5f, "Oyuncu baslangica dondu");
                Assert.IsFalse(w.Ui.GameOver.IsShown, "Panel kapandi");
                Assert.IsTrue(w.Ui.Hud.IsShown, "HUD geri geldi");
                Assert.AreEqual(PufoState.Run, w.Pufo.State, "Pufo yeniden kosuyor");
            }

            AssertSameSubscribers(before, SnapshotSubscribers(), "10 olum/yeniden baslama");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (d)

        [UnityTest]
        public IEnumerator MenuLevelMenuLevel_Loop_Clean_AndSubscribersStable()
        {
            yield return LoadScene("Menu");
            MenuWiring menu = UnityEngine.Object.FindFirstObjectByType<MenuWiring>();
            Assert.IsNotNull(menu, "MenuWiring");
            Assert.IsTrue(menu.Ui.Menu.IsShown, "Menu paneli");
            Assert.IsTrue(menu.Pufo.IsBuilt, "Menude Pufo");
            Assert.IsNotNull(menu.RoadPiece.sharedMesh, "Seker yol parcasi");
            Assert.AreEqual(CloudField.MaxClouds, menu.Clouds.CloudCount);
            yield return Frames(20);

            menu.Ui.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Oyna -> Level");
            yield return Frames(10);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            Dictionary<string, int> levelFirst = SnapshotSubscribers();

            UiRoot ui = UiRoot.Instance;
            ui.Hud.PauseButton.Press();
            Assert.IsTrue(ui.IsPaused);
            ui.Pause.MenuButton.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Menu" && UiRoot.Instance != null, "Duraklat > Menu");
            yield return Frames(10);
            Assert.AreEqual(1f, Time.timeScale, "Zaman olcegi geri geldi");
            Dictionary<string, int> menuSecond = SnapshotSubscribers();

            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Oyna -> Level (2)");
            yield return Frames(30);

            TestContext.Out.WriteLine("[abone] Level: " + Describe(levelFirst));
            AssertSameSubscribers(levelFirst, SnapshotSubscribers(), "Menu->Level->Menu->Level");
            Assert.Less(menuSecond["GameLogic.OnGameReset"], levelFirst["GameLogic.OnGameReset"], "Menude Level aboneleri kalmadi");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (e)

        [UnityTest]
        public IEnumerator TenFastCoins_StartFever_BridgeRaisesBendSky_ThenFades()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            EnableSafetyNet();
            IsolateFromWorld(w); // gercek coin Fever'i uzatmasin (Fever Boost yeniden dolum)
            FeverBridge fever = UnityEngine.Object.FindFirstObjectByType<FeverBridge>();
            var coin = new GameObject("TestCoin");

            Assert.AreEqual(0f, w.Bend.Fever01);
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            Assert.IsTrue(w.Ui.Session.FeverActive, "Flow dolu: Fever acilir");
            yield return null;
            Assert.IsTrue(fever.Active, "Kopru Fever'i gordu");
            Assert.AreEqual(1f, w.Bend.Fever01, "BendController.Fever01");
            Assert.AreEqual(1f, w.Sky.Fever01, "SkyController.Fever01");
            Assert.AreEqual(1f, w.Clouds.Fever01, "CloudField.Fever01");
            CollisionDetection.CollidedCoin?.Invoke(coin);
            Assert.Greater(fever.PuffCount, 0, "Fever'da coin bulut nefesi");
            yield return Frames(60);
            Assert.Greater(w.Sky.FeverBlend, 0.5f, "Gok tonu sicaga kaydi (yay)");
            Assert.Greater(w.Bend.CurveStrength, 0f);

            // Fever Boost (2026-12-01): sure 8 sn; gercek coin Fever'i yeniden doldurup uzatabilir (seviye yigma), o yuzden
            // bu kontrol dunyadan yalitik: toplam > FeverDurationSeconds.
            yield return Frames(Mathf.CeilToInt((float)Bendrunner.Core.Score.ScoreTuning.FeverDurationSeconds * 60f) - 60 + 30);
            Assert.IsFalse(w.Ui.Session.FeverActive, "sure dolunca Fever biter");
            Assert.IsFalse(fever.Active);
            Assert.AreEqual(0f, w.Bend.Fever01, "Bend Fever01 sondu");
            Assert.AreEqual(0f, w.Sky.Fever01, "Sky Fever01 sondu");
            UnityEngine.Object.Destroy(coin);
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (f)

        [UnityTest]
        public IEnumerator PassingCloseBesideObstacle_RaisesNearMissMultiplier()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            EnableSafetyNet();
            NearMissSensor sensor = UnityEngine.Object.FindFirstObjectByType<NearMissSensor>();
            Assert.AreEqual(1, w.Ui.Session.NearMissMultiplier);

            Transform p = w.Player.player.transform;
            // Engel merkezi oyuncudan 2,5 birim yanda: bosluk = 2,5 - (1,7 + 0,5) = 0,3 <= esik 0,6, carpisma yok.
            ObstacleInfo o = Teleport(w.World, p.position.x + 2.5f, p.position.z + 10f, ObstacleKind.Block);
            int hitsBefore = _wouldBeHits;
            yield return WaitUntil(() => p.position.z > o.ZEnd + 2f, "engel gecildi", 240);
            yield return Frames(2);

            Assert.AreEqual(hitsBefore, _wouldBeHits, "Yandaki engele carpilmadi");
            Assert.GreaterOrEqual(sensor.CountedTotal, 1, "Sensor near-miss saydi");
            Assert.AreEqual(2, w.Ui.Session.NearMissMultiplier, "Carpan arttı");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (g)

        [UnityTest]
        public IEnumerator ReducedMotion_StopsPufoCloudsAndBend()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            EnableSafetyNet();

            // Kontrol: normalde Pufo kosuda ezilip uzar, yol yana kivrilir.
            float maxS = 0f;
            yield return Frames(240, () => maxS = Mathf.Max(maxS, Mathf.Abs(w.Pufo.S)));
            Assert.Greater(maxS, 0.01f, "Kontrol: Pufo normalde hareketli");

            MotionSettings.Set(true, persist: false);
            yield return Frames(2);
            Assert.IsTrue(w.Pufo.ReducedMotion && w.Clouds.ReducedMotion && w.Bend.ReducedMotion && w.Sky.ReducedMotion && w.Ui.ReducedMotion &&
                          w.Theme.ReducedMotion && w.World.ReducedMotion && w.Vfx.ReducedMotion && w.Toast.ReducedMotion,
                          "Tum bilesenlere yayildi");

            float maxRm = 0f, maxCurveX = 0f, maxStretch = 0f;
            Vector3 cam0 = w.GameCamera.transform.position;
            Vector3 cloudRel0 = w.Clouds.CloudPosition(CloudField.FarCount + CloudField.MidCount) - cam0;
            yield return Frames(240, () =>
            {
                maxRm = Mathf.Max(maxRm, Mathf.Abs(w.Pufo.S));
                maxCurveX = Mathf.Max(maxCurveX, Mathf.Abs(w.Bend.CurveX));
                maxStretch = Mathf.Max(maxStretch, Mathf.Abs(w.Clouds.Stretch));
            });
            Vector3 cloudRel1 = w.Clouds.CloudPosition(CloudField.FarCount + CloudField.MidCount) - w.GameCamera.transform.position;

            Assert.AreEqual(0f, maxRm, 1e-5f, "Pufo ezilme/uzama yok");
            Assert.AreEqual(0f, maxCurveX, 1e-6f, "Yana kivrim yok");
            Assert.AreEqual(BendTuning.VerticalBase, w.Bend.CurveStrength, 1e-6f, "Dikey kivrim sabit taban");
            Assert.AreEqual(0f, maxStretch, 1e-5f, "Bulut uzamasi yok");
            Assert.AreEqual(cloudRel0.z, cloudRel1.z, 0.01f, "Yakin bulut kameraya gore kaymiyor");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- (h)

        [UnityTest]
        public IEnumerator FastDoubleTap_AfterDeath_RestartsOnlyOnce()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(5);

            int resets = 0;
            Action onReset = () => resets++;
            GameLogic.OnGameReset += onReset;
            try
            {
                yield return Die(w);
                int builds = w.World.BuildCount;

                InputManager.Inject(InputCommand.Tap);
                InputManager.Inject(InputCommand.Tap);
                w.Ui.GameOver.RestartButton.Press();
                yield return Frames(3);
                InputManager.Inject(InputCommand.Tap);
                w.Ui.GameOver.RestartButton.Press();
                yield return Frames(60);

                Assert.AreEqual(1, resets, "Tek yeniden baslama");
                Assert.AreEqual(builds + 1, w.World.BuildCount, "Dunya bir kez yenilendi");
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
                Assert.AreEqual(0, w.RestartsFromUi, "Playing iken Tekrar yok sayildi");
            }
            finally
            {
                GameLogic.OnGameReset -= onReset;
            }
            AssertNoBadLogs();
        }
    }
}
