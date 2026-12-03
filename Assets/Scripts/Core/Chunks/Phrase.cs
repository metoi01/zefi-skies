using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>Kalibin coin yerlesim tarifi (saf veri; yerlesimi dunya katmani yapar).</summary>
    public enum CoinRecipe
    {
        /// <summary>Gecilebilir yol boyunca duz coin izi.</summary>
        Trail = 0,

        /// <summary>Ziplama/firlatma kavisi (y = v0 t - g t^2 / 2).</summary>
        Arc = 1,

        /// <summary>Coin yok.</summary>
        None = 2,

        /// <summary>Vagon: yalniz guverte seridinde, rampanin DeckCoinLeadMeters onunden guverte sonuna dek yol boyunca
        /// (rampa onunde "cagiran" coinler, rampada egim boyunca, guvertede duz cizgi). Guverte yoksa Trail gibi.</summary>
        Deck = 3
    }

    /// <summary>
    /// Kalip ogesi. Z kalip basina gore (standart kalip) ya da parca basina gore (set-piece), metre.
    /// Depth = ZEnd - ZStart. ToLane (MovingBlock), FinalKind (SwingBar), Flags ChunkObstacle ile ayni anlamda;
    /// TriggerDistance'i PatternComposer kanit hizindan hesaplar.
    /// </summary>
    public readonly struct PhraseItem
    {
        public readonly int Lane;
        public readonly float Z;
        public readonly float Depth;
        public readonly ObstacleKind Kind;
        public readonly int ToLane;
        public readonly ObstacleKind FinalKind;
        public readonly byte Flags;

        public PhraseItem(int lane, float z, float depth, ObstacleKind kind, int toLane, ObstacleKind finalKind, byte flags)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane", "Serit 0..2 olmali.");
            if (toLane < 0 || toLane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("toLane", "Serit 0..2 olmali.");
            if (!(depth >= 0f))
                throw new ArgumentOutOfRangeException("depth", "Derinlik >= 0 olmali.");
            Lane = lane;
            Z = z;
            Depth = depth;
            Kind = kind;
            ToLane = toLane;
            FinalKind = finalKind;
            Flags = flags;
        }

        public float ZEnd { get { return Z + Depth; } }

        /// <summary>Serit ve hedef seridi d kadar kaydirir; sinir disina cikarsa false.</summary>
        public bool TryShift(int d, out PhraseItem shifted)
        {
            int lane = Lane + d, to = ToLane + d;
            shifted = default(PhraseItem);
            if (Kind == ObstacleKind.Ramp) { shifted = this; return true; } // tam genislik: serit anlamsiz
            if (lane < 0 || lane >= PassabilityTuning.LaneCount || to < 0 || to >= PassabilityTuning.LaneCount) return false;
            shifted = new PhraseItem(lane, Z, Depth, Kind, to, FinalKind, Flags);
            return true;
        }

        /// <summary>Ayna: Lane' = 2 - Lane (ToLane de).</summary>
        public PhraseItem Mirror()
        {
            if (Kind == ObstacleKind.Ramp) return this;
            int max = PassabilityTuning.LaneCount - 1;
            return new PhraseItem(max - Lane, Z, Depth, Kind, max - ToLane, FinalKind, Flags);
        }
    }

    /// <summary>
    /// Kalip (Phrase): kucuk engel cumlesi {Id, Tier, MinZone, BiomeMask, Length, Items, CoinRecipe}.
    /// Standart kalip (SetPiece false) 19 m parcanin [5, 14] penceresine yerlestirilir, Z kalip basina goredir;
    /// set-piece (SetPiece true) parcanin tamamidir (Z parca basina gore), parca uzunlugu 38 ya da 57 m.
    /// BaseId: turetilmis varyantlarin (ayna, kaydirma) ortak Id'si (pay ve "art arda ayni kalip" olcumu).
    /// </summary>
    public sealed class Phrase
    {
        /// <summary>Kaliptan kurulan parcanin Id oneki.</summary>
        public const string ChunkIdPrefix = "Pat:";

        private readonly PhraseItem[] _items;

        public string Id { get; private set; }

        /// <summary>Tek kaliptan kurulan parcanin Id'si (ChunkIdPrefix + Id; bir kez kurulur).</summary>
        public string ChunkId { get; private set; }
        public string BaseId { get; private set; }
        public int Tier { get; private set; }
        public int MinZone { get; private set; }

        /// <summary>Bit b = biyom b (0..4) havuzunda. Ortak kalip: tum bitler.</summary>
        public int BiomeMask { get; private set; }

        /// <summary>Kalip uzunlugu: en buyuk ZEnd - en kucuk Z (m).</summary>
        public float Length { get; private set; }

        public IReadOnlyList<PhraseItem> Items { get { return _items; } }
        public CoinRecipe Coins { get; private set; }
        public bool SetPiece { get; private set; }

        /// <summary>Bolge basinda yeni mekanigin ogretici kalibi (genel havuza girmez).</summary>
        public bool Tutorial { get; private set; }

        /// <summary>
        /// Ziplama ritmi set-piece'i: oge Z'leri metre degil SANIYE (ilk satirdan); PatternComposer satiri
        /// RhythmStartMeters + Z x (vMax + RhythmSpeedPad) metreye koyar (vMax = en yuksek kanit hizi). Boylece ardisik
        /// ziplamalar her hizda ziplama menzilinde (v (T_air + JumpChainPad)) kalir.
        /// </summary>
        public bool JumpRhythm { get; private set; }

        public Phrase(string id, string baseId, int tier, int minZone, int biomeMask, bool setPiece, bool tutorial,
            CoinRecipe coins, IEnumerable<PhraseItem> items, bool jumpRhythm = false)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Id bos olamaz.", "id");
            if (tier < ChunkMeta.MinTier || tier > ChunkMeta.MaxTier) throw new ArgumentOutOfRangeException("tier");
            if (minZone < 1) throw new ArgumentOutOfRangeException("minZone");
            if (items == null) throw new ArgumentNullException("items");

            _items = new List<PhraseItem>(items).ToArray();
            if (_items.Length == 0) throw new ArgumentException("Kalipta en az bir oge olmali.", "items");

            Id = id;
            ChunkId = ChunkIdPrefix + id;
            BaseId = string.IsNullOrEmpty(baseId) ? id : baseId;
            Tier = tier;
            MinZone = minZone;
            BiomeMask = biomeMask;
            SetPiece = setPiece;
            Tutorial = tutorial;
            Coins = coins;
            JumpRhythm = jumpRhythm;

            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i].Z < min) min = _items[i].Z;
                if (_items[i].ZEnd > max) max = _items[i].ZEnd;
            }
            Length = max - min;
        }

        public bool InBiome(int biome)
        {
            return (BiomeMask & (1 << biome)) != 0;
        }

        /// <summary>Ayna varyanti (Id + "~m").</summary>
        public Phrase Mirrored()
        {
            PhraseItem[] items = new PhraseItem[_items.Length];
            for (int i = 0; i < items.Length; i++) items[i] = _items[i].Mirror();
            return new Phrase(Id + "~m", BaseId, Tier, MinZone, BiomeMask, SetPiece, Tutorial, Coins, items, JumpRhythm);
        }

        /// <summary>Serit kaydirma varyanti (Id + "~sR" saga / "~sL" sola); bir oge sinir disina cikarsa null.</summary>
        public Phrase Shifted(int d)
        {
            PhraseItem[] items = new PhraseItem[_items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                if (!_items[i].TryShift(d, out items[i])) return null;
            }
            return new Phrase(Id + (d > 0 ? "~sR" : "~sL"), BaseId, Tier, MinZone, BiomeMask, SetPiece, Tutorial, Coins, items, JumpRhythm);
        }

        /// <summary>Ogelerin serit/z/tur imzasi (yinelenen varyantlari elemek icin).</summary>
        public string Signature()
        {
            List<string> parts = new List<string>(_items.Length);
            for (int i = 0; i < _items.Length; i++)
            {
                PhraseItem it = _items[i];
                parts.Add(it.Lane + ">" + it.ToLane + "@" + it.Z.ToString("R") + ":" + it.Depth.ToString("R") + ":" + (int)it.Kind + ":" + (int)it.FinalKind + ":" + it.Flags);
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join("|", parts.ToArray());
        }
    }
}
