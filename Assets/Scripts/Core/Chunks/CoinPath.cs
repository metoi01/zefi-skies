using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Coin izi (bolum 4 "coin = guvenli yol ipucu"; saf C#, determinist). Izgara cozucusunun buldugu gecilebilir yol
    /// (PassabilityRules.TryFindPath) boyunca SpacingMeters arayla coin:
    ///  - yolun seritte kaldigi yerde o seritte; serit degisimi sirasinda coin yok;
    ///  - ziplama eylemi (Low, Gap, SwingBar-Low) ustunde ve firlatma (SpringPad, Ramp) sonrasinda havada kavis:
    ///    y = CoinY + v0 t - g t^2 / 2 (ziplamada tepe engel ortasinda; firlatmada t = (z - zEnd) / v);
    ///  - egilme eylemi (High, Tunnel, SwingBar-High) altinda DuckY;
    ///  - hicbir coin engel hacmine girmez (Block/Drop/MovingBlock z araliginda yok; Low ustunde y - r &gt;= 0,8;
    ///    High altinda y + r &lt;= 1,2); girecek coin atlanir.
    ///  - Vagon: coin y = GroundField yuksekligi (ChunkMeta.Decks, serit merkezinde) + yukaridaki y; yol guvertedeyse
    ///    (PathStep.Layer 1) rampada egim boyunca, guvertede DeckTopY + CoinY; yer katmanindaki coin vagon govdesine girmez.
    ///    CoinRecipe.Deck: yol guverte seridinden aranir, coin yalniz [ZStart - DeckCoinLeadMeters, ZEnd] araliginda.
    /// Tier 0 ve 1'de her zaman, tier 2'de tohuma gore %50; CoinRecipe.None ise coin yok.
    /// </summary>
    public static class CoinPath
    {
        /// <summary>Coin araligi (m), ChunkLibrary dizileriyle ayni.</summary>
        public const float SpacingMeters = 2f;

        /// <summary>Coin yaricapi (m) = CoinFactory.Radius.</summary>
        public const float CoinRadius = 0.45f;

        /// <summary>Egilme engeli altindaki coin yuksekligi (ChunkLibrary egilme dizileri).</summary>
        public const float DuckY = 0.55f;

        /// <summary>CoinRecipe.Deck: rampanin bu kadar onunden baslayan "cagiran" coinler (m).</summary>
        public const float DeckCoinLeadMeters = 6f;

        /// <summary>Tier 2 parcada coin izi olasiligi.</summary>
        public const double Tier2Chance = 0.5;

        // Engel olculeri (WorldLayout ile ayni; Core World'e baglanmaz).
        private const float LowTop = 0.8f;
        private const float HighBottom = 1.2f;

        /// <summary>Bu parcaya coin izi konur mu? Tier 0/1 her zaman, tier 2 tohuma gore %50 (determinist).</summary>
        public static bool ShouldPlace(int tier, int seed)
        {
            if (tier < ChunkMeta.MaxTier) return true;
            uint h = unchecked((uint)seed * 2654435761u);
            h ^= h >> 15;
            return (h & 0xFFFF) < Tier2Chance * 0x10000;
        }

        /// <summary>
        /// entryLane: oyuncunun parca basindaki seridi (yol bulunamazsa diger seritler denenir).
        /// Donen liste z'ye gore artan; yol yoksa ya da coin konmayacaksa bos.
        /// </summary>
        public static List<CoinSpot> Build(ChunkMeta chunk, int entryLane, float speed, int seed)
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
                if (!LaneAt(path, z, out lane, out layer)) continue;
                if (deckRecipe && !NearDeck(chunk, lane, z)) continue;
                float y;
                if (CoinHeight(chunk, lane, layer, z, speed, out y))
                    coins.Add(new CoinSpot(lane, z, y));
            }
            return coins;
        }

        /// <summary>Ziplama kavisi yuksekligi: tepe engel ortasinda (zCenter), y = CoinY + v0 t - g t^2/2.</summary>
        public static float JumpArcY(float z, float zCenter, float speed)
        {
            float v0 = PassabilityTuning.JumpV0;
            float tTakeoff = (z - zCenter) / speed + v0 / PassabilityTuning.Gravity;
            return ChunkDecor.CoinY + v0 * tTakeoff - 0.5f * PassabilityTuning.Gravity * tTakeoff * tTakeoff;
        }

        private static bool LaneAt(List<PassabilityRules.PathStep> path, float z, out int lane, out int layer)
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

        private static bool NearDeck(ChunkMeta chunk, int lane, float z)
        {
            IReadOnlyList<Deck> decks = chunk.Decks;
            for (int i = 0; i < decks.Count; i++)
            {
                if (decks[i].Lane == lane && z >= decks[i].ZStart - DeckCoinLeadMeters && z <= decks[i].ZEnd)
                    return true;
            }
            return false;
        }

        private static bool CoinHeight(ChunkMeta chunk, int lane, int layer, float z, float speed, out float y)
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
                if (PassabilityRules.IsDuckAction(o) && Overlaps(o, z)) duck = true;
            }
            if (duck) y = DuckY;
            y += GroundField.HeightAt(chunk.Decks, GroundField.LaneX(lane), z);

            // Engel hacmine giren coin atlanir.
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (!(o.Lane == lane || o.ToLane == lane) || !Overlaps(o, z)) continue;
                if (o.Kind == ObstacleKind.Wagon)
                {
                    if (layer == 0) return false; // yerdeki coin vagon govdesine girmez
                    continue;
                }
                if (o.Kind == ObstacleKind.Block || o.Kind == ObstacleKind.Drop || o.Kind == ObstacleKind.MovingBlock) return false;
                bool lowish = o.Kind == ObstacleKind.Low || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.Low);
                if (lowish && y - CoinRadius < LowTop) return false;
                if (PassabilityRules.IsDuckAction(o) && y + CoinRadius > HighBottom) return false;
            }
            return true;
        }

        private static bool Overlaps(ChunkObstacle o, float z)
        {
            return z + CoinRadius > o.ZStart && z - CoinRadius < o.ZEnd;
        }
    }
}
