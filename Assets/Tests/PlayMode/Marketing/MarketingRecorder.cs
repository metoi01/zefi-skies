using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Unity.Collections;
using UnityEngine;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// Frame recorder for the README media (docs/media; a production tool, not game code). The game's low-resolution
    /// RenderTexture (PixelRenderer) is scaled up by an integer factor with nearest-neighbour filtering (540x960 = 180x320 x 3,
    /// so the pixel look is kept) and the UI is drawn on top by a separate camera (same method as ChaserCaptureTests).
    /// The game advances in 1/60 s steps (Time.captureDeltaTime); every second frame is written as an uncompressed PPM
    /// (P6): 30 fps at real speed. Frames go to MEDIA_FRAMES (default: &lt;project&gt;/Logs/media-frames), in
    /// &lt;scenario&gt;/raw/r%05d.ppm; Finalize moves the chosen range to &lt;scenario&gt;/f%05d.ppm (never committed).
    /// No sound: AudioListener.volume = 0.
    /// </summary>
    public sealed class MarketingRecorder
    {
        public const int DefaultW = 540, DefaultH = 960;
        public const float SimDt = 1f / 60f;

        public static string Root
        {
            get
            {
                string e = Environment.GetEnvironmentVariable("MEDIA_FRAMES");
                return string.IsNullOrEmpty(e) ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "media-frames")).Replace((char)92, '/') : e;
            }
        }

        public int Width { get; }
        public int Height { get; }
        public string Scenario { get; }
        public string RawDir { get; }
        public string OutDir { get; }

        /// <summary>Game frames per written frame (2: 60 -&gt; 30 fps).</summary>
        public int Every = 2;

        /// <summary>Number of frames written (index of the next frame).</summary>
        public int Captured { get; private set; }

        /// <summary>Game frame counter (number of Frame calls).</summary>
        public int SimFrames { get; private set; }

        /// <summary>Rolling window: while &gt; 0 only the last N frames are kept and older ones are deleted (scenarios that wait for a trigger). Hold() turns it off.</summary>
        public int RollingKeep;

        /// <summary>
        /// Vertical lens shift of the world camera, in normalized device units (0.3 = content moves up by 15 % of the frame height).
        /// Applied only while rendering a recorded frame, so game logic keeps using the normal projection. Used where the
        /// game's own framing cuts off the subject (the chaser peeks in from the bottom edge).
        /// </summary>
        public float LensShiftY;

        /// <summary>Index of the first frame still on disk.</summary>
        public int FirstKept { get; private set; }

        public readonly Dictionary<string, int> Marks = new Dictionary<string, int>();
        public readonly List<string> Notes = new List<string>();

        private PixelRenderer _pixel;
        private Camera _customCam;
        private RenderTexture _customRt;
        private UiRoot _ui;
        private Camera _uiCam;
        private RenderTexture _uiRt;

        public MarketingRecorder(string scenario, int width = DefaultW, int height = DefaultH)
        {
            Scenario = scenario;
            Width = width;
            Height = height;
            OutDir = Path.Combine(Root, scenario);
            RawDir = Path.Combine(OutDir, "raw");
            Directory.CreateDirectory(OutDir);
            DeleteFiles(OutDir, "*.ppm");
            DeleteFiles(OutDir, "*.png");
            DeleteFiles(OutDir, "*.txt");
            Directory.CreateDirectory(RawDir);
            DeleteFiles(RawDir, "*.ppm");
        }

        private static void DeleteFiles(string dir, string pattern)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, pattern)) File.Delete(f);
        }

        /// <summary>Prepares the pixel pipeline and (if given) the UI for recording. Called again after a scene change.</summary>
        public void Attach(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            ReleaseCamera();
            _pixel = pixel;
            _ui = ui;
            pixel.Rebuild(Width, Height);
            pixel.enabled = false;
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);
            if (ui == null) return;

            _uiRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            _uiCam = new GameObject("MarketingUiCamera").AddComponent<Camera>();
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.cullingMask = 1 << 5;
            _uiCam.orthographic = true;
            _uiCam.targetTexture = _uiRt;
            _uiCam.enabled = false;
            int w = Width, h = Height;
            ui.Frame.ScreenSize = () => new Vector2(w, h);
            ui.Frame.SafeArea = () => new Rect(0, 0, w, h);
            ui.Frame.Refit();
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = _uiCam;
            ui.Canvas.planeDistance = 1f;
        }

        /// <summary>Source without the pixel pipeline (character studio): the camera draws into a low-resolution RT, no UI.</summary>
        public void AttachCamera(Camera cam, RenderTexture rt)
        {
            ReleaseCamera();
            _pixel = null;
            _ui = null;
            _customCam = cam;
            _customRt = rt;
        }

        /// <summary>Removes the UI from the frames (as in the character scene).</summary>
        public void DetachUi()
        {
            _ui = null;
        }

        private void ReleaseCamera()
        {
            if (_uiCam != null) UnityEngine.Object.Destroy(_uiCam.gameObject);
            if (_uiRt != null) { _uiRt.Release(); UnityEngine.Object.Destroy(_uiRt); }
            _uiCam = null;
            _uiRt = null;
        }

        public void Dispose()
        {
            ReleaseCamera();
            if (_gate != null) UnityEngine.Object.Destroy(_gate.gameObject);
            if (_rgb != null) UnityEngine.Object.Destroy(_rgb);
            if (_outRt != null) { _outRt.Release(); UnityEngine.Object.Destroy(_outRt); }
            _rgb = null;
            _outRt = null;
        }

        /// <summary>
        /// Waits one game frame. The image is written in that frame's LateUpdate (latest execution order: camera, character and
        /// effects have settled); WaitForEndOfFrame is not used because it never fires in batch mode.
        /// </summary>
        public IEnumerator Frame()
        {
            EnsureGate();
            _gate.Pending = SimFrames++ % Every == 0;
            yield return null;
        }

        [DefaultExecutionOrder(32000)]
        private sealed class Gate : MonoBehaviour
        {
            public MarketingRecorder Owner;
            public bool Pending;
            private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
            private double _next;

            private void LateUpdate()
            {
                if (Pending)
                {
                    Pending = false;
                    Owner.Capture();
                }
                Owner.Track(Time.unscaledDeltaTime);
                Pace();
            }

            // UI springs advance with Time.unscaledDeltaTime (captureDeltaTime does not change it): if frames do not take a real
            // 1/60 s, UI motion looks faster or slower than the game. Every frame is padded to 1/60 s on a fixed schedule
            // (short overruns are made up in the following frames).
            private void Pace()
            {
                double now = _sw.Elapsed.TotalSeconds;
                if (_next <= 0.0) _next = now;
                _next += SimDt;
                if (now > _next + 0.05) _next = now;
                while (_sw.Elapsed.TotalSeconds < _next) { }
            }
        }

        private int _dtCount;
        private double _dtSum;
        private float _dtMax;

        private void Track(float unscaledDt)
        {
            if (++_dtCount <= 5) return;
            _dtSum += unscaledDt;
            if (unscaledDt > _dtMax) _dtMax = unscaledDt;
        }

        /// <summary>Real frame time summary (ms): does the UI run at game speed? An average of about 16.7 is expected.</summary>
        public string DtStats()
        {
            int n = Math.Max(1, _dtCount - 5);
            return "unscaledDeltaTime average " + (_dtSum / n * 1000.0).ToString("0.0") + " ms, max " + (_dtMax * 1000f).ToString("0.0") + " ms (" + n + " frames)";
        }

        // Destroyed on scene load; Frame checks it on every call.
        private Gate _gate;

        private void EnsureGate()
        {
            if (_gate != null) return;
            var go = new GameObject("MarketingRecorderGate");
            _gate = go.AddComponent<Gate>();
            _gate.Owner = this;
        }

        /// <summary>n game frames; perFrame (the bot step) runs before each one. Ends early if it returns false.</summary>
        public IEnumerator Run(int simFrames, Func<bool> perFrame = null)
        {
            for (int i = 0; i < simFrames; i++)
            {
                if (perFrame != null && !perFrame()) yield break;
                yield return Frame();
            }
        }

        /// <summary>Marks the current frame index with a name (moment of an event).</summary>
        public void Mark(string name)
        {
            Marks[name] = Math.Max(0, Captured - 1);
        }

        /// <summary>Stops the rolling window: later frames (and the N kept so far) are kept.</summary>
        public void Hold()
        {
            RollingKeep = 0;
        }

        public void Capture()
        {
            Camera cam = _pixel != null ? _pixel.TargetCamera : _customCam;
            RenderTexture world = _pixel != null ? _pixel.Texture : _customRt;
            if (cam == null || world == null) return;
            if (Captured < 3)
                Debug.Log("[MKT] " + Scenario + " frame " + Captured + ": deltaTime " + Time.deltaTime.ToString("0.0000") + " unscaledDeltaTime "
                          + Time.unscaledDeltaTime.ToString("0.0000"));
            EnsureOut();
            bool shifted = LensShiftY != 0f && _pixel != null;
            if (shifted)
            {
                cam.ResetProjectionMatrix();
                Matrix4x4 m = cam.projectionMatrix;
                m[1, 2] -= LensShiftY;
                cam.projectionMatrix = m;
            }
            cam.Render();
            if (shifted) cam.ResetProjectionMatrix();
            // Compose on the GPU: world RT (point filtered) to the output RT by an integer factor, UI camera drawn straight on top.
            Graphics.Blit(world, _outRt);
            if (_ui != null && _uiCam != null)
            {
                Canvas.ForceUpdateCanvases();
                _uiCam.targetTexture = _outRt;
                _uiCam.clearFlags = CameraClearFlags.Depth;
                _uiCam.Render();
            }
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _outRt;
            _rgb.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = prev;
            WritePpm(RawPath(Captured));
            Captured++;
            if (RollingKeep > 0)
                while (Captured - FirstKept > RollingKeep) { File.Delete(RawPath(FirstKept)); FirstKept++; }
        }

        private RenderTexture _outRt;
        private Texture2D _rgb;
        private byte[] _buf;

        private void EnsureOut()
        {
            if (_outRt != null) return;
            _outRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, useMipMap = false, antiAliasing = 1 };
            _outRt.Create();
            _rgb = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            string header = "P6" + (char)10 + Width + " " + Height + (char)10 + "255" + (char)10;
            _buf = new byte[header.Length + Width * Height * 3];
            for (int i = 0; i < header.Length; i++) _buf[i] = (byte)header[i];
        }

        // PPM (P6): uncompressed and fast to write (a frame must not take longer than 1/60 s); ffmpeg reads it directly.
        // Texture rows run bottom to top, PPM rows top to bottom.
        private void WritePpm(string path)
        {
            NativeArray<byte> raw = _rgb.GetRawTextureData<byte>();
            int headerLen = _buf.Length - Width * Height * 3;
            int stride = Width * 3;
            for (int y = 0; y < Height; y++)
                NativeArray<byte>.Copy(raw, y * stride, _buf, headerLen + (Height - 1 - y) * stride, stride);
            File.WriteAllBytes(path, _buf);
        }

        private string RawPath(int i)
        {
            return Path.Combine(RawDir, "r" + i.ToString("D5") + ".ppm");
        }

        /// <summary>
        /// Moves the raw frames in [from, to] to f00001.ppm... in OutDir (the range is clamped to what is still on disk), deletes
        /// the remaining raw frames and writes meta.txt (frame count, fps, poster = raw index posterIndex). Returns the final frame count.
        /// </summary>
        public int Finalize(int from, int to, int posterIndex, params string[] notes)
        {
            from = Math.Max(from, FirstKept);
            to = Math.Min(to, Captured - 1);
            if (to < from) throw new InvalidOperationException(Scenario + ": empty range " + from + ".." + to);
            DeleteFiles(OutDir, "f*.ppm");
            int n = 0;
            for (int i = from; i <= to; i++)
            {
                n++;
                File.Move(RawPath(i), Path.Combine(OutDir, "f" + n.ToString("D5") + ".ppm"));
            }
            DeleteFiles(RawDir, "*.ppm");
            Directory.Delete(RawDir);
            Debug.Log("[MKT] " + Scenario + " " + DtStats());
            int poster = Math.Min(Math.Max(posterIndex, from), to) - from + 1;
            var sb = new StringBuilder();
            sb.AppendLine("frames=" + n);
            sb.AppendLine("fps=30");
            sb.AppendLine("size=" + Width + "x" + Height);
            sb.AppendLine("ext=ppm");
            sb.AppendLine("poster=" + poster);
            foreach (KeyValuePair<string, int> m in Marks) sb.AppendLine("mark " + m.Key + "=" + (m.Value - from + 1));
            foreach (string note in Notes) sb.AppendLine("note " + note);
            foreach (string note in notes) sb.AppendLine("note " + note);
            File.WriteAllText(Path.Combine(OutDir, "meta.txt"), sb.ToString());
            return n;
        }
    }
}
