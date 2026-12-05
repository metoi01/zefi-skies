using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using NUnit.Framework;
using UnityEngine;

// Islevsel engel aileleri (kiraz, nane, murdum): ayrisma, yola karsi okunurluk ve biyom kaymasi (saf/EditMode).
public class PaletteFamilyTests
{
    private struct Family
    {
        public string Name;
        public Color32 Body, Dark, Light;
    }

    private static readonly Family[] Families =
    {
        new Family { Name = "kiraz", Body = Palette.ObstacleCherry, Dark = Palette.ObstacleCherryDark, Light = Palette.ObstacleCherryLight },
        new Family { Name = "nane", Body = Palette.ObstacleMint, Dark = Palette.ObstacleMintDark, Light = Palette.ObstacleMintLight },
        new Family { Name = "murdum", Body = Palette.ObstaclePlum, Dark = Palette.ObstaclePlumDark, Light = Palette.ObstaclePlumLight },
    };

    private static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

    // ---- aile renkleri ----

    [Test]
    public void FamilyBodies_AreFarApart_InDeltaE()
    {
        for (int i = 0; i < Families.Length; i++)
            for (int j = i + 1; j < Families.Length; j++)
            {
                float de = ThemeRules.DeltaE(Families[i].Body, Families[j].Body);
                Assert.GreaterOrEqual(de, 40f, Families[i].Name + " / " + Families[j].Name + " govde dE " + de.ToString("0.0"));
            }
    }

    [Test]
    public void FamilyBodies_AreSeparatedFromPufoAndCoin()
    {
        foreach (Family f in Families)
        {
            Assert.GreaterOrEqual(ThemeRules.DeltaE(f.Body, Palette.PufoBody), 40f, f.Name + " Pufo'dan ayrik");
            Assert.GreaterOrEqual(ThemeRules.DeltaE(f.Body, Palette.CoinBody), 40f, f.Name + " coin'den ayrik");
            Assert.GreaterOrEqual(ThemeRules.DeltaE(f.Body, Palette.ObstacleCaramel), 25f, f.Name + " karamelden ayrik");
        }
    }

    [Test]
    public void OpportunityFamily_IsCoinHoneyPlusCaramel()
    {
        Assert.IsFalse(Same(Palette.ObstacleCaramel, Palette.CoinBody));
        Assert.IsFalse(Same(Palette.ObstacleCaramel, Palette.CoinDark));
        Assert.Greater(ThemeRules.DeltaE(Palette.ObstacleCaramel, Palette.CoinBody), 25f, "karamel coin govdesinden okunur ayrik");
        Assert.Greater(ThemeRules.DeltaE(Palette.WagonRampCaramel, Palette.WagonRampWood), 10f, "rampa karameli eski ahsaptan ayri deger");
    }

    [Test]
    public void FamilyDarkEdge_IsDarkerThanBody_AndLightIsLighter()
    {
        foreach (Family f in Families)
        {
            float body = Lum(f.Body);
            Assert.Less(Lum(f.Dark), body, f.Name + " koyu kenar govdeden koyu");
            Assert.Greater(Lum(f.Light), body, f.Name + " acik serit govdeden acik");
        }
    }

    private static float Lum(Color32 c)
    {
        // Palette.ContrastRatio (beyaza karsi) azalan parlaklik siralamasini verir.
        return -Palette.ContrastRatio(c, new Color32(255, 255, 255, 255));
    }

    // ---- yola karsi okunurluk ----

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void FamilyDarkEdge_OnRoad_AtLeast3to1_InEveryBiome(int biome)
    {
        Color32 road = ThemeData.At(biome).RoadPink;
        foreach (Family f in Families)
        {
            float raw = Palette.ContrastRatio(f.Dark, road);
            float edge = Palette.ContrastRatio(BiomeTint.Edge(f.Dark, biome), road);
            Assert.GreaterOrEqual(raw, ThemeRules.MinObstacleContrast, f.Name + " ham koyu kenar / yol, " + ThemeData.At(biome).Name);
            Assert.GreaterOrEqual(edge, ThemeRules.MinObstacleContrast, f.Name + " biyom kenari / yol, " + ThemeData.At(biome).Name);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void FamilyBody_StaysDistinctFromRoad_InEveryBiome(int biome)
    {
        Color32 road = ThemeData.At(biome).RoadPink;
        foreach (Family f in Families)
        {
            float de = ThemeRules.DeltaE(BiomeTint.Body(f.Body, biome), road);
            Assert.GreaterOrEqual(de, 30f, f.Name + " govde / yol dE " + de.ToString("0.0") + ", " + ThemeData.At(biome).Name);
        }
    }

    // ---- biyom kaymasi (saf, sinirli, deterministik) ----

    [Test]
    public void Brightness_MatchesSpecTable_AndIsBounded()
    {
        float[] expected = { 1.00f, 1.04f, 0.98f, 0.96f, 0.92f };
        for (int b = 0; b < expected.Length; b++)
        {
            Assert.AreEqual(expected[b], BiomeTint.Brightness(b), 1e-6f, "biyom " + b);
            Assert.That(BiomeTint.Brightness(b), Is.InRange(0.9f, 1.05f));
        }
    }

    [Test]
    public void Brightness_IsCyclic_AndNegativeSafe()
    {
        Assert.AreEqual(BiomeTint.Brightness(0), BiomeTint.Brightness(5));
        Assert.AreEqual(BiomeTint.Brightness(4), BiomeTint.Brightness(9));
        Assert.AreEqual(BiomeTint.Brightness(4), BiomeTint.Brightness(-1));
    }

    [Test]
    public void Body_IsIdentityInMorning_AndScalesChannelsElsewhere()
    {
        foreach (Family f in Families)
        {
            Assert.IsTrue(Same(f.Body, BiomeTint.Body(f.Body, 0)), f.Name + ": Sabah govdesi aynen");
            for (int b = 1; b < 5; b++)
            {
                Color32 c = BiomeTint.Body(f.Body, b);
                float k = BiomeTint.Brightness(b);
                Assert.AreEqual(Mathf.Round(f.Body.r * k), c.r, 1f, f.Name + " r, biyom " + b);
                Assert.AreEqual(Mathf.Round(f.Body.g * k), c.g, 1f, f.Name + " g, biyom " + b);
                Assert.AreEqual(Mathf.Round(f.Body.b * k), c.b, 1f, f.Name + " b, biyom " + b);
                Assert.AreEqual(255, c.a);
            }
        }
    }

    [Test]
    public void Edge_MixesFifteenPercentSky_BetweenDarkAndSkyTop()
    {
        foreach (Family f in Families)
            for (int b = 0; b < 5; b++)
            {
                Color32 sky = ThemeData.At(b).SkyTop;
                Color32 e = BiomeTint.Edge(f.Dark, b);
                Assert.AreEqual(f.Dark.r + (sky.r - f.Dark.r) * 0.15f, e.r, 1f, f.Name + " r, biyom " + b);
                Assert.AreEqual(f.Dark.g + (sky.g - f.Dark.g) * 0.15f, e.g, 1f, f.Name + " g, biyom " + b);
                Assert.AreEqual(f.Dark.b + (sky.b - f.Dark.b) * 0.15f, e.b, 1f, f.Name + " b, biyom " + b);
            }
    }

    [Test]
    public void Stripe_IsTheBiomeRoadCream()
    {
        for (int b = 0; b < 5; b++) Assert.IsTrue(Same(BiomeTint.Stripe(b), ThemeData.At(b).RoadCream), "biyom " + b);
    }

    [Test]
    public void BiomeTint_IsDeterministic()
    {
        for (int b = 0; b < 5; b++)
            foreach (Family f in Families)
            {
                Assert.IsTrue(Same(BiomeTint.Body(f.Body, b), BiomeTint.Body(f.Body, b)));
                Assert.IsTrue(Same(BiomeTint.Edge(f.Dark, b), BiomeTint.Edge(f.Dark, b)));
            }
    }

    [Test]
    public void BiomeShift_StaysSmall_NeverLeavesTheFamily()
    {
        foreach (Family f in Families)
            for (int b = 0; b < 5; b++)
            {
                Assert.Less(ThemeRules.DeltaE(f.Body, BiomeTint.Body(f.Body, b)), 8f, f.Name + " govde kaymasi kucuk, biyom " + b);
                Assert.Less(ThemeRules.DeltaE(f.Dark, BiomeTint.Edge(f.Dark, b)), 20f, f.Name + " kenar kaymasi sinirli, biyom " + b);
            }
    }
}
