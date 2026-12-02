using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    public class ChunkCoreTests
    {
        private const int SeedCount = 1000;
        private const int ChunksPerRun = 60;

        // ---- yardimcilar ----

        private static ChunkMeta Chunk(string id, params ChunkObstacle[] obstacles)
        {
            return new ChunkMeta(id, 19f, obstacles, 0);
        }

        private static ChunkObstacle Block(int lane, float z0, float z1)
        {
            return new ChunkObstacle(lane, z0, z1, ObstacleKind.Block);
        }

        // ---- (1) 1000 tohum x 60 parca: butun ardisik ciftler gecilebilir ----
        // Kirilma: dizici gecilemeyen bir cifti secerse (ya da yedek parca mantigi bozulursa) bu test kirmizi olur.
        [Test]
        public void Sequencer_1000Seeds_AllConsecutivePairsPassable()
        {
            DifficultyCurve curve = new DifficultyCurve();
            for (int seed = 0; seed < SeedCount; seed++)
            {
                ChunkSequencer sequencer = new ChunkSequencer(seed, ExistingChunkData.All);
                ChunkMeta prev = null;
                float time = 0f;
                for (int i = 0; i < ChunksPerRun; i++)
                {
                    float speed = curve.Speed(time);
                    ChunkMeta next = sequencer.Next(prev, speed, curve.Difficulty01(time));
                    Assert.IsTrue(PassabilityRules.IsPairPassable(prev, next, speed),
                        string.Format("Gecilemez cift: seed {0}, adim {1}, {2} -> {3}, hiz {4}",
                            seed, i, prev == null ? "(basi)" : prev.Id, next.Id, speed));
                    prev = next;
                    time += next.Length / speed;
                }
            }
        }

        // Hizin tum araliginda (egrinin ilk 80 sn'si yalnizca ~18 m/sn'ye kadar cikar) sabit hizlarda da gecilebilir.
        // Kirilma: hiz ya da serit degisim mesafesi hesaba katilmazsa yuksek hizda gecilemez cift cikar.
        [TestCase(10f, 0f)]
        [TestCase(20f, 0.5f)]
        [TestCase(30f, 1f)]
        public void Sequencer_FixedSpeed_AllConsecutivePairsPassable(float speed, float difficulty)
        {
            for (int seed = 0; seed < 300; seed++)
            {
                ChunkSequencer sequencer = new ChunkSequencer(seed, ExistingChunkData.All);
                ChunkMeta prev = null;
                for (int i = 0; i < ChunksPerRun; i++)
                {
                    ChunkMeta next = sequencer.Next(prev, speed, difficulty);
                    Assert.IsTrue(PassabilityRules.IsPairPassable(prev, next, speed),
                        string.Format("Gecilemez cift: seed {0}, adim {1}, {2} -> {3}, hiz {4}",
                            seed, i, prev == null ? "(basi)" : prev.Id, next.Id, speed));
                    prev = next;
                }
            }
        }

        // ---- (2) tekrarlanabilirlik ----
        // Kirilma: dizici System.Random(seed) yerine tohumsuz/global rastgelelik kullanirsa ayni tohum farkli dizi verir;
        // ikinci kontrol rastgeleligin gercekten kullanildigini (tum tohumlar ayni diziyi vermedigini) olcer.
        [Test]
        public void Sequencer_SameSeed_SameSequence_DifferentSeeds_Differ()
        {
            List<string> a = Run(42, ChunksPerRun);
            List<string> b = Run(42, ChunksPerRun);
            CollectionAssert.AreEqual(a, b);

            bool anyDifferent = false;
            for (int seed = 1; seed <= 20; seed++)
            {
                if (!SameSequence(a, Run(seed, ChunksPerRun)))
                {
                    anyDifferent = true;
                    break;
                }
            }
            Assert.IsTrue(anyDifferent, "Farkli tohumlar hep ayni diziyi verdi: rastgelelik kullanilmiyor.");
        }

        // ---- (3) art arda ayni parca yok ----
        // Kirilma: dizici onceki parcayi adaylardan cikarmazsa ayni Id art arda gelir.
        [Test]
        public void Sequencer_NoImmediateRepeat_ByDefault_AndRepeatsWhenAllowed()
        {
            for (int seed = 0; seed < SeedCount; seed++)
            {
                List<string> ids = Run(seed, ChunksPerRun);
                for (int i = 1; i < ids.Count; i++)
                {
                    if (ids[i] == ChunkMeta.EmptyId) continue; // yedek parca zorunlu kalinca tekrar edebilir (belgeli)
                    Assert.AreNotEqual(ids[i - 1], ids[i],
                        string.Format("Art arda ayni parca: seed {0}, adim {1}, {2}", seed, i, ids[i]));
                }
            }

            // Yasak kapaliyken tekrar gorulebilmeli (ayar gercekten calisiyor).
            bool sawRepeat = false;
            for (int seed = 0; seed < 50 && !sawRepeat; seed++)
            {
                ChunkSequencer s = new ChunkSequencer(seed, ExistingChunkData.All, false, PassabilityTuning.DefaultSwitchSeconds);
                ChunkMeta prev = null;
                for (int i = 0; i < ChunksPerRun; i++)
                {
                    ChunkMeta next = s.Next(prev, 10f, 0f);
                    if (prev != null && prev.Id == next.Id) sawRepeat = true;
                    prev = next;
                }
            }
            Assert.IsTrue(sawRepeat, "forbidImmediateRepeat=false iken hic tekrar gorulmedi.");
        }

        // ---- yedek parca ----
        // Kirilma: uygun aday yokken dizici gecilemez havuz parcasi dondururse ya da null/istisna firlatirsa.
        [Test]
        public void Sequencer_NoEligibleCandidate_FallsBackToEmpty()
        {
            ChunkMeta wall = Chunk("Wall", Block(0, 8f, 9f), Block(1, 8f, 9f), Block(2, 8f, 9f));

            ChunkSequencer onlyWall = new ChunkSequencer(1, new ChunkMeta[] { wall });
            ChunkMeta next = onlyWall.Next(null, 10f, 0.5f);
            Assert.AreEqual(ChunkMeta.EmptyId, next.Id);
            Assert.IsTrue(PassabilityRules.IsPairPassable(null, next, 10f));

            ChunkSequencer emptyPool = new ChunkSequencer(1, new ChunkMeta[0]);
            Assert.AreEqual(ChunkMeta.EmptyId, emptyPool.Next(next, 30f, 1f).Id);
        }

        // ---- (4) zorluk egrisi ----
        // Kirilma: smoothstep yerine monoton olmayan ya da tavanda kirpilmayan bir formul kullanilirsa.
        [Test]
        public void DifficultyCurve_MonotonicBoundedAndStartsAtTen()
        {
            DifficultyCurve curve = new DifficultyCurve();
            Assert.AreEqual(10f, curve.Speed(0f));
            Assert.AreEqual(0f, curve.Difficulty01(0f));
            Assert.AreEqual(10f, curve.Speed(-5f));
            Assert.AreEqual(10f, curve.Speed(float.NaN));

            float prevSpeed = curve.Speed(0f);
            float prevDifficulty = curve.Difficulty01(0f);
            for (float t = 0f; t <= 600f; t += 0.25f)
            {
                float speed = curve.Speed(t);
                float difficulty = curve.Difficulty01(t);
                Assert.GreaterOrEqual(speed, prevSpeed, "Hiz azaldi, t=" + t);
                Assert.GreaterOrEqual(difficulty, prevDifficulty, "Zorluk azaldi, t=" + t);
                Assert.LessOrEqual(speed, 30f, "Hiz tavani asti, t=" + t);
                Assert.GreaterOrEqual(speed, 10f);
                Assert.LessOrEqual(difficulty, 1f);
                Assert.GreaterOrEqual(difficulty, 0f);
                prevSpeed = speed;
                prevDifficulty = difficulty;
            }

            Assert.AreEqual(30f, curve.Speed(180f));
            Assert.AreEqual(30f, curve.Speed(100000f));
            Assert.Less(curve.Speed(90f), 30f);
            Assert.Greater(curve.Speed(90f), 10f);
        }

        [Test]
        public void DifficultyCurve_CustomParameters_RespectCeiling()
        {
            DifficultyCurve curve = new DifficultyCurve(12f, 17.5f, 60f);
            Assert.AreEqual(12f, curve.Speed(0f));
            for (float t = 0f; t <= 200f; t += 0.5f)
                Assert.LessOrEqual(curve.Speed(t), 17.5f);
            Assert.AreEqual(17.5f, curve.Speed(60f));
        }

        // ---- (5) bilinen gecilemez ornek ----
        // Kirilma: Block engelleri seridi kapatmazsa (ya da 3 serit birlikte kontrol edilmezse) true doner.
        [Test]
        public void PassabilityRules_FullWallOfBlocks_NotPassable()
        {
            ChunkMeta wall = Chunk("Wall", Block(0, 8f, 9f), Block(1, 8f, 9f), Block(2, 8f, 9f));
            Assert.IsFalse(PassabilityRules.HasPassablePath(wall, 10f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, wall, 10f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(ExistingChunkData.StartingGround, wall, 10f));
        }

        // Pozitif kontroller: kural her seyi reddetmiyor.
        [Test]
        public void PassabilityRules_OpenAndPartialChunks_Passable()
        {
            ChunkMeta empty = ChunkMeta.CreateEmpty(19f);
            Assert.IsTrue(PassabilityRules.HasPassablePath(empty, 30f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(empty, empty, 30f));

            ChunkMeta oneLane = Chunk("OneLane", Block(0, 8f, 9f));
            Assert.IsTrue(PassabilityRules.HasPassablePath(oneLane, 10f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(empty, oneLane, 10f));
        }

        // Serit degisim mesafesi hiza baglidir: serit 0 ve 1 engelli, serit 1 cikisa kadar kapali; yalniz serit 2 acik.
        // Serit 0'dan baslayan oyuncu engelden once 2 serit gecmek zorunda: 10 m/sn'de yetisir, 30 m/sn'de yetismez.
        // Kirilma: SwitchSeconds / hiz mesafeye yansimazsa 30 m/sn'de de true doner.
        [Test]
        public void PassabilityRules_LaneSwitchDistanceDependsOnSpeed()
        {
            ChunkMeta narrow = Chunk("Narrow", Block(0, 6f, 7f), Block(1, 6f, 16f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(null, narrow, 10f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, narrow, 30f));
            // Yine de en az bir baslangic seridi (2) icin yol vardir.
            Assert.IsTrue(PassabilityRules.HasPassablePath(narrow, 30f));
        }

        // SwitchSeconds parametresi gercekten kullanilir: ayni engel, daha yavas serit degisimiyle gecilemez olur.
        [Test]
        public void PassabilityRules_SwitchSecondsParameter_IsUsed()
        {
            ChunkMeta narrow = Chunk("Narrow", Block(0, 6f, 7f), Block(1, 6f, 16f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(null, narrow, 10f, 0.35f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, narrow, 10f, 1.0f));
            Assert.AreEqual(3.5f, PassabilityRules.SwitchDistance(10f, 0.35f), 1e-4f);
        }

        // Low/High tek basina seridi kapatmaz; yakin Low+High birlikte kapatir.
        // Kirilma: Low/High da Block gibi sayilirsa ilk assert; karisik bosluk kurali silinirse ikincisi kirilir.
        [Test]
        public void PassabilityRules_LowAndHigh_PassableAlone_BlockedWhenAdjacent()
        {
            ChunkMeta lowWall = Chunk("LowWall",
                new ChunkObstacle(0, 8f, 9f, ObstacleKind.Low),
                new ChunkObstacle(1, 8f, 9f, ObstacleKind.Low),
                new ChunkObstacle(2, 8f, 9f, ObstacleKind.Low));
            Assert.IsTrue(PassabilityRules.HasPassablePath(lowWall, 10f));

            ChunkMeta mixedWall = Chunk("MixedWall",
                new ChunkObstacle(0, 8f, 9f, ObstacleKind.Low),
                new ChunkObstacle(0, 9.5f, 10.5f, ObstacleKind.High),
                new ChunkObstacle(1, 8f, 9f, ObstacleKind.Low),
                new ChunkObstacle(1, 9.5f, 10.5f, ObstacleKind.High),
                new ChunkObstacle(2, 8f, 9f, ObstacleKind.Low),
                new ChunkObstacle(2, 9.5f, 10.5f, ObstacleKind.High));
            Assert.IsFalse(PassabilityRules.HasPassablePath(mixedWall, 10f));
        }

        // ---- ChunkMeta turetilmis ozellikler ----
        // Kirilma: guvenli serit maskesi pencere/pay hesabi bozulursa ya da serbest aralik hesabi kayarsa.
        [Test]
        public void ChunkMeta_SafeMasksAndFreeRanges()
        {
            // Serit 0: giriste (z 1..2) engel; serit 2: cikista (z 17..18) engel; serit 1: ortada engel.
            ChunkMeta c = Chunk("C", Block(0, 1f, 2f), Block(2, 17f, 18f), Block(1, 9f, 10f));
            Assert.AreEqual(6, c.EntrySafeMask);   // serit 1 ve 2 acik: 0b110
            Assert.AreEqual(3, c.ExitSafeMask);    // serit 0 ve 1 acik: 0b011

            IReadOnlyList<ZRange> free1 = c.GetFreeRanges(1);
            Assert.AreEqual(2, free1.Count);
            Assert.AreEqual(0f, free1[0].Start);
            Assert.AreEqual(9f, free1[0].End);
            Assert.AreEqual(10f, free1[1].Start);
            Assert.AreEqual(19f, free1[1].End);

            Assert.IsTrue(c.IsLaneFree(1, 0f, 8.9f));
            Assert.IsFalse(c.IsLaneFree(1, 8f, 9.5f));
            Assert.AreEqual(2, c.GetFreeRanges(0).Count);
            Assert.AreEqual(2f, c.GetFreeRanges(0)[1].Start);

            // Engelsiz serit tek parca.
            ChunkMeta empty = ChunkMeta.CreateEmpty(19f);
            Assert.AreEqual(7, empty.EntrySafeMask);
            Assert.AreEqual(7, empty.ExitSafeMask);
            Assert.AreEqual(1, empty.GetFreeRanges(2).Count);
        }

        // ---- (6) mevcut veri ----
        // Gecilemeyen mevcut parca testi KIRMAZ; KnownImpassable listesine yazilir.
        // Kirilma: veri degisip bir parca gecilemez olursa ya da listedeki bir parca gecilebilir hale gelirse
        // (liste ile gercek durum birebir esit olmali) test kirmizi olur; boylece liste eskimez.
        // Ground1/Ground5: cikis penceresinde yalniz serit 0 acik ve serit 0 ancak z~12.3'te aciliyor; oyuncunun orada
        // "yerlesik" olmasi icin 20 ve 30 m/sn'de yeterli mesafe yok. Model muhafazakardir.
        // @10 (tasarim ayari 2026-11-30, serit kesirleri olculen 0,24 / 0,21): eski prefab test verisi (oyun ChunkLibrary
        // kullanir); bagimsiz oyuncu benzetimi (PlayerSim) iki parcayi 10 m/sn'de her seritten gecilebilir bulur, kural
        // cikis seridine z 14,5'ten once yerlesme sartiyla bu iki kenar durumda temkinli.
        private static readonly string[] KnownImpassable = new string[]
        {
            "Ground1Prefab@10", "Ground1Prefab@20", "Ground1Prefab@30",
            "Ground5Prefab@10", "Ground5Prefab@20", "Ground5Prefab@30"
        };

        [Test]
        public void ExistingChunkData_EachChunkPassableAlone_ExceptKnown()
        {
            Assert.AreEqual(8, ExistingChunkData.All.Length);
            float[] speeds = new float[] { 10f, 20f, 30f };

            List<string> impassable = new List<string>();
            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < ExistingChunkData.All.Length; i++)
            {
                ChunkMeta c = ExistingChunkData.All[i];
                Assert.IsTrue(ids.Add(c.Id), "Yinelenen Id: " + c.Id);
                for (int s = 0; s < speeds.Length; s++)
                {
                    if (!PassabilityRules.HasPassablePath(c, speeds[s]))
                    {
                        impassable.Add(c.Id + "@" + speeds[s]);
                    }
                }
            }
            Assert.IsTrue(PassabilityRules.HasPassablePath(ExistingChunkData.StartingGround, 30f));

            List<string> expected = new List<string>(KnownImpassable);
            impassable.Sort();
            expected.Sort();
            CollectionAssert.AreEqual(expected, impassable);
        }

        // Veri butunlugu: seritler 0..2, z parca icinde.
        // Kirilma: cikarim hatali serit ya da parca disi z uretirse.
        [Test]
        public void ExistingChunkData_ObstaclesInsideChunkAndLaneRange()
        {
            for (int i = 0; i < ExistingChunkData.All.Length; i++)
            {
                ChunkMeta c = ExistingChunkData.All[i];
                Assert.Greater(c.Obstacles.Count, 0, c.Id);
                for (int k = 0; k < c.Obstacles.Count; k++)
                {
                    ChunkObstacle o = c.Obstacles[k];
                    Assert.GreaterOrEqual(o.Lane, 0, c.Id);
                    Assert.LessOrEqual(o.Lane, 2, c.Id);
                    Assert.GreaterOrEqual(o.ZStart, 0f, c.Id);
                    Assert.LessOrEqual(o.ZEnd, c.Length, c.Id);
                }
            }
        }

        // ---- yardimcilar ----

        private static List<string> Run(int seed, int count)
        {
            ChunkSequencer s = new ChunkSequencer(seed, ExistingChunkData.All);
            DifficultyCurve curve = new DifficultyCurve();
            List<string> ids = new List<string>();
            ChunkMeta prev = null;
            float time = 0f;
            for (int i = 0; i < count; i++)
            {
                float speed = curve.Speed(time);
                ChunkMeta next = s.Next(prev, speed, curve.Difficulty01(time));
                ids.Add(next.Id);
                prev = next;
                time += next.Length / speed;
            }
            return ids;
        }

        private static bool SameSequence(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
