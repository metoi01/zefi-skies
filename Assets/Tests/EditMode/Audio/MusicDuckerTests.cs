using Bendrunner.Audio;
using NUnit.Framework;

namespace Bendrunner.Tests.Audio
{
    public class MusicDuckerTests
    {
        private static void Run(MusicDucker d, float seconds)
        {
            const float dt = 1f / 60f;
            for (float t = 0f; t < seconds; t += dt) d.Step(dt);
        }

        [Test]
        public void StartsAtFullVolume()
        {
            Assert.AreEqual(MusicDucker.FullVolume, new MusicDucker().Volume, 1e-6f);
        }

        [Test]
        public void Ducked_SettlesAtDuckedVolume_SmoothlyNotInstantly()
        {
            var d = new MusicDucker();
            d.SetDucked(true);
            d.Step(1f / 60f);
            Assert.Greater(d.Volume, MusicDucker.DuckedVolume + 0.3f, "tek karede inmemeli (yay)");

            Run(d, 4f);
            Assert.AreEqual(MusicDucker.DuckedVolume, d.Volume, 0.01f);
        }

        [Test]
        public void Unducked_ReturnsToFull_AndSnapIsImmediate()
        {
            var d = new MusicDucker();
            d.SetDucked(true);
            Run(d, 4f);
            d.SetDucked(false);
            Run(d, 4f);
            Assert.AreEqual(MusicDucker.FullVolume, d.Volume, 0.01f);

            d.SetDucked(true);
            Run(d, 4f);
            d.Snap();
            Assert.AreEqual(MusicDucker.FullVolume, d.Volume, 1e-6f);
            Assert.IsFalse(d.Ducked);
        }

        [Test]
        public void Volume_StaysInsideZeroToOne()
        {
            var d = new MusicDucker();
            d.SetDucked(true);
            for (int i = 0; i < 600; i++)
            {
                d.Step(1f / 60f);
                Assert.That(d.Volume, Is.InRange(0f, 1f));
            }
        }
    }
}
