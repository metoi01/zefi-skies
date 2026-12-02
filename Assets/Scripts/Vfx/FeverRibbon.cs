using Bendrunner.Combo;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Fever gokkusagi koprusu: Pufo'nun ayaginin onunden geriye uzanan, yola yatik pastel gokkusagi seridi. 6 bant
    /// (Bands; mevcut paletten, dis bantlar her biyomun yol zemini ve serit cizgisine karsi Delta E >= 20), iki dis kenarda
    /// sabit genislikte (ContourWidth, ~1 ic piksel) koyu kontur (Ink, %50). Opak (Opacity), kenar okunur. Gap ustunde Pufo
    /// bunun ustunde kosar (fizik koprusu FeverBoost.BridgeGap'te; bu yalniz gorsel).
    ///
    /// Bicim: bas (ayagin Lead onu) tam genislik, ayakta %75, kuyruk ucunda %30 (sivri kuyruk). Kamera ayagin ~1,6 m
    /// gerisini ekranin alt kenarinda gosterdigi icin uzun kuyruk gorunmez; sivri kuyruk seridi ekranin alt koselerinden
    /// (duraklat dugmesi) uzak tutar. Seviye farki genislikte: L1 0,8 / L2 1,15 / L3 1,5 m (en genis yer).
    ///
    /// Hareket: genislik, uzunluk ve gorunurluk SoftSlowHeavy yaylari ("agir ama hafif"; f ~1,37 Hz, zeta ~0,87):
    /// Fever baslarken serit hicten acilir, bitince toplanir; seviye atlayinca yayla genisler. Elle sure/ease yok.
    /// Yanip sonme (bitis uyarisi) FeverBoost.Blink01'den gelir. Hareketi azalt: yaylar aninda hedefe (iz VAR).
    ///
    /// Tek dinamik mesh (Points x 4 kose: kontur | bantlar | kontur); diziler, doku ve malzeme yapimda ayrilir; Tick'te
    /// yeni nesne/GC yok. Yol gecmisi SampleStep metrede bir halka tampona yazilir (serit degisiminde serit kivrilir).
    /// </summary>
    public sealed class FeverRibbon
    {
        public const int Points = 18;
        public const float SampleStep = 0.25f;
        /// <summary>Seridin ayak onune tasan kismi (m): Pufo seridin ustunde okunur, Gap'te kopru ayak altinda.</summary>
        public const float Lead = 1.2f;
        /// <summary>Yoldan yukseklik (m): z-kavgasi olmasin.</summary>
        public const float Lift = 0.05f;
        /// <summary>Dis kontur genisligi (m): Pufo uzakliginda ~1 ic piksel.</summary>
        public const float ContourWidth = 0.05f;
        /// <summary>Serit govdesinin opakligi (kuyruk ucunda soner).</summary>
        public const float Opacity = 0.92f;

        /// <summary>Bantlar, kirmizidan mora (mevcut paletten). Dis bantlar yol renklerine karsi Delta E >= 20 (FeverRibbonColorTests).</summary>
        public static readonly Color32[] Bands =
        {
            Palette.PufoCheek,            // mercan (yanak tonu; eski ComboPalette.Red yolla karisiyordu)
            ComboPalette.Orange,
            ComboPalette.Yellow,
            ComboPalette.Green,
            ComboPalette.Blue,
            Palette.FromHex("#9C93D3")    // Alacakaranlik gok orta tonu (ThemeData); eski lila yolla karisiyordu
        };

        /// <summary>Kontur rengi: Ink, yari saydam (yolun ustunde koyu, yumusak cizgi).</summary>
        public static readonly Color32 Contour = new Color32(Palette.Ink.r, Palette.Ink.g, Palette.Ink.b, 128);

        /// <summary>Surecte olusturulan serit (mesh+GameObject) sayisi: kosu boyunca sabit kalmali.</summary>
        public static int TotalCreated { get; private set; }

        private const int Cols = 4;
        private const int Verts = Points * Cols;
        private const int History = 64;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Material _mat;
        private readonly Texture2D _tex;
        private readonly MeshRenderer _renderer;
        private readonly Vector3[] _verts = new Vector3[Verts];
        private readonly Color32[] _cols = new Color32[Verts];
        private readonly Vector2[] _uvs = new Vector2[Verts];
        private readonly Vector2[] _hist = new Vector2[History]; // (x, z), _hist[_head] en yeni
        private int _head;
        private int _count;
        private readonly Spring _blend = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _width = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _length = SpringPresets.Create(SpringPreset.SoftSlowHeavy);

        public FeverRibbon(Transform parent)
        {
            _go = new GameObject("FeverRibbon", typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "FeverRibbon" };
            _mesh.MarkDynamic();
            // Doku: [kontur, 6 bant, kontur] = 8 texel; kontur seritleri ilk/son texel'i, bant seridi ortadaki 6'yi orneklir.
            int texels = Bands.Length + 2;
            float[] u = { 0f, 1f / texels, 1f - 1f / texels, 1f };
            for (int i = 0; i < Points; i++)
            {
                float v = i / (float)(Points - 1);
                for (int c = 0; c < Cols; c++) _uvs[i * Cols + c] = new Vector2(u[c], v);
            }
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.uv = _uvs;
            var tris = new int[(Points - 1) * (Cols - 1) * 6];
            int t = 0;
            for (int i = 0; i < Points - 1; i++)
                for (int c = 0; c < Cols - 1; c++)
                {
                    int a = i * Cols + c, b = a + Cols;
                    tris[t++] = a; tris[t++] = b; tris[t++] = a + 1;
                    tris[t++] = b; tris[t++] = b + 1; tris[t++] = a + 1;
                }
            _mesh.triangles = tris;
            _go.GetComponent<MeshFilter>().sharedMesh = _mesh;

            _tex = new Texture2D(texels, 1, TextureFormat.RGBA32, false)
            {
                name = "FeverRibbon",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[texels];
            px[0] = Contour;
            px[texels - 1] = Contour;
            for (int i = 0; i < Bands.Length; i++)
            {
                Color32 c = Bands[i];
                c.a = 255;
                px[i + 1] = c;
            }
            _tex.SetPixels32(px);
            _tex.Apply(false, true);

            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Unlit/Texture");
            _mat = new Material(s) { name = "FeverRibbon", mainTexture = _tex };
            _renderer = _go.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = _mat;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _renderer.enabled = false;
            TotalCreated++;
        }

        public GameObject GameObject => _go;
        public bool Visible => _renderer.enabled;
        /// <summary>Anlik en genis yer (m), kuyruk uzunlugu (m) ve opaklik (0..1).</summary>
        public float Width { get; private set; }
        public float Length { get; private set; }
        public float Alpha { get; private set; }
        /// <summary>Cizilen kose (dunya), i &lt; VertexCount (satir basina 4: dis sol, ic sol, ic sag, dis sag).</summary>
        public Vector3 Vertex(int i) { return _verts[i]; }
        public int VertexCount => Verts;

        /// <summary>Seviyeye gore en genis yer (m): 0 / 0,8 / 1,15 / 1,5.</summary>
        public static float WidthFor(int level)
        {
            return level <= 0 ? 0f : (level == 1 ? 0.8f : (level == 2 ? 1.15f : 1.5f));
        }

        /// <summary>Ayak arkasindaki kuyruk uzunlugu (m): ekranin alt kenarina (~1,6 m) dek; seviyeyle hafif uzar.</summary>
        public static float LengthFor(int level)
        {
            return level <= 0 ? 0f : (level == 1 ? 1.6f : (level == 2 ? 1.8f : 2.0f));
        }

        /// <summary>Yoldaki konum s (0 = bas, Lead = ayak, Lead + uzunluk = kuyruk) icin genislik orani.</summary>
        public static float WidthProfile(float s, float length)
        {
            if (s <= Lead) return 1f - 0.25f * Mathf.Clamp01(s / Lead);
            return 0.75f - 0.45f * Mathf.Clamp01((s - Lead) / Mathf.Max(0.01f, length));
        }

        /// <summary>
        /// feet: Pufo ayak noktasi; groundY: yol yuksekligi (Gap ustunde de yol seviyesi); level 0..3;
        /// blink01: FeverBoost.Blink01 (1 = tam).
        /// </summary>
        public void Tick(Vector3 feet, float groundY, int level, float blink01, float dt, bool reducedMotion)
        {
            float on = level > 0 ? 1f : 0f;
            // Kapanirken genislik/uzunluk son seviyede kalir (serit toplanirken soner); acilista hicten buyur.
            float wT = level > 0 ? WidthFor(level) : _width.Value;
            float lT = level > 0 ? LengthFor(level) : _length.Value;
            if (reducedMotion)
            {
                _blend.Snap(on);
                _width.Snap(wT);
                _length.Snap(lT);
            }
            else
            {
                _blend.Step(on, dt);
                _width.Step(wT, dt);
                _length.Step(lT, dt);
            }
            Alpha = Mathf.Clamp01(_blend.Value) * Mathf.Clamp01(blink01);
            Width = Mathf.Max(0f, _width.Value);
            Length = Mathf.Clamp(_length.Value, 0f, (History - 2) * SampleStep);

            if (Alpha < 0.01f && level == 0)
            {
                Hide();
                return;
            }

            Sample(feet);
            Build(feet, groundY);
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.RecalculateBounds();
            _renderer.enabled = true;
        }

        private void Sample(Vector3 feet)
        {
            var p = new Vector2(feet.x, feet.z);
            if (_count > 0 && feet.z < _hist[_head].y - 1f) _count = 0; // yeniden baslama: geri sicrama
            if (_count == 0 || p.y - _hist[_head].y >= SampleStep)
            {
                _head = (_head + 1) % History;
                _hist[_head] = p;
                if (_count < History) _count++;
            }
        }

        // Yol: bas (ayak + Lead) -> ayak -> gecmis (yeniden eskiye); Points nokta esit yay uzunluguyla orneklenir.
        private void Build(Vector3 feet, float groundY)
        {
            float y = groundY + Lift;
            float total = Length + Lead;
            var a = new Vector2(feet.x, feet.z + Lead);
            var b = new Vector2(feet.x, feet.z);
            int k = 0;              // tuketilen gecmis noktasi
            float segStart = 0f;    // a'nin yol uzerindeki konumu
            float segLen = Lead;
            for (int i = 0; i < Points; i++)
            {
                float u = i / (float)(Points - 1);
                float d = u * total;
                while (d > segStart + segLen && k < _count)
                {
                    segStart += segLen;
                    a = b;
                    b = _hist[(_head - k + History) % History];
                    if (b.y > a.y) b.y = a.y; // ayak gecmisin en yenisinden onde olabilir
                    k++;
                    segLen = Vector2.Distance(a, b);
                }
                float f = segLen > 1e-4f ? Mathf.Clamp01((d - segStart) / segLen) : 1f;
                Vector2 c = Vector2.Lerp(a, b, f);
                float half = 0.5f * Width * WidthProfile(d, Length);
                float inner = Mathf.Max(0f, half - ContourWidth);
                int r = i * Cols;
                _verts[r] = new Vector3(c.x - half, y, c.y);
                _verts[r + 1] = new Vector3(c.x - inner, y, c.y);
                _verts[r + 2] = new Vector3(c.x + inner, y, c.y);
                _verts[r + 3] = new Vector3(c.x + half, y, c.y);
                // bas kenari kisa acilir (ilk %8), govde opak, kuyrugun son %30'u soner
                float fade = Mathf.Clamp01(u / 0.08f) * Mathf.Clamp01((1f - u) / 0.3f);
                byte al = (byte)(255f * Opacity * Alpha * fade);
                var col = new Color32(255, 255, 255, al);
                for (int cc = 0; cc < Cols; cc++) _cols[r + cc] = col;
            }
        }

        public void Hide()
        {
            _renderer.enabled = false;
            _count = 0;
        }

        public void Reset()
        {
            _blend.Snap(0f);
            _width.Snap(0f);
            _length.Snap(0f);
            Alpha = 0f;
            Width = 0f;
            Length = 0f;
            Hide();
        }

        public void Dispose()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (_mat != null) Object.Destroy(_mat);
            if (_tex != null) Object.Destroy(_tex);
        }
    }
}
