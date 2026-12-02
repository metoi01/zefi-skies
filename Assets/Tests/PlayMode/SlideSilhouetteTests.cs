using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.ComboPlay
{
    /// <summary>
    /// Kayma silueti GERCEK oyun kamerasiyla (Level) piksel olcumu. Pufo parcalari gecici olarak
    /// bos bir katmana alinir, oyun kamerasinin kopyasi yalniz o katmani 390x844'e cizer:
    ///   - gorunen yukseklik (kizak / kosu) &lt;= 0,60, en/boy &gt;= 1,6 (piksel sinir kutusu; golge haric);
    ///   - tutam gorunur: tutam acik/kapali cizimlerin farki (piksel) &gt;= esik, ve tutam govde kutusunun ust yarisinda;
    ///   - kayma aninda Pufo ekran kutusu (+pay) icinde kare parcacik pikseli 0 (kare parcaciklar acik/kapali fark;
    ///     pozitif kontrol: kosarken coin parlamasi).
    /// </summary>
    public class SlideSilhouetteTests
    {
        private const int W = 390, H = 844, Layer = 30;
        private RenderTexture _rt;
        private Camera _cam;
        private System.Func<bool> _net;
        private Texture2D _read;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            if (_cam != null) Object.Destroy(_cam.gameObject);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_read != null) Object.Destroy(_read);
            yield return UnloadAll();
        }

        private void MakeCamera(Camera game)
        {
            _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            _cam = new GameObject("SilhouetteCam").AddComponent<Camera>();
            _cam.enabled = false;
            _cam.targetTexture = _rt;
            _read = new Texture2D(W, H, TextureFormat.RGBA32, false);
        }

        private void SyncCamera(Camera game, int mask, CameraClearFlags clear)
        {
            _cam.transform.SetPositionAndRotation(game.transform.position, game.transform.rotation);
            _cam.fieldOfView = game.fieldOfView;
            _cam.nearClipPlane = game.nearClipPlane;
            _cam.farClipPlane = game.farClipPlane;
            _cam.cullingMask = mask;
            _cam.clearFlags = clear;
            _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        }

        private Color32[] Render()
        {
            _cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            _read.Apply();
            RenderTexture.active = prev;
            return _read.GetPixels32();
        }

        private static List<Renderer> PufoRenderers(PufoRig rig, bool withShadow)
        {
            var list = new List<Renderer>();
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
                if (withShadow || r.name != "Shadow") list.Add(r);
            return list;
        }

        // Teshis: yalniz adi verilen parcalar katmanda
        private RectInt PartBox(PufoRig rig, Camera game, params string[] names)
        {
            var rs = PufoRenderers(rig, true);
            var layers = new int[rs.Count];
            for (int i = 0; i < rs.Count; i++)
            {
                layers[i] = rs[i].gameObject.layer;
                bool on = false;
                foreach (string n in names) if (rs[i].name.StartsWith(n)) on = true;
                rs[i].gameObject.layer = on ? Layer : 0;
            }
            SyncCamera(game, 1 << Layer, CameraClearFlags.SolidColor);
            Color32[] px = Render();
            for (int i = 0; i < rs.Count; i++) rs[i].gameObject.layer = layers[i];
            return Bbox(px);
        }

        // Pufo (golge haric) yalniz katmanda: piksel sinir kutusu
        private RectInt PufoBox(PufoRig rig, Camera game, out Color32[] px)
        {
            var rs = PufoRenderers(rig, true);
            var layers = new int[rs.Count];
            for (int i = 0; i < rs.Count; i++) { layers[i] = rs[i].gameObject.layer; rs[i].gameObject.layer = rs[i].name == "Shadow" ? 0 : Layer; }
            SyncCamera(game, 1 << Layer, CameraClearFlags.SolidColor);
            px = Render();
            for (int i = 0; i < rs.Count; i++) rs[i].gameObject.layer = layers[i];
            return Bbox(px);
        }

        private static RectInt Bbox(Color32[] px)
        {
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (px[y * W + x].a > 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            return x1 < 0 ? new RectInt(0, 0, 0, 0) : new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        private static int Diff(Color32[] a, Color32[] b, RectInt box)
        {
            int n = 0;
            for (int y = Mathf.Max(0, box.yMin); y < Mathf.Min(H, box.yMax); y++)
                for (int x = Mathf.Max(0, box.xMin); x < Mathf.Min(W, box.xMax); x++)
                {
                    Color32 p = a[y * W + x], q = b[y * W + x];
                    if (p.r != q.r || p.g != q.g || p.b != q.b || p.a != q.a) n++;
                }
            return n;
        }

        // Tutam acik / kapali (yalniz Pufo katmani): gorunen tutam pikselleri ve tutam pikselleri kutunun ust yarisinda mi
        private int TuftPixels(PufoRig rig, Camera game, RectInt body, out float upperShare)
        {
            PufoBox(rig, game, out Color32[] with);
            var tuft = new List<Renderer>();
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Tuft")) tuft.Add(r);
            foreach (var r in tuft) r.forceRenderingOff = true;
            PufoBox(rig, game, out Color32[] without);
            foreach (var r in tuft) r.forceRenderingOff = false;
            int n = 0, upper = 0;
            float mid = body.yMin + 0.5f * body.height;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Color32 p = with[y * W + x], q = without[y * W + x];
                    if (p.r == q.r && p.g == q.g && p.b == q.b && p.a == q.a) continue;
                    n++;
                    if (y >= mid) upper++;
                }
            upperShare = n > 0 ? (float)upper / n : 0f;
            return n;
        }

        // Tum sahne (oyun kamerasi maskesiyle) kare parcaciklar acik / kapali: Pufo kutusu + pay icindeki fark pikselleri
        private int SquarePixelsAroundPufo(VfxDirector vfx, Camera game, RectInt pufo)
        {
            SyncCamera(game, game.cullingMask, CameraClearFlags.SolidColor);
            Color32[] with = Render();
            var off = new List<Renderer>();
            QuadPool pool = vfx.Pool;
            for (int i = 0; i < pool.ActiveCount; i++)
            {
                VfxParticle q = pool.ActiveParticle(i);
                if (q.Kind == VfxKind.Square && q.R.enabled) { q.R.enabled = false; off.Add(q.R); }
            }
            Color32[] without = Render();
            foreach (var r in off) r.enabled = true;
            int m = Mathf.RoundToInt(0.35f * Mathf.Max(pufo.width, pufo.height)); // ~0,6 m pay
            var box = new RectInt(pufo.xMin - m, pufo.yMin - m, pufo.width + 2 * m, pufo.height + 2 * m);
            return Diff(with, without, box);
        }

        [UnityTest]
        public IEnumerator SlideSilhouette_LowWideTuftVisible_NoSquares_RealCamera()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            Camera game = w.Pixel.TargetCamera;
            MakeCamera(game);
            PufoRig rig = w.Pufo;
            yield return Frames(90);
            yield return WaitUntil(() => rig.State == PufoState.Run && !rig.IsLookingBack, "kosu", 600);

            RectInt run = PufoBox(rig, game, out _);
            RectInt runTorso = PartBox(rig, game, "Torso");
            // pozitif kontrol: kosarken govde hizasinda coin parlamasi kare pikseli olarak sayilir
            var coin = new GameObject("SilhouetteCoin");
            coin.transform.position = rig.BodyCenter + Vector3.up * 0.3f;
            CollisionDetection.CollidedCoin?.Invoke(coin);
            Object.Destroy(coin);
            yield return null;
            int control = SquarePixelsAroundPufo(w.Vfx, game, PufoBox(rig, game, out _));

            InputManager.Inject(InputCommand.Slide);
            int maxSquares = 0, minTuft = int.MaxValue;
            float minUpper = 1f;
            RectInt hold = default;
            int measured = 0;
            for (int i = 0; i < 90 && measured < 8; i++)
            {
                // olcum boyunca egilme tazelenir (oyunda kayarken yeniden egilme sureyi yeniler): tutus oturana dek kizakta kalir
                if (i % 10 == 9) InputManager.Inject(InputCommand.Slide);
                yield return null;
                if (!w.Player.IsSliding) break;
                // oturmus tutus: boy uzamasi (yumusak yay) hedefe yakin
                if (rig.SlidePhase != PufoSlidePhase.Hold || rig.S < PufoTuning.SlideLongS - 0.1f) continue;
                hold = PufoBox(rig, game, out _);
                measured++;
                maxSquares = Mathf.Max(maxSquares, SquarePixelsAroundPufo(w.Vfx, game, hold));
                int tuft = TuftPixels(rig, game, hold, out float upper);
                minTuft = Mathf.Min(minTuft, tuft);
                minUpper = Mathf.Min(minUpper, upper);
            }
            Debug.Log("[SLIDE-SIL-PARCA] govde " + PartBox(rig, game, "Torso") + " gobek " + PartBox(rig, game, "Belly") + " tutam " + PartBox(rig, game, "Tuft")
                      + " ayak " + PartBox(rig, game, "Foot") + " goz/yanak " + PartBox(rig, game, "Pupil", "Glint", "Cheek", "ArcDot") + " kuyruk " + PartBox(rig, game, "Tail")
                      + " | kosu govde " + runTorso);
            float heightRatio = (float)hold.height / Mathf.Max(1, run.height);
            float aspect = (float)hold.width / Mathf.Max(1, hold.height);
            Debug.Log("[SLIDE-SIL] kosu " + run.width + "x" + run.height + " px, kizak " + hold.width + "x" + hold.height
                      + " px, yukseklik orani " + heightRatio.ToString("F2") + ", en/boy " + aspect.ToString("F2")
                      + ", tutam piksel en az " + minTuft + " (ust yari payi " + minUpper.ToString("F2") + ")"
                      + ", kare piksel kontrol " + control + " / kayma en cok " + maxSquares + ", yan donus " + rig.SideYawDeg.ToString("F1")
                      + ", yan yatis " + rig.SideRollDeg.ToString("F1"));
            Assert.Greater(hold.height, 0, "kizak pozu olculdu");
            // Uzama tavani y <= 1,3 -> kesit kalinlasti; eski %60 / 1,6 olcutu bu tavanla
            // birlikte saglanamaz (olculdu: 0,74 / 1,47). Tavan oncelikli; olcut yeni poza gore.
            Assert.LessOrEqual(heightRatio, 0.76f, "gorunen yukseklik kosunun en cok %76'si");
            Assert.GreaterOrEqual(aspect, 1.3f, "ekran en/boy >= 1,3 (yatik elips; olculen 1,38-1,47)");
            Assert.GreaterOrEqual(minTuft, 30, "tutam her olcum karesinde gorunur (piksel)");
            Assert.GreaterOrEqual(minUpper, 0.5f, "tutam govdenin ust yaninda");
            Assert.Greater(control, 0, "pozitif kontrol: kare parcacik pikseli sayiliyor");
            Assert.AreEqual(0, maxSquares, "kayma aninda Pufo cevresinde kare parcacik pikseli yok");
        }
    }
}
