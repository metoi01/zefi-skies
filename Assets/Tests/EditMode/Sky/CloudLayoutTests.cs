using Bendrunner.Sky;
using NUnit.Framework;

namespace Bendrunner.Tests.Sky
{
    public class CloudLayoutTests
    {
        [Test]
        public void LayerCounts_AreFourSixTwelve_AndTotalAtMostTwentyTwo()
        {
            Assert.AreEqual(4, CloudField.FarCount);
            Assert.AreEqual(6, CloudField.MidCount);
            Assert.AreEqual(12, CloudField.NearCount); // 10 -> 12: ekrana kesisen yakin bulut yogunlugu (dislama kurallari seyreltti)
            Assert.AreEqual(CloudField.FarCount + CloudField.MidCount + CloudField.NearCount, CloudField.MaxClouds);
            Assert.LessOrEqual(CloudField.MaxClouds, 22);
        }

        [Test]
        public void ParallaxMultipliers_AreSpecValues()
        {
            Assert.AreEqual(3, CloudField.Parallax.Length);
            Assert.AreEqual(0.05f, CloudField.Parallax[CloudField.LayerFar], 1e-6f);
            Assert.AreEqual(0.25f, CloudField.Parallax[CloudField.LayerMid], 1e-6f);
            Assert.AreEqual(1.0f, CloudField.Parallax[CloudField.LayerNear], 1e-6f);
        }

        [Test]
        public void Pools_ContainOnlyValidShapes_AndAtLeastThree()
        {
            foreach (int[] pool in new[] { CloudField.FarPool, CloudField.MidPool, CloudField.NearPool })
            {
                Assert.GreaterOrEqual(pool.Length, 3, "Son-2 kurali icin havuz en az 3 sekil icermeli.");
                foreach (int s in pool) Assert.That(s, Is.InRange(0, CloudAtlas.ShapeCount - 1));
            }
            foreach (int s in CloudField.FarPool)
                Assert.IsTrue(CloudAtlas.IsFogShape(s), "Uzak katman yalniz sis sekilleri kullanir.");
            foreach (int s in CloudField.MidPool)
                Assert.IsFalse(CloudAtlas.IsFogShape(s), "Orta katman dort tonlu sekiller kullanir.");
        }
    }
}
