using System;
using System.Diagnostics;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine.Profiling;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// RoadProfiles.SetThemeAll maliyeti: tum onbellek (5 biyom x faz x {19, 38, 57} m) tek temayla boyanir.
    /// Sure ve yonetilen bellek tahsisi [ROADTHEME] satirinda. Tahsis olcusu: GC.GetAllocatedBytesForCurrentThread Unity Mono'da
    /// hep 0 verir (tautoloji), bu yuzden cok sayida cagrida GC.CollectionCount(0) farki ve Profiler.GetMonoUsedSizeLong farki
    /// kullanilir; pozitif kontrol (16 KB tahsis eden delegate) bu olcunun gercekten tahsisi yakaladigini kanitlar.
    /// </summary>
    public class RoadThemeCostTests
    {
        private const int Calls = 2500;
        private static byte[] _sink;

        [TearDown]
        public void TearDown()
        {
            RoadProfiles.Release();
        }

        private struct Alloc
        {
            public int Collections;
            public long MonoBytes;
        }

        private static Alloc Measure(Action step, int calls)
        {
            for (int i = 0; i < 20; i++) step(); // isinma
            GC.Collect();
            int c0 = GC.CollectionCount(0);
            long m0 = Profiler.GetMonoUsedSizeLong();
            for (int i = 0; i < calls; i++) step();
            long m1 = Profiler.GetMonoUsedSizeLong();
            int c1 = GC.CollectionCount(0);
            return new Alloc { Collections = c1 - c0, MonoBytes = m1 - m0 };
        }

        [Test]
        public void AllocationProbe_SeesA16KbPerCallAllocation_PositiveControl()
        {
            Alloc a = Measure(() => { _sink = new byte[16 * 1024]; }, Calls);
            TestContext.WriteLine("[ROADTHEME] pozitif kontrol (16 KB/cagri): GC(0) " + a.Collections + ", Mono " + a.MonoBytes + " B");
            Assert.Greater(a.Collections, 0, "16 KB/cagri tahsis GC tetiklemeli (olcu kor degil)");
        }

        [Test]
        public void SetThemeAll_FullCache_IsUnderOneMillisecond_AndAllocationFree()
        {
            foreach (float len in new[] { 19f, 38f, 57f })
                for (int b = 0; b < RoadProfiles.Count; b++) RoadProfiles.Prewarm(b, len);
            int meshes = RoadProfiles.CachedCount;

            ThemeData a = ThemeData.Lerp(ThemeData.At(1), ThemeData.At(2), 0.3f);
            ThemeData c = ThemeData.Lerp(ThemeData.At(1), ThemeData.At(2), 0.6f);
            bool flip = false;
            Action step = () => { flip = !flip; RoadProfiles.SetThemeAll(flip ? a : c); };

            Alloc alloc = Measure(step, Calls);

            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < 200; i++) step();
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds / 200;
            TestContext.WriteLine("[ROADTHEME] " + meshes + " mesh, SetThemeAll ortalama " + ms.ToString("0.000") + " ms; " + Calls
                + " cagrida GC(0) " + alloc.Collections + ", Mono kullanimi farki " + alloc.MonoBytes + " B");
            Assert.Less(ms, 1.0, "SetThemeAll < 1 ms (" + meshes + " mesh)");
            Assert.AreEqual(0, alloc.Collections, "SetThemeAll GC tetiklemez (" + Calls + " cagri)");
            Assert.Less(alloc.MonoBytes, 8 * 1024, "SetThemeAll yonetilen bellegi buyutmez (" + Calls + " cagri, 16 KB/cagri olsaydi 40 MB)");
        }
    }
}
