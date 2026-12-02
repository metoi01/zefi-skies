using System;
using Bendrunner.Core.Motion;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Foundation
{
    public class SpringTests
    {
        private const float Dt = 1f / 60f;

        private static float MaxOvershoot(Spring s, float target, float seconds)
        {
            float max = s.Value;
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
                max = Mathf.Max(max, s.Step(target, Dt));
            return (max - target) / target;
        }

        [Test]
        public void JellyBody_ConvergesToTargetWithin2Seconds()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody);
            for (int i = 0; i < 120; i++) s.Step(1f, Dt);
            Assert.Less(Mathf.Abs(s.Value - 1f), 0.001f);
        }

        [Test]
        public void JellyBody_OvershootIsAbout9Percent()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody);
            float overshoot = MaxOvershoot(s, 1f, 2f);
            Assert.AreEqual(0.09f, overshoot, 0.02f);
        }

        [Test]
        public void SoftSlowHeavy_DoesNotOvershoot()
        {
            Spring s = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
            float overshoot = MaxOvershoot(s, 1f, 5f);
            Assert.Less(overshoot, 0.01f);
        }

        [Test]
        public void SoftSlowHeavy_Settles()
        {
            Spring s = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
            for (int i = 0; i < 300; i++) s.Step(1f, Dt);
            Assert.Less(Mathf.Abs(s.Value - 1f), 0.001f);
        }

        [Test]
        public void TargetChangeMidFlight_ContinuesFromCurrentValueAndVelocity()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody);
            for (int i = 0; i < 6; i++) s.Step(1f, Dt);
            float x0 = s.Value;
            float v0 = s.Velocity;
            Assert.Greater(v0, 0f, "hazirlik: yay hedefe dogru hizlanmis olmali");

            const float tiny = 0.001f;
            s.Step(-1f, tiny); // hedef aniden ters tarafa

            // Hiz ancak ivme * dt kadar degisebilir: isaret ve buyukluk surekli kalir.
            float accelBound = (s.Stiffness * (Mathf.Abs(-1f - x0)) + s.Damping * Mathf.Abs(v0)) / s.Mass;
            Assert.Greater(s.Velocity, 0f);
            Assert.LessOrEqual(Mathf.Abs(s.Velocity - v0), accelBound * tiny * 1.01f);
            Assert.AreEqual(x0, s.Value, Mathf.Abs(v0) * tiny * 1.5f + accelBound * tiny * tiny);
        }

        [TestCase(0.1f)]
        [TestCase(1f)]
        public void LargeDt_StaysFiniteAndBounded_ForAllPresets(float dt)
        {
            foreach (SpringPreset p in Enum.GetValues(typeof(SpringPreset)))
            {
                Spring s = SpringPresets.Create(p);
                for (int i = 0; i < 600; i++)
                {
                    float v = s.Step(1f, dt);
                    Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v), p + " dt=" + dt + " adim " + i);
                    Assert.Less(Mathf.Abs(v), 10f, p + " dt=" + dt + " adim " + i);
                }
            }
        }

        [Test]
        public void HugeDt_IsClampedToMaxDt()
        {
            Spring clamped = SpringPresets.Create(SpringPreset.JellyBody);
            Spring huge = SpringPresets.Create(SpringPreset.JellyBody);
            clamped.Step(1f, Spring.MaxDt);
            huge.Step(1f, 1f);
            Assert.AreEqual(clamped.Value, huge.Value, 1e-6f);
            Assert.AreEqual(clamped.Velocity, huge.Velocity, 1e-6f);
        }

        [TestCase(0f)]
        [TestCase(-0.5f)]
        [TestCase(float.NaN)]
        public void NonPositiveDt_ChangesNothing(float dt)
        {
            Spring s = SpringPresets.Create(SpringPreset.LightBouncy, 0.25f);
            s.Impulse(2f);
            float v = s.Velocity;
            float result = s.Step(5f, dt);
            Assert.AreEqual(0.25f, result);
            Assert.AreEqual(0.25f, s.Value);
            Assert.AreEqual(v, s.Velocity);
        }

        [Test]
        public void NonFiniteTarget_ChangesNothing()
        {
            Spring s = SpringPresets.Create(SpringPreset.Snappy, 0.5f);
            s.Step(float.NaN, Dt);
            s.Step(float.PositiveInfinity, Dt);
            Assert.AreEqual(0.5f, s.Value);
            Assert.AreEqual(0f, s.Velocity);
        }

        [Test]
        public void Impulse_IncreasesVelocity_AndMovesValue()
        {
            Spring s = SpringPresets.Create(SpringPreset.Snappy);
            s.Impulse(3f);
            Assert.AreEqual(3f, s.Velocity, 1e-6f);
            s.Impulse(1f);
            Assert.AreEqual(4f, s.Velocity, 1e-6f);
            s.Step(0f, Dt);
            Assert.Greater(s.Value, 0f);
        }

        [Test]
        public void Snap_SetsValue_AndZeroesVelocity()
        {
            Spring s = SpringPresets.Create(SpringPreset.JellyBody);
            s.Impulse(5f);
            s.Step(1f, Dt);
            Assert.AreNotEqual(0f, s.Velocity);
            s.Snap(0.7f);
            Assert.AreEqual(0.7f, s.Value);
            Assert.AreEqual(0f, s.Velocity);
        }

        [Test]
        public void Ctor_NonPositiveMass_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Spring(0f, 100f, 10f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Spring(-1f, 100f, 10f));
        }

        [Test]
        public void Spring3_StepsEachAxisLikeScalarSpring()
        {
            var v = new Spring3(0.45f, 150f, 10f, new Vector3(1f, 2f, 3f));
            var sx = new Spring(0.45f, 150f, 10f, 1f);
            var sy = new Spring(0.45f, 150f, 10f, 2f);
            var sz = new Spring(0.45f, 150f, 10f, 3f);
            Vector3 target = new Vector3(4f, -1f, 0f);
            v.Impulse(new Vector3(1f, 0f, -1f));
            sx.Impulse(1f); sz.Impulse(-1f);
            Vector3 r = default;
            for (int i = 0; i < 30; i++)
            {
                r = v.Step(target, Dt);
                sx.Step(target.x, Dt); sy.Step(target.y, Dt); sz.Step(target.z, Dt);
            }
            Assert.AreEqual(sx.Value, r.x, 1e-6f);
            Assert.AreEqual(sy.Value, r.y, 1e-6f);
            Assert.AreEqual(sz.Value, r.z, 1e-6f);
            Assert.AreEqual(sx.Velocity, v.Velocity.x, 1e-6f);

            v.Snap(Vector3.one);
            Assert.AreEqual(Vector3.one, v.Value);
            Assert.AreEqual(Vector3.zero, v.Velocity);
        }

        [Test]
        public void Presets_AreCreated_WithPositiveMass_AndInitialValue()
        {
            foreach (SpringPreset p in Enum.GetValues(typeof(SpringPreset)))
            {
                Spring s = SpringPresets.Create(p, 0.3f);
                Assert.NotNull(s, p.ToString());
                Assert.Greater(s.Mass, 0f, p.ToString());
                Assert.Greater(s.Stiffness, 0f, p.ToString());
                Assert.GreaterOrEqual(s.Damping, 0f, p.ToString());
                Assert.AreEqual(0.3f, s.Value, p.ToString());
            }
        }

        [Test]
        public void Presets_MatchDocumentNumbers()
        {
            AssertPreset(SpringPreset.JellyBody, 0.45f, 150f, 10.0f);
            AssertPreset(SpringPreset.TuftAiry, 0.35f, 73f, 4.7f);
            AssertPreset(SpringPreset.SoftSlowHeavy, 3f, 224f, 45f);
            AssertPreset(SpringPreset.LightSnappy, 0.45f, 181f, 13f);
            AssertPreset(SpringPreset.LightBouncy, 0.45f, 128f, 7.6f);
            AssertPreset(SpringPreset.SnappyBouncy, 1f, 322f, 21.5f);
            AssertPreset(SpringPreset.Snappy, 1f, 456f, 35f);
            AssertPreset(SpringPreset.Firm, 1f, 570f, 45.4f);
            AssertPreset(SpringPreset.AirySoft, 0.35f, 43f, 6.0f);
            AssertPreset(SpringPreset.AiryLoose, 0.35f, 49f, 3.5f);
        }

        private static void AssertPreset(SpringPreset p, float m, float k, float c)
        {
            Spring s = SpringPresets.Create(p);
            Assert.AreEqual(m, s.Mass, 1e-6f, p + " mass");
            Assert.AreEqual(k, s.Stiffness, 1e-6f, p + " stiffness");
            Assert.AreEqual(c, s.Damping, 1e-6f, p + " damping");
        }
    }
}
