using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>Saf kamera hissi hesaplari.</summary>
    public static class CameraJuiceMath
    {
        /// <summary>Tam hizda (Speed01 = 1) FOV artisi (derece): 60 -> 70.</summary>
        public const float MaxFovBoost = 10f;

        /// <summary>Serit degisiminde en buyuk yalpa (derece).</summary>
        public const float RollDegrees = 1.5f;

        /// <summary>Hedef FOV = taban + MaxFovBoost x Speed01; ReducedMotion'da taban.</summary>
        public static float FovTarget(float baseFov, float speed01, bool reducedMotion)
        {
            if (reducedMotion) return baseFov;
            return baseFov + MaxFovBoost * Mathf.Clamp01(speed01);
        }

        /// <summary>1 ic pikselin dikey aci karsiligi (derece) = FOV / ic yukseklik.</summary>
        public static float PixelAngleDegrees(float fovDegrees, int internalHeight)
        {
            return fovDegrees / Mathf.Max(2, internalHeight);
        }

        /// <summary>
        /// Birim hiz durtusunun yayda biraktigi en buyuk sapma (tepe). Yayin KENDI ayrik cozumuyle olculur
        /// (1/240 sn alt adim): analitik formul bu adimda ~%8 sapiyordu. Dogrusal sistem: tepe = bu deger x durtu.
        /// </summary>
        public static float PeakPerImpulse(Spring s)
        {
            var sim = new Spring(s.Mass, s.Stiffness, s.Damping);
            sim.Impulse(1f);
            float max = 0f;
            for (int i = 0; i < 360; i++)
            {
                float v = Mathf.Abs(sim.Step(0f, 1f / 240f));
                if (v > max) max = v;
            }
            return max;
        }

        /// <summary>Sifir hedefli yayin istenen tepeye (peak, isaretli) ulasmasi icin gereken hiz durtusu. Her cagrida kucuk bir simulasyon: onbellekle (PeakPerImpulse).</summary>
        public static float ImpulseForPeak(Spring s, float peak)
        {
            return peak / PeakPerImpulse(s);
        }
    }

    /// <summary>
    /// Kamera hissi (Camera'ya eklenir): Speed01 ile FOV artisi (SoftSlowHeavy), serit degisiminde +-1,5 derece
    /// yalpa (SnappyBouncy), inis/carpmada 1 ic piksellik sarsinti (Firm durtusu). Hepsi yaydir; elle sure/ease yok.
    /// CameraFollow YALNIZ konum yazar; bu bilesen YALNIZ FOV ve dönüs ofseti yazar: cakisma yok.
    /// ReducedMotion'da her ofset 0 (yaylar anlik sifirlanir).
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(Camera))]
    public sealed class CameraJuice : MonoBehaviour
    {
        /// <summary>true: LateUpdate kendi Tick'ini cagirir (testler false yapip Tick'i elle surer).</summary>
        public bool AutoTick = true;

        private float _speed01;
        public float Speed01
        {
            get => _speed01;
            set => _speed01 = Mathf.Clamp01(value);
        }

        public bool ReducedMotion { get; set; }

        /// <summary>
        /// Puf suzulme: true iken kamera yayla hafifce yukari ve geri cekilir (sismis Pufo onundeki engelleri
        /// ortmesin). His: "yumusak, agir" -> SoftSlowHeavy (f ~1,4 Hz, zeta ~0,87; asmasiz, ~0,5 sn'de yerlesir).
        /// Konum CameraFollow'un (0) her karede yeniden yazdigi degere EKLENIR. ReducedMotion'da 0.
        /// </summary>
        public bool Gliding { get; set; }

        /// <summary>Suzulmede kameranin tam ofseti (dunya, m): yukari ve geri.</summary>
        public static readonly Vector3 GlideOffset = new Vector3(0f, 1.1f, -0.8f);   // Pufo 1,5 -> 1,0 oldu; ofset ~%70'e

        /// <summary>0..1 suzulme kamera karisimi (yay).</summary>
        public float GlideLift => _glide.Value;

        /// <summary>Taban FOV'a eklenen yay degeri (derece).</summary>
        public float FovOffset => _fov.Value;
        /// <summary>Yalpa (derece, +z).</summary>
        public float Roll => _roll.Value;
        /// <summary>Sarsinti egimi (derece, +x = asagi).</summary>
        public float Pitch => _pitch.Value;

        public float BaseFov => _baseFov;

        private readonly Spring _fov = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _roll = SpringPresets.Create(SpringPreset.SnappyBouncy);
        private readonly Spring _pitch = SpringPresets.Create(SpringPreset.Firm);
        private readonly Spring _glide = SpringPresets.Create(SpringPreset.SoftSlowHeavy);

        // HISS A: egilmede cokme ("cevik, yumusak": LightSnappy, f ~3,2 Hz, zeta 0,72) ve inis dikey durtusu
        // ("tok": Firm, asmasiz). Konum CameraFollow'un yazdigi degere eklenir; kimse yeniden yazmadiysa onceki
        // ofset once geri alinir (birikme yok).
        private readonly Spring _crouch = SpringPresets.Create(SpringPreset.LightSnappy);
        private readonly Spring _dip = SpringPresets.Create(SpringPreset.Firm);
        private float _dipPeak = 1f;
        private Vector3 _appliedOffset;
        private Vector3 _writtenPos;
        private bool _hasWritten;

        /// <summary>Egilme suruyor (Slid/SlideEnded/Hit olaylarindan): kamera yayla SlideCrouch kadar asagi.</summary>
        public bool Sliding { get; set; }

        /// <summary>Egilme cokmesi (m, asagi pozitif).</summary>
        public float CrouchOffset => _crouch.Value * VfxTuning.SlideCrouch;

        /// <summary>Inis dikey durtusu (m, asagi pozitif).</summary>
        public float DipOffset => _dip.Value;

        private Camera _cam;
        private float _baseFov;
        private Quaternion _baseRot;
        private float _pitchPeak = 1f;
        private float _rollPeak = 1f;
        private int _lane = PlayerTuning.StartLaneIndex;
        private bool _subscribed;

        private void OnEnable()
        {
            _cam = GetComponent<Camera>();
            _baseFov = _cam.fieldOfView;
            _baseRot = transform.localRotation;
            _fov.Snap(0f);
            _roll.Snap(0f);
            _pitch.Snap(0f);
            _pitchPeak = CameraJuiceMath.PeakPerImpulse(_pitch); // bir kez (olaylarda yeni nesne yok)
            _rollPeak = CameraJuiceMath.PeakPerImpulse(_roll);
            _dipPeak = CameraJuiceMath.PeakPerImpulse(_dip);
            _feverFovPeak = CameraJuiceMath.PeakPerImpulse(_feverFov);
            _feverFov.Snap(0f);
            _feverLevelSeen = 0;
            _crouch.Snap(0f);
            _dip.Snap(0f);
            _hasWritten = false;
            _appliedOffset = Vector3.zero;
            if (_subscribed) return;
            PlayerEvents.Landed += HandleShake;
            PlayerEvents.Hit += HandleShake;
            PlayerEvents.LaneChanged += HandleLane;
            PlayerEvents.Slid += HandleSlid;
            PlayerEvents.SlideEnded += HandleSlideEnded;
            PlayerEvents.Hit += HandleSlideEnded;
            _subscribed = true;
        }

        /// <summary>Kayma suresince FOV artisi (derece): cokme yayiyla (LightSnappy) birlikte; hiz hissi. ReducedMotion'da 0.</summary>
        public const float SlideFovDeg = 5f;

        /// <summary>Kaymadan gelen anlik FOV artisi (derece).</summary>
        public float SlideFovOffset => Mathf.Min(_crouch.Value * SlideFovDeg, Mathf.Max(0f, MaxTotalFovBoost - _fov.Value));

        /// <summary>Hiz FOV'u + kayma FOV'u toplam tepe (derece): kayma payi kalan boslukla sinirli.</summary>
        public const float MaxTotalFovBoost = 14f;

        /// <summary>Fever seviyesi (VfxDirector yazar): 2 ve 3'te kucuk surekli FOV payi + seviye atlayinca nabiz.</summary>
        public int FeverLevel { get; set; }

        /// <summary>Fever FOV payi hedefi (derece): seviye 2 -> 1,5, seviye 3 -> 2,5; digerleri 0.</summary>
        public static float FeverFovTarget(int level)
        {
            return level >= 3 ? 2.5f : (level == 2 ? 1.5f : 0f);
        }

        /// <summary>Seviye 2/3'e atlayinca FOV nabzi tepesi (derece; SoftSlowHeavy durtusu, asmasiz tek vurus).</summary>
        public const float FeverFovPulseDeg = 2f;

        /// <summary>
        /// Fever'dan gelen anlik FOV payi (derece): yalniz hiz + kayma payindan KALAN boslukla sinirli; toplam artis
        /// hicbir zaman MaxTotalFovBoost'u gecmez. ReducedMotion'da 0.
        /// </summary>
        public float FeverFovOffset =>
            Mathf.Clamp(_feverFov.Value, 0f, Mathf.Max(0f, MaxTotalFovBoost - _fov.Value - SlideFovOffset));

        /// <summary>Taban FOV'a eklenen toplam artis (hiz + kayma + Fever), derece.</summary>
        public float TotalFovBoost => _fov.Value + SlideFovOffset + FeverFovOffset;

        private readonly Spring _feverFov = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private float _feverFovPeak = 1f;
        private int _feverLevelSeen;

        /// <summary>Kayma girisinde kameranin kisa dikey durtusu (m, tepe; Firm yay, asmasiz). Cokmenin (yay) ustune.</summary>
        public const float SlideDipPeak = 0.12f;

        private void HandleSlid()
        {
            Sliding = true;
            if (!ReducedMotion) _dip.Impulse(SlideDipPeak / _dipPeak);
        }
        private void HandleSlideEnded() { Sliding = false; }

        /// <summary>
        /// Inis dikey durtusu: siddet 0..1 (dusus hizindan, VfxTuning.LandIntensity01) -> Firm yayda
        /// LandDipMin..LandDipMax tepe. ReducedMotion'da etkisiz.
        /// </summary>
        public void Land(float intensity01)
        {
            if (ReducedMotion) return;
            float peak = Mathf.Lerp(VfxTuning.LandDipMin, VfxTuning.LandDipMax, Mathf.Clamp01(intensity01));
            _dip.Impulse(peak / _dipPeak);
        }

        private void OnDisable()
        {
            if (_subscribed)
            {
                PlayerEvents.Landed -= HandleShake;
                PlayerEvents.Hit -= HandleShake;
                PlayerEvents.LaneChanged -= HandleLane;
                PlayerEvents.Slid -= HandleSlid;
                PlayerEvents.SlideEnded -= HandleSlideEnded;
                PlayerEvents.Hit -= HandleSlideEnded;
                _subscribed = false;
            }
            if (_cam != null) _cam.fieldOfView = _baseFov;
            transform.localRotation = _baseRot;
            if (_hasWritten && transform.position == _writtenPos) transform.position -= _appliedOffset;
            _hasWritten = false;
            _appliedOffset = Vector3.zero;
        }

        private int InternalHeight
        {
            get { return _cam != null && _cam.targetTexture != null ? _cam.targetTexture.height : VfxMath.DefaultInternalHeight; }
        }

        private void HandleShake()
        {
            if (ReducedMotion || _cam == null) return;
            float px = CameraJuiceMath.PixelAngleDegrees(_cam.fieldOfView, InternalHeight);
            _pitch.Impulse(px / _pitchPeak);
        }

        /// <summary>Kucuk kamera durtusu (inis/carpma ile ayni: 1 ic piksel egim yayi). Kalkan engel yutunca.</summary>
        public void Nudge()
        {
            HandleShake();
        }

        private void HandleLane(int lane)
        {
            int dir = lane > _lane ? 1 : (lane < _lane ? -1 : 0);
            _lane = lane;
            if (dir == 0 || ReducedMotion) return;
            // Saga gecerken kamera saga yatar (saat yonu = -z).
            _roll.Impulse(-dir * CameraJuiceMath.RollDegrees / _rollPeak);
        }

        private void LateUpdate()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (_cam == null) return;
            if (ReducedMotion)
            {
                _fov.Snap(0f);
                _roll.Snap(0f);
                _pitch.Snap(0f);
                _glide.Snap(0f);
                _crouch.Snap(0f);
                _dip.Snap(0f);
                _feverFov.Snap(0f);
            }
            else
            {
                if (FeverLevel > _feverLevelSeen && FeverLevel >= 2) _feverFov.Impulse(FeverFovPulseDeg / _feverFovPeak);
                _feverFov.Step(FeverFovTarget(FeverLevel), dt);
                _crouch.Step(Sliding ? 1f : 0f, dt);
                _dip.Step(0f, dt);
                _glide.Step(Gliding ? 1f : 0f, dt);
                _fov.Step(CameraJuiceMath.FovTarget(_baseFov, _speed01, false) - _baseFov, dt);
                _roll.Step(0f, dt);
                _pitch.Step(0f, dt);
            }
            _feverLevelSeen = FeverLevel;
            _cam.fieldOfView = _baseFov + TotalFovBoost;
            transform.localRotation = _baseRot * Quaternion.Euler(_pitch.Value, 0f, _roll.Value);
            // Egilme cokmesi + inis durtusu: CameraFollow bu kare yazmadiysa onceki ofset once geri alinir
            if (_hasWritten && transform.position == _writtenPos) transform.position -= _appliedOffset;
            if (_glide.Value != 0f) transform.position += GlideOffset * _glide.Value;
            _appliedOffset = Vector3.down * (CrouchOffset + DipOffset);
            transform.position += _appliedOffset;
            _writtenPos = transform.position;
            _hasWritten = true;
        }
    }
}
