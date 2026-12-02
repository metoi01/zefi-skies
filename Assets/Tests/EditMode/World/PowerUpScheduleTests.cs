using System;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Guclendirici siklik kurali (PowerUpSchedule, saf C#). 1000 tohum x 300 parca.
    /// Mutasyon: Next'teki "_since &gt;= Pity" zorlamasi kaldirilirsa en uzun bosluk Pity'yi asar -> PityCounter KIRMIZI.
    /// </summary>
    public class PowerUpScheduleTests
    {
        private const int Seeds = 1000;
        private const int Chunks = 300;

        [Test]
        public void FirstPowerUp_WithinFirstThreeChunks()
        {
            for (int seed = 0; seed < Seeds; seed++)
            {
                var s = new PowerUpSchedule(seed);
                int first = -1;
                for (int i = 1; i <= PowerUpSchedule.FirstBy && first < 0; i++)
                {
                    PowerUpSlot slot;
                    if (s.Next(out slot)) first = i;
                }
                Assert.That(first, Is.InRange(1, PowerUpSchedule.FirstBy), "seed " + seed);
            }
            Assert.That(PowerUpSchedule.FirstBy, Is.EqualTo(3));
        }

        [Test]
        public void PityCounter_NeverMoreThanPityChunksWithout()
        {
            int maxGap = 0;
            for (int seed = 0; seed < Seeds; seed++)
            {
                var s = new PowerUpSchedule(seed);
                int last = 0;
                for (int i = 1; i <= Chunks; i++)
                {
                    PowerUpSlot slot;
                    if (!s.Next(out slot)) continue;
                    maxGap = Math.Max(maxGap, i - last);
                    last = i;
                }
                maxGap = Math.Max(maxGap, Chunks + 1 - last); // sondaki bosluk da sinirli
            }
            Assert.That(maxGap, Is.LessThanOrEqualTo(PowerUpSchedule.Pity), "acima sayaci");
            Assert.That(PowerUpSchedule.Pity, Is.EqualTo(7));
        }

        [Test]
        public void OneAtATime_AtMostOnePerChunk_AndAtLeastMinGapApart()
        {
            int minGap = int.MaxValue;
            for (int seed = 0; seed < Seeds; seed++)
            {
                var s = new PowerUpSchedule(seed);
                int last = -1;
                for (int i = 1; i <= Chunks; i++)
                {
                    PowerUpSlot slot;
                    if (!s.Next(out slot)) continue; // Next parca basina en cok bir yuva verir (tek out)
                    if (last > 0) minGap = Math.Min(minGap, i - last);
                    last = i;
                }
            }
            Assert.That(minGap, Is.GreaterThanOrEqualTo(PowerUpSchedule.MinGap));
        }

        [Test]
        public void Average_AboutEveryFiveChunks_AndKindWeightsOrdered()
        {
            long count = 0;
            int[] kinds = new int[4];
            for (int seed = 0; seed < Seeds; seed++)
            {
                var s = new PowerUpSchedule(seed);
                for (int i = 1; i <= Chunks; i++)
                {
                    PowerUpSlot slot;
                    if (!s.Next(out slot)) continue;
                    count++;
                    kinds[(int)slot.Kind]++;
                    Assert.That(slot.Z, Is.EqualTo(PowerUpSchedule.SlotZ));
                    Assert.That(slot.Lane, Is.InRange(0, 2));
                }
            }
            double mean = (double)Seeds * Chunks / count;
            TestContext.Out.WriteLine("[GUCLENDIRICI] ortalama aralik " + mean.ToString("0.00") + " parca (tahmin " +
                PowerUpSchedule.MeanGapEstimate.ToString("0.00") + "), turler Shield " + kinds[0] + " x2 " + kinds[1] +
                " HighJump " + kinds[2] + " Magnet " + kinds[3]);
            Assert.That(mean, Is.InRange(4.3, 5.5));
            Assert.That(kinds[(int)PowerUpKind.Magnet], Is.GreaterThan(kinds[(int)PowerUpKind.Invincible]));
            Assert.That(kinds[(int)PowerUpKind.CoinsDoubled], Is.GreaterThan(kinds[(int)PowerUpKind.Invincible]));
            Assert.That(kinds[(int)PowerUpKind.Invincible], Is.GreaterThan(kinds[(int)PowerUpKind.HighJump]));
            Assert.That(kinds[(int)PowerUpKind.HighJump], Is.GreaterThan(0));
        }

        [Test]
        public void SameSeed_SameSchedule()
        {
            var a = new PowerUpSchedule(42);
            var b = new PowerUpSchedule(42);
            for (int i = 0; i < 200; i++)
            {
                PowerUpSlot sa, sb;
                bool ha = a.Next(out sa), hb = b.Next(out sb);
                Assert.AreEqual(ha, hb);
                if (ha)
                {
                    Assert.AreEqual(sa.Kind, sb.Kind);
                    Assert.AreEqual(sa.Lane, sb.Lane);
                }
            }
        }
    }
}
