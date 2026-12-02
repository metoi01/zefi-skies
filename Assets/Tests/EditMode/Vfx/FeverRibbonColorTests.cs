using System;
using System.Text;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Vfx
{
    /// <summary>
    /// Gokkusagi seridi renk okunurlugu. Delta E (CIE76, sRGB D65 -&gt; Lab) bu testte
    /// hesaplanir; esikler sabit sayi (uretimden bagimsiz). Tablo: 6 bant x 5 biyomun yol zemini / serit cizgisi / kenari.
    /// </summary>
    public class FeverRibbonColorTests
    {
        private const double OuterMin = 20.0;     // dis bant (kirmizi, mor) yolla
        private const double NeighbourMin = 15.0; // komsu bantlar birbirinden
        private const double ContourMin = 20.0;   // kontur (yolun ustune binmis hali) yolla

        private static double Lin(double c) { return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        private static double F(double t) { return t > 0.008856 ? Math.Pow(t, 1.0 / 3.0) : 7.787 * t + 16.0 / 116.0; }

        private static double[] Lab(Color32 c)
        {
            double r = Lin(c.r / 255.0), g = Lin(c.g / 255.0), b = Lin(c.b / 255.0);
            double x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047;
            double y = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            double z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883;
            return new[] { 116 * F(y) - 16, 500 * (F(x) - F(y)), 200 * (F(y) - F(z)) };
        }

        private static double DeltaE(Color32 a, Color32 b)
        {
            double[] p = Lab(a), q = Lab(b);
            return Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]));
        }

        private static Color32 Over(Color32 top, Color32 under)
        {
            float a = top.a / 255f;
            return new Color32((byte)(top.r * a + under.r * (1 - a)), (byte)(top.g * a + under.g * (1 - a)),
                (byte)(top.b * a + under.b * (1 - a)), 255);
        }

        // KIRILIR: dis bant yolla karisirsa (eski ComboPalette kirmizi Sabah zemininde 14, lila Alacakaranlik'ta ~10),
        // komsu bantlar birbirine yaklasirsa ya da kontur yol ustunde okunmazsa.
        [Test]
        public void Bands_ReadAgainstEveryBiomeRoad_Table()
        {
            Color32[] bands = FeverRibbon.Bands;
            Assert.AreEqual(6, bands.Length, "6 bantli gokkusagi");
            var sb = new StringBuilder("[FEVER-DE] bant x yol (zemin/serit/kenar)\n");
            double worstOuter = double.MaxValue, worstContour = double.MaxValue;
            foreach (ThemeData t in ThemeData.All)
            {
                sb.Append(t.Name).Append(": ");
                for (int i = 0; i < bands.Length; i++)
                {
                    sb.Append(DeltaE(bands[i], t.RoadPink).ToString("0")).Append('/')
                      .Append(DeltaE(bands[i], t.RoadCream).ToString("0")).Append('/')
                      .Append(DeltaE(bands[i], t.RoadEdge).ToString("0")).Append("  ");
                }
                foreach (Color32 road in new[] { t.RoadPink, t.RoadCream })
                {
                    foreach (int i in new[] { 0, bands.Length - 1 })
                    {
                        double d = DeltaE(bands[i], road);
                        worstOuter = Math.Min(worstOuter, d);
                        Assert.GreaterOrEqual(d, OuterMin, t.Name + ": dis bant " + i + " yola karsi");
                    }
                    double c = DeltaE(Over(FeverRibbon.Contour, road), road);
                    worstContour = Math.Min(worstContour, c);
                    Assert.GreaterOrEqual(c, ContourMin, t.Name + ": kontur yola karsi");
                }
                sb.Append('\n');
            }
            for (int i = 1; i < bands.Length; i++)
            {
                double d = DeltaE(bands[i - 1], bands[i]);
                sb.Append("komsu ").Append(i - 1).Append('-').Append(i).Append(": ").Append(d.ToString("0.0")).Append('\n');
                Assert.GreaterOrEqual(d, NeighbourMin, "komsu bantlar " + (i - 1) + "-" + i);
            }
            sb.Append("en kotu dis bant ").Append(worstOuter.ToString("0.0")).Append(", en kotu kontur ").Append(worstContour.ToString("0.0"));
            TestContext.Out.WriteLine(sb.ToString());
            Debug.Log(sb.ToString());
        }

        // KIRILIR: seviye genislikleri (0,8 / 1,15 / 1,5) ya da sivri kuyruk bicimi degisirse.
        [Test]
        public void WidthTable_AndTaper()
        {
            Assert.AreEqual(0.8f, FeverRibbon.WidthFor(1), 1e-4f);
            Assert.AreEqual(1.15f, FeverRibbon.WidthFor(2), 1e-4f);
            Assert.AreEqual(1.5f, FeverRibbon.WidthFor(3), 1e-4f);
            Assert.AreEqual(1f, FeverRibbon.WidthProfile(0f, 2f), 1e-4f, "bas tam genislik");
            Assert.AreEqual(0.75f, FeverRibbon.WidthProfile(FeverRibbon.Lead, 2f), 1e-4f, "ayakta %75");
            Assert.AreEqual(0.3f, FeverRibbon.WidthProfile(FeverRibbon.Lead + 2f, 2f), 1e-4f, "kuyruk ucu %30");
            Assert.GreaterOrEqual(FeverRibbon.Opacity, 0.85f, "opak govde");
        }
    }
}
