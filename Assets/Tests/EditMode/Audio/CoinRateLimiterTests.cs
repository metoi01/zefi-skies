using Bendrunner.Audio;
using NUnit.Framework;

namespace Bendrunner.Tests.Audio
{
    // Hiz sinirlayici: saniyede en cok 8 nota; zaman disaridan verilir.
    public class CoinRateLimiterTests
    {
        [Test]
        public void Constants_AreFivePerSecond()
        {
            Assert.AreEqual(5, CoinRateLimiter.MaxNotesPerSecond);
            Assert.AreEqual(0.2, CoinRateLimiter.MinInterval, 1e-12);
        }

        [Test]
        public void FirstCoin_IsAlwaysAllowed()
        {
            Assert.IsTrue(new CoinRateLimiter().TryAcquire(0.0));
            Assert.IsTrue(new CoinRateLimiter().TryAcquire(12345.6));
        }

        [Test]
        public void ExactlyAtMinInterval_Allowed_JustBefore_Rejected()
        {
            var limiter = new CoinRateLimiter();
            Assert.IsTrue(limiter.TryAcquire(1.0));
            Assert.IsFalse(limiter.TryAcquire(1.1999), "0.1999 sn: cok erken");
            Assert.IsTrue(limiter.TryAcquire(1.2), "tam 0.2 sn: serbest");
        }

        [Test]
        public void RejectedCoin_DoesNotPushTheWindow()
        {
            var limiter = new CoinRateLimiter();
            Assert.IsTrue(limiter.TryAcquire(0.0));
            Assert.IsFalse(limiter.TryAcquire(0.1));
            Assert.IsTrue(limiter.TryAcquire(0.2), "reddedilen coin pencereyi kaydirmamali");
        }

        // KIRILIR: sinirlayici kaldirilirsa (hep true) 20 coin/sn girisi 20 nota olur.
        [Test]
        public void TwentyCoinsPerSecond_YieldsAtMostFiveNotesPerSecond()
        {
            var limiter = new CoinRateLimiter();
            var accepted = new System.Collections.Generic.List<double>();
            for (int i = 0; i < 20 * 10; i++)               // 10 sn, saniyede 20 coin
            {
                double t = i / 20.0;
                if (limiter.TryAcquire(t)) accepted.Add(t);
            }

            Assert.LessOrEqual(accepted.Count, 5 * 10 + 1);
            Assert.GreaterOrEqual(accepted.Count, 5 * 10, "gereksiz fazla atlamamali");
            for (int w = 0; w < accepted.Count; w++)
            {
                int inWindow = 0;
                for (int k = w; k < accepted.Count && accepted[k] < accepted[w] + 1.0; k++) inWindow++;
                Assert.LessOrEqual(inWindow, CoinRateLimiter.MaxNotesPerSecond, "pencere " + accepted[w]);
            }
        }

        [Test]
        public void SparseCoins_AreNeverSkipped()
        {
            var limiter = new CoinRateLimiter();
            for (int i = 0; i < 20; i++) Assert.IsTrue(limiter.TryAcquire(i * 0.25), "coin " + i);
        }

        [Test]
        public void CustomInterval_IsHonoured()
        {
            var limiter = new CoinRateLimiter();
            Assert.IsTrue(limiter.TryAcquire(0.0, 0.4));
            Assert.IsFalse(limiter.TryAcquire(0.3, 0.4));
            Assert.IsTrue(limiter.TryAcquire(0.4, 0.4));
        }

        [Test]
        public void TimeGoingBackwards_ResetsLimit()
        {
            var limiter = new CoinRateLimiter();
            limiter.TryAcquire(100.0);
            Assert.IsTrue(limiter.TryAcquire(1.0));
        }

        [Test]
        public void Reset_ForgetsLastNote()
        {
            var limiter = new CoinRateLimiter();
            limiter.TryAcquire(5.0);
            limiter.Reset();
            Assert.IsTrue(limiter.TryAcquire(5.01));
        }
    }
}
