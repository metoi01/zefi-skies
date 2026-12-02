using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>Parca koordinatinda [Start, End] araligi (metre).</summary>
    public readonly struct ZRange
    {
        public readonly float Start;
        public readonly float End;

        public ZRange(float start, float end)
        {
            Start = start;
            End = end;
        }
    }

    /// <summary>
    /// Tum seritlerde engelsiz olmasi gereken pencere [ZStart, ZEnd] (parca koordinati, metre):
    /// firlatma (SpringPad, Ramp) sonrasi havada kalma ya da BoostPad coin koridoru.
    /// </summary>
    public readonly struct AirWindow
    {
        public readonly float ZStart;
        public readonly float ZEnd;

        public AirWindow(float zStart, float zEnd)
        {
            if (float.IsNaN(zStart) || float.IsNaN(zEnd) || zEnd < zStart)
                throw new ArgumentException("ZEnd, ZStart'tan kucuk olamaz.");
            ZStart = zStart;
            ZEnd = zEnd;
        }
    }

    /// <summary>
    /// Bir zemin parcasinin ustverisi (degismez). Z: 0 = parca basi, Length = parca sonu.
    /// Tier: 0 kolay, 1 orta, 2 zor.
    /// </summary>
    public sealed class ChunkMeta
    {
        public const int MinTier = 0;
        public const int MaxTier = 2;
        public const int AllLanesMask = (1 << PassabilityTuning.LaneCount) - 1;

        public const string EmptyId = "Empty";

        private static readonly AirWindow[] NoWindows = new AirWindow[0];
        private static readonly ChunkObstacle[] NoObstacles = new ChunkObstacle[0];
        private static readonly Deck[] NoDecks = new Deck[0];
        private static readonly IComparer<ChunkObstacle> ObstacleOrder = new ObstacleComparer();

        // Degismez parcada bir kez atanir. Yalniz PatternComposer'in ic (disari verilmeyen) karalama orneginde
        // Assign ile yeniden kullanilir (aday basina ayirma yok).
        private ChunkObstacle[] _obstacles;
        private ZRange[][] _freeRanges;
        private AirWindow[] _airWindows;
        private ChunkObstacle[][] _obstaclePool;
        private AirWindow[][] _windowPool;
        private Deck[] _decks;
        private Deck[][] _deckPool;

        public string Id { get; private set; }
        public float Length { get; private set; }
        public int Tier { get; private set; }
        public IReadOnlyList<ChunkObstacle> Obstacles { get { return _obstacles; } }

        /// <summary>Biyom 0..4 (ZoneRules.BiomeOfZone). El yapimi parcalarda 0.</summary>
        public int Biome { get; private set; }

        /// <summary>Bu parcanin cikabilecegi en erken bolge (1 tabanli).</summary>
        public int MinZone { get; private set; }

        /// <summary>Tum seritlerde engelsiz olmasi gereken pencereler (PatternComposer en yuksek kanit hizinda hesaplar).</summary>
        public IReadOnlyList<AirWindow> AirWindows { get { return _airWindows; } }

        /// <summary>
        /// Vagon guverteleri (Wagon engellerinden, engel sirasiyla turetilir; parca koordinati). Wagon yoksa bos.
        /// Rampalari boyuna sigmayan Wagon kurucuda ArgumentException atar (Deck kurucusu).
        /// GroundField.AddChunk ve PassabilityRules (katmanli izgara) bunu okur.
        /// </summary>
        public IReadOnlyList<Deck> Decks { get { return _decks; } }

        /// <summary>Parcayi kuran kalip(lar)in Id'si ("+" ile birlesik); el yapimi parcada Id ile ayni.</summary>
        public string PatternId { get; private set; }

        /// <summary>Coin yerlesim tarifi (CoinPath.Build); el yapimi parcada Trail.</summary>
        public CoinRecipe Coins { get; private set; }

        /// <summary>Parca basindaki ilk EdgeWindowMeters metrede hic engel olmayan seritler (bit maskesi, bit i = serit i).</summary>
        public int EntrySafeMask { get; private set; }

        /// <summary>Parca sonundaki son EdgeWindowMeters metrede hic engel olmayan seritler (bit maskesi).</summary>
        public int ExitSafeMask { get; private set; }

        public ChunkMeta(string id, float length, IEnumerable<ChunkObstacle> obstacles, int tier)
            : this(id, length, obstacles, tier, 0, 1, null, id)
        {
        }

        public ChunkMeta(string id, float length, IEnumerable<ChunkObstacle> obstacles, int tier,
            int biome, int minZone, IEnumerable<AirWindow> airWindows, string patternId, CoinRecipe coins = CoinRecipe.Trail)
        {
            Validate(id, length, tier, obstacles, biome, minZone);
            SetScalars(id, length, tier, biome, minZone, patternId, coins);
            _airWindows = ToArray(airWindows, NoWindows);
            _obstacles = ToArray(obstacles, NoObstacles);
            // Kararli siralama: ZStart, sonra ZEnd, sonra serit (ayni girdi -> ayni sira).
            Array.Sort(_obstacles, ObstacleOrder);
            _decks = BuildDecks(_obstacles, null);
            ComputeMasks();
        }

        /// <summary>Karalama ornegi (PatternComposer ici; disari verilmez).</summary>
        internal ChunkMeta()
        {
            _obstacles = NoObstacles;
            _airWindows = NoWindows;
            _decks = NoDecks;
            _obstaclePool = new ChunkObstacle[0][];
            _windowPool = new AirWindow[0][];
            _deckPool = new Deck[0][];
        }

        /// <summary>Kopya (karalama orneginden kalici, degismez parca).</summary>
        internal ChunkMeta(ChunkMeta source)
        {
            SetScalars(source.Id, source.Length, source.Tier, source.Biome, source.MinZone, source.PatternId, source.Coins);
            _obstacles = source._obstacles.Length == 0 ? NoObstacles : (ChunkObstacle[])source._obstacles.Clone();
            _airWindows = source._airWindows.Length == 0 ? NoWindows : (AirWindow[])source._airWindows.Clone();
            _decks = source._decks.Length == 0 ? NoDecks : (Deck[])source._decks.Clone();
            EntrySafeMask = source.EntrySafeMask;
            ExitSafeMask = source.ExitSafeMask;
        }

        /// <summary>Karalama ornegini yeniden doldurur; boy basina havuzlanmis diziler kullanir (ayirma yok).</summary>
        internal void Assign(string id, float length, List<ChunkObstacle> obstacles, int tier, int biome, int minZone,
            List<AirWindow> airWindows, string patternId, CoinRecipe coins)
        {
            Validate(id, length, tier, obstacles, biome, minZone);
            SetScalars(id, length, tier, biome, minZone, patternId, coins);
            _obstacles = Pooled(ref _obstaclePool, obstacles.Count, NoObstacles);
            obstacles.CopyTo(_obstacles);
            Array.Sort(_obstacles, ObstacleOrder);
            _airWindows = Pooled(ref _windowPool, airWindows.Count, NoWindows);
            airWindows.CopyTo(_airWindows);
            _decks = BuildDecks(_obstacles, this);
            _freeRanges = null;
            ComputeMasks();
        }

        // Wagon engellerinden guverteler. pooled != null: karalama orneginin boy havuzu (ayirma yok).
        private static Deck[] BuildDecks(ChunkObstacle[] obstacles, ChunkMeta pooled)
        {
            int count = 0;
            for (int i = 0; i < obstacles.Length; i++)
                if (obstacles[i].Kind == ObstacleKind.Wagon) count++;
            if (count == 0) return NoDecks;
            Deck[] decks = pooled != null ? Pooled(ref pooled._deckPool, count, NoDecks) : new Deck[count];
            int k = 0;
            for (int i = 0; i < obstacles.Length; i++)
                if (obstacles[i].Kind == ObstacleKind.Wagon) decks[k++] = Deck.FromWagon(obstacles[i]);
            return decks;
        }

        private static T[] Pooled<T>(ref T[][] pool, int count, T[] empty)
        {
            if (count == 0) return empty;
            if (pool.Length <= count) Array.Resize(ref pool, count + 1);
            return pool[count] ?? (pool[count] = new T[count]);
        }

        private static T[] ToArray<T>(IEnumerable<T> items, T[] empty)
        {
            if (items == null) return empty;
            ICollection<T> col = items as ICollection<T>;
            if (col != null)
            {
                if (col.Count == 0) return empty;
                T[] arr = new T[col.Count];
                col.CopyTo(arr, 0);
                return arr;
            }
            T[] list = new List<T>(items).ToArray();
            return list.Length == 0 ? empty : list;
        }

        private static void Validate(string id, float length, int tier, object obstacles, int biome, int minZone)
        {
            if (string.IsNullOrEmpty(id))
                throw new ArgumentException("Id bos olamaz.", "id");
            if (!(length > 0f))
                throw new ArgumentOutOfRangeException("length", "Uzunluk > 0 olmali.");
            if (tier < MinTier || tier > MaxTier)
                throw new ArgumentOutOfRangeException("tier", "Tier 0..2 olmali.");
            if (obstacles == null)
                throw new ArgumentNullException("obstacles");
            if (biome < 0)
                throw new ArgumentOutOfRangeException("biome", "Biyom >= 0 olmali.");
            if (minZone < 1)
                throw new ArgumentOutOfRangeException("minZone", "MinZone >= 1 olmali.");
        }

        private void SetScalars(string id, float length, int tier, int biome, int minZone, string patternId, CoinRecipe coins)
        {
            Id = id;
            Length = length;
            Tier = tier;
            Biome = biome;
            MinZone = minZone;
            PatternId = string.IsNullOrEmpty(patternId) ? id : patternId;
            Coins = coins;
        }

        private void ComputeMasks()
        {
            EntrySafeMask = ComputeSafeMask(0f, PassabilityTuning.EdgeWindowMeters);
            ExitSafeMask = ComputeSafeMask(Length - PassabilityTuning.EdgeWindowMeters, Length);
        }

        private sealed class ObstacleComparer : IComparer<ChunkObstacle>
        {
            public int Compare(ChunkObstacle a, ChunkObstacle b)
            {
                return CompareObstacles(a, b);
            }
        }

        /// <summary>Hic engeli olmayan parca: her zaman gecilebilir yedek.</summary>
        public static ChunkMeta CreateEmpty(float length)
        {
            return new ChunkMeta(EmptyId, length, new ChunkObstacle[0], 0);
        }

        public static bool HasLane(int mask, int lane)
        {
            return (mask & (1 << lane)) != 0;
        }

        /// <summary>
        /// Bu seritin TAMAMEN bos (hicbir tur engel yok, pay yok) oldugu z araliklari.
        /// Dar (sifir uzunluklu) bosluklar atilir.
        /// </summary>
        public IReadOnlyList<ZRange> GetFreeRanges(int lane)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane");
            if (_freeRanges == null)
            {
                // Tembel: gecilebilirlik hesabi kullanmaz; ilk sorguda bir kez kurulur.
                ZRange[][] ranges = new ZRange[PassabilityTuning.LaneCount][];
                for (int l = 0; l < PassabilityTuning.LaneCount; l++)
                    ranges[l] = BuildFreeRanges(l);
                _freeRanges = ranges;
            }
            return _freeRanges[lane];
        }

        /// <summary>[zStart, zEnd] araliginda bu seritte hicbir engel (her tur) yok mu?</summary>
        public bool IsLaneFree(int lane, float zStart, float zEnd)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane");
            for (int i = 0; i < _obstacles.Length; i++)
            {
                ChunkObstacle o = _obstacles[i];
                if (o.Lane == lane && o.ZStart < zEnd && o.ZEnd > zStart)
                    return false;
            }
            return true;
        }

        private static int CompareObstacles(ChunkObstacle a, ChunkObstacle b)
        {
            int c = a.ZStart.CompareTo(b.ZStart);
            if (c != 0) return c;
            c = a.ZEnd.CompareTo(b.ZEnd);
            if (c != 0) return c;
            c = a.Lane.CompareTo(b.Lane);
            if (c != 0) return c;
            return ((int)a.Kind).CompareTo((int)b.Kind);
        }

        private ZRange[] BuildFreeRanges(int lane)
        {
            List<ZRange> result = new List<ZRange>();
            float cursor = 0f;
            for (int i = 0; i < _obstacles.Length; i++)
            {
                ChunkObstacle o = _obstacles[i];
                if (o.Lane != lane) continue;
                if (o.ZStart > cursor)
                    result.Add(new ZRange(cursor, Math.Min(o.ZStart, Length)));
                if (o.ZEnd > cursor)
                    cursor = o.ZEnd;
            }
            if (cursor < Length)
                result.Add(new ZRange(cursor, Length));
            return result.ToArray();
        }

        // Pencerede (oyuncu payi dahil) herhangi bir engele degen seritler guvensizdir.
        private int ComputeSafeMask(float windowStart, float windowEnd)
        {
            int mask = 0;
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                bool hit = false;
                for (int i = 0; i < _obstacles.Length; i++)
                {
                    ChunkObstacle o = _obstacles[i];
                    // MovingBlock hedef seridi de kapatir (diger turlerde ToLane = Lane).
                    if (o.Lane != lane && o.ToLane != lane) continue;
                    if (o.ZStart - PassabilityTuning.ObstacleMarginMeters < windowEnd &&
                        o.ZEnd + PassabilityTuning.ObstacleMarginMeters > windowStart)
                    {
                        hit = true;
                        break;
                    }
                }
                if (!hit) mask |= 1 << lane;
            }
            return mask;
        }
    }
}
