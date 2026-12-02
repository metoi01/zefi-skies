using System.Collections;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// GERCEK oyundan ekran karesi: Menu ve Level yuklenir, bot oynar; dunya PixelRenderer RT'sinden (180x320)
    /// en-yakin-komsu ile 1080x1920'ye buyutulur, arayuz ayni boyutta bir RT'ye (ScreenSpaceCamera) cizilip
    /// ustune bindirilir. Normal test kosusuna girmez ([Explicit]); grafikli calistir:
    /// -runTests -testPlatform PlayMode -testFilter Bendrunner.Tests.Assembly.GameCaptureTests
    /// Cikti: Logs/captures/game/01_menu.png ... 08_newrecord.png
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class GameCaptureTests
    {
        public const string OutputDir = "Logs/captures/game";
        private const int W = 1080, H = 1920;

        private RenderTexture _uiRt;
        private Camera _uiCam;
        private bool _netOn;
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureGame()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            // 01 Menu
            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            PrepareCapture(menu.Pixel, menu.Sky, UiRoot.Instance);
            yield return Frames(240);
            Save(menu.Pixel, "01_menu");

            // Level (Oyna)
            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Level");
            yield return Frames(2);
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            PrepareCapture(w.Pixel, w.Sky, w.Ui);
            _net = () => _netOn;
            CollisionDetection.CheckInvincible += _net;
            _netOn = true;
            var bot = new RunnerBot(w.World, w.Player);

            yield return Frames(40, bot.Step);
            Save(w.Pixel, "02_run_start");

            // 04 Zipla (tepeye yakin)
            InputManager.Inject(InputCommand.Jump);
            yield return Frames(14);
            Save(w.Pixel, "04_jump");
            yield return Frames(60, bot.Step);

            // 05 Egil
            InputManager.Inject(InputCommand.Slide);
            yield return Frames(8);
            Save(w.Pixel, "05_slide");
            yield return Frames(60, bot.Step);

            // 03: biraz kos, sonra engel 8-30 m onde ve coin gorunurken
            yield return Frames(420, bot.Step);
            for (int i = 0; i < 900 && !ObstacleAndCoinAhead(w); i++) { bot.Step(); yield return null; }
            Save(w.Pixel, "03_run_mid");

            // 06 Fever
            var coin = new GameObject("CaptureCoin");
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            yield return Frames(100, bot.Step);
            Save(w.Pixel, "06_fever");
            Object.Destroy(coin);
            yield return Frames(330, bot.Step); // Fever biter

            // 08 Yeni rekor (ilk olum: bellek deposunda rekor 0)
            _netOn = false;
            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum 1");
            yield return Frames(150);
            Save(w.Pixel, "08_newrecord");

            // 07 Oyun sonu (rekorsuz): yeniden basla, hemen ol
            w.Ui.GameOver.RestartButton.Press();
            yield return Frames(30);
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum 2");
            yield return Frames(150);
            Save(w.Pixel, "07_gameover");

            Assert.IsTrue(File.Exists(Path.Combine(OutputDir, "08_newrecord.png")));
        }

        /// <summary>
        /// Telefon (390x844) ve masaustu (1280x720) cercevesi: piksel gosterim Canvas'i (9:16 cerceve + yan
        /// bantlar) ve arayuz ayni yakalama kamerasina cizilir; ekran boyutuna gore gercek yerlesim gorulur.
        /// </summary>
        [UnityTest]
        public IEnumerator CaptureScreenSizes()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var bot = new RunnerBot(w.World, w.Player);
            yield return Frames(200, bot.Step);

            int[,] sizes = { { 390, 844 }, { 1280, 720 } };
            string[] names = { "09_phone_390x844", "10_desktop_1280x720" };
            for (int i = 0; i < 2; i++)
            {
                int sw = sizes[i, 0], sh = sizes[i, 1];
                w.Pixel.Rebuild(sw, sh);
                w.Pixel.enabled = false;
                w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                var rt = new RenderTexture(sw, sh, 24, RenderTextureFormat.ARGB32);
                var cam = new GameObject("CaptureFrameCamera").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.cullingMask = 1 << 5;
                cam.targetTexture = rt;
                cam.enabled = false;

                Canvas pixelCanvas = w.Pixel.transform.Find("PixelRendererCanvas").GetComponent<Canvas>();
                SetLayer(pixelCanvas.transform, 5);
                pixelCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                pixelCanvas.worldCamera = cam;
                pixelCanvas.planeDistance = 2f;
                w.Ui.Frame.ScreenSize = () => new Vector2(sw, sh);
                w.Ui.Frame.SafeArea = () => new Rect(0, 0, sw, sh);
                w.Ui.Frame.Refit();
                w.Ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                w.Ui.Canvas.worldCamera = cam;
                w.Ui.Canvas.planeDistance = 1f;

                yield return Frames(20, bot.Step);
                w.Pixel.TargetCamera.Render();
                Canvas.ForceUpdateCanvases();
                cam.Render();
                Texture2D t = Read(rt);
                File.WriteAllBytes(Path.Combine(OutputDir, names[i] + ".png"), t.EncodeToPNG());
                TestContext.Out.WriteLine("[GameCapture] " + names[i] + " ic " + w.Pixel.Grid.InternalWidth + "x" + w.Pixel.Grid.InternalHeight + " olcek " + w.Pixel.Grid.Scale);
                Object.Destroy(t);
                cam.targetTexture = null;
                Object.Destroy(cam.gameObject);
                Object.Destroy(rt);
            }
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }

        private static bool ObstacleAndCoinAhead(GameWiring w)
        {
            float pz = w.Player.player.transform.position.z;
            bool obstacle = false, coin = false;
            foreach (ObstacleInfo o in Obstacles(w.World))
                if (o.ZStart > pz + 9f && o.ZStart < pz + 26f) obstacle = true;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject go in c.Coins)
                {
                    float dz = go.transform.position.z - pz;
                    if (dz > 6f && dz < 24f && !go.GetComponent<CoinPickup>().Collected) coin = true;
                }
            return obstacle && coin;
        }

        // Dunya RT'si 180x320 (1080x1920 icin), arayuz ayri kamerayla 1080x1920 RT'ye.
        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            pixel.Rebuild(W, H);
            pixel.enabled = false; // LateUpdate ekran boyutuna gore yeniden kurmasin
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);

            if (_uiRt != null) Object.Destroy(_uiRt);
            _uiRt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            _uiCam = new GameObject("CaptureUiCamera").AddComponent<Camera>();
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.cullingMask = 1 << 5;
            _uiCam.orthographic = true;
            _uiCam.targetTexture = _uiRt;
            _uiCam.enabled = false;

            ui.Frame.ScreenSize = () => new Vector2(W, H);
            ui.Frame.SafeArea = () => new Rect(0, 0, W, H);
            ui.Frame.Refit();
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = _uiCam;
            ui.Canvas.planeDistance = 1f;
        }

        private void Save(PixelRenderer pixel, string name)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture world = pixel.Texture;
            cam.Render();
            Texture2D small = Read(world);

            Canvas.ForceUpdateCanvases();
            _uiCam.Render();
            Texture2D ui = Read(_uiRt);

            int sx = world.width, sy = world.height;
            Color32[] src = small.GetPixels32();
            Color32[] over = ui.GetPixels32();
            var dst = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                int yy = Mathf.Min(sy - 1, y * sy / H);
                for (int x = 0; x < W; x++)
                {
                    Color32 a = src[yy * sx + Mathf.Min(sx - 1, x * sx / W)];
                    Color32 b = over[y * W + x];
                    float t = b.a / 255f;
                    dst[y * W + x] = new Color32(
                        (byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            TestContext.Out.WriteLine("[GameCapture] " + name + " (" + sx + "x" + sy + ")");
        }

        private static Texture2D Read(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }
    }
}
