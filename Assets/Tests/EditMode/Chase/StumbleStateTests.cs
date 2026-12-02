using System.Collections.Generic;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Carpisma siniflandirma tablosu (StrikeClassifier) + kurallar tablosu (StumbleState) birebir.
    /// </summary>
    public class StumbleStateTests
    {
        private const float R = 0.5f;          // oyuncu yaricapi
        private const float HalfW = 1.7f;      // Block 3,4 m
        private const float ZMin = 20f;
        private const float Dt60 = 1f / 60f;

        // Onden giris (prevZ + r <= zMin + 0,05), yanal ortusme secilerek.
        private static StrikeInput Front(float playerX, ObstacleKind kind = ObstacleKind.Block, bool shield = false)
        {
            return new StrikeInput
            {
                PrevZ = ZMin - R - 0.2f, PlayerX = playerX, PlayerY = 0f, Radius = R,
                BoxZMin = ZMin, BoxCenterX = 0f, BoxHalfWidth = HalfW, Kind = kind, ShieldActive = shield
            };
        }

        // Yandan giris (serit degisimi): prevZ + r > zMin + 0,05.
        private static StrikeInput Side(bool shield = false)
        {
            return new StrikeInput
            {
                PrevZ = ZMin + 0.6f, PlayerX = 2.1f, PlayerY = 0f, Radius = R,
                BoxZMin = ZMin, BoxCenterX = 0f, BoxHalfWidth = HalfW, Kind = ObstacleKind.Block, ShieldActive = shield
            };
        }

        private static StrikeInput GapFall(bool shield = false)
        {
            return new StrikeInput { PlayerY = -0.4f, Radius = R, Kind = ObstacleKind.Gap, ShieldActive = shield };
        }

        private static void Run(StumbleState s, float seconds, float dt = Dt60)
        {
            int n = (int)System.Math.Round(seconds / dt);
            for (int i = 0; i < n; i++) s.Tick(dt);
        }

        // ---------------------------------------------------------------- siniflandirma tablosu -> sonuc

        [Test]
        public void Table_FrontCrash_OverlapAtLeast0_6_IsCrashed_GameOver()
        {
            // ov = (1,7 + 0,5) - |x|: x = 1,5 -> 0,7, x = 0 -> 2,2.
            Assert.AreEqual(StrikeOutcome.Crashed, new StumbleState().Strike(StrikeClassifier.Classify(Front(0f))));
            Assert.AreEqual(StrikeOutcome.Crashed, new StumbleState().Strike(StrikeClassifier.Classify(Front(1.5f))), "ov 0,7");
        }

        [Test]
        public void Table_CornerGraze_OverlapBelow0_6_IsStumbled()
        {
            var s = new StumbleState();
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Front(1.65f)), "ov 0,55 < 0,6");
            Assert.AreEqual(StrikeOutcome.Stumbled, s.Strike(StrikeClassifier.Classify(Front(1.65f))));
            Assert.IsTrue(s.IsRecovering);
        }

        [Test]
        public void Table_SideScrape_IsStumbled_RunContinues()
        {
            var s = new StumbleState();
            Assert.AreEqual(StrikeOutcome.Stumbled, s.Strike(StrikeClassifier.Classify(Side())));
            Assert.AreEqual(1, s.StumbleCount);
        }

        [Test]
        public void Table_GapFall_IsStumbled()
        {
            Assert.AreEqual(StrikeOutcome.Stumbled, new StumbleState().Strike(StrikeClassifier.Classify(GapFall())));
        }

        [Test]
        public void Table_Drop_HeadOn_IsAlwaysStumbled_NeverCrash()
        {
            // Tam ortadan (ov 2,2) carpma bile Drop'ta sersemleme.
            Assert.AreEqual(StrikeOutcome.Stumbled, new StumbleState().Strike(StrikeClassifier.Classify(Front(0f, ObstacleKind.Drop))));
        }

        [Test]
        public void Table_ShieldOn_EveryKind_Absorbed_NotCounted()
        {
            var s = new StumbleState();
            foreach (StrikeInput input in new[] { Front(0f, shield: true), Front(1.65f, shield: true), Side(true), GapFall(true), Front(0f, ObstacleKind.Drop, true) })
            {
                Assert.AreEqual(StrikeOutcome.Absorbed, s.Strike(StrikeClassifier.Classify(input)));
            }
            Assert.IsFalse(s.IsRecovering, "Shield yuttu: sersemleme sayilmadi");
            Assert.AreEqual(0, s.StumbleCount);
            Assert.AreEqual(1f, s.SpeedFactor);
        }

        [Test]
        public void ShieldOn_DuringRecovery_StillAbsorbed_NotCaught()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            Run(s, 2f);
            Assert.IsTrue(s.IsRecovering);
            Assert.AreEqual(StrikeOutcome.Absorbed, s.Strike(StrikeResult.Absorbed));
            Assert.IsTrue(s.IsRecovering);
        }

        // ---------------------------------------------------------------- ikinci sans

        [Test]
        public void SecondStumble_WhileRecovering_IsCaught()
        {
            var s = new StumbleState();
            Assert.AreEqual(StrikeOutcome.Stumbled, s.Strike(StrikeResult.Stumble), "1. sersemleme = uyari");
            Run(s, ChaseTuning.InvulnerableSeconds + 0.1f);
            Assert.IsTrue(s.IsRecovering);
            Assert.AreEqual(StrikeOutcome.Caught, s.Strike(StrikeResult.Stumble), "toparlanma surerken 2. = Caught");
        }

        [Test]
        public void Crash_WhileRecovering_IsCrashed()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            Run(s, 2f);
            Assert.AreEqual(StrikeOutcome.Crashed, s.Strike(StrikeResult.Crash));
        }

        [Test]
        public void Invulnerable_1_2s_ObstaclesIgnored_ThenCounted()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            Assert.IsTrue(s.IsInvulnerable);
            Run(s, 1.1f);
            Assert.AreEqual(StrikeOutcome.Ignored, s.Strike(StrikeResult.Stumble), "1,1 sn: dokunulmaz");
            Assert.AreEqual(StrikeOutcome.Ignored, s.Strike(StrikeResult.Crash), "dokunulmazlik on carpmayi da yutar (ayni engel)");
            Run(s, 0.12f);
            Assert.IsFalse(s.IsInvulnerable, "1,2 sn sonra biter");
            Assert.AreEqual(StrikeOutcome.Caught, s.Strike(StrikeResult.Stumble));
        }

        [Test]
        public void Recovery_TenSecondsCleanRun_GivesSecondChanceBack()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            int recoveredAt = -1;
            for (int i = 1; i <= 11 * 60; i++)
            {
                if (s.Tick(Dt60) && recoveredAt < 0) recoveredAt = i;
            }
            Assert.AreEqual(10f, recoveredAt * Dt60, 1.5f * Dt60, "toparlanma 10 sn");
            Assert.IsFalse(s.IsRecovering);
            Assert.AreEqual(1, s.RecoveryCount);
            Assert.AreEqual(StrikeOutcome.Stumbled, s.Strike(StrikeResult.Stumble), "ikinci hak geri geldi: yine uyari");
        }

        [Test]
        public void Recovery_StillRunningJustBeforeTenSeconds()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            Run(s, 9.9f);
            Assert.IsTrue(s.IsRecovering, "9,9 sn'de toparlanma suruyor");
            Assert.AreEqual(9.9f / 10f, s.Recovery01, 0.01f);
            Run(s, 2f * ChaseTuning.InvulnerableSeconds);
            Assert.IsFalse(s.IsRecovering);
        }

        [Test]
        public void Recovery_EachCoinMinus0_2s_AtLeast6s()
        {
            Assert.AreEqual(10f, StumbleState.RequiredSeconds(0), 1e-5f);
            Assert.AreEqual(9f, StumbleState.RequiredSeconds(5), 1e-5f);
            Assert.AreEqual(6f, StumbleState.RequiredSeconds(20), 1e-5f);
            Assert.AreEqual(6f, StumbleState.RequiredSeconds(60), 1e-5f, "en az 6 sn");

            var s = new StumbleState();
            s.AddCoin(); // toparlanma disinda sayilmaz
            s.Strike(StrikeResult.Stumble);
            for (int i = 0; i < 5; i++) s.AddCoin();
            Assert.AreEqual(9f, s.RequiredRecoverySeconds, 1e-5f);
            Run(s, 8.9f);
            Assert.IsTrue(s.IsRecovering);
            Run(s, 0.2f);
            Assert.IsFalse(s.IsRecovering, "5 coin: 9 sn");
        }

        [Test]
        public void Speed_DropsTo0_65_ThenSoftSlowHeavyBackToOne_NoOvershoot()
        {
            var s = new StumbleState();
            Assert.AreEqual(1f, s.SpeedFactor);
            s.Strike(StrikeResult.Stumble);
            Assert.AreEqual(0.65f, s.SpeedFactor, 1e-6f);
            float max = 0f, prev = s.SpeedFactor;
            bool monotone = true;
            for (int i = 0; i < 120; i++)
            {
                s.Tick(Dt60);
                max = System.Math.Max(max, s.SpeedFactor);
                if (s.SpeedFactor + 1e-6f < prev) monotone = false;
                prev = s.SpeedFactor;
            }
            Assert.AreEqual(1f, s.SpeedFactor, 0.005f, "2 sn icinde 1'e doner");
            Assert.Less(max, 1.005f, "SoftSlowHeavy (zeta 0,87): asma ~%0,4");
            Assert.IsTrue(monotone || max < 1.005f);
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            var s = new StumbleState();
            s.Strike(StrikeResult.Stumble);
            s.AddCoin();
            Run(s, 0.5f);
            s.Reset();
            Assert.IsFalse(s.IsRecovering);
            Assert.IsFalse(s.IsInvulnerable);
            Assert.AreEqual(0, s.StumbleCount);
            Assert.AreEqual(0, s.RecoveryCoins);
            Assert.AreEqual(1f, s.SpeedFactor);
            Assert.AreEqual(StrikeOutcome.Stumbled, s.Strike(StrikeResult.Stumble));
        }

        [Test]
        public void FrameRateIndependent_RecoveryAndInvulnerability_30_60_144_240Hz()
        {
            var report = new List<string>();
            foreach (int hz in new[] { 30, 60, 144, 240 })
            {
                float dt = 1f / hz;
                var s = new StumbleState();
                s.Strike(StrikeResult.Stumble);
                float t = 0f, invulnEnd = -1f, recovered = -1f;
                while (t < 12f)
                {
                    bool rec = s.Tick(dt);
                    t += dt;
                    if (invulnEnd < 0f && !s.IsInvulnerable) invulnEnd = t;
                    if (rec && recovered < 0f) recovered = t;
                }
                report.Add(hz + " Hz: dokunulmazlik " + invulnEnd.ToString("0.000") + " sn, toparlanma " + recovered.ToString("0.000") + " sn");
                Assert.AreEqual(ChaseTuning.InvulnerableSeconds, invulnEnd, 1.01f * dt, report[report.Count - 1]);
                Assert.AreEqual(ChaseTuning.RecoverySeconds, recovered, 1.01f * dt, report[report.Count - 1]);
            }
            UnityEngine.Debug.Log("[TG] kare hizi: " + string.Join(" | ", report));
        }
    }
}
