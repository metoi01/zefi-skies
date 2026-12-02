using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Ana menu: kivrik baslik "Zefi Skies" (CurvedText; harfler sirayla yayli sekerek belirir), Play (Accent),
    /// ses ac/kapa, "Best: N" ve (yalniz masaustunde) Exit. Ogeler asagidan sirayla belirir: her oge LightBouncy;
    /// sira = bir oncekinin %50 yoluna varinca (zamanlayici yok). ReducedMotion: hepsi aninda gorunur.
    /// Metinler UiStrings'ten.
    /// Klavye: Tab / oklar / Enter / Space (UiRoot yonetir); odak halkasi UiButton'da.
    /// </summary>
    public sealed class MenuView : MonoBehaviour
    {
        /// <summary>Asagi dogru baslangic kaymasi (kanvas birimi).</summary>
        private const float RiseFrom = -170f;

        public event Action PlayRequested;
        public event Action SoundToggleRequested;
        public event Action ExitRequested;

        internal CanvasGroup Group;
        internal UiSpringPose[] Items;     // belirme sirasi
        internal Text BestText;
        public CurvedText Title { get; internal set; }
        internal UiButton PlayButton;
        public UiButton SoundButton { get; internal set; }
        public UiButton ExitButton { get; internal set; }

        public bool IsShown { get; private set; }
        public int ItemCount { get { return Items.Length; } }
        /// <summary>Belirme zincirinde simdiye dek baslatilan oge sayisi.</summary>
        public int StartedItemCount { get { return _next; } }
        public float ItemProgress(int index) { return Items[index].Progress; }
        public bool ExitVisible { get { return ExitButton != null && ExitButton.gameObject.activeSelf; } }
        public UiButton Play { get { return PlayButton; } }
        public string BestString { get { return BestText != null ? BestText.text : null; } }

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in GetComponentsInChildren<UiSpringPose>(true)) p.ReducedMotion = value;
            }
        }

        private int _next;
        private bool _chaining;

        /// <summary>Cikis dugmesi bu platformda anlamli mi (WebGL ve mobilde degil).</summary>
        public static bool ExitSupported(RuntimePlatform platform)
        {
            return platform != RuntimePlatform.WebGLPlayer
                && platform != RuntimePlatform.Android
                && platform != RuntimePlatform.IPhonePlayer;
        }

        public void SetBest(int best)
        {
            if (BestText != null) BestText.text = UiStrings.Best(best);
        }

        public void SetSoundOn(bool on)
        {
            if (SoundButton != null) SoundButton.Label.text = UiStrings.SoundLabel(on);
        }

        public void SetExitVisible(bool visible)
        {
            if (ExitButton != null) ExitButton.gameObject.SetActive(visible);
        }

        public void Show()
        {
            if (IsShown) return;
            IsShown = true;
            Group.interactable = true;
            Group.blocksRaycasts = true;
            foreach (var p in Items) p.PlaceHidden();
            Title.PlaceHidden();
            _next = 0;
            _chaining = true;
            AdvanceChain();
        }

        public void Hide()
        {
            if (!IsShown) return;
            IsShown = false;
            _chaining = false;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            foreach (var p in Items) p.MoveTo(p.HiddenScale, p.HiddenOffset);   // Play'e basinca ogeler asagi iner
            Title.Hide();
        }

        private void Update()
        {
            Tick();
        }

        /// <summary>Belirme zincirini ilerletir: sira, bir oncekinin %50 yoluna varinca.</summary>
        public void Tick()
        {
            if (_chaining) AdvanceChain();
            Title.Tick();
        }


        private void AdvanceChain()
        {
            while (_next < Items.Length && (_next == 0 || Items[_next - 1].Progress >= 0.5f))
            {
                Items[_next].MoveTo(1f, 0f);
                if (_next == 0) Title.Reveal();   // baslik kabi belirirken harfler kendi zincirini baslatir
                _next++;
            }
            if (_next >= Items.Length) _chaining = false;
        }

        // --- Kurulum -----------------------------------------------------------

        public static MenuView Build(Transform frame)
        {
            RectTransform root = UiKit.NewRect("Menu", frame);
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<MenuView>();
            view.Group = root.gameObject.AddComponent<CanvasGroup>();

            var items = new System.Collections.Generic.List<UiSpringPose>();

            CurvedText title = CurvedText.Build(root, "Title", UiStrings.Title, UiTypography.MenuTitle, UiTypography.TitleBendDegrees, Palette.HudText, UiTypography.TitleLetterTilt);
            UiKit.Place((RectTransform)title.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -430f), new Vector2(1040, 260));
            view.Title = title;
            // Kabuk kucuk bir olcekle belirir (zincir zamanlamasi); harfler kendi yaylariyla sirayla seker.
            UiSpringPose titlePose = title.gameObject.AddComponent<UiSpringPose>();
            titlePose.HiddenScale = 0.94f;
            titlePose.FadeWithProgress = true;
            titlePose.CaptureBase();
            items.Add(titlePose);

            UiButton play = UiButton.Create(root, "PlayButton", UiStrings.Play, new Vector2(720, 180),
                                            Palette.Accent, Palette.Ink, UiTypography.ButtonBig, 6f, 12);
            UiKit.Place((RectTransform)play.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, 560f), new Vector2(720, 180));
            view.PlayButton = play;
            items.Add(Pose(play.gameObject));

            UiButton sound = UiButton.Create(root, "SoundButton", UiStrings.SoundOn, new Vector2(520, 130),
                                             Palette.HudText, Palette.Ink, UiTypography.ButtonSmall, 6f, 9);
            UiKit.Place((RectTransform)sound.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, 380f), new Vector2(520, 130));
            view.SoundButton = sound;
            items.Add(Pose(sound.gameObject));

            Text best = UiKit.NewText(root, "Best", UiStrings.Best(0), UiTypography.Caption, TextAnchor.MiddleCenter, Palette.HudText);
            UiKit.Place(best.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, 250f), new Vector2(720, 90));
            view.BestText = best;
            items.Add(Pose(best.gameObject));

            UiButton exit = UiButton.Create(root, "ExitButton", UiStrings.Exit, new Vector2(360, 132),
                                            Palette.HudText, Palette.Ink, UiTypography.ButtonSmall, 6f, 9);
            UiKit.Place((RectTransform)exit.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, 110f), new Vector2(360, 132));
            view.ExitButton = exit;
            exit.gameObject.SetActive(ExitSupported(Application.platform));
            items.Add(Pose(exit.gameObject));

            view.Items = items.ToArray();
            foreach (var p in view.Items) p.PlaceHidden();

            play.Clicked += view.RaisePlay;
            sound.Clicked += view.RaiseSound;
            exit.Clicked += view.RaiseExit;

            view.Group.interactable = false;
            view.Group.blocksRaycasts = false;
            view.SetSoundOn(true);
            return view;
        }

        private static UiSpringPose Pose(GameObject go)
        {
            // Dugmelerde UiButton zaten bir pose koymustur: onu kullan (basis olcegi ile ortak).
            var pose = go.GetComponent<UiSpringPose>();
            if (pose == null) pose = go.AddComponent<UiSpringPose>();
            pose.HiddenOffset = RiseFrom;
            pose.FadeWithProgress = true;
            pose.CaptureBase();
            return pose;
        }

        private void RaisePlay() { PlayRequested?.Invoke(); }
        private void RaiseSound() { SoundToggleRequested?.Invoke(); }
        private void RaiseExit() { ExitRequested?.Invoke(); }
    }
}
