using System;
using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>Kodla sentezlenen SFX klipleri (katalog dosyalarinin yerine; tek ses dili).</summary>
    public enum SynthClip
    {
        Jump,           // ziplama (inis ve suzulme ayni klibi perdeli calar)
        Whoosh,         // egilme, near-miss, kombo notasi, kalkan yutma (perdeli)
        GameOver,
        NewRecord,
        Click,
        PowerUp,        // genel guclendirici + hiz kilometre tasi (perdeli)
        PowerUpShield,
        PowerUpDouble,
        PowerUpJump,
        PowerUpMagnet,
        FeverStart,
        FeverLevelUp,
        FeverEnd
    }

    /// <summary>
    /// Ortak ses dili: yumusak marimba/can/ahsap tinisi, majör pentatonik, dusuk-orta frekans, yumusak atak, kare/testere yok.
    /// Her nota bir ASIRI SONUMLU YAYIN durtu yanitiyla zarflanir (CoinSynth ile ayni model):
    ///   e(t) = (exp(-a t) - exp(-b t)) / tepe;  a = sonum hizi (kuyruk), b = atak hizi.  m = 1, k = a b, c = a + b.
    /// Perde kaymasi (glide) kritik sonumlu yayin adim yanitindan: f(t) = f1 + (f0 - f1) (1 + w t) exp(-w t).
    /// Ritim kurali (kulak yorulmasin): motifte notalar arasi en az Beat (0,18 sn; duyulan tekrar &lt; 6 Hz); daha sik
    /// giren notalar yalniz Strum (akor tarama, tek olay gibi duyulur) araliginda.
    /// Seviye: her klip en gurultulu 100 ms RMS'i TargetLoudDbfs olacak sekilde olceklenir, tepe &lt;= PeakCeilingDbfs.
    /// Klipler acilista bir kez uretilir (calisirken GC yok); deterministik (gurultu sabit tohumlu).
    /// </summary>
    public static class SfxSynth
    {
        public const int SampleRate = CoinSynth.SampleRate;

        /// <summary>Motifte iki nota arasi en kisa aralik (sn): 5,6 Hz (duyulan tekrar 6 Hz'in altinda, olcum payiyla).</summary>
        public const double Beat = 0.18;
        /// <summary>Akor tarama araligi (sn): kulak tek olay olarak birlestirir.</summary>
        public const double Strum = 0.022;

        /// <summary>Olay seslerinin hedef siddeti: en gurultulu 100 ms RMS (dBFS, SFX kaydirici 1,0).</summary>
        public const double TargetLoudDbfs = -21.0;
        /// <summary>Tepe tavani (dBFS): kirpma payi.</summary>
        public const double PeakCeilingDbfs = -6.0;

        // Nota frekanslari (esit tamperaman, A4 = 440 Hz)
        public const double C4 = 261.6256, D4 = 293.6648, E4 = 329.6276, G4 = 391.9954, A4 = 440.0;
        public const double C5 = 523.2511, D5 = 587.3295, E5 = 659.2551, G5 = 783.9909, A5 = 880.0;
        public const double C6 = 1046.502, E6 = 1318.510;

        /// <summary>Harmonik: frekans carpani, genlik, sonum carpani (ust harmonikler daha hizli soner).</summary>
        public struct Partial
        {
            public double Multiple, Amplitude, DecayScale;
            public Partial(double multiple, double amplitude, double decayScale)
            {
                Multiple = multiple; Amplitude = amplitude; DecayScale = decayScale;
            }
        }

        // Tinilar: hepsi temel agirlikli, ust harmonik az (tiz/bip yok).
        public static readonly Partial[] Wood = { new Partial(1, 1, 1), new Partial(2, 0.12, 2.5), new Partial(3, 0.035, 4) };
        public static readonly Partial[] Warm = { new Partial(1, 1, 1), new Partial(2, 0.30, 1.6), new Partial(3, 0.10, 2.4) };
        public static readonly Partial[] Bright = { new Partial(1, 1, 1), new Partial(2, 0.16, 2.0), new Partial(3, 0.04, 3.0) };
        public static readonly Partial[] Soft = { new Partial(1, 1, 1), new Partial(2, 0.08, 2.0) };

        /// <summary>Yay zarfi: sonum hizi a (1/sn), atak hizi b (1/sn).</summary>
        public struct Envelope
        {
            public double Decay, Attack;
            public Envelope(double decay, double attack) { Decay = decay; Attack = attack; }
            /// <summary>Zarfin -40 dB'ye indigi sure (sn): klip boyu.</summary>
            public double Seconds => Math.Log(100.0) / Decay;
        }

        /// <summary>Bir nota: frekans, zarf, tini, kazanc (dB), istege bagli glide (baslangic frekansi, yay hizi w).</summary>
        public struct Note
        {
            public double Start, Frequency, GainDb, GlideFrom, GlideRate, Detune;
            public Envelope Env;
            public Partial[] Timbre;
        }

        public static Note N(double start, double freq, Envelope env, Partial[] timbre, double gainDb = 0.0,
                             double glideFrom = 0.0, double glideRate = 0.0, double detune = 0.0)
        {
            return new Note { Start = start, Frequency = freq, Env = env, Timbre = timbre, GainDb = gainDb,
                              GlideFrom = glideFrom, GlideRate = glideRate, Detune = detune };
        }

        /// <summary>Notayi buf'a ekler (buf[start..]).</summary>
        public static void AddNote(double[] buf, Note note)
        {
            int s0 = (int)Math.Round(note.Start * SampleRate);
            int n = (int)Math.Ceiling(note.Env.Seconds * SampleRate);
            double a = note.Env.Decay, b = note.Env.Attack;
            double gain = Math.Pow(10.0, note.GainDb / 20.0);
            bool glide = note.GlideFrom > 0.0 && note.GlideRate > 0.0;
            double phase = 0.0;
            // Zarf ustelleri ornek basina carpimla ilerler (acilis maliyeti dusuk; WebGL'de de hizli): exp(-r t) = q^i.
            int np = note.Timbre.Length;
            var ea = new double[np];
            var stepA = new double[np];
            var inv = new double[np];
            for (int k = 0; k < np; k++)
            {
                double ap = a * note.Timbre[k].DecayScale;
                double tp = Math.Log(b / ap) / (b - ap);
                inv[k] = 1.0 / (Math.Exp(-ap * tp) - Math.Exp(-b * tp));
                ea[k] = 1.0;
                stepA[k] = Math.Exp(-ap / SampleRate);
            }
            double eb = 1.0, stepB = Math.Exp(-b / SampleRate);
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                double f = note.Frequency;
                if (glide)
                {
                    double t = i / (double)SampleRate;
                    double w = note.GlideRate;
                    f = note.Frequency + (note.GlideFrom - note.Frequency) * (1.0 + w * t) * Math.Exp(-w * t);
                }
                phase += 2.0 * Math.PI * f / SampleRate;
                double v = 0.0;
                for (int k = 0; k < np; k++)
                {
                    Partial p = note.Timbre[k];
                    double e = (ea[k] - eb) * inv[k];
                    v += p.Amplitude * e * Math.Sin(p.Multiple * phase);
                    if (note.Detune != 0.0) v += 0.35 * p.Amplitude * e * Math.Sin(p.Multiple * phase * (1.0 + note.Detune));
                    ea[k] *= stepA[k];
                }
                eb *= stepB;
                buf[s0 + i] += gain * v;
            }
        }

        /// <summary>Yumusak "puf": iki kutuplu alcak geciren beyaz gurultu, yay zarfli. Sabit tohum (deterministik).</summary>
        public static void AddPuff(double[] buf, double start, Envelope env, double cutoffHz, double amplitude, int seed)
        {
            int s0 = (int)Math.Round(start * SampleRate);
            int n = (int)Math.Ceiling(env.Seconds * SampleRate);
            var rng = new System.Random(seed);
            double al = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / SampleRate);
            double y1 = 0.0, y2 = 0.0;
            // Iki kutuplu suzgec genligi kucultur; kabaca normalize: 1 / sqrt(al / 2) (beyaz gurultu, tek kutup varyans orani).
            double norm = 1.0 / Math.Sqrt(Math.Max(1e-6, al / (2.0 - al)));
            double tp = Math.Log(env.Attack / env.Decay) / (env.Attack - env.Decay);
            double inv = 1.0 / (Math.Exp(-env.Decay * tp) - Math.Exp(-env.Attack * tp));
            double ea = 1.0, eb = 1.0, qa = Math.Exp(-env.Decay / SampleRate), qb = Math.Exp(-env.Attack / SampleRate);
            for (int i = 0; i < n && s0 + i < buf.Length; i++)
            {
                double w = rng.NextDouble() * 2.0 - 1.0;
                y1 += al * (w - y1);
                y2 += al * (y1 - y2);
                buf[s0 + i] += amplitude * (ea - eb) * inv * y2 * norm * 0.5;
                ea *= qa;
                eb *= qb;
            }
        }

        /// <summary>Notalarin bitis ani (sn).</summary>
        public static double EndOf(Note[] notes)
        {
            double end = 0.0;
            foreach (Note n in notes) end = Math.Max(end, n.Start + n.Env.Seconds);
            return end;
        }

        /// <summary>Ham karisimi hedef siddete olcekler (en gurultulu 100 ms RMS = loudDbfs), tepe tavanini asmaz.</summary>
        public static float[] Finish(double[] mix, double loudDbfs)
        {
            var f = new float[mix.Length];
            for (int i = 0; i < mix.Length; i++) f[i] = (float)mix[i];
            double loud = AudioMeasure.LoudestWindowRmsDbfs(f, SampleRate / 10);
            double gain = Math.Pow(10.0, (loudDbfs - loud) / 20.0);
            double peak = AudioMeasure.MaxAbs(f, 0, f.Length) * gain;
            double ceiling = Math.Pow(10.0, PeakCeilingDbfs / 20.0);
            if (peak > ceiling) gain *= ceiling / peak;
            for (int i = 0; i < f.Length; i++) f[i] = (float)(mix[i] * gain);
            return f;
        }

        // ---- tarifler ----

        // Zarflar (a sonum, b atak). Atak hizi b ~ 110..170 /sn: tepe 15..25 ms, 10-90 % atak >= 8 ms (tik yok).
        private static readonly Envelope Pluck = new Envelope(16, 170);      // kisa ahsap/can
        private static readonly Envelope Ring = new Envelope(9, 120);        // tinlayan
        private static readonly Envelope Long = new Envelope(7, 110);        // uzun kuyruk
        private static readonly Envelope Swell = new Envelope(7.5, 28);      // kabaran akor (yavas atak)
        private static readonly Envelope Fade = new Envelope(14, 60);        // yumusak sonme
        private static readonly Envelope Breath = new Envelope(30, 110);     // puf / nefes

        /// <summary>Klibin notalari (gurultu katmanlari Render icinde).</summary>
        public static Note[] Notes(SynthClip clip)
        {
            double B = Beat, S = Strum;
            switch (clip)
            {
                case SynthClip.Jump:          // yukari kayan yumusak "puf" (tek olay)
                    return new[] { N(0, C5, new Envelope(20, 130), Soft, 0, G4, 40) };
                case SynthClip.Whoosh:        // nefesli hava + cok hafif ton (kombo perdesi duyulsun)
                    return new[] { N(0.02, E5, new Envelope(14, 60), Soft, -14) };
                case SynthClip.GameOver:      // sicak, yavas inen G4 E4 C4
                    return new[] { N(0, G4, Ring, Warm, 0, 0, 0, 0.003), N(1.5 * B, E4, Ring, Warm, -1, 0, 0, 0.003),
                                   N(3 * B, C4, Long, Warm, -1, E4 * 0.98, 20, 0.003) };
                case SynthClip.NewRecord:     // neseli yukselen C5 E5 G5 + C6 akor
                    return new[] { N(0, C5, Pluck, Wood, -1), N(B, E5, Pluck, Wood, -1), N(2 * B, G5, Pluck, Wood, -1),
                                   N(3 * B, C6, Ring, Bright), N(3 * B + S, G5, Ring, Soft, -6) };
                case SynthClip.Click:         // yumusak ahsap "tup"
                    return new[] { N(0, A4, new Envelope(30, 130), Wood) };
                case SynthClip.PowerUp:       // genel: C5+E5 tarama, sonra G5 (kilometre tasi x1,33'e kadar perdeli calar:
                                              // 1,4 Beat aralik hizlaninca da 6 Hz'in altinda kalir)
                    return new[] { N(0, C5, Pluck, Wood, -1), N(S, E5, Pluck, Wood, -2), N(1.4 * B, G5, Ring, Wood) };
                case SynthClip.PowerUpShield: // kalkan: sicak, derin tinlama C4+G4, sonra C5
                    return new[] { N(0, C4, Ring, Warm, -1, 0, 0, 0.004), N(S, G4, Ring, Warm, -2, 0, 0, 0.004),
                                   N(B, C5, Long, Warm, 0, 0, 0, 0.004) };
                case SynthClip.PowerUpDouble: // x2: parlak cift nota A5, E6
                    return new[] { N(0, A5, Pluck, Bright, -1), N(B, E6, Pluck, Bright) };
                case SynthClip.PowerUpJump:   // ziplama: puf + yukselen glide, sonra G5
                    return new[] { N(0, D5, new Envelope(11, 140), Soft, -1, G4, 30), N(1.5 * B, G5, Pluck, Wood) };
                case SynthClip.PowerUpMagnet: // miknatis: yumusak cekme glide D4 -> A4, sonra E5
                    return new[] { N(0, A4, new Envelope(8, 90), Soft, -1, D4, 16), N(1.5 * B, E5, new Envelope(11, 140), Wood) };
                case SynthClip.FeverStart:    // kabaran C majör akor + hafif parilti
                    return new[] { N(0, C5, Swell, Warm, -2), N(S, E5, Swell, Warm, -3), N(2 * S, G5, Swell, Warm, -3),
                                   N(3 * S, C6, Swell, Soft, -5), N(0.12, E6, Pluck, Soft, -18) };
                case SynthClip.FeverLevelUp:  // parlak tek yukselen kademe G5 -> C6
                    return new[] { N(0, G5, new Envelope(20, 150), Bright, -2), N(B, C6, new Envelope(20, 150), Bright) };
                case SynthClip.FeverEnd:      // yumusak inen sonme G5 -> C5 (asagi kayarak)
                    return new[] { N(0, G5, Fade, Soft), N(B, C5, Fade, Soft, -4, E5, 14) };
                default:
                    throw new ArgumentOutOfRangeException(nameof(clip), clip, "Bilinmeyen SynthClip.");
            }
        }

        /// <summary>Klibin ornekleri (mono, SampleRate), seviye TargetLoudDbfs.</summary>
        public static float[] Render(SynthClip clip)
        {
            Note[] notes = Notes(clip);
            double end = EndOf(notes);
            if (clip == SynthClip.Whoosh) end = Math.Max(end, Breath.Seconds * 1.8);
            if (clip == SynthClip.Jump || clip == SynthClip.PowerUpJump) end = Math.Max(end, Breath.Seconds);
            var mix = new double[(int)Math.Ceiling(end * SampleRate)];
            foreach (Note n in notes) AddNote(mix, n);
            switch (clip)
            {
                case SynthClip.Whoosh:      AddPuff(mix, 0, new Envelope(16, 40), 600, 1.0, 11); break;   // yavas kabaran hava
                case SynthClip.Jump:        AddPuff(mix, 0, Breath, 900, 0.35, 7); break;
                case SynthClip.PowerUpJump: AddPuff(mix, 0, Breath, 900, 0.55, 7); break;
            }
            return Finish(mix, TargetLoudDbfs);
        }

        /// <summary>Klibi AudioClip olarak uretir (acilista bir kez). Cagiran Destroy etmeli.</summary>
        public static AudioClip CreateClip(SynthClip clip)
        {
            float[] data = Render(clip);
            var c = AudioClip.Create("Sfx" + clip, data.Length, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
