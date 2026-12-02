using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Tests.SkyDrop;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Baglama (birim): ContactInfo.ToStrikeInput PrevY/BoxYMax'i doldurur; vagona ustten temas guverte yuzeyidir
    /// (StrikeClassifier.IsDeckSurfaceContact, CollisionDetection siniflamadan yok sayar), diger engelde ustten giris Stumble kalir;
    /// SkyDropDirector guverteli parcada Drop kaydetmez ve hediye yuvasi (z 18) guverteye duserse hediyeyi atlar.
    /// </summary>
    public class WagonWiringTests
    {
        private const float Top = PassabilityTuning.DeckTopY;

        private static ChunkObstacle Wagon(int lane, float z0, float z1)
        {
            return new ChunkObstacle(lane, z0, z1, ObstacleKind.Wagon, lane, ObstacleKind.Wagon, 0f, ObstacleFlags.RampFront);
        }

        // ---------------------------------------------------------------- ToStrikeInput

        [Test]
        public void ToStrikeInput_FillsPrevFeetY_AndBoxTop()
        {
            ContactInfo c = new ContactInfo
            {
                PrevPos = new Vector3(0.3f, 2.47f, 99.5f),
                Pos = new Vector3(0.4f, 2.3f, 100f),
                EntryPos = new Vector3(0.35f, 2.39f, 99.8f),
                Box = new Bounds(new Vector3(1.55f, 1.2f, 110f), new Vector3(0.7f, 2.4f, 20f)),
                Kind = ObstacleKind.Wagon
            };
            StrikeInput s = c.ToStrikeInput(0.5f, false);
            Assert.AreEqual(2.47f, s.PrevY, 1e-5f, "PrevY = onceki ayak y'si");
            Assert.AreEqual(2.4f, s.BoxYMax, 1e-5f, "BoxYMax = kutunun ust yuzu");
            Assert.AreEqual(99.5f, s.PrevZ, 1e-5f);
            Assert.AreEqual(0.35f, s.PlayerX, 1e-5f);
            Assert.AreEqual(2.39f, s.PlayerY, 1e-5f);
        }

        // ---------------------------------------------------------------- ustten temas

        private static StrikeInput TopHit(ObstacleKind kind, float prevY, float boxTop)
        {
            return new StrikeInput
            {
                PrevZ = 105f, PlayerX = 1.9f, PlayerY = boxTop - 0.05f, Radius = 0.5f, BoxZMin = 100f, BoxCenterX = 1.55f,
                BoxHalfWidth = 0.35f, Kind = kind, PrevY = prevY, BoxYMax = boxTop
            };
        }

        [Test]
        public void WagonTopContact_IsDeckSurface_OtherKindsStillStumble()
        {
            // Guverteden yana inen oyuncu yan duvarin (ust 2,4) tepesine degiyor: onceki ayak 2,5 >= 2,4 - 0,1.
            StrikeInput wagonTop = TopHit(ObstacleKind.Wagon, Top, Top - PassabilityTuning.TopEntryTolerance);
            Assert.IsTrue(StrikeClassifier.IsDeckSurfaceContact(wagonTop), "vagona ustten temas = yuzey");
            wagonTop.PrevY = wagonTop.BoxYMax - PassabilityTuning.TopEntryTolerance; // tam sinir: 2,4 - 0,1
            Assert.IsTrue(StrikeClassifier.IsDeckSurfaceContact(wagonTop), "sinirda (prevY = yMax - 0,1) yuzey");
            wagonTop.ShieldActive = true;
            Assert.IsTrue(StrikeClassifier.IsDeckSurfaceContact(wagonTop), "kalkan acikken de yuzey (kalkan yutmaz, halka yok)");

            // Diger turlerde ustten giris Stumble kalir (yuzey sayilmaz).
            foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.MovingBlock })
            {
                StrikeInput t = TopHit(k, 2.5f, 2.5f);
                t.PrevZ = 99f; // onden: ustten giris kurali olmasa Crash olurdu
                t.PlayerX = 1.55f;
                Assert.IsFalse(StrikeClassifier.IsDeckSurfaceContact(t), k + ": yuzey degil");
                Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(t), k + ": ustten giris Stumble");
            }

            // Vagona yerden yan giris (ayak 0) yuzey degil: Stumble.
            StrikeInput side = TopHit(ObstacleKind.Wagon, 0f, Top - PassabilityTuning.TopEntryTolerance);
            Assert.IsFalse(StrikeClassifier.IsDeckSurfaceContact(side), "yerden yan giris yuzey degil");
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(side));
            // Sinirin hemen alti (2,29 < 2,3): yuzey degil.
            side.PrevY = 2.29f;
            Assert.IsFalse(StrikeClassifier.IsDeckSurfaceContact(side));
            // Kutu ustu bilinmiyor (BoxYMax 0): eski davranis, yuzey yok.
            side.PrevY = 5f; side.BoxYMax = 0f;
            Assert.IsFalse(StrikeClassifier.IsDeckSurfaceContact(side));
        }

        // Rampa yan kutulari kapali: yandan rampa girisi PlayerController analitik duvari (tek mekanizma).
        [Test]
        public void RampSideBoxes_Disabled_AnalyticWallIsTheOnlyMechanism()
        {
            GameObject go = Bendrunner.World.ObstacleFactory.Create(ObstacleKind.Wagon, 0);
            try
            {
                var boxes = new List<BoxCollider>();
                foreach (byte flags in new[] { ObstacleFlags.RampFront, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack) })
                {
                    Bendrunner.World.ObstacleFactory.SetWagon(go, 30f, flags);
                    go.GetComponents(boxes);
                    for (int i = 3; i < 7; i++) Assert.IsFalse(boxes[i].enabled, "rampa yan kutusu " + i + " kapali (bayrak " + flags + ")");
                    Assert.IsTrue(boxes[0].enabled && boxes[1].enabled, "guverte yan duvarlari acik");
                    Assert.IsTrue(Bendrunner.World.ObstacleFactory.IsWagonSideBox(boxes[0], ObstacleKind.Wagon), "yan duvar yan kutu sayilir");
                    Assert.IsFalse(Bendrunner.World.ObstacleFactory.IsWagonSideBox(boxes[2], ObstacleKind.Wagon), "on yuz yan kutu degil");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        // Kutu olculeri (kapali olsa da) ince kalir: acilirsa on yuzune degen oyuncu hicbir x'te Crash almaz.
        [Test]
        public void RampSideBox_GeometryStillTooThinToCrash()
        {
            Assert.LessOrEqual(Bendrunner.World.ObstacleFactory.WagonRampWallStart, 0.62f, "kutu rampa yuzeyi 0,05 m olan z (0,12) + r (0,5) icinde baslar");
            float maxOverlap = 0.5f * Bendrunner.World.ObstacleFactory.WagonRampWallWidth + PlayerTuning.Radius;
            Assert.Less(maxOverlap, PassabilityTuning.CrashOverlapMeters, "en buyuk yanal ortusme < 0,6: onden giris en kotu Stumble");
            StrikeInput front = new StrikeInput
            {
                PrevZ = 99f, PlayerX = -1.55f, PlayerY = 0f, Radius = PlayerTuning.Radius, BoxZMin = 100f, BoxCenterX = -1.55f,
                BoxHalfWidth = 0.5f * Bendrunner.World.ObstacleFactory.WagonRampWallWidth, Kind = ObstacleKind.Wagon,
                Flags = ObstacleFlags.RampFront, PrevY = 0f, BoxYMax = Bendrunner.World.ObstacleFactory.WagonRampWallHeight
            };
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(front), "kutunun tam ortasina onden: Stumble");
        }

        // ---------------------------------------------------------------- SkyDropDirector

        [Test]
        public void SkyDrop_DeckChunk_HasNoDrop()
        {
            using (var rig = new SkyRig())
            {
                var obs = new List<ChunkObstacle>
                {
                    Wagon(1, 6f, 30f),
                    new ChunkObstacle(0, 40f, 40f + PassabilityTuning.DropDepth, ObstacleKind.Drop, 0, ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed)
                };
                rig.Dir.OnChunkSpawned(new ChunkMeta("T_WagonDrop", 57f, obs, 1, 1, 3, null, "T_WagonDrop"), 200f);
                Assert.AreEqual(1, rig.Dir.SkippedCount, "guverteli parcadaki Drop kaydedilmedi");
                int tel = 0;
                for (int i = 0; i < 1200; i++) { rig.Step(12f); tel = Mathf.Max(tel, rig.Dir.ActiveTelegraphs); }
                Assert.AreEqual(0, tel, "halka yok");
                Assert.AreEqual(0, rig.Dir.LandedCount, "inen Drop yok");

                // Pozitif kontrol: ayni Drop guvertesiz parcada iner.
                var plain = new List<ChunkObstacle>
                {
                    new ChunkObstacle(0, 40f, 40f + PassabilityTuning.DropDepth, ObstacleKind.Drop, 0, ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed)
                };
                rig.Dir.OnChunkSpawned(new ChunkMeta("T_Drop2", 57f, plain, 1, 1, 3, null, "T_Drop2"), rig.Z + 60f);
                for (int i = 0; i < 1200 && rig.Dir.LandedCount == 0; i++) rig.Step(12f);
                Assert.AreEqual(1, rig.Dir.LandedCount, "guvertesiz parcada Drop iner (kontrol)");
            }
        }

        [Test]
        public void SkyDrop_GiftSlotOnDeck_Skipped_OffDeckKept()
        {
            using (var rig = new SkyRig())
            {
                // Yuva z 18 guverte (6..30) icinde: hediye atlanir.
                var deck = new ChunkMeta("T_WagonGift", 57f, new[] { Wagon(1, 6f, 30f) }, 0, 1, 2, null, "T_WagonGift");
                Assert.IsFalse(rig.Dir.OnChunkSpawned(deck, 200f, new ChunkEvents { Gift = true }), "guverteye denk gelen hediye atlandi");
                Assert.AreEqual(0, rig.Dir.ActiveGifts);
                // Guverte yuvadan once bitiyor (z 2..16): hediye kalir (yalniz denk gelen atlanir).
                var early = new ChunkMeta("T_WagonEarly", 57f, new[] { Wagon(1, 2f, 16f) }, 0, 1, 2, null, "T_WagonEarly");
                Assert.IsTrue(rig.Dir.OnChunkSpawned(early, 300f, new ChunkEvents { Gift = true }), "guverte yuvaya degmiyor: hediye var");
            }
        }
    }
}
