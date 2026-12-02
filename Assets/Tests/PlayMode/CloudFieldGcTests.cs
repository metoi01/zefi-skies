using System.Collections;
using System.Collections.Generic;
using Bendrunner.Sky;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Bulut alani GC testi (sahnesiz: kendi kamerasi ve bulut alani). Sayac: Unity Mono'da
    /// GC.GetAllocatedBytesForCurrentThread HEP 0 doner (BiomeGcCalibrationTests ile olculdu); kullanilan
    /// ProfilerRecorder "GC Allocated In Frame" (BiomeSceneTests ile ayni yontem). Taban: Tick'siz karelerde kamera hareket
    /// eder (motor + test kosucusu tahsisi). Karar: Tick'li karelerin medyani tabandan en cok 8 B yuksek, ortalama farki en cok
    /// 40 B. POZITIF KONTROL: kare basina bilerek 64 B tahsis sayaca yansimali (yoksa test hicbir sey olcmuyor).
    /// Mutasyon: CloudField.SyncViews'a her karede 4 KB dizi eklenince bu test kirmizi olur.
    /// </summary>
    public class CloudFieldGcTests
    {
        private static byte[] Sink;

        private static double Median(double[] values)
        {
            var copy = (double[])values.Clone();
            System.Array.Sort(copy);
            return copy[copy.Length / 2];
        }

        [UnityTest]
        public IEnumerator CloudField_Tick_AllocatesNothing_AcrossRespawnsAndFades()
        {
            var camGo = new GameObject("GcCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 5.4f, 0f);
            var go = new GameObject("GcClouds");
            var field = go.AddComponent<CloudField>();
            field.AutoTick = false;
            field.Follow = camGo.transform;
            field.Viewer = cam;
            field.Speed = 25f;
            field.Tick(0.016f);
            field.AddBlockerSource(new GcBlocker(camGo.transform));
            // Isinma: tum yollar (yeniden dogus, solma, dislama dogrulamasi, gorunum esitleme) bir kez gecilir.
            for (int i = 0; i < 900; i++) { camGo.transform.position += new Vector3(Mathf.Sin(i * 0.02f) * 0.1f, 0f, 25f * 0.016f); field.Tick(0.016f); }

            const int N = 600;
            var emptyFrames = new double[N];
            var tickFrames = new double[N];
            var controlFrames = new double[N];
            double empty = 0, ticked = 0, control = 0;
            int gens0 = 0, gens1 = 0;
            for (int i = 0; i < field.CloudCount; i++) gens0 += field.CloudGeneration(i);

            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 20; i++) yield return null;

                for (int i = 0; i < N; i++)
                {
                    camGo.transform.position += new Vector3(Mathf.Sin(i * 0.02f) * 0.1f, 0f, 25f * 0.016f);
                    yield return null;
                    emptyFrames[i] = rec.LastValue;
                    empty += rec.LastValue;
                }
                empty /= N;

                for (int i = 0; i < N; i++)
                {
                    camGo.transform.position += new Vector3(Mathf.Sin(i * 0.02f) * 0.1f, 0f, 25f * 0.016f);
                    field.Tick(0.016f);
                    yield return null;
                    tickFrames[i] = rec.LastValue;
                    ticked += rec.LastValue;
                }
                ticked /= N;

                // Pozitif kontrol: ayni olcum, kare basina bilerek 64 B tahsisle.
                for (int i = 0; i < N; i++)
                {
                    camGo.transform.position += new Vector3(Mathf.Sin(i * 0.02f) * 0.1f, 0f, 25f * 0.016f);
                    Sink = new byte[64];
                    yield return null;
                    controlFrames[i] = rec.LastValue;
                    control += rec.LastValue;
                }
                control /= N;
            }

            for (int i = 0; i < field.CloudCount; i++) gens1 += field.CloudGeneration(i);
            Object.Destroy(go);
            Object.Destroy(camGo);

            Debug.Log("[GCFRAME] bos " + empty.ToString("0.0") + " B/kare, Tick'li " + ticked.ToString("0.0") + " B/kare, kontrol " + control.ToString("0.0"));
            Assert.GreaterOrEqual(Median(controlFrames) - Median(emptyFrames), 64.0,
                "kontrol: sayac kare basina 64 B tahsisi gorur (medyan bos " + Median(emptyFrames).ToString("0") + ", tahsisli " + Median(controlFrames).ToString("0") + ")");
            Assert.Greater(gens1 - gens0, 5, "olcum suresince bulutlar yeniden dogdu (bu yollar olculdu)");
            double medianDiff = Median(tickFrames) - Median(emptyFrames);
            Assert.LessOrEqual(medianDiff, 8.0, "CloudField.Tick kare basina GC tahsisi yapmamali (medyan fark " + medianDiff.ToString("0.0") + ")");
            Assert.LessOrEqual(ticked - empty, 40.0, "CloudField.Tick ortalama tahsis siniri (ortalama fark " + (ticked - empty).ToString("0.0") + ")");
        }

        // Yol koridoru kamerayla ilerler (WorldCloudBlockers gibi): dislama dogrulamasi gercekten calisir.
        private sealed class GcBlocker : ICloudBlockerSource
        {
            private readonly Transform _cam;
            public GcBlocker(Transform cam) { _cam = cam; }
            public void Collect(List<CloudBlocker> into)
            {
                float z = _cam.position.z;
                into.Add(new CloudBlocker { Min = new Vector3(-6.4f, -1.2f, z - 30f), Max = new Vector3(6.4f, 7.5f, z + 200f) });
            }
        }
    }
}
