using System.Collections;
using System.IO;
using System.Text;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Bulut ic ice gecme teshisi ve dogrulamasi (gercek Level sahnesi, GPU'lu): 5 biyom + gecis x telefon (390x844) /
    /// masaustu (1280x720), her biyomda birkac zaman ornegi. Her ornekte bulut-bulut, bulut-ada ve bulut-dev nesne
    /// kesisimi olculur ve "[CLOUD]" satirlariyla yazilir. BENDRUNNER_SHOTS ve BENDRUNNER_PREFIX ortam degiskenleri:
    /// kare klasoru ve dosya oneki (before_ / after_).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class CloudOverlapCaptureTests
    {
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;

        private static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private static string Prefix
        {
            get { return System.Environment.GetEnvironmentVariable("BENDRUNNER_PREFIX") ?? "before_"; }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureClouds()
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
            w.enabled = false;
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            if (w.Fever != null) w.Fever.enabled = false;
            w.Sky.Fever01 = 0f;
            w.Clouds.Fever01 = 0f;

            var cc = w.Player.player.GetComponent<CharacterController>();
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            var log = new StringBuilder();
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                yield return GoTo(w, cc, 0f);
                w.World.Begin(w.World.Seed);
                yield return Frames(5);
                int[] snaps = d == 0 ? new[] { 0, 1, 2 } : new[] { 0 };
                for (int b = -1; b < 5; b++)
                {
                    if (b == -1)
                    {
                        // gecis ortasi: Nane (1) -> Gun batimi (2)
                        yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * 2f - ThemeTuning.TransitionMeters * 0.5f);
                        yield return Frames(200);
                    }
                    else
                    {
                        yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * b + 120f);
                        yield return Frames(240);
                    }
                    for (int s = 0; s < snaps.Length; s++)
                    {
                        string name = Prefix + (b < 0 ? "blend_nane_gun_batimi" : "biome_" + b + "_" + Slugs[b]) + "_t" + s + "_" + tags[d];
                        Measure(w, tags[d], b, s, log);
                        SaveImpl(w.Pixel, W, H, name);
                        // sonraki zaman ornegi: oyuncu isinlanmadan kosmaya devam eder (bulutlar ve dunya akar)
                        yield return Frames(150);
                    }
                    if (b == 1)
                    {
                        // C5: tam bukulmede (en yuksek dikey + yanal egrilme) bulut gorunumu
                        float k0 = Shader.GetGlobalFloat("_CurveStrength"), x0 = Shader.GetGlobalFloat("_CurveX");
                        Shader.SetGlobalFloat("_CurveStrength", 0.0019f);
                        Shader.SetGlobalFloat("_CurveX", 0.0055f);
                        yield return Frames(3);
                        SaveImpl(w.Pixel, W, H, Prefix + "bend_full_nane_" + tags[d]);
                        Shader.SetGlobalFloat("_CurveStrength", k0);
                        Shader.SetGlobalFloat("_CurveX", x0);
                        yield return Frames(3);
                    }
                }
            }
            File.WriteAllText(Path.Combine(OutputDir, Prefix + "measure.txt"), log.ToString());
        }

        /// <summary>Tek kare icin bulut kesisimlerini olcer ve log'a yazar.</summary>
        public static void Measure(GameWiring w, string tag, int biome, int sample, StringBuilder log)
        {
            Camera cam = w.Pixel.TargetCamera;
            Transform root = w.Clouds.transform.Find("Clouds");
            int n = w.Clouds.CloudCount;
            var rects = new Rect[n];
            var depth = new float[n];
            for (int i = 0; i < n; i++)
            {
                Transform t = root.GetChild(i);
                Vector3 c = cam.transform.InverseTransformPoint(t.position);
                depth[i] = c.z;
                // uyuyan (gizli) bulut gorunmez: olcume girmez
                if (!t.GetComponent<MeshRenderer>().enabled) { rects[i] = new Rect(1e6f, 1e6f, 0.01f, 0.01f); depth[i] = -1e6f; continue; }
                float hw = t.localScale.x * 0.5f, hh = t.localScale.y * 0.5f;
                rects[i] = Rect.MinMaxRect((c.x - hw) / c.z, (c.y - hh) / c.z, (c.x + hw) / c.z, (c.y + hh) / c.z);
            }

            int cc = 0, ci = 0, cg = 0, cr = 0;
            float islandMaxDepth = 0f;
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (w.Clouds.CloudLayer(i) == w.Clouds.CloudLayer(j) && rects[i].Overlaps(rects[j])) { cc++; sb.Append(" cc" + i + "x" + j); }

            foreach (WorldStreamer.ActiveChunk ch in w.World.ActiveChunks)
            {
                foreach (GameObject isl in ch.Islands)
                {
                    if (!isl.activeInHierarchy) continue;
                    Bounds bb = isl.GetComponentInChildren<MeshRenderer>().bounds;
                    float zMin = float.MaxValue, zMax = float.MinValue, xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = bb.center + Vector3.Scale(bb.extents, new Vector3((k & 1) * 2 - 1, ((k >> 1) & 1) * 2 - 1, ((k >> 2) & 1) * 2 - 1));
                        Vector3 c = cam.transform.InverseTransformPoint(p);
                        zMin = Mathf.Min(zMin, c.z); zMax = Mathf.Max(zMax, c.z);
                        if (c.z <= 0.1f) continue;
                        xMin = Mathf.Min(xMin, c.x / c.z); xMax = Mathf.Max(xMax, c.x / c.z);
                        yMin = Mathf.Min(yMin, c.y / c.z); yMax = Mathf.Max(yMax, c.y / c.z);
                    }
                    if (zMax <= 0.1f) continue;
                    islandMaxDepth = Mathf.Max(islandMaxDepth, zMax);
                    Rect ir = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
                    for (int i = 0; i < n; i++)
                        if (depth[i] >= zMin && depth[i] <= zMax && rects[i].Overlaps(ir)) { ci++; sb.Append(" ci" + i); }
                }
            }

            // yol koridoru (|x| < 6,4; y 1,2 altindan 7,5'e): bulut 3B kutusu ile kesisim
            for (int i = 0; i < n; i++)
            {
                Transform t = root.GetChild(i);
                Vector3 p = t.position;
                float hw = t.localScale.x * 0.5f * 0.85f, hh = t.localScale.y * 0.5f * 0.6f;
                if (Mathf.Abs(p.x) - hw < 6.4f && p.y + hh > -1.2f && p.y - hh < 7.5f && Mathf.Abs(p.z - w.Player.player.transform.position.z) < 200f
                    && w.Clouds.CloudLayer(i) == CloudField.LayerNear) { cr++; sb.Append(" cr" + i); }
            }

            BiomeBackdrop bd = w.Biome.Backdrop;
            for (int g = 1; g < 5; g++)
            {
                if (!bd.GiantVisible(g)) continue;
                Bounds gb = bd.GiantWorldBounds(g);
                Vector3 c = cam.transform.InverseTransformPoint(gb.center);
                Rect gr = Rect.MinMaxRect((c.x - gb.extents.x) / c.z, (c.y - gb.extents.y) / c.z, (c.x + gb.extents.x) / c.z, (c.y + gb.extents.y) / c.z);
                for (int i = 0; i < n; i++)
                    if (rects[i].Overlaps(gr)) { cg++; sb.Append(" cg" + i + "g" + g); }
            }
            log.AppendLine("[CLOUD] " + tag + " biyom " + biome + " ornek " + sample + " bulut-bulut(ayni katman) " + cc + " bulut-ada(3B kesisim) " + ci + " bulut-dev(ekran ust uste) " + cg + " yakin-bulut/yol-koridoru " + cr + " ada-en-derin-z " + islandMaxDepth.ToString("0") + sb);
            Debug.Log("[CLOUD] " + tag + " biyom " + biome + " ornek " + sample + " cc=" + cc + " ci=" + ci + " cg=" + cg + sb);
        }

        private static void SaveImpl(PixelRenderer pixel, int W, int H, string name)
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

        private static IEnumerator GoTo(GameWiring w, CharacterController cc, float distance)
        {
            Vector3 p = w.Player.player.transform.position;
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(p.x, p.y, 4f + distance);
            cc.enabled = true;
            w.Theme.Distance = distance;
            yield return null;
        }
    }
}
