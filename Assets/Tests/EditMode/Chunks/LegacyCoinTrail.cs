using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>Koreografiden once oyundaki coin izi (CoinPath'in eski hali), olcum ve mutasyon karsilastirmasi icin.</summary>
    public static class LegacyCoinTrail
    {
        private const float LowTop = 0.8f;
        private const float HighBottom = 1.2f;

        /// <summary>
        /// ESKI coin izi (yalniz olcum, karsilastirma diyagrami ve mutasyon testleri icin): izgara
        /// cozucusunun gecilebilir yolu boyunca her CoinPath.SpacingMeters'ta coin (seritte kalinan yerde; ziplamada kavis, egilmede
        /// CoinPath.DuckY). Engelin yanindaki bos seritte tam dolu duz cizgi uretir.
        /// </summary>
        public static List<CoinSpot> Build(ChunkMeta chunk, int entryLane, float speed, int seed)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            List<CoinSpot> coins = new List<CoinSpot>();
            if (chunk.Coins == CoinRecipe.None || !CoinPath.ShouldPlace(chunk.Tier, seed)) return coins;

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

            for (float z = CoinPath.SpacingMeters * 0.5f; z < chunk.Length; z += CoinPath.SpacingMeters)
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
                if (decks[i].Lane == lane && z >= decks[i].ZStart - CoinPath.DeckCoinLeadMeters && z <= decks[i].ZEnd)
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
                        y = CoinPath.JumpArcY(z, center, speed);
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
                if (PassabilityRules.IsDuckAction(o) && z + CoinPath.CoinRadius > o.ZStart && z - CoinPath.CoinRadius < o.ZEnd) duck = true;
            }
            if (duck) y = CoinPath.DuckY;
            y += GroundField.HeightAt(chunk.Decks, GroundField.LaneX(lane), z);

            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (!(o.Lane == lane || o.ToLane == lane) || z + CoinPath.CoinRadius <= o.ZStart || z - CoinPath.CoinRadius >= o.ZEnd) continue;
                if (o.Kind == ObstacleKind.Wagon)
                {
                    if (layer == 0) return false;
                    continue;
                }
                if (o.Kind == ObstacleKind.Block || o.Kind == ObstacleKind.Drop || o.Kind == ObstacleKind.MovingBlock) return false;
                bool lowish = o.Kind == ObstacleKind.Low || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.Low);
                if (lowish && y - CoinPath.CoinRadius < LowTop) return false;
                if (PassabilityRules.IsDuckAction(o) && y + CoinPath.CoinRadius > HighBottom) return false;
            }
            return true;
        }
    }
}
