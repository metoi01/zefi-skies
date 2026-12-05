using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Kalip + kural ile parca uretici. System.Random(seed): ayni tohum + ayni cagri dizisi = ayni dunya.
    ///  - Standart parca 19 m: [5, 14] penceresine 1-2 kalip; iki kalip arasi &gt;= v_max x ReactSeconds.
    ///  - Set-piece: kalip parcanin tamamidir; uzunluk 38 ya da 57 m (kalip ve hava pencereleri sigmali); ziplama ritmi
    ///    kaliplarinda (Phrase.JumpRhythm) satir z'leri en yuksek kanit hizindan olceklenir;
    ///    bolge basina set-piece metre butcesi ZoneRules.SetPieceBudgetMeters (ogreticiler dahil); set-piece bolge
    ///    kapisini asmaz (sigmazsa siradaki kalip).
    ///  - Kanit: her aday ProofSpeeds(v) hizlarinin HEPSINDE PassabilityRules.IsPassableAfter (gecmis parcalarla)
    ///    true olmali; degilse sonraki varyant/kalip denenir; en sonda EmptyChunk.
    ///  - Yogunluk dalgasi: tier 2'den sonra tier 2 yok (son care haric), tier 0 agirligi x3; bolge basinda ilk
    ///    2 parca tier 0 ve yeni mekanigin ogretici kalibi; bolge 1'de tier &lt;= 1; dongude tier 2 payi artar.
    ///  - Olaylar (ZoneEventSchedule): bonus parcasi engelsizdir (Coin Rain/Fever Gate 19 m, Rainbow Bridge 38 m);
    ///    set-piece ile bonus ayni parcada olmaz; Drop kaliplari yalniz ZoneRules.DropAllowed iken; bolge 1'de kosunun
    ///    ilk Drop'u PatternLibrary.DropTutorial (ilk 250 m'den sonra, tier 0, tek serit).
    ///  - Art arda parcalar ortak temel kalip (BaseId) paylasmaz.
    ///  - Vagon (yuksek rota; WagonsEnabled iken): bolge 2'de (ilk gecis) parca &gt;= ZoneRules.WagonTutorialMinChunk'ta once
    ///    PatternLibrary.WagonTutorial (set-piece butcesinden); o kabul edilene dek bolge 2'de baska vagon kalibi yok.
    /// MovingBlock/SwingBar TriggerDistance'i ve ChunkMeta.AirWindows en yuksek kanit hizinda hesaplanir.
    /// Bellek: adaylar ic karalama ChunkMeta'sinda ve yeniden kullanilan tamponlarda kurulur; Next yalniz donen
    /// parcayi (ChunkMeta + engel/pencere dizileri) ayirir.
    /// </summary>
    public sealed class PatternComposer
    {
        /// <summary>Eylem kurallari icin tutulan gecmis parca sayisi (24 m/sn'de zincir 34 m &lt; 2 x 19).</summary>
        public const int HistoryDepth = 4;

        /// <summary>Bonus parcalarinin Id oneki.</summary>
        public const string BonusIdPrefix = "Bonus_";

        private const double MinWeight = 0.05;
        private const float PlacementStep = PassabilityTuning.GridStepMeters * 2f;
        private const float SpeedEps = 1e-3f;

        private readonly Random _random;
        private readonly ZoneEventSchedule _events;
        private readonly List<ChunkMeta> _history = new List<ChunkMeta>(HistoryDepth + 1);
        private readonly HashSet<string> _lastBases = new HashSet<string>();
        private readonly float[] _speeds = new float[3];
        private int _speedCount;

        // Yeniden kullanilan tamponlar (Next basina ayirma yok).
        private readonly List<Phrase> _candidates = new List<Phrase>();
        private readonly List<double> _weights = new List<double>();
        private readonly List<Phrase> _lastResort = new List<Phrase>();
        private readonly List<ChunkObstacle> _obsBuffer = new List<ChunkObstacle>(16);
        private readonly List<AirWindow> _windowBuffer = new List<AirWindow>(4);
        private readonly ChunkMeta _scratch = new ChunkMeta();
        private readonly Dictionary<Phrase, Dictionary<Phrase, string[]>> _pairIds = new Dictionary<Phrase, Dictionary<Phrase, string[]>>();
        private readonly ChunkMeta[] _bonusChunks = new ChunkMeta[4 * ZoneRules.BiomeCount];

        private int _prevTier = -1;
        private int _sinceDrop = 1 << 20;
        private bool _dropTaught;
        private bool _wagonTaught;
        private bool _wagonsAllowed;
        private float _setPieceReserve;
        private int _autoZone = -1;
        private int _autoChunkInZone;
        private int _budgetZone = -1;
        private int _zone = 1;
        private float _setPieceMetersInZone;

        /// <summary>Hicbir aday uygun degilse donen, her zaman gecilebilir yedek parca (19 m).</summary>
        public ChunkMeta EmptyChunk { get; private set; }

        /// <summary>Uretilen parcalarin toplam uzunlugu + baslangic (sonraki parcanin basi, m).</summary>
        public float Meters { get; private set; }

        public int ChunkCount { get; private set; }
        public int FallbackCount { get; private set; }

        /// <summary>Son parcanin olay karari.</summary>
        public ChunkEvents LastEvents { get; private set; }

        /// <summary>Fever suruyor mu (Fever Gate cikmaz). Oyun durumundan beslenir.</summary>
        public bool FeverActive { get; set; }

        /// <summary>
        /// Vagon kaliplari (ObstacleKind.Wagon) ve ziplama ritmi kaliplari (Phrase.JumpRhythm) uretilsin mi? Varsayilan false: dunya katmani (WagonFactory, GroundField
        /// besleme, oyuncu zemini) gelene dek eski dunya birebir ayni kalir (false iken rastgele dizi de degismez).
        /// GameWiring.WireWagons vagon dunyasini bagladiginda true yapar.
        /// </summary>
        public bool WagonsEnabled { get; set; }

        public IReadOnlyList<ChunkMeta> History { get { return _history; } }

        /// <param name="bonusEvents">false: bonus/Gem/hediye olaylari yok (yalniz kaliplar).</param>
        /// <param name="startMeters">Ilk uretilecek parcanin kosu mesafesi (bolge ve "ilk 300 m" icin).</param>
        public PatternComposer(int seed, bool bonusEvents = true, float startMeters = 0f)
        {
            _random = new Random(seed);
            _events = bonusEvents ? new ZoneEventSchedule(seed) : null;
            EmptyChunk = ChunkMeta.CreateEmpty(PassabilityTuning.DefaultChunkLength);
            Meters = startMeters;
        }

        /// <summary>
        /// Kanit hizlari (tekrarsiz, artan): v_lo, v ve oyunda olusabilen en yuksek hiz. BoostPad yalniz v &lt;= 20'de
        /// hiz verir: v &lt;= BoostMaxSpeed ise min(1,3 v, v_hi), degilse kosu tavani MaxRunSpeed (24).
        /// </summary>
        public static float[] ProofSpeeds(float speed)
        {
            float[] buffer = new float[3];
            int n = FillProofSpeeds(speed, buffer);
            float[] result = new float[n];
            Array.Copy(buffer, result, n);
            return result;
        }

        private static int FillProofSpeeds(float speed, float[] into)
        {
            float lo = Math.Min(PassabilityTuning.VLo, speed);
            float hi = speed <= PassabilityTuning.BoostMaxSpeed
                ? Math.Min(speed * PassabilityTuning.BoostFactor, PassabilityTuning.VHi)
                : PassabilityTuning.MaxRunSpeed;
            if (hi < speed) hi = speed;
            int n = 0;
            into[n++] = lo;
            if (speed > lo + SpeedEps) into[n++] = speed;
            if (hi > speed + SpeedEps) into[n++] = hi;
            return n;
        }

        /// <summary>Bolge ve bolge ici sira Meters'tan hesaplanir.</summary>
        public ChunkMeta Next(float speed, float difficulty01)
        {
            int zone = ZoneRules.ZoneAt(Meters);
            if (zone != _autoZone)
            {
                _autoZone = zone;
                _autoChunkInZone = 0;
            }
            ChunkMeta c = Next(speed, difficulty01, zone, _autoChunkInZone);
            _autoChunkInZone++;
            return c;
        }

        /// <summary>Acik bolge (1 tabanli) ve bolge ici parca sirasiyla uretir. Donen parca icin tum kanit
        /// hizlarinda IsPassableAfter(onceki gecmis, sonuc) true'dur.</summary>
        public ChunkMeta Next(float speed, float difficulty01, int zone, int chunkInZone)
        {
            if (!(speed > 0f)) throw new ArgumentOutOfRangeException("speed", "Hiz > 0 olmali.");
            if (zone < 1) throw new ArgumentOutOfRangeException("zone");
            float difficulty = ClampDifficulty(difficulty01);
            _zone = zone;
            _speedCount = FillProofSpeeds(speed, _speeds);
            int biome = ZoneRules.BiomeOfZone(zone);
            if (zone != _budgetZone)
            {
                _budgetZone = zone;
                _setPieceMetersInZone = 0f;
            }

            ChunkEvents events = _events != null
                ? _events.Next(zone, chunkInZone, Meters, speed, FeverActive)
                : new ChunkEvents();
            LastEvents = events;

            ChunkMeta result;
            if (events.Bonus != BonusKind.None)
            {
                result = CachedBonusChunk(events.Bonus, biome);
                Accept(result, null, null, false);
                return result;
            }

            bool calm = events.Calm || chunkInZone < ZoneRules.ZoneStartCalmChunks;
            bool dropAllowed = ZoneRules.DropAllowed(zone, chunkInZone, _sinceDrop, Meters);
            int maxTier = calm ? 0 : ZoneRules.MaxTier(zone);

            // Bolge 1'de kosunun ilk Drop'u ogretici kaliptir (tek Drop, tier 0); o kabul edilene dek baska Drop kalibi yok.
            bool dropTutorialPending = zone == 1 && !_dropTaught;
            if (dropTutorialPending && dropAllowed)
            {
                Phrase tut = PatternLibrary.DropTutorial;
                if (!_lastBases.Contains(tut.BaseId) && TryPhrase(tut, null, biome))
                {
                    _dropTaught = true;
                    return AcceptScratch(tut, null, true);
                }
            }
            if (dropTutorialPending) dropAllowed = false;

            // Bolge 2'de kosunun ilk vagonu ogretici kaliptir (sakin bolge basindan sonra); o kabul edilene dek baska vagon yok.
            bool wagonTutorialPending = WagonsEnabled && zone == ZoneRules.WagonMinZone && !_wagonTaught;
            _wagonsAllowed = WagonsEnabled && !wagonTutorialPending;
            // Ogretici bekliyorken set-piece butcesinde ona (57 m) yer ayrilir; diger set-piece'ler onun yerini yiyemez.
            _setPieceReserve = wagonTutorialPending ? PassabilityTuning.SetPieceLengthLong : 0f;
            if (wagonTutorialPending && chunkInZone >= ZoneRules.WagonTutorialMinChunk)
            {
                Phrase tut = PatternLibrary.WagonTutorial;
                if (!_lastBases.Contains(tut.BaseId) && TryPhrase(tut, null, biome))
                {
                    _wagonTaught = true;
                    return AcceptScratch(tut, null, false);
                }
            }

            // Bolge basi: yeni mekanigin ogretici kalibi (ilk gecis; dongude yeni mekanik yok).
            if (chunkInZone < ZoneRules.ZoneStartCalmChunks && !ZoneRules.IsLoop(zone))
            {
                IReadOnlyList<Phrase> tutorials = PatternLibrary.Tutorials(biome);
                if (chunkInZone < tutorials.Count)
                {
                    Phrase tut = tutorials[chunkInZone];
                    if (!_lastBases.Contains(tut.BaseId) && TryPhrase(tut, null, biome))
                        return AcceptScratch(tut, null, false);
                }
            }

            List<Phrase> candidates = _candidates;
            List<double> weights = _weights;
            candidates.Clear();
            weights.Clear();
            _lastResort.Clear();
            bool afterHard = _prevTier == ChunkMeta.MaxTier;
            bool loop = ZoneRules.IsLoop(zone);
            bool setPieceRoom = _setPieceMetersInZone + PassabilityTuning.SetPieceLengthShort + _setPieceReserve
                                <= ZoneRules.SetPieceBudgetMeters + 1e-3f;
            Phrase[] all = PatternLibrary.All;
            double w0 = 0.0, w2 = 0.0, total = 0.0;
            for (int i = 0; i < all.Length; i++)
            {
                Phrase p = all[i];
                if (!Eligible(p, zone, biome, loop, maxTier, dropAllowed)) continue;
                if (p.SetPiece && !setPieceRoom) continue;
                if (afterHard && p.Tier == ChunkMeta.MaxTier)
                {
                    _lastResort.Add(p);
                    continue;
                }
                double w = ChunkSequencer.TierWeight(p.Tier, difficulty);
                if (w < MinWeight) w = MinWeight;
                if (afterHard && p.Tier == ChunkMeta.MinTier) w *= ChunkSequencer.BreatherTier0Boost;
                candidates.Add(p);
                weights.Add(w);
                if (p.Tier == ChunkMeta.MaxTier) w2 += w; else w0 += w;
                total += w;
            }

            // Dongu: tier 2 secim payi +%10/dongu (en cok %55).
            if (loop && w2 > 0.0 && w0 > 0.0)
            {
                double baseShare = w2 / total;
                double target = ZoneRules.Tier2Share(baseShare, zone);
                if (target > baseShare)
                {
                    double f = target * w0 / (w2 * (1.0 - target));
                    total = 0.0;
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        if (candidates[i].Tier == ChunkMeta.MaxTier) weights[i] *= f;
                        total += weights[i];
                    }
                }
            }

            while (candidates.Count > 0)
            {
                double pick = _random.NextDouble() * total;
                int index = candidates.Count - 1;
                double acc = 0.0;
                for (int i = 0; i < candidates.Count; i++)
                {
                    acc += weights[i];
                    if (pick < acc)
                    {
                        index = i;
                        break;
                    }
                }

                Phrase chosen = candidates[index];
                total -= weights[index];
                candidates.RemoveAt(index);
                weights.RemoveAt(index);

                Phrase second = null;
                if (!chosen.SetPiece && _random.NextDouble() < difficulty)
                    second = PickSecond(chosen, candidates, weights);

                if (second != null && TryPhrase(chosen, second, biome))
                    return AcceptScratch(chosen, second, ContainsDrop(chosen) || ContainsDrop(second));
                if (TryPhrase(chosen, null, biome))
                    return AcceptScratch(chosen, null, ContainsDrop(chosen));
            }

            // Son care: art arda zor parca (bos yedekten iyidir).
            for (int i = 0; i < _lastResort.Count; i++)
            {
                if (TryPhrase(_lastResort[i], null, biome))
                    return AcceptScratch(_lastResort[i], null, ContainsDrop(_lastResort[i]));
            }

            FallbackCount++;
            Accept(EmptyChunk, null, null, false);
            return EmptyChunk;
        }

        /// <summary>Bonus parcasi: engelsiz (Coin Rain/Fever Gate 19 m, Rainbow Bridge 38 m).</summary>
        public static ChunkMeta BonusChunk(BonusKind kind, int biome, int zone)
        {
            float length = kind == BonusKind.RainbowBridge ? ZoneRules.RainbowBridgeLength : PassabilityTuning.DefaultChunkLength;
            string id = BonusIdPrefix + kind;
            return new ChunkMeta(id, length, new ChunkObstacle[0], 0, biome, ZoneRules.BonusMinZone(kind), null, kind.ToString());
        }

        public static bool IsBonus(ChunkMeta chunk)
        {
            return chunk != null && chunk.Id.StartsWith(BonusIdPrefix, StringComparison.Ordinal);
        }

        // Bonus parcalari degismez ve engelsiz: tur x biyom basina bir kez kurulur.
        private ChunkMeta CachedBonusChunk(BonusKind kind, int biome)
        {
            int key = (int)kind * ZoneRules.BiomeCount + biome;
            return _bonusChunks[key] ?? (_bonusChunks[key] = BonusChunk(kind, biome, ZoneRules.BonusMinZone(kind)));
        }

        private bool Eligible(Phrase p, int zone, int biome, bool loop, int maxTier, bool dropAllowed)
        {
            if (p.Tutorial) return false;
            if (p.MinZone > zone || p.Tier > maxTier) return false;
            if (!loop && !p.InBiome(biome)) return false;
            if (!dropAllowed && ContainsDrop(p)) return false;
            if (!_wagonsAllowed && ContainsWagon(p)) return false;
            if (!WagonsEnabled && p.JumpRhythm) return false; // ziplama ritmi de yeni dunya katmaninda; kapaliyken eski dunya birebir
            if (!WagonsEnabled && ContainsTall(p)) return false; // uzun barikat da yeni dunya katmaninda
            return !_lastBases.Contains(p.BaseId);
        }

        // Ikinci kalip: standart, tier'i birinciden yuksek olmayan, Drop'u birinciyle birlikte iki kez olmayan bir aday.
        private Phrase PickSecond(Phrase first, List<Phrase> candidates, List<double> weights)
        {
            double total = 0.0;
            for (int i = 0; i < candidates.Count; i++)
                if (SecondOk(first, candidates[i])) total += weights[i];
            if (total <= 0.0) return null;
            double pick = _random.NextDouble() * total, acc = 0.0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!SecondOk(first, candidates[i])) continue;
                acc += weights[i];
                if (pick < acc) return candidates[i];
            }
            return null;
        }

        private static bool SecondOk(Phrase first, Phrase p)
        {
            return !p.SetPiece && p.Tier <= first.Tier && p.BaseId != first.BaseId && !(ContainsDrop(first) && ContainsDrop(p));
        }

        // Kalibin (ve varsa ikinci kalibin) varyantlarini rastgele sirayla dener; ilk kanitlanan aday _scratch'ta kalir.
        private bool TryPhrase(Phrase first, Phrase second, int biome)
        {
            IReadOnlyList<Phrase> v1 = PatternLibrary.Variants(first);
            int start = _random.Next(v1.Count);
            for (int k = 0; k < v1.Count; k++)
            {
                Phrase a = v1[(start + k) % v1.Count];
                bool built = first.SetPiece ? BuildSetPiece(a, biome) : BuildStandard(a, second, biome);
                if (built && Proven(_scratch)) return true;
            }
            return false;
        }

        private bool BuildSetPiece(Phrase p, int biome)
        {
            float vMax = _speeds[_speedCount - 1];
            float end = 0f;
            _obsBuffer.Clear();
            for (int i = 0; i < p.Items.Count; i++)
            {
                // Ziplama ritmi: Z saniye; satir RhythmStartMeters + Z (vMax + pay) metrede (ilk bolgede RhythmEarlyScale ile genis).
                PhraseItem it = p.Items[i];
                float beat = _zone <= PassabilityTuning.RhythmEarlyMaxZone ? PassabilityTuning.RhythmEarlyScale : 1f;
                float offset = p.JumpRhythm
                    ? PassabilityTuning.RhythmStartMeters + it.Z * beat * (vMax + PassabilityTuning.RhythmSpeedPad) - it.Z
                    : 0f;
                _obsBuffer.Add(ToObstacle(it, offset, vMax));
                end = Math.Max(end, it.ZEnd + offset + PassabilityTuning.PhraseWindowStart);
            }
            _windowBuffer.Clear();
            PassabilityRules.ComputeAirWindows(_obsBuffer, vMax, _windowBuffer);
            for (int i = 0; i < _windowBuffer.Count; i++) end = Math.Max(end, _windowBuffer[i].ZEnd);

            float length;
            if (end <= PassabilityTuning.SetPieceLengthShort) length = PassabilityTuning.SetPieceLengthShort;
            else if (end <= PassabilityTuning.SetPieceLengthLong) length = PassabilityTuning.SetPieceLengthLong;
            else return false;
            float reserve = ReferenceEquals(p, PatternLibrary.WagonTutorial) ? 0f : _setPieceReserve;
            if (_setPieceMetersInZone + length + reserve > ZoneRules.SetPieceBudgetMeters + 1e-3f) return false;
            // Set-piece bolge kapisini asmaz (kapi kemeri set-piece icine dusmez, sonraki bolgenin basi bozulmaz).
            if (Meters + length > ZoneRules.ZoneAt(Meters) * ZoneRules.ZoneMeters + 1e-3f) return false;

            _scratch.Assign(p.ChunkId, length, _obsBuffer, p.Tier, biome, p.MinZone, _windowBuffer, p.Id, p.Coins);
            return true;
        }

        private bool BuildStandard(Phrase a, Phrase second, int biome)
        {
            float vMax = _speeds[_speedCount - 1];
            float start = PassabilityTuning.PhraseWindowStart;
            float end = PassabilityTuning.PhraseWindowEnd;
            Phrase b = null;
            float gap = 0f;
            if (second != null)
            {
                IReadOnlyList<Phrase> v2 = PatternLibrary.Variants(second);
                b = v2[_random.Next(v2.Count)];
                gap = vMax * PassabilityTuning.ReactSeconds;
                if (a.Length + gap + b.Length > end - start) return false;
            }

            float used = a.Length + (b == null ? 0f : gap + b.Length);
            float slack = end - start - used;
            if (slack < 0f) return false;
            int steps = (int)Math.Floor(slack / PlacementStep + 1e-6);
            float za = start + _random.Next(steps + 1) * PlacementStep;

            _obsBuffer.Clear();
            AddItems(_obsBuffer, a, za, vMax);
            string id = a.ChunkId, patternId = a.Id;
            int tier = a.Tier, minZone = a.MinZone;
            if (b != null)
            {
                AddItems(_obsBuffer, b, za + a.Length + gap, vMax);
                string[] ids = PairIds(a, b);
                patternId = ids[0];
                id = ids[1];
                tier = Math.Max(tier, b.Tier);
                minZone = Math.Max(minZone, b.MinZone);
            }
            _windowBuffer.Clear();
            PassabilityRules.ComputeAirWindows(_obsBuffer, vMax, _windowBuffer);
            _scratch.Assign(id, PassabilityTuning.DefaultChunkLength, _obsBuffer, tier, biome, minZone,
                _windowBuffer, patternId, a.Coins);
            return true;
        }

        // {"a+b" kalip Id'si, "Pat:a+b" parca Id'si}: cift basina bir kez kurulur; sonra ayirmasiz arama.
        private string[] PairIds(Phrase a, Phrase b)
        {
            Dictionary<Phrase, string[]> inner;
            if (!_pairIds.TryGetValue(a, out inner))
            {
                inner = new Dictionary<Phrase, string[]>();
                _pairIds.Add(a, inner);
            }
            string[] ids;
            if (!inner.TryGetValue(b, out ids))
            {
                string pattern = a.Id + "+" + b.Id;
                ids = new[] { pattern, Phrase.ChunkIdPrefix + pattern };
                inner.Add(b, ids);
            }
            return ids;
        }

        private static void AddItems(List<ChunkObstacle> obs, Phrase p, float z0, float vMax)
        {
            float min = float.MaxValue;
            for (int i = 0; i < p.Items.Count; i++) min = Math.Min(min, p.Items[i].Z);
            for (int i = 0; i < p.Items.Count; i++) obs.Add(ToObstacle(p.Items[i], z0 - min, vMax));
        }

        private static ChunkObstacle ToObstacle(PhraseItem it, float offset, float vMax)
        {
            float trigger = it.Kind == ObstacleKind.MovingBlock || it.Kind == ObstacleKind.SwingBar
                ? PassabilityRules.RequiredTriggerDistance(vMax)
                : 0f;
            float z = it.Z + offset;
            return new ChunkObstacle(it.Lane, z, z + it.Depth, it.Kind, it.ToLane, it.FinalKind, trigger, it.Flags);
        }

        private bool Proven(ChunkMeta c)
        {
            for (int i = 0; i < _speedCount; i++)
            {
                if (!PassabilityRules.IsPassableAfter(_history, c, _speeds[i])) return false;
            }
            return true;
        }

        private ChunkMeta AcceptScratch(Phrase a, Phrase b, bool hasDrop)
        {
            ChunkMeta c = new ChunkMeta(_scratch);
            if (a.SetPiece) _setPieceMetersInZone += c.Length;
            Accept(c, a, b, hasDrop);
            return c;
        }

        private void Accept(ChunkMeta c, Phrase a, Phrase b, bool hasDrop)
        {
            _history.Add(c);
            if (_history.Count > HistoryDepth) _history.RemoveAt(0);
            _lastBases.Clear();
            if (a != null) _lastBases.Add(a.BaseId);
            if (b != null) _lastBases.Add(b.BaseId);
            _prevTier = c.Tier;
            _sinceDrop = hasDrop ? 0 : _sinceDrop + 1;
            Meters += c.Length;
            ChunkCount++;
        }

        private static bool ContainsTall(Phrase p)
        {
            for (int i = 0; i < p.Items.Count; i++)
                if (ObstacleFlags.IsTallBlock(p.Items[i].Kind, p.Items[i].Flags)) return true;
            return false;
        }

        private static bool ContainsWagon(Phrase p)
        {
            for (int i = 0; i < p.Items.Count; i++)
                if (p.Items[i].Kind == ObstacleKind.Wagon) return true;
            return false;
        }

        private static bool ContainsDrop(Phrase p)
        {
            for (int i = 0; i < p.Items.Count; i++)
                if (p.Items[i].Kind == ObstacleKind.Drop) return true;
            return false;
        }

        private static float ClampDifficulty(float difficulty01)
        {
            if (float.IsNaN(difficulty01) || difficulty01 < 0f) return 0f;
            if (difficulty01 > 1f) return 1f;
            return difficulty01;
        }
    }
}
