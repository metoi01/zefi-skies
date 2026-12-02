using System.Collections;
using Bendrunner;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Arayuz metinleri UiStrings'ten gelir; kivrik baslik zinciri; ekranda tam piksel oturtma.
public class UiTextPlayTests
{
    private UiRoot _root;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.timeScale = 1f;
        MotionSettings.Set(false, persist: false);
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        _root = UiRoot.Build();
        _root.Session.Init(new InMemorySaveStore());
        _root.IsPlaying = () => true;
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root.gameObject);
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
    }

    [Test]
    public void Menu_MetinleriUiStringsten()
    {
        Assert.AreEqual(UiStrings.Play, _root.Menu.Play.LabelText);
        Assert.AreEqual(UiStrings.Exit, _root.Menu.ExitButton.LabelText);
        _root.Menu.SetBest(12480);
        Assert.AreEqual(UiStrings.Best(12480), _root.Menu.BestString);
        Assert.AreEqual("Best: 12,480", _root.Menu.BestString);
        _root.SetSoundEnabled(false);
        Assert.AreEqual(UiStrings.SoundOff, _root.Menu.SoundButton.LabelText);
        _root.SetSoundEnabled(true);
        Assert.AreEqual(UiStrings.SoundOn, _root.Menu.SoundButton.LabelText);
        Assert.AreEqual(UiStrings.Title, _root.Menu.Title.Content);
    }

    [Test]
    public void Hud_MetinleriUiStringsten()
    {
        _root.Session.BeginRun();
        _root.Session.ReportNearMiss(1, 0.3f, true);
        _root.Session.ReportNearMiss(2, 0.3f, true);
        _root.Hud.Tick(1f / 60f);
        Assert.AreEqual(UiStrings.Flow, _root.Hud.FlowString);
        Assert.AreEqual(UiStrings.NearMiss(_root.Session.NearMissMultiplier), _root.Hud.BadgeString);
        SpeedToast toast = _root.Hud.GetComponentInChildren<SpeedToast>(true);
        Assert.AreEqual(UiStrings.SpeedToast, toast.Caption);
    }

    [Test]
    public void GameOver_MetinleriUiStringsten()
    {
        _root.GameOver.Show(12345, 5678, 9, true);
        Assert.AreEqual(UiStrings.Again, _root.GameOver.RestartButton.LabelText);
        Assert.AreEqual("12,345", _root.GameOver.ScoreString);
        Assert.AreEqual(UiStrings.DistanceMeters(5678), _root.GameOver.DistanceString);
        Assert.AreEqual("5,678 m", _root.GameOver.DistanceString);
        Assert.IsTrue(_root.GameOver.RecordVisible);
        var texts = _root.GameOver.GetComponentsInChildren<Text>(true);
        var found = new System.Collections.Generic.HashSet<string>();
        foreach (Text t in texts) found.Add(t.text);
        Assert.IsTrue(found.Contains(UiStrings.RunOver), "baslik");
        Assert.IsTrue(found.Contains(UiStrings.NewRecord), "rekor");
        Assert.IsTrue(found.Contains(UiStrings.Score) && found.Contains(UiStrings.Distance) && found.Contains(UiStrings.Coins), "satir etiketleri");
    }

    [Test]
    public void Pause_MetinleriUiStringsten()
    {
        Assert.AreEqual(UiStrings.Resume, _root.Pause.ResumeButton.LabelText);
        Assert.AreEqual(UiStrings.Menu, _root.Pause.MenuButton.LabelText);
        _root.SetSoundEnabled(false);
        Assert.AreEqual(UiStrings.SoundOff, _root.Pause.SoundButton.LabelText);
        var found = new System.Collections.Generic.HashSet<string>();
        foreach (Text t in _root.Pause.GetComponentsInChildren<Text>(true)) found.Add(t.text);
        Assert.IsTrue(found.Contains(UiStrings.Paused), "baslik");
    }

    // --- Kivrik baslik -------------------------------------------------------

    [Test]
    public void Baslik_HarfSayisiMetinUzunlugu_HarflerKivrik()
    {
        CurvedText title = _root.Menu.Title;
        Assert.AreEqual(UiStrings.Title.Length, title.LetterCount);
        Assert.AreEqual(UiStrings.Title.Length, title.GetComponentsInChildren<Text>(true).Length);
        Assert.NotNull(title.LastLayout);
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (var l in title.LastLayout) { minY = Mathf.Min(minY, l.Y); maxY = Mathf.Max(maxY, l.Y); }
        Assert.Greater(maxY - minY, 20f, "harfler yay uzerinde (yukseklik farki)");
        Assert.Greater(title.LastLayout[0].AngleDeg, 5f);
        Assert.Less(title.LastLayout[title.LetterCount - 1].AngleDeg, -5f);
        // Harfin donusu gercekten RectTransform'a yazilmis
        Assert.AreEqual(title.LastLayout[0].AngleDeg * title.LetterTilt, NormalizeAngle(title.GetComponentsInChildren<Text>(true)[0].rectTransform.localEulerAngles.z), 0.01f);
    }

    private static float NormalizeAngle(float a)
    {
        return a > 180f ? a - 360f : a;
    }

    [Test]
    public void Baslik_HarflerSirayla_BirOncekininYarisindaBaslar()
    {
        MenuView menu = _root.Menu;
        CurvedText title = menu.Title;
        menu.Show();
        Assert.AreEqual(1, title.StartedCount, "yalniz ilk harf baslar");

        for (int expect = 2; expect <= title.LetterCount; expect++)
        {
            int guard = 0;
            while (title.StartedCount < expect && guard++ < 4000) _root.Advance(1f / 240f, 1);
            Assert.Less(guard, 4000, "harf " + expect + " hic baslamadi");
            Assert.GreaterOrEqual(title.LetterProgress(expect - 2), 0.5f, "harf " + expect + ", oncekinin %50 yoluna varinca baslar");
            Assert.Less(title.LetterProgress(expect - 1), 0.5f);
        }
        for (int i = 0; i < 1200; i++) _root.Advance(1f / 240f, 1);
        for (int i = 0; i < title.LetterCount; i++) Assert.GreaterOrEqual(title.LetterProgress(i), 0.99f, "harf " + i + " yerlesti");
    }

    [Test]
    public void Baslik_ReducedMotion_HepsiAninda()
    {
        MenuView menu = _root.Menu;
        _root.ReducedMotion = true;
        menu.Show();
        CurvedText title = menu.Title;
        Assert.AreEqual(title.LetterCount, title.StartedCount, "ReducedMotion: tum harfler hemen");
        for (int i = 0; i < title.LetterCount; i++) Assert.GreaterOrEqual(title.LetterProgress(i), 0.99f);
    }

    [Test]
    public void Baslik_YarimKalanZincir_YenidenGosterildigindeBastanBaslar()
    {
        MenuView menu = _root.Menu;
        CurvedText title = menu.Title;
        menu.Show();
        for (int i = 0; i < 60; i++) _root.Advance(1f / 240f, 1);
        menu.Hide();
        menu.Show();
        Assert.AreEqual(1, title.StartedCount, "yeniden gosterimde zincir bastan");
        Assert.Less(title.LetterProgress(1), 0.01f, "ikinci harf yeniden gizli");
    }

    // --- Ekranda tam piksel ------------------------------------------------------

    [UnityTest]
    public IEnumerator Telefonda_YaziBoyutuEkrandaTamPikselKati()
    {
        _root.Frame.ScreenSize = () => new Vector2(390, 844);
        _root.Frame.SafeArea = () => new Rect(0, 0, 390, 844);
        _root.Frame.Refit();
        yield return null;
        yield return null;

        float scale = _root.Canvas.scaleFactor;
        Assert.AreEqual(390f / SafeFrame.ReferenceWidth, scale, 1e-3f);
        int n = 0;
        foreach (Text t in _root.GetComponentsInChildren<Text>(false))   // etkin olanlar (devre disi olan etkinlesince tazelenir)
        {
            n++;
            var px = t.GetComponent<UiPixelText>();
            float screen = t.fontSize * scale;
            int grid = px.Digits ? HudFonts.DigitGrid() : HudFonts.GridPx;
            int fontPx = px.Digits ? HudFonts.DigitFontPixels(px.Pixels) : px.Pixels;
            float nearest = Mathf.Round(screen / grid) * grid;
            string where = t.transform.parent.name + "/" + t.name + " k=" + px.Pixels;
            Assert.AreEqual(nearest, screen, 0.5f * scale + 0.01f, where + ": ekran boyutu " + screen + " " + grid + "'in tam kati degil");
            Assert.AreEqual(grid * UiPixelText.ScreenPixels(fontPx, scale), nearest, 0.01f, where);
            var o = t.GetComponent<Outline>();
            if (o != null)
            {
                float outlinePx = o.effectDistance.x * scale;
                Assert.AreEqual(Mathf.Round(outlinePx), outlinePx, 0.01f, t.name + ": kontur ekranda tam piksel degil");
            }
        }
        Assert.Greater(n, 20);
    }
}
