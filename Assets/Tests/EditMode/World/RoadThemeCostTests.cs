using System;
using Bendrunner.Tests.Common;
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

        // Time budget per SetThemeAll call (ms). Measured on the Mono editor (84 meshes): median 0.63-0.65 ms when the test
        // runs alone on an idle machine, 1.23-1.33 ms on a machine that was busy the whole time, 1.4 ms inside the full
        // EditMode run and 1.6 ms inside it with every core busy (the full run is slower: larger heap, other tests' leftovers).
        // The bound is 2.5 ms, 15% of a 16.6 ms frame and ~4x the solo baseline: it leaves ~1.5x headroom over the worst
        // reading seen and still fails on a real 2x slowdown of the full-run cost. The reading is the median of 41 short repetitions (3 calls,
        // ~2 ms each) after a warm-up: a descheduled thread loses a whole scheduler slice, which spoils only the few
        // repetitions it lands in, while long repetitions would nearly all be hit.
        private const double BudgetMs = 2.5;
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
        public void SetThemeAll_FullCache_StaysWithinBudget_AndAllocationFree()
        {
            foreach (float len in new[] { 19f, 38f, 57f })
                for (int b = 0; b < RoadProfiles.Count; b++) RoadProfiles.Prewarm(b, len);
            int meshes = RoadProfiles.CachedCount;

            ThemeData a = ThemeData.Lerp(ThemeData.At(1), ThemeData.At(2), 0.3f);
            ThemeData c = ThemeData.Lerp(ThemeData.At(1), ThemeData.At(2), 0.6f);
            bool flip = false;
            Action step = () => { flip = !flip; RoadProfiles.SetThemeAll(flip ? a : c); };

            Alloc alloc = Measure(step, Calls);

            TimingProbe.Result time = TimingProbe.MedianMsPerCall(step, 20, 41, 3);
            double ms = time.MedianMs;
            TestContext.WriteLine("[ROADTHEME] " + meshes + " mesh, SetThemeAll " + time + "; " + Calls
                + " cagrida GC(0) " + alloc.Collections + ", Mono kullanimi farki " + alloc.MonoBytes + " B");
            Assert.Less(ms, BudgetMs, "SetThemeAll median < " + BudgetMs + " ms (" + meshes + " mesh)");
            Assert.AreEqual(0, alloc.Collections, "SetThemeAll GC tetiklemez (" + Calls + " cagri)");
            Assert.Less(alloc.MonoBytes, 8 * 1024, "SetThemeAll yonetilen bellegi buyutmez (" + Calls + " cagri, 16 KB/cagri olsaydi 40 MB)");
        }
    }
}
