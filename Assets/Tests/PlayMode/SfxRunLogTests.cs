using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Bendrunner.Audio;
using Bendrunner.Core.Input;
using Bendrunner.Tests.Variety;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.AudioRun
{
    /// <summary>
    /// 60 sn tipik kosu ses olcumu: gercek Level (GameWiring + VarietyBot), AudioDirector.PlayRequested ile her ses ISTEGI
    /// (oyun zamani, SfxId, perde, calindi mi) kaydedilir. Kayit docs/audio-preview/kosu_60sn_istekler.csv'ye yazilir
    /// (onizleme araci eski/yeni zaman cizelgesini bundan uretir: eski politika = her istek calar, coin 8/sn).
    /// Olculen (yeni politika): her ses turunde calinan tekrar &lt;= 6 Hz, coin &lt;= 5 Hz.
    /// Bot 60 sn'de guclendirici/near-miss/oyun sonu nadiren yasar: bunlar gercek olay yollarindan ZORLANIR
    /// (CollisionDetection guclendirici olaylari 4 tur, NearMissSensor.Report -> oturum -> kombo, CollisionDetection.Collided
    /// -> oyun sonu); inis bot ziplamalarindan gelir (Jump, perde LandPitch).
    /// </summary>
    public class SfxRunLogTests
    {
        public const string CsvPath = "docs/audio-preview/kosu_60sn_istekler.csv";
        private const double RunSeconds = 60.0;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private struct Req
        {
            public double T;
            public SfxId Id;
            public float Pitch;
            public bool Played;
            public float Volume;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Bot_60s_TypicalRun_SfxRatesBounded_LogWritten()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            w.Audio.SetEnabled(true);
            w.Audio.Unlock();
            w.Audio.Clock = () => Time.timeAsDouble;           // oyun zamani (captureDeltaTime ile kare basina Dt)
            w.World.Begin(4242);
            yield return null;

            var log = new List<Req>();
            double t0 = Time.timeAsDouble;
            w.Audio.PlayRequested = (t, id, pitch, played) => log.Add(new Req { T = t - t0, Id = id, Pitch = pitch, Played = played, Volume = played ? w.Audio.LastSfxVolume : 0f });
            var bot = new VarietyBot(w.World, w.Player);
            int deaths = 0, frames = 0, nextForced = 0;
            MethodInfo report = typeof(NearMissSensor).GetMethod("Report", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(report, "NearMissSensor.Report");
            // Zorlanan olaylar (sn, tur): 1-4 guclendirici, 5 near-miss, 6 oyun sonu.
            var forced = new (double t, int kind)[] { (8, 1), (12, 5), (12.6, 5), (16, 2), (24, 3), (28, 5), (32, 4), (40, 5), (44, 5), (58, 6) };
            int maxFrames = (int)(RunSeconds / Dt) + 10;
            while (Time.timeAsDouble - t0 < RunSeconds && frames < maxFrames)
            {
                double now = Time.timeAsDouble - t0;
                while (nextForced < forced.Length && now >= forced[nextForced].t && GameLogic._gameState == GameLogic.GameState.Playing)
                {
                    int k = forced[nextForced++].kind;
                    var dummy = new GameObject("ForcedPickup");
                    if (k == 1) CollisionDetection.CollidedInvinciblePowerUp?.Invoke(dummy);
                    else if (k == 2) CollisionDetection.CollidedCoinPowerUp?.Invoke(dummy);
                    else if (k == 3) CollisionDetection.CollidedJumpPowerUp?.Invoke(dummy);
                    else if (k == 4) CollisionDetection.CollidedMagnetPowerUp?.Invoke(dummy);
                    else if (k == 5 && w.Sensor != null) report.Invoke(w.Sensor, new object[] { 900000 + nextForced, 0.05f, w.Player.transform.position });
                    else if (k == 6) CollisionDetection.Collided?.Invoke();
                    Object.Destroy(dummy);
                }
                bot.Step();
                yield return null;
                frames++;
                if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                {
                    deaths++;
                    GameLogic.RestartRun();
                    yield return Frames(3);
                    bot.Reset();
                }
            }
            w.Audio.PlayRequested = null;

            // CSV: t,id,pitch,played,volume (calan kaynagin ses seviyesi: kaydirici x kanal x kalabalik)
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("t,id,pitch,played,volume\n");
            foreach (Req r in log)
                sb.Append(r.T.ToString("0.0000", inv)).Append(',').Append(r.Id).Append(',')
                  .Append(r.Pitch.ToString("0.000", inv)).Append(',').Append(r.Played ? 1 : 0).Append(',')
                  .Append(r.Volume.ToString("0.000", inv)).Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(CsvPath));
            File.WriteAllText(CsvPath, sb.ToString(), new UTF8Encoding(false));

            var summary = new StringBuilder();
            summary.Append("[SFX-RUN] " + frames + " kare, " + RunSeconds + " sn, olum " + deaths + ", istek " + log.Count
                           + ", calinan " + log.Count(r => r.Played) + "\n");
            foreach (var g in log.GroupBy(r => r.Id))
            {
                double[] played = g.Where(r => r.Played).Select(r => r.T).ToArray();
                double minGap = double.PositiveInfinity;
                for (int i = 1; i < played.Length; i++) minGap = System.Math.Min(minGap, played[i] - played[i - 1]);
                summary.Append("  " + g.Key + ": istek " + g.Count() + ", calinan " + played.Length
                               + ", en sik tekrar " + (played.Length > 1 ? (1.0 / minGap).ToString("0.0", inv) : "-") + " Hz\n");
            }
            Debug.Log(summary.ToString());

            Assert.Greater(log.Count(r => r.Id == SfxId.Coin), 20, "kosuda coin toplandi (olcum bir sey olcuyor)");
            Assert.AreEqual(forced.Length, nextForced, "zorlanan olaylarin hepsi uygulandi");
            Assert.GreaterOrEqual(log.Count(r => r.Id == SfxId.PowerUp && r.Played), 4, "4 guclendirici sesi");
            Assert.GreaterOrEqual(log.Count(r => r.Id == SfxId.NearMiss && r.Played), 3, "near-miss sesleri");
            Assert.GreaterOrEqual(log.Count(r => r.Id == SfxId.GameOver && r.Played), 1, "oyun sonu sesi");
            Assert.Greater(log.Count(r => r.Id == SfxId.Jump && r.Played && Mathf.Abs(r.Pitch - AudioDirector.LandPitch) < 1e-3f), 0, "inis sesi");
            foreach (var g in log.Where(r => r.Played).GroupBy(r => r.Id))
            {
                double[] t = g.Select(r => r.T).ToArray();
                double limit = g.Key == SfxId.Coin ? 1.0 / 5.0 : 1.0 / 6.0;
                for (int i = 1; i < t.Length; i++)
                    Assert.GreaterOrEqual(t[i] - t[i - 1], limit - 1e-6, g.Key + " " + t[i].ToString("0.000", inv) + " sn'de cok sik");
            }
        }

        // Guclendirici alimi gercek sahnede (GameWiring + PowerUpsManager + AudioDirector abone) TEK ses istegi uretir:
        // ture ozgu motif. KIRILIR: GameWiring'e eski "ikinci nota" (Play(PickupSfx, PickupPitch)) geri gelirse.
        [UnityTest]
        public IEnumerator PowerUpPickup_InRealScene_PlaysExactlyOneSound_PerKind()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            w.Audio.SetEnabled(true);
            w.Audio.Unlock();
            double fake = 1000.0;
            w.Audio.Clock = () => fake;
            var log = new List<string>();
            w.Audio.PlayRequested = (t, id, pitch, played) => log.Add(id + (played ? "" : "(atlandi)"));

            var kinds = new[] { Bendrunner.Core.Chunks.PowerUpKind.Invincible, Bendrunner.Core.Chunks.PowerUpKind.CoinsDoubled,
                                Bendrunner.Core.Chunks.PowerUpKind.HighJump, Bendrunner.Core.Chunks.PowerUpKind.Magnet };
            foreach (var kind in kinds)
            {
                fake += 2.0;
                log.Clear();
                var go = new GameObject("PickupProbe");
                switch (kind)
                {
                    case Bendrunner.Core.Chunks.PowerUpKind.Invincible: CollisionDetection.CollidedInvinciblePowerUp?.Invoke(go); break;
                    case Bendrunner.Core.Chunks.PowerUpKind.CoinsDoubled: CollisionDetection.CollidedCoinPowerUp?.Invoke(go); break;
                    case Bendrunner.Core.Chunks.PowerUpKind.HighJump: CollisionDetection.CollidedJumpPowerUp?.Invoke(go); break;
                    default: CollisionDetection.CollidedMagnetPowerUp?.Invoke(go); break;
                }
                Object.Destroy(go);
                CollectionAssert.AreEqual(new[] { "PowerUp" }, log, kind + ": tek ses istegi (ek Jump/Coin notasi yok)");
                AudioClip expected = w.Audio.SynthClips[(int)AudioDirector.PowerUpClip(kind)];
                Assert.IsTrue(w.Audio.GetComponents<AudioSource>().Any(s => s.isPlaying && s.clip == expected), kind + " motifi caliyor");
                yield return null;
            }
            w.Audio.PlayRequested = null;
        }
    }
}
