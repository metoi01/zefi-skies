using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Uzun barikat (Block + ObstacleFlags.Tall): bayrak yalniz Block'ta ve ayna/kaydirma varyantlarinda korunur; her
    /// barikat sirasinda en az bir serit acik; bolge 1'de ve ogreticilerde yok; composer kaliplari yeni dunya katmaninda
    /// (WagonsEnabled) uretir ve bayragi parcaya tasir.
    /// </summary>
    public class TallBarrierTests
    {
        private static readonly string[] BarrierIds = { "BR_Wall2", "BR_WallHop", "BR_WallDuck", "BR_WallSwitch" };

        private static bool HasTall(Phrase p)
        {
            foreach (PhraseItem it in p.Items)
                if ((it.Flags & ObstacleFlags.Tall) != 0) return true;
            return false;
        }

        private static int TallCount(Phrase p)
        {
            int n = 0;
            foreach (PhraseItem it in p.Items)
                if ((it.Flags & ObstacleFlags.Tall) != 0) n++;
            return n;
        }

        private static Phrase Find(string id)
        {
            foreach (Phrase p in PatternLibrary.All) if (p.Id == id) return p;
            Assert.Fail("kalip yok: " + id);
            return null;
        }

        // Kirilma (MUTASYON): Phrase.Mirror ya da TryShift Flags'i dusururse varyantta Tall sayisi azalir.
        [Test]
        public void Variants_PreserveTallFlag_OnlyOnBlocks()
        {
            int variants = 0, mirrored = 0;
            foreach (string id in BarrierIds)
            {
                Phrase p = Find(id);
                int expected = TallCount(p);
                Assert.GreaterOrEqual(expected, 2, id);
                IReadOnlyList<Phrase> vars = PatternLibrary.Variants(p);
                if (vars.Count > 1) mirrored++; // BR_WallHop simetrik: tek varyant
                foreach (Phrase v in vars)
                {
                    variants++;
                    Assert.AreEqual(expected, TallCount(v), v.Id + ": Tall bayragi varyantta korunmali");
                }
            }
            Assert.GreaterOrEqual(mirrored, 3, "ayna/kaydirma varyantli barikat kaliplari");
            Assert.Greater(variants, BarrierIds.Length);
        }

        [Test]
        public void TallFlag_OnlyOnBlock_InWholeLibrary_AndConstructorRejectsOthers()
        {
            foreach (Phrase p in PatternLibrary.All)
                foreach (Phrase v in PatternLibrary.Variants(p))
                    foreach (PhraseItem it in v.Items)
                        if ((it.Flags & ObstacleFlags.Tall) != 0)
                            Assert.AreEqual(ObstacleKind.Block, it.Kind, v.Id);

            Assert.IsTrue(ObstacleFlags.IsTallBlock(ObstacleKind.Block, ObstacleFlags.Tall));
            Assert.IsFalse(ObstacleFlags.IsTallBlock(ObstacleKind.Block, 0));
            Assert.IsFalse(ObstacleFlags.IsTallBlock(ObstacleKind.Low, ObstacleFlags.Tall));
            Assert.Throws<ArgumentException>(() =>
                new ChunkObstacle(0, 0f, 1f, ObstacleKind.Low, 0, ObstacleKind.Low, 0f, ObstacleFlags.Tall));
            Assert.DoesNotThrow(() =>
                new ChunkObstacle(0, 0f, 1.6f, ObstacleKind.Block, 0, ObstacleKind.Block, 0f, ObstacleFlags.Tall));
        }

        // Bir barikat sirasinda (z araligi ortusen engeller) Block/MovingBlock ile kapali serit en cok 2.
        // Kirilma (MUTASYON): bir kaliba ucuncu seride BT eklenirse (tum seritler kapali) kirmizi.
        [Test]
        public void EveryTallRow_LeavesAtLeastOneLaneOpen()
        {
            int rows = 0;
            foreach (Phrase p in PatternLibrary.All)
            {
                if (!HasTall(p)) continue;
                foreach (Phrase v in PatternLibrary.Variants(p))
                {
                    foreach (PhraseItem t in v.Items)
                    {
                        if ((t.Flags & ObstacleFlags.Tall) == 0) continue;
                        rows++;
                        bool[] closed = new bool[PassabilityTuning.LaneCount];
                        foreach (PhraseItem o in v.Items)
                        {
                            if (o.Kind != ObstacleKind.Block && o.Kind != ObstacleKind.MovingBlock) continue;
                            if (o.ZEnd <= t.Z || o.Z >= t.ZEnd) continue;
                            closed[o.Lane] = true;
                            closed[o.ToLane] = true;
                        }
                        int n = 0;
                        foreach (bool c in closed) if (c) n++;
                        Assert.LessOrEqual(n, 2, v.Id + " @" + t.Z + ": en az bir serit acik olmali");
                    }
                }
            }
            Assert.Greater(rows, 0);
        }

        [Test]
        public void BarrierPatterns_ZoneTierAndBiomeRules()
        {
            int found = 0;
            foreach (Phrase p in PatternLibrary.All)
            {
                if (!HasTall(p)) continue;
                found++;
                Assert.GreaterOrEqual(p.MinZone, 2, p.Id + ": bolge 1'de olmamali");
                Assert.IsFalse(p.Tutorial, p.Id);
                Assert.IsFalse(p.InBiome(0), p.Id + ": acilis (Sabah) biyomunda yok");
                Assert.AreNotSame(PatternLibrary.DropTutorial, p);
                Assert.AreNotSame(PatternLibrary.WagonTutorial, p);
            }
            Assert.AreEqual(BarrierIds.Length, found);
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
                foreach (Phrase t in PatternLibrary.Tutorials(b))
                    Assert.IsFalse(HasTall(t), t.Id);

            Assert.AreEqual(1, Find("BR_Wall2").Tier);
            Assert.AreEqual(2, Find("BR_WallHop").MinZone);
            Assert.AreEqual(3, Find("BR_WallDuck").MinZone);
            Assert.AreEqual(3, Find("BR_WallSwitch").MinZone);
            Assert.IsTrue(Find("BR_WallSwitch").SetPiece);
        }

        // Composer: yeni dunya katmaninda her barikat kalibi uretilir, bayrak parcaya tasinir, bolge 1'de hic yok;
        // her barikatli parca tum kanit hizlarinda gecilebilir (IsPassableAfter: composer garantisi, burada yeniden).
        [Test]
        public void Composer_EmitsEveryBarrierPattern_NeverInZoneOne_FlagReachesChunk()
        {
            Dictionary<string, int> seen = new Dictionary<string, int>();
            foreach (string id in BarrierIds) seen[id] = 0;
            int tallChunks = 0, chunks = 0;
            float[] speeds = { 12f, 16f, 20f, 24f };
            for (int seed = 0; seed < 60; seed++)
            {
                for (int zone = 1; zone <= 6; zone++)
                {
                    float v = speeds[(seed + zone) % speeds.Length];
                    float difficulty = Math.Min(1f, 0.3f + 0.15f * zone);
                    PatternComposer composer = new PatternComposer(seed * 31 + zone, true, (zone - 1) * ZoneRules.ZoneMeters);
                    composer.WagonsEnabled = true;
                    List<ChunkMeta> history = new List<ChunkMeta>();
                    for (int i = 0; i < 30; i++)
                    {
                        ChunkMeta c = composer.Next(v, difficulty, zone, i);
                        chunks++;
                        bool tall = false;
                        foreach (ChunkObstacle o in c.Obstacles)
                            if (o.HasFlag(ObstacleFlags.Tall))
                            {
                                tall = true;
                                Assert.AreEqual(ObstacleKind.Block, o.Kind, c.PatternId);
                            }
                        if (tall)
                        {
                            tallChunks++;
                            Assert.Greater(zone, 1, "bolge 1'de barikat: " + c.PatternId);
                            foreach (string id in BarrierIds)
                                if (c.PatternId != null && c.PatternId.Contains(id)) seen[id]++;
                            foreach (float s in PatternComposer.ProofSpeeds(v))
                                Assert.IsTrue(PassabilityRules.IsPassableAfter(history, c, s), c.PatternId + " @" + s);
                        }
                        history.Add(c);
                        if (history.Count > PatternComposer.HistoryDepth) history.RemoveAt(0);
                    }
                }
            }
            UnityEngine.Debug.Log(string.Format("[TALL] parca {0}, barikatli {1} (%{2:F1}); {3}", chunks, tallChunks,
                100.0 * tallChunks / chunks, string.Join(", ", new List<string>(seen.Keys).ConvertAll(k => k + "=" + seen[k]).ToArray())));
            foreach (string id in BarrierIds) Assert.Greater(seen[id], 0, id + " composer'da hic cikmadi");
        }

        [Test]
        public void Composer_WagonsDisabled_NeverEmitsBarrier()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                PatternComposer composer = new PatternComposer(seed, true, ZoneRules.ZoneMeters);
                for (int i = 0; i < 40; i++)
                    foreach (ChunkObstacle o in composer.Next(16f, 0.8f, 3, i).Obstacles)
                        Assert.IsFalse(o.HasFlag(ObstacleFlags.Tall));
            }
        }

        // ---------------------------------------------------------------- CoinReachability: uzun barikatin tepesi

        private static ChunkObstacle TallOrBlock(int lane, float z, bool tall)
        {
            return new ChunkObstacle(lane, z, z + ChunkLibrary.BlockDepth, ObstacleKind.Block, lane, ObstacleKind.Block, 0f,
                tall ? ObstacleFlags.Tall : (byte)0);
        }

        // Kirilma: CoinReachability.InsideObstacle Block tepesini sabit BlockHeight (2,5) alirsa 3,0 m'deki coin "disarida" sayilir.
        [Test]
        public void Reachability_CoinInsideTallBarrierVolume_IsInside()
        {
            var tall = new ChunkMeta("TallProbe", PassabilityTuning.DefaultChunkLength, new[] { TallOrBlock(1, 8f, true) }, 1);
            var block = new ChunkMeta("BlockProbe", PassabilityTuning.DefaultChunkLength, new[] { TallOrBlock(1, 8f, false) }, 1);
            var coin = new CoinReachability.Target(0f, 3.0f, 8.8f);
            string what;
            Assert.IsTrue(CoinReachability.InsideObstacle(new CoinReachability.Course(new[] { tall }, 12f), coin, out what),
                "3,0 m'deki coin uzun barikatin icinde");
            Assert.IsFalse(CoinReachability.InsideObstacle(new CoinReachability.Course(new[] { block }, 12f), coin, out what),
                "kontrol: normal Block'un (2,5) ustunde");
        }

        // Rampa firlatmasi (ayak tepesi ~3,0 m) ucusun ortasinda uc seritte de engel: ayak 2,5'in ustundeyken normal Block'lar
        // asilir (kontrol: gecilir), uzun barikatlar (3,8) asilamaz (gecilemez). Rampa tam genislik, kacinilamaz.
        // Kirilma: CoinReachability yorunge carpismasi (Extent) Block tepesini sabit 2,5 alirsa uzun barikatli parca da gecilir.
        // Not: guverteden (ayak 2,5) ziplama tepesi 4,33 m; barikati gercekten de asar (ayak 3,8'in ustunde ~0,66 sn), o
        // yuzden ayirt edici senaryo rampa.
        [Test]
        public void Reachability_RampFlight_ClearsBlocks_ButNotTallBarriers()
        {
            Assert.IsTrue(RampCourseSurvivable(false), "kontrol: rampa ucusu normal Block'lari asar");
            Assert.IsFalse(RampCourseSurvivable(true), "rampa ucusu uzun barikati asamaz");
        }

        private static bool RampCourseSurvivable(bool tall)
        {
            const float rampZ = 4f, wall = rampZ + PassabilityTuning.RampDepth + 8f;
            var obs = new List<ChunkObstacle>
            {
                new ChunkObstacle(1, rampZ, rampZ + PassabilityTuning.RampDepth, ObstacleKind.Ramp, 1, ObstacleKind.Ramp, 0f, ObstacleFlags.AirLaunch)
            };
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++) obs.Add(TallOrBlock(lane, wall, tall));
            var chunk = new ChunkMeta("RampProbe", PassabilityTuning.SetPieceLengthShort, obs, 1);
            var course = new CoinReachability.Course(new[] { chunk }, 12f);
            return CoinReachability.CanCollect(course, 1, 0f, wall + 6f, new List<CoinReachability.Target>(), 0, 0);
        }
    }
}
