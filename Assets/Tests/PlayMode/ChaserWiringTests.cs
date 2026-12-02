using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Bendrunner.Chaser;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Grumbo'nun oyuna baglanmasi (GameWiring) ve haksizlik guvencesi, gercek Level sahnesinde (GPU'lu).
    /// Kurulum sirasi (Vfx once: kamera durtusu), ReducedMotion yayilimi, Clearer = WorldStreamer ([pz, pz + v x 1,6] engelleri
    /// kirintiya doner; Gap ve pad'ler kalir; kirinti &lt;= 12; havuz tutarli), SuppressTelegraphs = SkyDropDirector (1,2 sn yeni
    /// halka yok), Caught sonrasi coin gizleme tamponu, hediye coin'leri Cift Coin ile carpilmaz.
    /// </summary>
    public class ChaserWiringTests
    {
        private System.Func<bool> _net;
        private bool _netOn;
        private readonly List<GameObject> _made = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            _net = null;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private IEnumerator Boot(System.Action<GameWiring> ready)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => _netOn;
            _netOn = true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(20);
            ready(w);
        }

        private static bool Intersects(ObstacleInfo o, float zFrom, float zTo)
        {
            return o.ZEnd >= zFrom && o.ZStart <= zTo;
        }

        private static bool InAnyList(WorldStreamer world, GameObject go)
        {
            foreach (WorldStreamer.ActiveChunk c in world.ActiveChunks)
                if (c.Obstacles.Contains(go) || c.Pads.Contains(go)) return true;
            return false;
        }

        private static void AssertWorldListsHealthy(WorldStreamer world, string when)
        {
            var seen = new HashSet<GameObject>();
            foreach (WorldStreamer.ActiveChunk c in world.ActiveChunks)
            {
                foreach (GameObject go in c.Obstacles)
                {
                    Assert.IsTrue(seen.Add(go), when + ": ayni engel iki listede/iki kez");
                    Assert.IsTrue(go.activeInHierarchy, when + ": listedeki engel havuzda (pasif)");
                }
                foreach (GameObject go in c.Pads)
                {
                    Assert.IsTrue(seen.Add(go), when + ": ayni pad iki kez");
                    Assert.IsTrue(go.activeInHierarchy, when + ": listedeki pad havuzda (pasif)");
                }
            }
        }

        // ---------------------------------------------------------------- kurulum

        [UnityTest]
        public IEnumerator Level_GameWiring_InstallsChaserOnce_WiredToWorldSkyDropsAudioHud_AndCameraJuiceFound()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            Assert.IsNotNull(w.Chaser, "GameWiring Grumbo'yu kurdu");
            Assert.AreEqual(1, Object.FindObjectsByType<ChaserDirector>(FindObjectsSortMode.None).Length, "tek yonetmen");
            Assert.AreSame(w.World, w.Chaser.Clearer, "Clearer = WorldStreamer");
            Assert.IsNotNull(w.Chaser.SuppressTelegraphs, "telegraph bastirma baglandi");
            Assert.AreSame(w.Ui.Hud.ChaserEdge, w.Chaser.Edge, "HUD kenari");
            Assert.AreSame(w.Audio, w.Chaser.Audio, "ses");
            Assert.IsNotNull(w.Chaser.Pufo, "Pufo bulundu");

            // Kurulum sirasi: Vfx (CameraJuice) Grumbo'dan ONCE; yoksa _juice null kalir ve kamera durtusu sessizce calismaz.
            FieldInfo juice = typeof(ChaserDirector).GetField("_juice", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(juice, "_juice alani");
            Assert.IsNotNull(w.GameCamera.GetComponent<CameraJuice>(), "kamerada CameraJuice var");
            Assert.AreSame(w.GameCamera.GetComponent<CameraJuice>(), juice.GetValue(w.Chaser), "Grumbo Vfx'in CameraJuice'unu buldu");
        }

        [UnityTest]
        public IEnumerator Level_ReducedMotion_PropagatesToChaser_ExplicitlySet()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            FieldInfo f = typeof(ChaserDirector).GetField("_reduced", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsTrue(((bool?)f.GetValue(w.Chaser)).HasValue, "ApplyMotion Chaser.ReducedMotion'a yazdi (MotionSettings'e dusmuyor)");
            MotionSettings.Set(true, persist: false);
            yield return Frames(3);
            Assert.IsTrue(w.Chaser.ReducedMotion);
            Assert.IsTrue(((bool?)f.GetValue(w.Chaser)).Value, "yayildi");
            MotionSettings.Set(false, persist: false);
            yield return Frames(3);
            Assert.IsFalse(w.Chaser.ReducedMotion);
            Assert.IsFalse(((bool?)f.GetValue(w.Chaser)).Value);
        }

        // ---------------------------------------------------------------- engel temizleme

        [UnityTest]
        public IEnumerator Stumble_ClearsHazardsInRange_KeepsGapAndPads_CrumbsAtMostTwelve_PoolsConsistent()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            Transform p = w.Player.player.transform;
            float pz = p.position.z, v = w.Player.forwardSpeed;
            float to = pz + v * ChaseTuning.ClearLeadSeconds;
            Assert.Greater(to - pz, 15f, "aralik en az 15 m");

            ObstacleInfo block = Teleport(w.World, 0f, pz + 4f, ObstacleKind.Block);
            ObstacleInfo low = Teleport(w.World, 0f, pz + 8f, ObstacleKind.Low);
            ObstacleInfo high = Teleport(w.World, 0f, pz + 12f, ObstacleKind.High);
            ObstacleInfo far = Teleport(w.World, 0f, to + 25f, ObstacleKind.MovingBlock);
            ObstacleInfo gap = Teleport(w.World, 0f, pz + 6f, ObstacleKind.Gap);
            ObstacleInfo spring = Teleport(w.World, 0f, pz + 10f, ObstacleKind.SpringPad);
            ObstacleInfo ramp = Teleport(w.World, 0f, pz + 14f, ObstacleKind.Ramp);
            ObstacleInfo boost = Teleport(w.World, 0f, pz + 16f, ObstacleKind.BoostPad);
            var cleared = new[] { block, low, high };
            var kept = new[] { gap, spring, ramp, boost };
            foreach (ObstacleInfo o in cleared) Assert.IsTrue(o.gameObject.activeSelf && InAnyList(w.World, o.gameObject), o.Kind + " baslangicta listede ve etkin");

            PlayerEvents.RaiseStumbleStarted(pz, v);

            foreach (ObstacleInfo o in cleared)
            {
                Assert.IsFalse(o.gameObject.activeSelf, o.Kind + " havuza dondu");
                Assert.IsFalse(InAnyList(w.World, o.gameObject), o.Kind + " parca listesinden cikti");
            }
            foreach (ObstacleInfo o in Obstacles(w.World))
                Assert.IsFalse(Intersects(o, pz, to), "aralikta etkin engel kalmadi: " + o.Kind + " z " + o.ZStart + "-" + o.ZEnd);
            foreach (ObstacleInfo o in kept)
            {
                Assert.IsTrue(o.gameObject.activeSelf, o.Kind + " (yol/pad) dokunulmadi");
                Assert.IsTrue(InAnyList(w.World, o.gameObject), o.Kind + " listede");
            }
            Assert.IsTrue(far.gameObject.activeSelf && InAnyList(w.World, far.gameObject), "aralik disi engel kaldi");
            Assert.AreEqual(ChaseTuning.MaxCrumbQuads, w.Chaser.Crumbs.ActiveCount, "kirinti en cok 12 quad (3+ engel)");
            int liveQuads = 0;
            foreach (Transform t in w.Chaser.transform) if (t.name.StartsWith("Crumb") && t.gameObject.activeSelf) liveQuads++;
            Assert.AreEqual(ChaseTuning.MaxCrumbQuads, liveQuads, "ekranda en cok 12 quad");
            AssertWorldListsHealthy(w.World, "temizlemeden hemen sonra");

            // Havuzdan yeniden kurulum: geri verilen nesneler iki kez verilmis olsaydi iki engel ayni nesneyi paylasirdi.
            yield return Frames(120);
            AssertWorldListsHealthy(w.World, "120 kare sonra");
            w.World.Begin(w.World.Seed + 1);
            yield return Frames(5);
            AssertWorldListsHealthy(w.World, "yeniden kurulumdan sonra");
        }

        [UnityTest]
        public IEnumerator RealGraze_StumbleThroughCollision_ClearsObstacleAhead_RunContinues()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            Transform p = w.Player.player.transform;
            // Onundeki gercek engelleri 500 m one tasi (kazara carpma yok, listede etkin kalir); sonra kendi engelimizi seridine koy.
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                    if (go.transform.position.z > p.position.z - 2f && go.transform.position.z < p.position.z + 40f)
                    {
                        ObstacleInfo oi = go.GetComponent<ObstacleInfo>();
                        go.transform.position += new Vector3(0f, 0f, 500f);
                        oi.ZStart += 500f;
                        oi.ZEnd += 500f;
                    }
            float laneX = WorldLayout.LaneX(w.Player.LaneTarget);
            ObstacleInfo ahead = Teleport(w.World, laneX, p.position.z + 15f, ObstacleKind.Block);
            GameObject graze = ObstacleFactory.Create(ObstacleKind.Block, 0);
            _made.Add(graze);
            graze.transform.position = new Vector3(laneX + (laneX > 0f ? -2.05f : 2.05f), 0f, p.position.z + 7f);
            Physics.SyncTransforms();
            int before = w.Player.Stumble.StumbleCount;
            _netOn = false;
            yield return WaitUntil(() => w.Player.Stumble.StumbleCount > before || GameLogic._gameState != GameLogic.GameState.Playing, "kose siyirma temasi", 240);
            _netOn = true;
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "ilk sersemleme: kosu surer");
            Assert.AreEqual(1, w.Chaser.StumblesSeen, "Grumbo sersemlemeyi gordu");
            Assert.IsFalse(ahead.gameObject.activeSelf, "onundeki engel kirintiya donup havuza dondu");
            Assert.IsFalse(InAnyList(w.World, ahead.gameObject), "listeden cikti");
            Assert.Greater(w.Chaser.Crumbs.ActiveCount, 0, "kirinti ucuyor");
            AssertWorldListsHealthy(w.World, "gercek sersemlemeden sonra");
        }

        [UnityTest]
        public IEnumerator ClearObstacles_ObstacleContainingThePlayer_IsCleared()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            float pz = w.Player.player.transform.position.z, v = w.Player.forwardSpeed;
            ObstacleInfo around = Teleport(w.World, 0f, pz - 0.5f, ObstacleKind.Block);
            Assert.Less(around.ZStart, pz, "engel oyuncunun gerisinden baslar");
            Assert.Greater(around.ZEnd, pz, "ve oyuncuyu kapsar (zMin < zFrom <= zMax)");
            w.World.ClearObstaclesInRange(pz, pz + v * ChaseTuning.ClearLeadSeconds, null);
            Assert.IsFalse(around.gameObject.activeSelf, "oyuncuyu kapsayan engel iade edildi");
            Assert.IsFalse(InAnyList(w.World, around.gameObject));
        }

        [UnityTest]
        public IEnumerator ClearObstacles_AlsoClearsPendingDropsViaSkyDrops()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            SkyDropDirector sd = w.SkyDrops;
            float pz = w.Player.player.transform.position.z, v = w.Player.forwardSpeed;
            var obs = new List<ChunkObstacle>
            {
                new ChunkObstacle(1, 5f, 5f + PassabilityTuning.DropDepth, ObstacleKind.Drop, 1, ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed)
            };
            var meta = new ChunkMeta("T_Drop", 19f, obs, 1, 2, 3, null, "T_Drop");
            int pending0 = sd.PendingDrops;
            sd.OnChunkSpawned(meta, pz + 3f);
            Assert.AreEqual(pending0 + 1, sd.PendingDrops, "Drop kuruldu");
            w.World.ClearObstaclesInRange(pz, pz + v * ChaseTuning.ClearLeadSeconds, null);
            Assert.AreEqual(pending0, sd.PendingDrops, "WorldStreamer Drop'lari da SkyDropDirector uzerinden temizledi");
        }

        // ---------------------------------------------------------------- telegraph bastirma

        [UnityTest]
        public IEnumerator Stumble_SuppressesNewDropTelegraph_For1_2Seconds_ThenResumes()
        {
            GameWiring w = null;
            yield return Boot(a => w = a);
            SkyDropDirector sd = w.SkyDrops;
            Assert.IsNotNull(sd);
            Transform p = w.Player.player.transform;
            float pz = p.position.z, v = w.Player.forwardSpeed;
            // Menzil disinda (> pz + v x 1,6) bir Drop: temizlenmez, yalniz halkasi bastirilir.
            var obs = new List<ChunkObstacle>
            {
                new ChunkObstacle(1, 5f, 5f + PassabilityTuning.DropDepth, ObstacleKind.Drop, 1, ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed)
            };
            var meta = new ChunkMeta("T_Drop", 19f, obs, 1, 2, 3, null, "T_Drop");
            float dropZ = pz + 25f;
            sd.OnChunkSpawned(meta, dropZ - 5f);
            Assert.Greater(dropZ - pz, v * ChaseTuning.ClearLeadSeconds, "Drop temizleme araliginin disinda");
            int tel0 = sd.TelegraphCount, skip0 = sd.SkippedCount;

            PlayerEvents.RaiseStumbleStarted(pz, v);
            Assert.AreEqual(ChaseTuning.TelegraphSuppressSeconds, sd.TelegraphSuppressRemaining, 0.05f, "bastirma 1,2 sn istendi");

            int wouldOpen = 0, frames = 0;
            while (sd.TelegraphSuppressRemaining > 0f && frames++ < 200)
            {
                yield return null;
                if (dropZ - p.position.z <= SkyDropDirector.TelegraphDistance(w.Player.forwardSpeed)) wouldOpen++;
                if (sd.TelegraphSuppressRemaining > 0f)
                    Assert.AreEqual(tel0, sd.TelegraphCount, "bastirma surerken yeni telegraph yok (kare " + frames + ")");
            }
            Assert.Greater(wouldOpen, 0, "test, halka esiginin bastirma icinde asildigi anlari gordu");
            Assert.AreEqual(0f, sd.TelegraphSuppressRemaining, "sure doldu (oyun zamani)");
            Assert.GreaterOrEqual(frames, (int)(ChaseTuning.TelegraphSuppressSeconds / Dt) - 3, "yaklasik 1,2 sn surdu");
            yield return Frames(30);
            Assert.AreEqual(1, (sd.TelegraphCount - tel0) + (sd.SkippedCount - skip0), "bastirma bitince Drop ya halka acti ya da (kisa uyari) atlandi");
        }

        // ---------------------------------------------------------------- coin gizleme tamponu

        [Test]
        public void HideCoinsAround_DenseScene_AllCoinsHidden_EvenWith150OtherColliders()
        {
            Vector3 p = new Vector3(6000f, 0f, 6000f);
            Vector3 half = ChaserDirector.CaughtCoinHideHalf;
            Vector3 center = p + new Vector3(0f, half.y, half.z * 0.5f);
            // Once 150 baska collider (engel, yol, ada, pad gibi) kutuyu doldurur; coin'ler EN SON eklenir (tampon dolunca atilirlar).
            for (int i = 0; i < 150; i++)
            {
                var go = new GameObject("DenseCollider" + i);
                _made.Add(go);
                go.transform.position = center + new Vector3((i % 5 - 2) * 0.8f, (i / 5 % 5 - 2) * 0.8f, (i / 25 - 3) * 1.6f);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.size = Vector3.one * 0.3f;
            }
            var coins = new List<GameObject>();
            for (int i = 0; i < 10; i++)
            {
                GameObject coin = CoinFactory.Create();
                _made.Add(coin);
                coin.transform.position = center + new Vector3((i % 3 - 1) * 1.5f, 0.2f * i, (i - 5) * 1.2f);
                coins.Add(coin);
            }
            Physics.SyncTransforms();
            var probe = new Collider[512];
            int overlaps = Physics.OverlapBoxNonAlloc(center, half, probe, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            Assert.Greater(overlaps, 100, "kutuda 100'den fazla collider (eski 64'luk tampon yetmezdi)");

            int hidden = ChaserDirector.HideCoinsAround(p);
            Assert.AreEqual(coins.Count, hidden, "tum coin'ler gizlendi");
            foreach (GameObject coin in coins)
            {
                foreach (Renderer r in coin.GetComponentsInChildren<Renderer>(true)) Assert.IsFalse(r.enabled, "coin gorunmez");
                foreach (Collider c in coin.GetComponentsInChildren<Collider>(true)) Assert.IsFalse(c.enabled, "coin alinmaz");
            }
        }

        // ---------------------------------------------------------------- hediye

        [UnityTest]
        public IEnumerator Gift_Coins_AreNotDoubledByDoubleCoins_AndDoubleStaysOnAfter()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            IsolateFromWorld(w);
            yield return Frames(5);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            w.PowerUps.ActivateCoinPowerUp(null); // gercek Cift Coin yolu: PowerUpsManager + RunSession olaylari
            yield return Frames(2);
            Assert.IsTrue(w.PowerUps.IsCoinDoubled());

            int c0 = w.Ui.Session.Coins;
            w.Ui.Session.AddCoin();
            Assert.AreEqual(c0 + 2, w.Ui.Session.Coins, "pozitif kontrol: Cift Coin acikken tek coin +2");
            int c1 = w.Ui.Session.Coins;
            w.OnGiftOpened(GiftContent.Gem);
            Assert.AreEqual(c1 + ZoneRules.GemCoinValue, w.Ui.Session.Coins, "Gem Cift Coin ile carpilmaz: hep 5");
            w.OnGiftOpened(GiftContent.CoinRain);
            Assert.AreEqual(c1 + 5 + GameWiring.GiftCoinRainStandInCoins, w.Ui.Session.Coins, "Coin Rain (gecici) hep 10");
            int c2 = w.Ui.Session.Coins;
            w.Ui.Session.AddCoin();
            Assert.AreEqual(c2 + 2, w.Ui.Session.Coins, "hediyeden sonra Cift Coin geri acik (+2)");
            Assert.AreEqual(15, w.GiftCoinsAwarded);
        }

        [UnityTest]
        public IEnumerator Gift_Flow_GemAtMostOneCoinEquivalent_CoinRainNoFever_NormalCoinStillOneEach()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            IsolateFromWorld(w);
            yield return Frames(5);
            RunSession s = w.Ui.Session;
            const float OneCoin = 1f / Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins;
            float f0 = s.Fill01;
            int c0 = s.Coins;
            w.OnGiftOpened(GiftContent.Gem);
            Assert.AreEqual(c0 + 5, s.Coins, "Gem +5 coin");
            Assert.LessOrEqual(s.Fill01, f0 + OneCoin + 1e-4f, "Gem Flow'u en cok 1 coin esdegeri doldurur");
            w.OnGiftOpened(GiftContent.CoinRain);
            Assert.AreEqual(c0 + 15, s.Coins, "Coin Rain +10 coin");
            Assert.IsFalse(s.FeverActive, "hediye Fever'i bir anda doldurmaz");
            float f1 = s.Fill01;
            s.AddCoin();
            Assert.AreEqual(f1 + OneCoin, s.Fill01, 1e-4f, "normal coin Flow +1 aynen");
        }
    }
}
