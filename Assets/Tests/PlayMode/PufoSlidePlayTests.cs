using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

// Kayma animasyonu PlayMode: kayma animasyonunun gercek karelerde GC'siz ve draw call'suz oldugu, ve PlayerController'in
// kayma durumunu (dalis, kalan oran) Pufo'ya her kare yazdigi (fizik degismeden). GPU'lu calistir (-nographics YOK).
public class PufoSlidePlayTests
{
    private const float Dt = 1f / 60f;

    private GameObject _playerObject, _controllerObject, _logicObject, _camObject;
    private PlayerController _player;
    private CharacterController _cc;
    private PufoRig _rig;
    private static byte[] _sink;
    private RenderTexture _rt;

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        PlayerEvents.ClearAll();
        CollisionDetection.CheckInvincible = null;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        var mats = new HashSet<Material>();
        if (_playerObject != null)
            foreach (var r in _playerObject.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
        foreach (var go in new[] { _logicObject, _controllerObject, _playerObject, _camObject })
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        foreach (var m in mats) UnityEngine.Object.DestroyImmediate(m);
        if (_rt != null) { _rt.Release(); UnityEngine.Object.DestroyImmediate(_rt); _rt = null; }
    }

    // Kodla kurulan oyuncu (InputPlayerTests ile ayni) + altinda "Pufo" + ona bakan kamera.
    private IEnumerator BuildPlayer(float dt = Dt)
    {
        Time.captureDeltaTime = dt;
        PlayerEvents.ClearAll();
        _playerObject = new GameObject("TestPlayer");
        _playerObject.transform.position = new Vector3(0, 1, 0);
        _rig = PufoFactory.Create(_playerObject.transform);
        _controllerObject = new GameObject("TestPlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;
        _logicObject = new GameObject("TestGameLogic");
        _logicObject.AddComponent<GameLogic>();
        _camObject = new GameObject("SlideTestCam", typeof(Camera));
        _camObject.transform.SetParent(_playerObject.transform, false);
        _camObject.transform.localPosition = new Vector3(0f, 2.5f, -5f);
        _camObject.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
        yield return null;
        _cc = _playerObject.GetComponent<CharacterController>();
        GameLogic._gameState = GameLogic.GameState.Playing;
        _player.DebugSetRunSeconds(0f);
        yield return null;
    }

    private static IEnumerator Frames(int n, Action perFrame = null)
    {
        for (int i = 0; i < n; i++)
        {
            perFrame?.Invoke();
            yield return null;
        }
    }

    // ------------------------------------------------------------------ Baglanti (fizik ayni, gorsel giris)

    [UnityTest]
    public IEnumerator GroundSlide_PushesRemainingRatio_AndPufoLiesLowWhileCapsuleIsUnchanged()
    {
        yield return BuildPlayer();
        InputManager.Inject(InputCommand.Slide);
        Assert.AreEqual(PlayerTuning.SlideHeight, _cc.height, 1e-4f, "fizik: kapsul 0,9");
        Assert.AreEqual(PufoState.Slide, _rig.State);
        float prev = 1.01f;
        bool sawHold = false;
        while (_player.IsSliding)
        {
            yield return null;
            if (!_player.IsSliding) break;
            Assert.Less(_rig.SlideRemaining01, prev, "kalan oran her kare azalir");
            prev = _rig.SlideRemaining01;
            if (_rig.SlidePhase == PufoSlidePhase.Hold)
            {
                sawHold = true;
                Assert.Less(Mathf.Abs(_rig.Body.up.y), 0.3f, "karin ustu: uzun eksen yatay");
            }
        }
        Assert.IsTrue(sawHold, "kizak pozuna vardi");
        Assert.AreEqual(1f, _rig.SlideRemaining01, 1e-6f, "egilmiyorken 1");
        Assert.AreEqual(PlayerTuning.StandHeight, _cc.height, 1e-4f, "fizik: kapsul 2,0");
        Assert.AreEqual(PufoSlidePhase.None, _rig.SlidePhase);
    }

    [UnityTest]
    public IEnumerator AirSlide_PushesDiving_ThenLandsIntoRollWithoutTuck()
    {
        yield return BuildPlayer();
        InputManager.Inject(InputCommand.Jump);
        yield return Frames(4);
        InputManager.Inject(InputCommand.Slide);
        yield return null;
        Assert.IsTrue(_rig.SlideDiving, "havada egilme sirada: dalis");
        Assert.AreEqual(PufoSlidePhase.Dive, _rig.SlidePhase);
        bool sawTuck = false;
        for (int i = 0; i < 120 && !_player.IsSliding; i++) yield return null;
        Assert.IsTrue(_player.IsSliding, "inince egilir");
        for (int i = 0; i < 20; i++)
        {
            yield return null;
            if (_rig.SlidePhase == PufoSlidePhase.Tuck) sawTuck = true;
        }
        Assert.IsFalse(_rig.SlideDiving);
        Assert.IsFalse(sawTuck, "havadan: hazirlik cokmesi yok");
        Assert.AreEqual(PufoSlidePhase.Hold, _rig.SlidePhase);
    }

    // Bulut agi firlatma ucusunda ve delikte fizik dalis yapmaz, egilme yalniz siraya girer: Pufo da dalis pozuna
    // girmemeli (onceki hata: SlideDiving = _slideQueued && _airborne idi).
    [UnityTest]
    public IEnumerator BounceFlightOrHole_SlideQueuedButNoDivePose([Values("_bounceFlight", "_inHole")] string field)
    {
        yield return BuildPlayer();
        InputManager.Inject(InputCommand.Jump);
        yield return Frames(4);
        var f = typeof(PlayerController).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var queued = typeof(PlayerController).GetField("_slideQueued", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var diving = typeof(PlayerController).GetField("_diving", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.IsNotNull(f, field);
        f.SetValue(_player, true);
        InputManager.Inject(InputCommand.Slide);
        Assert.IsTrue((bool)queued.GetValue(_player), "egilme siraya girdi");
        Assert.IsFalse((bool)diving.GetValue(_player), "fizik dalis yok");
        // Update'te durum yeniden yazilabilir: her karede alan tekrar kurulur, poz kontrol edilir
        for (int i = 0; i < 3; i++)
        {
            f.SetValue(_player, true);
            yield return null;
            if (!(bool)queued.GetValue(_player)) break;
            Assert.IsFalse(_rig.SlideDiving, field + ": Pufo dalis pozuna girmez (kare " + i + ")");
            Assert.AreNotEqual(PufoSlidePhase.Dive, _rig.SlidePhase, field);
        }
        Assert.IsTrue((bool)queued.GetValue(_player), "olcum suresince egilme sirada kaldi (test anlamli)");
    }

    [UnityTest]
    public IEnumerator HeadBlocked_StaysInSledPose_UntilClear()
    {
        yield return BuildPlayer();
        var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling.transform.position = new Vector3(0, 2.5f, 0);
        ceiling.transform.localScale = new Vector3(10, 0.2f, 1000);
        Physics.SyncTransforms();
        try
        {
            InputManager.Inject(InputCommand.Slide);
            // SlideSeconds'in iki kati: tavan altinda egik kalir; poz da kizakta, hazirlik tam
            yield return Frames(Mathf.CeilToInt(2f * PlayerTuning.SlideSeconds / Dt));
            Assert.IsTrue(_player.IsSliding, "tavan altinda egik");
            Assert.AreEqual(0f, _rig.SlideRemaining01, 1e-6f);
            Assert.AreEqual(PufoSlidePhase.Hold, _rig.SlidePhase);
            Assert.AreEqual(1f, _rig.SlidePrep01, 1e-6f);
            Assert.Less(Mathf.Abs(_rig.Body.up.y), 0.3f, "hala yatik");
        }
        finally
        {
            UnityEngine.Object.Destroy(ceiling);
        }
        yield return Frames(30);
        Assert.IsFalse(_player.IsSliding, "tavan kalkinca kalkar");
        Assert.AreEqual(PufoSlidePhase.None, _rig.SlidePhase);
    }

    // ------------------------------------------------------------------ Kosuya donuste dik ve uzamasiz

    // Kayma bitince (PlayerController) Run evresinin HER karesinde y <= 1,1 ve yan donus <= 30 derece; kayma/temas
    // karelerinde y <= 1,3 ve en/boy <= 2,1. 30/60/144 Hz; kisa kayma, tavan altinda bekleyen kayma, dogrulurken yeniden egilme,
    // dalis -> kayma -> kalkis (mod 3).
    [UnityTest]
    public IEnumerator RunAfterSlide_IsUprightAndUnstretched([Values(30, 60, 144)] int hz, [Values(0, 1, 2, 3)] int mode)
    {
        yield return BuildPlayer(1f / hz);
        GameObject ceiling = null;
        if (mode == 1)
        {
            ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ceiling.transform.position = new Vector3(0, 2.5f, 0);
            ceiling.transform.localScale = new Vector3(10, 0.2f, 1000);
            Physics.SyncTransforms();
        }
        float maxRunY = 0f, maxRunSide = 0f, maxSlideY = 0f, maxAspect = 0f;
        int runFrames = 0;
        bool reslid = false;
        if (mode == 3)
        {
            // dalis -> kayma -> kalkis: zipla, havada egil (dalis), inince kayma
            InputManager.Inject(InputCommand.Jump);
            for (int k = 0; k < Mathf.CeilToInt(0.07f * hz); k++) yield return null;
        }
        InputManager.Inject(InputCommand.Slide);
        int guard = 0;
        int frames = Mathf.CeilToInt(2.5f * hz);
        bool wasSliding = true;
        for (int i = 0; i < frames && guard++ < 2000; i++)
        {
            if (mode == 1 && ceiling != null && i == Mathf.CeilToInt(1.6f * hz)) { UnityEngine.Object.Destroy(ceiling); ceiling = null; }
            yield return null;
            Vector3 s = _rig.Body.localScale;
            if (_rig.State == PufoState.Slide)
            {
                maxSlideY = Mathf.Max(maxSlideY, s.y);
                maxAspect = Mathf.Max(maxAspect, s.y / Mathf.Min(s.x, s.z));
            }
            if (!_player.IsSliding && _rig.State == PufoState.Run)
            {
                runFrames++;
                maxRunY = Mathf.Max(maxRunY, s.y);
                maxRunSide = Mathf.Max(maxRunSide, Mathf.Abs(_rig.SideYawDeg));
                // mod 2: dogrulma suruyorken (kosunun 2. karesi) yeniden egil, sonra bitisi yine olc
                if (mode == 2 && !reslid && wasSliding) { reslid = true; InputManager.Inject(InputCommand.Slide); }
            }
            wasSliding = _player.IsSliding;
        }
        if (ceiling != null) UnityEngine.Object.Destroy(ceiling);
        Debug.Log("[SLIDE-RUNPLAY] " + hz + " Hz mod " + mode + ": Run karesi " + runFrames + ", Run y en cok " + maxRunY.ToString("F3")
                  + ", Run yan donus en cok " + maxRunSide.ToString("F1") + ", kayma y en cok " + maxSlideY.ToString("F3")
                  + ", kayma en/boy en cok " + maxAspect.ToString("F2"));
        Assert.Greater(runFrames, 10, "kosuya donuldu (olcum anlamli)");
        Assert.LessOrEqual(maxRunY, 1.1f, "Run evresinde her karede y <= 1,1");
        Assert.LessOrEqual(maxRunSide, 30f, "Run evresinde her karede yan donus <= 30 derece");
        Assert.LessOrEqual(maxSlideY, 1.3f + 1e-3f, "kayma/temas y <= 1,3");
        Assert.LessOrEqual(maxAspect, 2.1f, "kayma en/boy <= 2,1");
    }

    // ------------------------------------------------------------------ GC ve draw call

    // Kayma dongusu: olaylar her ~0,5 sn (yerden egilme, kalkis, ziplama + dalis + inis). Hepsi Pufo yayi + olay.
    private static Action SlideCycle(PufoRig rig)
    {
        int f = 0;
        return () =>
        {
            int k = f++ % 90;
            if (k == 0) PlayerEvents.RaiseSlid();
            if (k > 0 && k < 40) rig.SlideRemaining01 = 1f - k / 42f;
            if (k == 40) { rig.SlideRemaining01 = 1f; PlayerEvents.RaiseSlideEnded(); }
            if (k == 50) PlayerEvents.RaiseJumped();
            if (k == 60) rig.SlideDiving = true;
            if (k == 75) { PlayerEvents.RaiseLanded(); PlayerEvents.RaiseSlid(); rig.SlideDiving = false; }
            if (k == 89) PlayerEvents.RaiseSlideEnded();
        };
    }

    private static long Median(List<long> xs)
    {
        xs.Sort();
        return xs[xs.Count / 2];
    }

    [UnityTest]
    public IEnumerator SlideAnimation_AllocatesNothingPerFrame_WithPositiveControl()
    {
        PlayerEvents.ClearAll();
        var root = new GameObject("PufoGcRoot");
        _playerObject = root;
        _rig = PufoFactory.Create(root.transform);
        Action cycle = SlideCycle(_rig);
        // ilk dongu isinma (JIT, ilk statik kurulumlar)
        yield return Frames(200, cycle);
        using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
        {
            // Taban: rig kapali (editor/test kosucusunun kendi kare tahsisi; batchmode PlayMode'da ~400 B olculdu)
            root.SetActive(false);
            yield return Frames(5);
            var idle = new List<long>();
            for (int i = 0; i < 120; i++) { yield return null; idle.Add(rec.LastValue); }
            root.SetActive(true);
            yield return Frames(5, cycle);
            var slide = new List<long>();
            for (int i = 0; i < 180; i++) { cycle(); yield return null; slide.Add(rec.LastValue); }
            var control = new List<long>();
            for (int i = 0; i < 60; i++) { cycle(); _sink = new byte[256]; yield return null; control.Add(rec.LastValue); }
            long mIdle = Median(idle), mSlide = Median(slide), mControl = Median(control);
            Debug.Log("[SLIDE-GC] taban (rig kapali) medyan " + mIdle + " B/kare, kayma medyan " + mSlide
                      + " B/kare, pozitif kontrol (+256 B dizi) medyan " + mControl + " B/kare");
            Assert.Greater(mControl - mIdle, 200L, "pozitif kontrol: sayac 256 B tahsisi gormeli (yoksa olcum gecersiz)");
            Assert.AreEqual(0L, mSlide - mIdle, "kayma animasyonu kare basina GC uretmez (tabana gore)");
        }
    }

    [UnityTest]
    public IEnumerator SlidePose_AddsAtMostOneDrawCall()
    {
        PlayerEvents.ClearAll();
        var root = new GameObject("PufoDcRoot");
        _playerObject = root;
        _rig = PufoFactory.Create(root.transform);
        _camObject = new GameObject("DcCam", typeof(Camera));
        _camObject.transform.position = new Vector3(0f, 2.5f, -5f);
        _camObject.transform.rotation = Quaternion.Euler(18f, 0f, 0f);
        _camObject.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
        // batchmode'da hedefsiz kamera cizmez (olculdu: 0 draw call): RenderTexture'a cizer
        _rt = new RenderTexture(390, 844, 24);
        _camObject.GetComponent<Camera>().targetTexture = _rt;
        yield return Frames(30);
        using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
        {
            yield return Frames(5);
            double stand = 0;
            for (int i = 0; i < 60; i++) { yield return null; stand += rec.LastValue; }
            PlayerEvents.RaiseSlid();
            yield return Frames(40);
            double slide = 0;
            for (int i = 0; i < 60; i++) { yield return null; slide += rec.LastValue; }
            stand /= 60; slide /= 60;
            Debug.Log("[SLIDE-DC] ayakta " + stand + " / kizak " + slide);
            Assert.Greater(stand, 0, "sayac olcuyor");
            Assert.That(slide - stand, Is.InRange(-0.01, 1.01), "kayma draw call farki +0..+1");
        }
    }
}
