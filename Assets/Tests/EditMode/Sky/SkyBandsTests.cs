using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Sky
{
    public class SkyBandsTests
    {
        private static bool Eq(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }

        private static int Key(Color32 c)
        {
            return c.r << 16 | c.g << 8 | c.b;
        }

        [Test]
        public void BandColors_AreSevenDistinct_TopMidHorizonAreKeys()
        {
            Assert.AreEqual(7, SkyBands.BandCount);
            var set = new HashSet<int>();
            for (int k = 0; k < SkyBands.BandCount; k++) set.Add(Key(SkyBands.BandColor(k, 0f)));
            Assert.AreEqual(7, set.Count);
            Assert.IsTrue(Eq(Palette.SkyTop, SkyBands.BandColor(0, 0f)));
            Assert.IsTrue(Eq(Palette.SkyMid, SkyBands.BandColor(3, 0f)));
            Assert.IsTrue(Eq(Palette.Horizon, SkyBands.BandColor(6, 0f)));
        }

        [Test]
        public void FeverOne_TopAndHorizonAreFeverKeys()
        {
            Assert.IsTrue(Eq(Palette.FeverSkyTop, SkyBands.BandColor(0, 1f)));
            Assert.IsTrue(Eq(Palette.FeverHorizon, SkyBands.BandColor(6, 1f)));
        }

        [Test]
        public void Build_HasSevenBands_WithDitherAndSolidCores_AndFlatBelowHorizon()
        {
            const int H = 320;
            Color32[] px = SkyBands.Build(H, 0.6f, 0f);
            Assert.AreEqual(SkyBands.TextureWidth * H, px.Length);

            var colors = new HashSet<int>();
            foreach (Color32 c in px) colors.Add(Key(c));
            Assert.AreEqual(7, colors.Count, "Doku yedi bandin yedisini de icermeli.");

            int mixedRows = 0, solidRows = 0;
            for (int y = 0; y < H; y++)
            {
                var row = new HashSet<int>();
                for (int x = 0; x < SkyBands.TextureWidth; x++) row.Add(Key(px[y * SkyBands.TextureWidth + x]));
                if (row.Count > 1) mixedRows++; else solidRows++;
            }
            Assert.Greater(mixedRows, 20, "Bantlar arasinda dither olmali.");
            Assert.Greater(solidRows, 100, "Bantlarin duz cekirdegi olmali (gradyan degil).");

            int horizonRow = Mathf.RoundToInt(H * 0.6f);
            for (int y = 0; y <= horizonRow; y++)
                for (int x = 0; x < SkyBands.TextureWidth; x++)
                    Assert.IsTrue(Eq(Palette.Horizon, px[y * SkyBands.TextureWidth + x]), "Ufkun alti hep ufuk rengi: satir " + y);

            Assert.IsTrue(Eq(Palette.SkyTop, px[(H - 1) * SkyBands.TextureWidth]));
            int prevBand = -1;
            for (int y = H - 1; y >= horizonRow; y -= 8)
            {
                int band = SkyBands.BandAt(0, y, H, 0.6f);
                Assert.GreaterOrEqual(band, prevBand);
                prevBand = band;
            }
        }

        [Test]
        public void Build_IsDeterministic()
        {
            CollectionAssert.AreEqual(SkyBands.Build(320, 0.6f, 0.25f), SkyBands.Build(320, 0.6f, 0.25f));
        }
    }
}
