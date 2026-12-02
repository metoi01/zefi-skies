using Bendrunner.Core.Input;
using Bendrunner.Core.Motion;
using NUnit.Framework;

namespace Bendrunner.Tests.Input
{
    /// <summary>Ziplama tamponu / coyote / dalis kurallari, niyet izleyici, kamera on-takibi (saf).</summary>
    public class FlowRulesTests
    {
        // ---- Ziplama kurallari (zamanlayici yok: yukseklik / dusus mesafesi) ----

        [Test]
        public void Yerde_HemenZiplar()
        {
            Assert.AreEqual(JumpDecision.JumpNow, ActionRules.Jump(true, false, 0f, 0f, 0f));
        }

        // Mutasyon: tampon dalini sil -> Reject doner, kirilir.
        [Test]
        public void Duserken_ZemineYakin_Tampon()
        {
            float h = PlayerTuning.JumpBufferHeight - 0.05f;
            Assert.AreEqual(JumpDecision.Buffer, ActionRules.Jump(false, true, -5f, h, 1.5f));
        }

        [Test]
        public void Duserken_ZemineUzak_YokSayilir()
        {
            float h = PlayerTuning.JumpBufferHeight + 0.05f;
            Assert.AreEqual(JumpDecision.Reject, ActionRules.Jump(false, true, -5f, h, 1.5f));
        }

        [Test]
        public void Yukselirken_ZemineYakinOlsaBile_Tampon_Yok()
        {
            Assert.AreEqual(JumpDecision.Reject, ActionRules.Jump(false, true, 3f, 0.2f, -0.2f));
        }

        // Coyote: ziplamadan ayrildi, dusus <= 0,25 m -> hemen; fazlasi -> tampon/ret.
        [Test]
        public void Coyote_KisaDusus_HemenZiplar()
        {
            Assert.AreEqual(JumpDecision.JumpNow,
                ActionRules.Jump(false, false, -2f, 2f, PlayerTuning.CoyoteDrop - 0.01f));
            Assert.AreEqual(JumpDecision.Reject,
                ActionRules.Jump(false, false, -2f, 2f, PlayerTuning.CoyoteDrop + 0.01f));
        }

        [Test]
        public void Coyote_ZiplamaIcindeyken_Gecmez()
        {
            // Ziplamanin kendi dususunde coyote yok (cift ziplama olmaz).
            Assert.AreEqual(JumpDecision.Reject, ActionRules.Jump(false, true, -1f, 1.2f, 0.1f));
        }

        [Test]
        public void TamponVeCoyote_Esikleri()
        {
            Assert.AreEqual(0.6f, PlayerTuning.JumpBufferHeight, 1e-6f);
            Assert.AreEqual(0.25f, PlayerTuning.CoyoteDrop, 1e-6f);
        }

        // ---- Dalis: hiz surekli ----

        [Test]
        public void Dalis_HizSurekli_KareBasinaSinirli_SonundaHedefte()
        {
            const float dt = 1f / 60f;
            float v = 4f; // yukselirken egilme
            int frames = 0;
            while (v > -PlayerTuning.SlideDiveSpeed && frames < 200)
            {
                float nv = ActionRules.DiveVelocity(v, PlayerTuning.SlideDiveAccel, PlayerTuning.SlideDiveSpeed, dt);
                Assert.LessOrEqual(v - nv, PlayerTuning.SlideDiveAccel * dt + 1e-4f, "kare basina hiz degisimi ivmeyle sinirli");
                Assert.Less(nv, v, "hep asagi");
                v = nv;
                frames++;
            }
            Assert.AreEqual(-PlayerTuning.SlideDiveSpeed, v, 1e-4f);
            Assert.Greater(frames, 3, "tek karede sicramaz");
            Assert.LessOrEqual(frames * dt, 0.25f, "yine de cabuk");
            // Zaten hizliysa dokunmaz.
            Assert.AreEqual(-30f, ActionRules.DiveVelocity(-30f, 120f, 18f, dt));
        }

        // ---- Niyet izleyici ----

        static PointerSample P(PointerPhase ph, float x, float y) => new PointerSample(ph, x, y, 0.0);
        const float W = 400f, H = 800f; // esik 28

        [Test]
        public void Niyet_OluBolgeAltindaYok_SonraEsigeDogruArtar()
        {
            var t = new LaneIntentTracker();
            t.Feed(P(PointerPhase.Began, 100f, 100f), W, H, false);
            Assert.IsFalse(t.Feed(P(PointerPhase.Moved, 100f + InputTuning.IntentDeadPixels - 1f, 100f), W, H, false));
            Assert.AreEqual(0, t.Dir);

            Assert.IsTrue(t.Feed(P(PointerPhase.Moved, 119f, 100f), W, H, false));
            Assert.AreEqual(1, t.Dir);
            Assert.AreEqual((19f - 10f) / (28f - 10f), t.Amount01, 1e-4f);

            t.Feed(P(PointerPhase.Moved, 85f, 101f), W, H, false);
            Assert.AreEqual(-1, t.Dir, "sola donunce yon doner");
        }

        [Test]
        public void Niyet_KomutGelinceVeParmakKalkincaSifir()
        {
            var t = new LaneIntentTracker();
            t.Feed(P(PointerPhase.Began, 0f, 0f), W, H, false);
            t.Feed(P(PointerPhase.Moved, 20f, 0f), W, H, false);
            Assert.Greater(t.Amount01, 0f);
            Assert.IsTrue(t.Feed(P(PointerPhase.Moved, 30f, 0f), W, H, true), "komut: sifirlama olayi");
            Assert.AreEqual(0, t.Dir);
            Assert.AreEqual(0f, t.Amount01);
            Assert.IsFalse(t.Feed(P(PointerPhase.Moved, 60f, 0f), W, H, false), "ayni hareket yeniden niyet vermez");

            t.Feed(P(PointerPhase.Began, 0f, 0f), W, H, false);
            t.Feed(P(PointerPhase.Moved, -20f, 0f), W, H, false);
            Assert.IsTrue(t.Feed(P(PointerPhase.Ended, -20f, 0f), W, H, false));
            Assert.AreEqual(0f, t.Amount01);
        }

        [Test]
        public void Niyet_DikeyBaskinsa_Yok()
        {
            var t = new LaneIntentTracker();
            t.Feed(P(PointerPhase.Began, 0f, 0f), W, H, false);
            t.Feed(P(PointerPhase.Moved, 15f, 25f), W, H, false);
            Assert.AreEqual(0, t.Dir);
        }

        [Test]
        public void LaneIntent_Olayi_Yayilir_VeClearAllTemizler()
        {
            PlayerEvents.ClearAll();
            int dir = 0; float amt = -1f; int calls = 0;
            PlayerEvents.LaneIntent += (d, a) => { dir = d; amt = a; calls++; };
            PlayerEvents.RaiseLaneIntent(-1, 0.4f);
            Assert.AreEqual(-1, dir);
            Assert.AreEqual(0.4f, amt, 1e-6f);
            PlayerEvents.ClearAll();
            PlayerEvents.RaiseLaneIntent(1, 1f);
            Assert.AreEqual(1, calls);
        }

        // ---- Kamera on-takibi ----

        [Test]
        public void Kamera_OnPayHedefi_KalanYolunYuzdeOtuzu()
        {
            // oyuncu 0, hedef 4, followX 0,75 -> 0,75 * 0,3 * 4 = 0,9; varinca 0.
            Assert.AreEqual(0.9f, CameraFollowMath.LeadTarget(0f, 4f, 0.75f), 1e-5f);
            Assert.AreEqual(0f, CameraFollowMath.LeadTarget(4f, 4f, 0.75f), 1e-6f, "varinca pay sifir");
            Assert.AreEqual(3.5f, CameraFollowMath.CameraX(0.5f, 4f, 0.75f, 0f), 1e-5f);
            Assert.AreEqual(0.3f, CameraFollowMath.LeadFraction, 1e-6f);
        }

        // Serit degisiminde kamera, ayni orandaki oyuncu izinden ONDE gider, sonra oturur (asma <= %6).
        // Mutasyon: LeadFraction = 0 -> on pay 0, kirilir.
        [Test]
        public void Kamera_SeritDegisiminde_OndenGider_SonraOturur()
        {
            const float dt = 1f / 60f, follow = 0.75f;
            var lane = LaneMotor.FromTuning(4f, 1);
            Spring lead = CameraFollowMath.CreateLeadSpring();
            float start = follow * lane.X;
            lane.Command(+1);
            float maxLead = 0f, maxCam = float.MinValue, cam = start;
            float final = follow * lane.CenterX(2);
            for (int i = 0; i < 90; i++)
            {
                lane.Step(dt);
                lead.Step(CameraFollowMath.LeadTarget(lane.X, lane.FinalX, follow), dt);
                cam = CameraFollowMath.CameraX(0f, lane.X, follow, lead.Value);
                maxLead = System.Math.Max(maxLead, cam - follow * lane.X);
                maxCam = System.Math.Max(maxCam, cam);
            }
            float travel = final - start;
            UnityEngine.Debug.Log($"[flow] kamera on: en buyuk {maxLead:F3} m; asma {(maxCam - final) / travel * 100f:F2}%");
            Assert.Greater(maxLead, 0.25f, "kamera oyuncudan onde gitti");
            Assert.LessOrEqual(maxCam - final, 0.06f * travel, "oturur (asma <= %6)");
            Assert.AreEqual(final, cam, 0.02f);
        }
    }
}
