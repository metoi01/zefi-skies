using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>Guclendirici turu (etiketler: InvinciblePowerUp, CoinPowerUp, JumpPowerUp, MagnetPowerUp).
    /// Serilestirilmis degerler: yeni tur SONA eklenir.</summary>
    public enum PowerUpKind
    {
        Invincible = 0,
        CoinsDoubled = 1,
        HighJump = 2,
        Magnet = 3
    }

    /// <summary>Tek coin yeri. Z parca koordinati (0 = parca basi), Y yoldan yukseklik (m).
    /// Shift: seritten yanal kayma, serit araligi biriminde (-0,5..0,5): x = serit x + Shift x LaneSpacing
    /// (serit degisimi egrisi uzerindeki coin; Lane en yakin serit).</summary>
    public readonly struct CoinSpot
    {
        public readonly int Lane;
        public readonly float Z;
        public readonly float Y;
        public readonly float Shift;

        public CoinSpot(int lane, float z, float y)
            : this(lane, z, y, 0f)
        {
        }

        public CoinSpot(int lane, float z, float y, float shift)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane", "Serit 0..2 olmali.");
            Lane = lane;
            Z = z;
            Y = y;
            Shift = shift;
        }

        /// <summary>Yol merkezine gore x (m).</summary>
        public float X { get { return (Lane - 1 + Shift) * PassabilityTuning.LaneSpacing; } }
    }

    /// <summary>Guclendirici yuvasi (parca koordinati).</summary>
    public readonly struct PowerUpSlot
    {
        public readonly PowerUpKind Kind;
        public readonly int Lane;
        public readonly float Z;

        public PowerUpSlot(PowerUpKind kind, int lane, float z)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane", "Serit 0..2 olmali.");
            Kind = kind;
            Lane = lane;
            Z = z;
        }
    }

    /// <summary>
    /// Bir parcanin oynanir dekoru: coin dizileri ve guclendirici yuvalari (degismez). Saf veri.
    /// </summary>
    public sealed class ChunkDecor
    {
        /// <summary>Coin'in varsayilan yuksekligi (oyuncu govdesi ortasi).</summary>
        public const float CoinY = 1f;

        /// <summary>Guclendiricinin yuksekligi.</summary>
        public const float PowerUpY = 1.1f;

        public static readonly ChunkDecor None = new ChunkDecor(new CoinSpot[0], new PowerUpSlot[0]);

        private readonly CoinSpot[] _coins;
        private readonly PowerUpSlot[] _powerUps;

        public IReadOnlyList<CoinSpot> Coins { get { return _coins; } }
        public IReadOnlyList<PowerUpSlot> PowerUps { get { return _powerUps; } }

        public ChunkDecor(IEnumerable<CoinSpot> coins, IEnumerable<PowerUpSlot> powerUps)
        {
            if (coins == null) throw new ArgumentNullException("coins");
            if (powerUps == null) throw new ArgumentNullException("powerUps");
            _coins = new List<CoinSpot>(coins).ToArray();
            _powerUps = new List<PowerUpSlot>(powerUps).ToArray();
        }

        /// <summary>z0'dan z1'e (dahil) spacing aralikla duz coin dizisi.</summary>
        public static IEnumerable<CoinSpot> Line(int lane, float z0, float z1, float spacing, float y)
        {
            if (!(spacing > 0f)) throw new ArgumentOutOfRangeException("spacing");
            for (float z = z0; z <= z1 + 1e-4f; z += spacing)
                yield return new CoinSpot(lane, z, y);
        }

        /// <summary>
        /// Alcak engelin ustunden ziplama yayi: zCenter'da tepe (peakY), iki uca dogru CoinY'ye iner (parabol).
        /// </summary>
        public static IEnumerable<CoinSpot> Arc(int lane, float zCenter, float halfLength, int count, float peakY)
        {
            if (count < 2) throw new ArgumentOutOfRangeException("count");
            for (int i = 0; i < count; i++)
            {
                float t = -1f + 2f * i / (count - 1);
                float y = CoinY + (peakY - CoinY) * (1f - t * t);
                yield return new CoinSpot(lane, zCenter + t * halfLength, y);
            }
        }
    }
}
