using System.Collections;
using System.IO;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Wiring;
using Bendrunner.World;
using Bendrunner.Tests.Variety;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.RoadColorful
{
    /// <summary>
    /// Renkli yol ve anlamli viraj kareleri (gercek Level sahnesi, oyun kosarken): 5 biyom x (biyom basi 0 m, biyom basindan
    /// 5 sn kosu sonra, biyomun 300. metresi) x (telefon 390x844, masaustu 1280x720). Grafikli:
    /// -testFilter Bendrunner.Tests.RoadColorful.RoadColorfulCaptureTests, BENDRUNNER_SHOTS = cikis klasoru,
    /// ROAD_TAG = "old" ya da "new" (dosya adi oneki; eski kod uzerinde "old" kosulur). Engel, coin ve Pufo gorunur (gercek oyun);
    /// carpisma agi acik, VarietyBot serit secer. Her karede kuresel _CurveX ve egrilik hedefi road_curve_TAG.txt'ye yazilir.
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class RoadColorfulCaptureTests
    {
        private static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private static string Tag
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("ROAD_TAG");
                return string.IsNullOrEmpty(e) ? "new" : e;
            }
        }

        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator CaptureRoadColorful()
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
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            w.Theme.AutoTick = false;
            var cc = w.Player.player.GetComponent<CharacterController>();
            var bot = new VarietyBot(w.World, w.Player);
            var log = new StringBuilder();
            log.AppendLine("kare | _CurveX | _CurveStrength | yol orta cizgisinin x kaymasi (ekran pikseli) 30 m / 60 m / 90 m (CurvedCode: dx_ndc = _CurveX x d, d goz uzakligi)");

            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                for (int b = 0; b < 5; b++)
                {
                    float zoneStart = b * ZoneRules.ZoneMeters;
                    // (1) biyom basi + (2) ayni kosudan 5 sn sonra
                    yield return BeginAt(w, cc, bot, b, zoneStart + 2f);
                    float z0 = w.Player.player.transform.position.z;
                    float startDist = zoneStart + 2f;
                    System.Action theme = () =>
                    {
                        w.Theme.Distance = startDist + (w.Player.player.transform.position.z - z0);
                        w.Theme.Tick(Dt);
                    };
                    for (int f = 0; f < 20; f++) { bot.Step(); theme(); yield return null; }
                    Shot(w, W, H, b, "0m", tags[d], log);
                    for (int f = 0; f < 300; f++) { bot.Step(); theme(); yield return null; }
                    Shot(w, W, H, b, "5s", tags[d], log);

                    // (3) biyomun 300. metresi
                    yield return BeginAt(w, cc, bot, b, zoneStart + 300f);
                    z0 = w.Player.player.transform.position.z;
                    startDist = zoneStart + 300f;
                    for (int f = 0; f < 90; f++) { bot.Step(); theme(); yield return null; }
                    Shot(w, W, H, b, "300m", tags[d], log);

                    // (4) viraj karesi (Sabah ve Gun batimi): S tepesine kadar kos (|_CurveX| >= 0,0038, en cok 20 sn), ada dengesinin
                    // isareti ile egriligin isareti ayni mi yaz.
                    if (b == 0 || b == 2)
                    {
                        int guard = 0;
                        while (Mathf.Abs(Shader.GetGlobalFloat("_CurveX")) < 0.0038f && guard++ < 1200) { bot.Step(); theme(); yield return null; }
                        float cx = Shader.GetGlobalFloat("_CurveX");
                        LateralBend lat = w.Lateral;
                        log.AppendLine("curve_" + Tag + "_" + b + "_" + tags[d] + " | ada dengesi " + (lat != null ? lat.IslandBalance.ToString("0.00") : "-")
                                       + " | hedef " + (lat != null ? lat.Target.ToString("0.00") : "-") + " | ayni yon " + (lat != null && lat.IslandBalance * cx > 0f ? "evet" : (lat != null && Mathf.Abs(lat.IslandBalance) < 0.05f ? "ada yok (ritim)" : "hayir")));
                        Save(w.Pixel, W, H, "curve_" + Tag + "_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        log.AppendLine("curve_" + Tag + "_" + b + "_" + Slugs[b] + "_" + tags[d] + " | " + cx.ToString("0.000000") + " | " + Shader.GetGlobalFloat("_CurveStrength").ToString("0.000000") + " | " + ShiftPx(w.Pixel, cx));
                    }
                }
            }
            w.World.ForceZone = 0;
            File.WriteAllText(Path.Combine(OutputDir, "road_curve_" + Tag + ".txt"), log.ToString());
        }

        private static IEnumerator BeginAt(GameWiring w, CharacterController cc, VarietyBot bot, int biome, float start)
        {
            float t0 = WorldVarietySceneTests.TimeToReach(start);
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
            cc.enabled = true;
            w.Player.DebugSetRunSeconds(t0);
            w.World.ForceZone = biome + 1;
            w.World.StartMeters = start;
            w.World.StartRunSeconds = t0;
            w.World.Begin(9100 + biome);
            bot.Reset();
            w.Theme.Distance = start;
            w.Theme.Tick(Dt);
            yield return null;
        }

        private static void Shot(GameWiring w, int W, int H, int b, string moment, string size, StringBuilder log)
        {
            string name = "road_" + Tag + "_" + b + "_" + Slugs[b] + "_" + moment + "_" + size;
            float cx = Shader.GetGlobalFloat("_CurveX");
            log.AppendLine(name + " | " + cx.ToString("0.000000") + " | " + Shader.GetGlobalFloat("_CurveStrength").ToString("0.000000") + " | " + ShiftPx(w.Pixel, cx));
            Save(w.Pixel, W, H, name);
        }

        /// <summary>
        /// Yol orta cizgisinin (x = 0) d goz uzakligindaki yatay kaymasi, ekran pikseli: CurvedCode clip.x += _CurveX x d^2,
        /// clip.w = d -&gt; NDC kaymasi _CurveX x d; piksel = 0,5 x NDC x gorunum genisligi (ic RT x olcek).
        /// </summary>
        public static string ShiftPx(PixelRenderer pixel, float curveX)
        {
            float vw = pixel.Grid.Viewport.width;
            float[] ds = { 30f, 60f, 90f };
            var sb = new StringBuilder();
            for (int i = 0; i < ds.Length; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append((0.5f * curveX * ds[i] * vw).ToString("0.0"));
            }
            return sb.ToString();
        }

        private static void Save(PixelRenderer pixel, int W, int H, string name)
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
            Object.Destroy(small);
            Object.Destroy(big);
        }
    }
}
