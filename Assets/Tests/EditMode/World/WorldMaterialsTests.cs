using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Kontursuz dunya malzemesi (yol, adalar) tek pasli PixelToonPlain; konturlu malzeme iki pasli PixelToon.
    /// Eski Plain (PixelToon, _OutlineWidth 0) nesne basina 2 draw call cizerdi (OUTLINE pasi kapanmaz): bu test o geri donusu yakalar.
    /// </summary>
    public class WorldMaterialsTests
    {
        [Test]
        public void Plain_IsSinglePassPixelToonPlain_WithVertexColor()
        {
            Material m = WorldMaterials.Plain;
            Assert.AreEqual("Bendrunner/PixelToonPlain", m.shader.name);
            Assert.AreEqual(1, m.passCount, "yalniz TOON pasi (yol ve adalar nesne basina 1 draw call)");
            Assert.AreEqual(1f, m.GetFloat("_UseVertexColor"), "kose rengi acik");
            Assert.AreSame(m, WorldMaterials.Plain);
        }

        [Test]
        public void Outlined_StaysTwoPassPixelToon()
        {
            Material m = WorldMaterials.Outlined;
            Assert.AreEqual("Bendrunner/PixelToon", m.shader.name);
            Assert.AreEqual(2, m.passCount, "TOON + OUTLINE");
            Assert.AreEqual(1f, m.GetFloat("_OutlineWidth"));
        }
    }
}
