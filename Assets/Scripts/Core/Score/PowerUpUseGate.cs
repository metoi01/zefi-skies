namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Depodaki guclendirici etkinlestirmesi icin kisa yeniden-etkinlestirme bekletmesi (saf, zaman disaridan).
    /// Hizli ust uste dokunus/tus (ornegin 4 dokunus = 2 cift dokunma) ikinci bir guclendiriciyi tuketmesin.
    /// TryEnter yalniz cagiran tum kurallari gectikten SONRA cagrilir; true donerse bekletme baslar.
    /// </summary>
    public sealed class PowerUpUseGate
    {
        readonly double _cooldown;
        double _last = double.NegativeInfinity;

        public PowerUpUseGate(double cooldownSeconds)
        {
            _cooldown = cooldownSeconds;
        }

        /// <summary>Son basarili girisin uzerinden bekletme gectiyse true ve sayac yeniden baslar.</summary>
        public bool TryEnter(double now)
        {
            if (now - _last < _cooldown) return false;
            _last = now;
            return true;
        }

        /// <summary>Yeni kosuda bekletmeyi temizler.</summary>
        public void Reset()
        {
            _last = double.NegativeInfinity;
        }
    }
}
