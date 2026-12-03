using System;

namespace Bendrunner.Core.Score
{
    /// <summary>Bir coin'in Flow/Fever'e etkisi (FlowMeter.AddCoin donusu).</summary>
    public enum FlowCoinResult
    {
        None = 0,
        /// <summary>Gosterge doldu: Fever seviye 1 basladi.</summary>
        FeverStarted = 1,
        /// <summary>Fever'da gosterge yeniden doldu: seviye +1, bitis +FeverLevelUpExtendSeconds (tavana dek).</summary>
        LevelUp = 2,
        /// <summary>Seviye 3'te gosterge yeniden doldu: bitis uzar (tavana dek), sabit bonus (seviye ayni).</summary>
        MaxLevelRefill = 3
    }

    /// <summary>
    /// Flow gostergesi ve Fever. Zaman DISARIDAN verilir (saniye cinsinden, tek
    /// monoton saat; ornegin Time.time). Time sinifina dokunmaz.
    /// Sira onerisi her karede: flow.Tick(now) sonra RunScore.Tick(dt, speed).
    ///
    /// Gosterge: Capacity coin ile dolar (kademeli: ilk Fever FlowCapacityCoins, ikinci FlowCapacitySecondCoins, sonra +FlowCapacityStepCoins,
    /// en cok FlowCapacityMaxCoins; Reset'te ilk degere doner). Kosu bitince gosterge yariya duser: CarryOverCoins sonraki
    /// kosuya Reset(startCoins) ile tasinir (tek kosuluk, her zaman ilk kapasiteden kucuk). Iki coin arasi CoinStreakGapSeconds'i asarsa seri kopar ve gosterge
    /// FlowStreakBreakKeep oranina iner; kopus basina tek sefer (bugun 1,0: gosterge korunur, sessizlikte erimez).
    /// Fever: gosterge dolunca seviye 1, FeverDurationSeconds. Fever surerken coin'ler yeniden dolum gostergesini
    /// (Refill01, FeverRefillCoins ust uste coin; seri koparsa sifir) doldurur; dolunca seviye +1 (en cok FeverMaxLevel),
    /// bitis +FeverLevelUpExtendSeconds; seviye 3'te dolarsa ayni uzama + MaxLevelRefill (bonusu RunScore verir).
    /// Bir Fever toplamda FeverMaxTotalSeconds'i gecemez. Fever bitince seviye 0, gostergeler 0 ve FlowCooldownSeconds
    /// boyunca Flow kilitli (coin gostergeyi doldurmaz).
    /// </summary>
    public sealed class FlowMeter
    {
        private int _coins;
        private double _lastCoinTime;
        private bool _fever;
        private int _level;
        private int _refill;
        private double _feverStart;
        private double _feverEnd;
        private double _cooldownUntil = double.NegativeInfinity;
        private double _now;
        private int _feversThisRun;
        // Bu seri kopusunun indirimi uygulandi (yeni coin gelince sifirlanir). FlowStreakBreakKeep 1,0 iken dal ve bayrak
        // ETKISIZ (tasarim geregi: erime yok); oran ileride dusurulurse indirim kopus basina tek sefer olsun diye durur.
        private bool _breakApplied;

        /// <summary>0..1. Fever sirasinda 1 (dolu) kalir; Fever bitince ve bekleme boyunca 0.</summary>
        public float Fill01 => _fever ? 1f : (float)_coins / Capacity;

        /// <summary>Bu kosuda biten/baslayan Fever sayisina gore gostergenin kapasitesi (ilk FlowCapacityCoins, sonra
        /// FlowCapacitySecondCoins + FlowCapacityStepCoins x (n - 1), en cok FlowCapacityMaxCoins).</summary>
        public int Capacity => _feversThisRun == 0
            ? ScoreTuning.FlowCapacityCoins
            : Math.Min(ScoreTuning.FlowCapacitySecondCoins + ScoreTuning.FlowCapacityStepCoins * (_feversThisRun - 1),
                ScoreTuning.FlowCapacityMaxCoins);

        /// <summary>Bu kosuda baslayan Fever sayisi (Reset ile sifirlanir).</summary>
        public int FeversThisRun => _feversThisRun;

        public bool FeverActive => _fever;

        /// <summary>Fever seviyesi: Fever yoksa 0, varsa 1..FeverMaxLevel.</summary>
        public int Level => _fever ? _level : 0;

        /// <summary>Fever'da sonraki seviyeye ilerleme 0..1 (Fever yoksa 0).</summary>
        public float Refill01 => _fever ? Math.Min(1f, (float)_refill / ScoreTuning.FeverRefillCoins) : 0f;

        /// <summary>Fever'dan kalan saniye (son gorulen "now"a gore); Fever yoksa 0.</summary>
        public double FeverRemaining => _fever ? Math.Max(0.0, _feverEnd - _now) : 0.0;

        /// <summary>Fever sonrasi Flow kilidi suruyor mu (son gorulen "now"a gore).</summary>
        public bool CoolingDown => !_fever && _now < _cooldownUntil;

        /// <summary>Zamani ilerletir: Fever bitisini ve seri kopmasini izler.</summary>
        public void Tick(double now)
        {
            _now = now;
            if (_fever)
            {
                if (now >= _feverEnd)
                {
                    // Fever bitti: gosterge sifirdan baslar, eski seri ve seviye tasinmaz; Flow kilidi baslar.
                    _fever = false;
                    _level = 0;
                    _refill = 0;
                    _coins = 0;
                    _cooldownUntil = _feverEnd + ScoreTuning.FlowCooldownSeconds;
                }
                else if (_refill > 0 && now - _lastCoinTime > ScoreTuning.CoinStreakGapSeconds)
                {
                    _refill = 0; // Fever'da seri koparsa yeniden dolum sifirlanir (Fever surer)
                }
                return;
            }
            if (_coins > 0 && !_breakApplied && now - _lastCoinTime > ScoreTuning.CoinStreakGapSeconds)
            {
                // Seri koptu: kopus basina TEK SEFER FlowStreakBreakKeep (ayar: periyodik erime yok, gosterge korunur).
                _coins = (int)(_coins * ScoreTuning.FlowStreakBreakKeep);
                _breakApplied = true;
            }
        }

        /// <summary>Coin alindi. Seri bosluk icindeyse dolar; kilitliyken (Fever sonrasi bekleme) etkisiz.</summary>
        public FlowCoinResult AddCoin(double now)
        {
            Tick(now);
            if (_fever)
            {
                _refill++;
                _lastCoinTime = now;
                if (_refill < ScoreTuning.FeverRefillCoins) return FlowCoinResult.None;
                _refill = 0;
                // "boost katlandi": bitis uzar, toplam sure tavanini asmaz
                _feverEnd = Math.Min(_feverEnd + ScoreTuning.FeverLevelUpExtendSeconds,
                    _feverStart + ScoreTuning.FeverMaxTotalSeconds);
                if (_level < ScoreTuning.FeverMaxLevel)
                {
                    _level++;
                    return FlowCoinResult.LevelUp;
                }
                return FlowCoinResult.MaxLevelRefill;
            }
            if (now < _cooldownUntil) return FlowCoinResult.None; // Fever sonrasi bekleme: dolum yok
            _coins++;
            _breakApplied = false;
            _lastCoinTime = now;
            if (_coins >= Capacity)
            {
                _fever = true;
                _level = 1;
                _refill = 0;
                _feverStart = now;
                _feversThisRun++; // sonraki gosterge daha buyuk (kademeli kapasite)
                _feverEnd = now + Math.Min(ScoreTuning.FeverDurationSeconds, ScoreTuning.FeverMaxTotalSeconds);
                return FlowCoinResult.FeverStarted;
            }
            return FlowCoinResult.None;
        }

        /// <summary>
        /// Kosu biterken sonraki kosuya tasinacak coin: Fever'daysa FlowCapacityCoins / 2, degilse gostergedeki coin sayisinin
        /// yarisi (ikisi de asagi yuvarlanir). Fever sonrasi bekleme tasinmaz (bekleme boyunca gosterge zaten 0). Deger her
        /// zaman FlowCapacityCoins'ten kucuktur; Reset(startCoins) ile yeni kosuya verilir.
        /// </summary>
        public int CarryOverCoins => _fever ? ScoreTuning.FlowCapacityCoins / 2 : _coins / 2;

        /// <summary>
        /// Yeni kosu icin her seyi sifirlar (Fever, bekleme ve kademeli kapasite dahil; kapasite ilk degere doner).
        /// startCoins: gostergenin baslangic coin'i (olumden tasinan yari; bkz. CarryOverCoins). 0..FlowCapacityCoins - 1
        /// araligina kirpilir, bu yuzden tasima tek basina Fever baslatmaz. Tasinan coin icin seri kopus indirimi uygulanmaz
        /// (henuz seri yok); ilk coin seri saatini baslatir.
        /// </summary>
        public void Reset(int startCoins = 0)
        {
            _coins = Math.Max(0, Math.Min(startCoins, ScoreTuning.FlowCapacityCoins - 1));
            _lastCoinTime = 0;
            _fever = false;
            _level = 0;
            _refill = 0;
            _feverStart = 0;
            _feverEnd = 0;
            _cooldownUntil = double.NegativeInfinity;
            _now = 0;
            _feversThisRun = 0;
            _breakApplied = _coins > 0; // tasinan coin seri saatine bagli degil: ilk coine dek kopus indirimi almaz
        }

        /// <summary>
        /// Gostergeyi keepFraction oranina indirir (sersemleme cezasi); kademeli kapasite, Fever ve bekleme degismez.
        /// Seri saati "now"a tazelenir. Fever sirasinda etkisiz. Indirilen coin sayisi (once - sonra) doner.
        /// </summary>
        public int Drain(double now, double keepFraction)
        {
            Tick(now);
            if (_fever || _coins <= 0) return 0;
            int keep = (int)Math.Floor(_coins * keepFraction + 1e-4);
            if (keep >= _coins) return 0;
            int lost = _coins - keep;
            _coins = keep;
            _lastCoinTime = now;
            return lost;
        }
    }
}
