using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.Theme;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Baglama testleri: GERCEK Level sahnesinde efekt (VfxDirector + CameraJuice), tema (ThemeDirector),
    /// hiz kilometre tasi (level-up + ses + HIZ! etiketi), Pufo (cift takla gucu, suzulme pufu) ve
    /// ReducedMotion yayilimi. Kare suresi sabit 1/60.
    /// </summary>
    public class WiringTests
    {
        private readonly List<string> _badLogs = new List<string>();
        private bool _prevReduced;
        private Func<bool> _net;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = Dt;
            Time.timeScale = 1f;
            _prevReduced = MotionSettings.ReducedMotion;
            MotionSettings.Set(false, persist: false);
            InputManager.InjectJumpHeld(false);
            InputManager.InjectPointerHeld(false);
            _badLogs.Clear();
            Application.logMessageReceived += OnLog;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            _net = null;
            InputManager.InjectJumpHeld(false);
            InputManager.InjectPointerHeld(false);
            MotionSettings.Set(_prevReduced, persist: false);
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            _badLogs.Add(type + ": " + condition);
        }

        private void AssertNoBadLogs()
        {
            Assert.IsEmpty(_badLogs, "Beklenmeyen uyari/hata: " + string.Join(" | ", _badLogs));
            LogAssert.NoUnexpectedReceived();
        }

        private void SafetyNet()
        {
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
        }

        private static IEnumerator LoadLevel(Action<GameWiring> after = null)
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            after?.Invoke(w);
        }

        // ---------------------------------------------------------------- baglantilar

        [UnityTest]
        public IEnumerator Level_T11Components_AreInSceneAndWired()
        {
            yield return LoadLevel();
            yield return Frames(10);
            GameWiring w = FindWiring();

            ThemeDirector theme = UnityEngine.Object.FindFirstObjectByType<ThemeDirector>();
            Assert.IsNotNull(theme, "ThemeDirector sahnede");
            Assert.AreSame(theme, w.Theme, "GameWiring.Theme");
            Assert.AreSame(w.Sky, theme.Sky, "Tema -> gok");
            Assert.AreSame(w.Clouds, theme.Clouds, "Tema -> bulut");
            Assert.AreSame(w.World, theme.World, "Tema -> dunya");
            Assert.IsNotNull(w.Fever, "FeverBridge baglandi");
            Assert.IsNotNull(w.Sensor, "NearMissSensor baglandi");

            Assert.IsNotNull(w.Vfx, "VfxDirector kuruldu");
            Assert.IsTrue(w.Vfx.IsSetUp, "VfxDirector.Setup");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<VfxDirector>(FindObjectsSortMode.None).Length, "tek VfxDirector");
            Assert.IsNotNull(w.GameCamera.GetComponent<CameraJuice>(), "CameraJuice kamerada");
            Assert.AreSame(w.GameCamera.GetComponent<CameraJuice>(), w.Vfx.Juice);
            Assert.AreSame(w.Vfx, w.Sensor.Vfx, "Near-miss -> efekt");

            Assert.IsNotNull(w.Toast, "HIZ! etiketi HUD'da");
            Assert.AreEqual(UiStrings.SpeedToast, w.Toast.Caption);
            Assert.IsFalse(w.Toast.IsVisible, "Baslangicta gizli");

            // Hiz egrisi tek kaynak.
            Assert.AreEqual(PlayerTuning.RampSeconds, w.World.RampSeconds, 1e-6f, "WorldStreamer rampasi = PlayerTuning");
            Assert.AreEqual(PlayerTuning.MinSpeed, w.World.MinSpeed, 1e-6f);
            Assert.AreEqual(PlayerTuning.MaxSpeedCap, w.World.MaxSpeed, 1e-6f);
            Assert.AreEqual(180f, PlayerTuning.RampSeconds, 1e-6f, "hedef: 180 sn (ease-out hiz)");
            Assert.AreEqual(26f, PlayerTuning.MaxSpeedCap, 1e-6f, "Tavan 26 (parcalar MaxRunSpeed 27'ye dek gecilebilir)");

            // Kosarken efektler uretiliyor (toz/hiz cizgisi) ve tema renkleri bir kez uygulandi.
            yield return Frames(120);
            Assert.Greater(w.Vfx.Pool.PeakActive, 0, "Kosuda efekt parcacigi");
            Assert.Greater(theme.ApplyCount, 0, "Tema renkleri uygulandi");
            Assert.AreEqual((float)w.Ui.Session.Distance, theme.Distance, 1.5f, "Tema mesafesi = RunSession.Distance");
            AssertNoBadLogs();
        }

        // Oyuncu ve dunya ayni hiz egrisini kullanir (min/max/rampa esitligi yetmez: sekil de ayni olmali).
        // Kirilma (MUTASYON): WorldStreamer hiz seklini (SpeedEaseOutPower) gecmezse t = 60'ta ~3,6 m/sn ayrisir.
        [UnityTest]
        public IEnumerator SpeedCurve_PlayerAndWorld_SameSpeedAtSameTime()
        {
            yield return LoadLevel();
            yield return Frames(5);
            GameWiring w = FindWiring();
            SafetyNet();
            foreach (float t in new[] { 30f, 60f, 120f })
            {
                w.World.StartRunSeconds = t;
                w.World.Begin(w.World.Seed);
                w.Player.DebugSetRunSeconds(t);
                Assert.AreEqual(w.Player.forwardSpeed, w.World.CurrentSpeed, 1e-3f, "t=" + t + ": oyuncu ve dunya hizi");
                Assert.AreEqual(PlayerTuning.NewSpeedCurve().Speed(t), w.World.CurrentSpeed, 1e-3f, "t=" + t);
            }
            w.World.StartRunSeconds = 0f;
        }

        // ---------------------------------------------------------------- kilometre tasi

        [UnityTest]
        public IEnumerator SpeedMilestone_ShowsToast_LevelUpFlash_AndPitchedSound_ThenToastFades()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            w.Audio.SetEnabled(true);
            w.Audio.Unlock();
            yield return Frames(5);
            Assert.AreEqual(0, w.MilestonesSeen);
            int played = w.Audio.PlayedCount;

            // Speed01 %25'i gecsin, %50'ye varmasin (~0,35): ease-out egrinin tersi t = Ramp (1 - (1 - 0,35)^(1 / us)).
            // (Eski smoothstep'te t = 0,4 x rampa ~0,35 verirdi; ease-out'ta 0,51 verir ve iki kilometre tasi gecer.)
            float target01 = 0.35f;
            w.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds
                * (1f - Mathf.Pow(1f - target01, 1f / PlayerTuning.SpeedEaseOutPower)));
            int levelUpPeak = 0;
            yield return WaitUntil(() => w.MilestonesSeen > 0, "kilometre tasi", 30);
            levelUpPeak = w.Vfx.Pool.ActiveOfTag(VfxTag.LevelUp);
            Assert.AreEqual(1, w.Theme.SpeedLevel);
            Assert.Greater(levelUpPeak, 0, "Level-up halkasi");
            Assert.Greater(w.Audio.PlayedCount, played, "Ses caldi");
            Assert.AreEqual(GameWiring.MilestonePitchBase + GameWiring.MilestonePitchStep, w.Audio.LastPitch, 1e-3f, "Seviye 1 perdesi");
            Assert.AreEqual(1, w.Toast.Level);
            Assert.AreEqual(1, w.Toast.ShowCount);

            // Etiket belirir (yay ~1,2'ye asar), yerlesince soner; zamanlayici yok, ~1 sn gorunur.
            float maxScale = 0f;
            int visibleFrames = 0;
            for (int i = 0; i < 240 && (w.Toast.IsVisible || i == 0); i++)
            {
                if (w.Toast.IsVisible) visibleFrames++;
                maxScale = Mathf.Max(maxScale, w.Toast.Scale);
                yield return null;
            }
            float seconds = visibleFrames * Dt;
            TestContext.Out.WriteLine("[toast] gorunur " + seconds.ToString("0.00") + " sn, tepe olcek " + maxScale.ToString("0.00"));
            Assert.IsFalse(w.Toast.IsVisible, "Etiket kendiliginden kapandi");
            Assert.Greater(maxScale, 1.02f, "Yay asmasi (SnappyBouncy)");
            Assert.Less(maxScale, 1.4f, "Asma kucuk");
            Assert.That(seconds, Is.InRange(0.6f, 1.6f), "~1 sn gorunur");
            AssertNoBadLogs();
        }

        [UnityTest]
        public IEnumerator Toast_HidesOnDeath_AndMilestonesResetOnRestart()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            w.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds * 0.4f);
            yield return WaitUntil(() => w.Toast.IsVisible, "etiket", 30);

            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum", 240);
            Assert.IsFalse(w.Toast.IsVisible, "Oyun sonunda etiket kapanir");

            w.Ui.GameOver.RestartButton.Press();
            yield return Frames(3);
            Assert.AreEqual(0, w.Theme.SpeedLevel, "Yeni kosuda kilometre taslari sifir");
            Assert.AreEqual(PufoState.Run, w.Pufo.State, "Pufo yeniden kosuyor (Hit yapiskan degil)");
            int seen = w.MilestonesSeen;
            w.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds * 0.4f);
            yield return WaitUntil(() => w.MilestonesSeen > seen, "yeni kosuda yine kilometre tasi", 30);
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- tema

        [UnityTest]
        public IEnumerator Theme_FollowsRunDistance_AndRestartSnapsBackToMorning()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var seen = new List<int>();
            w.Theme.ThemeChanged += seen.Add;

            // Mesafeyi hizlandir: skor hiz kaynagi gecici olarak 900 m/sn (yalniz RunSession mesafesi).
            Func<float> real = w.Ui.SpeedProvider;
            w.Ui.SpeedProvider = () => 900f;
            yield return WaitUntil(() => w.Ui.Session.Distance > ThemeTuning.MetersPerTheme + 50f, "600 m", 120);
            w.Ui.SpeedProvider = real;
            yield return Frames(2);
            Assert.AreEqual(1, w.Theme.CurrentTheme, "600 m'de ikinci tema");
            CollectionAssert.Contains(seen, 1, "ThemeChanged(1)");

            Transform p = w.Player.player.transform;
            CollisionDetection.CheckInvincible -= _net;
            _net = null;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum", 240);
            w.Ui.GameOver.RestartButton.Press();
            yield return Frames(3);
            Assert.AreEqual(0, w.Theme.CurrentTheme, "Yeni kosu Sabah");
            Assert.Less(w.Theme.Track, 0.05f, "Iz tek adimda basa dondu (geriye tum temalardan gecmedi)");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- Pufo + suzulme

        [UnityTest]
        public IEnumerator HighJumpPowerUp_SetsPufoJumpPower_ForDoubleFlip()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            yield return Frames(2);
            Assert.AreEqual(0f, w.Pufo.JumpPower01);
            w.Player.SetJumpForceMultiplier(2f);
            yield return null;
            Assert.AreEqual(1f, w.Pufo.JumpPower01, "Guclu ziplama -> cift takla gucu");
            w.Player.SetJumpForceMultiplier(1f);
            yield return null;
            Assert.AreEqual(0f, w.Pufo.JumpPower01);
            AssertNoBadLogs();
        }

        [UnityTest]
        public IEnumerator Glide_PuffsPufo_AndEmitsCloudPuffs_ThenDeflates()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            yield return Frames(10);

            InputManager.InjectJumpHeld(true);
            InputManager.Inject(InputCommand.Jump);
            yield return WaitUntil(() => w.Player.IsGliding, "suzulme", 120);
            Assert.AreEqual(GameWiring.GlidePuff, w.Pufo.Puff01, 1e-6f, "Pufo sisti");
            Assert.IsTrue(w.Vfx.IsGliding, "Efekt suzulmeyi biliyor");
            int dust0 = w.Vfx.Pool.ActiveOfTag(VfxTag.Dust);
            yield return Frames(10);
            Assert.Greater(w.Vfx.Pool.ActiveOfTag(VfxTag.Dust), 0, "Bulut tutamlari (once " + dust0 + ")");
            Assert.IsTrue(w.Vfx.Juice.Gliding, "Kamera suzulmeyi biliyor");
            Assert.Greater(w.Vfx.Juice.GlideLift, 0.25f, "Kamera yayla yukari/geri cekiliyor (engeller okunur)");

            InputManager.InjectJumpHeld(false);
            yield return null;
            Assert.IsFalse(w.Player.IsGliding);
            Assert.AreEqual(0f, w.Pufo.Puff01, "Birakinca soner");
            Assert.IsFalse(w.Vfx.IsGliding);
            Assert.IsFalse(w.Vfx.Juice.Gliding);
            yield return Frames(90);
            Assert.Less(w.Vfx.Juice.GlideLift, 0.05f, "Kamera yerine dondu");
            AssertNoBadLogs();
        }

        [UnityTest]
        public IEnumerator ReducedMotion_ReachesAllT11Components_AndGlideHasNoPuff()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            MotionSettings.Set(true, persist: false);
            yield return Frames(2);

            Assert.IsTrue(w.Pufo.ReducedMotion, "Pufo");
            Assert.IsTrue(w.Vfx.ReducedMotion, "VfxDirector");
            Assert.IsTrue(w.Vfx.Juice.ReducedMotion, "CameraJuice");
            Assert.IsTrue(w.Theme.ReducedMotion, "ThemeDirector");
            Assert.IsTrue(w.World.ReducedMotion, "WorldStreamer");
            Assert.IsTrue(w.Toast.ReducedMotion, "SpeedToast");
            Assert.IsTrue(w.Ui.ReducedMotion && w.Clouds.ReducedMotion && w.Sky.ReducedMotion && w.Bend.ReducedMotion, "eski bilesenler");

            InputManager.InjectJumpHeld(true);
            InputManager.Inject(InputCommand.Jump);
            yield return WaitUntil(() => w.Player.IsGliding, "suzulme (oyun ayni)", 120);
            Assert.AreEqual(0f, w.Pufo.Puff01, "Reduced: puf gorseli yok");
            yield return Frames(5);
            Assert.AreEqual(0, w.Vfx.Pool.ActiveOfTag(VfxTag.Dust), "Reduced: bulut tutami yok");
            Assert.AreEqual(0f, w.Vfx.Juice.FovOffset, 1e-6f, "Reduced: FOV sabit");
            Assert.AreEqual(0f, w.Vfx.Juice.GlideLift, 1e-6f, "Reduced: suzulme kamera ofseti yok");

            // Etiket: olcek hareketi yok (aninda tam boy), yalniz saydamlik soner.
            w.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds * 0.4f);
            yield return WaitUntil(() => w.MilestonesSeen > 0, "kilometre tasi", 30);
            Assert.AreEqual(1f, w.Toast.Scale, 1e-6f, "Reduced: olcek yayi yok");
            yield return WaitUntil(() => !w.Toast.IsVisible, "etiket kapandi", 180);
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- yakin kirpma (kontur kabugu)

        /// <summary>
        /// Fever karesinde gorulen hata: yakin kirpma duzlemine giren engelin on yuzu kirpilir, ters kabuk kontur (Ink) ekranin
        /// altinda dev dikdortgen olarak kalir. Duzleme degen engel gizlenmeli; one donunce yeniden gorunmeli.
        /// </summary>
        [UnityTest]
        public IEnumerator ObstacleCrossingNearClipPlane_IsHidden_AndReappearsWhenAhead()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            NearClipCuller culler = UnityEngine.Object.FindFirstObjectByType<NearClipCuller>();
            Assert.IsNotNull(culler, "NearClipCuller sahnede");
            Assert.AreSame(w.GameCamera, culler.Viewer);
            Assert.AreSame(w.World, culler.World);
            yield return Frames(5);

            Camera cam = w.GameCamera;
            Transform p = w.Player.player.transform;
            // Kemer oyuncunun ~4 m gerisinde: yakin duzlem (kameradan 5,5 m, oyuncudan ~2,5 m geride) icinden gecer.
            // Tohum zamandan: ilk 6 parcada kemer (High) olmayabilir (~%16); yoksa Block da duzlemi keser.
            bool hasHigh = false;
            foreach (ObstacleInfo oi in Obstacles(w.World)) hasHigh |= oi.Kind == ObstacleKind.High;
            ObstacleInfo o = Teleport(w.World, p.position.x, p.position.z - 4f, hasHigh ? ObstacleKind.High : ObstacleKind.Block);
            Renderer r = o.GetComponentInChildren<Renderer>();
            float depth = NearClipCuller.MinDepth(r.bounds, cam.transform.position, cam.transform.forward);
            Assert.Less(depth, cam.nearClipPlane, "Kurulum: engel yakin duzlemi kesiyor");
            yield return null;
            yield return null;
            Assert.IsFalse(r.enabled, "Yakin duzlemi kesen engel cizilmez (kontur kabugu ici gorunmez)");
            Assert.GreaterOrEqual(culler.HiddenCount, 1);

            // Yapisal sinir: cizilen hicbir engel yakin duzleme degmez.
            foreach (ObstacleInfo oi in Obstacles(w.World))
            {
                Renderer rr = oi.GetComponentInChildren<Renderer>();
                if (!rr.enabled || !oi.gameObject.activeInHierarchy) continue;
                Assert.GreaterOrEqual(NearClipCuller.MinDepth(rr.bounds, cam.transform.position, cam.transform.forward),
                    cam.nearClipPlane, "Cizilen engel yakin duzlemde: " + oi.name);
            }

            // Havuzdan one tasininca yeniden gorunur.
            float span = o.ZEnd - o.ZStart;
            float z = p.position.z + 40f;
            o.transform.position = new Vector3(p.position.x + 4f, 0f, z);
            o.ZStart = z;
            o.ZEnd = z + span;
            yield return null;
            yield return null;
            Assert.IsTrue(r.enabled, "Onde yeniden gorunur");
            AssertNoBadLogs();
        }

        // Nesneyi, renderer bounds'unun kamera ekseni uzerindeki en yakin derinligi (NearClipCuller.MinDepth) tam `depth`
        // olacak sekilde kameranin ileri vektoru boyunca kaydirir. Sabit ofset yok: kamera konumu degisse de dogru yerlesir.
        private static void PlaceAtCameraDepth(GameObject go, Renderer r, Camera cam, float depth)
        {
            for (int i = 0; i < 3; i++)
            {
                Physics.SyncTransforms();
                float d = NearClipCuller.MinDepth(r.bounds, cam.transform.position, cam.transform.forward);
                go.transform.position += cam.transform.forward * (depth - d);
            }
            Physics.SyncTransforms();
            Assert.AreEqual(depth, NearClipCuller.MinDepth(r.bounds, cam.transform.position, cam.transform.forward), 0.02f,
                go.name + ": kamera derinligine yerlestirildi");
        }

        // Kirpma duzlemini kesen pickup gizlenir, one gelince acilir; toplanmis olan kirpmadan cikinca da GIZLI kalir.
        private static IEnumerator PickupCullCase(GameWiring w, NearClipCuller culler, GameObject go, Func<bool> collected, Action collect)
        {
            Transform p = w.Player.player.transform;
            Camera cam = w.GameCamera;
            Renderer r = go.GetComponentInChildren<Renderer>();
            Assert.IsTrue(r.enabled && !collected(), "Kurulum: gorunur, toplanmamis");

            // Duzlem: en yakin kose tam nearClip + Margin/2 derinlikte (Margin bandinin icinde). Ileri: nearClip + 3 m.
            float planeDepth = cam.nearClipPlane + culler.Margin * 0.5f;
            float aheadDepth = cam.nearClipPlane + 3f;

            go.transform.position = new Vector3(p.position.x + 2f, 1f, p.position.z - 3f);
            PlaceAtCameraDepth(go, r, cam, planeDepth);
            Assert.Less(NearClipCuller.MinDepth(r.bounds, cam.transform.position, cam.transform.forward), cam.nearClipPlane + culler.Margin, "Kurulum: duzlemde");
            yield return null; yield return null;
            Assert.IsFalse(r.enabled, go.name + ": duzlemi kesen gizlenir");
            Assert.IsTrue(culler.IsCullHidden(go));
            Assert.IsFalse(collected(), "Kirpma toplama sayilmaz");

            PlaceAtCameraDepth(go, r, cam, aheadDepth);
            yield return null; yield return null;
            Assert.IsTrue(r.enabled, go.name + ": one gelince yeniden gorunur");
            Assert.IsFalse(culler.IsCullHidden(go));

            // Toplanmis + kirpilmis: kirpmadan cikinca acilmamali.
            PlaceAtCameraDepth(go, r, cam, planeDepth);
            yield return null; yield return null;
            Assert.IsTrue(culler.IsCullHidden(go));
            collect();
            Assert.IsTrue(collected(), "Kurulum: toplandi");
            PlaceAtCameraDepth(go, r, cam, aheadDepth);
            yield return null; yield return null;
            Assert.IsFalse(culler.IsCullHidden(go));
            Assert.IsFalse(r.enabled, go.name + ": toplanmis olan kirpmadan cikinca GIZLI kalir");
        }

        [UnityTest]
        public IEnumerator CoinCrossingNearClipPlane_IsHidden_ReappearsAhead_CollectedStaysHidden()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            NearClipCuller culler = UnityEngine.Object.FindFirstObjectByType<NearClipCuller>();
            yield return Frames(5);
            CoinPickup coin = null;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject go in c.Coins)
                    if (coin == null && go.activeInHierarchy && !go.GetComponent<CoinPickup>().Collected && go.transform.position.z > w.Player.transform.position.z + 30f)
                        coin = go.GetComponent<CoinPickup>();
            Assert.IsNotNull(coin, "Onde coin");
            yield return PickupCullCase(w, culler, coin.gameObject, () => coin.Collected,
                () => CollisionDetection.CollidedCoin?.Invoke(coin.gameObject));
            AssertNoBadLogs();
        }

        [UnityTest]
        public IEnumerator PowerUpCrossingNearClipPlane_IsHidden_ReappearsAhead_CollectedStaysHidden()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            NearClipCuller culler = UnityEngine.Object.FindFirstObjectByType<NearClipCuller>();
            var bot = new RunnerBot(w.World, w.Player);
            PowerUpPickup power = null;
            for (int i = 0; i < 3600 && power == null; i++)
            {
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    foreach (GameObject go in c.PowerUps)
                        if (power == null && go.activeInHierarchy && !go.GetComponent<PowerUpPickup>().Collected && go.transform.position.z > w.Player.transform.position.z + 30f)
                            power = go.GetComponent<PowerUpPickup>();
                if (power == null) { bot.Step(); yield return null; }
            }
            Assert.IsNotNull(power, "Onde guclendirici (60 sn icinde)");
            yield return PickupCullCase(w, culler, power.gameObject, () => power.Collected,
                () => CollisionDetection.CollidedCoinPowerUp?.Invoke(power.gameObject));
            AssertNoBadLogs();
        }

        /// <summary>Yapisal sinir: kosu boyunca CIZILEN hicbir kontur kabuklu (_OutlineWidth > 0) Renderer kirpma duzlemine degmez
        /// (engel, coin, guclendirici, Pufo parcalari; adalar/yol/VFX/golge konturusuz oldugu icin bu artefakti uretemez).</summary>
        [UnityTest]
        public IEnumerator BotRun_NoOutlinedRendererTouchesNearClipPlane()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var bot = new RunnerBot(w.World, w.Player);
            int outlineId = Shader.PropertyToID("_OutlineWidth");
            Camera cam = w.GameCamera;
            int checkedCount = 0, hiddenSeen = 0;
            for (int f = 0; f < 900; f++)
            {
                bot.Step();
                // Batch modda WaitForEndOfFrame hic gelmez (test takilir): kare basinda culler'in adimini ayni
                // kamera durumuyla elle atip ayni durumda denetle.
                yield return null;
                if (f % 3 != 0) continue;
                NearClipCuller culler = UnityEngine.Object.FindFirstObjectByType<NearClipCuller>();
                culler.Cull();
                hiddenSeen = Mathf.Max(hiddenSeen, culler.HiddenCount);
                foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Material m = r.sharedMaterial;
                    if (m == null || !m.HasProperty(outlineId) || m.GetFloat(outlineId) <= 0f) continue;
                    checkedCount++;
                    Assert.GreaterOrEqual(NearClipCuller.MinDepth(r.bounds, cam.transform.position, cam.transform.forward), cam.nearClipPlane,
                        "Kare " + f + ": kontur kabuklu Renderer yakin duzlemde: " + r.name);
                }
            }
            TestContext.Out.WriteLine("[nearclip] denetlenen " + checkedCount + ", en cok gizli " + hiddenSeen);
            Assert.Greater(checkedCount, 1000, "Yeterli ornek");
            Assert.Greater(hiddenSeen, 0, "Kosuda gecilen nesneler gercekten gizlendi");
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- near-miss efekti

        [UnityTest]
        public IEnumerator CountedNearMiss_SpawnsStreakAtObstacleEdge()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            Transform p = w.Player.player.transform;
            ObstacleInfo o = Teleport(w.World, p.position.x + 2.5f, p.position.z + 10f, ObstacleKind.Block);
            int peak = 0;
            yield return WaitUntil(() =>
            {
                peak = Mathf.Max(peak, w.Vfx.Pool.ActiveOfTag(VfxTag.NearMiss));
                return w.Sensor.CountedTotal > 0 && p.position.z > o.ZEnd + 2f;
            }, "near-miss", 240);
            yield return null;
            peak = Mathf.Max(peak, w.Vfx.Pool.ActiveOfTag(VfxTag.NearMiss));
            Assert.Greater(peak, 0, "Near-miss cizgisi");
            Vector3 edge = w.Sensor.EdgePoint(o.transform.position);
            Assert.AreEqual(o.transform.position.x - w.Sensor.ObstacleHalfWidth, edge.x, 1e-4f, "Oyuncuya bakan kenar");
            AssertNoBadLogs();
        }
    }
}
