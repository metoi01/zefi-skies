using System.Collections.Generic;
using Bendrunner.Sky;
using NUnit.Framework;

namespace Bendrunner.Tests.Sky
{
    public class ShapePickerTests
    {
        private static void AssertNoRepeatInLastTwo(int[] pool, int seed)
        {
            var picker = new ShapePicker(pool, seed);
            var poolSet = new HashSet<int>(pool);
            var seen = new HashSet<int>();
            int p1 = -1, p2 = -1;
            for (int i = 0; i < 1000; i++)
            {
                int s = picker.Next();
                Assert.IsTrue(poolSet.Contains(s), "Havuz disi sekil: " + s);
                Assert.AreNotEqual(p1, s, "Art arda ayni sekil, deneme " + i);
                Assert.AreNotEqual(p2, s, "Son 2 sekilden biri yeniden secildi, deneme " + i);
                seen.Add(s);
                p2 = p1;
                p1 = s;
            }
            Assert.AreEqual(poolSet.Count, seen.Count, "Havuzdaki her sekil zamanla gelmeli.");
        }

        [Test]
        public void FarPool_NoRepeatInLastTwo_1000Draws()
        {
            for (int seed = 0; seed < 5; seed++) AssertNoRepeatInLastTwo(CloudField.FarPool, seed);
        }

        [Test]
        public void MidPool_NoRepeatInLastTwo_1000Draws()
        {
            for (int seed = 0; seed < 5; seed++) AssertNoRepeatInLastTwo(CloudField.MidPool, seed);
        }

        [Test]
        public void NearPool_NoRepeatInLastTwo_1000Draws()
        {
            for (int seed = 0; seed < 5; seed++) AssertNoRepeatInLastTwo(CloudField.NearPool, seed);
        }

        [Test]
        public void SameSeed_SameSequence()
        {
            var a = new ShapePicker(CloudField.MidPool, 42);
            var b = new ShapePicker(CloudField.MidPool, 42);
            for (int i = 0; i < 200; i++) Assert.AreEqual(a.Next(), b.Next());
        }

        [Test]
        public void EmptyPool_Throws()
        {
            Assert.Throws<System.ArgumentException>(() => new ShapePicker(new int[0], 1));
        }
    }
}
