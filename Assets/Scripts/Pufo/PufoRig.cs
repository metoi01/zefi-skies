using System;
using UnityEngine;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;

namespace Bendrunner.Pufo
{
    public enum PufoState { Idle, Run, Jump, Slide, Cheer, Hit }

    /// <summary>
    /// Kayma evresi. Gecisler DURUMDAN: olaylar (Slid/SlideEnded), yaylarin konum/hizi ve PlayerController'in
    /// her kare yazdigi SlideDiving / SlideRemaining01. Sabit sure yok.
    /// </summary>
    public enum PufoSlidePhase { None, Tuck, Roll, Hold, Dive }

    /// <summary>
    /// Pufo: Unity ilkellerinden kodla kurulur, rig/animasyon dosyasi yok.
    /// Hareket yaylardan cikar (Core.Motion.Spring): sure/ease yok, zaman yalnizca dt ile yaylara girer.
    ///
    /// Model: govde "jole" yayi (kutle 0,45, sertlik 150, sonumleme 10: ~2,9 Hz, zeta 0,61, %9 asma)
    /// s degerini hedefe tasir; hacim korunur (scaleY = 1+s, scaleXZ = 1/sqrt(1+s)). Bulut tutami
    /// govdeye "airy" yayla (kutle 0,35, sertlik 73, sonumleme 4,7) gecikmeli baglidir.
    /// Pufo +Z'ye (kosu yonu) bakar; pivot tabandadir.
    ///
    /// Kayma: hazirlik cokmesi -> one 3/4 takla -> sirt ustu kizak (uc eksenli hacim korunumu) -> one
    /// dogrulma; havada egilme bas one dalis. Ayrinti ve sayilar PufoTuning "KAYMA" bolumunde.
    ///
    /// Canlilik katmani: yatis (serit), takla (ziplama), yuvarlanma (egilme), kosu sallanmasi,
    /// sevinc donusu, carpma savrulmasi, bekleme nefesi/bakisi, goz kaymasi, puf (sisme), blob golge ve uzun kuyruk
    /// (6 parcali yay zinciri: kok surusu izler, her parca bir oncekini; bkz. PufoTuning KUYRUK).
    /// Her aci bir Spring'tir; govde donus merkezi govdenin ortasidir (pivot degil). Sabit acisal hizlar
    /// (kosu fazi, yuvarlanma, nefes/bakis fazlari) zamanlayici degil, dt ile ilerleyen fazlardir.
    /// Ayarlar PufoTuning'de.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PufoRig : MonoBehaviour
    {
        // --- Geometri sabitleri (govde capi = 1 birim) ---
        private const float BodyLift = 0.06f;        // ayaklar govdenin altindan hafif gorunsun
        private const float BodyHeight = 1.2f;       // referans yumurta daha uzun: 1,1 -> 1,2 (tasarimda 1,1)
        private const float TuftAnchorY = BodyHeight - 0.03f; // govde yerel uzayinda tutam tabani (tepe BodyHeight)
        private const float FootRestX = 0.17f;
        private const float FootRestY = 0.075f;
        private const float FootRestZ = 0.10f;

        // --- Poz hedefleri ---
        private const float JumpStretch = 0.25f;
        private const float HitSquash = -0.5f;
        private const float StepDepth = 0.05f;       // kosu adimi: s ~ -0,05

        // --- Ikincil hareket ---
        private const float FootStride = 0.12f;
        private const float FootLift = 0.05f;
        private const float FootSpread = 0.08f;
        private const float HitTuftKick = 2.5f;      // yerel birim/sn
        private const float LaneTuftKick = 2.0f;

        // --- Sendeleme (sersemleme): yanal yay durtusu, LightBouncy (Feel.words "light, bouncy": m 0,45, 2,68 Hz,
        // zeta 0,50, ~%16 asma): hafif govde bir yana savrulur, karsi yana kucuk bir salinimla oturur (yalpa). Sure yok.
        private const float StaggerPeak = 0.16f;     // yerel birim (govde capi 1): tepe yanal kayma
        private const float StaggerBankDeg = 9f;     // ayni durtuyle yan yatis tepesi

        // --- Sevinc sekmeleri: gercek balistik (yercekimi + yer), zamanlayici yok ---
        private const float CheerHopHeight = 0.30f;
        private const float CheerGravity = 25f;
        private const float CheerStretchKick = 6f;   // kalkista uzama darbesi (hiz)
        private const float CheerLandDepth = 0.2f;
        private const int CheerHops = 2;
        private const float CheerSecondHopScale = 0.75f;

        private bool _built;
        private PufoMaterials _mats;

        // Parcalar
        private Transform _body;
        private Transform _tail;
        private Transform _tuft;
        private Transform _footL, _footR;
        private Transform _eyeL, _eyeR;
        private Transform _cheekL, _cheekR;
        private Transform _shadow;
        private GameObject _pupilL, _pupilR, _arcL, _arcR;

        // Yaylar (hepsi Core.Motion.Spring)
        private Spring _s;            // govde ezilme/uzama
        private Spring _lean;         // derece (one egilme pozu)
        private Spring _eyeY;         // goz Y olcegi
        private Spring _tuftScale;
        private Spring3 _tuftPos;     // govde tepesine gecikmeli bagli (rig yerel uzayi)
        private Spring _footRun;      // 0..1 kosu ayak hareketi karisimi
        private Spring _footSpread;   // 0..1 sevinc ayak acilmasi
        private Spring _flip;         // derece: takla (pitch), hedef _flipTarget
        private Spring _roll;         // derece: yuvarlanma (pitch), hedef sabit hizla ilerler
        private Spring _curl;         // 0..1: top gibi kivrilma (yuvarlanirken)
        private Spring _bank;         // derece: Z yatis (serit, kosu sallanmasi, yan yatma)
        private Spring _yaw;          // derece: yaw (serit, sevinc, carpma), hedef _yawTarget
        private Spring _gaze;         // -1..1: goz ofseti
        private Spring _puff;         // 0..1: sisme
        private Spring _ground;       // 0..1: zemin temasi (havada 0)
        private Spring _idleW;        // 0..1: bekleme karisimi
        private Spring _stretchZ;     // 1 = yok: yerel z kalinligi (kizakta dikey); x = 1/(y z) ile hacim korunur
        private Spring _look;         // derece: arkaya bakma / sevinc bakisi / dalista yuz (yaw'a eklenir), hedef _lookTarget
        private Spring _spin;         // derece: piruet (yaw), hedef _spinTarget
        private Spring _smile;        // 0..1: gulumseme (mutlu gozler, yanak)
        private Spring _wink;         // 0..1: goz kirpma (sag goz kapanir)
        private Spring _stagger;      // yerel x: sendeleme yalpasi (LightBouncy), hedef 0
        private Spring _chin;         // 0..1: kayma/dalista cene kalkik (gozler yuzeyde yukari)
        private Spring _tailTuck;     // 0..1: kayma/dalista kuyruk govdeye gomulur
        private Spring _diveFwd;      // 0..1: havada dalista govde one kayar
        private Spring _sideYaw;      // derece: karin ustu yan donus (SlideSidePreset)
        private Spring _sideRoll;     // derece: karin ustu uzun eksen etrafinda yan yatis (SlideSidePreset)
        private float _slideSide = 1f; // yan yatis yonu: son serit degisimi (+1 sag, -1 sol)
        private static readonly Vector3 TailTuckPos = new Vector3(0f, 0.34f, -0.40f);
        // Kuyruk koku (govde yerel): govdenin alt-arka yuzeyinin ~3 cm icinde (kok halkasi govdeye gomulu, alcak)
        private static readonly Vector3 TailAnchor = new Vector3(0f, 0.28f, -0.42f);

        // Kuyruk: TailSegments parca, acilar govde ekseninde (derece; yaw + saga, pitch + yukari). [0] kok.
        // Kok surus hedefini izler; her parca bir oncekini yayla izler (ikincil hareket). Bkz. PufoTuning KUYRUK.
        private const int TailSides = 8;      // halka kose sayisi (320 px hedefte yeterince yuvarlak)
        private const int TuftRings = 5;      // uc tutamin ic enlem halkasi sayisi
        private const float TailSubStep = 1f / 240f; // zincirin ortak alt adimi (Spring ile ayni)
        private Spring[] _tailYaw, _tailPitch;
        private float _tailPhase;             // rad: sallanma fazi (sabit acisal hiz; kosuda adim ritminden)
        private float _tailDriveYaw, _tailDrivePitch; // onceki karenin surus degeri (alt adimlarda dogrusal)
        private float _tailBodyYaw;           // onceki karenin govde yaw'i (derece): parcalar eylemsizlikle geride kalir
        private bool _tailLimp;
        private Vector3 _lastPos;
        private float _vxLocal;               // rig yerel yanal hiz (m/sn; yalniz gorsel)
        private Mesh _tailMesh;
        private Vector3[] _tailV, _tailN, _tailJ, _tailT, _tailN1;
        private Vector3 _tailAnchorLocal, _tailTuftLocal;
        // tutamin karin ustu yonu (rig yerel): yukari ve kameraya (arkaya) dogru
        private static readonly Vector3 TuftSideDir = new Vector3(0f, 0.45f, -0.89f);

        // Arkaya bakma adimlari: gecis kararlari yaylarin konum/hizindan (zamanlayici yok)
        private enum LookStep { None, Turn, Smile, Wink, Return }
        private LookStep _lookStep;
        private float _lookAccum;     // rad: kosarken LookBackRate ile ilerleyen faz; 2 pi'de bakis
        private float _lookTarget, _spinTarget, _spinSide = 1f;
        private bool _lookShort;
        private int _lookIndex, _jumpIndex, _pendingSpinTurns;

        // HISS A: s yayinin gecici fazi (hazirlik ezilmesi / dusuk sonumlu inis). Faz sonu konumdan/hizdan karar verilir.
        private enum SquashPhase { None, Crouch, Land, SlideTuck, SlideSoft }

        // Kayma: evre + takla tabani (hedef acinin one esdegeri; Rewrap ile birlikte kayar)
        private PufoSlidePhase _slidePhase;
        private float _rollBase;
        private bool _slideDiving;
        private float _slideRemaining01 = 1f;
        private SquashPhase _sqPhase;
        private float _launchPeak;
        private int _pendingTurns;
        private float _jellyM, _jellyK, _jellyC;

        // Dikey hiz (rig konumundan olculur; yalniz gorsel hedefler icin) ve havadaki karisimlar
        private float _lastY;
        private bool _hasLastY;
        private float _vy;
        private float _fallSpeed;
        private bool _flying;

        private float _flipTarget, _rollTarget, _yawTarget, _puffTarget;

        private PufoState _state = PufoState.Idle;
        private float _runPhase;      // radyan; hizli sabit aci hizi, sure degil
        private int _lastStepIdx = -1;
        private float _stepImpulse;
        private float _hopY, _hopV;
        private int _hopsLeft;
        private float _hopLandDepth = CheerLandDepth;
        private int _lane = 1;
        private int _hitSide = 1;
        private float _idlePhase, _gazePhaseA, _gazePhaseB, _idleHopPhase, _tuftPhase;
        private float _breath;
        private Vector3 _tuftOffset;
        private float _groundWorldY;
        private bool _reduced;

        private Vector3 _footLBase, _footRBase;
        private Vector3 _cheekLRest, _cheekRRest, _cheekScale;

        /// <summary>0..1: kosu hizi. Adim ritmini (RunCadence), kuyruk yatisini, one egilmeyi ve yuvarlanma hizini surer.</summary>
        public float RunSpeed01
        {
            get => _runSpeed01;
            set => _runSpeed01 = Mathf.Clamp01(value);
        }
        private float _runSpeed01 = 1f;

        /// <summary>
        /// 0..1: yuksek ziplama guclendiricisi gucu (PlayerController ziplama carpani > 1 iken 1, yoksa 0).
        /// >= PufoTuning.DoubleFlipThreshold ise Jumped cift takla atar. Baglama sahne tellerinde.
        /// </summary>
        public float JumpPower01
        {
            get => _jumpPower01;
            set => _jumpPower01 = Mathf.Clamp01(value);
        }
        private float _jumpPower01;

        /// <summary>Adim/sn; hizdan gelir.</summary>
        public float RunCadence => PufoMath.RunCadence(_runSpeed01);

        /// <summary>
        /// true: s her zaman 0, tutam sabit, ayak/sekme/donus/yatis/puf yok; pozlar (egilme, goz) yine okunur.
        /// true yapilinca donus ve puf yaylari aninda sifirlanir.
        /// </summary>
        public bool ReducedMotion
        {
            get => _reduced;
            set
            {
                bool was = _reduced;
                _reduced = value;
                if (value && _built) ResetMotion();
                // Kayarken hareket geri acilirsa kizak pozuna (one) gecilir: dik ve uzamis govde kalmasin.
                if (!value && was && _built && _state == PufoState.Slide)
                {
                    _slidePhase = PufoSlidePhase.Roll;
                    _rollBase = PufoMath.ForwardEquivalent(PufoTuning.SlidePoseDeg, _roll.Value, PufoTuning.SlideBackSlack);
                }
            }
        }

        /// <summary>
        /// Havada egilme sirada (PlayerController her kare yazar: _slideQueued ve havada). Yukselen kenar bas one dalis
        /// pozunu baslatir; inen kenar (ziplama tamponu iptal etti ya da egilmeden indi) govdeyi one dik pozla toplar.
        /// Inince gelen Slid olayi dalistan devam eder (hazirlik cokmesi yok, temas daha tok).
        /// </summary>
        public bool SlideDiving
        {
            get => _slideDiving;
            set
            {
                if (value == _slideDiving) return;
                _slideDiving = value;
                if (!_built || ReducedMotion || _state == PufoState.Hit || _state == PufoState.Slide) return;
                if (value)
                {
                    _slidePhase = PufoSlidePhase.Dive;
                    _rollBase = PufoMath.ForwardEquivalent(PufoTuning.SlideDiveAirDeg, _roll.Value, PufoTuning.SlideBackSlack);
                    RollSpring(PufoTuning.SlideRollPreset);
                    _tuftPos.Impulse(new Vector3(0f, 1.2f, -1.6f)); // tutam yukari-geri savrulur
                    _eyeY.Impulse(PufoTuning.LookEyeKick);
                }
                else if (_slidePhase == PufoSlidePhase.Dive)
                {
                    _slidePhase = PufoSlidePhase.None;
                    _rollBase = PufoMath.NearestEquivalent(0f, _roll.Value);
                }
            }
        }

        /// <summary>
        /// Kalan egilme suresi orani 0..1 (PlayerController her kare yazar; egilmiyorken 1). Son SlideRisePrepBand'da
        /// kizak kalkisa hazirlanir (bas kalkar). Tavan altinda beklerken 0'da kalir. Yazan yoksa 1 (hazirlik yok).
        /// </summary>
        public float SlideRemaining01
        {
            get => _slideRemaining01;
            set => _slideRemaining01 = float.IsNaN(value) ? 1f : Mathf.Clamp01(value);
        }

        /// <summary>Yan donus yayinin acisi (derece; test).</summary>
        public float SideYawDeg => _sideYaw != null ? _sideYaw.Value : 0f;

        /// <summary>Uzun eksen etrafinda yan yatis yayinin acisi (derece; saga yatis negatif; test).</summary>
        public float SideRollDeg => _sideRoll != null ? _sideRoll.Value : 0f;

        /// <summary>Yan yatis yonu (+1 sag, -1 sol): son egilmede son serit degisimi yonu (test).</summary>
        public float SlideSide => _slideSide;

        /// <summary>Govdenin bas ekseninin (yerel y) yatay duzlemde ileriden sapmasi (derece, + sag): yan yatis (test).</summary>
        public float HeadingDeg
        {
            get
            {
                if (_body == null) return 0f;
                Vector3 up = transform.InverseTransformDirection(_body.up);
                return Mathf.Atan2(up.x, up.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Kayma temas sayaci: dalis karin ustu poza degdikce artar (VfxDirector temas tozunu bu anda cikarir).</summary>
        public int SlideContacts { get; private set; }

        /// <summary>Cene kalkikligi 0..1 (kayma/dalis yuz ifadesi; test).</summary>
        public float Chin01 => _chin != null ? _chin.Value : 0f;

        /// <summary>Kayma evresi (test/izleme).</summary>
        public PufoSlidePhase SlidePhase => _slidePhase;

        /// <summary>Takla/kizak yayinin acisi (derece; pitch'e eklenir). Kizakta ~SlidePoseDeg (sarilmis olabilir).</summary>
        public float RollAngle => _roll != null ? _roll.Value : 0f;

        /// <summary>Kalkisa hazirlik 0..1 (kalan sure oranindan; yalniz kizakta).</summary>
        public float SlidePrep01 =>
            _state == PufoState.Slide && _slidePhase == PufoSlidePhase.Hold
                ? PufoMath.SlidePrep01(_slideRemaining01, PufoTuning.SlideRisePrepBand) : 0f;

        public PufoState State => _state;

        /// <summary>Govde ezilme degeri (scaleY = 1 + S).</summary>
        public float S => _s != null ? _s.Value : 0f;

        /// <summary>Istenen puf miktari (0..1); ReducedMotion'da her zaman 0.</summary>
        public float Puff01 => _puffTarget;

        /// <summary>Zemin dunya yuksekligi: golge ve yukseklik buna gore. Varsayilan: kurulumdaki y; daha alcak y gorulunce iner.</summary>
        public float GroundWorldY
        {
            get => _groundWorldY;
            set => _groundWorldY = value;
        }

        public bool IsBuilt => _built;

        /// <summary>Govde pivotu ("Body"): olcek burada.</summary>
        public Transform Body => _body;

        /// <summary>Takla ya da piruet acisal hizi (derece/sn; buyuk olan). Artil goruntu efekti (VfxDirector) okur.</summary>
        public float FlipSpeed
        {
            get
            {
                if (_flip == null) return 0f;
                return Mathf.Abs(_spin.Velocity) > Mathf.Abs(_flip.Velocity) ? _spin.Velocity : _flip.Velocity;
            }
        }

        /// <summary>Govde merkezinin dunya konumu (efektler buradan cikar).</summary>
        public Vector3 BodyCenter => _body != null ? _body.TransformPoint(new Vector3(0f, BodyHeight * 0.5f, 0f)) : transform.position;

        /// <summary>Rig konumundan olculen dikey hiz (m/sn, dunya).</summary>
        public float VerticalSpeed => _vy;

        /// <summary>Son inisin dusus hizi (m/sn): ezilme derinligi buna orantili (PufoMath.LandDepth).</summary>
        public float LastLandingSpeed { get; private set; }

        /// <summary>Balistik sekme yuksekligi (sevinc, bekleme, egilme cikisi; yerel birim).</summary>
        public float HopHeight => _hopY;

        /// <summary>Yerel z kalinlik carpani (1 = yok; kizakta &lt; 1: yatik govde dikeyde yassi, x ile hacim korunur).</summary>
        public float StretchZ => _stretchZ != null ? _stretchZ.Value : 1f;

        /// <summary>true: hazirlik ezilmesi suruyor (zipla komutundan sonra, firlama durtusune dek).</summary>
        public bool IsCrouching => _sqPhase == SquashPhase.Crouch;

        /// <summary>
        /// Bir sonraki engele mesafe (m, kosu yonunde; engel yoksa +sonsuz). Arkaya bakma yalniz bu
        /// PufoMath.LookSafeDistance'tan buyukken baslar/surer. null: engel bilgisi yok (her zaman guvenli).
        /// GameWiring WorldStreamer.ActiveChunks'tan baglar.
        /// </summary>
        public Func<float> NextObstacleDistance { get; set; }

        /// <summary>0..1: kombo heyecani (GameWiring: ComboState.SmoothLevel / 5). Arkaya bakmayi siklastirir.</summary>
        public float Excite01
        {
            get => _excite01;
            set => _excite01 = Mathf.Clamp01(value);
        }
        private float _excite01;

        /// <summary>Piruet secimi ve donus yonu tohumu (PufoMath.IsPirouette / TurnSide).</summary>
        public int TrickSeed { get; set; } = 7;

        /// <summary>true: arkaya bakiyor (donus, gulumseme ya da goz kirpma; geri donus haric).</summary>
        public bool IsLookingBack => _lookStep == LookStep.Turn || _lookStep == LookStep.Smile || _lookStep == LookStep.Wink;

        /// <summary>Baslatilan bakis sayisi (test/izleme).</summary>
        public int LookBackCount { get; private set; }

        /// <summary>Engel yaklasinca ya da durum degisince yarida kesilen bakis sayisi (test/izleme).</summary>
        public int LookAbortCount { get; private set; }

        /// <summary>Arkaya bakma fazi 0..1 (1'de bakis guvenli ani bekler).</summary>
        public float LookPhase01 => _lookAccum / (2f * Mathf.PI);

        /// <summary>Son ziplama piruet miydi (takla yerine).</summary>
        public bool LastJumpPirouette { get; private set; }

        /// <summary>Toplam govde yaw'i (derece; serit + bakis + piruet + carpma). Sarilmamis.</summary>
        public float TotalYaw => (_yaw != null ? _yaw.Value : 0f) + (_look != null ? _look.Value : 0f) + (_spin != null ? _spin.Value : 0f);

        /// <summary>Bakis yaw'i (derece).</summary>
        public float LookYaw => _look != null ? _look.Value : 0f;
        /// <summary>Piruet yaw'i (derece).</summary>
        public float SpinYaw => _spin != null ? _spin.Value : 0f;

        /// <summary>Gulumseme (0..1) ve goz kirpma (0..1).</summary>
        public float Smile01 => _smile != null ? _smile.Value : 0f;
        public float Wink01 => _wink != null ? _wink.Value : 0f;

        /// <summary>Kuyruk parca sayisi.</summary>
        public int TailSegmentCount => _tailYaw != null ? _tailYaw.Length : 0;

        /// <summary>i. kuyruk parcasinin govde eksenindeki yaw / pitch acisi (derece; test).</summary>
        public float TailYawDeg(int i) => _tailYaw[i].Value;
        public float TailPitchDeg(int i) => _tailPitch[i].Value;

        /// <summary>Kuyruk kokunun ve uc tutam merkezinin rig yerel konumu (son Apply).</summary>
        public Vector3 TailAnchorLocal => _tailAnchorLocal;
        public Vector3 TailTuftLocal => _tailTuftLocal;

        /// <summary>Kuyruk mesh'i (tek MeshRenderer; koseler "Tail" nesnesinin yerel uzayinda, nesne tutam merkezinde).</summary>
        public Mesh TailMesh => _tailMesh;

        /// <summary>Kokten en uzak kuyruk kosesinin mesafesi (m, rig yerel; test: TailMaxReach).</summary>
        public float TailReachNow()
        {
            float m = 0f;
            if (_tailV == null) return m;
            for (int i = 0; i < _tailV.Length; i++) m = Mathf.Max(m, (_tailV[i] + _tailTuftLocal - _tailAnchorLocal).magnitude);
            return m;
        }

        /// <summary>Kuyrugun en one (kosu yonu, rig yerel +z) uzanan kosesi (m; test: yol tarafina uzanmaz).</summary>
        public float TailFrontNow()
        {
            float m = float.MinValue;
            if (_tailV == null) return 0f;
            for (int i = 0; i < _tailV.Length; i++) m = Mathf.Max(m, _tailV[i].z + _tailTuftLocal.z);
            return m;
        }

        /// <summary>Kuyrugun en yuksek kosesi (m, rig yerel y; test: TailMaxHeight).</summary>
        public float TailTopNow()
        {
            float m = float.MinValue;
            if (_tailV == null) return 0f;
            for (int i = 0; i < _tailV.Length; i++) m = Mathf.Max(m, _tailV[i].y + _tailTuftLocal.y);
            return m;
        }

        /// <summary>Iki goz arasi noktanin dunya konumu (yuz yonu testi).</summary>
        public Vector3 FaceWorld => _eyeL != null ? 0.5f * (_eyeL.position + _eyeR.position) : transform.position;

        private void Awake()
        {
            Build();
        }

        private void OnEnable()
        {
            PlayerEvents.Jumped += OnJumped;
            PlayerEvents.Landed += OnLanded;
            PlayerEvents.Slid += OnSlid;
            PlayerEvents.SlideEnded += OnSlideEnded;
            PlayerEvents.Hit += OnHit;
            PlayerEvents.LaneChanged += OnLaneChanged;
        }

        private void OnDisable()
        {
            PlayerEvents.Jumped -= OnJumped;
            PlayerEvents.Landed -= OnLanded;
            PlayerEvents.Slid -= OnSlid;
            PlayerEvents.SlideEnded -= OnSlideEnded;
            PlayerEvents.Hit -= OnHit;
            PlayerEvents.LaneChanged -= OnLaneChanged;
        }

        private void OnDestroy()
        {
            _mats?.Dispose();
            if (_tailMesh != null)
            {
                if (Application.isPlaying) Destroy(_tailMesh); else DestroyImmediate(_tailMesh);
                _tailMesh = null;
            }
        }

        private void LateUpdate()
        {
            Advance(Time.deltaTime);
        }

        // ------------------------------------------------------------------ Olaylar
        // Olay isleyicileri public: yakalama araci (duzenleyicide OnEnable calismaz) elle cagirabilir.

        public void OnJumped()
        {
            if (!_built || _state == PufoState.Hit) return;
            _fallSpeed = 0f;
            SetState(PufoState.Jump);
            if (ReducedMotion) return;
            bool power = _jumpPower01 >= PufoTuning.DoubleFlipThreshold;
            // Takla ya da piruet firlamada baslar (hazirlik ezilmesi donusle ortulmesin): bkz. LaunchFlip.
            // Ilk ziplama takla; sonra her ikiliden tam biri piruet (yaw tam tur: yuz bir an kameraya bakar).
            int idx = _jumpIndex++;
            LastJumpPirouette = PufoMath.IsPirouette(TrickSeed, idx);
            if (LastJumpPirouette)
            {
                _pendingSpinTurns = power ? PufoTuning.PowerPirouetteTurns : PufoTuning.PirouetteTurns;
                _spinSide = PufoMath.TurnSide(TrickSeed, idx);
            }
            else _pendingTurns = power ? PufoTuning.PowerFlipTurns : PufoTuning.FlipTurns;

            // Hazirlik (yalniz gorsel; fizik kalkisi PlayerController'da aninda): ezilme durtusu, dipte firlama
            if (_hopY <= 0.001f) { _hopsLeft = 0; _hopV = 0f; } // egilme cikis sekmesi ziplamayla iptal (atlama yok)
            _launchPeak = PufoTuning.LaunchS + (power ? PufoTuning.PowerLaunchExtra : 0f);
            if (_sqPhase == SquashPhase.SlideSoft)
            {
                // kaymadan ziplama: uzamis govde yumusak yayla ziplama pozuna gider (sert cokme/firlama yok); takla hemen
                ForceEndSquash(); // jole: uzun boy takla basinda hizla kisalir
                RollSpring(SpringPreset.AirySoft); // dogrulma takla altinda yumusak (donus hizlari ust uste binmesin)
                SideSprings(SpringPreset.AirySoft);
                _jumpFromSlide = true;
                Spring g = SpringPresets.Create(PufoTuning.SlideHoldSPreset); // havaya gecis yumusak: merkez zeminden yavas ayrilir
                PufoMath.SetParams(_ground, g.Mass, g.Stiffness, g.Damping);
                LaunchFlip();
            }
            else if (_s.Value > PufoTuning.SlideTuckMaxS)
            {
                // Uzamis govdeden (kaymadan ziplama) hazirlik cokmesi yok: sert cokme yayi govdeyi bir karede ters ucuna
                // savuruyordu (30 Hz'de olculdu). Dogrudan firlama (konum/hizdan; durumdan karar).
                PufoMath.Launch(_s, JumpStretch, _launchPeak, _jellyM, _jellyK, _jellyC);
                _sqPhase = SquashPhase.None;
                RollSpring(SpringPreset.AirySoft); // kaymadan ziplama: dogrulma takla altinda yumusak
                SideSprings(SpringPreset.AirySoft);
                _jumpFromSlide = true;
                LaunchFlip();
            }
            else
            {
                ForceEndSquash();
                PufoMath.BeginCrouch(_s);
                _sqPhase = SquashPhase.Crouch;
            }
            _tuftPos.Impulse(new Vector3(0f, -PufoTuning.JumpTuftKick, 0f));
            _tailPitch[0].Impulse(PufoTuning.TailJumpKick); // kalkista kuyruk geride (asagi) kalir, havada yukari dalgalanir
            _eyeY.Impulse(PufoTuning.CrouchEyeKick);
        }

        public void OnLanded()
        {
            if (!_built || _state == PufoState.Hit) return;
            float fall = _fallSpeed;
            _fallSpeed = 0f;
            LastLandingSpeed = fall;
            if (_jumpFromSlide)
            {
                _jumpFromSlide = false;
                Spring g0 = SpringPresets.Create(SpringPreset.LightSnappy); // zemin yayi varsayilanina doner
                PufoMath.SetParams(_ground, g0.Mass, g0.Stiffness, g0.Damping);
            }
            SetState(PufoState.Run);
            if (ReducedMotion) return;
            // Inis agirligi: dusus hizina orantili ezilme, dusuk sonumlu yay -> asma + toparlanma
            ForceEndSquash();
            PufoMath.BeginLand(_s, fall);
            _sqPhase = SquashPhase.Land;
            float k = 0.5f + Mathf.Clamp01(fall / PufoTuning.LandRefSpeed);
            _lean.Impulse(PufoTuning.LandNodKick * k);
            _tuftPos.Impulse(new Vector3(0f, -PufoTuning.LandTuftKick * k, 0f));
            _tailPitch[0].Impulse(PufoTuning.TailLandKick * k); // kuyruk asagi carpar, yayla kalkar
            _eyeY.Impulse(PufoTuning.LandEyeKick);
            // yarim kalmis takla/piruet en yakin (ileri) tam turda biter; sonra mod 360 gorunmez sarilir
            _flipTarget = PufoMath.SettleTurn(_flip.Value, _flip.Velocity, _flip.Mass, _flip.Damping, PufoTuning.TurnSettleBias);
            _spinTarget = _spinSide * PufoMath.SettleTurn(_spinSide * _spin.Value, _spinSide * _spin.Velocity, _spin.Mass, _spin.Damping, PufoTuning.TurnSettleBias);
        }

        public void OnSlid()
        {
            if (!_built || _state == PufoState.Hit) return;
            // Havadan (dalis evresi ya da ziplama durumunda) gelen egilme hazirliksiz takladan devam eder
            bool fromAir = _slidePhase == PufoSlidePhase.Dive || _state == PufoState.Jump;
            SetState(PufoState.Slide);
            if (ReducedMotion) { _slidePhase = PufoSlidePhase.Hold; return; }
            _rollBase = PufoMath.ForwardEquivalent(PufoTuning.SlidePoseDeg, _roll.Value, PufoTuning.SlideBackSlack);
            RollSpring(PufoTuning.SlideRollPreset);
            _collapse = false;
            SideSprings(PufoTuning.SlideSidePreset);
            _slideSide = _hitSide >= 0 ? 1f : -1f; // son serit degisimi yonu (yoksa sag)
            _jumpedIntoSlide = fromAir;
            // Hazirlik cokmesi yalniz govde dik ve sakinken (durumdan): kalkis/sekme yarida yeniden egilmede sert cokme
            // yayi yukari giden govdeyi bir iki karede asagi cekerdi (olculdu: 60 Hz'de 0,37 olcek adimi). Oradan dogrudan takla.
            bool settled = Mathf.Abs(Mathf.DeltaAngle(_roll.Value, 0f)) < PufoTuning.SlideTuckMaxRollDeg
                           && Mathf.Abs(_s.Value) < PufoTuning.SlideTuckMaxS && _hopY <= 0.001f;
            if (fromAir || !settled)
            {
                _slidePhase = PufoSlidePhase.Roll;
            }
            else
            {
                // Hazirlik: sert cokme yayi (Crouch), dibe inince (hiz >= 0) takla baslar (StepSquash)
                _slidePhase = PufoSlidePhase.Tuck;
                ForceEndSquash();
                PufoMath.SetParams(_s, PufoTuning.CrouchMass, PufoTuning.CrouchStiffness, PufoTuning.CrouchDamping);
                _s.Impulse(PufoMath.ImpulseToReach(_s, PufoTuning.SlideTuckS));
                _sqPhase = SquashPhase.SlideTuck;
                _eyeY.Impulse(PufoTuning.CrouchEyeKick);
            }
            _tuftPos.Impulse(new Vector3(0f, 0.6f, -2.2f)); // tutam geride kalir
        }

        public void OnSlideEnded()
        {
            if (!_built || _state != PufoState.Slide) return;
            SetState(PufoState.Run); // EnterState: evre biter, takla tabani one dik esdegere (dogrulma)
            if (ReducedMotion) return;
            // Ayaga kalkis: uzama + minik sekme (balistik), tutam asagi gecikir
            // kalkis darbesi mevcut s'e gore sinirli: tepe en cok min(SlideExitS, RunMaxS - s) (dalistan kalan s ustune binmesin)
            // Kok neden (Run y 1,131): darbe s yayinin o anki ayariyla (temas: kritik Rise, m 1 k 400) hesaplanip
            // bir sonraki karede yay joleye (m 0,45) donunce ayni hiz ~0,09 fazladan asiyordu. Uzamamis govdede (s <= hazirlik)
            // once jole ayarina gecilir: darbe ve yay tutarli.
            if (_sqPhase == SquashPhase.SlideSoft && _s.Value <= PufoTuning.SlidePrepS) ForceEndSquash();
            float exitPeak = Mathf.Min(PufoTuning.SlideExitS, PufoTuning.RunMaxS - _s.Value);
            if (exitPeak > 0f) _s.Impulse(PufoMath.ImpulseToPeakAbout(_s, 0f, exitPeak));
            _hopsLeft = 1;
            _hopLandDepth = 0f; // Kosuya donuste y <= 1,1: kalkis sekmesinin inis ezilmesi/asmasi yok
            LaunchHop(PufoTuning.SlideExitHopScale, 0f);
            _tuftPos.Impulse(new Vector3(0f, -1.6f, 0f));
        }

        public void OnHit()
        {
            if (!_built) return;
            SetState(PufoState.Hit);
        }

        public void OnLaneChanged(int lane)
        {
            if (!_built) return;
            int delta = lane - _lane; // varsayim: serit indeksi artinca +X (sag)
            _lane = lane;
            if (delta == 0 || ReducedMotion || _state == PufoState.Hit) return;
            float dir = Mathf.Sign(delta);
            _hitSide = (int)dir;
            _tuftPos.Impulse(new Vector3(-dir * LaneTuftKick, 0f, 0f)); // tutam hareketin tersine kalir
            _tailYaw[0].Impulse(-dir * PufoTuning.LaneTailKick);       // kuyruk de geride savrulur (zincir gec yetisir)
            // yatis ve yaw: olay anindaki serit farkindan tepe acisi; yay geri toplar
            _bank.Impulse(PufoMath.ImpulseToPeak(_bank, PufoMath.BankPeak(delta)));
            _yaw.Impulse(PufoMath.ImpulseToPeak(_yaw, PufoMath.YawPeak(delta)));
            _gaze.Impulse(PufoMath.ImpulseToPeak(_gaze, dir * PufoTuning.LaneGlance)); // goz hareket yonune kayar
        }

        // ------------------------------------------------------------------ Genel API

        /// <summary>Durumu degistirir; yaylar mevcut konum/hizdan yeni hedefe gider.</summary>
        public void SetState(PufoState state)
        {
            if (!_built) Build();
            if (state == _state) return;
            PufoState prev = _state;
            _state = state;
            EnterState(prev, state);
        }

        private void EnterState(PufoState prev, PufoState state)
        {
            // Gecici s fazi durum degisince biter (yay ayari jole'ye doner; konum/hiz korunur)
            EndSquashPhase();
            // Kaymadan cikis (kalkis, ziplama, carpma): takla one dik esdegerde toplanir (mevcut aci/hizdan; geri sarma yok).
            // Dalis evresi yalniz carpmada biter (inis -> Slid dalistan devam eder; inen kenar SlideDiving'de).
            if (prev == PufoState.Slide || (state == PufoState.Hit && _slidePhase == PufoSlidePhase.Dive))
            {
                _slidePhase = PufoSlidePhase.None;
                if (_roll != null)
                {
                    _rollBase = PufoMath.NearestEquivalent(0f, _roll.Value);

                    // Toplama sert kritik sonumlu yayla (hazirlikta baslamadiysa burada); dogrulma cevik kritik sonumlu
                    SetCollapse(true);
                    PufoMath.SetParams(_roll, PufoTuning.RiseMass, PufoTuning.RiseStiffness, PufoTuning.RiseDamping);
                }
            }
            // Carpmadan cikinca yarim tur geri
            if (prev == PufoState.Hit)
                _yawTarget = Mathf.Round(_yawTarget / 360f) * 360f;

            if (state == PufoState.Hit && !ReducedMotion)
            {
                _tuftPos.Impulse(new Vector3(HitTuftKick, 0f, 0f)); // tutam yana savrulur
                _lean.Impulse(PufoTuning.HitBackKick);              // geriye yassilma
                _yawTarget = Mathf.Round(_yawTarget / 360f) * 360f + PufoTuning.HitTurnDeg; // yarim tur
                _spinTarget = Mathf.Round(_spinTarget / 360f) * 360f;
                _yaw.Impulse(PufoTuning.HitTurnKick);
            }
        }

        /// <summary>
        /// Sendeleme (sersemleme): govde dir yonune (+1 sag, -1 sol) yanal yay durtusuyle yalpalar, tutam ters yana
        /// savrulur. amount 0..1 tepe olcegi (Grumbo yakalayinca damla vuruslari kucuk titreme verir). Yildiz/kus/nokta yok.
        /// ReducedMotion'da etkisiz (tek poz).
        /// </summary>
        public void Stagger(float dir, float amount = 1f)
        {
            if (!_built || ReducedMotion || dir == 0f) return;
            float s = Mathf.Sign(dir) * Mathf.Clamp01(amount);
            _stagger.Impulse(PufoMath.ImpulseToPeak(_stagger, s * StaggerPeak));
            _bank.Impulse(PufoMath.ImpulseToPeak(_bank, -s * StaggerBankDeg));
            _tuftPos.Impulse(new Vector3(-s * HitTuftKick, 0f, 0f));
            _tailYaw[0].Impulse(-s * PufoTuning.TailStaggerKick);
        }

        /// <summary>
        /// Dokunulmazlik konturu: w 0..1 -&gt; kontur Ink'ten CoinLight'a dogru, parlaklik (goreli luminans) degisimi en cok
        /// InvulnerableGlow.GlowBrightnessAmplitude (%15). Dalga cagirandan (InvulnerableGlow); burada yalniz renk girisi.
        /// </summary>
        public void SetOutlineGlow(float w01)
        {
            float w = Mathf.Clamp01(w01);
            if (!_built || Mathf.Abs(w - _outlineGlow) < 1e-4f) return;
            _outlineGlow = w;
            Color ink = Palette.Ink, light = Palette.CoinLight;
            float mix = Bendrunner.Core.Chase.InvulnerableGlow.GlowBrightnessAmplitude / Mathf.Max(1e-3f, Luminance(light) - Luminance(ink));
            OutlineColor = Color.Lerp(ink, light, w * mix);
            _mats.SetOutlineColor(OutlineColor);
        }

        private float _outlineGlow;

        /// <summary>Anlik kontur rengi (test).</summary>
        public Color OutlineColor { get; private set; } = Palette.Ink;

        /// <summary>Goreli luminans (Rec. 709 katsayilari, renk degerleri 0..1).</summary>
        public static float Luminance(Color c)
        {
            return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        }

        /// <summary>Sendeleme yalpasinin anlik yanal ofseti (yerel birim; test).</summary>
        public float StaggerOffset => _stagger != null ? _stagger.Value : 0f;

        /// <summary>Sevinc: durum Cheer + yerinde 360 derece yaw donusu + iki sekme (yay durtusu + balistik sekme).</summary>
        public void Cheer()
        {
            SetState(PufoState.Cheer);
            if (ReducedMotion) return;
            _yawTarget = Mathf.Round(_yawTarget / 360f) * 360f + 360f;
            _hopsLeft = CheerHops;
            _hopLandDepth = CheerLandDepth;
            LaunchHop(1f, CheerStretchKick);
        }

        /// <summary>
        /// Puf (sisme): amount01 0..1. Govde ve yanaklar buyur, gozler yuvarlaklasir, kuyruk titrer, tutam kabarir;
        /// gecis JellyBody yayiyla (yumusak, asmali). SetPuff(0) normale doner. ReducedMotion'da etkisiz.
        /// </summary>
        public void SetPuff(float amount01)
        {
            if (!_built) Build();
            if (ReducedMotion) return;
            _puffTarget = Mathf.Clamp01(amount01);
        }

        /// <summary>
        /// Minik yumusak ezilme durtusu (inis, dokunma, coin): axis01 buyuklugu (0..1) siddeti, baskin Y ise
        /// ezilir, baskin yatay (x/z) ise uzar; yatay bilesenler hafif yatis/egilme verir. ReducedMotion'da etkisiz.
        /// </summary>
        public void Squish(Vector3 axis01)
        {
            if (!_built) Build();
            if (ReducedMotion) return;
            float mag = Mathf.Clamp01(axis01.magnitude);
            if (mag <= 0f) return;
            float lateral = Mathf.Max(Mathf.Abs(axis01.x), Mathf.Abs(axis01.z));
            float depth = PufoTuning.SquishDepth * mag;
            if (Mathf.Abs(axis01.y) >= lateral)
                _s.Impulse(PufoMath.ImpulseToReach(_s, depth));                // ezilir
            else
                _s.Impulse(-PufoMath.ImpulseToReach(_s, depth));               // yandan sikilinca uzar
            _bank.Impulse(-axis01.x * 40f);
            _lean.Impulse(axis01.z * 40f);
        }

        /// <summary>
        /// Arkaya bakma (omuz ustunden yuz): yalniz kosarken, engel guvenliyken, ReducedMotion kapaliyken baslar.
        /// shortGlance: gulumsemesiz kisa bakis (yalniz goz kirpma). Baslarsa true.
        /// </summary>
        public bool LookBack(bool shortGlance = false)
        {
            if (!_built) Build();
            if (ReducedMotion || _state != PufoState.Run || IsLookingBack || !ObstacleSafe()) return false;
            _lookStep = LookStep.Turn;
            _lookShort = shortGlance;
            _lookAccum = 0f;
            _lookTarget = PufoMath.TurnSide(TrickSeed, 500 + _lookIndex++) * PufoTuning.LookBackDeg;
            LookBackCount++;
            return true;
        }

        /// <summary>Sevinc ani (guclendirici, kombo seviyesi): kisa donup bakma (LookBack kurallariyla).</summary>
        public bool JoyGlance()
        {
            return LookBack(PufoTuning.JoyGlanceShort);
        }

        /// <summary>Test/yakalama: rig'i o duruma zorla; yaylari seconds boyunca 1/60 adimlarla oturtur.</summary>
        public void DebugForcePose(PufoState state, float seconds)
        {
            Build();
            _hopsLeft = 0; _hopV = 0f; _hopY = 0f;
            PufoState prev = _state;
            _state = state; // olay yan etkisi olmadan (carpma tutam/yaw darbesi dahil degil)
            if (state == PufoState.Hit) EnterState(prev, state);
            ForceEndSquash();
            if (state == PufoState.Slide)
            {
                _slidePhase = ReducedMotion ? PufoSlidePhase.Hold : PufoSlidePhase.Roll;
                if (!ReducedMotion) _rollBase = PufoMath.ForwardEquivalent(PufoTuning.SlidePoseDeg, _roll.Value, PufoTuning.SlideBackSlack);
            }
            else
            {
                _slidePhase = PufoSlidePhase.None;
                _rollBase = PufoMath.NearestEquivalent(0f, _roll.Value);
            }
            const float dt = 1f / 60f;
            int steps = Mathf.CeilToInt(Mathf.Max(0f, seconds) / dt);
            for (int i = 0; i < steps; i++) Advance(dt);
        }

        // ------------------------------------------------------------------ Ilerletme

        private struct Targets
        {
            public float S, Lean, Eye, TuftScale, Spread, Run, Bank, Curl, Ground, Gaze;
        }

        /// <summary>Rig'i dt kadar ilerletir (LateUpdate Time.deltaTime ile cagirir; test elle cagirabilir).</summary>
        public void Advance(float dt)
        {
            if (!_built || !(dt > 0f)) return;
            if (dt > Spring.MaxDt) dt = Spring.MaxDt;

            bool still = ReducedMotion;
            if (transform.position.y < _groundWorldY) _groundWorldY = transform.position.y;

            // Dikey hiz ve ucus (yalniz gorsel hedefler): rig konumundan; isinlanma sicramasi kirpilir
            float wy = transform.position.y;
            _vy = _hasLastY ? Mathf.Clamp((wy - _lastY) / dt, -40f, 40f) : 0f;
            // yanal hiz (rig ekseninde; kuyruk savrulmasi): ayni kirpma
            _vxLocal = _hasLastY ? Mathf.Clamp(Vector3.Dot(transform.position - _lastPos, transform.right) / dt, -40f, 40f) : 0f;
            _lastPos = transform.position;
            _lastY = wy;
            _hasLastY = true;
            _flying = wy - _groundWorldY > PufoTuning.AirMinHeight;
            if (_flying) _fallSpeed = Mathf.Max(_fallSpeed, -_vy);

            Targets t = GetTargets(_state, still);
            bool sliding = !still && _state == PufoState.Slide;
            if (sliding && _slidePhase == PufoSlidePhase.Roll &&
                Mathf.Abs(_roll.Value - _rollBase) < PufoTuning.SlideArriveDeg) SlideContact();

            // Kosu fazi + adim darbesi
            if (!still && _state == PufoState.Run && _runSpeed01 > 0f)
            {
                _runPhase += RunCadence * Mathf.PI * dt;
                int idx = Mathf.FloorToInt((_runPhase - 0.5f * Mathf.PI) / Mathf.PI);
                if (idx != _lastStepIdx)
                {
                    _lastStepIdx = idx;
                    if (_sqPhase != SquashPhase.SlideSoft) _s.Impulse(_stepImpulse); // jole icin hesapli adim; yumusak fazda yok
                }
                if (_runPhase >= 2f * Mathf.PI)
                {
                    _runPhase -= 2f * Mathf.PI;
                    _lastStepIdx -= 2;
                }
                t.Bank = PufoTuning.RunSwayDeg * Mathf.Sin(_runPhase); // adim ritmiyle yan sallanma
            }

            // Sabit acisal hizli fazlar: yuvarlanma, bekleme (nefes, bakis, sekme), tutam titremesi
            float gazeT = 0f;
            if (!still)
            {
                _tuftPhase = Wrap2Pi(_tuftPhase + PufoTuning.TuftTrembleRate * dt);
                if (_state == PufoState.Idle)
                {
                    _idlePhase = Wrap2Pi(_idlePhase + PufoTuning.BreathRate * dt);
                    _gazePhaseA = Wrap2Pi(_gazePhaseA + PufoTuning.GazeRateA * dt);
                    _gazePhaseB = Wrap2Pi(_gazePhaseB + PufoTuning.GazeRateB * dt);
                    _idleHopPhase += PufoTuning.IdleHopRate * dt;
                    if (_idleHopPhase >= 2f * Mathf.PI)
                    {
                        _idleHopPhase -= 2f * Mathf.PI;
                        if (_hopsLeft == 0)
                        {
                            _hopsLeft = 1;
                            _hopLandDepth = CheerLandDepth * PufoTuning.IdleHopScale;
                            LaunchHop(PufoTuning.IdleHopScale, CheerStretchKick * PufoTuning.IdleHopScale);
                        }
                    }
                    gazeT = PufoMath.IdleGaze(_gazePhaseA, _gazePhaseB);
                }
            }
            t.Gaze = gazeT;

            // Sevinc sekmesi (balistik)
            if (!still && _hopsLeft > 0) StepHop(dt);

            // Tutam ofseti: ruzgarla geri + havada yukari + titreme (yaya hedef olarak girer)
            _tuftOffset = Vector3.zero;
            if (!still)
            {
                float wind = _state == PufoState.Run || _state == PufoState.Slide ? _runSpeed01 : (_state == PufoState.Jump ? 0.6f * _runSpeed01 : 0f);
                _tuftOffset = new Vector3(PufoTuning.TuftTremble * wind * Mathf.Sin(_tuftPhase), 0f, -PufoTuning.TuftWindBack * wind);
                if (_state == PufoState.Jump)
                {
                    float hang = _flying ? PufoMath.Hang01(_vy) : 0f;
                    float fall = _flying ? PufoMath.Fall01(_vy) : 0f;
                    _tuftOffset.y = PufoTuning.AirTuftLift + PufoTuning.HangTuftLift * hang + PufoTuning.FallTuftLift * fall;
                }
                // Kayma/dalis: tutam devrik basin tepesinden govdenin ustune, geriye yatar (karakter sayfasindaki poz;
                // arkadaki kameradan gorunur). Cene yayiyla karisir: giris/cikis sicramasiz.
                float c = _chin != null ? Mathf.Clamp01(_chin.Value) : 0f;

                // hiz gostergesi: tutam kosu hizinda titrer (sabit acisal hizli faz; tutam yayi suzer)
                float tw = c * _runSpeed01 * PufoTuning.SlideTuftTremble;
                _tuftOffset += new Vector3(0f, tw * Mathf.Sin(_tuftPhase * 0.9f), tw * Mathf.Sin(_tuftPhase * 1.7f));
            }

            if (still) ResetFace();
            else StepLook(dt);

            if (still)
            {
                _s.Snap(_state == PufoState.Slide ? t.S : 0f); // hareketi azalt: kayma yine basik alcak pozla okunur
                _hopY = 0f; _hopV = 0f; _hopsLeft = 0;
                _lean.Snap(t.Lean);
                _eyeY.Snap(t.Eye);
                _footSpread.Snap(t.Spread);
                _footRun.Snap(0f);
                _tuftScale.Snap(1f);
                _idleW.Snap(0f);
                _gaze.Snap(0f);
                _ground.Snap(1f);
                _curl.Snap(0f);
                _stretchZ.Snap(1f);
                _breath = 0f;
            }
            else
            {
                StepSquash(t.S, dt);
                _lean.Step(t.Lean, dt);
                _eyeY.Step(t.Eye, dt);
                _footSpread.Step(t.Spread, dt);
                _footRun.Step(t.Run, dt);
                _tuftScale.Step(t.TuftScale, dt);
                _idleW.Step(_state == PufoState.Idle ? 1f : 0f, dt);
                _gaze.Step(t.Gaze, dt);
                _ground.Step(_sqPhase == SquashPhase.SlideSoft && _state != PufoState.Jump ? 1f : t.Ground, dt); // kalkista govde zemine dayali kalir
                _curl.Step(t.Curl, dt);
                _stretchZ.Step(ThickTarget(), dt);
                _breath = PufoTuning.BreathDepth * Mathf.Sin(_idlePhase) * _idleW.Value;
            }

            // Aci yaylari: ReducedMotion'da hedefler 0 kalir (olay tetikleri kapali); yine de adimlanir
            float puffT = _puffTarget;
            if (!still && _state == PufoState.Cheer) puffT = Mathf.Max(puffT, PufoTuning.CheerPuff);
            if (!still) puffT = Mathf.Max(puffT, PufoTuning.SmilePuff * Mathf.Clamp01(_smile.Value));
            _puff.Step(puffT, dt);
            _bank.Step(t.Bank, dt);
            _flip.Step(_flipTarget, dt);
            _rollTarget = still ? 0f : RollTargetNow();
            _roll.Step(_rollTarget, dt);
            bool sideLean = !still && _state == PufoState.Slide && (_slidePhase == PufoSlidePhase.Roll || _slidePhase == PufoSlidePhase.Hold);
            float keep = 1f - Mathf.Clamp01(SlidePrep01 * 1.5f); // kalkis hazirliginda (bandin ilk 2/3'unde) toplanir
            float sideYaw = sideLean ? _slideSide * PufoTuning.SlideSideYawDeg * keep : 0f;
            float sideRoll = sideLean ? -_slideSide * PufoTuning.SlideSideRollDeg * keep : 0f; // saga yatis: Z negatif
            UpdateCollapse(sliding && SlidePrep01 > 0f);
            if (still) { _sideYaw.Snap(0f); _sideRoll.Snap(0f); }
            else { _sideYaw.Step(sideYaw, dt); _sideRoll.Step(sideRoll, dt); } // ayri yaylar: giris/cikista oynar
            _yaw.Step(_yawTarget + (still ? 0f : gazeT * PufoTuning.IdleBodyTurnDeg), dt);
            _spin.Step(_spinTarget, dt);
            if (still) _stagger.Snap(0f);
            else _stagger.Step(0f, dt);
            bool slidePose = !still && ((_state == PufoState.Slide && _slidePhase != PufoSlidePhase.Tuck) || _slidePhase == PufoSlidePhase.Dive);
            if (still) { _chin.Snap(0f); _tailTuck.Snap(0f); }
            else
            {
                _chin.Step(slidePose ? 1f : 0f, dt);
                // kuyruk govde devrik oldukca gomulu kalir (kalkista dik olana dek: kameraya konturlu kure donmesin)
                bool tipped = Mathf.Abs(Mathf.DeltaAngle(_roll.Value, 0f)) > PufoTuning.SlideTailTuckDeg;
                _tailTuck.Step(slidePose || tipped ? 1f : 0f, dt);
            }
            if (still) _diveFwd.Snap(0f);
            else _diveFwd.Step(_slidePhase == PufoSlidePhase.Dive ? 1f : 0f, dt);
            StepTail(dt, still);
            Rewrap(_flip, ref _flipTarget);
            Rewrap(_spin, ref _spinTarget);
            Rewrap(_roll, ref _rollBase);
            _tailBodyYaw -= Rewrap(_yaw, ref _yawTarget); // tam tur kaydirma kuyruk eylemsizligine donus sayilmaz

            Apply(dt, still);
        }

        // Hiz profili: firlamada hizli baslar, yay hedef tura yavaslatir (konum surekli; yalniz hiz durtusu)
        private void LaunchFlip()
        {
            if (_pendingSpinTurns > 0)
            {
                // Piruet: takla ile ayni hiz profili, yaw ekseninde (yon tohumdan)
                _spinTarget = Mathf.Round(_spinTarget / 360f) * 360f + _spinSide * 360f * _pendingSpinTurns;
                _spin.Impulse(_spinSide * PufoMath.FlipLaunchSpeed(_pendingSpinTurns) - _spin.Velocity);
                _pendingSpinTurns = 0;
            }
            if (_pendingTurns <= 0) return;
            _flipTarget = Mathf.Round(_flipTarget / 360f) * 360f + 360f * _pendingTurns;
            _flip.Impulse(PufoMath.FlipLaunchSpeed(_pendingTurns) - _flip.Velocity);
            _pendingTurns = 0;
        }

        private void EndSquashPhase()
        {
            _pendingTurns = 0;
            _pendingSpinTurns = 0;
            if (_sqPhase == SquashPhase.None) return;
            // yumusak kayma s fazi yalniz s yerine oturunca (StepSquash) ya da yeni bir cokme/inis fazi baslayinca biter
            if (_sqPhase == SquashPhase.SlideSoft) return;
            _sqPhase = SquashPhase.None;
            PufoMath.SetParams(_s, _jellyM, _jellyK, _jellyC);
        }

        // s yayi: hazirlikta hedef 0 ile (durtu dibi belirler), dipte firlama; inis fazinda asma tepesinde jole'ye donus.
        private void StepSquash(float target, float dt)
        {
            if (_sqPhase == SquashPhase.Crouch)
            {
                _s.Step(0f, dt);
                if (PufoMath.CrouchBottomed(_s))
                {
                    PufoMath.Launch(_s, target, _launchPeak, _jellyM, _jellyK, _jellyC);
                    _sqPhase = SquashPhase.None;
                    LaunchFlip();
                }
                return;
            }
            if (_sqPhase == SquashPhase.SlideSoft)
            {
                _s.Step(target, dt);
                // kayma disinda s hedefe oturunca jole'ye don
                if (_state != PufoState.Slide && Mathf.Abs(_s.Value - target) < 0.05f) ForceEndSquash();
                return;
            }
            if (_sqPhase == SquashPhase.SlideTuck)
            {
                // Kayma hazirligi: hedef 0 ile cokme (durtu dibi belirler); dipte (hiz >= 0) jole'ye donus + takla
                _s.Step(0f, dt);
                if (PufoMath.CrouchBottomed(_s))
                {
                    EndSquashPhase();
                    if (_slidePhase == PufoSlidePhase.Tuck) _slidePhase = PufoSlidePhase.Roll;
                }
                return;
            }
            _s.Step(target, dt);
            // uzama tavani: kayarken temas jolesinin asmasini duvar yakalar (y <= 1 + SlideLongS)
            // (tavan: tutusta uzama kritik sonumlu yayla gelir, asmaz; bkz. SlideContact)
            if (_sqPhase == SquashPhase.Land && PufoMath.LandReboundPeaked(_s)) EndSquashPhase();
        }

        // ------------------------------------------------------------------ Kayma

        // Takla hedefi evreden: hazirlikta bas hafif one, takla/kizakta sirt ustu (+ kalkis hazirligi), dalista bas one,
        // diger durumlarda one dik esdeger. Hepsi _rollBase'e gore (Rewrap ile kayar).
        private float RollTargetNow()
        {
            switch (_slidePhase)
            {
                case PufoSlidePhase.Tuck:
                    return _rollBase - PufoTuning.SlidePoseDeg + PufoTuning.SlideTuckDeg;
                case PufoSlidePhase.Hold:
                    return _rollBase - PufoTuning.SlideRisePrepDeg * SlidePrep01; // bas kalkar (dogrulma yonu)
                default:
                    return _rollBase;
            }
        }

        // Kalinlik (yerel z) hedefi: kizakta yassi, dalista hafif ince, top gibi takla ve digerlerinde 1.
        private float ThickTarget()
        {
            if (_state == PufoState.Slide)
                return _slidePhase == PufoSlidePhase.Tuck ? 1f : PufoTuning.SlideThick; // dalarken basiklasir
            return _slidePhase == PufoSlidePhase.Dive ? PufoTuning.SlideDiveThick : 1f;
        }

        // Takla sirt ustu poza vardi: "temas". Kalinlik yayi asagi durtuyle yassilip jole gibi geri gelir; tutam geride
        // savrulur; goz kirpilir. Havadan dalisla daha tok.
        private void SlideContact()
        {
            _slidePhase = PufoSlidePhase.Hold;
            SlideContacts++;
            // Uzama temas aninda, kritik sonumlu yayla (asmasiz: y <= 1,3); temas jolesi kalinlik yayinda
            PufoMath.SetParams(_s, PufoTuning.RiseMass, PufoTuning.RiseStiffness, PufoTuning.RiseDamping);
            // temas: s tavani asamaz ve yukari hizi soner (kritik sonumlu yay asmaz; dalis inisinin asagi ezilme hizi kalir: tok temas)
            if (_s.Value > PufoTuning.SlideLongS || _s.Velocity > 0f) _s.Snap(Mathf.Min(_s.Value, PufoTuning.SlideLongS));
            _sqPhase = SquashPhase.SlideSoft;
            float k = _jumpedIntoSlide ? PufoTuning.SlideDiveContactScale : 1f;
            _jumpedIntoSlide = false;
            _stretchZ.Impulse(-PufoTuning.SlideContactKick * k);
            _tuftPos.Impulse(new Vector3(0f, 0.8f * k, -1.4f * k));
            _eyeY.Impulse(PufoTuning.LandEyeKick);
        }

        private bool _jumpedIntoSlide;
        private bool _jumpFromSlide;

        // s yayini yumusak on ayara alir (konum/hiz korunur); s hedefine yaklasinca jole'ye doner (StepSquash)
        private void SoftSquash(SpringPreset preset)
        {
            Spring p = SpringPresets.Create(preset);
            PufoMath.SetParams(_s, p.Mass, p.Stiffness, p.Damping);
            _sqPhase = SquashPhase.SlideSoft;
        }

        // Yalniz s fazini bitirir (jole ayari); bekleyen takla/piruet turlarina dokunmaz.
        private void ForceEndSquash()
        {
            if (_sqPhase == SquashPhase.None) return;
            _sqPhase = SquashPhase.None;
            PufoMath.SetParams(_s, _jellyM, _jellyK, _jellyC);
        }

        // Toplama yayi: s (SquashPhase.SlideSoft ile) ve yan donus/yatis yaylari sert kritik sonumlu ayara gecer / doner.
        private bool _collapse;
        private void SetCollapse(bool on)
        {
            if (_sideYaw == null) return;
            _collapse = on;
            if (on)
            {
                // s yalniz uzamissa sert toplanir (uzamamis govdeye -cokme/inis- sert yay ani olcek adimi verirdi)
                if (_s.Value > PufoTuning.SlidePrepS)
                {
                    PufoMath.SetParams(_s, PufoTuning.CollapseMass, PufoTuning.CollapseStiffness, PufoTuning.CollapseDamping);
                    _sqPhase = SquashPhase.SlideSoft; // s hedefe oturunca jole'ye doner (StepSquash)
                }
                PufoMath.SetParams(_sideYaw, PufoTuning.CollapseMass, PufoTuning.CollapseStiffness, PufoTuning.CollapseDamping);
                PufoMath.SetParams(_sideRoll, PufoTuning.CollapseMass, PufoTuning.CollapseStiffness, PufoTuning.CollapseDamping);
            }
            else
            {
                if (_state == PufoState.Slide && _slidePhase == PufoSlidePhase.Hold)
                {
                    // egilme tazelendi: tutus kritik sonumlu yaya doner (jole asmasi tavani asardi)
                    PufoMath.SetParams(_s, PufoTuning.RiseMass, PufoTuning.RiseStiffness, PufoTuning.RiseDamping);
                    _sqPhase = SquashPhase.SlideSoft;
                }
                else ForceEndSquash();
                SideSprings(PufoTuning.SlideSidePreset);
            }
        }

        // Kayarken hazirlik bandina girince toplama baslar; egilme tazelenip band disina cikinca normal yaylara doner.
        private void UpdateCollapse(bool want)
        {
            if (want == _collapse) return;
            if (want || _state == PufoState.Slide) SetCollapse(want);
        }

        // Yan donus ve yan yatis yaylarinin on ayari (konum ve hiz korunur).
        private void SideSprings(SpringPreset preset)
        {
            if (_sideYaw == null) return;
            Spring p = SpringPresets.Create(preset);
            PufoMath.SetParams(_sideYaw, p.Mass, p.Stiffness, p.Damping);
            PufoMath.SetParams(_sideRoll, p.Mass, p.Stiffness, p.Damping);
        }

        // Takla/dalis yayinin on ayarini degistirir (konum ve hiz korunur: gecis sicramasiz).
        private void RollSpring(SpringPreset preset)
        {
            Spring p = SpringPresets.Create(preset);
            PufoMath.SetParams(_roll, p.Mass, p.Stiffness, p.Damping);
        }

        private bool ObstacleSafe()
        {
            Func<float> f = NextObstacleDistance;
            return f == null || PufoMath.LookSafe(f(), _runSpeed01);
        }

        private bool ObstacleKeep()
        {
            Func<float> f = NextObstacleDistance;
            return f == null || PufoMath.LookKeep(f(), _runSpeed01);
        }

        // Arkaya bakma: faz kosarken ilerler, 2 pi'de guvenli ani bekler. Adim gecisleri yaylarin konum/hizindan.
        private void StepLook(float dt)
        {
            const float tau = 2f * Mathf.PI;
            switch (_lookStep)
            {
                case LookStep.None:
                case LookStep.Return:
                    if (_lookStep == LookStep.Return && Mathf.Abs(_look.Value) < 3f && Mathf.Abs(_look.Velocity) < 60f)
                        _lookStep = LookStep.None;
                    if (_state == PufoState.Run && _runSpeed01 > 0f)
                    {
                        _lookAccum = Mathf.Min(tau, _lookAccum + PufoMath.LookBackRate(_runSpeed01, _excite01) * dt);
                        if (_lookAccum >= tau && _lookStep == LookStep.None) LookBack(false);
                    }
                    break;
                default:
                    if (_state != PufoState.Run || !ObstacleKeep())
                    {
                        LookAbortCount++;
                        BeginLookReturn();
                        break;
                    }
                    if (_lookStep == LookStep.Turn)
                    {
                        if (Mathf.Abs(_look.Value - _lookTarget) < PufoTuning.LookArriveDeg && Mathf.Abs(_look.Velocity) < PufoTuning.LookArriveSpeed)
                        {
                            float side = Mathf.Sign(_lookTarget);
                            _tuftPos.Impulse(new Vector3(side * PufoTuning.LookTuftKick, 0.5f * PufoTuning.LookTuftKick, 0f)); // tutam sallanir
                            _eyeY.Impulse(PufoTuning.LookEyeKick);
                            if (_lookShort) StartWink(); else _lookStep = LookStep.Smile;
                        }
                    }
                    else if (_lookStep == LookStep.Smile)
                    {
                        if (_smile.Value >= PufoTuning.SmileReady) StartWink();
                    }
                    else if (_wink.Velocity < 0f && _wink.Value < PufoTuning.WinkDone)
                    {
                        BeginLookReturn();
                    }
                    break;
            }
            bool smiling = _lookStep == LookStep.Smile || _lookStep == LookStep.Wink;
            _smile.Step(smiling ? 1f : 0f, dt);
            _wink.Step(0f, dt);
            _look.Step(_lookTarget, dt);
        }

        private void StartWink()
        {
            _lookStep = LookStep.Wink;
            _wink.Impulse(PufoMath.ImpulseToPeak(_wink, 1f));
        }

        private void BeginLookReturn()
        {
            _lookStep = LookStep.Return;
            _lookTarget = 0f;
            _lookAccum = 0f;
        }

        private void ResetFace()
        {
            _lookStep = LookStep.None;
            _lookTarget = 0f;
            _lookAccum = 0f;
            _look.Snap(0f);
            _smile.Snap(0f);
            _wink.Snap(0f);
        }

        private static float Wrap2Pi(float rad)
        {
            const float tau = 2f * Mathf.PI;
            return rad >= tau ? rad - tau : rad;
        }

        /// <summary>Tam tur kadar kaydir: gorunum ayni, sayilar kucuk kalir (yayin hizi korunur). Kaydirma miktarini dondurur.</summary>
        private static float Rewrap(Spring sp, ref float target)
        {
            float k = 360f * Mathf.Floor((sp.Value + 180f) / 360f);
            if (k == 0f) return 0f;
            float v = sp.Velocity;
            sp.Snap(sp.Value - k);
            sp.Impulse(v);
            target -= k;
            return k;
        }

        // ------------------------------------------------------------------ Kuyruk

        /// <summary>Kuyruk cercevesinin yaw'i (derece; govde yaw'i, piruet haric: bkz. Apply rTail).</summary>
        private float TailBodyYawNow()
        {
            return _yaw.Value + _look.Value + _sideYaw.Value;
        }

        /// <summary>Hareketi azalt / kurulum: kuyruk dinlenme pozunda durur (sallanma yok).</summary>
        private void SnapTailRest()
        {
            for (int i = 0; i < _tailYaw.Length; i++)
            {
                _tailYaw[i].Snap(PufoTuning.TailYawBiasDeg);
                _tailPitch[i].Snap(PufoTuning.TailRootPitchDeg + i * PufoTuning.TailCurlDeg);
            }
            _tailDriveYaw = PufoTuning.TailYawBiasDeg;
            _tailDrivePitch = PufoTuning.TailRootPitchDeg;
            _tailBodyYaw = TailBodyYawNow();
        }

        /// <summary>
        /// Kok surus hedefi (derece), kare SONU degeri: once faz ilerler (sabit acisal hiz; kosuda adim ritminden),
        /// sonra durumdan hedef. Alt adimlar onceki karenin degerinden buna dogrusal gider: kare hizindan bagimsiz.
        /// </summary>
        private void TailDrive(float dt, out float yaw, out float pitch, out float drag)
        {
            yaw = 0f;
            pitch = 0f;
            float rate = PufoTuning.TailIdleWagRate;
            if (_state == PufoState.Run && _runSpeed01 > 0f) rate = RunCadence * Mathf.PI * PufoTuning.TailRunWagPerStride;
            else if (_state == PufoState.Jump || _state == PufoState.Cheer) rate = PufoTuning.TailAirWaveRate;
            _tailPhase = Wrap2Pi(_tailPhase + rate * dt);
            bool dive = _slidePhase == PufoSlidePhase.Dive;
            switch (_state)
            {
                case PufoState.Run:
                    if (_runSpeed01 > 0f)
                    {
                        // adim ritmine kilitli faz; genlik hizla buyur, kuyruk geride alcak akar
                        yaw = Mathf.Lerp(PufoTuning.TailRunWagMinDeg, PufoTuning.TailRunWagMaxDeg, _runSpeed01) * Mathf.Sin(_tailPhase);
                        pitch = PufoTuning.TailRunLiftDeg * _runSpeed01;
                    }
                    else
                    {
                        yaw = PufoTuning.TailIdleWagDeg * Mathf.Sin(_tailPhase);
                        pitch = PufoTuning.TailIdleBobDeg * Mathf.Sin(_tailPhase) * Mathf.Sin(_tailPhase);
                    }
                    break;
                case PufoState.Idle:
                    yaw = PufoTuning.TailIdleWagDeg * Mathf.Sin(_tailPhase);
                    pitch = PufoTuning.TailIdleBobDeg * Mathf.Sin(_tailPhase) * Mathf.Sin(_tailPhase); // uclarda uc hafif kalkar
                    break;
                case PufoState.Cheer:
                    // sevinc: daha hizli, genis sallanma
                    yaw = PufoTuning.TailRunWagMaxDeg * Mathf.Sin(_tailPhase);
                    pitch = PufoTuning.TailIdleBobDeg * Mathf.Sin(_tailPhase) * Mathf.Sin(_tailPhase);
                    break;
                case PufoState.Jump:
                    // havada yukari kalkar, yanal + dikey dalgalanir (sarkan damla gibi durmaz); dususte yukari surulur
                    yaw = PufoTuning.TailAirWagDeg * Mathf.Sin(_tailPhase);
                    pitch = PufoTuning.TailAirLiftDeg + PufoTuning.TailAirWaveDeg * Mathf.Sin(2f * _tailPhase)
                            + (_flying ? PufoTuning.TailFallLiftDeg * PufoMath.Fall01(_vy) : 0f);
                    break;
                case PufoState.Hit:
                    pitch = PufoTuning.TailHitDroopDeg; // gevsek: sarkar
                    break;
            }
            if (dive || _state == PufoState.Slide) { yaw = 0f; pitch = 0f; } // govdeye toplanir (geometri _tailTuck ile)
            else if (_state != PufoState.Hit) yaw += PufoTuning.TailYawBiasDeg; // kedi kuyrugu: bir yana kivrik dinlenir

            // serit degisimi: yanal hizin tersine savrulur (ikincil hareketle uca dogru gecikir). Yanal hiz karenin
            // ORTALAMASI oldugu icin alt adimlarda sabit tutulur (dogrusal ara deger 30 Hz'de yarim kare geciktirirdi).
            drag = Mathf.Clamp(-PufoTuning.TailDragDegPerMps * _vxLocal, -PufoTuning.TailDragMaxDeg, PufoTuning.TailDragMaxDeg);
            // puf: titreme (tutam fazi; sabit acisal hiz)
            yaw += PufoTuning.PuffTailTremble * Mathf.Max(0f, _puff.Value) * Mathf.Sin(_tuftPhase * 1.3f);
            pitch += PufoTuning.TailRootPitchDeg;
        }

        // Kuyruk zinciri: kok surus hedefini, her parca bir oncekini izler. Tum parcalar ORTAK 1/240 sn alt adimla
        // birlikte ilerler (kare hizindan bagimsiz); surus kare icinde dogrusal, govde yaw'i alt adimlara bolunur.
        private void StepTail(float dt, bool still)
        {
            if (still)
            {
                SnapTailRest();
                return;
            }

            TailDrive(dt, out float driveYaw, out float drivePitch, out float drag);

            // Gevsek (carpma): zincir "light, soft, lazy" ayarina gecer; cikinca "feathery, playful" (konum/hiz korunur)
            bool limp = _state == PufoState.Hit;
            if (limp != _tailLimp)
            {
                _tailLimp = limp;
                for (int i = 1; i < _tailYaw.Length; i++)
                {
                    float m = limp ? PufoTuning.TailLimpMass : PufoTuning.TailChainMass;
                    float k = limp ? PufoTuning.TailLimpStiffness : PufoTuning.TailChainStiffness;
                    float c = limp ? PufoTuning.TailLimpDamping : PufoTuning.TailChainDamping;
                    PufoMath.SetParams(_tailYaw[i], m, k, c);
                    PufoMath.SetParams(_tailPitch[i], m, k, c);
                }
            }

            float bodyYaw = TailBodyYawNow();
            float dYaw = bodyYaw - _tailBodyYaw;
            _tailBodyYaw = bodyYaw;

            int n = Mathf.Max(1, Mathf.CeilToInt(dt / TailSubStep - 1e-4f));
            float h = dt / n;
            float shift = -dYaw / n;
            float curl = PufoTuning.TailCurlDeg;
            for (int k = 1; k <= n; k++)
            {
                float u = k / (float)n;
                _tailYaw[0].Step(Mathf.Lerp(_tailDriveYaw, driveYaw, u) + drag, h);
                _tailPitch[0].Step(Mathf.Lerp(_tailDrivePitch, drivePitch, u), h);
                for (int i = 1; i < _tailYaw.Length; i++)
                {
                    // eylemsizlik: govde donerken parca dunyada yerinde kalmak ister (hiz korunur)
                    Shift(_tailYaw[i], shift);
                    _tailYaw[i].Step(_tailYaw[i - 1].Value, h);
                    _tailPitch[i].Step(_tailPitch[i - 1].Value + curl, h);
                    TailWall(_tailYaw[i], _tailYaw[i - 1], 0f);
                    TailWall(_tailPitch[i], _tailPitch[i - 1], curl);
                }
            }
            _tailDriveYaw = driveYaw;
            _tailDrivePitch = drivePitch;
        }

        private static void Shift(Spring sp, float d)
        {
            if (d == 0f) return;
            float v = sp.Velocity;
            sp.Snap(sp.Value + d);
            sp.Impulse(v);
        }

        // Duvar: komsu parcayla bukulme en cok TailMaxBendDeg; asan parca sinira oturur ve komsunun hiziyla gider.
        private static void TailWall(Spring sp, Spring parent, float offset)
        {
            float rel = sp.Value - (parent.Value + offset);
            float max = PufoTuning.TailMaxBendDeg;
            if (rel > max || rel < -max)
            {
                sp.Snap(parent.Value + offset + Mathf.Sign(rel) * max);
                sp.Impulse(parent.Velocity);
            }
        }

        private void ResetMotion()
        {
            ForceEndSquash();
            _stretchZ.Snap(1f);
            _flip.Snap(0f); _roll.Snap(0f); _yaw.Snap(0f); _bank.Snap(0f); _curl.Snap(0f); _puff.Snap(0f);
            _flipTarget = 0f; _rollTarget = 0f; _rollBase = 0f; _yawTarget = 0f; _puffTarget = 0f;
            _slidePhase = _state == PufoState.Slide ? PufoSlidePhase.Hold : PufoSlidePhase.None;
            _spin.Snap(0f); _spinTarget = 0f;
            ResetFace();
            _hopY = 0f; _hopV = 0f; _hopsLeft = 0;
        }

        private Targets GetTargets(PufoState st, bool still)
        {
            var t = new Targets { Eye = 1f, TuftScale = 1f, Ground = 1f };
            switch (st)
            {
                case PufoState.Run:
                    t.Run = 1f;
                    if (!still) t.Lean = PufoMath.RunLean(_runSpeed01);
                    break;
                case PufoState.Jump:
                    t.S = JumpStretch; t.Eye = 1.2f; t.Ground = 0f;
                    if (!still && _flying)
                    {
                        // havada dikey hizdan: yukselis uzamasi, tepede yuvarlak + iri goz + sarkan ayak, dusus uzamasi
                        float hang = PufoMath.Hang01(_vy);
                        t.S = PufoMath.AirStretch(_vy);
                        t.Eye = 1.2f + PufoTuning.HangEyeGrow * hang;
                        t.Spread = PufoTuning.HangFeetSpread * hang;
                    }
                    break;
                case PufoState.Slide:
                    t.TuftScale = 0.9f;
                    if (still) { t.S = PufoTuning.SlideReducedS; t.Eye = 0.5f; break; } // donus yok: basik alcak poz
                    switch (_slidePhase)
                    {
                        case PufoSlidePhase.Tuck: t.Eye = 0.7f; break;                          // cokme: goz hafif kisik
                        case PufoSlidePhase.Roll: t.S = PufoTuning.SlideRollS; t.Eye = 1.1f; t.Bank = -_slideSide * PufoTuning.SlideSideBankDeg; break; // dalis: iri, odakli (uzama temastan sonra)
                        default: t.S = Mathf.Lerp(PufoTuning.SlideLongS, PufoTuning.SlidePrepS, Mathf.Clamp01(SlidePrep01 * 1.5f)); t.Eye = 1.05f; t.Bank = -_slideSide * PufoTuning.SlideSideBankDeg; break; // karin ustu: yan yatik; hazirlikta uzama toplanir
                    }
                    break;
                case PufoState.Cheer:
                    t.TuftScale = 1.25f; t.Spread = 1f;
                    break;
                case PufoState.Hit:
                    t.S = HitSquash; t.Eye = 0.15f;
                    if (!still)
                    {
                        t.Lean = PufoTuning.HitBackLeanDeg;
                        t.Bank = -_hitSide * PufoTuning.HitLieDeg; // yan yatar
                    }
                    break;
            }
            // Havada egilme sirada: bas one dalis, akisa uzamis, iri goz (ucus pozunun ustune yazar)
            if (!still && _slidePhase == PufoSlidePhase.Dive && st != PufoState.Slide && st != PufoState.Hit)
            {
                t.S = PufoTuning.SlideDiveS; t.Eye = 1.15f; t.Lean = 0f; t.Spread = 0f;
            }
            return t;
        }

        private void LaunchHop(float scale, float stretchKick)
        {
            _hopV = Mathf.Sqrt(2f * CheerGravity * CheerHopHeight) * scale;
            _s.Impulse(stretchKick);
        }

        private void StepHop(float dt)
        {
            _hopV -= CheerGravity * dt;
            _hopY += _hopV * dt;
            if (_hopY > 0f || _hopV >= 0f) return;

            // yere degdi
            _hopY = 0f;
            _hopsLeft--;
            if (_sqPhase != SquashPhase.SlideSoft) _s.Impulse(PufoMath.ImpulseToReach(_s, _hopLandDepth)); // agir kalkis yayinda iniş durtusu yok
            if (_hopsLeft > 0) LaunchHop(CheerSecondHopScale, CheerStretchKick * CheerSecondHopScale); else _hopV = 0f;
        }

        // ------------------------------------------------------------------ Gorunum

        private void Apply(float dt, bool still)
        {
            float puff = Mathf.Clamp(_puff.Value, -0.25f, 1.5f);
            float pm = PufoMath.PuffScale(puff);

            // Govde: hacim korunur (yuvarlanirken curl topa karistirir); puf kasitli olarak buyutur.
            // Uc eksen: y = 1+s (boy), z = kalinlik (kizakta yatik govdede dikey), x = 1/(y z): x*y*z = puf^3.
            float sTot = Mathf.Lerp(_s.Value + _breath, PufoTuning.RollRoundS, Mathf.Clamp01(_curl.Value));
            Vector3 bs = PufoMath.BodyScale(sTot, _stretchZ.Value, pm);
            float y = bs.y;
            _body.localScale = bs;

            // Donus: yaw * bank * pitch, govdenin ORTASI etrafinda
            float pitch = _lean.Value + _flip.Value + _roll.Value;
            Quaternion rYaw = Quaternion.AngleAxis(_yaw.Value + _look.Value + _spin.Value + _sideYaw.Value, Vector3.up);
            // yan yatis: devrilmeden (pitch) sonra Z etrafinda = uzun eksen etrafinda (devrik govdede uzun eksen ileri)
            Quaternion rBody = rYaw * Quaternion.AngleAxis(_bank.Value + _sideRoll.Value, Vector3.forward) * Quaternion.AngleAxis(pitch, Vector3.right);
            _body.localRotation = rBody;

            float centerLocal = PufoTuning.BodyHalfY * y;
            // kayarken destek gercek yaricapla (dolgusuz; ayrica ince zemin payi): alcaklik <= 0,92 m
            float hxz = Mathf.Lerp(PufoTuning.BodyHalfXZ, 0.5f, Mathf.Clamp01(_tailTuck.Value));
            var half = new Vector3(hxz * bs.x, centerLocal, hxz * bs.z);
            // kaymadan ziplamada destek taklasiz donusle (uzun govdenin takla ile salinan destegi merkezi savurmasin)
            Quaternion rSupport = _jumpFromSlide
                ? rYaw * Quaternion.AngleAxis(_bank.Value + _sideRoll.Value, Vector3.forward) * Quaternion.AngleAxis(_lean.Value + _roll.Value, Vector3.right)
                : rBody;
            float center = Mathf.Lerp(centerLocal, PufoMath.SupportHeight(rSupport, half), Mathf.Clamp01(_ground.Value));
            // kayma/dalista ayaklar arkada: govde kaldirmasi (ayaklar gorunsun diye) kuyruk gomulmesiyle birlikte kalkar
            float tkw = Mathf.Clamp01(_tailTuck.Value);
            float lift = BodyLift * (1f - tkw) + PufoTuning.SlideGroundGap * tkw; // kayarken ayaklar yanda: yalniz ince zemin payi
            var pivot = new Vector3(_stagger.Value, lift + _hopY + center, PufoTuning.SlideDiveForward * Mathf.Clamp01(_diveFwd.Value));
            _body.localPosition = pivot - rBody * new Vector3(0f, centerLocal, 0f);

            // Gozler: bakis kaymasi (yuzeyde kalir), ifade olcegi
            float gx = _gaze.Value * PufoTuning.GazeShift;
            float exL = -0.225f + gx, exR = 0.225f + gx;
            // Cene (kayma/dalis): gozler govde yuzeyinde yukari kayar ve geri yatar: devrik govdede yuz ileri bakar
            float chin = Mathf.Clamp01(_chin.Value);
            float eyeY = 0.78f + PufoTuning.SlideChinRise * chin;
            Quaternion eyeTilt = Quaternion.Euler(-PufoMath.FaceTiltDeg(eyeY), 0f, 0f);
            _eyeL.localPosition = new Vector3(exL, eyeY, PufoMath.FaceSurfaceZ(exL, eyeY));
            _eyeR.localPosition = new Vector3(exR, eyeY, PufoMath.FaceSurfaceZ(exR, eyeY));
            _eyeL.localRotation = eyeTilt;
            _eyeR.localRotation = eyeTilt;
            float ey = Mathf.Max(0.05f, _eyeY.Value);
            float exs = 1f + (ey > 1f ? (ey - 1f) * PufoTuning.EyeJumpWide : 0f) + PufoTuning.PuffEyeRound * Mathf.Max(0f, puff);
            float eys = ey * (1f + 0.5f * PufoTuning.PuffEyeRound * Mathf.Max(0f, puff));
            // Bakis ifadesi: gulumsemede iki goz ters U (^ ^), goz kirpmada sol acilir, sag kapali kalir ve basilir (o ^)
            float wink = Mathf.Clamp01(_wink.Value);
            _eyeL.localScale = new Vector3(exs, eys * (1f + 0.15f * wink), 1f);
            _eyeR.localScale = new Vector3(exs, eys * (1f - 0.45f * wink), 1f);
            bool cheer = _state == PufoState.Cheer;
            bool smile = _smile.Value > 0.5f;
            bool happyL = cheer || (smile && _lookStep != LookStep.Wink);
            bool happyR = cheer || smile || wink > 0.35f;
            _pupilL.SetActive(!happyL); _pupilR.SetActive(!happyR);
            _arcL.SetActive(happyL); _arcR.SetActive(happyR);

            // Yanaklar: puf'ta buyur ve one tasar
            float pc = Mathf.Max(0f, puff);
            _cheekL.localScale = _cheekScale * (1f + PufoTuning.PuffCheekGrow * pc);
            _cheekR.localScale = _cheekScale * (1f + PufoTuning.PuffCheekGrow * pc);
            float cy = _cheekLRest.y + 0.9f * PufoTuning.SlideChinRise * chin;
            float cz = _cheekLRest.z * PufoMath.FaceSurfaceZ(_cheekRRest.x, cy) / PufoMath.FaceSurfaceZ(_cheekRRest.x, _cheekLRest.y);
            float cTilt = PufoMath.FaceTiltDeg(cy) - PufoMath.FaceTiltDeg(_cheekLRest.y);
            _cheekL.localPosition = new Vector3(_cheekLRest.x - PufoTuning.PuffCheekOut * pc, cy, cz + PufoTuning.PuffCheekForward * pc);
            _cheekR.localPosition = new Vector3(_cheekRRest.x + PufoTuning.PuffCheekOut * pc, cy, cz + PufoTuning.PuffCheekForward * pc);
            _cheekL.localRotation = Quaternion.Euler(-cTilt, -41f, 0f);
            _cheekR.localRotation = Quaternion.Euler(-cTilt, 41f, 0f);

            // Kuyruk: zincir acilarindan tup + uc tutam (tek mesh). Kayma/dalis: govdeye gomulur
            // (devrik govdede kameraya donen konturlu kuyruk "halka/delik" gibi okunuyordu).
            // Takla ve piruet donusunu IZLEMEZ: yuvarlak govde doner, kuyruk arkada kalir. Izleseydi ~1 m'lik kuyruk
            // ~3000 derece/sn taklada kare basina ~1 m supurup govdenin ustunden kameranin onune gecerdi.
            // Egilme (kosu/inis/carpma) yalniz koku tasir: yon cercevesi egilmeyi izlerse egilme yayi anlik donup tum kuyrugu
            // bir karede kaldirir, kuyruk yaylari geriden yetisirdi (kosuya geciste tutam ~15 cm sicrardi).
            Quaternion rTailYaw = Quaternion.AngleAxis(_yaw.Value + _look.Value + _sideYaw.Value, Vector3.up)
                                  * Quaternion.AngleAxis(_bank.Value + _sideRoll.Value, Vector3.forward);
            Quaternion rTailAnchor = rTailYaw * Quaternion.AngleAxis(_lean.Value + _roll.Value, Vector3.right);
            Quaternion rTailDir = rTailYaw * Quaternion.AngleAxis(_roll.Value, Vector3.right);
            ApplyTail(rTailAnchor, rTailDir, pivot, centerLocal, bs, pm);

            // Ayaklar: sirayla ileri-geri (faz), sevincte acilir; buyuk donuslerde (yaw, takla, yuvarlanma, yan yatma) govdeyle doner
            float run = _footRun.Value;
            float sin = Mathf.Sin(_runPhase);
            float cos = Mathf.Cos(_runPhase);
            float spread = _footSpread.Value * FootSpread;
            Vector3 fl = _footLBase + new Vector3(-spread, _hopY + FootLift * run * Mathf.Max(0f, cos), FootStride * run * sin);
            Vector3 fr = _footRBase + new Vector3(spread, _hopY + FootLift * run * Mathf.Max(0f, -cos), -FootStride * run * sin);
            float follow = PufoMath.FootFollow(_bank.Value);
            Quaternion rFoot = rYaw * Quaternion.AngleAxis(_bank.Value * follow, Vector3.forward)
                               * Quaternion.AngleAxis(_flip.Value + _roll.Value, Vector3.right);
            // ayaklar govdeye sert baglidir: donus merkezi govdenin (donmemis) ortasindan, destek yuksekligine tasinir
            var restCenter = new Vector3(0f, BodyLift + _hopY + centerLocal, 0f);
            // karin ustu: ayaklar arkada yere iner, tabanlar yere paralel (devrilme acisi ayak yonelimine yansimaz)
            float flat = Mathf.Clamp01(_tailTuck.Value);
            Vector3 drop = new Vector3(0f, -PufoTuning.SlideFootDrop * flat, 0f);
            // karin ustu: ayaklar govdenin alt-arka yaninda yerde (arkadaki kameradan gorunur)
            Quaternion rHead = Quaternion.AngleAxis(_yaw.Value + _sideYaw.Value, Vector3.up);
            Vector3 footSlideL = new Vector3(pivot.x, FootRestY + PufoTuning.SlideFootUp, 0f) + rHead * new Vector3(-PufoTuning.SlideFootSide, 0f, -PufoTuning.SlideFootBack);
            Vector3 footSlideR = new Vector3(pivot.x, FootRestY + PufoTuning.SlideFootUp, 0f) + rHead * new Vector3(PufoTuning.SlideFootSide, 0f, -PufoTuning.SlideFootBack);
            _footL.localPosition = Vector3.Lerp(pivot + rFoot * (fl - restCenter) + drop, footSlideL, flat);
            _footR.localPosition = Vector3.Lerp(pivot + rFoot * (fr - restCenter) + drop, footSlideR, flat);
            Quaternion footBase = Quaternion.Euler(90f, 0f, 0f);
            Quaternion rFootOrient = Quaternion.Slerp(rFoot, rHead, flat);
            _footL.localRotation = rFootOrient * footBase;
            _footR.localRotation = rFootOrient * footBase;

            // Tutam: govde tepesine gecikmeli yay (+ ruzgar/titreme ofseti). Reduced: sabit (tepede tam yerinde)
            Vector3 anchor = transform.InverseTransformPoint(_body.TransformPoint(new Vector3(0f, TuftAnchorY, 0f))) + _tuftOffset;
            if (chin > 0f)
            {
                // karin ustunde tutam govdenin UST-ARKA yaninda (kameraya donuk, govdenin icine/arkasina girmez):
                // govde merkezinden kesit yaricapi kadar disarida, yukari ve kameraya dogru.
                Vector3 c = transform.InverseTransformPoint(BodyCenter);
                float rad = PufoTuning.BodyHalfXZ * Mathf.Min(bs.x, bs.z) * 0.92f;
                Vector3 slideAnchor = c + TuftSideDir * (rad + PufoTuning.SlideTuftLift) + _tuftOffset;
                anchor = Vector3.Lerp(anchor, slideAnchor, chin);
            }
            if (still) _tuftPos.Snap(anchor);
            else
            {
                _tuftPos.Step(anchor, dt);
                // Duvar: tutam govdeden kopmus gorunmesin (inis/takla asmasi en cok TuftMaxReach'te yakalanir)
                Vector3 off = _tuftPos.Value - anchor;
                float reach = PufoTuning.TuftMaxReach;
                if (off.sqrMagnitude > reach * reach) _tuftPos.Snap(anchor + off.normalized * reach);
            }
            _tuft.localPosition = _tuftPos.Value;
            // Tutam basta kalir: dalis/devrilme acisini (yalniz kayma takla yayi; ziplama taklasi degil) kismen izler
            _tuft.localRotation = rYaw * Quaternion.AngleAxis(_roll.Value * PufoTuning.SlideTuftFollow * (1f - chin) - PufoTuning.SlideTuftBackTiltDeg * chin, Vector3.right);
            float ts = _tuftScale.Value * (1f + PufoTuning.PuffTuftGrow * pc);
            _tuft.localScale = new Vector3(ts, ts, ts * (1f + PufoTuning.SlideTuftStretch * chin));

            ApplyShadow(pm);
        }

        // Blob golge: zemine yapisik, yukseldikce kuculur.
        private void ApplyShadow(float puffScale)
        {
            if (_shadow == null) return;
            Vector3 p = transform.position;
            float ls = Mathf.Max(1e-4f, transform.lossyScale.x);
            float height = (p.y - _groundWorldY) + _hopY * ls;
            float sc = PufoMath.ShadowScale(height / ls);
            // havada dalis: golge kucuk kalinca dither birkac noktaya iniyordu (okunmuyordu); cene yayiyla en az SlideDiveShadow
            if (_slidePhase == PufoSlidePhase.Dive && _chin != null) sc = Mathf.Max(sc, PufoTuning.SlideDiveShadow * Mathf.Clamp01(_chin.Value));
            float d = PufoTuning.ShadowDiameter * sc * Mathf.Sqrt(puffScale) * ls;
            float fw = _diveFwd != null ? Mathf.Clamp01(_diveFwd.Value) : 0f;
            _shadow.position = new Vector3(p.x, _groundWorldY + PufoTuning.ShadowLift, p.z + PufoTuning.SlideDiveForward * fw * ls);
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _shadow.localScale = new Vector3(d / ls, d / ls * (1f + PufoTuning.SlideDiveShadowStretch * fw), d / ls);
        }

        // Kuyruk mesh'i: eklemler zincir acilarindan (govde donusu rBody ile; govde ezilme olcegi kuyruga gecmez), halkalar
        // paralel tasinan cerceveyle, uc tutam basik elipsoid. Koseler "Tail" nesnesinin yerelinde; nesne tutam merkezinde
        // (PixelToon kontur sisirmesi nesne merkezinden koseye yonu kullanir: tutam kuresi ve tup icin tutarli yon).
        // rAnchor: kokun govde uzerindeki yerini tasiyan cerceve (govde donusu, takla/piruet haric); kok govde merkezinin
        // (pivot) etrafinda bu cercevede. rBody: parca yonlerinin cercevesi (ayni, egilme haric).
        private void ApplyTail(Quaternion rAnchor, Quaternion rBody, Vector3 pivot, float centerLocal, Vector3 bs, float pm)
        {
            if (_tailMesh == null) return;
            int nSeg = _tailYaw.Length;
            float tk = Mathf.Clamp01(_tailTuck.Value);
            float lenScale = 1f - tk;                                   // kayma: boy kokte toplanir
            float radScale = Mathf.Lerp(1f, PufoTuning.TailTuckRadius, tk) * Mathf.Sqrt(Mathf.Max(0.5f, pm));
            Vector3 anchorBody = Vector3.Lerp(TailAnchor, TailTuckPos, tk);
            Vector3 anchor = pivot + rAnchor * (Vector3.Scale(bs, anchorBody) - new Vector3(0f, centerLocal, 0f));
            _tailAnchorLocal = anchor;

            // zemin (rig yerel): kuyruk zemine girmez
            float ls = Mathf.Max(1e-4f, transform.lossyScale.y);
            float floor = (_groundWorldY - transform.position.y) / ls;

            _tailJ[0] = anchor;
            for (int i = 0; i < nSeg; i++)
            {
                Vector3 dir = rBody * PufoMath.TailDirection(_tailYaw[i].Value, _tailPitch[i].Value);
                Vector3 p = _tailJ[i] + dir * (PufoMath.TailSegmentLength(i) * lenScale);
                float minY = floor + PufoMath.TailRadius(i + 1) * radScale + 0.01f;
                if (p.y < minY) p.y = minY;
                _tailJ[i + 1] = p;
                _tailT[i] = dir;
            }
            // halka teget yonleri: komsu parcalarin ortalamasi (uclarda parcanin kendisi); boy 0'da aci yonu
            for (int i = 0; i < nSeg; i++)
            {
                Vector3 d = _tailJ[i + 1] - _tailJ[i];
                if (d.sqrMagnitude > 1e-8f) _tailT[i] = d.normalized;
            }
            Vector3 tip = _tailT[nSeg - 1];
            Vector3 tuftC = _tailJ[nSeg] + tip * (PufoTuning.TailTuftRadius * PufoTuning.TailTuftInset * radScale);
            _tailTuftLocal = tuftC;
            _tail.localPosition = tuftC;

            // paralel tasinan cerceve: n1 kokte govdenin sag ekseninden, her halkada tegete dik izdusum
            Vector3 n1 = rBody * Vector3.right;
            int v = 0;
            for (int j = 0; j <= nSeg; j++)
            {
                Vector3 t = j == 0 ? _tailT[0] : j == nSeg ? _tailT[nSeg - 1] : (_tailT[j - 1] + _tailT[j]).normalized;
                if (t.sqrMagnitude < 1e-6f) t = _tailT[Mathf.Min(j, nSeg - 1)];
                n1 -= t * Vector3.Dot(n1, t);
                if (n1.sqrMagnitude < 1e-6f) n1 = Vector3.Cross(rBody * Vector3.up, t);
                n1.Normalize();
                _tailN1[j] = n1;
                Vector3 n2 = Vector3.Cross(t, n1);
                float r = PufoMath.TailRadius(j) * radScale;
                for (int s = 0; s < TailSides; s++)
                {
                    float th = 2f * Mathf.PI * s / TailSides;
                    Vector3 radial = Mathf.Cos(th) * n1 + Mathf.Sin(th) * n2;
                    _tailV[v] = _tailJ[j] + radial * r - tuftC;
                    _tailN[v] = radial;
                    v++;
                }
            }
            // uc kapaklari (kok govdede gomulu; uc tutamin icinde): kapali kabuk, kontur pasi icini boyamaz
            Vector3 t0 = _tailT[0];
            _tailV[v] = _tailJ[0] - t0 * (PufoMath.TailRadius(0) * radScale * 0.6f) - tuftC; _tailN[v] = -t0; v++;
            _tailV[v] = _tailJ[nSeg] + tip * (PufoMath.TailRadius(nSeg) * radScale * 0.6f) - tuftC; _tailN[v] = tip; v++;

            // uc tutam: kuyruk yonunde TailTuftStretch kat uzun elipsoid
            Vector3 tn1 = _tailN1[nSeg];
            Vector3 tn2 = Vector3.Cross(tip, tn1);
            float R = PufoTuning.TailTuftRadius * radScale, st = PufoTuning.TailTuftStretch;
            for (int k = 0; k < TuftRings; k++)
            {
                float ph = Mathf.PI * (k + 1) / (TuftRings + 1);
                float along = -Mathf.Cos(ph), rad = Mathf.Sin(ph);
                for (int s = 0; s < TailSides; s++)
                {
                    float th = 2f * Mathf.PI * s / TailSides;
                    Vector3 radial = Mathf.Cos(th) * tn1 + Mathf.Sin(th) * tn2;
                    _tailV[v] = R * (along * st * tip + rad * radial);
                    _tailN[v] = (along / st * tip + rad * radial).normalized;
                    v++;
                }
            }
            _tailV[v] = -tip * (R * st); _tailN[v] = -tip; v++;
            _tailV[v] = tip * (R * st); _tailN[v] = tip; v++;

            _tailMesh.vertices = _tailV;
            _tailMesh.normals = _tailN;
            _tailMesh.RecalculateBounds();
        }

        private void BuildTail(Color32 body, Color32 belly)
        {
            int nSeg = PufoTuning.TailSegments;
            int ringVerts = (nSeg + 1) * TailSides;
            int rootPole = ringVerts, tipPole = ringVerts + 1, tuftBase = ringVerts + 2;
            int tuftA = tuftBase + TuftRings * TailSides, tuftB = tuftA + 1;
            int count = tuftB + 1;
            _tailV = new Vector3[count];
            _tailN = new Vector3[count];
            _tailJ = new Vector3[nSeg + 1];
            _tailT = new Vector3[nSeg];
            _tailN1 = new Vector3[nSeg + 1];

            var tris = new System.Collections.Generic.List<int>();
            // tup: (a, b, c) ve (b, d, c) disa bakar (a halka j, b ayni halka sonraki kose, c/d sonraki halka)
            for (int j = 0; j < nSeg; j++)
                for (int s = 0; s < TailSides; s++)
                {
                    int s1 = (s + 1) % TailSides;
                    int a = j * TailSides + s, b = j * TailSides + s1, c = (j + 1) * TailSides + s, d = (j + 1) * TailSides + s1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            int last = nSeg * TailSides;
            for (int s = 0; s < TailSides; s++)
            {
                int s1 = (s + 1) % TailSides;
                tris.Add(rootPole); tris.Add(s1); tris.Add(s);                 // kok kapagi (-t)
                tris.Add(tipPole); tris.Add(last + s); tris.Add(last + s1);    // uc kapagi (+t)
            }
            // tutam: enlem halkalari -t kutbundan +t kutbuna
            for (int k = 0; k < TuftRings - 1; k++)
                for (int s = 0; s < TailSides; s++)
                {
                    int s1 = (s + 1) % TailSides;
                    int a = tuftBase + k * TailSides + s, b = tuftBase + k * TailSides + s1;
                    int c = tuftBase + (k + 1) * TailSides + s, d = tuftBase + (k + 1) * TailSides + s1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            int tl = tuftBase + (TuftRings - 1) * TailSides;
            for (int s = 0; s < TailSides; s++)
            {
                int s1 = (s + 1) % TailSides;
                tris.Add(tuftA); tris.Add(tuftBase + s1); tris.Add(tuftBase + s);
                tris.Add(tuftB); tris.Add(tl + s); tris.Add(tl + s1);
            }

            // Renk: malzeme taban rengi gobek kremi (en acik); tup koseleri govde/gobek orani (= tam govde tonu, uc bantta),
            // tutam koseleri ikisinin TailTuftLight karisimi (hafif acik ton). Tek malzeme, tek cizim.
            Color cb = body, cl = belly;
            var tube = new Color(cb.r / Mathf.Max(1e-3f, cl.r), cb.g / Mathf.Max(1e-3f, cl.g), cb.b / Mathf.Max(1e-3f, cl.b), 1f);
            Color tuftCol = Color.Lerp(tube, Color.white, PufoTuning.TailTuftLight);
            var cols = new Color[count];
            for (int i = 0; i < count; i++) cols[i] = i < tuftBase ? tube : tuftCol;

            _tailMesh = new Mesh { name = "PufoTail" };
            _tailMesh.MarkDynamic();
            _tailMesh.vertices = _tailV;
            _tailMesh.normals = _tailN;
            _tailMesh.colors = cols;
            _tailMesh.SetTriangles(tris, 0);

            var go = new GameObject("Tail");
            _tail = go.transform;
            _tail.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _tailMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mats.GetVertexTinted(belly);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            _tailYaw = new Spring[nSeg];
            _tailPitch = new Spring[nSeg];
            for (int i = 0; i < nSeg; i++)
            {
                bool root = i == 0;
                float m = root ? PufoTuning.TailRootMass : PufoTuning.TailChainMass;
                float k = root ? PufoTuning.TailRootStiffness : PufoTuning.TailChainStiffness;
                float c = root ? PufoTuning.TailRootDamping : PufoTuning.TailChainDamping;
                _tailYaw[i] = new Spring(m, k, c);
                _tailPitch[i] = new Spring(m, k, c);
            }
        }

        // ------------------------------------------------------------------ Kurulum

        /// <summary>Poz tablosundaki parcalari ilkellerle kurar (tek sefer; collider yok).</summary>
        public void Build()
        {
            if (_built) return;
            _mats = new PufoMaterials();

            Color32 body = Palette.PufoBody, belly = Palette.PufoBelly, cheek = Palette.PufoCheek, ink = Palette.Ink;

            _body = NewPivot("Body", transform, new Vector3(0f, BodyLift, 0f));

            Part("Torso", PrimitiveType.Sphere, _body, new Vector3(0f, BodyHeight * 0.5f, 0f), new Vector3(1.0f, BodyHeight, 1.0f), body, true);
            Part("Belly", PrimitiveType.Sphere, _body, new Vector3(0f, 0.40f, 0.26f), new Vector3(0.7f, 0.8f, 0.5f), belly, false);

            _eyeL = BuildEye("EyeL", -0.225f, ink, out _pupilL, out _arcL);
            _eyeR = BuildEye("EyeR", 0.225f, ink, out _pupilR, out _arcR);

            _cheekLRest = new Vector3(-0.33f, 0.56f, 0.35f);
            _cheekRRest = new Vector3(0.33f, 0.56f, 0.35f);
            _cheekScale = new Vector3(0.16f, 0.11f, 0.05f);
            _cheekL = Part("CheekL", PrimitiveType.Sphere, _body, _cheekLRest, _cheekScale, cheek, false);
            _cheekR = Part("CheekR", PrimitiveType.Sphere, _body, _cheekRRest, _cheekScale, cheek, false);
            _cheekL.localRotation = Quaternion.Euler(0f, -41f, 0f);
            _cheekR.localRotation = Quaternion.Euler(0f, 41f, 0f);

            // Kuyruk: tek dinamik mesh (tup + uc tutam), rig kokunde; govdeye kok noktasindan bagli (ApplyTail)
            BuildTail(body, belly);

            // Ayaklar: yatay kapsul (uzun eksen Z), rig kokunde (ezilmeden yerde kalir)
            _footLBase = new Vector3(-FootRestX, FootRestY, FootRestZ);
            _footRBase = new Vector3(FootRestX, FootRestY, FootRestZ);
            _footL = Part("FootL", PrimitiveType.Capsule, transform, _footLBase, new Vector3(0.15f, 0.125f, 0.15f), body, true);
            _footR = Part("FootR", PrimitiveType.Capsule, transform, _footRBase, new Vector3(0.15f, 0.125f, 0.15f), body, true);
            _footL.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _footR.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Bulut tutami: 3 kure (0,22 / 0,18 / 0,15); rig kokunde, govdeye yayla bagli
            _tuft = NewPivot("Tuft", transform, new Vector3(0f, BodyLift + TuftAnchorY, 0f));
            Part("TuftA", PrimitiveType.Sphere, _tuft, new Vector3(0.01f, 0.05f, 0.0f), Vector3.one * 0.22f, belly, true);
            Part("TuftB", PrimitiveType.Sphere, _tuft, new Vector3(-0.15f, -0.01f, -0.05f), Vector3.one * 0.18f, belly, true);
            Part("TuftC", PrimitiveType.Sphere, _tuft, new Vector3(0.13f, -0.02f, 0.07f), Vector3.one * 0.15f, belly, true);

            // Blob golge (rig kokunun cocugu; dunya uzayinda zemine yapisik tutulur)
            _shadow = BuildShadow();

            // Yaylar
            _s = SpringPresets.Create(SpringPreset.JellyBody);
            _lean = SpringPresets.Create(SpringPreset.LightSnappy);
            _eyeY = SpringPresets.Create(SpringPreset.LightSnappy, 1f);
            _tuftScale = SpringPresets.Create(SpringPreset.TuftAiry, 1f);
            _footRun = SpringPresets.Create(SpringPreset.LightSnappy);
            _footSpread = SpringPresets.Create(SpringPreset.LightSnappy);
            _flip = new Spring(PufoTuning.FlipMass, PufoTuning.FlipStiffness, PufoTuning.FlipDamping);
            _roll = SpringPresets.Create(PufoTuning.SlideRollPreset);
            _curl = SpringPresets.Create(PufoTuning.CurlPreset);
            _bank = SpringPresets.Create(PufoTuning.BankPreset);
            _yaw = SpringPresets.Create(PufoTuning.YawPreset);
            _gaze = SpringPresets.Create(SpringPreset.LightSnappy);
            _puff = SpringPresets.Create(PufoTuning.PuffPreset);
            _ground = SpringPresets.Create(SpringPreset.LightSnappy, 1f);
            _idleW = SpringPresets.Create(SpringPreset.AirySoft);
            _stretchZ = SpringPresets.Create(PufoTuning.StretchZPreset, 1f);
            _look = new Spring(PufoTuning.LookMass, PufoTuning.LookStiffness, PufoTuning.LookDamping);
            _spin = new Spring(PufoTuning.FlipMass, PufoTuning.FlipStiffness, PufoTuning.FlipDamping);
            _smile = SpringPresets.Create(SpringPreset.AirySoft);
            _wink = SpringPresets.Create(SpringPreset.LightSnappy);
            _stagger = SpringPresets.Create(SpringPreset.LightBouncy);
            _chin = SpringPresets.Create(SpringPreset.AirySoft); // "yumusak": yuz ve tutam gecisi (tutam hizi <= 12 m/sn)
            _diveFwd = SpringPresets.Create(SpringPreset.LightSnappy);
            _sideYaw = SpringPresets.Create(PufoTuning.SlideSidePreset);
            _sideRoll = SpringPresets.Create(PufoTuning.SlideSidePreset);
            _tailTuck = SpringPresets.Create(SpringPreset.LightSnappy);
            _jellyM = _s.Mass; _jellyK = _s.Stiffness; _jellyC = _s.Damping;
            _groundWorldY = transform.position.y;
            _tuftPos = new Spring3(0.35f, 73f, 4.7f); // TuftAiry degerleri (Spring3 on ayar almaz)
            _stepImpulse = PufoMath.ImpulseToReach(SpringPresets.Create(SpringPreset.JellyBody), StepDepth);

            _built = true;
            SnapTailRest();
            _tuftPos.Snap(transform.InverseTransformPoint(_body.TransformPoint(new Vector3(0f, TuftAnchorY, 0f))));
            Apply(0f, true);
        }

        private Transform BuildShadow()
        {
            var go = new GameObject("Shadow");
            var t = go.transform;
            t.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(PrimitiveType.Quad);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mats.GetShadow();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        private Transform BuildEye(string name, float x, Color32 ink, out GameObject pupil, out GameObject arc)
        {
            Transform eye = NewPivot(name, _body, new Vector3(x, 0.78f, 0.395f));

            // dikey kapsul 0,12 x 0,2 (Unity kapsulu: boy 2 / cap 1)
            Transform p = Part("Pupil", PrimitiveType.Capsule, eye, Vector3.zero, new Vector3(0.12f, 0.10f, 0.07f), ink, false);
            // parilti: kapsul olcegi ters bolunerek 0,035 capinda kure (yerel uzayda)
            Part("Glint", PrimitiveType.Sphere, p,
                 new Vector3(-0.018f / 0.12f, 0.05f / 0.10f, 0.03f / 0.07f),
                 new Vector3(0.035f / 0.12f, 0.035f / 0.10f, 0.035f / 0.07f), Palette.CloudLight, false);
            pupil = p.gameObject;

            // Sevinc gozu: ters "U" (yay biciminde 7 kucuk kure), yalnizca Cheer'de acik
            Transform a = NewPivot("Arc", eye, Vector3.zero);
            for (int i = 0; i < 7; i++)
            {
                float t = i / 6f;                        // 0..1
                float ang = Mathf.PI * t;                // 0..180 derece
                float px = Mathf.Cos(ang) * 0.09f;
                float py = Mathf.Sin(ang) * 0.07f - 0.035f;
                Part("ArcDot" + i, PrimitiveType.Sphere, a, new Vector3(px, py, 0.02f), Vector3.one * 0.055f, ink, false);
            }
            a.gameObject.SetActive(false);
            arc = a.gameObject;
            return eye;
        }

        private static Transform NewPivot(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private Transform Part(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale,
                               Color32 color, bool outline)
        {
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mats.Get(color, outline);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        private static Mesh _sphereMesh, _capsuleMesh, _quadMesh;

        // Collider'siz mesh: gecici ilkelden yerlesik mesh alinir, ilkel hemen silinir.
        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            Mesh cache = type == PrimitiveType.Sphere ? _sphereMesh : type == PrimitiveType.Quad ? _quadMesh : _capsuleMesh;
            if (cache == null)
            {
                var tmp = GameObject.CreatePrimitive(type);
                cache = tmp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(tmp);
                if (type == PrimitiveType.Sphere) _sphereMesh = cache;
                else if (type == PrimitiveType.Quad) _quadMesh = cache;
                else _capsuleMesh = cache;
            }
            return cache;
        }
    }
}
