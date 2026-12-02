using System.Collections;
using System.Reflection;
using Bendrunner;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Pufo canlilik testleri (yatis, takla, yuvarlanma, puf, golge, bekleme). Sahne yuklenmez; zaman Advance(1/60) ile.
public class PufoJuiceTests
{
    private const float Dt = 1f / 60f;
    private GameObject _root;
    private PufoRig _rig;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        _root = new GameObject("PufoJuiceRoot");
        _rig = PufoFactory.Create(_root.transform);
        _rig.RunSpeed01 = 0f;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
    }

    private void Run(float seconds)
    {
        int n = Mathf.CeilToInt(seconds / Dt);
        for (int i = 0; i < n; i++) _rig.Advance(Dt);
    }

    private Transform Find(string name)
    {
        foreach (var t in _rig.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    // Govdenin yukari ekseninin (Y-Z duzleminde) acisi: pitch donusu, 360 sarmasiyla.
    private float PitchAngle()
    {
        Vector3 up = _rig.transform.InverseTransformDirection(_rig.Body.up);
        return Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg;
    }

    // Govdenin tepesi ile tabani arasi yatay kayma (+: saga yatik).
    private float LeanX()
    {
        return _rig.Body.TransformPoint(new Vector3(0f, 1.0f, 0f)).x - _rig.Body.TransformPoint(new Vector3(0f, 0.1f, 0f)).x;
    }

    // Frame frame ilerlet; pitch'in toplam (acilmis) degisimini dondur.
    private float RunTracking(float seconds)
    {
        float prev = PitchAngle(), total = 0f;
        int n = Mathf.CeilToInt(seconds / Dt);
        for (int i = 0; i < n; i++)
        {
            _rig.Advance(Dt);
            float a = PitchAngle();
            total += Mathf.DeltaAngle(prev, a);
            prev = a;
        }
        return total;
    }

    // ------------------------------------------------------------------ Yatis

    [TestCase(2, 1f)]
    [TestCase(0, -1f)]
    public void LaneChanged_BanksTowardTravelThenReturnsToZero(int lane, float sign)
    {
        PlayerEvents.RaiseLaneChanged(lane); // 1 -> lane
        float peak = 0f;
        for (int i = 0; i < 40; i++)
        {
            _rig.Advance(Dt);
            if (Mathf.Abs(LeanX()) > Mathf.Abs(peak)) peak = LeanX();
        }
        Assert.Greater(peak * sign, 0.12f, "govde hareket yonune yatmali");
        Run(2f);
        Assert.AreEqual(0f, LeanX(), 0.01f, "yay geri toplar");
        Assert.AreEqual(0f, Mathf.DeltaAngle(_rig.Body.localEulerAngles.z, 0f), 0.5f);
    }

    [Test]
    public void LaneChanged_TwoLanesBanksMoreThanOne()
    {
        PlayerEvents.RaiseLaneChanged(2);
        float one = 0f;
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); one = Mathf.Max(one, Mathf.Abs(LeanX())); }
        Run(2f);
        PlayerEvents.RaiseLaneChanged(0); // 2 -> 0: iki serit
        float two = 0f;
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); two = Mathf.Max(two, Mathf.Abs(LeanX())); }
        Assert.Greater(two, one * 1.1f);
    }

    [Test]
    public void LaneChanged_YawsTowardTravelAndTuftSwingsBehind()
    {
        Run(1f);
        PlayerEvents.RaiseLaneChanged(2);
        float maxYaw = 0f;
        for (int i = 0; i < 20; i++) { _rig.Advance(Dt); maxYaw = Mathf.Max(maxYaw, Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.y)); }
        Assert.Greater(maxYaw, 2f, "saga giderken +yaw");
    }

    // ------------------------------------------------------------------ Takla

    [Test]
    public void Jumped_FlipsOneForwardTurnAndLandsUpright()
    {
        PlayerEvents.RaiseJumped();
        float total = RunTracking(0.9f);
        Assert.Greater(total, 330f, "ileri takla: pitch + yonunde bir tur");
        PlayerEvents.RaiseLanded();
        total += RunTracking(1.5f);
        Assert.AreEqual(360f, total, 8f, "tek tur");
        Assert.AreEqual(0f, Mathf.DeltaAngle(PitchAngle(), 0f), 2f, "iniste mod 360 dik");
    }

    [Test]
    public void Jumped_WithJumpPower_DoesDoubleFlip()
    {
        _rig.JumpPower01 = 1f;
        PlayerEvents.RaiseJumped();
        float total = RunTracking(1.2f);
        PlayerEvents.RaiseLanded();
        total += RunTracking(1.5f);
        Assert.AreEqual(720f, total, 10f);
    }

    [Test]
    public void Landed_DuringHalfFlip_FinishesTurnForwardWithoutRewinding()
    {
        PlayerEvents.RaiseJumped();
        float total = RunTracking(0.08f); // takla yarim
        Assert.Greater(total, 20f);
        PlayerEvents.RaiseLanded();
        float prev = PitchAngle();
        for (int i = 0; i < 90; i++)
        {
            _rig.Advance(Dt);
            float a = PitchAngle();
            Assert.Greater(Mathf.DeltaAngle(prev, a), -35f, "geri sarma gorunmemeli");
            prev = a;
        }
        Assert.AreEqual(0f, Mathf.DeltaAngle(PitchAngle(), 0f), 2f);
    }

    // ------------------------------------------------------------------ Yuvarlanma

    // Kayma animasyonu: hazirlik -> one dalis (karin ustu, ~80 derece) -> kisa yoldan geri dogrulma.
    [Test]
    public void Slid_DivesForwardOntoBelly_ThenSlideEndedStandsBackUp()
    {
        PlayerEvents.RaiseSlid();
        float prev = 0f, total = 0f;
        for (int i = 0; i < 40; i++)
        {
            _rig.Advance(Dt);
            float d = Mathf.DeltaAngle(prev, _rig.RollAngle);
            Assert.Less(Mathf.Abs(d), 25f, "kare basina donus sinirli");
            total += d;
            prev = _rig.RollAngle;
        }
        Assert.AreEqual(PufoTuning.SlidePoseDeg, total, 10f, "one devrildi");
        Assert.Less(Mathf.Abs(_rig.Body.up.y), 0.25f, "karin ustu: uzun eksen yatay");
        PlayerEvents.RaiseSlideEnded();
        float back = 0f;
        prev = _rig.RollAngle;
        for (int i = 0; i < 90; i++)
        {
            _rig.Advance(Dt);
            back += Mathf.DeltaAngle(prev, _rig.RollAngle);
            prev = _rig.RollAngle;
        }
        Assert.AreEqual(-PufoTuning.SlidePoseDeg, back, 10f, "kisa yoldan geri dogrulma (tam tur yok)");
        Assert.AreEqual(0f, Mathf.DeltaAngle(PitchAngle(), 0f), 2f, "dikles");
        Assert.AreEqual(PufoState.Run, _rig.State);
    }

    [Test]
    public void Slide_EyesOpenAndBodyLongAlongMotionFlatVertically()
    {
        PlayerEvents.RaiseSlid();
        Run(0.8f);
        Assert.AreEqual(1.05f, Find("EyeL").localScale.y, 0.03f, "karin ustu: nokta gozler acik");
        Assert.IsTrue(Find("Pupil").gameObject.activeSelf, "nokta goz (cizgi/ark degil)");
        Vector3 s = _rig.Body.localScale;
        Assert.That(s.y, Is.InRange(1.25f, 1.3f + 1e-3f), "boyca uzun ama tavanli (y <= 1,3)");
        Assert.LessOrEqual(Mathf.Max(s.x, s.z), 0.9f, "kesit ince (x, z)");
        Assert.LessOrEqual(s.x, 1.15f + 0.01f, "genislik en cok ~1,15");
    }

    [Test]
    public void Roll_BodyNeverSinksBelowTheGround()
    {
        PlayerEvents.RaiseSlid();
        Transform torso = Find("Torso");
        Vector3 ext = torso.GetComponent<MeshFilter>().sharedMesh.bounds.extents;
        float minY = float.MaxValue;
        for (int i = 0; i < 90; i++)
        {
            _rig.Advance(Dt);
            Vector3 n = torso.InverseTransformDirection(Vector3.up);
            Vector3 half = Vector3.Scale(ext, torso.lossyScale); // elipsoit yari eksenleri
            float support = Mathf.Sqrt(Mathf.Pow(half.x * n.x, 2) + Mathf.Pow(half.y * n.y, 2) + Mathf.Pow(half.z * n.z, 2));
            minY = Mathf.Min(minY, torso.position.y - support);
        }
        Assert.Greater(minY, 0.03f, "yuvarlanirken zeminin altina girmemeli");
    }

    // ------------------------------------------------------------------ ReducedMotion

    [Test]
    public void ReducedMotion_NoRotationsAtAll()
    {
        _rig.ReducedMotion = true;
        _rig.RunSpeed01 = 1f;
        PlayerEvents.RaiseLaneChanged(2);
        PlayerEvents.RaiseJumped();
        for (int i = 0; i < 90; i++) { _rig.Advance(Dt); AssertNoRotation(); }
        PlayerEvents.RaiseLanded();
        PlayerEvents.RaiseLaneChanged(0);
        for (int i = 0; i < 90; i++) { _rig.Advance(Dt); AssertNoRotation(); }
        _rig.Cheer();
        for (int i = 0; i < 120; i++) { _rig.Advance(Dt); AssertNoRotation(); }
        PlayerEvents.RaiseHit();
        for (int i = 0; i < 120; i++) { _rig.Advance(Dt); AssertNoRotation(); }
    }

    private void AssertNoRotation()
    {
        Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f);
        Assert.Less(Quaternion.Angle(Find("FootL").localRotation, Quaternion.Euler(90f, 0f, 0f)), 0.01f);
    }

    [Test]
    public void ReducedMotion_SlideKeepsOnlyTheStaticFlatPose()
    {
        _rig.ReducedMotion = true;
        PlayerEvents.RaiseSlid();
        for (int i = 0; i < 90; i++)
        {
            _rig.Advance(Dt);
            Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f, "yuvarlanma yok, sabit poz");
            Assert.AreEqual(1f + PufoTuning.SlideReducedS, _rig.Body.localScale.y, 1e-3f, "basik alcak");
        }
    }

    [Test]
    public void ReducedMotion_SwitchedOnMidFlip_SnapsUpright()
    {
        PlayerEvents.RaiseJumped();
        Run(0.1f);
        _rig.ReducedMotion = true;
        _rig.Advance(Dt);
        Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f);
    }

    // ------------------------------------------------------------------ Carpma

    [Test]
    public void Hit_FlopsToTheSideFacingBackAndStaysSticky()
    {
        PlayerEvents.RaiseLaneChanged(2); // son hareket sag
        Run(1f);
        PlayerEvents.RaiseHit();
        Run(2f);
        Assert.AreEqual(PufoState.Hit, _rig.State);
        Assert.Greater(Mathf.Abs(LeanX()), 0.2f, "yan yatmis (basik govde: kisa tepe)");
        Assert.Less(_rig.Body.forward.z, -0.5f, "yarim tur: yuzu kameraya doner");

        // yapiskan: baska olaylar durumu degistirmez
        PlayerEvents.RaiseJumped();
        PlayerEvents.RaiseSlid();
        PlayerEvents.RaiseSlideEnded();
        PlayerEvents.RaiseLanded();
        PlayerEvents.RaiseLaneChanged(0);
        Run(0.5f);
        Assert.AreEqual(PufoState.Hit, _rig.State);
        Assert.Greater(Mathf.Abs(LeanX()), 0.2f);
    }

    [Test]
    public void Hit_ThenRunState_StandsBackUp()
    {
        PlayerEvents.RaiseHit();
        Run(1.5f);
        _rig.SetState(PufoState.Run);
        Run(2f);
        Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 2f);
    }

    // ------------------------------------------------------------------ Hacim

    [Test]
    public void VolumeIsConservedThroughFlipRollAndHit()
    {
        PlayerEvents.RaiseJumped();
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); AssertVolume(); }
        PlayerEvents.RaiseSlid();
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); AssertVolume(false); }
        PlayerEvents.RaiseSlideEnded();
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); AssertVolume(false); }
        Run(1.5f);
        PlayerEvents.RaiseHit();
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); AssertVolume(); }
    }

    // round: x == z (egilmede z, hareket ekseninde uzar; hacim yine 1)
    private void AssertVolume(bool round = true)
    {
        Vector3 s = _rig.Body.localScale;
        Assert.AreEqual(1f, s.y * s.x * s.z, 1e-3f);
        if (round) Assert.AreEqual(s.x, s.z, 1e-4f);
    }

    // ------------------------------------------------------------------ Kosu

    [Test]
    public void Run_SwaysSideToSideAndLeansForwardWithSpeed()
    {
        _rig.RunSpeed01 = 1f;
        PlayerEvents.RaiseLanded();
        Run(1.5f);
        float maxZ = 0f, minZ = 0f;
        for (int i = 0; i < 120; i++)
        {
            _rig.Advance(Dt);
            float z = Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.z);
            maxZ = Mathf.Max(maxZ, z); minZ = Mathf.Min(minZ, z);
        }
        Assert.Greater(maxZ, 1.5f);
        Assert.Less(minZ, -1.5f);
        Assert.Less(maxZ, 6f);
        float lean = Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.x);
        Assert.AreEqual(10f, lean, 2.5f, "hiz 1: ~10 derece one egilme");

        _rig.RunSpeed01 = 0.3f;
        Run(1f);
        Assert.Less(Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.x), lean - 3f);
    }

    [Test]
    public void Run_TuftStreamsBackwardWithSpeed()
    {
        PlayerEvents.RaiseLanded();
        Run(1.5f);
        float z0 = Find("Tuft").localPosition.z;
        _rig.RunSpeed01 = 1f;
        Run(1.5f);
        float sum = 0f;
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); sum += Find("Tuft").localPosition.z; }
        Assert.Less(sum / 60f, z0 - 0.05f, "rüzgarla geriye");
    }

    // ------------------------------------------------------------------ Bekleme

    [Test]
    public void Idle_BreathesLooksAroundAndHopsOccasionally()
    {
        float minY = float.MaxValue, maxY = float.MinValue, maxGaze = 0f, maxHop = 0f;
        float eyeRest = Find("EyeL").localPosition.x;
        for (int i = 0; i < 60 * 9; i++)
        {
            _rig.Advance(Dt);
            float sy = _rig.Body.localScale.y;
            minY = Mathf.Min(minY, sy); maxY = Mathf.Max(maxY, sy);
            maxGaze = Mathf.Max(maxGaze, Mathf.Abs(Find("EyeL").localPosition.x - eyeRest));
            maxHop = Mathf.Max(maxHop, _rig.Body.localPosition.y);
        }
        Assert.Greater(maxY - minY, 0.02f, "nefes");
        Assert.Greater(maxGaze, 0.02f, "etrafa bakar (goz ofseti)");
        Assert.Greater(maxHop, 0.06f + 0.03f, "arada kucuk ziplama");
        Assert.AreEqual(PufoState.Idle, _rig.State);
    }

    [Test]
    public void Idle_ReducedMotion_IsFrozen()
    {
        _rig.ReducedMotion = true;
        Run(0.1f);
        Vector3 scale = _rig.Body.localScale;
        Vector3 eye = Find("EyeL").localPosition;
        Vector3 pos = _rig.Body.localPosition;
        Run(9f);
        Assert.AreEqual(scale, _rig.Body.localScale);
        Assert.AreEqual(eye, Find("EyeL").localPosition);
        Assert.AreEqual(pos, _rig.Body.localPosition);
    }

    // ------------------------------------------------------------------ Gozler

    [Test]
    public void Eyes_GlanceTowardLaneChangeAndWidenOnJump()
    {
        float x0 = Find("EyeR").localPosition.x;
        PlayerEvents.RaiseLaneChanged(2);
        float maxShift = 0f;
        for (int i = 0; i < 20; i++) { _rig.Advance(Dt); maxShift = Mathf.Max(maxShift, Find("EyeR").localPosition.x - x0); }
        Assert.Greater(maxShift, 0.01f, "bakis saga kayar");

        Run(1.5f);
        float w0 = Find("EyeL").localScale.x;
        PlayerEvents.RaiseJumped();
        Run(0.4f);
        Assert.Greater(Find("EyeL").localScale.x, w0 + 0.05f, "ziplamada goz buyur");
    }

    // ------------------------------------------------------------------ Golge

    [Test]
    public void Shadow_ExistsFlatOnGroundAndShrinksWhenAirborne()
    {
        Transform sh = Find("Shadow");
        Assert.IsNotNull(sh);
        Assert.AreEqual(0, _rig.GetComponentsInChildren<Collider>(true).Length);
        _rig.Advance(Dt);
        Assert.IsNotNull(sh.GetComponent<Renderer>().sharedMaterial);
        Assert.AreEqual(PufoTuning.ShadowLift, sh.position.y, 1e-4f);
        Assert.AreEqual(1f, Vector3.Dot(sh.forward, Vector3.down), 1e-3f, "yatay, yukari bakar");
        float grounded = sh.lossyScale.x;

        _root.transform.position = new Vector3(2f, 3f, 5f); // oyuncu havada
        _rig.Advance(Dt);
        Assert.Less(sh.lossyScale.x, grounded * 0.7f);
        Assert.AreEqual(PufoTuning.ShadowLift, sh.position.y, 1e-4f, "golge zeminde kalir");
        Assert.AreEqual(2f, sh.position.x, 1e-4f);
        Assert.AreEqual(5f, sh.position.z, 1e-4f);
    }

    // ------------------------------------------------------------------ Puf ve ezilme

    [Test]
    public void SetPuff_One_SwellsBodyCheeksAndTuft_ThenZeroReturnsToNormal()
    {
        float cheek0 = Find("CheekL").localScale.x;
        _rig.SetPuff(1f);
        Run(2f);
        Vector3 s = _rig.Body.localScale;
        Assert.Greater(s.y, 1.25f);
        Assert.Greater(s.x, 1.25f);
        Assert.Greater(s.z, 1.25f);
        Assert.AreEqual(1f, _rig.Puff01);
        Assert.Greater(Find("CheekL").localScale.x, cheek0 * 1.3f, "yanaklar buyur");
        Assert.Greater(Find("Tuft").localScale.x, 1.1f, "tutam kabarir");

        _rig.SetPuff(0f);
        Run(2.5f);
        Vector3 n = _rig.Body.localScale;
        Assert.AreEqual(1f, n.x, 0.02f);
        Assert.AreEqual(1f, n.y, 0.02f);
        Assert.AreEqual(0f, _rig.Puff01);
    }

    [Test]
    public void SetPuff_OvershootsLikeJelly()
    {
        _rig.SetPuff(1f);
        float max = 0f;
        for (int i = 0; i < 90; i++) { _rig.Advance(Dt); max = Mathf.Max(max, _rig.Body.localScale.y); }
        Assert.Greater(max, 1.35f + 0.015f, "JellyBody: asmali, yumusak");
    }

    [Test]
    public void SetPuff_ClampsAmount()
    {
        _rig.SetPuff(5f);
        Assert.AreEqual(1f, _rig.Puff01);
        _rig.SetPuff(-2f);
        Assert.AreEqual(0f, _rig.Puff01);
    }

    [Test]
    public void SetPuff_ReducedMotion_ScaleStaysExactlyOne()
    {
        _rig.ReducedMotion = true;
        _rig.SetPuff(1f);
        Assert.AreEqual(0f, _rig.Puff01);
        for (int i = 0; i < 120; i++)
        {
            _rig.Advance(Dt);
            Assert.AreEqual(Vector3.one, _rig.Body.localScale);
        }
    }

    [Test]
    public void Cheer_PuffsSpinsOnceAndHops()
    {
        _rig.Cheer();
        float prev = Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.y), yawTotal = 0f, maxScale = 0f, maxHop = 0f;
        for (int i = 0; i < 60 * 3; i++)
        {
            _rig.Advance(Dt);
            float a = Mathf.DeltaAngle(0f, _rig.Body.localEulerAngles.y);
            yawTotal += Mathf.DeltaAngle(prev, a);
            prev = a;
            maxScale = Mathf.Max(maxScale, _rig.Body.localScale.x);
            maxHop = Mathf.Max(maxHop, _rig.Body.localPosition.y);
        }
        Assert.AreEqual(360f, yawTotal, 10f, "yerinde 360 derece");
        Assert.Greater(maxScale, 1.1f, "sevincte sisme");
        Assert.Greater(maxHop, 0.06f + 0.1f, "sekmeler");
    }

    [Test]
    public void Squish_Down_DipsThenSettles()
    {
        float min = 0f;
        _rig.Squish(Vector3.up);
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); min = Mathf.Min(min, _rig.S); }
        Assert.Less(min, -0.08f);
        Assert.Greater(min, -0.2f, "minik ezilme");
        Run(1.5f);
        Assert.AreEqual(0f, _rig.S, 0.01f);
    }

    [Test]
    public void Squish_ReducedMotion_DoesNothing()
    {
        _rig.ReducedMotion = true;
        _rig.Squish(Vector3.up);
        for (int i = 0; i < 20; i++) { _rig.Advance(Dt); Assert.AreEqual(Vector3.one, _rig.Body.localScale); }
    }

    // ------------------------------------------------------------------ Abonelik ve yarida tutma

    private static int InvocationCount(string eventName)
    {
        var f = typeof(PlayerEvents).GetField(eventName, BindingFlags.Static | BindingFlags.NonPublic);
        var d = f.GetValue(null) as System.Delegate;
        return d == null ? 0 : d.GetInvocationList().Length;
    }

    [UnityTest]
    public IEnumerator NoSubscriptionLeak_AfterDisableAndDestroy()
    {
        string[] events = { "Jumped", "Landed", "Slid", "SlideEnded", "Hit", "LaneChanged" };
        var before = new int[events.Length];
        for (int i = 0; i < events.Length; i++) before[i] = InvocationCount(events[i]);

        var go = new GameObject("PufoExtra");
        var extra = PufoFactory.Create(go.transform);
        for (int k = 0; k < 3; k++) { extra.gameObject.SetActive(false); extra.gameObject.SetActive(true); }
        for (int i = 0; i < events.Length; i++) Assert.AreEqual(before[i] + 1, InvocationCount(events[i]), events[i] + " (cift abonelik yok)");

        Object.Destroy(go);
        yield return null;
        for (int i = 0; i < events.Length; i++) Assert.AreEqual(before[i], InvocationCount(events[i]), events[i] + " (sizinti yok)");
    }

    [Test]
    public void MidFlightGrab_FlipIntoSlideKeepsRotationContinuous()
    {
        PlayerEvents.RaiseJumped();
        Run(0.1f);
        float a0 = PitchAngle();
        _rig.Advance(Dt);
        float a1 = PitchAngle();
        float natural = Mathf.Abs(Mathf.DeltaAngle(a0, a1)); // grab olmasaydi bir karelik adim
        PlayerEvents.RaiseSlid(); // havada yaridayken hedef degisti
        _rig.Advance(Dt);
        float step = Mathf.Abs(Mathf.DeltaAngle(a1, PitchAngle()));
        Assert.Less(step, natural * 1.5f + 5f, "donus konumdan ve hizdan devam eder, atlamaz");
    }

    [UnityTest]
    public IEnumerator RealFrames_LaneChangeBanksThroughLateUpdate()
    {
        PlayerEvents.RaiseLaneChanged(2);
        float peak = 0f;
        float t0 = Time.time;
        while (Time.time - t0 < 0.3f)
        {
            yield return null;
            peak = Mathf.Max(peak, LeanX());
        }
        Assert.Greater(peak, 0.1f);
    }
}
