using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Bendrunner.Audio;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Duraklat menusundeki Music/SFX kaydiricilari. Sahne yuklenmez; UiRoot.Build kodla kurar. Kalici kayit InMemory'ye alinir.
public class VolumeSliderTests
{
    private UiRoot _root;
    private InMemorySaveStore _store;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        _store = new InMemorySaveStore();
        AudioLevels.UseStore(_store);
        _root = UiRoot.Build();
        _root.Session.Init(new InMemorySaveStore());
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) UnityEngine.Object.DestroyImmediate(_root.gameObject);
        AudioLevels.UseStore(new InMemorySaveStore());
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
    }

    private PauseView Pause { get { return _root.Pause; } }

    // Duraklat gorunur ve yaylar yerine oturmus (isaretci olaylari etkilesimli grup ister, TrackPoint olcekli konum).
    private void ShowPause()
    {
        Pause.Show();
        _root.Advance(1f);
    }

    private static void Move(VolumeSlider slider, MoveDirection dir)
    {
        var data = new AxisEventData(EventSystem.current) { moveDir = dir };
        ExecuteEvents.Execute(slider.gameObject, data, ExecuteEvents.moveHandler);
    }

    private static Vector2 TrackPoint(VolumeSlider slider, float value01)
    {
        Rect r = slider.Track.rect;
        float x = r.xMin + 18f + value01 * (r.width - 36f);
        return slider.Track.TransformPoint(new Vector3(x, r.center.y, 0f));   // overlay canvas: dunya = ekran pikseli
    }

    private static PointerEventData Pointer(Vector2 screen)
    {
        return new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = screen };
    }

    private static int LevelSubscribers()
    {
        FieldInfo f = typeof(AudioLevels).GetField("Changed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var d = f != null ? f.GetValue(null) as Delegate : null;
        return d == null ? 0 : d.GetInvocationList().Length;
    }

    // ---- metin ----

    [Test]
    public void Sliders_ShowUiStringsText_AndCurrentPercent()
    {
        Assert.IsNotNull(Pause.MusicSlider);
        Assert.IsNotNull(Pause.SfxSlider);
        Assert.AreEqual(UiStrings.Music, Pause.MusicSlider.Host.LabelText);
        Assert.AreEqual(UiStrings.Sfx, Pause.SfxSlider.Host.LabelText);
        Assert.AreEqual("Music", UiStrings.Music);
        Assert.AreEqual("SFX", UiStrings.Sfx);
        Assert.AreEqual(UiStrings.VolumePercent(AudioLevels.Music), Pause.MusicSlider.ValueText.text);
        Assert.AreEqual("50%", Pause.MusicSlider.ValueText.text, "muzik varsayilani");
        Assert.AreEqual("100%", Pause.SfxSlider.ValueText.text, "SFX varsayilani");
    }

    [Test]
    public void SliderText_IsAscii()
    {
        foreach (string text in new[] { UiStrings.Music, UiStrings.Sfx, UiStrings.VolumePercent(0f), UiStrings.VolumePercent(0.7f) })
            Assert.IsTrue(text.All(c => c < 128), text);
        Assert.AreEqual("70%", UiStrings.VolumePercent(0.7f));
    }

    // ---- klavye ----

    [Test]
    public void LeftRightArrow_ChangesByTenPercent_AndWritesAudioLevels()
    {
        VolumeSlider music = Pause.MusicSlider;
        Move(music, MoveDirection.Left);
        Assert.AreEqual(0.4f, music.Value, 1e-4f);
        Assert.AreEqual(0.4f, AudioLevels.Music, 1e-4f);
        Assert.AreEqual("40%", music.ValueText.text);

        Move(music, MoveDirection.Right);
        Move(music, MoveDirection.Right);
        Assert.AreEqual(0.6f, music.Value, 1e-4f);
        Assert.AreEqual(0.6f, AudioLevels.Music, 1e-4f);

        VolumeSlider sfx = Pause.SfxSlider;
        Move(sfx, MoveDirection.Left);
        Assert.AreEqual(0.9f, sfx.Value, 1e-4f);
        Assert.AreEqual(0.9f, AudioLevels.Sfx, 1e-4f);
        Assert.AreEqual(0.6f, AudioLevels.Music, 1e-4f, "bir kaydirici digerini etkilememeli");
    }

    [Test]
    public void Arrows_StopAtBothEnds()
    {
        VolumeSlider sfx = Pause.SfxSlider;
        Move(sfx, MoveDirection.Right);
        Assert.AreEqual(1f, sfx.Value, 1e-4f, "ust uc");
        for (int i = 0; i < 15; i++) Move(sfx, MoveDirection.Left);
        Assert.AreEqual(0f, sfx.Value, 1e-4f, "alt uc");
        Assert.AreEqual(0f, AudioLevels.Sfx, 1e-4f);
        Move(sfx, MoveDirection.Left);
        Assert.AreEqual(0f, sfx.Value, 1e-4f);
    }

    [Test]
    public void Slider_IsReachableByKeyboard_TabOrderAndFocusRing()
    {
        _root.SetPaused(true);
        EventSystem es = EventSystem.current;
        es.SetSelectedGameObject(null);

        var seen = new System.Collections.Generic.List<GameObject>();
        for (int i = 0; i < 8; i++)
        {
            _root.MoveSelection(1);
            seen.Add(es.currentSelectedGameObject);
        }
        Assert.Contains(Pause.MusicSlider.gameObject, seen, "Tab ile Music kaydiricisina ulasilmali");
        Assert.Contains(Pause.SfxSlider.gameObject, seen, "Tab ile SFX kaydiricisina ulasilmali");

        es.SetSelectedGameObject(Pause.MusicSlider.gameObject, new BaseEventData(es));
        Assert.IsTrue(Pause.MusicSlider.Host.FocusRingVisible, "klavye odaginda halka gorunmeli");
        es.SetSelectedGameObject(null);
        Assert.IsFalse(Pause.MusicSlider.Host.FocusRingVisible);
    }

    [Test]
    public void ArrowNavigation_UpDown_WalksResumeMusicSfxSound_LeftRightDoesNotLeave()
    {
        _root.SetPaused(true);
        EventSystem es = EventSystem.current;
        es.SetSelectedGameObject(Pause.MusicSlider.gameObject, new BaseEventData(es));

        Move(Pause.MusicSlider, MoveDirection.Down);
        Assert.AreSame(Pause.SfxSlider.gameObject, es.currentSelectedGameObject, "asagi: SFX");
        Move(Pause.SfxSlider, MoveDirection.Down);
        Assert.AreSame(Pause.SoundButton.gameObject, es.currentSelectedGameObject, "asagi: Sound");

        es.SetSelectedGameObject(Pause.MusicSlider.gameObject, new BaseEventData(es));
        Move(Pause.MusicSlider, MoveDirection.Up);
        Assert.AreSame(Pause.ResumeButton.gameObject, es.currentSelectedGameObject, "yukari: Resume");

        es.SetSelectedGameObject(Pause.SfxSlider.gameObject, new BaseEventData(es));
        Move(Pause.SfxSlider, MoveDirection.Left);
        Move(Pause.SfxSlider, MoveDirection.Right);
        Assert.AreSame(Pause.SfxSlider.gameObject, es.currentSelectedGameObject, "sol/sag odagi birakmaz");
    }

    // ---- kalicilik ----

    // KIRILIR: kaydirici kaliciligi (AudioLevels.SaveVolumes / PauseView.SyncSliders) kaldirilirsa.
    [UnityTest]
    public IEnumerator Value_Persists_AcrossSceneReload()
    {
        Move(Pause.MusicSlider, MoveDirection.Left);
        Move(Pause.MusicSlider, MoveDirection.Left);       // 0,3
        Move(Pause.SfxSlider, MoveDirection.Left);         // 0,9
        Assert.AreEqual(30, _store.GetInt(SaveData.KeyMusicVolume, -1));
        Assert.AreEqual(90, _store.GetInt(SaveData.KeySfxVolume, -1));

        // sahne yeniden yuklenir (arayuz yok edilip yeniden kurulur) ve oyun kapanip acilir (depodan yukleme)
        UnityEngine.Object.DestroyImmediate(_root.gameObject);
        yield return null;
        AudioLevels.UseStore(_store);
        _root = UiRoot.Build();
        _root.Session.Init(new InMemorySaveStore());
        yield return null;

        Assert.AreEqual(0.3f, Pause.MusicSlider.Value, 1e-4f);
        Assert.AreEqual(0.9f, Pause.SfxSlider.Value, 1e-4f);
        Assert.AreEqual("30%", Pause.MusicSlider.ValueText.text);
        Assert.AreEqual(Pause.MusicSlider.Value, Pause.MusicSlider.ThumbPosition01, 1e-4f, "tutamac kayitli konumda acilir");
    }

    [Test]
    public void Show_ResyncsSlidersFromLevels()
    {
        AudioLevels.SetMusic(0.2f);
        Pause.Show();
        Assert.AreEqual(0.2f, Pause.MusicSlider.Value, 1e-4f);
        Assert.AreEqual(0.2f, Pause.MusicSlider.ThumbPosition01, 1e-4f);
    }

    [Test]
    public void SliderChange_ReachesAudioDirector_MusicAndSfx()
    {
        var go = new GameObject("TestDirector");
        try
        {
            var director = go.AddComponent<AudioDirector>();
            double now = 50.0;
            director.Clock = () => now;
            director.Build();

            Move(Pause.MusicSlider, MoveDirection.Left);                 // 0,4
            Assert.AreEqual(AudioDirector.MusicBaseGain * 0.4f, director.MusicSourceVolume, 1e-5f);

            Move(Pause.SfxSlider, MoveDirection.Left);
            Move(Pause.SfxSlider, MoveDirection.Left);                   // 0,8
            CollisionDetection.CollidedCoin?.Invoke(null);
            Assert.AreEqual(0.8f * AudioDirector.CoinChannelGain, director.LastSfxVolume, 1e-5f);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    // ---- fare/dokunma ve yay ----

    [Test]
    public void PointerDownAndDrag_SetsValue_ToNearestTenPercent()
    {
        ShowPause();
        VolumeSlider s = Pause.SfxSlider;
        var ped = Pointer(TrackPoint(s, 0.3f));
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerDownHandler);
        Assert.IsTrue(s.IsDragging);
        Assert.AreEqual(0.3f, s.Value, 1e-4f);

        ped.position = TrackPoint(s, 0.74f);
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.dragHandler);
        Assert.AreEqual(0.7f, s.Value, 1e-4f);

        ped.position = TrackPoint(s, 1.6f);       // iz disina tasan surukleme uca kiskaclanir
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.dragHandler);
        Assert.AreEqual(1f, s.Value, 1e-4f);

        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerUpHandler);
        Assert.IsFalse(s.IsDragging);
        Assert.AreEqual(1f, AudioLevels.Sfx, 1e-4f);
    }

    [Test]
    public void PointerDown_FarFromTrack_IsIgnored()
    {
        ShowPause();
        VolumeSlider s = Pause.SfxSlider;
        Vector2 far = s.Track.TransformPoint(new Vector3(s.Track.rect.xMin - 200f, s.Track.rect.center.y, 0f));
        ExecuteEvents.Execute(s.gameObject, Pointer(far), ExecuteEvents.pointerDownHandler);
        Assert.IsFalse(s.IsDragging);
        Assert.AreEqual(1f, s.Value, 1e-4f);
    }

    // Tutamac yayla kayar: deger hemen degisir ama tutamac anindan atlamaz, birkac kare sonra yerine oturur.
    [Test]
    public void Thumb_FollowsValueWithASpring_NotInstantly()
    {
        VolumeSlider s = Pause.MusicSlider;
        s.SetValue(1f, notify: false);
        Assert.AreEqual(1f, s.Value, 1e-4f);
        Assert.Less(s.ThumbPosition01, 0.55f, "tutamac aninda atlamamali (yay)");

        float prev = s.ThumbPosition01;
        s.Tick(1f / 60f);
        Assert.Greater(s.ThumbPosition01, prev, "tutamac hedefe dogru ilerler");
        Assert.IsFalse(s.Settled);

        for (int i = 0; i < 240; i++) s.Tick(1f / 60f);
        Assert.AreEqual(1f, s.ThumbPosition01, 1e-3f);
        Assert.IsTrue(s.Settled);
    }

    [Test]
    public void Thumb_CanBeGrabbedMidFlight_WithoutJump()
    {
        VolumeSlider s = Pause.MusicSlider;
        s.SetValue(1f, notify: false);
        for (int i = 0; i < 4; i++) s.Tick(1f / 60f);
        float midFlight = s.ThumbPosition01;
        Assert.Greater(midFlight, 0.5f);
        Assert.Less(midFlight, 1f);

        s.SetValue(0.2f, notify: false);       // yarida yon degisikligi: konum ve hizdan devam eder
        Assert.AreEqual(midFlight, s.ThumbPosition01, 1e-6f, "yeni hedef konumu ziplatmamali");
    }

    [Test]
    public void Thumb_Position_DerivesFromState_FillFollowsThumb()
    {
        VolumeSlider s = Pause.SfxSlider;
        s.SetValue(0.5f, notify: false, instant: true);
        float travel = s.Track.rect.width - 36f;
        Assert.AreEqual(18f + 0.5f * travel, s.Thumb.anchoredPosition.x, 0.01f);
        Assert.AreEqual(s.Thumb.anchoredPosition.x, s.Fill.sizeDelta.x, 0.01f, "dolgu tutamacin merkezine kadar");
    }

    [Test]
    public void Thumb_StaysInsideTrack_EvenWithSpringOvershoot()
    {
        VolumeSlider s = Pause.MusicSlider;
        s.SetValue(1f, notify: false, instant: true);
        s.SetValue(0f, notify: false);
        float max = 0f;
        for (int i = 0; i < 300; i++)
        {
            s.Tick(1f / 60f);
            max = Mathf.Max(max, s.Thumb.anchoredPosition.x);
            Assert.GreaterOrEqual(s.Thumb.anchoredPosition.x, 18f - 0.01f, "alt duvar");
            Assert.LessOrEqual(s.Thumb.anchoredPosition.x, s.Track.rect.width - 18f + 0.01f, "ust duvar");
        }
        Assert.Greater(max, 0f);
    }

    // ---- ReducedMotion ----

    [Test]
    public void ReducedMotion_ThumbJumpsToValue_NoGrowOnPress()
    {
        ShowPause();
        Pause.ReducedMotion = true;
        VolumeSlider s = Pause.MusicSlider;
        s.SetValue(1f, notify: false);
        Assert.AreEqual(1f, s.ThumbPosition01, 1e-6f, "yay yok: tutamac aninda yerinde");
        Assert.IsTrue(s.Settled);

        var ped = Pointer(TrackPoint(s, 0.2f));
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerDownHandler);
        s.ThumbPose.Tick(1f / 60f);
        Assert.AreEqual(0.2f, s.ThumbPosition01, 1e-6f);
        Assert.AreEqual(1f, s.ThumbPose.Scale, 1e-6f, "basista buyume yok");
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerUpHandler);
    }

    [Test]
    public void Press_GrowsThumbWithSpring_AndReturnsOnRelease()
    {
        ShowPause();
        VolumeSlider s = Pause.MusicSlider;
        var ped = Pointer(TrackPoint(s, 0.5f));
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerDownHandler);
        for (int i = 0; i < 120; i++) s.ThumbPose.Tick(1f / 60f);
        Assert.AreEqual(VolumeSlider.GripScale, s.ThumbPose.Scale, 0.01f);
        ExecuteEvents.Execute(s.gameObject, ped, ExecuteEvents.pointerUpHandler);
        for (int i = 0; i < 120; i++) s.ThumbPose.Tick(1f / 60f);
        Assert.AreEqual(1f, s.ThumbPose.Scale, 0.01f);
    }

    [Test]
    public void ReducedMotion_ViaUiRoot_ReachesSliders()
    {
        _root.ReducedMotion = true;
        Assert.IsTrue(Pause.MusicSlider.ReducedMotion);
        Assert.IsTrue(Pause.SfxSlider.ReducedMotion);
        _root.ReducedMotion = false;
        Assert.IsFalse(Pause.MusicSlider.ReducedMotion);
    }

    // ---- yerlesim ve sizinti ----

    [Test]
    public void Layout_RowsFitInsideCard_AndDoNotOverlap()
    {
        _root.Advance(1f);
        var card = (RectTransform)Pause.ResumeButton.transform.parent;
        var rects = new[]
        {
            (RectTransform)Pause.ResumeButton.transform, (RectTransform)Pause.MusicSlider.transform,
            (RectTransform)Pause.SfxSlider.transform, (RectTransform)Pause.SoundButton.transform, (RectTransform)Pause.MenuButton.transform
        };
        Rect cardRect = card.rect;
        Rect[] local = rects.Select(r => new Rect(r.anchoredPosition - Vector2.Scale(r.pivot, r.sizeDelta), r.sizeDelta)).ToArray();
        foreach (Rect r in local)
        {
            Assert.LessOrEqual(r.yMax, cardRect.height * 0.5f - 100f, "baslik payi");
            Assert.GreaterOrEqual(r.yMin, -cardRect.height * 0.5f + 20f, "alt pay");
            Assert.LessOrEqual(r.xMax, cardRect.width * 0.5f - 20f);
            Assert.GreaterOrEqual(r.xMin, -cardRect.width * 0.5f + 20f);
        }
        for (int i = 0; i < local.Length; i++)
            for (int j = i + 1; j < local.Length; j++)
                Assert.IsFalse(local[i].Overlaps(local[j]), rects[i].name + " ile " + rects[j].name + " cakisiyor");
    }

    [Test]
    public void DestroyingUi_LeavesNoAudioLevelSubscribers()
    {
        int before = LevelSubscribers();
        Move(Pause.MusicSlider, MoveDirection.Left);
        UnityEngine.Object.DestroyImmediate(_root.gameObject);
        _root = null;
        Assert.AreEqual(before, LevelSubscribers(), "arayuz AudioLevels.Changed'a abone kalmamali");
        Assert.AreEqual(0, before, "duraklat arayuzu AudioLevels.Changed'a hic abone olmaz");
        AudioLevels.SetMusic(0.1f);   // yok edilmis kaydiriciya olay gitmemeli (hata yok)
    }
}
