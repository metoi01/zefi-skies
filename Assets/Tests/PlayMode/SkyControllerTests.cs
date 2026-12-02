using System.Collections;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// SkyController PlayMode testleri (zaman Tick ile elle surulur).
public class SkyControllerTests
{
    private const float Dt = 1f / 60f;

    private GameObject _camGo;
    private GameObject _skyGo;
    private SkyController _sky;

    [SetUp]
    public void SetUp()
    {
        _camGo = new GameObject("TestCam");
        var cam = _camGo.AddComponent<Camera>();
        cam.farClipPlane = 1000f;

        _skyGo = new GameObject("TestSky");
        _sky = _skyGo.AddComponent<SkyController>();
        _sky.AutoTick = false;
        _sky.Viewer = cam;
    }

    [TearDown]
    public void TearDown()
    {
        if (_skyGo != null) Object.Destroy(_skyGo);
        if (_camGo != null) Object.Destroy(_camGo);
    }

    private void Run(float seconds)
    {
        int n = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < n; i++) _sky.Tick(Dt);
    }

    private static int Dist(Color32 a, Color32 b)
    {
        return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }

    [Test]
    public void BuildsPointFilteredBandTexture_AndKeepsQuadInFrontOfCamera()
    {
        _sky.Tick(Dt);
        Assert.IsNotNull(_sky.SkyTexture);
        Assert.AreEqual(FilterMode.Point, _sky.SkyTexture.filterMode);
        Assert.AreEqual(320, _sky.SkyTexture.height);

        _camGo.transform.position = new Vector3(5f, 7f, 123f);
        _camGo.transform.rotation = Quaternion.Euler(8f, 20f, 0f);
        _sky.Tick(Dt);

        Transform quad = _skyGo.transform.GetChild(0);
        Vector3 toQuad = quad.position - _camGo.transform.position;
        Assert.AreEqual(1f, Vector3.Dot(toQuad.normalized, _camGo.transform.forward), 1e-4f, "Quad kameranin onunde kalmali.");
        Assert.AreEqual(0f, Quaternion.Angle(quad.rotation, _camGo.transform.rotation), 1e-3f);
    }

    [Test]
    public void Fever_MovesTopBandWithSpring_AndBack()
    {
        _sky.Tick(Dt);
        Assert.AreEqual(0, Dist(Palette.SkyTop, _sky.TopBandColor));

        _sky.Fever01 = 1f;
        _sky.Tick(Dt);
        Assert.Less(_sky.FeverBlend, 0.1f);

        Run(0.25f);
        int mid = Dist(Palette.FeverSkyTop, _sky.TopBandColor);
        Assert.Less(mid, Dist(Palette.FeverSkyTop, Palette.SkyTop));
        Assert.Greater(mid, 0);

        Run(4f);
        Assert.AreEqual(0, Dist(Palette.FeverSkyTop, _sky.TopBandColor));

        _sky.Fever01 = 0f;
        Run(4f);
        Assert.AreEqual(0, Dist(Palette.SkyTop, _sky.TopBandColor));
    }

    [Test]
    public void Fever_ReducedMotion_IsOneStep()
    {
        _sky.ReducedMotion = true;
        _sky.Fever01 = 1f;
        _sky.Tick(Dt);
        Assert.AreEqual(0, Dist(Palette.FeverSkyTop, _sky.TopBandColor));
    }

    [UnityTest]
    public IEnumerator Destroy_LeavesNoGeneratedObjectsBehind()
    {
        Object.Destroy(_skyGo);
        yield return null;
        _skyGo = null;

        int baseline = CountGenerated();

        var go = new GameObject("LeakCheck");
        var s = go.AddComponent<SkyController>();
        s.AutoTick = false;
        s.Viewer = _camGo.GetComponent<Camera>();
        s.Tick(Dt);
        Assert.Greater(CountGenerated(), baseline, "Kontrol: kontrolcu kaynak uretmeli.");

        Object.Destroy(go);
        yield return null;
        Assert.AreEqual(baseline, CountGenerated(), "Destroy sonrasi mesh/doku/malzeme sizmamali.");
    }

    private static int CountGenerated()
    {
        int n = 0;
        foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) if (m.name == "SkyQuad") n++;
        foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>()) if (t.name == "SkyBandsTex") n++;
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m.name == "SkyBands") n++;
        return n;
    }
}
