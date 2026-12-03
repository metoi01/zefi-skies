using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Bendrunner.Tests.Common
{
    /// <summary>
    /// Wall-clock cost checks for tests. One timed loop is at the mercy of whatever else the machine is doing (a busy
    /// CPU or a background process can double a single reading), so cost tests time many short repetitions after a warm-up
    /// and judge the median repetition. A real regression slows every repetition and moves the median; a burst of
    /// machine noise only spoils a few repetitions and does not.
    /// </summary>
    public static class TimingProbe
    {
        public struct Result
        {
            public double MedianMs;
            public double MinMs;
            public double MaxMs;

            public override string ToString()
            {
                return "median " + MedianMs.ToString("0.000") + " ms (min " + MinMs.ToString("0.000") + ", max " + MaxMs.ToString("0.000") + ")";
            }
        }

        /// <summary>Median of the values (the list is not modified).</summary>
        public static double Median(IList<double> values)
        {
            if (values.Count == 0) throw new ArgumentException("no values", "values");
            var sorted = new List<double>(values);
            sorted.Sort();
            int n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : 0.5 * (sorted[n / 2 - 1] + sorted[n / 2]);
        }

        /// <summary>
        /// Runs <paramref name="step"/> <paramref name="warmupCalls"/> times untimed, then <paramref name="reps"/> timed
        /// repetitions of <paramref name="callsPerRep"/> calls. Each repetition yields its mean cost per call (ms).
        /// </summary>
        public static Result MedianMsPerCall(Action step, int warmupCalls, int reps, int callsPerRep)
        {
            for (int i = 0; i < warmupCalls; i++) step();
            var perRep = new List<double>(reps);
            var sw = new Stopwatch();
            for (int r = 0; r < reps; r++)
            {
                sw.Reset();
                sw.Start();
                for (int i = 0; i < callsPerRep; i++) step();
                sw.Stop();
                perRep.Add(sw.Elapsed.TotalMilliseconds / callsPerRep);
            }
            return new Result { MedianMs = Median(perRep), MinMs = Min(perRep), MaxMs = Max(perRep) };
        }

        private static double Min(IList<double> v) { double m = v[0]; for (int i = 1; i < v.Count; i++) if (v[i] < m) m = v[i]; return m; }
        private static double Max(IList<double> v) { double m = v[0]; for (int i = 1; i < v.Count; i++) if (v[i] > m) m = v[i]; return m; }
    }
}
