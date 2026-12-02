using System.Collections;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using PowerUpKind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Guclendirici kareleri (gercek oyun, WiringCaptureTests ile ayni yontem: dunya RT en-yakin-komsu ile
    /// buyutulur, arayuz ustune). Grafikli: -testFilter Bendrunner.Tests.Assembly.PowerUpCaptureTests -> Logs/captures/pw/
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class PowerUpCaptureTests
    {
        public const string OutputDir = "Logs/captures/pw";

        private RenderTexture _uiRt;
        private Camera _uiCam;
        private System.Func<bool> _net;
        private int _w = 1080, _h = 1920;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            _net = null;
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CapturePowerUps()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            w.World.PowerUpsEnabled = false;
            w.World.Begin(w.World.Seed);
            PrepareCapture(w.Pixel, w.Sky, w.Ui, 1080, 1920);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var bot = new RunnerBot(w.World, w.Player);
            yield return Frames(60, bot.Step);

            // 01 dunyada dort tur yan yana (sahte nesneler; dunya akisindan bagimsiz)
            Transform p = w.Player.player.transform;
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (ObstacleInfo o in Obstacles(w.World))
            {
                Renderer rr = o.GetComponent<Renderer>();
                if (rr.enabled && o.ZStart < p.position.z + 14f) { rr.enabled = false; hidden.Add(rr); }
            }
            var shown = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                shown[i] = PowerUpFactory.Create((PowerUpKind)i);
                shown[i].GetComponent<Collider>().enabled = false;
                shown[i].transform.position = new Vector3(-3.3f + i * 2.2f, 2.2f, p.position.z + 5f);
            }
            yield return Frames(4);
            for (int i = 0; i < 4; i++) shown[i].transform.position = new Vector3(-3.3f + i * 2.2f, 2.2f, p.position.z + 5f);
            foreach (Renderer rr in hidden) rr.enabled = false;
            Save(w.Pixel, "01_powerup_world");
            foreach (GameObject g in shown) Object.Destroy(g);
            foreach (Renderer rr in hidden) if (rr != null) rr.enabled = true;
            yield return Frames(30, bot.Step);

            // 07 gercek alim: Magnet oyuncunun onune, carpismayla alinir; patlama + toast
            GameObject real = PowerUpFactory.Create(PowerUpKind.Magnet);
            real.transform.position = new Vector3(p.position.x, ChunkDecor.PowerUpY, p.position.z + 2.2f);
            yield return WaitUntil(() => w.PowerUpsPicked > 0, "alim", 120);
            yield return Frames(3);
            Save(w.Pixel, "07_pickup_burst");
            Object.Destroy(real);

            // 05 miknatis: yan seritlere coin dizisi, cekilirken
            yield return Frames(20, bot.Step);
            var coins = new System.Collections.Generic.List<GameObject>();
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject coin in c.Coins)
                    if (coins.Count < 6 && coin.activeInHierarchy && !coin.GetComponent<CoinPickup>().Collected && coin.transform.position.z > p.position.z + 40f)
                        coins.Add(coin);
            for (int i = 0; i < coins.Count; i++)
                coins[i].transform.position = new Vector3(i % 2 == 0 ? -4f : 4f, 1f, p.position.z + 3f + i * 0.9f);
            yield return Frames(9);
            Save(w.Pixel, "05_magnet_pull");
            yield return Frames(60, bot.Step);

            // 02 kalkan
            var dummy = new GameObject("CaptureDummy");
            CollisionDetection.CollidedInvinciblePowerUp?.Invoke(dummy);
            yield return Frames(24, bot.Step);
            Save(w.Pixel, "02_shield_active");

            // 03 cift coin: coin aliminda x2 isareti + buyuk parlama + HUD rozeti
            CollisionDetection.CollidedCoinPowerUp?.Invoke(dummy);
            yield return Frames(20, bot.Step);
            var fake = new GameObject("CaptureCoin");
            fake.transform.position = p.position + new Vector3(0.4f, 1.2f, 1.2f);
            CollisionDetection.CollidedCoin?.Invoke(fake);
            yield return Frames(6);
            fake.transform.position = p.position + new Vector3(-0.3f, 1.2f, 1.2f);
            CollisionDetection.CollidedCoin?.Invoke(fake);
            yield return Frames(8);
            Save(w.Pixel, "03_double_coins_x2");

            // 06 HUD: kalkan + x2 + miknatis etkin (uc ikon), telefon 1080x1920 ve 390x844, masaustu 1280x720
            CollisionDetection.CollidedMagnetPowerUp?.Invoke(dummy);
            yield return Frames(70, bot.Step);
            Save(w.Pixel, "06_hud_icons");
            PrepareCapture(w.Pixel, w.Sky, w.Ui, 390, 844);
            yield return Frames(3);
            Save(w.Pixel, "06_hud_icons_390");
            PrepareCapture(w.Pixel, w.Sky, w.Ui, 1280, 720);
            yield return Frames(3);
            Save(w.Pixel, "06_hud_icons_desktop");
            PrepareCapture(w.Pixel, w.Sky, w.Ui, 1080, 1920);
            yield return Frames(3);

            // 04 yuksek ziplama: kalkis halkasi ve tepe
            CollisionDetection.CollidedJumpPowerUp?.Invoke(dummy);
            yield return Frames(20, bot.Step);
            yield return WaitUntil(() => { InputManager.Inject(InputCommand.Jump); return w.Player.transform.position.y > w.Player.groundY + 0.15f; }, "ziplama", 120);
            yield return Frames(3);
            Save(w.Pixel, "04_highjump");
            yield return Frames(40);
            Save(w.Pixel, "04b_highjump_apex");

            Object.Destroy(dummy);
            Object.Destroy(fake);
            Assert.IsTrue(File.Exists(Path.Combine(OutputDir, "04_highjump.png")));
        }

        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui, int w, int h)
        {
            _w = w;
            _h = h;
            pixel.Rebuild(w, h);
            pixel.enabled = false;
            pixel.TargetCamera.ResetAspect();
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);

            if (_uiRt != null) Object.Destroy(_uiRt);
            _uiRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            if (_uiCam == null)
            {
                _uiCam = new GameObject("CaptureUiCamera").AddComponent<Camera>();
                _uiCam.clearFlags = CameraClearFlags.SolidColor;
                _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                _uiCam.cullingMask = 1 << 5;
                _uiCam.orthographic = true;
                _uiCam.enabled = false;
            }
            _uiCam.targetTexture = _uiRt;

            ui.Frame.ScreenSize = () => new Vector2(_w, _h);
            ui.Frame.SafeArea = () => new Rect(0, 0, _w, _h);
            ui.Frame.Refit();
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = _uiCam;
            ui.Canvas.planeDistance = 1f;
        }

        private void Save(PixelRenderer pixel, string name)
        {
            int W = _w, H = _h;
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
            TestContext.Out.WriteLine("[PowerUpCapture] " + name);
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
