using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Yeni (seker seridi) parca katalogu: ustveri + dekor. Saf veri. ExistingChunkData'nin yerine gecer.
    /// Yerlesim kurallari (testlerde olculur):
    ///  - Tum engeller z [EdgeWindow + pay, Length - EdgeWindow - pay] = [5, 14] icinde: giris ve cikis
    ///    pencereleri her seritte guvenli, bu yuzden her parca cifti, parcalarin tek tek gecilebilirligine iner.
    ///  - Low/High yalniz z [6.5, 12.5] icinde: komsu parcalar arasinda Low-High boslugu &gt;= 13 m
    ///    (24 m/sn x ActionGapSeconds 0.5 = 12 m'den buyuk; PassabilityRules parca sinirini gormez).
    ///  - Ayni parcada ayni seritte Low ve High yok; hicbir parcada High cogunluk degil.
    ///  - Guclendiriciler sabit yuvada DEGIL: PowerUpSchedule parca cikis penceresine (z 18) dagitir.
    /// </summary>
    public static class ChunkLibrary
    {
        /// <summary>Tek sabit parca uzunlugu (ChunkSequencer.EmptyChunk ile ayni: 19 m).</summary>
        public const float ChunkLength = PassabilityTuning.DefaultChunkLength;

        /// <summary>Engel z derinlikleri (collider ile birebir).</summary>
        public const float BlockDepth = 1.6f;
        public const float LowDepth = 0.7f;
        public const float HighDepth = 0.6f;

        public const string EntryId = "Entry";

        private const float Coin = ChunkDecor.CoinY;
        private const float Step = 2f;

        private static readonly Dictionary<string, ChunkDecor> DecorById = new Dictionary<string, ChunkDecor>();

        /// <summary>Kosu basindaki engelsiz giris parcasi. Havuza GIRMEZ.</summary>
        public static readonly ChunkMeta Entry;

        /// <summary>Sequencer havuzu (tier 0, 1, 2).</summary>
        public static readonly ChunkMeta[] All;

        static ChunkLibrary()
        {
            Entry = Define(EntryId, 0, new ChunkObstacle[0],
                Coins(ChunkDecor.Line(1, 8f, 17f, Step, Coin)));

            All = new ChunkMeta[]
            {
                // ---- Tier 0: kolay ----
                Define("T0_CenterCube", 0,
                    new[] { B(1, 8f) },
                    Coins(ChunkDecor.Line(0, 5f, 14f, Step, Coin), ChunkDecor.Line(2, 5f, 14f, Step, Coin))),

                Define("T0_SideCubes", 0,
                    new[] { B(0, 7f), B(2, 11f) },
                    Coins(ChunkDecor.Line(1, 3.5f, 15.5f, Step, Coin))),

                Define("T0_Hop", 0,
                    new[] { L(1, 9f) },
                    Coins(ChunkDecor.Arc(1, 9.35f, 3.6f, 7, 2.1f), ChunkDecor.Line(0, 6f, 13.5f, Step, Coin))),

                Define("T0_DuckAndDodge", 0,
                    new[] { B(0, 7f), H(2, 9f) },
                    Coins(ChunkDecor.Line(2, 7.4f, 10.4f, Step, 0.55f), ChunkDecor.Line(1, 5f, 12.5f, Step, Coin))),

                Define("T0_TwinHops", 0,
                    new[] { L(0, 8f), L(2, 8f) },
                    Coins(ChunkDecor.Line(1, 4f, 15f, Step, Coin))),

                // ---- Tier 1: orta ----
                Define("T1_Stagger", 1,
                    new[] { B(0, 6f), B(1, 11.5f) },
                    Coins(ChunkDecor.Line(2, 4f, 15f, Step, Coin))),

                Define("T1_StaggerHop", 1,
                    new[] { B(2, 6f), L(0, 9f), B(1, 11.5f) },
                    Coins(ChunkDecor.Arc(0, 9.35f, 3.6f, 7, 2.1f))),

                Define("T1_HopWall", 1,
                    new[] { L(0, 7f), L(1, 7f), B(2, 10f) },
                    Coins(ChunkDecor.Arc(1, 7.35f, 3.6f, 7, 2.1f))),

                Define("T1_Mixed", 1,
                    new[] { B(0, 6f), H(1, 8f), L(2, 11f) },
                    Coins(ChunkDecor.Line(1, 6.8f, 9.8f, Step, 0.55f), ChunkDecor.Arc(2, 11.35f, 3.3f, 5, 2.1f))),

                Define("T1_CenterCubeHops", 1,
                    new[] { B(1, 5.5f), L(0, 10f), L(2, 10f) },
                    Coins(ChunkDecor.Arc(0, 10.35f, 3.3f, 5, 2.1f), ChunkDecor.Arc(2, 10.35f, 3.3f, 5, 2.1f))),

                Define("T1_Gate", 1,
                    new[] { H(1, 7f), B(0, 11.5f), B(2, 11.5f) },
                    Coins(ChunkDecor.Line(1, 9f, 15.5f, Step, Coin))),

                // ---- Tier 2: zor ----
                Define("T2_WallHop", 2,
                    new[] { B(0, 8.5f), B(1, 8.5f), L(2, 10f), B(0, 12.4f) },
                    Coins(ChunkDecor.Line(2, 2f, 6.5f, Step, Coin), ChunkDecor.Arc(2, 10.35f, 3f, 5, 2.1f))),

                Define("T2_ActionRow", 2,
                    new[] { L(0, 7f), H(1, 7f), B(2, 7f), B(0, 12.4f) },
                    Coins(ChunkDecor.Line(1, 6.3f, 8.3f, 1f, 0.55f), ChunkDecor.Line(1, 10f, 15.5f, Step, Coin))),

                Define("T2_Slalom", 2,
                    new[] { B(1, 5.5f), L(0, 8f), L(2, 8f), H(1, 11.9f), B(0, 12.4f) },
                    Coins(ChunkDecor.Arc(2, 8.35f, 3f, 5, 2.1f), ChunkDecor.Line(1, 11.6f, 13f, 0.7f, 0.55f), ChunkDecor.Line(1, 14f, 17f, Step, Coin))),

                Define("T2_Zigzag", 2,
                    new[] { B(2, 5.5f), L(1, 7f), B(0, 9.2f), L(2, 11.5f), B(1, 12.4f) },
                    Coins(ChunkDecor.Arc(1, 7.35f, 3f, 5, 2.1f), ChunkDecor.Line(0, 12f, 16f, 1f, Coin))),

                Define("T2_Crossfire", 2,
                    new[] { H(0, 7f), B(1, 7f), L(2, 7f), L(1, 11.5f), B(2, 12.4f) },
                    Coins(ChunkDecor.Line(0, 6.3f, 8.3f, 1f, 0.55f), ChunkDecor.Line(0, 10f, 16f, Step, Coin))),
            };
        }

        /// <summary>Parcanin dekoru; bilinmeyen Id (ornegin sequencer'in bos yedegi) icin orta seritte coin dizisi.</summary>
        public static ChunkDecor GetDecor(string id)
        {
            ChunkDecor decor;
            if (id != null && DecorById.TryGetValue(id, out decor))
                return decor;
            return DecorById[EntryId];
        }

        private static ChunkObstacle B(int lane, float z) { return new ChunkObstacle(lane, z, z + BlockDepth, ObstacleKind.Block); }
        private static ChunkObstacle L(int lane, float z) { return new ChunkObstacle(lane, z, z + LowDepth, ObstacleKind.Low); }
        private static ChunkObstacle H(int lane, float z) { return new ChunkObstacle(lane, z, z + HighDepth, ObstacleKind.High); }

        private static IEnumerable<CoinSpot> Coins(params IEnumerable<CoinSpot>[] groups)
        {
            List<CoinSpot> all = new List<CoinSpot>();
            for (int i = 0; i < groups.Length; i++)
                all.AddRange(groups[i]);
            return all;
        }

        private static ChunkMeta Define(string id, int tier, ChunkObstacle[] obstacles, IEnumerable<CoinSpot> coins, params PowerUpSlot[] powerUps)
        {
            if (DecorById.ContainsKey(id))
                throw new InvalidOperationException("Yinelenen parca Id: " + id);
            ChunkMeta meta = new ChunkMeta(id, ChunkLength, obstacles, tier);
            DecorById.Add(id, new ChunkDecor(coins, powerUps));
            return meta;
        }
    }
}
