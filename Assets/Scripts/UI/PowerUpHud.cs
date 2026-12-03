using Bendrunner.Core.Motion;
using Bendrunner.Core.Score;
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
    ///  - Depo rozeti (sol alt, duraklat dugmesinin aynasi): SECILI depo guclendiricisinin ikonu + "xN" adedi. Cift dokunma /
    ///    E tusu onu etkinlestirir (PowerUpsManager.UseSelected); rozete dokunmak sonraki dolu ture gecirir (CycleSelected).
    ///    Kosu surerken ve depoda adet varken gorunur, bos ya da HUD gizliyken gizli. Belirme SnappyBouncy olcek (0 -> 1),
    ///    adet dusunce ya da tur degisince LightSnappy kucuk sikisma (negatif durtu, geri yaylanir). Elle sure/ease yok.
    /// Saat: oyun zamani (duraklatinca durur). ReducedMotion: olcek hareketi yok; toast yalniz saydamlikla soner,
    /// rozetler aninda belirir/kaybolur.
    /// </summary>
    public sealed class PowerUpHud : MonoBehaviour
    {
        public const string X2Label = "x2";
        public const float PopKick = 2f;
        public const float BadgeKick = 2.5f;
        public const float SettleEps = 0.02f;
        public const float SettleVel = 0.15f;
        public const float HiddenAlpha = 0.01f;
        /// <summary>Depo rozetinin belirme durtusu (BadgeKick ile ayni buyukluk sinifi).</summary>
        public const float StockKick = 3f;
        /// <summary>Adet dustugunde/tur degisince negatif durtu: rozet bir an sikisip geri yaylanir.</summary>
        public const float StockNudge = 2.5f;

        internal RectTransform ToastBody;
        internal CanvasGroup ToastGroup;
        internal Text ToastText;
        internal Image ToastIcon;
        internal RectTransform Badge;
        internal Text BadgeText;
        public RectTransform StockRoot { get; private set; }
        public UiButton StockButton { get; private set; }
        internal Image StockIcon;
        internal Text StockCountText;

        private readonly Spring _pop = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _fade = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 0f);
        private readonly Spring _badge = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private bool _fading;
        private bool _doubled;

        private readonly Spring _stock = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _stockNudge = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private HudView _hud;
        private bool _stockOn;
        private int _shownKind = -1;
        private int _shownCount = -1;

        public bool ReducedMotion { get; set; }
        public string ToastCaption { get { return ToastText != null ? ToastText.text : null; } }
        public bool ToastVisible { get { return ToastBody != null && ToastBody.gameObject.activeSelf && ToastGroup.alpha > HiddenAlpha; } }
        public float ToastScale { get { return ToastBody != null ? ToastBody.localScale.x : 0f; } }
        public float ToastAlpha { get { return ToastGroup != null ? ToastGroup.alpha : 0f; } }
        public bool BadgeVisible { get { return Badge != null && Badge.gameObject.activeSelf && Badge.localScale.x > 0.01f; } }
        public float BadgeScale { get { return Badge != null ? Badge.localScale.x : 0f; } }
        public int ToastCount { get; private set; }
        public bool StockVisible { get { return StockRoot != null && StockRoot.gameObject.activeSelf && StockRoot.localScale.x > 0.01f; } }
        public float StockScale { get { return StockRoot != null ? StockRoot.localScale.x : 0f; } }
        /// <summary>Rozetteki adet yazisi ("x3"); gorunmuyorsa bos olabilir.</summary>
        public string StockCountString { get { return StockCountText != null ? StockCountText.text : null; } }
        /// <summary>Rozetin gosterdigi tur (UI enum sayisal degeri; yoksa -1).</summary>
        public int StockKind { get { return _shownKind; } }

        // Rozetin envanteri: HudView'in oturumundan (HUD baglanmadiysa null: rozet hep gizli).
        private PowerUpInventory Inventory
        {
            get
            {
                if (_hud == null) _hud = GetComponentInParent<HudView>();
                return _hud != null ? _hud.StockInventory : null;
            }
        }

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

        /// <summary>
        /// Depo rozetini kurar (HudBuilder, alt grubun icine: HUD ile birlikte gelir/gider). Duraklat dugmesinin
        /// aynasi: sol alt, ayni boyut ve yuz. Baslangicta gizli.
        /// </summary>
        public void BuildStock(RectTransform parent, float margin)
        {
            RectTransform root = UiKit.NewRect("PowerUpStock", parent);
            UiKit.Place(root, new Vector2(0, 0), new Vector2(0, 0), new Vector2(margin, margin + 24f), new Vector2(150, 150));
            StockRoot = root;

            UiButton button = UiButton.Create(root, "StockButton", "", new Vector2(150, 150),
                                              Palette.HudText, Palette.Ink, UiTypography.Label, 6f, 10);
            UiKit.Place((RectTransform)button.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 150));
            button.Pose.CaptureBase();
            button.Clicked += OnStockClicked;
            StockButton = button;

            Image icon = UiKit.NewImage(button.transform, "Icon", PixelIcons.Invincible(), Color.white);
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(84, 84));
            icon.preserveAspect = true;
            StockIcon = icon;

            Text count = UiKit.NewText(button.transform, "Count", "x0", UiTypography.Label, TextAnchor.LowerRight, Palette.CoinBody, digits: true);
            UiKit.Place(count.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-8f, 6f), new Vector2(120, 56));
            StockCountText = count;

            HideStock();
        }

        private void OnStockClicked()
        {
            PowerUpInventory inv = Inventory;
            if (inv != null && inv.CycleSelected() && !ReducedMotion) _stockNudge.Impulse(-StockNudge);
        }

        private void HideStock()
        {
            _stockOn = false;
            _shownKind = -1;
            _shownCount = -1;
            _stock.Snap(0f);
            _stockNudge.Snap(0f);
            if (StockRoot == null) return;
            StockRoot.localScale = Vector3.zero;
            StockRoot.gameObject.SetActive(false);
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
            HideStock();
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

            TickStock(dt);
        }

        // Depo rozeti: gorunur = HUD acik + secili tur var. Her karede envanterden okunur (adetler bellekte onbellekli).
        private void TickStock(float dt)
        {
            if (StockRoot == null) return;
            if (_hud == null) _hud = GetComponentInParent<HudView>();
            PowerUpInventory inv = Inventory;
            Bendrunner.Core.Chunks.PowerUpKind? selected = inv != null ? inv.Selected : null;
            bool want = selected.HasValue && (_hud == null || _hud.IsShown);

            if (want)
            {
                int kind = (int)selected.Value;
                int count = inv.Count(selected.Value);
                if (kind != _shownKind) StockIcon.sprite = IconFor((PowerUpKind)kind);
                if (count != _shownCount) StockCountText.text = "x" + count;
                if (!_stockOn)
                {
                    _stockOn = true;
                    StockRoot.gameObject.SetActive(true);
                    if (!ReducedMotion) _stock.Impulse(StockKick);
                }
                else if ((kind != _shownKind || count < _shownCount) && !ReducedMotion)
                {
                    _stockNudge.Impulse(-StockNudge);
                }
                _shownKind = kind;
                _shownCount = count;
            }
            else if (_stockOn)
            {
                _stockOn = false;
                _shownKind = -1;
                _shownCount = -1;
            }

            if (!StockRoot.gameObject.activeSelf) return;
            float target = _stockOn ? 1f : 0f;
            float s, n;
            if (ReducedMotion)
            {
                _stock.Snap(target);
                _stockNudge.Snap(0f);
                s = target;
                n = 0f;
            }
            else
            {
                s = Mathf.Max(0f, _stock.Step(target, dt));
                n = _stockNudge.Step(0f, dt);
            }
            StockRoot.localScale = Vector3.one * (s * (1f + n));
            if (!_stockOn && s <= 0.01f && Mathf.Abs(_stock.Velocity) < SettleVel) StockRoot.gameObject.SetActive(false);
        }

        private void Apply()
        {
            float s = ReducedMotion ? 1f : Mathf.Max(0f, _pop.Value);
            ToastBody.localScale = new Vector3(s, s, 1f);
            ToastGroup.alpha = Mathf.Clamp01(_fade.Value);
        }
    }
}
