using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.BiomeDecor
{
    // Dunya cesitliligi: hareket modelleri (SwayBody, RotorBody), aurora, yildiz/ay, atesbocegi nabzi.
    public class BiomeMotionTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void SwayBody_SelfSustains_AmplitudeAndFrequencyFromModel()
        {
            var s = new SwayBody(0.35f, 0.25f, 0.35f, 0.16f);
            s.Rest(0.9f);
            for (int i = 0; i < 60 * 30; i++) s.Step(Dt, false);

            float max = 0f;
            int crossings = 0;
            float prev = s.Value;
            const int frames = 60 * 40;
            for (int i = 0; i < frames; i++)
            {
                s.Step(Dt, false);
                max = Mathf.Max(max, Mathf.Abs(s.Value));
                if ((prev < 0f) != (s.Value < 0f)) crossings++;
                prev = s.Value;
            }
            float hz = crossings / 2f / (frames * Dt);
            Assert.AreEqual(s.Amplitude, max, s.Amplitude * 0.15f, "genlik modelden");
            Assert.AreEqual(s.Hz, hz, s.Hz * 0.15f, "frekans modelden");
            Assert.AreEqual(0.25f * Mathf.Sqrt(1f - 0.35f * 0.35f), s.Hz, 1e-5f);
        }

        [Test]
        public void SwayBody_ReducedMotion_RestsAtZero_AndResumes()
        {
            var s = new SwayBody(0.35f, 0.3f, 0.35f, 1f);
            s.Rest(0.2f);
            for (int i = 0; i < 120; i++) s.Step(Dt, false);
            Assert.Greater(Mathf.Abs(s.Value), 0.01f, "kontrol: salinir");
            s.Step(Dt, true);
            Assert.AreEqual(0f, s.Value, 1e-6f);
            Assert.AreEqual(0f, s.Velocity, 1e-6f);
            for (int i = 0; i < 120; i++) s.Step(Dt, true);
            Assert.AreEqual(0f, s.Value, 1e-6f);
            for (int i = 0; i < 240; i++) s.Step(Dt, false);
            Assert.Greater(s.Amplitude * 0.5f, 0f);
            float max = 0f;
            for (int i = 0; i < 600; i++) { s.Step(Dt, false); max = Mathf.Max(max, Mathf.Abs(s.Value)); }
            Assert.Greater(max, s.Amplitude * 0.3f, "bayrak kalkinca ayni modelden yeniden baslar");
        }

        [Test]
        public void SwayBody_PhasedReading_IsAPhaseShiftOfTheSameOscillation()
        {
            var s = new SwayBody(0.25f, 0.4f, 0.35f, 1f);
            s.Rest(0.3f);
            for (int i = 0; i < 60 * 20; i++) s.Step(Dt, false); // oturmus limit cevrim
            // c=1,s=0 -> x; c=0,s=1 -> v/w: ceyrek faz. Kareleri toplami genlik karesi (donen fazor).
            float worst = 0f;
            for (int i = 0; i < 600; i++)
            {
                s.Step(Dt, false);
                float a = s.Phased(1f, 0f), b = s.Phased(0f, 1f);
                worst = Mathf.Max(worst, Mathf.Abs(Mathf.Sqrt(a * a + b * b) - s.Amplitude));
            }
            Assert.Less(worst, s.Amplitude * 0.2f, "fazor yaricapi sabit (genlik)");
            Assert.AreEqual(s.Phased(1f, 0f), s.Value, 1e-6f);
        }

        [Test]
        public void RotorBody_HeavyFlywheel_SpinsUpWithoutOvershoot_ReducedStopsWithoutLosingAngle()
        {
            var r = new RotorBody();
            r.Rest(0.4f);
            float prevOmega = 0f;
            bool monotone = true;
            for (int i = 0; i < 60 * 3; i++)
            {
                r.Step(Dt, false);
                if (r.Omega < prevOmega - 0.02f) monotone = false;
                prevOmega = r.Omega;
            }
            Assert.IsTrue(monotone, "agir volan hizlanir (ruzgar sakin)");
            Assert.AreEqual(RotorBody.WindOmega, r.Omega, RotorBody.WindOmega * RotorBody.GustFraction * 1.2f, "hedef ruzgar hizi");

            float angle = r.AngleDegrees;
            r.Step(Dt, true);
            Assert.AreEqual(0f, r.Omega, 1e-6f);
            Assert.AreEqual(angle, r.AngleDegrees, 1e-4f, "aci korunur");
        }

        [Test]
        public void FireflyPulse_AtMostHalfHertz_ModelAndMeasured()
        {
            Assert.LessOrEqual(AmbientField.FireflyHz, 0.5f, "nabiz <= 0,5 Hz (fotosensitivite)");
            Assert.Greater(AmbientField.FireflyHz, 0.2f);

            // Olculen: ayni model (kutle 0,25, 0,45 Hz, zeta 0,35) ile 60 sn
            var pulse = new SwayBody(0.25f, 0.45f, 0.35f, 1f);
            pulse.Rest(0.15f);
            for (int i = 0; i < 60 * 20; i++) pulse.Step(Dt, false);
            int crossings = 0;
            float prev = pulse.Value;
            const int frames = 60 * 60;
            for (int i = 0; i < frames; i++)
            {
                pulse.Step(Dt, false);
                if ((prev < 0f) != (pulse.Value < 0f)) crossings++;
                prev = pulse.Value;
            }
            float hz = crossings / 2f / (frames * Dt);
            Assert.LessOrEqual(hz, 0.5f, "olculen nabiz frekansi");
            Assert.AreEqual(AmbientField.FireflyHz, hz, 0.06f);
        }

        [Test]
        public void AmbientField_RunsInEditMode_NeverAboveThirtyQuads_OneMeshOfThirtyQuads()
        {
            var root = new GameObject("AmbientEditTest");
            var camGo = new GameObject("AmbientEditCam");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                camGo.transform.position = new Vector3(0f, 5.4f, -4.6f);
                camGo.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
                var a = new AmbientField(root.transform, cam);
                Assert.AreEqual(30, a.Capacity);
                Assert.AreEqual(1, root.GetComponentsInChildren<MeshFilter>(true).Length, "tek mesh = tek draw call");
                Assert.AreEqual(30 * 4, root.GetComponentInChildren<MeshFilter>(true).sharedMesh.vertexCount, "30 quad");

                int peak = 0;
                for (int b = 0; b < ThemeData.Count; b++)
                {
                    for (int i = 0; i < 400; i++)
                    {
                        a.Tick(Dt, b, (b + 1) % ThemeData.Count, i / 400f * 0.5f);
                        peak = Mathf.Max(peak, a.ActiveCount);
                        Assert.LessOrEqual(a.ActiveCount, AmbientField.MaxQuads, "biyom " + b);
                    }
                    Assert.LessOrEqual(AmbientField.TargetCount[b], AmbientField.MaxQuads);
                }
                Assert.AreEqual(30, peak, "kar biyomu butceyi tam doldurur");
                Assert.AreEqual(30, a.PeakActive);
                a.Dispose();
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(camGo); }
        }

        // ---------------------------------------------------------------- aurora ve yildiz/ay

        [Test]
        public void Aurora_ThreeBands_OneMesh_WaveOnlyWhenMotionAllowed()
        {
            var root = new GameObject("AuroraTest");
            try
            {
                var a = new AuroraBands(root.transform);
                Assert.AreEqual(3, AuroraBands.BandCount);
                Assert.AreEqual(1, root.GetComponentsInChildren<MeshFilter>(true).Length, "uc bant tek mesh (tek draw call)");
                Assert.AreEqual(0, a.VisibleBands);
                a.Tick(Dt, false, 0f, 300f, 97f);
                Assert.AreEqual(0, a.VisibleBands, "agirlik 0: gorunmez");
                a.Tick(Dt, false, 1f, 300f, 97f);
                Assert.AreEqual(3, a.VisibleBands);

                float max = 0f, maxEdge = 0f;
                for (int i = 0; i < 60 * 20; i++)
                {
                    a.Tick(Dt, false, 1f, 300f, 97f);
                    max = Mathf.Max(max, a.MaxWave());
                    maxEdge = Mathf.Max(maxEdge, a.MaxEdgeWave());
                }
                Assert.Greater(max, AuroraBands.WaveMeters * 0.5f, "dalga yayla yurur");
                Assert.Less(max, AuroraBands.WaveMeters * 1.4f, "ince kalir");
                Assert.Greater(maxEdge, AuroraBands.EdgeWave * 0.4f, "alt kenar da dalgalanir");

                // Alt kenar duz bir cizgi degil: bir bandin alt kose y'leri ayni degil
                var ys = new System.Collections.Generic.List<float>();
                int per = (AuroraBands.Segments + 1) * 2;
                for (int j = 0; j <= AuroraBands.Segments; j++) ys.Add(a.VertexAt(j * 2 + 1).y);
                float mn = float.MaxValue, mx = float.MinValue;
                foreach (float y in ys) { mn = Mathf.Min(mn, y); mx = Mathf.Max(mx, y); }
                Assert.Greater(mx - mn, 1.0f, "alt kenar kavisli (dalga)");

                a.Tick(Dt, true, 1f, 300f, 97f);
                Assert.AreEqual(0f, a.MaxWave(), 1e-5f, "ReducedMotion: duz bant");
                Assert.AreEqual(0f, a.MaxEdgeWave(), 1e-5f);
                a.Tick(Dt, false, 0.5f, 300f, 97f);
                Assert.AreEqual(3, a.VisibleBands, "gecis ortasinda hala gorunur");
                a.Dispose();
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void Aurora_ThreeBands_ThicknessPercentOfScreen_BrightnessEightPercentSteps_SoftCloudLightTone()
        {
            var root = new GameObject("AuroraGeom");
            try
            {
                var a = new AuroraBands(root.transform);
                for (int i = 0; i < 30; i++) a.Tick(Dt, true, 1f, 300f, 97f); // dalgasiz: duz kalinlik
                float halfH = 300f * Mathf.Tan(30f * Mathf.Deg2Rad);
                int per = (AuroraBands.Segments + 1) * 2;
                for (int k = 0; k < 3; k++)
                {
                    float mid = a.VertexAt(k * per + 2 * (AuroraBands.Segments / 2)).y - a.VertexAt(k * per + 2 * (AuroraBands.Segments / 2) + 1).y;
                    float frac = mid / (2f * halfH);
                    Assert.GreaterOrEqual(frac, 0.03f, "bant " + k + " kalinligi >= %3");
                    Assert.LessOrEqual(frac, 0.04f, "bant " + k + " kalinligi <= %4");
                }
                Color32[] cols = root.GetComponentInChildren<MeshFilter>(true).sharedMesh.colors32;
                Color32 c0 = cols[0], c1 = cols[per], c2 = cols[2 * per];
                Assert.AreEqual(c1.r * 0.92f, c0.r, 1.5f);
                Assert.AreEqual(c1.g * 0.92f, c0.g, 1.5f);
                Assert.AreEqual(Mathf.Min(255f, c1.g * 1.08f), c2.g, 1.5f);
                Assert.AreEqual(Mathf.Min(255f, c1.b * 1.08f), c2.b, 1.5f);
                Color32 acc = Bendrunner.Core.Visual.Palette.Accent;
                int dist = Mathf.Abs(c1.r - acc.r) + Mathf.Abs(c1.g - acc.g) + Mathf.Abs(c1.b - acc.b);
                Assert.Greater(dist, 100, "adacayindan uzak (CloudLight karisimi)");
                a.Dispose();
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void Aurora_ElevationsPlaceBandsInTheOpenSkyAtTopEightToTwentyPercent_VerticallySeparated()
        {
            // Telefon dikey kadraji: dikey FOV 60, ~7,8 derece asagi bakis -> ufuk ustu aci e, ekran ustunden
            // fromTop = 0,5 - tan(e + pitch) / (2 tan 30).
            const float pitch = 7.8f;
            float prev = 1f;
            for (int k = 0; k < 3; k++)
            {
                float e = AuroraBands.ElevationDegrees[k];
                float fromTop = 0.5f - Mathf.Tan((e + pitch) * Mathf.Deg2Rad) / (2f * Mathf.Tan(30f * Mathf.Deg2Rad));
                Assert.GreaterOrEqual(fromTop, 0.08f, "bant " + k);
                Assert.LessOrEqual(fromTop, 0.20f, "bant " + k);
                Assert.Less(fromTop, prev - 0.02f, "bantlar dikey ofsetle ayrilir");
                prev = fromTop;
            }
        }

        [Test]
        public void StarMoon_AtMostFortyStars_VisibleOnlyWithWeight()
        {
            var root = new GameObject("StarMoonTest");
            try
            {
                var s = new StarMoon(root.transform);
                Assert.LessOrEqual(s.StarCount, 40);
                Assert.IsFalse(s.StarsVisible);
                s.Tick(0f, 300f, 97f);
                Assert.IsFalse(s.StarsVisible);
                Assert.IsFalse(s.MoonVisible);
                s.Tick(1f, 300f, 97f);
                Assert.IsTrue(s.StarsVisible);
                Assert.IsTrue(s.MoonVisible);
                // Yildizlar gok bandinda (ufuk ustu 6..24 derece), kamera onunde
                MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
                Assert.AreEqual(1, mfs.Length, "yildiz + ay tek mesh (tek draw call)");
                Assert.AreEqual(40 * 4 + s.MoonVertexCount, mfs[0].sharedMesh.vertexCount);
                foreach (Vector3 v in mfs[0].sharedMesh.vertices)
                {
                    Assert.AreEqual(300f, v.z, 1e-3f);
                    Assert.Greater(v.y, 300f * Mathf.Tan(5f * Mathf.Deg2Rad));
                    Assert.Less(v.y, 300f * Mathf.Tan(25f * Mathf.Deg2Rad));
                }
                s.Dispose();
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
