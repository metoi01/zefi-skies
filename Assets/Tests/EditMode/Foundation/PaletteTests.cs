using System;
using System.Linq;
using System.Reflection;
using Bendrunner.Core.Visual;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Foundation
{
    public class PaletteTests
    {
        // Beklenen degerler tasarim paletinden, hex'ten bagimsiz olarak RGB yazildi.
        private static readonly object[][] Table =
        {
            new object[] { "Ink", 43, 35, 64 },
            new object[] { "Shadow", 74, 63, 102 },
            new object[] { "SkyTop", 169, 200, 240 },
            new object[] { "SkyMid", 201, 221, 246 },
            new object[] { "Horizon", 246, 217, 228 },
            new object[] { "CloudLight", 255, 253, 248 },
            new object[] { "CloudBase", 247, 238, 246 },
            new object[] { "CloudMid", 230, 221, 240 },
            new object[] { "CloudShade", 195, 188, 224 },
            new object[] { "IslandGrass", 168, 221, 181 },
            new object[] { "IslandSoil", 217, 184, 160 },
            new object[] { "RoadPink", 247, 184, 204 },
            new object[] { "RoadCream", 255, 241, 220 },
            new object[] { "RoadEdge", 229, 143, 174 },
            new object[] { "PufoBody", 255, 194, 154 },
            new object[] { "PufoBelly", 255, 241, 220 },
            new object[] { "PufoCheek", 245, 139, 160 },
            new object[] { "CoinBody", 255, 216, 102 },
            new object[] { "CoinLight", 255, 244, 184 },
            new object[] { "CoinDark", 217, 164, 65 },
            new object[] { "ObstacleLavender", 142, 134, 201 },
            new object[] { "ObstacleDark", 106, 96, 168 },
            new object[] { "ObstacleCherry", 210, 80, 106 },
            new object[] { "ObstacleCherryDark", 140, 42, 72 },
            new object[] { "ObstacleCherryLight", 240, 138, 152 },
            new object[] { "ObstacleMint", 46, 154, 142 },
            new object[] { "ObstacleMintDark", 28, 102, 96 },
            new object[] { "ObstacleMintLight", 143, 216, 200 },
            new object[] { "ObstaclePlum", 118, 86, 194 },
            new object[] { "ObstaclePlumDark", 70, 50, 135 },
            new object[] { "ObstaclePlumLight", 184, 164, 238 },
            new object[] { "ObstacleCaramel", 224, 144, 74 },
            new object[] { "Accent", 127, 180, 143 },
            new object[] { "WagonCandy", 201, 95, 134 },
            new object[] { "WagonMint", 47, 130, 116 },
            new object[] { "WagonWood", 185, 122, 78 },
            new object[] { "WagonIce", 63, 130, 196 },
            new object[] { "WagonNavy", 43, 47, 114 },
            new object[] { "WagonRampWood", 176, 139, 102 },
            new object[] { "WagonRampCaramel", 201, 138, 85 },
            new object[] { "WagonRoofGrey", 122, 118, 134 },
            new object[] { "WagonRoofGreyNight", 140, 136, 152 },
            new object[] { "HudText", 255, 251, 245 },
            new object[] { "FeverSkyTop", 255, 199, 168 },
            new object[] { "FeverHorizon", 255, 226, 184 },
            new object[] { "FeverCloud", 255, 230, 214 },
        };

        [TestCaseSource(nameof(Table))]
        public void Color_MatchesDocumentRgb(string name, int r, int g, int b)
        {
            FieldInfo field = typeof(Palette).GetField(name, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(field, "Palette." + name + " yok");
            Color32 c = (Color32)field.GetValue(null);
            Assert.AreEqual(r, c.r, name + ".r");
            Assert.AreEqual(g, c.g, name + ".g");
            Assert.AreEqual(b, c.b, name + ".b");
            Assert.AreEqual(255, c.a, name + ".a");
        }

        [Test]
        public void EveryPublicColorField_IsInTable()
        {
            int fields = typeof(Palette)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Count(f => f.FieldType == typeof(Color32));
            Assert.AreEqual(Table.Length, fields);
        }

        [Test]
        public void FromHex_AcceptsWithAndWithoutHash_CaseInsensitive()
        {
            Assert.AreEqual(new Color32(43, 35, 64, 255), Palette.FromHex("#2B2340"));
            Assert.AreEqual(new Color32(43, 35, 64, 255), Palette.FromHex("2b2340"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("#12345")]
        [TestCase("#1234567")]
        [TestCase("#GG0000")]
        [TestCase("zzzzzz")]
        [TestCase("#+12345")]
        public void FromHex_InvalidInput_Throws(string hex)
        {
            Assert.Throws<ArgumentException>(() => Palette.FromHex(hex));
        }

        [Test]
        public void ContrastRatio_HudTextOverInk_AtLeast14()
        {
            Assert.GreaterOrEqual(Palette.ContrastRatio(Palette.HudText, Palette.Ink), 14.0f);
        }

        [Test]
        public void ContrastRatio_BlackWhite_Is21_AndSymmetric()
        {
            var black = new Color32(0, 0, 0, 255);
            var white = new Color32(255, 255, 255, 255);
            Assert.AreEqual(21f, Palette.ContrastRatio(white, black), 0.01f);
            Assert.AreEqual(Palette.ContrastRatio(white, black), Palette.ContrastRatio(black, white));
            Assert.AreEqual(1f, Palette.ContrastRatio(white, white), 1e-4f);
        }
    }
}
