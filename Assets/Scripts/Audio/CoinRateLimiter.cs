namespace Bendrunner.Audio
{
    /// <summary>
    /// Coin notasi hiz sinirlayici: iki nota arasi en az MinInterval sn (saniyede en cok 5 nota; eskisi 8 idi ve hizli
    /// coin dizilerinde "didididi" diye duyuluyordu). Fazla coin atlanir (sessiz). Aralik cagri basina da verilebilir
    /// (CoinChain yaylanmada araligi uzatir). Saf: zaman disaridan verilir. Saat geri giderse (yeni oturum) siniri sifirlar.
    /// </summary>
    public sealed class CoinRateLimiter
    {
        public const int MaxNotesPerSecond = 5;
        public const double MinInterval = 1.0 / MaxNotesPerSecond;

        private const double Epsilon = 1e-9;

        private bool _hasLast;
        private double _lastTime;

        /// <summary>true: nota calinabilir (simdi kaydedildi). false: cok erken, coin atlanir.</summary>
        public bool TryAcquire(double now) => TryAcquire(now, MinInterval);

        /// <summary>TryAcquire, verilen en kisa aralikla (sn).</summary>
        public bool TryAcquire(double now, double minInterval)
        {
            if (_hasLast && now >= _lastTime && now - _lastTime < minInterval - Epsilon) return false;
            _hasLast = true;
            _lastTime = now;
            return true;
        }

        public void Reset()
        {
            _hasLast = false;
        }
    }
}
