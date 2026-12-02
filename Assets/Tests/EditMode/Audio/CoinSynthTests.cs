using System;
using System.IO;
using Bendrunner.Audio;
using Bendrunner.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Audio
{
    // Coin sentezi: ornek sayisi, tepe seviyesi, tiklamasiz atak/son, baskin frekans, tin (4 kHz ustu enerji yok), WAV yazimi.
    public class CoinSynthTests
    {
        private const int Sr = CoinSynth.SampleRate;

        [Test]
        public void SpringEnvelope_IsOverdamped_WithSpecRates()
        {
            CoinSynth.SpringRates(out double a, out double b);
            Assert.AreEqual(14.4, a, 0.05, "yavas kok (sonum)");
            Assert.AreEqual(140.0, b, 0.5, "hizli kok (atak; eski 249,7 daha sertti)");
            Assert.Greater(CoinSynth.Damping * CoinSynth.Damping, 4.0 * CoinSynth.Mass * CoinSynth.Stiffness, "asiri sonumlu");
            // kokler denklemi saglar: m s^2 + c s + k = 0 (s = -a, -b)
            Assert.AreEqual(0.0, CoinSynth.Mass * a * a - CoinSynth.Damping * a + CoinSynth.Stiffness, 1e-6);
            Assert.AreEqual(0.0, CoinSynth.Mass * b * b - CoinSynth.Damping * b + CoinSynth.Stiffness, 1e-6);
        }

        [Test]
        public void EnvelopePeak_And_Duration_AreDerivedFromTheModel()
        {
            Assert.AreEqual(0.0181, CoinSynth.EnvelopePeakTime, 0.0005, "tepe ani ~18 ms");
            Assert.AreEqual(0.320, CoinSynth.DurationSeconds, 0.005, "-40 dB'de kesim ~0,32 sn");
            Assert.AreEqual((int)Math.Ceiling(CoinSynth.DurationSeconds * Sr), CoinSynth.LengthSamples);
        }

        [Test]
        public void Render_SampleCount_MatchesDuration_ForEveryNote()
        {
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
                Assert.AreEqual(CoinSynth.LengthSamples, CoinSynth.RenderStep(s).Length, "nota " + s);
            Assert.AreEqual(14103, CoinSynth.LengthSamples, 40, "~0,320 sn x 44100");
        }

        [Test]
        public void Render_PeakLevel_IsMinus18Dbfs_NeverClips()
        {
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                float[] x = CoinSynth.RenderStep(s);
                Assert.AreEqual(CoinSynth.PeakDbfs, AudioMeasure.PeakDbfs(x), 0.05, "nota " + s);
                Assert.LessOrEqual(AudioMeasure.MaxAbs(x, 0, x.Length), 0.2, "nota " + s + " cok yuksek");
            }
        }

        // Tiklama yok: ilk ornek 0, zarf ilk 4 ms'de tirmanir (ilk 2 ms tepenin yarisindan az), ornekten ornege sicrama
        // saf sinusun dogal egiminden buyuk degil (kesik/tik olsaydi tek orneklik sicrama genlik kadar olurdu).
        [Test]
        public void Attack_StartsAtZero_AndClimbsSmoothly()
        {
            int ms2 = Sr * 2 / 1000, ms4 = Sr * 4 / 1000, ms5 = Sr * 5 / 1000;
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                float[] x = CoinSynth.RenderStep(s);
                double peak = AudioMeasure.MaxAbs(x, 0, x.Length);
                Assert.AreEqual(0f, x[0], 1e-9f, "ilk ornek sifir (nota " + s + ")");

                double first2 = AudioMeasure.MaxAbs(x, 0, ms2);
                double second2 = AudioMeasure.MaxAbs(x, ms2, ms4 - ms2);
                Assert.Less(first2, 0.5 * peak, "ilk 2 ms tepenin yarisindan az (nota " + s + ")");
                Assert.Greater(second2, first2, "2-4 ms araligi 0-2 ms'den yuksek: tirmaniyor (nota " + s + ")");

                double natural = 2.0 * 2.0 * Math.PI * CoinPitchRamp.FrequencyForStep(s) / Sr;   // sinus egimi, harmonik payi x2
                double maxStep = 0.0;
                for (int i = 1; i < ms5; i++) maxStep = Math.Max(maxStep, Math.Abs(x[i] - x[i - 1]));
                Assert.Less(maxStep, natural * peak, "ornekten ornege sicrama (nota " + s + ")");
            }
        }

        [Test]
        public void Tail_ApproachesZero_NoClickAtTheEnd()
        {
            int ms20 = Sr * 20 / 1000;
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                float[] x = CoinSynth.RenderStep(s);
                double peak = AudioMeasure.MaxAbs(x, 0, x.Length);
                double last = AudioMeasure.MaxAbs(x, x.Length - ms20, ms20);
                Assert.Less(AudioMeasure.ToDb(last) - AudioMeasure.ToDb(peak), -34.0, "son 20 ms tepenin en az 34 dB altinda (nota " + s + ")");
                Assert.Less(last, 0.0045, "mutlak olarak da sifira yakin (nota " + s + "; tepe -14,3 dBFS x -40 dB kesim)");
                Assert.Less(Math.Abs(x[x.Length - 1]), 0.003f, "son ornek (nota " + s + "; tepe -14,3 dBFS)");
            }
        }

        [Test]
        public void DominantFrequency_MatchesTheNote_Within1Percent()
        {
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                double target = CoinPitchRamp.FrequencyForStep(s);
                double dom = AudioMeasure.DominantFrequency(CoinSynth.RenderStep(s), Sr);
                Assert.AreEqual(target, dom, target * 0.01, "nota " + s);
            }
        }

        // Tin yumusak: 4 kHz ustunde enerji yok (tasarim belgesi: < -30 dB; kare/testere dalga yok).
        [Test]
        public void Spectrum_HasNoEnergyAbove4kHz()
        {
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
                Assert.Less(AudioMeasure.EnergyAboveDb(CoinSynth.RenderStep(s), Sr, 4000.0), -30.0, "nota " + s);
        }

        // Tin dogrulamasi: 2f harmonigi var ve temelden zayif (marimba/can); testere olsa 2f yaklasik yari genlikte olurdu.
        [Test]
        public void Timbre_FundamentalDominates_SecondHarmonicPresentButSofter()
        {
            float[] x = CoinSynth.RenderStep(0);
            double f0 = CoinPitchRamp.FrequencyForStep(0);
            double a1 = ToneLevel(x, f0), a2 = ToneLevel(x, 2 * f0), a3 = ToneLevel(x, 3 * f0);
            Assert.Greater(a1, a2, "temel 2f'den guclu");
            Assert.Greater(a2, 0.05 * a1, "2f var");
            Assert.Less(a2, 0.4 * a1, "2f yumusak");
            Assert.Less(a3, 0.05 * a1, "3f cok zayif: kare dalga degil");
        }

        // Tek frekans genligi (Goertzel benzeri dogrudan DFT).
        private static double ToneLevel(float[] x, double freq)
        {
            double re = 0.0, im = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double ph = 2.0 * Math.PI * freq * i / Sr;
                re += x[i] * Math.Cos(ph);
                im -= x[i] * Math.Sin(ph);
            }
            return Math.Sqrt(re * re + im * im);
        }

        [Test]
        public void Notes_AreDistinct_AscendingPitchesAcrossTheScale()
        {
            double prev = 0.0;
            for (int s = 0; s < CoinPitchRamp.Steps; s++)
            {
                double dom = AudioMeasure.DominantFrequency(CoinSynth.RenderStep(s), Sr);
                Assert.Greater(dom, prev + 20.0, "nota " + s);
                prev = dom;
            }
        }

        [Test]
        public void CreateClips_MakesFiveMonoClips_AtSynthRate_WithRenderedSamples()
        {
            AudioClip[] clips = CoinSynth.CreateClips();
            try
            {
                Assert.AreEqual(CoinPitchRamp.Steps, clips.Length);
                for (int s = 0; s < clips.Length; s++)
                {
                    Assert.AreEqual(1, clips[s].channels);
                    Assert.AreEqual(Sr, clips[s].frequency);
                    Assert.AreEqual(CoinSynth.LengthSamples, clips[s].samples);
                }
                var back = new float[clips[3].samples];
                Assert.IsTrue(clips[3].GetData(back, 0));
                float[] expected = CoinSynth.RenderStep(3);
                for (int i = 0; i < back.Length; i += 997) Assert.AreEqual(expected[i], back[i], 1e-6f, "ornek " + i);
            }
            finally
            {
                foreach (var c in clips) UnityEngine.Object.DestroyImmediate(c);
            }
        }

        // ---- AudioMeasure kendi dogrulugu (olcum araci yanlissa yukaridaki testler bir sey kanitlamaz) ----

        [Test]
        public void AudioMeasure_KnownSine_PeakRmsAndFrequency()
        {
            var x = new float[Sr];
            for (int i = 0; i < x.Length; i++) x[i] = (float)(0.5 * Math.Sin(2.0 * Math.PI * 1000.0 * i / Sr));
            Assert.AreEqual(-6.02, AudioMeasure.PeakDbfs(x), 0.05);
            Assert.AreEqual(-9.03, AudioMeasure.RmsDbfs(x, 0, x.Length), 0.05);
            Assert.AreEqual(1000.0, AudioMeasure.DominantFrequency(x, Sr), 2.0);
            Assert.Less(AudioMeasure.EnergyAboveDb(x, Sr, 4000.0), -50.0);
        }

        [Test]
        public void AudioMeasure_EnergyAbove_DetectsHighTone()
        {
            var x = new float[Sr];
            for (int i = 0; i < x.Length; i++)
                x[i] = (float)(0.3 * Math.Sin(2.0 * Math.PI * 500.0 * i / Sr) + 0.3 * Math.Sin(2.0 * Math.PI * 8000.0 * i / Sr));
            Assert.AreEqual(-3.0, AudioMeasure.EnergyAboveDb(x, Sr, 4000.0), 0.3, "iki esit ton: yarisi ust bantta");
        }

        // ---- WAV yazimi ----

        [Test]
        public void WriteWav16_HeaderAndSamples_RoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "bendrunner_wav_test_" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                float[] src = CoinSynth.RenderStep(2);
                CoinChimePreview.WriteWav16(path, src, Sr);

                byte[] raw = File.ReadAllBytes(path);
                Assert.AreEqual(44 + src.Length * 2, raw.Length, "44 bayt baslik + 16-bit veri");
                Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(raw, 0, 4));
                Assert.AreEqual("WAVE", System.Text.Encoding.ASCII.GetString(raw, 8, 4));
                Assert.AreEqual(1, BitConverter.ToInt16(raw, 20), "PCM");
                Assert.AreEqual(1, BitConverter.ToInt16(raw, 22), "mono");
                Assert.AreEqual(Sr, BitConverter.ToInt32(raw, 24), "44,1 kHz");
                Assert.AreEqual(Sr * 2, BitConverter.ToInt32(raw, 28), "bayt/sn");
                Assert.AreEqual(2, BitConverter.ToInt16(raw, 32), "blok hizasi");
                Assert.AreEqual(16, BitConverter.ToInt16(raw, 34), "16-bit");
                Assert.AreEqual(src.Length * 2, BitConverter.ToInt32(raw, 40), "veri boyu");
                Assert.AreEqual(36 + src.Length * 2, BitConverter.ToInt32(raw, 4), "RIFF boyu");

                float[] back = CoinChimePreview.ReadWav16(path, out int rate, out int ch);
                Assert.AreEqual(Sr, rate);
                Assert.AreEqual(1, ch);
                Assert.AreEqual(src.Length, back.Length);
                for (int i = 0; i < back.Length; i += 501) Assert.AreEqual(src[i], back[i], 1.0f / 32767f, "ornek " + i);
                Assert.AreEqual(CoinPitchRamp.FrequencyForStep(2), AudioMeasure.DominantFrequency(back, rate), 6.0);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void WriteWav16_ClipsOutOfRangeSamples()
        {
            string path = Path.Combine(Path.GetTempPath(), "bendrunner_wav_clip_" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                CoinChimePreview.WriteWav16(path, new[] { 2f, -2f, 0f }, Sr);
                float[] back = CoinChimePreview.ReadWav16(path, out _, out _);
                Assert.AreEqual(1f, back[0], 1e-4f);
                Assert.AreEqual(-1f, back[1], 1e-4f);
                Assert.AreEqual(0f, back[2], 1e-6f);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
