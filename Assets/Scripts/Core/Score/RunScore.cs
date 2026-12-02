using System;

namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Bir kosunun mesafe ve skoru. Saf C#; zaman disaridan (dt) verilir.
    ///
    /// FORMUL:
    ///   toplamCarpan = min(nearMissCarpani x FeverMultiplierFor(seviye), TotalMultiplierCap)   [seviye 0..3 -> 1/2/3/4]
    ///   Skor = SUM( mesafePuani x toplamCarpan )                      [her Tick'te: metre x puan/metre]
    ///        + SUM( coinPuani x toplamCarpan x (ciftCoin ? 2 : 1) )   [her AddCoin'de]
    ///   nearMissCarpani = min(1 + nearMissSayisi x adim, ust sinir); OnHit'te 1'e doner.
    /// Fever bilgisi FlowMeter'dan okunur; carpan her olay / Tick anindaki degerle uygulanir.
    /// </summary>
    public sealed class RunScore
    {
        private readonly FlowMeter _flow;
        private int _nearMissMultiplier = ScoreTuning.BaseMultiplier;
        private bool _coinsDoubled;

        public RunScore(FlowMeter flow)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        /// <summary>Toplam puan.</summary>
        public double Score { get; private set; }

        /// <summary>Metre cinsinden mesafe.</summary>
        public double Distance { get; private set; }

        /// <summary>Bu kosuda toplanan coin sayisi (kayda gider).</summary>
        public int Coins { get; private set; }

        /// <summary>Yalniz near-miss carpani (1..MultiplierMax).</summary>
        public int NearMissMultiplier => _nearMissMultiplier;

        /// <summary>near-miss carpani x Fever carpani (seviye 1/2/3 -> 2/3/4), en cok TotalMultiplierCap.</summary>
        public int TotalMultiplier =>
            Math.Min(_nearMissMultiplier * ScoreTuning.FeverMultiplierFor(_flow.Level), ScoreTuning.TotalMultiplierCap);

        /// <summary>dt saniye boyunca speed (metre/sn) ile kosuldu.</summary>
        public void Tick(double dt, float speed)
        {
            if (!(dt > 0) || !(speed > 0))
            {
                return; // negatif, sifir ve NaN girdi mesafe/skor eklemez
            }
            double meters = dt * speed;
            Distance += meters;
            Score += meters * ScoreTuning.DistancePointsPerMeter * TotalMultiplier;
        }

        public void AddCoin()
        {
            Coins++;
            Score += ScoreTuning.CoinPoints * TotalMultiplier
                     * (_coinsDoubled ? ScoreTuning.DoubleCoinFactor : 1);
        }

        /// <summary>Sabit puan (carpansiz; ornegin Fever seviye 3 yeniden dolum bonusu). NaN/negatif etkisiz.</summary>
        public void AddFlatBonus(double points)
        {
            if (!(points > 0)) return;
            Score += points;
        }

        public void AddNearMiss()
        {
            _nearMissMultiplier = Math.Min(
                _nearMissMultiplier + ScoreTuning.MultiplierStep, ScoreTuning.MultiplierMax);
        }

        /// <summary>Engele carpildi: near-miss carpani sifirlanir (1). Fever'i bitirmez.</summary>
        public void OnHit()
        {
            _nearMissMultiplier = ScoreTuning.BaseMultiplier;
        }

        public void SetCoinsDoubled(bool doubled)
        {
            _coinsDoubled = doubled;
        }
    }
}
