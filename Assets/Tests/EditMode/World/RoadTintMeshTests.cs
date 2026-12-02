using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Renkli yol mesh tarafi: kose alfasi bolge kodu tasir (Surface 254, Edge 253, Under 252, Prop 255), tema boyamasi ve delik
    /// kesimi kodu korur; mesh duzeni ve kose sayisi degismez (bellek/kose butcesi). Olcum: gercek mesh kose renkleri +
    /// shader'a giden kuresel degerler (Shader.GetGlobalVector) shader formulunun bu testteki bagimsiz kopyasiyla boyanir;
    /// engel/coin/Pufo/kontur ayrismasi eski kose rengine gore kotu olamaz.
    /// </summary>
    public class RoadTintMeshTests
    {
        private const float L = 19f;

        [TearDown]
        public void TearDown()
        {
            RoadProfiles.Release();
        }

        private static byte ExpectedAlpha(RoadPart part)
        {
            switch (part)
            {
                case RoadPart.Surface: return 254;
                case RoadPart.Edge: return 253;
                case RoadPart.Under: return 252;
                default: return 255;
            }
        }

        private static void AssertCodes(Mesh m, string what)
        {
            var uv = new List<Vector2>();
            m.GetUVs(0, uv);
            Color32[] c = m.colors32;
            Assert.AreEqual(uv.Count, c.Length);
            var seen = new HashSet<byte>();
            for (int i = 0; i < c.Length; i++)
            {
                RoadPart part = (RoadPart)Mathf.RoundToInt(uv[i].y);
                Assert.AreEqual(ExpectedAlpha(part), c[i].a, what + " kose " + i + " (" + part + ")");
                seen.Add(c[i].a);
            }
            Assert.IsTrue(seen.Contains(254) && seen.Contains(253), what + ": yuzey ve kenar kodlu");
        }

        [Test]
        public void EveryProfile_VertexAlphaCarriesRegionCode_AndThemeRecolorKeepsIt()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
                for (int k = 0; k < 3; k++)
                    AssertCodes(RoadProfiles.MeshFor(b, k * L, L), "biyom " + b + " faz " + k);

            RoadProfiles.SetThemeAll(ThemeData.Lerp(ThemeData.At(2), ThemeData.At(3), 0.4f));
            for (int b = 0; b < RoadProfiles.Count; b++) AssertCodes(RoadProfiles.MeshFor(b, 0f, L), "SetThemeAll sonrasi biyom " + b);
            RoadProfiles.SetTheme(1, ThemeData.At(4));
            AssertCodes(RoadProfiles.MeshFor(1, 0f, L), "SetTheme sonrasi");

            Mesh m = RoadMeshBuilder.Build(RoadProfiles.StarBridge, L, 0f, ThemeData.At(4));
            try
            {
                Color32[] scratch = null;
                RoadMeshBuilder.Recolor(m, ThemeData.At(0), ref scratch);
                AssertCodes(m, "Recolor sonrasi");
            }
            finally { Object.DestroyImmediate(m); }
        }

        [Test]
        public void CutLanes_KeepsRegionCodes()
        {
            Mesh full = RoadMeshBuilder.Build(RoadProfiles.MintTerrace, L, 3f, ThemeData.At(1));
            Mesh cut = RoadMeshBuilder.CutLanes(full, 5);
            try
            {
                AssertCodes(cut, "delikli");
                byte[] slots = RoadMeshBuilder.SlotsOf(cut);
                var table = new Color32[RoadPalette.SlotCount];
                RoadPalette.Fill(ThemeData.At(3), table);
                var shared = new Color32[slots.Length];
                RoadMeshBuilder.RecolorSlots(cut, slots, table, shared);
                AssertCodes(cut, "delikli + RecolorSlots");
            }
            finally
            {
                Object.DestroyImmediate(full);
                Object.DestroyImmediate(cut);
            }
        }

        // Olculen eski degerler (2026-12-01, main 73427fe): kose duzeni 4 oznitelik, 19 m faz 0 kose sayilari.
        private static readonly int[] BaselineVertices19 = { 452, 542, 478, 452, 456 };

        [Test]
        public void MeshLayoutAndVertexCount_Unchanged_NoExtraMemory()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                Mesh m = RoadProfiles.MeshFor(b, 0f, L);
                VertexAttributeDescriptor[] attrs = m.GetVertexAttributes();
                var names = new List<VertexAttribute>();
                foreach (VertexAttributeDescriptor a in attrs) names.Add(a.attribute);
                CollectionAssert.AreEquivalent(new[] { VertexAttribute.Position, VertexAttribute.Normal, VertexAttribute.Color, VertexAttribute.TexCoord0 }, names,
                    "ek kose kanali yok (bellek artmaz)");
                foreach (VertexAttributeDescriptor a in attrs)
                    if (a.attribute == VertexAttribute.Color) Assert.AreEqual(VertexAttributeFormat.UNorm8, a.format, "renk 4 bayt");
                TestContext.WriteLine("[ROADMEM] biyom " + b + " 19 m faz 0: " + m.vertexCount + " kose (eski " + BaselineVertices19[b] + ")");
                Assert.LessOrEqual(m.vertexCount, BaselineVertices19[b], "kose sayisi artmadi");
            }
        }

        // ---- shader formulunun bagimsiz kopyasi (PixelToonPlain frag/vert), kuresel degerlerden

        private static Color32 Shade(Color32 v, float eye, float worldZ, float bayer)
        {
            Vector4 tint = Shader.GetGlobalVector("_RoadTint"), wv = Shader.GetGlobalVector("_RoadTintW");
            float code = Mathf.Floor((1f - v.a / 255f) * 255f + 0.5f);
            float far = Mathf.Clamp01((eye - tint.x) * tint.y);
            float w = code == 1f ? far * wv.x : code == 2f ? Mathf.Lerp(wv.y, wv.z, far) : code == 3f ? far * wv.w : 0f;
            w *= tint.w;
            if (w <= 0f) return new Color32(v.r, v.g, v.b, 255);
            float tw = Mathf.Clamp01(Mathf.Floor(w * 3f + bayer) / 3f);
            float band = Mathf.Floor(worldZ * tint.z) % 4f;
            if (band < 0f) band += 4f;
            Vector4 hue = Shader.GetGlobalVector(band < 0.5f ? "_RoadHue0" : band < 1.5f ? "_RoadHue1" : band < 2.5f ? "_RoadHue2" : "_RoadHue3");
            float t = tw * hue.w;
            return new Color32(B(v.r / 255f + (hue.x - v.r / 255f) * t), B(v.g / 255f + (hue.y - v.g / 255f) * t), B(v.b / 255f + (hue.z - v.b / 255f) * t), 255);
        }

        private static byte B(float f) { return (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255); }

        [Test]
        public void RenderedRoadColors_FromGlobals_NeverWorseForObstacleCoinPufoInk_ThanBefore()
        {
            int samples = 0;
            for (int theme = 0; theme < ThemeData.Count; theme++)
            {
                ThemeData t = ThemeData.At(theme);
                RoadProfiles.SetThemeAll(t);
                Mesh m = RoadProfiles.MeshFor(theme, 0f, L);
                var uv = new List<Vector2>();
                m.GetUVs(0, uv);
                Color32[] cols = m.colors32;
                var bases = new HashSet<int>();
                for (int i = 0; i < cols.Length; i++)
                {
                    RoadPart part = (RoadPart)Mathf.RoundToInt(uv[i].y);
                    if (part != RoadPart.Surface) continue; // engel ve coin yol yuzeyinde durur
                    int key = cols[i].r | (cols[i].g << 8) | (cols[i].b << 16) | (cols[i].a << 24);
                    if (!bases.Add(key)) continue;
                    Color32 before = new Color32(cols[i].r, cols[i].g, cols[i].b, 255);
                    float obsBefore = Legibility.Contrast(Palette.ObstacleDark, before);
                    float coinBefore = Legibility.DeltaE(Palette.CoinBody, before);
                    float pufoBefore = Legibility.DeltaE(Palette.PufoBody, before);
                    float inkBefore = Legibility.Contrast(Palette.Ink, before);
                    foreach (float eye in new[] { 4f, 9f, 11f, 14f, 18f, 22f, 30f, 45f, 62f, 90f })
                        for (float z = 0.3f; z < 40f; z += 10f)
                            foreach (float bayer in new[] { 0f, 7f / 16f, 15f / 16f })
                            {
                                Color32 c = Shade(cols[i], eye, z, bayer);
                                float obs = Legibility.Contrast(Palette.ObstacleDark, c);
                                float coin = Legibility.DeltaE(Palette.CoinBody, c);
                                float pufo = Legibility.DeltaE(Palette.PufoBody, c);
                                float ink = Legibility.Contrast(Palette.Ink, c);
                                string at = t.Name + " " + eye + " m z " + z + ": ";
                                Assert.GreaterOrEqual(obs, Mathf.Min(obsBefore, Legibility.Contrast(Palette.ObstacleDark, t.RoadPink)) - 2e-3f, at + "engel");
                                Assert.GreaterOrEqual(ink, Mathf.Min(inkBefore, 4.5f) - 1e-3f, at + "kontur");
                                Assert.GreaterOrEqual(coin, Mathf.Min(coinBefore, 40f) - 0.5f, at + "coin");
                                Assert.GreaterOrEqual(pufo, Mathf.Min(pufoBefore, 20f) - 0.5f, at + "Pufo");
                                if (eye <= 9.5f) // Pufo (goz ~9 m): yalin yol
                                {
                                    Assert.AreEqual(before.r, c.r, at + "yakin yol degismez");
                                    Assert.AreEqual(before.g, c.g);
                                    Assert.AreEqual(before.b, c.b);
                                }
                                samples++;
                            }
                }
            }
            Assert.Greater(samples, 300);
        }

        [Test]
        public void FarRoad_IsActuallyColorful_FromGlobals()
        {
            for (int theme = 0; theme < ThemeData.Count; theme++)
            {
                ThemeData t = ThemeData.At(theme);
                RoadProfiles.SetThemeAll(t);
                Color32 v = RoadMeshBuilder.Tinted(t.RoadPink, RoadPart.Surface);
                var bands = new List<Color32>();
                for (float z = 0.5f; z < 40f; z += 10f) bands.Add(Shade(v, 90f, z, 0.5f));
                float minAdj = float.MaxValue;
                for (int i = 0; i < bands.Count; i++) minAdj = Mathf.Min(minAdj, Legibility.DeltaE(bands[i], bands[(i + 1) % bands.Count]));
                Assert.GreaterOrEqual(minAdj, 15f, t.Name + ": uzak yolda ardisik bantlar arasi dE >= 15");
                Color32 edge = RoadMeshBuilder.Tinted(t.RoadEdge, RoadPart.Edge);
                Assert.Greater(Legibility.DeltaE(Shade(edge, 10f, 0.5f, 0.5f), t.RoadEdge), 6f, t.Name + ": yakin kenar bandi renkli");
            }
        }
    }

    /// <summary>WCAG oran ve CIE76 (bagimsiz kopya; uretim ThemeRules'u okunmaz).</summary>
    internal static class Legibility
    {
        private static float Lin(byte v)
        {
            float s = v / 255f;
            return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f);
        }

        private static float Lum(Color32 c) { return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b); }

        public static float Contrast(Color32 a, Color32 b)
        {
            float x = Lum(a), y = Lum(b);
            return (Mathf.Max(x, y) + 0.05f) / (Mathf.Min(x, y) + 0.05f);
        }

        private static float F(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }

        private static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            return new Vector3(116f * F(y) - 16f, 500f * (F(x) - F(y)), 200f * (F(y) - F(z)));
        }

        public static float DeltaE(Color32 a, Color32 b) { return (Lab(a) - Lab(b)).magnitude; }
    }
}
