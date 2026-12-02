using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.World;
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
    /// Kayma kare seridi (gercek Level, telefon 390x844 + bir masaustu 1280x720 karesi). Evreler: kosu, hazirlik,
    /// takla, temas, kizak, kalkis hazirligi, dogrulma, cikis sekmesi; havada dalis ve dalistan inis.
    /// Cikti: docs/art/captures/world-variety/slide/ (tek tek kareler, Pufo'ya yakin kirpilmis serit ve hacim tablosu).
    /// Grafikli: -testFilter Bendrunner.Tests.ComboPlay.SlideCaptureTests
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class SlideCaptureTests
    {
        private static string OutputDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../docs/art/captures/world-variety/slide"));
        private const int Crop = 170, Zoom = 2, Cols = 5;

        private int _w, _h;
        private RenderTexture _uiRt;
        private Camera _uiCam;
        private System.Func<bool> _net;
        private readonly List<Texture2D> _crops = new List<Texture2D>();
        private readonly System.Text.StringBuilder _table = new System.Text.StringBuilder();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            foreach (var t in _crops) if (t != null) Object.Destroy(t);
            _crops.Clear();
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator CaptureSlideStrip()
        {
            Directory.CreateDirectory(OutputDir);
            foreach (var f in Directory.GetFiles(OutputDir, "*.png")) File.Delete(f);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            Prepare(w.Pixel, w.Sky, w.Ui, 390, 844);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            PufoRig rig = w.Pufo;
            _tracker = rig.gameObject.AddComponent<SlideRunTracker>();
            _tracker.Rig = rig;
            _table.AppendLine("kare | evre | durum | olcek (x,y,z) | x*y*z");
            yield return Frames(90);

            // Yerden kayma: kosu, hazirlik, dalis, temas, karin ustu, kalkis hazirligi, dogrulma, cikis sekmesi
            yield return WaitUntil(() => rig.State == PufoState.Run && !rig.IsLookingBack, "kosu", 600);
            Shot(w, rig, "01_kosu");
            InputManager.Inject(InputCommand.Slide);
            yield return Frames(1); Shot(w, rig, "02_hazirlik");
            yield return Frames(3); Shot(w, rig, "03_dalis");
            yield return WaitUntil(() => rig.SlideContacts > _contacts0, "temas", 60);
            Shot(w, rig, "04_temas");
            yield return Frames(12); Shot(w, rig, "05_karin_ustu");
            yield return WaitUntil(() => rig.SlidePrep01 > 0.6f, "kalkis hazirligi", 120);
            Shot(w, rig, "06_kalkis_hazirligi");
            yield return WaitUntil(() => rig.State == PufoState.Run, "kalkis", 120);
            yield return Frames(3); Shot(w, rig, "07_dogrulma");
            yield return Frames(5); Shot(w, rig, "08_cikis_sekmesi");

            // Havada egilme: dalis, inis, karin ustu
            yield return Frames(40);
            InputManager.Inject(InputCommand.Jump);
            yield return Frames(14);
            InputManager.Inject(InputCommand.Slide);
            yield return Frames(3); Shot(w, rig, "09_havada_dalis");
            yield return WaitUntil(() => rig.State == PufoState.Slide, "dalistan inis", 120);
            yield return Frames(1); Shot(w, rig, "10_dalistan_inis");
            yield return Frames(10); Shot(w, rig, "11_dalistan_karin_ustu");
            yield return WaitUntil(() => rig.State == PufoState.Run, "kalkis 2", 120);
            yield return Frames(4); Shot(w, rig, "12_ikinci_kalkis");

            WriteStrip();
            _table.AppendLine();
            _table.AppendLine("DOGRULAMA (her kare, kayma bitisinden sonraki Run evresi; sonraki ziplama/egilmeye dek): Run karesi " + _tracker.RunFrames
                + ", y en cok " + _tracker.RunMaxY.ToString("F3") + " (olcut <= 1,1), yan donus en cok " + _tracker.RunMaxSide.ToString("F1")
                + " derece (olcut <= 30); kayma karesi " + _tracker.SlideFrames + ", y en cok " + _tracker.SlideMaxY.ToString("F3")
                + " (<= 1,3), en/boy en cok " + _tracker.SlideMaxAspect.ToString("F2") + " (<= 2,1)");
            File.WriteAllText(Path.Combine(OutputDir, "hacim.txt"), _table.ToString());
            Assert.LessOrEqual(_tracker.RunMaxY, 1.1f, "Run y <= 1,1");
            Assert.LessOrEqual(_tracker.RunMaxSide, 30f, "Run yan donus <= 30");

            // Engel alti (telefon): High ve Tunnel'in altindan kayma
            yield return Frames(60);
            yield return SlideUnder(w, rig, ObstacleKind.High, "engel_high_390");
            yield return Frames(90);
            yield return SlideUnder(w, rig, ObstacleKind.Tunnel, "engel_tunnel_390");

            // Masaustu: High altinda kayma
            yield return Frames(90);
            Prepare(w.Pixel, w.Sky, w.Ui, 1280, 720);
            yield return SlideUnder(w, rig, ObstacleKind.High, "desktop_1280_engel_high");
            File.WriteAllText(Path.Combine(OutputDir, "engel.txt"), _obstacleLog.ToString());
        }

        private int _contacts0 => 0;
        private SlideRunTracker _tracker;
        private static readonly Collider[] CoinCols = new Collider[32];

        // Oyuncunun 4 m cevresindeki coin'ler: oyuncuya gore konum, cizim kapali mi, collider acik mi
        private static string CoinNote(GameWiring w)
        {
            Vector3 f = w.Player.player.transform.position;
            int n = Physics.OverlapSphereNonAlloc(f, 4f, CoinCols, ~0, QueryTriggerInteraction.Collide);
            var sb = new System.Text.StringBuilder("coin:");
            for (int i = 0; i < n; i++)
            {
                if (CoinCols[i] == null || !CoinCols[i].CompareTag("Coin")) continue;
                Vector3 d = CoinCols[i].transform.position - f;
                Renderer r = CoinCols[i].GetComponent<Renderer>();
                sb.Append(" (" + d.x.ToString("F1") + "," + d.y.ToString("F1") + "," + d.z.ToString("F1") + (r != null && r.forceRenderingOff ? " gizli" : " acik")
                          + (r != null && r.enabled ? "" : " kapali") + ")");
            }
            return sb.ToString() + " gizli sayisi " + (w.Vfx != null ? w.Vfx.HiddenCoinRenderers : -1);
        }
        private static readonly RaycastHit[] RayHits = new RaycastHit[16];
        private readonly System.Text.StringBuilder _obstacleLog = new System.Text.StringBuilder();

        // Engeli Pufo'nun seridinde 4 m one isinlar, hemen egilir, govde engelin altina girince kare alir.
        private IEnumerator SlideUnder(GameWiring w, PufoRig rig, ObstacleKind kind, string name)
        {
            yield return WaitUntil(() => rig.State == PufoState.Run && !rig.IsLookingBack, "kosu", 600);
            Vector3 pos = w.Player.player.transform.position;
            ObstacleInfo info = Teleport(w.World, pos.x, pos.z + 4f, kind);
            Physics.SyncTransforms();
            InputManager.Inject(InputCommand.Slide);
            // High: Pufo barin arka kenarini gecince bar kamera ile Pufo arasinda kalir ("altindan gecti" okunur);
            // Tunnel: tunelin icinde.
            float at = kind == ObstacleKind.High ? info.ZEnd + 0.2f : info.ZStart + Mathf.Min(1.2f, 0.5f * (info.ZEnd - info.ZStart));
            yield return WaitUntil(() => w.Player.player.transform.position.z >= at, "engelin alti", 120);
            Save(w, name, false);
            // Derinlik kaniti: kameradan Pufo'nun gorsel tepesine isin engelin collider'ina mi carpiyor (engel onde mi)
            Camera cam = w.Pixel.TargetCamera;
            Vector3 topPt = rig.BodyCenter + Vector3.up * 0.3f;
            Vector3 dir = topPt - cam.transform.position;
            bool blocked = false;
            int hits = Physics.RaycastNonAlloc(cam.transform.position, dir.normalized, RayHits, dir.magnitude, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits; i++)
                if (RayHits[i].collider != null && RayHits[i].collider.transform.IsChildOf(info.transform)) blocked = true;
            int hidden = w.Vfx != null ? w.Vfx.HiddenCoinRenderers : -1;
            _obstacleLog.AppendLine(name + ": kamera->Pufo tepesi isini engelden geciyor (engel Pufo'nun onunde cizilir): " + blocked
                + ", gizli coin renderer " + hidden);
            float top = float.MinValue;
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == "Torso" || t.name == "Belly" || t.name.StartsWith("Tuft")) top = Mathf.Max(top, EllipsoidTop(t));
            _obstacleLog.AppendLine(name + ": tur " + kind + ", engel z " + info.ZStart.ToString("F2") + ".." + info.ZEnd.ToString("F2")
                + ", oyuncu z " + w.Player.player.transform.position.z.ToString("F2") + ", gorsel tepe (govde+gobek+tutam, gercek yuzey) "
                + (top - w.Player.player.transform.position.y).ToString("F2") + " m (zemin ustu; High alt kenari "
                + Bendrunner.World.WorldLayout.HighBottom.ToString("F2") + " m), kayiyor " + w.Player.IsSliding + ", evre " + rig.SlidePhase);
        }

        // Birim kure mesh'li parcanin dunyada en ust noktasi (destek fonksiyonu)
        private static float EllipsoidTop(Transform part)
        {
            MeshFilter mf = part.GetComponent<MeshFilter>();
            if (mf == null) return float.MinValue;
            Vector3 half = Vector3.Scale(mf.sharedMesh.bounds.extents, part.lossyScale);
            Vector3 n = part.InverseTransformDirection(Vector3.up);
            float x = half.x * n.x, y = half.y * n.y, z = half.z * n.z;
            return part.position.y + Mathf.Sqrt(x * x + y * y + z * z);
        }

        private void Shot(GameWiring w, PufoRig rig, string name)
        {
            Texture2D big = Save(w, name, true);
            Vector3 s = rig.Body.localScale;
            _table.AppendLine(name + " | " + rig.SlidePhase + " | " + rig.State + " | (" + s.x.ToString("F2") + ", "
                              + s.y.ToString("F2") + ", " + s.z.ToString("F2") + ") | " + (s.x * s.y * s.z).ToString("F3")
                              + " | yan " + rig.HeadingDeg.ToString("F0") + " | " + CoinNote(w));
            Vector3 vp = w.Pixel.TargetCamera.WorldToViewportPoint(rig.BodyCenter);
            RectInt vpr = w.Pixel.Grid.Viewport;
            int cx = Mathf.Clamp(vpr.x + Mathf.RoundToInt(vp.x * vpr.width), Crop / 2, _w - Crop / 2);
            int cy = Mathf.Clamp(vpr.y + Mathf.RoundToInt(vp.y * vpr.height) + 10, Crop / 2, _h - Crop / 2);
            Color[] px = big.GetPixels(cx - Crop / 2, cy - Crop / 2, Crop, Crop);
            var crop = new Texture2D(Crop, Crop, TextureFormat.RGB24, false);
            crop.SetPixels(px);
            crop.Apply();
            _crops.Add(crop);
            Object.Destroy(big);
        }

        private void WriteStrip()
        {
            int cell = Crop * Zoom, gap = 4;
            int rows = (_crops.Count + Cols - 1) / Cols;
            int W = Cols * cell + (Cols + 1) * gap, H = rows * cell + (rows + 1) * gap;
            var dst = new Color32[W * H];
            for (int i = 0; i < dst.Length; i++) dst[i] = new Color32(250, 248, 246, 255);
            for (int k = 0; k < _crops.Count; k++)
            {
                int col = k % Cols, row = rows - 1 - k / Cols;
                int ox = gap + col * (cell + gap), oy = gap + row * (cell + gap);
                Color32[] src = _crops[k].GetPixels32();
                for (int y = 0; y < cell; y++)
                    for (int x = 0; x < cell; x++)
                        dst[(oy + y) * W + ox + x] = src[(y / Zoom) * Crop + x / Zoom];
            }
            var t = new Texture2D(W, H, TextureFormat.RGB24, false);
            t.SetPixels32(dst);
            t.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, "slide_strip.png"), t.EncodeToPNG());
            Object.Destroy(t);
        }

        private void Prepare(PixelRenderer pixel, SkyController sky, UiRoot ui, int w, int h)
        {
            _w = w; _h = h;
            pixel.Rebuild(w, h);
            pixel.enabled = false;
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
                _uiCam.nearClipPlane = 0.1f;
                _uiCam.farClipPlane = 2f; // yalniz Canvas (planeDistance 1): dunyadaki UI katmanli nesneler (FloatMarks) cizilmez
                _uiCam.enabled = false;
            }
            _uiCam.targetTexture = _uiRt;
            ui.Frame.ScreenSize = () => new Vector2(w, h);
            ui.Frame.SafeArea = () => new Rect(0, 0, w, h);
            ui.Frame.Refit();
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = _uiCam;
            ui.Canvas.planeDistance = 1f;
        }

        private Texture2D Save(GameWiring w, string name, bool keep)
        {
            Camera cam = w.Pixel.TargetCamera;
            RenderTexture world = w.Pixel.Texture;
            cam.Render();
            Texture2D small = Read(world);
            Canvas.ForceUpdateCanvases();
            _uiCam.Render();
            Texture2D ui = Read(_uiRt);
            int sx = world.width, sy = world.height;
            Color32[] src = small.GetPixels32();
            Color32[] over = ui.GetPixels32();
            var dst = new Color32[_w * _h];
            // Oyunun kendi cercevesi: 9:16'dan genis ekranda dunya ortadaki 9:16 sutunda (PixelGrid.Viewport, tam sayi
            // olcek); yanlar duz renk (satirin kenar pikseli). Eskiden dunya tum genislige geriliyordu (masaustu "krep").
            RectInt vpr = w.Pixel.Grid.Viewport;
            int sc = Mathf.Max(1, w.Pixel.Grid.Scale);
            for (int y = 0; y < _h; y++)
            {
                int yy = Mathf.Clamp((y - vpr.y) / sc, 0, sy - 1);
                for (int x = 0; x < _w; x++)
                {
                    // oyunun yan bantlari: duz Palette.SkyTop (PixelRenderer arka plani)
                    bool inside = x >= vpr.x && x < vpr.x + vpr.width && y >= vpr.y && y < vpr.y + vpr.height;
                    int xx = Mathf.Clamp((x - vpr.x) / sc, 0, sx - 1);
                    Color32 a = inside ? src[yy * sx + xx] : (Color32)Bendrunner.Core.Visual.Palette.SkyTop;
                    Color32 b = over[y * _w + x];
                    float t = b.a / 255f;
                    dst[y * _w + x] = new Color32(
                        (byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            if (keep) return big;
            Object.Destroy(big);
            return null;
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

    /// <summary>Her karede (LateUpdate, rig'den sonra) kayma bitisinden sonraki Run ve kayma karelerinin olcegini/yan donusunu izler.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class SlideRunTracker : MonoBehaviour
    {
        public PufoRig Rig;
        public float RunMaxY, RunMaxSide, SlideMaxY, SlideMaxAspect;
        public int RunFrames, SlideFrames;
        private PufoState _prev;
        private bool _post;

        private void LateUpdate()
        {
            if (Rig == null) return;
            PufoState st = Rig.State;
            if (_prev == PufoState.Slide && st != PufoState.Slide) _post = st == PufoState.Run;
            if (st == PufoState.Jump || st == PufoState.Slide) _post = false;
            _prev = st;
            Vector3 s = Rig.Body.localScale;
            if (st == PufoState.Slide)
            {
                SlideFrames++;
                SlideMaxY = Mathf.Max(SlideMaxY, s.y);
                SlideMaxAspect = Mathf.Max(SlideMaxAspect, s.y / Mathf.Min(s.x, s.z));
            }
            if (_post && st == PufoState.Run)
            {
                RunFrames++;
                RunMaxY = Mathf.Max(RunMaxY, s.y);
                RunMaxSide = Mathf.Max(RunMaxSide, Mathf.Abs(Rig.SideYawDeg));
            }
        }
    }
}
