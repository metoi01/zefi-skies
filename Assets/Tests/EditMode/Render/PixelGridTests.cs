using Bendrunner.Render;
using NUnit.Framework;

namespace Bendrunner.Tests.Render
{
    public class PixelGridTests
    {
        [Test]
        public void WebFrame540x960_Scale3_180x320()
        {
            PixelGridResult r = PixelGrid.Compute(540, 960, 320);
            Assert.AreEqual(3, r.Scale);
            Assert.AreEqual(180, r.InternalWidth);
            Assert.AreEqual(320, r.InternalHeight);
            Assert.AreEqual(0, r.Viewport.x);
            Assert.AreEqual(540, r.Viewport.width);
        }

        [Test]
        public void Phone1080x1920_Scale6()
        {
            PixelGridResult r = PixelGrid.Compute(1080, 1920, 320);
            Assert.AreEqual(6, r.Scale);
            Assert.AreEqual(180, r.InternalWidth);
            Assert.AreEqual(320, r.InternalHeight);
        }

        [Test]
        public void Scale_RoundsToNearest_NotFloor()
        {
            // 1200 / 320 = 3,75 -> 4 (taban almak 3 verirdi).
            PixelGridResult r = PixelGrid.Compute(675, 1200, 320);
            Assert.AreEqual(4, r.Scale);
            Assert.AreEqual(168, r.InternalWidth);
            Assert.AreEqual(300, r.InternalHeight);
        }

        [Test]
        public void Scale_RoundsDown_BelowHalf()
        {
            // 1100 / 320 = 3,44 -> 3 (tavan almak 4 verirdi).
            PixelGridResult r = PixelGrid.Compute(619, 1100, 320);
            Assert.AreEqual(3, r.Scale);
        }

        [Test]
        public void Landscape1920x1080_CenteredPortraitFrame_EvenInternal()
        {
            PixelGridResult r = PixelGrid.Compute(1920, 1080, 320);
            Assert.AreEqual(3, r.Scale);
            Assert.AreEqual(0, r.InternalWidth % 2);
            Assert.AreEqual(0, r.InternalHeight % 2);

            // Cerceve dikey (yaklasik 9:16) ve yatayda ortali.
            Assert.Less(r.Viewport.width, r.Viewport.height);
            Assert.AreEqual(9f / 16f, (float)r.Viewport.width / r.Viewport.height, 0.02f);
            int left = r.Viewport.x;
            int right = 1920 - (r.Viewport.x + r.Viewport.width);
            Assert.LessOrEqual(System.Math.Abs(left - right), 1);
            Assert.Greater(left, 0);

            // Gorunum tam olarak ic boyut x olcek (tamsayi buyutme).
            Assert.AreEqual(r.InternalWidth * r.Scale, r.Viewport.width);
            Assert.AreEqual(r.InternalHeight * r.Scale, r.Viewport.height);
        }

        [Test]
        public void TallPhone_UsesFullWidth()
        {
            PixelGridResult r = PixelGrid.Compute(1080, 2340, 320);
            Assert.AreEqual(7, r.Scale);
            Assert.AreEqual(154, r.InternalWidth);   // 1080/7 = 154,3 -> 154
            Assert.AreEqual(334, r.InternalHeight);  // 2340/7 = 334,3 -> 334
        }

        [Test]
        public void TinyScreen_ScaleAtLeastOne()
        {
            PixelGridResult r = PixelGrid.Compute(90, 160, 320);
            Assert.GreaterOrEqual(r.Scale, 1);
            Assert.Greater(r.InternalWidth, 0);
            Assert.Greater(r.InternalHeight, 0);
            Assert.AreEqual(0, r.InternalWidth % 2);
            Assert.LessOrEqual(r.Viewport.width, 90);
            Assert.LessOrEqual(r.Viewport.height, 160);
        }

        [Test]
        public void HighQuality480()
        {
            PixelGridResult r = PixelGrid.Compute(1080, 1920, PixelGrid.HighInternalHeight);
            Assert.AreEqual(4, r.Scale);
            Assert.AreEqual(270, r.InternalWidth);
            Assert.AreEqual(480, r.InternalHeight);
        }
    }
}
