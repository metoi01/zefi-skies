using System.Threading;
using NUnit.Framework;

namespace Bendrunner.Tests.Common
{
    /// <summary>The helper the cost tests rely on: it must report the typical repetition, not the unluckiest one.</summary>
    public class TimingProbeTests
    {
        [Test]
        public void Median_PicksMiddleValue_AndAverageOfMiddlePairWhenEven()
        {
            Assert.AreEqual(3.0, TimingProbe.Median(new[] { 9.0, 1.0, 3.0 }), 1e-12);
            Assert.AreEqual(2.5, TimingProbe.Median(new[] { 4.0, 1.0, 3.0, 2.0 }), 1e-12);
            Assert.AreEqual(7.0, TimingProbe.Median(new[] { 7.0 }), 1e-12);
        }

        [Test]
        public void MedianMsPerCall_IgnoresAFewSlowRepetitions_ButSeesASlowStep()
        {
            // Two of the 21 repetitions contain a 60 ms stall (a busy machine); the typical repetition is instant.
            int call = 0;
            TimingProbe.Result noisy = TimingProbe.MedianMsPerCall(() =>
            {
                call++;
                if (call == 5 * 4 + 1 || call == 12 * 4 + 1) Thread.Sleep(60); // first call of repetition 5 and of repetition 12
            }, 0, 21, 4);
            Assert.Less(noisy.MedianMs, 5.0, "two stalled repetitions must not move the median: " + noisy);
            Assert.Greater(noisy.MaxMs, 10.0, "the stall is still visible in the maximum: " + noisy);

            // Every call is slow: the median has to say so.
            TimingProbe.Result slow = TimingProbe.MedianMsPerCall(() => Thread.Sleep(8), 1, 5, 2);
            Assert.GreaterOrEqual(slow.MedianMs, 7.0, "a uniformly slow step is reported: " + slow);
        }
    }
}
