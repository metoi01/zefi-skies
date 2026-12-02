using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.World
{
    public class ChunkLibraryTests
    {
        private static readonly float[] Speeds = { 10f, 17f, 24f };

        [Test]
        public void Library_Has14To18Chunks_AndAtLeast3PerTier()
        {
            int n = ChunkLibrary.All.Length;
            Assert.That(n, Is.InRange(14, 18));
            int[] perTier = new int[3];
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                perTier[c.Tier]++;
                Assert.That(c.Length, Is.EqualTo(ChunkLibrary.ChunkLength), c.Id);
            }
            for (int t = 0; t < 3; t++)
                Assert.That(perTier[t], Is.GreaterThanOrEqualTo(3), "tier " + t);
        }

        [Test]
        public void Ids_AreUnique_AndEntryIsNotInPool()
        {
            HashSet<string> ids = new HashSet<string>();
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                Assert.That(ids.Add(c.Id), Is.True, "yinelenen " + c.Id);
                Assert.That(c.Id, Is.Not.EqualTo(ChunkLibrary.EntryId));
            }
            Assert.That(ChunkLibrary.Entry.Obstacles.Count, Is.EqualTo(0));
        }

        [Test]
        public void EveryChunk_IsPassableAlone_FromAnyLane_AtAllSpeeds()
        {
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                foreach (float v in Speeds)
                {
                    Assert.That(PassabilityRules.HasPassablePath(c, v), Is.True, c.Id + " @" + v);
                    Assert.That(PassabilityRules.IsPairPassable(null, c, v), Is.True, c.Id + " her seritten @" + v);
                    Assert.That(PassabilityRules.IsPairPassable(ChunkLibrary.Entry, c, v), Is.True, "Entry -> " + c.Id + " @" + v);
                }
            }
        }

        [Test]
        public void Sequencer_1000Seeds_60Chunks_AllPairsPassable_NoEmptyFallback()
        {
            foreach (float v in Speeds)
            {
                int empty = 0;
                for (int seed = 0; seed < 1000; seed++)
                {
                    ChunkSequencer seq = new ChunkSequencer(seed, ChunkLibrary.All);
                    ChunkMeta prev = ChunkLibrary.Entry;
                    for (int i = 0; i < 60; i++)
                    {
                        ChunkMeta next = seq.Next(prev, v, i / 59f);
                        if (!PassabilityRules.IsPairPassable(prev, next, v))
                            Assert.Fail("seed " + seed + " i " + i + ": " + prev.Id + " -> " + next.Id + " @" + v);
                        if (next.Id == ChunkMeta.EmptyId) empty++;
                        prev = next;
                    }
                }
                Assert.That(empty, Is.EqualTo(0), "bos yedege dusus @" + v);
            }
        }

        [Test]
        public void Library_HasLowAndHigh_ButNoChunkIsMostlyHigh()
        {
            int low = 0, high = 0;
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                int h = 0;
                foreach (ChunkObstacle o in c.Obstacles)
                {
                    if (o.Kind == ObstacleKind.High) { h++; high++; }
                    if (o.Kind == ObstacleKind.Low) low++;
                }
                Assert.That(h * 2, Is.LessThanOrEqualTo(c.Obstacles.Count), c.Id + " cogu High");
            }
            Assert.That(low, Is.GreaterThan(0));
            Assert.That(high, Is.GreaterThan(0));
        }

        [Test]
        public void Placement_RespectsWindows_AndNoLowHighInSameLane()
        {
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                Assert.That(c.EntrySafeMask, Is.EqualTo(ChunkMeta.AllLanesMask), c.Id + " giris");
                Assert.That(c.ExitSafeMask, Is.EqualTo(ChunkMeta.AllLanesMask), c.Id + " cikis");
                foreach (ChunkObstacle o in c.Obstacles)
                {
                    if (o.Kind == ObstacleKind.Block) continue;
                    // Komsu parcalar arasi Low-High boslugu >= 13 m > 24 x 0.5.
                    Assert.That(o.ZStart, Is.GreaterThanOrEqualTo(6.5f), c.Id);
                    Assert.That(o.ZEnd, Is.LessThanOrEqualTo(12.5f + 1e-4f), c.Id);
                    foreach (ChunkObstacle p in c.Obstacles)
                    {
                        bool mixed = (o.Kind == ObstacleKind.Low && p.Kind == ObstacleKind.High);
                        Assert.That(mixed && o.Lane == p.Lane, Is.False, c.Id + " ayni seritte Low+High");
                    }
                }
            }
        }

        [Test]
        public void Decor_DoesNotOverlapObstacles_AndStaysInChunk()
        {
            List<ChunkMeta> all = new List<ChunkMeta>(ChunkLibrary.All);
            all.Add(ChunkLibrary.Entry);
            int coins = 0, powerUps = 0;
            foreach (ChunkMeta c in all)
            {
                ChunkDecor d = ChunkLibrary.GetDecor(c.Id);
                Assert.That(d, Is.Not.Null);
                foreach (CoinSpot s in d.Coins)
                {
                    coins++;
                    Assert.That(s.Z, Is.InRange(0f, c.Length), c.Id);
                    AssertClear(c, s.Lane, s.Z, s.Y, 0.5f);
                }
                foreach (PowerUpSlot p in d.PowerUps)
                {
                    powerUps++;
                    Assert.That(p.Z, Is.InRange(0f, c.Length), c.Id);
                    AssertClear(c, p.Lane, p.Z, ChunkDecor.PowerUpY, 0.6f);
                }
            }
            Assert.That(coins, Is.GreaterThan(50));
            // Sabit yuva yok; guclendiriciler PowerUpSchedule ile cikis penceresine dagitilir.
            Assert.That(powerUps, Is.EqualTo(0), "sabit guclendirici yuvasi kalmamali");
            Assert.That(ChunkLibrary.GetDecor(ChunkMeta.EmptyId).Coins.Count, Is.GreaterThan(0), "bos yedek de coin alir");
        }

        // Dagitilan guclendirici yuvasi (z = SlotZ) her parcada ve her seritte engelden ve coin'den uzak; parca icinde.
        // "Alirken yan serit guvenli": yuva z'sinin +-3 m'sinde HICBIR seritte engel yok (serit degistirerek almak guvenli).
        [Test]
        public void ScheduledPowerUpSlot_IsClear_InEveryChunkAndLane()
        {
            List<ChunkMeta> all = new List<ChunkMeta>(ChunkLibrary.All);
            all.Add(ChunkLibrary.Entry);
            float z = PowerUpSchedule.SlotZ;
            foreach (ChunkMeta c in all)
            {
                Assert.That(z, Is.InRange(0f, c.Length), c.Id);
                foreach (ChunkObstacle o in c.Obstacles)
                    Assert.That(z - 3f >= o.ZEnd || z + 3f <= o.ZStart, Is.True, c.Id + ": yuva engelin 3 m icinde @" + o.ZStart);
                for (int lane = 0; lane < 3; lane++)
                {
                    AssertClear(c, lane, z, ChunkDecor.PowerUpY, 0.6f);
                    foreach (CoinSpot s in ChunkLibrary.GetDecor(c.Id).Coins)
                        Assert.That(s.Lane == lane && System.Math.Abs(s.Z - z) < 1f, Is.False, c.Id + ": yuva coin'e cok yakin");
                }
            }
        }

        // Yogunluk dalgasi: zor parcadan sonra zor parca gelmez; soluklanma (tier 0) olasiligi belirgin artar.
        // Gecilebilirlik ve "bos yedege dusmeme" ustteki 1000 tohum testinde.
        [Test]
        public void Sequencer_1000Seeds_NoHardAfterHard_AndBreatherAfterHard()
        {
            int afterHard = 0, t0AfterHard = 0, t0 = 0, total = 0;
            foreach (float v in Speeds)
            {
                for (int seed = 0; seed < 1000; seed++)
                {
                    ChunkSequencer seq = new ChunkSequencer(seed, ChunkLibrary.All);
                    ChunkMeta prev = ChunkLibrary.Entry;
                    for (int i = 0; i < 60; i++)
                    {
                        ChunkMeta next = seq.Next(prev, v, 0.5f + 0.5f * i / 59f);
                        if (prev.Tier == ChunkMeta.MaxTier && prev != ChunkLibrary.Entry)
                        {
                            afterHard++;
                            Assert.That(next.Tier, Is.Not.EqualTo(ChunkMeta.MaxTier), "seed " + seed + " i " + i + ": art arda zor @" + v);
                            if (next.Tier == 0) t0AfterHard++;
                        }
                        if (next.Tier == 0) t0++;
                        total++;
                        prev = next;
                    }
                }
            }
            double pAfter = (double)t0AfterHard / afterHard, pAll = (double)t0 / total;
            TestContext.Out.WriteLine("[RITIM] P(T0 | onceki T2) = " + pAfter.ToString("0.00") + ", P(T0) = " + pAll.ToString("0.00"));
            Assert.That(afterHard, Is.GreaterThan(1000));
            Assert.That(pAfter, Is.GreaterThan(pAll * 1.5), "zor parcadan sonra soluklanma daha olasi olmali");
        }

        // Toplanabilir nesne (yaricap r) engelin hacmine girmemeli: Block hep; Low y < 0.8 + r; High y > 1.2 - r.
        private static void AssertClear(ChunkMeta c, int lane, float z, float y, float r)
        {
            foreach (ChunkObstacle o in c.Obstacles)
            {
                if (o.Lane != lane || z + r <= o.ZStart || z - r >= o.ZEnd) continue;
                bool hit = o.Kind == ObstacleKind.Block
                    || (o.Kind == ObstacleKind.Low && y - r < 0.8f)
                    || (o.Kind == ObstacleKind.High && y + r > 1.2f);
                Assert.That(hit, Is.False, c.Id + ": serit " + lane + " z " + z + " y " + y + " engel " + o.Kind + "@" + o.ZStart);
            }
        }
    }
}
