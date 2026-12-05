using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Hizli kosu ve kisa ziplamada coin duzeni (tek parca, elle kurulan engeller):
    ///  - Survive iki serit kaydiginda yeni seritteki ilk coin oyuncunun varabilecegi yerden once konmaz.
    ///  - Ziplama yayinin uclari yan seritteki engelin yaninda bedava coin olmaz.
    ///  - Ritimde duz grup ardisik gelmez; dort hucrelik rehber duz cizgi degil 2 + bosluk + 1.
    /// </summary>
    public class CoinTempoTests
    {
        private static float LaneX(int lane) { return (lane - 1) * PassabilityTuning.LaneSpacing; }

        private static bool InLane(ChunkObstacle o, int lane)
        {
            return o.Kind == ObstacleKind.Ramp || o.Lane == lane || (o.Kind == ObstacleKind.MovingBlock && o.ToLane == lane);
        }

        // Sol ve orta seritte kademeli Block: sol giristen sag seride iki serit kaymak gerekir (C08_Stagger bicimi).
        [Test]
        public void Survive_TwoLaneShiftAtTopSpeed_EveryCoinReachable()
        {
            ChunkMeta m = new ChunkMeta("stagger", 19f, new[]
            {
                new ChunkObstacle(0, 5f, 6.6f, ObstacleKind.Block),
                new ChunkObstacle(1, 8f, 9.6f, ObstacleKind.Block),
            }, 1);
            CoinReachabilityTests.Report r = new CoinReachabilityTests.Report();
            foreach (float v in new[] { 26f, PassabilityTuning.MaxRunSpeed })
                for (int seed = 0; seed < 8; seed++)
                {
                    List<CoinSpot> coins = CoinPath.Build(m, 0, v, seed, 3);
                    CoinReachabilityTests.Check(new[] { m }, new[] { coins }, new[] { 0 }, new[] { v }, true, r);
                }
            Assert.AreEqual(0, r.Defects, r.Summary("stagger"));
        }

        // Low'un yayi uzun (v T_air): uclari Low'dan uzakta, yan seritteki Block'larin yaninda ayakta kosana bedava kalirdi
        // (C12_Zig bicimi). Bedava: seridinde [z - 8, z + 3] engelsiz, baska seritte z +- 3 icinde engel (CoinChoreographyTests).
        [Test]
        public void JumpArc_EndsBesideOtherLaneObstacle_AreNotFree()
        {
            ChunkMeta m = new ChunkMeta("zig", 19f, new[]
            {
                new ChunkObstacle(2, 5.5f, 7.1f, ObstacleKind.Block),
                new ChunkObstacle(0, 9f, 9.7f, ObstacleKind.Low),
                new ChunkObstacle(1, 9f, 10.6f, ObstacleKind.Block),
            }, 1);
            int arcs = 0;
            foreach (float v in new[] { 18f, 21.4f })
                for (int seed = 0; seed < 8; seed++)
                {
                    foreach (CoinSpot c in CoinPath.Build(m, 0, v, seed, 2))
                    {
                        if (c.Lane == 0 && c.Z >= 9f && c.Z <= 9.7f && c.Y > 1.5f) arcs++;
                        int lane = -1;
                        for (int l = 0; l < 3; l++) if (Math.Abs(c.X - LaneX(l)) < 1f) lane = l;
                        if (lane < 0 || c.Y > 2.5f) continue;
                        bool clear = true, beside = false;
                        foreach (ChunkObstacle o in m.Obstacles)
                        {
                            if (o.ZEnd < c.Z - 8f || o.ZStart > c.Z + 3f) continue;
                            if (InLane(o, lane)) clear = false;
                            else if (o.ZEnd >= c.Z - 3f) beside = true;
                        }
                        Assert.IsFalse(clear && beside, "bedava coin: serit " + lane + " z " + c.Z + " y " + c.Y + " @" + v + " tohum " + seed);
                    }
                }
            Assert.Greater(arcs, 0, "Low ustunde yay coin'i yok");
        }

        // Engelsiz uzun parca: yalniz ritim gruplari. Yerde 3'luk duz grup ardi ardina gelmez.
        [Test]
        public void Rhythm_NoTwoStraightGroupsInARow()
        {
            ChunkMeta m = new ChunkMeta("open", 57f, new ChunkObstacle[0], 1);
            int straight = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                List<CoinSpot> coins = CoinPath.Build(m, 1, 18f, seed, 3);
                bool lastStraight = false;
                int i = 0;
                while (i < coins.Count)
                {
                    int j = i;
                    while (j + 1 < coins.Count && coins[j + 1].Z - coins[j].Z <= CoinReachability.GroupGapMeters + 1e-3f) j++;
                    bool line = j - i + 1 == CoinPath.GroupMinCoins;
                    for (int k = i; line && k < j; k++)
                        line = coins[k].Lane == coins[k + 1].Lane && coins[k].Shift == 0f && coins[k + 1].Shift == 0f
                               && Math.Abs(coins[k + 1].Z - coins[k].Z - CoinPath.SpacingMeters) < 0.01f;
                    if (line) straight++;
                    Assert.IsFalse(line && lastStraight, "ardisik duz grup: tohum " + seed + " z " + coins[i].Z);
                    lastStraight = line;
                    i = j + 1;
                }
            }
            Assert.Greater(straight, 0, "duz grup hic yok");
        }

        // Orta giristen sag seride baglanti egrisi gec biter: satir rehberine 4 hucre kalir (T1_Stagger bicimi); duz cizgi
        // degil 2 + bosluk + 1.
        [Test]
        public void ShortGuide_FourCells_IsTwoGapOne()
        {
            ChunkMeta m = new ChunkMeta("stagger", 19f, new[]
            {
                new ChunkObstacle(0, 6f, 7.6f, ObstacleKind.Block),
                new ChunkObstacle(1, 11.5f, 13.1f, ObstacleKind.Block),
            }, 1);
            int guides = 0;
            foreach (float v in new[] { 26f, PassabilityTuning.MaxRunSpeed })
                for (int seed = 0; seed < 8; seed++)
                {
                    List<CoinSpot> coins = CoinPath.Build(m, 1, v, seed, 3);
                    if (coins.Count > 0) guides++;
                    string zs = "";
                    foreach (CoinSpot c in coins) zs += c.Lane + "@" + c.Z + " ";
                    int run = 1;
                    for (int i = 1; i < coins.Count; i++)
                    {
                        bool level = coins[i].Lane == coins[i - 1].Lane && coins[i].Shift == 0f && coins[i - 1].Shift == 0f
                                     && Math.Abs(coins[i].Z - coins[i - 1].Z - CoinPath.SpacingMeters) < 0.01f;
                        run = level ? run + 1 : 1;
                        Assert.Less(run, 3, "duz rehber cizgisi @" + v + " tohum " + seed + ": " + zs);
                    }
                }
            Assert.Greater(guides, 0, "rehber coin'i yok");
        }
    }
}
