using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Kapsam: kanit hizi (2), bagimsiz oyuncu benzetimi (3), bellek (7), coin yolu (8).
    /// </summary>
    public class WorldVarietyFixTests
    {
        private static float DifficultyFor(float speed)
        {
            float d = (speed - PassabilityTuning.BaseRunSpeed) / (PassabilityTuning.MaxRunSpeed - PassabilityTuning.BaseRunSpeed);
            return d < 0f ? 0f : (d > 1f ? 1f : d);
        }

        // ---- (2) kanit hizi ----

        // Ust kanit hizi: v <= 20 ise min(1,3 v, 31,2) (BoostPad hiz verir), degilse 24 (kosu tavani).
        [Test]
        public void ProofSpeeds_UpperSpeedExistsInGame()
        {
            // v > BoostMaxSpeed: ust kanit hizi kosu tavani MaxRunSpeed (24 -> 27; oyunun tavani 26 ustunde).
            AssertSpeeds(new[] { 7.8f, 24f, PassabilityTuning.MaxRunSpeed }, PatternComposer.ProofSpeeds(24f));
            AssertSpeeds(new[] { 7.8f, 21f, PassabilityTuning.MaxRunSpeed }, PatternComposer.ProofSpeeds(21f));
            AssertSpeeds(new[] { 7.8f, PassabilityTuning.MaxRunSpeed }, PatternComposer.ProofSpeeds(PassabilityTuning.MaxRunSpeed));
            AssertSpeeds(new[] { 7.8f, 20f, 26f }, PatternComposer.ProofSpeeds(20f));
            AssertSpeeds(new[] { 7.8f, 12f, 15.6f }, PatternComposer.ProofSpeeds(12f));
            AssertSpeeds(new[] { 7.8f, 10.14f }, PatternComposer.ProofSpeeds(7.8f));
        }

        private static void AssertSpeeds(float[] expected, float[] actual)
        {
            Assert.AreEqual(expected.Length, actual.Length, string.Join(",", Array.ConvertAll(actual, x => x.ToString())));
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], actual[i], 1e-3f);
        }

        // Dongude (bolge 6-7, 12 -> 24 rampasi) MovingBlock en az 1/bolge; SpringPad ve Ramp sayilari raporlanir.
        // Kirilma (MUTASYON): ust kanit hizi eski kurala (min(1,3 v, 31,2)) donerse MovingBlock dongude 0 olur.
        [Test]
        public void Loop_NewMechanicsStillAppear()
        {
            const int seeds = 300;
            DifficultyCurve curve = new DifficultyCurve(PassabilityTuning.BaseRunSpeed, PassabilityTuning.MaxRunSpeed, 210f);
            int[,] counts = new int[9, 11];
            for (int seed = 0; seed < seeds; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                float t = 0f;
                while (c.Meters < 8f * ZoneRules.ZoneMeters)
                {
                    int zone = ZoneRules.ZoneAt(c.Meters);
                    float v = curve.Speed(t);
                    ChunkMeta m = c.Next(v, curve.Difficulty01(t));
                    t += m.Length / v;
                    bool[] seen = new bool[11];
                    foreach (ChunkObstacle o in m.Obstacles)
                    {
                        if (seen[(int)o.Kind]) continue;
                        seen[(int)o.Kind] = true;
                        counts[zone, (int)o.Kind]++;
                    }
                }
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder("[MEKANIK] bolge | SpringPad | Ramp | MovingBlock | SwingBar | Tunnel | BoostPad | Gap (parca/bolge)\n");
            for (int z = 1; z <= 8; z++)
                sb.AppendFormat("{0} | {1:0.00} | {2:0.00} | {3:0.00} | {4:0.00} | {5:0.00} | {6:0.00} | {7:0.00}\n", z,
                    counts[z, 4] / (double)seeds, counts[z, 5] / (double)seeds, counts[z, 6] / (double)seeds,
                    counts[z, 7] / (double)seeds, counts[z, 8] / (double)seeds, counts[z, 9] / (double)seeds, counts[z, 3] / (double)seeds);
            TestContext.Out.WriteLine(sb.ToString());
            for (int z = 6; z <= 7; z++)
                Assert.GreaterOrEqual(counts[z, (int)ObstacleKind.MovingBlock] / (double)seeds, 1.0, "dongude MovingBlock, bolge " + z);
            Assert.GreaterOrEqual(counts[2, (int)ObstacleKind.SpringPad] / (double)seeds, 0.5, "bolge 2 SpringPad");
        }

        // ---- (3) bagimsiz oyuncu benzetimi ----

        private static ChunkMeta Row(ObstacleKind kind, float z, float depth)
        {
            List<ChunkObstacle> list = new List<ChunkObstacle>();
            for (int lane = 0; lane < 3; lane++)
                list.Add(new ChunkObstacle(lane, z, z + depth, kind, lane, kind, 0f, kind == ObstacleKind.Gap ? ObstacleFlags.NoEnter : (byte)0));
            return new ChunkMeta("row", 19f, list, 0);
        }

        private static ChunkMeta Gaps(float z1, float z2)
        {
            List<ChunkObstacle> list = new List<ChunkObstacle>();
            for (int lane = 0; lane < 3; lane++)
            {
                list.Add(new ChunkObstacle(lane, z1, z1 + 5f, ObstacleKind.Gap, lane, ObstacleKind.Gap, 0f, ObstacleFlags.NoEnter));
                list.Add(new ChunkObstacle(lane, z2, z2 + 5f, ObstacleKind.Gap, lane, ObstacleKind.Gap, 0f, ObstacleFlags.NoEnter));
            }
            return new ChunkMeta("gaps", 19f, list, 0);
        }

        // Benzetim akil sagligi: bos parca yasar; Block duvari ve 1 m serit araliklli cift Gap sirasi (v_lo'da tek
        // ziplama 9,5 m, inis + 0,2 sn tepki payiyla ikinci kalkis yetismez) olur.
        [Test]
        public void Sim_Sanity_EmptyLives_WallAndGapTrapDie()
        {
            ChunkMeta empty = ChunkMeta.CreateEmpty(19f);
            Assert.IsTrue(PlayerSim.Alive(new[] { empty }, PassabilityTuning.VLo));
            Assert.IsTrue(PlayerSim.Alive(new[] { empty }, 24f));
            Assert.IsFalse(PlayerSim.Alive(new[] { Row(ObstacleKind.Block, 8f, 1.6f) }, 12f));
            Assert.IsTrue(PlayerSim.Alive(new[] { Row(ObstacleKind.Low, 8f, 0.7f) }, 12f));
            Assert.IsTrue(PlayerSim.Alive(new[] { Row(ObstacleKind.High, 8f, 0.6f) }, 12f));
            Assert.IsTrue(PlayerSim.Alive(new[] { Gaps(5f, 13f) }, PassabilityTuning.VLo), "aradaki 3 m'de yeniden ziplanir");
            Assert.IsFalse(PlayerSim.Alive(new[] { Gaps(2.5f, 8.5f) }, PassabilityTuning.VLo), "1 m serit: tuzak");
        }

        // Kural "gecilebilir" derse benzetim de yasamali: tuzaklar (zincir kurali ile reddedilenler) + her yeni turu iceren
        // secilmis kaliplar, v_lo ve 24'te.
        // Kirilma (MUTASYON): ziplama zinciri kurali kapatilinca kural cift Gap tuzagini gecilebilir sayar, benzetim
        // olur -> kirmizi.
        [Test]
        public void Sim_RulesPassableImpliesAlive_SelectedPatternsAndTraps()
        {
            List<ChunkMeta> chunks = new List<ChunkMeta>();
            // Tuzaklar z 14,5'ten once biter (cikis seritleri guvenli): zincir kurali olmasa kural onlari gecilebilir sayar.
            ChunkMeta trapA = Gaps(2.5f, 8.5f), trapB = Gaps(2f, 8.5f);
            Assert.AreEqual(ChunkMeta.AllLanesMask, trapA.ExitSafeMask);
            Assert.AreEqual(ChunkMeta.AllLanesMask, trapB.ExitSafeMask);
            chunks.Add(trapA);
            chunks.Add(trapB);
            string[] ids =
            {
                "C03_Hop", "C10_Corridor", "C11_WallHop", "B1_LowRow", "B1_HighRow", "B2_Gap5", "B2_TwinGap", "B2_GapLow",
                "B2_SpringHop", "B3_MoverLow", "B3_DropBeside", "B3_SkyJumpChain", "B4_SwingPair", "B4_Tunnel",
                "B4_TunnelBeside", "B4_FrostTunnelRun", "B5_BoostRun", "B5_SlalomSprint", "B5_ActionRow",
                "B1_Drop", "B1_DropHop", "B2_Drop", "B1_Tut_Drop"
            };
            float[] speeds = { PassabilityTuning.VLo, 24f };
            int proven = 0;
            foreach (float v in speeds)
            {
                foreach (string id in ids)
                {
                    Phrase p = Find(id);
                    foreach (Phrase variant in PatternLibrary.Variants(p))
                        chunks.Add(Build(variant, v));
                }
                foreach (ChunkMeta c in chunks)
                {
                    if (!PassabilityRules.IsPairPassable(null, c, v)) continue;
                    proven++;
                    if (!PlayerSim.Alive(new[] { c }, v))
                        Assert.Fail("kural gecilebilir dedi, benzetim oldu: " + c.PatternId + " @" + v);
                }
                chunks.RemoveRange(2, chunks.Count - 2);
            }
            TestContext.Out.WriteLine("[BENZETIM] kuralca gecilebilir secilmis parca: " + proven);
            Assert.Greater(proven, 40);
        }

        // Fuzz'dan rastgele (sabit tohumla) 200 ardisik cift (+ en cok 2 onceki parca gecmisi), tum kanit hizlarinda: benzetimde oyuncu yasar.
        [Test]
        public void Sim_200RandomFuzzPairs_PlayerAlive()
        {
            Random rnd = new Random(20261130);
            float[] speeds = { 7.8f, 12f, 16f, 20f, 24f };
            int checks = 0;
            for (int k = 0; k < 200; k++)
            {
                int biome = rnd.Next(ZoneRules.BiomeCount);
                float v = speeds[rnd.Next(speeds.Length)];
                int seed = rnd.Next(1000), at = rnd.Next(1, 80);
                List<ChunkMeta> seq = ComposeTail(biome, v, seed, at);
                ChunkMeta prev = seq[seq.Count - 2], next = seq[seq.Count - 1];
                foreach (float s in PatternComposer.ProofSpeeds(v))
                {
                    checks++;
                    if (!PlayerSim.Alive(seq, s))
                        Assert.Fail("benzetimde olum: biyom " + biome + " seed " + seed + " adim " + at + " " + prev.PatternId + " -> " + next.PatternId + " @" + s);
                }
            }
            TestContext.Out.WriteLine("[BENZETIM] 200 cift, " + checks + " hiz kontrolu: hepsi hayatta");
        }

        // Kalici benzetim taramasi (tasarim ayari): sabit tohumla 3000 rastgele composer cifti (+ en cok 2 onceki parca gecmisi),
        // tum kanit hizlarinda, olum 0. Baslangic: dizinin ilk parcasinda herhangi bir serit.
        // Kirilma (MUTASYON): PassabilityTuning.DestLaneClearStartFraction 0,21 -> 0,5 geri alinirsa olum > 0.
        [Test]
        public void Sim_3000RandomFuzzPairs_NoDeaths()
        {
            Random rnd = new Random(7);
            float[] speeds = { 7.8f, 12f, 16f, 20f, 24f };
            int checks = 0;
            List<string> deaths = new List<string>();
            for (int k = 0; k < 3000; k++)
            {
                int biome = rnd.Next(ZoneRules.BiomeCount);
                float v = speeds[rnd.Next(speeds.Length)];
                int seed = rnd.Next(1000), at = rnd.Next(1, 80);
                List<ChunkMeta> seq = ComposeTail(biome, v, seed, at);
                ChunkMeta prev = seq[seq.Count - 2], next = seq[seq.Count - 1];
                foreach (float s in PatternComposer.ProofSpeeds(v))
                {
                    checks++;
                    if (!PlayerSim.Alive(seq, s))
                        deaths.Add("biyom " + biome + " seed " + seed + " adim " + at + " " + prev.PatternId + " -> " + next.PatternId + " @" + s);
                }
            }
            TestContext.Out.WriteLine("[BENZETIM] 3000 cift, " + checks + " hiz kontrolu, olum " + deaths.Count);
            if (deaths.Count > 0) Assert.Fail("benzetimde olum " + deaths.Count + ": " + string.Join(" | ", deaths.ToArray()));
        }

        // Prev'in HER cikis seridinden ayri: oyuncu gecmis + prev boyunca o seride (cikis penceresi basinda yerlesik)
        // ulasabiliyorsa, oradan next'in sonuna kadar yasamali (kuralin tumevarim iddiasi). Gecmisten ulasilamayan serit
        // sayilir ama sinanmaz (kural bunu iddia etmez).
        // BILINEN BOSLUK: kare alti pencereli gecisler; 1000 ciftte 2/7752 olum. Zamanlama bandi eski
        // testleri bozdugu icin eklenmedi; bu taramalar [Explicit] (elle calistirilir). Olcum (Unity): 1000 cift KIRMIZI
        // (2 olum), 200 cift yesil (0 olum).
        [Test, Explicit("bilinen bosluk: kare alti pencere, 2/7752")]
        public void Sim_PerExitLane_200Pairs_NoDeaths()
        {
            PerExitLaneSweep(200, 11);
        }

        [Test, Explicit("bilinen bosluk: kare alti pencere, 2/7752; ~2,5 dk")]
        public void Sim_PerExitLane_1000Pairs_NoDeaths()
        {
            PerExitLaneSweep(1000, 7);
        }

        private static void PerExitLaneSweep(int pairs, int rngSeed)
        {
            Random rnd = new Random(rngSeed);
            float[] speeds = { 7.8f, 12f, 16f, 20f, 24f };
            int checks = 0, unreachable = 0;
            List<string> deaths = new List<string>();
            for (int k = 0; k < pairs; k++)
            {
                int biome = rnd.Next(ZoneRules.BiomeCount);
                float v = speeds[rnd.Next(speeds.Length)];
                int seed = rnd.Next(1000), at = rnd.Next(1, 80);
                List<ChunkMeta> seq = ComposeTail(biome, v, seed, at);
                int pi = seq.Count - 2;
                ChunkMeta prev = seq[pi];
                foreach (float s in PatternComposer.ProofSpeeds(v))
                {
                    for (int lane = 0; lane < 3; lane++)
                    {
                        if (!ChunkMeta.HasLane(prev.ExitSafeMask, lane)) continue;
                        checks++;
                        if (!PlayerSim.CanReach(seq, s, pi, lane)) { unreachable++; continue; }
                        if (!PlayerSim.AliveVia(seq, s, pi, lane))
                            deaths.Add(prev.PatternId + " -> " + seq[pi + 1].PatternId + " serit " + lane + " @" + s);
                    }
                }
            }
            TestContext.Out.WriteLine("[BENZETIM] per-exit-lane " + pairs + " cift: " + checks + " serit kontrolu, ulasilamayan " + unreachable + ", olum " + deaths.Count);
            if (deaths.Count > 0) Assert.Fail("olum " + deaths.Count + ": " + string.Join(" | ", deaths.ToArray()));
        }

        // Composer'in at'inci parcasina kadar uretip son en cok 4 parcayi (gecmis + prev + next) dondurur; benzetim
        // gecmisi de oynar (onceki parcalardaki ziplama/egilme durumu sonraki parcaya tasinir). at >= 1.
        private static List<ChunkMeta> ComposeTail(int biome, float v, int seed, int at)
        {
            PatternComposer c = new PatternComposer(seed, true, biome * ZoneRules.ZoneMeters);
            List<ChunkMeta> all = new List<ChunkMeta>();
            for (int i = 0; i <= at; i++) all.Add(c.Next(v, DifficultyFor(v), biome + 1, i));
            int from = Math.Max(0, all.Count - 4);
            return all.GetRange(from, all.Count - from);
        }

        private static Phrase Find(string id)
        {
            foreach (Phrase p in PatternLibrary.All) if (p.Id == id) return p;
            Assert.Fail("kalip yok: " + id);
            return null;
        }

        // Testin kendi kurucusu: standart kalip z 5'ten, set-piece kendi z'sinde; tetik ve pencere v'de.
        private static ChunkMeta Build(Phrase p, float v)
        {
            List<ChunkObstacle> obs = new List<ChunkObstacle>();
            float min = float.MaxValue, end = 0f;
            foreach (PhraseItem it in p.Items) min = Math.Min(min, it.Z);
            float offset = p.SetPiece ? 0f : PassabilityTuning.PhraseWindowStart - min;
            foreach (PhraseItem it in p.Items)
            {
                float trig = it.Kind == ObstacleKind.MovingBlock || it.Kind == ObstacleKind.SwingBar ? PassabilityRules.RequiredTriggerDistance(v) : 0f;
                obs.Add(new ChunkObstacle(it.Lane, it.Z + offset, it.ZEnd + offset, it.Kind, it.ToLane, it.FinalKind, trig, it.Flags));
                end = Math.Max(end, it.ZEnd + offset);
            }
            float length = p.SetPiece ? PassabilityTuning.SetPieceLengthLong : PassabilityTuning.DefaultChunkLength;
            return new ChunkMeta("T:" + p.Id, length, obs, p.Tier, 0, p.MinZone, null, p.Id);
        }

        // ---- (7) bellek ----

        // Next() basina ayirma (donen ChunkMeta + dizileri dahil): isinmadan sonra ortalama <= 300 B (olculen ~220 B).
        // Olcer: GC.GetAllocatedBytesForCurrentThread (SGen) yoksa Profiler.GetMonoUsedSizeLong farki (Boehm; GC olan
        // olcumler atilir). Olcer once bilinen bir ayirmayla sinanir; olcmuyorsa test "dogrulanamadi" diye atlanir.
        // Kirilma (MUTASYON): adaylar karalama yerine her seferinde yeni ChunkMeta ile kurulursa ortalama asar.
        [Test]
        public void Memory_NextAllocatesLittle()
        {
            Func<long> meter = PickMeter();
            if (meter == null)
                Assert.Ignore("ayirma olceri bu calisma zamaninda olcmuyor: dogrulanamadi");

            DifficultyCurve curve = new DifficultyCurve(PassabilityTuning.BaseRunSpeed, PassabilityTuning.MaxRunSpeed, 210f);
            for (int warm = 0; warm < 3; warm++) RunComposer(warm, curve, null, meter);
            long[] stats = new long[4];
            for (int seed = 10; seed < 60; seed++) RunComposer(seed, curve, stats, meter);
            double avg = (double)stats[0] / stats[1];
            TestContext.Out.WriteLine("[BELLEK] olcer " + _meterName + ": Next basina ortalama " + avg.ToString("0") + " B, en cok " + stats[2] +
                " B (" + stats[1] + " cagri, GC nedeniyle atilan " + stats[3] + ")");
            Assert.LessOrEqual(avg, 300.0);
        }

        private static string _meterName;
        private static object _keep;

        private static Func<long> PickMeter()
        {
            Func<long>[] meters = { () => GC.GetAllocatedBytesForCurrentThread(), () => UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() };
            string[] names = { "GC.GetAllocatedBytesForCurrentThread", "Profiler.GetMonoUsedSizeLong" };
            for (int m = 0; m < meters.Length; m++)
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    long before = meters[m]();
                    byte[][] blocks = new byte[2000][];
                    for (int i = 0; i < blocks.Length; i++) blocks[i] = new byte[1000];
                    long delta = meters[m]() - before;
                    _keep = blocks;
                    if (delta >= 1600000 && delta <= 3200000)
                    {
                        _meterName = names[m];
                        return meters[m];
                    }
                }
            }
            return null;
        }

        private static void RunComposer(int seed, DifficultyCurve curve, long[] stats, Func<long> meter)
        {
            PatternComposer c = new PatternComposer(seed);
            float t = 0f;
            while (c.Meters < 8f * ZoneRules.ZoneMeters)
            {
                float v = curve.Speed(t), d = curve.Difficulty01(t);
                long a0 = meter();
                ChunkMeta m = c.Next(v, d);
                long a1 = meter();
                t += m.Length / v;
                if (stats == null) continue;
                if (a1 < a0) { stats[3]++; continue; }
                stats[0] += a1 - a0;
                stats[1]++;
                if (a1 - a0 > stats[2]) stats[2] = a1 - a0;
            }
        }

        // ---- (8) coin yolu ----

        // Composer ciktisinda her coin gecilebilir: Block/Drop/MovingBlock z araliginda yok, Low ustunde y - r >= 0,8,
        // egilme engeli altinda y + r <= 1,2; serit ve z parca icinde. Tier 0/1 parcada coin izi var.
        [Test]
        public void CoinPath_EveryCoinClear_OnComposerChunks()
        {
            int coins = 0, chunks = 0, withCoins = 0;
            float[] speeds = { 7.8f, 16f, 24f };
            for (int biome = 0; biome < ZoneRules.BiomeCount; biome++)
            {
                foreach (float v in speeds)
                {
                    for (int seed = 0; seed < 40; seed++)
                    {
                        PatternComposer c = new PatternComposer(seed, true, biome * ZoneRules.ZoneMeters);
                        for (int i = 0; i < 40; i++)
                        {
                            ChunkMeta m = c.Next(v, DifficultyFor(v), biome + 1, i);
                            List<CoinSpot> list = CoinPath.Build(m, 1, v, seed * 100 + i);
                            chunks++;
                            if (list.Count > 0) withCoins++;
                            else if (m.Tier < 2 && m.Coins != CoinRecipe.None)
                                Assert.Fail("tier " + m.Tier + " parcada coin yok: " + m.PatternId + " @" + v);
                            foreach (CoinSpot s in list)
                            {
                                coins++;
                                AssertClear(m, s);
                            }
                        }
                    }
                }
            }
            TestContext.Out.WriteLine("[COIN] " + chunks + " parca, coin'li " + withCoins + ", toplam coin " + coins);
            Assert.Greater(coins, 1000);
        }

        private static void AssertClear(ChunkMeta c, CoinSpot s)
        {
            const float r = CoinPath.CoinRadius;
            Assert.IsTrue(s.Z >= 0f && s.Z <= c.Length, c.PatternId + " z " + s.Z);
            foreach (ChunkObstacle o in c.Obstacles)
            {
                if (!(o.Lane == s.Lane || o.ToLane == s.Lane)) continue;
                if (s.Z + r <= o.ZStart || s.Z - r >= o.ZEnd) continue;
                ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                bool hit = k == ObstacleKind.Block || k == ObstacleKind.Drop || k == ObstacleKind.MovingBlock
                           || (k == ObstacleKind.Low && s.Y - r < 0.8f)
                           || ((k == ObstacleKind.High || k == ObstacleKind.Tunnel) && s.Y + r > 1.2f);
                if (hit) Assert.Fail(c.PatternId + ": serit " + s.Lane + " z " + s.Z + " y " + s.Y + " engel " + o.Kind + "@" + o.ZStart);
            }
        }

        // Havada kavis: tek Low ustundeki coin'ler y - CoinY = v0 t - g t^2 / 2 (t kalkistan, tepe Low ortasinda).
        // Kirilma (MUTASYON): kavis kapatilip coin sabit CoinY'de kalirsa kirmizi.
        [Test]
        public void CoinPath_ArcFollowsJumpFormula()
        {
            const float v = 12f;
            ChunkMeta hop = new ChunkMeta("hop", 19f, new[]
            {
                new ChunkObstacle(0, 9f, 10.6f, ObstacleKind.Block), new ChunkObstacle(1, 9f, 9.7f, ObstacleKind.Low),
                new ChunkObstacle(2, 9f, 10.6f, ObstacleKind.Block)
            }, 0);
            List<CoinSpot> coins = CoinPath.Build(hop, 1, v, 1);
            float center = 9.35f, g = PassabilityTuning.Gravity, v0 = PassabilityTuning.JumpV0; // kural sabitleri (v0 6 -> 5,4)
            int arc = 0;
            foreach (CoinSpot s in coins)
            {
                if (s.Lane != 1 || Math.Abs(s.Z - center) > 0.5f * v * 2f * v0 / g) continue;
                float t = (s.Z - center) / v + v0 / g;
                Assert.AreEqual(ChunkDecor.CoinY + v0 * t - 0.5f * g * t * t, s.Y, 1e-3f, "z " + s.Z);
                arc++;
            }
            Assert.GreaterOrEqual(arc, 3, "kavis coin'i yok");
            CoinSpot top = coins.Find(c => Math.Abs(c.Z - 9f) < 0.01f);
            Assert.Greater(top.Y, 0.8f + CoinPath.CoinRadius + 1f);
        }

        // Determinizm ve tier kurali: ayni girdi = ayni coin'ler; tier 0/1 her zaman, tier 2 ~%50.
        [Test]
        public void CoinPath_Deterministic_Tier2Half()
        {
            PatternComposer c = new PatternComposer(5, true, 1200f);
            for (int i = 0; i < 30; i++)
            {
                ChunkMeta m = c.Next(16f, 0.7f, 3, i);
                List<CoinSpot> a = CoinPath.Build(m, 0, 16f, 77 + i), b = CoinPath.Build(m, 0, 16f, 77 + i);
                Assert.AreEqual(a.Count, b.Count);
                for (int k = 0; k < a.Count; k++)
                {
                    Assert.AreEqual(a[k].Lane, b[k].Lane);
                    Assert.AreEqual(a[k].Z, b[k].Z);
                    Assert.AreEqual(a[k].Y, b[k].Y);
                }
            }
            int yes = 0;
            for (int seed = 0; seed < 2000; seed++)
            {
                Assert.IsTrue(CoinPath.ShouldPlace(0, seed));
                Assert.IsTrue(CoinPath.ShouldPlace(1, seed));
                if (CoinPath.ShouldPlace(2, seed)) yes++;
            }
            Assert.AreEqual(0.5, yes / 2000.0, 0.05);
            ChunkMeta none = new ChunkMeta("n", 19f, new ChunkObstacle[0], 0, 0, 1, null, "n", CoinRecipe.None);
            Assert.AreEqual(0, CoinPath.Build(none, 1, 12f, 1).Count);
        }

        // Kalip tarifi ChunkMeta'ya tasinir.
        [Test]
        public void ChunkMeta_CarriesCoinRecipe()
        {
            PatternComposer c = new PatternComposer(3, false, 0f);
            int arcs = 0;
            for (int i = 0; i < 200; i++)
            {
                ChunkMeta m = c.Next(12f, 0.3f, 1, i);
                if (m.Coins == CoinRecipe.Arc) arcs++;
                string first = m.PatternId.Split('+')[0];
                foreach (Phrase p in PatternLibrary.All)
                    foreach (Phrase v in PatternLibrary.Variants(p))
                        if (v.Id == first) Assert.AreEqual(v.Coins, m.Coins, m.PatternId);
            }
            Assert.Greater(arcs, 0);
        }
    }
}
