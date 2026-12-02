using System.Collections;
using System.IO;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using Object = UnityEngine.Object;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>PlayMode icin sahte parca kaynagi (kendi ChunkMeta/ChunkObstacle'imiz).</summary>
    internal static class SkyChunks
    {
        public static ChunkMeta DropChunk(int biome, params int[] lanes)
        {
            var obs = new System.Collections.Generic.List<ChunkObstacle>();
            for (int i = 0; i < lanes.Length; i++)
                obs.Add(new ChunkObstacle(lanes[i], 5f, 5f + PassabilityTuning.DropDepth, ObstacleKind.Drop, lanes[i], ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed));
            return new ChunkMeta("T_Drop", 19f, obs, 1, biome, 3, null, "T_Drop");
        }

        public static ChunkMeta Empty(int biome, float length = 19f)
        {
            return new ChunkMeta("T_Empty", length, new ChunkObstacle[0], 0, biome, 1, null, "T_Empty");
        }
    }

    /// <summary>Level sahnesinde gokyuzu senaryosu: oyuncu donuk (CharacterController kapali), sanal z elle surulur.</summary>
    internal sealed class LevelSky
    {
        public GameWiring W;
        public Transform Player;
        public SkyDropDirector Dir;
        public float Z;
        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        public IEnumerator Open(int seed)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            W = FindWiring();
            UseMemorySave(W.Ui);
            yield return Frames(30);
            W.enabled = false;
            if (W.Shield != null) W.Shield.gameObject.SetActive(false);
            if (W.Fever != null) W.Fever.enabled = false;
            W.Sky.Fever01 = 0f;
            W.Clouds.Fever01 = 0f;
            W.Player.enabled = false;
            Player = W.Player.player.transform;
            Player.GetComponent<CharacterController>().enabled = false;
            Dir = new GameObject("SkyDrop").AddComponent<SkyDropDirector>();
            Dir.Begin(Player, seed);
        }

        public void Close()
        {
            Time.captureDeltaTime = 0f;
            if (Dir != null) Object.Destroy(Dir.gameObject);
        }

        /// <summary>Oyuncuyu z'ye isinlar ve tema mesafesini ayarlar (dunya akisi o noktadan kurulur).</summary>
        public void GoTo(float z, float themeDistance)
        {
            Z = z;
            Player.position = new Vector3(0f, Player.position.y, z);
            W.Theme.Distance = themeDistance;
        }

        /// <summary>Bir kare: sanal z ilerler, oyuncu oraya tasinir, eski kitaplik engelleri gizlenir, gokyuzu Tick'lenir.</summary>
        public void Tick(float speed)
        {
            Z += speed * Dt;
            Player.position = new Vector3(0f, Player.position.y, Z);
            HideWorldObstacles();
            Dir.Tick(Z, speed, Dt);
        }

        public void HideWorldObstacles()
        {
            foreach (WorldStreamer.ActiveChunk c in W.World.ActiveChunks)
            {
                foreach (GameObject o in c.Obstacles)
                {
                    Renderer r = o.GetComponent<Renderer>();
                    if (r != null && r.enabled) r.enabled = false;
                    Collider col = o.GetComponent<Collider>();
                    if (col != null && col.enabled) col.enabled = false;
                }
                // Kare okunurlugu: eski dunya coin'leri (Pufo seridinde yigilir) tehlikeyi/hediyeyi kapatmasin.
                foreach (GameObject coin in c.Coins)
                {
                    Renderer cr = coin.GetComponent<Renderer>();
                    if (cr != null && cr.enabled) cr.enabled = false;
                }
            }
        }

        public static ChunkMeta GiftChunk(int biome)
        {
            // Serit 1 ve 2'ye cikis penceresinde Block: yalniz serit 0 guvenli -> hediye solda.
            var obs = new System.Collections.Generic.List<ChunkObstacle>
            {
                new ChunkObstacle(1, 15f, 16.5f, ObstacleKind.Block),
                new ChunkObstacle(2, 15f, 16.5f, ObstacleKind.Block)
            };
            return new ChunkMeta("T_GiftChunk", 19f, obs, 1, biome, 3, null, "T_GiftChunk");
        }

        public static ChunkMeta DropChunk(int biome, int lane)
        {
            var obs = new System.Collections.Generic.List<ChunkObstacle>
            {
                new ChunkObstacle(lane, 5f, 5f + PassabilityTuning.DropDepth, ObstacleKind.Drop, lane, ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed)
            };
            return new ChunkMeta("T_DropChunk", 19f, obs, 1, biome, 3, null, "T_DropChunk");
        }

        /// <summary>
        /// Senaryo: A (serit 0) duserken halkasiyla, B'nin tasiyicisi kargo + iple yaklasiyor (henuz birakmadi), hediye kutusu
        /// acik. Hiz 12 m/sn. Hepsi ayni anda etkin olunca doner; olmazsa -1.
        /// </summary>
        public IEnumerator BuildCarrying(int biome, System.Action<int> done)
        {
            Dir.Reset();
            float z0 = Z;
            Dir.OnChunkSpawned(Whole(biome), z0 - 100f);
            float za = z0 + 45f;
            float zb = za + 32f;
            Dir.OnChunkSpawned(DropChunk(biome, 0), za - 5f);
            Dir.OnChunkSpawned(DropChunk(biome, 2), zb - 5f);
            bool giftOpened = false;
            for (int i = 0; i < 900; i++)
            {
                Tick(12f);
                if (!giftOpened && Dir.FallingDrops >= 1) { Dir.Gift.Begin(WorldLayout.LaneX(1), za + 6f); giftOpened = true; }
                if (giftOpened && Dir.Gift.InUse) Dir.Gift.Step(Dt, false);
                yield return null;
                bool carrying = false;
                for (int f = 0; f < SkyDropDirector.MaxFlyers; f++)
                    if (Dir.FlyerAt(f).Carrying && Dir.FlyerAt(f).CargoVisible && Dir.FlyerAt(f).TetherVisible) carrying = true;
                if (carrying && Dir.FallingDrops >= 1 && Dir.ActiveTelegraphs >= 1 && Dir.ActiveGifts == 1 && Dir.ActiveFlyers == 2)
                {
                    done(i);
                    yield break;
                }
            }
            done(-1);
        }

        public static ChunkMeta Whole(int biome)
        {
            return new ChunkMeta("T_Whole", 100000f, new ChunkObstacle[0], 0, biome, 1, null, "T_Whole");
        }

        /// <summary>
        /// Senaryo: A (serit 0) yerde, B (serit 2) duserken halkasiyla, hediye (serit 0) iniyor, iki ucan. Hiz 12 m/sn.
        /// Dort grup ayni anda etkin olunca doner (kare sayisi); olmazsa -1.
        /// </summary>
        public IEnumerator BuildAllFour(int biome, System.Action<int> done)
        {
            Dir.Reset();
            float z0 = Z;
            Dir.OnChunkSpawned(Whole(biome), z0 - 100f);
            float za = z0 + 45f;
            float zb = za + 19f;
            float zg = zb + 4.6f;
            Dir.OnChunkSpawned(DropChunk(biome, 0), za - 5f);
            Dir.OnChunkSpawned(DropChunk(biome, 2), zb - 5f);
            // GUNCELLENDI (2026-11-30): iki Drop'un tasiyicilari iki ucani tutar ve gorunur ucan artik calinmaz; ucuncu bir
            // tasiyici (hediye) bu sikistirilmis senaryoda olamaz. Draw call olcumu icin hediye kutusu dogrudan acilir (gorunum ayni).
            bool giftOpened = false;
            for (int i = 0; i < 900; i++)
            {
                Tick(12f);
                if (!giftOpened && Dir.FallingDrops >= 1) { Dir.Gift.Begin(WorldLayout.LaneX(0), zg); giftOpened = true; }
                if (giftOpened && Dir.Gift.InUse) Dir.Gift.Step(Dt, false);
                yield return null;
                if (Dir.ActiveDrops == 2 && Dir.ActiveTelegraphs >= 1 && Dir.ActiveGifts == 1 && Dir.ActiveFlyers == 2 && Dir.FallingDrops >= 1)
                {
                    done(i);
                    yield break;
                }
            }
            done(-1);
        }
    }

    public class SkyDropPlayTests
    {
        private static byte[] _sink;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            MotionSettings.ResetCache();
            yield return UnloadAll();
        }

        // ---------------------------------------------------------------- gercek fizik

        [UnityTest]
        public IEnumerator Physics_CharacterController_PicksGiftOnce_BurstsInkBalloon()
        {
            MotionSettings.Set(false, persist: false);
            Time.captureDeltaTime = 1f / 60f; // her kare 1/60 sn: fizik adimi kareyle uyumlu
            var root = new GameObject("PhysRoot");
            var player = new GameObject("PhysPlayer");
            var cc = player.AddComponent<CharacterController>();
            cc.height = 2f; cc.radius = 0.5f; cc.center = new Vector3(0f, 1f, 0f);
            var dir = root.AddComponent<SkyDropDirector>();
            // Hediye icerigi ne olursa olsun olay bir kez gelir; guclendirici cikarsa mevcut yol kullanilir.
            dir.Begin(player.transform, 3);
            int opened = 0;
            dir.GiftOpened += c => opened++;

            // --- hediye ---
            float v = 12f, z = 150f;
            dir.OnChunkSpawned(SkyChunks.Empty(3, 100000f), 0f);
            dir.OnChunkSpawned(SkyChunks.Empty(3), 200f, new ChunkEvents { Gift = true });
            int guard = 0;
            while (!dir.Gift.InUse && guard++ < 4000) { z += v / 60f; dir.Tick(z, v, 1f / 60f); }
            Assert.IsTrue(dir.Gift.InUse);
            for (int i = 0; i < 60 * 9; i++) dir.Tick(z, 0f, 1f / 60f);
            Assert.IsTrue(dir.Gift.Hovering);
            Vector3 crate = dir.Gift.transform.position;
            // Oyuncu hediyenin icine girer (trigger ortusmesi: CC yerinde kalir, fizik adimi olayi uretir).
            cc.enabled = false;
            player.transform.position = new Vector3(crate.x, 0f, crate.z - 0.4f);
            cc.enabled = true;
            for (int i = 0; i < 20 && dir.GiftOpenCount == 0; i++)
            {
                cc.Move(new Vector3(0f, 0f, 0.01f));
                yield return null;
            }
            Assert.AreEqual(1, dir.GiftOpenCount, "CharacterController hediyeyi alir (trigger)");
            Assert.AreEqual(1, opened);
            for (int i = 0; i < 20; i++) { cc.Move(new Vector3(0f, 0f, 0.01f)); yield return null; }
            Assert.AreEqual(1, dir.GiftOpenCount, "bir kez");
            Assert.AreEqual(1, opened);

            // --- murekkep balonu ---
            dir.Reset();
            dir.OnChunkSpawned(SkyChunks.Empty(4, 100000f), 0f);
            float zi = 1000f;
            dir.OnChunkSpawned(SkyChunks.DropChunk(4, 1), zi - 5f + 20f);
            float pz = zi - 20f;
            float dropZ = zi + 20f;
            guard = 0;
            while (!dir.DropAt(0).Landed && guard++ < 4000) { pz += v / 60f; dir.Tick(pz, v, 1f / 60f); }
            Assert.IsTrue(dir.DropAt(0).Landed, "balon indi");
            Assert.IsTrue(dir.DropAt(0).Box.enabled);
            cc.enabled = false;
            player.transform.position = new Vector3(0f, 0f, dir.DropAt(0).ZStart + 0.3f);
            cc.enabled = true;
            for (int i = 0; i < 20 && dir.BurstCount == 0; i++)
            {
                cc.Move(new Vector3(0f, 0f, 0.01f));
                yield return null;
            }
            Assert.AreEqual(1, dir.BurstCount, "oyuncu girince murekkep balonu patlar");
            Assert.IsTrue(dir.DropAt(0).Burst);
            Object.Destroy(root);
            Object.Destroy(player);
            yield return null;
        }

        // ---------------------------------------------------------------- GC

        private static double Median(double[] values)
        {
            var copy = (double[])values.Clone();
            System.Array.Sort(copy);
            return copy[copy.Length / 2];
        }

        // Sayac: ProfilerRecorder "GC Allocated In Frame" (BiomeGcCalibrationTests: GC.GetAllocatedBytesForCurrentThread Unity'de
        // HEP 0). Taban: ayni sahne/oyuncu hareketi, Tick yok. Karar: Tick'li karelerin medyani tabandan en cok 8 B yuksek.
        [UnityTest]
        public IEnumerator FrameGc_ZeroPerFrame_WithFlyersDropsTelegraphGift_PositiveControl()
        {
            MotionSettings.Set(false, persist: false);
            Time.captureDeltaTime = 1f / 60f; // gercek dt batchmode'da ~1 ms: dunya ilerlemez; sabit 1/60 sn
            var root = new GameObject("GcRoot");
            var player = new GameObject("GcPlayer").transform;
            var dir = root.AddComponent<SkyDropDirector>();
            dir.Begin(player, 5);
            dir.OnChunkSpawned(SkyChunks.Empty(3, 1000000f), -100f);

            // Onceden kurulmus parca dongusu (olcum penceresinde ChunkMeta ayrilmaz).
            var cycle = new ChunkMeta[]
            {
                SkyChunks.DropChunk(2, 0, 2), SkyChunks.Empty(2), SkyChunks.Empty(3), SkyChunks.DropChunk(3, 1),
                SkyChunks.Empty(3), SkyChunks.Empty(4), SkyChunks.DropChunk(4, 0), SkyChunks.Empty(4)
            };
            var events = new ChunkEvents[] { default, new ChunkEvents { Gift = true }, default, default, new ChunkEvents { Gift = true }, default, default, default };
            float nextStart = 40f;
            int fed = 0;
            float z = 0f;
            const float v = 14f;

            System.Action<float> frame = dt =>
            {
                z += v * dt;
                player.position = new Vector3(0f, 0f, z);
                while (nextStart - z < 6f * 19f)
                {
                    int k = fed % cycle.Length;
                    dir.OnChunkSpawned(cycle[k], nextStart, events[k]);
                    nextStart += cycle[k].Length;
                    fed++;
                }
            };

            // Isinma: butun yollar bir kez (halka, dusus, inis, sonum, hediye, guclendirici, ucan donusu, leke).
            for (int i = 0; i < 2600; i++)
            {
                frame(Time.deltaTime > 0f ? Time.deltaTime : 1f / 60f);
                dir.Tick(z, v);
                if (i % 7 == 0 && dir.Gift.InUse && dir.Gift.Hovering) dir.Gift.Open();
                if (i % 5 == 0 && dir.DropAt(0).Landed) dir.DropAt(0).NotifyTouched();
                yield return null;
            }

            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 30; i++) yield return null;
                const int N = 600;
                var emptyFrames = new double[N];
                var tickFrames = new double[N];
                var controlFrames = new double[N];
                int sawFlyers = 0, sawDrops = 0, sawTel = 0, sawGift = 0;
                for (int i = 0; i < N; i++)
                {
                    float dt = Time.deltaTime;
                    z += v * dt;
                    player.position = new Vector3(0f, 0f, z);
                    yield return null;
                    emptyFrames[i] = rec.LastValue;
                }
                for (int i = 0; i < N; i++)
                {
                    frame(Time.deltaTime);
                    dir.Tick(z, v);
                    if (dir.ActiveFlyers > 0) sawFlyers++;
                    if (dir.ActiveDrops > 0) sawDrops++;
                    if (dir.ActiveTelegraphs > 0) sawTel++;
                    if (dir.ActiveGifts > 0) sawGift++;
                    yield return null;
                    tickFrames[i] = rec.LastValue;
                }
                for (int i = 0; i < N; i++)
                {
                    float dt = Time.deltaTime;
                    z += v * dt;
                    player.position = new Vector3(0f, 0f, z);
                    _sink = new byte[64];
                    yield return null;
                    controlFrames[i] = rec.LastValue;
                }
                double me = Median(emptyFrames), mt = Median(tickFrames), mc = Median(controlFrames);
                double mean = 0, max = 0, meanEmpty = 0;
                for (int i = 0; i < N; i++) { mean += tickFrames[i]; meanEmpty += emptyFrames[i]; max = System.Math.Max(max, tickFrames[i]); }
                mean /= N; meanEmpty /= N;
                Debug.Log("[SKYGC] bos medyan " + me.ToString("0") + " B, Tick'li medyan " + mt.ToString("0") + " B, kontrol medyan " + mc.ToString("0")
                    + " B | ortalama bos " + meanEmpty.ToString("0.0") + " Tick'li " + mean.ToString("0.0") + " maks Tick'li " + max.ToString("0")
                    + " | karelerde: ucan " + sawFlyers + " drop " + sawDrops + " halka " + sawTel + " hediye " + sawGift + " / " + N);
                Assert.GreaterOrEqual(mc - me, 64.0, "kontrol: sayac kare basina 64 B tahsisi gorur");
                Assert.Greater(sawFlyers, N / 2);
                Assert.Greater(sawDrops, N / 4);
                Assert.Greater(sawTel, N / 8);
                Assert.Greater(sawGift, N / 8);
                Assert.LessOrEqual(mt - me, 8.0, "kare basina GC 0 (medyan, taban " + me.ToString("0") + " B)");
                Assert.LessOrEqual(mean - meanEmpty, 40.0, "ortalama fark siniri");
            }
            Object.Destroy(root);
            Object.Destroy(player.gameObject);
            yield return null;
        }

        // ---------------------------------------------------------------- draw call

        private static IEnumerator Toggle(ProfilerRecorder rec, GameObject target, int frames, float[] result)
        {
            double on = 0, off = 0;
            int nOn = 0, nOff = 0;
            bool state = true;
            target.SetActive(true);
            yield return null;
            for (int i = 0; i < frames; i++)
            {
                double v = rec.LastValue;
                if (state) { on += v; nOn++; } else { off += v; nOff++; }
                state = !state;
                target.SetActive(state);
                yield return null;
            }
            target.SetActive(true);
            result[0] = (float)(on / nOn);
            result[1] = (float)(off / nOff);
        }


        // Tasiyici yuk tasirken (kargo + ip) + dusen A + halka + hediye: ek draw call <= +6 (onceki eksik: tasiyici ve kargo
        // olculmuyordu).
        [Category("Measure")]
        [UnityTest]
        public IEnumerator DrawCalls_CarrierWithCargoAndTether_FallingDropRingGift_AddAtMostSix()
        {
            var ls = new LevelSky();
            yield return ls.Open(9);
            ls.W.Pixel.Rebuild(390, 844);
            float worst = 0f, sum = 0f;
            int measured = 0;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                for (int biome = 0; biome <= 4; biome += 2)
                {
                    float distance = ThemeTuning.MetersPerTheme * biome + 120f;
                    ls.GoTo(4f + distance, distance);
                    ls.W.World.Begin(ls.W.World.Seed);
                    for (int i = 0; i < 240; i++) { ls.Tick(0f); yield return null; }
                    int reached = -2;
                    yield return ls.BuildCarrying(biome, n => reached = n);
                    Assert.GreaterOrEqual(reached, 0, "biyom " + biome + ": tasiyici yuklu + dusen + halka + hediye ayni anda olmadi");
                    for (int i = 0; i < 6; i++) { ls.HideWorldObstacles(); yield return null; }
                    var res = new float[2];
                    yield return Toggle(rec, ls.Dir.gameObject, 240, res);
                    float diff = res[0] - res[1];
                    Debug.Log("[SKYDC-CARRY] " + biome + " | ucan " + ls.Dir.ActiveFlyers + " tasiyan " + ls.Dir.CarryingFlyers + " drop " + ls.Dir.ActiveDrops
                              + " halka " + ls.Dir.ActiveTelegraphs + " hediye " + ls.Dir.ActiveGifts + " | acik " + res[0].ToString("0.0") + " kapali " + res[1].ToString("0.0")
                              + " | ek " + diff.ToString("+0.0;-0.0;0.0"));
                    worst = Mathf.Max(worst, diff);
                    sum += diff;
                    measured++;
                }
            }
            ls.Close();
            Assert.LessOrEqual(sum / measured, 6.0f, "ortalama ek draw call <= +6");
            Assert.LessOrEqual(worst, 6.5f, "en kotu <= +6 (olcum gurultusu payi 0,5)");
        }

        // Kagit ucak gemi (ufuk nesnesi) ile ayni yerde olmasin: gercek Level sahnesi, telefon 390x844, kamera gercek.
        // Ucagin ekran merkezi gemiden >= %25 ekran genisligi, sinir kutusu gemininkine binmez, ust kenarda kesilmez.
        [UnityTest]
        public IEnumerator Plane_OnScreen_FarFromBoat_NotCutAtTop()
        {
            var ls = new LevelSky();
            yield return ls.Open(9);
            ls.W.Pixel.Rebuild(390, 844);
            Camera cam = ls.W.Pixel.TargetCamera;
            int biome = 2;
            float distance = ThemeTuning.MetersPerTheme * biome + 120f;
            ls.GoTo(4f + distance, distance);
            ls.W.World.Begin(ls.W.World.Seed);
            ls.Dir.Reset();
            ls.Dir.OnChunkSpawned(LevelSky.Whole(biome), ls.Z - 100f);
            for (int i = 0; i < 240; i++) { ls.Tick(0f); yield return null; }
            Assert.IsTrue(ls.W.Biome.Backdrop.GiantVisible(biome), "gemi gorunur");
            FlyerBody plane = ls.Dir.FlyerAt(0);
            int visibleSamples = 0;
            float minGap = 9f, maxTop = -9f, minBottom = 9f, minSunGapPx = 9999f;
            for (int i = 0; i < 1500; i++)
            {
                for (int k = 0; k < 4; k++) ls.Tick(0f);
                yield return null;
                if (!plane.Active || !plane.Renderer.enabled) continue;
                Bounds pb = plane.Renderer.bounds;
                Vector3 pc = cam.WorldToViewportPoint(pb.center);
                if (pc.z <= 0f || pc.x <= 0f || pc.x >= 1f) continue;
                Bounds bb = ls.W.Biome.Backdrop.GiantWorldBounds(biome);
                Vector3 bc = cam.WorldToViewportPoint(bb.center);
                float pMinX = 9f, pMaxY = -9f, pMinY = 9f, bMaxX = -9f;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = pb.center + Vector3.Scale(pb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    Vector3 v = cam.WorldToViewportPoint(corner);
                    pMinX = Mathf.Min(pMinX, v.x); pMaxY = Mathf.Max(pMaxY, v.y); pMinY = Mathf.Min(pMinY, v.y);
                    Vector3 bcorner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, 0f));
                    bMaxX = Mathf.Max(bMaxX, cam.WorldToViewportPoint(bcorner).x);
                }
                visibleSamples++;
                minGap = Mathf.Min(minGap, pc.x - bc.x);
                maxTop = Mathf.Max(maxTop, pMaxY);
                minBottom = Mathf.Min(minBottom, pMinY);
                Assert.GreaterOrEqual(pc.x - bc.x, 0.25f, "ucak merkezi gemiden >= %25 ekran genisligi (ornek " + i + ")");
                Assert.Greater(pMinX, bMaxX - 0.02f, "ucak sinir kutusu gemi yelkenine binmez (ornek " + i + ")");
                Assert.LessOrEqual(pMaxY, 0.995f, "ucak ust kenarda kesilmez (ornek " + i + ")");
                // Gunes halkasi: yatayda binen bolgede ucagin alt kenari halka ustunden >= 15 ic-piksel (844 yuksekligi) yukarida.
                Bounds sb = ls.W.Biome.Backdrop.SunWorldBounds();
                float sunLeft = cam.WorldToViewportPoint(new Vector3(sb.min.x, sb.center.y, sb.center.z)).x;
                float sunRight = cam.WorldToViewportPoint(new Vector3(sb.max.x, sb.center.y, sb.center.z)).x;
                float sunTop = cam.WorldToViewportPoint(new Vector3(sb.center.x, sb.max.y, sb.center.z)).y;
                float pMaxX = -9f;
                for (int c = 0; c < 8; c++)
                    pMaxX = Mathf.Max(pMaxX, cam.WorldToViewportPoint(pb.center + Vector3.Scale(pb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f))).x);
                if (pMaxX > sunLeft && pMinX < sunRight)
                {
                    float gapPx = (pMinY - sunTop) * 844f;
                    if (gapPx < minSunGapPx) Debug.Log("[SKYPLANE-DBG] ornek " + i + " gap " + gapPx.ToString("0.0") + " pMinY " + pMinY.ToString("0.000") + " pMaxY " + pMaxY.ToString("0.000") + " sunTop " + sunTop.ToString("0.000") + " pc " + pc.x.ToString("0.00") + "," + pc.y.ToString("0.000") + " world y " + pb.center.y.ToString("0.00") + " ext " + pb.extents.ToString("0.00"));
                    minSunGapPx = Mathf.Min(minSunGapPx, gapPx);
                }
                Assert.GreaterOrEqual(pMinY, 0f);
            }
            Debug.Log("[SKYPLANE] ornek " + visibleSamples + " en kucuk x farki " + minGap.ToString("0.000") + " ust en yuksek " + maxTop.ToString("0.000") + " alt en dusuk " + minBottom.ToString("0.000") + " gunes halkasi bosluk px " + minSunGapPx.ToString("0.0"));
            Assert.Greater(visibleSamples, 100, "ucak yeterince kadrajda");
            Assert.GreaterOrEqual(minSunGapPx, 15f, "ucak ile gunes halkasi arasi >= 15 px (en kucuk " + minSunGapPx.ToString("0.0") + ")");
            Assert.LessOrEqual(maxTop, 0.995f, "ust kenar (en yuksek " + maxTop.ToString("0.000") + ")");
            ls.Close();
        }

        // Her grubun draw call katkisi (donuk senaryo, kare kare donusumlu). Elle/filtreyle; bulgular rapora girer.
        [Explicit("Tani: grup basina draw call")]
        [Category("Diag")]
        [UnityTest]
        public IEnumerator Diag_DrawCallsPerGroup()
        {
            var ls = new LevelSky();
            yield return ls.Open(9);
            ls.W.Pixel.Rebuild(390, 844);
            var table = new StringBuilder();
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                int biome = 3;
                float distance = ThemeTuning.MetersPerTheme * biome + 120f;
                ls.GoTo(4f + distance, distance);
                ls.W.World.Begin(ls.W.World.Seed);
                for (int i = 0; i < 240; i++) { ls.Tick(0f); yield return null; }
                int reached = -2;
                yield return ls.BuildAllFour(biome, n => reached = n);
                Assert.GreaterOrEqual(reached, 0);
                for (int i = 0; i < 6; i++) { ls.HideWorldObstacles(); yield return null; }
                var res = new float[2];
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var groups = new System.Collections.Generic.List<GameObject>();
                var names = new System.Collections.Generic.List<string>();
                for (int i = 0; i < 2; i++) { groups.Add(ls.Dir.FlyerAt(i).GameObject); names.Add("ucan" + i + (ls.Dir.FlyerAt(i).Renderer.isVisible ? "(gorunur)" : "(gorunmez)")); }
                for (int i = 0; i < 2; i++) { groups.Add(ls.Dir.DropAt(i).gameObject); names.Add("drop" + i + (ls.Dir.DropAt(i).VisualRenderer.isVisible ? "(gorunur)" : "(gorunmez)")); }
                groups.Add(ls.Dir.Gift.gameObject); names.Add("hediye");
                for (int i = 0; i < 2; i++) { if (ls.Dir.Telegraph.IsUsed(i)) { groups.Add(ls.Dir.Telegraph.RingTransform(i).gameObject); names.Add("halka" + i); } }
                for (int g = 0; g < groups.Count; g++)
                {
                    yield return Toggle(rec, groups[g], 240, res);
                    string line = names[g] + " | " + (res[0] - res[1]).ToString("+0.0;-0.0;0.0", inv) + " (acik " + res[0].ToString("0.0", inv) + ", kapali " + res[1].ToString("0.0", inv) + ")";
                    table.AppendLine(line);
                    Debug.Log("[SKYDIAG] " + line);
                }
                yield return Toggle(rec, ls.Dir.gameObject, 240, res);
                Debug.Log("[SKYDIAG] hepsi | " + (res[0] - res[1]).ToString("+0.0;-0.0;0.0", inv));
            }
            Directory.CreateDirectory(LevelSky.OutputDir);
            File.WriteAllText(Path.Combine(LevelSky.OutputDir, "drawcalls_sky_diag.txt"), table.ToString());
            ls.Close();
        }

        [Category("Measure")]
        [UnityTest]
        public IEnumerator DrawCalls_FlyersDropsTelegraphGift_AddAtMostSix()
        {
            var ls = new LevelSky();
            yield return ls.Open(9);
            ls.W.Pixel.Rebuild(390, 844);
            var table = new StringBuilder();
            table.AppendLine("biyom | ucan | drop | halka | hediye | acik | kapali | ek draw call (kare kare donusumlu, 240 kare, hepsi gorunur donuk sahne)");
            float worst = 0f, sum = 0f;
            int measured = 0;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                for (int biome = 2; biome <= 4; biome++)
                {
                    float distance = ThemeTuning.MetersPerTheme * biome + 120f;
                    ls.GoTo(4f + distance, distance);
                    ls.W.World.Begin(ls.W.World.Seed);
                    for (int i = 0; i < 240; i++) { ls.Tick(0f); yield return null; }
                    int reached = -2;
                    yield return ls.BuildAllFour(biome, n => reached = n);
                    Assert.GreaterOrEqual(reached, 0, "biyom " + biome + ": dort grup ayni anda etkin olmadi");
                    // Donuk sahne: Tick durur, kareler ayni.
                    for (int i = 0; i < 6; i++) { ls.HideWorldObstacles(); yield return null; }
                    int vis = 0;
                    Renderer[] rs = ls.Dir.GetComponentsInChildren<Renderer>(false);
                    foreach (Renderer r in rs) if (r.isVisible) vis++;
                    var res = new float[2];
                    // Eski kitaplik engelleri gizli kalsin: Toggle kareleri arasinda gizleme yok (donuk dunya, yeni parca gelmez).
                    yield return Toggle(rec, ls.Dir.gameObject, 240, res);
                    float diff = res[0] - res[1];
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    string line = biome + " | " + ls.Dir.ActiveFlyers + " | " + ls.Dir.ActiveDrops + " | " + ls.Dir.ActiveTelegraphs + " | " + ls.Dir.ActiveGifts
                        + " | " + res[0].ToString("0.0", inv) + " | " + res[1].ToString("0.0", inv) + " | " + diff.ToString("+0.0;-0.0;0.0", inv)
                        + " | gorunen renderer " + vis + "/" + rs.Length;
                    table.AppendLine(line);
                    Debug.Log("[SKYDC] " + line);
                    worst = Mathf.Max(worst, diff);
                    sum += diff;
                    measured++;
                    Assert.Greater(vis, 4, "biyom " + biome + ": nesneler kadrajda olmali");
                }
            }
            Directory.CreateDirectory(LevelSky.OutputDir);
            File.WriteAllText(Path.Combine(LevelSky.OutputDir, "drawcalls_sky.txt"), table.ToString());
            ls.Close();
            Assert.LessOrEqual(sum / measured, 6.0f, "uc biyom ortalamasi: ek draw call <= +6");
            Assert.LessOrEqual(worst, 6.5f, "en kotu biyom <= +6 (olcum gurultusu payi 0,5)");
        }
    }
}
