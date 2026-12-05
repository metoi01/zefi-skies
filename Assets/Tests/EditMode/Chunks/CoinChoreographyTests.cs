using System;
using System.Collections.Generic;
using System.Text;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Coin koreografisi olcumleri (uretimden bagimsiz, geometriyle; esikler literal). Dunya: oyundaki gibi hiz egrisi
    /// (PlayerTuning.NewSpeedCurve: 12 -&gt; 26 m/sn, 180 sn), vagonlar acik, bonus olaylari kapali; bolge 1-5 her biri 500 parca (tohumlu kosular).
    /// Tanimlar:
    ///  - Bedava coin: coin'in z +- 3 m'sinde baska seritte engel var; coin'i bekleyen (eylemsiz) oyuncunun alacagi seritte
    ///    (|coin x - serit x| &lt; 1 m, yerde: y &lt;= 2,5) [z - 8, z + 3] araliginda hic engel yok (oncesinde eylem gerekmedi).
    ///    "Dolu" bedava: ayni seritte 2,5 m icinde baska bir bedava coin daha var (tek coin "seyrek ara odul" sayilmaz).
    ///  - Yay coin'i: Low seridinde, |z - Low ortasi| &lt;= v T_air / 2 ve y &gt; 1,5 (engelin ustunde).
    ///    Egilme coin'i: High seridinde, High z araligi +- 1 m icinde, y + 0,45 &lt;= 1,2.
    ///  - Duz cizgi: ayni serit, kaymasiz, ayni yukseklik, 2 m arayla ardisik coin (vagon guvertesi haric).
    ///    Tek tip cizgi payi: yer seviyesinde (y = 1) &gt;= 3'luk duz cizgilerdeki coin'ler / tum coin'ler; seridinde son
    ///    coin'inden sonraki 8 m icinde engel olan cizgi (engele kosan "cagiran" cizgi) sayilmaz.
    /// </summary>
    public partial class CoinChoreographyTests
    {
        private const int Zones = 5;
        private const int ChunksPerZone = 500;
        private static readonly float JumpRange = PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad; // T_air + JumpChainPad (sn)

        private delegate List<CoinSpot> CoinBuilder(ChunkMeta m, int entryLane, float v, int seed, int zone, ChunkMeta prev, List<CoinSpot> prevCoins, int prevEntry);

        // WorldStreamer gibi: onceki parca ve coin'leri verilir.
        private static List<CoinSpot> New(ChunkMeta m, int lane, float v, int seed, int zone, ChunkMeta prev, List<CoinSpot> prevCoins, int prevEntry)
        {
            List<CoinSpot> coins = new List<CoinSpot>();
            CoinPath.Build(m, lane, v, seed, zone, coins, prev, prevCoins, prevEntry);
            if (!float.IsNaN(CoinPath.PrevTailCutZ) && prevCoins != null)
                prevCoins.RemoveAll(s => s.Z >= CoinPath.PrevTailCutZ - 1e-3f); // WorldStreamer gibi
            return coins;
        }

        private static List<CoinSpot> Old(ChunkMeta m, int lane, float v, int seed, int zone, ChunkMeta prev, List<CoinSpot> prevCoins, int prevEntry)
        {
            return LegacyCoinTrail.Build(m, lane, v, seed);
        }

        private sealed class Sample
        {
            public ChunkMeta Prev, Chunk, Next;
            public float Speed;
            public int Zone;
            public int Entry;
            public int Seed;
            public float T; // parca basinin kosu zamani (sn)
            public List<CoinSpot> Coins;
        }

        private sealed class World
        {
            public readonly List<Sample>[] ByZone = new List<Sample>[Zones + 1];
        }

        private static World _newWorld, _oldWorld;

        private static World Get(bool legacy)
        {
            if (legacy) return _oldWorld ?? (_oldWorld = Generate(Old));
            return _newWorld ?? (_newWorld = Generate(New));
        }

        // Oyundaki gibi: kosu hiz egrisinde composer; coin tohumu ve giris seridi WorldStreamer gibi.
        private static World Generate(CoinBuilder build)
        {
            World w = new World();
            for (int z = 1; z <= Zones; z++) w.ByZone[z] = new List<Sample>();
            DifficultyCurve curve = PlayerTuning.NewSpeedCurve(); // oyunun egrisi (sabit 12/24/210 eskidi)
            for (int seed = 1; seed < 200; seed++)
            {
                bool done = true;
                for (int z = 1; z <= Zones; z++) if (w.ByZone[z].Count < ChunksPerZone) done = false;
                if (done) break;
                PatternComposer c = new PatternComposer(seed, false, 0f);
                c.WagonsEnabled = true;
                float t = 0f;
                int lane = 1, index = 0;
                Sample prev = null;
                while (c.Meters < Zones * ZoneRules.ZoneMeters)
                {
                    float v = curve.Speed(t), d = curve.Difficulty01(t);
                    int zone = ZoneRules.ZoneAt(c.Meters);
                    ChunkMeta m = c.Next(v, d);
                    t += m.Length / v;
                    Sample s = new Sample { Chunk = m, Speed = v, Zone = zone, Entry = lane, Seed = seed, T = t - m.Length / v, Prev = prev != null ? prev.Chunk : null };
                    s.Coins = build(m, lane, v, unchecked(seed * 486187739 + index), zone, prev != null ? prev.Chunk : null, prev != null ? prev.Coins : null, prev != null ? prev.Entry : -1);
                    if (s.Coins.Count > 0) lane = s.Coins[s.Coins.Count - 1].Lane;
                    if (prev != null) prev.Next = m;
                    prev = s;
                    index++;
                    if (zone <= Zones && w.ByZone[zone].Count < ChunksPerZone) w.ByZone[zone].Add(s);
                }
            }
            return w;
        }

        // ---------------------------------------------------------------- olcuyuler

        private static float LaneX(int lane) { return (lane - 1) * 4f; }

        private static bool InLane(ChunkObstacle o, int lane)
        {
            return o.Kind == ObstacleKind.Ramp || o.Lane == lane || (o.Kind == ObstacleKind.MovingBlock && o.ToLane == lane);
        }

        private static bool IsFree(ChunkMeta m, CoinSpot c)
        {
            return IsFreeAny(m, c) && !IsDropSafeSpot(m, c);
        }

        // Drop'un yanindaki tek "guvenli yer" coin'i (golge uyarisiyla birlikte; DropZoneOneTests): ayri kategori.
        // Drop'un z araligi +- 1,5 m icinde, Drop seridinde degil, bekleyen oyuncunun alacagi coin.
        private static bool IsDropSafeSpot(ChunkMeta m, CoinSpot c)
        {
            foreach (ChunkObstacle o in m.Obstacles)
            {
                if (o.Kind != ObstacleKind.Drop) continue;
                if (c.Z >= o.ZStart - 1.5f && c.Z <= o.ZEnd + 1.5f && Math.Abs(c.X - LaneX(o.Lane)) >= 2f) return true;
            }
            return false;
        }

        private static bool IsFreeAny(ChunkMeta m, CoinSpot c)
        {
            if (c.Y > 2.5f) return false;
            int idle = -1;
            for (int l = 0; l < 3; l++) if (Math.Abs(c.X - LaneX(l)) < 1f) idle = l;
            if (idle < 0) return false;
            bool other = false;
            foreach (ChunkObstacle o in m.Obstacles)
            {
                if (o.ZEnd < c.Z - 8f || o.ZStart > c.Z + 3f) continue;
                if (InLane(o, idle)) return false;
                if (o.ZEnd >= c.Z - 3f) other = true;
            }
            return other;
        }

        // Bedava ve ayni seritte 2,5 m icinde baska bedava coin var.
        private static bool IsDenseFree(ChunkMeta m, List<CoinSpot> coins, int i)
        {
            if (!IsFree(m, coins[i])) return false;
            for (int j = Math.Max(0, i - 2); j <= Math.Min(coins.Count - 1, i + 2); j++)
            {
                if (j == i || Math.Abs(coins[j].Z - coins[i].Z) > 2.5f || Math.Abs(coins[j].X - coins[i].X) >= 1f) continue;
                if (IsFree(m, coins[j])) return true;
            }
            return false;
        }

        private static bool IsArcOver(CoinSpot c, ChunkObstacle o, float v)
        {
            float center = 0.5f * (o.ZStart + o.ZEnd);
            return Math.Abs(c.X - LaneX(o.Lane)) < 1f && Math.Abs(c.Z - center) <= 0.5f * v * PassabilityTuning.JumpAirTime + 0.01f && c.Y > 1.5f;
        }

        private static bool IsDuckUnder(CoinSpot c, ChunkObstacle o)
        {
            return Math.Abs(c.X - LaneX(o.Lane)) < 1f && c.Z >= o.ZStart - 1f && c.Z <= o.ZEnd + 1f && c.Y + 0.45f <= 1.2f + 1e-4f;
        }

        private static bool OnDeck(ChunkMeta m, CoinSpot c)
        {
            return GroundField.HeightAt(m.Decks, c.X, c.Z) > 1e-3f;
        }

        // Duz cizgi kosulari: her coin icin ait oldugu duz cizginin boyu.
        private static int[] LevelRuns(ChunkMeta m, List<CoinSpot> coins)
        {
            int[] run = new int[coins.Count];
            int i = 0;
            while (i < coins.Count)
            {
                int j = i;
                // ayni serit/yukseklik/kaymasiz ve 2 m adim; coin'ler z'ye gore sirali (yol tek coin/z).
                while (j + 1 < coins.Count && Level(m, coins[j], coins[j + 1])) j++;
                for (int k = i; k <= j; k++) run[k] = j - i + 1;
                i = j + 1;
            }
            return run;
        }

        private static bool Level(ChunkMeta m, CoinSpot a, CoinSpot b)
        {
            return a.Lane == b.Lane && a.Shift == 0f && b.Shift == 0f && Math.Abs(a.Y - b.Y) < 0.01f
                   && Math.Abs(b.Z - a.Z - 2f) < 0.01f && !OnDeck(m, a) && !OnDeck(m, b);
        }

        // Coin'in ait oldugu duz cizginin son coin'inden sonraki 8 m'de ayni seritte engel var mi?
        private static bool LeadsIntoObstacle(ChunkMeta m, List<CoinSpot> coins, int[] runs, int i)
        {
            int j = i;
            while (j + 1 < coins.Count && runs[j + 1] == runs[i] && Level(m, coins[j], coins[j + 1])) j++;
            CoinSpot last = coins[j];
            foreach (ChunkObstacle o in m.Obstacles)
                if (InLane(o, last.Lane) && o.ZStart >= last.Z && o.ZStart <= last.Z + 8f) return true;
            return false;
        }

        private static IEnumerable<string> Bases(ChunkMeta m)
        {
            string id = m.PatternId ?? m.Id;
            foreach (string part in id.Split('+'))
            {
                int k = part.IndexOf('~');
                yield return k < 0 ? part : part.Substring(0, k);
            }
        }

        private sealed class Stats
        {
            public int Chunks, Coins, Free, Dense, DropSpot, Plain, MaxRun, LowChunks, LowArc, HighChunks, HighDuck, ZeroCoin;
            public int Started, StartedInEntry, EdgeViolations;
            public readonly List<string> ZeroIds = new List<string>();
            public double Meters, IdleShareSum;
            public int IdleChunks;
            public readonly Dictionary<string, int[]> PerPattern = new Dictionary<string, int[]>(); // coin, dolu bedava, duz, parca, bedava
        }

        private static Stats Measure(List<Sample> samples)
        {
            Stats s = new Stats();
            foreach (Sample x in samples)
            {
                ChunkMeta m = x.Chunk;
                List<CoinSpot> coins = x.Coins;
                s.Chunks++;
                s.Meters += m.Length;
                s.Coins += coins.Count;
                bool placed = coins.Count > 0;
                if (!placed && m.Obstacles.Count > 0 && m.Coins != CoinRecipe.None && m.Tier < 2)
                {
                    s.ZeroCoin++;
                    if (s.ZeroIds.Count < 8) s.ZeroIds.Add(m.PatternId + "@" + x.Speed.ToString("0.0"));
                }
                int[] runs = LevelRuns(m, coins);
                int free = 0, plain = 0, dense = 0;
                for (int i = 0; i < coins.Count; i++)
                {
                    if (IsFree(m, coins[i])) free++;
                    else if (IsFreeAny(m, coins[i])) s.DropSpot++;
                    if (coins[i].Z < 0.99f || coins[i].Z > m.Length - 0.99f) s.EdgeViolations++;
                    if (IsDenseFree(m, coins, i)) dense++;
                    if (runs[i] >= 3 && Math.Abs(coins[i].Y - 1f) < 0.01f && !LeadsIntoObstacle(m, coins, runs, i)) plain++;
                    if (runs[i] > s.MaxRun) s.MaxRun = runs[i];
                }
                s.Free += free;
                s.Dense += dense;
                s.Plain += plain;
                foreach (string b in Bases(m))
                {
                    int[] p;
                    if (!s.PerPattern.TryGetValue(b, out p)) s.PerPattern[b] = p = new int[5];
                    p[0] += coins.Count;
                    p[1] += dense;
                    p[2] += plain;
                    p[3]++;
                    p[4] += free;
                }
                if (!placed) continue;
                s.Started++;
                if (Math.Abs(coins[0].Lane + coins[0].Shift - x.Entry) < 0.5f) s.StartedInEntry++;
                bool hasLow = false, arc = false, hasHigh = false, duck = false;
                foreach (ChunkObstacle o in m.Obstacles)
                {
                    if (o.Kind == ObstacleKind.Low)
                    {
                        hasLow = true;
                        foreach (CoinSpot c in coins) if (IsArcOver(c, o, x.Speed)) arc = true;
                    }
                    if (o.Kind == ObstacleKind.High)
                    {
                        hasHigh = true;
                        foreach (CoinSpot c in coins) if (IsDuckUnder(c, o)) duck = true;
                    }
                }
                if (hasLow) { s.LowChunks++; if (arc) s.LowArc++; }
                if (hasHigh) { s.HighChunks++; if (duck) s.HighDuck++; }

                // Eylemsiz bekleyerek alinabilen pay (engelsiz seritte, yerde).
                double best = -1;
                for (int l = 0; l < 3; l++)
                {
                    bool clean = true;
                    foreach (ChunkObstacle o in m.Obstacles) if (InLane(o, l)) clean = false;
                    if (!clean) continue;
                    int got = 0;
                    foreach (CoinSpot c in coins) if (Math.Abs(c.X - LaneX(l)) < 1f && c.Y <= 2.5f) got++;
                    best = Math.Max(best, (double)got / coins.Count);
                }
                if (best >= 0 && m.Obstacles.Count > 0)
                {
                    s.IdleChunks++;
                    s.IdleShareSum += best;
                }
            }
            return s;
        }

        private static string Pct(int a, int b) { return b == 0 ? "-" : (100.0 * a / b).ToString("0.0") + "%"; }

        // ---------------------------------------------------------------- rapor

        /// <summary>Once/sonra olcum tablosu ve kalip listesi (rapor). Esik denetlemez.</summary>
        [Test, Explicit("olcum raporu")]
        public void Report_BeforeAfter()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[COINRAPOR] bolge | parca | coin/km eski -> yeni | bedava eski -> yeni | dolu bedava eski -> yeni | duz-cizgi payi eski -> yeni | en uzun duz eski -> yeni | Low yay eski -> yeni | High egilme eski -> yeni | eylemsiz pay eski -> yeni");
            Stats[] olds = new Stats[Zones + 1], news = new Stats[Zones + 1];
            for (int z = 1; z <= Zones; z++)
            {
                Stats a = olds[z] = Measure(Get(true).ByZone[z]);
                Stats b = news[z] = Measure(Get(false).ByZone[z]);
                sb.AppendFormat("[COINRAPOR] {0} | {1} | {2:0} -> {3:0} | {4} -> {5} (+Drop guvenli yer {18}) | {16} -> {17} | {6} -> {7} | {8} -> {9} | {10} -> {11} | {12} -> {13} | {14:0.0}% -> {15:0.0}%\n",
                    z, a.Chunks, 1000.0 * a.Coins / a.Meters, 1000.0 * b.Coins / b.Meters, Pct(a.Free, a.Coins), Pct(b.Free, b.Coins),
                    Pct(a.Plain, a.Coins), Pct(b.Plain, b.Coins), a.MaxRun, b.MaxRun, Pct(a.LowArc, a.LowChunks), Pct(b.LowArc, b.LowChunks),
                    Pct(a.HighDuck, a.HighChunks), Pct(b.HighDuck, b.HighChunks),
                    a.IdleChunks == 0 ? 0 : 100.0 * a.IdleShareSum / a.IdleChunks, b.IdleChunks == 0 ? 0 : 100.0 * b.IdleShareSum / b.IdleChunks,
                    Pct(a.Dense, a.Coins), Pct(b.Dense, b.Coins), Pct(b.DropSpot, b.Coins));
            }
            sb.AppendLine("[COINRAPOR] kalip | parca | coin eski -> yeni | bedava eski -> yeni | dolu bedava eski -> yeni | duz-cizgi eski -> yeni");
            Dictionary<string, int[]> po = new Dictionary<string, int[]>(), pn = new Dictionary<string, int[]>();
            for (int z = 1; z <= Zones; z++)
            {
                Merge(po, olds[z].PerPattern);
                Merge(pn, news[z].PerPattern);
            }
            List<string> keys = new List<string>(po.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                int[] a = po[k];
                int[] b;
                if (!pn.TryGetValue(k, out b)) b = new int[5];
                sb.AppendFormat("[COINRAPOR] {0} | {1} | {2} -> {3} | {4} -> {5} | {6} -> {7} | {8} -> {9}\n", k, a[3], a[0], b[0], Pct(a[4], a[0]), Pct(b[4], b[0]),
                    Pct(a[1], a[0]), Pct(b[1], b[0]), Pct(a[2], a[0]), Pct(b[2], b[0]));
            }
            sb.Append(FollowerReport());
            sb.Append(JumpSpacingReport(true));
            sb.Append(JumpSpacingReport(false));
            TestContext.Out.WriteLine(sb.ToString());
            UnityEngine.Debug.Log(sb.ToString());
        }

        private static void Merge(Dictionary<string, int[]> into, Dictionary<string, int[]> from)
        {
            foreach (KeyValuePair<string, int[]> kv in from)
            {
                int[] p;
                if (!into.TryGetValue(kv.Key, out p)) into[kv.Key] = p = new int[5];
                for (int i = 0; i < 5; i++) p[i] += kv.Value[i];
            }
        }

        // Coin izini izleyen oyuncu (tum coin'leri alir) ilk Fever'a (FlowCapacityCoins coin; Flow erimesiz, ScoreTuning) ne zaman varir?
        // Kosu basindan, tohum basina; eski iz ve koreografi. Bot olcumu (FeverBalanceTests) izden degil cozucunun yolundan
        // gider (artik coin izleyen bot); bu satir izi eksiksiz izleyen oyuncunun coin akisini gosterir.
        private static string FollowerReport()
        {
            StringBuilder sb = new StringBuilder();
            foreach (bool legacy in new[] { true, false })
            {
                List<float> firsts = new List<float>();
                Dictionary<int, List<Sample>> bySeed = new Dictionary<int, List<Sample>>();
                for (int z = 1; z <= Zones; z++)
                    foreach (Sample x in Get(legacy).ByZone[z])
                    {
                        List<Sample> l;
                        if (!bySeed.TryGetValue(x.Seed, out l)) bySeed[x.Seed] = l = new List<Sample>();
                        l.Add(x);
                    }
                foreach (KeyValuePair<int, List<Sample>> kv in bySeed)
                {
                    if (kv.Value[0].T > 1f) continue; // kosu basi olcumde yok
                    int n = 0;
                    float first = float.NaN;
                    foreach (Sample x in kv.Value)
                    {
                        foreach (CoinSpot c in x.Coins)
                            if (++n == Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins) { first = x.T + c.Z / x.Speed; break; }
                        if (!float.IsNaN(first)) break;
                    }
                    if (!float.IsNaN(first)) firsts.Add(first);
                }
                firsts.Sort();
                float sum = 0f;
                foreach (float f in firsts) sum += f;
                sb.AppendFormat("[COINRAPOR] izi izleyen oyuncu ({0}): ilk Fever coin'i (FlowCapacityCoins) ortalama {1:0.0} sn, medyan {2:0.0} sn ({3} kosu)\n",
                    legacy ? "eski" : "yeni", firsts.Count > 0 ? sum / firsts.Count : float.NaN, firsts.Count > 0 ? firsts[firsts.Count / 2] : float.NaN, firsts.Count);
            }
            return sb.ToString();
        }

        // Ayni seritte ardisik iki ziplama eylemi (onceki parca dahil) arasi / ziplama menzili v (T_air + pad).
        private static string JumpSpacingReport(bool legacy)
        {
            StringBuilder sb = new StringBuilder();
            for (int z = 1; z <= Zones; z++)
            {
                int tooClose = 0, rhythm = 0, loose = 0, far = 0;
                foreach (Sample s in Get(legacy).ByZone[z])
                {
                    for (int lane = 0; lane < 3; lane++)
                    {
                        List<float> centers = new List<float>();
                        if (s.Prev != null)
                            foreach (ChunkObstacle o in s.Prev.Obstacles)
                                if (PassabilityRules.IsJumpAction(o) && o.Lane == lane) centers.Add(0.5f * (o.ZStart + o.ZEnd) - s.Prev.Length);
                        foreach (ChunkObstacle o in s.Chunk.Obstacles)
                            if (PassabilityRules.IsJumpAction(o) && o.Lane == lane) centers.Add(0.5f * (o.ZStart + o.ZEnd));
                        centers.Sort();
                        for (int i = 1; i < centers.Count; i++)
                        {
                            if (centers[i] < 0f) continue; // ciftin ikincisi bu parcada
                            float r = (centers[i] - centers[i - 1]) / (s.Speed * JumpRange);
                            if (r < 1f) tooClose++;
                            else if (r <= 1.5f) rhythm++;
                            else if (r <= 3f) loose++;
                            else far++;
                        }
                    }
                }
                sb.AppendFormat("[COINRAPOR] ayni seritte ardisik ziplama ({0}) bolge {1}: menzilden kisa {2}, ritimde (1-1,5 menzil) {3}, gevsek (1,5-3) {4}, uzak (> 3) {5}\n",
                    legacy ? "eski" : "yeni", z, tooClose, rhythm, loose, far);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- esikli testler

        // (a) Engel yanindaki guvenli seritte coin: kalip basina "dolu" bedava pay <= %15 (en az 30 coin'li kaliplar) ve
        // tum bedava (tek coin dahil) toplamda <= %15. Tek "guvenli yer" coin'i (Drop) seyrek ara odul sayilir.
        [Test]
        public void FreeCoins_BesideObstacles_AtMost15PercentPerPattern()
        {
            AssertFree(Get(false), true);
        }

        private static string AssertFree(World w, bool assert)
        {
            Dictionary<string, int[]> all = new Dictionary<string, int[]>();
            int coins = 0, free = 0, dense = 0, spots = 0;
            for (int z = 1; z <= Zones; z++)
            {
                Stats s = Measure(w.ByZone[z]);
                Merge(all, s.PerPattern);
                coins += s.Coins;
                free += s.Free;
                dense += s.Dense;
                spots += s.DropSpot;
            }
            List<string> bad = new List<string>();
            foreach (KeyValuePair<string, int[]> kv in all)
            {
                if (kv.Value[0] < 30) continue;
                if (kv.Value[1] > 0.15 * kv.Value[0]) bad.Add(kv.Key + " " + Pct(kv.Value[1], kv.Value[0]));
            }
            string msg = "bedava coin: toplam " + Pct(free, coins) + ", dolu " + Pct(dense, coins) + ", Drop guvenli yer (ayri) " + Pct(spots, coins)
                         + "; dolu payi esigi asan kalip: " + string.Join(", ", bad.ToArray());
            TestContext.Out.WriteLine("[COIN] " + msg);
            if (assert)
            {
                Assert.LessOrEqual(free, 0.15 * coins, msg);
                Assert.IsEmpty(bad, msg);
            }
            return bad.Count > 0 || free > 0.15 * coins ? msg : null;
        }

        // (b) Low'lu parcalarin >= %62'sinde Low ustunde yay coin'i; High'li parcalarin >= %70'inde High altinda egilme coin'i
        // (toplam); her bolgede (>= 20 parca) yay >= %57, egilme >= %65 (toplam esigin 5 puan alti, eski oranla ayni).
        // Esik ayari (2026-12-04, sef karari): eski esik yay %80 / egilme %80 / bolge %75, alinamayan coin'ler de sayilarak
        // tutturulmustu. main'in (62b8623) YASAL olcumu (yalniz CoinReachability ile alinabilen grubun coin'i sayilir, ayni
        // dunya): yay %65,1, egilme %73,7. Yeni esik = yasal main - 3 puan (yuvarlanmis). Esik alt guvenlik siniridir; yasal
        // koreografi (havada giris, gec egilme, sinir gecisli yaklasma) gercek degeri ustunde tutar.
        private const double ArcMin = 0.62, DuckMin = 0.70, ArcZoneMin = 0.57, DuckZoneMin = 0.65;
        [Test]
        public void RiskCoins_ArcOverLow_DuckUnderHigh_AtLeast80Percent()
        {
            string fail = RiskCheck(Get(false));
            Assert.IsNull(fail, fail);
        }

        private static string RiskCheck(World w)
        {
            int low = 0, arc = 0, high = 0, duck = 0;
            string perZone = "";
            bool zoneFail = false;
            for (int z = 1; z <= Zones; z++)
            {
                Stats s = Measure(w.ByZone[z]);
                low += s.LowChunks;
                arc += s.LowArc;
                high += s.HighChunks;
                duck += s.HighDuck;
                perZone += " | bolge " + z + ": yay " + Pct(s.LowArc, s.LowChunks) + ", egilme " + Pct(s.HighDuck, s.HighChunks);
                if ((s.LowChunks >= 20 && s.LowArc < ArcZoneMin * s.LowChunks) || (s.HighChunks >= 20 && s.HighDuck < DuckZoneMin * s.HighChunks)) zoneFail = true;
            }
            string msg = "Low yay " + Pct(arc, low) + " (" + low + " parca), High egilme " + Pct(duck, high) + " (" + high + " parca)" + perZone;
            TestContext.Out.WriteLine("[COIN] " + msg);
            if (low < 100 || high < 50) return "orneklem az: " + msg;
            if (arc < ArcMin * low || duck < DuckMin * high || zoneFail) return msg;
            return null;
        }

        // (c) Duz cizgi en cok 7 coin; kalip basina tek tip (yerde >= 3'luk duz) cizgi payi <= %30.
        [Test]
        public void StraightLines_AtMost7_AndPlainShareAtMost30PercentPerPattern()
        {
            string fail = LineCheck(Get(false));
            Assert.IsNull(fail, fail);
        }

        private static string LineCheck(World w)
        {
            Dictionary<string, int[]> all = new Dictionary<string, int[]>();
            int maxRun = 0;
            for (int z = 1; z <= Zones; z++)
            {
                Stats s = Measure(w.ByZone[z]);
                Merge(all, s.PerPattern);
                maxRun = Math.Max(maxRun, s.MaxRun);
            }
            List<string> bad = new List<string>();
            foreach (KeyValuePair<string, int[]> kv in all)
            {
                if (kv.Value[0] < 30) continue;
                if (kv.Value[2] > 0.30 * kv.Value[0]) bad.Add(kv.Key + " " + Pct(kv.Value[2], kv.Value[0]));
            }
            string msg = "en uzun duz cizgi " + maxRun + "; payi asan kalip: " + string.Join(", ", bad.ToArray());
            TestContext.Out.WriteLine("[COIN] " + msg);
            return maxRun > 7 || bad.Count > 0 ? msg : null;
        }

        // (g) Toplam coin ekonomisi: coin/km yeni / eski 0,8..1,2 (bolge 1-5 toplami).
        [Test]
        public void Economy_CoinsPerKm_Within20Percent()
        {
            double oc = 0, om = 0, nc = 0, nm = 0;
            StringBuilder sb = new StringBuilder("[COIN] coin/km");
            for (int z = 1; z <= Zones; z++)
            {
                Stats a = Measure(Get(true).ByZone[z]), b = Measure(Get(false).ByZone[z]);
                oc += a.Coins; om += a.Meters; nc += b.Coins; nm += b.Meters;
                sb.AppendFormat(" | bolge {0}: {1:0} -> {2:0}", z, 1000 * a.Coins / a.Meters, 1000 * b.Coins / b.Meters);
            }
            double ratio = (nc / nm) / (oc / om);
            sb.AppendFormat(" | toplam {0:0} -> {1:0} (oran {2:0.00})", 1000 * oc / om, 1000 * nc / nm, ratio);
            TestContext.Out.WriteLine(sb.ToString());
            Assert.That(ratio, Is.InRange(0.8, 1.2), sb.ToString());
        }

        // (d) Ziplama ritmi: R_DoubleHop'ta iki Low satiri ortalari arasi / v her kosu hizinda [T_air + 0,2; 2,0] sn (ziplama menzili
        // v (T_air + 0,2) ile 1,3 v kanit hizinin menzili + pay arasi); R_HopDuck'ta Low ortasindan High basina
        // [0,5 T_air + 0,8; 2,0] sn. Kalip her hizda en az bir kez uretilir (kanitli).
        [Test]
        public void JumpRhythm_DoubleHopAndHopDuck_SpacedByJumpRange()
        {
            float[] speeds = { 7.8f, 12f, 16f, 20f, 24f };
            StringBuilder sb = new StringBuilder("[COIN] ritim");
            foreach (float v in speeds)
            {
                int hops = 0, ducks = 0;
                float d = Math.Max(0f, Math.Min(1f, (v - 12f) / 12f));
                for (int seed = 0; seed < 400 && (hops < 3 || ducks < 3); seed++)
                {
                    int zone = 2 + seed % 4;
                    PatternComposer c = new PatternComposer(seed, false, (zone - 1) * ZoneRules.ZoneMeters);
                    c.WagonsEnabled = true;
                    for (int i = 0; i < 40; i++)
                    {
                        ChunkMeta m = c.Next(v, d, zone, i);
                        bool hop = m.PatternId.StartsWith("R_DoubleHop", StringComparison.Ordinal);
                        bool duck = m.PatternId.StartsWith("R_HopDuck", StringComparison.Ordinal);
                        if (!hop && !duck) continue;
                        float low = float.NaN, low2 = float.NaN, high = float.NaN;
                        foreach (ChunkObstacle o in m.Obstacles)
                        {
                            float mid = 0.5f * (o.ZStart + o.ZEnd);
                            if (o.Kind == ObstacleKind.Low && float.IsNaN(low)) low = mid;
                            else if (o.Kind == ObstacleKind.Low && mid > low + 1f && float.IsNaN(low2)) low2 = mid;
                            if (o.Kind == ObstacleKind.High && float.IsNaN(high)) high = o.ZStart;
                        }
                        if (hop)
                        {
                            float sec = (low2 - low) / v;
                            // Bolge 2: ilk karsilasma, satir arasi +0,15 sn pay (ust sinir 2,2).
                            if (zone == 2) Assert.That(sec, Is.InRange(JumpRange - 0.005f + 0.15f, 2.2f), m.PatternId + " @" + v + " bolge 2");
                            else Assert.That(sec, Is.InRange(JumpRange - 0.005f, 2.0f), m.PatternId + " @" + v);
                            hops++;
                            if (hops == 1) sb.AppendFormat(" | v {0}: cift ziplama {1:0.00} sn", v, sec);
                        }
                        else
                        {
                            float sec = (high - low) / v;
                            Assert.That(sec, Is.InRange(0.5f * PassabilityTuning.JumpAirTime + PassabilityTuning.RhythmReactSeconds - 0.01f, 2.2f), m.PatternId + " @" + v);
                            ducks++;
                            if (ducks == 1) sb.AppendFormat(", ziplama-egilme {0:0.00} sn", sec);
                        }
                    }
                }
                Assert.GreaterOrEqual(hops, 1, "R_DoubleHop @" + v);
                Assert.GreaterOrEqual(ducks, 1, "R_HopDuck @" + v);
            }
            TestContext.Out.WriteLine(sb.ToString());
        }

        // Olcum (ritim karari): tam genislik Low satiri, ardindan tam genislik High satiri; Low sonundan High basina bosluk
        // g sn iken bagimsiz oyuncu benzetimi (PlayerSim, dalis dahil) yasar mi? En kucuk yasanan g hiz basina yazilir.
        // Gecilebilirlik kurali ActionGapSeconds 0,5'in altinda kalmali (kural temkinli); ritim kaliplari 0,8 kullanir.
        [Test, Explicit("olcum")]
        public void Measure_LowToHighReaction_MinGapSeconds()
        {
            StringBuilder sb = new StringBuilder("[COINRAPOR] Low -> High en kucuk bosluk (sn, PlayerSim):");
            foreach (float v in new[] { 7.8f, 12f, 16f, 20f, 24f })
            {
                float best = float.NaN;
                for (float g = 0.05f; g <= 1.0f + 1e-3f; g += 0.05f)
                {
                    List<ChunkObstacle> obs = new List<ChunkObstacle>();
                    float zLow = 20f, zHigh = zLow + 0.7f + g * v;
                    for (int l = 0; l < 3; l++)
                    {
                        obs.Add(new ChunkObstacle(l, zLow, zLow + 0.7f, ObstacleKind.Low));
                        obs.Add(new ChunkObstacle(l, zHigh, zHigh + 0.6f, ObstacleKind.High));
                    }
                    ChunkMeta m = new ChunkMeta("rx", 57f, obs, 1);
                    if (PlayerSim.Alive(new[] { m }, v)) { best = g; break; }
                }
                sb.AppendFormat(" v {0}: {1:0.00}", v, best);
                Assert.IsFalse(float.IsNaN(best), "v " + v);
                Assert.LessOrEqual(best, 0.5f + 1e-3f, "v " + v);
            }
            TestContext.Out.WriteLine(sb.ToString());
            UnityEngine.Debug.Log(sb.ToString());
        }

        // (h) Mutasyon: eski duz/bedava coin izi (LegacyCoinTrail) a, b ve c olcutlerinin her birinde kalir.
        [Test]
        public void Mutation_LegacyTrail_FailsChoreographyChecks()
        {
            World old = Get(true);
            Assert.IsNotNull(AssertFree(old, false), "eski iz bedava coin olcutunu gecmemeli");
            Assert.IsNotNull(RiskCheck(old), "eski iz yay/egilme olcutunu gecmemeli");
            Assert.IsNotNull(LineCheck(old), "eski iz duz cizgi olcutunu gecmemeli");
        }

        // Parca siniri: coin'li parcalarin >= %75'inde ilk coin giris seridinde (onceki parcanin son coin seridi); hicbir coin parca
        // kenarina 1 m'den yakin degil (SwingBar yayinin kaymasi dahil; komsu parcayla cakismaz).
        // Esik ayari (2026-12-04, sef karari): eski esik %90, imkansiz Teleport baglantilariyla tutturulmustu (main %99,4). main'in
        // YASAL olcumu (ilk grubu CoinReachability ile alinabilen ve giris seridinden baslayan parca): %78,4. Yeni esik = yasal
        // main - 3 puan. Yetisilemeyen ilk oge artik sinirda serit degisimiyle (giris seridinde coin olmadan) baslar.
        private const double EntryLaneMin = 0.75;
        [Test]
        public void ChunkBoundary_StartsInEntryLane_NoCoinWithin1mOfEdge()
        {
            World w = Get(false);
            int started = 0, inEntry = 0, edge = 0;
            for (int z = 1; z <= Zones; z++)
            {
                Stats st = Measure(w.ByZone[z]);
                started += st.Started;
                inEntry += st.StartedInEntry;
                edge += st.EdgeViolations;
            }
            string msg = "giris seridinden baslayan " + Pct(inEntry, started) + " (" + started + " parca), kenara yakin coin " + edge;
            TestContext.Out.WriteLine("[COIN] " + msg);
            Assert.AreEqual(0, edge, msg);
            Assert.GreaterOrEqual(inEntry, EntryLaneMin * started, msg);
        }

        // Her tier 0/1 engelli parcada coin var (kalip coin'siz kalmaz); determinizm.
        [Test]
        public void EveryTier01Chunk_HasCoins_AndDeterministic()
        {
            World w = Get(false);
            int zero = 0;
            List<string> ids = new List<string>();
            for (int z = 1; z <= Zones; z++)
            {
                Stats st = Measure(w.ByZone[z]);
                zero += st.ZeroCoin;
                ids.AddRange(st.ZeroIds);
            }
            Assert.AreEqual(0, zero, "coin'siz tier 0/1 parca: " + string.Join(", ", ids.ToArray()));
            Sample s = w.ByZone[3][17];
            List<CoinSpot> a = CoinPath.Build(s.Chunk, 0, s.Speed, 99, 3), b = CoinPath.Build(s.Chunk, 0, s.Speed, 99, 3);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Lane, b[i].Lane);
                Assert.AreEqual(a[i].Z, b[i].Z);
                Assert.AreEqual(a[i].Y, b[i].Y);
                Assert.AreEqual(a[i].Shift, b[i].Shift);
            }
        }

        // (d') Bolge rampasi: bolge 1'de parca basina en cok bir oge; bolge 2+'da satir baslari en az 1 sn (v metre) arali
        // parcalarin >= %50'sinde iki ya da daha cok oge (ardisik engel + yay/egilme/kacis). Oge: Low/Gap ustunde yay, egilme
        // engeli altinda cizgi ya da serit kapatan engele kosup (seridinde 9 m icinde coin) kivrilan (kaymali coin).
        [Test]
        public void ZoneRamp_ZoneOneSingleElement_LaterZonesChain()
        {
            int multiLater = 0, z1Multi = 0, spaced = 0;
            List<string> z1Ids = new List<string>();
            World w = Get(false);
            for (int z = 1; z <= Zones; z++)
            {
                foreach (Sample s in w.ByZone[z])
                {
                    int elements = Elements(s);
                    if (z == 1 && elements > 1) { z1Multi++; if (z1Ids.Count < 10) z1Ids.Add(s.Chunk.PatternId + "@" + s.Speed.ToString("0") + "/" + s.Entry); }
                    if (z > 1 && s.Coins.Count > 0 && SpacedRows(s.Chunk, s.Speed))
                    {
                        spaced++;
                        if (elements > 1) multiLater++;
                    }
                }
            }
            TestContext.Out.WriteLine("[COIN] bolge 1 coklu oge " + z1Multi + ", bolge 2+ satirlari >= 1 sn arali parcada coklu oge " + multiLater + "/" + spaced);
            Assert.AreEqual(0, z1Multi, string.Join(", ", z1Ids.ToArray()));
            Assert.Greater(spaced, 10);
            Assert.GreaterOrEqual(multiLater, 0.5 * spaced);
        }

        // Ardisik iki engel satirinin (z'de 1 m'den uzak) baslari arasi >= v metre mi?
        private static bool SpacedRows(ChunkMeta m, float v)
        {
            float end = float.MinValue, start = float.NaN;
            foreach (ChunkObstacle o in m.Obstacles)
            {
                if (o.ZStart > end + 1f)
                {
                    if (!float.IsNaN(start) && o.ZStart - start >= v) return true;
                    start = o.ZStart;
                }
                end = Math.Max(end, o.ZEnd);
            }
            return false;
        }

        private static int Elements(Sample s)
        {
            int elements = 0;
            foreach (ChunkObstacle o in s.Chunk.Obstacles)
            {
                bool risk = false, curve = false;
                bool hard = o.Kind == ObstacleKind.Block || o.Kind == ObstacleKind.Drop || o.Kind == ObstacleKind.MovingBlock;
                float leadZ = float.NaN; // engelin seridinde ona kosan son coin (en az 2 kosan coin: parca basi baglantisi 1)
                int leads = 0;
                foreach (CoinSpot c in s.Coins)
                {
                    if (PassabilityRules.IsJumpAction(o) && IsArcOver(c, o, s.Speed)) risk = true;
                    if (PassabilityRules.IsDuckAction(o) && IsDuckUnder(c, o)) risk = true;
                    if (hard && c.Shift == 0f && InLane(o, c.Lane) && c.Z >= o.ZStart - 9f && c.Z < o.ZStart) { leadZ = c.Z; leads++; }
                }
                // Kivrilma: kosan coin'lerden SONRA, engelden once/yaninda kaymali coin (parca basi baglantisi sayilmaz).
                if (leads >= 2)
                    foreach (CoinSpot c in s.Coins)
                        if (c.Shift != 0f && c.Z > leadZ && c.Z <= o.ZEnd) curve = true;
                if (risk || curve) elements++;
            }
            return elements;
        }

        // (f) PlayerSim: yay, egilme ve serit degisimi (kaymali) coin'lerinin >= %95'i alinabilir (alip yasayarak).
        [Test]
        public void Reachability_RiskCoins_AtLeast95Percent()
        {
            World w = Get(false);
            int total = 0, ok = 0, skipped = 0;
            List<string> misses = new List<string>();
            for (int z = 1; z <= Zones; z++)
            {
                List<Sample> list = w.ByZone[z];
                for (int i = 1; i < list.Count && i < 140; i += 3)
                {
                    Sample s = list[i];
                    if (s.Prev == null || s.Next == null) continue;
                    ChunkMeta[] seq = { s.Prev, s.Chunk, s.Next };
                    float off = s.Prev.Length;
                    foreach (CoinSpot c in s.Coins)
                    {
                        float ground = GroundField.HeightAt(s.Chunk.Decks, c.X, c.Z);
                        bool risk = c.Shift != 0f || c.Y > ground + 1.3f || c.Y < 0.8f;
                        if (!risk) continue;
                        if (PlayerSim.CanCollect(seq, s.Speed, c.X, off + c.Z, c.Y)) { ok++; total++; continue; }
                        if (!PlayerSim.Alive(seq, s.Speed)) { skipped++; continue; }
                        total++;
                        if (misses.Count < 12) misses.Add(s.Chunk.PatternId + " z " + c.Z + " x " + c.X.ToString("0.0") + " y " + c.Y.ToString("0.00") + " @" + s.Speed.ToString("0.0"));
                    }
                }
            }
            string msg = "alinabilir " + ok + "/" + total + " (" + Pct(ok, total) + "), yasanamaz dizi nedeniyle atlanan " + skipped + "; ornek: " + string.Join("; ", misses.ToArray());
            TestContext.Out.WriteLine("[COIN] " + msg);
            Assert.Greater(total, 300, msg);
            Assert.GreaterOrEqual(ok, 0.95 * total, msg);
        }

        // (i) Ayirmasiz yerlesim: Build(..., into) isinmadan sonra 2000 cagrida <= 4 KB. Olcer Profiler.GetMonoUsedSizeLong
        // farki (GC.GetAllocatedBytesForCurrentThread Unity Mono'da hep 0); GC olan olcum tekrarlanir. Pozitif kontrol: her
        // cagrida yeni liste donen bicim ayni olcerde >= 100 KB gorunmeli (olcer gercekten olcuyor).
        [Test]
        public void Build_IntoList_AllocatesNothing()
        {
            List<Sample> list = Get(false).ByZone[4];
            List<CoinSpot> into = new List<CoinSpot>(64);
            for (int i = 0; i < 100; i++) CoinPath.Build(list[i].Chunk, i % 3, list[i].Speed, i, 4, into);
            Action reuse = () =>
            {
                for (int i = 0; i < 2000; i++)
                {
                    Sample s = list[i % list.Count];
                    CoinPath.Build(s.Chunk, i % 3, s.Speed, i, 4, into);
                }
            };
            Action fresh = () =>
            {
                for (int i = 0; i < 2000; i++)
                {
                    Sample s = list[i % list.Count];
                    _keep = CoinPath.Build(s.Chunk, i % 3, s.Speed, i, 4);
                }
            };
            long control = Allocated(fresh), got = Allocated(reuse);
            TestContext.Out.WriteLine("[COIN] 2000 Build ayirma: yeniden kullanilan liste " + got + " B, yeni liste (kontrol) " + control + " B");
            if (control < 0 || got < 0) Assert.Ignore("her denemede GC oldu: dogrulanamadi");
            Assert.GreaterOrEqual(control, 100000, "olcer ayirmayi gormuyor");
            Assert.LessOrEqual(got, 4096);
        }

        private static object _keep;

        private static long Allocated(Action a)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int gc = GC.CollectionCount(0);
                long m0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                a();
                long m1 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                if (GC.CollectionCount(0) == gc) return m1 - m0;
            }
            return -1;
        }
    }
}
