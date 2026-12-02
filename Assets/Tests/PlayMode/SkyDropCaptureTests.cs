using System.Collections;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Dunya cesitliligi ekran kareleri (gercek Level sahnesi, BiomeCaptureTests ile ayni yontem): her biyomda ucan nesne,
    /// telegraph + dusen nesne + hediye (eylem karesi) ve inmis hali. Telefon 390x844 ve masaustu 1280x720.
    /// Grafikli: -testFilter Bendrunner.Tests.SkyDrop.SkyDropCaptureTests -> BENDRUNNER_SHOTS (Logs/captures/th).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class SkyDropCaptureTests
    {
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureSky()
        {
            Directory.CreateDirectory(LevelSky.OutputDir);
            var ls = new LevelSky();
            yield return ls.Open(9);
            GameWiring w = ls.W;
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                for (int b = 1; b <= 4; b++)
                {
                    float distance = ThemeTuning.MetersPerTheme * b + 120f;
                    ls.GoTo(4f + distance, distance);
                    w.World.Begin(w.World.Seed);
                    ls.Dir.Reset();
                    ls.Dir.OnChunkSpawned(LevelSky.Whole(b), ls.Z - 100f);
                    for (int i = 0; i < 240; i++) { ls.Tick(0f); yield return null; }

                    // Ucan: bosta ucan kadrajin ortasina gelene dek (gorunmeyen sureyi birden cok Tick ile hizlandir).
                    FlyerBody f = ls.Dir.FlyerAt(0);
                    for (int i = 0; i < 4000 && !(f.Active && Mathf.Abs(f.Lateral) < 7f); i++)
                    {
                        for (int k = 0; k < 8; k++) ls.Dir.Tick(ls.Z, 0f, Dt);
                        ls.HideWorldObstacles();
                        yield return null;
                    }
                    for (int i = 0; i < 3; i++) { ls.Tick(0f); yield return null; }
                    {
                        Camera cam = w.Pixel.TargetCamera;
                        for (int fi = 0; fi < 2; fi++)
                        {
                            FlyerBody fb = ls.Dir.FlyerAt(fi);
                            Vector3 vp = cam.WorldToViewportPoint(fb.Transform.position);
                            Debug.Log("[SKYFLY] " + tags[d] + " biyom " + b + " ucan" + fi + " aktif " + fb.Active + " tur " + fb.Kind + " konum " + fb.Transform.position + " kadraj " + vp.ToString("0.00") + " gorunur " + fb.Renderer.isVisible);
                        }
                    }
                    Save(w.Pixel, W, H, "sky_" + b + "_" + Slugs[b] + "_flyer_" + tags[d]);
                    if (b == 1) continue;

                    int reached = -2;
                    yield return ls.BuildAllFour(b, n => reached = n);
                    Assert.GreaterOrEqual(reached, 0, "dort grup ayni anda etkin olmadi");
                    for (int i = 0; i < 22; i++) { ls.Tick(12f); yield return null; }
                    Save(w.Pixel, W, H, "sky_" + b + "_" + Slugs[b] + "_action_" + tags[d]);
                    if (d == 0)
                    {
                        // Inmis hal: A ve B yerde, hediye asili (oyuncu ilerler).
                        for (int i = 0; i < 600 && !(ls.Dir.FallingDrops == 0 && ls.Dir.ActiveTelegraphs == 0); i++) { ls.Tick(12f); yield return null; }
                        for (int i = 0; i < 4; i++) { ls.Tick(12f); yield return null; }
                        Save(w.Pixel, W, H, "sky_" + b + "_" + Slugs[b] + "_landed_" + tags[d]);
                    }
                }
            }
            ls.Close();
        }

        // Yakin plan: Gun batimi tasiyici ucak (birakma ani) ve kontur kalinligi (uzak/yakin Drop, 390x844).
        [UnityTest]
        public IEnumerator CaptureExtras()
        {
            Directory.CreateDirectory(LevelSky.OutputDir);
            var ls = new LevelSky();
            yield return ls.Open(9);
            GameWiring w = ls.W;
            w.Pixel.Rebuild(390, 844);
            w.Pixel.enabled = false;
            w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);

            string[] slug = { "", "", "gun_batimi", "alacakaranlik", "gece" };
            for (int biome = 2; biome <= 4; biome++)
            {
                float distance = ThemeTuning.MetersPerTheme * biome + 120f;
                ls.GoTo(4f + distance, distance);
                w.World.Begin(w.World.Seed);
                ls.Dir.Reset();
                ls.Dir.OnChunkSpawned(LevelSky.Whole(biome), ls.Z - 100f);
                for (int i = 0; i < 120; i++) { ls.Tick(0f); yield return null; }

                if (biome == 2)
                {
                    // Yakin plan: bosta ucak kadrajin ortalarinda (ust bantta; gunes ve gemiden ayri).
                    FlyerBody f = ls.Dir.FlyerAt(0);
                    for (int i = 0; i < 4000 && !(f.Active && !f.Carrying && FlyerBody.PlaneScreen01(f.Lateral) > 0.74f && FlyerBody.PlaneScreen01(f.Lateral) < 0.80f); i++)
                    {
                        for (int k = 0; k < 8; k++) ls.Dir.Tick(ls.Z, 0f, Dt);
                        ls.HideWorldObstacles();
                        yield return null;
                    }
                    for (int i = 0; i < 2; i++) { ls.Tick(0f); yield return null; }
                    Save(w.Pixel, 390, 844, "sky_2_gun_batimi_plane_closeup_phone");
                }

                // Serit merkezindeki tehlike: yere indikten sonra (tam gorunur).
                ls.Dir.OnChunkSpawned(LevelSky.DropChunk(biome, 1), ls.Z + 60f - 5f);
                int guard = 0;
                while (!(ls.Dir.DropAt(0).Landed) && guard++ < 1500) { ls.Tick(12f); yield return null; }
                for (int i = 0; i < 2; i++) { ls.Tick(12f); yield return null; }
                Save(w.Pixel, 390, 844, "sky_" + biome + "_" + slug[biome] + "_landed_center_phone");
                for (int i = 0; i < 200; i++) { ls.Tick(12f); yield return null; }

                if (biome == 3)
                {
                    // Kontur kalinligi: dis serit tehlikesi uzak / yakin.
                    ls.Dir.OnChunkSpawned(LevelSky.DropChunk(biome, 2), ls.Z + 60f - 5f);
                    guard = 0;
                    while (ls.Dir.TelegraphCount == 0 && guard++ < 1200) { ls.Tick(12f); yield return null; }
                    for (int i = 0; i < 16; i++) { ls.Tick(12f); yield return null; }
                    Save(w.Pixel, 390, 844, "sky_3_alacakaranlik_outline_far_phone");
                    guard = 0;
                    while (!ls.Dir.DropAt(0).Landed && guard++ < 600) { ls.Tick(12f); yield return null; }
                    for (int i = 0; i < 14; i++) { ls.Tick(12f); yield return null; }
                    Save(w.Pixel, 390, 844, "sky_3_alacakaranlik_outline_near_phone");
                }
            }
            ls.Close();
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
            File.WriteAllBytes(Path.Combine(LevelSky.OutputDir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(big);
        }
    }
}
