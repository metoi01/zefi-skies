using System.Collections;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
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
    /// Gercek oyun kareleri (efekt, tema, suzulme, HIZ! etiketi). GameCaptureTests ile ayni yontem:
    /// dunya PixelRenderer RT'si en-yakin-komsu ile 1080x1920'ye, arayuz ayri RT'den ustune.
    /// Grafikli calistir: -testFilter Bendrunner.Tests.Assembly.WiringCaptureTests  -> Logs/captures/wire/
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class WiringCaptureTests
    {
        public const string OutputDir = "Logs/captures/wire";
        private const int W = 1080, H = 1920;

        private RenderTexture _uiRt;
        private Camera _uiCam;
        private bool _netOn;
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            InputManager.InjectJumpHeld(false);
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureWiring()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            PrepareCapture(menu.Pixel, menu.Sky, UiRoot.Instance);
            yield return Frames(240);
            Save(menu.Pixel, "01_menu");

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

            yield return Frames(90, bot.Step);
            Save(w.Pixel, "02_run");

            // 05 takla (ziplamadan ~0,2 sn sonra: takla ortasi)
            InputManager.Inject(InputCommand.Jump);
            yield return Frames(12);
            Save(w.Pixel, "05_jump_flip");
            yield return Frames(60, bot.Step);

            // 06 suzulme
            InputManager.InjectJumpHeld(true);
            // Onceki ziplama inene dek her karede ziplamayi dene (havadayken Jump yok sayilir).
            yield return WaitUntil(() => { InputManager.Inject(InputCommand.Jump); return w.Player.IsGliding; }, "suzulme", 240);
            yield return Frames(14);
            Save(w.Pixel, "06_glide_puff");
            InputManager.InjectJumpHeld(false);
            yield return Frames(60, bot.Step);

            // 07 egilme (yuvarlanma)
            InputManager.Inject(InputCommand.Slide);
            yield return Frames(10);
            Save(w.Pixel, "07_slide_roll");
            yield return Frames(60, bot.Step);

            // 10 serit (yatis)
            InputManager.Inject(w.Player.transform.position.x > -1f ? InputCommand.LaneLeft : InputCommand.LaneRight);
            yield return Frames(6);
            Save(w.Pixel, "10_lane_bank");
            yield return Frames(60, bot.Step);

            // 09 HIZ! etiketi (seviye 1)
            w.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds * 0.4f);
            int seen = w.MilestonesSeen;
            yield return WaitUntil(() => w.MilestonesSeen > seen, "kilometre tasi", 60);
            yield return Frames(6, bot.Step);
            Save(w.Pixel, "09_speed_toast");
            yield return Frames(90, bot.Step);

            // 08 Fever (efektler)
            var coin = new GameObject("CaptureCoin");
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            yield return Frames(100, bot.Step);
            // Kanit: ayni karede yakin-duzlem gizleyicisi kapali / acik.
            NearClipCuller culler = Object.FindFirstObjectByType<NearClipCuller>();
            culler.enabled = false;
            foreach (ObstacleInfo o in Obstacles(w.World)) o.GetComponentInChildren<Renderer>().enabled = true;
            int sliced = 0;
            foreach (ObstacleInfo o in Obstacles(w.World))
                if (NearClipCuller.MinDepth(o.GetComponentInChildren<Renderer>().bounds, w.GameCamera.transform.position, w.GameCamera.transform.forward) < w.GameCamera.nearClipPlane + culler.Margin)
                { sliced++; TestContext.Out.WriteLine("[WiringCapture] yakin duzlemde: " + o.name + " z " + o.ZStart.ToString("0.0") + ".." + o.ZEnd.ToString("0.0")); }
            Save(w.Pixel, "08_fever_nocull");
            culler.enabled = true;
            culler.Cull();
            TestContext.Out.WriteLine("[WiringCapture] 08 kesilen engel " + sliced + ", gizlenen " + culler.HiddenCount);
            Save(w.Pixel, "08_fever");

            // 12 kanit: Block yakin duzlemi KESECEK yere isinlanir (kameradan ~5,5 m derinlik oyuncunun ~3 m gerisi;
            // blok 1,6 m derin: [-3,6, -2,0]); gizleyici kapali/acik.
            Transform pp = w.Player.player.transform;
            ObstacleInfo arch = Teleport(w.World, pp.position.x + 2f, pp.position.z - 3.6f, ObstacleKind.Block);
            culler.enabled = false;
            arch.GetComponentInChildren<Renderer>().enabled = true;
            Save(w.Pixel, "12_nearclip_nocull");
            culler.enabled = true;
            culler.Cull();
            Save(w.Pixel, "12_nearclip_cull");
            Object.Destroy(coin);
            yield return Frames(330, bot.Step);

            // 03 / 04 temalar: RunSession mesafesi hizlandirilir (yalniz skor hiz kaynagi), sonra yay yerlesir.
            yield return Advance(w, bot, 2 * ThemeTuning.MetersPerTheme + 60f);
            Save(w.Pixel, "03_theme_sunset");
            yield return Advance(w, bot, 4 * ThemeTuning.MetersPerTheme + 60f);
            Save(w.Pixel, "04_theme_night");

            // 11 carpma pozu
            _netOn = false;
            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum", 240);
            yield return Frames(10);
            Save(w.Pixel, "11_hit", withUi: false); // oyun sonu paneli pozu kapatmasin

            Assert.IsTrue(File.Exists(Path.Combine(OutputDir, "11_hit.png")));
        }

        private static IEnumerator Advance(GameWiring w, RunnerBot bot, float distance)
        {
            System.Func<float> real = w.Ui.SpeedProvider;
            w.Ui.SpeedProvider = () => 900f;
            for (int i = 0; i < 600 && w.Ui.Session.Distance < distance; i++) { bot.Step(); yield return null; }
            w.Ui.SpeedProvider = real;
            yield return Frames(150, bot.Step);
            TestContext.Out.WriteLine("[WiringCapture] tema " + w.Theme.CurrentTheme + " (" + w.Theme.Colors.Name + ")");
        }

        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            pixel.Rebuild(W, H);
            pixel.enabled = false;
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

        private void Save(PixelRenderer pixel, string name, bool withUi = true)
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
                    float t = withUi ? b.a / 255f : 0f;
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
            TestContext.Out.WriteLine("[WiringCapture] " + name);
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
