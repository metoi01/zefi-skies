using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Magnet;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using Kind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Guclendirici davranisi GERCEK Level sahnesinde (kare 1/60): kalkan, cift coin, miknatis, sifirlama,
    /// siklik, alim geri bildirimi, ReducedMotion. Mutasyonlar: Magnet yaricap kontrolu (CoinMagnet.Capture)
    /// kaldirilirsa Magnet_PullsInsideRadius_NotOutside_StopsAfterEnd KIRMIZI.
    /// </summary>
    public class PowerUpFeatureTests
    {
        private Func<bool> _net;
        private bool _prevReduced;
        private readonly List<string> _badLogs = new List<string>();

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
            Time.timeScale = 1f;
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
        }

        private void SafetyNet()
        {
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
        }

        private static IEnumerator LoadLevel(bool worldPowerUps = false)
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            if (!worldPowerUps)
            {
                // Dunyadaki guclendiriciler testteki sureyi yenilemesin: akis guclendiricisiz yeniden kurulur.
                w.World.PowerUpsEnabled = false;
                w.World.Begin(w.World.Seed);
                yield return null;
            }
        }

        private static void Pick(Kind kind, GameObject go)
        {
            switch (kind)
            {
                case Kind.Invincible: CollisionDetection.CollidedInvinciblePowerUp?.Invoke(go); break;
                case Kind.CoinsDoubled: CollisionDetection.CollidedCoinPowerUp?.Invoke(go); break;
                case Kind.HighJump: CollisionDetection.CollidedJumpPowerUp?.Invoke(go); break;
                default: CollisionDetection.CollidedMagnetPowerUp?.Invoke(go); break;
            }
            CollisionDetection.PowerUpCollected?.Invoke();
        }

        private static float Duration(Kind kind)
        {
            switch (kind)
            {
                case Kind.Invincible: return PowerUpConfig.InvincibleDuration;
                case Kind.CoinsDoubled: return PowerUpConfig.CoinsDoubledDuration;
                case Kind.HighJump: return PowerUpConfig.JumpDuration;
                default: return PowerUpConfig.MagnetDuration;
            }
        }

        private static int FramesFor(float seconds) { return Mathf.CeilToInt(seconds / Dt); }

        // Oyuncunun onundeki (en yakin parcalardaki) toplanmamis coin'lerden birini verilen yere tasir.
        private static GameObject PlaceCoin(GameWiring w, Vector3 pos, HashSet<GameObject> used)
        {
            float pz = w.Player.player.transform.position.z;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                foreach (GameObject coin in c.Coins)
                {
                    if (coin == null || used.Contains(coin) || !coin.activeInHierarchy) continue;
                    if (coin.GetComponent<CoinPickup>().Collected) continue;
                    if (coin.transform.position.z < pz + 40f) continue; // oyuncunun yolundakilere dokunma
                    used.Add(coin);
                    coin.transform.position = pos;
                    return coin;
                }
            }
            Assert.Fail("Tasinacak coin yok");
            return null;
        }

        // ---------------------------------------------------------------- Kalkan

        [UnityTest]
        public IEnumerator Shield_IgnoresCollision_ShowsBubbleAndFlash_ThenDiesAgainAfterExpiry()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            var dummy = new GameObject("PickShield");
            try
            {
                yield return Frames(5);
                Pick(Kind.Invincible, dummy);
                yield return Frames(30);
                Assert.IsTrue(w.Shield.Visible, "kabarcik gorunur");
                Assert.Greater(w.Shield.Scale, 0.5f, "kabarcik sisti");

                Transform p = w.Player.player.transform;
                Teleport(w.World, p.position.x, p.position.z + 3f, ObstacleKind.Block);
                yield return Frames(40);
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "kalkan carpmayi yutar");
                Assert.GreaterOrEqual(w.ShieldBlocks, 1, "engel yutma olayi");
                Assert.GreaterOrEqual(w.Shield.Flashes, 1, "kabarcik parladi");

                // Son saniyede uyari, sure bitince kabarcik kapanir.
                yield return WaitUntil(() => w.Shield.Warning, "kalkan uyarisi", FramesFor(PowerUpConfig.InvincibleDuration + 1f));
                Assert.Less(w.Shield.Alpha, ShieldBubble.BaseAlpha + 1e-3f);
                yield return WaitUntil(() => !w.PowerUps.IsInvincible(), "kalkan bitti", FramesFor(2f));
                yield return WaitUntil(() => !w.Shield.Visible, "kabarcik kapandi", 120);

                Teleport(w.World, p.position.x, p.position.z + 3f, ObstacleKind.Block);
                yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "kalkansiz yine olunur", 120);
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // ---------------------------------------------------------------- Cift coin

        [UnityTest]
        public IEnumerator DoubleCoins_CountsTwo_ShowsX2Badge_AndFloatMark()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            // Gercek oyuncu kosarken gercek coin toplayip sayaci yarisa sokmasin (kok neden: ayni karede ekstra +1/+2).
            IsolateFromWorld(w);
            yield return null;
            SafetyNet();
            var dummy = new GameObject("PickX2");
            var coin = new GameObject("FakeCoin");
            int strayCoins = 0;
            Action<GameObject> trip = go => { if (go != coin) strayCoins++; };
            CollisionDetection.CollidedCoin += trip;
            try
            {
                Pick(Kind.CoinsDoubled, dummy);
                yield return Frames(30);
                Assert.IsTrue(w.PowerHud.BadgeVisible, "x2 rozeti gorunur");
                Assert.IsTrue(w.Vfx.CoinsDoubled, "efektler cift coin modunda");
                int before = w.Ui.Session.Coins;
                CollisionDetection.CollidedCoin?.Invoke(coin);
                yield return null;
                Assert.AreEqual(before + 2, w.Ui.Session.Coins, "coin sayaci +2");
                Assert.Greater(w.Vfx.Marks.ActiveCount, 0, "x2 isareti suzuldu");
                yield return Frames(FramesFor(PowerUpConfig.CoinsDoubledDuration + 0.5f));
                Assert.IsFalse(w.PowerUps.IsCoinDoubled());
                before = w.Ui.Session.Coins;
                CollisionDetection.CollidedCoin?.Invoke(coin);
                yield return null;
                Assert.AreEqual(before + 1, w.Ui.Session.Coins, "sure bitince +1");
                yield return Frames(40);
                Assert.IsFalse(w.PowerHud.BadgeVisible, "rozet kapandi");
                Assert.AreEqual(0, strayCoins, "gercek coin toplanmadi (yalitim)");
                AssertNoBadLogs();
            }
            finally
            {
                CollisionDetection.CollidedCoin -= trip;
                UnityEngine.Object.Destroy(dummy);
                UnityEngine.Object.Destroy(coin);
            }
        }

        // (8) Fever ile: carpanlar carpilir (Fever x2, cift coin x2 -> coin basina 4 coin puani), sayac +2.
        [UnityTest]
        public IEnumerator DoubleCoins_DuringFever_MultipliesAndCountsTwo()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var dummy = new GameObject("PickX2");
            try
            {
                for (int i = 0; i < ScoreTuning.FlowCapacityCoins; i++) w.Ui.Session.AddCoin();
                Assert.IsTrue(w.Ui.Session.FeverActive, "Fever acildi");
                Pick(Kind.CoinsDoubled, dummy);
                yield return null;
                double s0 = w.Ui.Session.Score;
                int c0 = w.Ui.Session.Coins;
                w.Ui.Session.AddCoin();
                Assert.AreEqual(c0 + 2, w.Ui.Session.Coins);
                Assert.AreEqual(ScoreTuning.CoinPoints * ScoreTuning.FeverMultiplier * ScoreTuning.DoubleCoinFactor,
                    w.Ui.Session.Score - s0, 1e-6);
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // ---------------------------------------------------------------- Miknatis

        [UnityTest]
        public IEnumerator Magnet_PullsInsideRadius_NotOutside_StopsAfterEnd([Values(false, true)] bool reduced)
        {
            MotionSettings.Set(reduced, persist: false);
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var dummy = new GameObject("PickMagnet");
            var used = new HashSet<GameObject>();
            try
            {
                yield return Frames(5);
                Transform p = w.Player.player.transform;
                Pick(Kind.Magnet, dummy);
                // Icerde: yan seritte 5 m ileride (merkezden ~6,4 m). Disarda: 9 m yanda (yol disi, hep > 7 m).
                Vector3 c = p.position + Vector3.up * CoinMagnet.CenterY;
                GameObject inside = PlaceCoin(w, c + new Vector3(-4f, 0f, 5f), used);
                GameObject outside = PlaceCoin(w, c + new Vector3(9f, 0f, 2f), used);
                Vector3 outsidePos = outside.transform.position;
                int coins0 = w.Ui.Session.Coins;

                yield return Frames(3);
                Assert.IsTrue(w.Magnet.IsPulling(inside), "yaricap icindeki coin cekilir");
                Assert.IsFalse(w.Magnet.IsPulling(outside), "yaricap disindaki cekilmez");
                yield return WaitUntil(() => inside.GetComponent<CoinPickup>().Collected, "cekilen coin carpismayla toplandi", 90);
                Assert.Greater(w.Ui.Session.Coins, coins0, "sayac artti");
                Assert.AreEqual(outsidePos, outside.transform.position, "disaridaki coin yerinde");
                Assert.IsFalse(outside.GetComponent<CoinPickup>().Collected);

                // Sure bitince yeni coin cekilmez.
                yield return WaitUntil(() => !w.PowerUps.IsMagnetActive(), "miknatis bitti", FramesFor(PowerUpConfig.MagnetDuration + 1f));
                c = p.position + Vector3.up * CoinMagnet.CenterY;
                GameObject late = PlaceCoin(w, c + new Vector3(-4f, 0f, 5f), used);
                Vector3 latePos = late.transform.position;
                yield return Frames(10);
                Assert.IsFalse(w.Magnet.IsPulling(late), "bitince cekim yok");
                Assert.AreEqual(latePos, late.transform.position);
                AssertNoBadLogs();
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // ---------------------------------------------------------------- Sifirlama, duraklatma

        [UnityTest]
        public IEnumerator Restart_ResetsAllPowerUps_AndTheirVisuals()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            var dummy = new GameObject("PickAll");
            try
            {
                foreach (Kind k in new[] { Kind.Invincible, Kind.CoinsDoubled, Kind.HighJump, Kind.Magnet }) Pick(k, dummy);
                yield return Frames(20);
                Assert.AreEqual(4, w.Ui.Hud.ActivePowerUpCount, "4 HUD ikonu");
                foreach (Kind k in new[] { Kind.Invincible, Kind.CoinsDoubled, Kind.HighJump, Kind.Magnet })
                    Assert.IsTrue(w.PowerUps.IsActive(k), k.ToString());

                GameLogic._gameState = GameLogic.GameState.RestartingHold;
                GameLogic.OnGameRestartHold?.Invoke();
                yield return null;
                GameLogic.RestartRun();
                yield return Frames(30);
                foreach (Kind k in new[] { Kind.Invincible, Kind.CoinsDoubled, Kind.HighJump, Kind.Magnet })
                {
                    Assert.IsFalse(w.PowerUps.IsActive(k), k + " sifirlandi");
                    Assert.AreEqual(0f, w.PowerUps.Remaining(k), k + " kalan sure");
                }
                Assert.AreEqual(1f, w.Player.JumpForceMultiplier);
                Assert.IsFalse(w.Shield.Visible, "kabarcik kapandi");
                Assert.IsFalse(w.PowerHud.BadgeVisible, "x2 rozeti kapandi");
                Assert.IsFalse(w.PowerHud.ToastVisible, "toast kapandi");
                Assert.AreEqual(0, w.Magnet.PullingCount);
                Assert.AreEqual(0, w.Ui.Hud.ActivePowerUpCount);
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        [UnityTest]
        public IEnumerator Pause_FreezesAllPowerUpTimers()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var dummy = new GameObject("PickAll");
            try
            {
                foreach (Kind k in new[] { Kind.Invincible, Kind.CoinsDoubled, Kind.HighJump, Kind.Magnet }) Pick(k, dummy);
                yield return Frames(10);
                var before = new float[4];
                for (int i = 0; i < 4; i++) before[i] = w.PowerUps.Remaining((Kind)i);
                w.Ui.SetPaused(true);
                yield return Frames(FramesFor(PowerUpConfig.CoinsDoubledDuration + 1f)); // en uzun sureden uzun
                for (int i = 0; i < 4; i++)
                {
                    Assert.IsTrue(w.PowerUps.IsActive((Kind)i), (Kind)i + " duraklatmada surer");
                    Assert.AreEqual(before[i], w.PowerUps.Remaining((Kind)i), 1e-4f, (Kind)i + " kalan sure akmadi");
                }
                w.Ui.SetPaused(false);
                yield return Frames(FramesFor(PowerUpConfig.CoinsDoubledDuration + 0.5f));
                for (int i = 0; i < 4; i++) Assert.IsFalse(w.PowerUps.IsActive((Kind)i), (Kind)i + " devamda biter");
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // ---------------------------------------------------------------- Alim geri bildirimi

        [UnityTest]
        public IEnumerator Pickup_RealCollision_BurstToastIconSquish([Values(false, true)] bool reduced)
        {
            MotionSettings.Set(reduced, persist: false);
            yield return LoadLevel(worldPowerUps: true);
            GameWiring w = FindWiring();
            SafetyNet();
            yield return Frames(5);
            // Gercek guclendirici nesnesi oyuncunun onune: carpismayla alinir.
            GameObject pu = null;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject g in c.PowerUps) if (pu == null && g != null) pu = g;
            Assert.IsNotNull(pu, "dunyada guclendirici var (ilk 3 parca kurali)");
            Kind kind = pu.GetComponent<PowerUpPickup>().Kind;
            Transform p = w.Player.player.transform;
            pu.transform.position = new Vector3(p.position.x, ChunkDecor.PowerUpY, p.position.z + 4f);
            int peak0 = w.Vfx.Pool.ActiveOfTag(VfxTag.PowerUp);
            yield return WaitUntil(() => w.PowerUpsPicked > 0, "guclendirici alindi", 120);
            Assert.IsTrue(pu.GetComponent<PowerUpPickup>().Collected);
            Assert.IsTrue(w.PowerUps.IsActive(kind), kind + " etkin");
            Assert.Greater(w.Vfx.Pool.ActiveOfTag(VfxTag.PowerUp), peak0, "alim patlamasi");
            if (reduced) Assert.LessOrEqual(w.Vfx.Pool.ActiveOfTag(VfxTag.PowerUp), 1, "ReducedMotion: tek kare");
            Assert.IsTrue(w.PowerHud.ToastVisible, "toast gorunur");
            Assert.AreEqual(PowerUpNames.For((Bendrunner.UI.PowerUpKind)(int)kind), w.PowerHud.ToastCaption);
            yield return WaitUntil(() => w.Ui.Hud.PowerIconScale((Bendrunner.UI.PowerUpKind)(int)kind) > 0.5f, "HUD ikonu", 120);
            AssertNoBadLogs();
        }

        // ---------------------------------------------------------------- Siklik (gercek akis)

        [UnityTest]
        public IEnumerator World_PowerUpFrequency_FirstWithin3_OnePerChunk_PityHolds()
        {
            yield return LoadLevel(worldPowerUps: true);
            GameWiring w = FindWiring();
            SafetyNet();
            var bot = new RunnerBot(w.World, w.Player);
            var seen = new Dictionary<int, int>();   // parca sirasi -> guclendirici sayisi
            for (int i = 0; i < FramesFor(45f); i++)
            {
                bot.Step();
                if (i % 10 == 0)
                {
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    {
                        string[] parts = c.Root.name.Split('_');
                        int idx = int.Parse(parts[1]);
                        seen[idx] = c.PowerUps.Count;
                    }
                }
                yield return null;
            }
            int maxIdx = 0;
            foreach (int k in seen.Keys) maxIdx = Math.Max(maxIdx, k);
            Assert.Greater(maxIdx, 30, "yeterince parca");
            int first = -1, last = 0, maxGap = 0, minGap = int.MaxValue;
            Assert.AreEqual(0, seen[0], "giris parcasinda guclendirici yok");
            for (int i = 1; i <= maxIdx; i++)
            {
                Assert.IsTrue(seen.ContainsKey(i), "parca " + i + " goruldu");
                Assert.LessOrEqual(seen[i], 1, "parca basina en cok bir");
                if (seen[i] == 0) continue;
                if (first < 0) first = i;
                if (last > 0) minGap = Math.Min(minGap, i - last);
                maxGap = Math.Max(maxGap, i - last);
                last = i;
            }
            TestContext.Out.WriteLine("[SIKLIK] parca " + maxIdx + ", ilk " + first + ", en uzun bosluk " + maxGap + ", en kisa " + minGap);
            Assert.That(first, Is.InRange(1, PowerUpSchedule.FirstBy));
            Assert.LessOrEqual(maxGap, PowerUpSchedule.Pity);
            Assert.GreaterOrEqual(minGap, PowerUpSchedule.MinGap);
        }
    }
}
