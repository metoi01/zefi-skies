using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Piksel stili ses kaydiricisi (0..1, %10 adim). Bir UiButton'un USTUNDE calisir: satir yuzu, odak halkasi, Tab ile
    /// gezinme ve UiRoot'un ok tusu kurali (secili nesne UiButton ise ok tuslarina dokunmaz) hazir gelir; sol/sag ok
    /// degeri bir adim oynatir (IMoveHandler, yukari/asagi Selectable gezinmesinde kalir).
    ///
    /// Hissiyat (feel): tutamac kutle 1 birimlik cisim, Snappy yayi (k 456, c 35: 3,4 Hz, zeta 0,82, ~%1 asim).
    /// Isaretci hedefi (%10'luk durak) belirler, tutamac yayla oraya kayar (elle sure yok); iki ucu duvar tutar.
    /// Basista tutamac Snappy yayla biraz buyur (UiSpringPose), birakinca geri doner. Dolgu genisligi tutamac
    /// konumundan TURER (zamanlayici yok). ReducedMotion: tutamac hedefe tek adimda gider, buyume yok.
    /// </summary>
    public sealed class VolumeSlider : MonoBehaviour, IMoveHandler, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        /// <summary>Klavye ve isaretci adimi (%10).</summary>
        public const float Step = 0.1f;
        public const float GripScale = 1.15f;

        private const float ThumbWidth = 36f;
        private const float ThumbHeight = 66f;
        private const float TrackHeight = 24f;
        private const float TrackWidth = 220f;

        /// <summary>Kullanici degeri degistirdi (kod ile SetValue notify:false degilse de).</summary>
        public event Action<float> ValueChanged;

        /// <summary>Satir yuzu (etiket, odak halkasi, gezinme).</summary>
        public UiButton Host { get; internal set; }
        public RectTransform Track { get; internal set; }
        public RectTransform Thumb { get; internal set; }
        public RectTransform Fill { get; internal set; }
        /// <summary>Tutamacin basista buyume yayi.</summary>
        public UiSpringPose ThumbPose { get; internal set; }
        public Text ValueText { get; internal set; }

        private readonly Spring _pos = SpringPresets.Create(SpringPreset.Snappy, 0f);
        private float _value;
        private bool _dragging;
        private bool _reduced;
        // Bilesen hep etkin kalir (devre disi bilesene EventSystem olay gondermez); yay yerlesince Update bosa doner.
        private bool _moving;

        /// <summary>Anlik deger (0..1, %10 duraklara oturmus).</summary>
        public float Value { get { return _value; } }

        /// <summary>Tutamacin yay konumu (0..1; duvar oncesi ham deger).</summary>
        public float ThumbPosition01 { get { return _pos.Value; } }

        public bool IsDragging { get { return _dragging; } }

        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                if (value) { _pos.Snap(_value); Apply(); }
            }
        }

        public bool Settled
        {
            get { return Mathf.Abs(_pos.Value - _value) < 0.0005f && Mathf.Abs(_pos.Velocity) < 0.01f; }
        }

        /// <summary>Degeri %10 duragina oturtur; notify: ValueChanged yayinla; instant: tutamac yaysiz yerine gelir.</summary>
        public void SetValue(float value, bool notify = true, bool instant = false)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            float v = Quantize(value);
            bool changed = Mathf.Abs(v - _value) > 1e-4f;
            _value = v;
            if (instant || _reduced) { _pos.Snap(v); Apply(); }
            else _moving = true;
            RefreshText();
            if (changed && notify && ValueChanged != null) ValueChanged(_value);
        }

        public static float Quantize(float value)
        {
            return Mathf.Clamp01(Mathf.Round(Mathf.Clamp01(value) / Step) * Step);
        }

        // --- Girdi -------------------------------------------------------------------

        public void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left) { SetValue(_value - Step); eventData.Use(); }
            else if (eventData.moveDir == MoveDirection.Right) { SetValue(_value + Step); eventData.Use(); }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (Host != null && !Host.IsInteractable()) return;
            if (!TryNormalized(eventData, out float n, out bool inside) || !inside) return;
            _dragging = true;
            if (ThumbPose != null) ThumbPose.SetScaleTarget(GripScale);
            SetValue(n);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            if (TryNormalized(eventData, out float n, out _)) SetValue(n);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_dragging) return;
            _dragging = false;
            if (ThumbPose != null) ThumbPose.SetScaleTarget(1f);
        }

        // Isaretci x'ini iz uzerinde 0..1'e cevirir; inside: iz (iki yanda bir tutamac payi) uzerinde mi.
        private bool TryNormalized(PointerEventData e, out float n, out bool inside)
        {
            n = 0f;
            inside = false;
            if (Track == null) return false;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Track, e.position, e.pressEventCamera, out local))
                return false;
            Rect r = Track.rect;
            float travel = Mathf.Max(1f, r.width - ThumbWidth);
            n = Mathf.Clamp01((local.x - r.xMin - ThumbWidth * 0.5f) / travel);
            inside = local.x >= r.xMin - ThumbWidth && local.x <= r.xMax + ThumbWidth
                  && local.y >= r.yMin - ThumbHeight && local.y <= r.yMax + ThumbHeight;
            return true;
        }

        // --- Hareket -----------------------------------------------------------------

        private void Update()
        {
            if (_moving) Tick(Time.unscaledDeltaTime);
        }

        /// <summary>Tutamac yayini dt kadar ilerletir (arac/test de cagirabilir).</summary>
        public void Tick(float dt)
        {
            if (_reduced) _pos.Snap(_value);
            else _pos.Step(_value, dt);
            if (Settled)
            {
                _pos.Snap(_value);
                _moving = false;
            }
            Apply();
        }

        private void RefreshText()
        {
            if (ValueText != null) ValueText.text = UiStrings.VolumePercent(_value);
        }

        // Her sey durumdan turer: tutamac x'i yay konumundan (duvarlar 0..1), dolgu tutamacin merkezine kadar.
        private void Apply()
        {
            if (Track == null || Thumb == null || Fill == null) return;
            float w = Track.rect.width;
            float travel = Mathf.Max(0f, w - ThumbWidth);
            float x = ThumbWidth * 0.5f + Mathf.Clamp01(_pos.Value) * travel;
            Thumb.anchoredPosition = new Vector2(x, 0f);
            Fill.sizeDelta = new Vector2(x, TrackHeight);
        }

        // --- Kurulum -----------------------------------------------------------------

        /// <summary>Etiket solda, iz ortada, yuzde sagda; yuz UiButton'dur.</summary>
        public static VolumeSlider Create(Transform parent, string name, string label, Vector2 size)
        {
            const float unit = 6f;
            UiButton host = UiButton.Create(parent, name, label, size, Palette.HudText, Palette.Ink, UiTypography.ButtonSmall, unit, 9);
            // Kaydirici tum satiri kucultmesin: dugmenin basis olcegi yayi kaldirilir (DoStateTransition Pose yoksa cikar).
            UiSpringPose rowPose = host.Pose;
            host.Pose = null;
            DestroyNow(rowPose);

            host.Label.alignment = TextAnchor.MiddleLeft;
            host.Label.rectTransform.offsetMin = new Vector2(30f, unit);
            host.Label.rectTransform.offsetMax = new Vector2(-30f, 0f);

            var slider = host.gameObject.AddComponent<VolumeSlider>();
            slider.Host = host;

            // Iz: etiketten sonra, yuzdeye kadar
            RectTransform track = UiKit.NewRect("Track", host.transform);
            UiKit.Place(track, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(240f, 0f), new Vector2(TrackWidth, TrackHeight));
            Image trackBg = UiKit.NewImage(track, "TrackBg", UiKit.PanelSprite(Palette.CloudShade, false, 1), Color.white, unit / 2f);
            UiKit.Stretch(trackBg.rectTransform);
            slider.Track = track;

            Image fill = UiKit.NewImage(track, "Fill", UiKit.PanelSprite(Palette.Accent, false, 1), Color.white, unit / 2f);
            UiKit.Place(fill.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(ThumbWidth * 0.5f, TrackHeight));
            slider.Fill = fill.rectTransform;

            RectTransform thumb = UiKit.NewRect("Thumb", track);
            UiKit.Place(thumb, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(ThumbWidth * 0.5f, 0f), new Vector2(ThumbWidth, ThumbHeight));
            slider.Thumb = thumb;
            // Gorunum ayri cocukta: konum (yay) kokte, buyume (UiSpringPose) cocukta; ikisi birbirini ezmesin.
            Image grip = UiKit.NewImage(thumb, "Grip", UiKit.PanelSprite(Palette.HudText, true, 2), Color.white, unit);
            UiKit.Stretch(grip.rectTransform);
            slider.ThumbPose = grip.gameObject.AddComponent<UiSpringPose>();
            slider.ThumbPose.FadeWithProgress = false;
            slider.ThumbPose.CaptureBase();

            Text value = UiKit.NewText(host.transform, "Value", UiStrings.VolumePercent(0f), UiTypography.Label, TextAnchor.MiddleRight, Palette.Ink);
            UiKit.Place(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-30f, unit * 0.5f), new Vector2(150f, size.y));
            slider.ValueText = value;

            slider.SetValue(0f, notify: false, instant: true);
            return slider;
        }

        private static void DestroyNow(UnityEngine.Object o)
        {
            if (o != null) UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
