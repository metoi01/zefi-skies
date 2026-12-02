using System;
using System.Collections.Generic;
using Bendrunner;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Motion;
using Bendrunner.World;
using UnityEngine;

/// <summary>
/// Oyuncu hareketi. Yanal: LaneMotor (yay; kuyruk; yarida yon degistirme). Dikey: yercekimi + ziplama tamponu
/// (yukseklik kurali), coyote (dusus mesafesi), havada egilme dalisi (surekli ivme). Zamanlayici yok.
/// Dunya cesitliligi: SpringPad/Ramp dikey firlatir (suzulme o ucusta kapali: hava penceresi kesin),
/// BoostPad hiz carpanina durtu verir (SoftSlowHeavy yayiyla 1'e doner; kosu hizi &gt; 20 ise vermez), Gap ustunde
/// zemin yok: y &lt; GapFallY'de GapFall olayi ve bulut agi ayni seritte geri firlatir. Her engel trigger girisinde
/// ObstacleContact (onceki konum, engel kutusu, tur, yanal hizlar); sonucu (Crash/Stumble) burada verilmez.
/// </summary>
public class PlayerController : MonoBehaviour
{
    public GameObject player;

    public float forwardSpeed = PlayerTuning.MinSpeed;

    /// <summary>Hiz carpani (1 = egri hizi). Testler kullanir; sersemleme carpani (Stumble.SpeedFactor) ayrica carpilir.</summary>
    public float SpeedFactor = 1f;

    /// <summary>
    /// Sersemleme + ikinci sans kurallari (saf cekirdek). CollisionDetection carpismayi buna verir; burada her
    /// Playing karesinde ilerler (toparlanma, dokunulmazlik, 0,65 -&gt; 1 hiz yayi), yeniden baslatmada sifirlanir.
    /// </summary>
    public Bendrunner.Core.Chase.StumbleState Stumble { get; } = new Bendrunner.Core.Chase.StumbleState();

    /// <summary>Dokunulmazlik konturu dalgasi: her Playing karesinde Pufo konturuna yazilir.</summary>
    public Bendrunner.Core.Chase.InvulnerableGlow Glow { get; } = new Bendrunner.Core.Chase.InvulnerableGlow();

    /// <summary>Fever Boost (hiz yayi, dokunulmazlik, Gap koprusu, bitis uyarisi): her Playing karesinde ilerler.</summary>
    public Bendrunner.Fever.FeverBoost Fever { get; } = new Bendrunner.Fever.FeverBoost();
    // ESKI ALAN, KULLANILMAZ: sahnede 500 yazili; hiz tavani PlayerTuning.MaxSpeedCap (24).
    // Genel alan, serilestirilmis sahne verisi bozulmasin diye duruyor.
    public float maxSpeed;
    public float sidewaysSpeed = 2f;
    public float laneDistance = 4;

    /// <summary>
    /// Zemin seviyesi (ayaklarin y'si). Varsayilan eski deger (PlayerTuning.GroundY = 1); yeni yol y = 0'da
    /// oldugu icin oyun sahnesi (SceneBuilder) bunu 0 yapar. Oyuncu transform.y'si bunun altina inmez.
    /// </summary>
    public float groundY = PlayerTuning.GroundY;

    /// <summary>
    /// Yer yuksekligi alani (vagon guverteleri, bolum 1B; WorldStreamer besler). null: zemin hep groundY (eski davranis
    /// birebir). Doluysa her kare zemin = groundY + Ground.HeightAt(x, zSonra); fizik collider'i yok, analitik.
    /// </summary>
    public GroundField Ground;

    /// <summary>Bu karenin zemini (ayak y'si): groundY + Ground.HeightAt(x, zSonra). Ground null iken groundY.</summary>
    public float FloorY { get { return _floorValid ? _floorY : groundY; } }

    private float _floorY;
    private bool _floorValid;
    private bool _onFloor;       // onceki karede zemine oturdu (asagi yapisma yalniz bundan sonra)
    private bool _ledgeFall;     // guverte ucundan/yanindan dusus: ziplama degil ama suzulme serbest
    private bool _wallContact;   // vagon yan duvarina yaslaniyor (ilk karede temas sayildi; ayrilinca sifirlanir)
    private bool _wallContactFrame;
    // Kabul edilmis yandan giris (govde kolona rampa ayagindan ya da guverte ustu hizasindan degdi): bu guverteye zemin verilir.
    private bool _entryActive;
    private int _entryLane;
    private float _entryZStart;

    private LaneMotor _lane;

    public float _initialSpeed;
    public float _verticalVelocity;
    private bool _isJumping;
    private CharacterController _characterController;

    private float _jumpForceMultiplier = 1f;
    private bool _boostedJump;   // bu ziplama yuksek ziplama guclendiricisiyle basladi (tepe sinirli, hafif yercekimi)

    private readonly DifficultyCurve _speedCurve =
        new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);

    // Egilme
    private bool _isSliding;
    private bool _slideQueued;   // havadayken Slide: inince egilir
    private bool _diving;        // havada egilme: ek asagi ivme (inince biter)
    private bool _jumpQueued;    // ziplama tamponu: inince hemen zipla
    private float _lastGroundY;  // son yerde olunan y (coyote dusus mesafesi icin)
    private float _slideTimer;
    private bool _airborne;      // Landed yalniz havadan inisten sonra atilir
    private static readonly Collider[] HeadBuffer = new Collider[8];

    // Puf suzulme
    private bool _isGliding;
    private bool _glideUsed;     // bu ziplamada suzuldu; yalniz INIS (ve yeniden baslatma) sifirlar
    private float _glideTimer;

    // Dunya cesitliligi
    private Vector3 _prevPos;                // bu karenin hareketinden onceki ayak noktasi
    // Kare-basi konumlarinin MESAFE tabanli halkasi: govde HistoryStep kadar yol alinca kayit (kare hizindan bagimsiz;
    // 48 x 0,05 = en az 2,4 m geriye). Trigger girisi fizik adiminda 0,3-0,55 m gec bildirilebilir (olculdu);
    // temasin prevPos'u kutuya henuz degmeyen en yeni kayittir.
    private const int PosHistory = 48;
    private const float HistoryStep = 0.05f;
    private readonly Vector3[] _history = new Vector3[PosHistory];
    private int _historyHead;
    private bool _overGap;                   // merkezin altinda Gap algilayicisi var: zemin yok
    private bool _inHole;                    // Gap ustunde yol seviyesinin altina indi; yere inince sifirlanir
    private bool _gapFallen;                 // bu dususte GapFall verildi; yere inince sifirlanir
    private bool _bounceFlight;              // bulut agi firlatma ucusu (iniste biter): bu ucusta dalis yok
    // Gorsel (Pufo) yuzey kaldirmasi: rampa/yastik ustunde model yuzeyin uzerinde. Yuzey yukari iterken temas (aninda),
    // ayrilinca yayla iner. His "hafif, cevik" = LightSnappy. Fizik (ayak y'si) degismez.
    private readonly Spring _lift = SpringPresets.Create(SpringPreset.LightSnappy);
    private float _liftTarget;
    private Transform _visual;
    private Bendrunner.Pufo.PufoRig _pufo;
    /// <summary>Bu kadar (m) altindaki kaldirma artisi temas (aninda; yukari kare adimi <= 0,2); ustu yayla.</summary>
    private const float LiftContactStep = 0.19f;
    /// <summary>Yastiga bu kadar (m) onceden gorsel olarak basamak gibi yukselinir (mesafe; sure yok).</summary>
    private const float PadApproachMeters = 2f;
    /// <summary>Yastik ust yuzunun serit merkezinden yanal yari genisligi (m; gorsel disk ~1 m): bunun icinde tam yukseklik.</summary>
    private const float PadSideHalf = 0.9f;
    private float _surfaceUnder;
    private int _lastLaunchId = -1;          // ayni yastik/rampa ikinci kez firlatmaz
    private int _lastBoostId = -1;
    // Hiz durtusu: carpan = 1 + deger. His "yumusak, agir" = SoftSlowHeavy (m 3, k 224, c 45; zeta 0,87).
    private readonly Spring _boost = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
    private float _boostHoldUntilZ = float.NegativeInfinity; // bu z'ye dek carpan hedefi 1,3 (coin koridoru)
    private static readonly Collider[] SenseBuffer = new Collider[16];
    private static readonly Vector3 GapProbeHalf = new Vector3(0.05f, 0.15f, 0.05f);

    /// <summary>Koşu süresi (sn); Playing/OnGameReset'te sıfırlanır, yalnız Playing durumunda ilerler.</summary>
    public float RunSeconds { get; private set; }

    /// <summary>0..1: (hız - min) / (tavan - min).</summary>
    public float Speed01
    {
        get { return Mathf.Clamp01((forwardSpeed - PlayerTuning.MinSpeed) / (PlayerTuning.MaxSpeedCap - PlayerTuning.MinSpeed)); }
    }

    public bool IsSliding { get { return _isSliding; } }

    /// <summary>Bu karenin hareketinden onceki ayak noktasi (StrikeClassifier prevPos).</summary>
    public Vector3 PrevPosition { get { return _prevPos; } }

    /// <summary>Hiz carpani (BoostPad durtusu): 1 + yay degeri.</summary>
    public float SpeedMultiplier { get { return 1f + _boost.Value; } }

    /// <summary>Oyuncu merkezinin altinda yol yok (Gap).</summary>
    public bool IsOverGap { get { return _overGap; } }

    // ---- Yanal akis API'si (Pufo ve digerleri icin; salt okunur) ----

    private LaneMotor Lane
    {
        get
        {
            if (_lane == null)
            {
                _lane = LaneMotor.FromTuning(laneDistance, PlayerTuning.StartLaneIndex);
                if (player != null) _lane.SyncTo(player.transform.position.x);
            }
            return _lane;
        }
    }

    /// <summary>Yanal hiz (m/sn, + sag).</summary>
    public float LateralVelocity { get { return Lane.Velocity; } }

    /// <summary>Yanal konum, orta seride gore serit birimiyle: -1 sol serit, 0 orta, +1 sag; aradaki degerler gecis.</summary>
    public float LateralOffset01
    {
        get
        {
            float mid = 0.5f * (Lane.CenterX(0) + Lane.CenterX(PlayerTuning.MaxLaneIndex));
            return laneDistance > 0f ? Mathf.Clamp((Lane.X - mid) / laneDistance, -1f, 1f) : 0f;
        }
    }

    /// <summary>Varilacak serit (bekleyen komutlar dahil) 0..MaxLaneIndex. LaneChanged bunu yayar.</summary>
    public int LaneTarget { get { return Lane.FinalLane; } }

    /// <summary>Varilacak seridin x'i (kamera on-takibi icin).</summary>
    public float LaneTargetX { get { return Lane.FinalX; } }

    /// <summary>Serit degisimi suruyor (bekleyen komut var ya da govde yerlesmedi).</summary>
    public bool IsLaneChanging { get { return Lane.IsMoving; } }

    /// <summary>Ziplama tamponda: inince hemen ziplayacak.</summary>
    public bool IsJumpBuffered { get { return _jumpQueued; } }

    /// <summary>Ziplama kuvveti carpani (yuksek ziplama guclendiricisinde > 1). Salt okunur.</summary>
    public float JumpForceMultiplier { get { return _jumpForceMultiplier; } }

    /// <summary>Puf suzulme suruyor (dususte ziplama tusu/parmak basili).</summary>
    public bool IsGliding { get { return _isGliding; } }

    /// <summary>Kalan suzulme payi 0..1: suzulurken kalan sure orani; bu ziplamada kullanildiysa 0, yoksa 1.</summary>
    public float GlideRemaining01
    {
        get
        {
            if (_isGliding) return Mathf.Clamp01(_glideTimer / PlayerTuning.GlideMaxSeconds);
            return _glideUsed ? 0f : 1f;
        }
    }

    private void OnEnable()
    {
        InputManager.ArrowClicked += LaneChange;
        InputManager.OnJumpTriggered += Jump;
        InputManager.OnSlideTriggered += Slide;
        GameLogic.OnGameStarted += Playing;
        GameLogic.Playing += Playing;
        GameLogic.OnGameReset += PrepareScene;
        PlayerEvents.Hit += EndGlide;
        CollisionDetection.CollidedCoin += HandleStumbleCoin;
    }

    private void OnDisable()
    {
        InputManager.ArrowClicked -= LaneChange;
        InputManager.OnJumpTriggered -= Jump;
        InputManager.OnSlideTriggered -= Slide;
        GameLogic.OnGameStarted -= Playing;
        GameLogic.Playing -= Playing;
        GameLogic.OnGameReset -= PrepareScene;
        PlayerEvents.Hit -= EndGlide;
        CollisionDetection.CollidedCoin -= HandleStumbleCoin;
    }

    private void Start()
    {
        _initialSpeed = PlayerTuning.MinSpeed;
        forwardSpeed = _initialSpeed;
        _characterController = player.GetComponent<CharacterController>();
        if (_characterController == null)
        {
            _characterController = player.AddComponent<CharacterController>();
        }

        _characterController.radius = PlayerTuning.Radius;
        SetStanding();
        _characterController.slopeLimit = PlayerTuning.SlopeLimit;
        _characterController.stepOffset = PlayerTuning.StepOffset;
        _lastGroundY = player.transform.position.y;
        Lane.SyncTo(player.transform.position.x);
        _prevPos = player.transform.position;
        ResetHistory();
    }

    private void LaneChange(int direction)
    {
        if (GameLogic._gameState == GameLogic.GameState.Playing)
        {
            // Komut AYNI karede yayin hedefine (ya da kuyruga) yazilir; olay hemen (ses/gorsel gecikmesiz).
            int previous = Lane.FinalLane;
            Lane.Command(direction);
            if (Lane.FinalLane != previous)
            {
                PlayerEvents.RaiseLaneChanged(Lane.FinalLane);
            }
        }
    }

    private void Jump()
    {
        if (GameLogic._gameState != GameLogic.GameState.Playing || player == null) return;

        float y = player.transform.position.y;
        JumpDecision d = ActionRules.Jump(
            onGround: !_airborne && !_isJumping,
            inJump: _isJumping,
            verticalVelocity: _verticalVelocity,
            heightAboveGround: y - FloorY,
            dropSinceGround: _lastGroundY - y);

        if (d == JumpDecision.Buffer)
        {
            // Son istek kazanir: bekleyen egilme iptal (dalis suruyorsa daha cabuk iner, sonra ziplar).
            _jumpQueued = true;
            _slideQueued = false;
            return;
        }
        if (d == JumpDecision.JumpNow) DoJump();
    }

    private void DoJump()
    {
        // Egilirken Jump egilmeyi iptal eder; ustte engel varsa kalkilamaz, ziplama da olmaz.
        if (_isSliding)
        {
            if (IsHeadBlocked()) return;
            EndSlide();
        }
        _slideQueued = false;
        _jumpQueued = false;
        _diving = false;

        _boostedJump = _jumpForceMultiplier > 1f;
        _verticalVelocity = _boostedJump ? HighJumpVelocity() : PlayerTuning.BaseJumpForce * _jumpForceMultiplier;
        _isJumping = true;
        _airborne = true;
        PlayerEvents.RaiseJumped();
    }

    private void Slide()
    {
        if (GameLogic._gameState != GameLogic.GameState.Playing) return;

        if (_isSliding)
        {
            // Egilirken yeniden egilme: sure tazelenir (kalkip yeniden cokme titremesi yok).
            _slideTimer = PlayerTuning.SlideSeconds;
            return;
        }
        if (_slideQueued) return;

        if (_airborne && (_inHole || _bounceFlight))
        {
            // Delikte ya da bulut agi ucusunda dalis yok: firlatmayi ezip ayni bosluga yeniden (dusuk hizda) dusuruyordu.
            // Egilme yalniz siraya girer, yere inince baslar.
            _slideQueued = true;
            _jumpQueued = false;
            return;
        }
        if (_airborne)
        {
            // Hizli inis, sonra egil: suzulme biter, ek asagi ivme (hiz surekli), inince StartSlide.
            EndGlide();
            _diving = true;
            _slideQueued = true;
            _jumpQueued = false;
            return;
        }
        StartSlide();
    }

    void Update()
    {
        if (GameLogic._gameState == GameLogic.GameState.Playing)
        {
            Vector3 moveVector = Vector3.zero;
            _prevPos = player.transform.position;
            if ((_prevPos - _history[_historyHead]).sqrMagnitude >= HistoryStep * HistoryStep)
            {
                _historyHead = (_historyHead + 1) % PosHistory;
                _history[_historyHead] = _prevPos;
            }
            SenseWorld(_prevPos);

            // Sersemleme: toparlanma ve dokunulmazlik ilerler, hiz carpani yayla 1'e doner.
            if (Stumble.Tick(Time.deltaTime)) PlayerEvents.RaiseRecovered();
            bool reducedMotion = MotionSettings.ReducedMotion || (_pufo != null && _pufo.ReducedMotion);
            float glow = Glow.Tick(Stumble.IsInvulnerable, Time.deltaTime, reducedMotion);
            Fever.Tick(Time.deltaTime, reducedMotion, _airborne || _isSliding || _diving); // kuyruk: havada/eylemde yere inene dek
            if (_pufo != null) _pufo.SetOutlineGlow(glow);

            // BoostPad: coin koridoru boyunca (mesafe) carpan hedefi BoostFactor - 1'de tutulur, sonra yay 0'a birakir.
            float boostTarget = _prevPos.z < _boostHoldUntilZ ? PlayerTuning.BoostFactor - 1f : 0f;
            forwardSpeed = Fever.ApplySpeed(
                _speedCurve.Speed(RunSeconds) * SpeedFactor * Stumble.SpeedFactor * (1f + _boost.Step(boostTarget, Time.deltaTime)),
                _speedCurve.Speed(RunSeconds));
            moveVector += Vector3.forward * (forwardSpeed * Time.deltaTime);

            // Yanal: yay (LaneMotor). Gercek konum modelden ayrildiysa (yan carpma) govde oraya oturur.
            Lane.SyncTo(player.transform.position.x);
            float laneV0 = Lane.Velocity;
            float xPosition = Lane.Step(Time.deltaTime);
            moveVector.x = xPosition - player.transform.position.x;

            float y0 = player.transform.position.y;
            // Vagon yan duvari analitik (tetikleyicinin fizik adimi gecikmesine guvenilmez): govde duvarda durur, kaynak seride itilir.
            _wallContactFrame = false;
            if (Ground != null && SideWall(ref xPosition, laneV0, Lane.Velocity, Time.deltaTime, _prevPos.z, _prevPos.z + moveVector.z, y0))
                moveVector.x = xPosition - player.transform.position.x;
            if (!_wallContactFrame) _wallContact = false;
            // Rampa egimi kadar kare adimi (zemin bu kadar degisirse yuzeyde kalinir; fazlasi duvar ya da ucurum).
            float deckStep = Mathf.Abs(moveVector.z) * PlayerTuning.DeckStickSlope * PlayerTuning.DeckStepSlack + PlayerTuning.DeckStepPad;
            float floor = NextFloor(xPosition, _prevPos.z, _prevPos.z + moveVector.z, y0);

            // Gap ustunde ya da delige dusmusken (yol seviyesinin altinda) zemin yok: sikistirma yapilmaz.
            bool noGround = _overGap || _inHole;
            // Ziplama hizi (>0) varken "yerde" sayilmaz: yoksa Jump'in verdigi hiz ezilir.
            bool grounded = !noGround && _characterController.isGrounded && _verticalVelocity <= 0f;
            float vOld = _verticalVelocity;
            if (!grounded)
            {
                UpdateGlide();
                if (_isGliding)
                {
                    // Bulut gibi: yercekimi azalir, dusus hizi kiskaclanir.
                    _verticalVelocity += Physics.gravity.y * PlayerTuning.GlideGravityScale * Time.deltaTime;
                    _verticalVelocity = Mathf.Max(_verticalVelocity, -PlayerTuning.GlideMaxFallSpeed);
                    _glideTimer -= Time.deltaTime;
                }
                else
                {
                    _verticalVelocity += Physics.gravity.y * (_boostedJump ? PowerUpConfig.HighJumpGravityScale : 1f) * Time.deltaTime;
                }
                if (_diving)
                {
                    _verticalVelocity = ActionRules.DiveVelocity(_verticalVelocity, PlayerTuning.SlideDiveAccel,
                        PlayerTuning.SlideDiveSpeed, Time.deltaTime);
                }
            }
            else
            {
                _verticalVelocity = PlayerTuning.GroundedStickVelocity;
                _isJumping = false;
            }

            // Kare ici ortalama hiz (sabit ivmede kesin): tepe ve havada kalma kare hizindan bagimsiz.
            moveVector.y = 0.5f * (vOld + _verticalVelocity) * Time.deltaTime;

            bool clamped = false;
            if (Ground == null)
            {
                if (!noGround && y0 + moveVector.y <= groundY)
                {
                    clamped = true;
                    moveVector.y = groundY - y0;
                    _verticalVelocity = 0;
                    _isJumping = false;
                    player.transform.position = new Vector3(
                        player.transform.position.x,
                        groundY,
                        player.transform.position.z
                    );
                }
            }
            else if (!noGround && (y0 + moveVector.y <= floor
                     // Asagi yapisma (arka rampa): onceki kare yuzeydeydi, zemin kare basina rampa egimi kadar indi.
                     || (_onFloor && _verticalVelocity <= 0f && y0 - floor <= deckStep)))
            {
                // Zemin alani: ayak bu karenin zeminine oturur (rampada her kare; dikey hiz 0, tepede firlatma yok).
                // Yalniz Move ile (AutoSyncTransforms kapali: transform'a yazilan isinlama Move'da yok sayilir).
                clamped = true;
                moveVector.y = floor - y0;
                _verticalVelocity = 0;
                _isJumping = false;
            }
            else if (_onFloor && !_isJumping && _verticalVelocity <= 0f)
            {
                // Zemin ayagin altindan cekildi (rampasiz uc ya da yandan cikis): dinlenmeden balistik dusus, suzulme serbest.
                _ledgeFall = true;
            }

            _characterController.Move(moveVector);
            _floorY = floor;
            _floorValid = true;
            _onFloor = grounded || clamped;

            if (grounded || clamped) _lastGroundY = player.transform.position.y;

            float yNow = player.transform.position.y;
            // Bosluk dususu yalniz sahne tabanindayken (guverte ustunde Gap yok).
            if (floor <= groundY)
            {
                if (!_gapFallen && yNow < groundY + PlayerTuning.GapFallY) GapBounce(true);
                else if (yNow < groundY + PlayerTuning.GapFallY - 1f) GapBounce(false); // guvenlik agi: olay yaymadan firlat
            }

            if (grounded || clamped)
            {
                _inHole = false;
                _gapFallen = false;
                _bounceFlight = false;
            }
            ApplyVisualLift(Time.deltaTime, grounded || clamped);

            if (_airborne && (grounded || clamped))
            {
                _airborne = false;
                _boostedJump = false;
                _diving = false;
                _ledgeFall = false;
                EndGlide();
                _glideUsed = false; // inis: bir sonraki ziplamada yeniden suzulunebilir
                PlayerEvents.RaiseLanded();
                if (_jumpQueued)
                {
                    // Tampon: inis karesinde hemen zipla (Landed -> Jumped).
                    _isJumping = false;
                    DoJump();
                }
                else if (_slideQueued)
                {
                    _slideQueued = false;
                    StartSlide();
                }
            }
            // Zemin alaninda katı yol collider'i varsa CC deri payiyla zeminin biraz ustunde durur: isGrounded yerde sayilir
            // (yoksa her kare havada -> inis -> Landed tekrari). Ground null: eski kural birebir.
            else if ((player.transform.position.y > floor + PlayerTuning.AirborneEpsilon
                      && (Ground == null || !_characterController.isGrounded)) || _inHole)
            {
                _airborne = true; // ustte ya da delikte
            }

            UpdateSlide();
            PushSlideVisual();
            AdvanceRun();
        }
    }

    // ---- Yer yuksekligi (vagon, bolum 1B) ----

    // Bu karenin zemini (hareketten sonraki x, z'de). Kare hizindan bagimsiz giris kurali: yeni x'te, ONCEKI z'deki
    // yuzey ayaktan en cok DeckEntryTolerance yukaridaysa zemin olur (ayni seritte rampa: onceki z'deki yuzey = ayak;
    // ustten inis: ayak yuzeyin ustunde). Daha yukaridaysa zemin yok; yandan girisin karari SideWall'da (govdenin kolona
    // degdigi anda) verilir: kabul edilen giris (_entryActive) o guvertede zemin alir (rampa ayagindan cikis), reddedilen duvardir.
    private float NextFloor(float x, float zPrev, float zNext, float feetY)
    {
        if (Ground == null) return groundY;
        if (_entryActive && Mathf.Abs(x - GroundField.LaneX(_entryLane)) < SideReach) return groundY + SurfaceAt(x, zNext);
        if (groundY + SurfaceAt(x, zPrev) > feetY + PlayerTuning.DeckEntryTolerance) return groundY;
        return groundY + SurfaceAt(x, zNext);
    }

    /// <summary>Govdenin bir guverte kolonuna degdigi yanal uzaklik (m): yari genislik 1,7 + yaricap 0,5.</summary>
    private const float SideReach = PassabilityTuning.DeckHalfWidth + PlayerTuning.Radius;

    // Yandan giris (bolum 1B; tek mekanizma, tetikleyici degil): govde merkezi bir guverte/rampa kolonuna SideReach (2,2 m) icine
    // girdigi an karar verilir. Yuzey, merkezin 2,2 cizgisini GECTIGI z'de olculur (onceki ve yeni x arasinda dogrusal ara deger:
    // kare hizindan bagimsiz). Kabul: yuzey ayaktan en cok DeckEntryTolerance yukarida (rampa ayagi) ya da ayak guverte ustu hizasinda
    // (StrikeClassifier yuzey temasi: ayak >= ust - 0,1; guverteye iner). Red: govde kolon kenarinda tutulur (x kiskaci), ilk temas
    // karesinde kaynak seride itilir, temas CollisionDetection.ResolveAnalyticContact -> StrikeClassifier -> StumbleState yolundan gecer.
    // Kolonun icindeki oyuncu kabul edilmis girisi yoksa, yuzeyin altindaysa ve iceri dogru gidiyorsa duvar (guvenlik agi).
    private bool SideWall(ref float x, float v0, float v1, float dt, float zPrev, float zNext, float feetY)
    {
        IReadOnlyList<Deck> decks = Ground.Decks;
        float fromX = player.transform.position.x;
        if (_entryActive && Mathf.Abs(x - GroundField.LaneX(_entryLane)) >= SideReach) _entryActive = false;
        for (int i = 0; i < decks.Count; i++)
        {
            Deck d = decks[i];
            float lx = GroundField.LaneX(d.Lane);
            float d1 = Mathf.Abs(x - lx);
            if (d1 >= SideReach) continue;
            float d0 = Mathf.Abs(fromX - lx);
            if (d0 >= SideReach)
            {
                float t = CrossingT(fromX, x, v0 * dt, v1 * dt, lx);
                float zc = Mathf.Lerp(zPrev, zNext, t);
                LastSideEntryLocalZ = zc - d.ZStart;
                float surface = groundY + d.ProfileAt(zc);
                if (surface <= feetY + PlayerTuning.DeckEntryTolerance
                    || StrikeClassifier.EnteredFromTop(feetY - groundY, d.TopY))
                {
                    _entryActive = true;
                    _entryLane = d.Lane;
                    _entryZStart = d.ZStart;
                    continue;
                }
                return Wall(ref x, d, lx, fromX, feetY);
            }
            if (_entryActive && d.Lane == _entryLane && d.ZStart == _entryZStart) continue;
            if (groundY + d.ProfileAt(zPrev) <= feetY + PlayerTuning.DeckEntryTolerance) continue;
            if (d1 >= d0) continue;
            return Wall(ref x, d, lx, fromX, feetY);
        }
        return false;
    }

    // Kare icinde govde merkezinin |x - lx| = SideReach cizgisini gectigi an (0..1). Yanal yol yayin uc konum ve hizlariyla kubik
    // Hermite (kare icindeki egri; dogrusal ara deger 30 Hz'de cm'lik hata verip esikte kare hizlari arasinda sonuc degistiriyordu),
    // ikiye bolme. z kare icinde dogrusal (ileri hiz sabit).
    private static float CrossingT(float x0, float x1, float m0, float m1, float lx)
    {
        float lo = 0f, hi = 1f;
        for (int k = 0; k < 24; k++)
        {
            float t = 0.5f * (lo + hi);
            float t2 = t * t, t3 = t2 * t;
            float xt = (2f * t3 - 3f * t2 + 1f) * x0 + (t3 - 2f * t2 + t) * m0 + (-2f * t3 + 3f * t2) * x1 + (t3 - t2) * m1;
            if (Mathf.Abs(xt - lx) >= SideReach) lo = t; else hi = t;
        }
        return 0.5f * (lo + hi);
    }

    /// <summary>Son yandan giris kararinin guverteye gore z'si (m; govde 2,2 m cizgisini gectigi an). Teshis/test icin, salt okunur.</summary>
    public float LastSideEntryLocalZ { get; private set; }

    private bool Wall(ref float x, Deck d, float lx, float fromX, float feetY)
    {
        float side = fromX >= lx ? 1f : -1f;
        x = lx + side * SideReach;
        if (!_wallContact) HitSideWall(d, lx, side, x, feetY);
        _wallContactFrame = true;
        return true;
    }

    private void HitSideWall(Deck d, float laneX, float side, float wallX, float feetY)
    {
        _wallContact = true;
        Vector3 pos = player.transform.position;
        var box = new Bounds(new Vector3(laneX, groundY + 0.5f * d.TopY, 0.5f * (d.ZStart + d.ZEnd)),
            new Vector3(2f * PassabilityTuning.DeckHalfWidth, d.TopY, d.ZEnd - d.ZStart));
        ContactInfo contact = new ContactInfo
        {
            PrevPos = _prevPos,
            Pos = pos,
            EntryPos = new Vector3(wallX, feetY, pos.z),
            Box = box,
            Kind = ObstacleKind.Wagon,
            ObstacleId = AnalyticWallId,
            PlayerLateralVelocity = Lane.Velocity,
            Obstacle = null
        };
        // Yuzey hizasindaki temas SideWall'da kabul edildigi icin buraya gelen temas siniflandirmada yuzey sayilmaz (sessiz geri itme
        // yok). Duvar her sonucta (kalkan, dokunulmazlik dahil) govdeyi disarida tutar ve kaynak seride iter; Stumble/Absorbed karari
        // mevcut yoldan.
        Lane.SyncTo(wallX, -1f);
        ReturnToSourceLane(laneX, (int)side);
        PlayerEvents.RaiseObstacleContact(contact);
        CollisionDetection.ResolveAnalyticContact(this, contact);
    }

    /// <summary>Analitik vagon yan duvari temasinin ObstacleId'si (gercek engel kimlikleriyle cakismaz).</summary>
    public const int AnalyticWallId = -7001;

    // Yer yuksekligi; iki komsu serit merkezi arasindaki yanal boslukta (guverte yari genisligi 1,7 < serit 4 / 2) iki
    // seritteki guvertelerin alcagi kopru sayilir: komsu guverteye yandan geciste dusus/Landed yok (es yukseklikte
    // kesintisiz). Bir seritte guverte yoksa kopru 0 (yandan cikis dususu degismez).
    private float SurfaceAt(float x, float z)
    {
        float h = Ground.HeightAt(x, z);
        float t = (x - GroundField.LaneX(0)) / PassabilityTuning.LaneSpacing;
        int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, PassabilityTuning.LaneCount - 2);
        if (t <= i || t >= i + 1) return h;
        float bridge = Mathf.Min(Ground.HeightAt(GroundField.LaneX(i), z), Ground.HeightAt(GroundField.LaneX(i + 1), z));
        return Mathf.Max(h, bridge);
    }

    // ---- Dunya cesitliligi ----

    // Kare basinda (hareketten once): merkezin altinda Gap algilayicisi var mi; govde bir yastik/rampa/hiz plakasina
    // degiyor mu. Fizik sorgusu (ayirmasiz); oyuncu bileseninin hangi nesnede durdugundan bagimsiz.
    private void SenseWorld(Vector3 pos)
    {
        _overGap = false;
        // Delik yoklamasi bu karenin hareketi sonrasindaki z'de (inis karesinde ayaklar oraya iner).
        float probeZ = pos.z + Mathf.Max(0f, forwardSpeed) * Time.deltaTime;
        int n = Physics.OverlapBoxNonAlloc(new Vector3(pos.x, FloorY - 0.2f, probeZ), GapProbeHalf, SenseBuffer,
            Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            ObstacleInfo info;
            if (SenseBuffer[i] != null && SenseBuffer[i].TryGetComponent(out info) && info.Kind == ObstacleKind.Gap)
            {
                _overGap = true;
                break;
            }
        }
        if (Fever.BridgeGap(_overGap)) _overGap = false; // Fever: gokkusagi koprusu, Gap'te zemin var
        // Delikte: yol seviyesinin altinda ve (once) delik ustunde. Yol seviyesine geri cikinca biter (z'de delikten
        // cikmis olsa bile altta kalan oyuncu yola "isinlanmaz"; bulut agi onu yukari atar).
        if (pos.y >= groundY)
        {
            _inHole = false;
            _gapFallen = false; // yol seviyesine cikti: yeniden duserse bulut agi yeniden firlatir
        }
        else if (_overGap) _inHole = true;

        float r = PlayerTuning.Radius;
        float h = _characterController != null ? _characterController.height : PlayerTuning.StandHeight;
        n = Physics.OverlapCapsuleNonAlloc(pos + Vector3.up * r, pos + Vector3.up * Mathf.Max(r, h - r), r, SenseBuffer,
            ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            Collider c = SenseBuffer[i];
            ObstacleInfo info;
            if (c == null || c == _characterController || !c.TryGetComponent(out info)) continue;
            switch (info.Kind)
            {
                // Firlatma ucta (merkez z >= ZEnd - r): CoinPath yayi ZEnd'den cizilir, yorunge onunla ust uste.
                case ObstacleKind.SpringPad:
                    if (pos.z >= info.ZEnd - PlayerTuning.Radius) Launch(PlayerTuning.SpringLaunchV0, info);
                    break;
                case ObstacleKind.Ramp:
                    if (pos.z >= info.ZEnd - PlayerTuning.Radius) Launch(PlayerTuning.RampLaunchV0, info);
                    break;
                case ObstacleKind.BoostPad: Boost(info); break;
            }
        }
    }

    // Yuzeye yakin artis (rampa egimi) temas gibi aninda; buyuk sicrama (yastiga giris) LightSnappy yayiyla yukselir
    // (kare basina gorsel adim kucuk). Hareketi azalt: aninda. Yerdeyken Pufo zemini (golge) yol + kaldirma
    // yuksekligine yazilir: bosluga dusus sonrasi zemin yeniden yolda (PufoRig zemini yalniz asagi ceker).
    // Gorsel yuzey: rampa egimi (ustundeyken) ve yastik ust yuzu. Yastiga PadApproachMeters onceden basamak gibi yukselinir
    // (mesafeye bagli: kare basina artis kucuk, temasta yuzeyde). _surfaceUnder: govdenin altindaki gercek yuzey (golge zemini).
    // Gorsel yuzey (hareketten SONRAKI konumla): rampa egimi ve yastik ust yuzu. Yastiga hem ileriden hem yandan
    // PadApproachMeters mesafede basamak gibi yaklasilir (mesafe; sure yok). _liftTarget: Pufo'nun yuzeyin ustunde kalmasi
    // icin gereken kaldirma (yuzey yoksa 0). _surfaceUnder: govdenin altindaki gercek yuzey (golge zemini).
    private void SenseSurface(Vector3 pos)
    {
        _liftTarget = 0f;
        _surfaceUnder = 0f;
        float r = PlayerTuning.Radius;
        float side = PadSideHalf + PadApproachMeters;
        int n = Physics.OverlapBoxNonAlloc(
            new Vector3(pos.x, FloorY + 0.35f, pos.z + 0.5f * PadApproachMeters),
            new Vector3(side, 0.35f, r + 0.5f * PadApproachMeters), SenseBuffer, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            ObstacleInfo info;
            if (SenseBuffer[i] == null || !SenseBuffer[i].TryGetComponent(out info)) continue;
            if (info.Kind != ObstacleKind.Ramp && info.Kind != ObstacleKind.SpringPad) continue;
            if (pos.z - r >= info.ZEnd) continue;
            float front = info.ZStart - (pos.z + r); // > 0: yuzeyin onundeyiz
            float surface, full;
            if (info.Kind == ObstacleKind.SpringPad)
            {
                full = ObstacleFactory.SpringPadTopY;
                // Yanal: govdenin ya da gidilen seridin (serit degisimi suruyorsa Lane.FinalX) yastiga yanal uzakligi;
                // yastik seridine donen oyuncu yastiga mesafeyle yaklasir, yan seritten GECEN etkilenmez.
                float padX = info.transform.position.x;
                float dx = Mathf.Max(0f, Mathf.Min(Mathf.Abs(pos.x - padX), Mathf.Abs(Lane.FinalX - padX)) - PadSideHalf);
                float k = Mathf.Min(Mathf.Clamp01(1f - front / PadApproachMeters), Mathf.Clamp01(1f - dx / PadApproachMeters));
                surface = full * k;
                if (front <= 0f && dx <= 0f) _surfaceUnder = Mathf.Max(_surfaceUnder, full);
            }
            else
            {
                full = ObstacleFactory.RampRise * Mathf.Clamp01((pos.z - info.ZStart) / Mathf.Max(0.01f, info.ZEnd - info.ZStart));
                surface = front > 0f ? 0f : full;
                if (front <= 0f) _surfaceUnder = Mathf.Max(_surfaceUnder, full);
            }
            _liftTarget = Mathf.Max(_liftTarget, surface - (pos.y - FloorY));
        }
    }

    private void ApplyVisualLift(float dt, bool onGround)
    {
        if (_visual == null)
        {
            _visual = player.transform.Find("Pufo");
            if (_visual != null) _pufo = _visual.GetComponent<Bendrunner.Pufo.PufoRig>();
        }
        Vector3 now = player.transform.position;
        SenseSurface(now);
        float target = Mathf.Max(0f, _liftTarget);
        float dy = now.y - _prevPos.y;
        // Temas: inen govde yuzeyin altina girerse (dy < 0) ya da artis kucukse aninda yuzeye oturur; yalniz buyuk
        // yukari sicrama (yastiga dogrudan giris) LightSnappy yayiyla yukselir. Hareketi azalt: aninda.
        if (target >= _lift.Value && (MotionSettings.ReducedMotion || dy < 0f || target - _lift.Value <= LiftContactStep)) _lift.Snap(target);
        else
        {
            _lift.Step(target, dt);
            // Yay geri kalirsa yuzey alti en cok LiftContactStep: yaklasma rampasi hizli yukselirken (gec serit degisimi)
            // model yuzeyin altinda kalmaz; kare basina yukari adim yine kucuk (rampa artisi kadar).
            if (_lift.Value < target - LiftContactStep) _lift.Snap(target - LiftContactStep);
        }
        if (_visual == null) return;
        Vector3 lp = _visual.localPosition;
        _visual.localPosition = new Vector3(lp.x, _lift.Value, lp.z);
        // Golge zemini: govdenin altindaki gercek yuzey (ucusta kaldirmanin donmus degeri degil); bosluk ustunde yazilmaz.
        if (_pufo != null && !_overGap && !_inHole) _pufo.GroundWorldY = FloorY + _surfaceUnder;
    }

    private void ResetVisual()
    {
        _lift.Snap(0f);
        _liftTarget = 0f;
        if (_visual == null) return;
        Vector3 lp = _visual.localPosition;
        _visual.localPosition = new Vector3(lp.x, 0f, lp.z);
        if (_pufo != null) _pufo.GroundWorldY = groundY;
    }

    // Dikey firlatma (SpringPad, Ramp): ileri hiz kosu hizi olarak surer. Bu ucusta suzulme yok (hava penceresi kesin).
    private void Launch(float v0, ObstacleInfo pad)
    {
        if (pad.Id == _lastLaunchId) return;
        _lastLaunchId = pad.Id;
        if (_verticalVelocity >= v0) return;
        if (_isSliding) EndSlide();
        _slideQueued = false;
        _jumpQueued = false;
        _diving = false;
        _boostedJump = false;
        EndGlide();
        _glideUsed = true;
        _verticalVelocity = v0;
        _isJumping = true;
        _airborne = true;
        PadSpring spring;
        if (pad.TryGetComponent(out spring)) spring.Kick();
        PlayerEvents.RaiseJumped();
    }

    // Hiz durtusu: carpan 1 + (BoostFactor - 1)'e cikar, SoftSlowHeavy yayi 1'e dondurur (hiz o anki degerden surer).
    // Kosu hizi BoostMaxSpeed'in ustundeyse hiz verilmez (yalniz arkasindaki coin koridoru).
    private void Boost(ObstacleInfo pad)
    {
        if (pad.Id == _lastBoostId) return;
        _lastBoostId = pad.Id;
        if (_speedCurve.Speed(RunSeconds) > PlayerTuning.BoostMaxSpeed) return;
        float kick = PlayerTuning.BoostFactor - 1f;
        if (_boost.Value < kick) _boost.Snap(kick);
        _boostHoldUntilZ = pad.ZStart + PlayerTuning.BoostFactor * _speedCurve.Speed(RunSeconds) * PlayerTuning.BoostHoldSeconds;
    }

    // Bulut agi: GapFall bir kez, ayni seritte dikey geri firlatma (v0 = GapBounceV0). Sonucu (sersemleme) sersemleme kurallari belirler.
    private void GapBounce(bool raise)
    {
        _gapFallen = true;
        _bounceFlight = true;
        if (raise) PlayerEvents.RaiseGapFall();
        if (_isSliding) EndSlide();
        _slideQueued = false;
        _jumpQueued = false;
        _diving = false;
        _boostedJump = false;
        EndGlide();
        _glideUsed = true;
        _verticalVelocity = PlayerTuning.GapBounceV0;
        _isJumping = true;
        _airborne = true;
        PlayerEvents.RaiseJumped();
    }

    // "Obstacle" trigger'ina giris: StrikeClassifier girdisi olay olarak (CollisionDetection ayni mesaji ayrica isler).
    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(ObstacleFactory.ObstacleTag)) return;
        PlayerEvents.RaiseObstacleContact(BuildContact(other));
    }

    /// <summary>
    /// Engel trigger'ina giris olculeri (StrikeClassifier girdisi). CollisionDetection ayni fizik mesajinda bunu
    /// cagirip siniflandirir. Gokten dusen nesne (DropHazard) her zaman Drop turu sayilir (bolum 3B: hep Stumble).
    /// </summary>
    public ContactInfo BuildContact(Collider other)
    {
        Bounds box = other.bounds;
        Vector3 now = player != null ? player.transform.position : transform.position;
        Vector3 prev, entry;
        EntryPose(box, now, out prev, out entry);
        ContactInfo contact = new ContactInfo
        {
            PrevPos = prev,
            Pos = now,
            EntryPos = entry,
            Box = other.bounds,
            Kind = ObstacleKind.Block,
            PlayerLateralVelocity = Lane.Velocity,
            Obstacle = other.gameObject
        };
        ObstacleInfo info;
        if (other.TryGetComponent(out info))
        {
            contact.Kind = info.Kind;
            contact.Flags = info.Flags;
            contact.ObstacleId = info.Id;
        }
        DropHazard drop;
        if (other.TryGetComponent(out drop)) contact.Kind = ObstacleKind.Drop;
        MovingBlockMotion mover;
        if (other.TryGetComponent(out mover)) contact.ObstacleLateralVelocity = mover.LateralVelocity;
        return contact;
    }

    // ---- Sersemleme ----

    /// <summary>
    /// Birinci sersemleme aninin oyuncu tarafi (kurallar StumbleState'te): yandan girdiyse kaynak seride yayla doner
    /// (LaneMotor), Pufo yalpalar (PufoRig.Stagger; hareketi azaltta tek poz), StumbleStarted(pz, v) yayilir.
    /// hasContact false: Gap dususu (serit ayni, bulut agi zaten firlatti).
    /// </summary>
    public void BeginStumble(ContactInfo contact, bool hasContact)
    {
        Vector3 pos = player != null ? player.transform.position : transform.position;
        int dir = 1;
        if (hasContact)
        {
            // Yon GIRIS anindaki x'ten (contact.EntryPos): tetikleyici gec gelince merkez dar duvarin ortasini gecmis olabiliyor
            // (olculen: giris -2,40, temas ani -1,43, kutu -1,55) ve oyuncu karsi seride, govdenin altindan itiliyordu.
            float ex = contact.EntryPos.x;
            float away = ex - contact.Box.center.x;
            dir = away > 0f ? 1 : (away < 0f ? -1 : (Lane.Velocity > 0f ? -1 : 1));
            // Yandan girdiyse ya da onden kose siyirirken serit degisimi engele dogru suruyorsa (yoksa govde blogun icinden
            // gecer): kaynak seride yayla don.
            bool fromSide = !StrikeClassifier.EnteredFromFront(contact.PrevPos.z, PlayerTuning.Radius, contact.Box.min.z);
            bool movingInto = Lane.Velocity * (contact.Box.center.x - ex) > 0f || (Lane.FinalX - ex) * (contact.Box.center.x - ex) > 0f;
            if (fromSide || movingInto)
            {
                // Govde temas noktasinda yanal hizini kaybeder (SyncTo: "yan carpma" sozlesmesi), sonra yay kaynak seride tasir:
                // momentumla blogun daha icine girmez.
                Lane.SyncTo(pos.x, -1f);
                ReturnToSourceLane(contact.Box.center.x, dir);
            }
        }
        if (_pufo == null && player != null)
        {
            Transform v = player.transform.Find("Pufo");
            if (v != null) _pufo = v.GetComponent<Bendrunner.Pufo.PufoRig>();
        }
        if (_pufo != null) _pufo.Stagger(dir);
        Glow.Pluck();
        PlayerEvents.RaiseStumbleStarted(pos.z, forwardSpeed);
    }

    // Yan surtme: engelin seridinden uzaga (kaynak serit) yayla geri; bekleyen komutlar iptal ya da ters cevrilir.
    private void ReturnToSourceLane(float boxX, int away)
    {
        int boxLane = 0;
        for (int i = 1; i <= PlayerTuning.MaxLaneIndex; i++)
            if (Mathf.Abs(Lane.CenterX(i) - boxX) < Mathf.Abs(Lane.CenterX(boxLane) - boxX)) boxLane = i;
        int target = Mathf.Clamp(boxLane + away, 0, PlayerTuning.MaxLaneIndex);
        if (target == boxLane) return;
        int before = Lane.FinalLane;
        for (int k = 0; k <= PlayerTuning.MaxLaneIndex + PlayerTuning.LaneQueueMax && Lane.FinalLane != target; k++)
            if (!Lane.Command(target > Lane.FinalLane ? 1 : -1)) break;
        if (Lane.FinalLane != before) PlayerEvents.RaiseLaneChanged(Lane.FinalLane);
    }

    private void HandleStumbleCoin(GameObject coin)
    {
        Stumble.AddCoin();
    }

    // prev: kutuya henuz degmeyen en yeni kayit; entry: prev ile ondan sonraki (degen) kayit arasinda ikiye bolmeyle
    // bulunan ilk degme noktasi (gec gelen temasin konumu yerine). Hepsi degiyorsa: en eski kayittan hareket yonunun
    // tersine, kutudan cikana dek geri.
    private void EntryPose(Bounds box, Vector3 now, out Vector3 prev, out Vector3 entry)
    {
        Vector3 newer = now;
        for (int k = 0; k < PosHistory; k++)
        {
            Vector3 p = _history[(_historyHead - k + PosHistory) % PosHistory];
            if (!Touches(p, box))
            {
                prev = p;
                entry = Bisect(p, newer, box);
                return;
            }
            newer = p;
        }
        Vector3 oldest = newer;
        Vector3 dir = now - oldest;
        dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
        prev = oldest;
        for (int i = 1; i <= 100 && Touches(prev, box); i++) prev = oldest - dir * (HistoryStep * i);
        entry = Bisect(prev, oldest, box);
    }

    private Vector3 Bisect(Vector3 outside, Vector3 inside, Bounds box)
    {
        if (!Touches(inside, box)) return inside;
        for (int i = 0; i < 24; i++)
        {
            Vector3 m = (outside + inside) * 0.5f;
            if (Touches(m, box)) inside = m; else outside = m;
        }
        return inside;
    }

    private bool Touches(Vector3 feet, Bounds box)
    {
        float r = PlayerTuning.Radius;
        float h = _characterController != null ? _characterController.height : PlayerTuning.StandHeight;
        return Mathf.Abs(feet.x - box.center.x) < box.extents.x + r
               && feet.z + r > box.min.z && feet.z - r < box.max.z
               && feet.y < box.max.y && feet.y + h > box.min.y;
    }

    // Suzulme: ziplamanin DUSUSUNDE (dikey hiz < 0), tus/parmak basili, bu ziplamada henuz suzulmediyse baslar.
    // Birakinca ya da GlideMaxSeconds dolunca biter (ayni ziplamada ikinci kez baslamaz).
    private void UpdateGlide()
    {
        bool held = InputManager.IsGlideHeld;
        if (_isGliding)
        {
            if (!held || _glideTimer <= 0f) EndGlide();
            return;
        }
        if (held && (_isJumping || _ledgeFall) && !_glideUsed && !_slideQueued && !_jumpQueued && _verticalVelocity < 0f)
        {
            _isGliding = true;
            _glideUsed = true;
            _glideTimer = PlayerTuning.GlideMaxSeconds;
            PlayerEvents.RaiseGlideStarted();
        }
    }

    private void EndGlide()
    {
        if (!_isGliding) return;
        _isGliding = false;
        _glideTimer = 0f;
        PlayerEvents.RaiseGlideEnded();
    }

    // Hiz her karede RunSeconds'tan hesaplanir (DifficultyCurve); eski "+0.1/sn" artisi kalkti.
    private void AdvanceRun()
    {
        RunSeconds += Time.deltaTime;
    }

    private void StartSlide()
    {
        _isSliding = true;
        _slideTimer = PlayerTuning.SlideSeconds;
        _characterController.height = PlayerTuning.SlideHeight;
        _characterController.center = new Vector3(0, PlayerTuning.SlideCenterY, 0);
        PlayerEvents.RaiseSlid();
    }

    private void UpdateSlide()
    {
        if (!_isSliding) return;
        _slideTimer -= Time.deltaTime;
        if (_slideTimer > 0f) return;
        if (IsHeadBlocked()) return; // ustte engel: egik kal, her karede tekrar bak
        EndSlide();
    }

    private void EndSlide()
    {
        _isSliding = false;
        SetStanding();
        PlayerEvents.RaiseSlideEnded();
    }

    // Yalniz GORSEL: kayma durumu Pufo'ya her kare yazilir; fizik okunmaz/degismez. Dalis = havada egilme
    // sirada; kalan oran = kalan egilme suresi / SlideSeconds (tavan altinda 0'da kalir; egilmiyorken 1).
    private void PushSlideVisual()
    {
        if (_pufo == null) return;
        _pufo.SlideDiving = _slideQueued && _diving; // gercek dalis: delikte ve bulut agi ucusunda yalniz siraya girer
        _pufo.SlideRemaining01 = _isSliding ? Mathf.Clamp01(_slideTimer / PlayerTuning.SlideSeconds) : 1f;
    }

    private void SetStanding()
    {
        _characterController.height = PlayerTuning.StandHeight;
        _characterController.center = new Vector3(0, PlayerTuning.StandCenterY, 0);
    }

    // Egik tepeden ayakta tepeye kadar olan bolgede "Obstacle" ya da kati (tetikleyici olmayan) bir sey var mi.
    // Kendi CharacterController'i sayilmaz.
    // Kutu: yanal yari genislik HeadCheckRadius (yan duvarlara takilmaz), ileri-geri yari derinlik govde yaricapi
    // (ayakta govde tavanin ucuna hala degiyorsa kalkmaz: Tunnel cikisinda 0,1 m erken kalkma = temas olmasin).
    private bool IsHeadBlocked()
    {
        float baseY = player.transform.position.y;
        float low = baseY + PlayerTuning.SlideHeight + PlayerTuning.HeadCheckMargin;
        float high = Mathf.Max(low, baseY + PlayerTuning.StandHeight - PlayerTuning.HeadCheckMargin);
        Vector3 pos = player.transform.position;
        // Arkaya bir karelik yol kadar uzar: boy degisimi fizik sahnesinde onceki kare konumunda uygulanabiliyor
        // (Level'de 23 m/sn'de tavan ucunu 0,7 m gecmisken kalkan govde temas verdi; olculdu).
        float back = Mathf.Max(0f, forwardSpeed * Time.deltaTime);
        Vector3 center = new Vector3(pos.x, 0.5f * (low + high), pos.z - 0.5f * back);
        Vector3 half = new Vector3(PlayerTuning.HeadCheckRadius, 0.5f * (high - low), PlayerTuning.Radius + PlayerTuning.HeadCheckDepthPad + 0.5f * back);

        int n = Physics.OverlapBoxNonAlloc(center, half, HeadBuffer, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            Collider c = HeadBuffer[i];
            if (c == null || c == _characterController || c.transform.IsChildOf(player.transform)) continue;
            if (!c.isTrigger || c.CompareTag("Obstacle")) return true;
        }
        return false;
    }

    private void PrepareScene()
    {
        EndGlide();
        _glideUsed = false;
        _verticalVelocity = 0;
        _diving = false;
        _jumpQueued = false;
        _isJumping = false;
        _airborne = false;
        _boostedJump = false;
        _slideQueued = false;
        _overGap = false;
        _inHole = false;
        _gapFallen = false;
        _bounceFlight = false;
        _lastLaunchId = -1;
        _lastBoostId = -1;
        _boost.Snap(0f);
        _boostHoldUntilZ = float.NegativeInfinity;
        Stumble.Reset();
        Glow.Reset();
        Fever.Reset();
        if (_pufo != null) _pufo.SetOutlineGlow(0f);
        RunSeconds = 0f;
        forwardSpeed = _initialSpeed;
        if (_isSliding)
        {
            _isSliding = false;
            SetStanding();
            PlayerEvents.RaiseSlideEnded();
        }
        _characterController.enabled = false;
        player.transform.position = new Vector3(0, groundY, 4);
        _characterController.enabled = true;
        Lane.Reset(PlayerTuning.StartLaneIndex);
        Lane.SyncTo(0f);
        _lastGroundY = groundY;
        _floorValid = false;
        _onFloor = false;
        _ledgeFall = false;
        _wallContact = false;
        _entryActive = false;
        _prevPos = player.transform.position;
        ResetHistory();
        ResetVisual();
    }

    private void ResetHistory()
    {
        for (int k = 0; k < PosHistory; k++) _history[k] = _prevPos;
    }
    private void Playing()
    {
        RunSeconds = 0f;
        _boost.Snap(0f);
        _boostHoldUntilZ = float.NegativeInfinity;
        Stumble.Reset();
        Fever.Reset();
        forwardSpeed = _initialSpeed;
    }

    public void SetJumpForceMultiplier(float multiplier)
    {
        _jumpForceMultiplier = multiplier;
    }

    /// <summary>
    /// Yuksek ziplama kalkis hizi: tepe PowerUpConfig.HighJumpApex (Block 2,5 m'nin altinda) olacak sekilde,
    /// HighJumpGravityScale ile olceklenmis yercekiminde v = sqrt(2 g h).
    /// </summary>
    public static float HighJumpVelocity()
    {
        float g = Mathf.Abs(Physics.gravity.y) * PowerUpConfig.HighJumpGravityScale;
        return Mathf.Sqrt(2f * g * PowerUpConfig.HighJumpApex);
    }

    /// <summary>Yalnız test için: koşu süresini ayarlar ve hızı hemen eğriden yeniler.</summary>
    public void DebugSetRunSeconds(float seconds)
    {
        RunSeconds = seconds;
        forwardSpeed = _speedCurve.Speed(seconds);
    }
}
