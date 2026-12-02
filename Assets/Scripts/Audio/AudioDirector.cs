using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Yeni ses sistemi (eski AudioManager'dan bagimsiz). Kodla 8 sesli SFX havuzu + 1 muzik kaynagi kurar,
    /// oyun olaylarina abone olur. Muzik AudioCatalog'dan gelir (alan bos ise Resources yedegi).
    /// SFX katalogdan GELMEZ: tek ses dilinde (yumusak ahsap/can, majör pentatonik) acilista bir kez sentezlenir
    /// (SfxSynth; coin: CoinSynth 5 nota + CoinChain zinciri, en cok MaxCoinVoices esanli coin sesi). Katalog klipleri
    /// yalniz sentez klibi yoksa yedek. Ust uste binme: SfxMix (oncelik, kalabalikta kisma, ayni sesin hiz siniri).
    /// Seviyeler: kullanici kaydiricilari (AudioLevels, kalici) x kalibre taban kazanc; muzik ayrica MusicDucker ile carpilir.
    /// WebGL: tarayici ilk kullanici hareketine dek sesi engeller; Unlock() cagrilana dek Play sessizce yutulur.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public const int SfxVoices = 8;
        public const float SlidePitch = 1.4f;
        /// <summary>HISS A: inis "tok" sesi = ziplama klibi alcak perdede (yeni ses dosyasi yok).</summary>
        public const float LandPitch = 0.55f;
        private const float MinPitch = 0.5f;
        private const float MaxPitch = 3f;

        /// <summary>Esanli en cok coin sesi (fazlasi en eskinin yerine gecer).</summary>
        public const int MaxCoinVoices = 3;
        /// <summary>SFX kanalinda coin notasi katsayisi (klip tepesi CoinSynth.PeakDbfs).</summary>
        public const float CoinChannelGain = 0.7f;
        /// <summary>
        /// Muzik taban kazanci (kaydirici 1,0'da). Muzik klibi cok sicak (MusicClipRmsDbfs, -6,9 LUFS); kaydirici varsayilani
        /// (0,5) ile muzik RMS'i, coin notasinin (en gurultulu 100 ms RMS) ~11 dB altina oturur (SFX 2026-12 seviyesi).
        /// </summary>
        public const float MusicBaseGain = 0.115f;

        /// <summary>
        /// Muzik klibinin oyundaki RMS'i (dBFS). ffmpeg (volumedetect/astats) kaynak mp3: RMS -9,6 dBFS, tepe +0,59 dBFS;
        /// Unity ice aktarmasi normalize (tepe 0 dBFS) eder: -9,6 - 0,59 = -10,2 dBFS. Ice aktarilmis klip sikistirilmis
        /// (CompressedInMemory) oldugu icin editorde ornekleri okunamiyor: bu deger hesaptir, dogrudan olculmedi.
        /// </summary>
        public const double MusicClipRmsDbfs = -10.2;

        public AudioCatalog catalog;

        /// <summary>Test icin zaman kaynagi (saniye, monoton). Varsayilan Time.unscaledTimeAsDouble.</summary>
        public Func<double> Clock { get; set; } = () => Time.unscaledTimeAsDouble;

        /// <summary>
        /// Acilista ilk dokunusa dek kilit. Yalnizca WebGL oynaticisinda varsayilan true. NonSerialized:
        /// editorde sahneye kaydedilip WebGL'de false kalmasin.
        /// </summary>
        [System.NonSerialized] public bool requireUnlock =
#if UNITY_WEBGL && !UNITY_EDITOR
            true;
#else
            false;
#endif

        private readonly CoinChain _coinChain = new CoinChain();
        private readonly List<AudioSource> _coinVoices = new List<AudioSource>(MaxCoinVoices);
        private AudioClip[] _coinClips;
        private AudioClip[] _synthClips;                 // SynthClip sirasiyla
        private double[] _voiceStart;                    // havuz sesi baslangic ani (Clock)
        private SfxPriority[] _voicePriority;
        private static readonly int SfxIdCount = Enum.GetValues(typeof(SfxId)).Length;
        private readonly double[] _lastPlayTime = new double[SfxIdCount];
        private readonly bool[] _hasLastPlay = new bool[SfxIdCount];
        private readonly MusicDucker _ducker = new MusicDucker();

        private AudioSource[] _pool;
        private AudioSource _music;
        private int _nextVoice;
        private bool _built;
        private bool _locked;
        private bool _enabled = true;
        private bool _listenerPausedByUs;

        public bool IsBuilt => _built;
        public bool IsLocked => _locked;
        public bool IsEnabled => _enabled;

        /// <summary>Gercekten baslatilan SFX sayisi (test ve tanilama).</summary>
        public int PlayedCount { get; private set; }

        /// <summary>Son baslatilan SFX'in perdesi (test ve tanilama).</summary>
        public float LastPitch { get; private set; } = 1f;

        /// <summary>Gercekten calinan coin notasi sayisi (hiz siniri atlananlar sayilmaz).</summary>
        public int CoinNotesPlayed { get; private set; }

        /// <summary>Son calinan coin notasinin dizini (0..4; calinmadiysa -1).</summary>
        public int LastCoinStep { get; private set; } = -1;

        /// <summary>Son baslatilan SFX'in kaynak ses seviyesi (kaydirici x kanal katsayisi; tanilama).</summary>
        public float LastSfxVolume { get; private set; }

        /// <summary>Sentezlenen coin klipleri (5 pentatonik nota).</summary>
        public IReadOnlyList<AudioClip> CoinClips { get { Build(); return _coinClips; } }

        /// <summary>Sentezlenen SFX klipleri (SynthClip sirasiyla).</summary>
        public IReadOnlyList<AudioClip> SynthClips { get { Build(); return _synthClips; } }

        /// <summary>
        /// Tanilama: her ses ISTEGI (saat, ses, perde, calindi mi). Bos (null) iken maliyet yok. 60 sn kosu olcumu kullanir.
        /// Guclendirici turleri SfxId.PowerUp olarak gelir.
        /// </summary>
        public Action<double, SfxId, float, bool> PlayRequested;

        /// <summary>Hiz siniri ya da kalabalik nedeniyle calinmayan istek sayisi (tanilama).</summary>
        public int SuppressedCount { get; private set; }

        /// <summary>Muzik kaynaginin anlik ses seviyesi (kaydirici x taban x ducker; tanilama).</summary>
        public float MusicSourceVolume => _music != null ? _music.volume : 0f;

        public bool IsMusicPlaying => _music != null && _music.isPlaying;

        // Odak/gorunurluk kaynaklari ayri bayraklar: biri digerinin durumunu ezmesin. Statik: sahne gecisinde
        // (Menu > Level) yeni AudioDirector gizli sekme durumunu devralir.
        private static bool s_focusLost;
        private static bool s_appPaused;
        private static bool s_pageHidden;

        /// <summary>Uygulama odagini yitirdi, duraklatildi ya da sayfa gizli/susturulmus: ses duraklatilir.</summary>
        public static bool IsSuspended => s_focusLost || s_appPaused || s_pageHidden;

        /// <summary>Odak/gorunurluk durumunu sifirlar (testler; her kaynak "etkin" sayilir).</summary>
        public static void ResetSuspendState()
        {
            s_focusLost = false;
            s_appPaused = false;
            s_pageHidden = false;
        }

        // ---- kurulum ----

        /// <summary>AudioSource havuzunu ve muzik kaynagini kurar. Tekrar cagrilirsa bir sey yapmaz.</summary>
        public void Build()
        {
            if (_built) return;

            if (catalog == null) catalog = Resources.Load<AudioCatalog>("AudioCatalog");
            if (catalog == null)
                Debug.LogWarning("AudioDirector: AudioCatalog bulunamadi; ses calinmayacak.");

            _pool = new AudioSource[SfxVoices];
            for (int i = 0; i < SfxVoices; i++)
                _pool[i] = CreateSource(loop: false);

            _music = CreateSource(loop: true);
            _music.clip = catalog != null ? catalog.music : null;
            _music.volume = TargetMusicVolume();

            EnsureClipCache();
            _coinClips = s_coinClips;
            _synthClips = s_synthClips;
            _voiceStart = new double[SfxVoices];
            _voicePriority = new SfxPriority[SfxVoices];

            _locked = requireUnlock;
            _built = true;
            ApplyListenerPause();
        }

        // Sentez klipleri uygulama boyunca bir kez uretilir (sahne gecisinde yeniden sentez yok). Klipler
        // DontUnloadUnusedAsset: Resources.UnloadUnusedAssets / sahne yuklemesi onlari bosaltmaz.
        private static AudioClip[] s_coinClips;
        private static AudioClip[] s_synthClips;

        /// <summary>Uygulama acildiktan beri yapilan sentez sayisi (onbellek dogrulamasi; normalde 1).</summary>
        public static int SynthesisCount { get; private set; }

        private static bool Alive(AudioClip[] clips)
        {
            if (clips == null) return false;
            foreach (AudioClip c in clips) if (c == null) return false;
            return true;
        }

        private static void EnsureClipCache()
        {
            if (Alive(s_coinClips) && Alive(s_synthClips)) return;
            s_coinClips = CoinSynth.CreateClips();
            var kinds = (SynthClip[])Enum.GetValues(typeof(SynthClip));
            s_synthClips = new AudioClip[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) s_synthClips[i] = SfxSynth.CreateClip(kinds[i]);
            foreach (AudioClip c in s_coinClips) c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            foreach (AudioClip c in s_synthClips) c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            SynthesisCount++;
        }

        private AudioSource CreateSource(bool loop)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        // Awake'te Build yok: kurucu, Build'den once requireUnlock'u ayarlayabilsin (testler). Start Build'i garantiler.
        private void Start()
        {
            Build();
            StartMusic(restart: false);
        }

        private void OnEnable()
        {
            CollisionDetection.CollidedCoin += HandleCoin;
            CollisionDetection.CollidedInvinciblePowerUp += HandleShieldPicked;
            CollisionDetection.CollidedCoinPowerUp += HandleDoublePicked;
            CollisionDetection.CollidedJumpPowerUp += HandleJumpPicked;
            CollisionDetection.CollidedMagnetPowerUp += HandleMagnetPicked;
            GameLogic.OnGameRestartHold += HandleGameOver;
            GameLogic.OnGameStarted += HandleGameStarted;
            GameLogic.OnGameReset += HandleGameReset;
            PlayerEvents.Jumped += HandleJumped;
            PlayerEvents.Slid += HandleSlid;
            PlayerEvents.Landed += HandleLanded;
            AudioLevels.Changed += HandleLevelsChanged;
        }

        private void OnDisable()
        {
            CollisionDetection.CollidedCoin -= HandleCoin;
            CollisionDetection.CollidedInvinciblePowerUp -= HandleShieldPicked;
            CollisionDetection.CollidedCoinPowerUp -= HandleDoublePicked;
            CollisionDetection.CollidedJumpPowerUp -= HandleJumpPicked;
            CollisionDetection.CollidedMagnetPowerUp -= HandleMagnetPicked;
            GameLogic.OnGameRestartHold -= HandleGameOver;
            GameLogic.OnGameStarted -= HandleGameStarted;
            GameLogic.OnGameReset -= HandleGameReset;
            PlayerEvents.Jumped -= HandleJumped;
            PlayerEvents.Slid -= HandleSlid;
            PlayerEvents.Landed -= HandleLanded;
            AudioLevels.Changed -= HandleLevelsChanged;
        }

        private void OnDestroy()
        {
            // Klipler statik onbellekte (sonraki sahnenin yonetmeni yeniden kullanir): burada yok edilmez.
            _coinClips = null;
            _synthClips = null;
            // Askidayken (gizli sekme) kapatma: yeni yonetmen duraklatmayi kendi Build'inde yeniden uygular.
            if (_listenerPausedByUs && !IsSuspended) AudioListener.pause = false;
        }

        private void Update()
        {
            if (!_built || _music == null) return;
            _ducker.Step(Time.unscaledDeltaTime);
            _music.volume = TargetMusicVolume();
        }

        private float TargetMusicVolume()
        {
            return Mathf.Clamp01(MusicBaseGain * AudioLevels.Music * _ducker.Volume);
        }

        private void HandleLevelsChanged()
        {
            if (_built && _music != null) _music.volume = TargetMusicVolume();
        }

        // ---- genel API ----

        /// <summary>
        /// SFX calar. Kilitliyken, sessizken, klip yokken, ayni ses (perdesi ne olursa olsun) SfxMix.RepeatInterval'dan sik
        /// istendiginde ya da kalabalikta (SfxMix) calmaz ve false doner.
        /// </summary>
        public bool Play(SfxId id, float pitch = 1f)
        {
            Build();
            bool played = PlayInternal(id, ClipFor(id), pitch);
            PlayRequested?.Invoke(Clock(), id, pitch, played);
            return played;
        }

        /// <summary>Guclendirici alma sesi (ture ozgu motif).</summary>
        public bool PlayPowerUp(PowerUpKind kind)
        {
            Build();
            bool played = PlayInternal(SfxId.PowerUp, _synthClips[(int)PowerUpClip(kind)], 1f);
            PlayRequested?.Invoke(Clock(), SfxId.PowerUp, 1f, played);
            return played;
        }

        /// <summary>Guclendirici turunun sentez klibi.</summary>
        public static SynthClip PowerUpClip(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return SynthClip.PowerUpShield;
                case PowerUpKind.CoinsDoubled: return SynthClip.PowerUpDouble;
                case PowerUpKind.HighJump: return SynthClip.PowerUpJump;
                case PowerUpKind.Magnet: return SynthClip.PowerUpMagnet;
                default: return SynthClip.PowerUp;
            }
        }

        /// <summary>SfxId'nin sentez klibi (coin haric: coin CoinSynth notalarindan).</summary>
        public static SynthClip SynthClipFor(SfxId id)
        {
            switch (id)
            {
                case SfxId.GameOver: return SynthClip.GameOver;
                case SfxId.FeverStart: return SynthClip.FeverStart;
                case SfxId.FeverEnd: return SynthClip.FeverEnd;
                case SfxId.FeverLevelUp: return SynthClip.FeverLevelUp;
                case SfxId.NewRecord: return SynthClip.NewRecord;
                case SfxId.NearMiss: return SynthClip.Whoosh;
                case SfxId.Slide: return SynthClip.Whoosh;
                case SfxId.PowerUp: return SynthClip.PowerUp;
                case SfxId.Jump: return SynthClip.Jump;
                case SfxId.Click: return SynthClip.Click;
                default: throw new ArgumentOutOfRangeException(nameof(id), id, "Sentez klibi yok.");
            }
        }

        private AudioClip ClipFor(SfxId id)
        {
            if (id == SfxId.Coin) return null;
            AudioClip clip = _synthClips != null ? _synthClips[(int)SynthClipFor(id)] : null;
            if (clip == null && catalog != null) clip = catalog.GetClip(id);   // yedek
            return clip;
        }

        private bool PlayInternal(SfxId id, AudioClip clip, float pitch)
        {
            if (_locked || !_enabled) return false;
            if (id == SfxId.Coin) return PlayCoinNote(0);   // coin sentez notasindan calar
            if (clip == null) return false;

            double now = Clock();
            int key = (int)id;
            if (_hasLastPlay[key] && now >= _lastPlayTime[key]
                && now - _lastPlayTime[key] < SfxMix.RepeatInterval - 1e-9)
            {
                SuppressedCount++;
                return false;
            }
            SfxPriority priority = SfxMix.PriorityOf(id);
            float crowd = CrowdGain(priority, now);
            if (crowd <= 0f)
            {
                SuppressedCount++;
                return false;
            }
            _hasLastPlay[key] = true;
            _lastPlayTime[key] = now;

            AudioSource src = NextVoice();
            src.clip = clip;
            src.pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            LastPitch = src.pitch;
            src.volume = AudioLevels.Sfx * crowd;
            LastSfxVolume = src.volume;
            src.Play();
            MarkVoice(src, now, priority);
            PlayedCount++;
            return true;
        }

        // Su an belirgin (yeni baslamis, calan) seslere gore kazanc carpani (SfxMix.Decide).
        private float CrowdGain(SfxPriority priority, double now)
        {
            int prominent = 0;
            bool high = false;
            double sinceLoud = double.PositiveInfinity;
            for (int i = 0; i < SfxVoices; i++)
            {
                AudioSource v = _pool[i];
                if (v == null || !v.isPlaying) continue;
                double age = now - _voiceStart[i];
                if (age < 0.0) continue;
                if (_voicePriority[i] != SfxPriority.Low) sinceLoud = Math.Min(sinceLoud, age);
                if (age >= SfxMix.ProminentSeconds) continue;
                prominent++;
                if (_voicePriority[i] == SfxPriority.High) high = true;
            }
            return SfxMix.Decide(priority, prominent, high, sinceLoud);
        }

        private void MarkVoice(AudioSource src, double now, SfxPriority priority)
        {
            for (int i = 0; i < SfxVoices; i++)
            {
                if (_pool[i] != src) continue;
                _voiceStart[i] = now;
                _voicePriority[i] = priority;
                return;
            }
        }

        /// <summary>
        /// Sentezlenmis coin notasini (dizin 0..4) calar. Kilitliyken ya da sessizken calmaz. Esanli coin sesi
        /// MaxCoinVoices'i asarsa en eski coin sesi kesilip yerine gecer. gain: zincir kazanci (0..1, CoinChain).
        /// Kalabalikta (SfxMix, oncelik Low) atlanir ya da kisilir.
        /// </summary>
        public bool PlayCoinNote(int step, float gain = 1f)
        {
            Build();
            if (_locked || !_enabled) return false;
            if (step < 0 || step >= CoinPitchRamp.Steps) throw new ArgumentOutOfRangeException(nameof(step));
            double now = Clock();
            float crowd = CrowdGain(SfxPriority.Low, now);
            if (crowd <= 0f)
            {
                SuppressedCount++;
                return false;
            }

            AudioClip clip = _coinClips[step];
            AudioSource src = null;
            // dongu (lambda yok): coin notasi basina delege/GC tahsisi olmasin
            for (int i = _coinVoices.Count - 1; i >= 0; i--)
            {
                AudioSource v = _coinVoices[i];
                if (v == null || !v.isPlaying || !IsCoinClip(v.clip)) _coinVoices.RemoveAt(i);
            }
            if (_coinVoices.Count >= MaxCoinVoices)
            {
                src = _coinVoices[0];
                _coinVoices.RemoveAt(0);
                src.Stop();
            }
            if (src == null) src = NextVoice();
            _coinVoices.Add(src);

            src.clip = clip;
            src.pitch = 1f;
            LastPitch = 1f;
            src.volume = AudioLevels.Sfx * CoinChannelGain * Mathf.Clamp01(gain) * crowd;
            LastSfxVolume = src.volume;
            src.Play();
            MarkVoice(src, now, SfxPriority.Low);
            LastCoinStep = step;
            CoinNotesPlayed++;
            PlayedCount++;
            return true;
        }

        private bool IsCoinClip(AudioClip clip)
        {
            if (clip == null || _coinClips == null) return false;
            foreach (var c in _coinClips) if (c == clip) return true;
            return false;
        }

        /// <summary>
        /// Disarida sentezlenmis bir klibi SFX havuzundan calar (ChaserSynth toparlanma ezgisi). Kurallar Play ile ayni:
        /// kilitliyken/sessizken calmaz; seviye SFX kaydiricisi x gain (0..1).
        /// </summary>
        public bool PlayClip(AudioClip clip, float gain = 1f)
        {
            Build();
            if (_locked || !_enabled || clip == null) return false;
            AudioSource src = NextVoice();
            src.clip = clip;
            src.pitch = 1f;
            LastPitch = 1f;
            double now = Clock();
            float crowd = Mathf.Max(SfxMix.CrowdGain, CrowdGain(SfxPriority.Medium, now));   // ezgi atlanmaz, en cok kisilir
            src.volume = AudioLevels.Sfx * Mathf.Clamp01(gain) * crowd;
            LastSfxVolume = src.volume;
            src.Play();
            MarkVoice(src, now, SfxPriority.Medium);
            PlayedCount++;
            return true;
        }

        public void PlayNearMiss() => Play(SfxId.NearMiss);
        /// <summary>Fever basladi: kabaran yukselen akor + hafif parilti (~0,7 sn).</summary>
        public void PlayFeverStart() => Play(SfxId.FeverStart);
        /// <summary>Fever seviye atladi: tek parlak yukselen kademe (~0,4 sn). Baglama GameWiring'de.</summary>
        public void PlayFeverLevelUp() => Play(SfxId.FeverLevelUp);
        /// <summary>Fever bitti: yumusak inen sonme (~0,5 sn).</summary>
        public void PlayFeverEnd() => Play(SfxId.FeverEnd);
        public void PlayNewRecord() => Play(SfxId.NewRecord);
        public void PlayClick() => Play(SfxId.Click);

        /// <summary>Ses ac/kapa (tercih UiRoot.SoundEnabledChanged'dan gelir). Kapaliyken muzik de susar, konumu korunur.</summary>
        public void SetEnabled(bool enabled)
        {
            Build();
            _enabled = enabled;
            _music.mute = !enabled;
            if (!enabled)
            {
                foreach (var src in _pool) src.Stop();
            }
        }

        /// <summary>Ilk kullanici hareketinde cagrilir (WebGL): kilidi acar, muzigi baslatir. Tekrar cagrilabilir.</summary>
        public void Unlock()
        {
            Build();
            _locked = false;
            ApplyListenerPause();
            StartMusic(restart: false);
        }

        // ---- odak / gorunurluk ----
        // WebGL'de sekme gizlenince Unity ana dongusu durur ama tarayici sesi (Web Audio) calmaya devam eder;
        // birden cok sekme ust uste calar. Odak/gorunurluk kaybinda dinleyiciyi duraklatiriz. "Ses kapali"
        // tercihi (SetEnabled) ayri tutulur: donuste duraklatma kalkar, kapali ses kapali kalir.

        /// <summary>Unity: odak degisti (WebGL'de pencere odagi).</summary>
        public void OnApplicationFocus(bool hasFocus)
        {
            s_focusLost = !hasFocus;
            ApplyListenerPause();
        }

        /// <summary>Unity: uygulama duraklatildi/surduruldu.</summary>
        public void OnApplicationPause(bool paused)
        {
            s_appPaused = paused;
            ApplyListenerPause();
        }

        /// <summary>Sayfa betiginden (index.html, SendMessage): 1 = sayfa gorunur/odakta/sesi alabilir, 0 = degil.</summary>
        public void SetPageVisible(int visible)
        {
            s_pageHidden = visible == 0;
            ApplyListenerPause();
        }

        // Dinleyici duraklatmasinin tek sahibi: kilit ya da askiya alma varsa duraklat, ikisi de bittiyse birak.
        private void ApplyListenerPause()
        {
            if (!_built) return;
            if (_locked || IsSuspended)
            {
                AudioListener.pause = true;
                _listenerPausedByUs = true;
            }
            else if (_listenerPausedByUs)
            {
                AudioListener.pause = false;
                _listenerPausedByUs = false;
            }
        }

        // ---- olaylar ----

        private void HandleCoin(GameObject coin)
        {
            double now = Clock();
            bool played = false;
            // merdivende en cok 5, yaylanmada 2,5 nota/sn: fazlasi sessiz atlanir, basamak ilerlemez
            if (_coinChain.TryNote(now, out int step, out float gain)) played = PlayCoinNote(step, gain);
            PlayRequested?.Invoke(now, SfxId.Coin, 1f, played);
        }

        private void HandleShieldPicked(GameObject go) => PlayPowerUp(PowerUpKind.Invincible);
        private void HandleDoublePicked(GameObject go) => PlayPowerUp(PowerUpKind.CoinsDoubled);
        private void HandleJumpPicked(GameObject go) => PlayPowerUp(PowerUpKind.HighJump);
        private void HandleMagnetPicked(GameObject go) => PlayPowerUp(PowerUpKind.Magnet);
        private void HandleJumped() => Play(SfxId.Jump);
        private void HandleSlid() => Play(SfxId.Slide, SlidePitch);
        private void HandleLanded() => Play(SfxId.Jump, LandPitch);

        private void HandleGameOver()
        {
            _ducker.SetDucked(true);
            Play(SfxId.GameOver);
        }

        private void HandleGameStarted()
        {
            _ducker.Snap();
            _coinChain.Reset();
            ResetRepeatGate();
            StartMusic(restart: false);
        }

        private void HandleGameReset()
        {
            _ducker.Snap();
            _coinChain.Reset();
            ResetRepeatGate();
            StartMusic(restart: true);
        }

        // ---- yardimcilar ----

        private void ResetRepeatGate()
        {
            for (int i = 0; i < _hasLastPlay.Length; i++) _hasLastPlay[i] = false;
        }

        private AudioSource NextVoice()
        {
            for (int i = 0; i < SfxVoices; i++)
            {
                var candidate = _pool[(_nextVoice + i) % SfxVoices];
                if (!candidate.isPlaying)
                {
                    _nextVoice = (_nextVoice + i + 1) % SfxVoices;
                    return candidate;
                }
            }
            // hepsi mesgul: siradaki en eski sesin yerine gec
            var stolen = _pool[_nextVoice];
            _nextVoice = (_nextVoice + 1) % SfxVoices;
            return stolen;
        }

        private void StartMusic(bool restart)
        {
            if (!_built || _locked || _music == null || _music.clip == null) return;
            if (restart) _music.Stop();
            if (!_music.isPlaying) _music.Play();
        }
    }
}
