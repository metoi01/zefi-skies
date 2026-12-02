using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Input;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Guclendirici denetimi: GERCEK Level sahnesinde guclendirici davranisi ve bot koşusuyla tempo olcumu.
    /// Kare suresi sabit 1/60. Olcum sayilari TestContext'e yazilir.
    /// </summary>
    public class PowerUpAuditTests
    {
        private Func<bool> _net;
        private int _wouldBeHits;
        private bool _prevReduced;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = Dt;
            Time.timeScale = 1f;
            _prevReduced = MotionSettings.ReducedMotion;
            MotionSettings.Set(false, persist: false);
            InputManager.InjectJumpHeld(false);
            InputManager.InjectPointerHeld(false);
            _wouldBeHits = 0;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            _net = null;
            InputManager.InjectJumpHeld(false);
            InputManager.InjectPointerHeld(false);
            MotionSettings.Set(_prevReduced, persist: false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private void SafetyNet()
        {
            _net = () => { _wouldBeHits++; return true; };
            CollisionDetection.CheckInvincible += _net;
        }

        private static IEnumerator LoadLevel()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
        }

        private static PowerUpsManager Manager()
        {
            PowerUpsManager m = UnityEngine.Object.FindFirstObjectByType<PowerUpsManager>();
            Assert.IsNotNull(m, "PowerUpsManager yok");
            return m;
        }

        // (1) Cift coin: coin sayaci (HUD + kayit) +2 artmali; puan da iki coin degerinde.
        [UnityTest]
        public IEnumerator DoubleCoins_CoinCounterAddsTwo()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            IsolateFromWorld(w);   // gercek coin ayni karede sayaci bozmasin
            yield return null;
            var dummy = new GameObject("AuditPowerUp");
            var coin = new GameObject("AuditCoin");
            try
            {
                CollisionDetection.CollidedCoinPowerUp?.Invoke(dummy);
                yield return null;
                Assert.IsTrue(Manager().IsCoinDoubled());
                int before = w.Ui.Session.Coins;
                CollisionDetection.CollidedCoin?.Invoke(coin);
                yield return null;
                TestContext.Out.WriteLine("[AUDIT] cift coin: sayac +" + (w.Ui.Session.Coins - before));
                Assert.AreEqual(before + 2, w.Ui.Session.Coins, "Cift coin: coin sayaci +2 olmali");
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
                UnityEngine.Object.Destroy(coin);
            }
        }

        // (3) Yuksek ziplama: ayak yuksekligi Block'un (2,5 m) altinda kalmali (suzulme basili da olsa).
        [UnityTest]
        public IEnumerator HighJump_ApexStaysBelowBlockHeight([Values(false, true)] bool glideHeld)
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var dummy = new GameObject("AuditPowerUp");
            try
            {
                yield return Frames(5);
                CollisionDetection.CollidedJumpPowerUp?.Invoke(dummy);
                yield return null;
                Transform p = w.Player.player.transform;
                float ground = w.Player.groundY;
                InputManager.Inject(InputCommand.Jump);
                if (glideHeld) InputManager.InjectJumpHeld(true);
                float maxY = ground;
                for (int i = 0; i < 240; i++)
                {
                    yield return null;
                    maxY = Mathf.Max(maxY, p.position.y);
                }
                float apex = maxY - ground;
                TestContext.Out.WriteLine("[AUDIT] yuksek ziplama tepe (suzulme " + glideHeld + "): " + apex.ToString("0.00") + " m");
                Assert.Less(apex, WorldLayout.BlockHeight, "Yuksek ziplama Block'u asmamali");
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // (7) Duraklatma: guclendirici suresi akmamali.
        [UnityTest]
        public IEnumerator Pause_DoesNotDrainPowerUpTimers()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            // Kok neden: gercek oyuncu kosarken gercek bir kalkan toplayip sureyi yeniler; devamdan sonra
            // "sure biter" iddiasi yanlis kirmizi verir. Dunya guclendiricisiz, oyuncu carpismasiz.
            IsolateFromWorld(w);
            yield return null;
            SafetyNet();
            var dummy = new GameObject("AuditPowerUp");
            try
            {
                CollisionDetection.CollidedInvinciblePowerUp?.Invoke(dummy);
                yield return null;
                w.Ui.SetPaused(true);
                int frames = Mathf.CeilToInt((PowerUpConfig.InvincibleDuration + 1f) / Dt);
                yield return Frames(frames);
                Assert.IsTrue(Manager().IsInvincible(), "Duraklatmada sure akmamali");
                w.Ui.SetPaused(false);
                yield return Frames(Mathf.CeilToInt((PowerUpConfig.InvincibleDuration + 0.5f) / Dt));
                Assert.IsFalse(Manager().IsInvincible(), "Devamdan sonra sure biter");
            }
            finally
            {
                UnityEngine.Object.Destroy(dummy);
            }
        }

        // Yalitim kaniti: oyuncu 20 sn kosar (gercek coin/guclendirici/engel yolunda), hicbiri olay uretmez.
        // IsolateFromWorld cagrisi silinirse oyuncu coin toplar ve bu test KIRMIZI olur.
        [UnityTest]
        public IEnumerator IsolateFromWorld_PlayerRunsButCollectsNothing()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            IsolateFromWorld(w);
            yield return null;
            int coins = 0, powerUps = 0, hits = 0;
            Action<GameObject> onCoin = go => coins++;
            Action onPick = () => powerUps++;
            Action onHit = () => hits++;
            CollisionDetection.CollidedCoin += onCoin;
            CollisionDetection.PowerUpCollected += onPick;
            CollisionDetection.Collided += onHit;
            try
            {
                Transform p = w.Player.player.transform;
                float z0 = p.position.z;
                yield return Frames(Mathf.CeilToInt(20f / Dt));
                Assert.Greater(p.position.z - z0, 50f, "oyuncu kosuyor");
                Assert.AreEqual(0, coins, "gercek coin olayi yok");
                Assert.AreEqual(0, powerUps, "gercek guclendirici olayi yok");
                Assert.AreEqual(0, hits, "gercek engel carpmasi yok");
            }
            finally
            {
                CollisionDetection.CollidedCoin -= onCoin;
                CollisionDetection.PowerUpCollected -= onPick;
                CollisionDetection.Collided -= onHit;
            }
        }

        // TEMPO: bot 60 sn kosar (guvenlik agi acik); olculur, yazilir.
        [UnityTest]
        public IEnumerator Measure_BotRun60s_Tempo()
        {
            yield return LoadLevel();
            GameWiring w = FindWiring();
            SafetyNet();
            var bot = new RunnerBot(w.World, w.Player);
            var passed = new HashSet<int>();
            var seenPowerUps = new HashSet<GameObject>();
            var chunks = new HashSet<string>();
            int picked = 0;
            Action onPick = () => picked++;
            CollisionDetection.PowerUpCollected += onPick;
            var speeds = new List<string>();
            float lastRowZ = float.NaN;
            double breathe = 0, gapSum = 0;
            int gaps = 0;
            try
            {
                Transform p = w.Player.player.transform;
                int frames = Mathf.CeilToInt(60f / Dt);
                for (int i = 0; i <= frames; i++)
                {
                    bot.Step();
                    yield return null;
                    if (i % 600 == 0) speeds.Add((i * Dt).ToString("0") + " sn: " + w.Player.forwardSpeed.ToString("0.0"));
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    {
                        if (c.Root != null) chunks.Add(c.Root.name);
                        foreach (GameObject pu in c.PowerUps)
                            if (pu != null && pu.transform.position.z < p.position.z) seenPowerUps.Add(pu);
                    }
                    var rows = new List<float>();
                    foreach (ObstacleInfo o in Obstacles(w.World))
                    {
                        if (o.ZEnd < p.position.z && passed.Add(o.Id)) rows.Add(o.ZStart);
                    }
                    rows.Sort();
                    foreach (float z in rows)
                    {
                        if (!float.IsNaN(lastRowZ) && z - lastRowZ <= 1f) continue;
                        if (!float.IsNaN(lastRowZ))
                        {
                            double gap = (z - lastRowZ) / Mathf.Max(1f, w.Player.forwardSpeed);
                            gapSum += gap;
                            gaps++;
                            if (gap >= 1.5) breathe += gap;
                        }
                        lastRowZ = z;
                    }
                }
                TestContext.Out.WriteLine("[TEMPO-BOT] 60 sn: engel " + passed.Count + " (" + (passed.Count / 60f).ToString("0.00") +
                    "/sn), tepki arasi ort " + (gaps > 0 ? gapSum / gaps : 0).ToString("0.00") + " sn, nefes orani " +
                    (gapSum > 0 ? breathe / gapSum : 0).ToString("0.00") + ", coin " + w.Ui.Session.Coins + " (" +
                    (w.Ui.Session.Coins / 60f).ToString("0.0") + "/sn), parca " + chunks.Count + ", guclendirici gecilen " +
                    seenPowerUps.Count + " alinan " + picked + ", ag carpma " + _wouldBeHits + ", hiz [" + string.Join("; ", speeds) + "]");
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            }
            finally
            {
                CollisionDetection.PowerUpCollected -= onPick;
            }
        }
    }
}
