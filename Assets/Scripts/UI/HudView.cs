using System;
using System.Collections.Generic;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Score;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    public enum PowerUpKind
    {
        Invincible = 0,
        CoinsDoubled = 1,
        HighJump = 2,
        Magnet = 3
    }

    /// <summary>
    /// Oyun ici HUD. Skor/coin/near-miss/Flow'u RunSession'dan her
    /// karede okur; guclendirici ikonlari PowerUpEvents'e abone olur (OnEnable/OnDisable).
    /// TUM hareket Spring ile; elle sure/ease yok. ReducedMotion: durtu ve ucus yok, degerler
    /// hedefe tek adimda gider.
    /// Kurulum: HudBuilder.Build.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        // Durtu buyuklukleri (yay hizi; tepe yer degistirme ~ v / omega). "Kucuk durtu".
        private const float CountPulse = 3.0f;
        private const float BadgePulse = 3.5f;
        private const float BarKick = 2.5f;

        internal sealed class PowerIcon
        {
            public PowerUpKind Kind;
            public RectTransform Root;
            public Image Ring;
            public bool Active;
            public double End;
            public float Duration;
            public Spring Scale = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
            public Spring FlyX = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
            public Spring FlyY = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
            public Spring SlotY = SpringPresets.Create(SpringPreset.Snappy, 0f);
            public float SlotTarget;
        }

        // HudBuilder tarafindan baglanir.
        internal UiSpringPose TopPose, BottomPose;
        internal CanvasGroup Group;
        internal Text ScoreText, CoinText, BadgeText, FlowLabel;
        internal Text MultText;
        internal RectTransform MultRect;
        /// <summary>FlowLabel'in sol kenari (HudBuilder): carpan yazisi "FEVER" yazisinin hemen sagina yerlesir.</summary>
        internal float FlowLabelX;
        private const float MultGap = 18f;
        private bool _multPlaced;
        internal RectTransform ScoreRect, CoinRect, BadgeRect, BarRect, BarFill;
        internal Image BarFillImage;
        public UiButton PauseButton { get; internal set; }

        /// <summary>Grumbo yakinligi bandi ve satiri (ChaserDirector surer).</summary>
        public ChaserEdge ChaserEdge { get; internal set; }
        internal readonly PowerIcon[] Icons = new PowerIcon[4];
        internal const float IconSize = 120f;
        internal const float IconSlotX = -108f;     // sag kenardan (merkez)
        internal const float IconSlotY0 = -273f;    // ilk ikon merkezi (coin satirinin altinda)
        internal float IconPitch = 136f;
        /// <summary>Kombo kancasi (Combo.ComboBadge yazar): rozet olcegi carpani, varsayilan 1.</summary>
        internal float BadgeBoost = 1f;

        public event Action PauseRequested;

        /// <summary>Zaman kaynagi (halka sayac icin). Varsayilan Time.timeAsDouble (duraklatinca durur).</summary>
        public Func<double> Clock { get; set; } = () => Time.timeAsDouble;

        public bool IsShown { get; private set; }

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in GetComponentsInChildren<UiSpringPose>(true)) p.ReducedMotion = value;
                if (ChaserEdge != null) ChaserEdge.ReducedMotion = value;
            }
        }

        private RunSession _session;
        private readonly Spring _scorePulse = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly Spring _coinPulse = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly Spring _badgeScale = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _bar = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly Spring _barKick = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _feverBlend = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly List<PowerIcon> _order = new List<PowerIcon>();
        private int _shownScore = -1, _shownCoins = -1, _shownMult = 1;
        private bool _prevFever;
        private int _prevFeverLevel;
        private int _prevFeverBonuses;
        /// <summary>Seviye atlama nabzi Flow dolma nabzinin bu kati (biraz daha belirgin, yine kucuk).</summary>
        private const float LevelKickScale = 1.2f;

        // Test gozlemleri
        public float ScoreScale { get { return ScoreRect != null ? ScoreRect.localScale.x : 1f; } }
        public string CoinString { get { return CoinText != null ? CoinText.text : null; } }
        public string FlowString { get { return FlowLabel != null ? FlowLabel.text : null; } }
        /// <summary>Fever carpan yazisi ("x2".."x4"); Fever yokken null.</summary>
        public string MultString { get { return MultText != null && MultText.enabled ? MultText.text : null; } }
        public float MultScaleNow { get { return MultRect != null ? MultRect.localScale.x : 0f; } }
        public string BadgeString { get { return BadgeText != null ? BadgeText.text : null; } }
        public float CoinScale { get { return CoinRect != null ? CoinRect.localScale.x : 1f; } }
        public float BadgeScaleNow { get { return BadgeRect != null ? BadgeRect.localScale.x : 0f; } }
        public float BarFillNow { get { return BarFill != null ? BarFill.anchorMax.x : 0f; } }
        /// <summary>Guclendirici ikonunun anlik olcegi (0 = yok/gizli).</summary>
        public float PowerIconScale(PowerUpKind kind)
        {
            PowerIcon i = Icons[(int)kind];
            return i != null && i.Root.gameObject.activeSelf ? i.Root.localScale.x : 0f;
        }

        public int ActivePowerUpCount
        {
            get
            {
                int n = 0;
                foreach (var i in Icons) if (i != null && i.Active) n++;
                return n;
            }
        }

        public void Bind(RunSession session)
        {
            _session = session;
            _shownScore = -1;
            _shownCoins = -1;
            _shownMult = 1;
            _prevFever = false;
            _prevFeverLevel = 0;
            _prevFeverBonuses = 0;
        }

        /// <summary>Oturumun depo envanteri (PowerUpHud depo rozeti her karede buradan okur; oturum Init ile yenilense de guncel kalir).</summary>
        internal PowerUpInventory StockInventory { get { return _session != null ? _session.Inventory : null; } }

        // --- Abonelikler -------------------------------------------------------

        private void OnEnable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += OnInvincibleCollected;
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded += OnInvincibleEnded;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected += OnCoinsDoubledCollected;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded += OnCoinsDoubledEnded;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected += OnHighJumpCollected;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded += OnHighJumpEnded;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected += OnMagnetCollected;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpEnded += OnMagnetEnded;
        }

        private void OnDisable()
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= OnInvincibleCollected;
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded -= OnInvincibleEnded;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected -= OnCoinsDoubledCollected;
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded -= OnCoinsDoubledEnded;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected -= OnHighJumpCollected;
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded -= OnHighJumpEnded;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected -= OnMagnetCollected;
            PowerUpsManager.PowerUpEvents.OnMagnetPowerUpEnded -= OnMagnetEnded;
        }

        internal void HandlePauseClicked() { PauseRequested?.Invoke(); }

        private void OnInvincibleCollected(float d) { NotifyPowerUp(PowerUpKind.Invincible, d); }
        private void OnInvincibleEnded() { EndPowerUp(PowerUpKind.Invincible); }
        private void OnCoinsDoubledCollected(float d) { NotifyPowerUp(PowerUpKind.CoinsDoubled, d); }
        private void OnCoinsDoubledEnded() { EndPowerUp(PowerUpKind.CoinsDoubled); }
        private void OnHighJumpCollected(float d) { NotifyPowerUp(PowerUpKind.HighJump, d); }
        private void OnHighJumpEnded() { EndPowerUp(PowerUpKind.HighJump); }
        private void OnMagnetCollected(float d) { NotifyPowerUp(PowerUpKind.Magnet, d); }
        private void OnMagnetEnded() { EndPowerUp(PowerUpKind.Magnet); }

        // --- Gorunurluk --------------------------------------------------------

        public void Show()
        {
            if (IsShown) return;
            IsShown = true;
            Group.interactable = true;
            Group.blocksRaycasts = true;
            TopPose.MoveTo(1f, 0f);       // skor ve coin yukaridan iner
            BottomPose.MoveTo(1f, 0f);
        }

        public void Hide()
        {
            ClearIcons();
            if (!IsShown) return;
            IsShown = false;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            TopPose.MoveTo(1f, TopPose.HiddenOffset);   // olumde yukari cekilir
            BottomPose.MoveTo(1f, BottomPose.HiddenOffset);
        }

        // --- Guclendirici ikonlari --------------------------------------------

        /// <summary>Guclendirici toplandi (olay isleyicileri ve araclar cagirir).</summary>
        public void NotifyPowerUp(PowerUpKind kind, float duration)
        {
            PowerIcon icon = Icons[(int)kind];
            if (icon == null || !(duration > 0f)) return;
            icon.Duration = duration;
            icon.End = Clock() + duration;
            if (icon.Active)
            {
                if (!_reduced) icon.Scale.Impulse(CountPulse); // yenilendi: kucuk durtu
                return;
            }
            icon.Active = true;
            _order.Add(icon);
            icon.Root.gameObject.SetActive(true);
            UpdateSlots();
            icon.SlotY.Snap(icon.SlotTarget);
            if (_reduced)
            {
                icon.Scale.Snap(1f); icon.FlyX.Snap(0f); icon.FlyY.Snap(0f);   // ikon yerinde belirir
            }
            else
            {
                icon.Scale.Snap(0f);
                icon.FlyX.Snap(-420f);   // alt-orta civarindan HUD'a ucar (LightBouncy)
                icon.FlyY.Snap(-760f);
            }
        }

        public void EndPowerUp(PowerUpKind kind)
        {
            PowerIcon icon = Icons[(int)kind];
            if (icon == null || !icon.Active) return;
            icon.Active = false;
            _order.Remove(icon);
            UpdateSlots();
        }

        private void ClearIcons()
        {
            foreach (var icon in Icons)
            {
                if (icon == null) continue;
                icon.Active = false;
                icon.Scale.Snap(0f);
                icon.Root.gameObject.SetActive(false);
            }
            _order.Clear();
        }

        private void UpdateSlots()
        {
            for (int i = 0; i < _order.Count; i++) _order[i].SlotTarget = -i * IconPitch;
        }

        // --- Her kare ---------------------------------------------------------

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        private float Step(Spring s, float target, float dt)
        {
            if (_reduced) { s.Snap(target); return target; }
            return s.Step(target, dt);
        }

        public void Tick(float dt)
        {
            if (_session == null || ScoreText == null) return;

            // Skor: metin yalniz tam sayi degisince; durtu yalniz coin buyuklugunde sicramada.
            int score = (int)Math.Min(Math.Floor(_session.Score), int.MaxValue);
            if (score != _shownScore)
            {
                if (_shownScore >= 0 && score - _shownScore >= (int)ScoreTuning.CoinPoints && !_reduced)
                    _scorePulse.Impulse(CountPulse);
                _shownScore = score;
                ScoreText.text = UiKit.FormatInt(score);
            }

            int coins = _session.Coins;
            if (coins != _shownCoins)
            {
                if (_shownCoins >= 0 && coins > _shownCoins && !_reduced) _coinPulse.Impulse(CountPulse);
                _shownCoins = coins;
                CoinText.text = UiKit.FormatInt(coins);
            }

            int mult = _session.NearMissMultiplier;
            if (mult != _shownMult)
            {
                if (mult > _shownMult && !_reduced) _badgeScale.Impulse(BadgePulse);
                _shownMult = mult;
                if (mult > 1) BadgeText.text = UiStrings.NearMiss(mult);
            }

            bool fever = _session.FeverActive;
            if (fever && !_prevFever && !_reduced) _barKick.Impulse(BarKick);   // Flow doldu: bar bir kez parlar
            _prevFever = fever;

            // Fever Boost: seviye atlayinca (ya da seviye 3'te sure yenilenince) bar ve yazi kisa nabiz.
            int level = _session.FeverLevel;
            int bonuses = _session.FeverMaxLevelBonuses;
            bool boosted = fever && _prevFeverLevel > 0
                && (level > _prevFeverLevel || bonuses > _prevFeverBonuses);
            if (boosted && !_reduced) _barKick.Impulse(BarKick * LevelKickScale);
            _prevFeverLevel = level;
            _prevFeverBonuses = bonuses;

            float pulseScore = Step(_scorePulse, 0f, dt);
            float pulseCoin = Step(_coinPulse, 0f, dt);
            float badge = Mathf.Max(0f, Step(_badgeScale, mult > 1 ? 1f : 0f, dt));
            // Fever'da ayni bar "sonraki seviyeye ilerleme"yi gosterir (ikinci bar yok); bitis uyarisi aura/seritte.
            float barTarget = fever ? _session.FeverRefill01 : _session.Fill01;
            float bar = Mathf.Clamp01(Step(_bar, barTarget, dt));
            float kick = Step(_barKick, 0f, dt);
            float blend = Mathf.Clamp01(Step(_feverBlend, fever ? 1f : 0f, dt));

            ScoreRect.localScale = Vector3.one * (1f + pulseScore);
            CoinRect.localScale = Vector3.one * (1f + pulseCoin);
            BadgeRect.localScale = Vector3.one * (badge * BadgeBoost);
            BadgeText.enabled = badge > 0.01f;
            BarFill.anchorMax = new Vector2(bar, 1f);
            BarFillImage.color = Color.Lerp(Palette.Accent, Palette.FeverHorizon, blend);   // Fever: sicak krem
            BarRect.localScale = new Vector3(1f + kick * 0.5f, 1f + kick, 1f);
            string label = fever ? UiStrings.Fever : UiStrings.Flow;
            if (!ReferenceEquals(FlowLabel.text, label)) FlowLabel.text = label; // onbellekli dizi: karede ayirma yok
            TickMultiplier(fever, level, kick);

            TickIcons(dt);
        }

        // Fever carpani: "FEVER" yazisinin sagina bir kez yerlesir (yazi genisligi), seviye degisince metin, nabiz bar
        // durtusuyle ayni yaydan (seviye atlayinca belirgin, sonra 1'e doner). Fever yokken gizli.
        private void TickMultiplier(bool fever, int level, float kick)
        {
            if (MultText == null) return;
            MultText.enabled = fever;
            if (!fever) return;
            if (!_multPlaced)
            {
                Vector2 p = MultRect.anchoredPosition;
                MultRect.anchoredPosition = new Vector2(FlowLabelX + FlowLabel.preferredWidth + MultGap, p.y);
                _multPlaced = true;
            }
            string mult = UiStrings.FeverMultiplierLabel(level);
            if (!ReferenceEquals(MultText.text, mult)) MultText.text = mult;
            MultRect.localScale = Vector3.one * Mathf.Max(0.5f, 1f + kick * 0.8f);
        }

        private void TickIcons(float dt)
        {
            double now = Clock();
            foreach (var icon in Icons)
            {
                if (icon == null || !icon.Root.gameObject.activeSelf) continue;
                float s = Mathf.Max(0f, Step(icon.Scale, icon.Active ? 1f : 0f, dt));
                float fx = Step(icon.FlyX, 0f, dt);
                float fy = Step(icon.FlyY, 0f, dt);
                float sy = Step(icon.SlotY, icon.SlotTarget, dt);
                icon.Root.localScale = Vector3.one * s;
                icon.Root.anchoredPosition = new Vector2(IconSlotX + fx, IconSlotY0 + sy + fy);
                if (icon.Active)
                    icon.Ring.fillAmount = Mathf.Clamp01((float)((icon.End - now) / icon.Duration));
                if (!icon.Active && s <= 0.01f) icon.Root.gameObject.SetActive(false);
            }
        }
    }
}
