using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Bendrunner;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// Character studio (README media): a plain scene built in code (neutral flat ground, PufoFactory + PufoLook = the egg from the
    /// game), side-front camera; game events (PlayerEvents) and the jump / dive ballistics are driven by hand as in PufoFeelCaptureTests.
    /// Output in MEDIA_FRAMES/s9_character/: f%05d.ppm (540x960, 180x320 x 3), stills/*.png (1080x1920, 270x480 x 4),
    /// contact_sheet.png (6 poses side by side, no labels, same ground line). Order: idle, run, jump, slide, dive, stagger.
    /// The run and stagger stills are picked from a window of frames: the moment with the largest difference from the idle still
    /// (widest stride, deepest lean), so the poses are easy to tell apart.
    /// </summary>
    [Explicit("Writes frames with graphics (README media); run by hand or by filter only: tools/capture-media.ps1")]
    [Category("Capture")]
    public class MarketingCharacterTests
    {
        private const float Dt = 1f / 60f;
        private static readonly Color Neutral = new Color32(0xEF, 0xEA, 0xE2, 255);
        // Framing: wide and high enough for the top of a jump (hair tuft included) and the ground line.
        private static readonly Vector3 Pivot = new Vector3(0f, 1.7f, 0f);
        private static readonly Vector3 CamPos = new Vector3(-3.3f, 2.5f, 5.6f);
        private const float CamFov = 35f;
        private static readonly string[] PoseNames = { "idle", "run", "jump", "slide", "dive", "stagger" };
        // A pose should differ from idle by at least this mean per-pixel difference (0..255, inside the silhouettes).
        private const float MinPoseDiff = 6f;
        // Minimum distance between the character and the still's edge, in pixels of the 1080x1920 still.
        private const int EdgeMargin = 24;
        // At the top the margin is larger: the hair tuft floats above the head during a jump and must be inside the still too
        // (with the old framing the tuft was outside the picture while the head itself was still 50 px from the edge).
        private const int TopMargin = 100;

        private readonly List<Object> _trash = new List<Object>();
        private readonly Dictionary<string, Texture2D> _stills = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, float> _diffs = new Dictionary<string, float>();
        private GameObject _root;
        private Transform _player;
        private PufoRig _rig;
        private Camera _cam;
        private RenderTexture _lo, _hi;
        private float _y, _vy;
        private bool _air, _diving;
        private MarketingRecorder _rec;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (_rec != null) _rec.Dispose();
            if (_cam != null) _cam.targetTexture = null;
            if (_lo != null) { _lo.Release(); Object.Destroy(_lo); }
            if (_hi != null) { _hi.Release(); Object.Destroy(_hi); }
            if (_root != null) Object.Destroy(_root);
            foreach (Object o in _trash) if (o != null) Object.Destroy(o);
            foreach (Texture2D t in _stills.Values) if (t != null) Object.Destroy(t);
            _stills.Clear();
            _trash.Clear();
            PlayerEvents.ClearAll();
            yield return null;
        }

        private void Build()
        {
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, false);
            AudioListener.volume = 0f;
            Shader.SetGlobalFloat("_CurveStrength", 0f);
            Shader.SetGlobalFloat("_CurveX", 0f);
            PufoLook.ApplyLight();
            _root = new GameObject("CharacterStudio");
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(_root.transform, false);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, 200f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(ground.GetComponent<Collider>());
            ground.transform.SetParent(_root.transform, false);
            ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            ground.transform.localScale = new Vector3(80f, 80f, 1f);
            var gm = new Material(Shader.Find("Unlit/Color")) { color = Neutral };
            _trash.Add(gm);
            ground.GetComponent<MeshRenderer>().sharedMaterial = gm;

            _player = new GameObject("Player").transform;
            _player.SetParent(_root.transform, false);
            _rig = PufoFactory.Create(_player);
            PufoLook.ApplyScale(_rig, PufoTuning.VisualScale);
            PufoLook.ApplyEgg(_rig);
            _rig.GroundWorldY = 0f;
            _rig.RunSpeed01 = 0.7f;

            _cam = new GameObject("StudioCam", typeof(Camera)).GetComponent<Camera>();
            _cam.transform.SetParent(_root.transform, false);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Neutral;
            _cam.fieldOfView = CamFov;
            _cam.allowMSAA = false;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 80f;
            _cam.transform.position = CamPos;
            _cam.transform.LookAt(Pivot);
            _lo = NewRt(180, 320);
            _hi = NewRt(270, 480);
            _cam.targetTexture = _lo;
            _cam.enabled = false;
            _y = 0f; _vy = 0f; _air = false; _diving = false;
        }

        private RenderTexture NewRt(int w, int h)
        {
            return new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1, useMipMap = false };
        }

        // Every game frame: jump / dive ballistics (the game's 9.81 gravity), then the end-of-frame recording.
        private IEnumerator Tick(int frames, System.Action each = null)
        {
            for (int i = 0; i < frames; i++)
            {
                if (_air)
                {
                    _vy -= 9.81f * Dt;
                    _y += _vy * Dt;
                    if (_y <= 0f)
                    {
                        _y = 0f; _vy = 0f; _air = false; _diving = false;
                        _player.position = Vector3.zero;
                        PlayerEvents.RaiseLanded();
                    }
                }
                _player.position = new Vector3(0f, _y, 0f);
                if (each != null) each();
                yield return _rec.Frame();
            }
        }

        private void Jump()
        {
            _vy = 6f; _air = true;
            PlayerEvents.RaiseJumped();
        }

        // Renders the current pose at 270x480 and returns it (the caller owns the texture).
        private Texture2D Grab()
        {
            _cam.targetTexture = _hi;
            _cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _hi;
            var small = new Texture2D(_hi.width, _hi.height, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, _hi.width, _hi.height), 0, 0);
            small.Apply();
            RenderTexture.active = prev;
            _cam.targetTexture = _lo;
            return small;
        }

        private static bool IsCharacter(Color32 c)
        {
            Color32 bg = Neutral;
            return Mathf.Abs(c.r - bg.r) + Mathf.Abs(c.g - bg.g) + Mathf.Abs(c.b - bg.b) >= 9;
        }

        // Mean per-pixel difference (0..255) between two stills, over the pixels where either one shows the character.
        private static float MeanDiff(Texture2D a, Texture2D b)
        {
            Color32[] pa = a.GetPixels32(), pb = b.GetPixels32();
            long sum = 0;
            int n = 0;
            for (int i = 0; i < pa.Length; i++)
            {
                if (!IsCharacter(pa[i]) && !IsCharacter(pb[i])) continue;
                n++;
                sum += Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b);
            }
            return n == 0 ? 0f : sum / (3f * n);
        }

        // Still of the current moment.
        private void Still(string name)
        {
            Texture2D t = Grab();
            _stills[name] = t;
            _diffs[name] = name == "idle" ? 0f : MeanDiff(_stills["idle"], t);
            Debug.Log("[MKT] still " + name + " (difference from idle " + _diffs[name].ToString("0.0") + ")");
        }

        // Plays `frames` game frames and keeps the moment with the largest difference from idle as the still and the poster mark.
        private IEnumerator BestStill(string name, int frames)
        {
            Texture2D best = null;
            float bestDiff = -1f;
            int bestIndex = 0;
            for (int i = 0; i < frames; i++)
            {
                yield return Tick(1);
                Texture2D g = Grab();
                float d = MeanDiff(_stills["idle"], g);
                if (d > bestDiff)
                {
                    if (best != null) Object.Destroy(best);
                    best = g;
                    bestDiff = d;
                    bestIndex = _rec.Captured - 1;
                }
                else Object.Destroy(g);
            }
            _stills[name] = best;
            _diffs[name] = bestDiff;
            _rec.Marks[name] = bestIndex;
            Debug.Log("[MKT] still " + name + " (difference from idle " + bestDiff.ToString("0.0") + ")");
        }

        // 4x nearest-neighbour upscale of a 270x480 still to 1080x1920, written as PNG.
        private void SaveStill(string dir, string name, Texture2D small)
        {
            const int K = 4;
            int W = small.width * K, H = small.height * K;
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            Color32[] src = small.GetPixels32();
            var dst = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Color32 c = src[(y / K) * small.width + x / K];
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(big);
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Character()
        {
            string outDir = Path.Combine(MarketingRecorder.Root, "s9_character");
            Directory.CreateDirectory(outDir);
            string stills = Path.Combine(outDir, "stills");
            Directory.CreateDirectory(stills);
            foreach (string f in Directory.GetFiles(stills, "*.png")) File.Delete(f);
            Time.captureDeltaTime = Dt;
            Build();
            _rec = new MarketingRecorder("s9_character");
            _rec.AttachCamera(_cam, _lo);
            yield return null;
            yield return null;
            _rig.SetState(PufoState.Idle);

            // 1) standing (1.8 s; blinking and looking around happen on their own)
            yield return Tick(60);
            Still("idle");
            _rec.Mark("idle");
            yield return Tick(48);

            // 2) running (2.2 s); the still is the frame of the widest stride
            _rig.SetState(PufoState.Run);
            yield return Tick(20);
            yield return BestStill("run", 60);
            yield return Tick(50);

            // 3) jump: still at the top (v = 6, top at about 0.61 s)
            Jump();
            yield return Tick(37);
            Still("jump");
            _rec.Mark("jump");
            yield return Tick(90);

            // 4) slide
            PlayerEvents.RaiseSlid();
            yield return Tick(34);
            Still("slide");
            _rec.Mark("slide");
            yield return Tick(30);
            PlayerEvents.RaiseSlideEnded();
            yield return Tick(70);

            // 5) dive: jump, then crouch in mid-air
            Jump();
            yield return Tick(14);
            PlayerEvents.RaiseSlid();
            _diving = true;
            _vy = Mathf.Min(_vy, -4f);
            yield return Tick(8);
            Still("dive");
            _rec.Mark("dive");
            yield return Tick(60, () => { if (_air && _diving) _vy = Mathf.Min(_vy, -8f); });
            PlayerEvents.RaiseSlideEnded();
            yield return Tick(80);

            // 6) stagger: sway; the still is the frame of the deepest lean
            _rig.Stagger(1f);
            yield return BestStill("stagger", 45);
            yield return Tick(40);
            _rig.Stagger(-1f, 0.5f);
            yield return Tick(60);
            _rig.SetState(PufoState.Idle);
            yield return Tick(40);

            foreach (string name in PoseNames) SaveStill(stills, name, _stills[name]);
            var report = new StringBuilder("[MKT] pose difference from idle:");
            foreach (string name in PoseNames) report.Append(' ').Append(name).Append(' ').Append(_diffs[name].ToString("0.0"));
            Debug.Log(report.ToString());
            SaveContactSheet(outDir);
            int n = _rec.Finalize(0, _rec.Captured - 1, _rec.Marks["run"],
                "character studio: neutral ground, scene built in code; jump / dive ballistics driven by hand (as in PufoFeelCaptureTests)");
            Debug.Log("[MKT] s9_character: " + n + " frames");
            Assert.IsTrue(File.Exists(Path.Combine(outDir, "contact_sheet.png")));
            Assert.GreaterOrEqual(_diffs["run"], MinPoseDiff, "run pose is too close to idle");
            Assert.GreaterOrEqual(_diffs["stagger"], MinPoseDiff, "stagger pose is too close to idle");
        }

        // The combined bounding box of the six stills (everything but the ground colour) is cropped and the poses are placed side
        // by side; no labels. Also checks that no pose touches the edge of its still (nothing cut off).
        private void SaveContactSheet(string outDir)
        {
            var imgs = new Texture2D[PoseNames.Length];
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int i = 0; i < PoseNames.Length; i++)
            {
                imgs[i] = new Texture2D(2, 2, TextureFormat.RGB24, false);
                imgs[i].LoadImage(File.ReadAllBytes(Path.Combine(outDir, "stills", PoseNames[i] + ".png")));
                Color32[] px = imgs[i].GetPixels32();
                int w = imgs[i].width, h = imgs[i].height;
                int pMinX = int.MaxValue, pMinY = int.MaxValue, pMaxX = -1, pMaxY = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (!IsCharacter(px[y * w + x])) continue;
                        if (x < pMinX) pMinX = x; if (x > pMaxX) pMaxX = x;
                        if (y < pMinY) pMinY = y; if (y > pMaxY) pMaxY = y;
                    }
                if (pMinX < minX) minX = pMinX; if (pMaxX > maxX) maxX = pMaxX;
                if (pMinY < minY) minY = pMinY; if (pMaxY > maxY) maxY = pMaxY;
                Debug.Log("[MKT] pose " + PoseNames[i] + " bounds x " + pMinX + ".." + pMaxX + " y " + pMinY + ".." + pMaxY + " of " + w + "x" + h);
                Assert.GreaterOrEqual(pMinX, EdgeMargin, PoseNames[i] + " is cut off on the left");
                Assert.LessOrEqual(pMaxY, h - 1 - TopMargin, PoseNames[i] + " has no room for the hair tuft at the top");
                Assert.LessOrEqual(pMaxX, w - 1 - EdgeMargin, PoseNames[i] + " is cut off on the right");
                Assert.GreaterOrEqual(pMinY, EdgeMargin, PoseNames[i] + " is cut off at the bottom");
            }
            const int pad = 48;
            int cw = (maxX - minX + 1) + 2 * pad, ch = (maxY - minY + 1) + 2 * pad;
            int x0 = Mathf.Max(0, minX - pad), y0 = Mathf.Max(0, minY - pad);
            cw = Mathf.Min(cw, imgs[0].width - x0);
            ch = Mathf.Min(ch, imgs[0].height - y0);
            int gap = 24;
            int sw = cw * PoseNames.Length + gap * (PoseNames.Length - 1), sh = ch;
            var sheet = new Texture2D(sw, sh, TextureFormat.RGB24, false);
            var dst = new Color32[sw * sh];
            Color32 n = Neutral;
            for (int i = 0; i < dst.Length; i++) dst[i] = n;
            for (int p = 0; p < PoseNames.Length; p++)
            {
                Color32[] px = imgs[p].GetPixels32();
                int w = imgs[p].width;
                int ox = p * (cw + gap);
                for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++)
                        dst[y * sw + ox + x] = px[(y0 + y) * w + x0 + x];
            }
            sheet.SetPixels32(dst);
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "contact_sheet.png"), sheet.EncodeToPNG());
            Object.Destroy(sheet);
            foreach (Texture2D t in imgs) Object.Destroy(t);
            Debug.Log("[MKT] contact_sheet " + sw + "x" + sh);
        }
    }
}
