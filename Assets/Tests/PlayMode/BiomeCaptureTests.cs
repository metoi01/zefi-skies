using System.Collections;
using System.IO;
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
    /// Dunya cesitliligi ekran kareleri (gercek Level sahnesi): 5 biyom x (telefon 390x844, masaustu 1280x720) ve
    /// Nane -> Gun batimi gecisinin ortasi. Grafikli: -testFilter Bendrunner.Tests.BiomeDecor.BiomeCaptureTests
    /// -> Logs/captures/wc/.
    /// Oyuncu her biyomun mesafesine isinlanir (dunya akisi ada ve dekoru o biyomdan kurar), tema mesafesi elle verilir.
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class BiomeCaptureTests
    {
        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };

        private System.Func<bool> _net;

        // Adacayi (Palette.Accent) payi siniri: ekran piksellerinin en cok %6'si, RGB uzakligi <= SageDistance.
        private const float SageLimit = 0.06f;
        private const int SageDistance = 30;

        // true: kare almadan once Pufo'nun onundeki engelin gecmesini bekle (kamera ile Pufo arasinda engel kalmasin).
        // BIOME_CAPTURE_NOWAIT=1 ile kapatilir: ilk surumdeki "Pufo kutunun arkasinda" kare yeniden uretilir.
        private static readonly bool WaitForClear = System.Environment.GetEnvironmentVariable("BIOME_CAPTURE_NOWAIT") != "1";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureBiomes()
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
            if (w.Shield != null) w.Shield.gameObject.SetActive(false); // kalkan halkasi kareleri kirletmesin
            // Uzun beklemede bot coin toplar, Fever acilip gok sicak tona kayar (gece karesi sabah tonunda cikmisti): kapat.
            if (w.Fever != null) w.Fever.enabled = false;
            w.Sky.Fever01 = 0f;
            w.Clouds.Fever01 = 0f;

            var cc = w.Player.player.GetComponent<CharacterController>();
            Assert.IsNotNull(w.Biome, "GameWiring BiomeScene'i kurmadi");

            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);

                // Dunya akisi yalniz ileri isinlanir: her cihazda yeniden kur (kosu mesafesi 0 = oyuncunun basladigi yer).
                yield return GoTo(w, cc, 0f);
                w.World.Begin(w.World.Seed);
                yield return Frames(5);
                for (int b = 0; b < 5; b++)
                {
                    if (b == 2)
                    {
                        // Gecis ortasi: Nane (1) -> Gun batimi (2), yayin %50'si
                        yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * 2f - ThemeTuning.TransitionMeters * 0.5f);
                        yield return Frames(200);
                        yield return ClearLane(w);
                        Save(w.Pixel, W, H, "blend_nane_gun_batimi_" + tags[d]);
                    }
                    yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * b + 120f);
                    yield return Frames(240);
                    yield return ClearLane(w);
                    Debug.Log("[WC] " + tags[d] + " biyom " + b + " From " + w.Biome.From + " To " + w.Biome.To + " ambiyans " + w.Biome.Ambient.ActiveCount
                        + " halka " + w.Biome.Ring.ActiveCount);
                    Save(w.Pixel, W, H, "biome_" + b + "_" + Slugs[b] + "_" + tags[d]);
                }
            }
        }

        // Pufo'nun seridinde, kamera (z - 8,6) ile Pufo (z + 1) arasinda engel var mi?
        private static bool LaneBlocked(GameWiring w)
        {
            Vector3 p = w.Player.player.transform.position;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject o in c.Obstacles)
                {
                    if (!o.activeInHierarchy) continue;
                    ObstacleInfo info = o.GetComponent<ObstacleInfo>();
                    if (Mathf.Abs(o.transform.position.x - p.x) > 2.6f) continue;
                    if (info.ZEnd >= p.z - 9f && info.ZStart <= p.z + 1.5f) return true;
                }
            return false;
        }

        private IEnumerator ClearLane(GameWiring w)
        {
            bool blocked = LaneBlocked(w);
            Debug.Log("[WC] seritte engel (Pufo ile kamera arasi): " + blocked + (WaitForClear ? " (beklenecek)" : " (beklenmiyor)"));
            if (!WaitForClear) yield break;
            // Serit bosalir bosalmaz (ayni karede) kare alinir: oyuncu kosmaya devam eder, bekleyince bir sonraki engel gelir.
            for (int i = 0; i < 900 && LaneBlocked(w); i++) yield return null;
            Assert.IsFalse(LaneBlocked(w), "kare icin serit bos olmali");
        }

        private IEnumerator GoTo(GameWiring w, CharacterController cc, float distance)
        {
            Vector3 p = w.Player.player.transform.position;
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(p.x, p.y, 4f + distance);
            cc.enabled = true;
            w.Theme.Distance = distance;
            yield return null;
        }

        private static void Save(PixelRenderer pixel, int W, int H, string name)
        {
            float sage = SaveImpl(pixel, W, H, name);
            Debug.Log("[WC] adacayi payi " + name + " = " + (sage * 100f).ToString("0.00") + " %");
            Assert.LessOrEqual(sage, SageLimit, name + ": adacayi payi <= %6");
        }

        private static float SaveImpl(PixelRenderer pixel, int W, int H, string name)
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
            int sageCount = 0;
            Color32 accent = Palette.Accent;
            for (int i = 0; i < src.Length; i++)
            {
                int dr = src[i].r - accent.r, dg = src[i].g - accent.g, db = src[i].b - accent.b;
                if (dr * dr + dg * dg + db * db <= SageDistance * SageDistance) sageCount++;
            }
            float sageShare = sageCount / (float)src.Length;
            // PixelRenderer ile ayni yerlesim: yatay ekranda ortalanmis 9:16 cerceve (Grid.Viewport), tamsayi olcek,
            // yanlar Palette.SkyTop. (Onceki surum RT'yi pencereye ORANTISIZ gerip Pufo'yu yassi, gunesi oval yapiyordu:
            // yalniz cekim hatasiydi, oyun degil.)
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
            return sageShare;
        }
    }
}
