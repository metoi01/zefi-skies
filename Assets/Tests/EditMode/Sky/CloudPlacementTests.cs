using System.Collections.Generic;
using Bendrunner.Sky;
using Bendrunner.Tests.Common;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Sky
{
    /// <summary>
    /// Bulut ic ice gecme duzeltmesinin geometrik kaniti (saf, Unity nesnesi yok): 5 biyom x 4 tohum x 60 zaman ornegi
    /// = 1200 ornek. Her ornekte bulut-bulut (3B ve katman ici ekran), bulut-ada, bulut-dekor yuvasi, bulut-yol koridoru
    /// ve bulut-ufuk nesnesi duzlemi kesisimi sayilir; hepsi 0 olmali. Dunya WorldStreamer'in ada kuralindan (konum,
    /// olcek, gercek ada mesh siniri) ve dekor halkasinin yerlesim araliklarindan benzetilir.
    /// Kamera desenleri: sabit, +-1 m salinim, gercekci serit degisimi (3 sn'de bir; CameraFollow.followX 0,75, one gecme
    /// payi 1,8 m) ve +-4,8 m zikzak. Olcu payi sabit (uretimdeki degerlerden bagimsiz): mutasyonda (Clearance 0 ya da
    /// yakin bulutu kameraya baglama) bu test kirmizi olmali.
    /// </summary>
    public class CloudPlacementTests
    {
        private const float Margin3D = 1.5f;       // m: bulut/kutu arasi en az bos aralik (hedef)
        private const float ScreenMarginTan = 0.006f; // uretimdeki payin yarisi (yeniden dogrulama histerezisi)
        private const int Seeds = 4;
        private const int Samples = 60;
        private const float SampleSeconds = 1.0f;
        private const float Dt = 1f / 60f;
        private const float CameraY = 5.4f;

        public enum Cam { Still, Sway1m, LaneChanges, Zigzag }

        // ---- benzetilen dunya ----

        private sealed class SyntheticWorld : ICloudBlockerSource
        {
            public Vector3 Origin;
            private readonly List<CloudBlocker> _islands = new List<CloudBlocker>();
            private readonly List<CloudBlocker> _ring = new List<CloudBlocker>();
            private readonly int _seed;
            private readonly int _biome;
            private int _nextChunk;
            private int _nextRing;
            private System.Random _ringRng;

            public SyntheticWorld(int seed, int biome)
            {
                _seed = seed;
                _biome = biome;
                _nextChunk = -2;
                _ringRng = new System.Random(seed * 31 + 7);
                _nextRing = -1;
            }

            // Origin ilerledikce ada ve dekor yuvalari WorldStreamer / BiomeDecorRing kurallariyla eklenir.
            public void Stream()
            {
                const float chunkLen = 19f;
                while (_nextChunk * chunkLen < Origin.z + 180f) { AddIslands(_nextChunk); _nextChunk++; }
                _islands.RemoveAll(b => b.Max.z < Origin.z - 40f);
                while (_nextRing * 16.4f < Origin.z + 150f) { AddRing(_nextRing * 16.4f); _nextRing++; }
                _ring.RemoveAll(b => b.Max.z < Origin.z - 40f);
            }

            private void AddIslands(int chunk)
            {
                var rng = new System.Random(unchecked(_seed * 7919 + chunk * 104729));
                int count = rng.Next(0, 3);
                for (int i = 0; i < count; i++)
                {
                    int variant = IslandFactory.FirstVariant(_biome) + rng.Next(0, IslandFactory.VariantsIn(_biome));
                    float side = rng.Next(0, 2) == 0 ? -1f : 1f;
                    float x = side * (10f + (float)rng.NextDouble() * 14f);
                    bool above = rng.NextDouble() < 0.65;
                    float y = above ? 3f + (float)rng.NextDouble() * 11f : -5f - (float)rng.NextDouble() * 8f;
                    float z = chunk * 19f + (float)rng.NextDouble() * 19f;
                    float scale = 1.4f + (float)rng.NextDouble() * 2.2f;
                    Bounds mb = IslandFactory.GetMesh(variant).bounds;
                    Vector3 c = new Vector3(x, y, z) + mb.center * scale;
                    // yel degirmeni kanatlari ve nefes: olcekle orantili pay (WorldCloudBlockers ile ayni)
                    float pad = 0.8f + 0.45f * scale;
                    Vector3 e = mb.extents * scale + new Vector3(pad, pad, pad);
                    _islands.Add(new CloudBlocker { Min = c - e, Max = c + e });
                }
            }

            private void AddRing(float z)
            {
                // BiomeDecorRing: yer dekoru x 7,8..10,2 y -0,35; balon y 3..8 x 5..12 (yaklasik 2,5 m yaricapli)
                if (_ringRng.NextDouble() > 0.7) return;
                float side = _ringRng.NextDouble() < 0.5 ? -1f : 1f;
                bool balloon = _ringRng.NextDouble() < 0.4;
                float x = side * (balloon ? 5f + (float)_ringRng.NextDouble() * 7f : 7.8f + (float)_ringRng.NextDouble() * 2.4f);
                float y = balloon ? 3f + (float)_ringRng.NextDouble() * 5f : -0.35f;
                Vector3 min = new Vector3(x - 2.6f, y - 1f, z - 2.6f);
                Vector3 max = new Vector3(x + 2.6f, y + (balloon ? 3f : 4f), z + 2.6f);
                _ring.Add(new CloudBlocker { Min = min, Max = max });
            }

            public void Collect(List<CloudBlocker> into)
            {
                into.Add(Corridor(Origin.z));
                into.AddRange(_islands);
                into.AddRange(_ring);
            }

            public IReadOnlyList<CloudBlocker> Islands { get { return _islands; } }
            public IReadOnlyList<CloudBlocker> Ring { get { return _ring; } }
        }

        private static CloudBlocker Corridor(float originZ)
        {
            return new CloudBlocker
            {
                Min = new Vector3(-WorldCloudBlockers.CorridorHalfX, WorldCloudBlockers.CorridorMinY, originZ - 30f),
                Max = new Vector3(WorldCloudBlockers.CorridorHalfX, WorldCloudBlockers.CorridorMaxY, originZ + CloudSim.IslandHorizon)
            };
        }

        private struct Report
        {
            public string Why;
            public int Samples, CloudCloud, ScreenSameLayer, Island, Ring, Corridor, Backdrop, Sleeping, Forced, FadeRises;
            public double Seconds;
            public readonly int[] ActiveByLayer;
            public readonly int[] OnScreenByLayer;
            public Report(int _)
            {
                Why = ""; Samples = CloudCloud = ScreenSameLayer = Island = Ring = Corridor = Backdrop = Sleeping = Forced = FadeRises = 0; Seconds = 0;
                ActiveByLayer = new int[3]; OnScreenByLayer = new int[3];
            }
        }

        // Kamera x/z deseni: serit x'i (-4, 0, 4: yol yari genisligi 6) takibi 0,75 + yumusatma, one gecme 0..1,8 m.
        private sealed class CameraRig
        {
            private readonly Cam _mode;
            private readonly System.Random _rng;
            private float _laneX, _x, _lead, _t, _nextChange;

            public CameraRig(Cam mode, int seed) { _mode = mode; _rng = new System.Random(seed); _nextChange = 3f; }

            public float X { get { return _x; } }
            public float Lead { get { return _lead; } }

            public void Step(float dt, float speed)
            {
                _t += dt;
                switch (_mode)
                {
                    case Cam.Still: _x = 0f; _lead = 0f; return;
                    case Cam.Sway1m: _x = Mathf.Sin(_t * 0.78f); _lead = 0f; return;
                    case Cam.LaneChanges:
                        if (_t >= _nextChange) { _laneX = (_rng.Next(0, 3) - 1) * 4f; _nextChange += 3f; }
                        break;
                    case Cam.Zigzag:
                        if (_t >= _nextChange) { _laneX = _laneX >= 0f ? -6.4f : 6.4f; _nextChange += 1.5f; }
                        break;
                }
                // CameraFollow.followX 0,75, yumusatma; one gecme payi hizla (0..1,8 m)
                float targetX = _laneX * 0.75f;
                _x += (targetX - _x) * (1f - Mathf.Exp(-6f * dt));
                _lead += ((Mathf.Clamp01(speed / 30f) * 1.8f) - _lead) * (1f - Mathf.Exp(-4f * dt));
            }
        }

        // frameBestMs (optional, one slot per frame after the 120-frame warm-up): keeps the cheapest Advance time seen for each
        // frame across repeated, identical runs, so the cost test can discard time the OS spent running something else.
        private static Report Run(int biome, int seed, float speedMin, float speedMax, Cam cam = Cam.Sway1m, int samples = Samples, double[] frameBestMs = null)
        {
            var report = new Report(0);
            var world = new SyntheticWorld(seed * 13 + biome, biome);
            var rng = new System.Random(seed * 101 + biome);
            var rig = new CameraRig(cam, seed * 7 + biome);
            double z = 0.0;
            world.Origin = new Vector3(0f, CameraY, 0f);
            world.Stream();
            var sim = new CloudSim(20261129 + seed * 977 + biome * 31);
            sim.AddBlockerSource(world);
            sim.Build(world.Origin);

            double speedPhase = rng.NextDouble() * 6.0;
            long frame = 0;
            var ms99 = new List<double>(samples * 60);
            var prevFade = new float[sim.Clouds.Length];
            var prevRetiring = new bool[sim.Clouds.Length];
            for (int i = 0; i < prevFade.Length; i++) prevFade[i] = sim.Clouds[i].Fade;
            for (int s = 0; s < samples; s++)
            {
                int steps = Mathf.RoundToInt(SampleSeconds / Dt);
                for (int k = 0; k < steps; k++, frame++)
                {
                    float speed = Mathf.Lerp(speedMin, speedMax, (float)(0.5 + 0.5 * System.Math.Sin(speedPhase + frame * 0.002)));
                    z += speed * Dt;
                    rig.Step(Dt, speed);
                    world.Origin = new Vector3(rig.X, CameraY, (float)z + rig.Lead);
                    world.Stream();
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    sim.Advance(Dt, speed, world.Origin);
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (frame > 120) // ilk 2 sn JIT isinmasi sayilmaz
                    {
                        ms99.Add(ms);
                        if (frameBestMs != null && ms < frameBestMs[frame - 121]) frameBestMs[frame - 121] = ms;
                    }
                    for (int i = 0; i < prevFade.Length; i++)
                    {
                        CloudSim.Cloud c = sim.Clouds[i];
                        // solma baslayinca (onceki karede de Retiring) alfa yalniz azalir; solmanin basladigi karede belirme surer
                        if (c.Retiring && prevRetiring[i] && c.Fade > prevFade[i] + 1e-6f) report.FadeRises++;
                        prevFade[i] = c.Fade;
                        prevRetiring[i] = c.Retiring;
                    }
                }
                Measure(sim, world, cam == Cam.Still || cam == Cam.Sway1m, ref report);
            }
            ms99.Sort();
            report.Seconds = ms99.Count > 0 ? ms99[(int)(ms99.Count * 0.99)] : 0.0; // p99 Advance suresi (ms)
            report.Forced = sim.ForcedRespawns;
            report.Why = "blocker " + sim.ForcedByBlocker + " pair " + sim.ForcedByPair;
            return report;
        }

        private static bool OnScreen(CloudSim.Cloud a, float relX)
        {
            // 9:16 dikey: yatay +-0,33 x derinlik; dikey -37..+23 derece (60 derece FOV, 7 derece asagi bakis)
            float u0 = (relX + a.CX - a.HW) / a.Depth, u1 = (relX + a.CX + a.HW) / a.Depth;
            float v0 = (a.Y + a.CY - a.HH) / a.Depth, v1 = (a.Y + a.CY + a.HH) / a.Depth;
            return u1 > -CloudSim.HalfWidthPerDepth && u0 < CloudSim.HalfWidthPerDepth && v1 > -0.754f && v0 < 0.424f;
        }

        private static void Measure(CloudSim sim, SyntheticWorld world, bool stillCamera, ref Report r)
        {
            r.Samples++;
            Vector3 o = world.Origin;
            CloudSim.Cloud[] cl = sim.Clouds;
            for (int i = 0; i < cl.Length; i++)
            {
                CloudSim.Cloud a = cl[i];
                if (!a.Active) { r.Sleeping++; continue; }
                // yogunluk: yerlesmis her bulut (solanlar ve belirenler de gorunur)
                r.ActiveByLayer[a.Layer]++;
                if (OnScreen(a, CloudSim.RelX(a, o.x))) r.OnScreenByLayer[a.Layer]++;
                if (a.Retiring) continue; // solarak yer degistiriyor: kesisim sayilmaz (ForcedRespawns ile sinirlanir)

                // bulut-bulut (3B): z bandi icinde x-y ortusmesi
                for (int j = i + 1; j < cl.Length; j++)
                {
                    CloudSim.Cloud b = cl[j];
                    if (!b.Active || b.Retiring) continue;
                    float gap = Mathf.Max(CloudSim.Layers[a.Layer].DepthGap, CloudSim.Layers[b.Layer].DepthGap) + CloudSim.Thickness(a) + CloudSim.Thickness(b);
                    if (Mathf.Abs(a.Depth - b.Depth) < gap
                        && Mathf.Abs((a.X + a.CX) - (b.X + b.CX)) < a.HW + b.HW + Margin3D
                        && Mathf.Abs((a.Y + a.CY) - (b.Y + b.CY)) < a.HH + b.HH + Margin3D) r.CloudCloud++;

                    // katman ici ekran ayrimi (yakin, orta): sabit kamerada anlik ekran ayak izleri ayri
                    if (stillCamera && a.Layer == b.Layer && CloudSim.Layers[a.Layer].SeparateOnScreen)
                    {
                        float au = (CloudSim.RelX(a, o.x) + a.CX) / a.Depth, bu = (CloudSim.RelX(b, o.x) + b.CX) / b.Depth;
                        float av = (a.Y + a.CY) / a.Depth, bv = (b.Y + b.CY) / b.Depth;
                        if (Mathf.Abs(au - bu) < a.HW / a.Depth + b.HW / b.Depth + ScreenMarginTan
                            && Mathf.Abs(av - bv) < a.HH / a.Depth + b.HH / b.Depth + ScreenMarginTan) r.ScreenSameLayer++;
                    }
                }

                // bulut 3B kutusu (dunya konumu) - dislama kutulari
                Vector3 c = new Vector3(CloudSim.WorldXOf(a, o.x) + a.CX, o.y + a.Y + a.CY, o.z + a.Depth);
                Vector3 half = new Vector3(a.HW, a.HH, CloudSim.Thickness(a));
                r.Island += Count(world.Islands, c, half);
                r.Ring += Count(world.Ring, c, half);
                // yol koridoru: yalniz koridorun z araligindaki (kamera gerisi 30 m .. ada ufku) bulutlar
                r.Corridor += Hits(Corridor(o.z), c, half) ? 1 : 0;

                // ufuk nesnelerinin duzlemi
                if (Mathf.Abs(a.Depth - CloudSim.BackdropDepth) < CloudSim.Thickness(a) + 6f) r.Backdrop++;
            }
        }

        private static bool Hits(CloudBlocker b, Vector3 c, Vector3 half)
        {
            return c.x + half.x + Margin3D > b.Min.x && c.x - half.x - Margin3D < b.Max.x
                && c.y + half.y + Margin3D > b.Min.y && c.y - half.y - Margin3D < b.Max.y
                && c.z + half.z > b.Min.z && c.z - half.z < b.Max.z;
        }

        private static int Count(IReadOnlyList<CloudBlocker> list, Vector3 c, Vector3 half)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (Hits(list[i], c, half)) n++;
            return n;
        }

        // ---- toplama ----

        private static Report Total(int biome, float speedMin, float speedMax, Cam cam = Cam.Sway1m, int seeds = Seeds, int samples = Samples)
        {
            var t = new Report(0);
            for (int seed = 0; seed < seeds; seed++)
            {
                Report r = Run(biome, seed, speedMin, speedMax, cam, samples);
                t.Samples += r.Samples; t.CloudCloud += r.CloudCloud; t.ScreenSameLayer += r.ScreenSameLayer;
                t.Island += r.Island; t.Ring += r.Ring; t.Corridor += r.Corridor; t.Backdrop += r.Backdrop; t.Sleeping += r.Sleeping; t.Forced += r.Forced; t.FadeRises += r.FadeRises;
                t.Seconds = System.Math.Max(t.Seconds, r.Seconds);
                for (int l = 0; l < 3; l++) { t.ActiveByLayer[l] += r.ActiveByLayer[l]; t.OnScreenByLayer[l] += r.OnScreenByLayer[l]; }
            }
            return t;
        }

        private static int Bad(Report r) { return r.CloudCloud + r.ScreenSameLayer + r.Island + r.Ring + r.Corridor + r.Backdrop; }

        private static string Describe(int biome, Report r)
        {
            return "biyom " + biome + " ornek " + r.Samples + ": bulut-bulut " + r.CloudCloud + ", ekran(katman ici) " + r.ScreenSameLayer
                + ", ada " + r.Island + ", dekor " + r.Ring + ", koridor " + r.Corridor + ", ufuk duzlemi " + r.Backdrop + ", bekleyen " + r.Sleeping
                + ", zorunlu yeniden yerlesim " + r.Forced + " (" + r.Why + ")";
        }

        // ---- testler ----

        [Test]
        public void FiveBiomes_Over200Samples_HaveZeroCloudIntersections([Values(0, 1, 2, 3, 4)] int biome)
        {
            Report r = Total(biome, 8f, 30f, Cam.Still);
            Report sway = Total(biome, 8f, 30f, Cam.Sway1m);
            Assert.AreEqual(0, sway.CloudCloud + sway.Island + sway.Ring + sway.Corridor + sway.Backdrop + sway.Forced, "+-1 m salinimli kamera: " + Describe(biome, sway));
            Assert.GreaterOrEqual(r.Samples, 200, "en az 200 tohum/zaman ornegi");
            Assert.AreEqual(0, r.CloudCloud, "bulut-bulut 3B kesisim: " + Describe(biome, r));
            Assert.AreEqual(0, r.ScreenSameLayer, "katman ici ekran ust uste binme: " + Describe(biome, r));
            Assert.AreEqual(0, r.Island, "bulut-ada kesisim: " + Describe(biome, r));
            Assert.AreEqual(0, r.Ring, "bulut-dekor yuvasi kesisim: " + Describe(biome, r));
            Assert.AreEqual(0, r.Corridor, "bulut-yol koridoru kesisim: " + Describe(biome, r));
            Assert.AreEqual(0, r.Backdrop, "bulut ufuk nesnesi duzleminde: " + Describe(biome, r));
            Assert.AreEqual(0, r.Forced, "kurallar tek basina yetmeli, calisma zamani yeniden yerlestirme gerekmemeli: " + Describe(biome, r));
        }

        [Test]
        public void SlowAndFastRuns_AlsoHaveZeroIntersections()
        {
            for (int biome = 0; biome < 5; biome++)
            {
                Report slow = Total(biome, 0f, 6f, Cam.Still);
                Report fast = Total(biome, 25f, 40f, Cam.Still);
                Assert.AreEqual(0, Bad(slow), "yavas: " + Describe(biome, slow));
                Assert.AreEqual(0, Bad(fast), "hizli: " + Describe(biome, fast));
            }
        }

        // E2: gercek kamera (serit degisimi: CameraFollow.followX 0,75 ve one gecme payi) altinda kesisim 0 ve bulutlar
        // aniden yer degistirmez: zorunlu yeniden yerlestirme saniyede <= 0,03 (onceki +-1 m salinim degeri).
        [Test]
        public void RealisticLaneChanges_NoIntersections_AndNoSuddenRespawns([Values(Cam.LaneChanges, Cam.Zigzag)] Cam cam)
        {
            int forced = 0, fadeRises = 0;
            double seconds = 0.0;
            for (int biome = 0; biome < 5; biome++)
            {
                Report r = Total(biome, 8f, 30f, cam, 4, 60);
                seconds += r.Samples * SampleSeconds;
                forced += r.Forced;
                fadeRises += r.FadeRises;
                Assert.AreEqual(0, r.CloudCloud + r.Island + r.Ring + r.Corridor + r.Backdrop, cam + " " + Describe(biome, r));
            }
            Assert.AreEqual(0, fadeRises, cam + ": solarken alfa yukseldi (yay hizi): solma tek yonlu olmali");
            Assert.LessOrEqual(forced / seconds, 0.03, cam + ": zorunlu yeniden yerlestirme sayisi " + forced + " / " + seconds + " sn");
        }

        [Test]
        public void Sky_StaysPopulated_NotEmptiedByTheRules()
        {
            // Kurallar gokyuzunu bosaltmamali: her katmanda bulutlarin cogu gorunur (bekleyen az).
            for (int biome = 0; biome < 5; biome++)
            {
                Report r = Total(biome, 8f, 30f);
                for (int layer = 0; layer < 3; layer++)
                {
                    float share = r.ActiveByLayer[layer] / (float)(r.Samples * CloudSim.Layers[layer].Count);
                    Assert.GreaterOrEqual(share, 0.85f, "biyom " + biome + " katman " + layer + " etkin pay " + share);
                }
            }
        }

        // Eski (kuralsiz) yerlesimin ekrana kesisen bulut sayisi: sanat yoğunlugu referansi. Eski kod: bagimsiz rastgele
        // yerlesim, orta/uzak katman eski derinlikte (70-140, 150-260 m), yakin katman kameraya bagli.
        private static float[] BaselineOnScreen(int seed, float speed, int samples)
        {
            var layers = new[]
            {
                new { Count = 4, DMin = 150f, DMax = 260f, Y0 = -4f,  Y1 = 22f, W = 75f, Drift = 0.5f, L0 = 0f,   L1 = 1.1f, Out = false, EnvX = 1f,   Pool = CloudField.FarPool },
                new { Count = 6, DMin = 70f,  DMax = 140f, Y0 = -6f,  Y1 = 32f, W = 32f, Drift = 1.0f, L0 = 0f,   L1 = 1.2f, Out = false, EnvX = 1.1f, Pool = CloudField.MidPool },
                new { Count = 10, DMin = 3f,  DMax = 48f,  Y0 = -10f, Y1 = 3f,  W = 6f,  Drift = 0.6f, L0 = 0.5f, L1 = 1.7f, Out = true,  EnvX = 1.4f, Pool = CloudField.NearPool }
            };
            float[] par = CloudSim.Parallax;
            var rng = new SkyRng(seed);
            var sumOn = new float[3];
            var cloud = new List<float[]>(); // layer, x, y, depth, hw, hh, cx, cy
            System.Action<int, float[], float> spawn = (l, c, depthOverride) =>
            {
                var cfg = layers[l];
                int shape = cfg.Pool[rng.Range(0, cfg.Pool.Length)];
                float scale = rng.Range(0.8f, 1.25f);
                bool flip = rng.Next01() < 0.5f;
                float spawnMin = l == 2 ? 30f : cfg.DMin;
                float depth = depthOverride >= 0f ? depthOverride : rng.Range(spawnMin, cfg.DMax);
                float half = depth * 0.33f;
                float x = cfg.L0 > 0f ? (rng.Next01() < 0.5f ? -1f : 1f) * rng.Range(cfg.L0, cfg.L1) * half : rng.Range(-cfg.L1, cfg.L1) * half;
                float y = rng.Range(cfg.Y0, cfg.Y1);
                Vector4 e = CloudAtlas.ShapeExtent(shape);
                float w = cfg.W * scale, h = w * 0.5f;
                float x0 = flip ? 1f - e.y : e.x, x1 = flip ? 1f - e.x : e.y;
                c[0] = l; c[1] = x; c[2] = y; c[3] = depth; c[4] = (x1 - x0) * 0.5f * w * cfg.EnvX; c[5] = (e.w - e.z) * 0.5f * h;
                c[6] = ((x0 + x1) * 0.5f - 0.5f) * w * cfg.EnvX; c[7] = ((e.z + e.w) * 0.5f - 0.5f) * h; c[8] = scale;
            };
            for (int l = 0; l < 3; l++)
                for (int i = 0; i < layers[l].Count; i++)
                {
                    var c = new float[9];
                    spawn(l, c, Mathf.Lerp(layers[l].DMin, layers[l].DMax, (i + rng.Next01()) / layers[l].Count));
                    cloud.Add(c);
                }
            int frames = Mathf.RoundToInt(SampleSeconds / Dt);
            for (int s = 0; s < samples; s++)
            {
                for (int k = 0; k < frames; k++)
                    foreach (float[] c in cloud)
                    {
                        int l = (int)c[0];
                        var cfg = layers[l];
                        c[3] -= speed * par[l] * Dt;
                        c[1] += (cfg.Out ? (c[1] >= 0f ? 1f : -1f) : 1f) * cfg.Drift * Dt;
                        float limit = c[3] * 0.33f + 0.62f * cfg.W * c[8] + 1f;
                        if (c[3] < cfg.DMin) spawn(l, c, -1f);
                        else if (Mathf.Abs(c[1]) > limit)
                        {
                            if (cfg.Out) spawn(l, c, -1f);
                            else { float d = c[3]; spawn(l, c, d); c[1] = -(d * 0.33f + 0.6f * cfg.W * c[8]); }
                        }
                    }
                foreach (float[] c in cloud)
                {
                    float u0 = (c[1] + c[6] - c[4]) / c[3], u1 = (c[1] + c[6] + c[4]) / c[3];
                    float v0 = (c[2] + c[7] - c[5]) / c[3], v1 = (c[2] + c[7] + c[5]) / c[3];
                    if (u1 > -0.33f && u0 < 0.33f && v1 > -0.754f && v0 < 0.424f) sumOn[(int)c[0]] += 1f;
                }
            }
            for (int l = 0; l < 3; l++) sumOn[l] /= samples;
            return sumOn;
        }

        // C1: gokyuzu yogunlugu (ekranla kesisen bulut) eski yerlesimin >= %85'i; yakin katmanda >= 6.
        [Test]
        public void SkyDensity_StaysCloseToOldPlacement()
        {
            var old = new float[3];
            int n = 0;
            for (int seed = 1; seed <= 8; seed++) { float[] b = BaselineOnScreen(seed, 14f, Samples); for (int l = 0; l < 3; l++) old[l] += b[l]; n++; }
            for (int l = 0; l < 3; l++) old[l] /= n;

            var now = new float[3];
            float total = 0f;
            for (int biome = 0; biome < 5; biome++)
            {
                Report r = Total(biome, 8f, 30f);
                for (int l = 0; l < 3; l++) now[l] += r.OnScreenByLayer[l] / (float)r.Samples / 5f;
            }
            for (int l = 0; l < 3; l++) total += now[l];
            float oldTotal = old[0] + old[1] + old[2];
            Debug.Log("[CLOUD-DENSITY] eski ekranda: uzak " + old[0].ToString("0.0") + " orta " + old[1].ToString("0.0") + " yakin " + old[2].ToString("0.0")
                + " toplam " + oldTotal.ToString("0.0") + " | yeni: uzak " + now[0].ToString("0.0") + " orta " + now[1].ToString("0.0")
                + " yakin " + now[2].ToString("0.0") + " toplam " + total.ToString("0.0"));
            Assert.GreaterOrEqual(total, 0.85f * oldTotal, "toplam yogunluk eski " + oldTotal + " yeni " + total);
            Assert.GreaterOrEqual(now[CloudSim.LayerNear], 6f, "ekranla kesisen yakin bulut sayisi " + now[CloudSim.LayerNear]);
        }

        // E2 kaniti: kamerayla giden yakin bulut icin 8 m'lik kamera payi yakin katmani yok eder; dunyada sabit x korur.
        [Test]
        public void WorldAnchoredNearClouds_KeepMoreCloudsOnScreen_ThanFollowingCameraWithSwayAllowance()
        {
            Report anchored = Total(2, 8f, 30f, Cam.LaneChanges, 4, 60);
            CloudSim.NearFollowsCamera = true;
            Report following;
            try { following = Total(2, 8f, 30f, Cam.LaneChanges, 4, 60); }
            finally { CloudSim.NearFollowsCamera = false; }
            float a = anchored.OnScreenByLayer[CloudSim.LayerNear] / (float)anchored.Samples;
            float f = following.OnScreenByLayer[CloudSim.LayerNear] / (float)following.Samples;
            Debug.Log("[CLOUD-SWAY] ekrandaki yakin bulut: dunyada sabit " + a.ToString("0.0") + ", kamerayla + 8 m pay " + f.ToString("0.0")
                + "; zorunlu yeniden yerlestirme " + anchored.Forced + " / " + following.Forced);
            Assert.Greater(a, f, "dunyada sabit yakin bulut, 8 m paylı kamera bagli yakin buluttan fazla gorunmeli");
        }

        // Kamera x'i cok kayinca yakin bulut yerinde kalir (dunya ile birlikte), uzak katman kamerayla gider.
        [Test]
        public void NearCloudsStayInWorld_WhenCameraMovesSideways_FarMidFollow()
        {
            var sim = new CloudSim(5);
            sim.Build(new Vector3(0f, CameraY, 0f));
            CloudSim.Cloud near = sim.Clouds[CloudSim.FarCount + CloudSim.MidCount];
            CloudSim.Cloud mid = sim.Clouds[CloudSim.FarCount];
            float nearWorld0 = CloudSim.WorldXOf(near, 0f), midWorld0 = CloudSim.WorldXOf(mid, 0f);
            Assert.AreEqual(nearWorld0, CloudSim.WorldXOf(near, 5f), 1e-4f, "yakin bulut dunya x'i kameradan bagimsiz");
            Assert.AreEqual(midWorld0 + 5f, CloudSim.WorldXOf(mid, 5f), 1e-4f, "orta bulut kamerayla gider");
        }

        // E2 (c): kural ihlali yapan bulut aniden yok olmaz: yayla solar, yeni yerinde yayla belirir; reduced-motion'da aninda.
        [Test]
        public void ForcedRespawn_FadesOutAndInWithSpring_AndIsInstantWhenReduced()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                bool instant = pass == 1;
                var world = new SyntheticWorld(3, 2);
                world.Origin = new Vector3(0f, CameraY, 0f);
                world.Stream();
                var sim = new CloudSim(11);
                sim.Build(world.Origin);
                sim.AddBlockerSource(world);
                // Ekranda gorunen bir yakin bulutun tam uzerine ada koy: dunya degisti (gorunmeyen bulut solmadan yer degistirir).
                CloudSim.Cloud c = null;
                for (int w = 0; w < 1200 && c == null; w++)
                {
                    sim.Advance(Dt, 5f, world.Origin);
                    for (int q = CloudSim.FarCount + CloudSim.MidCount; q < sim.Clouds.Length; q++)
                        if (sim.Clouds[q].Active && sim.Clouds[q].Fade > 0.99f && CloudSim.IsOnScreen(sim.Clouds[q], 0f)) { c = sim.Clouds[q]; break; }
                }
                Assert.IsNotNull(c, "kontrol: ekranda bir yakin bulut bulundu");
                float cx = CloudSim.WorldXOf(c, 0f) + c.CX, cy = CameraY + c.Y + c.CY, cz = c.Depth;
                var island = new CloudBlocker { Min = new Vector3(cx - 2f, cy - 2f, cz - 3f), Max = new Vector3(cx + 2f, cy + 2f, cz + 3f) };
                var extra = new FixedSource(island);
                sim.AddBlockerSource(extra);
                sim.RefreshBlockers();

                float minFade = 1f;
                bool sawFadeOut = false, sawGone = false;
                float lastFade = 1f;
                bool monotoneOut = true;
                int gen0 = c.Generation;
                for (int f = 0; f < 600 && c.Generation == gen0 || (f < 600 && c.Fade < 0.99f); f++)
                {
                    if (instant) sim.Maintain(Dt, world.Origin, true); else sim.Advance(Dt, 0f, world.Origin);
                    minFade = Mathf.Min(minFade, c.Fade);
                    if (c.Retiring && c.Fade < 0.95f) { sawFadeOut = true; if (c.Fade > lastFade + 1e-4f) monotoneOut = false; }
                    if (!c.Active) sawGone = true;
                    lastFade = c.Fade;
                }
                Assert.AreNotEqual(gen0, c.Generation, "ihlal eden bulut yeniden yerlesmeli (instant " + instant + ")");
                if (instant)
                {
                    Assert.IsFalse(sawFadeOut, "reduced-motion: solma yok");
                    Assert.AreEqual(1f, c.Fade, 1e-4f);
                }
                else
                {
                    Assert.IsTrue(sawFadeOut, "bulut yayla solmali");
                    Assert.IsTrue(monotoneOut, "solma tek yonlu (yay asimsiz azalir)");
                    Assert.Less(minFade, 0.2f, "tam solmali");
                    Assert.IsTrue(sawGone, "solunca yeniden yerlesene dek gizli");
                    Assert.AreEqual(1f, c.Fade, 0.02f, "yeni yerinde yayla tam belirmeli");
                }
            }
        }

        private sealed class FixedSource : ICloudBlockerSource
        {
            private readonly CloudBlocker _b;
            public FixedSource(CloudBlocker b) { _b = b; }
            public void Collect(List<CloudBlocker> into) { into.Add(_b); }
        }

        // C2: placement and validation cost is spread across frames. Wall clock is load sensitive (one busy run saw a single
        // p99 of 1.7 ms), and a p99 is exactly the statistic a descheduled thread spoils. Each run is deterministic, so it is
        // replayed 3 times and every frame keeps its CHEAPEST time (time the OS spent on another process shows up in one
        // replay, not in all three); the p99 is taken over those per-frame minimums. The 10 runs (5 biomes x 2 seeds) each
        // yield such a p99 and the MEDIAN of them is judged: a real slowdown moves every replay of every run, noise does not.
        // Measured on the Mono editor: the worst single p99 was 0.12-0.14 ms on an idle machine. The budget 0.5 ms is ~4x that
        // (3% of a 16.6 ms frame); it is wider than the 3x of the mean-cost tests because p99 is a tail statistic.
        private const double AdvanceP99BudgetMs = 0.5;
        private const int AdvanceReplays = 3;

        [Test]
        public void Advance_P99FrameCost_StaysWithinBudget()
        {
            const int Sampled = 30;
            var p99 = new List<double>();
            for (int biome = 0; biome < 5; biome++)
                for (int seed = 0; seed < 2; seed++)
                {
                    var best = new double[Sampled * Mathf.RoundToInt(SampleSeconds / Dt)];
                    for (int i = 0; i < best.Length; i++) best[i] = double.MaxValue;
                    for (int replay = 0; replay < AdvanceReplays; replay++) Run(biome, seed, 8f, 30f, Cam.LaneChanges, Sampled, best);
                    var costs = new List<double>(best.Length);
                    foreach (double ms in best) if (ms != double.MaxValue) costs.Add(ms); // the last 121 slots are never filled: warm-up frames are not stored, so slot 0 is frame 121
                    costs.Sort();
                    p99.Add(costs[(int)(costs.Count * 0.99)]);
                }
            double median = TimingProbe.Median(p99);
            Debug.Log("[CLOUD-COST] p99 Advance (ms): median " + median.ToString("0.000") + ", worst " + System.Linq.Enumerable.Max(p99).ToString("0.000"));
            Assert.Less(median, AdvanceP99BudgetMs, "median p99 Advance " + median + " ms");
        }

        // Hareketsiz bakimda (ReducedMotion) yer bulamayan bulut her karede 24 aday denemez: 0,2 sn'de bir dener.
        [Test]
        public void InstantMaintain_BacksOff_ForCloudsThatCannotBePlaced()
        {
            var sim = new CloudSim(21);
            sim.AddBlockerSource(new FixedSource(new CloudBlocker { Min = new Vector3(-1e5f, -1e5f, -1e5f), Max = new Vector3(1e5f, 1e5f, 1e5f) }));
            sim.Build(new Vector3(0f, CameraY, 0f)); // her sey engelli: hicbir bulut yerlesemez
            Assert.AreEqual(CloudSim.MaxClouds, sim.SleepingCount, "kontrol: hicbiri yerlesemedi");
            int rejected0 = sim.RejectedCandidates;
            const int frames = 600; // 10 sn
            for (int f = 0; f < frames; f++) sim.Maintain(Dt, new Vector3(0f, CameraY, 0f), true);
            int attempts = sim.RejectedCandidates - rejected0;
            double seconds = frames * Dt;
            double perCloudSecond = attempts / (double)CloudSim.MaxClouds / seconds;
            double allowed = 24 / 0.2 * 1.1; // hedef: bekleyen bulut basina 0,2 sn'de en cok 24 aday (uretim sabitlerinden bagimsiz)
            Assert.LessOrEqual(perCloudSecond, allowed, "bekleyen bulut basina saniyede " + perCloudSecond + " aday (karede 24 olsaydi " + (24 * 60) + ")");
            Assert.Greater(attempts, 0, "yine de denenir");
        }

        // Dogal yeniden dogusta (derinlik ya da yan cikis) bulut sert kaybolmaz: alfa yayla, kare basina kucuk adimlarla
        // 0'a iner; reduced-motion'da aninda.
        [Test]
        public void NaturalRespawn_FadesOutWithSpring_NotInOneFrame()
        {
            var sim = new CloudSim(17);
            Vector3 o = new Vector3(0f, CameraY, 0f);
            sim.Build(o);
            var prev = new float[sim.Clouds.Length];
            var wasOnScreen = new bool[sim.Clouds.Length];
            for (int i = 0; i < prev.Length; i++) prev[i] = sim.Clouds[i].Fade;
            int events = 0;
            float maxDrop = 0f;
            for (int f = 0; f < 6000; f++)
            {
                o.z += 20f * Dt;
                sim.Advance(Dt, 20f, o);
                for (int i = 0; i < prev.Length; i++)
                {
                    CloudSim.Cloud c = sim.Clouds[i];
                    if (c.Retiring)
                    {
                        if (prev[i] > 0.99f) events++;
                        maxDrop = Mathf.Max(maxDrop, prev[i] - c.Fade);
                    }
                    else if (prev[i] > 0.99f && (!c.Active || c.Pending) && wasOnScreen[i]) maxDrop = 1f; // ekrandayken solmadan yok oldu
                    prev[i] = c.Fade;
                    wasOnScreen[i] = c.Active && CloudSim.IsOnScreen(c, o.x, -0.03f); // belirgin sekilde ekranda
                }
            }
            Assert.AreEqual(0, sim.ForcedRespawns, "dogal sarma: kural ihlali yok");
            Assert.Greater(events, 5, "kontrol: dogal yeniden dogus yasandi");
            Assert.Less(maxDrop, 0.25f, "alfa tek kareden buyuk sicramamali (en buyuk kare dususu " + maxDrop + ")");

            // reduced-motion: aninda
            var sim2 = new CloudSim(17);
            Vector3 o2 = new Vector3(0f, CameraY, 0f);
            sim2.Build(o2);
            CloudSim.Cloud c0 = sim2.Clouds[CloudSim.FarCount + CloudSim.MidCount + 1];
            c0.Depth = 1f; // dogal cikis (DepthMin 3 altinda)
            sim2.Maintain(Dt, o2, true);
            Assert.IsFalse(c0.Retiring, "reduced-motion: solma yok");
        }

        [Test]
        public void Layers_AreDisjointDepthBands_AndOutsideIslandStreamAndBackdrop()
        {
            CloudLayerSpec far = CloudSim.Layers[CloudSim.LayerFar], mid = CloudSim.Layers[CloudSim.LayerMid], near = CloudSim.Layers[CloudSim.LayerNear];
            Assert.Less(near.DepthMax, mid.DepthMin);
            Assert.Less(mid.DepthMax, far.DepthMin);
            Assert.Greater(mid.DepthMin, CloudSim.IslandHorizon, "orta katman ada akisinin otesinde: ada duzlemi hic kesmez");
            Assert.Greater(far.DepthMin, CloudSim.IslandHorizon);
            Assert.Less(mid.DepthMax + mid.DepthGap, CloudSim.BackdropDepth, "orta katman ufuk nesnesi duzleminin onunde");
            Assert.Greater(far.DepthMin - far.DepthGap, CloudSim.BackdropDepth, "uzak katman ufuk nesnesi duzleminin gerisinde");
            Assert.Less(far.DepthMax, 400f, "kamera uzak kirpmasinin icinde");
        }

        // C4: IslandHorizon WorldStreamer'dan turetilir; WorldStreamer'in AheadCount'u degisirse bu test kirilir.
        [Test]
        public void IslandHorizon_MatchesWorldStreamerReach()
        {
            var go = new GameObject("HorizonProbe");
            try
            {
                var ws = go.AddComponent<WorldStreamer>();
                Assert.AreEqual(CloudSim.WorldAheadCount, ws.AheadCount, "WorldStreamer.AheadCount degisti: CloudSim.WorldAheadCount'u guncelle");
                float reach = (ws.AheadCount + 1) * Bendrunner.Core.Chunks.PassabilityTuning.DefaultChunkLength
                    + 3f * Bendrunner.Core.Chunks.PassabilityTuning.DefaultChunkLength;
                Assert.GreaterOrEqual(CloudSim.IslandHorizon, reach, "ada akisinin en uzagi (ilk parca + 7 x 19 + uzun son parca)");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Footprints_AreTightSilhouettes_InsideTheQuad()
        {
            for (int s = 0; s < CloudAtlas.ShapeCount; s++)
            {
                Vector4 e = CloudAtlas.ShapeExtent(s);
                Assert.That(e.x, Is.InRange(0f, 0.45f), "sekil " + s);
                Assert.That(e.y, Is.InRange(0.5f, 1f), "sekil " + s);
                Assert.Less(e.x, e.y);
                Assert.Less(e.z, e.w);
                Assert.LessOrEqual(e.w, 1f);
            }
        }

        [Test]
        public void Clouds_Respawn_AndKeepFlowing()
        {
            // Bulutlar akar: yeniden dogus olur (kurallar akisi dondurmaz).
            var sim = new CloudSim(7);
            sim.Build(Vector3.zero);
            for (int step = 0; step < 4000; step++) sim.Advance(Dt, 20f, new Vector3(0f, CameraY, step * 20f * Dt));
            Assert.Greater(sim.Clouds[0].Generation + sim.Clouds[10].Generation, 2, "yeniden dogus oldu");
        }
    }
}
