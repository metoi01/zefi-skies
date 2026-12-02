using System;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Tohumlu guclendirici dagitici (saf C#). Giris parcasindan sonraki her parca icin sirayla Next cagrilir.
    /// Kurallar (testlerde olculur):
    ///  - Bir parcada en cok BIR guclendirici; iki guclendirici arasi en az MinGap parca (ayni anda tek).
    ///  - Ilk guclendirici en gec FirstBy'inci parcada (zorunlu).
    ///  - Acima sayaci: son Pity parcada hic cikmadiysa zorunlu.
    ///  - Aradaki parcalarda olasilik Chance: ortalama aralik ~4,8 parca (MeanGapEstimate).
    ///  - Tur agirliklari KindWeights (Magnet ve CoinsDoubled sik, Invincible orta, HighJump seyrek).
    ///  - Yuva z = SlotZ: parcanin cikis penceresi (tum engeller z [5, 14] icinde, coin'ler z &lt;= 17):
    ///    her seritte engelden ve coin'den uzak, alirken yan serit de guvenli.
    /// Her cagri ayni sayida rastgele sayi cekir: ayni tohum = ayni dagilim.
    /// </summary>
    public sealed class PowerUpSchedule
    {
        public const int FirstBy = 3;
        public const int MinGap = 3;
        public const int Pity = 7;
        public const double Chance = 0.3;

        /// <summary>Kurallardan cikan beklenen aralik: MinGap + sum_{k=1..Pity-MinGap} (1-Chance)^k.</summary>
        public static double MeanGapEstimate
        {
            get
            {
                double sum = MinGap;
                for (int k = 1; k <= Pity - MinGap; k++) sum += Math.Pow(1.0 - Chance, k);
                return sum;
            }
        }

        /// <summary>Parca koordinatinda yuva z'si (m).</summary>
        public const float SlotZ = 18f;

        /// <summary>PowerUpKind sirasiyla agirliklar: Invincible, CoinsDoubled, HighJump, Magnet.</summary>
        public static readonly double[] KindWeights = { 2.0, 3.0, 1.5, 3.0 };

        private readonly Random _random;
        private int _index;
        private int _since;
        private bool _any;

        /// <summary>Uretilen guclendirici sayisi.</summary>
        public int Count { get; private set; }

        public PowerUpSchedule(int seed)
        {
            _random = new Random(unchecked(seed * 31 + 977));
        }

        /// <summary>Siradaki parca icin karar. true: slot gecerli.</summary>
        public bool Next(out PowerUpSlot slot)
        {
            _index++;
            _since++;
            double roll = _random.NextDouble();
            double kindRoll = _random.NextDouble();
            int lane = _random.Next(0, PassabilityTuning.LaneCount);

            bool force = (!_any && _index >= FirstBy) || _since >= Pity;
            bool allowed = !_any || _since >= MinGap;
            if (!(force || (allowed && roll < Chance)))
            {
                slot = default(PowerUpSlot);
                return false;
            }

            _any = true;
            _since = 0;
            Count++;
            slot = new PowerUpSlot(PickKind(kindRoll), lane, SlotZ);
            return true;
        }

        public static PowerUpKind PickKind(double roll01)
        {
            double total = 0.0;
            for (int i = 0; i < KindWeights.Length; i++) total += KindWeights[i];
            double pick = roll01 * total, acc = 0.0;
            for (int i = 0; i < KindWeights.Length; i++)
            {
                acc += KindWeights[i];
                if (pick < acc) return (PowerUpKind)i;
            }
            return (PowerUpKind)(KindWeights.Length - 1);
        }
    }
}
