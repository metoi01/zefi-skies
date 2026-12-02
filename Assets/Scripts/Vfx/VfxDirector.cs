using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Efektlerin tek girisi. Olaylara OnEnable/OnDisable cifti abone olur (CollidedCoin,
    /// PlayerEvents.Jumped/Landed/Slid/SlideEnded/LaneChanged/Hit); Speed01, Fever01, ReducedMotion, CoinsDoubled,
    /// HighJumpActive dis ozellikler; NotifyNearMiss, NotifyLevelUp, NotifyPowerUp, NotifyShieldHit ve MagnetTrail
    /// disaridan cagrilir (guclendirici alimi GameWiring'den turu ve konumuyla gelir). Her parca QuadPool'dan gelir
    /// (en cok 80, kare basina yeni nesne yok). Kurulum: VfxDirector.Install(root, player, cam).
    ///
    /// ReducedMotion: hiz cizgisi, near-miss cizgisi, toz, Fever izi/patlamasi YOK; coin ve level-up tek
    /// hareketsiz kare; CameraJuice tum ofsetleri 0'lar. (Ses ve renk geri bildirimi baska katmanlarda kalir.)
    /// </summary>
    [DefaultExecutionOrder(100)] // CameraFollow (0) ve CameraJuice (50) sonrasi: parcaciklar guncel kamerayla hizalanir
    public sealed class VfxDirector : MonoBehaviour
    {
        /// <summary>Oyuncunun yolculuk hizi bu kadar kucukse (m/sn) kosu sayilmaz.</summary>
        public const float MinRunSpeed = 2f;

        /// <summary>true: LateUpdate kendi Tick'ini cagirir (testler false yapip Tick'i elle surer).</summary>
        public bool AutoTick = true;

        private Transform _player;
        private Camera _cam;
        private QuadPool _pool;
        private VfxContext _ctx;
        private CoinSparkle _coin;
        private DustPuff _dust;
        private SpeedLines _lines;
        private FeverTrail _fever;
        private LevelUpFlash _levelUp;
        private PowerUpBurst _burst;
        private FloatMarks _marks;
        private CameraJuice _juice;
        private Afterimage _after;
        private Bendrunner.Pufo.PufoRig _rig;   // HISS A: takla artillari icin (oyuncunun cocugu; yoksa artil yok)
        private FeverRibbon _ribbon;            // Fever gokkusagi koprusu (yere yatik serit)
        private PlayerController _pc;           // Fever seviyesi / yanip sonme (oyuncu nesnesinde; yoksa Fever01'den)
        private float _vy;          // oyuncunun dikey hizi (konum farkindan)
        private float _fallSpeed;   // havadayken en buyuk dusus hizi: inis siddeti

        private float _speed01;
        private float _fever01;
        private bool _reduced;

        private bool _subscribed;
        private bool _airborne;
        private bool _sliding;
        private bool _gliding;
        private StridePhase _glidePhase;

        /// <summary>Suzulurken iki bulut tutami arasi yol (m): 10..24 m/sn'de ~8..20 tutam/sn.</summary>
        public const float GlideStride = 1.2f;
        private int _lane = PlayerTuning.StartLaneIndex;
        private double _clock;
        private Vector3 _lastPlayerPos;
        private bool _hasLast;
        private float _worldSpeed;

        public QuadPool Pool => _pool;
        public FloatMarks Marks => _marks;

        /// <summary>Cift coin acik: coin parlamasi en buyuk basamakta + "x2" isareti.</summary>
        public bool CoinsDoubled { get; set; }

        /// <summary>Yuksek ziplama acik: ziplamada ayak halkasi.</summary>
        public bool HighJumpActive { get; set; }
        public CameraJuice Juice => _juice;
        public bool IsSetUp => _ctx != null;

        /// <summary>0..1 hiz: hiz cizgileri yogunlugu ve kamera FOV'u.</summary>
        public float Speed01
        {
            get => _speed01;
            set
            {
                _speed01 = Mathf.Clamp01(value);
                if (_lines != null) _lines.Speed01 = _speed01;
                if (_juice != null) _juice.Speed01 = _speed01;
            }
        }

        /// <summary>0..1 Fever karisimi (eski kurulum/test): 0,5 ustunde Fever seviye 1 sayilir (serit + baslangic halkasi).</summary>
        public float Fever01
        {
            get => _fever01;
            set => _fever01 = Mathf.Clamp01(value);
        }

        public bool ReducedMotion
        {
            get => _reduced;
            set
            {
                if (_reduced == value) return;
                _reduced = value;
                if (_ctx != null) _ctx.ReducedMotion = value;
                if (_juice != null) _juice.ReducedMotion = value;
                if (_marks != null) _marks.ReducedMotion = value;
                if (value && _pool != null) _pool.ReleaseAll();
            }
        }

        /// <summary>
        /// Kolay kurulum: root'un altinda "VfxDirector" nesnesi yaratir, kameraya CameraJuice ekler (yoksa)
        /// ve Setup'i cagirir. Kameraya CameraFollow yazmaya devam eder; CameraJuice yalniz FOV/donus ofseti yazar.
        /// </summary>
        public static VfxDirector Install(GameObject root, Transform player, Camera cam)
        {
            var go = new GameObject("VfxDirector");
            if (root != null) go.transform.SetParent(root.transform, false);
            var d = go.AddComponent<VfxDirector>();
            d.Setup(player, cam);
            return d;
        }

        public void Setup(Transform player, Camera cam)
        {
            if (_pool != null) { _pool.Dispose(); _pool = null; }
            _player = player;
            _cam = cam;
            _pool = new QuadPool(transform);
            _ctx = new VfxContext(_pool, cam) { ReducedMotion = _reduced };
            _coin = new CoinSparkle(_ctx);
            _dust = new DustPuff(_ctx);
            _lines = new SpeedLines(_ctx) { Speed01 = _speed01 };
            _fever = new FeverTrail(_ctx);
            _levelUp = new LevelUpFlash(_ctx);
            _burst = new PowerUpBurst(_ctx);
            _after = new Afterimage(_ctx);
            _rig = player != null ? player.GetComponentInChildren<Bendrunner.Pufo.PufoRig>(true) : null;
            _pc = player != null ? player.GetComponent<PlayerController>() : null;
            if (_ribbon == null) _ribbon = new FeverRibbon(transform);
            _ribbon.Reset();
            if (_marks == null) _marks = new FloatMarks(transform);
            _marks.ReducedMotion = _reduced;

            _juice = null;
            if (cam != null)
            {
                _juice = cam.GetComponent<CameraJuice>();
                if (_juice == null) _juice = cam.gameObject.AddComponent<CameraJuice>();
                _juice.Speed01 = _speed01;
                _juice.ReducedMotion = _reduced;
            }
            _hasLast = false;
        }

        private void OnEnable()
        {
            if (_subscribed) return;
            CollisionDetection.CollidedCoin += HandleCoin;
            PlayerEvents.Jumped += HandleJumped;
            PlayerEvents.Landed += HandleLanded;
            PlayerEvents.Slid += HandleSlid;
            PlayerEvents.SlideEnded += HandleSlideEnded;
            PlayerEvents.LaneChanged += HandleLane;
            PlayerEvents.Hit += HandleHit;
            FeverEvents.Bumped += HandleFeverBump;
            _subscribed = true;
        }

        private void OnDisable()
        {
            HideCoinsOverPufo(Feet, false);
            if (!_subscribed) return;
            CollisionDetection.CollidedCoin -= HandleCoin;
            PlayerEvents.Jumped -= HandleJumped;
            PlayerEvents.Landed -= HandleLanded;
            PlayerEvents.Slid -= HandleSlid;
            PlayerEvents.SlideEnded -= HandleSlideEnded;
            PlayerEvents.LaneChanged -= HandleLane;
            PlayerEvents.Hit -= HandleHit;
            FeverEvents.Bumped -= HandleFeverBump;
            _subscribed = false;
        }

        private void OnDestroy()
        {
            if (_pool != null) { _pool.Dispose(); _pool = null; }
            if (_ribbon != null) { _ribbon.Dispose(); _ribbon = null; }
            _ctx = null;
        }

        /// <summary>Fever gokkusagi seridi (test/izleme; Setup'tan once null).</summary>
        public FeverRibbon Ribbon => _ribbon;

        /// <summary>Son karede efektlerin kullandigi Fever seviyesi (0 = yok).</summary>
        public int FeverLevel { get; private set; }

        // Fever dokunulmazligi bir engeli yuttu: kucuk kamera durtusu (aura parlamasi FeverBoost'ta). Ceza yok.
        private void HandleFeverBump(Vector3 pos)
        {
            if (_juice != null) _juice.Nudge();
        }

        // Fever seviyesi: oyuncudaki FeverBoost'tan; yoksa (eski kurulum/test) Fever01 esigi seviye 1 sayilir.
        private int ReadFeverLevel()
        {
            // FeverBoost yalniz Playing'de ilerler: oyun sonunda son seviyede kalmasin (FeverBridge ile ayni kural).
            if (_pc != null && _pc.Fever.Level > 0 && GameLogic._gameState == GameLogic.GameState.Playing) return _pc.Fever.Level;
            return _fever01 > VfxMath.FeverThreshold ? 1 : 0;
        }

        // ---- disaridan cagrilanlar ----

        /// <summary>Near-miss: pos (engel kenari) civarinda krem "vuus" cizgisi.</summary>
        public void NotifyNearMiss(Vector3 pos)
        {
            if (_ctx == null || _reduced) return;
            _lines.WorldSpeed = _worldSpeed;
            _lines.PlayNearMissStreak(pos);
        }

        /// <summary>Hiz kilometre tasi: pos (Pufo) cevresinde halka + parilti.</summary>
        public void NotifyLevelUp(Vector3 pos)
        {
            if (_ctx == null) return;
            _levelUp.Play(pos, _worldSpeed);
        }

        /// <summary>
        /// Puf suzulme: on iken Pufo'nun altindan arkaya yavas suzulen kucuk bulut tutamlari (yol fazli, zamanlayici
        /// yok); acilista pos (Pufo govdesi) cevresinde minik halka. ReducedMotion'da hicbiri.
        /// </summary>
        public void NotifyGlide(bool on, Vector3 pos)
        {
            bool was = _gliding;
            _gliding = on;
            if (_juice != null) _juice.Gliding = on;
            _glidePhase.Reset();
            if (!on || was || _ctx == null || _reduced) return;
            VfxShapes.Ring(_ctx, VfxTag.Dust, pos, _ctx.CamRight, _ctx.CamUp, 6, 3.5f, Palette.CloudLight, 4f, 3.5f, 2.2f,
                new Vector3(0f, 0f, _worldSpeed * 0.8f), -0.5f);
        }

        public bool IsGliding => _gliding;

        /// <summary>Guclendirici alindi: pos'ta tur renginde halka + kivilcim. Uretilen kare sayisi.</summary>
        public int NotifyPowerUp(PowerUpKind kind, Vector3 pos)
        {
            if (_ctx == null) return 0;
            return _burst.Pickup(kind, pos, _worldSpeed);
        }

        /// <summary>Kalkan bir engeli yuttu: Pufo cevresinde krem halka + kucuk kamera durtusu.</summary>
        public int NotifyShieldHit(Vector3 pos)
        {
            if (_ctx == null) return 0;
            if (_juice != null) _juice.Nudge();
            return _burst.ShieldHit(pos, _worldSpeed);
        }

        /// <summary>Miknatisla cekilen coin'in izi (yer varsa minik nokta).</summary>
        public bool MagnetTrail(Vector3 pos)
        {
            return _ctx != null && _burst.Trail(pos);
        }

        private float BodyWorldSize()
        {
            return 2f * Bendrunner.Pufo.PufoTuning.BodyHalfXZ * (_rig != null ? _rig.transform.lossyScale.x : 1f);
        }

        /// <summary>Takla artillari icin rig (Setup oyuncunun cocugunda arar; test elle verebilir).</summary>
        public Bendrunner.Pufo.PufoRig Rig
        {
            get => _rig;
            set => _rig = value;
        }

        private void EmitGlide(Vector3 feet, float dt)
        {
            int steps = _glidePhase.Advance(_worldSpeed * dt, GlideStride);
            if (steps > 2) steps = 2;
            for (int i = 0; i < steps; i++)
            {
                if (!_ctx.AmbientHasRoom) break;
                Vector3 p = feet + new Vector3(_ctx.Signed(0.45f), 0.2f + _ctx.Rng.Range(0f, 0.3f), -0.4f);
                Vector3 v = new Vector3(_ctx.Rng.Signed() * 0.5f, _ctx.Rng.Range(-0.9f, -0.3f), _worldSpeed * 0.9f);
                Color32 c = _ctx.Rng.Next01() < 0.6f ? Palette.CloudLight : Palette.CloudBase;
                _ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, c, 5f, 3.2f, 0f, 2.5f);
            }
        }

        // ---- olay isleyicileri ----

        private Vector3 Feet => _player != null ? _player.position : Vector3.zero;

        private void HandleCoin(GameObject coin)
        {
            if (_ctx == null || coin == null) return;
            Vector3 pos = coin.transform.position;
            if (SlidePose)
            {
                // Kayma pozunda yalniz Pufo cevresine dusen parilti kareleri atlanir; zincir (basamak/ses) ve "x2" isareti kalir
                _coin.Register(_clock);
                if (CoinsDoubled && _marks != null) _marks.Spawn(_ctx.TowardCamera(pos + Vector3.up * 0.7f, 0.6f), _worldSpeed);
                return;
            }
            if (!CoinsDoubled)
            {
                _coin.Play(pos, _clock);
                return;
            }
            // Cift coin: zincirden bagimsiz en buyuk (altin) basamak + yukari suzulen "x2".
            _coin.Play(pos, _clock);
            _coin.PlayStep(pos, CoinSparkleLogic.Steps - 1);
            if (_marks != null) _marks.Spawn(_ctx.TowardCamera(pos + Vector3.up * 0.7f, 0.6f), _worldSpeed);
        }

        private void HandleJumped()
        {
            _airborne = true;
            _fallSpeed = 0f;
            if (_after != null) _after.Reset();
            if (_ctx == null || _reduced) return;
            if (!SlidePose) _dust.TakeOff(Feet, _worldSpeed, HighJumpActive); // kaymadan ziplama: govde cevresine toz karesi yok
            if (HighJumpActive) _burst.JumpRingAt(Feet, _worldSpeed);       // yuksek ziplama halkasi (guclendirici bilgisi) kalir
        }

        private void HandleLanded()
        {
            _airborne = false;
            _gliding = false;
            float intensity = VfxTuning.LandIntensity01(_fallSpeed);
            _fallSpeed = 0f;
            if (_juice != null) _juice.Gliding = false;
            if (_ctx == null || _reduced) return;
            if (SlidePose) { if (_juice != null) _juice.Land(intensity); return; } // dalistan inis: kare halka yok (temas seridi gelir)
            _dust.Landing(Feet, _worldSpeed, intensity);
            if (_juice != null) _juice.Land(intensity);
        }

        /// <summary>Son inisin siddeti icin olculen dusus hizi (m/sn; havadayken guncellenir).</summary>
        public float FallSpeed => _fallSpeed;

        // Kayma: temas tozu dalisin karin ustu poza DEGDIGI anda (rig temas sayaci; ~0,1 sn sonra). Rig yoksa
        // (rigsiz kurulum) eski davranis: egilme aninda.
        private int _slideContactsSeen;

        /// <summary>Kayma pozunda govde cevresindeki karelerin sonum frekansi (rad/sn): ~0,1 sn'de 1 pikselin altina.</summary>
        public const float SlideClearOmega = 25f;

        /// <summary>Kayma pozunda kare parcacik olmayan bolge (ayaga gore): Pufo sinir kutusu + 0,6 m (zemin dahil, kamera tarafi).</summary>
        public static readonly Vector3 ClearBoxCenter = new Vector3(0f, 0.75f, -0.2f);
        public static readonly Vector3 ClearBoxHalf = new Vector3(1.25f, 1.35f, 1.6f);

        private void HandleSlid()
        {
            _sliding = true;
            if (_pool != null) _pool.ReleaseSquaresInBox(Feet + ClearBoxCenter, ClearBoxHalf);
            if (_rig != null) _slideContactsSeen = _rig.SlideContacts;
        }

        /// <summary>
        /// Kayma pozu (egilme suruyor, havada dalis ya da kalkis dogrulmasi suruyor: cene yayi): Pufo cevresine kare parcacik
        /// cikmaz (coin parlamasi, Fever izi, artil, kosu/ziplama/inis/serit tozu); toz yalniz zemin seridi.
        /// </summary>
        public bool SlidePose => _sliding || (_rig != null && (_rig.SlidePhase == Bendrunner.Pufo.PufoSlidePhase.Dive || _rig.Chin01 > SlidePoseChin));

        /// <summary>Cene yayi bu esigin ustundeyken (kalkis dogrulmasi) kayma pozu sayilir.</summary>
        public const float SlidePoseChin = 0.05f;

        // Kayma aninda Pufo'nun ekran kutusuna giren coin'ler cizilmez (toplanma aninda disk govdenin onunde kaliyordu;
        // gecilmis coin kameraya yakinken Pufo'yu ortuyordu). Kutudan cikinca ya da kayma bitince geri acilir. Yer ayirmaz.
        private const int MaxHiddenCoins = 8;
        private readonly Renderer[] _hiddenCoins = new Renderer[MaxHiddenCoins * 2];
        private int _hiddenCount;
        private static readonly Collider[] CoinBuffer = new Collider[16];
        private static readonly System.Collections.Generic.List<Renderer> RendererBuffer = new System.Collections.Generic.List<Renderer>(4);

        /// <summary>Kayma sirasinda gizlenen coin renderer sayisi (test).</summary>
        public int HiddenCoinRenderers => _hiddenCount;

        private void HideCoinsOverPufo(Vector3 feet, bool on)
        {
            if (on) ComputePufoScreenRect();
            // once: kutu disina cikan ya da kayma bitince hepsini geri ac
            for (int i = _hiddenCount - 1; i >= 0; i--)
            {
                Renderer r = _hiddenCoins[i];
                bool keep = on && r != null && r.gameObject.activeInHierarchy && OverlapsPufoOnScreen(r.transform.position);
                if (keep) continue;
                if (r != null) r.forceRenderingOff = false;
                _hiddenCoins[i] = _hiddenCoins[_hiddenCount - 1];
                _hiddenCoins[_hiddenCount - 1] = null;
                _hiddenCount--;
            }
            if (!on) return;
            ComputePufoScreenRect();
            int n = Physics.OverlapBoxNonAlloc(feet + CoinBoxCenter, CoinBoxHalf, CoinBuffer, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                Collider c = CoinBuffer[i];
                if (c == null || !c.CompareTag("Coin") || !OverlapsPufoOnScreen(c.transform.position)) continue;
                c.GetComponentsInChildren(false, RendererBuffer);
                for (int k = 0; k < RendererBuffer.Count && _hiddenCount < _hiddenCoins.Length; k++)
                {
                    Renderer r = RendererBuffer[k];
                    if (r.forceRenderingOff) continue;
                    r.forceRenderingOff = true;
                    _hiddenCoins[_hiddenCount++] = r;
                }
            }
            RendererBuffer.Clear();
        }

        /// <summary>Aday coin kutusu (ayaga gore): kameraya dogru 2,5 m, ileri 6,5 m. Gizleme olcutu ekran ortusmesi.</summary>
        public static readonly Vector3 CoinBoxCenter = new Vector3(0f, 1.0f, 2.0f);
        public static readonly Vector3 CoinBoxHalf = new Vector3(1.5f, 1.5f, 4.5f);

        /// <summary>Coin yaricapi (m) ve Pufo ekran kutusu yari olculeri (govde merkezine gore, kamera sag/yukari, m).</summary>
        private const float CoinRadius = 0.5f;
        private static readonly Vector2 PufoHalf = new Vector2(0.75f, 0.65f);
        private Rect _pufoScreen;

        private void ComputePufoScreenRect()
        {
            if (_cam == null || _rig == null) { _pufoScreen = Rect.zero; return; }
            _pufoScreen = ScreenRect(_rig.BodyCenter, PufoHalf.x, PufoHalf.y);
        }

        // Dunya noktasi +- (sag, yukari) yari olcu: kamera goruntusundeki (viewport) dikdortgen
        private Rect ScreenRect(Vector3 c, float hx, float hy)
        {
            Transform ct = _cam.transform;
            Vector3 a = _cam.WorldToViewportPoint(c - ct.right * hx - ct.up * hy);
            Vector3 b = _cam.WorldToViewportPoint(c + ct.right * hx + ct.up * hy);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private bool OverlapsPufoOnScreen(Vector3 coin)
        {
            if (_cam == null || _pufoScreen.width <= 0f) return false;
            if (Vector3.Dot(coin - _cam.transform.position, _cam.transform.forward) <= 0f) return false;
            return ScreenRect(coin, CoinRadius, CoinRadius).Overlaps(_pufoScreen);
        }

        private void HandleSlideEnded()
        {
            bool was = _sliding;
            _sliding = false;
            if (!was || _ctx == null || _reduced || _airborne) return;
            // kalkis: toz yok (Pufo cevresinde kare/nokta yok)
        }

        private void HandleLane(int lane)
        {
            int dir = lane > _lane ? 1 : (lane < _lane ? -1 : 0);
            _lane = lane;
            if (_ctx == null || _reduced || dir == 0 || SlidePose) return;
            _dust.LaneChange(Feet, dir, _worldSpeed);
        }

        private void HandleHit()
        {
            _gliding = false;
            if (_juice != null) _juice.Gliding = false;
            if (_ctx == null || _reduced) return;
            Vector3 c = Feet + Vector3.up;
            VfxShapes.Ring(_ctx, VfxTag.Impact, c, _ctx.CamRight, _ctx.CamUp, 8, 3.2f, Palette.CloudShade, 3f, 4.5f, 4f, Vector3.zero, -2f);
        }

        // ---- kare ----

        private void LateUpdate()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        /// <summary>Bir efekt adimi: oyuncu hizini kestirir, surekli efektleri uretir, havuzu ilerletir.</summary>
        public void Tick(float dt)
        {
            if (_ctx == null || !(dt > 0f)) return;
            _clock += dt;

            // Oyuncunun ileri hizi: konum farkindan (yeniden baslatmada ters sicrama 0'a kirpilir).
            Vector3 p = Feet;
            if (_hasLast) _worldSpeed = Mathf.Clamp((p.z - _lastPlayerPos.z) / dt, 0f, 40f);
            _vy = _hasLast ? Mathf.Clamp((p.y - _lastPlayerPos.y) / dt, -40f, 40f) : 0f;
            if (_airborne) _fallSpeed = Mathf.Max(_fallSpeed, -_vy);
            _lastPlayerPos = p;
            _hasLast = true;

            HideCoinsOverPufo(p, _rig != null && SlidePose); // hareketi azaltta da (hareket degil, cizim)

            // Fever Boost: seviye efektlere (iz yogunlugu, serit boyu, kamera FOV payi); serit hareketi azaltta da (iz VAR).
            int feverLevel = ReadFeverLevel();
            FeverLevel = feverLevel;
            float fever01 = Mathf.Max(_fever01, feverLevel > 0 ? 1f : 0f);
            if (_juice != null) _juice.FeverLevel = feverLevel;
            if (_ribbon != null)
                _ribbon.Tick(p, _rig != null ? _rig.GroundWorldY : p.y, feverLevel, _pc != null ? _pc.Fever.Blink01 : 1f, dt, _reduced);

            if (!_reduced)
            {
                bool running = _worldSpeed > MinRunSpeed;

                _lines.Speed01 = _speed01;
                _lines.WorldSpeed = _worldSpeed;
                if (running) _lines.Tick(dt); else _lines.Reset();

                if (running && _gliding) EmitGlide(p, dt);

                // Takla artillari (en cok VfxTuning.AfterimageMax; rig yoksa yok)
                if (_rig != null && _rig.isActiveAndEnabled)
                {
                    // kayma pozunda artil yok (govde cevresinde kare/kopya gorunmesin)
                    _after.Tick(_rig.BodyCenter, SlidePose ? 0f : _rig.FlipSpeed, BodyWorldSize(), _worldSpeed, dt);
                    // kayma pozunda Pufo'nun ustunde/onunde (kamera tarafi) kalan kareler hizla soner (kaymadan hemen once
                    // toplanan coin parlamasi, Fever izi): olcum kutusuyla ayni bolge
                    // kayma pozunda Pufo cevresindeki kareler (onceden kalan coin parlamasi, Fever izi) hemen biter: gercekten 0
                    if (SlidePose) _pool.ReleaseSquaresInBox(p + ClearBoxCenter, ClearBoxHalf);
                    if (_rig.SlidePhase == Bendrunner.Pufo.PufoSlidePhase.Dive)
                    {
                        // havada dalis: Pufo'nun altinda yere kadar (kalkis tozu benekleri) de kare yok
                        float g = _rig.GroundWorldY;
                        float hy = 0.5f * Mathf.Max(0f, p.y - g) + 1.0f;
                        _pool.ReleaseSquaresInBox(new Vector3(p.x, g + hy - 0.2f, p.z - 0.2f), new Vector3(ClearBoxHalf.x, hy, ClearBoxHalf.z));
                    }
                    if (_rig.SlideContacts != _slideContactsSeen)
                    {
                        _slideContactsSeen = _rig.SlideContacts;
                        // temas: toz yok; temas hissi rig jolesinden ve kamera durtusunden
                    }
                }

                if (running && !_airborne)
                {
                    // kayma izi govde yere degdikten sonra (rig karin ustu evresi); rigsiz kurulumda egilme boyunca
                    // kaymada zemin izi yok (arkadan bakan kamerada ileri uzanan ince serit noktaya iniyordu:
                    // "kare" gibi okunuyordu). Kalkis dogrulmasinda kosu tozu (kare) da yok.
                    if (!_sliding && !SlidePose) _dust.Run(p, _worldSpeed, dt);
                }

                // kayma pozunda Fever baslangic halkasi yok (kareler govde hizasinda cikip ustune dusuyordu); surekli iz karesi yok
                if (_fever.UpdateEdge(fever01) && !SlidePose) _fever.PlayBurst(p + Vector3.up, _worldSpeed);
            }
            else
            {
                _fever.UpdateEdge(0f);
            }

            _pool.Tick(dt, _cam);
            if (_marks != null) _marks.Tick(dt, _cam, _worldSpeed);
        }
    }
}
