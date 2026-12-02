using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using Bendrunner.Wiring;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using Debug = UnityEngine.Debug;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Dunya cesitliligi olcumu. GPU'lu calistir (-nographics KULLANMA); normal kosuya girmez.
    ///  (a) Gercek Level sahnesi, biyom 0-4 (ForceZone), VarietyBot kosarken 120 kare: ProfilerRecorder Draw Calls / Batches /
    ///      SetPass / Vertices, GC Allocated In Frame (medyan), Main Thread (ms), aktif GameObject. Sonra dunya dondurulur
    ///      (timeScale 0) ve kaynaklar kare kare ac/kapa ile olculur (yol, engel, coin, guclendirici, ada, biyom dekoru,
    ///      ambiyans, gokten birakilanlar, Pufo, gok); gorunur renderer sayimi (malzeme, pass, &gt; 300 koseli mesh) ve
    ///      Outlined -&gt; Plain (tek pass) A/B deneyi.
    ///  (b) Gercek kosu: 0 m'den hiz egrisiyle (12 -&gt; 24 m/sn), bot oynar, kalkan agi acik (temaslar sayilir): bolge varis
    ///      sureleri, bolge basina set-piece/bonus payi, temas/olum adayi ve nedenleri (Drop ayri), kare suresi.
    /// Ciktilar BENDRUNNER_SHOTS (yoksa temporaryCachePath) altina audit-a.txt / audit-b.txt ve konsola [AUDIT].
    /// Bu dosya ozellik oncesi surumde de derlenir: yalniz o surumde var olan API'ler kullanilir.
    /// </summary>
    [Explicit("Olcum: GPU'lu, uzun; yalniz elle/filtreyle")]
    [Category("Measure")]
    public class WorldAuditTests
    {
        private const int Frames120 = 120;
        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        private System.Func<bool> _net;
        private System.Action<GameObject> _onShield;
        private System.Action<ContactInfo> _onContact;
        private System.Action _onGap;

        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            if (_onShield != null) CollisionDetection.ShieldBlocked -= _onShield;
            if (_onContact != null) PlayerEvents.ObstacleContact -= _onContact;
            if (_onGap != null) PlayerEvents.GapFall -= _onGap;
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private static string F(double v, string fmt = "0.0") { return v.ToString(fmt, Inv); }

        private static SkyDropDirector Director()
        {
            return Object.FindFirstObjectByType<SkyDropDirector>(FindObjectsInactive.Include);
        }

        private static int ActiveIn(Transform root) { return root.GetComponentsInChildren<Transform>(false).Length; }

        private static int ActiveScene()
        {
            return Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
        }

        private static long Median(List<long> xs)
        {
            var c = new List<long>(xs);
            c.Sort();
            return c.Count == 0 ? 0 : c[c.Count / 2];
        }

        // ---------------------------------------------------------------- (a)

        private sealed class Group
        {
            public string Name;
            public List<GameObject> Objects = new List<GameObject>();
            public List<Renderer> Renderers = new List<Renderer>(); // yalniz renderer.enabled ile acilip kapananlar

            public void Set(bool on)
            {
                foreach (GameObject go in Objects) if (go != null) go.SetActive(on);
                foreach (Renderer r in Renderers) if (r != null) r.enabled = on;
            }
        }

        private static List<Group> Groups(GameWiring w)
        {
            var road = new Group { Name = "yol" };
            var obstacles = new Group { Name = "engel+pad" };
            var coins = new Group { Name = "coin" };
            var powerUps = new Group { Name = "guclendirici" };
            var islands = new Group { Name = "ada" };
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                MeshRenderer rr = c.Root.GetComponent<MeshRenderer>();
                if (rr != null && rr.enabled) road.Renderers.Add(rr);
                foreach (GameObject p in c.RoadPieces) road.Renderers.Add(p.GetComponent<MeshRenderer>());
                obstacles.Objects.AddRange(c.Obstacles);
                obstacles.Objects.AddRange(c.Pads);
                coins.Objects.AddRange(c.Coins);
                powerUps.Objects.AddRange(c.PowerUps);
                islands.Objects.AddRange(c.Islands);
            }
            var list = new List<Group> { road, obstacles, coins, powerUps, islands };
            if (w.Biome != null)
            {
                Transform amb = w.Biome.transform.Find("AmbientQuads");
                var decor = new Group { Name = "biyom dekoru (ambiyans haric)" };
                foreach (Transform t in w.Biome.transform) if (t != amb) decor.Objects.Add(t.gameObject);
                list.Add(decor);
                if (amb != null) list.Add(new Group { Name = "ambiyans", Objects = { amb.gameObject } });
            }
            SkyDropDirector d = Director();
            if (d != null) list.Add(new Group { Name = "gokten birakilanlar+ucanlar", Objects = { d.gameObject } });
            if (w.Pufo != null) list.Add(new Group { Name = "Pufo", Objects = { w.Pufo.gameObject } });
            if (w.Sky != null) list.Add(new Group { Name = "gok+bulut", Objects = { w.Sky.gameObject } });
            return list;
        }

        // Kare kare ac/kapa: (acik ortalama - kapali ortalama) her sayac icin. Dunya donuk (timeScale 0).
        private static IEnumerator Toggle(ProfilerRecorder[] recs, System.Action<bool> set, double[] diff)
        {
            var on = new double[recs.Length];
            var off = new double[recs.Length];
            int nOn = 0, nOff = 0;
            bool state = true;
            set(true);
            yield return null;
            yield return null;
            for (int i = 0; i < 40; i++)
            {
                for (int k = 0; k < recs.Length; k++)
                {
                    double v = recs[k].LastValue;
                    if (state) on[k] += v; else off[k] += v;
                }
                if (state) nOn++; else nOff++;
                state = !state;
                set(state);
                yield return null;
            }
            set(true);
            yield return null;
            for (int k = 0; k < recs.Length; k++) diff[k] = on[k] / nOn - off[k] / nOff;
        }

        private static string Census(out int outlinedRenderers, out int bigMeshes, out int visible)
        {
            outlinedRenderers = 0;
            bigMeshes = 0;
            visible = 0;
            var byMat = new Dictionary<string, int>();
            var big = new Dictionary<string, int>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.isVisible) continue;
                visible++;
                Material m = r.sharedMaterial;
                string key = m == null ? "(yok)" : m.name + " (" + (m.shader != null ? m.shader.name : "?") + ", pass " + (m != null ? m.passCount : 0) + ")";
                byMat[key] = byMat.TryGetValue(key, out int n) ? n + 1 : 1;
                if (m == WorldMaterials.Outlined) outlinedRenderers++;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 300)
                {
                    bigMeshes++;
                    string mk = mf.sharedMesh.name + " (" + mf.sharedMesh.vertexCount + ")";
                    big[mk] = big.TryGetValue(mk, out int b) ? b + 1 : 1;
                }
            }
            var sb = new StringBuilder();
            sb.Append("    malzeme: ");
            foreach (var kv in byMat) sb.Append(kv.Key + " x" + kv.Value + "; ");
            sb.AppendLine();
            sb.Append("    >300 kose: ");
            var bigList = new List<KeyValuePair<string, int>>(big);
            bigList.Sort((a, c) => c.Value.CompareTo(a.Value));
            for (int i = 0; i < bigList.Count && i < 12; i++) sb.Append(bigList[i].Key + " x" + bigList[i].Value + "; ");
            return sb.ToString();
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator A_PerBiome_ProfilerBudget_SourceBreakdown_OutlinedAB()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            if (w.Fever != null) w.Fever.enabled = false;
            w.Pixel.Rebuild(390, 844);
            w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
            w.Theme.AutoTick = false; // tema mesafesi testten (GameWiring kosu mesafesini yazar, Tick'i biz yapariz)
            var cc = w.Player.player.GetComponent<CharacterController>();
            var bot = new VarietyBot(w.World, w.Player);

            var table = new StringBuilder();
            table.AppendLine("biyom | draw call | batches | setpass | kose (Vertices Count) | GC/kare medyan B (ort.) | main thread ms ort/en kotu | aktif GO dunya / sahne | gorunur renderer (Outlined) | >300 koseli gorunur");
            var src = new StringBuilder();
            var names = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Vertices Count" };
            var recs = new ProfilerRecorder[names.Length];
            for (int k = 0; k < names.Length; k++) recs[k] = ProfilerRecorder.StartNew(ProfilerCategory.Render, names[k]);
            ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            ProfilerRecorder main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            try
            {
                for (int b = 0; b < 5; b++)
                {
                    float start = b * ZoneRules.ZoneMeters + 30f;
                    float t0 = WorldVarietySceneTests.TimeToReach(start);
                    cc.enabled = false;
                    w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                    cc.enabled = true;
                    w.Player.DebugSetRunSeconds(t0);
                    w.World.ForceZone = b + 1;
                    w.World.StartMeters = start;
                    w.World.StartRunSeconds = t0;
                    // Vagonlar oyunda acik (GameWiring); BENDRUNNER_WAGONS=0 ile kapali olcum (onceki/sonraki ayni testte).
                    w.World.WagonsEnabled = System.Environment.GetEnvironmentVariable("BENDRUNNER_WAGONS") != "0";
                    w.World.Begin(9100 + b);
                    bot.Reset();
                    float z0 = w.Player.player.transform.position.z;
                    System.Action theme = () =>
                    {
                        w.Theme.Distance = start + 90f + (w.Player.player.transform.position.z - z0);
                        w.Theme.Tick(Dt);
                    };
                    for (int f = 0; f < 300; f++) { bot.Step(); theme(); yield return null; }

                    var sums = new double[names.Length];
                    var gcs = new List<long>();
                    double mainSum = 0, mainWorst = 0;
                    int maxWorld = 0, maxScene = 0;
                    for (int f = 0; f < Frames120; f++)
                    {
                        bot.Step();
                        theme();
                        yield return null;
                        for (int k = 0; k < names.Length; k++) sums[k] += recs[k].LastValue;
                        gcs.Add(gc.LastValue);
                        double ms = main.LastValue * 1e-6;
                        mainSum += ms;
                        mainWorst = System.Math.Max(mainWorst, ms);
                        if (f % 30 == 0)
                        {
                            maxWorld = Mathf.Max(maxWorld, ActiveIn(w.World.transform));
                            maxScene = Mathf.Max(maxScene, ActiveScene());
                        }
                    }
                    long gcTotal = 0;
                    foreach (long g in gcs) gcTotal += g;

                    // Donuk kare: kaynak dagilimi ve sayim.
                    Time.timeScale = 0f;
                    yield return null;
                    yield return null;
                    string census = Census(out int outlined, out int big, out int visible);
                    var diff = new double[names.Length];
                    src.AppendLine("biyom " + b + " (donuk kare; kare kare ac/kapa, fark = kaynagin payi):");
                    double sumDc = 0;
                    foreach (Group g in Groups(w))
                    {
                        yield return Toggle(recs, g.Set, diff);
                        sumDc += diff[0];
                        src.AppendLine("  " + g.Name + " | draw call " + F(diff[0]) + " | batches " + F(diff[1]) + " | kose " + F(diff[3], "0"));
                    }
                    // Outlined -> Plain (tek pass) A/B: konturlu tum gorunur renderer'lar Plain'e (kontur pass'i yok).
                    var outlinedList = new List<Renderer>();
                    foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                        if (r.sharedMaterial == WorldMaterials.Outlined) outlinedList.Add(r);
                    yield return Toggle(recs, on =>
                    {
                        foreach (Renderer r in outlinedList) if (r != null) r.sharedMaterial = on ? WorldMaterials.Outlined : WorldMaterials.Plain;
                    }, diff);
                    // Yalniz coin'ler tek pass'e (Plain): coin mesh'i 280 kose (<= 300, dinamik toplu cizime uygun).
                    var coinRs = new List<Renderer>();
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                        foreach (GameObject go in c.Coins)
                            foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) if (r.sharedMaterial == WorldMaterials.Outlined) coinRs.Add(r);
                    var coinDiff = new double[names.Length];
                    yield return Toggle(recs, on =>
                    {
                        foreach (Renderer r in coinRs) if (r != null) r.sharedMaterial = on ? WorldMaterials.Outlined : WorldMaterials.Plain;
                    }, coinDiff);
                    // VFX dortgenleri (VfxQuad, PixelToon 2 pass) tek pass'e: kalan kalemin buyugu.
                    var vfxRs = new List<Renderer>();
                    var vfxMats = new List<Material>();
                    foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                        if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("VfxQuad")) { vfxRs.Add(r); vfxMats.Add(r.sharedMaterial); }
                    var vfxDiff = new double[names.Length];
                    yield return Toggle(recs, on =>
                    {
                        for (int i = 0; i < vfxRs.Count; i++) if (vfxRs[i] != null) vfxRs[i].sharedMaterial = on ? vfxMats[i] : WorldMaterials.Plain;
                    }, vfxDiff);
                    src.AppendLine("  yalniz coin Outlined -> Plain A/B: draw call farki " + F(coinDiff[0]) + " (" + coinRs.Count + " coin renderer); VfxQuad -> tek pass A/B: "
                                   + F(vfxDiff[0]) + " (" + vfxRs.Count + " renderer)");
                    double totalNow = recs[0].LastValue;
                    src.AppendLine("  Outlined -> Plain (tek pass) A/B: draw call farki " + F(diff[0]) + ", batches " + F(diff[1]) + ", setpass " + F(diff[2])
                                   + " (" + outlinedList.Count + " Outlined renderer)");
                    src.AppendLine("  toplam (donuk) " + F(totalNow) + ", olculen kaynaklar toplami " + F(sumDc) + ", kalan (UI, piksel boru hatti, golge vb.) " + F(totalNow - sumDc));
                    src.AppendLine("  gorunur renderer " + visible + ", Outlined " + outlined + ", >300 koseli " + big);
                    src.AppendLine(census);
                    Time.timeScale = 1f;

                    string line = b + " | " + F(sums[0] / Frames120) + " | " + F(sums[1] / Frames120) + " | " + F(sums[2] / Frames120) + " | " + F(sums[3] / Frames120, "0")
                                  + " | " + Median(gcs) + " (" + F(gcTotal / (double)Frames120, "0") + ") | " + F(mainSum / Frames120, "0.00") + " / " + F(mainWorst, "0.00")
                                  + " | " + maxWorld + " / " + maxScene + " | " + visible + " (" + outlined + ") | " + big;
                    table.AppendLine(line);
                    Debug.Log("[AUDIT-A] " + line);
                }
            }
            finally
            {
                foreach (ProfilerRecorder r in recs) r.Dispose();
                gc.Dispose();
                main.Dispose();
                w.World.WagonsEnabled = true;
                w.World.ForceZone = 0;
                w.World.StartMeters = 0f;
                w.World.StartRunSeconds = 0f;
                w.Theme.AutoTick = true;
            }
            string text = table + "\n" + src;
            File.WriteAllText(Path.Combine(OutputDir, "audit-a.txt"), text);
            Debug.Log("[AUDIT-A]\n" + text);
        }

        // ---------------------------------------------------------------- (b)

        [UnityTest, Timeout(1500000)]
        public IEnumerator B_RealRun_ZoneArrivals_BotContacts_FrameTime()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            // Kalkan agi: carpma olum yerine ShieldBlocked olur (kosu surer; her biri bugunku kuralla bir olum).
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var shieldKinds = new Dictionary<string, int>();
            var shieldNotes = new List<string>();
            int contacts = 0, gapFalls = 0;
            _onShield = go =>
            {
                string k = go.GetComponentInParent<DropHazard>() != null ? "Drop"
                    : go.GetComponentInParent<ObstacleInfo>() != null ? go.GetComponentInParent<ObstacleInfo>().Kind.ToString() : go.name;
                shieldKinds[k] = shieldKinds.TryGetValue(k, out int n) ? n + 1 : 1;
                if (shieldNotes.Count < 10)
                    shieldNotes.Add(k + " @ " + F(w.World.DistanceAt(w.Player.player.transform.position.z), "0") + " m, hiz " + F(w.Player.forwardSpeed));
            };
            _onContact = c => contacts++;
            _onGap = () => gapFalls++;
            CollisionDetection.ShieldBlocked += _onShield;
            PlayerEvents.ObstacleContact += _onContact;
            PlayerEvents.GapFall += _onGap;

            // Temiz baslangic, oyundaki yeniden baslatma yolu (oturum, oyuncu, tema 0'a), sonra sabit tohum: 0 m, kosu 0 sn.
            yield return Frames(10);
            GameLogic._gameState = GameLogic.GameState.RestartingHold;
            GameLogic.OnGameRestartHold?.Invoke();
            yield return null;
            GameLogic.RestartRun();
            yield return Frames(2);
            w.World.ForceZone = 0;
            w.World.StartMeters = 0f;
            w.World.StartRunSeconds = 0f;
            w.World.Begin(31337);
            yield return null;
            Assert.Less(w.World.DistanceAt(w.Player.player.transform.position.z), 1f, "0 m'den basladi");
            var bot = new VarietyBot(w.World, w.Player);

            float[] expected = { 48.5f, 91.4f, 121.8f, 151.4f, 177.6f };
            var arrival = new float[5];
            for (int i = 0; i < 5; i++) arrival[i] = -1f;
            var zoneLen = new double[6];
            var zoneSet = new double[6];
            var zoneBonus = new double[6];
            var seen = new HashSet<float>();
            var dcZone = new double[6];
            var dcN = new int[6];
            var frameMs = new List<double>();
            double worstMs = 0;
            var sw = new Stopwatch();
            int frames = 0, maxWorld = 0;
            float speedStart = w.Player.forwardSpeed, speedEnd = 0f;
            using (ProfilerRecorder dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            using (ProfilerRecorder main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1))
            {
                sw.Start();
                while (w.World.DistanceAt(w.Player.player.transform.position.z) < 3020f && frames < 14000)
                {
                    bot.Step();
                    yield return null;
                    frames++;
                    float dist = w.World.DistanceAt(w.Player.player.transform.position.z);
                    int zone = Mathf.Clamp((int)(dist / ZoneRules.ZoneMeters), 0, 5);
                    for (int i = 0; i < 5; i++)
                        if (arrival[i] < 0f && dist >= (i + 1) * ZoneRules.ZoneMeters) arrival[i] = w.World.RunSeconds;
                    if (frames > 30)
                    {
                        double ms = main.LastValue * 1e-6;
                        frameMs.Add(ms);
                        worstMs = System.Math.Max(worstMs, ms);
                        dcZone[zone] += dc.LastValue;
                        dcN[zone]++;
                    }
                    if (frames % 30 == 0)
                    {
                        maxWorld = Mathf.Max(maxWorld, ActiveIn(w.World.transform));
                        foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                        {
                            if (c.Meta == ChunkLibrary.Entry || !seen.Add(c.StartZ)) continue;
                            int z = Mathf.Clamp((int)(w.World.DistanceAt(c.StartZ) / ZoneRules.ZoneMeters), 0, 5);
                            zoneLen[z] += c.Length;
                            if (c.Length > PassabilityTuning.DefaultChunkLength + 0.5f) zoneSet[z] += c.Length;
                            if (PatternComposer.IsBonus(c.Meta)) zoneBonus[z] += c.Length;
                        }
                    }
                    Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "kosu surmeli (kalkan agi)");
                }
                sw.Stop();
                speedEnd = w.Player.forwardSpeed;
            }
            frameMs.Sort();
            double mean = 0;
            foreach (double m in frameMs) mean += m;
            mean /= Mathf.Max(1, frameMs.Count);
            SkyDropDirector d = Director();

            var sb = new StringBuilder();
            sb.AppendLine("Gercek kosu (tohum 31337, BonusEvents " + w.World.BonusEvents + "): " + frames + " kare (60 Hz oyun saati), "
                          + F(sw.Elapsed.TotalSeconds) + " sn duvar saati, hiz " + F(speedStart) + " -> " + F(speedEnd) + " m/sn, en cok aktif dunya nesnesi " + maxWorld);
            sb.AppendLine("bolge | varis sn (olculen) | tahmin | fark | set-piece payi | bonus payi | ort. draw call");
            for (int i = 0; i < 5; i++)
            {
                int z = i; // i. bolge (1-tabanli i+1) parcalari: [i*600, (i+1)*600)
                sb.AppendLine("B" + (i + 2) + " (" + ((i + 1) * 600) + " m) | " + F(arrival[i], "0.0") + " | " + F(expected[i]) + " | " + F(arrival[i] - expected[i], "+0.0;-0.0")
                              + " | bolge " + (z + 1) + ": " + F(100 * zoneSet[z] / System.Math.Max(1, zoneLen[z]), "0") + "%"
                              + " | " + F(100 * zoneBonus[z] / System.Math.Max(1, zoneLen[z]), "0") + "% | " + F(dcN[z] > 0 ? dcZone[z] / dcN[z] : 0));
            }
            sb.AppendLine("temas (ObstacleContact) " + contacts + ", kalkan yutmasi (= bugunku kuralla olum) " + Sum(shieldKinds) + ", GapFall " + gapFalls);
            sb.Append("olum nedenleri: ");
            foreach (var kv in shieldKinds) sb.Append(kv.Key + " " + kv.Value + "; ");
            sb.AppendLine();
            foreach (string n in shieldNotes) sb.AppendLine("  " + n);
            if (d != null)
                sb.AppendLine("Drop: halka " + d.TelegraphCount + ", inen " + d.LandedCount + ", atlanan " + d.SkippedCount + ", hediye acilan " + d.GiftOpenCount);
            else sb.AppendLine("Drop: SkyDropDirector sahnede yok (taban dal)");
            sb.AppendLine("kare (Main Thread, editor + GPU, batch): ortalama " + F(mean, "0.00") + " ms, medyan " + F(frameMs.Count > 0 ? frameMs[frameMs.Count / 2] : 0, "0.00")
                          + " ms, p99 " + F(frameMs.Count > 0 ? frameMs[(int)(frameMs.Count * 0.99)] : 0, "0.00") + " ms, en kotu " + F(worstMs, "0.00") + " ms");
            File.WriteAllText(Path.Combine(OutputDir, "audit-b.txt"), sb.ToString());
            Debug.Log("[AUDIT-B]\n" + sb);
            for (int i = 0; i < 5; i++) Assert.Greater(arrival[i], 0f, "B" + (i + 2) + " bolgesine varildi");
        }

        private static int Sum(Dictionary<string, int> d)
        {
            int n = 0;
            foreach (var kv in d) n += kv.Value;
            return n;
        }
    }

    /// <summary>Saf olcumler (sahnesiz; UnityTearDown yok: sahne bosaltma beklemesi saf testte takiliyordu).</summary>
    [Explicit("Olcum: yalniz elle/filtreyle")]
    [Category("Measure")]
    public class WorldAuditPureTests
    {
        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        private static string F(double v, string fmt = "0.0") { return v.ToString(fmt, Inv); }
        private static string OutputDir { get { return WorldAuditTests.OutputDir; } }

        // Bolge basina Drop'lu parca payi (saf composer; 10 tohum x 300 parca, bolge hizinda).
        [Test]
        public void C_DropShare_PerZone()
        {
            var sb = new StringBuilder();
            sb.AppendLine("bolge | Drop'lu parca / parca | pay");
            DifficultyCurve curve = new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
            for (int zone = 1; zone <= 5; zone++)
            {
                float t = WorldVarietySceneTests.TimeToReach((zone - 1) * ZoneRules.ZoneMeters + 300f);
                int withDrop = 0, total = 0;
                for (int seed = 1; seed <= 10; seed++)
                {
                    var comp = new PatternComposer(seed, false, (zone - 1) * ZoneRules.ZoneMeters);
                    for (int i = 0; i < 300; i++)
                    {
                        ChunkMeta m = comp.Next(curve.Speed(t), curve.Difficulty01(t), zone, i);
                        total++;
                        foreach (ChunkObstacle o in m.Obstacles) if (o.Kind == ObstacleKind.Drop) { withDrop++; break; }
                    }
                }
                sb.AppendLine(zone + " | " + withDrop + " / " + total + " | " + F(100.0 * withDrop / total, "0.0") + "%");
            }
            File.WriteAllText(Path.Combine(OutputDir, "audit-c-drops.txt"), sb.ToString());
            Debug.Log("[AUDIT-C] " + sb);
        }

        // Yol profili onbellegi bellegi (acilis isitmasinin kurdugu mesh'ler; biyom basina). Profiler.GetRuntimeMemorySizeLong.
        [Test]
        public void D_RoadProfileMeshMemory_PerBiome()
        {
            WorldStreamer.PrewarmRoads();
            float[] lengths = { 19f, 38f, 57f };
            var sb = new StringBuilder();
            sb.AppendLine("biyom | mesh | kose | bellek KB");
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                var set = new HashSet<Mesh>();
                for (int k = 0; k < 12; k++)
                    foreach (float L in lengths) set.Add(RoadProfiles.MeshFor(b, k * 19f, L));
                long bytes = 0, verts = 0;
                foreach (Mesh m in set) { bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m); verts += m.vertexCount; }
                sb.AppendLine(b + " | " + set.Count + " | " + verts + " | " + F(bytes / 1024.0, "0"));
            }
            File.WriteAllText(Path.Combine(OutputDir, "audit-d-roadmem.txt"), sb.ToString());
            Debug.Log("[AUDIT-D] " + sb);
        }
    }

    /// <summary>Menu karesi (eski/yeni yol karsilastirmasi icin; ozellik oncesi surumde de derlenir). Cikti BENDRUNNER_SHOTS/menu_*.png.</summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class MenuAuditCaptureTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Capture_MenuFrame_PhoneAndDesktop()
        {
            string dir = WorldAuditTests.OutputDir;
            Directory.CreateDirectory(dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Menu");
            MenuWiring m = Object.FindFirstObjectByType<MenuWiring>();
            yield return Frames(60);
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            for (int k = 0; k < 2; k++)
            {
                m.Pixel.Rebuild(sizes[k][0], sizes[k][1]);
                m.Pixel.enabled = false;
                m.Sky.InternalResolution = new Vector2Int(m.Pixel.Grid.InternalWidth, m.Pixel.Grid.InternalHeight);
                yield return null;
                yield return null;
                Shot.Save(m.Pixel, sizes[k][0], sizes[k][1], Path.Combine(dir, "menu_" + tags[k] + ".png"));
            }
        }
    }

    internal static class Shot
    {
        public static void Save(Bendrunner.Render.PixelRenderer pixel, int W, int H, string path)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture rt = pixel.Texture;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            small.Apply();
            RenderTexture.active = prev;
            Color32[] src = small.GetPixels32();
            var dst = new Color32[W * H];
            RectInt vp = pixel.Grid.Viewport;
            int scale = pixel.Grid.Scale;
            Color32 side = Bendrunner.Core.Visual.Palette.SkyTop;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int sx = (x - vp.x) / scale, sy = (y - vp.y) / scale;
                    if (x < vp.x || y < vp.y || sx >= rt.width || sy >= rt.height) { dst[y * W + x] = new Color32(side.r, side.g, side.b, 255); continue; }
                    Color32 c = src[sy * rt.width + sx];
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(path, big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(big);
        }
    }

    /// <summary>
    /// Butunlesik kareler: gercek Level sahnesi, her biyomda bot kosarken yeni yol deseni + yeni engel + ucan/dusen ayni
    /// karede (biyom 0'da ucan/dusen yok, biyom 1'de yalniz balon ucan). Telefon 390x844 ve masaustu 1280x720
    /// (9:16 cerceve tamsayi olcekle). Cikti BENDRUNNER_SHOTS/integrated_*.png.
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class WorldAuditCaptureTests
    {
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        // Bolge 1'de (Sabah) yeni tur yok (yeni mekanikler bolge 2'den): orada herhangi bir engel yeterli.
        private static bool NewKindAhead(WorldStreamer s, float pz, bool anyKind, float far = 30f)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
            {
                foreach (GameObject go in c.Obstacles) if (Ahead(go, pz, anyKind, far)) return true;
                foreach (GameObject go in c.Pads) if (Ahead(go, pz, anyKind, far)) return true;
            }
            return false;
        }

        private static bool Ahead(GameObject go, float pz, bool anyKind, float far)
        {
            ObstacleInfo i = go.GetComponent<ObstacleInfo>();
            if (i == null) return false;
            bool isNew = anyKind || (i.Kind != ObstacleKind.Block && i.Kind != ObstacleKind.Low && i.Kind != ObstacleKind.High);
            float d = i.ZStart - pz;
            return isNew && d > 6f && d < far;
        }

        private static int FreeLane(WorldStreamer s, float z0, float z1)
        {
            for (int lane = 0; lane < 3; lane++)
            {
                bool busy = false;
                foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                    foreach (ChunkObstacle o in c.Meta.Obstacles)
                        if ((o.Lane == lane || o.ToLane == lane || o.Kind == ObstacleKind.Ramp) && c.StartZ + o.ZEnd > z0 - 4f && c.StartZ + o.ZStart < z1 + 4f) busy = true;
                if (!busy) return lane;
            }
            return -1;
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator Capture_FiveBiomes_RoadObstacleFlyerDrop_PhoneAndDesktop()
        {
            string dir = WorldAuditTests.OutputDir;
            Directory.CreateDirectory(dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            if (w.Fever != null) w.Fever.enabled = false;
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            w.Sky.Fever01 = 0f;
            w.Clouds.Fever01 = 0f;
            w.Theme.AutoTick = false;
            var cc = w.Player.player.GetComponent<CharacterController>();
            var bot = new VarietyBot(w.World, w.Player);
            SkyDropDirector d = w.SkyDrops;
            Assert.IsNotNull(d);
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            var log = new StringBuilder();
            for (int b = 0; b < 5; b++)
            {
                float start = b * ZoneRules.ZoneMeters + 30f;
                float t0 = WorldVarietySceneTests.TimeToReach(start);
                w.Pixel.enabled = true;
                w.Pixel.Rebuild(390, 844);
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Player.DebugSetRunSeconds(t0);
                w.World.ForceZone = b + 1;
                w.World.StartMeters = start;
                w.World.StartRunSeconds = t0;
                w.World.Begin(6100 + b);
                bot.Reset();
                float z0 = w.Player.player.transform.position.z;
                bool found = false, injected = false;
                int f = 0;
                for (; f < 9000 && !found; f++)
                {
                    bot.Step();
                    w.Theme.Distance = start + 90f + Mathf.Min(w.Player.player.transform.position.z - z0, 380f); // ForceZone: tema bolgede kalsin
                    w.Theme.Tick(Dt);
                    yield return null;
                    if (f < 120) continue;
                    float pz = w.Player.player.transform.position.z;
                    // Gece'de Drop seyrek: inmis (yerde duran) tehlike de sayilir.
                    bool sky = b == 0 || (b == 1 ? d.ActiveFlyers > 0
                        : b == 4 ? d.ActiveFlyers > 0 && (d.ActiveTelegraphs > 0 || d.FallingDrops > 0 || d.ActiveDrops > 0)
                        : d.ActiveTelegraphs > 0 && d.FallingDrops > 0);
                    found = sky && NewKindAhead(w.World, pz, b == 0 || (b == 4 && f > 2000), b == 4 ? 50f : 30f); // Gece: BoostPad v > 20 de seyrek; 2000 kareden sonra herhangi bir engel
                    // Gece'de Drop kalibi seyrek (C_DropShare olcer): 1200 karede gelmezse yeni turun yaninda bir Drop
                    // parcasi beslenir (SkyDropDirector'in gercek yolu; serit engelsiz secilir). Raporda "enjekte".
                    if (b == 4 && !found && !injected && f > 1200 && d.ActiveFlyers > 0 && NewKindAhead(w.World, pz + 30f, false))
                    {
                        int lane = FreeLane(w.World, pz + 40f, pz + 52f);
                        if (lane >= 0)
                        {
                            d.OnChunkSpawned(Bendrunner.Tests.SkyDrop.LevelSky.DropChunk(4, lane), pz + 40f);
                            injected = true;
                        }
                    }
                }
                if (injected) log.Append("(Drop enjekte) ");
                log.AppendLine("biyom " + b + ": kare " + f + (found ? " bulundu" : " BULUNAMADI (son kare)") + ", ucan " + d.ActiveFlyers + ", dusen " + d.FallingDrops + ", halka " + d.ActiveTelegraphs + " (toplam halka " + d.TelegraphCount + ", inen " + d.LandedCount + ", atlanan " + d.SkippedCount + ", bekleyen " + d.PendingDrops + ")");
                Time.timeScale = 0f;
                for (int k = 0; k < 2; k++)
                {
                    int W = sizes[k][0], H = sizes[k][1];
                    w.Pixel.Rebuild(W, H);
                    w.Pixel.enabled = false;
                    w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                    yield return null;
                    yield return null;
                    Save(w.Pixel, W, H, Path.Combine(dir, "integrated_" + b + "_" + Slugs[b] + "_" + tags[k] + ".png"));
                }
                Time.timeScale = 1f;
            }
            // Bosluk parcasi: profil mesh'inden kesilmis delik (Nane, bolge 2 ogreticisi), telefon + masaustu.
            {
                float start = ZoneRules.ZoneMeters + 30f;
                float t0 = WorldVarietySceneTests.TimeToReach(start);
                w.Pixel.enabled = true;
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Player.DebugSetRunSeconds(t0);
                w.World.ForceZone = 2;
                w.World.StartMeters = start;
                w.World.StartRunSeconds = t0;
                w.World.Begin(31);
                bot.Reset();
                bool gapFound = false;
                for (int f = 0; f < 6000 && !gapFound; f++)
                {
                    bot.Step();
                    w.Theme.Distance = start + 90f;
                    w.Theme.Tick(Dt);
                    yield return null;
                    float pz = w.Player.player.transform.position.z;
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                        foreach (GameObject go in c.Pads)
                        {
                            ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                            if (i.Kind == ObstacleKind.Gap && i.ZStart - pz > 9f && i.ZStart - pz < 12f) gapFound = true;
                        }
                }
                log.AppendLine("bosluk karesi: " + (gapFound ? "bulundu" : "BULUNAMADI"));
                Time.timeScale = 0f;
                for (int k = 0; k < 2; k++)
                {
                    int W = sizes[k][0], H = sizes[k][1];
                    w.Pixel.Rebuild(W, H);
                    w.Pixel.enabled = false;
                    w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                    yield return null;
                    yield return null;
                    Save(w.Pixel, W, H, Path.Combine(dir, "integrated_gap_nane_" + tags[k] + ".png"));
                }
                Time.timeScale = 1f;
            }
            File.WriteAllText(Path.Combine(dir, "integrated-capture.txt"), log.ToString());
            Debug.Log("[AUDIT-CAP] " + log);
        }

        private static void Save(Bendrunner.Render.PixelRenderer pixel, int W, int H, string path)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture rt = pixel.Texture;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            small.Apply();
            RenderTexture.active = prev;
            Color32[] src = small.GetPixels32();
            var dst = new Color32[W * H];
            RectInt vp = pixel.Grid.Viewport;
            int scale = pixel.Grid.Scale;
            Color32 side = Bendrunner.Core.Visual.Palette.SkyTop;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int sx = (x - vp.x) / scale, sy = (y - vp.y) / scale;
                    if (x < vp.x || y < vp.y || sx >= rt.width || sy >= rt.height) { dst[y * W + x] = new Color32(side.r, side.g, side.b, 255); continue; }
                    Color32 c = src[sy * rt.width + sx];
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(path, big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(big);
        }
    }
}
