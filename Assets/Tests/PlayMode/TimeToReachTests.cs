using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Variety
{
    /// <summary>WorldVarietySceneTests.TimeToReach (capture ve olcum testlerinin bolge zamani) oyunun gercek hiz egrisiyle tutarli mi.</summary>
    public class TimeToReachTests
    {
        [TestCase(600f)]
        [TestCase(3000f)]
        [TestCase(6000f)]
        public void TimeToReach_DistanceUnderGameSpeedCurveMatchesRequest(float meters)
        {
            DifficultyCurve curve = PlayerTuning.NewSpeedCurve();
            float t = WorldVarietySceneTests.TimeToReach(meters);
            double d = 0.0;
            const double dt = 0.001;
            for (double x = 0.0; x < t; x += dt) d += curve.Speed((float)x) * dt;
            Assert.AreEqual(meters, d, 1.5, "t=" + t);
        }
    }
}
