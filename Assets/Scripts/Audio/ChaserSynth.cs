using System;
using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Grumbo sesleri, sentez; dosya/indirme yok. Klipler acilista bir kez (calisirken GC yok).
    ///  - Ugultu: 110 Hz sinus x 0,5 Hz yavas genlik dalgasi, dongulu. Klip boyu = genlik dalgasinin bir periyodu (2 sn):
    ///    110 x 2 = 220 tam tur, dongu dikissiz. Genlik a(t) = Floor + (1 - Floor) x (1 - cos(2 pi 0,5 t)) / 2; hic susmaz.
    ///    Tepe HumPeakDbfs (alcak, yorucu degil). Ses seviyesi Grumbo yakinligiyla (ChaserDirector).
    ///  - Toparlanma ezgisi: iki notali inen G4 (392 Hz) -&gt; C4 (261,63 Hz), coin sentezinin tinisi (CoinSynth.Render:
    ///    yay zarfi). Ikinci nota, birincinin zarfi -24 dB'ye inince baslar (yay modelinden: ln(10^(24/20)) / a = 0,19 sn:
    ///    iki nota arasi tekrar 6 Hz'in altinda);
    ///    elle secilmis aralik yok. Tepe -18 dBFS'e normalize.
    /// </summary>
    public static class ChaserSynth
    {
        public const int SampleRate = CoinSynth.SampleRate;

        public const double HumFrequency = 110.0;
        public const double HumWobbleFrequency = 0.5;
        /// <summary>Genlik dalgasinin dibi (0..1): ugultu hic tam susmaz.</summary>
        public const double HumFloor = 0.35;
        public const float HumPeakDbfs = -20f;

        public const double NoteG4 = 392.0;
        public const double NoteC4 = 261.6256;
        /// <summary>Ikinci notanin girdigi zarf seviyesi (dB, birinci notanin tepesine gore).</summary>
        public const double NoteOverlapDb = -24.0;
        public const float JinglePeakDbfs = -18f;

        /// <summary>Ugultu klibi boyu (sn) = 1 / HumWobbleFrequency.</summary>
        public static double HumSeconds => 1.0 / HumWobbleFrequency;

        public static int HumSamples => (int)Math.Round(HumSeconds * SampleRate);

        /// <summary>Ikinci notanin baslangici (sn): coin zarfinin yavas kokuyle NoteOverlapDb'ye inis ani.</summary>
        public static double SecondNoteOffset
        {
            get
            {
                CoinSynth.SpringRates(out double a, out _);
                return Math.Log(Math.Pow(10.0, -NoteOverlapDb / 20.0)) / a;
            }
        }

        public static float[] RenderHum()
        {
            int n = HumSamples;
            var data = new float[n];
            double peak = Math.Pow(10.0, HumPeakDbfs / 20.0);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)SampleRate;
                double wobble = HumFloor + (1.0 - HumFloor) * 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * HumWobbleFrequency * t));
                data[i] = (float)(peak * wobble * Math.Sin(2.0 * Math.PI * HumFrequency * t));
            }
            return data;
        }

        public static float[] RenderJingle()
        {
            float[] g4 = CoinSynth.Render(NoteG4);
            float[] c4 = CoinSynth.Render(NoteC4);
            int offset = (int)Math.Round(SecondNoteOffset * SampleRate);
            int n = Math.Max(g4.Length, offset + c4.Length);
            var mix = new double[n];
            for (int i = 0; i < g4.Length; i++) mix[i] += g4[i];
            for (int i = 0; i < c4.Length; i++) mix[offset + i] += c4[i];
            double peak = 0.0;
            for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(mix[i]));
            double gain = peak > 0.0 ? Math.Pow(10.0, JinglePeakDbfs / 20.0) / peak : 0.0;
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = (float)(mix[i] * gain);
            return data;
        }

        /// <summary>Dongulu ugultu klibi. Cagiran Destroy etmeli.</summary>
        public static AudioClip CreateHumClip()
        {
            float[] data = RenderHum();
            var clip = AudioClip.Create("GrumboHum", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Toparlanma ezgisi klibi (G4-C4). Cagiran Destroy etmeli.</summary>
        public static AudioClip CreateJingleClip()
        {
            float[] data = RenderJingle();
            var clip = AudioClip.Create("GrumboShookOff", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
