using System;
using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Coin sesi sentezi (yeni dosya/indirme yok). Yumusak ahsap/marimba tinisi: sinus temel + cok hafif 2f ve 3f
    /// (SfxSynth.Wood); kare/testere dalga ve 4f yok (eski 4f, A5'te 3,5 kHz'de tizlik veriyordu).
    /// Zarf ASIRI SONUMLU YAYIN durtu yanitindan cikar:
    ///   m x'' + c x' + k x = durtu  =>  e(t) = (exp(-a t) - exp(-b t)) / tepe,   a,b = (m s^2 + c s + k = 0) kokleri.
    /// m = 1, k = 2016, c = 154,4: a = 14,4 (sonum), b = 140 (atak; eskisi 249,7 idi: daha yumusak).
    /// Turetilenler: tepe ani t* = ln(b/a)/(b-a) = 18 ms (10-90 % atak ~10 ms, tik yok); -40 dB'de kesim
    /// ln(100)/a = 0,32 sn = klip boyu (eskisi 0,55 sn: hizli seride notalar ust uste binip vuruyordu).
    /// Tepe seviyesi PeakDbfs'e normalize edilir. Klipler acilista bir kez uretilir (calisirken GC yok).
    /// </summary>
    public static class CoinSynth
    {
        public const int SampleRate = 44100;

        // Yay modeli (zarf)
        public const double Mass = 1.0;
        public const double Stiffness = 2016.0;
        public const double Damping = 154.4;

        /// <summary>Klip tepe seviyesi (dBFS): coin, kanal kazanciyla diger SFX'in (SfxSynth.TargetLoudDbfs) ~2,5 dB altinda.</summary>
        public const float PeakDbfs = -14.3f;

        /// <summary>Klip boyunu belirleyen sonum esigi (dB): zarf bu seviyeye inince kes.</summary>
        public const double CutoffDb = -40.0;


        /// <summary>Yay kokleri: a (yavas, sonum), b (hizli, atak). Asiri sonumlu: c^2 > 4 m k.</summary>
        public static void SpringRates(out double a, out double b)
        {
            double disc = Damping * Damping - 4.0 * Mass * Stiffness;
            if (disc <= 0.0) throw new InvalidOperationException("Yay asiri sonumlu degil.");
            double root = Math.Sqrt(disc);
            a = (Damping - root) / (2.0 * Mass);
            b = (Damping + root) / (2.0 * Mass);
        }

        /// <summary>Zarf tepe ani (sn): ln(b/a)/(b-a).</summary>
        public static double EnvelopePeakTime
        {
            get { SpringRates(out double a, out double b); return Math.Log(b / a) / (b - a); }
        }

        /// <summary>Klip boyu (sn): zarf CutoffDb'ye inene dek = ln(10^(-CutoffDb/20)) / a.</summary>
        public static double DurationSeconds
        {
            get { SpringRates(out double a, out _); return Math.Log(Math.Pow(10.0, -CutoffDb / 20.0)) / a; }
        }

        public static int LengthSamples => (int)Math.Ceiling(DurationSeconds * SampleRate);

        /// <summary>Bir nota dizininin (0..4) tek kanalli ornekleri, tepe PeakDbfs.</summary>
        public static float[] RenderStep(int step)
        {
            return Render(CoinPitchRamp.FrequencyForStep(step));
        }

        /// <summary>Verilen temel frekansta coin notasi ornekleri (mono, SampleRate).</summary>
        public static float[] Render(double frequency)
        {
            SpringRates(out double a, out double b);
            int n = LengthSamples;
            var samples = new double[n];

            foreach (SfxSynth.Partial part in SfxSynth.Wood)
            {
                double ap = a * part.DecayScale;
                double tPeak = Math.Log(b / ap) / (b - ap);
                double norm = Math.Exp(-ap * tPeak) - Math.Exp(-b * tPeak);   // zarf tepesi 1 olsun
                double w = 2.0 * Math.PI * frequency * part.Multiple;
                double amp = part.Amplitude / norm;
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    samples[i] += amp * (Math.Exp(-ap * t) - Math.Exp(-b * t)) * Math.Sin(w * t);
                }
            }

            double peak = 0.0;
            for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
            double gain = Math.Pow(10.0, PeakDbfs / 20.0) / peak;

            var result = new float[n];
            for (int i = 0; i < n; i++) result[i] = (float)(samples[i] * gain);
            return result;
        }

        /// <summary>5 notanin AudioClip'leri (acilista bir kez). Cagiran Destroy etmeli.</summary>
        public static AudioClip[] CreateClips()
        {
            var clips = new AudioClip[CoinPitchRamp.Steps];
            for (int s = 0; s < clips.Length; s++)
            {
                float[] data = RenderStep(s);
                var clip = AudioClip.Create("CoinChime" + s, data.Length, 1, SampleRate, false);
                clip.SetData(data, 0);
                clips[s] = clip;
            }
            return clips;
        }
    }
}
