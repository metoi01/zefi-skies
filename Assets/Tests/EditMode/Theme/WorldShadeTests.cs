using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using NUnit.Framework;
using UnityEngine;

// Dunya golge carpanlari: sicak (gri-mor degil), gecede serin varyant, gecelik haritasi (saf/EditMode).
public class WorldShadeTests
{
    // Eski carpanlar: mavi kanal kirmiziya gore az koyulur (golge gri-mor).
    private static readonly Color OldMid = new Color(0.86f, 0.83f, 0.92f, 1f);
    private static readonly Color OldDark = new Color(0.66f, 0.62f, 0.78f, 1f);

    private static Color32 Shade(Color32 c, Color k)
    {
        return new Color32((byte)Mathf.RoundToInt(c.r * k.r), (byte)Mathf.RoundToInt(c.g * k.g), (byte)Mathf.RoundToInt(c.b * k.b), 255);
    }

    [Test]
    public void DayShade_IsWarm_RedKeptMoreThanBlue()
    {
        Assert.Greater(WorldShade.Mid.r, WorldShade.Mid.b, "orta golge: kirmizi mavi'den az koyulur");
        Assert.Greater(WorldShade.Dark.r, WorldShade.Dark.b, "koyu golge: kirmizi mavi'den az koyulur");
        Assert.Greater(WorldShade.Mid.r / WorldShade.Mid.b, 1f);
        Assert.Greater(WorldShade.Dark.r / WorldShade.Dark.b, 1f);
        Assert.Greater(OldMid.b, OldMid.r, "eski orta golge mavi kayiyordu (karsilastirma)");
        Assert.Greater(OldDark.b, OldDark.r, "eski koyu golge mavi kayiyordu (karsilastirma)");
    }

    [Test]
    public void DayShade_SpecValues()
    {
        Assert.AreEqual(new Color(0.93f, 0.86f, 0.88f, 1f), WorldShade.Mid);
        Assert.AreEqual(new Color(0.78f, 0.66f, 0.74f, 1f), WorldShade.Dark);
    }

    [Test]
    public void DayShade_DarkerThanLight_AndMidLighterThanDark()
    {
        Assert.Less(WorldShade.Mid.r, 1f);
        Assert.Less(WorldShade.Dark.r, WorldShade.Mid.r);
        Assert.Less(WorldShade.Dark.g, WorldShade.Mid.g);
        Assert.Less(WorldShade.Dark.b, WorldShade.Mid.b);
    }

    [Test]
    public void ShadedLavender_IsWarmerThanBefore()
    {
        // Engel lavantasinin golgeli tonu: kirmizi/mavi orani eskiden dusuktu, simdi yukselir.
        Color32 body = Palette.ObstacleLavender;
        Color32 oldDark = Shade(body, OldDark), newDark = Shade(body, WorldShade.Dark);
        Assert.Greater(newDark.r / (float)newDark.b, oldDark.r / (float)oldDark.b, "koyu golge sicaklasti");
        Color32 oldMid = Shade(body, OldMid), newMid = Shade(body, WorldShade.Mid);
        Assert.Greater(newMid.r / (float)newMid.b, oldMid.r / (float)oldMid.b, "orta golge sicaklasti");
    }

    [Test]
    public void ShadedIslandSoil_NoLongerDusty_WarmRedOverBlue()
    {
        Color32 soil = Palette.IslandSoil;
        Color32 d = Shade(soil, WorldShade.Dark);
        Assert.Greater(d.r - d.b, 40, "koyu golgeli toprak sicak (kirmizi mavi'den belirgin yuksek)");
        Color32 old = Shade(soil, OldDark);
        Assert.Greater(d.r - d.b, old.r - old.b + 15, "eski toz rengine gore daha sicak");
    }

    // ---- serin gece varyanti ----

    [Test]
    public void NightShade_IsCool_BlueKeptMoreThanRed()
    {
        Assert.Greater(WorldShade.NightMid.b, WorldShade.NightMid.r);
        Assert.Greater(WorldShade.NightDark.b, WorldShade.NightDark.r);
        Assert.Less(WorldShade.NightDark.r, WorldShade.NightMid.r);
    }

    [Test]
    public void Blend_EndsAreExact_AndMidpointInBetween()
    {
        Assert.AreEqual(WorldShade.Mid, WorldShade.MidAt(0f));
        Assert.AreEqual(WorldShade.NightMid, WorldShade.MidAt(1f));
        Assert.AreEqual(WorldShade.Dark, WorldShade.DarkAt(0f));
        Assert.AreEqual(WorldShade.NightDark, WorldShade.DarkAt(1f));
        Color half = WorldShade.MidAt(0.5f);
        Assert.AreEqual((WorldShade.Mid.r + WorldShade.NightMid.r) * 0.5f, half.r, 1e-5f);
        Assert.AreEqual(WorldShade.Mid, WorldShade.MidAt(-3f), "sinir disi alt");
        Assert.AreEqual(WorldShade.NightMid, WorldShade.MidAt(9f), "sinir disi ust");
    }

    [Test]
    public void Night01_FollowsTheThemeBlend()
    {
        Assert.AreEqual(0f, WorldShade.Night01(0, 0f));
        Assert.AreEqual(0f, WorldShade.Night01(2, 1f));
        Assert.AreEqual(0.5f, WorldShade.Night01(3, 0.5f), 1e-6f, "Alacakaranlik -> Gece'nin ortasi");
        Assert.AreEqual(1f, WorldShade.Night01(3, 1f));
        Assert.AreEqual(1f, WorldShade.Night01(4, 0f));
        Assert.AreEqual(0.75f, WorldShade.Night01(4, 0.25f), 1e-6f, "Gece -> Sabah");
        Assert.AreEqual(0f, WorldShade.Night01(4, 1f));
    }

    [Test]
    public void Night01_IsCyclic_AndClamped()
    {
        Assert.AreEqual(1f, WorldShade.Night01(9, 0f), "9 = Gece (dongu)");
        Assert.AreEqual(1f, WorldShade.Night01(-1, 0f), "-1 = Gece");
        Assert.AreEqual(0f, WorldShade.Night01(0, 5f));
        Assert.AreEqual(1f, WorldShade.Night01(3, 7f), "blend 1'e kenetlenir");
    }

    [Test]
    public void Apply_WritesBothBands_AndIgnoresMissingMaterial()
    {
        Shader sh = Shader.Find("Bendrunner/PixelToonPlain");
        Assert.IsNotNull(sh);
        var m = new Material(sh);
        try
        {
            WorldShade.Apply(m, 0f);
            Assert.AreEqual(WorldShade.Mid, m.GetColor("_ShadeMid"));
            Assert.AreEqual(WorldShade.Dark, m.GetColor("_ShadeDark"));
            WorldShade.Apply(m, 1f);
            Assert.AreEqual(WorldShade.NightMid, m.GetColor("_ShadeMid"));
            Assert.AreEqual(WorldShade.NightDark, m.GetColor("_ShadeDark"));
            Assert.DoesNotThrow(() => WorldShade.Apply(null, 1f));
        }
        finally
        {
            Object.DestroyImmediate(m);
        }
    }
}
