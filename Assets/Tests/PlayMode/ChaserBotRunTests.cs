using System.Collections;
using System.Collections.Generic;
using Bendrunner.Chaser;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Tests.Variety;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Uctan uca: gercek Level (GPU'lu), Grumbo ve haksizlik guvencesi bagli, kalkan YOK, VarietyBot 3000 m kosar.
    /// Bot Drop/engel gorurse sersemleyebilir; olum olursa kosu yeniden baslatilir ve mesafe birikir. Olculenler: sersemleme,
    /// toparlanma, Caught, Crash sayisi, aktif nesne (&lt;= 400), kirinti (&lt;= 12), Drop havuzu (&lt;= 2), liste ve havuz tutarliligi
    /// (ayni nesne iki kez yok, listedeki nesne etkin), havuz buyumesi (toplam dunya nesnesi sabitlenir).
    /// </summary>
    public class ChaserBotRunTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private static int ActiveIn(Transform root)
        {
            return root.GetComponentsInChildren<Transform>(false).Length;
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator Bot_3000m_WithGrumbo_StumblesRecoverAndCaughtCounted_ActiveObjectsAndPoolsBounded()
        {
            yield return RunBot(0, "temiz bot");
        }

        // Sakar bot: her 6 sn'de 0,4 sn gozu kapali (planini surdurmez): carpmalar, sersemleme ve Caught uretir; haksizlik guvencesi,
        // telegraph bastirma ve toparlanma uzun kosuda tum yollarla calisir.
        [UnityTest, Timeout(1500000)]
        public IEnumerator Bot_3000m_Clumsy_WithGrumbo_StumblesAndCaughtHappen_PoolsStayBounded()
        {
            yield return RunBot(360, "sakar bot");
        }

        // Ayni sakar bot, her parcasi Drop bolgesinden (ForceZone 4: DropMinZone 3'ten beri): Drop temizleme ve telegraph bastirma
        // uzun kosuda sinanir.
        [UnityTest, Timeout(1500000)]
        public IEnumerator Bot_3000m_Clumsy_InDropZone_DropsClearedAndSuppressed_PoolsStayBounded()
        {
            yield return RunBot(300, "sakar bot, Drop bolgesi", 4);
        }

        private IEnumerator RunBot(int blindEveryFrames, string label, int forceZone = 0)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            w.World.ForceZone = forceZone;
            w.World.Begin(31337);
            yield return null;
            ChaserDirector chaser = w.Chaser;
            SkyDropDirector drops = w.SkyDrops;
            Assert.IsNotNull(chaser);
            var bot = new VarietyBot(w.World, w.Player);

            int stumbles0 = chaser.StumblesSeen, rec0 = chaser.RecoveriesSeen;
            int deaths = 0, crashes = 0, caught = 0, frames = 0;
            int maxActive = 0, maxCrumbs = 0, maxDrops = 0, maxRings = 0, maxWorldAll = 0, worldAllAt1500 = 0;
            double accumulated = 0, dist = 0;
            var causes = new List<string>();
            var clumsy = new System.Random(7);
            int totalTelegraphs = 0, totalLanded = 0, suppressedFrames = 0, lastTel = 0, lastLanded = 0;
            while (accumulated + dist < 3000.0 && frames < 30000)
            {
                bool blind = blindEveryFrames > 0 && frames % blindEveryFrames < 36;
                if (!blind) bot.Step();
                else if (frames % 12 == 0) InputManager.Inject(clumsy.Next(2) == 0 ? InputCommand.LaneLeft : InputCommand.LaneRight);
                if (blindEveryFrames > 0 && frames % blindEveryFrames == 36) bot.Reset(); // gozu acilinca plan gercek seritten yenilenir
                yield return null;
                frames++;
                dist = w.Ui.Session.Distance;
                if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                {
                    deaths++;
                    bool isCaught = w.Ui.Session.LastEndCause == RunEndCause.Caught;
                    if (isCaught) caught++; else crashes++;
                    causes.Add((isCaught ? "Caught" : "Crash") + " @" + (accumulated + dist).ToString("0") + " m");
                    accumulated += dist;
                    dist = 0;
                    GameLogic.RestartRun();
                    yield return Frames(3);
                    bot.Reset();
                    continue;
                }
                maxCrumbs = Mathf.Max(maxCrumbs, chaser.Crumbs.ActiveCount);
                if (drops.TelegraphCount > lastTel) totalTelegraphs += drops.TelegraphCount - lastTel;
                if (drops.LandedCount > lastLanded) totalLanded += drops.LandedCount - lastLanded;
                lastTel = drops.TelegraphCount;
                lastLanded = drops.LandedCount; // Reset (yeni kosu) sayaclari dusurur: yalniz artis sayilir
                if (drops.TelegraphSuppressRemaining > 0f) suppressedFrames++;
                if (frames % 60 == 0)
                {
                    maxActive = Mathf.Max(maxActive, ActiveIn(w.World.transform));
                    maxDrops = Mathf.Max(maxDrops, drops.ActiveDrops);
                    maxRings = Mathf.Max(maxRings, drops.ActiveTelegraphs);
                    int all = w.World.GetComponentsInChildren<Transform>(true).Length;
                    maxWorldAll = Mathf.Max(maxWorldAll, all);
                    if (worldAllAt1500 == 0 && accumulated + dist >= 1500.0) worldAllAt1500 = all;
                }
            }
            int stumbles = chaser.StumblesSeen - stumbles0, recoveries = chaser.RecoveriesSeen - rec0;
            int endAll = w.World.GetComponentsInChildren<Transform>(true).Length;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[TW-BOT] " + label + ": " + frames + " kare, " + (accumulated + dist).ToString("0", inv) + " m, sersemleme " + stumbles + ", toparlanma " + recoveries
                      + ", olum " + deaths + " (Caught " + caught + ", Crash " + crashes + ") [" + string.Join("; ", causes) + "]"
                      + ", en cok aktif dunya nesnesi " + maxActive + ", en cok kirinti " + maxCrumbs + ", en cok Drop " + maxDrops
                      + ", en cok halka " + maxRings + ", toplam dunya nesnesi (pasif dahil) en cok " + maxWorldAll + " / 1500 m'de " + worldAllAt1500 + " / sonda " + endAll
                      + ", Drop halka " + drops.TelegraphCount + " inen " + drops.LandedCount + " atlanan " + drops.SkippedCount
                      + ", bot plan hatasi " + bot.PlanFailures
                      + ", toplam halka " + totalTelegraphs + ", inen " + totalLanded + ", bastirma kare sayisi " + suppressedFrames);

            Assert.GreaterOrEqual(accumulated + dist, 3000.0, "3000 m'ye varildi (kare siniri asilmadi)");
            Assert.LessOrEqual(maxActive, 400, "aktif nesne <= 400");
            Assert.LessOrEqual(maxCrumbs, 12, "kirinti <= 12 quad");
            Assert.LessOrEqual(maxDrops, SkyDropDirector.MaxDrops, "dusen Drop <= 2");
            Assert.LessOrEqual(maxRings, 2, "halka <= 2");
            if (blindEveryFrames > 0) Assert.Greater(stumbles + crashes, 0, "sakar bot engellere carpti (test sersemleme yollarini sinadi)");
            if (forceZone > 0)
            {
                Assert.Greater(totalTelegraphs, 0, "Drop bolgesinde halka acildi");
                Assert.Greater(suppressedFrames, 0, "sersemleme telegraph bastirmayi tetikledi");
            }
            Assert.GreaterOrEqual(stumbles, recoveries + caught, "her toparlanma ya da Caught bir sersemlemeden dogar");
            Assert.LessOrEqual(maxWorldAll, 600, "toplam dunya nesnesi (pasif havuz dahil) makul sinirda");

            // Liste ve havuz tutarliligi.
            var seen = new HashSet<GameObject>();
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                foreach (GameObject go in c.Obstacles)
                {
                    Assert.IsTrue(seen.Add(go), "ayni engel iki kez");
                    Assert.IsTrue(go.activeInHierarchy, "listedeki engel pasif");
                }
                foreach (GameObject go in c.Pads)
                {
                    Assert.IsTrue(seen.Add(go), "ayni pad iki kez");
                    Assert.IsTrue(go.activeInHierarchy, "listedeki pad pasif");
                }
            }
            // Sizinti: etkin ama hicbir parca listesinde olmayan engel yok (kaldirilip havuza verilmeyen nesne).
            int orphans = 0;
            foreach (ObstacleInfo info in Object.FindObjectsByType<ObstacleInfo>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (!seen.Contains(info.gameObject)) orphans++;
            Assert.AreEqual(0, orphans, "etkin ama listesiz (sizan) engel yok");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Level_StumbleThenTenCleanSeconds_Recovers_ShookHimOff()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            w.World.Begin(4242);
            yield return null;
            ChaserDirector chaser = w.Chaser;
            var bot = new VarietyBot(w.World, w.Player);
            Transform p = w.Player.player.transform;
            yield return Frames(30);

            // Gercek sersemleme: yandan sirtinan blok.
            GameObject graze = ObstacleFactory.Create(ObstacleKind.Block, 0);
            try
            {
                float laneX = WorldLayout.LaneX(w.Player.LaneTarget);
                graze.transform.position = new Vector3(laneX + (laneX > 0f ? -2.05f : 2.05f), 0f, p.position.z + 7f);
                Physics.SyncTransforms();
                int before = w.Player.Stumble.StumbleCount;
                yield return WaitUntil(() => w.Player.Stumble.StumbleCount > before || GameLogic._gameState != GameLogic.GameState.Playing, "sersemleme", 240);
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "ilk sersemleme oldurmez");
                Assert.IsTrue(w.Player.Stumble.IsRecovering, "toparlanma basladi");
                float t0 = Time.time;
                int rec0 = chaser.RecoveriesSeen;
                int guard = 0;
                // 10 sn temiz kosu: bot oynar (engel gormez); dunya zaten once temizlendi.
                while (chaser.RecoveriesSeen == rec0 && GameLogic._gameState == GameLogic.GameState.Playing && guard++ < 1500)
                {
                    bot.Step();
                    yield return null;
                }
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "toparlanma sirasinda oyun bitmedi (bot temiz kostu)");
                Assert.Greater(chaser.RecoveriesSeen, rec0, "toparlandi");
                float took = Time.time - t0;
                Assert.GreaterOrEqual(took, ChaseTuning.RecoveryMinSeconds - 0.5f, "en az 6 sn");
                Assert.LessOrEqual(took, 10.5f, "en cok ~10 sn");
                Assert.IsFalse(w.Player.Stumble.IsRecovering);
                Assert.AreEqual(UiStrings.GrumboShookOff, w.Ui.Hud.ChaserEdge.LineText, "yazi: Shook him off!");
            }
            finally
            {
                Object.Destroy(graze);
            }
        }
    }
}
