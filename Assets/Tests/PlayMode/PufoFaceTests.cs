using System.Collections;
using Bendrunner;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Yuz: arkaya bakma, engel korumasi, ReducedMotion, piruet. Sahne yok; zaman Advance(1/60).
public class PufoFaceTests
{
    private const float Dt = 1f / 60f;
    private GameObject _root;
    private PufoRig _rig;
    private float _obstacle;
    private Vector3 _cam;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        _root = new GameObject("PufoFaceRoot");
        _rig = PufoFactory.Create(_root.transform);
        _rig.RunSpeed01 = 1f;
        _obstacle = float.PositiveInfinity;
        _rig.NextObstacleDistance = () => _obstacle;
        _rig.SetState(PufoState.Run);
        _cam = _rig.transform.position + new Vector3(0f, 5.4f, -8.6f); // oyun kamerasi gibi: arkada ve yukarida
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

    // >0: yuz (iki goz arasi) govde merkezinden kameraya dogru.
    private float FaceTowardCamera()
    {
        Vector3 c = _rig.BodyCenter;
        Vector3 f = _rig.FaceWorld - c;
        f.y = 0f;
        Vector3 toCam = _cam - c;
        toCam.y = 0f;
        return Vector3.Dot(f.normalized, toCam.normalized);
    }

    [Test]
    public void LookBack_ComesFromPhase_Within12To20Seconds()
    {
        Run(11.5f);
        Assert.AreEqual(0, _rig.LookBackCount, "12 sn'den once bakmaz (hiz 1)");
        Run(1f);
        Assert.AreEqual(1, _rig.LookBackCount, "~12 sn'de bakar");
    }

    [Test]
    public void LookBack_FaceTurnsTowardCamera_SmilesWinks_ThenReturns()
    {
        Assert.Less(FaceTowardCamera(), -0.9f, "kosarken arkasi donuk");
        Assert.IsTrue(_rig.LookBack());
        float best = -1f, maxYaw = 0f, maxSmile = 0f, maxWink = 0f;
        for (int i = 0; i < 180; i++)
        {
            _rig.Advance(Dt);
            best = Mathf.Max(best, FaceTowardCamera());
            maxYaw = Mathf.Max(maxYaw, Mathf.Abs(_rig.LookYaw));
            maxSmile = Mathf.Max(maxSmile, _rig.Smile01);
            maxWink = Mathf.Max(maxWink, _rig.Wink01);
        }
        Assert.Greater(best, 0.85f, "yuz kameraya bakar (goz dunya konumu kameraya dogru)");
        Assert.That(maxYaw, Is.InRange(140f, 180f), "omuz ustunden ~160 derece");
        Assert.Greater(maxSmile, 0.9f, "gulumser");
        Assert.Greater(maxWink, 0.8f, "goz kirpar");
        Run(2f);
        Assert.IsFalse(_rig.IsLookingBack);
        Assert.AreEqual(0f, _rig.LookYaw, 1f, "ayni yayla geri doner");
        Assert.Less(FaceTowardCamera(), -0.9f);
    }

    [Test]
    public void LookBack_DoesNotStart_WhenObstacleNear()
    {
        _obstacle = PufoMath.LookSafeDistance(1f) - 1f;
        Assert.IsFalse(_rig.LookBack(), "engel yakinken bakis yok");
        Run(25f);
        Assert.AreEqual(0, _rig.LookBackCount, "faz dolsa da engel yakinken baslamaz");
        Assert.AreEqual(1f, _rig.LookPhase01, 1e-4f, "faz guvenli ani bekler");
        _obstacle = float.PositiveInfinity;
        _rig.Advance(Dt);
        Assert.AreEqual(1, _rig.LookBackCount, "guvenli olunca hemen");
    }

    [Test]
    public void LookBack_AbortsImmediately_WhenObstacleApproaches()
    {
        Assert.IsTrue(_rig.LookBack());
        Run(0.25f);
        float yaw = Mathf.Abs(_rig.LookYaw);
        Assert.Greater(yaw, 60f);
        _obstacle = 4f;
        _rig.Advance(Dt);
        Assert.IsFalse(_rig.IsLookingBack, "engel yaklasinca hemen donus");
        Assert.AreEqual(1, _rig.LookAbortCount);
        Run(1.2f);
        Assert.AreEqual(0f, _rig.LookYaw, 2f);
    }

    [Test]
    public void LookBack_OnlyWhileRunning_AbortsOnJump()
    {
        _rig.SetState(PufoState.Jump);
        Assert.IsFalse(_rig.LookBack());
        _rig.SetState(PufoState.Run);
        Assert.IsTrue(_rig.LookBack());
        Run(0.1f);
        _rig.SetState(PufoState.Slide);
        _rig.Advance(Dt);
        Assert.IsFalse(_rig.IsLookingBack);
    }

    [Test]
    public void ReducedMotion_NoTurns_YawStaysZero()
    {
        _rig.ReducedMotion = true;
        Assert.IsFalse(_rig.LookBack(), "ReducedMotion: bakis donusu yok");
        Assert.IsFalse(_rig.JoyGlance());
        for (int j = 0; j < 4; j++)
        {
            PlayerEvents.RaiseJumped();
            Run(0.6f);
            PlayerEvents.RaiseLanded();
            Run(0.4f);
            Assert.AreEqual(0f, _rig.TotalYaw, 1e-4f);
        }
        PlayerEvents.RaiseSlid();
        Run(0.3f);
        Assert.AreEqual(0f, _rig.TotalYaw, 1e-4f);
        PlayerEvents.RaiseSlideEnded();
        Run(25f);
        Assert.AreEqual(0, _rig.LookBackCount);
        Assert.AreEqual(0f, _rig.TotalYaw, 1e-4f);
    }

    [Test]
    public void Pirouette_SpinsFullTurnShowingFace_AndSettlesUpright()
    {
        int pirouettes = 0;
        for (int j = 0; j < 6; j++)
        {
            PlayerEvents.RaiseJumped();
            float best = -1f, prev = _rig.SpinYaw, total = 0f;
            for (int i = 0; i < 40; i++)
            {
                _rig.Advance(Dt);
                total += Mathf.DeltaAngle(prev, _rig.SpinYaw);
                prev = _rig.SpinYaw;
                best = Mathf.Max(best, FaceTowardCamera());
            }
            PlayerEvents.RaiseLanded();
            for (int i = 0; i < 90; i++)
            {
                _rig.Advance(Dt);
                total += Mathf.DeltaAngle(prev, _rig.SpinYaw);
                prev = _rig.SpinYaw;
            }
            Assert.AreEqual(PufoMath.IsPirouette(_rig.TrickSeed, j), _rig.LastJumpPirouette);
            if (_rig.LastJumpPirouette)
            {
                pirouettes++;
                Assert.AreEqual(360f, Mathf.Abs(total), 10f, "piruet tam tur (ziplama " + j + ")");
                Assert.Greater(best, 0.8f, "piruette yuz gorunur");
            }
            else Assert.AreEqual(0f, total, 1e-3f, "taklada piruet yok");
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, _rig.SpinYaw), 2f, "inis sonrasi yaw 0 (mod 360)");
            Run(0.5f);
        }
        Assert.That(pirouettes, Is.InRange(2, 3), "6 ziplamada (ilk takla + 2,5 ikili): 2 ya da 3 piruet");
    }

    [Test]
    public void Slide_BellyDown_FaceLooksForward_NoYawSpin()
    {
        // Kayma animasyonu: karin ustu; cene kalkik: gozler govdenin on ucunda, ileri bakar (kamera arkasini gorur)
        PlayerEvents.RaiseSlid();
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); Assert.AreEqual(0f, _rig.LookYaw, 1e-3f, "devrik govde yaw ile donmez"); }
        Vector3 face = (_rig.FaceWorld - _rig.BodyCenter).normalized;
        Vector3 head = _rig.Body.up; head.y = 0f; head.Normalize();
        Assert.Greater(Vector3.Dot(face, head), 0.8f, "gozler basin ucunda (bas enlemesine)");
        Assert.Greater(_rig.Chin01, 0.95f, "cene kalkik");
        PlayerEvents.RaiseSlideEnded();
        Run(1.5f);
        Assert.Less(FaceTowardCamera(), -0.9f, "kalkinca yine arkasi donuk");
    }

    [Test]
    public void LookBack_DoesNotAllocate()
    {
        _rig.Advance(Dt);
        _rig.LookBack();
        _rig.Advance(Dt);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        Run(3f);
        long after = System.GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0L, after - before, "Advance GC uretmez");
    }

    [UnityTest]
    public IEnumerator Rig_NoSubscriptionLeak()
    {
        int before = Count();
        var go = new GameObject("PufoFaceLeak");
        PufoFactory.Create(go.transform);
        yield return null;
        Assert.Greater(Count(), before);
        Object.Destroy(go);
        yield return null;
        Assert.AreEqual(before, Count());
    }

    private static int Count()
    {
        var f = typeof(PlayerEvents).GetField("Jumped", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        var d = f != null ? f.GetValue(null) as System.Delegate : null;
        return d == null ? 0 : d.GetInvocationList().Length;
    }
}
