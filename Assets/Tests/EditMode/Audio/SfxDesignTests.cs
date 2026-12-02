using System;
using System.Collections.Generic;
using System.Linq;
using Bendrunner.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.Tests.Audio
{
    // Ses dili olcutleri ("didididi" ve sert/tiz ses yok). Esikler URETIM SABITLERINDEN BAGIMSIZ, burada yazili:
    //   duyulan tekrar <= 6 Hz, ilk vurus atagi >= 8 ms, coin agirlik merkezi <= 800 Hz, diger SFX <= 1800 Hz,
    //   tepe <= -3 dBFS (kirpma yok), siddet dengesi: tum SFX en gurultulu 100 ms RMS'i medyanin +-3 dB icinde.
    // Olcum araci (AudioMeasure) once bilinen sinyallerle sinanir; eski sesler (katalog klipleri, eski coin) bu olcutlerde
    // KALIR: olcut gercekten ayirt ediyor.
    public class SfxDesignTests
    {
        private const int Sr = 44100;
        private const double MaxRepeatHz = 6.0;
        private const double MinAttackMs = 8.0;
        private const double MaxCoinCentroidHz = 800.0;
        private const double MaxSfxCentroidHz = 1800.0;
        private const double MaxPeakDbfs = -3.0;
        private const double BalanceDb = 3.0;

        private static SynthClip[] AllClips() => (SynthClip[])Enum.GetValues(typeof(SynthClip));

        // ---- olcum aracinin dogrulugu ----

        private static float[] Sine(double f, double seconds, double amp = 0.5)
        {
            var x = new float[(int)(seconds * Sr)];
            for (int i = 0; i < x.Length; i++) x[i] = (float)(amp * Math.Sin(2 * Math.PI * f * i / Sr));
            return x;
        }

        // Bip dizisi: rate Hz'de, her biri onMs uzunlugunda kapili sinus (eski "di-di-di" turu).
        private static float[] BeepTrain(double rate, int count, double onMs, double f = 1500)
        {
            int period = (int)(Sr / rate), on = (int)(onMs * Sr / 1000);
            var x = new float[period * count + Sr / 5];
            for (int b = 0; b < count; b++)
                for (int i = 0; i < on; i++) x[b * period + i] = (float)(0.5 * Math.Sin(2 * Math.PI * f * i / Sr));
            return x;
        }

        [Test]
        public void Measure_Centroid_OfPureTones()
        {
            Assert.AreEqual(1000.0, AudioMeasure.SpectralCentroid(Sine(1000, 0.5), Sr), 30.0);
            Assert.AreEqual(400.0, AudioMeasure.SpectralCentroid(Sine(400, 0.5), Sr), 20.0);
        }

        [Test]
        public void Measure_Attack_GatedSineIsInstant_LinearRampIsSlow()
        {
            Assert.Less(AudioMeasure.AttackMs(Sine(800, 0.2), Sr), 2.0, "kapili sinus: tik");
            float[] ramp = Sine(800, 0.3);
            int r = Sr * 30 / 1000;
            for (int i = 0; i < r; i++) ramp[i] *= i / (float)r;     // 30 ms dogrusal yukselis
            Assert.AreEqual(24.0, AudioMeasure.AttackMs(ramp, Sr), 4.0, "%10 -> %90 = 0,8 x 30 ms");
        }

        [Test]
        public void Measure_Onsets_CountBeepsAndRate()
        {
            float[] x = BeepTrain(8.0, 10, 60);
            Assert.AreEqual(10, AudioMeasure.Onsets(x, Sr).Count, "10 bip");
            Assert.AreEqual(8.0, AudioMeasure.MaxRepeatRateHz(x, Sr), 0.3);
            Assert.AreEqual(4, AudioMeasure.Onsets(BeepTrain(4.0, 4, 120), Sr).Count);
        }

        [Test]
        public void Measure_Onsets_SlowSwellIsOneEvent()
        {
            float[] x = Sine(600, 0.8);
            for (int i = 0; i < x.Length; i++) x[i] *= (float)Math.Min(1.0, i / (0.3 * Sr));   // 300 ms kabarma
            Assert.AreEqual(1, AudioMeasure.Onsets(x, Sr).Count);
            Assert.AreEqual(0.0, AudioMeasure.MaxRepeatRateHz(x, Sr));
        }

        // ---- coin zinciri ----

        // Zinciri oyundaki gibi karar verip (CoinChain) karistirir: coin'ler countPerSec hizinda, kanal kazanci 0,7.
        private static float[] RenderChain(double coinsPerSecond, int coins, out int notes)
        {
            var chain = new CoinChain();
            float[][] clips = Enumerable.Range(0, CoinPitchRamp.Steps).Select(CoinSynth.RenderStep).ToArray();
            var events = new List<(int start, int step, float gain)>();
            for (int i = 0; i < coins; i++)
            {
                double t = i / coinsPerSecond;
                if (chain.TryNote(t, out int step, out float gain)) events.Add(((int)Math.Round(t * Sr), step, gain));
            }
            notes = events.Count;
            int total = events.Max(e => e.start + clips[e.step].Length);
            var mix = new float[total];
            foreach (var e in events)
                for (int k = 0; k < clips[e.step].Length; k++) mix[e.start + k] += clips[e.step][k] * e.gain * 0.7f;
            return mix;
        }

        // KIRILIR: coin hiz siniri 8/sn'ye (eski) donerse ya da kaldirilirsa.
        [TestCase(8.0)]
        [TestCase(20.0)]
        [TestCase(40.0)]
        public void CoinChain_20Coins_AudibleRepeatAtMost6Hz_AtAnyPickupRate(double coinsPerSecond)
        {
            float[] mix = RenderChain(coinsPerSecond, 20, out int notes);
            double rate = AudioMeasure.MaxRepeatRateHz(mix, Sr);
            int onsets = AudioMeasure.Onsets(mix, Sr).Count;
            TestContext.WriteLine($"{coinsPerSecond} coin/sn: nota {notes}, duyulan vurus {onsets}, en sik tekrar {rate:0.00} Hz");
            Assert.AreEqual(notes, onsets, "olcum: her nota bir vurus (dedektor dogru sayiyor)");
            Assert.LessOrEqual(rate, MaxRepeatHz, "duyulan tekrar");
            Assert.LessOrEqual(AudioMeasure.PeakDbfs(mix), MaxPeakDbfs, "kirpma yok");
        }

        // 8 ve 40 coin/sn ayni ust sinira takilir: 5 kat hizli toplama yalniz zamanlama yuvarlamasi kadar fazla nota uretir.
        [Test]
        public void CoinChain_FastAndSlowPickup_ShareTheSameCeiling()
        {
            float[] slowMix = RenderChain(8.0, 40, out int slow);     // 5 sn
            float[] fastMix = RenderChain(40.0, 200, out int fast);   // 5 sn
            TestContext.WriteLine($"5 sn: 8 coin/sn -> {slow} nota, 40 coin/sn -> {fast} nota");
            Assert.LessOrEqual(fast, slow + 3, "40 coin/sn, 8 coin/sn'den belirgin fazla nota calmaz");
            Assert.LessOrEqual(fast, 6 * 5, "5 sn'de en cok 6 Hz");
            Assert.LessOrEqual(AudioMeasure.MaxRepeatRateHz(slowMix, Sr), MaxRepeatHz);
            Assert.LessOrEqual(AudioMeasure.MaxRepeatRateHz(fastMix, Sr), MaxRepeatHz);
        }

        [Test]
        public void CoinNote_IsSoftAndWarm()
        {
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                float[] x = CoinSynth.RenderStep(s);
                Assert.GreaterOrEqual(AudioMeasure.AttackMs(x, Sr), MinAttackMs, "atak (nota " + s + ")");
                Assert.LessOrEqual(AudioMeasure.SpectralCentroid(x, Sr), MaxCoinCentroidHz, "agirlik merkezi (nota " + s + ")");
                Assert.Less(AudioMeasure.EnergyAboveDb(x, Sr, 2500.0), -30.0, "2,5 kHz ustu (nota " + s + ")");
            }
        }

        // Eski coin notasi (C5..A5, 1f+2f+4f, k 2083 c 258) ve eski 8/sn dongulu zincir: yeni olcutlerde kalir.
        [Test]
        public void OldCoin_FailsTheNewCriteria_MeasureDiscriminates()
        {
            float[] oldTop = OldCoinNote(880.0);
            Assert.Greater(AudioMeasure.SpectralCentroid(oldTop, Sr), MaxCoinCentroidHz, "eski A5 notasi tiz");
            var mix = new float[(int)(3.0 * Sr)];
            for (int i = 0; i < 20; i++)
            {
                float[] n = OldCoinNote(523.2511 * Math.Pow(2, new[] { 0, 2, 4, 7, 9 }[i % 5] / 12.0));
                int s0 = (int)Math.Round(i * 0.125 * Sr);
                for (int k = 0; k < n.Length && s0 + k < mix.Length; k++) mix[s0 + k] += n[k] * 0.7f;
            }
            Assert.Greater(AudioMeasure.MaxRepeatRateHz(mix, Sr), MaxRepeatHz, "eski zincir 8 Hz didididi");
        }

        private static float[] OldCoinNote(double f)
        {
            double disc = 258.0 * 258.0 - 4 * 2083.0, r = Math.Sqrt(disc), a = (258.0 - r) / 2, b = (258.0 + r) / 2;
            int n = (int)Math.Ceiling(Math.Log(100) / a * Sr);
            var x = new double[n];
            double[] mult = { 1, 2, 4 }, amp = { 1, 0.25, 0.08 }, dec = { 1, 2, 3 };
            for (int p = 0; p < 3; p++)
            {
                double ap = a * dec[p], tp = Math.Log(b / ap) / (b - ap), norm = Math.Exp(-ap * tp) - Math.Exp(-b * tp);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)Sr;
                    x[i] += amp[p] / norm * (Math.Exp(-ap * t) - Math.Exp(-b * t)) * Math.Sin(2 * Math.PI * f * mult[p] * t);
                }
            }
            double peak = x.Max(v => Math.Abs(v));
            return x.Select(v => (float)(v / peak * 0.126)).ToArray();
        }

        // ---- sentez SFX ----

        [TestCaseSource(nameof(AllClips))]
        public void SynthSfx_IsSoft_NotShrill_NoRapidRepeat_NoClipping(SynthClip clip)
        {
            float[] x = SfxSynth.Render(clip);
            double atk = AudioMeasure.AttackMs(x, Sr), cen = AudioMeasure.SpectralCentroid(x, Sr);
            double rep = AudioMeasure.MaxRepeatRateHz(x, Sr), peak = AudioMeasure.PeakDbfs(x);
            TestContext.WriteLine($"{clip}: atak {atak(atk)} ms, merkez {cen:0} Hz, tekrar {rep:0.0} Hz, tepe {peak:0.0} dBFS, sure {x.Length / (double)Sr:0.00} sn");
            Assert.GreaterOrEqual(atk, MinAttackMs, "atak (sert tik yok)");
            Assert.LessOrEqual(cen, MaxSfxCentroidHz, "agirlik merkezi (tiz/bip yok)");
            Assert.LessOrEqual(rep, MaxRepeatHz, "klip icinde duyulan tekrar");
            Assert.LessOrEqual(peak, MaxPeakDbfs, "kirpma payi");
            Assert.AreEqual(0f, x[0], 1e-6f, "ilk ornek sifir");
            Assert.Less(Math.Abs(x[x.Length - 1]), 0.003f, "son ornek sifira yakin");
        }

        private static string atak(double v) => v.ToString("0.0");

        [TestCase(SynthClip.FeverStart, 0.45, 0.9)]
        [TestCase(SynthClip.FeverLevelUp, 0.25, 0.55)]
        [TestCase(SynthClip.FeverEnd, 0.35, 0.7)]
        [TestCase(SynthClip.PowerUpShield, 0.3, 1.0)]
        [TestCase(SynthClip.PowerUpDouble, 0.3, 1.0)]
        [TestCase(SynthClip.PowerUpJump, 0.3, 1.0)]
        [TestCase(SynthClip.PowerUpMagnet, 0.3, 1.0)]
        [TestCase(SynthClip.PowerUp, 0.3, 1.0)]
        public void SynthSfx_LengthIsShort(SynthClip clip, double min, double max)
        {
            double seconds = SfxSynth.Render(clip).Length / (double)Sr;
            Assert.GreaterOrEqual(seconds, min, clip + " sure");
            Assert.LessOrEqual(seconds, max, clip + " sure");
        }

        // Tum SFX (coin dahil, oyundaki kanal kazanciyla) en gurultulu 100 ms RMS'te medyanin +-3 dB icinde.
        [Test]
        public void AllSfx_LoudnessBalanced_Within3Db()
        {
            var levels = new Dictionary<string, double>();
            foreach (SynthClip c in AllClips()) levels[c.ToString()] = AudioMeasure.LoudestWindowRmsDbfs(SfxSynth.Render(c), Sr / 10);
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
                levels["Coin" + s] = AudioMeasure.LoudestWindowRmsDbfs(CoinSynth.RenderStep(s), Sr / 10) + AudioMeasure.ToDb(AudioDirector.CoinChannelGain);
            double[] sorted = levels.Values.OrderBy(v => v).ToArray();
            double median = sorted[sorted.Length / 2];
            foreach (var kv in levels)
                Assert.AreEqual(median, kv.Value, BalanceDb, kv.Key + " siddet (medyan " + median.ToString("0.0") + " dBFS)");
        }

        // Guclendiriciler birbirinden ayirt edilir: baskin perdeleri en az 1 yari ton farkli.
        [Test]
        public void PowerUpKinds_AreDistinct()
        {
            SynthClip[] kinds = { SynthClip.PowerUpShield, SynthClip.PowerUpDouble, SynthClip.PowerUpJump, SynthClip.PowerUpMagnet };
            double[] dom = kinds.Select(k => AudioMeasure.DominantFrequency(SfxSynth.Render(k), Sr)).ToArray();
            for (int i = 0; i < kinds.Length; i++)
                for (int j = i + 1; j < kinds.Length; j++)
                    Assert.Greater(Math.Abs(Math.Log(dom[i] / dom[j], 2) * 12.0), 0.9, kinds[i] + " ~ " + kinds[j]);
        }

        // Perdeli calinan motifler en yuksek oyun perdesinde de 6 Hz'i gecmez (kilometre tasi seviye 4, Grumbo ezgisi).
        [Test]
        public void PitchedMotifs_StayBelow6Hz_AtTheirHighestGamePitch()
        {
            float maxMilestone = Bendrunner.Wiring.GameWiring.MilestonePitchBase + 4 * Bendrunner.Wiring.GameWiring.MilestonePitchStep;
            float[] x = SfxSynth.Render(SynthClip.PowerUp);
            int len = (int)(x.Length / maxMilestone);
            var p = new float[len];
            for (int i = 0; i < len; i++) p[i] = x[Math.Min(x.Length - 1, (int)(i * maxMilestone))];
            Assert.LessOrEqual(AudioMeasure.MaxRepeatRateHz(p, Sr), MaxRepeatHz, "kilometre tasi x" + maxMilestone);
            Assert.LessOrEqual(AudioMeasure.MaxRepeatRateHz(ChaserSynth.RenderJingle(), Sr), MaxRepeatHz, "Grumbo ezgisi");
        }

        // KIRILIR: Low (coin) yeni bir Medium/High sesin hemen ardindan da calarsa (farkli seslerle "di-dit").
        [Test]
        public void Mix_LowSkippedRightAfterALouderSound_AndCrowdRules()
        {
            Assert.AreEqual(0f, SfxMix.Decide(SfxPriority.Low, 1, false, 0.05), "ziplamadan 50 ms sonra coin yok");
            Assert.AreEqual(1f, SfxMix.Decide(SfxPriority.Low, 1, false, 0.2), "200 ms sonra coin var");
            Assert.AreEqual(1f, SfxMix.Decide(SfxPriority.Medium, 1, false, 0.0), "eylem sesi engellenmez");
            Assert.AreEqual(0f, SfxMix.Decide(SfxPriority.Low, 3, false), "kalabalikta Low yok");
            Assert.AreEqual(SfxMix.CrowdGain, SfxMix.Decide(SfxPriority.High, 3, true), "kalabalikta High kisik");
            Assert.AreEqual(SfxMix.CrowdGain, SfxMix.Decide(SfxPriority.Medium, 1, true), "olay sesi altinda eylem kisik");
            Assert.LessOrEqual(SfxMix.CrowdGain, 0.6f, "kisma en az ~4,4 dB");
            Assert.LessOrEqual(SfxMix.MaxProminent, 3, "ayni anda en cok 3 belirgin ses");
        }

        // Acilis maliyeti: tum klipler bir kez sentezlenir (calisirken GC yok); editorde 1 sn'nin cok altinda kalmali.
        [Test]
        public void AllClips_RenderQuickly_AtStartup()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (SynthClip c in AllClips()) SfxSynth.Render(c);
            for (int s = 0; s < CoinPitchRamp.Steps; s++) CoinSynth.RenderStep(s);
            sw.Stop();
            TestContext.WriteLine("tum sentez: " + sw.ElapsedMilliseconds + " ms");
            Assert.Less(sw.ElapsedMilliseconds, 1000, "acilis sentezi");
        }

        [Test]
        public void SynthSfx_IsDeterministic()
        {
            foreach (SynthClip c in AllClips())
                CollectionAssert.AreEqual(SfxSynth.Render(c), SfxSynth.Render(c), c.ToString());
        }

        // Eski katalog klipleri (powerup, whoosh, rekor) yeni olcutlerde kalir: "didididi" (bip dizisi) ve tizlik.
        // Her eski klip, olcumle bulunan HER kusurunda ayri ayri kalir (tekrar, tizlik, sert atak).
        [TestCase("Assets/Audio/Sfx/sfx_powerup.ogg", true, true, true)]
        [TestCase("Assets/Audio/Sfx/sfx_whoosh.wav", true, true, false)]
        [TestCase("Assets/Audio/Sfx/sfx_record.wav", true, true, true)]
        [TestCase("Assets/Audio/Sfx/sfx_gameover.wav", false, true, true)]
        [TestCase("Assets/Audio/Sfx/sfx_click.ogg", false, true, true)]
        public void OldCatalogClip_FailsTheNewCriteria(string path, bool rapid, bool shrill, bool hardAttack)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            Assert.IsNotNull(clip, path);
            var data = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(data, 0));
            int rate = clip.frequency;
            double rep = AudioMeasure.MaxRepeatRateHz(data, rate), cen = AudioMeasure.SpectralCentroid(data, rate);
            TestContext.WriteLine($"{path}: tekrar {rep:0.0} Hz, merkez {cen:0} Hz, atak {AudioMeasure.AttackMs(data, rate):0.0} ms");
            double atk = AudioMeasure.AttackMs(data, rate);
            if (rapid) Assert.Greater(rep, MaxRepeatHz, "eski klip hizli tekrarli");
            if (shrill) Assert.Greater(cen, MaxSfxCentroidHz, "eski klip tiz");
            if (hardAttack) Assert.Less(atk, MinAttackMs, "eski klip sert atakli");
            Assert.IsTrue(rapid || shrill || hardAttack, "en az bir kusur beklenir");
        }
    }
}
