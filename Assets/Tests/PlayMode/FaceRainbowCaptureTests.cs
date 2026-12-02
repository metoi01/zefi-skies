using System.Collections;
using System.IO;
using Bendrunner.Combo;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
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
    /// Yuz + kurdele kareleri (gercek Level): arkaya bakma dizisi, piruet dizisi, dalis,
    /// kurdele seviye 2..5 ve Fever. Grafikli: -testFilter Bendrunner.Tests.ComboPlay.FaceRainbowCaptureTests
    /// -> Logs/captures/fr/
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class FaceRainbowCaptureTests
    {
        public const string OutputDir = "Logs/captures/fr";
        private const int W = 1080, H = 1920;

        private RenderTexture _uiRt;
        private Camera _uiCam;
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
        public IEnumerator CaptureFaceAndRibbon()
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
            PufoRig rig = w.Pufo;

            // Kurdele seviyesi gercek near-miss bildirimiyle tutulur; Fever kancayla kapali (sonra acilir).
            bool feverOn = false;
            d.FeverOverride = () => feverOn && w.Ui.Session.FeverActive;
            int id = 91000;
            int target = 1;
            System.Action hold = () =>
            {
                if (w.Ui.Session.FeverActive && !feverOn) w.Ui.Session.BeginRun();
                if (w.Ui.Session.NearMissMultiplier > target) w.Ui.Session.ReportHit();
                for (int g = 0; g < 8 && w.Ui.Session.NearMissMultiplier < target; g++) w.Ui.ReportNearMiss(id++, 0.3f, true);
            };
            System.Action step = () => { bot.Step(); hold(); };
            yield return Frames(60, step);

            // 1) Arkaya bakma dizisi (seviye 3 kurdeleyle): guvenli an gelince baslar
            target = 4;
            yield return Frames(60, step);
            int waited = 0;
            while (!rig.LookBack() && waited++ < 1200) { step(); yield return null; }
            Debug.Log("[FR] bakis bekleme " + waited + " kare, engel " + rig.NextObstacleDistance());
            for (int k = 0; k < 16; k++)
            {
                Save(w.Pixel, "look_" + k.ToString("00"));
                Debug.Log("[FR] look " + k + " yaw " + rig.LookYaw + " gulumseme " + rig.Smile01 + " kirpma " + rig.Wink01 + " bakiyor " + rig.IsLookingBack);
                yield return Frames(4, step);
            }

            // 2) Piruet dizisi: piruet gelene dek zipla
            target = 2;
            for (int tries = 0; tries < 8; tries++)
            {
                yield return WaitUntil(() => rig.State == PufoState.Run && !rig.IsLookingBack, "kosu", 300);
                InputManager.Inject(InputCommand.Jump);
                yield return Frames(2, step);
                if (rig.LastJumpPirouette) break;
                yield return WaitUntil(() => rig.State == PufoState.Run, "inis", 300);
                yield return Frames(20, step);
            }
            Assert.IsTrue(rig.LastJumpPirouette, "piruet gelmedi");
            for (int k = 0; k < 14; k++)
            {
                Save(w.Pixel, "pirouette_" + k.ToString("00"));
                Debug.Log("[FR] piruet " + k + " yaw " + rig.SpinYaw);
                yield return Frames(2, step);
            }
            yield return Frames(60, step);

            // 3) Dalis: yuz bir an
            InputManager.Inject(InputCommand.Slide);
            for (int k = 0; k < 6; k++)
            {
                yield return Frames(3, step);
                Save(w.Pixel, "slide_" + k.ToString("00"));
            }
            yield return Frames(60, step);

            // 4) Kurdele seviye 2..5 (bakis/piruet sakin anda)
            for (int level = 2; level <= 4; level++)
            {
                target = level + 1;
                yield return Frames(90, step);
                Debug.Log("[FR] seviye " + d.Level + " quad " + d.Trail.ActiveQuads + " boy " + d.Trail.Length);
                Save(w.Pixel, "ribbon_level" + d.Level);
            }
            feverOn = true;
            w.Ui.Session.BeginRun();
            target = 5;
            hold();
            var coin = new GameObject("CaptureCoin");
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            Object.Destroy(coin);
            yield return Frames(80, bot.Step);
            Save(w.Pixel, "ribbon_level5_fever");
            InputManager.Inject(w.Player.transform.position.x > -1f ? InputCommand.LaneLeft : InputCommand.LaneRight);
            yield return Frames(10, bot.Step);
            Save(w.Pixel, "ribbon_fever_lane");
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
