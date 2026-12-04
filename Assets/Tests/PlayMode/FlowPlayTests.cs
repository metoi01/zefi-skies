using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Bendrunner;
using Bendrunner.Core.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Akici kontrol PlayMode olcumleri: gercek PlayerController + CharacterController, sabit kare 1/60.
// Serit yaniti 12/18/24 m/sn'de, cift kaydirma, ayni kare uygulama, ziplama tamponu, coyote, gecis surekliligi.
public class FlowPlayTests
{
    private const float Dt = 1f / 60f;
    private const float GroundY = 1f;

    private GameObject _playerObject, _controllerObject, _logicObject;
    private PlayerController _player;
    private readonly List<string> _events = new List<string>();
    private readonly Dictionary<string, int> _eventFrame = new Dictionary<string, int>();
    private Action _onJumped, _onLanded, _onSlid, _onSlideEnded;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        PlayerEvents.ClearAll();
        InputManager.InjectJumpHeld(false);
        InputManager.InjectPointerHeld(false);
        _events.Clear();
        _eventFrame.Clear();
        _onJumped = () => Record("Jumped");
        _onLanded = () => Record("Landed");
        _onSlid = () => Record("Slid");
        _onSlideEnded = () => Record("SlideEnded");
        PlayerEvents.Jumped += _onJumped;
        PlayerEvents.Landed += _onLanded;
        PlayerEvents.Slid += _onSlid;
        PlayerEvents.SlideEnded += _onSlideEnded;

        _playerObject = new GameObject("FlowPlayer");
        _playerObject.transform.position = new Vector3(0, GroundY, 0);
        _controllerObject = new GameObject("FlowPlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;
        _logicObject = new GameObject("FlowGameLogic");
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
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        UnityEngine.Object.DestroyImmediate(_logicObject);
        UnityEngine.Object.DestroyImmediate(_controllerObject);
        UnityEngine.Object.DestroyImmediate(_playerObject);
    }

    private void Record(string e)
    {
        _events.Add(e);
        _eventFrame[e] = Time.frameCount;
    }

    private Vector3 Pos => _playerObject.transform.position;
    private float Height => Pos.y - GroundY;

    private IEnumerator WaitUntil(Func<bool> condition, string what, int maxFrames = 300)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            if (condition()) yield break;
            yield return null;
        }
        Assert.Fail("Beklenen durum olusmadi: " + what);
    }

    // Hiza karsilik RunSeconds: ease-out egrinin tersi t = Ramp (1 - (1 - kesir)^(1 / us)); kesir = (v - Min) / (Max - Min).
    // (Eski smoothstep'te 18 m/sn = Ramp/2 idi; sekil degisince sabit varsayim yanlis hiz verir.)
    private static float RunSecondsFor(float speed)
    {
        if (speed <= PlayerTuning.MinSpeed) return 0f;
        if (speed >= PlayerTuning.MaxSpeedCap) return PlayerTuning.RampSeconds + 1f;
        double frac = (speed - PlayerTuning.MinSpeed) / (double)(PlayerTuning.MaxSpeedCap - PlayerTuning.MinSpeed);
        return (float)(PlayerTuning.RampSeconds * (1.0 - System.Math.Pow(1.0 - frac, 1.0 / PlayerTuning.SpeedEaseOutPower)));
    }

    // ---- Serit yaniti uc hizda ----

    [UnityTest]
    public IEnumerator SeritYaniti_UcHizda_Tutarli([Values(12f, 18f, 24f)] float speed)
    {
        _player.DebugSetRunSeconds(RunSecondsFor(speed));
        yield return null;
        Assert.AreEqual(speed, _player.forwardSpeed, 0.6f, "hiz ayari");

        float from = Pos.x, to = from + _player.laneDistance, dist = to - from;
        InputManager.Inject(InputCommand.LaneRight);
        float t = 0f, t50 = -1f, max = from, settle = 0f;
        for (int i = 0; i < 60; i++)
        {
            yield return null;
            t += Dt;
            if (t50 < 0f && Pos.x - from >= 0.5f * dist) t50 = t;
            max = Mathf.Max(max, Pos.x);
            if (Mathf.Abs(Pos.x - to) > 0.02f * dist) settle = t;
        }
        float os = (max - to) / dist;
        Debug.Log($"[flow-play] hiz={speed} t50={t50:F3} asma={os * 100f:F2}% yerlesme={settle:F3}");
        Assert.LessOrEqual(t50, 0.09f + 1e-4f, "yarisina varis");
        Assert.LessOrEqual(os, 0.06f, "asma");
        Assert.LessOrEqual(settle, 0.35f, "yerlesme");
        Assert.IsFalse(_player.IsLaneChanging, "yerlesti");
        Assert.AreEqual(2, _player.LaneTarget);
        Assert.AreEqual(1f, _player.LateralOffset01, 0.01f, "sag serit = +1");
    }

    // ---- Ayni kare ----

    [UnityTest]
    public IEnumerator Komut_AyniKarede_Uygulanir()
    {
        var order = typeof(InputManager).GetCustomAttribute<DefaultExecutionOrder>();
        Assert.IsNotNull(order, "InputManager calisma sirasi tanimli");
        int playerOrder = typeof(PlayerController).GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
        Assert.Less(order.order, playerOrder, "girdi oyuncudan once okunur");

        float x0 = Pos.x;
        InputManager.Inject(InputCommand.LaneLeft);
        Assert.AreEqual(0, _player.LaneTarget, "hedef Inject aninda degisti");
        Assert.IsTrue(_player.IsLaneChanging);
        yield return null;
        Assert.Less(Pos.x, x0 - 0.05f, "ilk karede hareket basladi");
        Assert.Less(_player.LateralVelocity, -1f);
        Assert.Less(_player.LateralOffset01, 0f);
    }

    // ---- Cift kaydirma ----

    [UnityTest]
    public IEnumerator CiftKaydirma_IkiSerit_Monoton_YarimSaniyede()
    {
        // Sol seride yerles.
        InputManager.Inject(InputCommand.LaneLeft);
        yield return WaitUntil(() => !_player.IsLaneChanging, "sol seride yerlesme", 120);
        Assert.AreEqual(0, _player.LaneTarget);
        float from = Pos.x, to = from + 2f * _player.laneDistance, dist = to - from;

        var lanes = new List<int>();
        Action<int> onLane = l => lanes.Add(l);
        PlayerEvents.LaneChanged += onLane;
        InputManager.Inject(InputCommand.LaneRight);
        yield return null;
        InputManager.Inject(InputCommand.LaneRight); // ilk hareket suruyorken (kuyruga)
        PlayerEvents.LaneChanged -= onLane;
        CollectionAssert.AreEqual(new[] { 1, 2 }, lanes, "olaylar komut aninda, varis seridiyle");
        Assert.AreEqual(2, _player.LaneTarget);
        float t = Dt, prev = Pos.x, arrive = -1f;
        for (int i = 0; i < 60; i++)
        {
            yield return null;
            t += Dt;
            if (arrive < 0f)
            {
                Assert.GreaterOrEqual(Pos.x, prev - 1e-4f, "varisa kadar geri gitmez");
                if (Mathf.Abs(Pos.x - to) <= 0.02f * dist) arrive = t;
            }
            prev = Pos.x;
        }
        Debug.Log($"[flow-play] cift kaydirma varis={arrive:F3}");
        Assert.Greater(arrive, 0f);
        Assert.LessOrEqual(arrive, 0.5f);
    }

    // ---- Ziplama tamponu ----

    // Mutasyon: tamponu sil (Buffer -> Reject) -> inince ziplamaz, kirilir.
    [UnityTest]
    public IEnumerator ZiplamaTamponu_InisOncesiBasis_InisKaresindeZiplar()
    {
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player._verticalVelocity < 0f && Height < PlayerTuning.JumpBufferHeight - 0.1f, "inise yakin");
        Assert.Greater(Height, 0.02f, "hala havada");
        _events.Clear();

        InputManager.Inject(InputCommand.Jump);
        Assert.IsTrue(_player.IsJumpBuffered, "tampona alindi");
        CollectionAssert.IsEmpty(_events, "havada hemen ziplamaz");

        yield return WaitUntil(() => _events.Contains("Landed"), "Landed", 60);
        CollectionAssert.AreEqual(new[] { "Landed", "Jumped" }, _events, "iner inmez ziplar");
        Assert.AreEqual(_eventFrame["Landed"], _eventFrame["Jumped"], "ayni karede");
        Assert.Greater(_player._verticalVelocity, 0f);
        Assert.IsFalse(_player.IsJumpBuffered);
    }

    [UnityTest]
    public IEnumerator ZiplamaTamponu_ZemineUzakBasis_YokSayilir()
    {
        InputManager.Inject(InputCommand.Jump);
        yield return WaitUntil(() => _player._verticalVelocity < 0f && Height > PlayerTuning.JumpBufferHeight + 0.2f, "tepeden dusus");
        _events.Clear();
        InputManager.Inject(InputCommand.Jump);
        Assert.IsFalse(_player.IsJumpBuffered);
        yield return WaitUntil(() => _events.Contains("Landed"), "Landed", 120);
        for (int i = 0; i < 3; i++) yield return null;
        CollectionAssert.AreEqual(new[] { "Landed" }, _events, "yuksekteki basis inince ziplatmaz");
    }

    // ---- Coyote ----

    private GameObject MakeLedge()
    {
        var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ledge.name = "FlowLedge";
        ledge.transform.position = new Vector3(0f, 2.5f, -5f); // ust yuzey y=3, z -10..0
        ledge.transform.localScale = new Vector3(6f, 1f, 10f);
        var cc = _playerObject.GetComponent<CharacterController>();
        cc.enabled = false;
        _playerObject.transform.position = new Vector3(0f, 3.05f, -4f);
        cc.enabled = true;
        Physics.SyncTransforms();
        return ledge;
    }

    [UnityTest]
    public IEnumerator Coyote_KenardanKisaDusus_ZiplamaCalisir()
    {
        var ledge = MakeLedge();
        try
        {
            yield return WaitUntil(() => Pos.z > 0.6f && Pos.y < 2.97f, "kenardan dusus basladi", 120);
            Assert.Greater(Pos.y, 3f - PlayerTuning.CoyoteDrop + 0.02f, "dusus coyote icinde");
            _events.Clear();
            InputManager.Inject(InputCommand.Jump);
            CollectionAssert.AreEqual(new[] { "Jumped" }, _events, "coyote: hemen ziplar");
            Assert.Greater(_player._verticalVelocity, 0f);
        }
        finally { UnityEngine.Object.DestroyImmediate(ledge); }
    }

    [UnityTest]
    public IEnumerator Coyote_UzunDusus_ZiplamaYok()
    {
        var ledge = MakeLedge();
        try
        {
            yield return WaitUntil(() => Pos.z > 0.6f && Pos.y < 3f - PlayerTuning.CoyoteDrop - 0.15f, "uzun dusus", 120);
            Assert.Greater(Height, PlayerTuning.JumpBufferHeight, "tampon bolgesinin ustunde");
            _events.Clear();
            InputManager.Inject(InputCommand.Jump);
            CollectionAssert.DoesNotContain(_events, "Jumped");
            Assert.IsFalse(_player.IsJumpBuffered);
        }
        finally { UnityEngine.Object.DestroyImmediate(ledge); }
    }

    // ---- Egilme tamponu: egilirken yeniden egilme sureyi tazeler (kalkip cokme yok) ----

    [UnityTest]
    public IEnumerator Egilirken_YenidenEgilme_SureyiTazeler()
    {
        InputManager.Inject(InputCommand.Slide);
        int half = Mathf.RoundToInt(PlayerTuning.SlideSeconds * 0.7f / Dt);
        for (int i = 0; i < half; i++) yield return null;
        Assert.IsTrue(_player.IsSliding);
        InputManager.Inject(InputCommand.Slide);
        int frames = 0;
        while (_player.IsSliding && frames < 200) { yield return null; frames++; }
        float after = frames * Dt;
        Assert.GreaterOrEqual(after, PlayerTuning.SlideSeconds - 2 * Dt, "ikinci basistan itibaren tam sure");
        Assert.Less(after, PlayerTuning.SlideSeconds + 3 * Dt);
        CollectionAssert.AreEqual(new[] { "Slid", "SlideEnded" }, _events, "tek egilme (kalkip yeniden cokme yok)");
    }

    // ---- ReducedMotion: yalniz gorsel (kamera on payi) azalir; kontrol fizigi ayni ----

    [UnityTest]
    public IEnumerator ReducedMotion_KameraOnPayiKapanir_KontrolAyni()
    {
        var camGo = new GameObject("FlowCam");
        camGo.transform.position = new Vector3(0f, 5f, -8f);
        var follow = camGo.AddComponent<CameraFollow>();
        follow.target = _playerObject.transform;
        follow.lane = _player;
        follow.followX = 0.75f;
        follow.groundY = GroundY;
        try
        {
            yield return null; // Start
            var xs = new float[2];
            var leads = new float[2];
            for (int pass = 0; pass < 2; pass++)
            {
                MotionSettings.Set(pass == 1, false);
                InputManager.Inject(pass == 0 ? InputCommand.LaneRight : InputCommand.LaneLeft);
                float start = Pos.x;
                float maxLead = 0f;
                for (int i = 0; i < 6; i++)
                {
                    yield return null;
                    maxLead = Mathf.Max(maxLead, Mathf.Abs(follow.Lead));
                }
                xs[pass] = Mathf.Abs(Pos.x - start);
                leads[pass] = maxLead;
                yield return WaitUntil(() => !_player.IsLaneChanging, "yerlesme", 120);
            }
            Debug.Log($"[flow-play] on pay normal={leads[0]:F3} azaltilmis={leads[1]:F3}; 6 karede yol {xs[0]:F3} / {xs[1]:F3}");
            Assert.Greater(leads[0], 0.2f, "normalde kamera onden gider");
            Assert.AreEqual(0f, leads[1], 1e-6f, "hareketi azalt: on pay yok");
            Assert.AreEqual(xs[0], xs[1], 0.01f, "kontrol fizigi ayni (float payi)");
        }
        finally
        {
            MotionSettings.ResetCache();
            UnityEngine.Object.DestroyImmediate(camGo);
        }
    }

    // ---- Gecis surekliligi: egil -> zipla -> havada egil (dalis) -> inis egilme -> zipla ----

    [UnityTest]
    public IEnumerator Gecisler_KonumVeHizSicramaz()
    {
        float maxDv = (Mathf.Abs(Physics.gravity.y) + PlayerTuning.SlideDiveAccel) * Dt + 1e-3f;
        float maxDy = (PlayerTuning.SlideDiveSpeed + 2f) * Dt;
        float maxDz = PlayerTuning.MaxSpeedCap * Dt * 1.05f;
        Vector3 prevPos = Pos;
        float prevV = _player._verticalVelocity;
        int checkedFrames = 0;
        int seen = 0;

        // Her kare: konum sicramasi yok; dikey hiz yalniz ziplama/inis olayinin oldugu adimda ani degisebilir.
        IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
                bool impulse = false;
                for (int j = seen; j < _events.Count; j++)
                    if (_events[j] == "Jumped" || _events[j] == "Landed") impulse = true;
                seen = _events.Count;
                Vector3 p = Pos;
                Assert.LessOrEqual(Mathf.Abs(p.y - prevPos.y), maxDy, "dikey konum sicramasi (kare " + Time.frameCount + ")");
                Assert.LessOrEqual(Mathf.Abs(p.x - prevPos.x), 1e-3f, "yanal kayma yok");
                Assert.LessOrEqual(p.z - prevPos.z, maxDz, "ileri sicrama yok");
                if (!impulse)
                    Assert.LessOrEqual(Mathf.Abs(_player._verticalVelocity - prevV), maxDv,
                        "dikey hiz sicramasi (kare " + Time.frameCount + ", olaylar " + string.Join(",", _events) + ")");
                prevPos = p;
                prevV = _player._verticalVelocity;
                checkedFrames++;
            }
        }

        InputManager.Inject(InputCommand.Slide);
        yield return Frames(5);
        Assert.IsTrue(_player.IsSliding);
        InputManager.Inject(InputCommand.Jump);   // egilme iptal + zipla (ayaklar yerinde: yukseklik degisimi konum sicratmaz)
        Assert.AreEqual(GroundY, Pos.y, 1e-3f);
        yield return Frames(8);
        Assert.Greater(Height, 0.3f);
        InputManager.Inject(InputCommand.Slide);  // havada: dalis (surekli ivme)
        int guard = 0;
        while (!_player.IsSliding && guard++ < 60) yield return Frames(1);
        Assert.IsTrue(_player.IsSliding, "inince egildi");
        yield return Frames(3);
        InputManager.Inject(InputCommand.Jump);
        yield return Frames(10);
        Assert.Greater(checkedFrames, 20);
        Assert.Contains("Slid", _events);
    }
}
