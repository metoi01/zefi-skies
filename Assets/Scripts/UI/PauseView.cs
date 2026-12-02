using System;
using Bendrunner.Audio;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Duraklat ekrani: Resume, Music ve SFX kaydiricilari, Sound, Menu (metinler UiStrings'ten). Arka plan %40 murekkep
    /// orgusu; kart Snappy yayla OLCEKLE belirir, kapanirken tersine. ReducedMotion: kart yerinde belirir/kaybolur,
    /// kaydirici tutamaci yaysiz yerine gelir. Kaydirici degerleri AudioLevels'a yazilir (kalici); Show() onlari okur.
    /// </summary>
    public sealed class PauseView : MonoBehaviour
    {
        private const float CardHiddenScale = 0.8f;
        private const float SliderHeight = 130f;   // dokunma hedefi >= 44 pt (122 birim)

        public event Action ResumeRequested;
        public event Action SoundToggleRequested;
        public event Action MenuRequested;

        internal CanvasGroup Group;
        internal UiSpringPose Card;
        internal CanvasGroup DimGroup;
        public UiButton ResumeButton { get; internal set; }
        public UiButton SoundButton { get; internal set; }
        public UiButton MenuButton { get; internal set; }
        public VolumeSlider MusicSlider { get; internal set; }
        public VolumeSlider SfxSlider { get; internal set; }

        public bool IsShown { get; private set; }

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in GetComponentsInChildren<UiSpringPose>(true)) p.ReducedMotion = value;
                if (MusicSlider != null) MusicSlider.ReducedMotion = value;
                if (SfxSlider != null) SfxSlider.ReducedMotion = value;
            }
        }

        public void SetSoundOn(bool on)
        {
            if (SoundButton != null) SoundButton.Label.text = UiStrings.SoundLabel(on);
        }

        public void Show()
        {
            if (IsShown) return;
            IsShown = true;
            SyncSliders();
            Group.interactable = true;
            Group.blocksRaycasts = true;
            Card.PlaceHidden();
            Card.MoveTo(1f, 0f);        // kart Snappy ile olcekle belirir
        }

        public void Hide()
        {
            if (!IsShown) return;
            IsShown = false;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            Card.MoveTo(CardHiddenScale, 0f);    // tersine
        }

        // Kayitli seviyeleri kaydiricilara yansitir (sahne yeniden yuklenmis olabilir); tutamac yaysiz yerine gelir.
        private void SyncSliders()
        {
            if (MusicSlider != null) MusicSlider.SetValue(AudioLevels.Music, notify: false, instant: true);
            if (SfxSlider != null) SfxSlider.SetValue(AudioLevels.Sfx, notify: false, instant: true);
        }

        private void Update()
        {
            Tick();
        }

        public void Tick()
        {
            if (Card != null && DimGroup != null) DimGroup.alpha = Mathf.Clamp01(Card.Progress);
        }

        public static PauseView Build(Transform frame)
        {
            RectTransform root = UiKit.NewRect("Pause", frame);
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<PauseView>();
            view.Group = root.gameObject.AddComponent<CanvasGroup>();

            // Orku: cerceveyi tasar (masaustunde yan bosluklar da kararir)
            Image dim = UiKit.NewBlock(root, "Dim", new Color(Palette.Ink.r / 255f, Palette.Ink.g / 255f, Palette.Ink.b / 255f, 0.4f));
            UiKit.Stretch(dim.rectTransform, -6000f);
            dim.raycastTarget = true;     // duraklatilmisken oyuna dokunus gecmesin
            view.DimGroup = dim.gameObject.AddComponent<CanvasGroup>();

            Image card = UiKit.NewImage(root, "Card", UiKit.PanelSprite(Palette.HudText, true, 6), Color.white, 8f);
            UiKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 1080));
            view.Card = card.gameObject.AddComponent<UiSpringPose>();
            view.Card.HiddenScale = CardHiddenScale;
            view.Card.CaptureBase();

            Text title = UiKit.NewText(card.transform, "Title", UiStrings.Paused, UiTypography.Heading, TextAnchor.MiddleCenter, Palette.Ink);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 435f), new Vector2(740, 110));

            view.ResumeButton = Button(card.transform, "ResumeButton", UiStrings.Resume, 275f, 160f, Palette.Accent, UiTypography.ButtonBig, 11);
            view.MusicSlider = Slider(card.transform, "MusicSlider", UiStrings.Music, 90f);
            view.SfxSlider = Slider(card.transform, "SfxSlider", UiStrings.Sfx, -50f);
            view.SoundButton = Button(card.transform, "SoundButton", UiStrings.SoundOn, -215f, 130f, Palette.HudText, UiTypography.ButtonSmall, 9);
            view.MenuButton = Button(card.transform, "MenuButton", UiStrings.Menu, -375f, 130f, Palette.HudText, UiTypography.ButtonSmall, 9);

            // Yukari/asagi gezinme acik: kaydiricilarda sol/sag deger degistirir, gezinmeye katilmaz.
            SetNavigation(view.MusicSlider, view.ResumeButton, view.SfxSlider.Host);
            SetNavigation(view.SfxSlider, view.MusicSlider.Host, view.SoundButton);

            view.MusicSlider.ValueChanged += AudioLevels.SetMusic;
            view.SfxSlider.ValueChanged += AudioLevels.SetSfx;
            view.SyncSliders();

            view.ResumeButton.Clicked += view.RaiseResume;
            view.SoundButton.Clicked += view.RaiseSound;
            view.MenuButton.Clicked += view.RaiseMenu;

            view.Group.interactable = false;
            view.Group.blocksRaycasts = false;
            view.Card.PlaceHidden();
            view.Tick();
            return view;
        }

        private static UiButton Button(Transform parent, string name, string label, float y, float h, Color32 fill, int font, int radius)
        {
            UiButton b = UiButton.Create(parent, name, label, new Vector2(640, h), fill, Palette.Ink, font, 6f, radius);
            UiKit.Place((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(640, h));
            b.Pose.CaptureBase();
            return b;
        }

        private static VolumeSlider Slider(Transform parent, string name, string label, float y)
        {
            VolumeSlider s = VolumeSlider.Create(parent, name, label, new Vector2(640, SliderHeight));
            UiKit.Place((RectTransform)s.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(640, SliderHeight));
            return s;
        }

        private static void SetNavigation(VolumeSlider slider, Selectable up, Selectable down)
        {
            slider.Host.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down };
        }

        private void OnDestroy()
        {
            if (MusicSlider != null) MusicSlider.ValueChanged -= AudioLevels.SetMusic;
            if (SfxSlider != null) SfxSlider.ValueChanged -= AudioLevels.SetSfx;
        }

        private void RaiseResume() { ResumeRequested?.Invoke(); }
        private void RaiseSound() { SoundToggleRequested?.Invoke(); }
        private void RaiseMenu() { MenuRequested?.Invoke(); }
    }
}
