using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Sky
{
    public class CloudAtlasTests
    {
        private static bool Eq(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        private static byte At(byte[] map, int x, int y)
        {
            if (x < 0 || y < 0 || x >= CloudAtlas.Size || y >= CloudAtlas.Size) return 0;
            return map[y * CloudAtlas.Size + x];
        }

        private static HashSet<byte> TonesIn(byte[] map, int shape)
        {
            var set = new HashSet<byte>();
            RectInt r = CloudAtlas.ShapeRect(shape);
            for (int y = r.y; y < r.yMax; y++)
                for (int x = r.x; x < r.xMax; x++)
                    if (At(map, x, y) != CloudAtlas.ToneNone) set.Add(At(map, x, y));
            return set;
        }

        private static RectInt Bounds(byte[] map, int shape)
        {
            RectInt r = CloudAtlas.ShapeRect(shape);
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = r.y; y < r.yMax; y++)
                for (int x = r.x; x < r.xMax; x++)
                    if (At(map, x, y) != CloudAtlas.ToneNone)
                    {
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
            return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        private static int Area(byte[] map, int shape)
        {
            int n = 0;
            RectInt r = CloudAtlas.ShapeRect(shape);
            for (int y = r.y; y < r.yMax; y++)
                for (int x = r.x; x < r.xMax; x++)
                    if (At(map, x, y) != CloudAtlas.ToneNone) n++;
            return n;
        }

        [Test]
        public void SameSeed_GivesIdenticalAtlas()
        {
            byte[] a = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            byte[] b = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void DifferentSeed_ChangesAtlas()
        {
            byte[] a = CloudAtlas.BuildToneMap(1);
            byte[] b = CloudAtlas.BuildToneMap(2);
            CollectionAssert.AreNotEqual(a, b);
        }

        [Test]
        public void ColorsAreOnlyPaletteCloudTones_AndNeverInk()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            Color32[] px = CloudAtlas.ToColors(map, 0f);
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32[] allowed = { Palette.CloudLight, Palette.CloudBase, Palette.CloudMid, Palette.CloudShade };
            var seen = new HashSet<int>();

            foreach (Color32 c in px)
            {
                if (c.a == 0)
                {
                    Assert.IsTrue(Eq(c, clear));
                    continue;
                }
                Assert.IsFalse(Eq(c, Palette.Ink), "Kontur rengi (Palette.Ink) atlasta olmamali.");
                int idx = -1;
                for (int i = 0; i < allowed.Length; i++) if (Eq(c, allowed[i])) idx = i;
                Assert.GreaterOrEqual(idx, 0, "Palet disi renk: " + c);
                seen.Add(idx);
            }
            Assert.AreEqual(4, seen.Count, "Dort ton da kullanilmali.");
        }

        [Test]
        public void EightShapes_AllPresent_FitTheirCell_AndFlatBase()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            Assert.AreEqual(8, CloudAtlas.ShapeCount);
            var hashes = new HashSet<int>();

            for (int s = 0; s < CloudAtlas.ShapeCount; s++)
            {
                Assert.Greater(Area(map, s), 300, "Sekil " + s + " bos ya da cok kucuk.");
                RectInt b = Bounds(map, s);
                RectInt cell = CloudAtlas.ShapeRect(s);
                Assert.Greater(b.xMin, cell.xMin, "Sekil " + s + " hucre kenarina degiyor (sol).");
                Assert.Less(b.xMax, cell.xMax, "Sekil " + s + " hucre kenarina degiyor (sag).");
                Assert.Less(b.yMax, cell.yMax, "Sekil " + s + " hucre kenarina degiyor (ust).");
                Assert.GreaterOrEqual(b.yMin - cell.yMin, 4, "Sekil " + s + " duz taban boslugu ihlal.");

                int h = 17;
                for (int y = cell.y; y < cell.yMax; y++)
                    for (int x = cell.x; x < cell.xMax; x++)
                        h = unchecked(h * 31 + At(map, x, y));
                Assert.IsTrue(hashes.Add(h), "Sekil " + s + " baska bir sekille ayni.");
            }
        }

        [Test]
        public void ShapeTypes_TinyIsSmallest_LongOnesAreWide()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            int tiny = Area(map, CloudAtlas.ShapeTiny);
            for (int s = 0; s < 7; s++)
                Assert.Less(tiny, Area(map, s), "Minik sekil en kucuk olmali (sekil " + s + ").");

            float maxRoundAspect = 0f;
            foreach (int s in new[] { 0, 1, 2 })
            {
                RectInt b = Bounds(map, s);
                maxRoundAspect = Mathf.Max(maxRoundAspect, b.width / (float)b.height);
            }
            foreach (int s in new[] { CloudAtlas.ShapeLongA, CloudAtlas.ShapeLongB })
            {
                RectInt b = Bounds(map, s);
                Assert.Greater(b.width / (float)b.height, maxRoundAspect, "Uzun yatay sekil " + s + " yuvarlak kumelerden yatay olmali.");
                Assert.Greater(b.width / (float)b.height, 3f);
            }
        }

        [Test]
        public void FogShapes_UseOnlyBaseAndMid_OthersUseAllFourTones()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            for (int s = 0; s < CloudAtlas.ShapeCount; s++)
            {
                HashSet<byte> tones = TonesIn(map, s);
                if (CloudAtlas.IsFogShape(s))
                    CollectionAssert.AreEquivalent(new[] { CloudAtlas.ToneBase, CloudAtlas.ToneMid }, tones, "Sis sekli " + s);
                else
                    Assert.AreEqual(4, tones.Count, "Sekil " + s + " dort tonu da icermeli.");
            }
        }

        [Test]
        public void LightTone_OnlyOnTopEdge_OneOrTwoPixels()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            int light = 0;
            for (int y = 0; y < CloudAtlas.Size; y++)
                for (int x = 0; x < CloudAtlas.Size; x++)
                {
                    if (At(map, x, y) != CloudAtlas.ToneLight) continue;
                    light++;
                    bool nearTop = At(map, x, y + 1) == CloudAtlas.ToneNone || At(map, x, y + 2) == CloudAtlas.ToneNone;
                    Assert.IsTrue(nearTop, "Isik tonu ust kenarin 2 pikselinden derinde: (" + x + "," + y + ")");
                }
            Assert.Greater(light, 100);
        }

        [Test]
        public void ShadeTone_MostlyOnLowerEdge()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            int shade = 0, shadeLow = 0;
            for (int y = 0; y < CloudAtlas.Size; y++)
                for (int x = 0; x < CloudAtlas.Size; x++)
                {
                    if (At(map, x, y) != CloudAtlas.ToneShade) continue;
                    shade++;
                    if (At(map, x, y - 1) == CloudAtlas.ToneNone || At(map, x, y - 2) == CloudAtlas.ToneNone || At(map, x, y - 3) == CloudAtlas.ToneNone)
                        shadeLow++;
                }
            Assert.Greater(shade, 100);
            Assert.Greater(shadeLow / (float)shade, 0.3f, "Golgenin onemli bir kismi alt kenarda olmali.");
        }

        [Test]
        public void ToneColor_FeverOne_BaseEqualsFeverCloud_AndZeroIsNormal()
        {
            Assert.IsTrue(Eq(Palette.CloudBase, CloudAtlas.ToneColor(CloudAtlas.ToneBase, 0f)));
            Assert.IsTrue(Eq(Palette.FeverCloud, CloudAtlas.ToneColor(CloudAtlas.ToneBase, 1f)));
            Assert.IsTrue(Eq(Palette.CloudShade, CloudAtlas.ToneColor(CloudAtlas.ToneShade, 0f)));
        }

        [Test]
        public void ShapeUv_CoversEachCellOnce()
        {
            float area = 0f;
            for (int s = 0; s < CloudAtlas.ShapeCount; s++)
            {
                Rect r = CloudAtlas.ShapeUv(s);
                area += r.width * r.height;
                Assert.GreaterOrEqual(r.xMin, 0f);
                Assert.LessOrEqual(r.xMax, 1f);
                Assert.GreaterOrEqual(r.yMin, 0f);
                Assert.LessOrEqual(r.yMax, 1f);
            }
            Assert.AreEqual(1f, area, 1e-5f);
        }
    }
}
