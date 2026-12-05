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
    ///  GroupMaxCoins'lik gruplar: duz, kesikli (2 + bosluk + 2) ya da (son bolumde) capraz serit gecisi; boost
    ///  koridorunda yonu donen capraz gecislerle akan dalga. Gruplar arasi BreathCells (bolge 1'de BreathCellsZoneOne)
    ///  hucre "nefes". Duz seviye cizgi en cok MaxLevelRun coin.
    /// YOL BASI. Yol giris seridinden baslar; ilk oge baska seritteyse parca basinda serit yayiyla baglanir.
    /// ORGU. Kacis seridi bir sonraki satirda kapaniyorsa o kacis tercih edilir (WeaveBonus): slalomda iz orulur.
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

        /// <summary>Ip hattindaki bos bolgenin kenarindan ek coin'e pay (m): coin bos bolgenin hemen disinda durur.</summary>
        public const float SwingEdgeMarginMeters = 0.05f;

        /// <summary>Ip kenarindaki ek coin, kendisinden onceki coin'den en az bu kadar (m) uzakta olmalidir.</summary>
        public const float SwingEdgeMinGapMeters = 1.5f;

        // ---- Koreografi ayarlari ----

        /// <summary>Risk bandi (m): her engel satirinin [ZStart - Band, ZEnd + Band] araliginda ritim coin'i yok; orada
        /// yalniz ogenin (yay, egilme, kacis) coin'leri olur. Guvenli seritte engelin yaninda bedava coin olmaz.</summary>
        public const float BandMeters = 3f;

        /// <summary>Seridindeki engelden sonra bu kadar (m) icindeki coin hak edilmistir (engel gecildi); daha gerisi, yan
        /// seritte engel varken guvenli seritte bedava sayilir (CoinChoreographyTests bedava coin tanimi).</summary>
        public const float EarnedBackMeters = 8f;

        /// <summary>Ayni satira sayilan engeller arasi en buyuk z boslugu (m).</summary>
        public const float RowJoinMeters = 1f;

        /// <summary>Kacis akisinda engel seridindeki cagiran coin sayisi.</summary>
        public const int LeadCoins = 4;

        /// <summary>Kacis: kaynak serit izinden cikilabilecek en gec andan bu kadar (sn) once kivrilir.</summary>
        public const float EscapeMarginSeconds = 0.1f;

        /// <summary>Egilme cizgisi engelden bu kadar (m) once baslar.</summary>
        public const float DuckLeadMeters = 6f;

        /// <summary>Kacis egrisi bu serit kesrinde biter: sonrasi kacis seridinde engelin yaninda (bedava) olurdu.</summary>
        public const float EscapeCurveEnd = 0.70f;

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

        /// <summary>Ritim gruplari (ve oge ile grup) arasi bos hucre ("nefes"); bolge 1'de BreathCellsZoneOne (daha
        /// sik coin: ilk 600 m oyuncuyu baglar), boost koridorunda 1.</summary>
        public const int BreathCells = 2;
        public const int BreathCellsZoneOne = 1;

        /// <summary>Rehber icin yalniz bu kadar ardisik hucre varsa duz cizgi yerine 2 + bosluk + 1 (bosluk ShortGapAt'inci
        /// hucrede; aralik 4 m = CoinReachability.GroupGapMeters, grup kopmaz).</summary>
        private const int ShortGuideCells = 4, ShortGapAt = 2;

        /// <summary>Kacis seridi bir sonraki satirda kapanan seritse (slalom orgusu) puan eki.</summary>
        public const float WeaveBonus = 1.5f;

        /// <summary>Ayni seritte ayni yukseklikte ardisik coin (duz cizgi) en cok bu kadar.</summary>
        public const int MaxLevelRun = 7;

        /// <summary>Inisten sonra yeni eylem icin tepki payi (sn) = PlayerSim / PlayerController ziplama tamponu.</summary>
        public const float LandReactSeconds = 0.2f;

        /// <summary>Teleport baglanti egrisi giris seridindeki ilk coin'den bu kadar (m) once baslar: coin, oyuncu serit
        /// degistirmeye baslarken alim yaricapindadir (eskiden 0,5 m sonra baslardi; ardindan gelen kacisa sure kalmiyordu).</summary>
        public const float ConnectLeadMeters = 0.5f;

        /// <summary>Teleport baglantisinda ardisik iki serit degisimi arasi (sn): denetleyicinin komut araligi (Switch 0,35) + 0,05 pay.</summary>
        public const float ConnectStepSeconds = PassabilityTuning.DefaultSwitchSeconds + 0.05f;

        /// <summary>Havada serit degisimiyle ziplama: son serit degisimi engel ortasindan bu kadar (sn) once baslar
        /// (LaneMotor yayi ~0,2 sn'de yerlesir; 0,1 sn pay).</summary>
        public const float AirSwitchLeadSeconds = 0.3f;

        /// <summary>Egilme ogesinin taban puani (yay 4): satirda yayla yarista egilme one gecer (egilme payi alt siniri).</summary>
        public const float DuckBaseScore = 5.2f;

        /// <summary>Onceki ziplamanin inisinden egilme engeline en az bu kadar (sn) olmali.</summary>
        public const float DuckLandSeconds = 0.1f;

        /// <summary>Gec egilme yaklasmasi: serit degisimi engelden (pay dahil) Switch + bu kadar (sn) once biter (egilme payi).</summary>
        public const float LateDuckPadSeconds = 0.15f;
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
        private const int TArc = 1, TDuck = 2, TEscape = 3, TLaunch = 4, TBoost = 5, TDeck = 6, TGuide = 7;

        // Kurulum durumu (statik tamponlar; Build ayirmasiz).
        private static ChunkMeta _chunk;
        private static float _v;
        private static int _cells;
        private static readonly sbyte[] CellLane = new sbyte[MaxCells];
        private static readonly float[] CellShift = new float[MaxCells];
        private static readonly float[] CellY = new float[MaxCells];
        private static readonly float[] CellDz = new float[MaxCells]; // izgaradan kayma (yalniz SwingBar yayi, |dz| <= 1)
        private static readonly bool[] CellNoRhythm = new bool[MaxCells];
        private static readonly bool[] CellCorridor = new bool[MaxCells]; // boost koridoru: akan dalga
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
        private static int _breath;
        private static int _lastDiagDir;
        private static bool _lastStraight; // son ritim grubu duz cizgiydi
        private static bool _started; // en az bir coin kondu (yol basladi)
        private static int _minCell;  // bu hucreden onceki hucrelere coin konmaz (baglantisiz Teleport)
        private static float _leadLand; // onceki parcanin ziplamasinin inisi: oncesinde yer seviyesinde coin yok (oyuncu havada)
        private static float _prevTailZ;    // onceki parcanin son coin'inin z'si (bu parcanin koordinati; yoksa NaN)
        private static float _boundaryStart; // baglantisiz Teleport'ta serit degisiminin en erken z'si (bu parcanin koordinati)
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
            public bool Teleport;    // parcanin ilk ogesi: yol parca basinda giris seridinden ogenin seridine baglanir
            public bool Connect;     // Teleport: baglanti egrisi yasal (Connectable); degilse serit degisimi parca sinirinda
            public bool AirJump;     // ziplama yayi: gec yaklasma, serit degisimi havada (kalkis giris seridinde)
            public bool LateDuck;    // egilme: gec yaklasma, cizgi yeni seride yerlesince baslar
            public float Bonus;      // kacis: orgu eki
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
            Build(chunk, entryLane, speed, seed, zone, into, null, null, -1);
        }

        /// <summary>
        /// Onceki parcanin coin izini bilen bicim (WorldStreamer): prev ve prevCoins (prev'in coin'leri, z'ye gore artan) iz
        /// parca sinirinda havadaysa (ziplama/firlatma yayi) inisi bu parcaya tasir: inise dek yer seviyesinde coin ve yeni
        /// ziplama yayi konmaz (zincir kurali parca sinirindan surer). prev null: onceki iz bilinmiyor (yerde varsayilir).
        /// prevEntryLane: prev'in kurulurkenki giris seridi (onceki son grup bu parcanin engelleriyle onun on yolundan dogrulanir;
        /// -1: dogrulanmaz). Sonuc yalniz parametrelere baglidir (gizli durum yok).
        /// </summary>
        public static void Build(ChunkMeta chunk, int entryLane, float speed, int seed, int zone, List<CoinSpot> into,
            ChunkMeta prev, IReadOnlyList<CoinSpot> prevCoins, int prevEntryLane)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            if (into == null) throw new ArgumentNullException("into");
            if (entryLane < 0 || entryLane >= PassabilityTuning.LaneCount) throw new ArgumentOutOfRangeException("entryLane");
            if (!(speed > 0f)) throw new ArgumentOutOfRangeException("speed");
            float landing = prev != null && prevCoins != null ? LeadLanding(prev, prevCoins, entryLane, speed) : float.MinValue;
            // Sinirda serit degisimi en erken: onceki parcanin son coin'inden sonra, onceki parcanin cikis penceresinden
            // (EdgeWindowMeters) once degil. Onceki iz bilinmiyorsa son coin z = Length - CellZ(0) varsayilir.
            _boundaryStart = -CellZ(0);
            _prevTailZ = prev != null && prevCoins != null && prevCoins.Count > 0 ? prevCoins[prevCoins.Count - 1].Z - prev.Length : float.NaN;
            PrevTail.Clear();
            PrevTailCutZ = float.NaN;
            PrevAll.Clear();
            if (prevCoins != null) for (int i = 0; i < prevCoins.Count; i++) PrevAll.Add(prevCoins[i]);
            // Onceki cagri bu parcanin oncesini kurduysa giris seridi bilinir (birlesik grup onun on yolundan dogrulanir).
            _prevEntry = prev != null ? prevEntryLane : -1; // onceki parcanin giris seridi (bilinmiyorsa -1): acik parametre
            if (!float.IsNaN(_prevTailZ))
            {
                int t = prevCoins.Count - 1;
                while (t > 0 && prevCoins[t].Z - prevCoins[t - 1].Z <= CoinReachability.GroupGapMeters + 1e-3f) t--;
                for (int i = t; i < prevCoins.Count; i++) PrevTail.Add(prevCoins[i]);
            }
            if (prev != null && prevCoins != null)
                _boundaryStart = prevCoins.Count > 0
                    ? Math.Max(-PassabilityTuning.EdgeWindowMeters, Math.Min(-CellZ(0), prevCoins[prevCoins.Count - 1].Z - prev.Length))
                    : -PassabilityTuning.EdgeWindowMeters;
            into.Clear();
            if (chunk.Coins == CoinRecipe.None || !ShouldPlace(chunk.Tier, seed))
            {
                // Coin'siz parcada da onceki parcanin kuyrugu bu parcanin engelleriyle dogrulanir.
                if (prev != null)
                {
                    _chunk = chunk;
                    _v = speed;
                    GuardClock.Reset();
                    GuardClock.Start();
                    CheckPrevTail(prev);
                    _chunk = null;
                }
                return;
            }

            Begin(chunk, speed, seed, entryLane, landing);
            _breath = zone == 1 ? BreathCellsZoneOne : BreathCells;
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
                    // Henuz coin yok ve imlec giris seridinde: yol parca basinda ogenin seridine baglanabilir (Survive imleci
                    // tasidiysa oyuncu hala giris seridindedir; o zaman yalniz yaklasma).
                    bool first = !_started && _cursor == entryLane;
                    if (elements < maxElements && Choose(r, first, out plan))
                    {
                        Commit(plan);
                        if (plan.Type != TGuide) elements++; // rehber oge sayilmaz (bolge 1'de tek oge kurali)
                    }
                    else
                    {
                        Survive(r);
                    }
                }
                Rhythm(_nextRhythmCell, _cells - 1, true);
            }
            PruneSmallGroups();
            if (chunk.Tier < ChunkMeta.MaxTier && chunk.Obstacles.Count > 0 && !AnyCoin()) TailGuide();
            if (prev != null)
            {
                GuardClock.Reset();
                GuardClock.Start();
                // Uretim aninda dogrula-ve-buda: kural yamalari her birlesimi kapsamiyor (sinirda ardisik yaylar, hizli cift
                // serit baglantilari); tek yolla alinmayan grup silinir.
                PruneUnreachable(prev, entryLane);
                if (chunk.Tier < ChunkMeta.MaxTier && chunk.Obstacles.Count > 0 && !AnyCoin())
                {
                    TailGuide();
                    PruneUnreachable(prev, entryLane);
                }
                if (chunk.Tier < ChunkMeta.MaxTier && chunk.Obstacles.Count > 0 && !AnyCoin())
                {
                    SurvivalGuide(prev, entryLane);
                    PruneUnreachable(prev, entryLane);
                }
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

        // Onceki parcanin izi sinirda havadaysa inisin z'si (bu parcanin koordinatinda; sinirdan once inerse ya da iz yerdeyse
        // float.MinValue). Son havadaki coin'lerden yay yonu (yukselen/alcalan) ve yuksekligi; v0 yukseklige yeten en kucuk
        // firlatma (ziplama, rampa, yastik); tek coin'de yukselen varsayilir (temkinli: daha gec iner).
        private static float LeadLanding(ChunkMeta prev, IReadOnlyList<CoinSpot> coins, int entryLane, float speed)
        {
            int n = coins.Count;
            if (n == 0) return float.MinValue;
            CoinSpot c = coins[n - 1];
            if (c.Lane != entryLane || c.Shift != 0f) return float.MinValue;
            float h = c.Y - ChunkDecor.CoinY - GroundField.HeightAt(prev.Decks, c.X, c.Z);
            if (h < 0.3f) return float.MinValue;
            bool rising = true;
            if (n >= 2 && coins[n - 2].Lane == c.Lane && c.Z - coins[n - 2].Z <= SpacingMeters + 0.5f)
                rising = c.Y > coins[n - 2].Y;
            float g = PassabilityTuning.Gravity;
            float v0 = PassabilityTuning.JumpV0;
            if (h > v0 * v0 / (2f * g)) v0 = PassabilityTuning.RampV0;
            if (h > v0 * v0 / (2f * g)) v0 = PassabilityTuning.SpringV0;
            float disc = Math.Max(0f, v0 * v0 - 2f * g * h);
            float t = (v0 + (rising ? -1f : 1f) * (float)Math.Sqrt(disc)) / g;
            float land = c.Z + speed * (PassabilityTuning.AirTime(v0) - t) - prev.Length;
            return land > -speed * PassabilityTuning.JumpAirTime ? land : float.MinValue; // sinirdan once inis de surer (tepki payi)
        }

        private static void Begin(ChunkMeta chunk, float speed, int seed, int entryLane, float leadLanding)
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
                CellCorridor[k] = false;
            }
            _rows = 0;
            _cursor = entryLane;
            _ready = CellZ(0); // yaklasma parcada gorunsun; yetisilmeyen ilk oge parca basinda baglanir (Connect)
            // Onceki parcanin izi sinirda havadaysa (LeadLanding): zincir ve inis tepkisi parca sinirindan surer.
            _lastLand = leadLanding;
            _lastArc = leadLanding == float.MinValue ? float.MinValue : leadLanding - 0.5f * speed * PassabilityTuning.JumpAirTime;
            _leadLand = leadLanding;
            _nextRhythmCell = 0;
            _lastDiagDir = 1;
            _lastStraight = false;
            _started = false;
            _minCell = 0;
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

        // Serit degisiminin kaynak seridi: kapatan engel ya da yanal cikisi olmayan engel (Gap, Tunnel, NoEnter) [z0, z1]'de mi?
        private static bool NoSwitchFrom(int lane, float z0, float z1)
        {
            return Hard(lane, z0, z1, -1) || NoLateralExit(lane, z0, z1);
        }

        // Seritte yanal cikisi olmayan engel (Gap, Tunnel, NoEnter) [z0, z1]'de mi?
        private static bool NoLateralExit(int lane, float z0, float z1)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            float m = PassabilityTuning.ObstacleMarginMeters;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (o.Lane != lane) continue;
                if (o.Kind != ObstacleKind.Gap && o.Kind != ObstacleKind.Tunnel && !o.HasFlag(ObstacleFlags.NoEnter)) continue;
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

        // z, obs engelini icermeyen bir satirin bandinda mi?
        private static bool InOtherBand(float z, int obs)
        {
            for (int r = 0; r < _rows; r++)
            {
                if (obs >= RowFirst[r] && obs <= RowLast[r]) continue;
                if (z >= RowStart[r] - BandMeters && z <= RowEnd[r] + BandMeters) return true;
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
            if (k < _minCell || k >= _cells || CellLane[k] >= 0) return false;
            int lane = (int)Math.Round(lanePos);
            if (lane < 0) lane = 0;
            if (lane > PassabilityTuning.LaneCount - 1) lane = PassabilityTuning.LaneCount - 1;
            float shift = lanePos - lane;
            if (Math.Abs(shift) < 1e-3f) shift = 0f;
            float z = CellZ(k) + dz;
            if (z < _leadLand && y < ChunkDecor.CoinY + 0.5f) return false;
            // Kaymali coin parca kenarina 1 m'den yaklasmaz (komsu parcanin z = 1 coin'iyle cakismaz).
            if (dz != 0f && (z < SpacingMeters * 0.5f - 1e-3f || z > _chunk.Length - SpacingMeters * 0.5f + 1e-3f)) return false;
            if (!Clear((lane - 1 + shift) * PassabilityTuning.LaneSpacing, z, y)) return false;
            _started = true;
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
                        if (PlanDuck(i, out p)) Consider(ref best, ref found, p, DuckBaseScore, firstRow); // esitlikte egilme (yay daha sik secilebilir)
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
            // Son care: satir bandi boyunca tamamen bos serit (rehber; risksiz, iki hucrede bir). Yaklasma kurallari aynen.
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                Plan g;
                if (PlanGuide(row, lane, out g)) Consider(ref best, ref found, g, 1f, firstRow);
            }
            return found;
        }

        private static bool PlanGuide(int row, int lane, out Plan p)
        {
            p = default(Plan);
            float z0 = RowStart[row] - BandMeters - 2f * SpacingMeters, z1 = RowEnd[row] + BandMeters + 2f * SpacingMeters;
            z0 = Math.Max(z0, Math.Max(CellZ(0), _ready)); // imlec seridine varistan once coin yok
            z1 = Math.Min(z1, CellZ(_cells - 1));
            if (z1 - z0 < 2f * (GroupMinCoins - 1) * SpacingMeters - 1e-3f) return false; // en az GroupMinCoins coin
            if (AnyIn(lane, z0 - 1f, z1 + 1f, -1)) return false;
            if (Taken(z0, z1)) return false;
            p.Type = TGuide;
            p.Obs = RowFirst[row];
            p.Start = lane;
            p.Exit = lane;
            p.ElemStart = z0;
            p.Pivot = z1;
            p.Deadline = z0 - _v * PassabilityTuning.DefaultSwitchSeconds;
            p.ExitReady = z1;
            return true;
        }

        // Rehber: [ElemStart, Pivot] boyunca seritte iki hucrede bir coin (komsu hucre bos; duz cizgi ve yogun bedava dizi olmaz).
        private static int PlaceGuide(Plan p)
        {
            int last = -1;
            int ga = Math.Max(Math.Max(0, CellAtOrAfter(p.ElemStart)), _minCell), gb = Math.Min(CellAtOrBefore(p.Pivot), _cells - 1);
            bool dense = (gb - ga) / 2 + 1 < GroupMinCoins; // iki hucrede bir GroupMinCoins'e yetmiyorsa ardisik
            for (int k = ga; k <= gb; k++)
            {
                if (dense && k == ga + ShortGapAt && gb - ga + 1 == ShortGuideCells) continue; // 2 + bosluk + 1
                if (!dense && ((k > 0 && CellLane[k - 1] >= 0) || (k + 1 < _cells && CellLane[k + 1] >= 0))) continue;
                if (Put(k, p.Start, ChunkDecor.CoinY)) last = k;
            }
            return last;
        }

        // Puan: tur onceligi - imlecten uzaklik + orgu eki + kucuk tohum payi. Parcanin ilk ogesinde yetisilmeyen oge de aday
        // (Teleport, ceza 1,5): yol parca basinda giris seridinden ogenin seridine bir egriyle baglanir (Connectable) ya da
        // serit degisimi parca sinirinda yapilir (BoundarySwitchable); ikisi de yasal degilse oge secilmez.
        private static void Consider(ref Plan best, ref bool found, Plan p, float baseScore, bool allowTeleport)
        {
            p.Score = baseScore - Math.Abs(p.Start - _cursor) + p.Bonus + 0.5f * Random01();
            if (!Approachable(p) && p.Type == TArc)
            {
                // Gec yaklasma: kalkis giris seridinde, serit degisimi havada; engelin ortasina yeni seritte yerlesilir.
                Plan q = p;
                q.AirJump = true;
                q.Deadline = p.Pivot - AirSwitchLeadSeconds * _v;
                if (Approachable(q)) p = q;
            }
            if (!Approachable(p) && p.Type == TDuck)
            {
                // Gec yaklasma: serit degisimi engelden hemen once biter, egilme cizgisi yeni seride yerlesince baslar.
                Plan q = p;
                q.LateDuck = true;
                q.Deadline = _chunk.Obstacles[p.Obs].ZStart - PassabilityTuning.ObstacleMarginMeters
                             - _v * (PassabilityTuning.DefaultSwitchSeconds + LateDuckPadSeconds);
                if (Approachable(q)) p = q;
            }
            if (!Approachable(p))
            {
                if (!allowTeleport) return;
                p.Teleport = true;
                p.Connect = Connectable(p);
                if (!p.Connect && !BoundarySwitchable(p)) return;
                p.Score = baseScore - 1.5f + p.Bonus + 0.5f * Random01();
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
            // Kalkis, engel ustu ve inis (pist dahil) bos olmali: inis tarafindaki kutunun ardindaki yay/pist coin'ine
            // oyuncu o seritte inemez (eskiden yalniz kutuya giren coin Clear ile dusuyordu).
            if (Hard(lane, takeoff - 1f, c + half + ArcRunwayCoins * SpacingMeters + 1f, -1)) return false;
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
            // Onceki ziplamanin inisi engelden (tepki payiyla) once olmali; cizgi inisten sonra baslar.
            if (o.ZStart - PassabilityTuning.ObstacleMarginMeters < _lastLand + DuckLandSeconds * _v) return false;
            if (start < _lastLand) start = _lastLand;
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
            // Orgu: kacis seridi bir sonraki satirda kapaniyorsa (slalom) iz o seride doner, oradan yine kacar.
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            for (int j = 0; j < obs.Count; j++)
            {
                ChunkObstacle n = obs[j];
                if (j != i && IsHard(n) && InLane(n, e) && n.ZStart > o.ZEnd && n.ZStart - o.ZEnd < _v * 1.2f + LeadCoins * SpacingMeters)
                {
                    p.Bonus = WeaveBonus;
                    break;
                }
            }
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
            // Havada degisimde ogenin kendi engeli (Low/Gap) hedef seritte uzerinden gecilen engeldir; giris seridinde havada
            // egilme engeli olmamali.
            int exclude = p.AirJump || p.LateDuck ? p.Obs : -1;
            if (p.AirJump && (ActionIn(_cursor, p.ElemStart, z + (d - 1) * step + _v * PassabilityTuning.DefaultSwitchSeconds, false, -1)
                              || Hard(_cursor, p.ElemStart, p.Pivot + 0.5f * _v * PassabilityTuning.JumpAirTime, -1))) return false;
            for (int n = 0; n < d; n++)
            {
                int to = from + dir;
                float zSwitch = z + n * step;
                if (AnyIn(to, zSwitch - 1f, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds + 1f, exclude)) return false;
                if (NoSwitchFrom(from, zSwitch - 2f, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds)) return false;
                from = to;
            }
            float last = z + (d - 1) * step;
            return !Hard(p.Start, last, p.ElemStart, -1);
        }

        // Teleport baglantisi (Connect: giris seridindeki ilk coin alinir alinmaz ogenin seridine serit yayi) yasal mi? Her
        // degisimde kaynak serit kapanmadan cikilir ve hedef seritte engel yok; ogenin kendi serit degisimi (kacis kivrilmasi)
        // son degisimden en az bir serit degisimi suresi sonra (SwitchesFrom). Ogenin coin'leri yerlesmeden once konmaz (Commit).
        private static bool Connectable(Plan p)
        {
            return !float.IsNaN(SwitchesFrom(p, ConnectStart()));
        }

        // Baglantisiz Teleport (baglanti egrisi yasal degilse): serit degisimi parca sinirinda, onceki parcanin son coin'i
        // alinir alinmaz (_boundaryStart) baslar (egri coin'i yok).
        private static bool BoundarySwitchable(Plan p)
        {
            return !float.IsNaN(SwitchesFrom(p, _boundaryStart));
        }

        // Teleport'ta son serit degisiminin z'si.
        private static float TeleportLast(Plan p)
        {
            return (p.Connect ? ConnectStart() : _boundaryStart)
                   + (Math.Abs(p.Start - _cursor) - 1) * _v * ConnectStepSeconds;
        }

        // z'de baslayan, aralari v (Switch + LandReact) serit degisimleriyle imlecten ogenin seridine gecis yasal mi? Yasalsa
        // son degisimin z'si, degilse NaN. Kacis ogesinde kivrilma son degisimden en az v Switch sonra.
        private static float SwitchesFrom(Plan p, float z)
        {
            int d = Math.Abs(p.Start - _cursor);
            float step = _v * ConnectStepSeconds;
            float last = z + (d - 1) * step;
            if (p.Type == TEscape && last + _v * PassabilityTuning.DefaultSwitchSeconds > p.Pivot) return float.NaN;
            if (p.Type == TDuck && last + _v * PassabilityTuning.DefaultSwitchSeconds
                > _chunk.Obstacles[p.Obs].ZStart - PassabilityTuning.ObstacleMarginMeters) return float.NaN; // egilme engeline yetisilmez
            // Yastik ancak ustune basilinca firlatir: oyuncu yastik basinda yeni seride yerlesmis olmali.
            ChunkObstacle o = _chunk.Obstacles[p.Obs];
            if (p.Type == TLaunch && o.Kind == ObstacleKind.SpringPad
                && last + 0.5f * _v * PassabilityTuning.DefaultSwitchSeconds > o.ZStart) return float.NaN;
            int dir = p.Start > _cursor ? 1 : -1;
            int from = _cursor;
            for (int n = 0; n < d; n++)
            {
                int to = from + dir;
                float zSwitch = z + n * step, zEnd = zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds;
                if (AnyIn(to, Math.Max(0f, zSwitch - 1f), zEnd + 1f, p.Type == TDuck && to == p.Start ? p.Obs : -1)) return float.NaN;
                // Kapatan engel kaynak seritte yalniz serit izinden cikilana dek (SourceLaneClearFraction x Switch; kacis ve
                // Survive ile ayni) bos olmali; yanal cikissiz engel (Gap, Tunnel, NoEnter) tum degisim boyunca.
                if (Hard(from, Math.Max(0f, zSwitch - 2f), zSwitch + _v * PassabilityTuning.SourceLaneClearFraction * PassabilityTuning.DefaultSwitchSeconds, -1)
                    || NoLateralExit(from, Math.Max(0f, zSwitch - 2f), zEnd)) return float.NaN;
                from = to;
            }
            if (Hard(p.Start, Math.Max(0f, last), p.ElemStart, -1)) return float.NaN;
            return last;
        }

        // Baglanti egrisinin basi: giris seridindeki ilk coin'e (z = CellZ(0)) alim yaricapi icinde varildiktan hemen sonra.
        private static float ConnectStart()
        {
            return CellZ(0) - ConnectLeadMeters;
        }

        // ---------------------------------------------------------------- yerlesim

        private static void Commit(Plan p)
        {
            if (p.Teleport)
            {
                // Yasal baglanti egrisi yoksa serit degisimi parca sinirinda. Ogenin coin'leri oyuncu yeni seride
                // yerlestikten sonra baslar.
                if (p.Connect) Connect(p.Start);
                _minCell = CellAtOrAfter(TeleportLast(p) + 0.5f * _v * PassabilityTuning.DefaultSwitchSeconds);
                _nextRhythmCell = Math.Max(_nextRhythmCell, _minCell); // ritim de oyuncu yeni seride varinca
                _cursor = p.Start;
            }
            int d = Math.Abs(p.Start - _cursor);
            float approachStart = p.ElemStart;
            if (d > 0)
            {
                float step = _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
                approachStart = p.Deadline - (d - 1) * step - SpacingMeters;
                if (p.AirJump) approachStart = Math.Min(approachStart, p.ElemStart - (ArcRunwayCoins + 1) * SpacingMeters);
            }
            // Ogeden (ya da yaklasmadan) once nefes payi birakarak ritim.
            int lastRhythm = CellAtOrBefore(approachStart) - _breath;
            Rhythm(_nextRhythmCell, lastRhythm, false);

            if (d > 0)
            {
                float step = _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
                float z = p.Deadline - (d - 1) * step;
                int dir = p.Start > _cursor ? 1 : -1;
                float arc = p.AirJump ? p.Pivot : float.NaN;
                int lastCell = -1;
                if (p.AirJump)
                {
                    // Havada serit degisimi: kalkis pisti ve yayin basi giris seridinde.
                    float half = 0.5f * _v * PassabilityTuning.JumpAirTime;
                    for (int k = Math.Max(0, CellAtOrAfter(p.Pivot - half - ArcRunwayCoins * SpacingMeters)); k < CellAtOrAfter(z) && k < _cells; k++)
                        if (Put(k, _cursor, ArcHeight(CellZ(k), arc))) lastCell = k;
                }
                for (int n = 0; n < d; n++)
                {
                    float zSwitch = z + n * step;
                    int from = _cursor + n * dir;
                    int k0 = CellAtOrBefore(zSwitch);
                    if (Put(k0, from, ArcHeight(CellZ(k0), arc))) lastCell = Math.Max(lastCell, k0);
                    lastCell = Math.Max(lastCell, Curve(from, from + dir, zSwitch, zSwitch + step, SettledFraction, arc));
                }
                if (p.AirJump || p.LateDuck) _minCell = lastCell + 1; // ogenin seridindeki coin'ler egriden sonra
            }

            ChunkObstacle o = _chunk.Obstacles[p.Obs];
            int last = -1;
            switch (p.Type)
            {
                case TArc: last = PlaceArc(o, p.Pivot); break;
                case TDuck: last = PlaceDuck(o, p.ElemStart); break;
                case TEscape: last = PlaceEscape(o, p); break;
                case TLaunch: last = PlaceLaunch(o, p.Start); break;
                case TBoost: last = PlaceLead(p.Start, p.ElemStart, o.ZStart); break;
                case TDeck: last = PlaceDeck(o); break;
                case TGuide: last = PlaceGuide(p); break;
            }
            _minCell = 0;
            if (p.Type == TArc)
            {
                _lastArc = p.Pivot;
                _lastLand = p.Pivot + 0.5f * _v * PassabilityTuning.JumpAirTime;
            }
            if (p.Type == TBoost)
            {
                AirWindow w;
                if (PassabilityRules.TryGetClearWindow(o, _v, out w))
                    for (int k = Math.Max(0, CellAtOrAfter(w.ZStart)); k <= CellAtOrBefore(w.ZEnd) && k < _cells; k++)
                        CellCorridor[k] = true;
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
            _nextRhythmCell = Math.Max(_nextRhythmCell, last + 1 + _breath);
            _lastStraight = false;
        }

        // Parca basi baglantisi: giris seridinde ilk hucreye coin, oradan hedef seride serit yayi (gerekirse iki adim).
        // Ogenin ilk coin'leriyle cakisan hucre baglantiya kalir (yol kopmaz, sinirda serit atlamasi olmaz).
        private static void Connect(int target)
        {
            int from = _cursor;
            if (from == target) return;
            int dir = target > from ? 1 : -1;
            float z = ConnectStart();
            Put(0, from, ChunkDecor.CoinY);
            while (from != target)
            {
                Curve(from, from + dir, z, z + _v * PassabilityTuning.DefaultSwitchSeconds, SettledFraction);
                from += dir;
                z += _v * ConnectStepSeconds;
            }
        }

        // Serit degisimi egrisi: zSwitch'ten itibaren (zSwitch, zEnd] hucrelerinde yay boyunca; yerlesince biter.
        private static int Curve(int from, int to, float zSwitch, float zEnd, float stopAt)
        {
            return Curve(from, to, zSwitch, zEnd, stopAt, float.NaN);
        }

        // arcCenter: havada serit degisimi (ziplama yayi bu merkezle; coin yay yuksekliginde).
        private static int Curve(int from, int to, float zSwitch, float zEnd, float stopAt, float arcCenter)
        {
            int last = -1;
            for (int k = CellAtOrAfter(zSwitch + 1e-3f); k <= CellAtOrBefore(zEnd) && k < _cells; k++)
            {
                float f = LaneShift((CellZ(k) - zSwitch) / _v);
                if (f >= stopAt) break;
                if (Put(k, from + (to - from) * f, ArcHeight(CellZ(k), arcCenter))) last = k;
            }
            return last;
        }

        // Yer coin'i ya da (arcCenter verildiyse) o merkezli ziplama yayinin yuksekligi.
        private static float ArcHeight(float z, float arcCenter)
        {
            if (float.IsNaN(arcCenter)) return ChunkDecor.CoinY;
            return Math.Max(ChunkDecor.CoinY, JumpArcY(z, arcCenter, _v));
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
                if (!FreeBeside(o.Lane, CellZ(k) + dz)) Put(k, o.Lane, ChunkDecor.CoinY, dz);
            for (int k = CellAtOrBefore(c + half - dz) + 1; k <= CellAtOrBefore(c + half + ArcRunwayCoins * SpacingMeters - dz) && k < _cells; k++)
                if (!FreeBeside(o.Lane, CellZ(k) + dz) && Put(k, o.Lane, ChunkDecor.CoinY, dz)) last = k;
            for (int k = CellAtOrAfter(c - half - dz); k <= CellAtOrBefore(c + half - dz) && k < _cells; k++)
            {
                float z = CellZ(k) + dz;
                if (swing && Math.Abs(z - c) < SwingCoinClearMeters) continue;
                if (FreeBeside(o.Lane, z)) continue;
                float y = Math.Max(ChunkDecor.CoinY, JumpArcY(z, c, _v));
                if (Put(k, o.Lane, y, dz) && k > last) last = k;
            }
            if (swing) PlaceSwingEdge(o, c, dz);
            return last;
        }

        // Yay ucundaki coin bedava mi? Ziplama tepesi (JumpV0) dusuk: yayin uclari ayakta kosanin alim yaricapinda. Seridinde
        // [z - EarnedBackMeters, z + BandMeters] engelsizken yan seritte z +- BandMeters icinde engel varsa coin guvenli
        // seritte engelin yaninda bedava olur; konmaz (yay engelin ustunde ve hemen ardinda surer).
        private static bool FreeBeside(int lane, float z)
        {
            IReadOnlyList<ChunkObstacle> obs = _chunk.Obstacles;
            bool beside = false;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (o.ZEnd < z - EarnedBackMeters || o.ZStart > z + BandMeters) continue;
                if (InLane(o, lane)) return false;
                if (o.ZEnd >= z - BandMeters) beside = true;
            }
            return beside;
        }

        // SwingBar yayi: ip hattindaki hucre bos kalir. Ondan onceki coin uzaktaysa (serit degisimi havada, yay seridine
        // ancak ip hattinin yakininda yerlesir) hucrenin coin'i bos bolgenin hemen onune kayar: yay seridindeki iz ipten
        // once de baslar. Onceki coin yakinsa (yay izgarasi ip hattina kadar surer) ek coin konmaz.
        private static void PlaceSwingEdge(ChunkObstacle o, float c, float dz)
        {
            int k = Math.Max(0, CellAtOrBefore(c + 0.5f * SpacingMeters));
            float z = c - SwingCoinClearMeters - SwingEdgeMarginMeters;
            float edgeDz = z - CellZ(k);
            if (edgeDz < -1f) return;
            if (k > 0 && CellLane[k - 1] >= 0 && z - (CellZ(k - 1) + CellDz[k - 1]) < SwingEdgeMinGapMeters) return;
            Put(k, o.Lane, Math.Max(ChunkDecor.CoinY, JumpArcY(z, c, _v)), edgeDz);
        }

        private static int PlaceDuck(ChunkObstacle o, float start)
        {
            int last = -1;
            int first = CellAtOrAfter(start);
            int end = CellAtOrBefore(o.ZEnd + 0.5f);
            if (end - first + 1 > MaxLevelRun) first = end - MaxLevelRun + 1;
            for (int k = first; k <= end && k < _cells; k++)
                if (Put(k, o.Lane, DuckY)) last = k;
            return last;
        }

        private static int PlaceEscape(ChunkObstacle o, Plan p)
        {
            int last = -1;
            // Kosan coin'ler baska bir satirin bandinda (onceki engelin yaninda, guvenli seritte) baslamaz.
            for (int k = CellAtOrAfter(p.ElemStart); k <= CellAtOrBefore(p.Pivot - 1e-3f) && k < _cells; k++)
                if (!InOtherBand(CellZ(k), p.Obs) && Put(k, p.Start, ChunkDecor.CoinY)) last = k;
            int c = Curve(p.Start, p.Exit, p.Pivot, p.Pivot + _v * PassabilityTuning.DefaultSwitchSeconds, EscapeCurveEnd);
            if (c > last) last = c;
            if (o.Kind == ObstacleKind.Drop)
            {
                // Drop: golge uyarisiyla birlikte yaninda "guvenli yer" coin'i; kacis egrisinden ona kacis seridinde iz
                // surer (tek basina kalan yan serit coin'i olmaz).
                int k = CellAtOrBefore(0.5f * (o.ZStart + o.ZEnd) + 0.5f * SpacingMeters);
                if (Put(k, p.Exit, ChunkDecor.CoinY))
                {
                    for (int j = Math.Max(last + 1, CellAtOrAfter(p.Pivot)); j < k; j++) Put(j, p.Exit, ChunkDecor.CoinY);
                    if (k > last) last = k;
                }
            }
            else
            {
                // Kisa kalan kacis (Teleport'ta kosan coin'ler kesildi): iz kacis seridinde iki hucrede bir surer, grup
                // GroupMinCoins'e tamamlanir (yogun bedava dizi olmaz).
                int n = 0;
                for (int k = Math.Max(0, CellAtOrAfter(p.ElemStart)); k <= last; k++) if (CellLane[k] >= 0) n++;
                float end = o.ZEnd + BandMeters;
                if (last >= 0 && n < GroupMinCoins && !AnyIn(p.Exit, CellZ(last), end, p.Obs))
                    for (int k = last + 2; n < GroupMinCoins && k <= CellAtOrBefore(end) && k < _cells; k += 2)
                        if (Put(k, p.Exit, ChunkDecor.CoinY)) { n++; last = k; }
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

        // Ogesi olmayan satir: imlec seridi kapaliysa satir boyunca acik en yakin serit (coin'siz gecilir). Imlec seridindeki
        // ritim, satirdan once o seride gecmeye (d degisim, aralari v (Switch + React)) yer birakarak biter: coin izi
        // oyuncuyu kacamayacagi bir seritte birakmaz (oge oncesi de; eskiden yol baslamadan imlec giris seridinde kaliyordu).
        private static void Survive(int row)
        {
            float z0 = RowStart[row] - 1f, z1 = RowEnd[row] + 1f;
            if (!Hard(_cursor, z0, z1, -1))
            {
                Guide(row);
                return;
            }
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
            int switches = Math.Abs(best - _cursor);
            float lastSwitch = RowStart[row] - PassabilityTuning.ObstacleMarginMeters
                               - _v * (PassabilityTuning.SourceLaneClearFraction * PassabilityTuning.DefaultSwitchSeconds + EscapeMarginSeconds);
            float firstSwitch = lastSwitch - (switches - 1) * _v * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds);
            Rhythm(_nextRhythmCell, CellAtOrBefore(firstSwitch) - 1, false);
            // Oyuncu yeni seride en erken: yol baslamadiysa parca sinirindan (_boundaryStart), basladiysa imlec seridindeki
            // son coin'den sonra; degisimler arasi v ConnectStep, son degisimin yarisinda alim. Coin'siz bas tarafta en
            // gec-degisim plani (firstSwitch) yetisilmez olabilir: yeni seritteki ilk coin bu varistan once konmaz.
            float from = _started ? Math.Max(_ready, LastCoinZ()) : _boundaryStart;
            float arrive = from + (switches - 1) * _v * ConnectStepSeconds + 0.5f * _v * PassabilityTuning.DefaultSwitchSeconds;
            _cursor = best;
            _ready = Math.Max(_ready, Math.Max(RowEnd[row], arrive));
            _nextRhythmCell = Math.Max(_nextRhythmCell, CellAtOrAfter(Math.Max(RowEnd[row] + BandMeters, _ready)));
        }

        // Ogesiz satirda imlec seridi tamamen bossa (bant boyunca hic engel yok): bant boyunca iki hucrede bir (4 m arali)
        // rehber coin. Oyuncu seritte kalarak alir; yan seritteki engelin yaninda tek tek durur (yogun bedava dizi ve duz
        // cizgi olmaz), ritim gruplariyla tek grup olur. Eskiden bu satirlar coin'siz kaliyor ya da imkansiz Teleport'a gidiyordu.
        private static void Guide(int row)
        {
            float z0 = RowStart[row] - BandMeters, z1 = RowEnd[row] + BandMeters;
            if (AnyIn(_cursor, z0 - 1f, z1 + 1f, -1)) return;
            int k0 = Math.Max(CellAtOrAfter(Math.Max(z0, _ready)) + 1, _nextRhythmCell);
            for (int k = k0; k < CellAtOrBefore(z1) && k < _cells; k++)
            {
                if ((k > 0 && CellLane[k - 1] >= 0) || (k + 1 < _cells && CellLane[k + 1] >= 0)) continue; // komsu hucre bos
                Put(k, _cursor, ChunkDecor.CoinY);
            }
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
                // Boost koridorunda akan dalga: yalniz capraz gecis, yon her grupta doner, nefes 1 hucre. Duz gruptan sonra
                // duz grup gelmez (kesikli olur; yer yalniz duz grup kadarsa bos kalir): uzun bos yolda tek tip cizgi dizisi
                // olmaz. Araya oge girince sayac sifirlanir.
                bool corridor = CellCorridor[k];
                uint roll = (NextRandom() >> 8) % 8u;
                uint shape = corridor ? 2u : (roll < 2u ? 0u : (roll < 5u ? 1u : 2u));
                if (shape == 0u && _lastStraight) shape = 1u;
                int n = shape == 0u ? GroupMinCoins : GroupMaxCoins - (int)((NextRandom() >> 8) % 2u); // duz kisa (3), digerleri 4-5
                if (n > run) n = run;
                int breath = corridor ? 1 : _breath;
                if (_lastStraight && n < 4)
                {
                    k += run + 1; // kisa kalan yer yine duz olurdu: bos kalir
                    continue;
                }
                if (shape == 2u && (diagonal || corridor) && n >= 4 && TryDiagonal(k, n, to, corridor))
                {
                    _lastStraight = false;
                    k += n + breath;
                    continue;
                }
                _lastStraight = shape == 0u || n < 4;
                if (shape != 0u && n >= 4)
                {
                    for (int i = 0; i < n; i++)
                        if (i != 2) Put(k + i, _cursor, ChunkDecor.CoinY);
                }
                else
                {
                    for (int i = 0; i < n; i++) Put(k + i, _cursor, ChunkDecor.CoinY);
                }
                k += n + breath;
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
        private static bool TryDiagonal(int k, int n, int to, bool wave)
        {
            int dir = wave ? -_lastDiagDir : ((NextRandom() & 1) == 0 ? -1 : 1);
            int target = _cursor + dir;
            if (target < 0 || target >= PassabilityTuning.LaneCount) target = _cursor - dir;
            float zSwitch = CellZ(k + 1) + 0.25f * SpacingMeters;
            if (zSwitch < _ready) return false;
            float zEnd = CellZ(Math.Min(to, _cells - 1)) + SpacingMeters;
            if (AnyIn(target, zSwitch - 1f, zEnd, -1)) return false;
            if (NoSwitchFrom(_cursor, zSwitch - 1f, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds)) return false;
            for (int i = 0; i < n; i++)
                if (!RhythmCell(k + i, target) && !RhythmCell(k + i, _cursor)) return false;
            Put(k, _cursor, ChunkDecor.CoinY);
            Put(k + 1, _cursor, ChunkDecor.CoinY);
            int last = Curve(_cursor, target, zSwitch, zSwitch + _v * PassabilityTuning.DefaultSwitchSeconds, SettledFraction);
            for (int i = Math.Max(2, last + 1 - k); i < n; i++) Put(k + i, target, ChunkDecor.CoinY);
            _lastDiagDir = target - _cursor;
            _cursor = target;
            _ready = zSwitch + _v * (PassabilityTuning.DefaultSwitchSeconds + LandReactSeconds);
            return true;
        }

        // Tek ya da cift coin kalmaz: ardisik iki coin arasi CoinReachability.GroupGapMeters'tan uzaksa grup biter; GroupMinCoins'ten
        // kucuk grup (yarim kalan yaklasma/kacis egrisi, kopan baglanti) silinir. Parca kenarindaki grup da kendi basina
        // sayilir (komsu parcanin coin'leri bilinmez).
        private static void PruneSmallGroups()
        {
            int first = -1, count = 0;
            float lastZ = float.MinValue;
            // Onceki parcanin son coin'i (z < 0) bu parcanin ilk grubuyla birlesir: o grup kisa da olsa silinmez.
            if (!float.IsNaN(_prevTailZ)) { first = 0; count = GroupMinCoins; lastZ = _prevTailZ; }
            for (int k = 0; k <= _cells; k++)
            {
                bool coin = k < _cells && CellLane[k] >= 0;
                float z = coin ? CellZ(k) + CellDz[k] : float.MaxValue;
                if (coin && first >= 0 && z - lastZ <= CoinReachability.GroupGapMeters + 1e-3f)
                {
                    count++;
                    lastZ = z;
                    continue;
                }
                if (first >= 0 && (coin || k == _cells))
                {
                    if (count < GroupMinCoins)
                        for (int j = first; j < k; j++) CellLane[j] = -1;
                    first = -1;
                }
                if (coin)
                {
                    first = k;
                    count = 1;
                    lastZ = z;
                }
            }
        }

        /// <summary>Dogrula-ve-buda arama butcesi (ziyaret edilen durum); asilirsa grup alinamaz sayilip silinir.</summary>
        public const int GuardBudget = 20000;

        /// <summary>Dogrula-ve-buda sure butcesi (ms, parca basina): asilinca kalan gruplar dogrulanmadan silinir (guvenli taraf).</summary>
        public const double GuardTimeBudgetMs = 50.0;

        private static readonly System.Diagnostics.Stopwatch GuardClock = new System.Diagnostics.Stopwatch();

        // Butceli dogrulama: sure asildiysa false (alinamaz sayilir).
        private static bool Verify(CoinReachability.Course course, int lane, float z0, IList<CoinReachability.Target> t, int first, int count,
            List<CoinReachability.Move> plan)
        {
            if (GuardClock.Elapsed.TotalMilliseconds > GuardTimeBudgetMs) return false;
            return CoinReachability.CanCollect(course, lane, z0, course.Length, t, first, count, plan, GuardBudget);
        }

        private static readonly List<CoinReachability.Target> GuardTargets = new List<CoinReachability.Target>(MaxCells);
        private static readonly List<int> GuardCells = new List<int>(MaxCells);
        private static readonly List<int> GuardGroups = new List<int>(MaxCells);
        private static readonly List<CoinReachability.Target> GuardJoined = new List<CoinReachability.Target>(2 * MaxCells);
        private static readonly ChunkMeta[] GuardChunks = new ChunkMeta[2];
        private static int _prevEntry = -1;
        private static readonly ChunkMeta EdgeLead = ChunkMeta.CreateEmpty(PassabilityTuning.EdgeWindowMeters);
        private static readonly ChunkMeta[] GuardChunks3 = new ChunkMeta[3];
        private static readonly CoinReachability.Course GuardCourse2 = new CoinReachability.Course(new ChunkMeta[0], 1f);
        private static readonly CoinReachability.Course GuardCourse3 = new CoinReachability.Course(new ChunkMeta[0], 1f);
        private static readonly List<CoinSpot> PrevAll = new List<CoinSpot>(MaxCells); // onceki parcanin tum coin'leri (kopya)
        private static readonly List<CoinSpot> PrevTail = new List<CoinSpot>(MaxCells); // onceki parcanin son grubu (parca koordinati)

        // Her grup, onceki parcanin cikis penceresinden (sonu - EdgeWindowMeters) giris seridinde yerlesik baslayan ve bu
        // parcanin sonuna dek yasayan tek yolla (CoinReachability; testlerle ayni tanim) alinmiyorsa silinir.
        private static void PruneUnreachable(ChunkMeta prev, int entryLane)
        {
            float off = prev.Length;
            CheckPrevTail(prev);
            if (!AnyCoin()) return;
            GuardTargets.Clear();
            GuardCells.Clear();
            for (int k = 0; k < _cells; k++)
            {
                if (CellLane[k] < 0) continue;
                GuardTargets.Add(new CoinReachability.Target((CellLane[k] - 1 + CellShift[k]) * PassabilityTuning.LaneSpacing, CellY[k],
                    CellZ(k) + CellDz[k] + off));
                GuardCells.Add(k);
            }
            CoinReachability.SplitGroups(GuardTargets, GuardGroups);
            GuardChunks[0] = prev;
            GuardChunks[1] = _chunk;
            CoinReachability.Course course = GuardCourse2;
            course.Reset(GuardChunks, _v);
            for (int g = 0; g < GuardGroups.Count; g++)
            {
                int first = GuardGroups[g], end = g + 1 < GuardGroups.Count ? GuardGroups[g + 1] : GuardTargets.Count;
                bool ok = Verify(course, entryLane, off - PassabilityTuning.EdgeWindowMeters, GuardTargets, first, end - first, null);
                // Ilk grup onceki parcanin son grubuna bagliysa (arasi <= GroupGap) ikisi tek yolla alinmali: onceki grubun ilk
                // coin'inin seridinde, ondan hemen once yerlesik baslanir (yaklasik; havadaki coin'de yerde varsayilir).
                if (ok && g == 0 && PrevTail.Count > 0 && GuardTargets[0].Z - off - _prevTailZ <= CoinReachability.GroupGapMeters + 1e-3f)
                {
                    GuardJoined.Clear();
                    for (int i = 0; i < PrevTail.Count; i++) GuardJoined.Add(CoinReachability.Target.Of(PrevTail[i], 0f));
                    for (int i = first; i < end; i++) GuardJoined.Add(GuardTargets[i]);
                    CoinSpot head = PrevTail[0];
                    int lane = (int)Math.Round(head.Lane + head.Shift);
                    CoinReachability.Course joinCourse = course;
                    float joinStart = Math.Max(0f, head.Z - CoinReachability.PickupReach);
                    if (_prevEntry >= 0)
                    {
                        // Onceki parcanin on yolundan (cikis penceresi kadar bos yol), onun giris seridinde: testlerle ayni pencere.
                        GuardChunks3[0] = EdgeLead;
                        GuardChunks3[1] = prev;
                        GuardChunks3[2] = _chunk;
                        joinCourse = GuardCourse3;
                        joinCourse.Reset(GuardChunks3, _v);
                        float e = EdgeLead.Length;
                        for (int i = 0; i < GuardJoined.Count; i++)
                            GuardJoined[i] = new CoinReachability.Target(GuardJoined[i].X, GuardJoined[i].Y, GuardJoined[i].Z + e);
                        lane = _prevEntry;
                        joinStart = 0f;
                    }
                    CoinSpot tail = PrevTail[PrevTail.Count - 1];
                    float tailLane = tail.Lane + tail.Shift;
                    float headLane = (GuardTargets[first].X / PassabilityTuning.LaneSpacing) + 1f;
                    ok = Math.Abs(tailLane - headLane) < 0.5f
                         && Verify(joinCourse, lane, joinStart, GuardJoined, 0, GuardJoined.Count, null);
                    if (!ok)
                    {
                        // Birlesimi kopar: onceki grubun sonundan GroupGap icindeki bas coin'leri silinir; kalan (alt kume, tek
                        // basina alinabilir) GroupMinCoins'ten azsa grup tumden silinir.
                        int kept = 0;
                        for (int i = first; i < end; i++)
                        {
                            if (GuardTargets[i].Z - off - _prevTailZ <= CoinReachability.GroupGapMeters + 1e-3f) CellLane[GuardCells[i]] = -1;
                            else kept++;
                        }
                        if (kept >= GroupMinCoins) continue;
                    }
                }
                if (ok) continue;
                for (int i = first; i < end; i++) CellLane[GuardCells[i]] = -1;
            }
        }

        /// <summary>
        /// Son Build'de onceki parcanin son grubu bu parcanin engelleriyle tek yolla alinamadiysa (iz siniri asan yay ya da
        /// cikis, yalniz sonraki parca bilinince kanitlanir) onceki parcanin z &gt;= PrevTailCutZ coin'leri kaldirilmali
        /// (WorldStreamer ve testler yapar); yoksa NaN.
        /// </summary>
        public static float PrevTailCutZ { get; private set; }

        // Onceki parcanin son grubu, onun on yolundan (giris seridi biliniyorsa) bu parcanin sonuna dek tek yolla alinmali.
        // Tutmazsa grup kaldirilir ve bir onceki grup yeni kuyruk olarak ayni sekilde denenir (kuyruk tutana ya da coin bitene dek).
        private static void CheckPrevTail(ChunkMeta prev)
        {
            if (PrevAll.Count == 0 || _prevEntry < 0) return;
            GuardChunks3[0] = EdgeLead;
            GuardChunks3[1] = prev;
            GuardChunks3[2] = _chunk;
            CoinReachability.Course course = GuardCourse3;
            course.Reset(GuardChunks3, _v);
            int end = PrevAll.Count;
            while (end > 0)
            {
                int t = end - 1;
                while (t > 0 && PrevAll[t].Z - PrevAll[t - 1].Z <= CoinReachability.GroupGapMeters + 1e-3f) t--;
                GuardJoined.Clear();
                for (int i = t; i < end; i++) GuardJoined.Add(CoinReachability.Target.Of(PrevAll[i], EdgeLead.Length));
                if (Verify(course, _prevEntry, 0f, GuardJoined, 0, GuardJoined.Count, null)) break;
                PrevTailCutZ = PrevAll[t].Z;
                end = t;
            }
            if (float.IsNaN(PrevTailCutZ)) return;
            PrevTail.Clear();
            if (end == 0) { _prevTailZ = float.NaN; return; }
            int h = end - 1;
            while (h > 0 && PrevAll[h].Z - PrevAll[h - 1].Z <= CoinReachability.GroupGapMeters + 1e-3f) h--;
            for (int i = h; i < end; i++) PrevTail.Add(PrevAll[i]);
            _prevTailZ = PrevAll[end - 1].Z - prev.Length;
        }

        private static readonly List<CoinReachability.Move> GuardMoves = new List<CoinReachability.Move>(32);

        // Son care (tier 0/1 parca hala coin'siz): denetleyicinin hayatta kalma yolu (giris seridinde on yoldan) uzerinde,
        // serit degistirmeden ve ziplamadan gecilen, engelsiz en uzun bolume ardisik 3-4 coin.
        private static void SurvivalGuide(ChunkMeta prev, int entryLane)
        {
            GuardChunks[0] = prev;
            GuardChunks[1] = _chunk;
            CoinReachability.Course course = GuardCourse2;
            course.Reset(GuardChunks, _v);
            GuardMoves.Clear();
            GuardTargets.Clear();
            float off = prev.Length;
            if (!Verify(course, entryLane, off - PassabilityTuning.EdgeWindowMeters, GuardTargets, 0, 0, GuardMoves)) return;
            float settle = _v * ShiftTime(SettledFraction), air = _v * (PassabilityTuning.JumpAirTime + LandReactSeconds);
            int bestK = -1, bestN = 0, bestLane = 0;
            for (int k0 = 0; k0 < _cells; k0++)
            {
                int n = 0, laneAt = -1;
                while (k0 + n < _cells && n < GroupMinCoins + 1)
                {
                    float z = CellZ(k0 + n) + off;
                    int lane = entryLane;
                    bool busy = false;
                    for (int m = 0; m < GuardMoves.Count; m++)
                    {
                        CoinReachability.Move mv = GuardMoves[m];
                        if (mv.Kind == CoinReachability.MoveKind.Left && mv.Z <= z) lane--;
                        if (mv.Kind == CoinReachability.MoveKind.Right && mv.Z <= z) lane++;
                        bool lateral = mv.Kind == CoinReachability.MoveKind.Left || mv.Kind == CoinReachability.MoveKind.Right;
                        if (lateral && z > mv.Z - 1f && z < mv.Z + settle) busy = true;
                        if (mv.Kind == CoinReachability.MoveKind.Jump && z > mv.Z - 1f && z < mv.Z + air) busy = true; // egilen oyuncu yer coin'ini alir
                    }
                    if (busy || (laneAt >= 0 && lane != laneAt) || lane < 0 || lane >= PassabilityTuning.LaneCount) break;
                    float zc = CellZ(k0 + n);
                    if (AnyIn(lane, zc - 1f, zc + 1f, -1) || zc < _leadLand) break;
                    // Onceki parcanin son grubuna baglanmaz (o grup bu yolla birlikte dogrulanmadi).
                    if (!float.IsNaN(_prevTailZ) && zc - _prevTailZ <= CoinReachability.GroupGapMeters + 1e-3f) break;
                    laneAt = lane;
                    n++;
                }
                if (n > bestN) { bestN = n; bestK = k0; bestLane = laneAt; }
            }
            if (bestN < GroupMinCoins) return;
            for (int k = bestK; k < bestK + bestN; k++)
                if (bestN != ShortGuideCells || k != bestK + ShortGapAt) Put(k, bestLane, ChunkDecor.CoinY); // 4 hucre: 2 + bosluk + 1
        }

        // Son konan coin'in z'si (yoksa float.MinValue).
        private static float LastCoinZ()
        {
            for (int k = _cells - 1; k >= 0; k--) if (CellLane[k] >= 0) return CellZ(k) + CellDz[k];
            return float.MinValue;
        }

        private static bool AnyCoin()
        {
            for (int k = 0; k < _cells; k++) if (CellLane[k] >= 0) return true;
            return false;
        }

        // Son care (tier 0/1 parca coin'siz kaldiysa): son engel satirindan sonra imlec seridinde (oyuncunun satirlari gectigi
        // serit; Survive kacisi) engelsiz hucrelerde rehber. Yer yeterse iki hucrede bir, degilse ardisik (en az GroupMinCoins).
        private static void TailGuide()
        {
            float z0 = _ready;
            if (_rows > 0) z0 = Math.Max(z0, RowEnd[_rows - 1] + PassabilityTuning.ObstacleMarginMeters + 1f);
            z0 = Math.Max(z0, _leadLand);
            int k0 = CellAtOrAfter(z0), n = 0;
            while (k0 + n < _cells && !AnyIn(_cursor, CellZ(k0 + n) - 1f, CellZ(k0 + n) + 1f, -1)) n++;
            if (n >= 2 * GroupMinCoins - 1)
            {
                for (int k = k0; k < k0 + n; k += 2) Put(k, _cursor, ChunkDecor.CoinY);
            }
            else if (n >= GroupMinCoins)
            {
                for (int k = k0; k < k0 + n; k++)
                    if (n != ShortGuideCells || k != k0 + ShortGapAt) Put(k, _cursor, ChunkDecor.CoinY); // 4 hucre: 2 + bosluk + 1
            }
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
    }
}
