using System;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Coin zinciri karari (saf, zaman disaridan): hiz siniri + nota merdiveni + yaylanma kisilmasi tek yerde.
    /// Merdivende (ilk 5 nota) iki nota arasi en az CoinRateLimiter.MinInterval (5 Hz), yaylanmada PlateauMinInterval
    /// (2,5 Hz). Toplama hizi ne olursa olsun (8 ya da 40 coin/sn) duyulan tekrar 5 Hz'i gecmez; aradaki coin'ler sessiz.
    /// AudioDirector ve onizleme araci ayni sinifi kullanir.
    /// </summary>
    public sealed class CoinChain
    {
        public const double PlateauMinInterval = 2.0 * CoinRateLimiter.MinInterval;

        private readonly CoinRateLimiter _limiter = new CoinRateLimiter();
        private readonly CoinPitchRamp _ramp = new CoinPitchRamp();

        public CoinPitchRamp Ramp => _ramp;

        /// <summary>Bir coin alindi. true: nota calinmali (step 0..4, gain 0..1). false: sessiz atla.</summary>
        public bool TryNote(double now, out int step, out float gain)
        {
            double interval = _ramp.NextIsPlateau(now) ? PlateauMinInterval : CoinRateLimiter.MinInterval;
            if (!_limiter.TryAcquire(now, interval))
            {
                step = -1;
                gain = 0f;
                return false;
            }
            step = _ramp.RegisterCoin(now);
            gain = (float)Math.Pow(10.0, _ramp.LastGainDb / 20.0);
            return true;
        }

        public void Reset()
        {
            _limiter.Reset();
            _ramp.Reset();
        }
    }
}
