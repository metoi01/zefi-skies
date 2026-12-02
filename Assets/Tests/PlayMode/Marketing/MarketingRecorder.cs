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
    /// README medyasi icin kare kaydedici (docs/media; uretim araci, oyun kodu degil). Oyunun dusuk cozunurluklu
    /// RenderTexture'i (PixelRenderer) tamsayi katiyla en-yakin-komsu buyutulur (540x960 = 180x320 x 3: piksel stili korunur),
    /// arayuz ayri kamerayla ustune biner (ChaserCaptureTests ile ayni yontem). Oyun 1/60 sn adimlarla (Time.captureDeltaTime)
    /// ilerler; her ikinci kare PNG olur: 30 fps, gercek hiz. Kareler MEDIA_FRAMES ((varsayilan <proje>/Logs/media-frames))
    /// altinda &lt;senaryo&gt;/raw/r%05d.png; Finalize secilen aralagi &lt;senaryo&gt;/f%05d.png yapar (repoya girmez).
    /// Ses yok: AudioListener.volume = 0.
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

        /// <summary>Her kac oyun karesinde bir PNG (2: 60 -&gt; 30 fps).</summary>
        public int Every = 2;

        /// <summary>Yazilan PNG sayisi (sonraki kare indeksi).</summary>
        public int Captured { get; private set; }

        /// <summary>Oyun karesi sayaci (Frame cagrilari).</summary>
        public int SimFrames { get; private set; }

        /// <summary>Kayan pencere: &gt; 0 iken son N PNG tutulur, eskileri silinir (tetik bekleyen senaryolar). Hold() kapatir.</summary>
        public int RollingKeep;

        /// <summary>Hala diskte duran ilk kare indeksi.</summary>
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

        /// <summary>Piksel boru hattini ve (varsa) arayuzu kayda hazirlar. Sahne degisince yeniden cagrilir.</summary>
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

        /// <summary>Piksel boru hattisiz kaynak (karakter studyosu): kamera dusuk cozunurluklu RT'ye cizer, arayuz yok.</summary>
        public void AttachCamera(Camera cam, RenderTexture rt)
        {
            ReleaseCamera();
            _pixel = null;
            _ui = null;
            _customCam = cam;
            _customRt = rt;
        }

        /// <summary>Arayuzu karelerden cikarir (karakter sahnesi gibi).</summary>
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
        /// Bir oyun karesi bekler. PNG, o karenin LateUpdate'inde (en gec calisma sirasi: kamera, Pufo, efektler oturmus) yazilir;
        /// WaitForEndOfFrame batchmode'da hic donmedigi icin kullanilmaz.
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

            // Arayuz yaylari Time.unscaledDeltaTime ile ilerler (captureDeltaTime onu degistirmez): kareler gercek 1/60 sn'de
            // akmazsa arayuz hareketi oyundan hizli ya da yavas gorunur. Her kare 1/60 sn'ye tamamlanir (sabit takvim, kisa
            // asimlar sonraki karede kapanir).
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

        /// <summary>Gercek zaman kare suresi ozeti (ms): arayuz hizi oyunla ayni mi? Ortalama ~16,7 beklenir.</summary>
        public string DtStats()
        {
            int n = Math.Max(1, _dtCount - 5);
            return "unscaledDeltaTime ortalama " + (_dtSum / n * 1000.0).ToString("0.0") + " ms, en buyuk " + (_dtMax * 1000f).ToString("0.0") + " ms (" + n + " kare)";
        }

        // Scene yuklenince yok olur; Frame her cagrida kontrol eder.
        private Gate _gate;

        private void EnsureGate()
        {
            if (_gate != null) return;
            var go = new GameObject("MarketingRecorderGate");
            _gate = go.AddComponent<Gate>();
            _gate.Owner = this;
        }

        /// <summary>n oyun karesi; her birinden once perFrame (bot adimi). false donerse erken biter.</summary>
        public IEnumerator Run(int simFrames, Func<bool> perFrame = null)
        {
            for (int i = 0; i < simFrames; i++)
            {
                if (perFrame != null && !perFrame()) yield break;
                yield return Frame();
            }
        }

        /// <summary>Su anki PNG indeksini adla isaretler (olay ani).</summary>
        public void Mark(string name)
        {
            Marks[name] = Math.Max(0, Captured - 1);
        }

        /// <summary>Kayan pencereyi durdurur: bundan sonraki kareler (ve ilk kalan N) saklanir.</summary>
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
                Debug.Log("[MKT] " + Scenario + " kare " + Captured + ": deltaTime " + Time.deltaTime.ToString("0.0000") + " unscaledDeltaTime "
                          + Time.unscaledDeltaTime.ToString("0.0000"));
            EnsureOut();
            cam.Render();
            // GPU'da birlestirme: dunya RT'si (Point) tamsayi katiyla cikis RT'sine, arayuz kamerasi dogrudan onun uzerine.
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

        // PPM (P6): sikistirmasiz, hizli yazilir (kare suresi 1/60 sn'i asmasin); ffmpeg dogrudan okur. Doku satirlari alttan ustedir, PPM ustten.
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
        /// [from, to] aralikli ham kareleri f00001.png... olarak OutDir'e tasir (aralik diskte kalanlara kisilir), kalan ham
        /// kareleri siler, meta.txt yazar (kare sayisi, fps, poster = posterIndex ham indeksi). Donus: son kare sayisi.
        /// </summary>
        public int Finalize(int from, int to, int posterIndex, params string[] notes)
        {
            from = Math.Max(from, FirstKept);
            to = Math.Min(to, Captured - 1);
            if (to < from) throw new InvalidOperationException(Scenario + ": bos aralik " + from + ".." + to);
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
