using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Guclendirici HUD eklentileri (HudView'dan ayri):
    ///  - Toast: alinan guclendiricinin ikonu + adi (PowerUpNames), ortada HIZ! etiketinin altinda. Pop SnappyBouncy
    ///    (f ~2,9 Hz, zeta ~0,6: "cevik, zipzip"), pop yerlesince SoftSlowHeavy ile soner (SpeedToast ile ayni his).
    ///  - "x2" rozeti: coin sayacinin altinda, cift coin suresince gorunur (SnappyBouncy olcek 0 -> 1); her coin'de
    ///    kucuk durtu. Sembol (UiStrings degil).
    /// Saat: oyun zamani (duraklatinca durur). ReducedMotion: olcek hareketi yok; toast yalniz saydamlikla soner,
    /// rozet aninda belirir/kaybolur.
    /// </summary>
    public sealed class PowerUpHud : MonoBehaviour
    {
        public const string X2Label = "x2";
        public const float PopKick = 2f;
        public const float BadgeKick = 2.5f;
        public const float SettleEps = 0.02f;
        public const float SettleVel = 0.15f;
        public const float HiddenAlpha = 0.01f;

        internal RectTransform ToastBody;
        internal CanvasGroup ToastGroup;
        internal Text ToastText;
        internal Image ToastIcon;
        internal RectTransform Badge;
        internal Text BadgeText;

        private readonly Spring _pop = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _fade = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 0f);
        private readonly Spring _badge = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private bool _fading;
        private bool _doubled;

        public bool ReducedMotion { get; set; }
        public string ToastCaption { get { return ToastText != null ? ToastText.text : null; } }
        public bool ToastVisible { get { return ToastBody != null && ToastBody.gameObject.activeSelf && ToastGroup.alpha > HiddenAlpha; } }
        public float ToastScale { get { return ToastBody != null ? ToastBody.localScale.x : 0f; } }
        public float ToastAlpha { get { return ToastGroup != null ? ToastGroup.alpha : 0f; } }
        public bool BadgeVisible { get { return Badge != null && Badge.gameObject.activeSelf && Badge.localScale.x > 0.01f; } }
        public float BadgeScale { get { return Badge != null ? Badge.localScale.x : 0f; } }
        public int ToastCount { get; private set; }

        public static PowerUpHud Build(RectTransform root, float margin)
        {
            var hud = root.gameObject.AddComponent<PowerUpHud>();

            RectTransform host = UiKit.NewRect("PowerUpToast", root);
            UiKit.Stretch(host);
            RectTransform body = UiKit.NewRect("Body", host);
            UiKit.Place(body, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -(margin + 470f)), new Vector2(620, 110));
            hud.ToastBody = body;
            hud.ToastGroup = body.gameObject.AddComponent<CanvasGroup>();
            hud.ToastGroup.interactable = false;
            hud.ToastGroup.blocksRaycasts = false;

            var layout = body.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 18f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Image icon = UiKit.NewImage(body, "Icon", PixelIcons.Invincible(), Color.white);
            var iconLe = icon.gameObject.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 84f;
            iconLe.preferredHeight = 84f;
            icon.preserveAspect = true;
            hud.ToastIcon = icon;
            Text label = UiKit.NewText(body, "Label", PowerUpNames.Shield, 72, TextAnchor.MiddleLeft, Palette.HudText);
            var labelLe = label.gameObject.AddComponent<LayoutElement>();
            labelLe.minHeight = 84f;
            hud.ToastText = label;

            Text badge = UiKit.NewText(root, "CoinX2Badge", X2Label, 60, TextAnchor.MiddleRight, Palette.CoinBody);
            UiKit.Place(badge.rectTransform, new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-margin, -(margin + 136f)), new Vector2(160, 54));
            hud.Badge = badge.rectTransform;
            hud.BadgeText = badge;

            hud.HideToast();
            hud.SetBadge(false, true);
            return hud;
        }

        private void OnEnable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += OnShield;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected += OnDouble;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded += OnDoubleEnded;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected += OnJump;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected += OnMagnet;
            CollisionDetection.CollidedCoin += OnCoin;
            GameLogic.OnGameRestartHold += HideAll;
            GameLogic.OnGameReset += HideAll;
        }

        private void OnDisable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= OnShield;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected -= OnDouble;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded -= OnDoubleEnded;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected -= OnJump;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected -= OnMagnet;
            CollisionDetection.CollidedCoin -= OnCoin;
            GameLogic.OnGameRestartHold -= HideAll;
            GameLogic.OnGameReset -= HideAll;
        }

        private void OnShield(float d) { ShowToast(PowerUpKind.Invincible); }
        private void OnDouble(float d) { ShowToast(PowerUpKind.CoinsDoubled); SetBadge(true, false); }
        private void OnDoubleEnded() { SetBadge(false, false); }
        private void OnJump(float d) { ShowToast(PowerUpKind.HighJump); }
        private void OnMagnet(float d) { ShowToast(PowerUpKind.Magnet); }

        private void OnCoin(GameObject coin)
        {
            if (_doubled && !ReducedMotion) _badge.Impulse(BadgeKick * 0.5f);
        }

        public static Sprite IconFor(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return PixelIcons.Invincible();
                case PowerUpKind.CoinsDoubled: return PixelIcons.CoinsDoubled();
                case PowerUpKind.HighJump: return PixelIcons.HighJump();
                default: return PowerUpIcons.Magnet();
            }
        }

        public void ShowToast(PowerUpKind kind)
        {
            if (ToastBody == null) return;
            ToastCount++;
            ToastText.text = PowerUpNames.For(kind);
            ToastIcon.sprite = IconFor(kind);
            ToastBody.gameObject.SetActive(true);
            _fading = false;
            if (ReducedMotion)
            {
                _pop.Snap(1f);
                _fade.Snap(1f);
                _fading = true;
            }
            else
            {
                _fade.Snap(Mathf.Max(_fade.Value, 1f));
                _pop.Impulse(PopKick);
            }
            Apply();
        }

        public void HideToast()
        {
            _pop.Snap(0f);
            _fade.Snap(0f);
            _fading = false;
            if (ToastGroup != null) ToastGroup.alpha = 0f;
            if (ToastBody != null)
            {
                ToastBody.localScale = Vector3.zero;
                ToastBody.gameObject.SetActive(false);
            }
        }

        public void SetBadge(bool on, bool instant)
        {
            _doubled = on;
            if (Badge == null) return;
            if (on) Badge.gameObject.SetActive(true);
            if (instant || ReducedMotion)
            {
                _badge.Snap(on ? 1f : 0f);
                Badge.localScale = Vector3.one * _badge.Value;
                if (!on) Badge.gameObject.SetActive(false);
            }
            else if (on)
            {
                _badge.Impulse(BadgeKick);
            }
        }

        private void HideAll()
        {
            HideToast();
            SetBadge(false, true);
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (ToastBody != null && ToastBody.gameObject.activeSelf)
            {
                if (!_fading)
                {
                    _pop.Step(1f, dt);
                    if (Mathf.Abs(_pop.Value - 1f) < SettleEps && Mathf.Abs(_pop.Velocity) < SettleVel) _fading = true;
                }
                else
                {
                    if (!ReducedMotion) _pop.Step(1f, dt);
                    _fade.Step(0f, dt);
                }
                Apply();
                if (_fading && _fade.Value <= HiddenAlpha) HideToast();
            }

            if (Badge != null && Badge.gameObject.activeSelf)
            {
                float s = ReducedMotion ? (_doubled ? 1f : 0f) : Mathf.Max(0f, _badge.Step(_doubled ? 1f : 0f, dt));
                if (ReducedMotion) _badge.Snap(s);
                Badge.localScale = new Vector3(s, s, 1f);
                if (!_doubled && s <= 0.01f && Mathf.Abs(_badge.Velocity) < SettleVel) Badge.gameObject.SetActive(false);
            }
        }

        private void Apply()
        {
            float s = ReducedMotion ? 1f : Mathf.Max(0f, _pop.Value);
            ToastBody.localScale = new Vector3(s, s, 1f);
            ToastGroup.alpha = Mathf.Clamp01(_fade.Value);
        }
    }
}
