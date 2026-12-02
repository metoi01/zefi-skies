using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Kalkan kabarcigi: Pufo govdesini saran yari saydam, kontursuz, dither'li billboard (VfxSprites.Bubble),
    /// kameraya biraz yakin (Pufo'nun onunde ince bir zar gibi okunur).
    /// Hareket yaylardan (sure/ease yok):
    ///  - Olcek: LightBouncy (f ~2,7 Hz, zeta ~0,5) acilista 0 -> 1 kucuk asmayla "pit" diye sisler; kapanista 0.
    ///  - Nefes: AirySoft (f ~1,8 Hz, zeta ~0,77) yay durunca kucuk durtu alir (kendi kendini besleyen yavas nefes).
    ///  - Uyari (son ShieldWarnSeconds): her yerlesmede daha guclu SnappyBouncy durtusu (titreme) ve saydamlik
    ///    kalan sureyle orantili soner (durumdan turer, zamanlayici yok).
    ///  - Engel yutunca Flash(): olcege durtu + parlak kare (saydamlik 1).
    /// ReducedMotion: olcek aninda 1/0, nefes ve titreme yok; uyari yalniz saydamlik.
    /// </summary>
    public sealed class ShieldBubble : MonoBehaviour
    {
        public const float BreathKick = 0.35f;     // olcek/sn: tepe ~%2
        public const float WarnKick = 1.6f;        // olcek/sn: tepe ~%8 titreme
        public const float FlashKick = 2.2f;
        public const float SettleEps = 0.01f;
        public const float SettleVel = 0.05f;
        public const float BaseAlpha = 0.95f;
        public const float WarnMinAlpha = 0.25f;
        /// <summary>Kabarcik merkezi: ayaklardan yukari (m) ve kameraya dogru (m).</summary>
        public const float CenterY = 1.3f;
        public const float TowardCamera = 0.9f;

        public Transform Follow;
        public Camera Cam;
        public PowerUpsManager Manager;

        private readonly Spring _scale = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
        private readonly Spring _breath = SpringPresets.Create(SpringPreset.AirySoft, 0f);
        private readonly Spring _warn = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private SpriteRenderer _r;
        private float _flash;
        private bool _on;

        public bool ReducedMotion { get; set; }
        public bool IsOn { get { return _on; } }
        public bool Visible { get { return _r != null && _r.enabled; } }
        public float Scale { get { return transform.localScale.x; } }
        public float Alpha { get { return _r != null ? _r.color.a : 0f; } }
        public bool Warning { get; private set; }
        public int Flashes { get; private set; }

        public static ShieldBubble Create(Transform parent, Transform follow, Camera cam, PowerUpsManager manager)
        {
            var go = new GameObject("ShieldBubble");
            if (parent != null) go.transform.SetParent(parent, false);
            var b = go.AddComponent<ShieldBubble>();
            b.Follow = follow;
            b.Cam = cam;
            b.Manager = manager;
            return b;
        }

        private void Awake()
        {
            _r = gameObject.AddComponent<SpriteRenderer>();
            _r.sprite = VfxSprites.Bubble();
            _r.sharedMaterial = VfxSprites.SpriteMaterial;
            _r.sortingOrder = 10;
            _r.enabled = false;
            transform.localScale = Vector3.zero;
        }

        private void OnEnable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += HandleOn;
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded += HandleOff;
        }

        private void OnDisable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= HandleOn;
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded -= HandleOff;
        }

        private void HandleOn(float duration) { SetOn(true); }
        private void HandleOff() { SetOn(false); }

        public void SetOn(bool on)
        {
            if (on && !_on && _r != null) _r.enabled = true;
            _on = on;
            if (ReducedMotion) _scale.Snap(on ? 1f : 0f);
        }

        /// <summary>Engel yutuldu: kabarcik parlar ve kucuk bir sekme yapar.</summary>
        public void Flash()
        {
            if (!_on) return;
            Flashes++;
            _flash = 1f;
            if (!ReducedMotion) _scale.Impulse(FlashKick);
        }

        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (_r == null || !_r.enabled) return;
            float remaining = Manager != null ? Manager.Remaining(Bendrunner.Core.Chunks.PowerUpKind.Invincible) : PowerUpConfig.InvincibleDuration;
            Warning = _on && remaining <= PowerUpConfig.ShieldWarnSeconds;

            if (ReducedMotion)
            {
                _scale.Snap(_on ? 1f : 0f);
                _breath.Snap(0f);
                _warn.Snap(0f);
            }
            else
            {
                _scale.Step(_on ? 1f : 0f, dt);
                _breath.Step(0f, dt);
                _warn.Step(0f, dt);
                if (_on && Mathf.Abs(_breath.Value) < SettleEps && Mathf.Abs(_breath.Velocity) < SettleVel)
                    _breath.Impulse(BreathKick);
                if (Warning && Mathf.Abs(_warn.Value) < SettleEps && Mathf.Abs(_warn.Velocity) < SettleVel)
                    _warn.Impulse(WarnKick);
            }

            float s = Mathf.Max(0f, _scale.Value * (1f + _breath.Value + _warn.Value));
            transform.localScale = new Vector3(s, s, s);

            float alpha = BaseAlpha;
            if (Warning) alpha = Mathf.Lerp(WarnMinAlpha, BaseAlpha, Mathf.Clamp01(remaining / PowerUpConfig.ShieldWarnSeconds));
            _flash *= Mathf.Exp(-6f * Mathf.Max(0f, dt));   // parlama ustel soner (omega 6/sn)
            alpha = Mathf.Clamp01(Mathf.Max(alpha, _flash));
            _r.color = new Color(1f, 1f, 1f, alpha);

            if (Follow != null)
            {
                Vector3 c = Follow.position + Vector3.up * CenterY;
                if (Cam != null)
                {
                    c -= Cam.transform.forward * TowardCamera;
                    transform.rotation = Cam.transform.rotation;
                }
                transform.position = c;
            }

            // Kapanis: olcek sifira inince kabarcik "patlar" (asma beklenmez).
            if (!_on && _scale.Value <= 0.01f)
            {
                _scale.Snap(0f);
                transform.localScale = Vector3.zero;
                _r.enabled = false;
            }
        }
    }
}
