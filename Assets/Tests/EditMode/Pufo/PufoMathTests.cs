using Bendrunner.Core.Motion;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    public class PufoMathTests
    {
        [TestCase(-0.5f)]
        [TestCase(-0.4f)]
        [TestCase(-0.1f)]
        [TestCase(0f)]
        [TestCase(0.25f)]
        [TestCase(0.6f)]
        public void Scale_ConservesVolume(float s)
        {
            float y = PufoMath.ScaleY(s);
            float xz = PufoMath.ScaleXZ(s);
            Assert.AreEqual(1f, y * xz * xz, 1e-4f);
        }

        [Test]
        public void Scale_AtZeroIsExactlyOne()
        {
            Assert.AreEqual(1f, PufoMath.ScaleY(0f));
            Assert.AreEqual(1f, PufoMath.ScaleXZ(0f));
        }

        [Test]
        public void ScaleY_StaysPositiveForExtremeSquash()
        {
            Assert.Greater(PufoMath.ScaleY(-5f), 0f);
            Assert.IsFalse(float.IsNaN(PufoMath.ScaleXZ(-5f)));
        }

        [Test]
        public void RunCadence_GrowsWithSpeedAndClamps()
        {
            Assert.Less(PufoMath.RunCadence(0f), PufoMath.RunCadence(1f));
            Assert.AreEqual(PufoMath.MinCadence, PufoMath.RunCadence(-3f), 1e-5f);
            Assert.AreEqual(PufoMath.MaxCadence, PufoMath.RunCadence(9f), 1e-5f);
        }

        [TestCase(0.3f)]
        [TestCase(0.05f)]
        [TestCase(0.2f)]
        public void ImpulseToReach_FirstTroughHitsDepthFromRest(float depth)
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody);
            float dv = PufoMath.ImpulseToReach(s, depth);
            Assert.Less(dv, 0f);
            Assert.AreEqual(-depth, PufoMath.MinAfter(s, dv), 0.005f);
        }

        [Test]
        public void ImpulseToReach_FromStretchedStateStillHitsDepth()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody, 0.25f); // ziplama tepesi
            float dv = PufoMath.ImpulseToReach(s, 0.3f);
            Assert.AreEqual(-0.3f, PufoMath.MinAfter(s, dv), 0.005f);
        }

        [Test]
        public void ImpulseToReach_ZeroWhenAlreadyDeeper()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody, -0.5f);
            Assert.AreEqual(0f, PufoMath.ImpulseToReach(s, 0.3f));
        }

        [Test]
        public void ImpulseToReach_DoesNotMutateSpring()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody, 0.1f);
            s.Impulse(2f);
            PufoMath.ImpulseToReach(s, 0.3f);
            Assert.AreEqual(0.1f, s.Value);
            Assert.AreEqual(2f, s.Velocity);
        }
    }
}
