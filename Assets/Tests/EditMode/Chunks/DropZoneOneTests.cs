using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Tasarim ayari 2026-11-30 (engeller ucaktan dusmeli): Drop bolge 1'den. Ilk 250 m Drop yok; kosunun ilk Drop'u
    /// ogretici kaliptir (tier 0, tek serit, coin izi guvenli seritte); bolge 1'de en cok 4, bolge 2+'da 3 parcada bir.
    /// Olcum: 400 tohum, 12 -> 27 m/sn rampa (210 sn), bolge 1-6.
    /// Kirilma (MUTASYON): DropMinZone 3'e geri alinirsa bolge 1'de Drop cikmaz -> kirmizi.
    /// </summary>
    public class DropZoneOneTests
    {
        private const int Seeds = 400;
        private const int Zones = 6;

        private static int DropCount(ChunkMeta m)
        {
            int n = 0;
            for (int i = 0; i < m.Obstacles.Count; i++) if (m.Obstacles[i].Kind == ObstacleKind.Drop) n++;
            return n;
        }

        [Test]
        public void Ramp400Seeds_FirstDropIsTutorialAfter250m_ZoneOneAndLaterZonesHaveDrops_GapsHold()
        {
            DifficultyCurve curve = new DifficultyCurve(PassabilityTuning.BaseRunSpeed, PassabilityTuning.MaxRunSpeed, 210f);
            float firstMin = float.MaxValue, firstMax = 0f;
            double firstSum = 0.0;
            int[] dropsPerZone = new int[Zones + 1];
            int[] seedsWithDrop = new int[Zones + 1];
            int[] maxPerZone = new int[Zones + 1];
            double gapSumZ1 = 0.0, gapSumLater = 0.0;
            int gapNZ1 = 0, gapNLater = 0;
            for (int seed = 0; seed < Seeds; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                float t = 0f;
                int index = 0, lastDropIndex = -1000, zone = 0, chunkInZone = 0;
                bool first = true;
                int[] perZone = new int[Zones + 1];
                while (c.Meters < Zones * ZoneRules.ZoneMeters)
                {
                    int z = ZoneRules.ZoneAt(c.Meters);
                    if (z != zone) { zone = z; chunkInZone = 0; }
                    float m0 = c.Meters;
                    float v = curve.Speed(t);
                    ChunkMeta m = c.Next(v, curve.Difficulty01(t));
                    t += m.Length / v;
                    int drops = DropCount(m);
                    if (drops > 0)
                    {
                        float dropMeters = float.MaxValue;
                        foreach (ChunkObstacle o in m.Obstacles)
                            if (o.Kind == ObstacleKind.Drop) dropMeters = System.Math.Min(dropMeters, m0 + o.ZStart);
                        Assert.GreaterOrEqual(m0, ZoneRules.NoDropBeforeMeters, "ilk 250 m'de Drop, seed " + seed);
                        Assert.GreaterOrEqual(chunkInZone, ZoneRules.DropZoneStartFreeChunks, "bolge basinda Drop, seed " + seed);
                        if (lastDropIndex >= 0)
                            Assert.GreaterOrEqual(index - lastDropIndex, ZoneRules.DropMinGap(zone), "Drop araligi bolge " + zone + " seed " + seed);
                        if (first)
                        {
                            first = false;
                            Assert.AreEqual(1, zone, "ilk Drop bolge 1'de, seed " + seed);
                            Assert.IsTrue(m.PatternId.StartsWith(PatternLibrary.DropTutorial.Id, System.StringComparison.Ordinal),
                                "ilk Drop ogretici kalip olmali: " + m.PatternId + " seed " + seed);
                            Assert.AreEqual(0, m.Tier, "ogretici tier 0");
                            Assert.AreEqual(1, drops, "ogretici tek Drop");
                            Assert.AreEqual(1, m.Obstacles.Count, "ogretici tek serit (baska engel yok)");
                            firstSum += dropMeters;
                            firstMin = System.Math.Min(firstMin, dropMeters);
                            firstMax = System.Math.Max(firstMax, dropMeters);
                            AssertCoinTrailAvoidsDropLane(m, v, seed);
                        }
                        else if (lastDropIndex >= 0)
                        {
                            if (zone == 1) { gapSumZ1 += index - lastDropIndex; gapNZ1++; }
                            else { gapSumLater += index - lastDropIndex; gapNLater++; }
                        }
                        lastDropIndex = index;
                        if (zone <= Zones) { perZone[zone] += drops; dropsPerZone[zone] += drops; }
                    }
                    index++;
                    chunkInZone++;
                }
                Assert.IsFalse(first, "tohum " + seed + ": hic Drop yok");
                for (int zz = 1; zz <= Zones; zz++)
                {
                    if (perZone[zz] > 0) seedsWithDrop[zz]++;
                    if (perZone[zz] > maxPerZone[zz]) maxPerZone[zz] = perZone[zz];
                }
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendFormat("[DROP-B1] 400 tohum, rampa 12->24: ilk Drop {0:0.0} m ort (en az {1:0.0}, en cok {2:0.0}); ", firstSum / Seeds, firstMin, firstMax);
            sb.AppendFormat("ardisik Drop araligi bolge 1 ort {0:0.00} parca, bolge 2+ ort {1:0.00} parca\n", gapNZ1 > 0 ? gapSumZ1 / gapNZ1 : 0, gapNLater > 0 ? gapSumLater / gapNLater : 0);
            for (int zz = 1; zz <= Zones; zz++)
                sb.AppendFormat("  bolge {0}: Drop/tohum ort {1:0.00}, en cok {2}, Drop'lu tohum {3}/{4}\n", zz, (double)dropsPerZone[zz] / Seeds, maxPerZone[zz], seedsWithDrop[zz], Seeds);
            TestContext.Out.WriteLine(sb.ToString());

            Assert.GreaterOrEqual(firstMin, ZoneRules.NoDropBeforeMeters);
            Assert.LessOrEqual(firstMax, ZoneRules.NoDropBeforeMeters + 3f * PassabilityTuning.DefaultChunkLength, "ogretici Drop 250 m'den hemen sonra gelir");
            Assert.AreEqual(Seeds, seedsWithDrop[1], "her tohumda bolge 1'de Drop (ucak birakir)");
            // Bolge 2+ Drop'u kalip agirligiyla secilir (zorunlu degil): tohumlarin >= %95'inde bolge 5 ve dongude Drop var.
            Assert.GreaterOrEqual(seedsWithDrop[5], Seeds * 95 / 100, "bolge 5'te Drop'lu tohum");
            Assert.GreaterOrEqual(seedsWithDrop[6], Seeds * 95 / 100, "dongude (bolge 6) Drop'lu tohum");
        }

        // Ogretici Drop'un coin izi Drop'un seridinden gecmez (coin = guvenli yol ipucu), uc serit varyantinda da.
        private static void AssertCoinTrailAvoidsDropLane(ChunkMeta m, float v, int seed)
        {
            ChunkObstacle drop = m.Obstacles[0];
            List<CoinSpot> coins = CoinPath.Build(m, drop.Lane, v, seed);
            Assert.Greater(coins.Count, 0, "ogretici Drop'ta coin izi var");
            bool besideDrop = false;
            foreach (CoinSpot s in coins)
            {
                bool inSpan = s.Z >= drop.ZStart - 0.5f && s.Z <= drop.ZEnd + 0.5f;
                if (!inSpan) continue;
                Assert.AreNotEqual(drop.Lane, s.Lane, "coin Drop seridinde (z " + s.Z + ")");
                besideDrop = true;
            }
            Assert.IsTrue(besideDrop, "coin izi Drop'un yaninda guvenli seritte gecer");
        }

        // Ogretici kalip yapisi ve bolge basi ogreticilerinden ayri olmasi (bolge basinda Drop yok).
        [Test]
        public void DropTutorial_Structure_NotAZoneStartTutorial()
        {
            Phrase tut = PatternLibrary.DropTutorial;
            Assert.IsNotNull(tut);
            Assert.AreEqual(0, tut.Tier);
            Assert.AreEqual(1, tut.MinZone);
            Assert.IsTrue(tut.Tutorial);
            Assert.AreEqual(1, tut.Items.Count);
            Assert.AreEqual(ObstacleKind.Drop, tut.Items[0].Kind);
            Assert.AreEqual(CoinRecipe.Trail, tut.Coins);
            CollectionAssert.Contains(PatternLibrary.All, tut);
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
                CollectionAssert.DoesNotContain(PatternLibrary.Tutorials(b), tut, "bolge basi ogreticisi degil (biyom " + b + ")");
            int b1Drops = 0, b2Drops = 0;
            foreach (Phrase p in PatternLibrary.All)
            {
                if (p.Tutorial) continue;
                bool hasDrop = false;
                foreach (PhraseItem it in p.Items) if (it.Kind == ObstacleKind.Drop) hasDrop = true;
                if (!hasDrop) continue;
                if (p.InBiome(0)) b1Drops++;
                if (p.InBiome(1)) b2Drops++;
            }
            Assert.GreaterOrEqual(b1Drops, 1, "Sabah biyomunda Drop kalibi");
            Assert.GreaterOrEqual(b2Drops, 1, "Nane biyomunda Drop kalibi");
        }
    }
}
