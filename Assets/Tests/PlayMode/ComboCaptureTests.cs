using System.Collections;
using System.IO;
using Bendrunner.Combo;
using Bendrunner.Core.Input;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.ComboPlay
{
    /// <summary>
    /// Kombo kareleri (gercek Level): seviye 0..5 (carpan gercek RunSession near-miss bildirimiyle, Fever 10 coin
    /// olayiyla), Fever'da serit degisimi (kivrik iz) ve rozet_levels.png (seviye 1..5 rozet kirpimlari yan yana).
    /// Grafikli: -testFilter Bendrunner.Tests.ComboPlay.ComboCaptureTests -> Logs/captures/cb/
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class ComboCaptureTests
    {
        public const string OutputDir = "Logs/captures/cb";
        private const int W = 1080, H = 1920;
        // Rozet kirpimi (ust-sol; 1080x1920 karede, alttan y).
        private const int CropX = 0, CropW = 640, CropTop = 60, CropH = 300;

        private RenderTexture _uiRt;
        private Camera _uiCam;
        private System.Func<bool> _net;
        private readonly Color32[][] _badges = new Color32[6][];

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureCombo()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            PrepareCapture(w.Pixel, w.Sky, w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var bot = new Bendrunner.Tests.Assembly.RunnerBot(w.World, w.Player);
            ComboDirector d = w.Combo;

            // Bot kendi near-miss/Fever'ini kazanabilir: seviye 0..4 karelerinde Fever kancayla kapali,
            // carpan hedefe gercek near-miss bildirimiyle getirilir (bot fazlasini kazandiysa bastan kosu).
            bool feverOn = false;
            d.FeverOverride = () => feverOn && w.Ui.Session.FeverActive;
            int id = 77000;
            for (int level = 0; level <= 4; level++)
            {
                int target = level + 1;
                System.Action hold = () =>
                {
                    // Bot coin'leriyle Fever acildiysa kosu sayaclari sifirlanir (Flow 0), carpan yeniden kurulur.
                    if (w.Ui.Session.FeverActive) w.Ui.Session.BeginRun();
                    if (w.Ui.Session.NearMissMultiplier > target) w.Ui.Session.ReportHit();
                    while (w.Ui.Session.NearMissMultiplier < target) w.Ui.ReportNearMiss(id++, 0.3f, true);
                };
                hold();
                yield return Frames(80, () => { bot.Step(); hold(); });
                TestContext.Out.WriteLine("[ComboCapture] seviye " + d.Level + " quad " + d.Trail.ActiveQuads + " ton " + d.Tint.SkyAmount + " Fever " + w.Ui.Session.FeverActive);
                Save(w.Pixel, "level" + d.Level, d.Level);
            }
            feverOn = true;
            w.Ui.Session.BeginRun();
            while (w.Ui.Session.NearMissMultiplier < 5) w.Ui.ReportNearMiss(id++, 0.3f, true);
            var coin = new GameObject("CaptureCoin");
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            Object.Destroy(coin);
            yield return Frames(80, bot.Step);
            Assert.AreEqual(5, d.Level, "Fever seviyesi");
            TestContext.Out.WriteLine("[ComboCapture] Fever seviye " + d.Level + " quad " + d.Trail.ActiveQuads + " vinyet " + d.Vignette.Alpha);
            Save(w.Pixel, "level5_fever", d.Level);

            InputManager.Inject(w.Player.transform.position.x > -1f ? InputCommand.LaneLeft : InputCommand.LaneRight);
            yield return Frames(14);
            Save(w.Pixel, "fever_lane_curve", -1);

            SaveBadges();
            Assert.IsTrue(File.Exists(Path.Combine(OutputDir, "rozet_levels.png")));
        }

        private void SaveBadges()
        {
            int n = 0;
            for (int l = 1; l <= 5; l++) if (_badges[l] != null) n++;
            var dst = new Color32[CropW * n * CropH];
            int k = 0;
            for (int l = 1; l <= 5; l++)
            {
                if (_badges[l] == null) continue;
                for (int y = 0; y < CropH; y++)
                    for (int x = 0; x < CropW; x++)
                        dst[y * CropW * n + k * CropW + x] = _badges[l][y * CropW + x];
                k++;
            }
            var t = new Texture2D(CropW * n, CropH, TextureFormat.RGB24, false);
            t.SetPixels32(dst);
            t.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, "rozet_levels.png"), t.EncodeToPNG());
            Object.Destroy(t);
        }

        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            pixel.Rebuild(W, H);
            pixel.enabled = false;
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);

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

        private void Save(PixelRenderer pixel, string name, int badgeLevel)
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
            if (badgeLevel >= 1 && badgeLevel <= 5)
            {
                var crop = new Color32[CropW * CropH];
                int y0 = H - CropTop - CropH;
                for (int y = 0; y < CropH; y++)
                    for (int x = 0; x < CropW; x++)
                        crop[y * CropW + x] = dst[(y0 + y) * W + CropX + x];
                _badges[badgeLevel] = crop;
            }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            TestContext.Out.WriteLine("[ComboCapture] " + name);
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
