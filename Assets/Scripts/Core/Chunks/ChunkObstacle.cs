using System;

namespace Bendrunner.Core.Chunks
{
    /// <summary>ChunkObstacle.Flags bitleri.</summary>
    public static class ObstacleFlags
    {
        /// <summary>Bu engelin seridine (z araliginda) yanal giris ve cikis yok (Gap, Tunnel).</summary>
        public const byte NoEnter = 1;

        /// <summary>Oyuncuyu havaya firlatir (SpringPad, Ramp): hava penceresi tum seritlerde engelsiz.</summary>
        public const byte AirLaunch = 2;

        /// <summary>Onceden golgeyle duyurulur (Drop).</summary>
        public const byte Telegraphed = 4;

        /// <summary>Wagon: on rampa (ilk PassabilityTuning.DeckRampMeters metre); yerden guverteye tek giris.</summary>
        public const byte RampFront = 8;

        /// <summary>Wagon: arka rampa (son DeckRampMeters metre); yoksa uc rampasiz (dusus).</summary>
        public const byte RampBack = 16;

        /// <summary>Engel guverte ustunde (MVP'de gecilebilirlik bu bayrakli parcayi reddeder).</summary>
        public const byte OnDeck = 32;

        /// <summary>
        /// Yalniz Block: uzun barikat (WorldLayout.TallBlockHeight). Gecilebilirlik, coin ve carpisma kurallari Block ile
        /// ayni (Block zaten atlanamaz); fark gorsel boy ve carpisma kutusu: yuksek ziplamada bile "atlanabilir" gorunmez.
        /// </summary>
        public const byte Tall = 64;

        /// <summary>Uzun barikat mi (tur Block ve Tall bayragi)?</summary>
        public static bool IsTallBlock(ObstacleKind kind, byte flags)
        {
            return kind == ObstacleKind.Block && (flags & Tall) != 0;
        }
    }

    /// <summary>
    /// Bir zemin parcasindaki tek engel. Z, parcanin kendi koordinatidir:
    /// 0 = parca basi, Length = parca sonu (oyuncunun ilerledigi yon).
    /// Lane: 0 = sol (x=-4), 1 = orta (x=0), 2 = sag (x=+4).
    /// ToLane: MovingBlock'un kayacagi serit (diger turlerde = Lane). FinalKind: SwingBar'in kilit konumu
    /// (Low ya da High; diger turlerde = Kind). TriggerDistance: hareketli engelin oyuncu uzakligi esigi (m).
    /// </summary>
    public readonly struct ChunkObstacle
    {
        public readonly int Lane;
        public readonly float ZStart;
        public readonly float ZEnd;
        public readonly ObstacleKind Kind;
        public readonly int ToLane;
        public readonly ObstacleKind FinalKind;
        public readonly float TriggerDistance;
        public readonly byte Flags;

        public ChunkObstacle(int lane, float zStart, float zEnd, ObstacleKind kind)
            : this(lane, zStart, zEnd, kind, lane, kind, 0f, 0)
        {
        }

        public ChunkObstacle(int lane, float zStart, float zEnd, ObstacleKind kind,
            int toLane, ObstacleKind finalKind, float triggerDistance, byte flags)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane", "Serit 0..2 olmali.");
            if (toLane < 0 || toLane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("toLane", "Serit 0..2 olmali.");
            if (float.IsNaN(zStart) || float.IsNaN(zEnd) || zEnd < zStart)
                throw new ArgumentException("ZEnd, ZStart'tan kucuk olamaz.");
            if (float.IsNaN(triggerDistance) || triggerDistance < 0f)
                throw new ArgumentOutOfRangeException("triggerDistance", "TriggerDistance >= 0 olmali.");
            if ((flags & ObstacleFlags.Tall) != 0 && kind != ObstacleKind.Block)
                throw new ArgumentException("Tall bayragi yalniz Block'ta.", "flags");

            Lane = lane;
            ZStart = zStart;
            ZEnd = zEnd;
            Kind = kind;
            ToLane = toLane;
            FinalKind = finalKind;
            TriggerDistance = triggerDistance;
            Flags = flags;
        }

        public bool HasFlag(byte flag)
        {
            return (Flags & flag) != 0;
        }
    }
}
