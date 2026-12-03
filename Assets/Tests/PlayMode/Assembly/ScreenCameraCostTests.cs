using System.Collections;
using System.Diagnostics;
using Bendrunner.UI;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Ekran kamerasinin (PixelRenderer.EnsureScreenCamera) maliyeti: Menu ve Level'de kamera ACIK / KAPALI karsilastirmasi.
    /// Ayni kosuda 25 karelik bloklar sirayla degisir (suruklenme ve yuk iki duruma esit dusen), her blogun ilk 3 kare atilir;
    /// durum basina 308 kare olculur. Kare suresi icin vSync ve hedef kare hizi kapatilir (yoksa 60 fps siniri maliyeti gizler).
    /// Grafikli calistir: -runTests -testPlatform PlayMode -testFilter Bendrunner.Tests.Assembly.ScreenCameraCostTests
    /// Kabul: draw call farki 0, SetPass farki 0, kare suresi farki gurultu icinde (yaklasik %3).
    /// </summary>
    [Explicit("Grafikli olcum; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class ScreenCameraCostTests
    {
        private const int BlockFrames = 25;
        private const int SkipFrames = 3;
        private const int BlocksPerState = 14;

        private int _prevFrameRate;
        private int _prevVSync;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _prevFrameRate = Application.targetFrameRate;
            _prevVSync = QualitySettings.vSyncCount;
            Time.captureDeltaTime = Dt;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.targetFrameRate = _prevFrameRate;
            QualitySettings.vSyncCount = _prevVSync;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Menu_ScreenCamera_OnVsOff() { yield return Measure("Menu"); }

        [UnityTest]
        public IEnumerator Level_ScreenCamera_OnVsOff() { yield return Measure("Level"); }

        private sealed class Acc
        {
            public double Frames, DrawCalls, SetPass, Batches, Ms;
            public readonly System.Collections.Generic.List<double> FrameMs = new System.Collections.Generic.List<double>();
        }

        private IEnumerator Measure(string scene)
        {
            yield return LoadScene(scene);
            UseMemorySave(UiRoot.Instance);
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;

            Camera screenCam = null;
            foreach (Camera c in Camera.allCameras)
                if (c.targetTexture == null && c.targetDisplay == 0) screenCam = c;
            Assert.IsNotNull(screenCam, scene + ": ekran kamerasi yok");

            using (ProfilerRecorder draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            using (ProfilerRecorder setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count"))
            using (ProfilerRecorder batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count"))
            {
                for (int i = 0; i < 90; i++) yield return null;   // isinma

                // Evre A: oyun akarken kare suresi (ABBA sirasi: suruklenme iki duruma esit dusen).
                var on = new Acc();
                var off = new Acc();
                yield return RunBlocks(screenCam, draw, setPass, batches, on, off);

                // Evre B: dunya dondurulmus (timeScale 0): sayaclar yalniz kameradan degisir, tam esitlik beklenir.
                Time.timeScale = 0f;
                for (int i = 0; i < 10; i++) yield return null;
                var onF = new Acc();
                var offF = new Acc();
                yield return RunBlocks(screenCam, draw, setPass, batches, onF, offF);
                Time.timeScale = 1f;

                double medOn = Median(on.FrameMs), medOff = Median(off.FrameMs);
                TestContext.Out.WriteLine("[ScreenCameraCost] " + scene + " frames/state=" + on.Frames + " recorderValid=" + draw.Valid
                    + "\n  running  draw ON=" + Avg(on.DrawCalls, on) + " OFF=" + Avg(off.DrawCalls, off)
                    + " | setpass ON=" + Avg(on.SetPass, on) + " OFF=" + Avg(off.SetPass, off)
                    + " | frame ms mean ON=" + Avg(on.Ms, on) + " OFF=" + Avg(off.Ms, off) + " diff%=" + ((on.Ms / on.Frames - off.Ms / off.Frames) / (off.Ms / off.Frames) * 100).ToString("F2")
                    + " median ON=" + medOn.ToString("F3") + " OFF=" + medOff.ToString("F3") + " diff%=" + ((medOn - medOff) / medOff * 100).ToString("F2")
                    + "\n  frozen   draw ON=" + Avg(onF.DrawCalls, onF) + " OFF=" + Avg(offF.DrawCalls, offF)
                    + " | setpass ON=" + Avg(onF.SetPass, onF) + " OFF=" + Avg(offF.SetPass, offF)
                    + " | batches ON=" + Avg(onF.Batches, onF) + " OFF=" + Avg(offF.Batches, offF));

                Assert.IsTrue(draw.Valid, "Draw Calls Count sayaci okunamadi");
                Assert.Greater(offF.DrawCalls, 0.0, "Draw call sayaci hep 0: olcum gecersiz");
                Assert.AreEqual(offF.DrawCalls / offF.Frames, onF.DrawCalls / onF.Frames, 0.01, scene + ": draw call farki");
                Assert.AreEqual(offF.SetPass / offF.Frames, onF.SetPass / onF.Frames, 0.01, scene + ": SetPass farki");
                Assert.AreEqual(offF.Batches / offF.Frames, onF.Batches / onF.Frames, 0.01, scene + ": batch farki");
                Assert.LessOrEqual(System.Math.Abs(medOn - medOff) / medOff, 0.03, scene + ": kare suresi (medyan) farki > %3");
            }
        }

        private static string Avg(double sum, Acc a) { return (sum / a.Frames).ToString("F2"); }

        private IEnumerator RunBlocks(Camera screenCam, ProfilerRecorder draw, ProfilerRecorder setPass, ProfilerRecorder batches, Acc on, Acc off)
        {
            var sw = Stopwatch.StartNew();
            double prevT = sw.Elapsed.TotalMilliseconds;
            for (int block = 0; block < BlocksPerState * 2; block++)
            {
                bool enabled = ((block + 1) / 2) % 2 == 0;   // ACIK, KAPALI, KAPALI, ACIK, ACIK, ...
                Acc acc = enabled ? on : off;
                screenCam.enabled = enabled;
                for (int f = 0; f < BlockFrames; f++)
                {
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (f >= SkipFrames)
                    {
                        acc.Frames++;
                        acc.DrawCalls += draw.LastValue;
                        acc.SetPass += setPass.LastValue;
                        acc.Batches += batches.LastValue;
                        acc.Ms += now - prevT;
                        acc.FrameMs.Add(now - prevT);
                    }
                    prevT = now;
                }
            }
            screenCam.enabled = true;
        }

        private static double Median(System.Collections.Generic.List<double> v)
        {
            var s = new System.Collections.Generic.List<double>(v);
            s.Sort();
            return s.Count == 0 ? 0 : s[s.Count / 2];
        }
    }
}
