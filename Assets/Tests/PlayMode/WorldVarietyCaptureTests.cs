using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.World;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Engel cesitliligi ekran kareleri (gercek Level sahnesi, telefon 390x844): her yeni tur (akistaki ogretici kalibindan, kendi
    /// biyomunda) ve 5 biyomun Block/Low/High derisi (uc serit yan yana). Grafikli:
    /// -testFilter Bendrunner.Tests.Variety.WorldVarietyCaptureTests -> BENDRUNNER_SHOTS
    /// (docs/art/captures/world-variety/obstacles/ altina kopyalanir).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class WorldVarietyCaptureTests
    {
        private const int W = 390, H = 844;
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;
        private readonly List<GameObject> _made = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private IEnumerator Setup(GameWiring w)
        {
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            w.enabled = false;
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            if (w.Fever != null) w.Fever.enabled = false;
            w.Sky.Fever01 = 0f;
            w.Clouds.Fever01 = 0f;
            w.Pixel.Rebuild(W, H);
            w.Pixel.enabled = false;
            w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
        }

        private IEnumerator StartZone(GameWiring w, int zone, int seed, int forceZone = -1)
        {
            float start = (zone - 1) * ZoneRules.ZoneMeters + 30f;
            if (forceZone < 0) forceZone = zone;
            var cc = w.Player.player.GetComponent<CharacterController>();
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
            cc.enabled = true;
            w.Player.DebugSetRunSeconds(WorldVarietySceneTests.TimeToReach(start));
            w.World.ForceZone = forceZone;
            w.World.StartMeters = start;
            w.World.StartRunSeconds = WorldVarietySceneTests.TimeToReach(start);
            w.World.Begin(5150 + zone);
            w.Theme.Distance = start + 90f;
            yield return Frames(3);
        }

        private static ObstacleInfo Find(WorldStreamer s, ObstacleKind kind, float afterZ)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
            {
                foreach (GameObject go in c.Obstacles)
                {
                    ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                    if (i.Kind == kind && i.ZStart > afterZ) return i;
                }
                foreach (GameObject go in c.Pads)
                {
                    ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                    if (i.Kind == kind && i.ZStart > afterZ) return i;
                }
            }
            return null;
        }

        // Oyuncu nesneye 'distance' kalana dek kosar (gerekirse once yakinina isinlanir; kamera yayla oturur).
        private static IEnumerator RunUntil(GameWiring w, ObstacleInfo target, float distance)
        {
            Transform p = w.Player.player.transform;
            float v = Mathf.Max(1f, w.Player.forwardSpeed);
            float settle = v * 45f * Dt;
            if (target.ZStart - p.position.z > distance + settle + 1f)
            {
                var cc = w.Player.player.GetComponent<CharacterController>();
                cc.enabled = false;
                p.position = new Vector3(p.position.x, 0f, target.ZStart - distance - settle);
                cc.enabled = true;
            }
            for (int i = 0; i < 600 && target.ZStart - p.position.z > distance; i++) yield return null;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator CaptureNewKinds_AndBiomeSkins()
        {
            string dir = OutputDir;
            Directory.CreateDirectory(dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            yield return Setup(w);

            var shots = new (ObstacleKind kind, int zone, float dist, string name)[]
            {
                (ObstacleKind.Gap, 2, 7f, null), (ObstacleKind.SpringPad, 2, 10f, null), (ObstacleKind.MovingBlock, 3, -2.5f, null),
                (ObstacleKind.MovingBlock, 3, 3f, "movingblock_1_once_gun_batimi_phone"), (ObstacleKind.MovingBlock, 3, -1.2f, "movingblock_2_kayarken_gun_batimi_phone"),
                (ObstacleKind.MovingBlock, 3, -7f, "movingblock_3_kaymis_gun_batimi_phone"),
                (ObstacleKind.Ramp, 3, 11f, null), (ObstacleKind.SwingBar, 4, 11f, null), (ObstacleKind.Tunnel, 4, 11f, null), (ObstacleKind.BoostPad, 5, 9f, null),
                (ObstacleKind.Ramp, 3, -2.2f, "pufo_on_ramp_gun_batimi_phone"), (ObstacleKind.SpringPad, 2, -0.3f, "pufo_on_springpad_nane_phone")
            };
            foreach (var s in shots)
            {
                yield return StartZone(w, s.zone, 1);
                ObstacleInfo target = Find(w.World, s.kind, w.Player.player.transform.position.z + 2f);
                Assert.IsNotNull(target, s.kind + " akista yok (bolge " + s.zone + ")");
                float dist = s.dist;
                if (s.kind == ObstacleKind.MovingBlock) dist = target.GetComponent<MovingBlockMotion>().TriggerDistance + s.dist; // tetige gore
                // Pufo hedefin seridine (kadraj ortasi); aradaki engeller gizli (kalkan acik, kare temiz).
                int lane = s.kind == ObstacleKind.Ramp ? 1 : target.Lane;
                for (int k = 0; k < 2 && w.Player.LaneTarget != lane; k++)
                    InputManager.Inject(lane < w.Player.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
                var hidden = new List<GameObject>();
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    foreach (GameObject go in c.Obstacles)
                    {
                        ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                        if (i != target && go.activeSelf) { go.SetActive(false); hidden.Add(go); }
                    }
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    foreach (GameObject go in c.Pads)
                    {
                        ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                        if (i != target && i.Kind != ObstacleKind.Gap && go.activeSelf) { go.SetActive(false); hidden.Add(go); }
                    }
                yield return RunUntil(w, target, dist);
                Save(w.Pixel, s.name ?? "obstacle_" + s.kind.ToString().ToLowerInvariant() + "_" + Slugs[s.zone - 1] + "_phone");
                foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
            }

            // SwingBar High kilidi (akista ogretici Low; High'i tek basina kur, kilitli poz).
            yield return StartZone(w, 4, 3);
            {
                float pz = w.Player.player.transform.position.z;
                var hiddenH = new List<GameObject>();
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads, c.Coins })
                        foreach (GameObject go in list)
                            if (go.activeSelf && go.transform.position.z < pz + 40f) { go.SetActive(false); hiddenH.Add(go); }
                GameObject sb = ObstacleFactory.Create(ObstacleKind.SwingBar, 3);
                _made.Add(sb);
                sb.transform.position = new Vector3(WorldLayout.LaneX(w.Player.LaneTarget), 0f, pz + 11f);
                ObstacleFactory.SetSwingLane(sb, w.Player.LaneTarget);
                SwingBarMotion m = sb.GetComponent<SwingBarMotion>();
                m.Configure(ObstacleKind.High, 30f);
                m.Pose(5f, false);
                yield return null;
                m.Pose(5f, false);
                Save(w.Pixel, "obstacle_swingbar_high_alacakaranlik_phone");
                Object.Destroy(sb);
                foreach (GameObject go in hiddenH) if (go != null) go.SetActive(true);
            }

            // Karsilastirma sayfasi: Ramp / MovingBlock / SwingBar / SpringPad / Gap yan yana (yarim olcek).
            Compose("compare_ramp_movingblock_swingbar_springpad_gap_phone", new[]
            {
                "obstacle_ramp_gun_batimi_phone", "obstacle_movingblock_gun_batimi_phone", "obstacle_swingbar_alacakaranlik_phone",
                "obstacle_springpad_nane_phone", "obstacle_gap_nane_phone"
            });

            // Biyom derileri: Block (sol), Low (orta), High (sag) yan yana, akistaki engeller gecici gizli.
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                yield return StartZone(w, b + 1, 2, 1); // akista yalniz bolge 1 kaliplari (bosluk/yastik yok); gorunum biyom b
                for (int k = 0; k < 2 && w.Player.LaneTarget != 1; k++)
                    InputManager.Inject(1 < w.Player.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
                yield return Frames(45);
                float pz = w.Player.player.transform.position.z;
                var hidden = new List<GameObject>();
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                {
                    foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads, c.Coins, c.PowerUps })
                        foreach (GameObject go in list)
                            if (go.activeSelf && go.transform.position.z > pz - 3f && go.transform.position.z < pz + 45f) { go.SetActive(false); hidden.Add(go); }
                }
                ObstacleKind[] skin = { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High };
                var placed = new List<GameObject>();
                for (int lane = 0; lane < 3; lane++)
                {
                    GameObject go = ObstacleFactory.Create(skin[lane], b);
                    go.transform.position = new Vector3(WorldLayout.LaneX(lane), 0f, pz + 13f);
                    placed.Add(go);
                    _made.Add(go);
                }
                yield return null;
                Save(w.Pixel, "skins_" + b + "_" + Slugs[b] + "_phone");
                foreach (GameObject go in placed) go.SetActive(false);
                // Tek High kemeri orta seritte (5 biyom yan yana sayfasi icin).
                GameObject high = ObstacleFactory.Create(ObstacleKind.High, b);
                high.transform.position = new Vector3(WorldLayout.LaneX(1), 0f, pz + 11f);
                placed.Add(high);
                _made.Add(high);
                yield return null;
                Save(w.Pixel, "high_" + b + "_" + Slugs[b] + "_phone");
                foreach (GameObject go in placed) Object.Destroy(go);
                foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
                yield return null;
            }
            Compose("compare_high_5_biomes_phone", new[]
            {
                "high_0_sabah_phone", "high_1_nane_phone", "high_2_gun_batimi_phone", "high_3_alacakaranlik_phone", "high_4_gece_phone"
            });
            w.World.ForceZone = 0;
            w.World.StartMeters = 0f;
            w.World.StartRunSeconds = 0f;
        }

        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private static void Compose(string name, string[] parts)
        {
            int w = W / 2, h = H / 2;
            var dst = new Color32[w * parts.Length * h];
            for (int k = 0; k < parts.Length; k++)
            {
                var tex = new Texture2D(2, 2);
                tex.LoadImage(File.ReadAllBytes(Path.Combine(OutputDir, parts[k] + ".png")));
                Color32[] src = tex.GetPixels32();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        dst[y * w * parts.Length + k * w + x] = src[(y * 2) * tex.width + x * 2];
                Object.Destroy(tex);
            }
            var outTex = new Texture2D(w * parts.Length, h, TextureFormat.RGB24, false);
            outTex.SetPixels32(dst);
            outTex.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), outTex.EncodeToPNG());
            Debug.Log("[TDCAP] " + name);
            Object.Destroy(outTex);
        }

        // BiomeCaptureTests ile ayni yerlesim: PixelRenderer RT'si tamsayi olcekle 9:16 cerceveye.
        private static void Save(PixelRenderer pixel, string name)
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
            Color32 side = Palette.SkyTop;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int sx = (x - vp.x) / scale, sy = (y - vp.y) / scale;
                    if (x < vp.x || y < vp.y || sx >= rt.width || sy >= rt.height)
                    {
                        dst[y * W + x] = new Color32(side.r, side.g, side.b, 255);
                        continue;
                    }
                    Color32 c = src[sy * rt.width + sx];
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), big.EncodeToPNG());
            Debug.Log("[TDCAP] " + name);
            Object.Destroy(small);
            Object.Destroy(big);
        }
    }
}
