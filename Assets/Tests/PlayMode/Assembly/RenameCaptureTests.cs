using System.Collections;
using System.IO;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Ad degisikligi (Zefi Skies) menu kareleri: telefon 390x844 ve masaustu 1280x720 (9:16 cerceve + yan bantlar).
    /// Harfler yerlestikten sonra cekilir. Grafikli calistir:
    /// -runTests -testPlatform PlayMode -testFilter Bendrunner.Tests.Assembly.RenameCaptureTests
    /// Cikti: docs/art/captures/rename/menu_phone.png, menu_desktop.png (RENAME_SHOTS_DIR ile degisir).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class RenameCaptureTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator MenuFrames_PhoneAndDesktop()
        {
            string dir = System.Environment.GetEnvironmentVariable("RENAME_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../docs/art/captures/rename"));
            Directory.CreateDirectory(dir);
            Time.captureDeltaTime = Dt;
            MotionSettings_Off();

            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            UiRoot ui = UiRoot.Instance;
            ui.Session.Init(new Bendrunner.Core.Score.InMemorySaveStore());
            ui.Menu.SetBest(12480);

            int[,] sizes = { { 390, 844 }, { 1280, 720 } };
            string[] names = { "menu_phone", "menu_desktop" };
            for (int i = 0; i < 2; i++)
            {
                int sw = sizes[i, 0], sh = sizes[i, 1];
                menu.Pixel.Rebuild(sw, sh);
                menu.Pixel.enabled = false;
                menu.Sky.InternalResolution = new Vector2Int(menu.Pixel.Grid.InternalWidth, menu.Pixel.Grid.InternalHeight);
                var rt = new RenderTexture(sw, sh, 24, RenderTextureFormat.ARGB32);
                var cam = new GameObject("CaptureFrameCamera").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.cullingMask = 1 << 5;
                cam.targetTexture = rt;
                cam.enabled = false;

                Canvas pixelCanvas = menu.Pixel.transform.Find("PixelRendererCanvas").GetComponent<Canvas>();
                SetLayer(pixelCanvas.transform, 5);
                pixelCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                pixelCanvas.worldCamera = cam;
                pixelCanvas.planeDistance = 2f;
                ui.Frame.ScreenSize = () => new Vector2(sw, sh);
                ui.Frame.SafeArea = () => new Rect(0, 0, sw, sh);
                ui.Frame.Refit();
                ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                ui.Canvas.worldCamera = cam;
                ui.Canvas.planeDistance = 1f;

                CurvedText title = ui.Menu.Title;
                string tilt = System.Environment.GetEnvironmentVariable("RENAME_TILT");   // karsilastirma: ornegin 0 ya da 0.5
                if (!string.IsNullOrEmpty(tilt))
                {
                    title.LetterTilt = float.Parse(tilt, System.Globalization.CultureInfo.InvariantCulture);
                    title.Relayout(ui.Canvas.scaleFactor);
                }
                yield return WaitUntil(() => title.StartedCount == title.LetterCount && title.LetterProgress(title.LetterCount - 1) >= 0.99f, "baslik harfleri", 2000);
                // Arayuz yaylari gercek zamanla ilerler.
                yield return new WaitForSecondsRealtime(1.5f);
                menu.Pixel.TargetCamera.Render();
                Canvas.ForceUpdateCanvases();
                cam.Render();
                Texture2D t = Read(rt);
                File.WriteAllBytes(Path.Combine(dir, names[i] + ".png"), t.EncodeToPNG());
                if (i == 0) WriteZoom(Path.Combine(dir, "title_z_zoom.png"), t, cam, title.GetComponentsInChildren<UnityEngine.UI.Text>(true)[0], 10);
                TestContext.Out.WriteLine("[RenameCapture] " + names[i] + " " + sw + "x" + sh);
                Object.Destroy(t);
                cam.targetTexture = null;
                Object.Destroy(cam.gameObject);
                Object.Destroy(rt);
            }
            Assert.IsTrue(File.Exists(Path.Combine(dir, "menu_desktop.png")));
        }

        /// <summary>Basligin ilk harfi (Z) cevresini kareden keser, en-yakin-komsu ile k kat buyutur.</summary>
        private static void WriteZoom(string path, Texture2D frame, Camera cam, UnityEngine.UI.Text letter, int k)
        {
            var corners = new Vector3[4];
            letter.rectTransform.GetWorldCorners(corners);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 c in corners)
            {
                Vector3 s = cam.WorldToScreenPoint(c);
                minX = Mathf.Min(minX, s.x); maxX = Mathf.Max(maxX, s.x);
                minY = Mathf.Min(minY, s.y); maxY = Mathf.Max(maxY, s.y);
            }
            int pad = 6;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX) - pad), x1 = Mathf.Min(frame.width, Mathf.CeilToInt(maxX) + pad);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minY) - pad), y1 = Mathf.Min(frame.height, Mathf.CeilToInt(maxY) + pad);
            int w = x1 - x0, h = y1 - y0;
            Color32[] src = frame.GetPixels32();
            var dst = new Color32[w * k * h * k];
            for (int y = 0; y < h * k; y++)
                for (int x = 0; x < w * k; x++)
                    dst[y * w * k + x] = src[(y0 + y / k) * frame.width + x0 + x / k];
            var z = new Texture2D(w * k, h * k, TextureFormat.RGBA32, false);
            z.SetPixels32(dst);
            z.Apply();
            File.WriteAllBytes(path, z.EncodeToPNG());
            Object.Destroy(z);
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

        private static void MotionSettings_Off()
        {
            Bendrunner.MotionSettings.Set(false, persist: false);
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
