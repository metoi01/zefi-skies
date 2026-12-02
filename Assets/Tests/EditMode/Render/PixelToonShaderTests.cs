using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Render
{
    public class PixelToonShaderTests
    {
        [Test]
        public void PixelToon_FoundAndSupported()
        {
            Shader s = Shader.Find("Bendrunner/PixelToon");
            Assert.IsNotNull(s);
            Assert.IsTrue(s.isSupported);
            Assert.AreEqual(2, s.passCount);
        }

        [Test]
        public void PixelToon_HasContractProperties()
        {
            Shader s = Shader.Find("Bendrunner/PixelToon");
            string[] names = { "_BaseColor", "_ShadeMid", "_ShadeDark", "_DitherAmount", "_OutlineColor", "_OutlineWidth", "_UseVertexColor" };
            foreach (string n in names)
                Assert.GreaterOrEqual(s.FindPropertyIndex(n), 0, n);

            var m = new Material(s);
            try
            {
                Assert.AreEqual(0.5f, m.GetFloat("_DitherAmount"), 1e-4f);
                Assert.AreEqual(1f, m.GetFloat("_OutlineWidth"), 1e-4f);
                Assert.AreEqual(0f, m.GetFloat("_UseVertexColor"), 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void CurvedUnlit_StillSupported()
        {
            Shader s = Shader.Find("Unlit/CurvedUnlit");
            Assert.IsNotNull(s);
            Assert.IsTrue(s.isSupported);
        }

        [Test]
        public void CurvedShaders_AreProjectCode_NoThirdPartySampleRemnants()
        {
            // Egrilme shader'lari bu depoda yazildi; ornek projelerden kalan satirlar (lisansi MIT ile uyumsuz) geri gelmesin.
            foreach (string rel in new[] { "Shaders/CurvedCode.cginc", "Shaders/CurvedUnlit.shader", "Scripts/WorldCurver.cs" })
            {
                string src = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, rel));
                foreach (string marker in new[] { "Upgrade NOTE", "_FadeDist", "_Horizon", "m_CurveStrengthID", "make fog work" })
                    StringAssert.DoesNotContain(marker, src, rel);
            }
        }
    }
}
