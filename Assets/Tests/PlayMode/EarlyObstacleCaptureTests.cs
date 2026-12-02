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
    /// Bolge 1 (Sabah) engel kareleri, eski/yeni karsilastirma icin (gercek Level sahnesi): telefon 390x844 ve masaustu
    /// 1280x720; her tur (Block, Low, High) orta seritte yakin (11 m) ve uzak (30 m), uc tur yan yana (13 m) ve akistaki
    /// bolge 1 kalibi. Ad oneki ortam degiskeni EARLY_OBS_PREFIX ("old" / "new"); "new" kosusunda eski kareler varsa
    /// yan yana karsilastirma (sol eski, sag yeni) da yazilir. Grafikli:
    /// -testFilter Bendrunner.Tests.Variety.EarlyObstacleCaptureTests -> BENDRUNNER_SHOTS
    /// (docs/art/captures/early-obstacles/ altina kopyalanir).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class EarlyObstacleCaptureTests
    {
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

        private static string Prefix
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("EARLY_OBS_PREFIX");
                return string.IsNullOrEmpty(e) ? "new" : e;
            }
        }

        private IEnumerator StartZone1(GameWiring w, int seed)
        {
            float start = 30f;
            var cc = w.Player.player.GetComponent<CharacterController>();
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
            cc.enabled = true;
            w.Player.DebugSetRunSeconds(WorldVarietySceneTests.TimeToReach(start));
            w.World.ForceZone = 1;
            w.World.StartMeters = start;
            w.World.StartRunSeconds = WorldVarietySceneTests.TimeToReach(start);
            w.World.Begin(seed);
            w.Theme.Distance = start;
            yield return Frames(3);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator CaptureZone1Obstacles_PhoneAndDesktop()
        {
            string dir = WorldVarietyCaptureTests.OutputDir;
            Directory.CreateDirectory(dir);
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

            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            var names = new List<string>();
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);

                // Akistaki bolge 1 kalibi (gizleme yok): oyuncu ~2 sn kosar.
                yield return StartZone1(w, 7101);
                yield return Frames(120);
                names.Add(Save(w.Pixel, W, H, "flow_sabah_" + tags[d]));

                // Tek tur ve uc tur yan yana: akistaki nesneler gecici gizli, Pufo orta seritte.
                yield return StartZone1(w, 7102);
                for (int k = 0; k < 2 && w.Player.LaneTarget != 1; k++)
                    InputManager.Inject(1 < w.Player.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
                yield return Frames(45);
                float pz = w.Player.player.transform.position.z;
                var hidden = new List<GameObject>();
                foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads, c.Coins, c.PowerUps })
                        foreach (GameObject go in list)
                            if (go.activeSelf && go.transform.position.z > pz - 3f && go.transform.position.z < pz + 60f) { go.SetActive(false); hidden.Add(go); }

                ObstacleKind[] kinds = { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High };
                foreach (ObstacleKind kind in kinds)
                {
                    foreach (float dist in new[] { 11f, 30f })
                    {
                        GameObject go = ObstacleFactory.Create(kind, 0);
                        _made.Add(go);
                        go.transform.position = new Vector3(WorldLayout.LaneX(1), 0f, w.Player.player.transform.position.z + dist);
                        yield return null;
                        names.Add(Save(w.Pixel, W, H, kind.ToString().ToLowerInvariant() + (dist < 20f ? "_near_" : "_far_") + tags[d]));
                        Object.Destroy(go);
                    }
                }
                var trio = new List<GameObject>();
                for (int lane = 0; lane < 3; lane++)
                {
                    GameObject go = ObstacleFactory.Create(kinds[lane], 0);
                    _made.Add(go);
                    go.transform.position = new Vector3(WorldLayout.LaneX(lane), 0f, w.Player.player.transform.position.z + 13f);
                    trio.Add(go);
                }
                yield return null;
                names.Add(Save(w.Pixel, W, H, "trio_" + tags[d]));
                foreach (GameObject go in trio) Object.Destroy(go);
                if (d == 0)
                {
                    // "Block ve vagon" karesi: vagon bu karede yok; yalniz Block yan seritte, orta serit bos.
                    GameObject side = ObstacleFactory.Create(ObstacleKind.Block, 0);
                    _made.Add(side);
                    side.transform.position = new Vector3(WorldLayout.LaneX(0), 0f, w.Player.player.transform.position.z + 13f);
                    yield return null;
                    names.Add(Save(w.Pixel, W, H, "block_side_lane_" + tags[d]));
                    // Block ve vagon ayni karede: orta seritte vagon (yesil ust yuz), yan seritte Block (ayrisma kaniti).
                    GameObject wagon = ObstacleFactory.Create(ObstacleKind.Wagon, 0);
                    _made.Add(wagon);
                    wagon.transform.position = new Vector3(WorldLayout.LaneX(1), 0f, w.Player.player.transform.position.z + 9f);
                    yield return null;
                    Save(w.Pixel, W, H, "block_vs_wagon_" + tags[d]);
                    Object.Destroy(wagon);
                    Object.Destroy(side);
                }
                foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
                yield return null;
            }

            if (Prefix == "new")
                foreach (string n in names) CompareOldNew(dir, n);

            w.World.ForceZone = 0;
            w.World.StartMeters = 0f;
            w.World.StartRunSeconds = 0f;
        }

        // Sol eski, sag yeni (ayni boyut); eski kare yoksa atlanir.
        private static void CompareOldNew(string dir, string name)
        {
            string oldPath = Path.Combine(dir, "old_" + name + ".png"), newPath = Path.Combine(dir, "new_" + name + ".png");
            if (!File.Exists(oldPath) || !File.Exists(newPath)) return;
            var a = new Texture2D(2, 2);
            var b = new Texture2D(2, 2);
            a.LoadImage(File.ReadAllBytes(oldPath));
            b.LoadImage(File.ReadAllBytes(newPath));
            int w = a.width, h = a.height, gap = 8;
            var outTex = new Texture2D(w * 2 + gap, h, TextureFormat.RGB24, false);
            Color32[] dst = new Color32[(w * 2 + gap) * h];
            Color32[] pa = a.GetPixels32(), pb = b.GetPixels32();
            Color32 ink = Palette.Ink;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w * 2 + gap; x++)
                {
                    Color32 c = x < w ? pa[y * w + x] : x < w + gap ? ink : pb[y * w + (x - w - gap)];
                    dst[y * (w * 2 + gap) + x] = new Color32(c.r, c.g, c.b, 255);
                }
            }
            outTex.SetPixels32(dst);
            outTex.Apply();
            File.WriteAllBytes(Path.Combine(dir, "compare_" + name + ".png"), outTex.EncodeToPNG());
            Object.Destroy(a);
            Object.Destroy(b);
            Object.Destroy(outTex);
        }

        // BiomeCaptureTests ile ayni yerlesim: PixelRenderer RT'si tamsayi olcekle cerceveye.
        private static string Save(PixelRenderer pixel, int W, int H, string name)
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
            File.WriteAllBytes(Path.Combine(WorldVarietyCaptureTests.OutputDir, Prefix + "_" + name + ".png"), big.EncodeToPNG());
            Debug.Log("[EOCAP] " + Prefix + "_" + name);
            Object.Destroy(small);
            Object.Destroy(big);
            return name;
        }
    }
}
