using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner;
using Bendrunner.Core.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Girdi + oyuncu PlayMode testleri. Sahne yuklenmez; nesneler kodla kurulur.
// Kare suresi sabitlenir (Time.captureDeltaTime): egilme suresi ve ziplama kare sayisiyla deterministik olur.
public class InputPlayerTests
{
    private const float Dt = 1f / 30f;

    private GameObject _playerObject;
    private GameObject _controllerObject;
    private GameObject _logicObject;
    private PlayerController _player;
    private CharacterController _cc;
    private readonly List<string> _events = new List<string>();

    private Action _onJumped, _onSlid, _onSlideEnded, _onLanded, _onHit;
    private Action<int> _onLane;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        PlayerEvents.ClearAll();
        _events.Clear();

        _onJumped = () => _events.Add("Jumped");
        _onSlid = () => _events.Add("Slid");
        _onSlideEnded = () => _events.Add("SlideEnded");
        _onLanded = () => _events.Add("Landed");
        _onHit = () => _events.Add("Hit");
        _onLane = lane => _events.Add("Lane" + lane);
        PlayerEvents.Jumped += _onJumped;
        PlayerEvents.Slid += _onSlid;
        PlayerEvents.SlideEnded += _onSlideEnded;
        PlayerEvents.Landed += _onLanded;
        PlayerEvents.Hit += _onHit;
        PlayerEvents.LaneChanged += _onLane;

        _playerObject = new GameObject("TestPlayer");
        _playerObject.transform.position = new Vector3(0, 1, 0);
        _controllerObject = new GameObject("TestPlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;
        _logicObject = new GameObject("TestGameLogic");
        _logicObject.AddComponent<GameLogic>();

        yield return null; // Start() cagrilari (GameLogic.Start durumu ReadyToStart yapar)
        _cc = _playerObject.GetComponent<CharacterController>();
        GameLogic._gameState = GameLogic.GameState.Playing;
        _player.DebugSetRunSeconds(0f);
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        PlayerEvents.ClearAll();
        CollisionDetection.CheckInvincible = null;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        UnityEngine.Object.DestroyImmediate(_logicObject);
        UnityEngine.Object.DestroyImmediate(_controllerObject);
        UnityEngine.Object.DestroyImmediate(_playerObject);
    }

    private IEnumerator WaitUntil(Func<bool> condition, string what, int maxFrames = 300)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            if (condition()) yield break;
            yield return null;
        }
        Assert.Fail("Beklenen durum olusmadi: " + what);
    }

    // ---- Egilme ----

    [UnityTest]
    public IEnumerator Slide_Shrinks_ThenRestoresAfterSlideSeconds()
    {
        Assert.AreEqual(2.0f, _cc.height, 1e-4f);
        Assert.AreEqual(1.0f, _cc.center.y, 1e-4f);

        InputManager.Inject(InputCommand.Slide);

        Assert.AreEqual(0.9f, _cc.height, 1e-4f, "Egilirken yukseklik 0.9");
        Assert.AreEqual(0.45f, _cc.center.y, 1e-4f, "Egilirken merkez y 0.45");
        Assert.AreEqual(1.0f, _playerObject.transform.position.y, 1e-3f, "Ayaklar yerde kalir");

        float elapsed = 0f;
        int guard = 0;
        while (_player.IsSliding && guard++ < 200)
        {
            yield return null;
            elapsed += Time.deltaTime;
            if (_player.IsSliding) Assert.AreEqual(0.9f, _cc.height, 1e-4f, "Sure dolmadan egik kalir");
        }

        Assert.IsFalse(_player.IsSliding, "Egilme bitmeli");
        Assert.AreEqual(2.0f, _cc.height, 1e-4f);
        Assert.AreEqual(1.0f, _cc.center.y, 1e-4f);
        Assert.GreaterOrEqual(elapsed, PlayerTuning.SlideSeconds - 1e-4f);
        Assert.Less(elapsed, PlayerTuning.SlideSeconds + 3 * Dt, "Egilme SlideSeconds'tan cok uzamamali");
        CollectionAssert.AreEqual(new[] { "Slid", "SlideEnded" }, _events);
    }

    [UnityTest]
    public IEnumerator Jump_WhileSliding_CancelsSlideAndJumps()
    {
        InputManager.Inject(InputCommand.Slide);
        yield return null;
        InputManager.Inject(InputCommand.Jump);

        Assert.IsFalse(_player.IsSliding);
        Assert.AreEqual(2.0f, _cc.height, 1e-4f);
        Assert.AreEqual(1.0f, _cc.center.y, 1e-4f);
        Assert.Greater(_player._verticalVelocity, 0f, "Zipliyor");
        CollectionAssert.AreEqual(new[] { "Slid", "SlideEnded", "Jumped" }, _events);

        yield return WaitUntil(() => _events.Contains("Landed"), "Landed");
    }

    [UnityTest]
    public IEnumerator Slide_InAir_DivesThenSlidesOnLanding()
    {
        InputManager.Inject(InputCommand.Jump);
        for (int i = 0; i < 4; i++) yield return null;
        Assert.Greater(_playerObject.transform.position.y, 1.05f, "Havada");

        float v0 = _player._verticalVelocity;
        InputManager.Inject(InputCommand.Slide);
        Assert.IsFalse(_player.IsSliding, "Havadayken hemen egilmez");
        Assert.AreEqual(v0, _player._verticalVelocity, 1e-6f, "Dalis hizi sicratmaz (surekli ivme)");
        yield return null;
        Assert.LessOrEqual(_player._verticalVelocity, v0 - PlayerTuning.SlideDiveAccel * Dt * 0.9f, "Hizli inis (ek ivme)");

        yield return WaitUntil(() => _events.Contains("Landed"), "Landed");
        Assert.IsTrue(_player.IsSliding, "Inince egilir");
        Assert.AreEqual(0.9f, _cc.height, 1e-4f);
        yield return WaitUntil(() => !_player.IsSliding, "SlideEnded");
        CollectionAssert.AreEqual(new[] { "Jumped", "Landed", "Slid", "SlideEnded" }, _events);
    }

    [UnityTest]
    public IEnumerator Slide_StaysLow_WhileObstacleAbove_ThenRisesWhenClear()
    {
        var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling.transform.position = new Vector3(0, 2.5f, 0); // egik tepenin (y=1.9) ustu, ayakta tepenin (y=3) icinde
        ceiling.transform.localScale = new Vector3(10, 0.2f, 1000);
        Physics.SyncTransforms();
        try
        {
            InputManager.Inject(InputCommand.Slide);
            for (int i = 0; i < 40; i++) yield return null; // 0.7 sn'nin cok otesi
            Assert.IsTrue(_player.IsSliding, "Ustte engel varken egik kalir");
            Assert.AreEqual(0.9f, _cc.height, 1e-4f);

            UnityEngine.Object.DestroyImmediate(ceiling);
            ceiling = null;
            yield return WaitUntil(() => !_player.IsSliding, "engel kalkinca ayaga kalkis", 5);
            Assert.AreEqual(2.0f, _cc.height, 1e-4f);
        }
        finally
        {
            if (ceiling != null) UnityEngine.Object.DestroyImmediate(ceiling);
        }
    }

    // ---- Olaylar ----

    [UnityTest]
    public IEnumerator PlayerEvents_ArriveInOrder_SlidSlideEndedJumpedLandedLane()
    {
        InputManager.Inject(InputCommand.Slide);
        yield return WaitUntil(() => !_player.IsSliding, "egilme bitti");
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _events.Contains("Landed"), "Landed");
        InputManager.Inject(InputCommand.LaneRight);

        CollectionAssert.AreEqual(new[] { "Slid", "SlideEnded", "Jumped", "Landed", "Lane2" }, _events);
    }

    [UnityTest]
    public IEnumerator Landed_NotRaised_WhenNeverLeftTheGround()
    {
        for (int i = 0; i < 20; i++) yield return null;
        CollectionAssert.DoesNotContain(_events, "Landed");
    }

    [UnityTest]
    public IEnumerator LaneCommands_OutOfBounds_RaiseNoEvent()
    {
        InputManager.Inject(InputCommand.LaneLeft);   // 1 -> 0
        InputManager.Inject(InputCommand.LaneLeft);   // sinirda
        InputManager.Inject(InputCommand.LaneLeft);   // sinirda
        CollectionAssert.AreEqual(new[] { "Lane0" }, _events);

        _events.Clear();
        InputManager.Inject(InputCommand.LaneRight);  // 0 -> 1
        InputManager.Inject(InputCommand.LaneRight);  // 1 -> 2
        InputManager.Inject(InputCommand.LaneRight);  // sinirda
        InputManager.Inject(InputCommand.LaneRight);  // sinirda
        CollectionAssert.AreEqual(new[] { "Lane1", "Lane2" }, _events);
        yield return null;
    }

    [UnityTest]
    public IEnumerator LaneCommand_WhenNotPlaying_RaisesNoEvent()
    {
        GameLogic._gameState = GameLogic.GameState.RestartingHold;
        InputManager.Inject(InputCommand.LaneLeft);
        InputManager.Inject(InputCommand.Jump);
        InputManager.Inject(InputCommand.Slide);
        CollectionAssert.IsEmpty(_events);
        yield return null;
    }

    // ---- Hiz egrisi ----

    [UnityTest]
    public IEnumerator Speed_IsMinAtStart_RisesWithTime_NeverExceedsCap()
    {
        _player.DebugSetRunSeconds(0f);
        // Baslangic hizi 10 -> 12 (tek kaynak PlayerTuning.MinSpeed).
        Assert.AreEqual(PlayerTuning.MinSpeed, _player.forwardSpeed, 1e-4f);
        Assert.AreEqual(12f, PlayerTuning.MinSpeed, 1e-6f);
        Assert.AreEqual(0f, _player.Speed01, 1e-4f);

        // Rampa PlayerTuning.RampSeconds'tan (180 sn); ara noktalar rampanin kesirleri (sabit 179 rampa 180'de ramp - 1 ile cakisirdi).
        float ramp = PlayerTuning.RampSeconds;
        float previous = _player.forwardSpeed;
        foreach (float t in new[] { 10f, 30f, 60f, 90f, 120f, 0.95f * ramp, ramp - 1f })
        {
            _player.DebugSetRunSeconds(t);
            Assert.Greater(_player.forwardSpeed, previous, "t=" + t + ": hiz artmali");
            Assert.LessOrEqual(_player.forwardSpeed, PlayerTuning.MaxSpeedCap);
            previous = _player.forwardSpeed;
        }

        _player.DebugSetRunSeconds(ramp - 1f);
        Assert.Less(_player.Speed01, 1f, "rampa bitmeden tavanda degil");

        foreach (float t in new[] { ramp, 600f, 100000f })
        {
            _player.DebugSetRunSeconds(t);
            Assert.LessOrEqual(_player.forwardSpeed, PlayerTuning.MaxSpeedCap, "t=" + t + ": hiz tavani asmamali");
            Assert.AreEqual(1f, _player.Speed01, 1e-4f);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator Speed_AdvancesWhilePlaying_AndResetsOnRestart()
    {
        for (int i = 0; i < 30; i++) yield return null;
        Assert.Greater(_player.RunSeconds, 0.5f, "Playing iken kosu suresi ilerler");
        Assert.Greater(_player.forwardSpeed, PlayerTuning.MinSpeed);

        GameLogic.RestartRun();
        Assert.AreEqual(0f, _player.RunSeconds, 1e-6f);
        Assert.AreEqual(PlayerTuning.MinSpeed, _player.forwardSpeed, 1e-4f);
        Assert.AreEqual(0f, _player.Speed01, 1e-4f);
    }

    // ---- GameLogic.RestartRun ----

    [UnityTest]
    public IEnumerator RestartRun_FiresReset_ThenSetsPlaying()
    {
        GameLogic._gameState = GameLogic.GameState.RestartingHold;
        int resets = 0, playings = 0;
        GameLogic.GameState stateAtPlaying = GameLogic.GameState.ReadyToStart;
        Action onReset = () => resets++;
        Action onPlaying = () => { playings++; stateAtPlaying = GameLogic._gameState; };
        GameLogic.OnGameReset += onReset;
        GameLogic.Playing += onPlaying;
        try
        {
            GameLogic.RestartRun();
        }
        finally
        {
            GameLogic.OnGameReset -= onReset;
            GameLogic.Playing -= onPlaying;
        }

        Assert.AreEqual(1, resets);
        Assert.AreEqual(1, playings);
        Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        Assert.AreEqual(GameLogic.GameState.Playing, stateAtPlaying);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Tap_StartsGame_WhenReady_AndRestartsWhenRestartingHold()
    {
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        InputManager.Inject(InputCommand.Tap);
        Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "ReadyToStart + Tap -> Playing");

        GameLogic._gameState = GameLogic.GameState.RestartingHold;
        int resets = 0;
        Action onReset = () => resets++;
        GameLogic.OnGameReset += onReset;
        try
        {
            InputManager.Inject(InputCommand.Tap);
        }
        finally
        {
            GameLogic.OnGameReset -= onReset;
        }
        Assert.AreEqual(1, resets, "RestartingHold + Tap -> OnGameReset bir kez");
        Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);

        // Oynarken Tap hicbir sey sifirlamaz.
        resets = 0;
        GameLogic.OnGameReset += onReset;
        try
        {
            InputManager.Inject(InputCommand.Tap);
        }
        finally
        {
            GameLogic.OnGameReset -= onReset;
        }
        Assert.AreEqual(0, resets);
        yield return null;
    }

    // ---- InputManager ----

    [UnityTest]
    public IEnumerator InputManager_Inject_RaisesCommandIssuedAndLegacyEvents()
    {
        var commands = new List<InputCommand>();
        var legacy = new List<string>();
        Action<InputCommand> onCommand = c => commands.Add(c);
        Action<int> onArrow = d => legacy.Add("Arrow" + d);
        Action onJump = () => legacy.Add("Jump");
        Action onSlide = () => legacy.Add("Slide");
        Action onClick = () => legacy.Add("Click");

        // Durum Playing: oyun mantigi da tepki verir ama bu test yalniz yayilan komutlari ve eski olaylari sayar.
        GameLogic._gameState = GameLogic.GameState.Playing;
        InputManager.CommandIssued += onCommand;
        InputManager.ArrowClicked += onArrow;
        InputManager.OnJumpTriggered += onJump;
        InputManager.OnSlideTriggered += onSlide;
        InputManager.OnMouseClicked += onClick;
        try
        {
            InputManager.Inject(InputCommand.None);
            InputManager.Inject(InputCommand.LaneLeft);
            InputManager.Inject(InputCommand.LaneRight);
            InputManager.Inject(InputCommand.Jump);
            InputManager.Inject(InputCommand.Slide);
            InputManager.Inject(InputCommand.Tap);
        }
        finally
        {
            InputManager.CommandIssued -= onCommand;
            InputManager.ArrowClicked -= onArrow;
            InputManager.OnJumpTriggered -= onJump;
            InputManager.OnSlideTriggered -= onSlide;
            InputManager.OnMouseClicked -= onClick;
        }

        CollectionAssert.AreEqual(
            new[] { InputCommand.LaneLeft, InputCommand.LaneRight, InputCommand.Jump, InputCommand.Slide, InputCommand.Tap },
            commands, "None yayilmaz; digerleri CommandIssued ile");
        CollectionAssert.AreEqual(new[] { "Arrow-1", "Arrow1", "Jump", "Slide", "Click" }, legacy);
        yield return null;
    }

    // ---- CollisionDetection -> Hit ----

    private GameObject MakeObstacle()
    {
        var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
        o.tag = "Obstacle";
        return o;
    }

    [UnityTest]
    public IEnumerator Collision_WithObstacle_RaisesHitOnce_UnlessInvincible()
    {
        var detectorObject = new GameObject("TestCollisionDetection");
        detectorObject.AddComponent<CollisionDetection>();
        var obstacle = MakeObstacle();
        try
        {
            CollisionDetection.CheckInvincible = () => true;
            detectorObject.SendMessage("OnTriggerEnter", obstacle.GetComponent<Collider>());
            CollectionAssert.IsEmpty(_events, "Olumsuzken Hit yok");
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);

            CollisionDetection.CheckInvincible = null;
            detectorObject.SendMessage("OnTriggerEnter", obstacle.GetComponent<Collider>());
            CollectionAssert.AreEqual(new[] { "Hit" }, _events);
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(obstacle);
            UnityEngine.Object.DestroyImmediate(detectorObject);
        }
        yield return null;
    }
}
