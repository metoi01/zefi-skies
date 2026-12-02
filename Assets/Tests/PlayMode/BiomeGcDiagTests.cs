using System.Collections;
using Bendrunner;
using Bendrunner.Sky;
using Bendrunner.Theme;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Hangi bilesen kare basina GC ayirir? ProfilerRecorder "GC Allocated In Frame" ile bilesen bilesen (her biri 400 kare)
    /// ortalama bayt/kare yazar ([GCDIAG]). Yalniz elle/filtreyle.
    /// </summary>
    [Explicit("Tani: kare basina GC kaynagini bulur")]
    [Category("Diag")]
    public class BiomeGcDiagTests
    {
        private const float Dt = 1f / 60f;

        [UnityTest]
        public IEnumerator PerComponentAllocationPerFrame()
        {
            MotionSettings.Set(false, false);
            var root = new GameObject("GcDiagRoot");
            var camGo = new GameObject("GcDiagCam");
            var player = new GameObject("GcDiagPlayer").transform;
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f; cam.nearClipPlane = 5.5f; cam.farClipPlane = 400f;
            player.position = new Vector3(0f, 0f, 4f);
            camGo.transform.position = player.position + new Vector3(0f, 5.4f, -8.6f);
            camGo.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
            BiomeScene scene = BiomeScene.Install(root, null, player, cam);
            scene.AutoTick = false;

            // Isinma
            for (int w = 0; w < 2600; w++)
            {
                float track = w / 2600f * 5.2f;
                player.position += new Vector3(0f, 0f, 15f * Dt);
                camGo.transform.position = player.position + new Vector3(0f, 5.4f, -8.6f);
                scene.SetManual(track, track * 600f);
                scene.Tick(Dt);
            }

            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 15; i++) yield return null;
                string[] names = { "bos", "yalniz hareket", "Backdrop", "Ring", "Ambient", "Sahne" };
                for (int mode = 0; mode < names.Length; mode++)
                {
                    const int N = 400;
                    double sum = 0;
                    for (int f = 0; f < N; f++)
                    {
                        float track = f * (4f / N);
                        float distance = track * 600f;
                        if (mode >= 1)
                        {
                            player.position += new Vector3(0f, 0f, 0.3f);
                            camGo.transform.position = player.position + new Vector3(0f, 5.4f, -8.6f);
                        }
                        int from, to; float blend;
                        ThemeMap.Resolve(track, out from, out to, out blend);
                        if (mode == 2) scene.Backdrop.Tick(Dt, from, to, blend, false);
                        if (mode == 3) scene.Ring.Tick(Dt, player.position.z, distance, false);
                        if (mode == 4) scene.Ambient.Tick(Dt, from, to, blend);
                        if (mode == 5) { scene.SetManual(track, distance); scene.Tick(Dt); }
                        yield return null;
                        sum += rec.LastValue;
                    }
                    Debug.Log("[GCDIAG] " + names[mode] + ": " + (sum / N).ToString("0.0") + " B/kare");
                }
            }
            Object.Destroy(root);
            Object.Destroy(camGo);
            Object.Destroy(player.gameObject);
        }
    }
}
