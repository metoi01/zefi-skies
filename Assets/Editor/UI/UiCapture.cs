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
    /// Sahte verilerle HUD, menu, oyun sonu (rekorlu) ve duraklat ekranlarini cizip PNG yazar.
    /// Canvas kameraya render edilir (ScreenSpaceCamera, RenderTexture). Arka plan: referans
    /// gorseller (docs/art/incoming); bulunamazsa duz gok rengi.
    /// Calistirma: Unity -batchmode (GRAFIKLI) -executeMethod Bendrunner.EditorTools.UiCapture.Run -quit
    /// Cikti: Logs/captures/ui/*.png
    /// </summary>
    public static class UiCapture
    {
        private const string OutDir = "Logs/captures/ui";
        private static readonly int[][] Sizes = { new[] { 1080, 1920 }, new[] { 390, 844 }, new[] { 1280, 720 } };

        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(OutDir);
                Texture2D menuBg = MakeSky();   // referans menu gorselinde yazi/dugme gomulu: duz gok bantlari
                Texture2D playBg = LoadBackdrop("docs/art/incoming/bendrunner_b_gameplay_v2.png");

                foreach (int[] s in Sizes)
                {
                    Capture("hud", s[0], s[1], playBg, SetupHud);
                    Capture("hud_fever", s[0], s[1], playBg, SetupHudFever);
                    Capture("menu", s[0], s[1], menuBg, SetupMenu);
                    Capture("menu_focus", s[0], s[1], menuBg, SetupMenuFocus);
                    Capture("gameover", s[0], s[1], playBg, SetupGameOver);
                    Capture("pause", s[0], s[1], playBg, SetupPause);
                }
                Debug.Log("[UiCapture] tamam: " + OutDir);
            }
            catch (Exception e)
            {
                Debug.LogError("[UiCapture] HATA: " + e);
                EditorApplication.Exit(1);
            }
        }

        // Gok ust -> orta -> ufuk, 12 duz bant (menu icin bos zemin).
        private static Texture2D MakeSky()
        {
            const int bands = 12;
            // 9:16'ya yakin en-boy (12x21): uvRect kirpmasi bantlari yutmasin.
            var t = new Texture2D(12, 21, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 21; y++)
            {
                float f = Mathf.Floor(y / 21f * bands) / (bands - 1f);   // 0 = alt (ufuk), 1 = ust
                Color c = f < 0.5f
                    ? Color.Lerp(Palette.Horizon, Palette.SkyMid, f * 2f)
                    : Color.Lerp(Palette.SkyMid, Palette.SkyTop, (f - 0.5f) * 2f);
                for (int x = 0; x < 12; x++) t.SetPixel(x, y, c);
            }
            t.Apply();
            return t;
        }

        private static Texture2D LoadBackdrop(string relative)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), relative);
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        // --- Senaryolar ---------------------------------------------------------

        private static double _now;

        private static UiRoot NewRoot()
        {
            UiRoot root = UiRoot.Build();
            _now = 100;
            root.Session.Init(new InMemorySaveStore(), () => _now);
            root.Session.IsPlaying = () => true;
            root.Session.SpeedProvider = () => 1000f;
            root.Hud.Clock = () => _now;
            return root;
        }

        private static void FeedRun(UiRoot root, bool fever)
        {
            RunSession s = root.Session;
            s.BeginRun();
            s.Tick(12f);                          // 12 000 m (hiz 1000 m/sn: sahte)
            s.ReportNearMiss(1, 0.3f, true);
            s.ReportNearMiss(2, 0.3f, true);      // x3
            int total = fever ? 0 : 30;
            for (int i = 0; i < total; i++)
            {
                s.AddCoin();
                _now += 0.1;
                if (i % 5 == 4) _now += 2.0;      // seri kopsun: Flow dolmasin
            }
            int streak = fever ? 10 : 7;          // fever: ust uste 10 -> Fever; degilse 7 -> %70
            for (int i = 0; i < streak; i++)
            {
                s.AddCoin();
                _now += 0.1;
            }
        }

        private static void SetupHud(UiRoot root)
        {
            FeedRun(root, false);
            root.Hud.Show();
            root.Hud.NotifyPowerUp(PowerUpKind.Invincible, 10f);
            root.Hud.NotifyPowerUp(PowerUpKind.CoinsDoubled, 10f);
            _now += 4;   // halka sayac ilerlesin
            root.Hud.NotifyPowerUp(PowerUpKind.HighJump, 10f);
            root.Advance(2.5f);
        }

        private static void SetupHudFever(UiRoot root)
        {
            FeedRun(root, true);
            root.Hud.Show();
            root.Hud.NotifyPowerUp(PowerUpKind.CoinsDoubled, 10f);
            _now += 1.2;
            root.Advance(2.5f);
        }

        private static void SetupMenu(UiRoot root)
        {
            root.Menu.SetBest(12480);
            root.Menu.SetExitVisible(false);   // mobil/WebGL gorunumu
            root.Menu.Show();
            root.Advance(2.5f);
        }

        private static void SetupMenuFocus(UiRoot root)
        {
            SetupMenu(root);
            root.Menu.Play.SetFocusRingVisible(true);   // klavye odagi
        }

        private static void SetupGameOver(UiRoot root)
        {
            FeedRun(root, false);
            root.Session.Tick(0f);
            root.Session.EndRun();
            root.GameOver.Show((int)root.Session.Score, (int)root.Session.Distance, root.Session.Coins, true);
            root.Advance(3.5f);
        }

        private static void SetupPause(UiRoot root)
        {
            FeedRun(root, false);
            root.Hud.Show();
            root.Advance(1.5f);
            root.Pause.Show();
            root.Advance(1.5f);
        }

        // --- Cizim --------------------------------------------------------------

        private static void Capture(string name, int w, int h, Texture2D backdrop, Action<UiRoot> setup)
        {
            UiRoot root = NewRoot();
            GameObject camGo = null;
            RenderTexture rt = null;
            try
            {
                var screen = new Vector2(w, h);
                root.Frame.ScreenSize = () => screen;
                root.Frame.SafeArea = () => new Rect(0, 0, w, h);
                root.Frame.Refit();

                camGo = new GameObject("UiCaptureCam");
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Palette.SkyMid;
                cam.cullingMask = 1 << 5;
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                cam.targetTexture = rt;

                Canvas canvas = root.Canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;
                canvas.scaleFactor = root.Scaler.scaleFactor;   // CanvasScaler Update'i edit modunda yok

                AddBackdrop(root, backdrop, w, h);
                setup(root);

                for (int i = 0; i < 3; i++)
                {
                    Canvas.ForceUpdateCanvases();
                    cam.Render();
                }

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;

                string path = OutDir + "/ui_" + name + "_" + w + "x" + h + ".png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log("[UiCapture] " + path);
            }
            finally
            {
                if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) UnityEngine.Object.DestroyImmediate(es);
                UnityEngine.Object.DestroyImmediate(root.gameObject);
            }
        }

        private static void AddBackdrop(UiRoot root, Texture2D backdrop, int w, int h)
        {
            var go = new GameObject("Backdrop", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(root.transform, false);
            go.transform.SetAsFirstSibling();
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var raw = go.AddComponent<RawImage>();
            raw.raycastTarget = false;
            if (backdrop == null)
            {
                raw.color = Palette.SkyMid;
                return;
            }
            raw.texture = backdrop;
            float ta = (float)backdrop.width / backdrop.height, ra = (float)w / h;
            var uv = new Rect(0, 0, 1, 1);
            if (ra > ta) { uv.height = ta / ra; uv.y = (1f - uv.height) * 0.5f; }
            else { uv.width = ra / ta; uv.x = (1f - uv.width) * 0.5f; }
            raw.uvRect = uv;
        }
    }
}
