using System;
using System.Collections.Generic;
using System.Text;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Coin ulasilabilirligi (CoinReachability tanimi; ayrinti orada):
    ///  (a) her coin, giris seridinden yerlesik baslayan ve engele carpmayan yasal bir yolla alinir;
    ///  (b) grup (ardisik coin arasi &lt;= 4 m) tek surekli yolla alinir, grup &gt;= 3 coin (tek/cift coin yok);
    ///  (c) coin engel hacminde, vagon govdesinde ya da Gap ustunde yerde durmaz;
    ///  (d) dizide gruplar parca sinirindan gecer; pencere sonraki parcanin sonuna uzar.
    /// Hizlar oyunun hiz egrisinden (PlayerTuning.NewSpeedCurve): t = 0, RampSeconds/2, RampSeconds (12, 20,7, 26 m/sn)
    /// ve parcalarin dogrulandigi tavan PassabilityTuning.MaxRunSpeed (27). Basarisizlikta kotu coin'ler (parca, tarif, serit, z, hiz, giris seridi) listelenir.
    /// Dizi modeli WorldStreamer gibi: ChunkSequencer(PatternComposer) (bonus olaylari ve vagonlar acik), coin tohumu
    /// seed x 486187739 + parca sirasi, giris seridi onceki parcanin son coin seridi, bolge kosu mesafesinden.
    /// </summary>
    public class CoinReachabilityTests
    {
        private static readonly DifficultyCurve Curve = PlayerTuning.NewSpeedCurve();

        private static float[] Speeds
        {
            get
            {
                return new[]
                {
                    Curve.Speed(0f), Curve.Speed(0.5f * PlayerTuning.RampSeconds), Curve.Speed(PlayerTuning.RampSeconds),
                    PassabilityTuning.MaxRunSpeed
                };
            }
        }

        // ---------------------------------------------------------------- denetim

        public sealed class Report
        {
            public int Windows, Coins, Groups, Searches;
            public int Inside, Small, Unreachable, Inconsistent;
            public readonly List<string> Examples = new List<string>();
            public readonly Dictionary<string, int> ByPattern = new Dictionary<string, int>();

            public int Defects { get { return Inside + Small + Unreachable + Inconsistent; } }

            public void Add(string kind, string pattern, string line)
            {
                int n;
                ByPattern.TryGetValue(kind + " " + pattern, out n);
                ByPattern[kind + " " + pattern] = n + 1;
                if (Examples.Count < 40) Examples.Add(kind + ": " + line);
            }

            public string Summary(string label)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendFormat("[COINREACH] {0}: pencere {1}, coin {2}, grup {3}, arama {4} | engel icinde {5}, tek/cift (grup < 3) {6}, alinamaz {7}, grup tek yolla alinamaz {8}\n",
                    label, Windows, Coins, Groups, Searches, Inside, Small, Unreachable, Inconsistent);
                List<string> keys = new List<string>(ByPattern.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys) sb.AppendFormat("[COINREACH]   {0}: {1}\n", k, ByPattern[k]);
                foreach (string e in Examples) sb.AppendLine("[COINREACH]   " + e);
                return sb.ToString();
            }
        }

        /// <summary>Bir dizinin (ya da tek parcanin) coin'lerini denetler. single: tek parca (kenara degen grup bir sonraki
        /// parcada surebilir: boy kurali yalniz dizide). Hiz parca basina; pencere ilk parcasinin hiziyla.</summary>
        public static void Check(IList<ChunkMeta> chunks, IList<List<CoinSpot>> coins, IList<int> entry, IList<float> speeds,
            bool single, Report r)
        {
            r.Windows++;
            float[] start = new float[chunks.Count + 1];
            for (int c = 0; c < chunks.Count; c++) start[c + 1] = start[c] + chunks[c].Length;
            List<CoinReachability.Target> all = new List<CoinReachability.Target>();
            List<int> owner = new List<int>();
            List<CoinSpot> spots = new List<CoinSpot>();
            for (int c = 0; c < chunks.Count; c++)
            {
                CoinReachability.Course own = new CoinReachability.Course(new[] { chunks[c] }, speeds[c]);
                foreach (CoinSpot s in coins[c])
                {
                    string what;
                    if (CoinReachability.InsideObstacle(own, CoinReachability.Target.Of(s, 0f), out what))
                    {
                        r.Inside++;
                        r.Add("ENGEL ICINDE", Pattern(chunks[c]), Describe(chunks[c], s, speeds[c], entry[c]) + " (" + what + ")");
                    }
                    all.Add(CoinReachability.Target.Of(s, start[c]));
                    owner.Add(c);
                    spots.Add(s);
                }
            }
            r.Coins += all.Count;
            List<int> groups = new List<int>();
            CoinReachability.SplitGroups(all, groups);
            for (int g = 0; g < groups.Count; g++)
            {
                int first = groups[g], end = g + 1 < groups.Count ? groups[g + 1] : all.Count, count = end - first;
                r.Groups++;
                int c0 = owner[first], c1 = owner[end - 1];
                bool edge = single && (spots[first].Z < CoinReachability.GroupGapMeters
                                       || spots[end - 1].Z > chunks[c1].Length - CoinReachability.GroupGapMeters);
                if (count < CoinReachability.GroupMinCoins && !edge)
                {
                    bool listed = true;
                    for (int i = first; i < end; i++) listed &= CoinReachability.IsListedException(null, all[i]);
                    if (!listed)
                    {
                        r.Small++;
                        r.Add("GRUP " + count, Pattern(chunks[c0]), Describe(chunks[c0], spots[first], speeds[c0], entry[c0]) + GroupText(spots, owner, chunks, first, end));
                    }
                }
                // Pencere: ilk coin'in parcasinin basindan EdgeWindowMeters once (onceki parcanin cikis penceresi; ilk parcada
                // bos on yol), son coin'in parcasindan sonraki parcanin sonuna (d).
                int w1 = Math.Min(chunks.Count - 1, c1 + 1);
                List<ChunkMeta> sub = new List<ChunkMeta>();
                sub.Add(c0 > 0 ? chunks[c0 - 1] : ChunkMeta.CreateEmpty(PassabilityTuning.EdgeWindowMeters));
                for (int c = c0; c <= w1; c++) sub.Add(chunks[c]);
                CoinReachability.Course course = new CoinReachability.Course(sub, speeds[c0]);
                float lead = sub[0].Length, z0 = lead - PassabilityTuning.EdgeWindowMeters;
                List<CoinReachability.Target> local = new List<CoinReachability.Target>();
                for (int i = first; i < end; i++)
                    local.Add(new CoinReachability.Target(all[i].X, all[i].Y, all[i].Z - start[c0] + lead));
                r.Searches++;
                if (CoinReachability.CanCollect(course, entry[c0], z0, course.Length, local, 0, count)) continue;
                // Tani: tek tek alinamayan coin'ler (a) ya da yalniz birlikte alinamayan grup (b).
                bool any = false;
                for (int i = 0; i < count; i++)
                {
                    r.Searches++;
                    if (CoinReachability.CanCollect(course, entry[c0], z0, course.Length, local, i, 1)) continue;
                    any = true;
                    r.Unreachable++;
                    r.Add("ALINAMAZ", Pattern(chunks[owner[first + i]]), Describe(chunks[owner[first + i]], spots[first + i], speeds[c0], entry[c0]));
                }
                if (!any)
                {
                    r.Inconsistent++;
                    r.Add("GRUP TEK YOLLA ALINAMAZ", Pattern(chunks[c0]), Describe(chunks[c0], spots[first], speeds[c0], entry[c0]) + GroupText(spots, owner, chunks, first, end));
                }
            }
        }

        private static string Pattern(ChunkMeta m)
        {
            return (m.PatternId ?? m.Id) + "/" + m.Coins;
        }

        private static string Describe(ChunkMeta m, CoinSpot s, float v, int entry)
        {
            return m.Id + " [" + Pattern(m) + "] serit " + (s.Lane + s.Shift).ToString("0.00") + " z " + s.Z.ToString("0.0")
                   + " y " + s.Y.ToString("0.00") + " @" + v.ToString("0.0") + " giris " + entry;
        }

        private static string GroupText(List<CoinSpot> spots, List<int> owner, IList<ChunkMeta> chunks, int first, int end)
        {
            StringBuilder sb = new StringBuilder(" grup {");
            for (int i = first; i < end; i++)
                sb.Append((i > first ? "; " : "") + (owner[i] != owner[first] ? "+" : "") + (spots[i].Lane + spots[i].Shift).ToString("0.00") + "@" + spots[i].Z.ToString("0.0") + "/" + spots[i].Y.ToString("0.0"));
            return sb.Append("}").ToString();
        }

        private static void CheckOne(ChunkMeta m, List<CoinSpot> coins, int lane, float v, Report r)
        {
            Check(new[] { m }, new[] { coins }, new[] { lane }, new[] { v }, true, r);
        }

        // ---------------------------------------------------------------- dunyalar

        /// <summary>Oyundaki gibi bir dizi: (parca, coin, giris seridi, hiz).</summary>
        public sealed class Run
        {
            public readonly List<ChunkMeta> Chunks = new List<ChunkMeta>();
            public readonly List<List<CoinSpot>> Coins = new List<List<CoinSpot>>();
            public readonly List<int> Entry = new List<int>();
            public readonly List<float> Speeds = new List<float>();
        }

        /// <summary>WorldStreamer gibi: zone 1 baslangicinda giris parcasi (el yapimi dekor), sonra sequencer.</summary>
        public static Run Sequence(int seed, int startZone, int count)
        {
            Run run = new Run();
            float startMeters = (startZone - 1) * ZoneRules.ZoneMeters;
            float t = 0f, meters = 0f;
            while (meters < startMeters) { meters += Curve.Speed(t) * 0.05f; t += 0.05f; }
            int lane = PlayerTuning.StartLaneIndex, index = 0;
            if (startZone == 1)
            {
                ChunkMeta entry = ChunkLibrary.Entry;
                run.Chunks.Add(entry);
                run.Coins.Add(new List<CoinSpot>(ChunkLibrary.GetDecor(entry.Id).Coins));
                run.Entry.Add(lane);
                run.Speeds.Add(Curve.Speed(t));
                lane = run.Coins[0][run.Coins[0].Count - 1].Lane;
                t += entry.Length / Curve.Speed(t);
                startMeters = entry.Length;
                index = 1;
            }
            PatternComposer composer = new PatternComposer(seed, true, startMeters);
            composer.WagonsEnabled = true;
            ChunkSequencer seq = new ChunkSequencer(composer);
            ChunkMeta prev = null;
            for (int i = 0; i < count; i++, index++)
            {
                float v = Curve.Speed(t);
                int zone = ZoneRules.ZoneAt(composer.Meters);
                ChunkMeta m = seq.Next(prev, v, Curve.Difficulty01(t));
                List<CoinSpot> c = new List<CoinSpot>();
                int last = run.Chunks.Count - 1;
                CoinPath.Build(m, lane, v, unchecked(seed * 486187739 + index), zone, c,
                    last >= 0 ? run.Chunks[last] : null, last >= 0 ? run.Coins[last] : null, last >= 0 ? run.Entry[last] : -1);
                if (!float.IsNaN(CoinPath.PrevTailCutZ) && last >= 0)
                    run.Coins[last].RemoveAll(s => s.Z >= CoinPath.PrevTailCutZ - 1e-3f); // WorldStreamer gibi
                run.Chunks.Add(m);
                run.Coins.Add(c);
                run.Entry.Add(lane);
                run.Speeds.Add(v);
                if (c.Count > 0) lane = c[c.Count - 1].Lane;
                t += m.Length / v;
                prev = m;
            }
            return run;
        }

        // ---------------------------------------------------------------- testler

        // El yapimi katalog (ChunkLibrary): her parca x giris seridi x hiz (dusuk/orta/yuksek) x bolge 1/2+ x 4 coin tohumu;
        // giris parcasi el yapimi dekoruyla (oyunda tek kullanilan dekor).
        [Test]
        public void Library_EveryChunk_EveryEntryLane_LowMidHighSpeed_CoinsReachable()
        {
            Report r = new Report();
            foreach (float v in Speeds)
            {
                for (int lane = 0; lane < 3; lane++)
                {
                    CheckOne(ChunkLibrary.Entry, new List<CoinSpot>(ChunkLibrary.GetDecor(ChunkLibrary.EntryId).Coins), lane, v, r);
                    foreach (ChunkMeta m in ChunkLibrary.All)
                        foreach (int zone in new[] { 1, 2 })
                            for (int seed = 0; seed < 4; seed++)
                                CheckOne(m, CoinPath.Build(m, lane, v, seed, zone), lane, v, r);
                }
            }
            Finish(r, "ChunkLibrary");
        }

        // Oyunun gercek katalogu (PatternComposer kaliplari): bolge 1-6 x hiz (dusuk/orta/yuksek) x bolge basina 24 parca x
        // giris seridi (0, 1, 2).
        [Test]
        public void Composer_EveryZone_LowMidHighSpeed_EveryEntryLane_CoinsReachable()
        {
            Report r = new Report();
            float[] speeds = Speeds;
            for (int s = 0; s < speeds.Length; s++)
            {
                float v = speeds[s];
                float d = Math.Min(1f, s / 2f); // t = 0, Ramp/2, Ramp zorlugu 0 / 0,5 / 1; tavan hiz 1
                for (int zone = 1; zone <= ZoneRules.LoopStartZone; zone++)
                {
                    PatternComposer c = new PatternComposer(1000 + zone * 7 + s, true, (zone - 1) * ZoneRules.ZoneMeters);
                    c.WagonsEnabled = true;
                    for (int i = 0; i < 24; i++)
                    {
                        ChunkMeta m = c.Next(v, d, zone, i);
                        for (int lane = 0; lane < 3; lane++)
                            CheckOne(m, CoinPath.Build(m, lane, v, unchecked(zone * 7919 + i * 31 + lane), zone), lane, v, r);
                    }
                }
            }
            Finish(r, "Composer");
        }

        // Rastgele diziler (parca birlesimleri dahil): 60 tohum x 40 parca; baslangic bolgesi tohuma gore 1-6.
        [Test]
        public void Sequencer_60Seeds_40Chunks_WithJoins_CoinsReachable()
        {
            Report r = new Report();
            for (int seed = 1; seed <= 60; seed++)
            {
                Run run = Sequence(seed, 1 + (seed - 1) % ZoneRules.LoopStartZone, 40);
                Check(run.Chunks, run.Coins, run.Entry, run.Speeds, false, r);
            }
            Finish(r, "Sequencer");
        }

        // Genis tarama (uzun): 300 tohum x 40 parca, ayni kurallar.
        [Test, Explicit("uzun tarama")]
        public void Sequencer_300Seeds_40Chunks_WithJoins_CoinsReachable()
        {
            Report r = new Report();
            for (int seed = 1; seed <= 300; seed++)
            {
                Run run = Sequence(seed, 1 + (seed - 1) % ZoneRules.LoopStartZone, 40);
                Check(run.Chunks, run.Coins, run.Entry, run.Speeds, false, r);
            }
            Finish(r, "Sequencer300");
        }

        // Oyun ici dogrula-ve-buda maliyeti (WorldStreamer cagri bicimi, onceki parca ve coin'leriyle): isinmadan sonra parca
        // basina bellek ayirma ve kurulum suresi. Olcer Profiler.GetMonoUsedSizeLong farki (Unity Mono'da
        // GC.GetAllocatedBytesForCurrentThread 0 doner); GC olan deneme tekrarlanir. Butce: ortalama <= 512 B/parca,
        // p99 <= CoinPath.GuardTimeBudgetMs + 2 ms (sure butcesi asilirsa kalan gruplar silinir: guvenli taraf).
        [Test]
        public void Build_WithPrev_AllocationAndTimeBudget()
        {
            List<Run> runs = new List<Run>();
            for (int seed = 1; seed <= 6; seed++) runs.Add(Sequence(seed, seed, 40));
            List<CoinSpot> into = new List<CoinSpot>(64), prevCopy = new List<CoinSpot>(64);
            Action all = () =>
            {
                foreach (Run run in runs)
                    for (int c = 1; c < run.Chunks.Count; c++)
                    {
                        prevCopy.Clear();
                        prevCopy.AddRange(run.Coins[c - 1]);
                        CoinPath.Build(run.Chunks[c], run.Entry[c], run.Speeds[c], c, 3, into, run.Chunks[c - 1], prevCopy, run.Entry[c - 1]);
                    }
            };
            all(); // isinma
            int builds = 0;
            foreach (Run run in runs) builds += run.Chunks.Count - 1;
            long bytes = -1;
            for (int attempt = 0; attempt < 5 && bytes < 0; attempt++)
            {
                int gc = GC.CollectionCount(0);
                long m0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                all();
                long m1 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                if (GC.CollectionCount(0) == gc) bytes = m1 - m0;
            }
            List<double> ms = new List<double>();
            System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
            foreach (Run run in runs)
                for (int c = 1; c < run.Chunks.Count; c++)
                {
                    prevCopy.Clear();
                    prevCopy.AddRange(run.Coins[c - 1]);
                    sw.Reset();
                    sw.Start();
                    CoinPath.Build(run.Chunks[c], run.Entry[c], run.Speeds[c], c, 3, into, run.Chunks[c - 1], prevCopy, run.Entry[c - 1]);
                    sw.Stop();
                    ms.Add(sw.Elapsed.TotalMilliseconds);
                }
            ms.Sort();
            double p50 = ms[ms.Count / 2], p99 = ms[(int)(ms.Count * 0.99)], max = ms[ms.Count - 1];
            string msg = "[COINREACH] kurulum " + builds + " parca: ayirma " + (bytes < 0 ? "olculemedi (GC)" : (bytes / (double)builds).ToString("0") + " B/parca")
                         + ", sure p50 " + p50.ToString("0.00") + " ms, p99 " + p99.ToString("0.00") + " ms, en cok " + max.ToString("0.00") + " ms";
            TestContext.Out.WriteLine(msg);
            UnityEngine.Debug.Log(msg);
            if (bytes >= 0) Assert.LessOrEqual(bytes / (double)builds, 512.0, msg);
            Assert.LessOrEqual(p99, CoinPath.GuardTimeBudgetMs + 2.0, msg);
        }

        private static void Finish(Report r, string label)
        {
            string s = r.Summary(label);
            TestContext.Out.WriteLine(s);
            UnityEngine.Debug.Log(s);
            Assert.Greater(r.Coins, 500, "orneklem az");
            Assert.AreEqual(0, r.Defects, s);
        }

        // ---------------------------------------------------------------- denetleyici pozitif kontrolleri (mutasyon kalibi)

        private static Run Clean()
        {
            Run run = Sequence(3, 2, 12);
            Report r = new Report();
            Check(run.Chunks, run.Coins, run.Entry, run.Speeds, false, r);
            Assert.AreEqual(0, r.Defects, "temiz dizi: " + r.Summary("temiz"));
            return run;
        }

        // Ilk coin'li engelli parca (dizini).
        private static int FirstObstacleChunkWithCoins(Run run, Func<ChunkMeta, bool> extra)
        {
            for (int c = 0; c < run.Chunks.Count; c++)
                if (run.Chunks[c].Obstacles.Count > 0 && run.Coins[c].Count > 3 && extra(run.Chunks[c])) return c;
            Assert.Fail("uygun parca yok");
            return -1;
        }

        // (i) Bir coin'i Block'un icine tasiyinca: (c) ve (a) yakalar.
        [Test]
        public void Checker_CoinMovedIntoObstacle_Detected()
        {
            Run run = Clean();
            int c = FirstObstacleChunkWithCoins(run, m => Has(m, ObstacleKind.Block));
            ChunkObstacle b = First(run.Chunks[c], ObstacleKind.Block);
            List<CoinSpot> coins = run.Coins[c];
            int k = coins.Count / 2;
            coins[k] = new CoinSpot(b.Lane, 0.5f * (b.ZStart + b.ZEnd), ChunkDecor.CoinY);
            coins.Sort((a, x) => a.Z.CompareTo(x.Z));
            Report r = new Report();
            Check(run.Chunks, run.Coins, run.Entry, run.Speeds, false, r);
            TestContext.Out.WriteLine(r.Summary("mutasyon i"));
            Assert.Greater(r.Inside, 0, r.Summary("mutasyon i"));
            Assert.Greater(r.Unreachable, 0, r.Summary("mutasyon i"));
        }

        // (ii) Yan seride (coin'lerden 6 m uzakta) tek coin: grup boyu kurali yakalar.
        [Test]
        public void Checker_LoneSideCoin_Detected()
        {
            Run run = Clean();
            int c = -1;
            float z = float.NaN;
            for (int k = 0; k < run.Chunks.Count && c < 0; k++)
            {
                z = FreeZ(run.Coins[k], run.Chunks[k].Length);
                if (!float.IsNaN(z)) c = k;
            }
            if (c < 0) Assert.Inconclusive("bos z yok");
            List<CoinSpot> coins = run.Coins[c];
            int lane = coins.Count > 0 && coins[0].Lane == 0 ? 2 : 0;
            coins.Add(new CoinSpot(lane, z, ChunkDecor.CoinY));
            coins.Sort((a, x) => a.Z.CompareTo(x.Z));
            Report r = new Report();
            Check(run.Chunks, run.Coins, run.Entry, run.Speeds, false, r);
            TestContext.Out.WriteLine(r.Summary("mutasyon ii"));
            Assert.Greater(r.Small, 0, r.Summary("mutasyon ii"));
        }

        // (iii) Iki yan seritte 0 -> 2 -> 0 zikzak, coin'ler 2 m arayla (iki serit degisimi 0,35 sn'ye sigmaz): grup tek yolla
        // alinamaz (her coin tek basina alinabilir).
        [Test]
        public void Checker_ZigzagTooTight_Detected()
        {
            ChunkMeta empty = ChunkMeta.CreateEmpty(PassabilityTuning.DefaultChunkLength);
            List<CoinSpot> coins = new List<CoinSpot>
            {
                new CoinSpot(0, 7f, ChunkDecor.CoinY), new CoinSpot(2, 9f, ChunkDecor.CoinY), new CoinSpot(0, 11f, ChunkDecor.CoinY)
            };
            Report r = new Report();
            CheckOne(empty, coins, 0, Speeds[1], r);
            TestContext.Out.WriteLine(r.Summary("mutasyon iii"));
            Assert.AreEqual(1, r.Inconsistent, r.Summary("mutasyon iii"));
            // Pozitif kontrol: ayni uc coin bir seritte ise denetim temiz.
            Report ok = new Report();
            CheckOne(empty, new List<CoinSpot> { new CoinSpot(0, 7f, 1f), new CoinSpot(0, 9f, 1f), new CoinSpot(0, 11f, 1f) }, 2, Speeds[1], ok);
            Assert.AreEqual(0, ok.Defects, ok.Summary("pozitif"));
        }

        private static bool Has(ChunkMeta m, ObstacleKind k)
        {
            foreach (ChunkObstacle o in m.Obstacles) if (o.Kind == k) return true;
            return false;
        }

        private static ChunkObstacle First(ChunkMeta m, ObstacleKind k)
        {
            foreach (ChunkObstacle o in m.Obstacles) if (o.Kind == k) return o;
            throw new InvalidOperationException();
        }

        // Diger coin'lerden > 4 m uzak bir z (parca kenarlarindan 5 m icerde: komsu parcanin coin'ine de uzak); yoksa NaN.
        private static float FreeZ(List<CoinSpot> coins, float length)
        {
            for (float z = 5f; z <= length - 5f; z += 2f)
            {
                bool ok = true;
                foreach (CoinSpot c in coins) if (Math.Abs(c.Z - z) <= 4.5f) ok = false;
                if (ok) return z;
            }
            return float.NaN;
        }
    }
}
