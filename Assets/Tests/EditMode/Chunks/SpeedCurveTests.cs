using System;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Oyun hiz egrisi (PlayerTuning.NewSpeedCurve) ve ziplama hizinin tek kaynagi.
    /// Hiz ease-out: kesir = 1 - (1 - t / Ramp)^SpeedEaseOutPower; zorluk (Difficulty01, tier karisimi) smoothstep kalir.
    /// </summary>
    public class SpeedCurveTests
    {
        // Hiz tablosu (m/sn): 12 -> 26, 180 sn, us 1,4. Ilk dakikada 12 -> ~18 (eski smoothstep 12 -> 14,4).
        // Kirilma (MUTASYON): oyuncu egrisi smoothstep'e donerse t = 30/60/90/120/150'de sapar.
        [TestCase(0f, 12f)]
        [TestCase(30f, 15.15f)]
        [TestCase(60f, 18.06f)]
        [TestCase(90f, 20.70f)]
        [TestCase(120f, 22.99f)]
        [TestCase(150f, 24.86f)]
        [TestCase(180f, 26f)]
        [TestCase(600f, 26f)]
        public void GameCurve_SpeedTable(float t, float expected)
        {
            DifficultyCurve curve = PlayerTuning.NewSpeedCurve();
            Assert.AreEqual(expected, curve.Speed(t), 0.01f, "t=" + t);
        }

        [Test]
        public void GameCurve_Constants_AndMonotonic()
        {
            Assert.AreEqual(12f, PlayerTuning.MinSpeed);
            Assert.AreEqual(26f, PlayerTuning.MaxSpeedCap);
            Assert.AreEqual(180f, PlayerTuning.RampSeconds);
            Assert.AreEqual(1.4f, PlayerTuning.SpeedEaseOutPower);
            Assert.LessOrEqual(PlayerTuning.MaxSpeedCap, PassabilityTuning.MaxRunSpeed, "parcalar oyunun tavan hizinda dogrulanir");

            DifficultyCurve curve = PlayerTuning.NewSpeedCurve();
            float prev = curve.Speed(0f);
            for (float t = 0.5f; t <= PlayerTuning.RampSeconds + 5f; t += 0.5f)
            {
                float v = curve.Speed(t);
                Assert.GreaterOrEqual(v, prev, "t=" + t);
                Assert.LessOrEqual(v, PlayerTuning.MaxSpeedCap, "t=" + t);
                prev = v;
            }
        }

        // Zorluk egrisi hiz seklinden bagimsiz: ayni rampada Difficulty01 smoothstep (eski deger) kalir.
        [Test]
        public void SpeedShape_DoesNotChangeDifficulty01()
        {
            DifficultyCurve eased = PlayerTuning.NewSpeedCurve();
            DifficultyCurve smooth = new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
            foreach (float t in new[] { -1f, 0f, 30f, 60f, 90f, 135f, 180f, 400f })
            {
                Assert.AreEqual(smooth.Difficulty01(t), eased.Difficulty01(t), 1e-6f, "t=" + t);
                Assert.AreEqual(smooth.Difficulty01(t), (smooth.Speed(t) - smooth.MinSpeed) / (smooth.MaxSpeed - smooth.MinSpeed), 1e-5f,
                    "varsayilan sekil: hiz = smoothstep (eski davranis)");
            }
            Assert.AreEqual(0.5f, smooth.Difficulty01(0.5f * PlayerTuning.RampSeconds), 1e-6f);
            Assert.Throws<ArgumentOutOfRangeException>(() => new DifficultyCurve(12f, 26f, 180f, -1f));
        }

        // Ziplama hizi tek kaynak: oyuncu (PlayerTuning.BaseJumpForce), kurallar (PassabilityTuning.JumpV0) ve bagimsiz
        // benzetim (PlayerSim) ayni degeri kullanir. Alt sinir: v_lo'da GapMaxMeters'lik bosluk ziplanmali
        // (G + 1 + 0,3 v_lo <= v_lo x 2 v0 / g -> v0 >= 5,245).
        [Test]
        public void JumpV0_SingleSource_AndAboveGapFloor()
        {
            Assert.AreEqual(PassabilityTuning.JumpV0, PlayerTuning.BaseJumpForce, "oyuncu = kural");
            Assert.AreEqual(PassabilityTuning.JumpV0, PlayerSim.JumpV0, "benzetim = kural");
            float floor = PassabilityTuning.Gravity * (PassabilityTuning.GapMaxMeters + PassabilityTuning.GapTakeoffMeters
                + PassabilityTuning.GapReactSeconds * PassabilityTuning.VLo) / (2f * PassabilityTuning.VLo);
            Assert.AreEqual(5.245f, floor, 1e-3f);
            Assert.GreaterOrEqual(PassabilityTuning.JumpV0, floor, "v_lo'da en uzun Gap ziplanamaz");
        }

        // Tavan hiz 27 (v_hi 35,1): slalom satir araligi (v_hi (Switch + React) + Block) / 2 ile B5_SlalomSprint
        // 57 m'lik set-piece'e cikis kenar penceresiyle sigar: PhraseWindowStart + kalip uzunlugu + EdgeWindow + pay
        // <= 57 (27'de 5 + 46,12 + 5 = 56,12; 28'de 57,68 sigmaz).
        [Test]
        public void MaxRunSpeed_SlalomSprint_FitsLongSetPiece()
        {
            Phrase slalom = null;
            foreach (Phrase p in PatternLibrary.All) if (p.Id == "B5_SlalomSprint") slalom = p;
            Assert.IsNotNull(slalom);
            float rowStep = (PassabilityTuning.VHi * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds)
                             + ChunkLibrary.BlockDepth) / 2f;
            Assert.AreEqual(rowStep, PatternLibrary.SlalomRowStep, 1e-4f);
            float end = PassabilityTuning.PhraseWindowStart + slalom.Length + PassabilityTuning.EdgeWindowMeters
                        + PassabilityTuning.ObstacleMarginMeters;
            Assert.LessOrEqual(end, PassabilityTuning.SetPieceLengthLong, "slalom 57 m'ye sigmaz (v_hi " + PassabilityTuning.VHi + ")");
        }
    }
}
