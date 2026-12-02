using Bendrunner.Render;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Render
{
    public class BendMathTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void Fever_MultipliesVerticalTargetBy1_6()
        {
            float normal = BendMath.VerticalTarget(0.5f, 0f, false);
            float fever = BendMath.VerticalTarget(0.5f, 1f, false);
            Assert.AreEqual(1.6f, fever / normal, 1e-4f);
        }

        [Test]
        public void Fever_MultipliesLateralTargetBy1_6()
        {
            float normal = BendMath.LateralTarget(-0.7f, 0f, false);
            float fever = BendMath.LateralTarget(-0.7f, 1f, false);
            Assert.AreEqual(1.6f, fever / normal, 1e-4f);
        }

        [Test]
        public void ReducedMotion_ConstantBase_NoLateral()
        {
            Assert.AreEqual(BendTuning.VerticalBase, BendMath.VerticalTarget(0f, 0f, true));
            Assert.AreEqual(BendTuning.VerticalBase, BendMath.VerticalTarget(1f, 1f, true));
            Assert.AreEqual(0f, BendMath.LateralTarget(1f, 1f, true));
        }

        [Test]
        public void VerticalTarget_IncreasesWithSpeed()
        {
            float prev = BendMath.VerticalTarget(0f, 0f, false);
            Assert.AreEqual(BendTuning.VerticalBase, prev, 1e-6f);
            for (int i = 1; i <= 10; i++)
            {
                float v = BendMath.VerticalTarget(i / 10f, 0f, false);
                Assert.Greater(v, prev);
                prev = v;
            }
        }

        [Test]
        public void Simulator_ReachesTargetWithoutOvershoot()
        {
            var sim = new BendSimulator { Speed01 = 1f };
            sim.SetLateralTarget(1f);
            float vTarget = BendMath.VerticalTarget(1f, 0f, false);
            float xTarget = BendMath.LateralTarget(1f, 0f, false);
            float maxV = 0f, maxX = 0f;
            for (int i = 0; i < 300; i++) // yana yay ~1,5 sn'de oturur (massive, very lazy); 5 sn bekle
            {
                sim.Step(Dt);
                maxV = Mathf.Max(maxV, sim.CurveStrength);
                maxX = Mathf.Max(maxX, sim.CurveX);
            }
            // Dikey SoftSlowHeavy zeta ~0,87 (asma ~%0,4), yana zeta 1,12 (asmasiz); SpringTests gibi %1 alti "asmasiz".
            float moveV = vTarget - BendTuning.VerticalBase;
            Assert.Less((maxV - vTarget) / moveV, 0.01f);
            Assert.Less((maxX - xTarget) / xTarget, 0.01f);
            Assert.AreEqual(vTarget, sim.CurveStrength, vTarget * 0.01f);
            Assert.AreEqual(xTarget, sim.CurveX, xTarget * 0.01f);
        }

        [Test]
        public void Simulator_MovesGradually_NotInstantly()
        {
            var sim = new BendSimulator();
            sim.SetLateralTarget(1f);
            sim.Step(Dt);
            Assert.Greater(sim.CurveX, 0f);
            Assert.Less(sim.CurveX, BendTuning.LateralMax * 0.5f);
        }

        [Test]
        public void Simulator_ReducedMotion_SnapsToBase()
        {
            var sim = new BendSimulator { Speed01 = 1f, Fever01 = 1f };
            sim.SetLateralTarget(1f);
            for (int i = 0; i < 30; i++) sim.Step(Dt);
            sim.ReducedMotion = true;
            sim.Step(Dt);
            Assert.AreEqual(BendTuning.VerticalBase, sim.CurveStrength);
            Assert.AreEqual(0f, sim.CurveX);
        }

        [Test]
        public void WorldCurver_SuppressedFlag_DefaultsFalse_AndControllerSetsIt()
        {
            Assert.IsFalse(WorldCurver.Suppressed);
            var go = new GameObject("bend");
            try
            {
                go.AddComponent<BendController>();
                Assert.IsTrue(WorldCurver.Suppressed);
                go.SetActive(false);
                Assert.IsFalse(WorldCurver.Suppressed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                WorldCurver.Suppressed = false;
            }
        }
    }
}
