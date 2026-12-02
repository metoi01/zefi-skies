using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    public class NearMissTrackerTests
    {
        private const float Inside = ScoreTuning.NearMissThreshold / 2f;

        private NearMissTracker _tracker;

        [SetUp]
        public void SetUp()
        {
            _tracker = new NearMissTracker();
        }

        // KIRILIR: esik icindeki gecis sayilmazsa.
        [Test]
        public void PassedWithinThreshold_Counts()
        {
            Assert.IsTrue(_tracker.Evaluate(1, Inside, true));
        }

        // KIRILIR: ayni engel ikinci kez sayilirsa (id tekilligi kalkarsa).
        [Test]
        public void SameObstacle_CountsOnlyOnce()
        {
            Assert.IsTrue(_tracker.Evaluate(7, Inside, true));
            Assert.IsFalse(_tracker.Evaluate(7, Inside, true));
            Assert.IsFalse(_tracker.Evaluate(7, Inside / 2f, true));
        }

        // KIRILIR: farkli engeller birbirini engellerse.
        [Test]
        public void DifferentObstacles_CountSeparately()
        {
            Assert.IsTrue(_tracker.Evaluate(1, Inside, true));
            Assert.IsTrue(_tracker.Evaluate(2, Inside, true));
        }

        // KIRILIR: gap <= 0 (carpisma) near-miss sayilirsa.
        [Test]
        public void Collision_ZeroOrNegativeGap_DoesNotCount()
        {
            Assert.IsFalse(_tracker.Evaluate(1, 0f, true));
            Assert.IsFalse(_tracker.Evaluate(2, -0.1f, true));
        }

        // KIRILIR: reddedilen carpisma id'yi tuketirse (sonraki gecerli cagri yanlislikla reddedilir).
        [Test]
        public void RejectedCall_DoesNotConsumeId()
        {
            Assert.IsFalse(_tracker.Evaluate(5, 0f, true));
            Assert.IsTrue(_tracker.Evaluate(5, Inside, true));
        }

        // KIRILIR: esigin ustu sayilirsa ya da tam esik (<=) disarida kalirsa.
        [Test]
        public void ThresholdBoundary_InclusiveAbove_Exclusive()
        {
            Assert.IsTrue(_tracker.Evaluate(1, ScoreTuning.NearMissThreshold, true));
            Assert.IsFalse(_tracker.Evaluate(2, ScoreTuning.NearMissThreshold + 0.01f, true));
        }

        // KIRILIR: engel gecilmeden sayilirsa.
        [Test]
        public void NotYetPassed_DoesNotCount()
        {
            Assert.IsFalse(_tracker.Evaluate(1, Inside, false));
            Assert.IsTrue(_tracker.Evaluate(1, Inside, true), "gecilince hala sayilabilmeli");
        }

        // KIRILIR: NaN gap sayilirsa.
        [Test]
        public void NaNGap_DoesNotCount()
        {
            Assert.IsFalse(_tracker.Evaluate(1, float.NaN, true));
        }

        // KIRILIR: Reset sayilan engelleri unutmazsa (yeni kosuda ayni id sayilamaz).
        [Test]
        public void Reset_ForgetsCountedObstacles()
        {
            Assert.IsTrue(_tracker.Evaluate(3, Inside, true));
            _tracker.Reset();
            Assert.IsTrue(_tracker.Evaluate(3, Inside, true));
        }
    }
}
