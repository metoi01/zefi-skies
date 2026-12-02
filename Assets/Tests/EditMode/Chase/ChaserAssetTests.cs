using System;
using Bendrunner.Audio;
using Bendrunner.Chaser;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Visual;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Chase
{
    /// <summary>Grumbo mesh butcesi ve renkleri, HUD dither dokusu, Grumbo sesleri (sentez olculeri).</summary>
    public class ChaserAssetTests
    {
        [Test]
        public void GrumboMeshes_EachPartAtMost300Vertices_PaletteColorsOnly()
        {
            var meshes = new System.Collections.Generic.List<Mesh>();
            for (int i = 0; i < GrumboFactory.PuffCount; i++) meshes.Add(GrumboFactory.PuffMesh(i));
            meshes.Add(GrumboFactory.EyesMesh);
            meshes.Add(GrumboFactory.CheekMesh);
            meshes.Add(GrumboFactory.BrowMesh);
            meshes.Add(GrumboFactory.DropMesh);
            Assert.AreEqual(5, GrumboFactory.PuffCount, "5 kureden bulut govde");
            var allowed = new[] { Palette.CloudShade, Palette.ObstacleDark, Palette.CloudMid, Palette.Ink };
            foreach (Mesh m in meshes)
            {
                Assert.LessOrEqual(m.vertexCount, GrumboFactory.MaxVerticesPerPart, m.name);
                foreach (Color32 c in m.colors32)
                {
                    bool ok = false;
                    foreach (Color32 a in allowed) ok |= a.r == c.r && a.g == c.g && a.b == c.b;
                    Assert.IsTrue(ok, m.name + " paletin disinda renk: " + c);
                    Assert.IsFalse(c.r > 200 && c.g < 80 && c.b < 80, "kirmizi yok");
                }
            }
        }

        [Test]
        public void EdgeDither_BottomRowFull_ThinsUpward()
        {
            Texture2D t = ChaserEdge.DitherTexture();
            Assert.AreEqual(ChaseTuning.EdgeMaxInternalPixels, t.height);
            Assert.AreEqual(FilterMode.Point, t.filterMode);
            Color32[] px = t.GetPixels32();
            int lower = 0, upper = 0, top = 0;
            for (int y = 0; y < t.height; y++)
            {
                int on = 0;
                for (int x = 0; x < t.width; x++)
                {
                    Color32 c = px[y * t.width + x];
                    if (c.a > 0)
                    {
                        on++;
                        Assert.AreEqual(Palette.CloudShade.r, c.r);
                        Assert.AreEqual(Palette.CloudShade.b, c.b);
                    }
                }
                if (y == 0) Assert.AreEqual(t.width, on, "alt satir dolu");
                if (y < t.height / 2) lower += on; else upper += on;
                if (y == t.height - 1) top = on;
            }
            // Bayer deseni satir satir dalgalanir; yogunluk yarilar ve en ust satirda olculur.
            Assert.Greater(lower, upper, "yukari dogru seyrelir (alt yari daha dolu)");
            Assert.LessOrEqual(top, 1, "en ust satir seyrek");
        }

        private static double Peak(float[] d)
        {
            double p = 0;
            foreach (float s in d) p = Math.Max(p, Math.Abs(s));
            return p;
        }

        // Pencerede pozitif yonlu sifir gecisinden frekans (Hz).
        private static double ZeroCrossHz(float[] d, int from, int count)
        {
            int n = 0, first = -1, last = -1;
            for (int i = from + 1; i < from + count; i++)
            {
                if (d[i - 1] <= 0f && d[i] > 0f)
                {
                    if (first < 0) first = i;
                    last = i;
                    n++;
                }
            }
            return (n - 1) * ChaserSynth.SampleRate / (double)(last - first);
        }

        [Test]
        public void Hum_110Hz_WithHalfHertzWobble_SeamlessLoop_Quiet()
        {
            float[] h = ChaserSynth.RenderHum();
            Assert.AreEqual(2 * ChaserSynth.SampleRate, h.Length, "bir genlik dalgasi periyodu (2 sn)");
            Assert.AreEqual(110.0, ZeroCrossHz(h, 0, h.Length), 0.5);
            Assert.LessOrEqual(20 * Math.Log10(Peak(h)), ChaserSynth.HumPeakDbfs + 0.01, "alcak");
            // Genlik dalgasi: periyodun ortasi (1 sn) tepe, uclar dip (HumFloor).
            double mid = 0, edge = 0;
            int w = ChaserSynth.SampleRate / 110 + 1;
            for (int i = 0; i < w; i++) { mid = Math.Max(mid, Math.Abs(h[h.Length / 2 + i])); edge = Math.Max(edge, Math.Abs(h[i])); }
            Assert.AreEqual(ChaserSynth.HumFloor, edge / mid, 0.05, "0,5 Hz dalga: dip / tepe");
            // Dongu dikissiz: son ornekten ilk ornege adim, ortalama adimdan buyuk degil.
            double maxStep = 0;
            for (int i = 1; i < h.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(h[i] - h[i - 1]));
            Assert.LessOrEqual(Math.Abs(h[0] - h[h.Length - 1]), maxStep * 1.01);
        }

        [Test]
        public void ShookOffJingle_G4ThenC4_Descending_Minus18Dbfs()
        {
            float[] j = ChaserSynth.RenderJingle();
            Assert.AreEqual(-18.0, 20 * Math.Log10(Peak(j)), 0.05);
            int offset = (int)Math.Round(ChaserSynth.SecondNoteOffset * ChaserSynth.SampleRate);
            Assert.Greater(offset, ChaserSynth.SampleRate / 20, "ikinci nota birincinin zarfi inince");
            double first = ZeroCrossHz(j, 0, offset - 10);
            double second = ZeroCrossHz(j, offset + ChaserSynth.SampleRate / 20, ChaserSynth.SampleRate / 8);   // nota 0,32 sn: govdesinden olc
            Assert.AreEqual(ChaserSynth.NoteG4, first, 6.0, "ilk nota G4");
            Assert.AreEqual(ChaserSynth.NoteC4, second, 6.0, "ikinci nota C4 (inen)");
        }
    }
}
