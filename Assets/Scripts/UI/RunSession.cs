using System;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Score;
using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Bir kosunun skor/Flow/near-miss cekirdegini ve kalici kaydi oyuna baglar. Gorunum yok.
    /// Sahibi: RunScore + FlowMeter + NearMissTracker + SaveData.
    ///
    /// Abone oldugu olaylar (hepsi mevcut, statik): GameLogic.OnGameStarted / Playing /
    /// OnGameRestartHold / OnGameReset, CollisionDetection.CollidedCoin,
    /// PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected / Ended.
    /// Abonelikler OnEnable'da kurulur, OnDisable'da (yok edilirken de) kaldirilir.
    ///
    /// Sersemleme: PlayerEvents.StumbleStarted -&gt; ApplyStumblePenalty (kombo -1 basamak, Flow -%30, Fever surer);
    /// PlayerEvents.Caught -&gt; LastEndCause = Caught (oyun sonu nedeni; yeni kosuda Crash'e doner).
    ///
    /// Test icin: Awake/OnEnable calismadan da kullanilabilir (Init + acik metotlar).
    /// </summary>
    public sealed class RunSession : MonoBehaviour
    {
        /// <summary>SpeedProvider verilmezse varsayilan hiz (metre/sn).</summary>
        public const float DefaultSpeed = 10f;

        /// <summary>Zaman kaynagi (saniye, monoton). Varsayilan Time.timeAsDouble (duraklatinca durur).</summary>
        public Func<double> Clock { get; set; } = () => Time.timeAsDouble;

        /// <summary>Anlik kosu hizi (metre/sn). Varsayilan sabit 10.</summary>
        public Func<float> SpeedProvider { get; set; } = () => DefaultSpeed;

        /// <summary>Kosu suruyor mu. Varsayilan: GameLogic._gameState == Playing.</summary>
        public Func<bool> IsPlaying { get; set; } = () => GameLogic._gameState == GameLogic.GameState.Playing;

        /// <summary>Kosu bitip kayda islenince tam bir kez yayinlanir.</summary>
        public event Action<RunResult> RunFinished;

        /// <summary>Bir near-miss sayildiginda yayinlanir.</summary>
        public event Action NearMissCounted;

        private ISaveStore _store;
        private SaveData _save;
        private PowerUpInventory _inventory;
        private FlowMeter _flow;
        private RunScore _score;
        private NearMissTracker _tracker;
        private bool _running;
        private bool _coinsDoubled;
        private bool _initialized;
        // EndRun'da hesaplanan, sonraki kosunun Flow baslangic coin'i (yalniz bellekte; Init'te 0).
        private int _carryCoins;

        public bool Running => _running;

        /// <summary>Son biten kosunun sonucu (HasResult false iken anlamsiz).</summary>
        public RunResult LastResult { get; private set; }
        public bool HasResult { get; private set; }

        public double Score { get { Ensure(); return _score.Score; } }
        public double Distance { get { Ensure(); return _score.Distance; } }
        public int Coins { get { Ensure(); return _score.Coins; } }
        public float Fill01 { get { Ensure(); return _flow.Fill01; } }
        public bool FeverActive { get { Ensure(); return _flow.FeverActive; } }
        public double FeverRemaining { get { Ensure(); return _flow.FeverRemaining; } }
        /// <summary>Fever seviyesi 0 (yok) / 1..ScoreTuning.FeverMaxLevel.</summary>
        public int FeverLevel { get { Ensure(); return _flow.Level; } }
        /// <summary>Fever'da yeniden dolum gostergesi 0..1.</summary>
        public float FeverRefill01 { get { Ensure(); return _flow.Refill01; } }
        /// <summary>Anlik toplam skor carpani (near-miss x Fever seviyesi, tavanli).</summary>
        public int TotalMultiplier { get { Ensure(); return _score.TotalMultiplier; } }
        /// <summary>Bu kosuda verilen seviye-3 yeniden dolum bonusu sayisi (test/izleme).</summary>
        public int FeverMaxLevelBonuses { get; private set; }
        public int NearMissMultiplier { get { Ensure(); return _score.NearMissMultiplier; } }
        public int BestScore { get { Ensure(); return _save.BestScore; } }
        public int BestDistance { get { Ensure(); return _save.BestDistance; } }
        public bool SoundOn { get { Ensure(); return _save.SoundOn; } }

        /// <summary>
        /// Depodaki guclendiriciler ve coin cuzdani (magaza ekrani ve kosu ici kullanim icin tek sahip): Balance, Count, TryBuy,
        /// Selected, CycleSelected, TryConsume. Kayit oturumun deposundadir; Init yeniden cagrilirsa yeniden kurulur.
        /// </summary>
        public PowerUpInventory Inventory { get { Ensure(); return _inventory; } }

        /// <summary>Son kosunun bitis nedeni: Crash (on carpma) ya da Caught (Grumbo yakaladi). Yeni kosuda Crash.</summary>
        public RunEndCause LastEndCause { get; private set; }

        /// <summary>Bu kosuda uygulanan sersemleme cezasi sayisi (test/izleme).</summary>
        public int StumblePenalties { get; private set; }

        /// <summary>
        /// Depo verilmeden kurulan oturumlarin kullanacagi depo (null: PlayerPrefs). Yalniz testler icin: UiRoot.Build
        /// oturumu kendisi kurar, test bu sayede gercek kayda dokunmadan bellek deposu verebilir.
        /// </summary>
        public static ISaveStore DefaultStore { get; set; }

        /// <summary>Depoyu ve saati (isteyerek) verir; sayaclari sifirlar. Birden fazla cagri guvenli.</summary>
        public void Init(ISaveStore store = null, Func<double> clock = null)
        {
            _store = store ?? _store ?? DefaultStore ?? new PlayerPrefsSaveStore();
            _save = new SaveData(_store);
            _save.Load();
            _inventory = new PowerUpInventory(_store);
            if (clock != null) Clock = clock;
            _flow = new FlowMeter();
            _tracker = new NearMissTracker();
            _carryCoins = 0;
            _initialized = true;
            ResetCounters();
            HasResult = false;
        }

        private void Ensure()
        {
            if (!_initialized) Init();
        }

        private void Awake()
        {
            Ensure();
        }

        private void OnEnable()
        {
            Ensure();
            GameLogic.OnGameStarted += HandleGameStarted;
            GameLogic.Playing += HandlePlaying;
            GameLogic.OnGameRestartHold += HandleRestartHold;
            GameLogic.OnGameReset += HandleGameReset;
            CollisionDetection.CollidedCoin += HandleCoin;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected += HandleCoinsDoubledCollected;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded += HandleCoinsDoubledEnded;
            PlayerEvents.StumbleStarted += HandleStumbleStarted;
            PlayerEvents.Caught += HandleCaught;
        }

        private void OnDisable()
        {
            GameLogic.OnGameStarted -= HandleGameStarted;
            GameLogic.Playing -= HandlePlaying;
            GameLogic.OnGameRestartHold -= HandleRestartHold;
            GameLogic.OnGameReset -= HandleGameReset;
            CollisionDetection.CollidedCoin -= HandleCoin;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected -= HandleCoinsDoubledCollected;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded -= HandleCoinsDoubledEnded;
            PlayerEvents.StumbleStarted -= HandleStumbleStarted;
            PlayerEvents.Caught -= HandleCaught;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Her karede: Flow zamani sonra mesafe/skor. Kosu surmuyorsa hicbir sey yapmaz.</summary>
        public void Tick(float dt)
        {
            Ensure();
            if (!_running || !IsPlaying()) return;
            TickFlow(Clock());                      // once Flow (Fever bitisi), sonra skor (carpan guncel)
            _score.Tick(dt, SpeedProvider());
        }

        // Flow zamani; Fever kosu icinde biterse FeverEnded bir kez yayilir.
        private void TickFlow(double now)
        {
            bool was = _flow.FeverActive;
            _flow.Tick(now);
            if (was && !_flow.FeverActive) FeverEvents.RaiseFeverEnded();
        }

        // Flow'a bir coin; Fever kenarlari olay olarak, seviye 3 yeniden dolumu sabit bonus olarak.
        private void FlowCoin(double now)
        {
            switch (_flow.AddCoin(now))
            {
                case FlowCoinResult.FeverStarted:
                    FeverEvents.RaiseFeverStarted(_flow.Level);
                    break;
                case FlowCoinResult.LevelUp:
                    FeverEvents.RaiseFeverLevelUp(_flow.Level);
                    break;
                case FlowCoinResult.MaxLevelRefill:
                    _score.AddFlatBonus(ScoreTuning.FeverMaxLevelBonusPoints);
                    FeverMaxLevelBonuses++;
                    FeverEvents.RaiseFeverLevelUp(_flow.Level);
                    break;
            }
        }

        // --- Olay isleyicileri -------------------------------------------------

        private void HandleGameStarted() { BeginRun(); }

        // OnGameStarted'dan sonra gelen Playing cift sifirlamasin; yalniz bosta ise baslat.
        private void HandlePlaying() { if (!_running) BeginRun(); }

        private void HandleRestartHold() { EndRun(); }

        private void HandleGameReset()
        {
            Ensure();
            _running = false;
            ResetCounters();
        }

        private void HandleCoin(GameObject coin) { AddCoin(); }
        private void HandleCoinsDoubledCollected(float duration) { _coinsDoubled = true; }
        private void HandleCoinsDoubledEnded() { _coinsDoubled = false; }
        private void HandleStumbleStarted(float playerZ, float speed) { ApplyStumblePenalty(); }
        private void HandleCaught() { LastEndCause = RunEndCause.Caught; }

        // --- Acik API ----------------------------------------------------------

        /// <summary>Yeni kosu: sayaclar sifir, yalniz Flow gostergesi onceki kosudan tasinan yariyla baslar (kayitli rekor korunur).</summary>
        public void BeginRun()
        {
            Ensure();
            ResetCounters();
            _running = true;
            LastEndCause = RunEndCause.Crash;
            StumblePenalties = 0;
        }

        /// <summary>Coin toplandi (yalniz kosu surerken sayilir; cift coin acikken +2).</summary>
        public void AddCoin()
        {
            Ensure();
            if (!_running) return;
            double now = Clock();
            TickFlow(now);
            // Cift coin: sayac ve kayit gercekten kazanilan adet (+2); her adet tam coin puani alir (puan yine x2).
            // Flow serisi tek coin sayar (gosterge hizi guclendiriciden bagimsiz).
            int count = _coinsDoubled ? PowerUpConfig.CoinsDoubledCount : 1;
            for (int i = 0; i < count; i++)
                _score.AddCoin();   // Fever carpani coin'den ONCE dolmus Flow'a gore
            FlowCoin(now);
        }

        /// <summary>
        /// Toplu bonus coin (hediye: Gem 5, Coin Rain 10): coin sayaci ve skor n coin kadar artar, Cift Coin carpani UYGULANMAZ
        /// ve Flow toplam en cok +1 coin esdegeri kazanir (hediye Fever'i bir anda doldurmasin). Kombo/near-miss'e dokunmaz.
        /// Kosu surmuyorsa ya da n &lt;= 0 ise etkisiz.
        /// </summary>
        public void AddBonusCoins(int n)
        {
            Ensure();
            if (!_running || n <= 0) return;
            double now = Clock();
            TickFlow(now);
            for (int i = 0; i < n; i++)
                _score.AddCoin();
            FlowCoin(now);
        }

        /// <summary>Cift coin guclendiricisi acik/kapali (olay yerine dogrudan, testler icin).</summary>
        public void SetCoinsDoubled(bool doubled) { _coinsDoubled = doubled; }

        /// <summary>Engel gecildi; near-miss ise carpan artar. true: sayildi.</summary>
        public bool ReportNearMiss(int obstacleId, float lateralGap, bool passed)
        {
            Ensure();
            if (!_running) return false;
            if (!_tracker.Evaluate(obstacleId, lateralGap, passed)) return false;
            _score.AddNearMiss();
            NearMissCounted?.Invoke();
            return true;
        }

        /// <summary>Engele carpildi: near-miss carpani sifirlanir (Fever bitmez).</summary>
        public void ReportHit()
        {
            Ensure();
            _score.OnHit();
        }

        /// <summary>
        /// Birinci sersemleme cezasi: near-miss carpani (kombo) ChaseTuning.ComboStepDown basamak duser
        /// (sifirlanmaz, en az 1); Flow gostergesi ChaseTuning.FlowDrainFraction kadar bosalir; Fever surer (Fever'da
        /// gosterge dolu kalir, dokunulmaz). Kosu surmuyorsa etkisiz. Carpan
        /// OnHit + AddNearMiss ile kurulur; Flow FlowMeter.Drain ile iner (kademeli kapasite korunur, seri saati "simdi"ye tazelenir).
        /// </summary>
        public void ApplyStumblePenalty()
        {
            Ensure();
            if (!_running) return;
            StumblePenalties++;

            int multiplier = _score.NearMissMultiplier;
            int keepMultiplier = Math.Max(ScoreTuning.BaseMultiplier, multiplier - ChaseTuning.ComboStepDown * ScoreTuning.MultiplierStep);
            if (keepMultiplier < multiplier)
            {
                _score.OnHit();
                for (int i = 0; i < ScoreTuning.MultiplierMax && _score.NearMissMultiplier < keepMultiplier; i++)
                    _score.AddNearMiss();
            }

            double now = Clock();
            TickFlow(now);
            if (_flow.FeverActive) return;
            // Kademeli kapasiteyi ve Fever sonrasi bekleme kilidini koruyarak gostergeyi indir (eski Reset + AddCoin yolu
            // kapasiteyi ilk degere dondururdu).
            _flow.Drain(now, 1.0 - ChaseTuning.FlowDrainFraction);
        }

        /// <summary>Flow gostergesinin su anki kapasitesi (kademeli: 75, 110, 115).</summary>
        public int FlowCapacity { get { Ensure(); return _flow.Capacity; } }

        /// <summary>
        /// Kosuyu bitirir: carpan sifirlanir, sonuc kayda islenir, RunFinished yayinlanir. Flow gostergesi sonraki kosuya
        /// YARIYA DUSMUS tasinir (FlowMeter.CarryOverCoins: Fever'daysa FlowCapacityCoins / 2, degilse gostergenin yarisi;
        /// bellekte, kayda yazilmaz). Tasima yalniz bir sonraki kosu icindir; o kosu da biterse yeni deger ONUN sonundaki
        /// gostergenin yarisidir (birikmez).
        /// Tekrar cagri etkisiz (rekor yalniz bir kez NewBest olur). true: bu cagri bitirdi.
        /// </summary>
        public bool EndRun()
        {
            Ensure();
            if (!_running) return false;
            _running = false;
            _carryCoins = _flow.CarryOverCoins; // gosterge yariya duser; yeni kosu bununla baslar
            _score.OnHit();
            LastResult = _save.SubmitRun(_score.Score, _score.Distance, _score.Coins);
            HasResult = true;
            RunFinished?.Invoke(LastResult);
            return true;
        }

        /// <summary>Ses tercihini ayarlar ve kalici yazar.</summary>
        public void SetSoundOn(bool on)
        {
            Ensure();
            _save.SoundOn = on;
            _save.Save();
        }

        private void ResetCounters()
        {
            _flow.Reset(_carryCoins);
            _tracker.Reset();
            _score = new RunScore(_flow);
            FeverMaxLevelBonuses = 0;
            _coinsDoubled = false;
        }
    }
}
