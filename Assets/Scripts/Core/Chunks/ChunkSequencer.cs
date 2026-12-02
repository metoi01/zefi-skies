using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Tohumlu parca dizici. Ayni tohum + ayni cagri dizisi = ayni dizilim.
    /// Yalnizca PassabilityRules.IsPairPassable(prev, aday) olan adaylari secer; zorluk katmanina gore agirlikli.
    /// Uygun aday yoksa her zaman gecilebilir bos parcaya (EmptyChunk) duser; bu parca havuzdan bagimsizdir
    /// (entegrasyonda duz zemin prefab'ina eslenir, Id = ChunkMeta.EmptyId).
    /// Yogunluk dalgasi (ritim): zor (MaxTier) parcadan sonra ikinci bir zor parca secilmez (yalniz baska
    /// gecilebilir aday kalmazsa, bos yedekten once son care) ve kolay (tier 0) parcanin agirligi
    /// BreatherTier0Boost ile carpilir: zor parcayi bir "soluklanma" izler.
    /// Kalip modu (ChunkSequencer(PatternComposer)): parcalari PatternComposer uretir (degisken uzunluk 19/38/57,
    /// bolge Meters'tan); prev parametresi yok sayilir, kanit composer'in kendi gecmisiyle yapilir.
    /// </summary>
    public sealed class ChunkSequencer
    {
        private const double MinWeight = 0.05;

        /// <summary>Zor parcadan sonra tier 0 agirlik carpani.</summary>
        public const double BreatherTier0Boost = 3.0;

        private readonly Random _random;
        private readonly ChunkMeta[] _pool;
        private readonly bool _forbidImmediateRepeat;
        private readonly float _switchSeconds;
        private readonly bool _breatherWave;
        private readonly PatternComposer _composer;

        /// <summary>Hicbir aday uygun degilse donen, her zaman gecilebilir yedek parca.</summary>
        public ChunkMeta EmptyChunk { get; private set; }

        public IReadOnlyList<ChunkMeta> Pool { get { return _pool; } }

        /// <summary>Kalip modunda uretici; havuz modunda null.</summary>
        public PatternComposer Composer { get { return _composer; } }

        public ChunkSequencer(int seed, IEnumerable<ChunkMeta> pool)
            : this(seed, pool, true, PassabilityTuning.DefaultSwitchSeconds)
        {
        }

        /// <param name="forbidImmediateRepeat">true: art arda ayni Id yasak (yalnizca yedek EmptyChunk zorunlu kalirsa tekrar edebilir).</param>
        /// <param name="breatherWave">true: yogunluk dalgasi (zor parcadan sonra soluklanma). false: eski, dalgasiz secim (olcum icin).</param>
        public ChunkSequencer(int seed, IEnumerable<ChunkMeta> pool, bool forbidImmediateRepeat, float switchSeconds, bool breatherWave = true)
        {
            if (pool == null) throw new ArgumentNullException("pool");
            _pool = new List<ChunkMeta>(pool).ToArray();
            for (int i = 0; i < _pool.Length; i++)
            {
                if (_pool[i] == null) throw new ArgumentException("Havuzda null parca var.", "pool");
            }

            _random = new Random(seed);
            _forbidImmediateRepeat = forbidImmediateRepeat;
            _switchSeconds = switchSeconds;
            _breatherWave = breatherWave;
            EmptyChunk = ChunkMeta.CreateEmpty(PassabilityTuning.DefaultChunkLength);
        }

        /// <summary>Kalip modu: parcalari composer uretir (bkz. PatternComposer).</summary>
        public ChunkSequencer(PatternComposer composer)
        {
            if (composer == null) throw new ArgumentNullException("composer");
            _composer = composer;
            _pool = new ChunkMeta[0];
            _forbidImmediateRepeat = true;
            _switchSeconds = PassabilityTuning.DefaultSwitchSeconds;
            _breatherWave = true;
            EmptyChunk = composer.EmptyChunk;
        }

        /// <summary>
        /// prev'den sonra gelecek parcayi secer. prev null ise oyun basidir (onceki parca acik).
        /// Donen parca icin IsPairPassable(prev, sonuc, speed) her zaman true'dur.
        /// </summary>
        public ChunkMeta Next(ChunkMeta prev, float speed, float difficulty01)
        {
            if (_composer != null) return _composer.Next(speed, difficulty01);

            float difficulty = ClampDifficulty(difficulty01);

            List<ChunkMeta> candidates = new List<ChunkMeta>(_pool.Length);
            List<double> weights = new List<double>(_pool.Length);
            List<ChunkMeta> lastResort = null;
            bool afterHard = _breatherWave && prev != null && prev.Tier == ChunkMeta.MaxTier;
            double total = 0.0;
            for (int i = 0; i < _pool.Length; i++)
            {
                ChunkMeta c = _pool[i];
                if (_forbidImmediateRepeat && prev != null && c.Id == prev.Id) continue;
                if (afterHard && c.Tier == ChunkMeta.MaxTier)
                {
                    if (lastResort == null) lastResort = new List<ChunkMeta>();
                    lastResort.Add(c);
                    continue;
                }
                double w = TierWeight(c.Tier, difficulty);
                if (afterHard && c.Tier == ChunkMeta.MinTier) w *= BreatherTier0Boost;
                candidates.Add(c);
                weights.Add(w);
                total += w;
            }

            // Agirlikli, yerine koymadan secim: gecilemeyen aday elenir, siradaki denenir.
            while (candidates.Count > 0)
            {
                double pick = _random.NextDouble() * total;
                int index = candidates.Count - 1;
                double acc = 0.0;
                for (int i = 0; i < candidates.Count; i++)
                {
                    acc += weights[i];
                    if (pick < acc)
                    {
                        index = i;
                        break;
                    }
                }

                ChunkMeta chosen = candidates[index];
                if (PassabilityRules.IsPairPassable(prev, chosen, speed, _switchSeconds))
                    return chosen;

                total -= weights[index];
                candidates.RemoveAt(index);
                weights.RemoveAt(index);
            }

            // Son care: art arda zor parca (bos yedekten iyidir).
            if (lastResort != null)
            {
                for (int i = 0; i < lastResort.Count; i++)
                    if (PassabilityRules.IsPairPassable(prev, lastResort[i], speed, _switchSeconds))
                        return lastResort[i];
            }

            // Uygun aday yok: bos parca (engelsiz; prev gecilebilirse her zaman gecilebilir).
            return EmptyChunk;
        }

        /// <summary>
        /// Tier'in o zorlukta secilme agirligi: hedef tier = difficulty01 x 2; hedefe yakin tier daha agir.
        /// Hicbir tier tamamen dislanmaz (taban agirlik).
        /// </summary>
        public static double TierWeight(int tier, float difficulty01)
        {
            double target = ClampDifficulty(difficulty01) * (double)ChunkMeta.MaxTier;
            double w = 1.0 - Math.Abs(tier - target) / (double)(ChunkMeta.MaxTier);
            return w < MinWeight ? MinWeight : w;
        }

        private static float ClampDifficulty(float difficulty01)
        {
            if (float.IsNaN(difficulty01) || difficulty01 < 0f) return 0f;
            if (difficulty01 > 1f) return 1f;
            return difficulty01;
        }
    }
}
