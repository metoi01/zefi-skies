using NUnit.Framework;

namespace Bendrunner.Tests.Foundation
{
    public class PlayerEventsTests
    {
        [SetUp]
        public void SetUp() => PlayerEvents.ClearAll();

        [TearDown]
        public void TearDown() => PlayerEvents.ClearAll();

        [Test]
        public void ParameterlessEvents_FireOncePerRaise()
        {
            int jumped = 0, slid = 0, slideEnded = 0, landed = 0, hit = 0;
            PlayerEvents.Jumped += () => jumped++;
            PlayerEvents.Slid += () => slid++;
            PlayerEvents.SlideEnded += () => slideEnded++;
            PlayerEvents.Landed += () => landed++;
            PlayerEvents.Hit += () => hit++;

            PlayerEvents.RaiseJumped();
            PlayerEvents.RaiseSlid();
            PlayerEvents.RaiseSlid();
            PlayerEvents.RaiseSlideEnded();
            PlayerEvents.RaiseLanded();
            PlayerEvents.RaiseHit();

            Assert.AreEqual(new[] { 1, 2, 1, 1, 1 }, new[] { jumped, slid, slideEnded, landed, hit });
        }

        [Test]
        public void LaneChanged_PassesNewLaneIndex()
        {
            int last = -1, count = 0;
            PlayerEvents.LaneChanged += lane => { last = lane; count++; };

            PlayerEvents.RaiseLaneChanged(2);
            Assert.AreEqual(2, last);
            PlayerEvents.RaiseLaneChanged(0);
            Assert.AreEqual(0, last);
            Assert.AreEqual(2, count);
        }

        [Test]
        public void Raise_WithoutSubscribers_DoesNotThrow()
        {
            Assert.DoesNotThrow(() =>
            {
                PlayerEvents.RaiseJumped();
                PlayerEvents.RaiseSlid();
                PlayerEvents.RaiseSlideEnded();
                PlayerEvents.RaiseLanded();
                PlayerEvents.RaiseHit();
                PlayerEvents.RaiseLaneChanged(1);
            });
        }

        [Test]
        public void ClearAll_RemovesEverySubscriber()
        {
            int calls = 0;
            PlayerEvents.Jumped += () => calls++;
            PlayerEvents.Slid += () => calls++;
            PlayerEvents.SlideEnded += () => calls++;
            PlayerEvents.Landed += () => calls++;
            PlayerEvents.Hit += () => calls++;
            PlayerEvents.LaneChanged += _ => calls++;

            PlayerEvents.ClearAll();

            PlayerEvents.RaiseJumped();
            PlayerEvents.RaiseSlid();
            PlayerEvents.RaiseSlideEnded();
            PlayerEvents.RaiseLanded();
            PlayerEvents.RaiseHit();
            PlayerEvents.RaiseLaneChanged(1);
            Assert.AreEqual(0, calls);
        }
    }
}
