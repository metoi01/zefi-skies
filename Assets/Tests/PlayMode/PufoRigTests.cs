using System.Collections;
using Bendrunner;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Pufo PlayMode testleri: sahne yuklenmez, rig kodla kurulur. Olaylar PlayerEvents uzerinden gelir.
// Zaman Advance(1/60) ile elle ilerletilir (belirleyici); iki testte gercek kare (LateUpdate) kullanilir.
public class PufoRigTests
{
    private const float Dt = 1f / 60f;
    private GameObject _root;
    private PufoRig _rig;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("PufoTestRoot");
        _rig = PufoFactory.Create(_root.transform);
        _rig.RunSpeed01 = 0f; // kosu sekmesi kapali: yerlesme olculerini karistirmasin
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

    private float ScaleY => _rig.Body.localScale.y;

    [Test]
    public void Build_HasExpectedPartsAndNoColliders()
    {
        string[] names =
        {
            "Body", "Torso", "Belly", "EyeL", "EyeR", "CheekL", "CheekR",
            "FootL", "FootR", "Tail", "Tuft", "TuftA", "TuftB", "TuftC"
        };
        foreach (var n in names) Assert.IsNotNull(Find(n), n);
        Assert.AreEqual(0, _rig.GetComponentsInChildren<Collider>(true).Length);
    }

    [Test]
    public void AddComponentAlone_BuildsItself()
    {
        var go = new GameObject("PufoSelf");
        var rig = go.AddComponent<PufoRig>();
        Assert.IsTrue(rig.IsBuilt);
        Object.Destroy(go);
    }

    [Test]
    public void Jumped_StretchesBody()
    {
        PlayerEvents.RaiseJumped();
        Run(6 * Dt);
        Assert.AreEqual(PufoState.Jump, _rig.State);
        Assert.Greater(ScaleY, 1.02f);
    }

    [Test]
    public void Landed_ImpactsThenSettlesBackToOne()
    {
        PlayerEvents.RaiseJumped();
        Run(0.6f);
        PlayerEvents.RaiseLanded();
        Assert.AreEqual(PufoState.Run, _rig.State);

        float minY = float.MaxValue;
        int frames = Mathf.CeilToInt(2f / Dt);
        for (int i = 0; i < frames; i++)
        {
            _rig.Advance(Dt);
            minY = Mathf.Min(minY, ScaleY);
        }
        Assert.Less(minY, 0.78f, "inis darbesi s ~ -0,3 (scaleY ~ 0,7) olmali");
        Assert.AreEqual(1f, ScaleY, 0.02f);
    }

    [Test]
    public void VolumeIsConservedEveryFrame()
    {
        PlayerEvents.RaiseJumped();
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); AssertVolume(); }
        PlayerEvents.RaiseLanded();
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); AssertVolume(); }
        PlayerEvents.RaiseHit();
        for (int i = 0; i < 60; i++) { _rig.Advance(Dt); AssertVolume(); }
    }

    private void AssertVolume()
    {
        Vector3 s = _rig.Body.localScale;
        Assert.AreEqual(1f, s.y * s.x * s.z, 1e-3f);
        Assert.AreEqual(s.x, s.z, 1e-6f);
    }

    [Test]
    public void ReducedMotion_ScaleIsAlwaysOneAndTuftStaysPut()
    {
        _rig.ReducedMotion = true;
        _rig.Advance(Dt);
        Vector3 tuft = Find("Tuft").localPosition;

        PlayerEvents.RaiseJumped();
        for (int i = 0; i < 30; i++)
        {
            _rig.Advance(Dt);
            Assert.AreEqual(Vector3.one, _rig.Body.localScale);
            Assert.AreEqual(tuft, Find("Tuft").localPosition);
        }

        PlayerEvents.RaiseLanded();
        PlayerEvents.RaiseHit();
        _rig.Cheer();
        for (int i = 0; i < 60; i++)
        {
            _rig.Advance(Dt);
            Assert.AreEqual(Vector3.one, _rig.Body.localScale);
        }
    }

    [Test]
    public void ReducedMotion_SlidePoseStillReadable()
    {
        _rig.ReducedMotion = true;
        PlayerEvents.RaiseSlid();
        Run(0.5f);
        Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f, "donus yok");
        Assert.AreEqual(1f + PufoTuning.SlideReducedS, ScaleY, 1e-3f, "basik alcak poz");
        Assert.AreEqual(0.5f, Find("EyeL").localScale.y, 1e-3f);
    }

    [Test]
    public void Hit_SquashesNegativeWithLineEyes()
    {
        PlayerEvents.RaiseHit();
        Run(1.5f);
        Assert.AreEqual(PufoState.Hit, _rig.State);
        Assert.Less(_rig.S, -0.4f);
        Assert.Less(ScaleY, 0.6f);
        Assert.AreEqual(0.15f, Find("EyeL").localScale.y, 0.02f);
    }

    [Test]
    public void Slid_SquashesAndSlideEndedReturnsToRun()
    {
        PlayerEvents.RaiseSlid();
        Run(1f);
        Assert.AreEqual(PufoState.Slide, _rig.State);
        Assert.AreEqual(PufoTuning.SlideLongS, _rig.S, 0.02f);
        Assert.AreEqual(PufoTuning.SlideThick, _rig.StretchZ, 0.02f);

        PlayerEvents.RaiseSlideEnded();
        Assert.AreEqual(PufoState.Run, _rig.State);
        Run(1.5f);
        Assert.AreEqual(1f, ScaleY, 0.02f);
    }

    [Test]
    public void LandedDuringHit_KeepsHitPose()
    {
        PlayerEvents.RaiseHit();
        PlayerEvents.RaiseLanded();
        Assert.AreEqual(PufoState.Hit, _rig.State);
    }

    [Test]
    public void LaneChanged_KicksTuftOppositeToTravel()
    {
        Run(1f);
        float x0 = Find("Tuft").localPosition.x;
        PlayerEvents.RaiseLaneChanged(2); // serit 1 -> 2: +X
        Run(5 * Dt);
        Assert.Less(Find("Tuft").localPosition.x, x0 - 0.005f);
    }

    [Test]
    public void RunBounce_StaysWithinSmallBand()
    {
        _rig.RunSpeed01 = 1f;
        PlayerEvents.RaiseLanded(); // Idle -> Run (iniş darbesini bekleyip ayirmak icin once yerlestir)
        Run(2f);
        float min = float.MaxValue, max = float.MinValue;
        int frames = Mathf.CeilToInt(3f / Dt);
        for (int i = 0; i < frames; i++)
        {
            _rig.Advance(Dt);
            min = Mathf.Min(min, _rig.S);
            max = Mathf.Max(max, _rig.S);
        }
        Assert.Less(min, -0.03f, "her adimda sekme olmali");
        Assert.Greater(min, -0.09f);
        Assert.Less(max, 0.05f);
    }

    [Test]
    public void RunFeet_SwingOppositeEachOther()
    {
        _rig.RunSpeed01 = 1f;
        PlayerEvents.RaiseLanded();
        Run(1f);
        float maxDiff = 0f;
        float lMin = float.MaxValue, lMax = float.MinValue;
        for (int i = 0; i < 90; i++)
        {
            _rig.Advance(Dt);
            float l = Find("FootL").localPosition.z, r = Find("FootR").localPosition.z;
            lMin = Mathf.Min(lMin, l); lMax = Mathf.Max(lMax, l);
            maxDiff = Mathf.Max(maxDiff, Mathf.Abs((l + r) - 0.2f)); // z toplami sabit (zit fazli)
        }
        Assert.Greater(lMax - lMin, 0.15f, "ayak ileri-geri gitmeli");
        Assert.Less(maxDiff, 0.005f);
    }

    [Test]
    public void Cheer_PuffsTuftAndSpreadsFeet()
    {
        float footX0 = Find("FootR").localPosition.x;
        float scale0 = Find("Tuft").localScale.x;
        _rig.Cheer();
        Run(3f);
        Assert.Greater(Find("FootR").localPosition.x, footX0 + 0.05f);
        Assert.Greater(Find("Tuft").localScale.x, scale0 * 1.15f);
    }

    [Test]
    public void AfterDisable_EventsDoNothing()
    {
        _rig.gameObject.SetActive(false); // OnDisable
        PlayerEvents.RaiseJumped();
        PlayerEvents.RaiseHit();
        PlayerEvents.RaiseLaneChanged(0);
        _rig.gameObject.SetActive(true);  // OnEnable
        Run(0.5f);
        Assert.AreEqual(PufoState.Idle, _rig.State);
        Assert.AreEqual(0f, _rig.S, 1e-4f);
    }

    [UnityTest]
    public IEnumerator AfterDestroy_EventsDoNotThrow()
    {
        Object.Destroy(_root);
        yield return null;
        Assert.DoesNotThrow(() =>
        {
            PlayerEvents.RaiseJumped();
            PlayerEvents.RaiseLanded();
            PlayerEvents.RaiseSlid();
            PlayerEvents.RaiseSlideEnded();
            PlayerEvents.RaiseHit();
            PlayerEvents.RaiseLaneChanged(2);
        });
    }

    [UnityTest]
    public IEnumerator RealFrames_JumpedStretchesThroughLateUpdate()
    {
        PlayerEvents.RaiseJumped();
        yield return new WaitForSeconds(0.3f);
        Assert.Greater(ScaleY, 1.02f);
    }

    [UnityTest]
    public IEnumerator MidFlightGrab_ContinuesFromCurrentStateWithoutJump()
    {
        // HISS A: firlama karelerinde s zaten hizli (kare basina ~0,2); olcut "dogal adim"a gore: hedef degisimi
        // konumu sicratmaz, adim dogal adimdan buyumez.
        PlayerEvents.RaiseJumped();
        Run(0.05f);
        float s0 = _rig.S;
        _rig.Advance(Dt);
        float before = _rig.S;
        float natural = Mathf.Abs(before - s0);
        PlayerEvents.RaiseSlid();       // yarida hedef degisti
        _rig.Advance(Dt);
        float after = _rig.S;
        Assert.IsFalse(float.IsNaN(after));
        Assert.Less(Mathf.Abs(after - before), natural * 1.5f + 0.03f, "yay konumdan ve hizdan devam etmeli, atlamamali");
        yield return null;
    }
}
