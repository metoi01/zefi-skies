using System;

namespace Bendrunner.Core.Chunks
{
    /// <summary>Bonus olayi (bolum 3). Ayni anda tek bonus.</summary>
    public enum BonusKind
    {
        None = 0,
        CoinRain = 1,
        RainbowBridge = 2,
        FeverGate = 3
    }

    /// <summary>
    /// Ilerleme kurallari (saf C#): bolge = biyom = 600 m, dongu 6+, bolgeye gore acilan engeller,
    /// bonus/Gem/hediye/Drop sikliklari. Parca sayaclari parca adedidir (uzunluk degil).
    /// </summary>
    public static class ZoneRules
    {
        // ---- Bolge ve biyom ----

        /// <summary>Bolge uzunlugu (m) = ThemeTuning.MetersPerTheme.</summary>
        public const float ZoneMeters = 600f;

        /// <summary>Biyom sayisi (ThemeData.All).</summary>
        public const int BiomeCount = 5;

        /// <summary>Ilk dongu bolgesi (6+: hepsi karisik).</summary>
        public const int LoopStartZone = BiomeCount + 1;

        /// <summary>Bolge basinda tier 0 + ogretici kalip olan parca sayisi.</summary>
        public const int ZoneStartCalmChunks = 2;

        /// <summary>Bolge 1'de en yuksek tier.</summary>
        public const int FirstZoneMaxTier = 1;

        /// <summary>Dongude tier 2 secim payi artisi (dongu basina) ve tavani.</summary>
        public const double Tier2ShareStepPerLoop = 0.10;
        public const double Tier2ShareMax = 0.55;

        // ---- Bonus olaylari ----

        /// <summary>Kosunun ilk bu kadar metresinde hic bonus yok.</summary>
        public const float NoBonusBeforeMeters = 300f;

        public const int CoinRainMinZone = 2;
        public const int CoinRainMinGapChunks = 8;
        /// <summary>Coin Rain uzunlugu ceil(v x CoinRainSeconds / 19) parca. Tasarimda 4 sn; 2,5 sn secildi (bonus payi).</summary>
        public const float CoinRainSeconds = 2.5f;
        /// <summary>Acima: bolge basina en az bu kadar Coin Rain.</summary>
        public const int CoinRainMinPerZone = 1;
        /// <summary>Not: bolge basina en cok bu kadar Coin Rain.</summary>
        public const int CoinRainMaxPerZone = 1;

        /// <summary>
        /// Not: bolge basina bonus metre butcesi. Bolgedeki bonus parcalarinin metresi + adayin uzunlugu
        /// &lt;= 100 m (~%16,7). 0,15 x 600 = 90 m'yi 24 m/sn'deki Coin Rain (4 x 19 = 76 m) tek basina zorlar.
        /// Coin Rain acimasi icin butcede yer ayrilir (diger bonuslar ondan once yagmurun yerini yiyemez).
        /// </summary>
        public const float BonusBudgetMeters = 100f;

        /// <summary>
        /// Not (hedef toplam &lt;= %40): bolge basina set-piece metre butcesi = 0,40 x 600 - BonusBudgetMeters.
        /// Ogretici set-piece'ler de sayilir.
        /// </summary>
        public const float SetPieceBudgetMeters = 0.40f * ZoneMeters - BonusBudgetMeters;

        public const int RainbowMinZone = 3;
        public const int RainbowMinGapChunks = 12;
        public const int RainbowMaxPerZone = 2;
        /// <summary>Rainbow Bridge tek parca, 2 x 19 = 38 m.</summary>
        public const float RainbowBridgeLength = PassabilityTuning.SetPieceLengthShort;

        public const int FeverMinZone = 4;
        public const int FeverMinGapChunks = 15;

        /// <summary>Dongude bonus araligi dongu basina bu kadar parca kisalir, en az BonusMinGapFloor.</summary>
        public const int BonusGapLoopStep = 1;
        public const int BonusMinGapFloor = 6;

        // ---- Toplanabilir ve gokten dusenler ----

        public const int GemMinZone = 2;
        public const double GemChancePerChunk = 0.04;
        public const int GemPityChunks = 25;
        public const int GemCoinValue = 5;

        /// <summary>Hediye B1'den itibaren (tasiyici ucak oyunun basindan gorunur).</summary>
        public const int GiftMinZone = 1;
        public const int GiftMinGapChunks = 8;
        public const int GiftPityChunks = 14;

        /// <summary>Drop B1'den itibaren (engeller ucaktan duser; eskiden B3).</summary>
        public const int DropMinZone = 1;
        /// <summary>Kosunun ilk bu kadar metresinde Drop yok (ogretici bosluk); ilk Drop ogretici kaliptir.</summary>
        public const float NoDropBeforeMeters = 250f;
        /// <summary>Tehlike (Drop) bolge 2+'da en cok 3 parcada bir; bolge basindaki ilk DropZoneStartFreeChunks parcada yok.</summary>
        public const int DropMinGapChunks = 3;
        /// <summary>Bolge 1'de (ogretici biyom) Drop en cok 4 parcada bir.</summary>
        public const int DropMinGapFirstZone = 4;
        public const int DropZoneStartFreeChunks = 2;

        /// <summary>Vagon (yuksek rota) bolge 2'den (Nane).</summary>
        public const int WagonMinZone = 2;

        /// <summary>
        /// Not: vagon ogreticisi bolge 2'nin Gap + SpringPad ogreticilerinden ve sakin parcalardan SONRA, bolge ici
        /// parca &gt;= 6'da (set-piece butcesinden). O kabul edilene dek bolge 2'de baska vagon kalibi yok.
        /// </summary>
        public const int WagonTutorialMinChunk = 6;

        // ---- VARSAYIM (tasarimda sayi yok) ----

        /// <summary>VARSAYIM: uygun parcada bonus/hediye baslama olasiligi (tasarim yalniz "en cok N parcada bir" der).</summary>
        public const double EventChance = 0.15;

        /// <summary>VARSAYIM: bolgede henuz Coin Rain yoksa bu parcadan itibaren zorunlu (600 m ~ 31 parca, yarisi).</summary>
        public const int CoinRainPityChunkInZone = 16;

        // ---- Fonksiyonlar ----

        /// <summary>Mesafenin bolgesi (1 tabanli): 0-600 m = 1.</summary>
        public static int ZoneAt(float meters)
        {
            if (float.IsNaN(meters) || meters < 0f) return 1;
            return (int)Math.Floor(meters / ZoneMeters) + 1;
        }

        /// <summary>Bolgenin biyomu 0..4; dongude biyom katmani doner.</summary>
        public static int BiomeOfZone(int zone)
        {
            if (zone < 1) zone = 1;
            return (zone - 1) % BiomeCount;
        }

        /// <summary>Dongu sirasi: bolge 1-5 = 0, 6-10 = 1, ...</summary>
        public static int LoopOf(int zone)
        {
            if (zone < 1) zone = 1;
            return (zone - 1) / BiomeCount;
        }

        public static bool IsLoop(int zone)
        {
            return zone >= LoopStartZone;
        }

        /// <summary>Bolgede izinli en yuksek tier (bolge 1: tier &lt;= 1).</summary>
        public static int MaxTier(int zone)
        {
            return zone <= 1 ? FirstZoneMaxTier : ChunkMeta.MaxTier;
        }

        /// <summary>Engel turunun ilk gorundugu bolge (bolum 3 tablosu).</summary>
        public static int UnlockZone(ObstacleKind kind)
        {
            switch (kind)
            {
                case ObstacleKind.Block:
                case ObstacleKind.Low:
                case ObstacleKind.High:
                    return 1;
                case ObstacleKind.Gap:
                case ObstacleKind.SpringPad:
                    return 2;
                case ObstacleKind.Wagon:
                    return WagonMinZone;
                case ObstacleKind.Drop:
                    return DropMinZone;
                case ObstacleKind.Ramp:
                case ObstacleKind.MovingBlock:
                    return 3;
                case ObstacleKind.SwingBar:
                case ObstacleKind.Tunnel:
                    return 4;
                case ObstacleKind.BoostPad:
                    return 5;
                default:
                    throw new ArgumentOutOfRangeException("kind");
            }
        }

        /// <summary>
        /// Dongude tier 2 secim payi: taban pay + dongu x %10, en cok %55 (taban zaten ustundeyse dokunulmaz).
        /// </summary>
        public static double Tier2Share(double baseShare, int zone)
        {
            double target = baseShare + LoopOf(zone) * Tier2ShareStepPerLoop;
            double cap = Math.Max(baseShare, Tier2ShareMax);
            return target > cap ? cap : target;
        }

        public static int BonusMinZone(BonusKind kind)
        {
            switch (kind)
            {
                case BonusKind.CoinRain: return CoinRainMinZone;
                case BonusKind.RainbowBridge: return RainbowMinZone;
                case BonusKind.FeverGate: return FeverMinZone;
                default: throw new ArgumentOutOfRangeException("kind");
            }
        }

        /// <summary>Bonusun bolgedeki en kisa araligi (parca): taban - dongu x 1, en az 6 (taban daha kucukse taban).</summary>
        public static int BonusMinGapChunks(BonusKind kind, int zone)
        {
            int baseGap;
            switch (kind)
            {
                case BonusKind.CoinRain: baseGap = CoinRainMinGapChunks; break;
                case BonusKind.RainbowBridge: baseGap = RainbowMinGapChunks; break;
                case BonusKind.FeverGate: baseGap = FeverMinGapChunks; break;
                default: throw new ArgumentOutOfRangeException("kind");
            }
            int gap = baseGap - LoopOf(zone) * BonusGapLoopStep;
            int floor = Math.Min(baseGap, BonusMinGapFloor);
            return gap < floor ? floor : gap;
        }

        /// <summary>Bonus bu bolgede ve mesafede baslayabilir mi (ilk 300 m yok)?</summary>
        public static bool BonusAllowed(BonusKind kind, int zone, float meters)
        {
            if (kind == BonusKind.None) return false;
            return meters >= NoBonusBeforeMeters && zone >= BonusMinZone(kind);
        }

        /// <summary>
        /// Bonus (Coin Rain icin oncu + yagmur + arka parca dahil) bu mesafeden baslarsa bolge bitmeden biter mi?
        /// Bonus bolge kapisini asmaz; bolge basindaki ogretici parcalar bonusa denk gelmez.
        /// </summary>
        public static bool BonusFitsInZone(BonusKind kind, float meters, float speed)
        {
            float length;
            switch (kind)
            {
                case BonusKind.CoinRain: length = (CoinRainChunks(speed) + 2) * PassabilityTuning.DefaultChunkLength; break;
                case BonusKind.RainbowBridge: length = RainbowBridgeLength; break;
                case BonusKind.FeverGate: length = PassabilityTuning.DefaultChunkLength; break;
                default: return false;
            }
            float zoneEnd = ZoneAt(meters) * ZoneMeters;
            return meters + length <= zoneEnd + 1e-3f;
        }

        /// <summary>Coin Rain parca sayisi ceil(v x 4 / 19).</summary>
        public static int CoinRainChunks(float speed)
        {
            int n = (int)Math.Ceiling(speed * CoinRainSeconds / PassabilityTuning.DefaultChunkLength - 1e-6);
            return n < 1 ? 1 : n;
        }

        /// <summary>
        /// Drop araligi (parca): bolge 1'de 4, bolge 2+'da 3. Not: tasarimdaki "dongude -1 (en az 4)" tabandan buyuk
        /// oldugu icin uygulanmaz; dongude Drop araligi degismez; acik karar.
        /// </summary>
        public static int DropMinGap(int zone)
        {
            return zone <= 1 ? DropMinGapFirstZone : DropMinGapChunks;
        }

        /// <summary>Bonus parcasinin uzunlugu (m): Coin Rain n x 19 (n oncu parcadaki hizdan), Rainbow 38, Fever 19.</summary>
        public static float BonusLength(BonusKind kind, float speed)
        {
            switch (kind)
            {
                case BonusKind.CoinRain: return CoinRainChunks(speed) * PassabilityTuning.DefaultChunkLength;
                case BonusKind.RainbowBridge: return RainbowBridgeLength;
                case BonusKind.FeverGate: return PassabilityTuning.DefaultChunkLength;
                default: return 0f;
            }
        }

        /// <summary>
        /// Bu parcada Drop (tehlike) olabilir mi? chunksSinceDrop: son Drop'tan beri parca (hic yoksa buyuk); meters: parcanin
        /// kosu mesafesi (bolge 1'de ilk NoDropBeforeMeters metrede yok; zorlanan bolge 2+ kosusunda bu kural yok).
        /// </summary>
        public static bool DropAllowed(int zone, int chunkInZone, int chunksSinceDrop, float meters)
        {
            return zone >= DropMinZone && (zone > 1 || meters >= NoDropBeforeMeters) && chunkInZone >= DropZoneStartFreeChunks
                   && chunksSinceDrop >= DropMinGap(zone);
        }
    }

    /// <summary>Bir parcanin olay karari.</summary>
    public struct ChunkEvents
    {
        /// <summary>Bu parca bonus parcasi (engel yok).</summary>
        public BonusKind Bonus;

        /// <summary>Bu parca tier 0 olmali (Coin Rain onu/arkasi).</summary>
        public bool Calm;

        /// <summary>Bu parcada Gem var (coin izinin sonunda).</summary>
        public bool Gem;

        /// <summary>Bu parcada parasutlu hediye var (z 18 yuvasi).</summary>
        public bool Gift;
    }

    /// <summary>
    /// Tohumlu olay dagitici (bolum 3 bonus tablosu + bolum 7 hediye). Her parca icin sirayla Next cagrilir;
    /// her cagri ayni sayida rastgele sayi ceker (ayni tohum = ayni olaylar).
    /// "En cok N parcada bir": ayni turun iki baslangici arasinda, bonus parcalari haric en az N normal parca.
    /// Kurallar: ilk 300 m bonus yok; ayni anda tek bonus (iki bonus arasinda en az bir normal parca); bolge basindaki ilk 2 parcada bonus baslamaz;
    /// Coin Rain onunde ve arkasinda tier 0 (Calm) parca; Coin Rain bolge basina tam 1 (acima &gt;= 1, en cok 1), uzunlugu
    /// oncu parcadaki hizla sabit; bolge basina bonus metre butcesi BonusBudgetMeters (acima haric);
    /// bonus bolge kapisini asmaz (BonusFitsInZone); Rainbow Bridge bolge basina &lt;= 2; Fever Gate Fever surerken cikmaz; bonus parcasinda hediye yok.
    /// </summary>
    public sealed class ZoneEventSchedule
    {
        private const int Never = 1 << 20;

        private readonly Random _random;
        private int _zone = -1;
        private int _coinRainInZone;
        private int _rainbowInZone;
        private int _sinceCoinRain = Never;
        private int _sinceRainbow = Never;
        private int _sinceFever = Never;
        private int _sinceGem;
        private int _sinceGift;
        private bool _pendingRain;
        private int _pendingRainChunks;
        private float _bonusMetersInZone;
        private int _rainRemaining;
        private bool _trailCalm;
        private bool _lastWasBonus;

        public ZoneEventSchedule(int seed)
        {
            _random = new Random(unchecked(seed * 131 + 7919));
        }

        public ChunkEvents Next(int zone, int chunkInZone, float meters, float speed, bool feverActive)
        {
            double rBonus = _random.NextDouble();
            double rKind = _random.NextDouble();
            double rGem = _random.NextDouble();
            double rGift = _random.NextDouble();

            if (zone != _zone)
            {
                _zone = zone;
                _coinRainInZone = 0;
                _rainbowInZone = 0;
                _bonusMetersInZone = 0f;
            }
            ChunkEvents e = new ChunkEvents();
            if (_rainRemaining > 0)
            {
                e.Bonus = BonusKind.CoinRain;
                _rainRemaining--;
                if (_rainRemaining == 0) _trailCalm = true;
            }
            else if (_pendingRain)
            {
                _pendingRain = false;
                e.Bonus = BonusKind.CoinRain;
                // Uzunluk oncu parcadaki hizla sabitlendi (hiz esigi gecilse de kapi asilmaz, butce tutar).
                _rainRemaining = _pendingRainChunks - 1;
                if (_rainRemaining == 0) _trailCalm = true;
            }
            else if (_trailCalm)
            {
                _trailCalm = false;
                e.Calm = true;
            }

            if (e.Bonus == BonusKind.None && !e.Calm && !_lastWasBonus && chunkInZone >= ZoneRules.ZoneStartCalmChunks)
            {
                bool rainOpen = Eligible(BonusKind.CoinRain, zone, meters, speed, _sinceCoinRain) && _coinRainInZone < ZoneRules.CoinRainMaxPerZone;
                // Butce: acima icin Coin Rain'e yer ayrilir (bolgede henuz yagmur yoksa).
                float reserve = zone >= ZoneRules.CoinRainMinZone && _coinRainInZone < ZoneRules.CoinRainMinPerZone
                    ? ZoneRules.BonusLength(BonusKind.CoinRain, speed) : 0f;
                bool rain = rainOpen && FitsBudget(BonusKind.CoinRain, speed, 0f);
                bool rainbow = Eligible(BonusKind.RainbowBridge, zone, meters, speed, _sinceRainbow) && _rainbowInZone < ZoneRules.RainbowMaxPerZone
                               && FitsBudget(BonusKind.RainbowBridge, speed, reserve);
                bool fever = Eligible(BonusKind.FeverGate, zone, meters, speed, _sinceFever) && !feverActive
                             && FitsBudget(BonusKind.FeverGate, speed, reserve);
                // Acima butceyi de asar (bolge basina >= 1 Coin Rain oncelikli).
                bool pity = rainOpen && _coinRainInZone < ZoneRules.CoinRainMinPerZone && chunkInZone >= ZoneRules.CoinRainPityChunkInZone;

                BonusKind pick = BonusKind.None;
                if (pity)
                {
                    pick = BonusKind.CoinRain;
                }
                else if (rBonus < ZoneRules.EventChance)
                {
                    int count = (rain ? 1 : 0) + (rainbow ? 1 : 0) + (fever ? 1 : 0);
                    if (count > 0)
                    {
                        int k = (int)(rKind * count);
                        if (k >= count) k = count - 1;
                        if (rain && k-- == 0) pick = BonusKind.CoinRain;
                        else if (rainbow && k-- == 0) pick = BonusKind.RainbowBridge;
                        else if (fever) pick = BonusKind.FeverGate;
                    }
                }

                switch (pick)
                {
                    case BonusKind.CoinRain:
                        // Bu parca onculuk (tier 0), yagmur sonraki parcada baslar (oncu parca araliga sayilmaz).
                        _pendingRain = true;
                        _pendingRainChunks = ZoneRules.CoinRainChunks(speed);
                        _bonusMetersInZone += _pendingRainChunks * PassabilityTuning.DefaultChunkLength;
                        _coinRainInZone++;
                        _sinceCoinRain = -1;
                        e.Calm = true;
                        break;
                    case BonusKind.RainbowBridge:
                        _rainbowInZone++;
                        _bonusMetersInZone += ZoneRules.BonusLength(BonusKind.RainbowBridge, speed);
                        _sinceRainbow = 0;
                        e.Bonus = BonusKind.RainbowBridge;
                        break;
                    case BonusKind.FeverGate:
                        _sinceFever = 0;
                        _bonusMetersInZone += ZoneRules.BonusLength(BonusKind.FeverGate, speed);
                        e.Bonus = BonusKind.FeverGate;
                        break;
                }
            }

            _lastWasBonus = e.Bonus != BonusKind.None;
            if (!_lastWasBonus)
            {
                // Aralik = iki baslangic arasindaki normal (bonus olmayan) parca sayisi.
                _sinceCoinRain++;
                _sinceRainbow++;
                _sinceFever++;
            }

            if (zone >= ZoneRules.GemMinZone)
            {
                _sinceGem++;
                if (_sinceGem >= ZoneRules.GemPityChunks || rGem < ZoneRules.GemChancePerChunk)
                {
                    e.Gem = true;
                    _sinceGem = 0;
                }
            }

            if (zone >= ZoneRules.GiftMinZone && e.Bonus == BonusKind.None)
            {
                _sinceGift++;
                if (_sinceGift >= ZoneRules.GiftPityChunks || (_sinceGift >= ZoneRules.GiftMinGapChunks && rGift < ZoneRules.EventChance))
                {
                    e.Gift = true;
                    _sinceGift = 0;
                }
            }
            return e;
        }

        /// <summary>Bu bolgede su ana kadar baslatilan bonuslarin metresi (Coin Rain karar aninda tam uzunluguyla).</summary>
        public float BonusMetersInZone { get { return _bonusMetersInZone; } }

        private bool FitsBudget(BonusKind kind, float speed, float reserve)
        {
            return _bonusMetersInZone + ZoneRules.BonusLength(kind, speed) + reserve <= ZoneRules.BonusBudgetMeters + 1e-3f;
        }

        private static bool Eligible(BonusKind kind, int zone, float meters, float speed, int since)
        {
            return ZoneRules.BonusAllowed(kind, zone, meters) && since >= ZoneRules.BonusMinGapChunks(kind, zone)
                   && ZoneRules.BonusFitsInZone(kind, meters, speed);
        }
    }
}
