using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Coin koreografisi (saf C#, determinist: ayni parca + giris seridi + hiz + tohum + bolge = ayni coinler).
    /// Coin'ler engellere anlamli bagli; coin toplamak zorunlu degil, gecilebilirligi degistirmez.
    ///
    /// RISK-ODUL. Satir = z'de ust uste binen (RowJoinMeters icinde) engeller; satir basina tek "oge":
    ///  - Ziplama (Low, Gap, SwingBar-Low): engelin seridinde oyuncunun gercek ziplama egrisi boyunca yay
    ///    (JumpArcY: tepe engel ortasinda, yarim boy v T_air / 2; T_air ve v0 PassabilityTuning = PlayerTuning); kalkis
    ///    oncesi ve inis sonrasi ArcRunwayCoins yerde coin.
    ///    SwingBar'da ip hatti (merkez +- SwingCoinClearMeters) bos kalir.
    ///  - Egilme (High, Tunnel, SwingBar-High): engelin altinda yer seviyesinde (DuckY) egilme cizgisi; DuckLeadMeters
    ///    once baslar. Egilmeyen o seritte gecemez, yani coin'i ancak egilen alir.
    ///  - Serit kapatan (Block, Drop, MovingBlock): kacis akisi. Coin'ler engelin seridinde baslar (LeadCoins), sonra
    ///    oyuncunun serit yayi (LaneShift, LaneMotor yayinin kopyasi) boyunca komsu bos (kacis) seride kivrilir.
    ///    Kivrilma, kaynak serit izinden cikilabilecek en gec andan (SourceLaneClearFraction x Switch) EscapeMarginSeconds
    ///    once baslar; yani oyuncu engele dogru kosar ve son anda kacar. Kacis seridinde engelin yaninda coin YOK
    ///    (guvenli seritte bedava coin yok); yalniz Drop'ta yaninda tek "guvenli yer" coin'i (golge uyarisiyla birlikte).
    ///  - Firlatma (SpringPad, Ramp): yastiga cagiran coin'ler + firlatma yayi (y = CoinY + v0 t - g t^2 / 2);
    ///    BoostPad: cagiran coin'ler, koridorda ritim. Vagon: rampa onu (DeckCoinLeadMeters), rampa ve guverte boyunca.
    ///  Oge secimi: vagon &gt; ziplama = egilme = firlatma &gt; boost &gt; kacis; imlec seridinden uzaklik basina ceza;
    ///  esitlikte tohum. Ogeler tek izlenebilir yol kurar (z basina tek coin); ogeye yaklasma serit degisimi en gec anda
    ///  (oge baslangicindan v (Switch + React) once) coin'le cizilir; ardisik iki kacis arasi &gt;= v (Switch + LandReact)
    ///  (slalom), yaklasmada &gt;= v (Switch + React). Kacis kivrilmasi izgaraya hizalanir (bir coin serit arasinda,
    ///  EscapeKinkFraction). Parcanin ilk ogesinde yol giris seridinden degil ogenin seridinden baslayabilir (Teleport).
    ///  Ziplama zinciri: iki yay merkezi arasi &lt; v (T_air + JumpChainPad) ise ikincisi atlanir. Yetismeyen oge atlanir.
    /// RITIM. Engel bandi (her satir +- BandMeters) ve firlatma/inis pencereleri disindaki bos yolda GroupMinCoins-
    ///  GroupMaxCoins'lik gruplar: duz, kesikli (2 + bosluk + 2) ya da (son bolumde/koridorda) capraz serit gecisi;
    ///  gruplar arasi BreathCells hucre "nefes". Duz seviye cizgi en cok MaxLevelRun coin.
    /// ZORLUK. Bolge 1'de parca basina tek oge (tek engel + yonlendirici coin); bolge 2+ (ya da bilinmiyorsa, zone 0)
    ///  her satira oge: ardisik engel + yay, vagon guvertesi, kacis akislari.
    /// Vagon ogreticisi (CoinRecipe.Deck): yalniz guverte seridinde rampanin DeckCoinLeadMeters onunden guverte sonuna dek.
    /// Hicbir coin engel hacmine girmez (x'e gore: kutu yarim genisligi 1,7 + coin yaricapi): Block/Drop/MovingBlock'ta yok,
    /// Low ustunde y - r &gt;= 0,8, egilme engeli altinda y + r &lt;= 1,2, vagonda guverte ustunde, Gap uzerinde yerde yok.
    /// Coin z'leri SpacingMeters izgarasinda (1, 3, 5, ...). Tier 0/1'de her zaman, tier 2'de tohuma gore %50; None: yok.
    /// Bellek: Build(..., into) ayirmasizdir (statik tamponlar; yalniz ana is parcacigi).
    /// </summary>
    public static class CoinPath
    {
        /// <summary>Coin araligi (m), ChunkLibrary dizileriyle ayni.</summary>
        public const float SpacingMeters = 2f;

        /// <summary>Coin yaricapi (m) = CoinFactory.Radius.</summary>
        public const float CoinRadius = 0.45f;

        /// <summary>Egilme engeli altindaki coin yuksekligi (ChunkLibrary egilme dizileri).</summary>
        public const float DuckY = 0.55f;

        /// <summary>Vagon: rampanin bu kadar onunden baslayan "cagiran" coinler (m).</summary>
        public const float DeckCoinLeadMeters = 6f;

        /// <summary>Tier 2 parcada coin olasiligi.</summary>
        public const double Tier2Chance = 0.5;

        /// <summary>SwingBar-Low yayinda ip/cubuk hatti (merkez +- bu, m) bos: coin agirlik topu ya da cubugu kapatan
        /// sutun gibi okunuyordu.</summary>
        public const float SwingCoinClearMeters = 1.2f;

        // ---- Koreografi ayarlari ----

        /// <summary>Risk bandi (m): her engel satirinin [ZStart - Band, ZEnd + Band] araliginda ritim coin'i yok; orada
        /// yalniz ogenin (yay, egilme, kacis) coin'leri olur. Guvenli seritte engelin yaninda bedava coin olmaz.</summary>
        public const float BandMeters = 3f;

        /// <summary>Ayni satira sayilan engeller arasi en buyuk z boslugu (m).</summary>
        public const float RowJoinMeters = 1f;

        /// <summary>Kacis akisinda engel seridindeki cagiran coin sayisi.</summary>
        public const int LeadCoins = 4;

        /// <summary>Kacis: kaynak serit izinden cikilabilecek en gec andan bu kadar (sn) once kivrilir.</summary>
        public const float EscapeMarginSeconds = 0.1f;

        /// <summary>Egilme cizgisi engelden bu kadar (m) once baslar.</summary>
        public const float DuckLeadMeters = 6f;

        /// <summary>Kacis egrisi bu serit kesrinde biter: sonrasi kacis seridinde engelin yaninda (bedava) olurdu.</summary>
        public const float EscapeCurveEnd = 0.75f;

        /// <summary>Kacis kivrilmasi izgaraya hizalanir: bir hucre tam bu serit kesrine duser (egri her hizda gorunur).
        /// Kivrilma bu yuzden en gec andan en cok bir hucre (SpacingMeters) erken baslar.</summary>
        public const float EscapeKinkFraction = 0.45f;

        /// <summary>Ziplama yayinin oncesinde (kalkis) ve sonrasinda (inis) ayni seritte yerdeki coin sayisi: yay kopuk
        /// gorunmez, oyuncu kalkis noktasina cagrilir.</summary>
        public const int ArcRunwayCoins = 1;

        /// <summary>Yastik/boost onundeki cagiran coin sayisi.</summary>
        public const int PadLeadCoins = 2;

        /// <summary>Ritim grubu boyu (coin).</summary>
        public const int GroupMinCoins = 3;
        public const int GroupMaxCoins = 5;

        /// <summary>Ritim gruplari (ve oge ile grup) arasi bos hucre ("nefes").</summary>
        public const int BreathCells = 2;

        /// <summary>Ayni seritte ayni yukseklikte ardisik coin (duz cizgi) en cok bu kadar.</summary>
        public const int MaxLevelRun = 7;

        /// <summary>Inisten sonra yeni eylem icin tepki payi (sn) = PlayerSim / PlayerController ziplama tamponu.</summary>
        public const float LandReactSeconds = 0.2f;

        // Engel olculeri (WorldLayout ile ayni; Core World'e baglanmaz).
        private const float LowTop = 0.8f;
        private const float HighBottom = 1.2f;
        private const float BoxHalfWidth = PassabilityTuning.DeckHalfWidth; // engel kutusu 3,4 m genis
        private const float RoadLaneHalf = 2f;                              // Gap: seridin yol yarim genisligi

        // Serit yayi (LaneMotor: PlayerTuning m 0,45, k 156, c 13,78; PlayerSim ile ayni). Tablo 1/600 sn.
        private const float LaneMass = 0.45f, LaneStiffness = 156f, LaneDamping = 13.78f;
        private const float ShiftTableStep = 1f / 600f;
        private static readonly float[] ShiftTable = BuildShiftTable(0.6f);
        private static readonly float KinkSeconds = ShiftTime(EscapeKinkFraction);

        private const int MaxCells = 64;
        private const int MaxRows = 32;
        private const float SettledFraction = 0.97f;

        // Oge turleri.
        private const int TArc = 1, TDuck = 2, TEscape = 3, TLaunch = 4, TBoost = 5, TDeck = 6;

        // Kurulum durumu (statik tamponlar; Build ayirmasiz).
        private static ChunkMeta _chunk;
        private static float _v;
        private static int _cells;
        private static readonly sbyte[] CellLane = new sbyte[MaxCells];
        private static readonly float[] CellShift = new float[MaxCells];
        private static readonly float[] CellY = new float[MaxCells];
        private static readonly float[] CellDz = new float[MaxCells]; // izgaradan kayma (yalniz SwingBar yayi, |dz| <= 1)
        private static readonly bool[] CellNoRhythm = new bool[MaxCells];
        private static readonly float[] RowStart = new float[MaxRows];
        private static readonly float[] RowEnd = new float[MaxRows];
        private static readonly int[] RowFirst = new int[MaxRows];
        private static readonly int[] RowLast = new int[MaxRows];
        private static int _rows;
        private static int _cursor;
        private static float _ready;
        private static float _lastLand;
        private static float _lastArc;
        private static int _nextRhythmCell;
        private static uint _rng;

        private struct Plan
        {
            public int Type;
            public int Obs;
            public int Start;
            public int Exit;
            public float Deadline;   // yaklasma serit degisimi en gec baslangici
            public float ElemStart;  // ogenin ilk coin z'si (yaklasma hedef seridi buradan once dolu olmali)
            public float ExitReady;
            public float Pivot;      // kacis: kivrilma baslangici; ziplama: yay merkezi
            public float Score;
            public bool Teleport;    // parcanin ilk ogesi: yol giris seridi yerine ogenin seridinden baslar
        }

        /// <summary>Bu parcaya coin konur mu? Tier 0/1 her zaman, tier 2 tohuma gore %50 (determinist).</summary>
        public static bool ShouldPlace(int tier, int seed)
        {
            if (tier < ChunkMeta.MaxTier) return true;
            uint h = unchecked((uint)seed * 2654435761u);
            h ^= h >> 15;
            return (h & 0xFFFF) < Tier2Chance * 0x10000;
        }

        /// <summary>Bolge bilinmeden (tam koreografi). Donen liste z'ye gore artan.</summary>
        public static List<CoinSpot> Build(ChunkMeta chunk, int entryLane, float speed, int seed)
        {
            return Build(chunk, entryLane, speed, seed, 0);
        }

        /// <summary>zone: kosu bolgesi (1 tabanli; 0 = bilinmiyor, bolge 2+ gibi). Donen liste z'ye gore artan.</summary>
        public static List<CoinSpot> Build(ChunkMeta chunk, int entryLane, float speed, int seed, int zone)
        {
            List<CoinSpot> coins = new List<CoinSpot>();
            Build(chunk, entryLane, speed, seed, zone, coins);
            return coins;
        }

        /// <summary>
        /// Ayirmasiz bicim: into temizlenir ve coin'ler z'ye gore artan eklenir. entryLane: oyuncunun parca basindaki
        /// seridi (onceki parcanin son coin seridi; yol bu seritten baslar).
        /// </summary>
        public static void Build(ChunkMeta chunk, int entryLane, float speed, int seed, int zone, List<CoinSpot> into)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            if (into == null) throw new ArgumentNullException("into");
            if (entryLane < 0 || entryLane >= PassabilityTuning.LaneCount) throw new ArgumentOutOfRangeException("entryLane");
            if (!(speed > 0f)) throw new ArgumentOutOfRangeException("speed");
            into.Clear();
            if (chunk.Coins == CoinRecipe.None || !ShouldPlace(chunk.Tier, seed)) return;

            Begin(chunk, speed, seed, entryLane);
            if (chunk.Coins == CoinRecipe.Deck && chunk.Decks.Count > 0)
            {
                DeckTutorial();
            }
            else
            {
                BuildRows();
                int maxElements = zone == 1 ? 1 : int.MaxValue;
                int elements = 0;
                for (int r = 0; r < _rows; r++)
                {
                    Plan plan;
                    bool first = elements == 0; // henuz coin yok: yol ilk ogenin seridinden baslayabilir
                    if (elements < maxElements && Choose(r, first, out plan))
                    {
                        Commit(plan);
                        elements++;
                    }
                    else
                    {
                        Survive(r, elements > 0);
                    }
                }
                Rhythm(_nextRhythmCell, _cells - 1, true);
            }

            for (int k = 0; k < _cells; k++)
            {
                if (CellLane[k] >= 0) into.Add(new CoinSpot(CellLane[k], CellZ(k) + CellDz[k], CellY[k], CellShift[k]));
            }
            _chunk = null;
        }

        /// <summary>Ziplama kavisi yuksekligi: tepe engel ortasinda (zCenter), y = CoinY + v0 t - g t^2/2.</summary>
        public static float JumpArcY(float z, float zCenter, float speed)
        {
            float v0 = PassabilityTuning.JumpV0;
            float tTakeoff = (z - zCenter) / speed + v0 / PassabilityTuning.Gravity;
            return ChunkDecor.CoinY + v0 * tTakeoff - 0.5f * PassabilityTuning.Gravity * tTakeoff * tTakeoff;
        }

        /// <summary>Serit degisimi baslangicindan t sn sonra kat edilen serit araligi kesri (0..1; LaneMotor yayi).</summary>
        public static float LaneShift(float t)
        {
            if (!(t > 0f)) return 0f;
            int i = (int)(t / ShiftTableStep);
            if (i >= ShiftTable.Length - 1) return 1f;
            float a = ShiftTable[i], b = ShiftTable[i + 1];
            return a + (b - a) * (t / ShiftTableStep - i);
        }

        // ---------------------------------------------------------------- kurulum

        private static void Begin(ChunkMeta chunk, float speed, int seed, int entryLane)
        {
            _chunk = chunk;
            _v = speed;
            _cells = 0;
            while (_cells < MaxCells && CellZ(_cells) < chunk.Length) _cells++;
            for (int k = 0; k < _cells; k++)
            {
                CellLane[k] = -1;
                CellShift[k] = 0f;
                CellY[k] = 0f;
                CellDz[k] = 0f;
                CellNoRhythm[k] = false;
            }
            _rows = 0;
            _cursor = entryLane;
            _ready = -2f * PassabilityTuning.EdgeWindowMeters; // onceki parcanin sonu (cikis penceresi + nefes) serbest
            _lastLand = float.MinValue;
            _lastArc = float.MinValue;
            _nextRhythmCell = 0;
            uint s = unchecked((uint)seed * 2654435761u ^ 0x9E3779B9u);
            _rng = s == 0 ? 1u : s;
        }

        private static float CellZ(int k)
        {
            return SpacingMeters * 0.5f + k * SpacingMeters;
        }

        private static int CellAtOrAfter(float z)
        {
            int k = (int)Math.Ceiling((z - SpacingMeters * 0.5f) / SpacingMeters - 1e-4);
            return k < 0 ? 0 : k;
        }

        private static int CellAtOrBefore(float z)
        {
            return (int)Math.Floor((z - SpacingMeters * 0.5f) / SpacingMeters + 1e-4);
        }

        private static uint NextRandom()
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x;
            return x;
        }

        private static float Random01()
        {
            return (NextRandom() & 0xFFFFFF) / (float)0x1000000;
        }

        // Satirlar: ZStart'a gore sirali engellerden, z araliklari RowJoinMeters icinde olanlar ayni satir.
        private static void BuildRows()
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (_rows > 0 && o.ZStart <= RowEnd[_rows - 1] + RowJoinMeters)
                {
                    RowEnd[_rows - 1] = Math.Max(RowEnd[_rows - 1], o.ZEnd);
                    RowLast[_rows - 1] = i;
                    continue;
                }
                if (_rows == MaxRows) break;
                RowStart[_rows] = o.ZStart;
                RowEnd[_rows] = o.ZEnd;
                RowFirst[_rows] = i;
                RowLast[_rows] = i;
                _rows++;
            }
        }

        // ---------------------------------------------------------------- engel sorgulari

        private static bool InLane(ChunkObstacle o, int lane)
        {
            if (o.Kind == ObstacleKind.Ramp) return true; // tam genislik
            return o.Lane == lane || (o.Kind == ObstacleKind.MovingBlock && o.ToLane == lane);
        }

        private static bool IsHard(ChunkObstacle o)
        {
            return o.Kind == ObstacleKind.Block || o.Kind == ObstacleKind.Drop || o.Kind == ObstacleKind.MovingBlock
                   || o.Kind == ObstacleKind.Wagon;
        }

        // Seridi kapatan engel (oyuncu payiyla) [z0, z1] ile kesisiyor mu?
        private static bool Hard(int lane, float z0, float z1, int exclude)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            float m = PassabilityTuning.ObstacleMarginMeters;
            for (int i = 0; i < obs.Count; i++)
            {
                if (i == exclude) continue;
                ChunkObstacle o = obs[i];
                if (!IsHard(o) || !InLane(o, lane)) continue;
                if (o.ZEnd + m > z0 && o.ZStart - m < z1) return true;
            }
            return false;
        }

        // Seritte herhangi bir engel (yastik, rampa dahil) [z0, z1] ile kesisiyor mu?
        private static bool AnyIn(int lane, float z0, float z1, int exclude)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            float m = PassabilityTuning.ObstacleMarginMeters;
            for (int i = 0; i < obs.Count; i++)
            {
                if (i == exclude) continue;
                ChunkObstacle o = obs[i];
                if (!InLane(o, lane)) continue;
                if (o.ZEnd + m > z0 && o.ZStart - m < z1) return true;
            }
            return false;
        }

        private static bool ActionIn(int lane, float z0, float z1, bool jump, int exclude)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            for (int i = 0; i < obs.Count; i++)
            {
                if (i == exclude) continue;
                ChunkObstacle o = obs[i];
                if (o.Lane != lane) continue;
                bool hit = jump ? PassabilityRules.IsJumpAction(o) : PassabilityRules.IsDuckAction(o);
                if (hit && o.ZEnd > z0 && o.ZStart < z1) return true;
            }
            return false;
        }

        private static bool InBand(float z)
        {
            for (int r = 0; r < _rows; r++)
            {
                if (z >= RowStart[r] - BandMeters && z <= RowEnd[r] + BandMeters) return true;
            }
            return false;
        }

        /// <summary>Coin (x'e gore) hicbir engel hacmine girmez.</summary>
        private static bool Clear(float x, float z, float y)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            const float r = CoinRadius;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (z + r <= o.ZStart || z - r >= o.ZEnd) continue;
                switch (o.Kind)
                {
                    case ObstacleKind.Ramp:
                    case ObstacleKind.SpringPad:
                    case ObstacleKind.BoostPad:
                        continue;
                    case ObstacleKind.Gap:
                        if (Math.Abs(x - LaneX(o.Lane)) < RoadLaneHalf && y < ChunkDecor.CoinY + 0.5f) return false;
                        continue;
                    case ObstacleKind.MovingBlock:
                        if (Near(x, o.Lane) || Near(x, o.ToLane)) return false;
                        continue;
                    case ObstacleKind.Wagon:
                        if (Near(x, o.Lane) && y - r < GroundField.HeightAt(_chunk.Decks, LaneX(o.Lane), z) - 1e-3f) return false;
                        continue;
                }
                if (!Near(x, o.Lane)) continue;
                ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                if (k == ObstacleKind.Low)
                {
                    if (y - r < LowTop) return false;
                }
                else if (k == ObstacleKind.High || k == ObstacleKind.Tunnel)
                {
                    if (y + r > HighBottom) return false;
                }
                else return false; // Block, Drop
            }
            return true;
        }

        private static bool Near(float x, int lane)
        {
            return Math.Abs(x - LaneX(lane)) < BoxHalfWidth + CoinRadius;
        }

        private static float LaneX(int lane)
        {
            return (lane - 1) * PassabilityTuning.LaneSpacing;
        }

        // Hucreye coin: hucre bossa ve coin engel hacmine girmiyorsa. lanePos: serit cinsinden yanal konum (0..2).
        private static bool Put(int k, float lanePos, float y)
        {
            return Put(k, lanePos, y, 0f);
        }

        // dz: coin hucre z'sinden bu kadar kayar (|dz| <= 1: sira bozulmaz).
        private static bool Put(int k, float lanePos, float y, float dz)
        {
            if (k < 0 || k >= _cells || CellLane[k] >= 0) return false;
            int lane = (int)Math.Round(lanePos);
            if (lane < 0) lane = 0;
            if (lane > PassabilityTuning.LaneCount - 1) lane = PassabilityTuning.LaneCount - 1;
            float shift = lanePos - lane;
            if (Math.Abs(shift) < 1e-3f) shift = 0f;
            float z = CellZ(k) + dz;
            if (!Clear((lane - 1 + shift) * PassabilityTuning.LaneSpacing, z, y)) return false;
            CellLane[k] = (sbyte)lane;
            CellShift[k] = shift;
            CellY[k] = y;
            CellDz[k] = dz;
            return true;
        }

        private static bool Taken(float z0, float z1)
        {
            int a = CellAtOrAfter(z0), b = CellAtOrBefore(z1);
            for (int k = Math.Max(0, a); k <= b && k < _cells; k++)
                if (CellLane[k] >= 0) return true;
            return false;
        }

        // ---------------------------------------------------------------- oge secimi

        private static bool Choose(int row, bool firstRow, out Plan best)
        {
            best = default(Plan);
            bool found = false;
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            for (int i = RowFirst[row]; i <= RowLast[row]; i++)
            {
                ChunkObstacle o = obs[i];
                Plan p;
                switch (o.Kind)
                {
                    case ObstacleKind.Low:
                    case ObstacleKind.Gap:
                        if (PlanArc(i, out p)) Consider(ref best, ref found, p, 4f, firstRow);
                        break;
                    case ObstacleKind.SwingBar:
                        if (o.FinalKind == ObstacleKind.Low ? PlanArc(i, out p) : PlanDuck(i, out p)) Consider(ref best, ref found, p, 4f, firstRow);
                        break;
                    case ObstacleKind.High:
                    case ObstacleKind.Tunnel:
                        if (PlanDuck(i, out p)) Consider(ref best, ref found, p, 4f, firstRow);
                        break;
                    case ObstacleKind.SpringPad:
                    case ObstacleKind.Ramp:
                        if (PlanLaunch(i, out p)) Consider(ref best, ref found, p, 4f, firstRow);
                        break;
                    case ObstacleKind.BoostPad:
                        if (PlanBoost(i, out p)) Consider(ref best, ref found, p, 3f, firstRow);
                        break;
                    case ObstacleKind.Wagon:
                        if (PlanDeck(i, out p)) Consider(ref best, ref found, p, 5f, firstRow);
                        break;
                    default: // Block, Drop, MovingBlock
                        for (int s = 0; s < PassabilityTuning.LaneCount; s++)
                        {
                            if (!InLane(o, s)) continue;
                            for (int d = -1; d <= 1; d += 2)
                            {
                                if (PlanEscape(i, s, s + d, out p)) Consider(ref best, ref found, p, 2f, firstRow);
                            }
                        }
                        break;
                }
            }
            return found;
        }

        // Puan: tur onceligi - imlecten uzaklik + kucuk tohum payi. Parcanin ilk ogesinde yetisilmeyen oge de aday
        // (Teleport, ceza 1,5): oyuncu onceki parcanin sonunda serit secer; boylece giris seridi yay/egilmeyi engellemez.
        private static void Consider(ref Plan best, ref bool found, Plan p, float baseScore, bool allowTeleport)
        {
            p.Score = baseScore - Math.Abs(p.Start - _cursor) + 0.5f * Random01();
            if (!Approachable(p))
            {
                if (!allowTeleport) return;
                p.Teleport = true;
                p.Score = baseScore - 1.5f + 0.5f * Random01();
            }
            if (!found || p.Score > best.Score)
            {
                best = p;
                found = true;
            }
        }

        private static bool PlanArc(int i, out Plan p)
        {
            p = default(Plan);
            ChunkObstacle o = _chunk.Obstacles[i];
            float c = 0.5f * (o.ZStart + o.ZEnd);
            float half = 0.5f * _v * PassabilityTuning.JumpAirTime;
            float takeoff = c - half;
            int lane = o.Lane;
            if (Hard(lane, takeoff - 1f, c + half + 1f, -1)) return false;
            if (ActionIn(lane, takeoff, c + half, false, -1)) return false;
            if (takeoff < _lastLand + _v * LandReactSeconds) return false;
            if (c - _lastArc < _v * (PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad)) return false;
            if (Taken(c - SpacingMeters, c + SpacingMeters)) return false; // yay uclari baska ogenin coin'iyle kirpilabilir
            p.Type = TArc;
            p.Obs = i;
            p.Start = lane;
            p.Exit = lane;
            p.Pivot = c;
            p.ElemStart = takeoff;
            p.Deadline = takeoff - _v * (PassabilityTuning.DefaultSwitchSeconds + LandReactSeconds);
            p.ExitReady = c + half + _v * LandReactSeconds;
            return true;
        }

        private static bool PlanDuck(int i, out Plan p)
        {
            p = default(Plan);
            ChunkObstacle o = _chunk.Obstacles[i];
            int lane = o.Lane;
            float start = o.ZStart - DuckLeadMeters;
            if (Hard(lane, start - 1f, o.ZEnd + 1f, -1)) return false;
            if (ActionIn(lane, start - _v * 0.3f, o.ZEnd + _v * 0.3f, true, -1)) return false;
            if (start < _lastLand) return false;
            if (Taken(start, o.ZEnd + 0.5f)) return false;
            p.Type = TDuck;
            p.Obs = i;
            p.Start = lane;
            p.Exit = lane;
            p.ElemStart = start;
            p.Deadline = start - _v * (PassabilityTuning.DefaultSwitchSeconds + LandReactSeconds);
            p.ExitReady = o.ZEnd + _v * 0.3f;
            return true;
        }

        private static bool PlanEscape(int i, int s, int e, out Plan p)
        {
            p = default(Plan);
            if (e < 0 || e >= PassabilityTuning.LaneCount) return false;
            ChunkObstacle o = _chunk.Obstacles[i];
            if (InLane(o, e)) return false; // MovingBlock: iki serit de kapali
            float zb = o.ZStart - PassabilityTuning.ObstacleMarginMeters;
            float latest = zb - _v * (PassabilityTuning.SourceLaneClearFraction * PassabilityTuning.DefaultSwitchSeconds + EscapeMarginSeconds);
            int kink = CellAtOrBefore(latest + _v * KinkSeconds);
            float zs = CellZ(kink) - _v * KinkSeconds; // kink hucresi egrinin EscapeKinkFraction noktasinda
            float lead = zs - LeadCoins * SpacingMeters;
            if (zs < _ready) return false;
            if (Hard(s, lead - 1f, zb, i)) return false;
            if (AnyIn(e, zs - 1f, o.ZEnd + 1f + _v * LandReactSeconds, -1)) return false;
            if (Taken(lead, zs + _v * PassabilityTuning.DefaultSwitchSeconds)) return false;
            p.Type = TEscape;
            p.Obs = i;
            p.Start = s;
            p.Exit = e;
            p.Pivot = zs;
            p.ElemStart = lead;
            p.Deadline = zs - _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
            p.ExitReady = zs + _v * (PassabilityTuning.DefaultSwitchSeconds + LandReactSeconds); // ardisik kacis (slalom)
            return true;
        }

        private static bool PlanLaunch(int i, out Plan p)
        {
            p = default(Plan);
            ChunkObstacle o = _chunk.Obstacles[i];
            int lane = o.Kind == ObstacleKind.Ramp ? _cursor : o.Lane;
            float lead = o.ZStart - PadLeadCoins * SpacingMeters;
            if (Hard(lane, lead - 1f, o.ZStart, i)) return false;
            if (o.Kind == ObstacleKind.SpringPad && AnyIn(lane, lead, o.ZStart, i)) return false;
            float v0 = o.Kind == ObstacleKind.SpringPad ? PassabilityTuning.SpringV0 : PassabilityTuning.RampV0;
            float air = PassabilityTuning.AirTime(v0);
            if (Taken(lead, o.ZEnd + _v * air)) return false;
            p.Type = TLaunch;
            p.Obs = i;
            p.Start = lane;
            p.Exit = lane;
            p.ElemStart = lead;
            p.Deadline = lead - _v * PassabilityTuning.DefaultSwitchSeconds;
            p.ExitReady = o.ZEnd + _v * (air + PassabilityTuning.GlideSecondsPad);
            return true;
        }

        private static bool PlanBoost(int i, out Plan p)
        {
            p = default(Plan);
            ChunkObstacle o = _chunk.Obstacles[i];
            float lead = o.ZStart - PadLeadCoins * SpacingMeters;
            if (AnyIn(o.Lane, lead - 1f, o.ZStart, i)) return false;
            if (Taken(lead, o.ZStart)) return false;
            p.Type = TBoost;
            p.Obs = i;
            p.Start = o.Lane;
            p.Exit = o.Lane;
            p.ElemStart = lead;
            p.Deadline = lead - _v * PassabilityTuning.DefaultSwitchSeconds;
            p.ExitReady = o.ZEnd;
            return true;
        }

        private static bool PlanDeck(int i, out Plan p)
        {
            p = default(Plan);
            ChunkObstacle o = _chunk.Obstacles[i];
            if (!o.HasFlag(ObstacleFlags.RampFront)) return false;
            float lead = o.ZStart - DeckCoinLeadMeters;
            if (Hard(o.Lane, lead - 1f, o.ZStart, i) || AnyIn(o.Lane, lead, o.ZStart, i)) return false;
            if (Taken(lead, o.ZEnd)) return false;
            p.Type = TDeck;
            p.Obs = i;
            p.Start = o.Lane;
            p.Exit = o.Lane;
            p.ElemStart = lead;
            p.Deadline = lead - _v * PassabilityTuning.DefaultSwitchSeconds;
            p.ExitReady = o.ZEnd + (o.HasFlag(ObstacleFlags.RampBack) ? _v * LandReactSeconds : PassabilityRules.DeckEndLandingMeters(_v));
            return true;
        }

        // Imlecten plan seridine yetisilir mi? Serit degisimleri en gec anda; ardisik iki degisim arasi v (Switch + React).
        private static bool Approachable(Plan p)
        {
            int d = Math.Abs(p.Start - _cursor);
            if (d == 0) return true;
            float step = _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
            float z = p.Deadline - (d - 1) * step;
            if (z < _ready) return false;
            if (Hard(_cursor, _ready, z + _v * PassabilityTuning.DefaultSwitchSeconds * PassabilityTuning.SourceLaneClearFraction, -1)) return false;
            int dir = p.Start > _cursor ? 1 : -1;
            int from = _cursor;
            for (int n = 0; n < d; n++)
            {
                int to = from + dir;
                float zSwitch = z + n * step;
                if (AnyIn(to, zSwitch - 1f, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds + 1f, -1)) return false;
                if (Hard(from, zSwitch - 2f, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds, -1)) return false;
                from = to;
            }
            float last = z + (d - 1) * step;
            return !Hard(p.Start, last, p.ElemStart, -1);
        }

        // ---------------------------------------------------------------- yerlesim

        private static void Commit(Plan p)
        {
            if (p.Teleport) _cursor = p.Start;
            int d = Math.Abs(p.Start - _cursor);
            float approachStart = p.ElemStart;
            if (d > 0)
            {
                float step = _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
                approachStart = p.Deadline - (d - 1) * step - SpacingMeters;
            }
            // Ogeden (ya da yaklasmadan) once nefes payi birakarak ritim.
            int lastRhythm = CellAtOrBefore(approachStart) - BreathCells;
            Rhythm(_nextRhythmCell, lastRhythm, false);

            if (d > 0)
            {
                float step = _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
                float z = p.Deadline - (d - 1) * step;
                int dir = p.Start > _cursor ? 1 : -1;
                for (int n = 0; n < d; n++)
                {
                    float zSwitch = z + n * step;
                    int from = _cursor + n * dir;
                    Put(CellAtOrBefore(zSwitch), from, ChunkDecor.CoinY);
                    Curve(from, from + dir, zSwitch, zSwitch + step, SettledFraction);
                }
            }

            ChunkObstacle o = _chunk.Obstacles[p.Obs];
            int last = -1;
            switch (p.Type)
            {
                case TArc: last = PlaceArc(o, p.Pivot); break;
                case TDuck: last = PlaceDuck(o); break;
                case TEscape: last = PlaceEscape(o, p); break;
                case TLaunch: last = PlaceLaunch(o, p.Start); break;
                case TBoost: last = PlaceLead(p.Start, p.ElemStart, o.ZStart); break;
                case TDeck: last = PlaceDeck(o); break;
            }
            if (p.Type == TArc)
            {
                _lastArc = p.Pivot;
                _lastLand = p.Pivot + 0.5f * _v * PassabilityTuning.JumpAirTime;
            }
            if (p.Type == TLaunch || p.Type == TDeck)
            {
                // Havadaki yol: firlatma/inis penceresinde yer coin'i yok.
                for (int k = Math.Max(0, CellAtOrAfter(o.ZEnd)); k <= CellAtOrBefore(p.ExitReady) && k < _cells; k++)
                    CellNoRhythm[k] = true;
                _lastLand = p.ExitReady;
            }
            _cursor = p.Exit;
            _ready = p.ExitReady;
            _nextRhythmCell = Math.Max(_nextRhythmCell, last + 1 + BreathCells);
        }

        // Serit degisimi egrisi: zSwitch'ten itibaren (zSwitch, zEnd] hucrelerinde yay boyunca; yerlesince biter.
        private static int Curve(int from, int to, float zSwitch, float zEnd, float stopAt)
        {
            int last = -1;
            for (int k = CellAtOrAfter(zSwitch + 1e-3f); k <= CellAtOrBefore(zEnd) && k < _cells; k++)
            {
                float f = LaneShift((CellZ(k) - zSwitch) / _v);
                if (f >= stopAt) break;
                if (Put(k, from + (to - from) * f, ChunkDecor.CoinY)) last = k;
            }
            return last;
        }

        private static int PlaceArc(ChunkObstacle o, float c)
        {
            float half = 0.5f * _v * PassabilityTuning.JumpAirTime;
            bool swing = o.Kind == ObstacleKind.SwingBar;
            // SwingBar: yay coin'leri cubuk merkezine hizali (merkez +- 2, 4, ...): ip hatti bos, bosluk her zaman 4 m.
            float dz = swing ? c - CellZ(Math.Max(0, CellAtOrBefore(c + 0.5f * SpacingMeters))) : 0f;
            int last = -1;
            // Kalkis ve inis pisti (yerde).
            for (int k = CellAtOrAfter(c - half - ArcRunwayCoins * SpacingMeters - dz); k < CellAtOrAfter(c - half - dz) && k < _cells; k++)
                Put(k, o.Lane, ChunkDecor.CoinY, dz);
            for (int k = CellAtOrBefore(c + half - dz) + 1; k <= CellAtOrBefore(c + half + ArcRunwayCoins * SpacingMeters - dz) && k < _cells; k++)
                if (Put(k, o.Lane, ChunkDecor.CoinY, dz)) last = k;
            for (int k = CellAtOrAfter(c - half - dz); k <= CellAtOrBefore(c + half - dz) && k < _cells; k++)
            {
                float z = CellZ(k) + dz;
                if (swing && Math.Abs(z - c) < SwingCoinClearMeters) continue;
                float y = Math.Max(ChunkDecor.CoinY, JumpArcY(z, c, _v));
                if (Put(k, o.Lane, y, dz) && k > last) last = k;
            }
            return last;
        }

        private static int PlaceDuck(ChunkObstacle o)
        {
            int last = -1;
            int first = CellAtOrAfter(o.ZStart - DuckLeadMeters);
            int end = CellAtOrBefore(o.ZEnd + 0.5f);
            if (end - first + 1 > MaxLevelRun) first = end - MaxLevelRun + 1;
            for (int k = first; k <= end && k < _cells; k++)
                if (Put(k, o.Lane, DuckY)) last = k;
            return last;
        }

        private static int PlaceEscape(ChunkObstacle o, Plan p)
        {
            int last = -1;
            for (int k = CellAtOrAfter(p.ElemStart); k <= CellAtOrBefore(p.Pivot - 1e-3f) && k < _cells; k++)
                if (Put(k, p.Start, ChunkDecor.CoinY)) last = k;
            int c = Curve(p.Start, p.Exit, p.Pivot, p.Pivot + _v * PassabilityTuning.DefaultSwitchSeconds, EscapeCurveEnd);
            if (c > last) last = c;
            if (o.Kind == ObstacleKind.Drop)
            {
                // Drop: golge uyarisiyla birlikte yaninda tek "guvenli yer" coin'i.
                int k = CellAtOrBefore(0.5f * (o.ZStart + o.ZEnd) + 0.5f * SpacingMeters);
                if (Put(k, p.Exit, ChunkDecor.CoinY) && k > last) last = k;
            }
            return last;
        }

        private static int PlaceLead(int lane, float z0, float z1)
        {
            int last = -1;
            for (int k = CellAtOrAfter(z0); k <= CellAtOrBefore(z1 - 1e-3f) && k < _cells; k++)
                if (Put(k, lane, ChunkDecor.CoinY)) last = k;
            return last;
        }

        private static int PlaceLaunch(ChunkObstacle o, int lane)
        {
            float lead = o.ZStart - PadLeadCoins * SpacingMeters;
            int last = PlaceLead(lane, lead, o.Kind == ObstacleKind.Ramp ? o.ZEnd : o.ZStart);
            float v0 = o.Kind == ObstacleKind.SpringPad ? PassabilityTuning.SpringV0 : PassabilityTuning.RampV0;
            float air = PassabilityTuning.AirTime(v0), g = PassabilityTuning.Gravity;
            for (int k = CellAtOrAfter(o.ZEnd); k < _cells; k++)
            {
                float t = (CellZ(k) - o.ZEnd) / _v;
                if (t > air) break;
                if (Put(k, lane, ChunkDecor.CoinY + v0 * t - 0.5f * g * t * t)) last = k;
            }
            return last;
        }

        private static int PlaceDeck(ChunkObstacle o)
        {
            int last = -1;
            float x = LaneX(o.Lane);
            for (int k = CellAtOrAfter(o.ZStart - DeckCoinLeadMeters); k <= CellAtOrBefore(o.ZEnd) && k < _cells; k++)
            {
                float h = GroundField.HeightAt(_chunk.Decks, x, CellZ(k));
                if (Put(k, o.Lane, h + ChunkDecor.CoinY)) last = k;
            }
            return last;
        }

        // Vagon ogreticisi (CoinRecipe.Deck): yalniz ilk guvertenin seridinde [ZStart - lead, ZEnd].
        private static void DeckTutorial()
        {
            Deck d = _chunk.Decks[0];
            float x = LaneX(d.Lane);
            for (int k = CellAtOrAfter(d.ZStart - DeckCoinLeadMeters); k <= CellAtOrBefore(d.ZEnd) && k < _cells; k++)
            {
                float h = GroundField.HeightAt(_chunk.Decks, x, CellZ(k));
                Put(k, d.Lane, h + ChunkDecor.CoinY);
            }
        }

        // Ogesi olmayan satir: imlec seridi kapaliysa satir boyunca acik en yakin serit (coin'siz gecilir). Henuz oge yoksa
        // (constrain false) yol bir sonraki ogenin seridinden baslayabilir: zamanlama kisitlanmaz.
        private static void Survive(int row, bool constrain)
        {
            float z0 = RowStart[row] - 1f, z1 = RowEnd[row] + 1f;
            if (!Hard(_cursor, z0, z1, -1)) return;
            int best = -1;
            for (int d = 1; d < PassabilityTuning.LaneCount && best < 0; d++)
            {
                int a = _cursor - d, b = _cursor + d;
                bool okA = a >= 0 && !Hard(a, z0, z1, -1), okB = b < PassabilityTuning.LaneCount && !Hard(b, z0, z1, -1);
                if (okA && okB) best = (NextRandom() & 1) == 0 ? a : b;
                else if (okA) best = a;
                else if (okB) best = b;
            }
            if (best < 0) return;
            _cursor = best;
            if (!constrain) return;
            _ready = Math.Max(_ready, RowEnd[row]);
            _nextRhythmCell = Math.Max(_nextRhythmCell, CellAtOrAfter(RowEnd[row] + BandMeters));
        }

        // Ritim: [from, to] hucrelerinde imlec seridinde gruplar ve nefes. diagonal: capraz serit gecisine izin (son
        // bolum; imlec degisebilir).
        private static void Rhythm(int from, int to, bool diagonal)
        {
            if (to >= _cells) to = _cells - 1;
            int k = Math.Max(0, from);
            while (k <= to)
            {
                int run = 0;
                while (k + run <= to && RhythmCell(k + run, _cursor)) run++;
                if (run < GroupMinCoins)
                {
                    k += run + 1;
                    continue;
                }
                // Bicim: duz 3'lu %25, kesikli (2 + bosluk + 2) %37,5, capraz gecis %37,5 (yalniz son bolumde; olmazsa kesikli).
                uint roll = (NextRandom() >> 8) % 8u;
                uint shape = roll < 2u ? 0u : (roll < 5u ? 1u : 2u);
                int n = shape == 0u ? GroupMinCoins : GroupMaxCoins - (int)((NextRandom() >> 8) % 2u); // duz kisa (3), digerleri 4-5
                if (n > run) n = run;
                if (shape == 2u && diagonal && n >= 4 && TryDiagonal(k, n, to))
                {
                    k += n + BreathCells;
                    continue;
                }
                if (shape != 0u && n >= 4)
                {
                    for (int i = 0; i < n; i++)
                        if (i != 2) Put(k + i, _cursor, ChunkDecor.CoinY);
                }
                else
                {
                    for (int i = 0; i < n; i++) Put(k + i, _cursor, ChunkDecor.CoinY);
                }
                k += n + BreathCells;
            }
            if (k > _nextRhythmCell) _nextRhythmCell = k;
        }

        private static bool RhythmCell(int k, int lane)
        {
            if (k < 0 || k >= _cells || CellLane[k] >= 0 || CellNoRhythm[k]) return false;
            float z = CellZ(k);
            if (InBand(z)) return false;
            return !AnyIn(lane, z - 1f, z + 1f, -1);
        }

        // Capraz gecis: 2 coin imlec seridinde, yay boyunca komsu seride, kalan coin'ler orada; imlec yeni seride gecer.
        private static bool TryDiagonal(int k, int n, int to)
        {
            int dir = (NextRandom() & 1) == 0 ? -1 : 1;
            int target = _cursor + dir;
            if (target < 0 || target >= PassabilityTuning.LaneCount) target = _cursor - dir;
            float zSwitch = CellZ(k + 1) + 0.25f * SpacingMeters;
            if (zSwitch < _ready) return false;
            float zEnd = CellZ(Math.Min(to, _cells - 1)) + SpacingMeters;
            if (AnyIn(target, zSwitch - 1f, zEnd, -1)) return false;
            for (int i = 0; i < n; i++)
                if (!RhythmCell(k + i, target) && !RhythmCell(k + i, _cursor)) return false;
            Put(k, _cursor, ChunkDecor.CoinY);
            Put(k + 1, _cursor, ChunkDecor.CoinY);
            int last = Curve(_cursor, target, zSwitch, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds, SettledFraction);
            for (int i = Math.Max(2, last + 1 - k); i < n; i++) Put(k + i, target, ChunkDecor.CoinY);
            _cursor = target;
            _ready = zSwitch + _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
            return true;
        }

        // LaneShift(t) = fraction olan en kucuk t (sn).
        private static float ShiftTime(float fraction)
        {
            for (int i = 1; i < ShiftTable.Length; i++)
            {
                if (ShiftTable[i] >= fraction)
                {
                    float a = ShiftTable[i - 1], b = ShiftTable[i];
                    return (i - 1 + (fraction - a) / (b - a)) * ShiftTableStep;
                }
            }
            return ShiftTable.Length * ShiftTableStep;
        }

        private static float[] BuildShiftTable(float seconds)
        {
            int n = (int)Math.Ceiling(seconds / ShiftTableStep) + 1;
            float[] f = new float[n];
            double x = 0.0, vx = 0.0;
            const int sub = 8;
            double dt = ShiftTableStep / (double)sub;
            for (int i = 0; i < n; i++)
            {
                f[i] = (float)Math.Min(1.0, x);
                for (int s = 0; s < sub; s++)
                {
                    double a = (LaneStiffness * (1.0 - x) - LaneDamping * vx) / LaneMass;
                    vx += a * dt;
                    x += vx * dt;
                }
            }
            return f;
        }

        // ================================================================ eski davranis (olcum ve karsilastirma)

        /// <summary>
        /// ESKI coin izi (yalniz olcum, karsilastirma diyagrami ve mutasyon testleri icin; oyunda kullanilmaz): izgara
        /// cozucusunun gecilebilir yolu boyunca her SpacingMeters'ta coin (seritte kalinan yerde; ziplamada kavis, egilmede
        /// DuckY). Engelin yanindaki bos seritte tam dolu duz cizgi uretir.
        /// </summary>
        public static List<CoinSpot> BuildLegacy(ChunkMeta chunk, int entryLane, float speed, int seed)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            List<CoinSpot> coins = new List<CoinSpot>();
            if (chunk.Coins == CoinRecipe.None || !ShouldPlace(chunk.Tier, seed)) return coins;

            bool deckRecipe = chunk.Coins == CoinRecipe.Deck && chunk.Decks.Count > 0;
            if (deckRecipe) entryLane = chunk.Decks[0].Lane;
            List<PassabilityRules.PathStep> path = new List<PassabilityRules.PathStep>();
            bool found = false;
            for (int k = 0; k < PassabilityTuning.LaneCount && !found; k++)
            {
                int lane = (entryLane + k) % PassabilityTuning.LaneCount;
                path.Clear();
                found = PassabilityRules.TryFindPath(chunk, lane, speed, path);
            }
            if (!found) return coins;

            for (float z = SpacingMeters * 0.5f; z < chunk.Length; z += SpacingMeters)
            {
                int lane, layer;
                if (!LegacyLaneAt(path, z, out lane, out layer)) continue;
                if (deckRecipe && !LegacyNearDeck(chunk, lane, z)) continue;
                float y;
                if (LegacyCoinHeight(chunk, lane, layer, z, speed, out y))
                    coins.Add(new CoinSpot(lane, z, y));
            }
            return coins;
        }

        private static bool LegacyLaneAt(List<PassabilityRules.PathStep> path, float z, out int lane, out int layer)
        {
            for (int i = 0; i < path.Count; i++)
            {
                PassabilityRules.PathStep s = path[i];
                if (z < s.ZStart || z > s.ZEnd || s.ZEnd <= s.ZStart) continue;
                lane = s.Lane;
                layer = s.Layer;
                return s.Lane == s.ToLane && s.Layer == s.ToLayer;
            }
            lane = 0;
            layer = 0;
            return false;
        }

        private static bool LegacyNearDeck(ChunkMeta chunk, int lane, float z)
        {
            IReadOnlyList<Deck> decks = chunk.Decks;
            for (int i = 0; i < decks.Count; i++)
            {
                if (decks[i].Lane == lane && z >= decks[i].ZStart - DeckCoinLeadMeters && z <= decks[i].ZEnd)
                    return true;
            }
            return false;
        }

        private static bool LegacyCoinHeight(ChunkMeta chunk, int lane, int layer, float z, float speed, out float y)
        {
            y = ChunkDecor.CoinY;
            IReadOnlyList<ChunkObstacle> obs = chunk.Obstacles;
            float g = PassabilityTuning.Gravity;
            float bestArc = float.MaxValue;
            bool duck = false;

            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                bool here = o.Lane == lane || o.ToLane == lane || o.Kind == ObstacleKind.Ramp;
                if (!here) continue;
                if (PassabilityRules.IsJumpAction(o))
                {
                    float center = 0.5f * (o.ZStart + o.ZEnd);
                    float half = 0.5f * speed * PassabilityTuning.JumpAirTime;
                    float d = Math.Abs(z - center);
                    if (d <= half && d < bestArc)
                    {
                        bestArc = d;
                        y = JumpArcY(z, center, speed);
                    }
                }
                else if (o.Kind == ObstacleKind.SpringPad || o.Kind == ObstacleKind.Ramp)
                {
                    float v0 = o.Kind == ObstacleKind.SpringPad ? PassabilityTuning.SpringV0 : PassabilityTuning.RampV0;
                    float t = (z - o.ZEnd) / speed;
                    if (t >= 0f && t <= PassabilityTuning.AirTime(v0) && t * speed < bestArc)
                    {
                        bestArc = t * speed;
                        y = ChunkDecor.CoinY + v0 * t - 0.5f * g * t * t;
                    }
                }
                if (PassabilityRules.IsDuckAction(o) && z + CoinRadius > o.ZStart && z - CoinRadius < o.ZEnd) duck = true;
            }
            if (duck) y = DuckY;
            y += GroundField.HeightAt(chunk.Decks, GroundField.LaneX(lane), z);

            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (!(o.Lane == lane || o.ToLane == lane) || z + CoinRadius <= o.ZStart || z - CoinRadius >= o.ZEnd) continue;
                if (o.Kind == ObstacleKind.Wagon)
                {
                    if (layer == 0) return false;
                    continue;
                }
                if (o.Kind == ObstacleKind.Block || o.Kind == ObstacleKind.Drop || o.Kind == ObstacleKind.MovingBlock) return false;
                bool lowish = o.Kind == ObstacleKind.Low || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.Low);
                if (lowish && y - CoinRadius < LowTop) return false;
                if (PassabilityRules.IsDuckAction(o) && y + CoinRadius > HighBottom) return false;
            }
            return true;
        }
    }
}
