using System;
using System.IO;
using Bendrunner.Core.Score;
using Bendrunner.Core.Visual;
using Bendrunner.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Rakam okunurlugu yakalamasi: GERCEK HUD'in skor, coin sayisi ve carpan rozeti metinleri (HudBuilder'in kurdugu
    /// bilesenler: ayni yazi tipi, boyut, kontur ve golge) 1080x1920'de rakam satirlariyla cizilir; 5/8 ve 6/9/0
    /// ayrisiyor mu diye gozle bakmak icin. Cikti: Logs/captures/pl/digits_&lt;etiket&gt;.png (tam ekran) ve
    /// digits_&lt;etiket&gt;_left.png / _right.png (ust bolgenin 2 kat buyutulmus kesitleri, Point).
    /// Calistirma: Unity -batchmode (GRAFIKLI) -executeMethod Bendrunner.EditorTools.DigitCapture.Run -quit
    /// Etiket: komut satirinda -digitsLabel after (varsayilan before).
    /// </summary>
    public static class DigitCapture
    {
        private const string OutDir = "Logs/captures/pl";
        

        public static void Run()
        {
            string label = "before";
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-digitsLabel") label = args[i + 1];
            CaptureAt(label, 1080, 1920);
            CaptureAt(label + "_phone", 390, 844);
        }

        private static void CaptureAt(string label, int W, int H)
        {
            float k = W / 1080f;
            UiRoot root = null;
            GameObject camGo = null;
            RenderTexture rt = null;
            try
            {
                Directory.CreateDirectory(OutDir);
                root = UiRoot.Build();
                double now = 100;
                root.Session.Init(new InMemorySaveStore(), () => now);
                root.Session.IsPlaying = () => true;
                root.Hud.Clock = () => now;

                var screen = new Vector2(W, H);
                root.Frame.ScreenSize = () => screen;
                root.Frame.SafeArea = () => new Rect(0, 0, W, H);
                root.Frame.Refit();

                camGo = new GameObject("DigitCaptureCam");
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Palette.SkyMid;
                cam.cullingMask = 1 << 5;
                rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                cam.targetTexture = rt;

                Canvas canvas = root.Canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;
                canvas.scaleFactor = root.Scaler.scaleFactor;

                root.Session.BeginRun();
                root.Hud.Show();
                root.Hud.NotifyPowerUp(PowerUpKind.CoinsDoubled, 10f);
                root.Advance(2.5f);

                // Gercek HUD metinleri: Update artik yazmasin diye Advance'tan SONRA doldurulur, yeniden cizilmez.
                Fill(root, "Score", "0123456", true);
                Fill(root, "Count", "789 5869", true);
                Fill(root, "NearMissBadge", "x5 x8 Close", true);
                Fill(root, "CoinX2Badge", "x2 x6 x9", true);

                for (int i = 0; i < 3; i++)
                {
                    Canvas.ForceUpdateCanvases();
                    cam.Render();
                }

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;

                File.WriteAllBytes(OutDir + "/digits_" + label + ".png", tex.EncodeToPNG());
                Zoom(tex, new RectInt(0, H - Mathf.RoundToInt(330 * k), W == 1080 ? 600 : W, Mathf.RoundToInt(330 * k)), W == 1080 ? 2 : 4, OutDir + "/digits_" + label + "_left.png");
                if (W == 1080)
                {
                    Zoom(tex, new RectInt(W - 600, H - 330, 600, 330), 2, OutDir + "/digits_" + label + "_right.png");
                    Zoom(tex, new RectInt(660, H - 160, 380, 100), 4, OutDir + "/digits_" + label + "_coin.png");
                    Zoom(tex, new RectInt(40, H - 170, 560, 130), 3, OutDir + "/digits_" + label + "_score.png");
                }
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log("[DigitCapture] tamam: " + OutDir + "/digits_" + label + ".png");
            }
            catch (Exception e)
            {
                Debug.LogError("[DigitCapture] HATA: " + e);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) UnityEngine.Object.DestroyImmediate(es);
                if (root != null) UnityEngine.Object.DestroyImmediate(root.gameObject);
            }
        }

        private static void Fill(UiRoot root, string objectName, string content, bool visible)
        {
            foreach (Text t in root.GetComponentsInChildren<Text>(true))
            {
                if (t.name != objectName) continue;
                t.text = content;
                if (visible)
                {
                    t.enabled = true;
                    t.rectTransform.localScale = Vector3.one;
                    t.canvasRenderer.SetAlpha(1f);
                }
                return;
            }
            throw new InvalidOperationException("Metin bulunamadi: " + objectName);
        }

        private static void Zoom(Texture2D src, RectInt r, int k, string path)
        {
            var dst = new Texture2D(r.width * k, r.height * k, TextureFormat.RGBA32, false);
            Color32[] from = src.GetPixels32();
            var to = new Color32[dst.width * dst.height];
            for (int y = 0; y < dst.height; y++)
                for (int x = 0; x < dst.width; x++)
                    to[y * dst.width + x] = from[(r.y + y / k) * src.width + (r.x + x / k)];
            dst.SetPixels32(to);
            dst.Apply();
            File.WriteAllBytes(path, dst.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(dst);
        }
    }
}
