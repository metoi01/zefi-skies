using System.Collections;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// CloudField PlayMode testleri. Zaman Tick(dt) ile elle surulur (AutoTick kapali): belirleyici ve hizli.
public class SkyCloudFieldTests
{
    private const float Dt = 1f / 60f;

    private GameObject _camGo;
    private GameObject _fieldGo;
    private CloudField _field;

    [SetUp]
    public void SetUp()
    {
        _camGo = new GameObject("TestCam");
        var cam = _camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 4f, 0f);

        _fieldGo = new GameObject("TestCloudField");
        _field = _fieldGo.AddComponent<CloudField>();
        _field.AutoTick = false;
        _field.Follow = _camGo.transform;
        _field.Viewer = cam;
    }

    [TearDown]
    public void TearDown()
    {
        if (_fieldGo != null) Object.Destroy(_fieldGo);
        if (_camGo != null) Object.Destroy(_camGo);
    }

    private void Run(float seconds)
    {
        int n = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < n; i++) _field.Tick(Dt);
    }

    private Vector3[] Positions()
    {
        var p = new Vector3[_field.CloudCount];
        for (int i = 0; i < p.Length; i++) p[i] = _field.CloudPosition(i);
        return p;
    }

    private static int Dist(Color32 a, Color32 b)
    {
        return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }

    [Test]
    public void BuildsAtMostTwentyTwoClouds_SplitFourSixTwelve()
    {
        Assert.LessOrEqual(_field.CloudCount, 22);
        Assert.AreEqual(22, _field.CloudCount);
        Assert.AreEqual(4, _field.CountInLayer(CloudField.LayerFar));
        Assert.AreEqual(6, _field.CountInLayer(CloudField.LayerMid));
        Assert.AreEqual(12, _field.CountInLayer(CloudField.LayerNear));
    }

    [Test]
    public void UsesOneMaterialAndOneAtlas()
    {
        var mats = new System.Collections.Generic.HashSet<Material>();
        var texes = new System.Collections.Generic.HashSet<Texture>();
        foreach (var r in _fieldGo.GetComponentsInChildren<MeshRenderer>())
        {
            mats.Add(r.sharedMaterial);
            texes.Add(r.sharedMaterial.mainTexture);
        }
        Assert.AreEqual(1, mats.Count);
        Assert.AreEqual(1, texes.Count);
        Assert.AreEqual(256, ((Texture2D)new System.Collections.Generic.List<Texture>(texes)[0]).width);
    }

    [Test]
    public void Control_WithoutReducedMotion_CloudsMoveWithSpeed()
    {
        _field.Speed = 30f;
        Vector3[] before = Positions();
        Run(1f);
        Vector3[] after = Positions();

        int moved = 0;
        for (int i = 0; i < before.Length; i++) if ((before[i] - after[i]).sqrMagnitude > 1e-6f) moved++;
        Assert.AreEqual(before.Length, moved, "Hareket serbestken her bulut kaymali (kontrol).");
    }

    [Test]
    public void ReducedMotion_CloudsDoNotMove_DespiteSpeed()
    {
        _field.ReducedMotion = true;
        _field.Speed = 30f;
        _field.Tick(Dt);
        Vector3[] before = Positions();

        Run(3f);
        Vector3[] after = Positions();

        for (int i = 0; i < before.Length; i++)
            Assert.AreEqual(before[i], after[i], "Bulut " + i + " ReducedMotion'da kipirdadi.");
        Assert.AreEqual(0f, _field.Stretch, 1e-6f);
    }

    [Test]
    public void Clouds_StayAroundFollow_WhenFollowMoves()
    {
        _field.ReducedMotion = true;
        _field.Tick(Dt);
        Vector3[] before = Positions();

        Vector3 delta = new Vector3(0f, 0f, 50f);
        _camGo.transform.position += delta;
        _field.Tick(Dt);
        Vector3[] after = Positions();

        for (int i = 0; i < before.Length; i++)
            Assert.AreEqual((before[i] + delta).z, after[i].z, 1e-3f);
    }

    [Test]
    public void FarMidNear_TravelAtParallaxRatios()
    {
        _field.Speed = 10f;
        Vector3[] before = Positions();
        int[] genBefore = new int[before.Length];
        for (int i = 0; i < before.Length; i++) genBefore[i] = _field.CloudGeneration(i);
        Run(0.5f);
        Vector3[] after = Positions();

        float[] expected = { 0.05f, 0.25f, 1.0f };
        int[] checkedPerLayer = new int[3];
        for (int i = 0; i < before.Length; i++)
        {
            float dz = before[i].z - after[i].z;
            if (_field.CloudGeneration(i) != genBefore[i]) continue; // yeniden dogan bulut olcume girmez
            int layer = _field.CloudLayer(i);
            // x surukleniyor ama z'yi etkilemez; z ilerlemesi = hiz * paralaks * sure.
            Assert.AreEqual(10f * expected[layer] * 0.5f, dz, 0.02f, "Bulut " + i);
            checkedPerLayer[layer]++;
        }
        foreach (int n in checkedPerLayer) Assert.GreaterOrEqual(n, 1, "Her katmandan en az bir bulut olculmeli.");
    }

    [Test]
    public void Fever_ToneMovesToWarmWithSpring_AndBack()
    {
        Assert.AreEqual(0, Dist(Palette.CloudBase, _field.CurrentBaseTone));

        _field.Fever01 = 1f;
        _field.Tick(Dt);
        Assert.Less(_field.FeverBlend, 0.1f, "Karisim yayla gider, ilk karede ziplamaz.");

        int start = Dist(Palette.FeverCloud, Palette.CloudBase);
        Run(0.25f);
        int mid = Dist(Palette.FeverCloud, _field.CurrentBaseTone);
        Assert.Less(mid, start, "Ton hedefe yaklasmali.");
        Assert.Greater(mid, 0, "Henuz varmamis olmali (yay).");

        Run(4f);
        Assert.AreEqual(1f, _field.FeverBlend, 0.02f);
        Assert.AreEqual(0, Dist(Palette.FeverCloud, _field.CurrentBaseTone), "Fever'da taban ton FeverCloud olmali.");

        _field.Fever01 = 0f;
        Run(0.25f);
        Assert.Greater(Dist(Palette.CloudBase, _field.CurrentBaseTone), 0, "Geri donus da yayla.");
        Run(4f);
        Assert.AreEqual(0, Dist(Palette.CloudBase, _field.CurrentBaseTone), "Fever bitince normal palete donmeli.");
    }

    [Test]
    public void Fever_ReducedMotion_ChangesTone_InOneStep()
    {
        _field.ReducedMotion = true;
        _field.Fever01 = 1f;
        _field.Tick(Dt);
        Assert.AreEqual(0, Dist(Palette.FeverCloud, _field.CurrentBaseTone));
        _field.Fever01 = 0f;
        _field.Tick(Dt);
        Assert.AreEqual(0, Dist(Palette.CloudBase, _field.CurrentBaseTone));
    }

    [Test]
    public void Puff_KicksMidScale_ThenSettles()
    {
        Assert.AreEqual(1f, _field.MidScale, 1e-6f);
        _field.Puff();

        float max = 1f;
        float min = 1f;
        for (int i = 0; i < 90; i++)
        {
            _field.Tick(Dt);
            max = Mathf.Max(max, _field.MidScale);
            min = Mathf.Min(min, _field.MidScale);
        }
        Assert.Greater(max, 1.03f, "Dürtü orta katman olcegini kabartmali.");
        Assert.Less(min, 1f, "Dusuk sonumlu yay bir kez asagi da salinmali (nefes).");

        Run(5f);
        Assert.AreEqual(1f, _field.MidScale, 0.003f, "Yay yatismali.");
    }

    [Test]
    public void Puff_IsIgnored_WhenReducedMotion()
    {
        _field.ReducedMotion = true;
        _field.Puff();
        Run(0.5f);
        Assert.AreEqual(1f, _field.MidScale, 1e-6f);
    }

    [Test]
    public void Stretch_FollowsSpeedRatio_WithSpring()
    {
        _field.Speed = 30f; // MaxSpeed 30: oran 1
        _field.Tick(Dt);
        Assert.Less(_field.Stretch, 0.4f * 0.5f, "Uzama yayla gelir.");
        Run(4f);
        Assert.AreEqual(0.4f, _field.Stretch, 0.01f);

        _field.Speed = 0f;
        Run(4f);
        Assert.AreEqual(0f, _field.Stretch, 0.01f);
    }

    [UnityTest]
    public IEnumerator Destroy_LeavesNoGeneratedObjectsBehind()
    {
        Object.Destroy(_fieldGo);
        yield return null;
        _fieldGo = null;

        int baseline = CountGenerated();

        var go = new GameObject("LeakCheck");
        var f = go.AddComponent<CloudField>();
        f.AutoTick = false;
        f.Follow = _camGo.transform;
        f.Tick(Dt);
        Assert.Greater(CountGenerated(), baseline, "Kontrol: alan kaynak uretmeli.");

        Object.Destroy(go);
        yield return null;
        Assert.AreEqual(baseline, CountGenerated(), "Destroy sonrasi mesh/doku/malzeme sizmamali.");
    }

    private static int CountGenerated()
    {
        int n = 0;
        foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) if (m.name == "CloudQuad") n++;
        foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>()) if (t.name == "CloudAtlas") n++;
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m.name == "CloudAtlas") n++;
        return n;
    }
}
