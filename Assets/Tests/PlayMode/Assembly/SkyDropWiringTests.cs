using System.Collections;
using Bendrunner.Core.Chunks;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Gercek sahne baglamasi: GameWiring SkyDropDirector'i dunya kokune (kimlik donusumlu) kurar, WorldStreamer'a verir
    /// (Begin onu da baslatir), her karede Tick'ler; hediye icerigi coin olarak mevcut skor yolundan sayilir (Gem 5, Coin Rain
    /// GECICI 10); yeniden baslatmada director sizintisiz sifirlanir. Menu yolu Sabah profilinden.
    /// </summary>
    public class SkyDropWiringTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Level_InstallsSkyDrops_UnderWorld_Identity_BegunAndTicked()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            SkyDropDirector d = w.SkyDrops;
            Assert.IsNotNull(d, "GameWiring SkyDropDirector kurdu");
            Assert.AreSame(d, w.World.SkyDrops, "WorldStreamer'a verildi");
            Assert.AreSame(w.World.transform, d.transform.parent, "dunya kokunde");
            Assert.AreEqual(Vector3.zero, d.transform.localPosition);
            Assert.AreEqual(Quaternion.identity, d.transform.localRotation);
            Assert.AreEqual(Vector3.one, d.transform.localScale);
            Assert.AreSame(w.Player.player.transform, d.Player, "Begin(oyuncu) yapildi");
            Assert.AreEqual(1, Object.FindObjectsByType<SkyDropDirector>(FindObjectsSortMode.None).Length, "tek director");

            MotionSettings.Set(true, persist: false);
            yield return Frames(2);
            Assert.IsTrue(d.ReducedMotion, "ReducedMotion yayildi");
            MotionSettings.Set(false, persist: false);
            yield return Frames(2);
            Assert.IsFalse(d.ReducedMotion);
        }

        [UnityTest]
        public IEnumerator GiftOpened_GemCountsFive_CoinRainTenStandIn_PowerUpNone()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            IsolateFromWorld(w);
            yield return Frames(5);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            int c0 = w.Ui.Session.Coins;
            w.OnGiftOpened(GiftContent.Gem);
            Assert.AreEqual(c0 + ZoneRules.GemCoinValue, w.Ui.Session.Coins, "Gem = 5 coin");
            w.OnGiftOpened(GiftContent.CoinRain);
            Assert.AreEqual(c0 + 5 + GameWiring.GiftCoinRainStandInCoins, w.Ui.Session.Coins, "Coin Rain (gecici) = 10 coin");
            w.OnGiftOpened(GiftContent.PowerUp);
            Assert.AreEqual(c0 + 15, w.Ui.Session.Coins, "guclendirici coin vermez (director uretir)");
            Assert.AreEqual(3, w.GiftsOpened);
            Assert.AreEqual(15, w.GiftCoinsAwarded);
        }

        [UnityTest]
        public IEnumerator Restart_RebeginsSkyDrops_NoObjectLeak()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            SkyDropDirector d = w.SkyDrops;
            int baseline = d.GetComponentsInChildren<Transform>(true).Length;
            int all0 = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            for (int cycle = 0; cycle < 3; cycle++)
            {
                int builds = w.World.BuildCount;
                GameLogic._gameState = GameLogic.GameState.RestartingHold;
                GameLogic.OnGameRestartHold?.Invoke();
                yield return null;
                GameLogic.RestartRun();
                yield return Frames(3);
                Assert.AreEqual(builds + 1, w.World.BuildCount, "dunya yenilendi");
                Assert.AreEqual(0, d.TelegraphCount, "director yeni kosuda sifir (Begin -> Reset)");
                Assert.AreEqual(0, d.ActiveDrops);
                Assert.AreEqual(baseline, d.GetComponentsInChildren<Transform>(true).Length, "director nesne sayisi sabit");
                yield return Frames(30);
            }
            int all1 = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            Debug.Log("[TF] yeniden baslatma: sahne nesnesi " + all0 + " -> " + all1);
            Assert.LessOrEqual(all1, all0 + 40, "3 yeniden baslatmada sahne nesnesi birikmez (havuz dalgalanmasi payi)");
        }

        [UnityTest]
        public IEnumerator Menu_RoadIsMorningProfile_WithinBudget()
        {
            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            Assert.IsNotNull(menu);
            Mesh m = menu.RoadPiece.sharedMesh;
            Assert.IsNotNull(m);
            StringAssert.StartsWith("Road_" + RoadProfiles.CandyRibbon.Name, m.name, "menu yolu Sabah profili");
            Assert.LessOrEqual(m.vertexCount, 600, "profil butcesi (eski Build(8) mesh'i 960 kose/19 m oraninda)");
            Assert.AreEqual(menu.RoadLength, m.bounds.size.z, 1e-3f, "uzunluk aynen");
            Assert.AreEqual(12f, m.bounds.size.x, 1.5f, "genislik yol + kenar");
            Assert.AreSame(WorldMaterials.Plain, menu.RoadPiece.GetComponent<MeshRenderer>().sharedMaterial);
            yield return Frames(5);
        }
    }
}
