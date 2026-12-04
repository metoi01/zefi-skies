using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Tests.Assembly;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// Uzun kuyruk, GERCEK oyundan: Menu ve Level yuklenir, oyun kamerasinin piksel RT'si (dikey 9:16, ic yukseklik 320)
    /// okunur; arayuz yok (yalniz dunya). Her durum bir serit PNG: kareler en-yakin-komsu 2x, yan yana.
    /// Ayrica ham 320 px kareler (raw_*.png) ve Pufo cevresinden 6x buyutulmus kirpintilar (crop_*.png): 320 px'te okunurluk.
    /// Cikti: Logs/captures/tail/. Grafikli calistir: -testFilter Bendrunner.Tests.Marketing.TailCaptureTests
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class TailCaptureTests
    {
        public const string OutDir = "Logs/captures/tail";
        private const int K = 2;   // serit buyutmesi
        private const int CropK = 6;

        private System.Func<bool> _net;
        private bool _netOn;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private static void Prepare(PixelRenderer pixel, SkyController sky)
        {
            pixel.Rebuild(1080, 1920); // ic cozunurluk 180x320 (dikey telefon)
            pixel.enabled = false;
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);
        }

        private static Texture2D Grab(PixelRenderer pixel)
        {
            pixel.TargetCamera.Render();
            RenderTexture rt = pixel.Texture;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }

        // Kirpinti merkezleri: her karede Pufo govde merkezinin ic piksel konumu (kirpinti karakteri izler)
        private PufoRig _track;
        private readonly List<Vector2Int> _centers = new List<Vector2Int>();

        private void Add(PixelRenderer pixel, List<Texture2D> into)
        {
            Texture2D t = Grab(pixel);
            into.Add(t);
            Vector2Int c = new Vector2Int(t.width / 2, 60);
            if (_track != null)
            {
                Vector3 v = pixel.TargetCamera.WorldToViewportPoint(_track.BodyCenter);
                if (v.z > 0f) c = new Vector2Int(Mathf.RoundToInt(v.x * t.width), Mathf.RoundToInt(v.y * t.height));
            }
            _centers.Add(c);
        }

        private void WriteStrip(string name, List<Texture2D> tiles)
        {
            int w = tiles[0].width, h = tiles[0].height, gap = 4;
            int tw = w * K + gap;
            var sheet = new Texture2D(tw * tiles.Count - gap, h * K, TextureFormat.RGB24, false);
            var px = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 35, 64, 255);
            for (int n = 0; n < tiles.Count; n++)
            {
                Color32[] src = tiles[n].GetPixels32();
                for (int y = 0; y < h * K; y++)
                    for (int x = 0; x < w * K; x++)
                        px[y * sheet.width + n * tw + x] = src[(y / K) * w + x / K];
            }
            sheet.SetPixels32(px);
            sheet.Apply();
            Directory.CreateDirectory(OutDir);
            File.WriteAllBytes(Path.Combine(OutDir, name + "_strip.png"), sheet.EncodeToPNG());
            Object.Destroy(sheet);
            // ham 320 px kare (ilk) ve Pufo cevresi kirpintisi (her kare, yan yana)
            File.WriteAllBytes(Path.Combine(OutDir, "raw_" + name + ".png"), tiles[0].EncodeToPNG());
            WriteCrops(name, tiles);
            foreach (var t in tiles) Object.Destroy(t);
            _centers.Clear();
        }

        // Pufo cevresi: govde merkezini ortalayan 80x90 ic piksellik pencere (her karede karakteri izler), 6x
        private void WriteCrops(string name, List<Texture2D> tiles)
        {
            int w = tiles[0].width;
            int cw = 80, ch = 90, gap = 6;
            var sheet = new Texture2D((cw * CropK + gap) * tiles.Count - gap, ch * CropK, TextureFormat.RGB24, false);
            var px = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 35, 64, 255);
            for (int n = 0; n < tiles.Count; n++)
            {
                Color32[] src = tiles[n].GetPixels32();
                int ox = n * (cw * CropK + gap);
                Vector2Int c = n < _centers.Count ? _centers[n] : new Vector2Int(w / 2, 60);
                int cx0 = c.x - cw / 2, cy0 = c.y - ch / 2;
                for (int y = 0; y < ch * CropK; y++)
                    for (int x = 0; x < cw * CropK; x++)
                    {
                        int sx = cx0 + x / CropK, sy = cy0 + y / CropK;
                        if (sx < 0 || sy < 0 || sx >= w || sy >= tiles[n].height) continue;
                        px[y * sheet.width + ox + x] = src[sy * w + sx];
                    }
            }
            sheet.SetPixels32(px);
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "crop_" + name + ".png"), sheet.EncodeToPNG());
            Object.Destroy(sheet);
        }

        private IEnumerator Shots(PixelRenderer pixel, List<Texture2D> into, int[] atFrames, System.Action perFrame = null)
        {
            int f = 0;
            foreach (int target in atFrames)
            {
                while (f < target) { perFrame?.Invoke(); yield return null; f++; }
                Add(pixel, into);
            }
        }

        [UnityTest]
        public IEnumerator CaptureTail()
        {
            Directory.CreateDirectory(OutDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            // Menu: yerinde kosu (kameraya bakar), yavas tatli sallanma
            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            Prepare(menu.Pixel, menu.Sky);
            _track = menu.Pufo;
            yield return Frames(120);
            var shots = new List<Texture2D>();
            yield return Shots(menu.Pixel, shots, new[] { 0, 12, 24, 36, 48, 60 });
            WriteStrip("menu", shots);

            yield return UnloadAll();
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            Prepare(w.Pixel, w.Sky);
            _net = () => _netOn;
            CollisionDetection.CheckInvincible += _net;
            _netOn = true;
            var bot = new RunnerBot(w.World, w.Player);
            PufoRig rig = w.Pufo;
            _track = rig;
            yield return Frames(150, bot.Step);

            // Kosu: adim ritmiyle sallanma (~1 sn)
            shots = new List<Texture2D>();
            yield return Shots(w.Pixel, shots, new[] { 0, 8, 16, 24, 32, 40 }, bot.Step);
            WriteStrip("run", shots);

            // Serit degisimi: kuyruk geride savrulur, uc gec yetisir
            shots = new List<Texture2D>();
            Add(w.Pixel, shots);
            InputManager.Inject(w.Player.transform.position.x > 0.5f ? InputCommand.LaneLeft : InputCommand.LaneRight);
            yield return Shots(w.Pixel, shots, new[] { 3, 6, 10, 15, 22, 32 });
            WriteStrip("lane", shots);
            yield return Frames(40, bot.Step);

            // Ziplama: havada yukari dalgalanir
            shots = new List<Texture2D>();
            InputManager.Inject(InputCommand.Jump);
            yield return Shots(w.Pixel, shots, new[] { 2, 8, 16, 24, 32, 40 });
            WriteStrip("jump", shots);
            yield return Frames(60, bot.Step);

            // Kayma: govdeye toplanir
            shots = new List<Texture2D>();
            InputManager.Inject(InputCommand.Slide);
            yield return Shots(w.Pixel, shots, new[] { 2, 6, 12, 20, 30, 40 });
            WriteStrip("slide", shots);
            yield return Frames(60, bot.Step);

            // Sersemleme (sendeleme yalpasi) - yalniz gorsel
            shots = new List<Texture2D>();
            rig.Stagger(1f);
            yield return Shots(w.Pixel, shots, new[] { 1, 5, 10, 16, 24, 34 }, bot.Step);
            WriteStrip("stagger", shots);
            yield return Frames(30, bot.Step);

            // Hareketi azalt: kuyruk durgun (iki kare ayni poz)
            MotionSettings.Set(true, persist: false);
            yield return Frames(10, bot.Step);
            shots = new List<Texture2D>();
            yield return Shots(w.Pixel, shots, new[] { 0, 20, 40 }, bot.Step);
            WriteStrip("reduced", shots);
            MotionSettings.Set(false, persist: false);
            yield return Frames(20, bot.Step);

            // Olum: gevser ve sarkar
            _netOn = false;
            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            for (int i = 0; i < 120 && rig.State != PufoState.Hit; i++) yield return null;
            if (rig.State != PufoState.Hit) rig.OnHit(); // engel isabet etmediyse (ziplanan/bos serit): gorsel carpma pozu
            Assert.AreEqual(PufoState.Hit, rig.State);
            shots = new List<Texture2D>();
            yield return Shots(w.Pixel, shots, new[] { 1, 6, 12, 20, 32, 50 });
            WriteStrip("hit", shots);

            Assert.IsTrue(File.Exists(Path.Combine(OutDir, "hit_strip.png")));
        }
    }
}
