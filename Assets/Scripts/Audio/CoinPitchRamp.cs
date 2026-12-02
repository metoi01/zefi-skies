using System;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Art arda coin notasi: majör pentatonik G4 A4 C5 D5 E5 merdiveni (ilk 5 nota bir basamak yukari). Merdiven bitince
    /// basa donus/tekrar yok (eski "didididi" zinciri): zincir C5-E5 yaylanmasina oturur ve her yeni notada
    /// PlateauGainStepDb kadar kisilir (en cok PlateauFloorDb). Son notadan ResetAfterSeconds ya da daha uzun sure gecince
    /// ilk nota. Rastgele perde yok. Saf: zaman disaridan verilir. Hiz siniri CoinChain'de (merdivende 5 Hz, yaylanmada 2,5 Hz).
    /// </summary>
    public sealed class CoinPitchRamp
    {
        public const int Steps = 5;
        public const double ResetAfterSeconds = 2.0;

        /// <summary>G4, esit tamperaman (A4 = 440 Hz).</summary>
        public const double BaseFrequency = 391.99543598174927;

        /// <summary>Yaylanmada her notanin kisilmasi (dB) ve en dusuk kazanc (dB).</summary>
        public const double PlateauGainStepDb = -1.5;
        public const double PlateauFloorDb = -6.0;

        /// <summary>Majör pentatonik (C D E G A, G'den baslayarak): G A C D E, G'den yari ton uzakligi.</summary>
        private static readonly int[] Semitones = { 0, 2, 5, 7, 9 };

        /// <summary>Merdiven sonrasi yaylanma: C5, E5 sirayla.</summary>
        private static readonly int[] PlateauSteps = { 2, 4 };

        private bool _hasLast;
        private double _lastTime;
        private int _step;
        private int _chainIndex = -1;

        /// <summary>Son kaydedilen coin'in nota dizini (0..Steps-1); coin yokken 0.</summary>
        public int Step => _step;

        /// <summary>Zincirdeki sira (0 = ilk nota); coin yokken -1.</summary>
        public int ChainIndex => _chainIndex;

        /// <summary>Son notanin kazanci (dB, 0 ya da eksi).</summary>
        public double LastGainDb { get; private set; }

        /// <summary>Su an bir nota calinsa zincire mi eklenir (son notadan ResetAfterSeconds gecmedi)?</summary>
        public bool IsChained(double now) => _hasLast && now >= _lastTime && now - _lastTime < ResetAfterSeconds;

        /// <summary>Su an gelecek nota yaylanma bolumunde mi (merdiven bitti)?</summary>
        public bool NextIsPlateau(double now) => IsChained(now) && _chainIndex + 1 >= Steps;

        /// <summary>Bir coin notasi calinacak: nota dizinini dondurur (0 = G4). LastGainDb guncellenir.</summary>
        public int RegisterCoin(double now)
        {
            _chainIndex = IsChained(now) ? _chainIndex + 1 : 0;
            _step = StepForChainIndex(_chainIndex);
            LastGainDb = GainDbForChainIndex(_chainIndex);
            _hasLast = true;
            _lastTime = now;
            return _step;
        }

        public void Reset()
        {
            _hasLast = false;
            _step = 0;
            _chainIndex = -1;
            LastGainDb = 0.0;
        }

        /// <summary>Zincir sirasinin notasi: 0..4 merdiven, sonra C5/E5 yaylanma.</summary>
        public static int StepForChainIndex(int chainIndex)
        {
            if (chainIndex < 0) throw new ArgumentOutOfRangeException(nameof(chainIndex));
            return chainIndex < Steps ? chainIndex : PlateauSteps[(chainIndex - Steps) % PlateauSteps.Length];
        }

        /// <summary>Zincir sirasinin kazanci (dB): merdivende 0, yaylanmada her notada PlateauGainStepDb, en cok PlateauFloorDb.</summary>
        public static double GainDbForChainIndex(int chainIndex)
        {
            if (chainIndex < Steps) return 0.0;
            return Math.Max(PlateauFloorDb, PlateauGainStepDb * (chainIndex - Steps + 1));
        }

        /// <summary>Nota dizininin frekansi (Hz): G4 A4 C5 D5 E5 = 392,00 / 440,00 / 523,25 / 587,33 / 659,26.</summary>
        public static double FrequencyForStep(int step)
        {
            if (step < 0 || step >= Steps) throw new ArgumentOutOfRangeException(nameof(step), step, "Nota dizini 0..4.");
            return BaseFrequency * Math.Pow(2.0, Semitones[step] / 12.0);
        }
    }
}
