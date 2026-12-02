using System.Collections;
using System.Collections.Generic;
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

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Engel cesitliligi olcumleri (GPU'lu; -nographics KULLANMA):
    ///  1. Gercek Level sahnesinde VarietyBot her biyomda 60 sn (oyun saati) kosar: engel temasi (Crash/Stumble adayi)
    ///     ve GapFall sayilir (Shield acik tutulur: kosu surer, temaslar sayilir). Ayni kosuda biyom basina ortalama
    ///     draw call ve aktif dunya nesnesi. Tablo [TDBOT]/[TDDC] satirlari ve BENDRUNNER_SHOTS/td-bot.txt.
    ///  2. Sahnesiz duzenek: her tur x biyom icin tek nesnenin ekledigi draw call (acik/kapali kare kare donusumlu).
    /// </summary>
    [Category("Measure")]
    public class WorldVarietySceneTests
    {
        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private System.Func<bool> _net;
        private System.Action<ContactInfo> _onContact;
        private System.Action _onGap;
        private readonly List<GameObject> _made = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            if (_onContact != null) PlayerEvents.ObstacleContact -= _onContact;
            if (_onGap != null) PlayerEvents.GapFall -= _onGap;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private static string ChunkText(WorldStreamer s, float z)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
            {
                if (z < c.StartZ - 20f || z > c.EndZ) continue;
                var sb = new StringBuilder("{" + c.Meta.Id + " @" + c.StartZ.ToString("0.0") + ":");
                foreach (ChunkObstacle o in c.Meta.Obstacles)
                    sb.Append(" " + o.Kind + "/" + o.Lane + "/" + (c.StartZ + o.ZStart).ToString("0.0"));
                sb.Append("} ");
                return sb.ToString();
            }
            return "";
        }

        /// <summary>Hiz egrisiyle kosu mesafesinin (m) ulasildigi kosu suresi (sn).</summary>
        public static float TimeToReach(float meters)
        {
            DifficultyCurve curve = new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
            float t = 0f, d = 0f;
            while (d < meters)
            {
                d += curve.Speed(t) * 0.01f;
                t += 0.01f;
            }
            return t;
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator Bot_SixtySecondsInEachBiome_NoContacts_DrawCallsAndActiveObjectsReported()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            // Bu olcum parca kanitini (TryFindPath, o anki hizla) sinar. Fever hizi (1,1-1,2 v) ayrik kanit hizlarinin
            // (v_lo, v, min(1,3 v, 31,2)) arasinda: dengeli Fever'la bile 6 biyomda 5 plan hatasi olculdu (2026-12-01).
            // Tasarim karari: ek kanit yok (Fever'da ve yay donusunde dokunulmazlik var); bu olcum Fever'siz.
            DisableFeverBoost(w);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var contacts = new List<string>();
            int contactCount = 0, gapFalls = 0;
            VarietyBot bot = null;
            _onContact = c =>
            {
                contactCount++;
                if (contacts.Count < 12)
                    contacts.Add("f" + Time.frameCount + " h " + w.Player.player.GetComponent<CharacterController>().height + " " + ChunkText(w.World, c.Box.min.z) + (bot != null ? "[" + bot.Explain(c.ObstacleId) + "] <<" + bot.RecentActions + ">> " + ChunkText(w.World, c.Box.min.z - 19f) : "") + c.Kind + " id " + c.ObstacleId + " prev " + c.PrevPos.ToString("F2") + " pos " + c.Pos.ToString("F2")
                                 + " kutu " + c.Box.min.ToString("F2") + "-" + c.Box.max.ToString("F2"));
            };
            _onGap = () => gapFalls++;
            PlayerEvents.ObstacleContact += _onContact;
            PlayerEvents.GapFall += _onGap;
            yield return Frames(30);
            w.enabled = false; // tema mesafesi elle (biyomun gorunumu)
            if (w.Fever != null) w.Fever.enabled = false;
            w.Pixel.Rebuild(390, 844);

            var cc = w.Player.player.GetComponent<CharacterController>();
            bot = new VarietyBot(w.World, w.Player);
            var table = new StringBuilder();
            table.AppendLine("biyom | sure sn | metre | hiz bas-son | temas | GapFall | plan hatasi | komut (zipla/egil/serit) | parca (set-piece) | ort. draw call | en cok aktif dunya nesnesi");
            int totalContacts = 0, totalGap = 0, totalPlanFail = 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            using (ProfilerRecorder dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    float startMeters = b * ZoneRules.ZoneMeters + 30f;
                    float t0 = TimeToReach(startMeters);
                    cc.enabled = false;
                    w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                    cc.enabled = true;
                    w.Player.DebugSetRunSeconds(t0);
                    w.World.ForceZone = b + 1;
                    w.World.StartMeters = startMeters;
                    w.World.StartRunSeconds = t0;
                    w.World.Begin(9100 + b);
                    w.Theme.Distance = startMeters + 90f;
                    bot.Reset();
                    contactCount = 0;
                    gapFalls = 0;
                    contacts.Clear();
                    float v0 = w.Player.forwardSpeed, z0 = w.Player.player.transform.position.z;
                    double dcSum = 0;
                    int dcN = 0, maxActive = 0, setPieces = 0, chunks = 0;
                    var seenChunks = new HashSet<string>();
                    int jumps0 = bot.Jumps, slides0 = bot.Slides, sw0 = bot.LaneSwitches, pf0 = bot.PlanFailures;
                    for (int f = 0; f < 3600; f++)
                    {
                        bot.Step();
                        yield return null;
                        if (f >= 60) { dcSum += dc.LastValue; dcN++; }
                        if (f % 120 == 0)
                        {
                            maxActive = Mathf.Max(maxActive, w.World.GetComponentsInChildren<Transform>(false).Length);
                            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                                if (seenChunks.Add(c.StartZ.ToString("0.0", inv)))
                                {
                                    chunks++;
                                    if (c.Length > 19.5f) setPieces++;
                                }
                        }
                        Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "kosu surmeli (kalkan acik)");
                    }
                    float meters = w.Player.player.transform.position.z - z0;
                    string line = b + " | 60 | " + meters.ToString("0", inv) + " | " + v0.ToString("0.0", inv) + "-" + w.Player.forwardSpeed.ToString("0.0", inv)
                        + " | " + contactCount + " | " + gapFalls + " | " + (bot.PlanFailures - pf0)
                        + " | " + (bot.Jumps - jumps0) + "/" + (bot.Slides - slides0) + "/" + (bot.LaneSwitches - sw0)
                        + " | " + chunks + " (" + setPieces + ") | " + (dcSum / dcN).ToString("0.0", inv) + " | " + maxActive;
                    table.AppendLine(line);
                    Debug.Log("[TDBOT] " + line);
                    foreach (string c in contacts) Debug.Log("[TDBOT] biyom " + b + " temas: " + c);
                    totalContacts += contactCount;
                    totalGap += gapFalls;
                    totalPlanFail += bot.PlanFailures - pf0;
                    Assert.LessOrEqual(maxActive, 400, "aktif nesne <= 400");
                }
            }
            w.World.ForceZone = 0;
            w.World.StartMeters = 0f;
            w.World.StartRunSeconds = 0f;
            File.WriteAllText(Path.Combine(OutputDir, "td-bot.txt"), table.ToString());
            Assert.AreEqual(0, totalPlanFail, "her parcada gecilebilir yol bulundu");
            Assert.AreEqual(0, totalContacts, "bot engele degmedi");
            Assert.AreEqual(0, totalGap, "bot bosluga dusmedi");
        }

        // Sahnesiz: kamera + tek nesne; nesne kare kare acilip kapanir, fark = nesnenin draw call'u.
        [UnityTest, Timeout(600000)]
        public IEnumerator DrawCalls_PerKindAndBiome_IsolatedObjectCost()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            GameObject camGo = new GameObject("TdDcCam");
            _made.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 5.4f, -8.6f);
            cam.transform.rotation = Quaternion.Euler(12f, 0f, 0f);
            cam.farClipPlane = 200f;
            // Batch modunda ekrana ciz(il)mez: oyundaki gibi RenderTexture'a (PixelRenderer da RT'ye cizer).
            var rt = new RenderTexture(390, 844, 24);
            cam.targetTexture = rt;
            ObstacleKind[] kinds =
            {
                ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.Gap, ObstacleKind.SpringPad, ObstacleKind.Ramp,
                ObstacleKind.MovingBlock, ObstacleKind.SwingBar, ObstacleKind.Tunnel, ObstacleKind.BoostPad
            };
            var table = new StringBuilder();
            table.AppendLine("tur | biyom 0 | 1 | 2 | 3 | 4 | uc kopya (biyom 2, kopya basina) | kose sayisi (biyom 2)");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                foreach (ObstacleKind k in kinds)
                {
                    var row = new StringBuilder(k.ToString());
                    for (int b = 0; b < ZoneRules.BiomeCount; b++)
                    {
                        float cost = 0f;
                        yield return Measure(rec, Spawn(k, b, 1), r => cost = r);
                        row.Append(" | ").Append(cost.ToString("0.0", inv));
                    }
                    var group = new GameObject("Group" + k);
                    _made.Add(group);
                    for (int lane = 0; lane < 3; lane++) Spawn(k, 2, lane).transform.SetParent(group.transform, true);
                    float three = 0f;
                    yield return Measure(rec, group, r => three = r);
                    row.Append(" | ").Append((three / 3f).ToString("0.00", inv));
                    int verts = 0;
                    foreach (MeshFilter mf in Spawn(k, 2, 1).GetComponentsInChildren<MeshFilter>()) verts += mf.sharedMesh.vertexCount;
                    row.Append(" | ").Append(verts);
                    table.AppendLine(row.ToString());
                    Debug.Log("[TDDC] " + row);
                }
            }
            File.WriteAllText(Path.Combine(OutputDir, "td-drawcalls.txt"), table.ToString());
        }

        private GameObject Spawn(ObstacleKind k, int biome, int lane)
        {
            GameObject go = ObstacleFactory.Create(k, biome);
            _made.Add(go);
            go.transform.position = new Vector3(k == ObstacleKind.Ramp ? 0f : WorldLayout.LaneX(lane), 0f, 14f);
            if (k == ObstacleKind.Gap) ObstacleFactory.SetLength(go, 4f);
            if (k == ObstacleKind.Tunnel) ObstacleFactory.SetLength(go, 6f);
            if (k == ObstacleKind.MovingBlock) go.GetComponent<MovingBlockMotion>().Configure(go.transform.position.x, go.transform.position.x, 0f);
            go.SetActive(false);
            return go;
        }

        private static IEnumerator Measure(ProfilerRecorder rec, GameObject target, System.Action<float> result)
        {
            double on = 0, off = 0;
            int nOn = 0, nOff = 0;
            bool state = true;
            target.SetActive(true);
            foreach (Transform t in target.transform) t.gameObject.SetActive(true);
            yield return null;
            for (int i = 0; i < 40; i++)
            {
                double v = rec.LastValue;
                if (state) { on += v; nOn++; } else { off += v; nOff++; }
                state = !state;
                target.SetActive(state);
                yield return null;
            }
            target.SetActive(false);
            result((float)(on / nOn - off / nOff));
        }
    }
}
