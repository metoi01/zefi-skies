using System.Collections;
using System.IO;
using Bendrunner.Core.Input;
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
    /// Gercek arayuz kareleri: menu, HUD, HIZ/SPEED etiketi, oyun sonu (yeni rekor), duraklat; ayrica Pufo boyutu
    /// icin kosu/ziplama/suzulme. Dunya PixelRenderer RT'si en-yakin-komsu ile hedef boyuta, arayuz ayri RT'den ustune
    /// (WiringCaptureTests ile ayni yontem). Hem 1080x1920 hem 390x844.
    /// Grafikli calistir: -testFilter Bendrunner.Tests.Assembly.UiShotTests  -> Logs/captures/ui2/ (ya da UI2_SHOTS_DIR)
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class UiShotTests
    {
        public const string DefaultDir = "Logs/captures/ui2";

        private int _w, _h;
        private string _dir;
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
            Time.timeScale = 1f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Phone1080() { return Capture(1080, 1920, true); }

        [UnityTest]
        public IEnumerator Phone390() { return Capture(390, 844, false); }

        private IEnumerator Capture(int w, int h, bool pufoSizeFrames)
        {
            _w = w; _h = h;
            string root = System.Environment.GetEnvironmentVariable("UI2_SHOTS_DIR");
            _dir = string.IsNullOrEmpty(root) ? DefaultDir : root;
            Directory.CreateDirectory(_dir);
            string tag = w + "x" + h;

            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            // 1) Menu (harfler yerlesene dek)
            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            PrepareCapture(menu.Pixel, menu.Sky, UiRoot.Instance);
            UiRoot.Instance.Session.Init(new Bendrunner.Core.Score.InMemorySaveStore());
            UiRoot.Instance.Menu.SetBest(12480);
            // Arayuz yaylari gercek zamanla (unscaledDeltaTime) ilerler: kare sayisi degil gercek sure beklenir.
            yield return new WaitForSecondsRealtime(0.35f);
            Save(menu.Pixel, "menu_mid_" + tag);      // giris animasyonu yarida: harfler sirayla
            CurvedText title = UiRoot.Instance.Menu.Title;
            yield return WaitUntil(() => title.StartedCount == title.LetterCount && title.LetterProgress(title.LetterCount - 1) >= 0.99f, "baslik harfleri", 2000);
            yield return new WaitForSecondsRealtime(1.2f);
            Save(menu.Pixel, "menu_" + tag);

            // 2) Oyun
            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Level");
            yield return Frames(2);
            GameWiring gw = FindWiring();
            UseMemorySave(gw.Ui);
            PrepareCapture(gw.Pixel, gw.Sky, gw.Ui);
            _net = () => _netOn;
            CollisionDetection.CheckInvincible += _net;
            _netOn = true;
            var bot = new RunnerBot(gw.World, gw.Player);

            yield return Frames(150, bot.Step);
            Save(gw.Pixel, "hud_" + tag);

            if (pufoSizeFrames)
            {
                InputManager.Inject(InputCommand.Jump);
                yield return Frames(14);
                Save(gw.Pixel, "jump_" + tag);
                yield return Frames(60, bot.Step);

                InputManager.InjectJumpHeld(true);
                yield return WaitUntil(() => { InputManager.Inject(InputCommand.Jump); return gw.Player.IsGliding; }, "suzulme", 240);
                yield return Frames(14);
                Save(gw.Pixel, "glide_" + tag);
                InputManager.InjectJumpHeld(false);
                yield return Frames(60, bot.Step);

                InputManager.Inject(gw.Player.transform.position.x > -1f ? InputCommand.LaneLeft : InputCommand.LaneRight);
                yield return Frames(10);
                Save(gw.Pixel, "lane_" + tag);
                yield return Frames(60, bot.Step);
            }

            // 3) SPEED! etiketi
            gw.Player.DebugSetRunSeconds(PlayerTuning.RampSeconds * 0.4f);
            int seen = gw.MilestonesSeen;
            yield return WaitUntil(() => gw.MilestonesSeen > seen, "kilometre tasi", 60);
            yield return Frames(7, bot.Step);
            Save(gw.Pixel, "toast_" + tag);
            yield return Frames(100, bot.Step);

            // 4) Duraklat
            gw.Ui.SetPaused(true);
            yield return new WaitForSecondsRealtime(1.2f);
            Save(gw.Pixel, "pause_" + tag);
            gw.Ui.SetPaused(false);
            yield return Frames(30, bot.Step);

            // 5) Oyun sonu (yeni rekor): engele carp
            _netOn = false;
            Transform p = gw.Player.player.transform;
            Teleport(gw.World, p.position.x, p.position.z + 2.5f, Bendrunner.Core.Chunks.ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "olum", 240);
            yield return new WaitForSecondsRealtime(1.8f);
            Save(gw.Pixel, "gameover_" + tag);

            Assert.IsTrue(File.Exists(Path.Combine(_dir, "gameover_" + tag + ".png")));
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
            TestContext.Out.WriteLine("[UiShot] " + name);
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
