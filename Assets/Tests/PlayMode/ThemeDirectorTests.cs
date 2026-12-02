using System;
using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Object = UnityEngine.Object;

// ThemeDirector PlayMode testleri: zaman Tick ile elle surulur (AutoTick kapali).
public class ThemeDirectorTests
{
    private const float Dt = 1f / 60f;

    private GameObject _camGo;
    private GameObject _skyGo;
    private GameObject _cloudGo;
    private GameObject _dirGo;
    private SkyController _sky;
    private CloudField _clouds;
    private ThemeDirector _dir;

    [SetUp]
    public void SetUp()
    {
        _camGo = new GameObject("ThemeCam");
        var cam = _camGo.AddComponent<Camera>();
        cam.farClipPlane = 1000f;

        _skyGo = new GameObject("ThemeSky");
        _sky = _skyGo.AddComponent<SkyController>();
        _sky.AutoTick = false;
        _sky.Viewer = cam;

        _cloudGo = new GameObject("ThemeClouds");
        _clouds = _cloudGo.AddComponent<CloudField>();
        _clouds.AutoTick = false;
        _clouds.Follow = _camGo.transform;
        _clouds.Viewer = cam;

        _dirGo = new GameObject("ThemeDirector");
        _dir = _dirGo.AddComponent<ThemeDirector>();
        _dir.AutoTick = false;
        _dir.Sky = _sky;
        _dir.Clouds = _clouds;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in new[] { _dirGo, _cloudGo, _skyGo, _camGo })
            if (go != null) Object.Destroy(go);
    }

    private static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

    private static int Dist(Color32 a, Color32 b)
    {
        return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }

    private void TickAll()
    {
        _dir.Tick(Dt);
        _sky.Tick(Dt);
        _clouds.Tick(Dt);
    }

    /// <summary>Mesafeyi speed m/sn ile "to"ya kadar yurutur, sonra yerlesme icin settle sn bekler.</summary>
    private void DriveTo(float to, float speed = 30f, float settle = 2f)
    {
        while (_dir.Distance < to)
        {
            _dir.Distance = Mathf.Min(to, _dir.Distance + speed * Dt);
            TickAll();
        }
        int n = Mathf.RoundToInt(settle / Dt);
        for (int i = 0; i < n; i++) TickAll();
    }

    [Test]
    public void DistanceIncrease_RaisesThemeChanged_InOrder_AndLoops()
    {
        var got = new List<int>();
        _dir.ThemeChanged += i => got.Add(i);
        TickAll();
        Assert.AreEqual(0, got.Count, "baslangicta olay yok (Sabah)");

        DriveTo(ThemeTuning.MetersPerTheme * ThemeData.Count + 10f, 60f, 1.5f);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 0 }, got);
        Assert.AreEqual(0, _dir.CurrentTheme);
        Assert.IsTrue(Same(ThemeData.All[0].SkyTop, _dir.Colors.SkyTop), "dongu Sabah'a doner");
        Assert.IsTrue(Same(Palette.SkyTop, _sky.TopBandColor));
    }

    [Test]
    public void SkyAndClouds_ApproachThemeTone_ThenSettleExactly()
    {
        TickAll();
        ThemeData t1 = ThemeData.All[1];
        Assert.IsTrue(Same(Palette.SkyTop, _sky.TopBandColor));

        float m = ThemeTuning.MetersPerTheme, tr = ThemeTuning.TransitionMeters;
        DriveTo(m - tr * 0.5f, 30f, 2f); // karisim ~0,5
        int midSky = Dist(t1.SkyTop, _sky.TopBandColor);
        int midCloud = Dist(t1.CloudBase, _clouds.CurrentBaseTone);
        Assert.Greater(midSky, 0);
        Assert.Less(midSky, Dist(t1.SkyTop, Palette.SkyTop), "gok tema 1'e yaklasti");
        Assert.Less(midCloud, Dist(t1.CloudBase, Palette.CloudBase), "bulut tema 1'e yaklasti");

        DriveTo(m + 20f);
        Assert.IsTrue(Same(t1.SkyTop, _sky.TopBandColor));
        Assert.IsTrue(Same(t1.CloudBase, _clouds.CurrentBaseTone));
    }

    [Test]
    public void Fever_BlendsOnTopOfTheme_AndBack()
    {
        ThemeData night = ThemeData.All[4];
        DriveTo(ThemeTuning.MetersPerTheme * 4f + 10f, 120f, 1f);
        Assert.IsTrue(Same(night.SkyTop, _sky.TopBandColor));

        _sky.Fever01 = 1f;
        _clouds.Fever01 = 1f;
        for (int i = 0; i < 240; i++) TickAll();
        Assert.IsTrue(Same(Palette.FeverSkyTop, _sky.TopBandColor), "Fever tema uzerine tam karisir");
        Assert.IsTrue(Same(Palette.FeverCloud, _clouds.CurrentBaseTone));

        _sky.Fever01 = 0f;
        _clouds.Fever01 = 0f;
        for (int i = 0; i < 240; i++) TickAll();
        Assert.IsTrue(Same(night.SkyTop, _sky.TopBandColor), "Fever bitince gece temasina doner");
        Assert.IsTrue(Same(night.CloudBase, _clouds.CurrentBaseTone));
    }

    [Test]
    public void OneTransition_RepaintsTextureAtMostOncePerBlendStep()
    {
        DriveTo(10f);
        int sky0 = _sky.RebuildCount, cloud0 = _clouds.AtlasRefreshCount, apply0 = _dir.ApplyCount;
        DriveTo(ThemeTuning.MetersPerTheme + 20f, 24f, 2f);
        int limit = ThemeTuning.BlendSteps;
        Assert.LessOrEqual(_dir.ApplyCount - apply0, limit);
        Assert.LessOrEqual(_sky.RebuildCount - sky0, limit);
        Assert.LessOrEqual(_clouds.AtlasRefreshCount - cloud0, limit);
        Assert.Greater(_sky.RebuildCount - sky0, 1, "gecis gercekten basamakli");
    }

    [Test]
    public void DistanceGoesBack_NewRun_SnapsToMorning_AndRearmsMilestones()
    {
        var levels = new List<int>();
        _dir.SpeedMilestoneReached += l => levels.Add(l);
        _dir.Speed01 = 1f;
        DriveTo(ThemeTuning.MetersPerTheme * 2f + 10f, 120f, 0.5f);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, levels);

        _dir.Distance = 0f;
        _dir.Speed01 = 0f;
        TickAll();
        Assert.AreEqual(0, _dir.CurrentTheme);
        Assert.AreEqual(0f, _dir.Track, 1e-5f, "yeni kosu tek adimda Sabah");
        _dir.Speed01 = 0.3f;
        TickAll();
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 1 }, levels);
    }

    [UnityTest]
    public IEnumerator Destroy_LeavesNoSubscription()
    {
        int baseline = Count(GameLogic.OnGameReset);
        var go = new GameObject("LeakDirector");
        var d = go.AddComponent<ThemeDirector>();
        d.AutoTick = false;
        Assert.AreEqual(baseline + 1, Count(GameLogic.OnGameReset), "Kontrol: abone olmali.");

        Object.Destroy(go);
        yield return null;
        Assert.AreEqual(baseline, Count(GameLogic.OnGameReset), "Destroy sonrasi abonelik kalmamali.");
    }

    private static int Count(Action a) { return a == null ? 0 : a.GetInvocationList().Length; }

    [Test]
    public void ThousandFrames_NoNewObjects_NoGcAlloc()
    {
        DriveTo(5f, 30f, 0.2f);
        _dir.Speed01 = 0f;

        // Pozitif kontrol: olcer tahsisi gercekten yakaliyor mu?
        TestDelegate allocates = () => { var junk = new byte[64]; junk[0] = 1; };
        Assert.That(allocates, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory());

        int objects = Resources.FindObjectsOfTypeAll<Object>().Length;
        int i = 0;
        TestDelegate thousand = () =>
        {
            for (int f = 0; f < 1000; f++, i++)
            {
                // Bir tam gecis + kilometre taslari dahil: yolun hepsi tahsissiz olmali.
                _dir.Distance += 0.6f;
                _dir.Speed01 = i / 999f;
                _dir.Tick(Dt);
            }
        };
        Assert.That(thousand, UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory(),
            "ThemeDirector.Tick GC tahsisi yapmamali");
        Assert.AreEqual(1, _dir.CurrentTheme, "kontrol: gecis gercekten oldu");
        Assert.AreEqual(4, _dir.SpeedLevel, "kontrol: kilometre taslari gecildi");
        Assert.AreEqual(objects, Resources.FindObjectsOfTypeAll<Object>().Length, "yeni Unity nesnesi olusmamali");
    }

    [Test]
    public void World_RoadAndIslandsRecolor_ObstaclesStayFixed()
    {
        var player = new GameObject("ThemePlayer");
        var worldGo = new GameObject("ThemeWorld");
        try
        {
            var w = worldGo.AddComponent<WorldStreamer>();
            w.BeginOnStart = false;
            w.Player = player.transform;
            w.Begin(1234);
            _dir.World = w;

            ThemeData night = ThemeData.All[4];
            DriveTo(ThemeTuning.MetersPerTheme * 4f + 10f, 120f, 1f);

            Color32[] road = w.RoadMesh.colors32;
            Assert.IsTrue(Array.Exists(road, c => Same(c, night.RoadPink)), "yol gece zemin rengini aldi");
            Assert.IsTrue(Array.Exists(road, c => Same(c, night.RoadEdge)));
            Assert.IsFalse(Array.Exists(road, c => Same(c, Palette.RoadPink)), "sabah pembesi kalmadi");

            Color32[] island = IslandFactory.GetMesh(1).colors32;
            Assert.IsTrue(Array.Exists(island, c => Same(c, night.IslandGrass)));
            Assert.IsTrue(Array.Exists(island, c => Same(c, Palette.Accent)), "agac-topu vurgusu sabit");

            GameObject obstacle = ObstacleFactory.Create(ObstacleKind.Block);
            Color32[] oc = obstacle.GetComponentInChildren<MeshFilter>().sharedMesh.colors32;
            Assert.IsTrue(Array.Exists(oc, c => Same(c, Palette.ObstacleLavender) || Same(c, Palette.ObstacleDark)),
                "engel renkleri sabit kalir");
            Object.Destroy(obstacle);

            // Yeni kosu ayni yol mesh'inde Sabah'a doner.
            _dir.Distance = 0f;
            TickAll();
            Assert.IsTrue(Array.Exists(w.RoadMesh.colors32, c => Same(c, Palette.RoadPink)));
        }
        finally
        {
            _dir.World = null;
            Object.Destroy(worldGo);
            Object.Destroy(player);
            // Paylasilan ada mesh'leri statik: sonraki testler icin ozgun renklere don.
            IslandFactory.Recolor(new Color32[0], new Color32[0]);
        }
    }

    [Test]
    public void World_IslandsBreathe_AndReducedMotionRests()
    {
        var player = new GameObject("FloatPlayer");
        var worldGo = new GameObject("FloatWorld");
        try
        {
            var w = worldGo.AddComponent<WorldStreamer>();
            w.BeginOnStart = false;
            w.Player = player.transform;
            w.Begin(98765);
            IslandFloat f = null;
            foreach (WorldStreamer.ActiveChunk c in w.ActiveChunks)
                if (c.Floats.Count > 0) { f = c.Floats[0]; break; }
            Assert.IsNotNull(f, "kontrol: en az bir ada olmali");

            float y0 = f.transform.localPosition.y;
            float maxMove = 0f;
            for (int i = 0; i < 180; i++)
            {
                w.Tick(Dt);
                maxMove = Mathf.Max(maxMove, Mathf.Abs(f.transform.localPosition.y - y0));
            }
            Assert.Greater(maxMove, 0.02f, "ada suzulur");
            Assert.Less(maxMove, IslandFloat.Amplitude * 2.5f, "suzulme ince kalir");

            w.ReducedMotion = true;
            w.Tick(Dt);
            Assert.AreEqual(f.BaseY, f.transform.localPosition.y, 1e-5f);
        }
        finally
        {
            Object.Destroy(worldGo);
            Object.Destroy(player);
        }
    }
}
