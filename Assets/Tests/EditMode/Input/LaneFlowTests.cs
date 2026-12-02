using System;
using Bendrunner.Core.Input;
using NUnit.Framework;

namespace Bendrunner.Tests.Input
{
    /// <summary>
    /// Serit yayi (LaneMotor) olcum testleri: sabit dt simulasyonu, PlayerTuning degerleriyle.
    /// Mutasyonlar: LaneDamping = 0 (asma testi kirilir), LaneQueueMax = 0 (cift kaydirma testi kirilir),
    /// Command'da ters yonde hizi sifirlamak (hiz surekliligi testi kirilir).
    /// </summary>
    public class LaneFlowTests
    {
        const float Lane = 4f;

        static LaneMotor Motor(int start = 1) => LaneMotor.FromTuning(Lane, start);

        struct StepMetrics { public float T50, Overshoot01, Settle, Peak; }

        // Tek komut sonrasi yanit; mesafe 1 serit. Settle: son kez +-%2 bant disinda olunan an.
        static StepMetrics MeasureSingle(float dt)
        {
            var m = Motor(1);
            float from = m.X, to = m.CenterX(2), dist = to - from;
            Assert.IsTrue(m.Command(+1));
            var r = new StepMetrics { T50 = -1f };
            float t = 0f, max = from;
            for (int i = 0; i < (int)(1.5f / dt); i++)
            {
                m.Step(dt);
                t += dt;
                if (r.T50 < 0f && m.X - from >= 0.5f * dist) r.T50 = t;
                max = Math.Max(max, m.X);
                r.Peak = Math.Max(r.Peak, m.Velocity);
                if (Math.Abs(m.X - to) > 0.02f * dist) r.Settle = t;
            }
            r.Overshoot01 = (max - to) / dist;
            return r;
        }

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 120f)]
        public void TekKaydirma_Yanit_Asma_Yerlesme(float dt)
        {
            StepMetrics r = MeasureSingle(dt);
            // Kare cozunurlugu: varis karesinin sonunda olculur; 30 fps'te en cok bir kare (0,033) pay.
            float framePad = dt > 1f / 50f ? dt : 0f;
            Assert.LessOrEqual(r.T50, 0.09f + framePad, "seridin yarisina varis (sn)");
            Assert.LessOrEqual(r.Overshoot01, 0.06f, "asma orani");
            Assert.LessOrEqual(r.Settle, 0.35f, "+-%2 yerlesme (sn)");
            UnityEngine.Debug.Log($"[flow] dt={dt:F4} t50={r.T50:F3} asma={r.Overshoot01 * 100f:F2}% yerlesme={r.Settle:F3} tepeHiz={r.Peak:F1}");
        }

        [Test]
        public void YayAyarlari_FeelKelimelerinden()
        {
            // snappy, tight, smooth, light -> m 0,45, f 2,96 Hz, zeta 0,82 (Feel.words)
            double w = Math.Sqrt(PlayerTuning.LaneStiffness / PlayerTuning.LaneMass);
            double zeta = PlayerTuning.LaneDamping / (2.0 * Math.Sqrt(PlayerTuning.LaneStiffness * PlayerTuning.LaneMass));
            Assert.AreEqual(2.96, w / (2 * Math.PI), 0.02, "frekans Hz");
            Assert.AreEqual(0.82, zeta, 0.01, "sonumleme orani");
        }

        // Cift kaydirma: iki serit duraksamadan, <= 0,5 sn, varisa kadar monoton; tepe hiz tek kaydirmanin
        // 1,6 katini asmaz (kuyruk: ikinci hedef %60'ta devreye girer; kuyruk yoksa 8 m'lik sert adim ~2 kat).
        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        public void CiftKaydirma_Akar_Monoton_Hizli(float dt)
        {
            float singlePeak = MeasureSingle(dt).Peak;
            var m = Motor(0);
            float from = m.X, to = m.CenterX(2), dist = to - from;
            Assert.IsTrue(m.Command(+1));
            Assert.IsTrue(m.Command(+1));
            Assert.AreEqual(2, m.FinalLane);
            Assert.AreEqual(1, m.CommittedLane, "ikinci komut kuyrukta bekler");
            Assert.AreEqual(1, m.PendingCount);

            float t = 0f, prev = m.X, peak = 0f, arrive = -1f, minMid = float.MaxValue;
            for (int i = 0; i < (int)(1f / dt); i++)
            {
                m.Step(dt);
                t += dt;
                if (arrive < 0f)
                {
                    Assert.GreaterOrEqual(m.X, prev - 1e-5f, "varisa kadar geri gitmez (t=" + t + ")");
                    if (Math.Abs(m.X - to) <= 0.02f * dist) arrive = t;
                }
                float p = (m.X - from) / dist;
                if (p > 0.15f && p < 0.85f) minMid = Math.Min(minMid, m.Velocity);
                peak = Math.Max(peak, m.Velocity);
                prev = m.X;
            }
            UnityEngine.Debug.Log($"[flow] cift dt={dt:F4} varis={arrive:F3} tepe={peak:F1} (tek {singlePeak:F1}) ortaMinHiz={minMid:F1}");
            Assert.Greater(arrive, 0f, "lane 2'ye vardi");
            Assert.LessOrEqual(arrive, 0.5f, "cift kaydirma <= 0,5 sn");
            Assert.LessOrEqual(peak, 1.6f * singlePeak, "tepe hiz: sert sicrama yok (kuyruk)");
            Assert.Greater(minMid, 0.3f * peak, "aradaki seritte duraksama yok");
            Assert.AreEqual(to, m.X, 0.02f);
        }

        // Yarida yon degistirme: komut aninda konum/hiz degismez; hiz sifira ani degil yayla iner.
        [Test]
        public void YaridaYonDegistirme_HizSurekli()
        {
            const float h = 1f / 240f;
            var m = Motor(1);
            float start = m.X;
            m.Command(+1);
            while ((m.X - start) / Lane < 0.3f) m.Step(h);
            float x0 = m.X, v0 = m.Velocity;
            Assert.Greater(v0, 5f, "saga hizla gidiyor");

            Assert.IsTrue(m.Command(-1));
            Assert.AreEqual(1, m.FinalLane, "geri doner");
            Assert.AreEqual(x0, m.X, 1e-6f, "komut konumu sicratmaz");
            Assert.AreEqual(v0, m.Velocity, 1e-6f, "komut hizi sicratmaz");

            // Her alt adimda |dv| <= (k*|hedefe uzaklik| + c*|v|)/m * h (yalniz yay kuvveti) ve hiz isaret
            // degisimi en az 15 ms surer (ani donus yok).
            float t = 0f, vPrev = v0, tFlip = -1f;
            for (int i = 0; i < 240; i++)
            {
                float bound = (m.Stiffness * Math.Abs(m.TargetX - m.X) + m.Damping * Math.Abs(m.Velocity)) / m.Mass * h * 1.05f + 1e-4f;
                m.Step(h);
                t += h;
                Assert.LessOrEqual(Math.Abs(m.Velocity - vPrev), bound, "alt adim hiz degisimi kuvvetle sinirli");
                if (tFlip < 0f && m.Velocity <= 0f) tFlip = t;
                vPrev = m.Velocity;
            }
            UnityEngine.Debug.Log($"[flow] donus: v0={v0:F1} isaret degisimi {tFlip * 1000f:F0} ms");
            Assert.GreaterOrEqual(tFlip, 0.015f, "hiz isareti ani degismez");
            Assert.AreEqual(m.CenterX(1), m.X, 0.02f, "eski seride oturur");
        }

        [Test]
        public void TersKomut_BekleyenKomutuIptalEder()
        {
            var m = Motor(0);
            m.Command(+1);
            m.Command(+1);
            Assert.AreEqual(2, m.FinalLane);
            Assert.IsTrue(m.Command(-1));
            Assert.AreEqual(1, m.FinalLane, "bekleyen iptal");
            Assert.AreEqual(0, m.PendingCount);
            Assert.AreEqual(1, m.CommittedLane, "su anki hareket surer");
        }

        [Test]
        public void Kuyruk_SinirDisiKomutuAlmaz_OlayYok()
        {
            var m = Motor(0);
            m.Command(+1);
            m.Command(+1);
            Assert.IsFalse(m.Command(+1), "uc serit: lane 3 yok");
            Assert.AreEqual(2, m.FinalLane);
            Assert.AreEqual(1, m.PendingCount);
        }

        [Test]
        public void YuzdeAltmistanSonra_AyniYon_AnindaHedef()
        {
            var m = Motor(0);
            m.Command(+1);
            while (m.SegmentProgress01 < PlayerTuning.LaneQueueAt) m.Step(1f / 240f);
            m.Command(+1);
            Assert.AreEqual(0, m.PendingCount, "kuyruk yok: hemen");
            Assert.AreEqual(2, m.CommittedLane);
        }

        // Kenar: disa komut serit degistirmez; govde duvara ~0,15 m yaslanip merkeze doner.
        [Test]
        public void Kenarda_DisaKomut_KucukDurtu_GeriOturur()
        {
            var m = Motor(2);
            float c = m.X;
            Assert.IsFalse(m.Command(+1));
            Assert.AreEqual(2, m.FinalLane);
            float max = 0f;
            for (int i = 0; i < 120; i++) { m.Step(1f / 120f); max = Math.Max(max, m.X - c); }
            Assert.AreEqual(PlayerTuning.LaneEdgeNudgePeak, max, 0.02f, "duvar durtusu tepesi");
            Assert.AreEqual(c, m.X, 0.01f, "merkeze oturur");
            Assert.IsFalse(m.IsMoving);
        }

        [Test]
        public void SyncTo_SapmadaOturur_HiziSifirlar()
        {
            var m = Motor(1);
            m.Command(+1);
            m.Step(1f / 60f);
            m.SyncTo(m.X - 0.5f);
            Assert.AreEqual(0f, m.Velocity, 1e-6f, "yan carpma: hiz kaybolur");
            float x = m.X;
            m.SyncTo(x + 0.005f);
            Assert.AreEqual(x, m.X, 1e-6f, "tolerans icinde dokunmaz");
        }

        [Test]
        public void Reset_MerkezeYerlestirir()
        {
            var m = Motor(0);
            m.Command(+1); m.Command(+1);
            m.Step(0.05f);
            m.Reset(1);
            Assert.AreEqual(m.CenterX(1), m.X, 1e-6f);
            Assert.AreEqual(0f, m.Velocity);
            Assert.AreEqual(0, m.PendingCount);
            Assert.IsFalse(m.IsMoving);
        }

        // Kare hizindan bagimsizlik: 30 ve 120 fps'te ayni zamanda konum ayni (alt adimlar).
        [Test]
        public void KareHizindanBagimsiz()
        {
            var a = Motor(0); var b = Motor(0);
            a.Command(+1); a.Command(+1); b.Command(+1); b.Command(+1);
            for (int i = 0; i < 6; i++) a.Step(1f / 30f);
            for (int i = 0; i < 24; i++) b.Step(1f / 120f);
            Assert.AreEqual(a.X, b.X, 0.05f);
        }
    }
}
