using System;

namespace Bendrunner.Audio
{
    /// <summary>Dalga bicimi olcumleri (test ve onizleme araci): tepe, RMS, baskin frekans (FFT), bant enerjisi.</summary>
    public static class AudioMeasure
    {
        private const double Floor = 1e-12;

        public static double ToDb(double amplitude)
        {
            return 20.0 * Math.Log10(Math.Max(amplitude, Floor));
        }

        public static double MaxAbs(float[] s, int start, int count)
        {
            double m = 0.0;
            for (int i = start; i < start + count && i < s.Length; i++) m = Math.Max(m, Math.Abs(s[i]));
            return m;
        }

        public static double PeakDbfs(float[] s)
        {
            return ToDb(MaxAbs(s, 0, s.Length));
        }

        public static double RmsDbfs(float[] s, int start, int count)
        {
            double sum = 0.0;
            int end = Math.Min(s.Length, start + count);
            for (int i = start; i < end; i++) sum += (double)s[i] * s[i];
            int n = Math.Max(1, end - start);
            return ToDb(Math.Sqrt(sum / n));
        }

        /// <summary>En gurultulu pencerenin RMS'i (dBFS); kisa sesin algilanan siddeti icin.</summary>
        public static double LoudestWindowRmsDbfs(float[] s, int windowSamples)
        {
            double best = double.NegativeInfinity;
            int hop = Math.Max(1, windowSamples / 4);
            for (int start = 0; start + windowSamples <= s.Length; start += hop)
                best = Math.Max(best, RmsDbfs(s, start, windowSamples));
            return best;
        }

        /// <summary>Baskin frekans (Hz): Hann pencereli FFT, parabolik ara degerleme.</summary>
        public static double DominantFrequency(float[] s, int sampleRate, int fftSize = 65536)
        {
            double[] power = PowerSpectrum(s, fftSize);
            int best = 1;
            for (int k = 2; k < power.Length - 1; k++) if (power[k] > power[best]) best = k;

            double l = Math.Log(Math.Max(power[best - 1], Floor));
            double c = Math.Log(Math.Max(power[best], Floor));
            double r = Math.Log(Math.Max(power[best + 1], Floor));
            double denom = l - 2.0 * c + r;
            double delta = Math.Abs(denom) < 1e-12 ? 0.0 : 0.5 * (l - r) / denom;
            return (best + delta) * sampleRate / fftSize;
        }

        /// <summary>cutoffHz ustundeki enerjinin toplam enerjiye orani (dB).</summary>
        public static double EnergyAboveDb(float[] s, int sampleRate, double cutoffHz, int fftSize = 65536)
        {
            double[] power = PowerSpectrum(s, fftSize);
            double total = 0.0, above = 0.0;
            for (int k = 1; k < power.Length; k++)
            {
                total += power[k];
                if (k * (double)sampleRate / fftSize >= cutoffHz) above += power[k];
            }
            return 10.0 * Math.Log10(Math.Max(above / Math.Max(total, Floor), Floor));
        }

        /// <summary>Spektral agirlik merkezi (Hz): genlik spektrumu agirlikli ortalama frekans (Hann, tum sinyal).</summary>
        public static double SpectralCentroid(float[] s, int sampleRate)
        {
            int fft = 1;
            while (fft < s.Length && fft < 262144) fft <<= 1;
            double[] power = PowerSpectrum(s, Math.Max(2, fft));
            double num = 0.0, den = 0.0;
            for (int k = 1; k < power.Length; k++)
            {
                double mag = Math.Sqrt(power[k]);
                num += mag * k * (double)sampleRate / fft;
                den += mag;
            }
            return den > 0.0 ? num / den : 0.0;
        }

        /// <summary>Kayan RMS zarfi (pencere ornek sayisi, merkezli).</summary>
        public static double[] Envelope(float[] s, int window)
        {
            var env = new double[s.Length];
            double sum = 0.0;
            int half = window / 2;
            for (int i = -half; i < s.Length; i++)
            {
                int add = i + half, sub = i - half - 1;
                if (add < s.Length) sum += (double)s[add] * s[add];
                if (sub >= 0) sum -= (double)s[sub] * s[sub];
                if (i >= 0) env[i] = Math.Sqrt(Math.Max(0.0, sum) / window);
            }
            return env;
        }

        /// <summary>
        /// Ilk olayin atak suresi (ms): 2 ms RMS zarfi tum tepenin %10'unu gectigi andan, sonraki 100 ms'deki yerel tepenin
        /// %90'ina varis. Sert "tik" ~0-3 ms; yumusak atak &gt;= 8 ms.
        /// </summary>
        public static double AttackMs(float[] s, int sampleRate)
        {
            double[] e = Envelope(s, Math.Max(1, sampleRate / 500));
            double max = 0.0;
            foreach (double v in e) max = Math.Max(max, v);
            if (max <= 0.0) return 0.0;
            int i10 = 0;
            while (i10 < e.Length && e[i10] < 0.1 * max) i10++;
            int end = Math.Min(e.Length, i10 + sampleRate / 10);
            double local = 0.0;
            for (int i = i10; i < end; i++) local = Math.Max(local, e[i]);
            int i90 = i10;
            while (i90 < end && e[i90] < 0.9 * local) i90++;
            return (i90 - i10) * 1000.0 / sampleRate;
        }

        /// <summary>
        /// Duyulan vurus (onset) anlari (sn). 10 ms RMS kareleri (2,5 ms adim): kare, onceki 40 ms'nin en dusugunden en az
        /// 4 dB yuksekse vurus; yeni vurus icin zarf son vurustan beri gorulen tepenin 1,5 dB altina inmis olmali (kabaran
        /// tek ses iki kez sayilmasin) ve aradan en az 60 ms gecmeli (60 ms'den yakin iki vurus kulakta tek olay).
        /// En gurultulu karenin 30 dB altindaki kareler yok sayilir. Sinyal basina 50 ms sessizlik eklenir.
        /// </summary>
        public static System.Collections.Generic.List<double> Onsets(float[] s, int sampleRate)
        {
            int win = sampleRate / 100, hop = sampleRate / 400, pad = sampleRate / 20;
            int total = s.Length + pad;
            int n = Math.Max(0, (total - win) / hop);
            var e = new double[n];
            double best = double.NegativeInfinity;
            for (int f = 0; f < n; f++)
            {
                double sum = 0.0;
                for (int k = 0; k < win; k++)
                {
                    int idx = f * hop + k - pad;
                    if (idx >= 0 && idx < s.Length) sum += (double)s[idx] * s[idx];
                }
                e[f] = ToDb(Math.Sqrt(sum / win));
                best = Math.Max(best, e[f]);
            }
            var result = new System.Collections.Generic.List<double>();
            int look = (int)Math.Round(0.040 * sampleRate / hop);
            double gate = best - 30.0, last = double.NegativeInfinity, peakSince = double.NegativeInfinity;
            bool armed = true;
            for (int f = look; f < n; f++)
            {
                double t = (f * hop - pad) / (double)sampleRate;
                if (e[f] < gate) continue;
                if (!armed)
                {
                    peakSince = Math.Max(peakSince, e[f]);
                    if (e[f] <= peakSince - 1.5) armed = true;
                }
                double min = double.PositiveInfinity;
                for (int k = f - look; k < f; k++) min = Math.Min(min, e[k]);
                if (armed && e[f] - min >= 4.0 && t - last >= 0.060)
                {
                    result.Add(t);
                    last = t;
                    armed = false;
                    peakSince = e[f];
                }
            }
            return result;
        }

        /// <summary>En sik duyulan tekrar (Hz) = 1 / en kisa vurus araligi; tek vurusta 0.</summary>
        public static double MaxRepeatRateHz(float[] s, int sampleRate)
        {
            var o = Onsets(s, sampleRate);
            double minGap = double.PositiveInfinity;
            for (int i = 1; i < o.Count; i++) minGap = Math.Min(minGap, o[i] - o[i - 1]);
            return o.Count < 2 ? 0.0 : 1.0 / minGap;
        }

        // Tek tarafli guc spektrumu (N/2 + 1 kutu). fftSize ikinin kuvveti; sinyal sifirla doldurulur/kesilir.
        private static double[] PowerSpectrum(float[] s, int fftSize)
        {
            if (fftSize < 2 || (fftSize & (fftSize - 1)) != 0) throw new ArgumentException("fftSize ikinin kuvveti olmali.");
            var re = new double[fftSize];
            var im = new double[fftSize];
            int n = Math.Min(s.Length, fftSize);
            for (int i = 0; i < n; i++)
            {
                double hann = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / Math.Max(1, n - 1));
                re[i] = s[i] * hann;
            }
            Fft(re, im);
            var power = new double[fftSize / 2 + 1];
            for (int k = 0; k < power.Length; k++) power[k] = re[k] * re[k] + im[k] * im[k];
            return power;
        }

        // Yerinde radix-2 FFT.
        private static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1.0, ci = 0.0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int u = i + k, v = i + k + len / 2;
                        double xr = re[v] * cr - im[v] * ci;
                        double xi = re[v] * ci + im[v] * cr;
                        re[v] = re[u] - xr; im[v] = im[u] - xi;
                        re[u] += xr; im[u] += xi;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }
    }
}
