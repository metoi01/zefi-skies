using System.Collections;
using System.Reflection;
using Bendrunner;
using Bendrunner.Audio;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// HISS A efekt tarafi: takla artillari (en cok 4), havuz sabit (GC yok), ReducedMotion, yarida tutma, abonelik.
// Sahne yuklenmez; oyuncu/kamera/rig kodla kurulur, zaman elle (Advance/Tick 1/60). WaitForEndOfFrame YOK.
public class PufoFeelVfxTests
{
    private const float Dt = 1f / 60f;
    private GameObject _root;
    private Camera _cam;
    private Transform _player;
    private PufoRig _rig;
    private VfxDirector _vfx;
    private CameraJuice _juice;
    private float _speed = 15f;
    private float _y, _vy;
    private bool _air;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        MotionSettings.Set(false, false);
        _root = new GameObject("FeelVfxRoot");
        var camGo = new GameObject("FeelVfxCam", typeof(Camera));
        camGo.transform.SetParent(_root.transform, false);
        _cam = camGo.GetComponent<Camera>();
        _cam.fieldOfView = 60f;
        _player = new GameObject("FeelVfxPlayer").transform;
        _player.SetParent(_root.transform, false);
        _player.position = new Vector3(0f, 0f, 4f);
        _rig = PufoFactory.Create(_player);
        _rig.RunSpeed01 = 1f;
        _cam.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
        _cam.transform.position = _player.position + new Vector3(0f, 5f, -8f);
        _vfx = VfxDirector.Install(_root, _player, _cam);
        _vfx.AutoTick = false;
        _juice = _cam.GetComponent<CameraJuice>();
        _juice.AutoTick = false;
        _y = 0f; _vy = 0f; _air = false;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
        PlayerEvents.ClearAll();
        MotionSettings.ResetCache();
    }

    private void Jump(float v0 = 6f)
    {
        _vy = v0; _air = true;
        PlayerEvents.RaiseJumped();
    }

    // Bir kare: oyuncu ilerler (balistik dikey), inince Landed; kamera izler; rig, kamera hissi ve efektler ilerler.
    private void Frame()
    {
        if (_air)
        {
            _vy -= 9.81f * Dt;
            _y += _vy * Dt;
            if (_y <= 0f) { _y = 0f; _vy = 0f; _air = false; _player.position = new Vector3(0f, 0f, _player.position.z); PlayerEvents.RaiseLanded(); }
        }
        _player.position = new Vector3(0f, _y, _player.position.z + _speed * Dt);
        _cam.transform.position = new Vector3(0f, 5f, _player.position.z - 8f);
        _rig.Advance(Dt);
        _juice.Tick(Dt);
        _vfx.Tick(Dt);
    }

    private void Frames(int n) { for (int i = 0; i < n; i++) Frame(); }

    [Test]
    public void Director_FindsRigUnderPlayer()
    {
        Assert.AreSame(_rig, _vfx.Rig);
    }

    [Test]
    public void Flip_LeavesAfterimages_AtMostFour()
    {
        Frames(30);
        Jump();
        int max = 0;
        for (int i = 0; i < 90; i++) { Frame(); max = Mathf.Max(max, _vfx.Pool.ActiveOfTag(VfxTag.Afterimage)); }
        Assert.Greater(max, 1, "takla artillari var");
        Assert.LessOrEqual(max, VfxTuning.AfterimageMax);
    }

    [Test]
    public void ThreeThousandFrames_AfterimagesCapped_PoolConstant()
    {
        Frames(30);
        int created = QuadPool.TotalCreated;
        long mem0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        int maxAfter = 0, nanFrame = -1;
        for (int i = 0; i < 3000; i++)
        {
            if (!_air && i % 90 == 0) { _rig.JumpPower01 = (i / 90) % 2; Jump(); }
            if (!_air && i % 90 == 60) PlayerEvents.RaiseSlid();
            if (i % 90 == 80) PlayerEvents.RaiseSlideEnded();
            Frame();
            // dongude Assert yok: NUnit kutulama/metin ayirmasi olcumu bozmasin
            maxAfter = Mathf.Max(maxAfter, _vfx.Pool.ActiveOfTag(VfxTag.Afterimage));
            if (nanFrame < 0 && float.IsNaN(_rig.S)) nanFrame = i;
        }
        Assert.LessOrEqual(maxAfter, VfxTuning.AfterimageMax, "artil en cok 4");
        Assert.AreEqual(-1, nanFrame, "NaN yok");
        Assert.Greater(maxAfter, 1);
        Assert.AreEqual(created, QuadPool.TotalCreated, "yeni quad yok");
        long grown = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - mem0;
        Assert.Less(grown, 256 * 1024, "yonetilen bellek buyumesi: " + grown + " B");
    }

    [Test]
    public void Landing_DustAndCameraDipGrowWithFallSpeed()
    {
        Frames(30);
        Jump(3f);
        float softDip = 0f;
        int softDust = LandingDust();
        for (int i = 0; i < 30; i++) { Frame(); softDip = Mathf.Max(softDip, _juice.DipOffset); }
        Frames(300);
        Jump(10f);
        int hardDust = LandingDust();
        float hardDip = 0f;
        for (int i = 0; i < 30; i++) { Frame(); hardDip = Mathf.Max(hardDip, _juice.DipOffset); }
        Assert.Greater(softDip, 0.02f);
        Assert.Greater(hardDip, softDip * 1.5f, "sert iniste kamera daha cok iner");
        Assert.Greater(hardDust, softDust, "sert iniste daha cok toz");
    }

    // Inis karesinde yeni uretilen toz (onceki karelerden kalanlar sayilmaz).
    private int LandingDust()
    {
        int made = 0;
        while (_air)
        {
            int before = _vfx.Pool.ActiveOfTag(VfxTag.Dust);
            Frame();
            if (!_air) made = _vfx.Pool.ActiveOfTag(VfxTag.Dust) - before;
        }
        return made;
    }

    [Test]
    public void Slide_CameraCrouchesAboutThirtyCm_ThenReturns()
    {
        Frames(30);
        PlayerEvents.RaiseSlid();
        Frames(60);
        Assert.AreEqual(VfxTuning.SlideCrouch, _juice.CrouchOffset, 0.03f);
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust), "Kayma tozu kaldirildi (Pufo cevresinde kare/nokta yok)");
        PlayerEvents.RaiseSlideEnded();
        Frames(90);
        Assert.AreEqual(0f, _juice.CrouchOffset, 0.01f);
    }

    [Test]
    public void ReducedMotion_NoBigMotion_NoDust_NoAfterimage_NoCamera()
    {
        _rig.ReducedMotion = true;
        _vfx.ReducedMotion = true;
        Frames(10);
        for (int k = 0; k < 2; k++)
        {
            Jump(8f);
            while (_air) { Frame(); AssertStill(); }
            PlayerEvents.RaiseSlid();
            for (int i = 0; i < 60; i++) { Frame(); AssertStill(); }
            PlayerEvents.RaiseSlideEnded();
            for (int i = 0; i < 30; i++) { Frame(); AssertStill(); }
        }
    }

    private void AssertStill()
    {
        // Kayma hareketi azaltta da tek, sabit basik alcak pozla okunur (donus/yay yok)
        float s0 = _rig.State == PufoState.Slide ? PufoTuning.SlideReducedS : 0f;
        Assert.AreEqual(s0, _rig.S, 1e-6f, "s sabit");
        Assert.AreEqual(1f, _rig.StretchZ, 1e-6f, "uzama yok");
        Assert.AreEqual(PufoMath.BodyScale(s0, 1f, 1f), _rig.Body.localScale);
        Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f, "donus yok");
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust), "toz yok");
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Afterimage), "artil yok");
        Assert.AreEqual(0f, _juice.CrouchOffset, 1e-6f, "kamera cokmesi yok");
        Assert.AreEqual(0f, _juice.DipOffset, 1e-6f, "kamera durtusu yok");
        Assert.AreEqual(0f, _juice.Pitch, 1e-6f);
    }

    [Test]
    public void MidFlightGrab_SlideDuringJump_NoNaN_NoJumpInScaleOrRotation()
    {
        // Olcut "dogal adim": ayni ziplama yarida tutma olmadan en buyuk kare adimi; tutmali kosu bunu asmamali.
        Frames(30);
        Vector2 natural = JumpDeltas(false);
        Frames(120);
        Vector2 grabbed = JumpDeltas(true);
        Assert.Less(grabbed.x, natural.x * 1.5f + 0.02f, "olcek sicramaz: " + grabbed.x + " / " + natural.x);
        Assert.Less(grabbed.y, natural.y * 1.5f + 2f, "donus sicramaz: " + grabbed.y + " / " + natural.y);
    }

    // (en buyuk kare olcek adimi, en buyuk kare donus adimi derece)
    private Vector2 JumpDeltas(bool grab)
    {
        Jump();
        Vector3 prevScale = _rig.Body.localScale;
        Quaternion prevRot = _rig.Body.localRotation;
        var max = Vector2.zero;
        for (int i = 0; i < 120; i++)
        {
            if (grab && (i == 1 || i == 20)) PlayerEvents.RaiseSlid();   // hazirlik sirasinda ve havada
            if (grab && i == 3) PlayerEvents.RaiseSlideEnded();
            Frame();
            Vector3 s = _rig.Body.localScale;
            Quaternion r = _rig.Body.localRotation;
            Assert.IsFalse(float.IsNaN(s.x) || float.IsNaN(s.y) || float.IsNaN(r.x), "NaN, kare " + i);
            max.x = Mathf.Max(max.x, (s - prevScale).magnitude);
            max.y = Mathf.Max(max.y, Quaternion.Angle(prevRot, r));
            prevScale = s; prevRot = r;
        }
        if (grab && _rig.State == PufoState.Slide) PlayerEvents.RaiseSlideEnded();
        return max;
    }

    // ------------------------------------------------------------------ Abonelik

    private static int Count(string ev)
    {
        var f = typeof(PlayerEvents).GetField(ev, BindingFlags.Static | BindingFlags.NonPublic);
        var d = f.GetValue(null) as System.Delegate;
        return d == null ? 0 : d.GetInvocationList().Length;
    }

    [UnityTest]
    public IEnumerator NoSubscriptionLeak_CameraJuiceAudioAndRig()
    {
        string[] evs = { "Jumped", "Landed", "Slid", "SlideEnded", "Hit", "LaneChanged" };
        var before = new int[evs.Length];
        for (int i = 0; i < evs.Length; i++) before[i] = Count(evs[i]);

        var go = new GameObject("FeelLeak", typeof(Camera));
        go.AddComponent<CameraJuice>();
        go.AddComponent<AudioDirector>();
        PufoFactory.Create(go.transform);
        for (int k = 0; k < 3; k++) { go.SetActive(false); go.SetActive(true); }
        Object.Destroy(go);
        yield return null;
        for (int i = 0; i < evs.Length; i++) Assert.AreEqual(before[i], Count(evs[i]), evs[i] + " sizinti yok");
        Assert.DoesNotThrow(() => { PlayerEvents.RaiseLanded(); PlayerEvents.RaiseSlid(); PlayerEvents.RaiseSlideEnded(); });
    }

    [Test]
    public void Audio_Landing_PlaysLowThud()
    {
        var go = new GameObject("FeelAudio");
        var a = go.AddComponent<AudioDirector>();
        a.Build();
        int n = a.PlayedCount;
        PlayerEvents.RaiseLanded();
        Assert.AreEqual(n + 1, a.PlayedCount, "inis sesi");
        Assert.AreEqual(AudioDirector.LandPitch, a.LastPitch, 1e-4f);
        Object.DestroyImmediate(go);
    }
}
