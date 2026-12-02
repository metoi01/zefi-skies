using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Chase
{
    /// <summary>Grumbo mesafe yayi (14 -&gt; 3,5 -&gt; 14) ve oturum cezasi (kombo -1, Flow -%30, Fever surer, neden).</summary>
    public class ChaserDistanceTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void Hidden_14m_WhenNotRecovering()
        {
            var d = new ChaserDistance();
            var s = new StumbleState();
            for (int i = 0; i < 60; i++) d.Tick(s, Dt, false);
            Assert.AreEqual(14f, d.Distance, 1e-4f);
            Assert.AreEqual(0f, d.Closeness01, 1e-4f);
        }

        [Test]
        public void Stumble_SpringsTo3_5m_ThenLinearBackTo14_WithRecovery()
        {
            var d = new ChaserDistance();
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            Assert.AreEqual(3.5f, ChaserDistance.Target(s), 1e-5f, "sersemleme aninda hedef 3,5 m");

            float min = 14f;
            for (int i = 0; i < 60; i++) { s.Tick(Dt); d.Tick(s, Dt, false); min = Mathf.Min(min, d.Distance); }
            // 1 sn: yay (SoftSlowHeavy, ~0,5 sn oturma) hedefe yetisti; hedef toparlanmayla %10 geride (4,55 m).
            Assert.AreEqual(ChaserDistance.Target(s), d.Distance, 0.3f, "1 sn'de hedefte (hareketli hedefin yay gecikmesi ~0,2 m)");
            Assert.Greater(min, 3.5f - 0.05f, "asma yok denecek kadar az (zeta 0,87)");

            // Toparlanma yarisinda hedef dogrusal: 3,5 + 10,5 x 0,5 = 8,75.
            for (int i = 0; i < 240; i++) { s.Tick(Dt); d.Tick(s, Dt, false); }
            Assert.AreEqual(0.5f, s.Recovery01, 0.01f);
            Assert.AreEqual(8.75f, ChaserDistance.Target(s), 0.11f);
            Assert.AreEqual(8.75f, d.Distance, 0.3f);

            // Toparlaninca 14 (gizli).
            for (int i = 0; i < 6 * 60; i++) { s.Tick(Dt); d.Tick(s, Dt, false); }
            Assert.IsFalse(s.IsRecovering);
            Assert.AreEqual(14f, d.Distance, 0.05f);
        }

        [Test]
        public void ReducedMotion_JumpsToTarget_ApproachStillVisible()
        {
            var d = new ChaserDistance();
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            d.Tick(s, Dt, true);
            Assert.AreEqual(ChaserDistance.Target(s), d.Distance, 1e-4f);
            Assert.AreEqual(1f, d.Closeness01, 0.01f, "yakin: yine gorunur");
        }

        // ---------------------------------------------------------------- oturum cezasi

        private static RunSession MakeSession(out GameObject go, double[] clock)
        {
            go = new GameObject("ChaseSession");
            RunSession s = go.AddComponent<RunSession>();
            s.Init(new InMemorySaveStore(), () => clock[0]);
            s.IsPlaying = () => true;
            s.BeginRun();
            return s;
        }

        [Test]
        public void Penalty_ComboMinusOneStep_NotReset_FlowMinus30Percent()
        {
            var clock = new[] { 100.0 };
            GameObject go;
            RunSession s = MakeSession(out go, clock);
            try
            {
                for (int i = 0; i < 3; i++) s.ReportNearMiss(i + 1, 0.3f, true);
                Assert.AreEqual(4, s.NearMissMultiplier);
                // Kapasiteden bagimsiz (Fever Boost dengesi 2026-12-01: kapasite 10 -> 115): %90 dolu gosterge.
                int cap = ScoreTuning.FlowCapacityCoins;
                int coins = cap * 9 / 10;
                for (int i = 0; i < coins; i++) { clock[0] += 0.1; s.AddCoin(); }
                Assert.AreEqual((float)coins / cap, s.Fill01, 1e-5f);

                s.ApplyStumblePenalty();
                Assert.AreEqual(3, s.NearMissMultiplier, "kombo 1 basamak duser, sifirlanmaz");
                int keep = (int)System.Math.Floor(coins * 0.7 + 1e-4);
                Assert.AreEqual((float)keep / cap, s.Fill01, 1e-5f, "Flow -%30 (9 -> 6 coin oraninda)");
                Assert.IsFalse(s.FeverActive);

                s.ApplyStumblePenalty();
                s.ApplyStumblePenalty();
                s.ApplyStumblePenalty();
                Assert.AreEqual(ScoreTuning.BaseMultiplier, s.NearMissMultiplier, "en az 1");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Penalty_FeverContinues()
        {
            var clock = new[] { 100.0 };
            GameObject go;
            RunSession s = MakeSession(out go, clock);
            try
            {
                for (int i = 0; i < ScoreTuning.FlowCapacityCoins; i++) { clock[0] += 0.1; s.AddCoin(); }
                Assert.IsTrue(s.FeverActive);
                double before = s.FeverRemaining;
                s.ApplyStumblePenalty();
                Assert.IsTrue(s.FeverActive, "Fever surer");
                Assert.AreEqual(before, s.FeverRemaining, 1e-6);
                Assert.AreEqual(1f, s.Fill01);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void EndCause_CaughtEvent_ThenNewRun_BackToCrash()
        {
            var clock = new[] { 100.0 };
            GameObject go;
            RunSession s = MakeSession(out go, clock);
            try
            {
                Assert.AreEqual(RunEndCause.Crash, s.LastEndCause);
                // EditMode'da OnEnable (PlayerEvents.Caught aboneligi) calismaz: isleyici dogrudan.
                typeof(RunSession).GetMethod("HandleCaught", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(s, null);
                Assert.AreEqual(RunEndCause.Caught, s.LastEndCause);
                Assert.AreEqual(UiStrings.GrumboCaught, UiStrings.RunOverTitle(s.LastEndCause));
                s.BeginRun();
                Assert.AreEqual(RunEndCause.Crash, s.LastEndCause, "yeni kosuda sifir");
                Assert.AreEqual(UiStrings.RunOver, UiStrings.RunOverTitle(s.LastEndCause));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
