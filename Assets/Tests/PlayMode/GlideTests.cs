using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner;
using Bendrunner.Core.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Puf suzulme PlayMode testleri. Sahne yuklenmez: oyuncu + GameLogic kodla kurulur (InputPlayerTests gibi).
// Kare suresi sabit 1/60: sure ve hiz olcumleri deterministik. Basili tutma InputManager.Inject*Held ile.
public class GlideTests
{
    private const float Dt = 1f / 60f;
    private const float GroundY = 1f; // PlayerController.groundY varsayilani (PlayerTuning.GroundY)

    private GameObject _playerObject, _controllerObject, _logicObject;
    private PlayerController _player;
    private readonly List<string> _events = new List<string>();
    private Action _onJumped, _onLanded, _onGlideStart, _onGlideEnd, _onSlid;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        PlayerEvents.ClearAll();
        InputManager.InjectJumpHeld(false);
        InputManager.InjectPointerHeld(false);
        _events.Clear();
        _onJumped = () => _events.Add("Jumped");
        _onLanded = () => _events.Add("Landed");
        _onGlideStart = () => _events.Add("GlideStarted");
        _onGlideEnd = () => _events.Add("GlideEnded");
        _onSlid = () => _events.Add("Slid");
        PlayerEvents.Jumped += _onJumped;
        PlayerEvents.Landed += _onLanded;
        PlayerEvents.GlideStarted += _onGlideStart;
        PlayerEvents.GlideEnded += _onGlideEnd;
        PlayerEvents.Slid += _onSlid;

        _playerObject = new GameObject("GlidePlayer");
        _playerObject.transform.position = new Vector3(0, GroundY, 0);
        _controllerObject = new GameObject("GlidePlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;
        _logicObject = new GameObject("GlideGameLogic");
        _logicObject.AddComponent<GameLogic>();

        yield return null;
        GameLogic._gameState = GameLogic.GameState.Playing;
        _player.DebugSetRunSeconds(0f);
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        InputManager.InjectJumpHeld(false);
        InputManager.InjectPointerHeld(false);
        PlayerEvents.ClearAll();
        CollisionDetection.CheckInvincible = null;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        UnityEngine.Object.DestroyImmediate(_logicObject);
        UnityEngine.Object.DestroyImmediate(_controllerObject);
        UnityEngine.Object.DestroyImmediate(_playerObject);
    }

    private float Height => _playerObject.transform.position.y - GroundY;

    private IEnumerator WaitUntil(Func<bool> condition, string what, int maxFrames = 300)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            if (condition()) yield break;
            yield return null;
        }
        Assert.Fail("Beklenen durum olusmadi: " + what);
    }

    private IEnumerator JumpAndGlide()
    {
        InputManager.InjectJumpHeld(true);
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player.IsGliding, "suzulme basladi");
    }

    // ---- temel ----

    [UnityTest]
    public IEnumerator NoHold_FullJump_NeverGlides()
    {
        InputManager.Inject(InputCommand.Jump);
        bool glided = false;
        yield return WaitUntil(() => { glided |= _player.IsGliding; return _events.Contains("Landed"); }, "Landed");
        Assert.IsFalse(glided, "Basili tutulmadan suzulme yok");
        CollectionAssert.AreEqual(new[] { "Jumped", "Landed" }, _events);
    }

    [UnityTest]
    public IEnumerator Glide_StartsOnlyWhenFalling()
    {
        InputManager.InjectJumpHeld(true);
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player.IsGliding, "suzulme");
        // Baslangic karesinde yukselis bitmisti (dusus basladi).
        Assert.LessOrEqual(_player._verticalVelocity, 0f, "Yukselirken suzulme baslamaz");
        // Tepe BaseJumpForce^2 / 2g (5,4 ile ~1,49 m; 6 ile ~1,83 m idi ve sabit esik 1,5'ti): tepeden en cok 0,3 m asagida.
        float apex = PlayerTuning.BaseJumpForce * PlayerTuning.BaseJumpForce / (2f * -Physics.gravity.y);
        Assert.Greater(Height, apex - 0.3f, "Tepeye yakin basladi (apeks " + apex.ToString("0.00") + " m)");
    }

    [UnityTest]
    public IEnumerator Glide_ClampsFallSpeed_EvenWhenHoldStartsLate()
    {
        // Basmadan zipla; hizli dusmeye baslayinca bas: dusus GlideMaxFallSpeed'e kiskaclanir.
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player._verticalVelocity < -4f, "hizli dusus");
        Assert.Greater(Height, 0.05f, "Hala havada");
        InputManager.InjectJumpHeld(true);
        yield return null;
        Assert.IsTrue(_player.IsGliding, "Gec basinca da suzulur");
        while (_player.IsGliding)
        {
            Assert.GreaterOrEqual(_player._verticalVelocity, -PlayerTuning.GlideMaxFallSpeed - 1e-4f, "Dusus hizi kiskacta");
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator Glide_EndsAfterGlideMaxSeconds_WhileStillAirborne()
    {
        yield return JumpAndGlide();
        float t = 0f;
        while (_player.IsGliding && t < 5f)
        {
            yield return null;
            t += Dt;
        }
        Assert.IsFalse(_player.IsGliding);
        Assert.GreaterOrEqual(t, PlayerTuning.GlideMaxSeconds - 2 * Dt, "Sure dolmadan bitmedi");
        Assert.Less(t, PlayerTuning.GlideMaxSeconds + 3 * Dt, "GlideMaxSeconds'ta biter");
        Assert.Greater(Height, 0.05f, "Sure bittiginde hala havada (inis degil)");
        Assert.AreEqual(0f, _player.GlideRemaining01, 1e-6f, "Bu ziplamada suzulme hakki bitti");

        // Basili kalsa da ayni ziplamada yeniden baslamaz; normal yercekimiyle hizlanir.
        bool again = false;
        float minV = 0f;
        yield return WaitUntil(() => { again |= _player.IsGliding; minV = Mathf.Min(minV, _player._verticalVelocity); return _events.Contains("Landed"); }, "Landed");
        Assert.IsFalse(again, "Ayni ziplamada ikinci suzulme yok");
        CollectionAssert.AreEqual(new[] { "Jumped", "GlideStarted", "GlideEnded", "Landed" }, _events, "Olay sirasi");
    }

    [UnityTest]
    public IEnumerator Release_EndsGlide_AndHoldingAgainDoesNotRestart()
    {
        yield return JumpAndGlide();
        Assert.Greater(_player.GlideRemaining01, 0.9f);
        yield return null;
        yield return null;
        InputManager.InjectJumpHeld(false);
        yield return null;
        Assert.IsFalse(_player.IsGliding, "Birakinca biter");
        InputManager.InjectJumpHeld(true);
        yield return null;
        yield return null;
        Assert.IsFalse(_player.IsGliding, "Ayni ziplamada yeniden basmak suzdurmez");
        yield return WaitUntil(() => _events.Contains("Landed"), "Landed");
    }

    [UnityTest]
    public IEnumerator Landing_ResetsGlide_SoNextJumpCanGlideAgain()
    {
        yield return JumpAndGlide();
        InputManager.InjectJumpHeld(false);
        yield return WaitUntil(() => _events.Contains("Landed"), "Landed");
        Assert.AreEqual(1f, _player.GlideRemaining01, 1e-6f, "Inis suzulme hakkini sifirlar");

        _events.Clear();
        yield return JumpAndGlide();
        Assert.IsTrue(_player.IsGliding, "Ikinci ziplamada yeniden suzulur");
        CollectionAssert.AreEqual(new[] { "Jumped", "GlideStarted" }, _events);
        InputManager.InjectJumpHeld(false);
        yield return WaitUntil(() => _events.Contains("Landed"), "Landed 2");
    }

    [UnityTest]
    public IEnumerator Slide_EndsGlide_AndDives()
    {
        yield return JumpAndGlide();
        float v0 = _player._verticalVelocity;
        InputManager.Inject(InputCommand.Slide);
        Assert.IsFalse(_player.IsGliding, "Egilme suzulmeyi bitirir");
        yield return null;
        Assert.IsFalse(_player.IsGliding, "Basili kalsa da yeniden baslamaz");
        Assert.LessOrEqual(_player._verticalVelocity, v0 - PlayerTuning.SlideDiveAccel * Dt * 0.9f, "Hizli inis (ek ivme, surekli)");
        yield return WaitUntil(() => _player.IsSliding, "Inince egilir");
        CollectionAssert.AreEqual(new[] { "Jumped", "GlideStarted", "GlideEnded", "Landed", "Slid" }, _events);
    }

    [UnityTest]
    public IEnumerator Hit_EndsGlide()
    {
        yield return JumpAndGlide();
        var detector = new GameObject("GlideCollision").AddComponent<CollisionDetection>();
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.tag = "Obstacle";
        try
        {
            detector.SendMessage("OnTriggerEnter", obstacle.GetComponent<Collider>());
            Assert.IsFalse(_player.IsGliding, "Carpma suzulmeyi bitirir");
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState);
            CollectionAssert.AreEqual(new[] { "Jumped", "GlideStarted", "GlideEnded" }, _events);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(obstacle);
            UnityEngine.Object.DestroyImmediate(detector.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator Restart_WhileGliding_EndsGlide_AndResets()
    {
        yield return JumpAndGlide();
        GameLogic.RestartRun();
        Assert.IsFalse(_player.IsGliding);
        Assert.AreEqual(1f, _player.GlideRemaining01, 1e-6f);
        Assert.AreEqual(1, _events.FindAll(e => e == "GlideEnded").Count, "GlideEnded bir kez");
        yield return null;
    }

    // ---- girdi ----

    [UnityTest]
    public IEnumerator PointerHeld_AlsoGlides_AndInjectedFlagsReadBack()
    {
        Assert.IsFalse(InputManager.IsJumpHeld);
        Assert.IsFalse(InputManager.IsPointerHeld);
        InputManager.InjectPointerHeld(true);
        Assert.IsTrue(InputManager.IsPointerHeld);
        Assert.IsTrue(InputManager.IsGlideHeld);
        Assert.IsFalse(InputManager.IsJumpHeld);

        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player.IsGliding, "parmakla suzulme");
        InputManager.InjectPointerHeld(false);
        yield return null;
        Assert.IsFalse(_player.IsGliding, "Parmak kalkinca biter");
        Assert.IsFalse(InputManager.IsGlideHeld);
    }

    [UnityTest]
    public IEnumerator LaneChange_AllowedWhileGliding()
    {
        yield return JumpAndGlide();
        float x0 = _playerObject.transform.position.x;
        InputManager.Inject(InputCommand.LaneRight);
        for (int i = 0; i < 12 && _player.IsGliding; i++) yield return null;
        Assert.Greater(_playerObject.transform.position.x, x0 + 0.5f, "Suzulurken serit degisir");
    }

    // ---- denge ----

    [UnityTest]
    public IEnumerator Glide_NeverRaisesAboveApex_SoBlockIsNotClearable()
    {
        float apex = PlayerTuning.BaseJumpForce * PlayerTuning.BaseJumpForce / (2f * -Physics.gravity.y);
        float maxH = 0f, airNoGlide = 0f, airGlide = 0f;

        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => { maxH = Mathf.Max(maxH, Height); airNoGlide += Dt; return _events.Contains("Landed"); }, "Landed");
        _events.Clear();

        InputManager.InjectJumpHeld(true);
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => { maxH = Mathf.Max(maxH, Height); airGlide += Dt; return _events.Contains("Landed"); }, "Landed (suzulmeli)");

        Assert.Less(maxH, apex + 0.05f, "Suzulme yukseltmez");
        Assert.Less(maxH, 2.5f - PlayerTuning.Radius, "Block (2,5 m) asilamaz");
        Assert.Greater(airGlide, airNoGlide + 0.3f, "Suzulme havada kalis suresini uzatir (kolaylik)");
        TestContext.Out.WriteLine("[Glide] apeks " + maxH.ToString("0.00") + " m, havada " + airNoGlide.ToString("0.00") + " -> " + airGlide.ToString("0.00") + " sn");
    }

    [UnityTest]
    public IEnumerator ReducedMotion_DoesNotChangeGlideGameplay()
    {
        bool prev = MotionSettings.ReducedMotion;
        try
        {
            var a = new List<float>();
            var b = new List<float>();
            MotionSettings.Set(false, persist: false);
            yield return Trajectory(a);
            MotionSettings.Set(true, persist: false);
            yield return Trajectory(b);
            Assert.AreEqual(a.Count, b.Count, "Ayni kare sayisi");
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i], b[i], 1e-4f, "kare " + i);
        }
        finally
        {
            MotionSettings.Set(prev, persist: false);
        }
    }

    private IEnumerator Trajectory(List<float> heights)
    {
        _events.Clear();
        InputManager.InjectJumpHeld(true);
        InputManager.Inject(InputCommand.Jump);
        for (int i = 0; i < 400 && !_events.Contains("Landed"); i++)
        {
            yield return null;
            heights.Add(Height);
        }
        InputManager.InjectJumpHeld(false);
        yield return null;
    }

    // ---- olaylar ----

    [Test]
    public void PlayerEvents_ClearAll_RemovesGlideSubscribers()
    {
        int calls = 0;
        PlayerEvents.GlideStarted += () => calls++;
        PlayerEvents.GlideEnded += () => calls++;
        PlayerEvents.RaiseGlideStarted();
        PlayerEvents.RaiseGlideEnded();
        Assert.AreEqual(2, calls, "Abone calisir");
        PlayerEvents.ClearAll();
        PlayerEvents.RaiseGlideStarted();
        PlayerEvents.RaiseGlideEnded();
        Assert.AreEqual(2, calls, "ClearAll sonrasi cagri yok");
    }
}
