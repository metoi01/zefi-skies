using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Ana menu: kivrik baslik "Zefi Skies" (CurvedText; harfler sirayla yayli sekerek belirir), Play (Accent), Shop
    /// (guclendirici magazasi, ShopView), ses ac/kapa, "Best: N", (yalniz masaustunde) Exit ve sag ustte coin bakiyesi
    /// (HUD coin sayaci ile ayni yer ve dil). Bakiye degisince sayi CountRoll ile yuvarlanir ("crisp" yay, asim yok)
    /// ve kucuk bir olcek durtusu alir ("light, playful" yay). Magaza acilinca bu bakiye ayni yayla yukari cekilip solar
    /// (magazanin kendi bakiyesi ayni yerde; ayni sayi iki kez donmesin), kapaninca geri iner; ReducedMotion'da aninda. Ogeler asagidan sirayla belirir: her oge LightBouncy;
    /// sira = bir oncekinin %50 yoluna varinca (zamanlayici yok). ReducedMotion: hepsi aninda gorunur.
    /// Metinler UiStrings'ten.
    /// Klavye: Tab / oklar / Enter / Space (UiRoot yonetir); odak halkasi UiButton'da.
    /// </summary>
    public sealed class MenuView : MonoBehaviour
    {
        /// <summary>Asagi dogru baslangic kaymasi (kanvas birimi).</summary>
        private const float RiseFrom = -170f;
        /// <summary>Play ve Shop merkezleri (alt kenardan, kanvas birimi): Shop araya girdigi icin Play yukari alindi.</summary>
        private const float PlayY = 730f;
        private const float ShopY = 540f;
        /// <summary>Kenar boslugu (HudBuilder ile ayni).</summary>
        private const float M = 48f;

        public event Action PlayRequested;
        public event Action SoundToggleRequested;
        public event Action ExitRequested;
        public event Action ShopRequested;

        internal CanvasGroup Group;
        internal UiSpringPose[] Items;     // belirme sirasi
        internal Text BestText;
        public CurvedText Title { get; internal set; }
        internal UiButton PlayButton;
        public UiButton SoundButton { get; internal set; }
        public UiButton ExitButton { get; internal set; }
        public UiButton ShopButton { get; internal set; }
        internal Text BalanceText;
        internal RectTransform BalanceRect;
        internal UiSpringPose BalancePose;
        /// <summary>Sag ustteki bakiyenin gorunurlugu: 0 = gizli (magaza acik), 1 = yerinde.</summary>
        public float BalanceProgress { get { return BalancePose != null ? BalancePose.Progress : 1f; } }
        /// <summary>Sag ustteki bakiyenin saydamligi (testler ve araclar icin).</summary>
        public float BalanceAlpha { get { return BalanceRect != null ? BalanceRect.GetComponent<CanvasGroup>().alpha : 1f; } }
        /// <summary>Sag ustteki bakiye yazisi (yuvarlanirken ara degerler).</summary>
        public string BalanceString { get { return BalanceText != null ? BalanceText.text : null; } }
        /// <summary>Gosterilmesi istenen bakiye (yuvarlanma hedefi; henuz verilmediyse -1).</summary>
        public int BalanceTarget { get { return _balanceTarget; } }

        public bool IsShown { get; private set; }
        /// <summary>Menu dugmeleri tiklanabilir mi (magaza acikken false).</summary>
        public bool Interactable { get { return Group != null && Group.interactable; } }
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
        private int _balanceTarget = -1;
        private readonly CountRoll _balance = new CountRoll();
        private bool _balanceHidden;
        private float _balanceScaleApplied = float.NaN;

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

        /// <summary>
        /// Bakiyeyi gosterir. Ilk deger ve ReducedMotion aninda; sonraki degisimler yayla yuvarlanir (yarida yeni hedef
        /// gelirse sayi bulundugu yerden ve hizindan devam eder).
        /// </summary>
        public void SetBalance(int balance)
        {
            if (balance == _balanceTarget) return;
            bool first = _balanceTarget < 0;
            _balanceTarget = balance;
            _balance.SetTarget(balance, first || _reduced);
            if (BalanceText != null) BalanceText.text = UiKit.FormatInt(_balance.Shown);
        }

        public void SetSoundOn(bool on)
        {
            if (SoundButton != null) SoundButton.Label.text = UiStrings.SoundLabel(on);
        }

        public void SetExitVisible(bool visible)
        {
            if (ExitButton != null) ExitButton.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Magaza acikken bakiyeyi gizler (yukari cekilip solar), kapaninca geri getirir. Belirme zinciri henuz bakiyeye
        /// varmadiysa sira gelince de gizli kalir. ReducedMotion'da aninda.
        /// </summary>
        public void SetBalanceHidden(bool hidden)
        {
            _balanceHidden = hidden;
            if (BalancePose == null || !IsShown) return;
            if (_next <= BalanceItemIndex) return;   // zincir sirasi gelince RevealItem karar verir
            RevealItem(BalancePose);
        }

        private int BalanceItemIndex { get { return Array.IndexOf(Items, BalancePose); } }

        private void RevealItem(UiSpringPose p)
        {
            if (p == BalancePose && _balanceHidden) p.MoveTo(p.HiddenScale, p.HiddenOffset);
            else p.MoveTo(1f, 0f);
        }

        public void Show()
        {
            if (IsShown) return;
            IsShown = true;
            _balanceHidden = false;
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
            Tick(Time.unscaledDeltaTime);
        }

        public void Tick(float dt)
        {
            if (_chaining) AdvanceChain();
            Title.Tick();
            if (_balance.Step(dt, _reduced) && BalanceText != null) BalanceText.text = UiKit.FormatInt(_balance.Shown);
            float scale = _balance.Scale;
            if (BalanceText != null && scale != _balanceScaleApplied)
            {
                _balanceScaleApplied = scale;
                BalanceText.rectTransform.localScale = Vector3.one * scale;
            }
        }


        private void AdvanceChain()
        {
            while (_next < Items.Length && (_next == 0 || Items[_next - 1].Progress >= 0.5f))
            {
                RevealItem(Items[_next]);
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
            UiKit.Place((RectTransform)play.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, PlayY), new Vector2(720, 180));
            view.PlayButton = play;
            items.Add(Pose(play.gameObject));

            // Magaza: Play'in hemen altinda (sekme sirasi Play -> Shop -> Sound -> Exit, gorunen sirayla ayni).
            UiButton shop = UiButton.Create(root, "ShopButton", UiStrings.Shop, new Vector2(520, 130),
                                            Palette.HudText, Palette.Ink, UiTypography.ButtonSmall, 6f, 9);
            UiKit.Place((RectTransform)shop.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0, ShopY), new Vector2(520, 130));
            view.ShopButton = shop;
            items.Add(Pose(shop.gameObject));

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

            // Coin bakiyesi (sag ust): HUD coin sayaciyla ayni yer, ikon ve rakam yazi tipi.
            RectTransform bal = UiKit.NewRect("Balance", root);
            UiKit.Place(bal, new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-M, -(M + 55f)), new Vector2(200, 100));
            var layout = bal.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.spacing = 16f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = bal.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Image coinIcon = UiKit.NewImage(bal, "Icon", PixelIcons.Coin(), Color.white);
            var iconLe = coinIcon.gameObject.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 84f;
            iconLe.preferredHeight = 84f;
            Text balText = UiKit.NewText(bal, "Count", "0", UiTypography.Coin, TextAnchor.MiddleRight, Palette.HudText, digits: true);
            var balLe = balText.gameObject.AddComponent<LayoutElement>();
            balLe.minHeight = 84f;
            view.BalanceText = balText;
            view.BalanceRect = bal;
            // Belirme: basligin hemen ardindan, ustten iner (dugmeler alttan yukselir).
            UiSpringPose balPose = bal.gameObject.AddComponent<UiSpringPose>();
            balPose.HiddenOffset = -RiseFrom;
            balPose.FadeWithProgress = true;
            balPose.CaptureBase();
            view.BalancePose = balPose;
            items.Insert(1, balPose);

            view.Items = items.ToArray();
            foreach (var p in view.Items) p.PlaceHidden();

            play.Clicked += view.RaisePlay;
            sound.Clicked += view.RaiseSound;
            exit.Clicked += view.RaiseExit;
            shop.Clicked += view.RaiseShop;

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
        private void RaiseShop() { ShopRequested?.Invoke(); }

        /// <summary>Menu dugmeleri tiklanabilir mi (magaza acikken kapali: sekme ve dokunma magazada kalir).</summary>
        public void SetInteractable(bool on)
        {
            if (!IsShown) return;
            Group.interactable = on;
            Group.blocksRaycasts = on;
        }
    }
}
