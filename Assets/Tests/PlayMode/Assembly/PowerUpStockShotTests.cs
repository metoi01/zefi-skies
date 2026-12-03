using System.Collections;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using PowerUpKind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Depo guclendirici rozeti (sol alt) ekran kareleri: telefon 390x844 ve masaustu 1280x720. Her biri: rozet gorunur
    /// (3 Miknatis + 1 Kalkan), cift dokunma komutuyla Miknatis etkinlesince (adet 2, aktif sure halkasi). Ayni yontem
    /// UiShotTests ile (dunya RT'si en-yakin-komsu, arayuz ayri RT'den ustune).
    /// Grafikli calistir: -testFilter Bendrunner.Tests.Assembly.PowerUpStockShotTests -> Logs/captures/stock/ (ya da STOCK_SHOTS_DIR)
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class PowerUpStockShotTests
    {
        private int _w, _h;
        private string _dir;
        private RenderTexture _uiRt;
        private Camera _uiCam;
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Phone390() { return Capture(390, 844); }

        [UnityTest]
        public IEnumerator Desktop1280() { return Capture(1280, 720); }

        private IEnumerator Capture(int w, int h)
        {
            _w = w; _h = h;
            string root = System.Environment.GetEnvironmentVariable("STOCK_SHOTS_DIR");
            _dir = string.IsNullOrEmpty(root) ? "Logs/captures/stock" : root;
            Directory.CreateDirectory(_dir);
            string tag = w + "x" + h;

            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            PrepareCapture(menu.Pixel, menu.Sky, UiRoot.Instance);
            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Level");
            yield return Frames(2);
            GameWiring gw = FindWiring();
            PrepareCapture(gw.Pixel, gw.Sky, gw.Ui);

            // Bellek deposu: 1000 coin'lik cuzdan, 3 Miknatis + 1 Kalkan satin alinmis.
            var store = new InMemorySaveStore();
            store.SetInt(SaveData.KeyTotalCoins, 1500);
            gw.Ui.Session.Init(store);
            PowerUpInventory inv = gw.Ui.Session.Inventory;
            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Invincible);

            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var bot = new RunnerBot(gw.World, gw.Player);
            yield return Frames(90, bot.Step);
            Assert.IsTrue(gw.PowerHud.StockVisible, "rozet gorunur");
            Save(gw.Pixel, "stock_ready_" + tag);

            InputManager.Inject(InputCommand.UsePowerUp);
            yield return Frames(20, bot.Step);
            Save(gw.Pixel, "stock_used_" + tag);
            Assert.AreEqual(2, inv.Count(PowerUpKind.Magnet));
        }

        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            pixel.Rebuild(_w, _h);
            pixel.enabled = false;
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);

            if (_uiRt != null) Object.Destroy(_uiRt);
            _uiRt = new RenderTexture(_w, _h, 24, RenderTextureFormat.ARGB32);
            _uiCam = new GameObject("CaptureUiCamera").AddComponent<Camera>();
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.cullingMask = 1 << 5;
            _uiCam.orthographic = true;
            _uiCam.targetTexture = _uiRt;
            _uiCam.enabled = false;

            int w = _w, h = _h;
            ui.Frame.ScreenSize = () => new Vector2(w, h);
            ui.Frame.SafeArea = () => new Rect(0, 0, w, h);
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
            var dst = new Color32[_w * _h];
            for (int y = 0; y < _h; y++)
            {
                int yy = Mathf.Min(sy - 1, y * sy / _h);
                for (int x = 0; x < _w; x++)
                {
                    Color32 a = src[yy * sx + Mathf.Min(sx - 1, x * sx / _w)];
                    Color32 b = over[y * _w + x];
                    float t = b.a / 255f;
                    dst[y * _w + x] = new Color32(
                        (byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            TestContext.Out.WriteLine("[StockShot] " + name);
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
