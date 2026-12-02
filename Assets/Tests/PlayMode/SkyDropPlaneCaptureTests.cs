using System.Collections;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Tasiyici ucak Drop birakir: her biyomda telefon 390x844 5 kare (giris, dalis, birakma,
    /// dusus, inis) + masaustu 1280x720 birakma karesi. Gercek Level sahnesi. Cikti BENDRUNNER_SHOTS klasorune
    /// (docs/art/captures/world-variety/plane-drop/).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class SkyDropPlaneCaptureTests
    {
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CapturePlaneDrop()
        {
            Directory.CreateDirectory(LevelSky.OutputDir);
            var ls = new LevelSky();
            yield return ls.Open(9);
            GameWiring w = ls.W;
            const float v = 12f;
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
                    float distance = ThemeTuning.MetersPerTheme * b + 120f;
                    ls.GoTo(4f + distance, distance);
                    w.World.Begin(w.World.Seed);
                    ls.Dir.Reset();
                    ls.Dir.OnChunkSpawned(LevelSky.Whole(b), ls.Z - 100f);
                    for (int i = 0; i < 120; i++) { ls.Tick(0f); yield return null; }
                    // Bosta dekor ucanlari kapat (karede yalniz tasiyici okunsun).
                    for (int f = 0; f < 2; f++) if (ls.Dir.FlyerAt(f).Active && !ls.Dir.FlyerAt(f).Owned) ls.Dir.FlyerAt(f).Deactivate();
                    int lane = b % 2 == 0 ? 2 : 0;
                    float dropZ = ls.Z + 95f;
                    ls.Dir.OnChunkSpawned(LevelSky.DropChunk(b, lane), dropZ - 5f);
                    float dTel = SkyDropDirector.TelegraphDistance(v);
                    // Giris: tasiyici (govde + kargo) kadraja tam girdigi ilk kare (kenarda kesik degil); sonra dalis (u = 4 m),
                    // birakma, dusus, inis.
                    Camera cam = w.Pixel.TargetCamera;
                    int g0 = 0;
                    while (g0++ < 900)
                    {
                        ls.Tick(v);
                        yield return null;
                        FlyerBody fc = null;
                        for (int f = 0; f < 2; f++) if (ls.Dir.FlyerAt(f).Active && ls.Dir.FlyerAt(f).Carrying) fc = ls.Dir.FlyerAt(f);
                        if (fc == null) continue;
                        Rect r = SkyDropPlaneRunTests.BentMesh(cam, fc.Transform);
                        Rect rc = SkyDropPlaneRunTests.BentMesh(cam, fc.Cargo);
                        if (Mathf.Min(r.xMin, rc.xMin) > 0.04f && Mathf.Max(r.xMax, rc.xMax) < 0.96f) break;
                    }
                    if (d == 0) Save(w.Pixel, W, H, "plane_drop_" + b + "_" + Slugs[b] + "_1_giris_" + tags[d]);
                    while (dropZ - ls.Z - dTel > 4f) { ls.Tick(v); yield return null; }
                    if (d == 0) Save(w.Pixel, W, H, "plane_drop_" + b + "_" + Slugs[b] + "_2_dalis_" + tags[d]);
                    int guard = 0;
                    while (ls.Dir.TelegraphCount == 0 && guard++ < 600) { ls.Tick(v); yield return null; }
                    Assert.AreEqual(1, ls.Dir.CarrierDropReleases, "tasiyici birakti (biyom " + b + ")");
                    for (int i = 0; i < 2; i++) { ls.Tick(v); yield return null; }
                    Save(w.Pixel, W, H, "plane_drop_" + b + "_" + Slugs[b] + "_3_birakma_" + tags[d]);
                    if (d == 1) continue;
                    float dLand = SkyDropDirector.LandDistance(v);
                    while (dropZ - ls.Z > 0.5f * (dTel + dLand)) { ls.Tick(v); yield return null; }
                    Save(w.Pixel, W, H, "plane_drop_" + b + "_" + Slugs[b] + "_4_dusus_" + tags[d]);
                    guard = 0;
                    while (!ls.Dir.DropAt(0).Landed && guard++ < 600) { ls.Tick(v); yield return null; }
                    for (int i = 0; i < 6; i++) { ls.Tick(v); yield return null; }
                    Save(w.Pixel, W, H, "plane_drop_" + b + "_" + Slugs[b] + "_5_inis_" + tags[d]);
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
