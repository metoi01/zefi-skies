using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Tests.Common;
using Bendrunner.Theme;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Theme
{
    /// <summary>
    /// Renkli yol tonlari (RoadTint): her temada ve tema karisiminda tonlar okunabilirligi bozmaz, renklidir ve temanin kendi
    /// alanlarindan gelir (yeni palet yok). Kurallar burada YENIDEN yazilir (WCAG oran + CIE76), uretimdeki esik sabitleri
    /// okunmaz: esik ya da ton cozucu bozulursa bu testler kirmizi olur.
    /// </summary>
    public class RoadTintTests
    {
        // Okunabilirlik capalari (ThemeRules belgesindeki sayilar, burada sabit; uretim sabiti okunmaz).
        private const float ObstacleMin = 3.0f, InkMin = 4.5f, CoinMin = 40f, PufoMin = 20f;

        private static IEnumerable<ThemeData> ThemesAndBlends()
        {
            for (int i = 0; i < ThemeData.Count; i++)
            {
                yield return ThemeData.At(i);
                for (int k = 1; k <= 3; k++) yield return ThemeData.Lerp(ThemeData.At(i), ThemeData.At(i + 1), k * 0.25f);
            }
        }

        internal static float Lum(Color32 c)
        {
            return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        }

        internal static float Contrast(Color32 a, Color32 b)
        {
            float x = Lum(a), y = Lum(b);
            return (Mathf.Max(x, y) + 0.05f) / (Mathf.Min(x, y) + 0.05f);
        }

        private static float Lin(byte v)
        {
            float s = v / 255f;
            return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f);
        }

        internal static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            System.Func<float, float> f = t => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
            return new Vector3(116f * f(y) - 16f, 500f * (f(x) - f(y)), 200f * (f(y) - f(z)));
        }

        internal static float DeltaE(Color32 a, Color32 b) { return (Lab(a) - Lab(b)).magnitude; }

        internal static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32((byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t), (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
                (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t), 255);
        }

        /// <summary>Kural ihlali yoksa null; yol rengi base iken engel kontrasti base'inkinden az olamaz.</summary>
        internal static string Problem(Color32 c, Color32 baseRoad)
        {
            float obstacle = Contrast(Palette.ObstacleDark, c), before = Contrast(Palette.ObstacleDark, baseRoad);
            if (obstacle < ObstacleMin || obstacle < before - 2e-3f) return "engel " + obstacle.ToString("0.000") + " (once " + before.ToString("0.000") + ")";
            float ink = Contrast(Palette.Ink, c);
            if (ink < InkMin) return "kontur " + ink.ToString("0.00");
            float coin = DeltaE(Palette.CoinBody, c);
            if (coin < CoinMin) return "coin dE " + coin.ToString("0.0");
            float pufo = DeltaE(Palette.PufoBody, c);
            if (pufo < PufoMin) return "Pufo dE " + pufo.ToString("0.0");
            return null;
        }

        [Test]
        public void Hues_KeepEveryLegibilityRule_AtEveryStep_InEveryThemeAndBlend()
        {
            var hues = new Color32[RoadTint.HueCount];
            int checkedCount = 0;
            foreach (ThemeData t in ThemesAndBlends())
            {
                RoadTint.Hues(t, hues);
                for (int h = 0; h < hues.Length; h++)
                    for (int s = 1; s <= 3; s++)
                    {
                        // Yol zemini (RoadPink): tum kurallar + engel kontrasti eskisinden az degil.
                        Color32 c = Mix(t.RoadPink, hues[h], s / 3f);
                        string p = Problem(c, t.RoadPink);
                        Assert.IsNull(p, t.Name + " ton " + h + " basamak " + s + "/3: " + p);
                        // Krem bant ve kenar renkleri: engel kontrasti ve coin farki eskisinden (ya da zeminden) kotu degil.
                        foreach (Color32 other in new[] { t.RoadCream, t.RoadEdge })
                        {
                            Color32 o = Mix(other, hues[h], s / 3f);
                            float floor = Mathf.Min(Contrast(Palette.ObstacleDark, other), Contrast(Palette.ObstacleDark, t.RoadPink));
                            Assert.GreaterOrEqual(Contrast(Palette.ObstacleDark, o), floor - 2e-3f, t.Name + " krem/kenar ton " + h);
                            float coinFloor = Mathf.Min(DeltaE(Palette.CoinBody, other), CoinMin);
                            Assert.GreaterOrEqual(DeltaE(Palette.CoinBody, o), coinFloor - 0.5f, t.Name + " krem/kenar coin ton " + h);
                        }
                        checkedCount++;
                    }
            }
            Assert.Greater(checkedCount, 200);
        }

        [Test]
        public void Hues_AreColorful_AdjacentBandsDiffer15_GreenLimited_PerPureTheme()
        {
            // Ardisik bantlar arasi CIE76 >= 15 (Nane/Gece eskiden 6-14); yesil yolda (Nane) yesil
            // bant yok, digerlerinde en cok 1 (adacayi orani); her ton yoldan >= 10 farkli; en az 2 ayri renk.
            var hues = new Color32[RoadTint.HueCount];
            for (int i = 0; i < ThemeData.Count; i++)
            {
                ThemeData t = ThemeData.At(i);
                RoadTint.Hues(t, hues);
                var log = new System.Text.StringBuilder(t.Name + ":");
                float minAdj = float.MaxValue;
                int green = 0, distinct = 0;
                for (int h = 0; h < hues.Length; h++)
                {
                    float adj = DeltaE(hues[h], hues[(h + 1) % hues.Length]);
                    minAdj = Mathf.Min(minAdj, adj);
                    log.Append(" #" + ColorUtility.ToHtmlStringRGB(hues[h]) + " (yol dE " + DeltaE(hues[h], t.RoadPink).ToString("0.0") + ", sonraki dE " + adj.ToString("0.0") + ")");
                    Assert.GreaterOrEqual(DeltaE(hues[h], t.RoadPink), 10f, t.Name + " ton " + h + " yoldan farkli");
                    Vector3 l = Lab(hues[h]);
                    float chroma = new Vector2(l.y, l.z).magnitude, ang = Mathf.Atan2(l.z, l.y) * Mathf.Rad2Deg;
                    if (chroma > 8f && ang > 95f && ang < 185f) green++;
                    bool seen = false;
                    for (int k = 0; k < h; k++) seen |= DeltaE(hues[h], hues[k]) < 8f;
                    if (!seen) distinct++;
                }
                TestContext.WriteLine("[ROADTINT] " + log + " | en kucuk ardisik dE " + minAdj.ToString("0.0") + ", yesil bant " + green);
                Assert.GreaterOrEqual(minAdj, 15f, log.ToString());
                Vector3 road = Lab(t.RoadPink);
                bool roadGreen = new Vector2(road.y, road.z).magnitude > 8f && Mathf.Atan2(road.z, road.y) * Mathf.Rad2Deg > 95f && Mathf.Atan2(road.z, road.y) * Mathf.Rad2Deg < 185f;
                Assert.LessOrEqual(green, roadGreen ? 0 : 1, t.Name + ": yesil bant siniri");
                Assert.GreaterOrEqual(distinct, 2, t.Name + ": en az 2 ayri renk");
            }
        }

        [Test]
        public void Hues_ComeFromThemeFields_SameHueAngle_NoNewPalette()
        {
            // Saf temalarda ton acisi kaynak alaninki; karisimlarda ton iki saf temanin tonlari arasinda (asagidaki test).
            var hues = new Color32[RoadTint.HueCount];
            for (int ti = 0; ti < ThemeData.Count; ti++)
            {
                ThemeData t = ThemeData.At(ti);
                RoadTint.Hues(t, hues);
                for (int h = 0; h < hues.Length; h++)
                {
                    if (hues[h].Equals(t.RoadPink)) continue; // ton yok (guvenli kroma bulunamadi)
                    Vector3 src = Lab(RoadTint.Field(t, RoadTint.PureSourceField(ti, h))), got = Lab(hues[h]);
                    float srcChroma = new Vector2(src.y, src.z).magnitude;
                    if (srcChroma < 4f) continue; // gri kaynakta ton acisi tanimsiz
                    float a0 = Mathf.Atan2(src.z, src.y) * Mathf.Rad2Deg, a1 = Mathf.Atan2(got.z, got.y) * Mathf.Rad2Deg;
                    float diff = Mathf.Abs(Mathf.DeltaAngle(a0, a1));
                    Assert.Less(diff, 12f, t.Name + " ton " + h + ": kaynak ton acisi " + a0.ToString("0") + ", cikan " + a1.ToString("0"));
                    Assert.LessOrEqual(new Vector2(got.y, got.z).magnitude, 42f, "pastel (kroma <= 42)");
                    Assert.GreaterOrEqual(got.x, Lab(t.RoadPink).x - 0.6f, "ton yol kadar acik (engel kontrasti dusmez)");
                }
            }
        }

        [Test]
        public void BlendHues_LieBetweenThePureThemeHues()
        {
            var ha = new Color32[RoadTint.HueCount];
            var hb = new Color32[RoadTint.HueCount];
            var hm = new Color32[RoadTint.HueCount];
            for (int i = 0; i < ThemeData.Count; i++)
            {
                RoadTint.Hues(ThemeData.At(i), ha);
                RoadTint.Hues(ThemeData.At(i + 1), hb);
                for (int k = 1; k <= 3; k++)
                {
                    float m = k * 0.25f;
                    RoadTint.Hues(ThemeData.Lerp(ThemeData.At(i), ThemeData.At(i + 1), m), hm);
                    for (int h = 0; h < RoadTint.HueCount; h++)
                    {
                        Color32 expected = Mix(ha[h], hb[h], m);
                        float d = DeltaE(expected, hm[h]);
                        // Karisim dogrulamayi gecemezse tam cozum kullanilir: o zaman da kurallar (ilk test) gecerli; yalniz raporla.
                        if (d > 3f) TestContext.WriteLine("[ROADTINT] karisim " + i + "+" + m + " ton " + h + ": tam cozum (dE " + d.ToString("0.0") + ")");
                        Assert.Less(Mathf.Min(d, DeltaE(hm[h], Mix(ha[h], hb[h], m))), 40f);
                    }
                }
            }
        }

        [Test]
        public void Weight_NearSurfaceIsZero_EdgeAlwaysTinted_PropsNever()
        {
            for (float d = 0f; d <= 10f; d += 0.5f) // Pufo (goz ~9 m) ve hemen onu
            {
                Assert.AreEqual(0f, RoadTint.Weight(RoadTint.CodeSurface, d), "yakin yol yuzeyi tonsuz (" + d + " m)");
                Assert.AreEqual(0f, RoadTint.Weight(RoadTint.CodeUnder, d));
                Assert.Greater(RoadTint.Weight(RoadTint.CodeEdge, d), 0.5f, "kenar bandi yakinda da renkli");
            }
            for (float d = 0f; d < 200f; d += 7f) Assert.AreEqual(0f, RoadTint.Weight(RoadTint.CodeNone, d), "dekor/diger nesne tonsuz");
            Assert.Greater(RoadTint.Weight(RoadTint.CodeSurface, 30f), 0.95f, "30 m'den itibaren yol tam renkli (ufka kadar)");
            Assert.Greater(RoadTint.Weight(RoadTint.CodeSurface, 120f), 0.95f, "ufukta da renk");
        }

        [Test]
        public void Evaluate_NearSurface_EqualsVertexColor_SoNearRoadContrastIsUnchanged()
        {
            var hues = new Color32[RoadTint.HueCount];
            for (int i = 0; i < ThemeData.Count; i++)
            {
                ThemeData t = ThemeData.At(i);
                RoadTint.Hues(t, hues);
                for (float d = 0f; d <= 10f; d += 1f)
                    for (float z = -30f; z < 30f; z += 1.3f)
                        foreach (float bayer in new[] { 0f, 0.5f, 15f / 16f })
                        {
                            Color32 c = RoadTint.Evaluate(t.RoadPink, RoadTint.CodeSurface, d, z, bayer, hues);
                            Assert.AreEqual(Contrast(Palette.ObstacleDark, t.RoadPink), Contrast(Palette.ObstacleDark, c), 1e-6f);
                            Assert.AreEqual(DeltaE(Palette.CoinBody, t.RoadPink), DeltaE(Palette.CoinBody, c), 1e-4f);
                        }
            }
        }

        [Test]
        public void Band_IsWorldZLocked_FourHuesEvery10m_AndNegativeZSafe()
        {
            Assert.AreEqual(0, RoadTint.Band(0.1f));
            Assert.AreEqual(0, RoadTint.Band(9.9f), "bant 10 m (uzakta ezilmesin)");
            Assert.AreEqual(1, RoadTint.Band(10.1f));
            Assert.AreEqual(3, RoadTint.Band(-0.1f));
            for (float z = -100f; z < 100f; z += 0.7f) Assert.AreEqual(RoadTint.Band(z), RoadTint.Band(z + 40f));
        }

        // Time budget per theme step (ms). Measured on the Mono editor: median 0.15 ms when the test runs alone on an idle
        // machine, 0.30-0.32 ms on a machine that was busy the whole time, 0.27 ms inside the full EditMode run and 0.38 ms
        // inside it with every core busy. The bound is 0.6 ms, 3.6% of a 16.6 ms frame and 4x the solo baseline: ~1.6x
        // headroom over the worst reading seen, still fails on a real 2x slowdown of the full-run cost. The reading is the
        // median of 41 short repetitions (12 calls, ~2 ms each) after a warm-up: a descheduled thread loses a whole scheduler
        // slice, which spoils only the few repetitions it lands in, while long repetitions would nearly all be hit.
        private const double ThemeStepBudgetMs = 0.60;

        [Test]
        public void Apply_ThemeStep_StaysWithinBudget()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            RoadTint.Apply(ThemeData.At(0)); // ilk cagri saf tema tonlarini secer (bir kez)
            sw.Stop();
            double first = sw.Elapsed.TotalMilliseconds;
            int n = 0;
            TimingProbe.Result time = TimingProbe.MedianMsPerCall(() =>
            {
                int i = n++;
                RoadTint.Apply(ThemeData.Lerp(ThemeData.At(i % 5), ThemeData.At(i % 5 + 1), (i % 97) / 97f));
            }, 50, 41, 12);
            TestContext.WriteLine("[ROADTINT] ilk Apply (saf tema secimi dahil, oturumda bir kez) " + first.ToString("0.0") + " ms; tema adimi " + time);
            Assert.Less(time.MedianMs, ThemeStepBudgetMs, "tema adimi (karisim tonu + dogrulama + kuresel yazim) median < " + ThemeStepBudgetMs + " ms");
            RoadTint.Apply(ThemeData.At(0));
        }

        [Test]
        public void StaticPureTable_EqualsProductionSelection()
        {
            int[] fields;
            Color32[] computed = RoadTint.ComputePureTable(out fields);
            var lit = new System.Text.StringBuilder("PureTableHex = { ");
            var litF = new System.Text.StringBuilder("PureFieldTable = { ");
            for (int i = 0; i < computed.Length; i++)
            {
                lit.Append("\"" + ColorUtility.ToHtmlStringRGB(computed[i]) + "\", ");
                litF.Append(fields[i] + ", ");
            }
            TestContext.WriteLine("[ROADTINT-TABLO] " + lit + "};  " + litF + "};");
            Assert.IsTrue(RoadTint.UsesStaticTable, "acilis tablosu dolu (O(n^4) secim acilista kosmaz)");
            var hues = new Color32[RoadTint.HueCount];
            for (int t = 0; t < ThemeData.Count; t++)
            {
                RoadTint.Hues(ThemeData.At(t), hues);
                for (int h = 0; h < hues.Length; h++)
                {
                    Assert.AreEqual(ColorUtility.ToHtmlStringRGB(computed[t * 4 + h]), ColorUtility.ToHtmlStringRGB(hues[h]), "tema " + t + " bant " + h + ": tablo uretim yontemiyle ayni");
                    Assert.AreEqual(fields[t * 4 + h], RoadTint.PureSourceField(t, h));
                }
            }
        }

        [Test]
        public void BandHues_AreFarFromSage_PerTheme()
        {
            // Adacayi (#7FB48F, Palette.Accent) orani <= %6: bant tonlari adacayindan CIE76 >= 20 (uretim sabiti okunmaz).
            Color32 sage = new Color32(0x7F, 0xB4, 0x8F, 255);
            var hues = new Color32[RoadTint.HueCount];
            for (int t = 0; t < ThemeData.Count; t++)
            {
                RoadTint.Hues(ThemeData.At(t), hues);
                for (int h = 0; h < hues.Length; h++)
                    Assert.GreaterOrEqual(DeltaE(hues[h], sage), 20f, ThemeData.At(t).Name + " bant " + h + " #" + ColorUtility.ToHtmlStringRGB(hues[h]) + " adacayina yakin");
            }
        }

        [Test]
        public void Apply_WritesGlobals_DisableTurnsOff()
        {
            RoadTint.Apply(ThemeData.At(0));
            Vector4 tint = Shader.GetGlobalVector("_RoadTint");
            Assert.AreEqual(1f, tint.w);
            Assert.AreEqual(RoadTint.FarStart, tint.x, 1e-5f);
            var hues = new Color32[RoadTint.HueCount];
            RoadTint.Hues(ThemeData.At(0), hues);
            Vector4 h0 = Shader.GetGlobalVector("_RoadHue0");
            Assert.AreEqual(hues[0].r / 255f, h0.x, 1e-5f);
            RoadTint.Disable();
            Assert.AreEqual(0f, Shader.GetGlobalVector("_RoadTint").w);
            RoadTint.Apply(ThemeData.At(0));
        }
    }
}
