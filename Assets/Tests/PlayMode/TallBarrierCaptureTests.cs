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
    /// Uzun barikat kareleri (gercek Level sahnesi, oyun kamerasi): telefon 390x844 ve masaustu 1280x720, bolge 2 (Nane) ve
    /// 5 (Gece); iki barikatli duvar (BR_Wall2) uzaktan (32 m), yakindan (12 m) ve yanindan gecerken (acik seritte); barikat,
    /// normal Block ve vagon yan yana; duvarin arkasinda ve acik seritte coin (arka gorunuyor mu). Her kare ayrica ic
    /// cozunurlukte (~320 px yukseklik, "_raw") yazilir. Grafikli:
    /// -testFilter Bendrunner.Tests.Variety.TallBarrierCaptureTests -> BENDRUNNER_SHOTS.
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class TallBarrierCaptureTests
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

        private IEnumerator StartZone(GameWiring w, int zone, int seed)
        {
            float start = (zone - 1) * ZoneRules.ZoneMeters + 40f;
            var cc = w.Player.player.GetComponent<CharacterController>();
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
            cc.enabled = true;
            w.Player.DebugSetRunSeconds(WorldVarietySceneTests.TimeToReach(start));
            w.World.ForceZone = zone;
            w.World.StartMeters = start;
            w.World.StartRunSeconds = WorldVarietySceneTests.TimeToReach(start);
            w.World.Begin(seed);
            w.Theme.Distance = start;
            yield return Frames(3);
        }

        private GameObject Put(ObstacleKind kind, int biome, bool tall, int lane, float z)
        {
            GameObject go = ObstacleFactory.Create(kind, biome, tall);
            _made.Add(go);
            go.transform.position = new Vector3(WorldLayout.LaneX(lane), 0f, z);
            return go;
        }

        private void Coin(int lane, float z)
        {
            GameObject go = CoinFactory.Create();
            _made.Add(go);
            go.transform.position = new Vector3(WorldLayout.LaneX(lane), 1f, z);
        }

        private void ClearMade()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator CaptureTallBarrier_PhoneAndDesktop()
        {
            Directory.CreateDirectory(WorldVarietyCaptureTests.OutputDir);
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
            int[] zones = { 2, 5 };
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                foreach (int zone in zones)
                {
                    int biome = ZoneRules.BiomeOfZone(zone);
                    string tag = "z" + zone + "_" + tags[d];
                    yield return StartZone(w, zone, 7400 + zone);
                    yield return Frames(30);
                    // Akistaki nesneler gizli: yalniz yerlestirilen sahne.
                    var hidden = new List<GameObject>();
                    float pz0 = w.Player.player.transform.position.z;
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                        foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads, c.Coins, c.PowerUps })
                            foreach (GameObject go in list)
                                if (go.activeSelf && go.transform.position.z > pz0 - 3f && go.transform.position.z < pz0 + 140f) { go.SetActive(false); hidden.Add(go); }

                    // Duvar (serit 0, 1) + acik seritte coin izi + duvarin arkasinda (serit 0 ve 1) coin.
                    foreach (float dist in new[] { 32f, 12f })
                    {
                        float pz = w.Player.player.transform.position.z;
                        float z = pz + dist;
                        Put(ObstacleKind.Block, biome, true, 0, z);
                        Put(ObstacleKind.Block, biome, true, 1, z);
                        for (int k = 0; k < 5; k++) Coin(2, z - 4f + k * 2.5f);
                        for (int k = 0; k < 3; k++) { Coin(0, z + 5f + k * 2.5f); Coin(1, z + 5f + k * 2.5f); }
                        yield return null;
                        Save(w.Pixel, W, H, "tall_wall_" + (dist > 20f ? "approach_" : "near_") + tag);
                        ClearMade();
                    }

                    // Gecerken: Pufo acik seritte (2), duvar yaninda.
                    InputManager.Inject(InputCommand.LaneRight);
                    yield return Frames(40);
                    {
                        float pz = w.Player.player.transform.position.z;
                        Put(ObstacleKind.Block, biome, true, 0, pz + 1.5f);
                        Put(ObstacleKind.Block, biome, true, 1, pz + 1.5f);
                        for (int k = 0; k < 4; k++) Coin(2, pz + 4f + k * 2.5f);
                        yield return null;
                        Save(w.Pixel, W, H, "tall_wall_passing_" + tag);
                        ClearMade();
                    }
                    InputManager.Inject(InputCommand.LaneLeft);
                    yield return Frames(40);

                    // Ayirt etme: barikat (sol), normal Block (orta), vagon (sag).
                    {
                        float pz = w.Player.player.transform.position.z;
                        Put(ObstacleKind.Block, biome, true, 0, pz + 16f);
                        Put(ObstacleKind.Block, biome, false, 1, pz + 16f);
                        Put(ObstacleKind.Wagon, biome, false, 2, pz + 12f);
                        yield return null;
                        Save(w.Pixel, W, H, "tall_vs_block_vs_wagon_" + tag);
                        ClearMade();
                    }
                    foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
                    yield return null;
                }
            }
            w.World.ForceZone = 0;
            w.World.StartMeters = 0f;
            w.World.StartRunSeconds = 0f;
        }

        // Ic cozunurluk (ham RT, "_raw") ve cerceveye tamsayi olcekli tam kare.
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
            for (int i = 0; i < src.Length; i++) src[i].a = 255;
            var raw = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            raw.SetPixels32(src);
            raw.Apply();
            File.WriteAllBytes(Path.Combine(WorldVarietyCaptureTests.OutputDir, name + "_raw.png"), raw.EncodeToPNG());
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
                    dst[y * W + x] = src[sy * rt.width + sx];
                }
            }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(WorldVarietyCaptureTests.OutputDir, name + ".png"), big.EncodeToPNG());
            Debug.Log("[TALLCAP] " + name + " (ic " + rt.width + "x" + rt.height + ")");
            Object.Destroy(small);
            Object.Destroy(raw);
            Object.Destroy(big);
        }
    }
}
