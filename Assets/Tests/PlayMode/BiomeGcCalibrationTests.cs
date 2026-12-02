using System.Collections;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// GC sayaclarinin gercekten duyarli olup olmadigini olcer (kalibrasyon). Bulgu (Unity 6000.3.29f1, Mono):
    /// GC.GetAllocatedBytesForCurrentThread HEP 0; Recorder "GC.Alloc".sampleBlockCount kare icinde guncellenmez;
    /// Profiler.GetMonoUsedSizeLong yigin durumuna baglidir (bos blok varsa tahsis gorunmez). Kullanilan: ProfilerRecorder
    /// "GC Allocated In Frame" (kare basina tahsis edilen bayt), bos kare tabaniyla karsilastirilir.
    /// Yalniz elle/filtreyle.
    /// </summary>
    [Explicit("Kalibrasyon: GC sayaclarinin duyarliligi")]
    [Category("Diag")]
    public class BiomeGcCalibrationTests
    {
        private static byte[] _sink;

        [UnityTest]
        public IEnumerator GcAllocatedInFrame_SeesSmallAllocations()
        {
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 10; i++) yield return null;
                var empty = new System.Collections.Generic.List<long>();
                var small = new System.Collections.Generic.List<long>();
                for (int i = 0; i < 20; i++) { yield return null; empty.Add(rec.LastValue); }
                for (int i = 0; i < 20; i++) { _sink = new byte[64]; yield return null; small.Add(rec.LastValue); }
                Debug.Log("[GCCAL] bos kare: " + string.Join(",", empty) + " | 64 B tahsisli kare: " + string.Join(",", small));
            }
        }
    }
}
