using System;
using System.Collections.Generic;
using System.Diagnostics;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Kalip + kural sistemi. Ana olcum (fuzz): 1000 tohum x 5 biyom x hiz {7,8; 12; 16; 20; 24}
    /// x 80 parca: her ardisik cift tum kanit hizlarinda (ProofSpeeds) IsPairPassable, hava penceresi ihlali 0, EmptyChunk'a dusus
    /// &lt;= %0,5, biyomda tek kalibin payi &lt;= %20, art arda ayni kalip yok. Biyom basina bir test vakasi (sure bolunur).
    /// </summary>
    public class PatternComposerTests
    {
        private const int FuzzSeeds = 1000;
        private const int FuzzChunks = 80;
        private const double MaxFallbackShare = 0.005;
        private const double MaxPatternShare = 0.20;

        private static readonly float[] FuzzSpeeds = { 7.8f, 12f, 16f, 20f, 24f };

        // Biyom vakalari arasinda biriken vagon sayaclari (rapor satiri; vaka sirasi 0..4).
        private static long _wagonTotal, _simTotal, _deathTotal;

        private static float DifficultyFor(float speed)
        {
            float d = (speed - PassabilityTuning.BaseRunSpeed) / (PassabilityTuning.MaxRunSpeed - PassabilityTuning.BaseRunSpeed);
            return d < 0f ? 0f : (d > 1f ? 1f : d);
        }

        // Kirilma: composer gecilemez cift, pencere ihlali, tekrar ya da yedek parcaya fazla dusus uretirse; kalip havuzu
        // bir kalibe yigilirsa (pay > %20). MUTASYON: hava penceresi kontrolu kapatilinca pencere ihlali sayaci > 0.
        // Vagon (WagonsEnabled): guverte inis penceresi ihlali 0 (testin kendi formulu); her vagon parcasi
        // (onceki ve sonraki parcayla) yukseklikli PlayerSim'de tum kanit hizlarinda yasar (geometri imzasina gore tekil).
        // MUTASYON 1 (olculdu): TryGetClearWindow'da Wagon inis penceresi kapatilinca composer
        // BuildSetPiece pencereyi gormez, vagon kalibina 38 m'lik parca secer (izgara uc inisini disarida birakir ama yandan
        // inisle gecilebilir sayar); testin kendi "guverte inis penceresi" kontrolu "parca disinda" ihlalini yakalar -> kirmizi.
        // Ek yakalayici: WagonTests.Rules_EndLandingWindow_ObstacleOrOverflow_Invalid.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void Fuzz_1000Seeds_80Chunks_AllSpeeds(int biome)
        {
            int zone = biome + 1;
            Stopwatch sw = Stopwatch.StartNew();
            long chunks = 0, fallback = 0, patternChunks = 0;
            Dictionary<string, int> share = new Dictionary<string, int>();
            HashSet<float> lengths = new HashSet<float>();
            HashSet<string> simmed = new HashSet<string>();
            long wagonChunks = 0, simRuns = 0;
            List<string> simDeaths = new List<string>();
            foreach (float v in FuzzSpeeds)
            {
                float[] proof = PatternComposer.ProofSpeeds(v);
                float difficulty = DifficultyFor(v);
                for (int seed = 0; seed < FuzzSeeds; seed++)
                {
                    PatternComposer composer = new PatternComposer(seed, true, (zone - 1) * ZoneRules.ZoneMeters);
                    composer.WagonsEnabled = true;
                    ChunkMeta prev = null, before = null;
                    List<string> prevBases = null;
                    for (int i = 0; i < FuzzChunks; i++)
                    {
                        ChunkMeta next = composer.Next(v, difficulty, zone, i);
                        for (int s = 0; s < proof.Length; s++)
                        {
                            if (!PassabilityRules.IsPairPassable(prev, next, proof[s]))
                                Assert.Fail(string.Format("Gecilemez cift: biyom {0} seed {1} adim {2} {3} -> {4} @{5}",
                                    biome, seed, i, prev == null ? "(basi)" : prev.PatternId, next.PatternId, proof[s]));
                            string why = AirWindowViolation(next, proof[s]);
                            if (why != null)
                                Assert.Fail(string.Format("Hava penceresi ihlali: biyom {0} seed {1} adim {2} {3} @{4}: {5}",
                                    biome, seed, i, next.PatternId, proof[s], why));
                            why = DeckLandingViolation(next, proof[s]);
                            if (why != null)
                                Assert.Fail(string.Format("Guverte inis penceresi ihlali: biyom {0} seed {1} adim {2} {3} @{4}: {5}",
                                    biome, seed, i, next.PatternId, proof[s], why));
                        }
                        if (next.Decks.Count > 0) wagonChunks++;
                        if (prev != null && prev.Decks.Count > 0)
                        {
                            List<ChunkMeta> seq = new List<ChunkMeta>();
                            if (before != null) seq.Add(before);
                            seq.Add(prev);
                            seq.Add(next);
                            if (simmed.Add(Signature(seq)))
                            {
                                for (int s = 0; s < proof.Length; s++)
                                {
                                    simRuns++;
                                    if (!PlayerSim.Alive(seq, proof[s]))
                                        simDeaths.Add(string.Format("seed {0} adim {1} {2} @{3}", seed, i - 1, prev.PatternId, proof[s]));
                                }
                            }
                        }
                        lengths.Add(next.Length);
                        chunks++;
                        if (next.Id == ChunkMeta.EmptyId)
                        {
                            fallback++;
                            prevBases = null;
                        }
                        else if (PatternComposer.IsBonus(next))
                        {
                            prevBases = null;
                        }
                        else
                        {
                            patternChunks++;
                            List<string> bases = BaseIds(next);
                            for (int k = 0; k < bases.Count; k++)
                            {
                                if (prevBases != null && prevBases.Contains(bases[k]))
                                    Assert.Fail(string.Format("Art arda ayni kalip: biyom {0} seed {1} adim {2} {3}", biome, seed, i, bases[k]));
                                int n;
                                share.TryGetValue(bases[k], out n);
                                share[bases[k]] = n + 1;
                            }
                            prevBases = bases;
                        }
                        before = prev;
                        prev = next;
                    }
                }
            }
            sw.Stop();

            string top = null;
            int topCount = 0;
            foreach (KeyValuePair<string, int> kv in share)
            {
                if (kv.Value > topCount)
                {
                    topCount = kv.Value;
                    top = kv.Key;
                }
            }
            double fallbackShare = (double)fallback / chunks;
            double topShare = (double)topCount / patternChunks;
            TestContext.Out.WriteLine(string.Format(
                "[FUZZ] biyom {0}: {1} parca, {2:0.00} ms/tohum-hiz, EmptyChunk {3} (%{4:0.000}), en buyuk kalip payi {5} %{6:0.0}, kalip sayisi {7}, uzunluklar [{8}]",
                biome, chunks, sw.Elapsed.TotalMilliseconds / (FuzzSeeds * FuzzSpeeds.Length), fallback, fallbackShare * 100.0,
                top, topShare * 100.0, share.Count, string.Join(",", new List<float>(lengths).ConvertAll(x => x.ToString()).ToArray())));

            TestContext.Out.WriteLine(string.Format("[FUZZ] biyom {0}: vagon parcasi {1}, tekil benzetim {2} kosu, olum {3}",
                biome, wagonChunks, simRuns, simDeaths.Count));
            _wagonTotal += wagonChunks;
            _simTotal += simRuns;
            _deathTotal += simDeaths.Count;
            TestContext.Out.WriteLine(string.Format("[FUZZ] KUMULATIF (biyom 0..{0}): vagon parcasi {1}, tekil benzetim {2} kosu, olum {3}",
                biome, _wagonTotal, _simTotal, _deathTotal));
            if (simDeaths.Count > 0)
                Assert.Fail("vagon benzetiminde olum " + simDeaths.Count + ": " + string.Join(" | ", simDeaths.GetRange(0, Math.Min(10, simDeaths.Count)).ToArray()));
            if (zone >= ZoneRules.WagonMinZone) Assert.Greater(wagonChunks, 0, "vagon hic cikmadi");
            else Assert.AreEqual(0, wagonChunks, "bolge 1'de vagon");
            Assert.LessOrEqual(fallbackShare, MaxFallbackShare, "EmptyChunk'a dusus");
            Assert.LessOrEqual(topShare, MaxPatternShare, "tek kalip payi: " + top);
            foreach (float len in lengths)
                Assert.IsTrue(len == 19f || len == 38f || len == 57f, "parca uzunlugu " + len);
        }

        // Test icindeki bagimsiz pencere kontrolu (PassabilityRules'a guvenmeden): kayitli + hizdaki pencereler.
        private static string AirWindowViolation(ChunkMeta c, float speed)
        {
            List<AirWindow> windows = new List<AirWindow>(c.AirWindows);
            for (int i = 0; i < c.Obstacles.Count; i++)
            {
                AirWindow w;
                if (PassabilityRules.TryGetClearWindow(c.Obstacles[i], speed, out w)) windows.Add(w);
            }
            for (int k = 0; k < windows.Count; k++)
            {
                AirWindow w = windows[k];
                if (w.ZEnd > c.Length + 1e-3f) return "pencere [" + w.ZStart + "," + w.ZEnd + "] parca disinda";
                for (int i = 0; i < c.Obstacles.Count; i++)
                {
                    ChunkObstacle o = c.Obstacles[i];
                    if (o.ZStart < w.ZEnd - 1e-3f && o.ZEnd > w.ZStart + 1e-3f)
                        return o.Kind + " z " + o.ZStart + " pencere [" + w.ZStart + "," + w.ZEnd + "] icinde";
                }
            }
            return null;
        }

        // Testin kendi guverte inis penceresi (kural koduna guvenmeden): rampasiz uc ZEnd'den
        // ZEnd + v (sqrt(2 x 2,5 / 9,81) + 0,5) + 3'e dek parca icinde ve (tum seritlerde) engelsiz.
        private static string DeckLandingViolation(ChunkMeta c, float speed)
        {
            double drop = Math.Sqrt(2.0 * 2.5 / 9.81);
            for (int i = 0; i < c.Obstacles.Count; i++)
            {
                ChunkObstacle o = c.Obstacles[i];
                if (o.Kind != ObstacleKind.Wagon || (o.Flags & ObstacleFlags.RampBack) != 0) continue;
                float end = (float)(o.ZEnd + speed * (drop + 0.5) + 3.0);
                if (end > c.Length + 1e-3f) return "vagon ucu " + o.ZEnd + " inis " + end + " parca (" + c.Length + ") disinda";
                for (int j = 0; j < c.Obstacles.Count; j++)
                {
                    ChunkObstacle p = c.Obstacles[j];
                    if (j != i && p.ZStart < end - 1e-3f && p.ZEnd > o.ZEnd + 1e-3f)
                        return p.Kind + " z " + p.ZStart + " inis [" + o.ZEnd + "," + end + "] icinde";
                }
            }
            return null;
        }

        private static string Signature(List<ChunkMeta> seq)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (ChunkMeta c in seq)
            {
                sb.Append(c.Length.ToString("R")).Append('[');
                foreach (ChunkObstacle o in c.Obstacles)
                    sb.Append((int)o.Kind).Append(':').Append(o.Lane).Append('>').Append(o.ToLane).Append('@')
                      .Append(o.ZStart.ToString("R")).Append('-').Append(o.ZEnd.ToString("R")).Append('/').Append(o.Flags)
                      .Append('/').Append(o.TriggerDistance.ToString("R")).Append(';');
                sb.Append(']');
            }
            return sb.ToString();
        }

        private static List<string> BaseIds(ChunkMeta c)
        {
            List<string> result = new List<string>();
            string[] parts = c.PatternId.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i];
                int tilde = id.IndexOf('~');
                result.Add(tilde >= 0 ? id.Substring(0, tilde) : id);
            }
            return result;
        }

        // Tam gecmisli kanit: composer ciktisi IsPassableAfter (3 parca geriye) ile de gecilebilir.
        // Kirilma: composer yalniz son parcaya bakarsa hizli kosuda zincir ihlali kacar.
        [Test]
        public void Composer_200Seeds_PassableWithFullHistory()
        {
            foreach (float v in new[] { 16f, 20f, 24f })
            {
                for (int biome = 0; biome < ZoneRules.BiomeCount; biome++)
                {
                    for (int seed = 0; seed < 200; seed++)
                    {
                        PatternComposer c = new PatternComposer(seed, true, biome * ZoneRules.ZoneMeters);
                        List<ChunkMeta> history = new List<ChunkMeta>();
                        for (int i = 0; i < FuzzChunks; i++)
                        {
                            ChunkMeta next = c.Next(v, DifficultyFor(v), biome + 1, i);
                            foreach (float s in PatternComposer.ProofSpeeds(v))
                                if (!PassabilityRules.IsPassableAfter(history, next, s))
                                    Assert.Fail("biyom " + biome + " seed " + seed + " adim " + i + " " + next.PatternId + " @" + s);
                            history.Add(next);
                            if (history.Count > PatternComposer.HistoryDepth) history.RemoveAt(0);
                        }
                    }
                }
            }
        }

        // Determinizm: ayni tohum = ayni dunya; farkli tohumlar farkli.
        [Test]
        public void Composer_SameSeed_SameWorld_DifferentSeedsDiffer()
        {
            List<string> a = Run(42, 200), b = Run(42, 200);
            CollectionAssert.AreEqual(a, b);
            bool differ = false;
            for (int seed = 1; seed <= 10 && !differ; seed++)
                differ = !string.Join("|", Run(seed, 200).ToArray()).Equals(string.Join("|", a.ToArray()));
            Assert.IsTrue(differ);
        }

        private static List<string> Run(int seed, int count)
        {
            PatternComposer c = new PatternComposer(seed);
            DifficultyCurve curve = new DifficultyCurve(PassabilityTuning.BaseRunSpeed, PassabilityTuning.MaxRunSpeed, DifficultyCurve.DefaultRampSeconds);
            List<string> ids = new List<string>();
            float t = 0f;
            for (int i = 0; i < count; i++)
            {
                float v = curve.Speed(t);
                ChunkMeta m = c.Next(v, curve.Difficulty01(t));
                ids.Add(m.Id + "@" + m.Length);
                t += m.Length / v;
            }
            return ids;
        }

        // Bolge kurallari: bolge 1'de tier <= 1; bolge basindaki ilk 2 parca tier 0 ve ogretici kalip (uygunsa);
        // yeni turler yalniz acildiklari bolgeden itibaren; Drop en cok 3 parcada bir, bolge basinda yok;
        // T2'den sonra T2 yok.
        // Kirilma: MaxTier, ogretici, acilis bolgesi, Drop araligi ya da dalga kurali bozulursa.
        [Test]
        public void Composer_ZoneRules_TierTutorialUnlockDropAndWave()
        {
            int tutorialHits = 0, hardAfterHard = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                ChunkMeta prev = null;
                int zone = 0, chunkInZone = 0, lastDrop = -100, index = 0;
                while (c.Meters < 6f * ZoneRules.ZoneMeters)
                {
                    int z = ZoneRules.ZoneAt(c.Meters);
                    if (z != zone) { zone = z; chunkInZone = 0; }
                    float v = PassabilityTuning.BaseRunSpeed + zone;
                    ChunkMeta m = c.Next(v, 0.8f);

                    Assert.LessOrEqual(m.Tier, ZoneRules.MaxTier(zone), "bolge " + zone);
                    bool hasDrop = false;
                    foreach (ChunkObstacle o in m.Obstacles)
                    {
                        Assert.LessOrEqual(ZoneRules.UnlockZone(o.Kind), zone, o.Kind + " bolge " + zone);
                        if (o.Kind == ObstacleKind.Drop) hasDrop = true;
                    }
                    if (hasDrop)
                    {
                        Assert.GreaterOrEqual(chunkInZone, ZoneRules.DropZoneStartFreeChunks, "bolge basinda Drop");
                        Assert.GreaterOrEqual(index - lastDrop, ZoneRules.DropMinGap(zone), "Drop araligi");
                        lastDrop = index;
                    }
                    if (chunkInZone < ZoneRules.ZoneStartCalmChunks)
                    {
                        Assert.AreEqual(0, m.Tier, "bolge basi tier 0, bolge " + zone);
                        IReadOnlyList<Phrase> tut = PatternLibrary.Tutorials(ZoneRules.BiomeOfZone(zone));
                        if (chunkInZone < tut.Count && m.PatternId.StartsWith(tut[chunkInZone].Id, StringComparison.Ordinal))
                            tutorialHits++;
                    }
                    if (prev != null && prev.Tier == ChunkMeta.MaxTier && m.Tier == ChunkMeta.MaxTier) hardAfterHard++;
                    prev = m;
                    chunkInZone++;
                    index++;
                }
            }
            TestContext.Out.WriteLine("[BOLGE] ogretici kalip " + tutorialHits + ", art arda T2 " + hardAfterHard);
            Assert.Greater(tutorialHits, 200 * 4, "ogretici kaliplar cikmiyor");
            Assert.AreEqual(0, hardAfterHard);
        }

        // Dongu (bolge 6+): biyom kaliplari karisik ve tier 2 payi ilk geciste ayni biyomdan yuksek.
        // Kirilma: dongude biyom maskesi uygulanirsa ya da tier 2 artisi kaldirilirsa.
        [Test]
        public void Composer_Loop_MixesBiomes_AndRaisesTier2()
        {
            int t2First = 0, t2Loop = 0, nFirst = 0, nLoop = 0;
            HashSet<string> loopPrefixes = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++)
            {
                PatternComposer first = new PatternComposer(seed, false, 600f);
                PatternComposer loop = new PatternComposer(seed, false, 3600f);
                for (int i = 0; i < 60; i++)
                {
                    ChunkMeta a = first.Next(16f, 0.5f, 2, i + 2);
                    ChunkMeta b = loop.Next(16f, 0.5f, 7, i + 2);
                    nFirst++;
                    nLoop++;
                    if (a.Tier == 2) t2First++;
                    if (b.Tier == 2) t2Loop++;
                    if (b.PatternId.Length > 2 && b.PatternId[0] == 'B') loopPrefixes.Add(b.PatternId.Substring(0, 2));
                }
            }
            TestContext.Out.WriteLine("[DONGU] tier 2 payi ilk gecis %" + (100.0 * t2First / nFirst).ToString("0.0") +
                ", dongu %" + (100.0 * t2Loop / nLoop).ToString("0.0") + ", dongude biyom kaliplari: " + string.Join(",", new List<string>(loopPrefixes).ToArray()));
            Assert.Greater(t2Loop, t2First);
            Assert.GreaterOrEqual(loopPrefixes.Count, 3, "dongude biyom kaliplari karisik degil");
        }

        // Bonus parcasi engelsiz ve kalipsiz (set-piece ile ayni parcada olamaz); Rainbow 38 m.
        [Test]
        public void Composer_BonusChunks_AreEmptyAndSeparateFromSetPieces()
        {
            int bonus = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                while (c.Meters < 5f * ZoneRules.ZoneMeters)
                {
                    ChunkMeta m = c.Next(18f, 0.6f);
                    if (!PatternComposer.IsBonus(m)) continue;
                    bonus++;
                    Assert.AreEqual(0, m.Obstacles.Count);
                    Assert.AreEqual(c.LastEvents.Bonus.ToString(), m.PatternId);
                    Assert.AreEqual(c.LastEvents.Bonus == BonusKind.RainbowBridge ? 38f : 19f, m.Length);
                }
            }
            Assert.Greater(bonus, 0);
        }

        // Kalip havuzu yapisi: ortak 12 (yalniz Block/Low/High), biyom basina 6-8 kalip, ~45 toplam; acilis bolgesi
        // ve tier ust siniri; standart kalip [5, 14] penceresine sigar; ayna/kaydirma dogru; Slalom araligi.
        [Test]
        public void Library_Structure_Variants_AndSlalomSpacing()
        {
            int common = 0, regular = 0;
            int[] perBiome = new int[ZoneRules.BiomeCount];
            foreach (Phrase p in PatternLibrary.All)
            {
                foreach (PhraseItem it in p.Items)
                    Assert.LessOrEqual(ZoneRules.UnlockZone(it.Kind), p.MinZone, p.Id);
                if (!p.SetPiece)
                    Assert.LessOrEqual(p.Length, PassabilityTuning.PhraseWindowEnd - PassabilityTuning.PhraseWindowStart, p.Id);
                if (p.Tutorial)
                {
                    Assert.AreEqual(0, p.Tier, p.Id);
                    continue;
                }
                bool wagon = false;
                foreach (PhraseItem it in p.Items) if (it.Kind == ObstacleKind.Wagon) wagon = true;
                if (wagon)
                {
                    // Vagon kaliplari biyomlar arasi ortak set-piece'tir (WagonTests); biyom sayimina girmez.
                    Assert.IsTrue(p.SetPiece, p.Id);
                    continue;
                }
                bool tall = false;
                foreach (PhraseItem it in p.Items) if ((it.Flags & ObstacleFlags.Tall) != 0) tall = true;
                if (tall)
                {
                    // Uzun barikat kaliplari biyomdan bagimsiz (tek gorsel) ve bolge 2+ ortak; biyom sayimina girmez (TallBarrierTests).
                    continue;
                }
                if (p.JumpRhythm)
                {
                    // Ziplama ritmi kaliplari da biyomlar arasi ortak set-piece'tir (CoinChoreographyTests); biyom sayimina girmez.
                    Assert.IsTrue(p.SetPiece, p.Id);
                    continue;
                }
                regular++;
                if (p.BiomeMask == PatternLibrary.AllBiomesMask)
                {
                    common++;
                    foreach (PhraseItem it in p.Items)
                        Assert.IsTrue(it.Kind == ObstacleKind.Block || it.Kind == ObstacleKind.Low || it.Kind == ObstacleKind.High, p.Id);
                }
                else
                {
                    for (int b = 0; b < ZoneRules.BiomeCount; b++) if (p.InBiome(b)) perBiome[b]++;
                }
            }
            Assert.AreEqual(12, common);
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Assert.GreaterOrEqual(perBiome[b], 6, "biyom " + b);
                Assert.LessOrEqual(perBiome[b], 8, "biyom " + b);
                if (b > 0) Assert.AreEqual(2, PatternLibrary.Tutorials(b).Count, "biyom " + b + " ogretici");
            }
            Assert.GreaterOrEqual(regular, 40);

            // Ayna ve kaydirma.
            Phrase hop = Find("C06_CubeHop");
            IReadOnlyList<Phrase> vars = PatternLibrary.Variants(hop);
            Assert.AreSame(hop, vars[0]);
            Phrase mirror = null;
            foreach (Phrase v in vars) if (v.Id == hop.Id + "~m") mirror = v;
            Assert.IsNotNull(mirror);
            for (int i = 0; i < hop.Items.Count; i++)
                Assert.AreEqual(2 - hop.Items[i].Lane, mirror.Items[i].Lane);
            Assert.IsNull(hop.Shifted(-1), "serit 0'daki Block sola kayamaz");
            Phrase cube = Find("C01_Cube");
            Assert.AreEqual(0, cube.Shifted(-1).Items[0].Lane);
            Assert.AreEqual(2, cube.Shifted(1).Items[0].Lane);
            Assert.AreEqual(3, PatternLibrary.Variants(cube).Count, "C01: orta, sol, sag (ayna tekrar)");

            // Slalom: ayni seritte ardisik Block arasi >= v_hi (Switch + React).
            Phrase slalom = Find("B5_SlalomSprint");
            for (int i = 0; i < slalom.Items.Count; i++)
            {
                for (int j = i + 1; j < slalom.Items.Count; j++)
                {
                    if (slalom.Items[i].Lane != slalom.Items[j].Lane) continue;
                    float gap = slalom.Items[j].Z - slalom.Items[i].ZEnd;
                    Assert.GreaterOrEqual(gap, PassabilityTuning.VHi * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds) - 1e-3f);
                    break;
                }
            }
        }

        private static Phrase Find(string id)
        {
            foreach (Phrase p in PatternLibrary.All) if (p.Id == id) return p;
            Assert.Fail("kalip yok: " + id);
            return null;
        }

        // ChunkSequencer kalip modu: degisken uzunluk, her cift gecilebilir; havuz modu degismedi.
        [Test]
        public void Sequencer_ComposerMode_VariableLength_Passable()
        {
            HashSet<float> lengths = new HashSet<float>();
            for (int seed = 0; seed < 50; seed++)
            {
                ChunkSequencer s = new ChunkSequencer(new PatternComposer(seed));
                Assert.IsNotNull(s.Composer);
                ChunkMeta prev = null;
                for (int i = 0; i < 200; i++)
                {
                    float v = 12f + i * 0.06f;
                    ChunkMeta next = s.Next(prev, v, i / 199f);
                    Assert.IsTrue(PassabilityRules.IsPairPassable(prev, next, v), "seed " + seed + " adim " + i);
                    lengths.Add(next.Length);
                    prev = next;
                }
            }
            Assert.IsTrue(lengths.Contains(19f));
            Assert.IsTrue(lengths.Contains(38f) || lengths.Contains(57f), "set-piece uzunlugu yok");
            Assert.IsNull(new ChunkSequencer(1, ChunkLibrary.All).Composer);
        }
    }
}
