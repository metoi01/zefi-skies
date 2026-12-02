using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Bendrunner.Audio;
using Bendrunner.Combo;
using Bendrunner.Wiring;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Kullaniciya dinletme: eski ve yeni SFX'leri docs/audio-preview/ altina WAV (44,1 kHz, mono, 16-bit) yazar ve
    /// olcum tablosunu (olcumler.md) uretir. Eski sesler: katalog klipleri (Assets/Audio/Sfx, oyundaki perdeyle) ve eski
    /// coin sentezi (C5..A5, 1f+2f+4f, k 2083 c 258, 8 nota/sn, A5'ten sonra basa donus). Yeni sesler: SfxSynth/CoinSynth/CoinChain.
    /// 60 sn kosu: docs/audio-preview/kosu_60sn_istekler.csv (PlayMode SfxRunLogTests) varsa eski/yeni saniye basina ses sayisi
    /// ve en yogun 10 sn'nin WAV'i.
    /// Cagri: Unity -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.SfxPreviewExport.Run -quit
    /// </summary>
    public static class SfxPreviewExport
    {
        public const string Dir = "docs/audio-preview";
        public const string RunCsv = Dir + "/kosu_60sn_istekler.csv";
        private const int Sr = 44100;
        private const string Sfx = "Assets/Audio/Sfx/";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>Eski GameWiring ikinci notasi: HighJump aliminda ziplama klibi x1,25 (kaldirildi; eski sesi yeniden kurmak icin).</summary>
        private const float OldHighJumpPickupPitch = 1.25f;

        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var rows = new List<string[]>();
                var md = new StringBuilder();
                md.AppendLine("# Olcumler (SfxPreviewExport ile uretildi)");
                md.AppendLine();
                md.AppendLine("Sutunlar: en sik duyulan tekrar (Hz, 1 / en kisa vurus araligi; 0 = tek vurus), vurus sayisi, spektral agirlik merkezi (Hz),");
                md.AppendLine("ilk vurus atagi (ms, %10 -> %90), tepe (dBFS), en gurultulu 100 ms RMS (dBFS), sure (sn). Oyundaki seviyeyle (SFX kaydirici 1,0).");
                md.AppendLine();
                md.AppendLine("| Ses | Dosya | Tekrar Hz | Vurus | Merkez Hz | Atak ms | Tepe dBFS | RMS100 dBFS | Sure sn |");
                md.AppendLine("|---|---|---|---|---|---|---|---|---|");

                float[] oldCoinNote0 = Scale(OldCoin(523.2511), AudioDirector.CoinChannelGain);

                // --- coin zinciri (20 coin, 8 coin/sn) ---
                Emit(md, "Coin zinciri 20 coin @8/sn", "coin_zinciri_eski_20.wav", OldChain(8.0, 20));
                Emit(md, "", "coin_zinciri_yeni_20.wav", NewChain(8.0, 20));
                Emit(md, "Coin zinciri 20 coin @40/sn (miknatis)", "coin_zinciri_eski_20_40hz.wav", OldChain(40.0, 20));
                Emit(md, "", "coin_zinciri_yeni_20_40hz.wav", NewChain(40.0, 20));
                Emit(md, "Coin tek nota (ilk)", "coin_tek_eski.wav", oldCoinNote0);
                Emit(md, "", "coin_tek_yeni.wav", Scale(CoinSynth.RenderStep(0), AudioDirector.CoinChannelGain));

                // --- guclendiriciler: eski = sfx_powerup.ogg + GameWiring ikinci notasi (coin C5 ya da ziplama x1,25) ---
                float[] oldPower = Old("sfx_powerup.ogg");
                var kinds = new[] { ("kalkan", SynthClip.PowerUpShield, false), ("x2", SynthClip.PowerUpDouble, false),
                                    ("ziplama", SynthClip.PowerUpJump, true), ("miknatis", SynthClip.PowerUpMagnet, false) };
                foreach (var k in kinds)
                {
                    float[] second = k.Item3 ? Pitched(Old("sfx_jump.ogg"), OldHighJumpPickupPitch) : oldCoinNote0;
                    Emit(md, "Guclendirici " + k.Item1, "powerup_" + k.Item1 + "_eski.wav", Mix(oldPower, second));
                    Emit(md, "", "powerup_" + k.Item1 + "_yeni.wav", SfxSynth.Render(k.Item2));
                }
                Emit(md, "Hiz kilometre tasi (seviye 1)", "kilometre_tasi_eski.wav", Pitched(oldPower, GameWiring.MilestonePitchBase + GameWiring.MilestonePitchStep));
                Emit(md, "", "kilometre_tasi_yeni.wav", Pitched(SfxSynth.Render(SynthClip.PowerUp), GameWiring.MilestonePitchBase + GameWiring.MilestonePitchStep));

                // --- diger SFX (oyundaki perdeyle) ---
                Pair(md, "Ziplama", "ziplama", Old("sfx_jump.ogg"), SfxSynth.Render(SynthClip.Jump), 1f);
                Pair(md, "Inis", "inis", Old("sfx_jump.ogg"), SfxSynth.Render(SynthClip.Jump), AudioDirector.LandPitch);
                Pair(md, "Suzulme", "suzulme", Old("sfx_jump.ogg"), SfxSynth.Render(SynthClip.Jump), GameWiring.GlidePitch);
                Pair(md, "Egilme", "egilme", Old("sfx_whoosh.wav"), SfxSynth.Render(SynthClip.Whoosh), AudioDirector.SlidePitch);
                Pair(md, "Near-miss", "near_miss", Old("sfx_whoosh.wav"), SfxSynth.Render(SynthClip.Whoosh), 1f);
                Pair(md, "Kalkan engel yuttu", "kalkan_yutma", Old("sfx_whoosh.wav"), SfxSynth.Render(SynthClip.Whoosh), GameWiring.ShieldPitch);
                Emit(md, "Kombo notalari (seviye 1..4)", "kombo_eski.wav", ComboRun(Old("sfx_whoosh.wav")));
                Emit(md, "", "kombo_yeni.wav", ComboRun(SfxSynth.Render(SynthClip.Whoosh)));
                Pair(md, "Oyun sonu", "oyun_sonu", Old("sfx_gameover.wav"), SfxSynth.Render(SynthClip.GameOver), 1f);
                Pair(md, "Yeni rekor", "rekor", Old("sfx_record.wav"), SfxSynth.Render(SynthClip.NewRecord), 1f);
                Pair(md, "Tik (UI)", "tik", Old("sfx_click.ogg"), SfxSynth.Render(SynthClip.Click), 1f);
                Emit(md, "Grumbo toparlanma ezgisi", "grumbo_ezgi_eski.wav", OldJingle());
                Emit(md, "", "grumbo_ezgi_yeni.wav", ChaserSynth.RenderJingle());
                Emit(md, "Fever baslangic", "fever_start_eski.wav", Old("sfx_fever_start.wav"));
                Emit(md, "", "fever_start.wav", SfxSynth.Render(SynthClip.FeverStart));
                Emit(md, "Fever seviye atlama (yeni)", "fever_levelup.wav", SfxSynth.Render(SynthClip.FeverLevelUp));
                Emit(md, "Fever bitis", "fever_end_eski.wav", Old("sfx_fever_end.ogg"));
                Emit(md, "", "fever_end.wav", SfxSynth.Render(SynthClip.FeverEnd));

                md.AppendLine();
                RunTimeline(md);

                File.WriteAllText(Dir + "/olcumler.md", md.ToString(), new UTF8Encoding(false));
                Debug.Log("[SfxPreviewExport]\n" + md);
            }
            catch (Exception e)
            {
                Debug.LogError("[SfxPreviewExport] hata: " + e);
                EditorApplication.Exit(1);
            }
        }

        // ---- yazim + olcum ----

        private static void Pair(StringBuilder md, string name, string file, float[] oldClip, float[] newClip, float pitch)
        {
            Emit(md, name + (Math.Abs(pitch - 1f) > 1e-4f ? " (perde x" + pitch.ToString("0.00", Inv) + ")" : ""), file + "_eski.wav", Pitched(oldClip, pitch));
            Emit(md, "", file + "_yeni.wav", Pitched(newClip, pitch));
        }

        private static void Emit(StringBuilder md, string name, string file, float[] x)
        {
            string path = Dir + "/" + file;
            // Dosya kirpilmasin: tepe 0 dBFS'i asarsa (eski klipler ust uste) -1 dBFS'e indirilir ve tabloda yazilir.
            double peak = AudioMeasure.MaxAbs(x, 0, x.Length);
            string note = "";
            float[] w = x;
            if (peak > 0.891)
            {
                w = Scale(x, (float)(0.891 / peak));
                note = " (dosyada " + F(AudioMeasure.ToDb(0.891 / peak)) + " dB kisik)";
            }
            CoinChimePreview.WriteWav16(path, w, Sr);
            long bytes = new FileInfo(path).Length;
            if (bytes > 1024 * 1024) throw new InvalidOperationException(path + " 1 MB'yi asti: " + bytes);
            var onsets = AudioMeasure.Onsets(x, Sr);
            md.AppendLine("| " + name + " | " + file + note + " | " + F(AudioMeasure.MaxRepeatRateHz(x, Sr)) + " | " + onsets.Count + " | "
                          + F0(AudioMeasure.SpectralCentroid(x, Sr)) + " | " + F(AudioMeasure.AttackMs(x, Sr)) + " | "
                          + F(AudioMeasure.PeakDbfs(x)) + " | " + F(AudioMeasure.LoudestWindowRmsDbfs(x, Sr / 10)) + " | "
                          + (x.Length / (double)Sr).ToString("0.00", Inv) + " |");
        }

        // ---- yeni ----

        private static float[] NewChain(double coinsPerSecond, int coins)
        {
            var chain = new CoinChain();
            float[][] clips = Enumerable.Range(0, CoinPitchRamp.Steps).Select(CoinSynth.RenderStep).ToArray();
            var ev = new List<(double t, float[] s, float g)>();
            for (int i = 0; i < coins; i++)
            {
                double t = i / coinsPerSecond;
                if (chain.TryNote(t, out int step, out float gain)) ev.Add((t, clips[step], gain * AudioDirector.CoinChannelGain));
            }
            return MixEvents(ev, AudioDirector.MaxCoinVoices);
        }

        // ---- eski ----

        private static float[] OldChain(double coinsPerSecond, int coins)
        {
            int[] semis = { 0, 2, 4, 7, 9 };
            var ev = new List<(double t, float[] s, float g)>();
            double last = double.NegativeInfinity;
            int step = -1;
            for (int i = 0; i < coins; i++)
            {
                double t = i / coinsPerSecond;
                if (t - last < 0.125 - 1e-9) continue;              // eski sinir: 8 nota/sn
                step = t - last < 2.0 ? (step + 1) % 5 : 0;          // eski: A5'ten sonra C5'e donus
                last = t;
                ev.Add((t, OldCoin(523.2511 * Math.Pow(2.0, semis[step] / 12.0)), AudioDirector.CoinChannelGain));
            }
            return MixEvents(ev, 3);
        }

        /// <summary>Eski coin notasi: 1f + 0,25 x 2f + 0,08 x 4f, yay k 2083 c 258, tepe -18 dBFS.</summary>
        public static float[] OldCoin(double f)
        {
            double r = Math.Sqrt(258.0 * 258.0 - 4 * 2083.0), a = (258.0 - r) / 2, b = (258.0 + r) / 2;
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
            double peak = x.Max(v => Math.Abs(v)), g = Math.Pow(10, -18 / 20.0) / peak;
            return x.Select(v => (float)(v * g)).ToArray();
        }

        private static float[] OldJingle()
        {
            float[] g4 = OldCoin(392.0), c4 = OldCoin(261.6256);
            double r = Math.Sqrt(258.0 * 258.0 - 4 * 2083.0), a = (258.0 - r) / 2;
            double offset = Math.Log(Math.Pow(10.0, 12.0 / 20.0)) / a;
            float[] mix = MixEvents(new List<(double, float[], float)> { (0.0, g4, 1f), (offset, c4, 1f) }, int.MaxValue);
            return Scale(mix, (float)(Math.Pow(10, -18 / 20.0) / AudioMeasure.MaxAbs(mix, 0, mix.Length)));
        }

        // Katalog klibi: mono, 44,1 kHz (Unity'nin ice aktarmasi: forceToMono + normalize).
        private static float[] Old(string file)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + file);
            if (clip == null) throw new FileNotFoundException(Sfx + file);
            int ch = clip.channels;
            var data = new float[clip.samples * ch];
            if (!clip.GetData(data, 0)) throw new InvalidOperationException("GetData: " + file);
            var mono = new float[clip.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float s = 0f;
                for (int c = 0; c < ch; c++) s += data[i * ch + c];
                mono[i] = s / ch;
            }
            return Pitched(mono, (float)(clip.frequency / (double)Sr));
        }

        // Kombo: seviye 1..4 near-miss notasi 0,6 sn aralikla (ComboDirector.StepPitch).
        private static float[] ComboRun(float[] clip)
        {
            var ev = new List<(double, float[], float)>();
            for (int level = 1; level <= 4; level++) ev.Add(((level - 1) * 0.6, Pitched(clip, ComboDirector.StepPitch(level)), 1f));
            return MixEvents(ev, int.MaxValue);
        }

        // ---- 60 sn kosu ----

        private struct Req { public double T; public SfxId Id; public float Pitch; public bool Played; public float Volume; }

        private static void RunTimeline(StringBuilder md)
        {
            md.AppendLine("## 60 sn tipik kosu (VarietyBot, gercek Level, zorlanan olaylarla)");
            md.AppendLine();
            md.AppendLine("Bot 60 sn'de guclendirici, near-miss ve oyun sonu nadiren yasar; bunlar gercek olay yollarindan zorlandi: 4 guclendirici "
                          + "(8/16/24/32. sn, CollisionDetection olaylari), 5 near-miss (12/12,6/28/40/44. sn, NearMissSensor -> oturum -> kombo), "
                          + "oyun sonu (58. sn, CollisionDetection.Collided). Ziplama/inis/egilme/coin/Fever botun kendi kosusundan.");
            md.AppendLine();
            if (!File.Exists(RunCsv))
            {
                md.AppendLine("Kayit yok (" + RunCsv + "): once PlayMode SfxRunLogTests kosulmali. Dogrulanamadi.");
                return;
            }
            var reqs = new List<Req>();
            foreach (string line in File.ReadAllLines(RunCsv).Skip(1))
            {
                string[] p = line.Split(',');
                if (p.Length < 5) continue;
                reqs.Add(new Req { T = double.Parse(p[0], Inv), Id = (SfxId)Enum.Parse(typeof(SfxId), p[1]), Pitch = float.Parse(p[2], Inv),
                                   Played = p[3] == "1", Volume = float.Parse(p[4], Inv) });
            }
            // Eski politika: her istek calar (katalog klibi, kaynak seviyesi 1 x perde), coin eski 8/sn zinciri.
            var oldEv = new List<(double t, float[] s, float g)>();
            var oldIds = new List<(double t, string id)>();
            var cache = new Dictionary<string, float[]>();
            double lastCoin = double.NegativeInfinity;
            int coinStep = -1;
            int[] semis = { 0, 2, 4, 7, 9 };
            foreach (Req r in reqs)
            {
                if (r.Id == SfxId.Coin)
                {
                    if (r.T - lastCoin < 0.125 - 1e-9) continue;
                    coinStep = r.T - lastCoin < 2.0 ? (coinStep + 1) % 5 : 0;
                    lastCoin = r.T;
                    string key = "oldcoin" + coinStep;
                    if (!cache.ContainsKey(key)) cache[key] = OldCoin(523.2511 * Math.Pow(2.0, semis[coinStep] / 12.0));
                    oldEv.Add((r.T, cache[key], AudioDirector.CoinChannelGain));
                }
                else
                {
                    string key = "old" + r.Id + "@" + r.Pitch.ToString("0.000", Inv);
                    if (!cache.ContainsKey(key)) cache[key] = Pitched(OldClipFor(r.Id), r.Pitch);
                    oldEv.Add((r.T, cache[key], 1f));
                }
                oldIds.Add((r.T, r.Id.ToString()));
            }
            var newEv = new List<(double t, float[] s, float g)>();
            var newIds = new List<(double t, string id)>();
            float[][] coinClips = Enumerable.Range(0, CoinPitchRamp.Steps).Select(CoinSynth.RenderStep).ToArray();
            var newChain = new CoinChain();
            foreach (Req r in reqs)
            {
                if (!r.Played) continue;
                float[] s;
                if (r.Id == SfxId.Coin)
                {
                    // nota dizini kayitta yok: ayni zincir kararini yeniden uret (calinan coin'ler zaten siniri gecmis)
                    newChain.TryNote(r.T, out int step, out _);
                    s = coinClips[Math.Max(0, step)];
                }
                else
                {
                    string key = "new" + r.Id + "@" + r.Pitch.ToString("0.000", Inv);
                    if (!cache.ContainsKey(key)) cache[key] = Pitched(SfxSynth.Render(AudioDirector.SynthClipFor(r.Id)), r.Pitch);
                    s = cache[key];
                }
                newEv.Add((r.T, s, r.Volume));
                newIds.Add((r.T, r.Id.ToString()));
            }

            md.AppendLine("Istek: " + reqs.Count + " (coin " + reqs.Count(r => r.Id == SfxId.Coin) + "). Calinan ses: eski " + oldEv.Count
                          + ", yeni " + newEv.Count + ". Yeni guclendirici kayitlari genel PowerUp motifiyle calindi (tur kayitta yok).");
            md.AppendLine();
            md.AppendLine("| Olcut | Eski | Yeni |");
            md.AppendLine("|---|---|---|");
            md.AppendLine("| Ortalama ses/sn | " + F(oldEv.Count / 60.0) + " | " + F(newEv.Count / 60.0) + " |");
            md.AppendLine("| En yogun saniyede ses | " + MaxPerSecond(oldEv.Select(e => e.t)) + " | " + MaxPerSecond(newEv.Select(e => e.t)) + " |");
            md.AppendLine("| En sik ayni ses tekrari (Hz) | " + MaxSameRate(oldIds) + " | " + MaxSameRate(newIds) + " |");
            md.AppendLine("| 5 Hz ve ustunde tekrarlayan ses turleri | " + FastIds(oldIds) + " | " + FastIds(newIds) + " |");
            md.AppendLine("| Ayni anda (0,25 sn icinde) en cok ses | " + MaxInWindow(oldEv.Select(e => e.t), 0.25) + " | " + MaxInWindow(newEv.Select(e => e.t), 0.25) + " |");
            md.AppendLine();
            md.AppendLine("Saniye basina calinan ses (eski / yeni):");
            md.AppendLine();
            md.AppendLine("| sn | " + string.Join(" | ", Enumerable.Range(0, 20).Select(i => i.ToString())) + " |");
            md.AppendLine("|" + string.Concat(Enumerable.Repeat("---|", 21)));
            for (int block = 0; block < 3; block++)
            {
                int b0 = block * 20;
                md.AppendLine("| " + b0 + "-" + (b0 + 19) + " eski | " + string.Join(" | ", Enumerable.Range(b0, 20).Select(s => oldEv.Count(e => e.t >= s && e.t < s + 1).ToString())) + " |");
                md.AppendLine("| " + b0 + "-" + (b0 + 19) + " yeni | " + string.Join(" | ", Enumerable.Range(b0, 20).Select(s => newEv.Count(e => e.t >= s && e.t < s + 1).ToString())) + " |");
            }
            md.AppendLine();

            // En yogun 10 sn (eski politikaya gore) WAV'i
            int busiest = 0, best = -1;
            for (int s = 0; s <= 50; s++)
            {
                int c = oldEv.Count(e => e.t >= s && e.t < s + 10);
                if (c > best) { best = c; busiest = s; }
            }
            float[] oldMix = Window(oldEv, busiest, 10.0, int.MaxValue);
            float[] newMix = Window(newEv, busiest, 10.0, int.MaxValue);
            md.AppendLine("En yogun 10 sn (" + busiest + "-" + (busiest + 10) + " sn) dinletme: kosu_10sn_eski.wav / kosu_10sn_yeni.wav (muzik yok, yalniz SFX).");
            md.AppendLine();
            md.AppendLine("| Ses | Dosya | Tekrar Hz | Vurus | Merkez Hz | Atak ms | Tepe dBFS | RMS100 dBFS | Sure sn |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|");
            Emit(md, "Kosu 10 sn", "kosu_10sn_eski.wav", oldMix);
            Emit(md, "", "kosu_10sn_yeni.wav", newMix);
        }

        private static float[] OldClipFor(SfxId id)
        {
            switch (id)
            {
                case SfxId.GameOver: return Old("sfx_gameover.wav");
                case SfxId.FeverStart: return Old("sfx_fever_start.wav");
                case SfxId.FeverEnd: return Old("sfx_fever_end.ogg");
                case SfxId.FeverLevelUp: return Old("sfx_fever_start.wav");
                case SfxId.NewRecord: return Old("sfx_record.wav");
                case SfxId.NearMiss: case SfxId.Slide: return Old("sfx_whoosh.wav");
                case SfxId.PowerUp: return Old("sfx_powerup.ogg");
                case SfxId.Jump: return Old("sfx_jump.ogg");
                case SfxId.Click: return Old("sfx_click.ogg");
                default: return Old("sfx_coin.wav");
            }
        }

        private static float[] Window(List<(double t, float[] s, float g)> ev, double from, double seconds, int maxVoices)
        {
            var shifted = ev.Where(e => e.t >= from && e.t < from + seconds).Select(e => (e.t - from, e.s, e.g)).ToList();
            float[] mix = MixEvents(shifted, maxVoices);
            int n = (int)(seconds * Sr);
            var res = new float[n];
            Array.Copy(mix, res, Math.Min(n, mix.Length));
            return res;
        }

        private static int MaxPerSecond(IEnumerable<double> times) => MaxInWindow(times, 1.0);

        private static int MaxInWindow(IEnumerable<double> times, double w)
        {
            double[] t = times.OrderBy(x => x).ToArray();
            int best = 0;
            for (int i = 0, j = 0; i < t.Length; i++)
            {
                while (t[i] - t[j] >= w) j++;
                best = Math.Max(best, i - j + 1);
            }
            return best;
        }

        private static string MaxSameRate(List<(double t, string id)> ev)
        {
            double best = 0;
            string who = "-";
            foreach (var g in ev.GroupBy(e => e.id))
            {
                double[] t = g.Select(e => e.t).OrderBy(x => x).ToArray();
                for (int i = 1; i < t.Length; i++)
                    if (t[i] > t[i - 1] && 1.0 / (t[i] - t[i - 1]) > best) { best = 1.0 / (t[i] - t[i - 1]); who = g.Key; }
            }
            return F(best) + " (" + who + ")";
        }

        private static string FastIds(List<(double t, string id)> ev)
        {
            var fast = new List<string>();
            foreach (var g in ev.GroupBy(e => e.id))
            {
                double[] t = g.Select(e => e.t).OrderBy(x => x).ToArray();
                int n = 0;
                for (int i = 1; i < t.Length; i++) if (t[i] - t[i - 1] <= 0.2 + 1e-9) n++;
                if (n > 0) fast.Add(g.Key + " x" + n);
            }
            return fast.Count == 0 ? "yok" : string.Join(", ", fast);
        }

        // ---- yardimcilar ----

        private static float[] MixEvents(List<(double t, float[] s, float g)> ev, int maxVoices)
        {
            var sorted = ev.OrderBy(e => e.t).ToList();
            int n = sorted.Count;
            if (n == 0) return new float[Sr / 10];
            var starts = sorted.Select(e => (int)Math.Round(e.t * Sr)).ToArray();
            var ends = sorted.Select((e, i) => starts[i] + e.s.Length).ToArray();
            if (maxVoices < int.MaxValue)
            {
                var active = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    active.RemoveAll(j => ends[j] <= starts[i]);
                    while (active.Count >= maxVoices) { ends[active[0]] = starts[i]; active.RemoveAt(0); }
                    active.Add(i);
                }
            }
            var mix = new float[ends.Max() + Sr / 20];
            for (int i = 0; i < n; i++)
                for (int k = starts[i]; k < ends[i]; k++) mix[k] += sorted[i].s[k - starts[i]] * sorted[i].g;
            return mix;
        }

        private static float[] Mix(float[] a, float[] b)
        {
            var m = new float[Math.Max(a.Length, b.Length)];
            for (int i = 0; i < a.Length; i++) m[i] += a[i];
            for (int i = 0; i < b.Length; i++) m[i] += b[i];
            return m;
        }

        private static float[] Scale(float[] x, float g) => x.Select(v => v * g).ToArray();

        // AudioSource.pitch benzetimi: ornekleri ratio kadar hizli oku (dogrusal ara deger).
        private static float[] Pitched(float[] src, float ratio)
        {
            if (Math.Abs(ratio - 1f) < 1e-6f) return src;
            int len = (int)Math.Floor(src.Length / (double)ratio);
            var res = new float[len];
            for (int i = 0; i < len; i++)
            {
                double pos = i * (double)ratio;
                int i0 = (int)pos, i1 = Math.Min(i0 + 1, src.Length - 1);
                float f = (float)(pos - i0);
                res[i] = src[i0] * (1f - f) + src[i1] * f;
            }
            return res;
        }

        private static string F(double v) => v.ToString("0.0", Inv);
        private static string F0(double v) => v.ToString("0", Inv);
    }
}
