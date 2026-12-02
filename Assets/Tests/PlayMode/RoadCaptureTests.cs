using System.Collections;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.RoadCapture
{
    /// <summary>
    /// Dunya cesitliligi ekran kareleri (gercek Level sahnesi): 5 biyom yol profili x (telefon 390x844, masaustu 1280x720
    /// ortali 9:16 cerceve; BiomeCaptureTests ile ayni yerlesim). Grafikli: -testFilter Bendrunner.Tests.RoadCapture.RoadCaptureTests
    /// -> BENDRUNNER_SHOTS (docs/art/captures/world-variety/road/ altina kopyalanir).
    /// Parca kokleri RoadProfiles.MeshFor ile biyom profil mesh'ine cevrilir (WorldStreamer baglamasinin test-icinde esdegeri);
    /// engel, coin ve guclendirici gizlenir: kare yolu gosterir. Iki poz: "game" (oyun kamerasi) ve "study" (yolun sag kenarini
    /// boydan boya gosteren calisma kamerasi: yuzey deseni + kenar profili).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class RoadCaptureTests
    {
        private static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            RoadProfiles.Release();
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureRoads()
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

            string poses = System.Environment.GetEnvironmentVariable("ROAD_POSES");
            if (string.IsNullOrEmpty(poses)) poses = "game,study,play,shadow,side";
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            string[] tags = { "phone", "desktop" };
            for (int d = 0; d < 2; d++)
            {
                int W = sizes[d][0], H = sizes[d][1];
                w.Pixel.Rebuild(W, H);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                yield return GoTo(w, cc, 0f);
                w.World.Begin(w.World.Seed);
                yield return Frames(5);
                for (int b = 0; b < 5; b++)
                {
                    yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * b + 120f);
                    yield return Frames(240);
                    Camera gameCam = w.Pixel.TargetCamera;
                    Vector3 gamePos = gameCam.transform.position;
                    Quaternion gameRot = gameCam.transform.rotation;
                    foreach (string pose in poses.Split(','))
                    {
                        gameCam.transform.SetPositionAndRotation(gamePos, gameRot); // onceki pozdan kalan kamera konumu kareyi kaydirmasin
                        if (pose == "shadow" && (b != 2 && b != 3 || d != 0)) continue; // yalniz telefon, derz/oluk olan biyomlar
                        if (pose == "shadow")
                        {
                            // Pufo'yu tam bir derz/oluk uzerine durdur (blob golgesi 2 cm, cizgiler 1 cm: golge ustte kalmali, z-fight olmamali).
                            float target = b == 3 ? ShadowTargetFrost(w.Player.player.transform.position.z) : ShadowTargetSunset(w.Player.player.transform.position.z);
                            Vector3 pp = w.Player.player.transform.position;
                            cc.enabled = false;
                            w.Player.player.transform.position = new Vector3(pp.x, pp.y, target);
                            cc.enabled = true;
                            w.Player.enabled = false;
                            yield return Frames(3);
                        }
                        ApplyRoadProfiles(w, b);
                        System.Collections.Generic.List<GameObject> spawned = pose == "play" ? SpawnPlayObjects(w) : null;
                        Camera cam = w.Pixel.TargetCamera;
                        CameraClearFlags flags = cam.clearFlags;
                        Color back = cam.backgroundColor;
                        bool hideSky = pose == "under" || pose == "side"; // gok yuzeyi kameraya bagli degil: yandan/alttan bakista kadrajdan kayar, duz zemin kullan
                        if (hideSky)
                        {
                            w.Sky.gameObject.SetActive(false);
                            w.Clouds.gameObject.SetActive(false);
                            if (w.Biome != null) w.Biome.gameObject.SetActive(false);
                            foreach (WorldStreamer.ActiveChunk ch in w.World.ActiveChunks) foreach (GameObject isl in ch.Islands) isl.SetActive(false);
                            cam.clearFlags = CameraClearFlags.SolidColor;
                            cam.backgroundColor = (Color)(Color32)ThemeData.At(b).SkyMid;
                        }
                        PlaceCamera(w, pose, b);
                        Save(w.Pixel, W, H, "road_" + pose + "_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        if (spawned != null) foreach (GameObject o in spawned) Object.Destroy(o);
                        if (pose == "shadow") w.Player.enabled = true;
                        if (hideSky)
                        {
                            w.Sky.gameObject.SetActive(true);
                            w.Clouds.gameObject.SetActive(true);
                            if (w.Biome != null) w.Biome.gameObject.SetActive(true);
                            cam.clearFlags = flags;
                            cam.backgroundColor = back;
                        }
                    }
                }
            }
        }

        // Pufo'nun durdugu z: en yakin oluk merkezi (dunya z = 1,5 + 3n) / derz merkezi (1,14 + 1,2n).
        private static float ShadowTargetFrost(float z)
        {
            return 1.5f + 3f * Mathf.Round((z + 6f - 1.5f) / 3f);
        }

        private static float ShadowTargetSunset(float z)
        {
            return 1.14f + 1.2f * Mathf.Round((z + 6f - 1.14f) / 1.2f);
        }

        // Oyun karesi: Pufo + coin izi (orta serit) + lavanta Block'lar (sol ve sag serit); yolun deseni nesnelerden ayrisir.
        private static System.Collections.Generic.List<GameObject> SpawnPlayObjects(GameWiring w)
        {
            var list = new System.Collections.Generic.List<GameObject>();
            float pz = w.Player.player.transform.position.z;
            for (int i = 0; i < 6; i++)
            {
                GameObject coin = CoinFactory.Create();
                coin.transform.position = new Vector3(0f, 1.0f, pz + 4f + i * 2.2f);
                list.Add(coin);
            }
            GameObject near = ObstacleFactory.Create(Bendrunner.Core.Chunks.ObstacleKind.Block);
            near.transform.position = new Vector3(-4f, 0f, pz + 11f);
            list.Add(near);
            GameObject far = ObstacleFactory.Create(Bendrunner.Core.Chunks.ObstacleKind.Block);
            far.transform.position = new Vector3(4f, 0f, pz + 20f);
            list.Add(far);
            return list;
        }

        // WorldStreamer baglamasinin esdegeri: her aktif parcanin yol mesh'i, biyom profilinden (faz = parca basi z).
        private static void ApplyRoadProfiles(GameWiring w, int biome)
        {
            Camera cam = w.Pixel.TargetCamera;
            cam.cullingMask = ~0;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                c.Root.GetComponent<MeshFilter>().sharedMesh = RoadProfiles.MeshFor(biome, c.StartZ, c.Meta.Length);
                foreach (GameObject o in c.Obstacles) o.SetActive(false);
                foreach (GameObject o in c.Coins) o.SetActive(false);
                foreach (GameObject o in c.PowerUps) o.SetActive(false);
            }
        }

        private static void PlaceCamera(GameWiring w, string pose, int biome)
        {
            Camera cam = w.Pixel.TargetCamera;
            float pz = w.Player.player.transform.position.z;
            Debug.Log("[ROADCAM] " + pose + " pos " + cam.transform.position.ToString("F2") + " euler " + cam.transform.eulerAngles.ToString("F1")
                + " fov " + cam.fieldOfView + " pz " + pz.ToString("F2") + " sky parent " + (w.Sky.transform.parent != null ? w.Sky.transform.parent.name : "none"));
            if (pose == "game" || pose == "play" || pose == "shadow") return; // oyun kamerasi (CameraFollow) oldugu gibi
            Vector3 pos, euler;
            if (pose == "study")
            {
                // Yolun sag kenarina yaklasik: oyun kamerasiyla ayni bakis (sky kadrajda kalir), yalniz x ve y degisir.
                pos = new Vector3(5.2f, 3.5f, pz - 6f);
                euler = cam.transform.eulerAngles;
            }
            else if (pose == "side")
            {
                // Kenar profili yandan: yolun sag disindan, alcaktan kenara bakar (kapak dalgasi, direk, fener, kek katmanlari profil olarak).
                pos = new Vector3(14f, 1.0f, pz + 2f);
                euler = Quaternion.LookRotation(new Vector3(6.3f, 0.3f, pz + 8f) - pos, Vector3.up).eulerAngles;
            }
            else if (pose == "edge")
            {
                // Kenar profili yakin plan: yolun sag kenarinin hemen yaninda, oyun kamerasiyla ayni bakis.
                pos = new Vector3(5.3f, 1.5f, pz + 2f);
                euler = cam.transform.eulerAngles;
            }
            else
            {
                // Alt kesit: yolun disindan ve altindan yukari bakar; kenar profili ve alt kesit gorunur.
                pos = new Vector3(8.6f, -2.2f, pz - 2f);
                euler = new Vector3(-14f, -38f, 0f);
            }
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.Euler(euler);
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

        private IEnumerator GoTo(GameWiring w, CharacterController cc, float distance)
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
