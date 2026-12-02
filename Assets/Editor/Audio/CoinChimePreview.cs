using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Bendrunner.Audio;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Sentezlenen coin notalarini dinlenebilir tek bir WAV'a yazar (16-bit PCM, 44,1 kHz, mono) ve olcumleri raporlar.
    /// Cagri: Unity -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.CoinChimePreview.Run -quit
    /// Cikti: Logs/previews/coin_chime_preview.wav + coin_chime_measurements.txt (ayni klasor).
    /// Sira: [A] yeni 5 nota ardisik, [B] yeni 12 nota hizli seri (hiz siniri aralikli), [C] eski ses 5 coin (perde tirmanisli),
    /// [D] eski ses 12 coin hizli. Seviyeler oyundaki gibi: yeni nota x SFX 1,0 x coin kanali 0,7; eski klip x 1,0.
    /// </summary>
    public static class CoinChimePreview
    {
        public const string OutputDir = "Logs/previews";
        public const string WavPath = "Logs/previews/coin_chime_preview.wav";
        public const string MatchedWavPath = "Logs/previews/coin_chime_preview_matched.wav";
        public const string ReportPath = "Logs/previews/coin_chime_measurements.txt";
        public const string OldCoinAsset = "Assets/Audio/Sfx/sfx_coin.wav";

        // Muzik klibinin oyundaki RMS'i: AudioDirector.MusicClipRmsDbfs (tek kaynak).
        public const double MusicSourceRmsDbfs = AudioDirector.MusicClipRmsDbfs;

        public const double SlowSpacing = 0.40;
        public const double GapSeconds = 1.0;
        public const double TailSeconds = 0.5;
        public const int SlowCount = 5;
        public const int RapidCount = 12;

        /// <summary>Bir zaman cizelgesi ogesi: baslangic (sn), klip ornekleri, kazanc.</summary>
        public struct Event
        {
            public double Start;
            public float[] Samples;
            public float Gain;
        }

        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(OutputDir);
                var report = new StringBuilder();
                float[] wav = BuildPreview(report);
                WriteWav16(WavPath, wav, CoinSynth.SampleRate);

                // Ikinci dosya: yeni notalar eski klibin siddetine esitlenmis (yalniz tin/ritim karsilastirmasi icin)
                var matchedReport = new StringBuilder();
                float[] matched = BuildPreview(matchedReport, true);
                WriteWav16(MatchedWavPath, matched, CoinSynth.SampleRate);
                report.AppendLine();
                report.AppendLine("== Esitlenmis onizleme: " + MatchedWavPath + " ==");
                foreach (string line in matchedReport.ToString().Split('\n'))
                    if (line.StartsWith("ESLESTIRILMIS") || line.StartsWith("Onizleme kazanci") || line.StartsWith("Onizleme dosyasi tepe"))
                        report.AppendLine(line.TrimEnd('\r'));

                // Geri oku: baslik dogru mu, ornek sayisi tutuyor mu
                float[] back = ReadWav16(WavPath, out int rate, out int channels);
                report.AppendLine();
                report.AppendLine("WAV dogrulama: " + WavPath);
                report.AppendLine("  ornek hizi " + rate + " Hz, kanal " + channels + ", ornek " + back.Length
                                  + ", sure " + F(back.Length / (double)rate) + " sn, dosya " + new FileInfo(WavPath).Length + " bayt");
                report.AppendLine("  tepe " + F(AudioMeasure.PeakDbfs(back)) + " dBFS");

                File.WriteAllText(ReportPath, report.ToString(), new UTF8Encoding(false));
                Debug.Log("[CoinChimePreview]\n" + report);
            }
            catch (Exception e)
            {
                Debug.LogError("[CoinChimePreview] hata: " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Onizleme dalga bicimini kurar; olcumleri report'a yazar.</summary>
        public static float[] BuildPreview(StringBuilder report, bool matched = false)
        {
            int sr = CoinSynth.SampleRate;
            float coinGain = AudioDirector.CoinChannelGain;     // SFX kaydirici 1,0 varsayimi

            // --- Tek tek nota olcumleri
            report.AppendLine("== Sentez notalari (" + CoinSynth.SampleRate + " Hz mono, " + CoinSynth.LengthSamples + " ornek = "
                              + F(CoinSynth.DurationSeconds) + " sn) ==");
            CoinSynth.SpringRates(out double a, out double b);
            report.AppendLine("Zarf: m " + CoinSynth.Mass + ", k " + CoinSynth.Stiffness + ", c " + CoinSynth.Damping
                              + " -> a " + F(a) + " /sn, b " + F(b) + " /sn, tepe ani " + F(CoinSynth.EnvelopePeakTime * 1000.0) + " ms, kesim "
                              + F(CoinSynth.CutoffDb) + " dB");
            var notes = new float[CoinPitchRamp.Steps][];
            int ms5 = sr * 5 / 1000, ms20 = sr * 20 / 1000;
            for (int s = 0; s < notes.Length; s++)
            {
                float[] n = CoinSynth.RenderStep(s);
                notes[s] = n;
                double target = CoinPitchRamp.FrequencyForStep(s);
                double dom = AudioMeasure.DominantFrequency(n, sr);
                double peak = AudioMeasure.PeakDbfs(n);
                double first5 = AudioMeasure.ToDb(AudioMeasure.MaxAbs(n, 0, ms5));
                double jump = 0.0;
                for (int i = 1; i < ms5; i++) jump = Math.Max(jump, Math.Abs(n[i] - n[i - 1]));
                double last20 = AudioMeasure.ToDb(AudioMeasure.MaxAbs(n, n.Length - ms20, ms20));
                double hi = AudioMeasure.EnergyAboveDb(n, sr, 4000.0);
                report.AppendLine("Nota " + s + " (" + F(target) + " Hz): tepe " + F(peak) + " dBFS | ilk ornek " + F(n[0])
                                  + " | ilk 5 ms en buyuk " + F(first5) + " dBFS, en buyuk ornek sicramasi " + F(AudioMeasure.ToDb(jump)) + " dBFS"
                                  + " | son 20 ms en buyuk " + F(last20) + " dBFS (tepeye gore " + F(last20 - peak) + " dB)"
                                  + " | baskin frekans " + F(dom) + " Hz (hata %" + F(100.0 * Math.Abs(dom - target) / target) + ")"
                                  + " | 4 kHz ustu enerji " + F(hi) + " dB");
            }

            // --- Seviye / karisim (oyundaki gercek katsayilar)
            double chimeWindow = double.NegativeInfinity;
            foreach (float[] n in notes) chimeWindow = Math.Max(chimeWindow, AudioMeasure.LoudestWindowRmsDbfs(n, sr / 10));
            double chimeAtCoinVolume = chimeWindow + AudioMeasure.ToDb(coinGain);
            double musicAtDefault = MusicSourceRmsDbfs + AudioMeasure.ToDb(AudioDirector.MusicBaseGain * SaveDataDefaultMusic());
            double musicAtMax = MusicSourceRmsDbfs + AudioMeasure.ToDb(AudioDirector.MusicBaseGain);
            report.AppendLine();
            report.AppendLine("== Seviyeler ==");
            report.AppendLine("Coin notasi (SFX 1,0 x kanal " + F(coinGain) + "): tepe " + F(CoinSynth.PeakDbfs + AudioMeasure.ToDb(coinGain))
                              + " dBFS, en gurultulu 100 ms RMS " + F(chimeAtCoinVolume) + " dBFS");
            report.AppendLine("Muzik RMS (kaynak " + F(MusicSourceRmsDbfs) + " dBFS) x taban " + F(AudioDirector.MusicBaseGain)
                              + " x kaydirici " + F(SaveDataDefaultMusic()) + " = " + F(musicAtDefault) + " dBFS; kaydirici 1,0'da " + F(musicAtMax) + " dBFS");
            report.AppendLine("Muzik - coin farki (varsayilan): " + F(musicAtDefault - chimeAtCoinVolume) + " dB (hedef ~ -8)");

            // --- Zaman cizelgesi
            var events = new List<Event>();
            double t = 0.0;
            report.AppendLine();
            report.AppendLine("== Onizleme zaman cizelgesi ==");

            double aStart = t;
            for (int i = 0; i < SlowCount; i++)
                events.Add(new Event { Start = t + i * SlowSpacing, Samples = notes[i % CoinPitchRamp.Steps], Gain = coinGain });
            t += (SlowCount - 1) * SlowSpacing + CoinSynth.DurationSeconds + GapSeconds;
            report.AppendLine("[A] " + F(aStart) + " sn: YENI, 5 nota ardisik (C5 D5 E5 G5 A5), aralik " + F(SlowSpacing) + " sn");

            double bStart = t;
            for (int i = 0; i < RapidCount; i++)
                events.Add(new Event { Start = t + i * CoinRateLimiter.MinInterval, Samples = notes[i % CoinPitchRamp.Steps], Gain = coinGain });
            t += (RapidCount - 1) * CoinRateLimiter.MinInterval + CoinSynth.DurationSeconds + GapSeconds;
            report.AppendLine("[B] " + F(bStart) + " sn: YENI, 12 nota hizli seri (8 nota/sn siniri, A5'ten sonra C5'e doner), aralik "
                              + F(CoinRateLimiter.MinInterval) + " sn, en cok " + AudioDirector.MaxCoinVoices + " esanli ses");

            double oldDuration = 0.0;
            float[] oldMono = LoadOldCoinMono(sr, out oldDuration);
            double cStart = t, dStart = t;
            var oldEvents = new List<Event>();
            if (oldMono != null)
            {
                for (int i = 0; i < SlowCount; i++)
                    oldEvents.Add(new Event { Start = t + i * SlowSpacing, Samples = Pitched(oldMono, Mathf.Pow(2f, i / 12f)), Gain = 1f });
                t += (SlowCount - 1) * SlowSpacing + oldDuration + GapSeconds;
                report.AppendLine("[C] " + F(cStart) + " sn: ESKI ses (sfx_coin.wav), 5 coin, her biri +1 yari ton, aralik " + F(SlowSpacing) + " sn");

                dStart = t;
                for (int i = 0; i < RapidCount; i++)
                    oldEvents.Add(new Event { Start = t + i * CoinRateLimiter.MinInterval, Samples = Pitched(oldMono, Mathf.Pow(2f, Mathf.Min(i, 4) / 12f)), Gain = 1f });
                t += (RapidCount - 1) * CoinRateLimiter.MinInterval + oldDuration + GapSeconds;
                report.AppendLine("[D] " + F(dStart) + " sn: ESKI ses, 12 coin hizli (4. yari tonda sabit), aralik " + F(CoinRateLimiter.MinInterval) + " sn");
            }
            else
            {
                report.AppendLine("[C][D] eski ses okunamadi (" + OldCoinAsset + "): karsilastirma bolumu yok (dogrulanamadi).");
            }

            if (matched && oldMono != null)
            {
                double oldLoud = AudioMeasure.LoudestWindowRmsDbfs(oldMono, sr / 10);
                double boostDb = oldLoud - chimeAtCoinVolume;
                float g = (float)Math.Pow(10.0, boostDb / 20.0);
                for (int i = 0; i < events.Count; i++) { Event e = events[i]; e.Gain *= g; events[i] = e; }
                report.AppendLine("ESLESTIRILMIS onizleme: yeni notalar +" + F(boostDb) + " dB (eski klibin en gurultulu 100 ms RMS'i " + F(oldLoud) + " dBFS'e esit)");
            }

            int total = (int)Math.Ceiling((t + TailSeconds) * sr);
            var mix = new float[total];
            Mix(mix, events, sr, AudioDirector.MaxCoinVoices);
            Mix(mix, oldEvents, sr, int.MaxValue);

            report.AppendLine();
            if (oldMono != null)
                report.AppendLine("Eski klip (mono, " + sr + " Hz): tepe " + F(AudioMeasure.PeakDbfs(oldMono)) + " dBFS, RMS " + F(AudioMeasure.RmsDbfs(oldMono, 0, oldMono.Length)) + " dBFS");
            SegmentPeak(report, "[A]", mix, aStart, bStart, sr);
            SegmentPeak(report, "[B]", mix, bStart, cStart, sr);
            if (oldMono != null)
            {
                SegmentPeak(report, "[C]", mix, cStart, dStart, sr);
                SegmentPeak(report, "[D]", mix, dStart, t, sr);
            }
            // Eski klip Unity'de tepe normalize (forceToMono + normalize) 0 dBFS: hizli serilerde ust uste binince 0 dBFS'i asar
            // (oyunda da boyle). Dosya kirpilmasin diye TUM bolumler ayni kazancla kisilir: bolumler arasi seviye iliskisi korunur.
            double rawPeak = AudioMeasure.MaxAbs(mix, 0, mix.Length);
            const double headroom = 0.891;     // -1 dBFS
            double previewGain = rawPeak > headroom ? headroom / rawPeak : 1.0;
            for (int i = 0; i < mix.Length; i++) mix[i] = (float)(mix[i] * previewGain);
            report.AppendLine("Onizleme kazanci (kirpilmasin): " + F(AudioMeasure.ToDb(previewGain)) + " dB, tum bolumlere ayni; oyundaki gercek seviye bu kadar daha yuksek.");
            report.AppendLine("Onizleme dosyasi tepe " + F(AudioMeasure.PeakDbfs(mix)) + " dBFS (kirpma yok: " + (AudioMeasure.MaxAbs(mix, 0, mix.Length) <= 1.0 ? "evet" : "HAYIR") + ")");
            report.AppendLine("Not: bolum tepeleri (yukarida) kazanc oncesi, oyun seviyesindedir.");
            return mix;
        }

        private static void SegmentPeak(StringBuilder report, string name, float[] mix, double from, double to, int sr)
        {
            int start = (int)(from * sr);
            int count = Math.Min(mix.Length, (int)(to * sr)) - start;
            report.AppendLine(name + " bolum tepe " + F(AudioMeasure.ToDb(AudioMeasure.MaxAbs(mix, start, count))) + " dBFS");
        }

        private static double SaveDataDefaultMusic()
        {
            return Bendrunner.Core.Score.SaveData.DefaultMusicVolume;
        }

        // Olaylari mix'e ekler (olaylar baslangica gore sirali). maxVoices asilirsa en eski ses, yeni baslayanin anindaki
        // ornekte kesilir (oyundaki Stop()).
        private static void Mix(float[] mix, List<Event> events, int sr, int maxVoices)
        {
            int n = events.Count;
            var starts = new int[n];
            var ends = new int[n];
            for (int i = 0; i < n; i++)
            {
                starts[i] = (int)Math.Round(events[i].Start * sr);
                ends[i] = starts[i] + events[i].Samples.Length;
            }
            if (maxVoices < int.MaxValue)
            {
                var active = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    active.RemoveAll(j => ends[j] <= starts[i]);
                    while (active.Count >= maxVoices)
                    {
                        ends[active[0]] = starts[i];
                        active.RemoveAt(0);
                    }
                    active.Add(i);
                }
            }
            for (int i = 0; i < n; i++)
            {
                float[] s = events[i].Samples;
                float g = events[i].Gain;
                for (int k = starts[i]; k < ends[i] && k < mix.Length; k++) mix[k] += s[k - starts[i]] * g;
            }
        }

        // Eski klip: stereo 48 kHz -> mono 44,1 kHz (dogrusal ara deger).
        private static float[] LoadOldCoinMono(int outRate, out double durationSeconds)
        {
            durationSeconds = 0.0;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(OldCoinAsset);
            if (clip == null) return null;
            int ch = clip.channels;
            var data = new float[clip.samples * ch];
            if (!clip.GetData(data, 0)) return null;
            var mono = new float[clip.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float sum = 0f;
                for (int c = 0; c < ch; c++) sum += data[i * ch + c];
                mono[i] = sum / ch;
            }
            int outLen = (int)Math.Floor(mono.Length * (double)outRate / clip.frequency);
            var res = new float[outLen];
            for (int i = 0; i < outLen; i++)
            {
                double pos = i * (double)clip.frequency / outRate;
                int i0 = (int)pos;
                int i1 = Math.Min(i0 + 1, mono.Length - 1);
                float f = (float)(pos - i0);
                res[i] = mono[i0] * (1f - f) + mono[i1] * f;
            }
            durationSeconds = outLen / (double)outRate;
            return res;
        }

        // AudioSource.pitch benzetimi: ornekleri ratio kadar hizli oku.
        private static float[] Pitched(float[] src, float ratio)
        {
            int len = (int)Math.Floor(src.Length / (double)ratio);
            var res = new float[len];
            for (int i = 0; i < len; i++)
            {
                double pos = i * (double)ratio;
                int i0 = (int)pos;
                int i1 = Math.Min(i0 + 1, src.Length - 1);
                float f = (float)(pos - i0);
                res[i] = src[i0] * (1f - f) + src[i1] * f;
            }
            return res;
        }

        // ---- WAV ----

        /// <summary>16-bit PCM mono WAV yazar (RIFF/WAVE, fmt 16 bayt, data). Ornekler [-1,1]'e kirpilir.</summary>
        public static void WriteWav16(string path, float[] samples, int sampleRate)
        {
            const short channels = 1;
            const short bits = 16;
            int dataBytes = samples.Length * 2;
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(fs))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataBytes);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);                                    // fmt blok boyu
                w.Write((short)1);                              // PCM
                w.Write(channels);
                w.Write(sampleRate);
                w.Write(sampleRate * channels * bits / 8);      // bayt/sn
                w.Write((short)(channels * bits / 8));          // blok hizasi
                w.Write(bits);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataBytes);
                foreach (float f in samples)
                {
                    float c = Mathf.Clamp(f, -1f, 1f);
                    w.Write((short)Math.Round(c * 32767.0));
                }
            }
        }

        /// <summary>WriteWav16'nin ciktisini (16-bit PCM) okur; baslik beklenenden farkliysa istisna.</summary>
        public static float[] ReadWav16(string path, out int sampleRate, out int channels)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var r = new BinaryReader(fs))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") throw new InvalidDataException("RIFF yok");
                int riffSize = r.ReadInt32();
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE") throw new InvalidDataException("WAVE yok");
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "fmt ") throw new InvalidDataException("fmt yok");
                if (r.ReadInt32() != 16) throw new InvalidDataException("fmt boyu 16 degil");
                if (r.ReadInt16() != 1) throw new InvalidDataException("PCM degil");
                channels = r.ReadInt16();
                sampleRate = r.ReadInt32();
                int byteRate = r.ReadInt32();
                short align = r.ReadInt16();
                short bits = r.ReadInt16();
                if (bits != 16) throw new InvalidDataException("16-bit degil");
                if (byteRate != sampleRate * channels * 2 || align != channels * 2) throw new InvalidDataException("bayt hizi tutarsiz");
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "data") throw new InvalidDataException("data yok");
                int dataBytes = r.ReadInt32();
                if (riffSize != 36 + dataBytes) throw new InvalidDataException("RIFF boyu tutarsiz");
                if (fs.Length != 44 + dataBytes) throw new InvalidDataException("dosya boyu tutarsiz");
                var s = new float[dataBytes / 2];
                for (int i = 0; i < s.Length; i++) s[i] = r.ReadInt16() / 32767f;
                return s;
            }
        }

        private static string F(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
