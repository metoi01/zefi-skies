using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

// Tema verisi, kurallar, mesafe eslemesi, kilometre taslari ve ReducedMotion (saf/EditMode).
public class ThemeTests
{
    private static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

    private static IEnumerable<int> ThemeIndices()
    {
        for (int i = 0; i < ThemeData.Count; i++) yield return i;
    }

    [Test]
    public void AtLeastFiveThemes_WithNames()
    {
        Assert.GreaterOrEqual(ThemeData.Count, 5);
        string[] expected = { "Sabah", "Nane öğle", "Gün batımı", "Alacakaranlık", "Gece" };
        for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], ThemeData.All[i].Name);
    }

    [Test]
    public void Morning_IsCurrentPaletteExactly()
    {
        ThemeData m = ThemeData.All[0];
        Assert.IsTrue(Same(m.SkyTop, Palette.SkyTop));
        Assert.IsTrue(Same(m.SkyMid, Palette.SkyMid));
        Assert.IsTrue(Same(m.Horizon, Palette.Horizon));
        Assert.IsTrue(Same(m.CloudLight, Palette.CloudLight));
        Assert.IsTrue(Same(m.CloudBase, Palette.CloudBase));
        Assert.IsTrue(Same(m.CloudMid, Palette.CloudMid));
        Assert.IsTrue(Same(m.CloudShade, Palette.CloudShade));
        Assert.IsTrue(Same(m.RoadPink, Palette.RoadPink));
        Assert.IsTrue(Same(m.RoadCream, Palette.RoadCream));
        Assert.IsTrue(Same(m.RoadEdge, Palette.RoadEdge));
        Assert.IsTrue(Same(m.IslandGrass, Palette.IslandGrass));
        Assert.IsTrue(Same(m.IslandSoil, Palette.IslandSoil));
    }

    [TestCaseSource(nameof(ThemeIndices))]
    public void EveryTheme_PassesReadabilityRules(int index)
    {
        var problems = new List<string>();
        bool ok = ThemeRules.Check(ThemeData.All[index], problems);
        Assert.IsTrue(ok, string.Join("; ", problems));
    }

    [Test]
    public void EveryTheme_ObstacleOnRoad_AtLeast3to1()
    {
        // Gereksinimdeki sayi: sabit engel rengi (ObstacleDark) her temanin yolunda >= 3:1.
        for (int i = 0; i < ThemeData.Count; i++)
        {
            float cr = Palette.ContrastRatio(Palette.ObstacleDark, ThemeData.All[i].RoadPink);
            Assert.GreaterOrEqual(cr, 3f, ThemeData.All[i].Name);
        }
    }

    [Test]
    public void Night_RoadStaysLightEnough_ForPufoAndObstacles()
    {
        ThemeData night = ThemeData.All[4];
        Assert.Greater(Palette.ContrastRatio(Palette.Ink, night.RoadPink), 4.5f);
        Assert.Greater(ThemeRules.DeltaE(Palette.PufoBody, night.RoadPink), ThemeRules.DeltaE(Palette.PufoBody, Palette.RoadPink),
            "Gece yolu Pufo'dan sabah yolundan daha iyi ayrilmali (acik mavi).");
    }

    [Test]
    public void Rules_RejectDarkRoadAndPoorSky()
    {
        ThemeData bad = ThemeData.Morning;
        bad.Name = "Bozuk";
        bad.RoadPink = Palette.FromHex("#6A60A8"); // engelle ayni
        bad.SkyMid = Palette.FromHex("#8A84A8");   // orta ton: ne krem ne murekkep okunur
        var problems = new List<string>();
        Assert.IsFalse(ThemeRules.Check(bad, problems));
        Assert.IsTrue(problems.Exists(p => p.Contains("engel/yol")));
        Assert.IsTrue(problems.Exists(p => p.Contains("HUD")));
    }

    [Test]
    public void DeltaE_KnownValues()
    {
        Assert.AreEqual(0f, ThemeRules.DeltaE(Palette.RoadPink, Palette.RoadPink), 1e-4f);
        Assert.AreEqual(100f, ThemeRules.DeltaE(new Color32(0, 0, 0, 255), new Color32(255, 255, 255, 255)), 0.5f);
    }

    // ---- mesafe -> tema ----

    private static void AssertResolve(float distance, int from, int to, float blend)
    {
        ThemeMap.Resolve(ThemeMap.Track(distance), out int f, out int t, out float b);
        Assert.AreEqual(from, f, "from @" + distance);
        Assert.AreEqual(to, t, "to @" + distance);
        Assert.AreEqual(blend, b, 1e-3f, "blend @" + distance);
    }

    [Test]
    public void Map_DistanceToThemeAndBlend_AtBoundaries()
    {
        float m = ThemeTuning.MetersPerTheme, tr = ThemeTuning.TransitionMeters;
        AssertResolve(0f, 0, 1, 0f);
        AssertResolve(m - tr - 0.01f, 0, 1, 0f);
        AssertResolve(m - tr * 0.5f, 0, 1, 0.5f);
        AssertResolve(m - 0.01f, 0, 1, 1f - 0.01f / tr);
        AssertResolve(m, 1, 2, 0f);
        AssertResolve(m * 4f + (m - tr * 0.5f), 4, 0, 0.5f);
        AssertResolve(-5f, 0, 1, 0f);
        AssertResolve(float.NaN, 0, 1, 0f);
    }

    [Test]
    public void Map_LoopsBackToMorning()
    {
        float m = ThemeTuning.MetersPerTheme;
        int n = ThemeData.Count;
        AssertResolve(m * n, 0, 1, 0f);
        AssertResolve(m * n * 3f + 1f, 0, 1, 0f);
        Assert.AreEqual(0, ThemeMap.TargetIndex(ThemeMap.Track(m * n - 1f)), "son temadan sonra hedef Sabah");
    }

    [Test]
    public void Map_TargetIndex_SwitchesWhenBlendStarts()
    {
        float m = ThemeTuning.MetersPerTheme, tr = ThemeTuning.TransitionMeters;
        Assert.AreEqual(0, ThemeMap.TargetIndex(ThemeMap.Track(m - tr - 0.5f)));
        Assert.AreEqual(1, ThemeMap.TargetIndex(ThemeMap.Track(m - tr + 0.5f)));
        Assert.AreEqual(1, ThemeMap.TargetIndex(ThemeMap.Track(m)));
        Assert.AreEqual(2, ThemeMap.TargetIndex(ThemeMap.Track(2f * m - tr + 0.5f)));
    }

    // ---- kilometre taslari ----

    [Test]
    public void Milestones_FireExactlyOnce_AtCorrectLevels()
    {
        var s = new SpeedMilestones();
        var levels = new List<int>();
        var at = new List<float>();
        float current = 0f;
        s.Reached += l => { levels.Add(l); at.Add(current); };

        const int steps = 1000;
        for (int i = 0; i <= steps; i++) { current = i / (float)steps; s.Update(current); }
        for (int i = 0; i < 100; i++) s.Update(1f);

        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, levels);
        float[] th = { 0.25f, 0.5f, 0.75f, 1f };
        for (int i = 0; i < 4; i++) Assert.AreEqual(th[i], at[i], 1.5f / steps, "seviye " + (i + 1) + " esigi");
        Assert.AreEqual(4, s.Level);
    }

    [Test]
    public void Milestones_JumpFiresAllInOrder_ResetRearms_BelowThresholdSilent()
    {
        var s = new SpeedMilestones();
        var levels = new List<int>();
        s.Reached += l => levels.Add(l);

        s.Update(0.2499f);
        Assert.AreEqual(0, levels.Count);
        s.Update(0.8f);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, levels);
        s.Update(float.NaN);
        s.Update(0.1f);
        Assert.AreEqual(3, levels.Count, "hiz dusunce tekrar ates etmez");

        s.Reset();
        levels.Clear();
        s.Update(1f);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, levels);
    }

    // ---- ReducedMotion ----

    [Test]
    public void ReducedMotion_ThemeChangeIsOneStep()
    {
        var go = new GameObject("ThemeRM");
        try
        {
            var d = go.AddComponent<ThemeDirector>();
            d.AutoTick = false;
            d.ReducedMotion = true;
            d.Tick(1f / 60f);
            Assert.IsTrue(Same(ThemeData.All[0].SkyTop, d.Colors.SkyTop));

            d.Distance = ThemeTuning.MetersPerTheme - ThemeTuning.TransitionMeters + 1f; // karisim yeni basladi
            d.Tick(1f / 60f);
            Assert.AreEqual(1, d.CurrentTheme);
            Assert.IsTrue(Same(ThemeData.All[1].SkyTop, d.Colors.SkyTop), "tek adimda hedef tema");
            Assert.IsTrue(Same(ThemeData.All[1].RoadPink, d.Colors.RoadPink));
        }
        finally { Object.DestroyImmediate(go); }
    }

    [Test]
    public void WithMotion_ThemeChangeIsGradual()
    {
        var go = new GameObject("ThemeMotion");
        try
        {
            var d = go.AddComponent<ThemeDirector>();
            d.AutoTick = false;
            d.Tick(1f / 60f);
            float m = ThemeTuning.MetersPerTheme, tr = ThemeTuning.TransitionMeters;
            d.Distance = m - tr * 0.5f;
            d.Tick(1f / 60f);
            Assert.Less(d.Track, 0.2f, "yay hedefe bir karede atlamaz");
            for (int i = 0; i < 240; i++) d.Tick(1f / 60f);
            Assert.AreEqual(0.5f, d.Track, 0.02f, "yay hedefe yerlesir");
        }
        finally { Object.DestroyImmediate(go); }
    }

    // ---- uygulama noktalari (saf) ----

    [Test]
    public void SkyBands_ThemeFirst_FeverOnTop()
    {
        ThemeData night = ThemeData.All[4];
        Assert.IsTrue(Same(night.SkyTop, SkyBands.BandColor(0, 0f, night.SkyTop, night.SkyMid, night.Horizon)));
        Assert.IsTrue(Same(night.Horizon, SkyBands.BandColor(SkyBands.BandCount - 1, 0f, night.SkyTop, night.SkyMid, night.Horizon)));
        Assert.IsTrue(Same(Palette.FeverSkyTop, SkyBands.BandColor(0, 1f, night.SkyTop, night.SkyMid, night.Horizon)));
        Assert.IsTrue(Same(Palette.SkyTop, SkyBands.BandColor(0, 0f)), "eski imza degismedi");
    }

    [Test]
    public void CloudAtlas_ThemeTones_AndFeverOnTop()
    {
        ThemeData night = ThemeData.All[4];
        var tones = new CloudTones(night.CloudLight, night.CloudBase, night.CloudMid, night.CloudShade);
        Assert.IsTrue(Same(night.CloudBase, CloudAtlas.ToneColor(CloudAtlas.ToneBase, 0f, tones)));
        Assert.IsTrue(Same(night.CloudShade, CloudAtlas.ToneColor(CloudAtlas.ToneShade, 0f, tones)));
        Assert.IsTrue(Same(Palette.FeverCloud, CloudAtlas.ToneColor(CloudAtlas.ToneBase, 1f, tones)));
        Assert.IsTrue(Same(CloudAtlas.ToneColor(CloudAtlas.ToneLight, 1f), CloudAtlas.ToneColor(CloudAtlas.ToneLight, 1f, tones)),
            "Fever isik tonu temadan bagimsiz (gece temasinda soguk kenar kalmaz)");
        Assert.IsTrue(Same(Palette.CloudBase, CloudAtlas.ToneColor(CloudAtlas.ToneBase, 0f)), "eski imza degismedi");
    }

    [Test]
    public void WorldRecolor_MapsOnlyListedColors()
    {
        Color32 a = Palette.RoadPink, b = Palette.Accent;
        Color32 na = Palette.FromHex("#C4D6F2");
        var orig = new[] { a, b, a };
        var res = new Color32[3];
        WorldRecolor.Map(orig, new[] { a }, new[] { na }, res);
        Assert.IsTrue(Same(na, res[0]));
        Assert.IsTrue(Same(b, res[1]), "listede olmayan renk aynen kalir");
        Assert.IsTrue(Same(na, res[2]));
        Assert.IsTrue(Same(a, orig[0]), "ozgun dizi degismez");
    }

    [Test]
    public void IslandFloat_SelfSustainingBreath_WithModelAmplitudeAndPeriod()
    {
        var go = new GameObject("IslandFloatTest");
        try
        {
            var f = go.AddComponent<IslandFloat>();
            f.Rest(5f, 0.9f);
            const float dt = 1f / 60f;
            for (int i = 0; i < 60 * 30; i++) f.Step(dt, false); // yerlesme

            float max = 0f;
            int crossings = 0;
            float prev = f.Offset;
            const int frames = 60 * 40;
            for (int i = 0; i < frames; i++)
            {
                f.Step(dt, false);
                max = Mathf.Max(max, Mathf.Abs(f.Offset));
                if ((prev < 0f) != (f.Offset < 0f)) crossings++;
                prev = f.Offset;
            }
            float period = 2f * (frames * dt) / Mathf.Max(1, crossings);
            Assert.AreEqual(IslandFloat.Amplitude, max, IslandFloat.Amplitude * 0.15f, "genlik modelden");
            float expected = 1f / (IslandFloat.FrequencyHz * Mathf.Sqrt(1f - IslandFloat.DampingRatio * IslandFloat.DampingRatio));
            Assert.AreEqual(expected, period, expected * 0.15f, "periyot modelden (~4,3 sn)");
            Assert.AreEqual(5f + f.Offset, go.transform.localPosition.y, 1e-4f);

            f.Step(dt, true);
            Assert.AreEqual(5f, go.transform.localPosition.y, 1e-5f, "ReducedMotion: dinlenme");
        }
        finally { Object.DestroyImmediate(go); }
    }
}
