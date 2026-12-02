using System.Collections;
using System.IO;
using Bendrunner.Core.Score;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Fever Boost ekran kareleri (gercek Level, arayuz dahil; ChaserCaptureTests yontemi): Fever L1, L2, L3 (HUD
    /// "FEVER" + carpan x2/x3/x4, gokkusagi seridi) ve L3 arayuzsuz, telefon 390x844 ve masaustu 1280x720; biyom kareleri
    /// (Nane, Gun batimi, Alacakaranlik, Gece; L2, telefon). Her karede dunya coin'leri gizlenir, serit-duraklat boslugu olculur.
    /// Grafikli: -testFilter Bendrunner.Tests.Fever.FeverCaptureTests -&gt; FEVER_SHOTS (varsayilan docs/art/captures/fever).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class FeverCaptureTests
    {
        private int _w, _h;
        private string _dir;
        private RenderTexture _uiRt;
        private Camera _uiCam;
        private GameObject _coin;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_coin != null) Object.Destroy(_coin);
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            if (_uiCam != null) Object.Destroy(_uiCam.gameObject);
            yield return UnloadAll();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Phone390() { return Capture(390, 844, "phone"); }

        [UnityTest, Timeout(900000)]
        public IEnumerator Desktop1280() { return Capture(1280, 720, "desktop"); }

        private IEnumerator Capture(int w, int h, string tag)
        {
            _w = w; _h = h;
            string root = System.Environment.GetEnvironmentVariable("FEVER_SHOTS");
            _dir = string.IsNullOrEmpty(root) ? Path.GetFullPath(Path.Combine(Application.dataPath, "../docs/art/captures/fever")) : root;
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Level");
            GameWiring gw = FindWiring();
            UseMemorySave(gw.Ui);
            IsolateFromWorld(gw); // carpma/coin yok: Fever seviyesini test verir
            _coin = new GameObject("FeverCaptureCoin");
            yield return Frames(20);
            PrepareCapture(gw.Pixel, gw.Sky, gw.Ui);
            yield return Frames(60);

            Coins(gw, ScoreTuning.FlowCapacityCoins + ScoreTuning.FeverRefillCoins / 2); // L1, sonraki seviyeye yari yol (HUD bari)
            yield return Shot(gw, "fever_L1_" + tag);

            Coins(gw, ScoreTuning.FeverRefillCoins);
            yield return Shot(gw, "fever_L2_" + tag);

            Coins(gw, ScoreTuning.FeverRefillCoins);
            yield return Shot(gw, "fever_L3_" + tag);
            Save(gw.Pixel, "fever_L3_world_" + tag, false);
            Assert.AreEqual(3, gw.Ui.Session.FeverLevel);
        }

        // Biyom kareleri (telefon 390): Nane (1), Gun batimi (2), Alacakaranlik (3), Gece (4); her birinde Fever L2.
        // Tema mesafesi GameWiring'in her kare yazdigi oturum mesafesinden bagimsiz olsun diye baglayici kapatilir
        // (BiomeCaptureTests yontemi); serit, HUD ve FeverBoost kendi bilesenleriyle calisir.
        [UnityTest, Timeout(900000)]
        public IEnumerator Biomes390()
        {
            _w = 390; _h = 844;
            string root = System.Environment.GetEnvironmentVariable("FEVER_SHOTS");
            _dir = string.IsNullOrEmpty(root) ? Path.GetFullPath(Path.Combine(Application.dataPath, "../docs/art/captures/fever")) : root;
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring gw = FindWiring();
            UseMemorySave(gw.Ui);
            IsolateFromWorld(gw);
            _coin = new GameObject("FeverCaptureCoin");
            yield return Frames(20);
            gw.enabled = false;
            if (gw.Fever != null) gw.Fever.enabled = false; // gok sicak tona kaymasin: biyom zemini olculuyor
            gw.Sky.Fever01 = 0f;
            gw.Clouds.Fever01 = 0f;
            PrepareCapture(gw.Pixel, gw.Sky, gw.Ui);
            var cc = gw.Player.player.GetComponent<CharacterController>();
            string[] slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
            for (int b = 1; b <= 4; b++)
            {
                float distance = Bendrunner.Theme.ThemeTuning.MetersPerTheme * b + 120f;
                Vector3 p = gw.Player.player.transform.position;
                cc.enabled = false;
                gw.Player.player.transform.position = new Vector3(p.x, p.y, 4f + distance);
                cc.enabled = true;
                gw.Theme.Distance = distance;
                yield return Frames(240);
                gw.Ui.Session.BeginRun(); // her biyomda Fever sifirdan (kademeli kapasite ilk deger)
                yield return Frames(10);
                Coins(gw, ScoreTuning.FlowCapacityCoins + ScoreTuning.FeverRefillCoins + ScoreTuning.FeverRefillCoins / 2); // L2
                yield return Shot(gw, "fever_L2_" + slugs[b] + "_phone");
                Assert.AreEqual(2, gw.Ui.Session.FeverLevel, slugs[b]);
                Debug.Log("[FEVERCAP] biyom " + slugs[b] + " tema " + gw.Theme.CurrentTheme);
            }
        }

        // Kare: dunyadaki coin'ler gizlenir (Pufo onunde coin kalmasin), HUD yaylari elle yerlesir, serit duraklat
        // dugmesiyle cakisiyor mu olculur (ekran orani; ic dokunun cikti boyutuna gerilmesinden bagimsiz).
        private IEnumerator Shot(GameWiring gw, string name)
        {
            HideCoins(gw);
            yield return Frames(75);
            // Pufo yerde/guvertede iken cek (ziplama ya da bulut agi sicramasinda serit ayagin altinda kalir, kopuk gorunur).
            PlayerController pc = gw.Player;
            for (int i = 0; i < 240 && Mathf.Abs(pc.player.transform.position.y - pc.FloorY) > 0.02f; i++) yield return null;
            HideCoins(gw);
            for (int k = 0; k < 60; k++) gw.Ui.Hud.Tick(1f / 60f); // HUD gercek zamanli: bar yayini yerlestir
            float gap = RibbonGapToPause(gw);
            Debug.Log("[FEVERCAP] " + name + " serit-duraklat bosluk " + gap.ToString("0.0") + " px");
            Assert.Greater(gap, 0f, name + ": serit duraklat dugmesine biniyor");
            Save(gw.Pixel, name);
        }

        private static void HideCoins(GameWiring gw)
        {
            foreach (WorldStreamer.ActiveChunk c in gw.World.ActiveChunks)
                foreach (GameObject coin in c.Coins)
                    if (coin != null && coin.activeSelf) coin.SetActive(false);
        }

        // Seridin dis kenari ile duraklat dugmesi dikdortgeni arasindaki en kucuk yatay bosluk (cikti pikseli); dikey olarak
        // dugme hizasindaki kenar noktalari sayilir. Negatif: cakisma. Dikey ortusme yoksa +inf.
        private float RibbonGapToPause(GameWiring gw)
        {
            var corners = new Vector3[4];
            ((RectTransform)gw.Ui.Hud.PauseButton.transform).GetWorldCorners(corners);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector3 c in corners)
            {
                Vector2 s = RectTransformUtility.WorldToScreenPoint(_uiCam, c);
                x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x); y0 = Mathf.Min(y0, s.y); y1 = Mathf.Max(y1, s.y);
            }
            Camera cam = gw.Pixel.TargetCamera;
            FeverRibbon r = gw.Vfx.Ribbon;
            if (r == null || !r.Visible) return float.PositiveInfinity;
            float best = float.PositiveInfinity;
            int rows = r.VertexCount / 4;
            for (int i = 0; i < rows - 1; i++)
            {
                Vector3 la = cam.WorldToViewportPoint(r.Vertex(i * 4)), lb = cam.WorldToViewportPoint(r.Vertex((i + 1) * 4));
                Vector3 ra = cam.WorldToViewportPoint(r.Vertex(i * 4 + 3)), rb = cam.WorldToViewportPoint(r.Vertex((i + 1) * 4 + 3));
                for (int k = 0; k <= 10; k++)
                {
                    float t = k / 10f;
                    Vector3 l = Vector3.Lerp(la, lb, t), rr = Vector3.Lerp(ra, rb, t);
                    if (l.z <= 0f || rr.z <= 0f) continue;
                    float py = 0.5f * (l.y + rr.y) * _h;
                    if (py < y0 || py > y1) continue;
                    float left = l.x * _w, right = rr.x * _w;
                    float g = right < x0 ? x0 - right : (left > x1 ? left - x1 : -1f);
                    best = Mathf.Min(best, g);
                }
            }
            return best;
        }

        private void Coins(GameWiring w, int n)
        {
            // Coin parlamasi (VfxDirector coin konumunda kare uretir) karelere girmesin: kameranin arkasinda tetikle.
            _coin.transform.position = w.Player.player.transform.position + new Vector3(0f, 1f, -30f);
            for (int i = 0; i < n; i++) CollisionDetection.CollidedCoin?.Invoke(_coin);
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

        private void Save(PixelRenderer pixel, string name, bool withUi = true)
        {
            pixel.TargetCamera.Render();
            RenderTexture world = pixel.Texture;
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
                    float t = withUi ? b.a / 255f : 0f;
                    dst[y * _w + x] = new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            Debug.Log("[FEVERCAP] " + name);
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
