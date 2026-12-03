using Bendrunner.Core.Chunks;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Coin izini izleyen bot (Fever dengesi olcumu): VarietyBot'u sarar. Engel ve ziplama/egilme kararlari VarietyBot'ta
    /// kalir; yalniz serit tercihi degisir: oyuncunun AnticipateSeconds ilerisinden baslayip LookMaxMeters'a dek uzanan
    /// pencerede (8-25 m hizlarinda) ilk etkin coin'in seridine gider (serit degisimi egrisindeki kaymali coin'de egrinin
    /// gittigi serit). Hedef serit guvenli degilse (onunde yakin serit kapatan engel, yanal girise kapali Gap/Tunnel ya da
    /// yandan vagon govdesi) cozucunun plan seridinde kalir. Insan payi: her coin kumesini MissChance olasilikla kacirir
    /// (planda kalir). Gizlenmis coin'leri (sira atlayan bot) gormez.
    /// </summary>
    public sealed class CoinFollowerBot
    {
        public const float AnticipateSeconds = 0.3f;   // serit degisimi suresi kadar once hedefe yonel
        public const float LookMaxMeters = 25f;
        public const float SafeAheadSeconds = 0.6f;    // hedef seritte bu kadar ilerisi engelden bos olmali
        public const float SafeAheadPadMeters = 2f;

        private readonly WorldStreamer _w;
        private readonly PlayerController _p;
        private readonly VarietyBot _bot;
        private readonly float _missChance;
        private readonly int _seed;

        public int Follows { get; private set; }
        public int Misses { get; private set; }
        public int Unsafe { get; private set; }
        public VarietyBot Inner { get { return _bot; } }

        public CoinFollowerBot(WorldStreamer world, PlayerController player, float missChance, int seed)
        {
            _w = world;
            _p = player;
            _missChance = missChance;
            _seed = seed;
            _bot = new VarietyBot(world, player);
            _bot.LaneChooser = Choose;
        }

        public void Reset() { _bot.Reset(); }

        public void Step() { _bot.Step(); }

        private int Choose(float pz, float v, int planLane)
        {
            float zMin = pz + Mathf.Max(2f, v * AnticipateSeconds), zMax = pz + LookMaxMeters;
            GameObject best = null;
            float bestZ = float.MaxValue;
            foreach (WorldStreamer.ActiveChunk c in _w.ActiveChunks)
            {
                for (int i = 0; i < c.Coins.Count; i++)
                {
                    GameObject coin = c.Coins[i];
                    if (coin == null || !coin.activeSelf) continue;
                    float z = coin.transform.position.z;
                    if (z < zMin || z > zMax || z >= bestZ) continue;
                    best = coin;
                    bestZ = z;
                }
            }
            if (best == null) return planLane;

            float lanePos = best.transform.position.x / WorldLayout.LaneSpacing + 1f;
            // Serit degisimi egrisindeki (kaymali) coin: egri o anki seritten uzaga akar; hedef egrinin ote yanindaki serit.
            int cur = _p.LaneTarget;
            int target = Mathf.Abs(lanePos - Mathf.Round(lanePos)) < 0.05f
                ? Mathf.RoundToInt(lanePos)
                : (lanePos > cur ? Mathf.CeilToInt(lanePos) : Mathf.FloorToInt(lanePos));
            target = Mathf.Clamp(target, 0, 2);

            // Insan payi: kume (2 m hucre) basina tohumlu kacirma.
            int cluster = Mathf.FloorToInt(bestZ / 6f);
            uint h = unchecked((uint)(cluster * 73856093) ^ (uint)(_seed * 19349663));
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            if ((h & 0xFFFF) < _missChance * 0x10000)
            {
                Misses++;
                return planLane;
            }

            int step = target == _p.LaneTarget ? target : _p.LaneTarget + (target > _p.LaneTarget ? 1 : -1);
            if (!Safe(step, pz, v))
            {
                Unsafe++;
                return Safe(_p.LaneTarget, pz, v) ? _p.LaneTarget : planLane;
            }
            Follows++;
            return target;
        }

        // Serit [pz - 1, pz + v SafeAhead + pad] guvenli mi? Bulundugu seritte yalniz serit kapatan engel; yeni seride
        // geciste her engel (son anda giren oyuncu ziplama/egilme zamanlamasini kaciriyor) ve vagon govdesi.
        private bool Safe(int lane, float pz, float v)
        {
            bool switching = lane != _p.LaneTarget;
            float z1 = pz + v * SafeAheadSeconds + SafeAheadPadMeters;
            foreach (WorldStreamer.ActiveChunk c in _w.ActiveChunks)
            {
                for (int i = 0; i < c.Obstacles.Count; i++)
                {
                    ObstacleInfo o = c.Obstacles[i].GetComponent<ObstacleInfo>();
                    bool here = o.Lane == lane || (o.Kind == ObstacleKind.MovingBlock && o.ToLane == lane);
                    if (!here || o.ZEnd < pz - 1f || o.ZStart > z1) continue;
                    if (switching) return false;
                    switch (o.Kind)
                    {
                        case ObstacleKind.Block:
                        case ObstacleKind.Drop:
                        case ObstacleKind.MovingBlock:
                            return false;
                        case ObstacleKind.Wagon:
                            if (o.ZStart < pz + 1f && switching) return false; // yandan govdeye girilmez
                            break;
                        case ObstacleKind.Gap:
                        case ObstacleKind.Tunnel:
                            if (switching) return false; // yanal giris yok
                            break;
                    }
                }
            }
            return true;
        }
    }
}
