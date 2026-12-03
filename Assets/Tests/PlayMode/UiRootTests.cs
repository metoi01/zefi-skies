using System;
using System.Collections;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

// Arayuz PlayMode testleri. Sahne yuklenmez; UiRoot.Build kodla kurar. Kalici kayit InMemory'ye alinir
// (gercek PlayerPrefs'e dokunulmaz). GameLogic olaylari dogrudan tetiklenir.
public class UiRootTests
{
    private UiRoot _root;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        _root = UiRoot.Build();
        _root.Session.Init(new InMemorySaveStore());
        _root.IsPlaying = () => true;
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) UnityEngine.Object.DestroyImmediate(_root.gameObject);
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
    }

    private static int N(Delegate d) { return d == null ? 0 : d.GetInvocationList().Length; }

    private static int[] Subscribers()
    {
        return new[]
        {
            N(GameLogic.OnGameStarted), N(GameLogic.Playing), N(GameLogic.OnGameRestartHold), N(GameLogic.OnGameReset),
            N(CollisionDetection.CollidedCoin),
            N(PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected), N(PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded),
            N(PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected), N(PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded),
            N(PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected), N(PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded),
        };
    }

    [Test]
    public void Build_BilesenleriKurar_IkinciCagriCoklamaz()
    {
        UiRoot again = UiRoot.Build();
        Assert.AreSame(_root, again);

        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<UiRoot>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<HudView>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<MenuView>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<GameOverView>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PauseView>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<RunSession>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(RenderMode.ScreenSpaceOverlay, _root.Canvas.renderMode);
        Assert.GreaterOrEqual(_root.Canvas.sortingOrder, 100);
    }

    [UnityTest]
    public IEnumerator GameLogicOlaylari_DogruPaneliGosterirGizler()
    {
        Assert.IsFalse(_root.Hud.IsShown);

        GameLogic._gameState = GameLogic.GameState.Playing;
        GameLogic.OnGameStarted?.Invoke();
        GameLogic.Playing?.Invoke();
        Assert.IsTrue(_root.Hud.IsShown);
        Assert.IsFalse(_root.GameOver.IsShown);
        Assert.IsFalse(_root.Pause.IsShown);

        _root.Session.Tick(1f);
        GameLogic._gameState = GameLogic.GameState.RestartingHold;
        GameLogic.OnGameRestartHold?.Invoke();
        Assert.IsFalse(_root.Hud.IsShown);
        Assert.IsTrue(_root.GameOver.IsShown);
        Assert.IsTrue(_root.GameOver.RecordVisible, "ilk kosu rekor olmali");
        Assert.AreNotEqual("0", _root.GameOver.ScoreString);

        GameLogic.OnGameReset?.Invoke();
        Assert.IsFalse(_root.GameOver.IsShown);
        Assert.IsFalse(_root.Hud.IsShown);

        // ikinci, daha dusuk kosu: rekor yazisi yok, eski rekor korunur
        int best = _root.Session.BestScore;
        GameLogic.OnGameStarted?.Invoke();
        GameLogic.OnGameRestartHold?.Invoke();
        Assert.IsTrue(_root.GameOver.IsShown);
        Assert.IsFalse(_root.GameOver.RecordVisible);
        Assert.AreEqual(best, _root.Session.BestScore);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Abonelikler_OnDestroySonrasiSizmaz()
    {
        UnityEngine.Object.DestroyImmediate(_root.gameObject);
        _root = null;
        yield return null;
        int[] before = Subscribers();

        _root = UiRoot.Build();
        int[] during = Subscribers();
        int sumBefore = 0, sumDuring = 0;
        foreach (int i in before) sumBefore += i;
        foreach (int i in during) sumDuring += i;
        Assert.Greater(sumDuring, sumBefore, "UiRoot/HUD/RunSession olaylara abone olmali");

        UnityEngine.Object.DestroyImmediate(_root.gameObject);
        _root = null;
        yield return null;
        CollectionAssert.AreEqual(before, Subscribers(), "yok edildikten sonra abone kalmamali");
    }

    [Test]
    public void ReducedMotion_DurtuYok_NormaldeVar()
    {
        RunSession s = _root.Session;
        HudView hud = _root.Hud;
        s.BeginRun();
        hud.Tick(0.016f);                       // gosterilen degerler eslensin

        _root.ReducedMotion = true;
        s.AddCoin();
        hud.Tick(0.016f);
        Assert.AreEqual(1f, hud.CoinScale, 0f, "ReducedMotion'da coin dürtüsü olmamali");

        _root.ReducedMotion = false;
        s.AddCoin();
        hud.Tick(0.016f);
        Assert.Greater(hud.CoinScale, 1.001f, "normalde coin sayisi kucuk olcek dürtüsü almali");
    }

    [Test]
    public void ReducedMotion_NearMissRozeti_Asimsiz_Normalde_Yaylanir()
    {
        RunSession s = _root.Session;
        HudView hud = _root.Hud;
        s.BeginRun();
        _root.ReducedMotion = true;
        Assert.IsTrue(s.ReportNearMiss(1, 0.3f, true));
        hud.Tick(0.016f);
        Assert.AreEqual(1f, hud.BadgeScaleNow, 0f);
        for (int i = 0; i < 30; i++) hud.Tick(0.016f);
        Assert.AreEqual(1f, hud.BadgeScaleNow, 0f);

        _root.ReducedMotion = false;
        Assert.IsTrue(s.ReportNearMiss(2, 0.3f, true));
        float max = 0f;
        for (int i = 0; i < 40; i++) { hud.Tick(0.016f); max = Mathf.Max(max, hud.BadgeScaleNow); }
        Assert.Greater(max, 1.02f, "rozet SnappyBouncy ile hafif asmali");
    }

    [Test]
    public void GuclendiriciOlaylari_IkonuAcarKapatir_ReducedMotiondaYerindeBelirir()
    {
        HudView hud = _root.Hud;
        _root.ReducedMotion = true;
        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected?.Invoke(5f);
        Assert.AreEqual(1, hud.ActivePowerUpCount);
        hud.Tick(0.016f);
        Assert.AreEqual(1f, hud.PowerIconScale(PowerUpKind.Invincible), 0f, "ikon yerinde belirmeli");

        PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected?.Invoke(5f);
        PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected?.Invoke(5f);
        Assert.AreEqual(3, hud.ActivePowerUpCount);

        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded?.Invoke();
        PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded?.Invoke();
        PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded?.Invoke();
        Assert.AreEqual(0, hud.ActivePowerUpCount);
    }

    [Test]
    public void Coin_OlayiSkoruVeHudSayisiniGunceller()
    {
        GameLogic.OnGameStarted?.Invoke();
        CollisionDetection.CollidedCoin?.Invoke(null);
        CollisionDetection.CollidedCoin?.Invoke(null);
        Assert.AreEqual(2, _root.Session.Coins);
        _root.Hud.Tick(0.016f);
        Assert.AreEqual("2", _root.Hud.CoinString);
    }

    [Test]
    public void Duraklat_ZamaniDurdurur_DevamVeYokEtmeGeriAlir()
    {
        GameLogic.OnGameStarted?.Invoke();
        _root.SetPaused(true);
        Assert.IsTrue(_root.IsPaused);
        Assert.IsTrue(_root.Pause.IsShown);
        Assert.AreEqual(0f, Time.timeScale);

        _root.SetPaused(false);
        Assert.IsFalse(_root.Pause.IsShown);
        Assert.AreEqual(1f, Time.timeScale);

        _root.SetPaused(true);
        UnityEngine.Object.DestroyImmediate(_root.gameObject);
        _root = null;
        Assert.AreEqual(1f, Time.timeScale, "yok edilince zaman geri verilmeli");
    }

    [UnityTest]
    public IEnumerator Dugmeler_TekrarVeDuraklatOlaylariYayinlar()
    {
        GameLogic.OnGameStarted?.Invoke();
        yield return null;
        _root.Hud.PauseButton.Press();
        Assert.IsTrue(_root.IsPaused);
        _root.SetPaused(false);

        GameLogic.OnGameRestartHold?.Invoke();
        yield return null;
        int restarts = 0;
        _root.RestartRequested += () => restarts++;
        _root.GameOver.RestartButton.Press();
        Assert.AreEqual(1, restarts);
    }

    [Test]
    public void Ses_TercihiKaydedilirVeOlayYayinlanir()
    {
        int raised = 0;
        bool last = true;
        Action<bool> h = on => { raised++; last = on; };
        UiRoot.SoundEnabledChanged += h;
        try
        {
            _root.SetSoundEnabled(false);
            Assert.AreEqual(1, raised);
            Assert.IsFalse(last);
            Assert.IsFalse(_root.SoundEnabled);
            Assert.AreEqual(UiStrings.SoundOff, _root.Menu.SoundButton.LabelText);
            Assert.AreEqual(UiStrings.SoundOff, _root.Pause.SoundButton.LabelText);
        }
        finally
        {
            UiRoot.SoundEnabledChanged -= h;
        }
    }

    [UnityTest]
    public IEnumerator Klavye_OdakHalkasiYalnizKlavyedeCikar()
    {
        _root.Menu.Show();
        yield return null;

        _root.MoveSelection(1);
        Assert.AreSame(_root.Menu.Play.gameObject, EventSystem.current.currentSelectedGameObject);
        Assert.IsTrue(_root.Menu.Play.FocusRingVisible);

        _root.MoveSelection(1);
        Assert.AreSame(_root.Menu.ShopButton.gameObject, EventSystem.current.currentSelectedGameObject, "Shop sits right under Play");
        Assert.IsFalse(_root.Menu.Play.FocusRingVisible);

        _root.MoveSelection(1);
        Assert.AreSame(_root.Menu.SoundButton.gameObject, EventSystem.current.currentSelectedGameObject);

        // fare/dokunma secimi halka cizmez
        _root.Menu.Play.OnSelect(new PointerEventData(EventSystem.current));
        Assert.IsFalse(_root.Menu.Play.FocusRingVisible);
    }

    [Test]
    public void MenuBelirmesi_SiraBirOncekininYarisindaBaslar_ReducedMotiondaHepsiAninda()
    {
        MenuView menu = _root.Menu;
        menu.Show();
        Assert.AreEqual(1, menu.StartedItemCount, "yalniz ilk oge baslamali");

        int guard = 0;
        while (menu.StartedItemCount < 2 && guard++ < 2000) _root.Advance(1f / 240f, 1);
        Assert.Less(guard, 2000);
        Assert.GreaterOrEqual(menu.ItemProgress(0), 0.5f, "ikinci oge, birincinin %50 yoluna varinca baslar");
        Assert.Less(menu.ItemProgress(1), 0.5f);

        menu.Hide();
        _root.ReducedMotion = true;
        menu.Show();
        Assert.AreEqual(menu.ItemCount, menu.StartedItemCount, "ReducedMotion: hepsi aninda gorunur");
        for (int i = 0; i < menu.ItemCount; i++) Assert.GreaterOrEqual(menu.ItemProgress(i), 0.99f);
    }

    [UnityTest]
    public IEnumerator GameOver_RekorYazisiPanelOturunca_Durtu_ReducedMotiondaSabit()
    {
        _root.GameOver.Show(100, 50, 3, true);
        // panel hareket ederken dürtü yok: olcek 1
        Assert.AreEqual(1f, _root.GameOver.RecordScale, 1e-4f);

        float max = 1f;
        int guard = 0;
        while (guard++ < 4000)
        {
            _root.Advance(1f / 240f, 1);
            max = Mathf.Max(max, _root.GameOver.RecordScale);
            if (max > 1.01f) break;
        }
        Assert.Greater(max, 1.01f, "panel oturunca rekor yazisi sekmeli");

        _root.GameOver.Hide();
        _root.ReducedMotion = true;
        _root.GameOver.Show(100, 50, 3, true);
        for (int i = 0; i < 600; i++) _root.Advance(1f / 240f, 1);
        Assert.AreEqual(1f, _root.GameOver.RecordScale, 0f, "ReducedMotion: rekor yazisi sabit");
        yield return null;
    }
}
