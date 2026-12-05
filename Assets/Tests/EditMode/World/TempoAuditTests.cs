using System;
using System.Collections.Generic;
using System.Text;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Tempo/ritim ve guclendirici yerlesimi OLCUMU (saf benzetim: ChunkSequencer + ChunkLibrary + hiz egrisi,
    /// WorldStreamer ile ayni secim kurali). Sayilar TestContext'e yazilir.
    /// Satir: ayni parcada ZStart'i 1 m icindeki engeller tek "tepki" sayilir.
    /// </summary>
    public class TempoAuditTests
    {
        public const int Seeds = 200;
        public const float RunSeconds = 300f;
        public const float BreatherSeconds = 1.5f;
        /// <summary>Mesafe tabanli nefes esigi (m): 24 m/sn'de 0,5 sn, 12 m/sn'de 1 sn bos yol.</summary>
        public const float BreatherMeters = 12f;

        public sealed class Phase
        {
            public string Name;
            public float From, To;
            public double GapSum, BreathSum, BreathDistSum, Time;
            public int Gaps, Coins, Chunks, T2T2, AfterT2, T0AfterT2, T2Count;
        }

        public sealed class Result
        {
            public Phase[] Phases;
            public int PowerUps, Chunks, FirstSum, FirstMax, FirstMissing, MaxGap, TwoInRow;
            public int[] Kinds = new int[8];
        }

        public static Result Simulate(Func<int, ChunkSequencer> makeSequencer, Func<int, IPowerUpPicker> makePicker, DifficultyCurve curve)
        {
            var r = new Result
            {
                Phases = new[]
                {
                    new Phase { Name = "0-60 sn", From = 0f, To = 60f },
                    new Phase { Name = "60-150 sn", From = 60f, To = 150f },
                    new Phase { Name = "150-300 sn", From = 150f, To = 300f },
                }
            };
            for (int seed = 0; seed < Seeds; seed++)
            {
                ChunkSequencer seq = makeSequencer(seed);
                IPowerUpPicker picker = makePicker(seed);
                ChunkMeta prev = ChunkLibrary.Entry;
                float t = ChunkLibrary.ChunkLength / curve.Speed(0f); // giris parcasi
                double lastRowT = -1, lastRowZ = 0, chunkZ = ChunkLibrary.ChunkLength;
                int lastPowerUp = 0, first = -1;
                bool prevHad = false;
                for (int i = 1; t < RunSeconds; i++)
                {
                    float v = curve.Speed(t);
                    ChunkMeta meta = seq.Next(prev, v, curve.Difficulty01(t));
                    Phase ph = PhaseAt(r, t);
                    ph.Chunks++;
                    if (meta.Tier == 2) ph.T2Count++;
                    if (prev.Tier == 2 && prev != ChunkLibrary.Entry)
                    {
                        ph.AfterT2++;
                        if (meta.Tier == 2) ph.T2T2++;
                        if (meta.Tier == 0) ph.T0AfterT2++;
                    }
                    ph.Coins += ChunkLibrary.GetDecor(meta.Id).Coins.Count;
                    float dur = ChunkLibrary.ChunkLength / v;
                    ph.Time += dur;

                    foreach (float z in Rows(meta))
                    {
                        double rowT = t + z / v;
                        double rowZ = chunkZ + z;
                        if (lastRowT >= 0)
                        {
                            double gap = rowT - lastRowT;
                            Phase g = PhaseAt(r, (float)lastRowT);
                            g.GapSum += gap;
                            g.Gaps++;
                            if (gap >= BreatherSeconds) g.BreathSum += gap;
                            if (rowZ - lastRowZ >= BreatherMeters) g.BreathDistSum += gap;
                        }
                        lastRowT = rowT;
                        lastRowZ = rowZ;
                    }

                    int kind = picker.Pick(meta, i);
                    r.Chunks++;
                    if (kind >= 0)
                    {
                        r.PowerUps++;
                        r.Kinds[kind]++;
                        if (first < 0) first = i;
                        r.MaxGap = Math.Max(r.MaxGap, i - lastPowerUp);
                        lastPowerUp = i;
                        if (prevHad) r.TwoInRow++;
                    }
                    prevHad = kind >= 0;
                    prev = meta;
                    t += dur;
                    chunkZ += ChunkLibrary.ChunkLength;
                }
                if (first < 0) { r.FirstMissing++; }
                else { r.FirstSum += first; r.FirstMax = Math.Max(r.FirstMax, first); }
            }
            return r;
        }

        private static Phase PhaseAt(Result r, float t)
        {
            foreach (Phase p in r.Phases) if (t < p.To) return p;
            return r.Phases[r.Phases.Length - 1];
        }

        public static List<float> Rows(ChunkMeta meta)
        {
            var zs = new List<float>();
            foreach (ChunkObstacle o in meta.Obstacles) zs.Add(o.ZStart);
            zs.Sort();
            var rows = new List<float>();
            foreach (float z in zs)
                if (rows.Count == 0 || z - rows[rows.Count - 1] > 1f) rows.Add(z);
            return rows;
        }

        public interface IPowerUpPicker
        {
            /// <summary>Parca i'de guclendirici turu (int) ya da -1.</summary>
            int Pick(ChunkMeta meta, int chunkIndex);
        }

        /// <summary>Yeni kural: PowerUpSchedule (giris parcasindan sonraki her parcada bir karar).</summary>
        public sealed class SchedulePicker : IPowerUpPicker
        {
            private readonly PowerUpSchedule _s;
            public SchedulePicker(int seed) { _s = new PowerUpSchedule(seed); }
            public int Pick(ChunkMeta meta, int chunkIndex)
            {
                PowerUpSlot slot;
                return _s.Next(out slot) ? (int)slot.Kind : -1;
            }
        }

        /// <summary>Dekordaki sabit yuvalar (eski kural; yuvalar kaldirildi, bos doner).</summary>
        public sealed class DecorPicker : IPowerUpPicker
        {
            public int Pick(ChunkMeta meta, int chunkIndex)
            {
                var p = ChunkLibrary.GetDecor(meta.Id).PowerUps;
                return p.Count > 0 ? (int)p[0].Kind : -1;
            }
        }

        public static string Report(Result r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("| Evre | Ort. tepki arasi (sn) | Nefes >=1,5 sn | Nefes >=12 m | Coin/sn | T2 orani | T2->T2 | T2->T0 |");
            foreach (Phase p in r.Phases)
            {
                double meanGap = p.Gaps > 0 ? p.GapSum / p.Gaps : 0;
                double breath = p.GapSum > 0 ? p.BreathSum / p.GapSum : 0;
                double breathD = p.GapSum > 0 ? p.BreathDistSum / p.GapSum : 0;
                double cps = p.Time > 0 ? p.Coins / p.Time : 0;
                double t2 = p.Chunks > 0 ? (double)p.T2Count / p.Chunks : 0;
                double t2t2 = p.AfterT2 > 0 ? (double)p.T2T2 / p.AfterT2 : 0;
                double t2t0 = p.AfterT2 > 0 ? (double)p.T0AfterT2 / p.AfterT2 : 0;
                sb.AppendLine("| " + p.Name + " | " + meanGap.ToString("0.00") + " | " + breath.ToString("0.00") + " | " + breathD.ToString("0.00") + " | " +
                              cps.ToString("0.0") + " | " + t2.ToString("0.00") + " | " + t2t2.ToString("0.00") + " | " + t2t0.ToString("0.00") + " |");
            }
            int seen = Seeds - r.FirstMissing;
            sb.AppendLine("Guclendirici: parca basina " + ((double)r.PowerUps / r.Chunks).ToString("0.000") +
                          " (her " + (r.PowerUps > 0 ? (double)r.Chunks / r.PowerUps : 0).ToString("0.0") + " parcada 1), ilk ortalama parca " +
                          (seen > 0 ? (double)r.FirstSum / seen : 0).ToString("0.0") + ", ilk en gec " + r.FirstMax +
                          ", hic yok kosu " + r.FirstMissing + "/" + Seeds + ", en uzun bosluk " + r.MaxGap + " parca, art arda " + r.TwoInRow +
                          ", turler [" + r.Kinds[0] + "," + r.Kinds[1] + "," + r.Kinds[2] + "," + r.Kinds[3] + "]");
            return sb.ToString();
        }

        [Test]
        public void Measure_OldVsNewRules()
        {
            // Iki kural kumesi de oyunun gercek hiz egrisiyle (PlayerTuning.NewSpeedCurve: 12 -> 26 m/sn, 180 sn, ease-out)
            // olculur. Eski olcum 24 m/sn tavan + 210 sn smoothstep ile kosuyordu (eski kural icin ayrica MinSpeed 10);
            // karsilastirma yalniz KURALLARI ayirsin diye ikisi de ayni egride. Esikler goreceli (yeni >= eski), sabit sayi yok.
            Result old = Simulate(s => new ChunkSequencer(s, ChunkLibrary.All, true, PassabilityTuning.DefaultSwitchSeconds, false),
                s => new DecorPicker(), PlayerTuning.NewSpeedCurve());
            TestContext.Out.WriteLine("[TEMPO] ESKI ritim (dalga yok; eski sabit yuvalar kaldirildi), hiz egrisi NewSpeedCurve\n" + Report(old));
            Result now = Simulate(s => new ChunkSequencer(s, ChunkLibrary.All), s => new SchedulePicker(s), PlayerTuning.NewSpeedCurve());
            TestContext.Out.WriteLine("[TEMPO] YENI kural (dalga + PowerUpSchedule), hiz egrisi NewSpeedCurve, MinSpeed " + PlayerTuning.MinSpeed + "\n" + Report(now));
            // Yeni ritim: zor sonrasi zor yok, gec oyunda nefes payi eskisinden buyuk.
            foreach (Phase p in now.Phases) Assert.That(p.T2T2, Is.EqualTo(0), p.Name);
            Assert.That(now.Phases[2].BreathDistSum / now.Phases[2].GapSum,
                Is.GreaterThan(old.Phases[2].BreathDistSum / old.Phases[2].GapSum), "gec oyunda nefes artmali");
            Assert.That(now.FirstMissing, Is.EqualTo(0));
            Assert.That(now.FirstMax, Is.LessThanOrEqualTo(PowerUpSchedule.FirstBy));
        }
    }
}
