using System;
using System.Collections.Generic;
using Bendrunner.Core.Score;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Arayuz kokunu kurar: ayri Canvas (ScreenSpaceOverlay, yuksek sortingOrder; piksel
    /// RawImage'in USTUNDE, native cozunurlukte), 9:16 SafeFrame, RunSession, HUD, ana menu,
    /// oyun sonu, duraklat ve (yoksa) EventSystem. Build() tekrar cagrilinca coklamaz.
    ///
    /// GameLogic olaylarina OnEnable'da abone olur, OnDisable'da (yok edilirken de) cikar.
    /// Sahne baglamasinin (GameWiring) kullandigi genel API: Session, Hud/Menu/GameOver/Pause, PlayRequested,
    /// MenuRequested, RestartRequested, ExitRequested, PausedChanged, SoundEnabledChanged (static),
    /// SpeedProvider, IsPlaying, ReportNearMiss, ReducedMotion, SetPaused, SetSoundEnabled.
    /// Magaza: menudeki Shop -> OpenShop, ShopView'in Back'i ya da Esc -> CloseShop.
    /// </summary>
    public sealed class UiRoot : MonoBehaviour
    {
        public const int SortingOrder = 100;
        public const string LevelScene = "Level";
        public const string MenuScene = "Menu";

        public static UiRoot Instance { get; private set; }

        /// <summary>Ses tercihi degisti (true = acik). GameWiring baglar; baslangic degeri icin SoundEnabled.</summary>
        public static event Action<bool> SoundEnabledChanged;

        /// <summary>Oyna: abone yoksa SceneManager.LoadScene("Level").</summary>
        public event Action PlayRequested;
        /// <summary>Duraklat > Menu: abone yoksa SceneManager.LoadScene("Menu").</summary>
        public event Action MenuRequested;
        /// <summary>Oyun sonu > Tekrar. GameWiring bunu GameLogic.RestartRun'a baglar (burada cagrilmaz).</summary>
        public event Action RestartRequested;
        /// <summary>Cikis (yalniz masaustu): abone yoksa Application.Quit.</summary>
        public event Action ExitRequested;
        public event Action<bool> PausedChanged;

        public Canvas Canvas { get; private set; }
        public CanvasScaler Scaler { get; private set; }
        public SafeFrame Frame { get; private set; }
        public RunSession Session { get; private set; }
        public HudView Hud { get; private set; }
        public MenuView Menu { get; private set; }
        public GameOverView GameOver { get; private set; }
        public PauseView Pause { get; private set; }
        /// <summary>Guclendirici magazasi (yalniz ana menuden acilir).</summary>
        public ShopView Shop { get; private set; }
        public bool IsPaused { get; private set; }

        public Func<float> SpeedProvider
        {
            get { return Session.SpeedProvider; }
            set { Session.SpeedProvider = value; }
        }

        public Func<bool> IsPlaying
        {
            get { return Session.IsPlaying; }
            set { Session.IsPlaying = value; }
        }

        public bool SoundEnabled { get { return Session.SoundOn; } }

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                if (Hud != null) Hud.ReducedMotion = value;
                if (Menu != null) Menu.ReducedMotion = value;
                if (GameOver != null) GameOver.ReducedMotion = value;
                if (Pause != null) Pause.ReducedMotion = value;
                if (Shop != null) Shop.ReducedMotion = value;
            }
        }

        private GameObject _ownedEventSystem;
        private float _savedTimeScale = 1f;

        /// <summary>Arayuzu kurar (varsa mevcut olani dondurur). Menu sahnesindeysek menuyu gosterir.</summary>
        public static UiRoot Build()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("UiRoot");
            go.layer = 5;
            var root = go.AddComponent<UiRoot>();
            root.Construct();
            if (SceneManager.GetActiveScene().name == MenuScene) root.Menu.Show();
            return root;
        }

        private void Construct()
        {
            Instance = this;

            Canvas = gameObject.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = SortingOrder;
            Scaler = gameObject.AddComponent<CanvasScaler>();
            Scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;   // SafeFrame olcegi surer
            Scaler.referenceResolution = new Vector2(SafeFrame.ReferenceWidth, 1920f);
            gameObject.AddComponent<GraphicRaycaster>();

            RectTransform frame = UiKit.NewRect("Frame", transform);
            UiKit.Stretch(frame);
            Frame = frame.gameObject.AddComponent<SafeFrame>();
            Frame.Scaler = Scaler;
            Frame.Refit();

            Session = gameObject.AddComponent<RunSession>();

            Menu = MenuView.Build(frame);
            Shop = ShopView.Build(frame);
            Hud = HudBuilder.Build(frame);
            GameOver = GameOverView.Build(frame);
            Pause = PauseView.Build(frame);

            Hud.Bind(Session);
            Hud.PauseRequested += HandlePauseRequested;
            Menu.PlayRequested += HandlePlay;
            Menu.SoundToggleRequested += ToggleSound;
            Menu.ExitRequested += HandleExit;
            Menu.ShopRequested += OpenShop;
            Shop.CloseRequested += CloseShop;
            GameOver.RestartRequested += HandleRestart;
            Pause.ResumeRequested += HandleResume;
            Pause.SoundToggleRequested += ToggleSound;
            Pause.MenuRequested += HandleMenu;
            Session.RunFinished += HandleRunFinished;

            Menu.SetBest(Session.BestScore);
            Menu.SetBalance(Session.Inventory.Balance);
            Menu.SetSoundOn(Session.SoundOn);
            Pause.SetSoundOn(Session.SoundOn);

            EnsureEventSystem();
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
            _ownedEventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        // --- Abonelikler -------------------------------------------------------

        private void OnEnable()
        {
            GameLogic.OnGameStarted += HandleGameStarted;
            GameLogic.Playing += HandlePlaying;
            GameLogic.OnGameRestartHold += HandleRestartHold;
            GameLogic.OnGameReset += HandleGameReset;
        }

        private void OnDisable()
        {
            GameLogic.OnGameStarted -= HandleGameStarted;
            GameLogic.Playing -= HandlePlaying;
            GameLogic.OnGameRestartHold -= HandleRestartHold;
            GameLogic.OnGameReset -= HandleGameReset;
            RestoreTime();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_ownedEventSystem != null)
            {
                // Destroy kare sonunda isler: ayni karede yeni Build eskiyi 'var' sanip EventSystem'siz kalmasin.
                _ownedEventSystem.SetActive(false);
                Destroy(_ownedEventSystem);
            }
        }

        // --- GameLogic olaylari ------------------------------------------------

        private void HandleGameStarted()
        {
            RestoreTime();
            Shop.Hide();
            Menu.Hide();
            GameOver.Hide();
            Pause.Hide();
            Hud.Show();
        }

        // OnGameStarted'dan sonra gelir; yeniden baslatmada yalniz Playing de gelebilir.
        private void HandlePlaying()
        {
            Shop.Hide();
            if (IsPaused || Hud.IsShown) return;
            Menu.Hide();
            GameOver.Hide();
            Hud.Show();
        }

        private void HandleRestartHold()
        {
            Session.EndRun();      // sonuc once islensin (ayni olaya abone RunSession'dan bagimsiz)
            RestoreTime();
            Hud.Hide();
            Pause.Hide();
            bool record = Session.HasResult && (Session.LastResult.NewBestScore || Session.LastResult.NewBestDistance);
            GameOver.Show((int)Math.Min(Math.Floor(Session.Score), int.MaxValue),
                          (int)Math.Min(Math.Floor(Session.Distance), int.MaxValue),
                          Session.Coins, record);
            GameOver.SetTitle(UiStrings.RunOverTitle(Session.LastEndCause)); // Grumbo yakaladiysa "Grumbo caught you!"
        }

        private void HandleGameReset()
        {
            RestoreTime();
            Shop.Hide();
            Hud.Hide();
            GameOver.Hide();
            Pause.Hide();
        }

        private void HandleRunFinished(RunResult result)
        {
            Menu.SetBest(result.BestScore);
        }

        // --- Dugmeler ----------------------------------------------------------

        private void HandlePlay()
        {
            if (PlayRequested != null) PlayRequested();
            else SceneManager.LoadScene(LevelScene);
        }

        private void HandleRestart()
        {
            RestartRequested?.Invoke();
        }

        /// <summary>Magazayi acar: menu dugmeleri pasiflesir (sekme ve dokunma magazada kalir).</summary>
        public void OpenShop()
        {
            if (!Menu.IsShown || Shop.IsShown) return;
            bool keyboard = Menu.ShopButton.FocusRingVisible;
            Menu.SetInteractable(false);
            Menu.SetBalanceHidden(true);   // magazanin kendi bakiyesi ayni yerde: menudeki solar, sayi iki kez donmez
            Shop.Show(Session.Inventory);
            EventSystem es = EventSystem.current;
            if (es == null) return;
            // Klavyeyle acildiysa odak ilk karta gecer (halka gorunur); dokunmayla acildiysa odak birakilir.
            if (keyboard) es.SetSelectedGameObject(Shop.CardButton(0).gameObject, new BaseEventData(es));
            else es.SetSelectedGameObject(null);
        }

        /// <summary>Magazayi kapatir (Back, Esc); bakiye menude yeni degerine yuvarlanir.</summary>
        public void CloseShop()
        {
            if (!Shop.IsShown) return;
            EventSystem es = EventSystem.current;
            GameObject current = es != null ? es.currentSelectedGameObject : null;
            UiButton focused = current != null ? current.GetComponent<UiButton>() : null;
            bool keyboard = focused != null && focused.FocusRingVisible;
            Shop.Hide();
            Menu.SetInteractable(true);
            Menu.SetBalance(Session.Inventory.Balance);   // magazadayken gizli yuvarlandi; geri gelince son sayiyi gosterir
            Menu.SetBalanceHidden(false);
            if (es == null) return;
            if (keyboard) es.SetSelectedGameObject(Menu.ShopButton.gameObject, new BaseEventData(es));
            else es.SetSelectedGameObject(null);
        }

        private void HandleExit()
        {
            if (ExitRequested != null) { ExitRequested(); return; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void HandlePauseRequested()
        {
            if (Hud.IsShown) SetPaused(true);
        }

        private void HandleResume()
        {
            SetPaused(false);
        }

        private void HandleMenu()
        {
            SetPaused(false);
            if (MenuRequested != null) MenuRequested();
            else SceneManager.LoadScene(MenuScene);
        }

        private void ToggleSound()
        {
            SetSoundEnabled(!Session.SoundOn);
        }

        public void SetSoundEnabled(bool on)
        {
            Session.SetSoundOn(on);
            Menu.SetSoundOn(on);
            Pause.SetSoundOn(on);
            SoundEnabledChanged?.Invoke(on);
        }

        /// <summary>Duraklat/devam: Time.timeScale 0'a ceker, devamda eski degere doner.</summary>
        public void SetPaused(bool paused)
        {
            if (paused == IsPaused) return;
            IsPaused = paused;
            if (paused)
            {
                _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
                Pause.Show();
            }
            else
            {
                Time.timeScale = _savedTimeScale;
                Pause.Hide();
            }
            PausedChanged?.Invoke(paused);
        }

        private void RestoreTime()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = _savedTimeScale;
            if (Pause != null) Pause.Hide();
            PausedChanged?.Invoke(false);
        }

        /// <summary>Near-miss bildirimi (engel gecilince cagrilir).</summary>
        public bool ReportNearMiss(int obstacleId, float lateralGap, bool passed)
        {
            return Session.ReportNearMiss(obstacleId, lateralGap, passed);
        }

        // --- Klavye (Tab / oklar / Enter / Space / Esc) ---------------------------

        private void Update()
        {
            // Bakiye depodan okunur (kosu sonu ya da baska bir oturum degistirebilir); degisince menude yuvarlanir.
            if (Menu.IsShown) Menu.SetBalance(Session.Inventory.Balance);
#if ENABLE_LEGACY_INPUT_MANAGER
            HandleKeyboard();
#endif
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private void HandleKeyboard()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) HandleEscape();

            EventSystem es = EventSystem.current;
            if (es == null) return;

            if (Input.GetKeyDown(KeyCode.Tab))
            {
                bool back = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                MoveSelection(back ? -1 : 1);
                return;
            }

            GameObject current = es.currentSelectedGameObject;
            UiButton button = current != null ? current.GetComponent<UiButton>() : null;
            if (button != null)
            {
                // Enter'i EventSystem Submit ile verir; InputManager Space'i de Submit'e bagliysa (bu projede oyle) ayni karede
                // modul zaten dugmeyi tetikler: ikinci Press yok. Modul sirasi (UiRoot once ya da sonra) fark etmez.
                bool submitDelivered = es.currentInputModule is StandaloneInputModule module
                                       && Input.GetButtonDown(module.submitButton);
                if (ShouldPressOnSpace(Input.GetKeyDown(KeyCode.Space), submitDelivered)) button.Press();
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.UpArrow)
                  || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow)
                  || Input.GetKeyDown(KeyCode.Return))
            {
                MoveSelection(1);   // odak yokken ilk dugmeyi sec
            }
        }
#endif

        /// <summary>
        /// Esc: magaza aciksa kapatir; yoksa duraklatir ya da devam ettirir (menude ve oyun sonunda bir sey yapmaz).
        /// </summary>
        public void HandleEscape()
        {
            if (Shop.IsShown) CloseShop();
            else if (IsPaused) SetPaused(false);
            else if (Hud.IsShown) SetPaused(true);
        }

        /// <summary>
        /// Space ile odaktaki dugmeye elle Press verilsin mi: Space bu karede zaten Submit olarak iletildiyse
        /// (EventSystem dugmenin OnSubmit'ini cagirir) hayir; yoksa evet.
        /// </summary>
        public static bool ShouldPressOnSpace(bool spaceDown, bool submitDeliveredThisFrame)
        {
            return spaceDown && !submitDeliveredThisFrame;
        }

        /// <summary>Gorunur ve etkin dugmeler arasinda dir (+1/-1) kadar ilerler (Tab).</summary>
        public void MoveSelection(int dir)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return;

            var buttons = new List<UiButton>();
            foreach (var b in GetComponentsInChildren<UiButton>(false))
            {
                if (b.IsInteractable()) buttons.Add(b);
            }
            if (buttons.Count == 0) return;

            int index = -1;
            GameObject current = es.currentSelectedGameObject;
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].gameObject == current) { index = i; break; }
            }
            int next = index < 0 ? (dir > 0 ? 0 : buttons.Count - 1)
                                 : (index + dir + buttons.Count) % buttons.Count;
            es.SetSelectedGameObject(buttons[next].gameObject, new BaseEventData(es));
        }

        /// <summary>Arac/test: tum yaylari saniye kadar ilerletir (Play modu disinda Update calismaz).</summary>
        public void Advance(float seconds, int steps = 120)
        {
            float dt = seconds / steps;
            var poses = GetComponentsInChildren<UiSpringPose>(true);
            for (int i = 0; i < steps; i++)
            {
                foreach (var p in poses) p.Tick(dt);
                Hud.Tick(dt);
                Menu.Tick(dt);
                Shop.Tick(dt);
                GameOver.Tick();
                Pause.Tick();
            }
        }
    }
}
