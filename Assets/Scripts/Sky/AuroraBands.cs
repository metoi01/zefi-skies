using Bendrunner.Theme;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Alacakaranlik aurorasi (dunya cesitliligi): ufukta 3 yatay duz renkli bant (BaseTone (CloudLight + IslandGrass karisimi)'nin
    /// %92 / %100 / %108 parlakligi: bantlar arasi %8 basamak, yukari dogru acilir). Uc bant TEK mesh'tir (tek draw
    /// call); her bant Segments+1 kose cifti olan bir seritir. Her bandin ust kenari kendi dalgasini tasir (kose basina
    /// bir SwayBody, x boyunca kayik fazlar: dalga yayla yurur gibi gorunur); alt kenar ayri bir dalgayla (x boyunca
    /// paylasilan SwayBody) kalinligi %+-30 oynatir, yani alt kenar da duz degil kavislidir. Hareket elle sinus degil,
    /// yay modelidir: His "feathery, calm" kutlesi (0,25), 0,15 Hz, zeta 0,45. Dalga genligi 4,5 m (300 m'de ~4 ic piksel),
    /// kalinlik 12 m (telefon dikey kadrajinda ekran yuksekliginin ~%3,5'i).
    /// ReducedMotion: bantlar duz durur (dalga yok). Kamera yerel uzayinda, kameraya bagli kok altinda (BiomeBackdrop).
    /// </summary>
    public sealed class AuroraBands : System.IDisposable
    {
        public const int BandCount = 3;
        public const int Segments = 24;

        /// <summary>Bant merkezlerinin ufuk ustu yuksekligi (derece), alttan uste.</summary>
        public static readonly float[] ElevationDegrees = { 12f, 15f, 18f };

        /// <summary>Bant kalinligi (m, 300 m'de): telefon dikey kadrajinda ~%3,5.</summary>
        public const float Thickness = 12f;

        /// <summary>Dalga genligi (m).</summary>
        public const float WaveMeters = 4.5f;

        /// <summary>Alt kenar dalgasinin kalinlik payi.</summary>
        public const float EdgeWave = 0.3f;

        /// <summary>Bant parlaklik carpanlari (alttan uste): %8 basamak.</summary>
        public static readonly float[] Brightness = { 0.92f, 1f, 1.08f };

        private const float Mass = 0.25f;
        private const float Hz = 0.15f;
        private const float Zeta = 0.45f;

        private readonly GameObject _go;   // yalniz kendi cizicisi varsa (bagimsiz kullanim); BiomeBackdrop birlesik mesh'e yazar
        private readonly Mesh _mesh;
        private readonly int[] _tris;
        private readonly Color32[] _cols;
        private readonly Vector3[] _verts;
        private readonly SwayBody[][] _sway = new SwayBody[BandCount][];
        private readonly SwayBody[] _edge = new SwayBody[Segments + 1];
        private bool _visible;

        /// <summary>Bant taban tonu: CloudLight ile IslandGrass'in yumusak karisimi (adacayi degil, soluk nane-lila).</summary>
        public static Color32 BaseTone(ThemeData t)
        {
            return Color32.Lerp(t.IslandGrass, t.CloudLight, 0.5f);
        }

        /// <summary>Cizicisiz geometri: BiomeBackdrop kose, renk ve ucgenleri kendi birlesik mesh'ine alir (tek draw call).</summary>
        public AuroraBands() : this(null) { }

        public AuroraBands(Transform parent)
        {
            ThemeData t = ThemeData.At(3);
            int per = (Segments + 1) * 2;
            int n = per * BandCount;
            _verts = new Vector3[n];
            var cols = new Color32[n];
            var tris = new int[Segments * 6 * BandCount];
            for (int k = 0; k < BandCount; k++)
            {
                _sway[k] = new SwayBody[Segments + 1];
                Color32 c = DecorFactory.Tone(BaseTone(t), Brightness[k]);
                for (int j = 0; j <= Segments; j++)
                {
                    SwayBody s = new SwayBody(Mass, Hz, Zeta, 1f);
                    s.Rest(j / (float)Segments * 0.8f + k * 0.17f);
                    _sway[k][j] = s;
                }
                for (int i = 0; i < per; i++) cols[k * per + i] = c;
                for (int j = 0; j < Segments; j++)
                {
                    int a = k * per + j * 2, b = a + 1, cc = a + 2, d = a + 3; // a,cc ust; b,d alt
                    int o = (k * Segments + j) * 6;
                    tris[o] = a; tris[o + 1] = cc; tris[o + 2] = b;
                    tris[o + 3] = cc; tris[o + 4] = d; tris[o + 5] = b;
                }
            }
            for (int j = 0; j <= Segments; j++)
            {
                SwayBody e = new SwayBody(Mass, Hz * 0.8f, Zeta, 1f);
                e.Rest(j / (float)Segments * 1.3f + 0.4f);
                _edge[j] = e;
            }

            _tris = tris;
            _cols = cols;
            if (parent == null) return;
            _mesh = new Mesh { name = "Aurora" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = cols;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 2000f));

            _go = new GameObject("Aurora");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _go.AddComponent<MeshRenderer>().sharedMaterial = DecorFactory.BackdropMaterial(DecorFactory.LayerAurora);
            _go.SetActive(false);
        }

        /// <summary>Gorunur bant sayisi (test/izleme): ya hepsi ya hic.</summary>
        public int VisibleBands { get { return _visible ? BandCount : 0; } }

        /// <summary>Geometri (cizicisiz kullanimda sahibi okur): kamera yerel kose konumlari, renkler, ucgenler.</summary>
        public Vector3[] Vertices { get { return _verts; } }
        public Color32[] Colors { get { return _cols; } }
        public int[] Triangles { get { return _tris; } }

        /// <summary>Cizim nesnesi (test/izleme).</summary>
        public GameObject Root { get { return _go; } }  // cizicisiz kullanimda null

        /// <summary>Bandin ust kenar sapmasi (m, test/izleme).</summary>
        public float WaveOffset(int band, int segment)
        {
            return _sway[band][segment].Normalized * WaveMeters;
        }

        /// <summary>Dalga hareket ediyor mu: en buyuk |sapma| (m).</summary>
        public float MaxWave()
        {
            float m = 0f;
            for (int k = 0; k < BandCount; k++)
                for (int j = 0; j <= Segments; j++)
                    m = Mathf.Max(m, Mathf.Abs(_sway[k][j].Value));
            return m * WaveMeters / _sway[0][0].Amplitude;
        }

        /// <summary>Alt kenar kalinlik dalgasinin en buyuk |sapmasi| (kalinlik kesri, test/izleme).</summary>
        public float MaxEdgeWave()
        {
            float m = 0f;
            for (int j = 0; j <= Segments; j++) m = Mathf.Max(m, Mathf.Abs(_edge[j].Normalized));
            return m * EdgeWave;
        }

        /// <summary>Bantlarin orta hat y'si (m, 300 m'de; test/izleme).</summary>
        public Vector3 VertexAt(int index) { return _verts[index]; }

        /// <summary>weight 0..1: biyom agirligi (gecis yayindan gelir). depth: kameradan uzaklik, halfWidth: o derinlikte yari genislik.</summary>
        public void Tick(float dt, bool reducedMotion, float weight, float depth, float halfWidth)
        {
            bool visible = weight > 0.01f;
            if (_visible != visible) { _visible = visible; if (_go != null) _go.SetActive(visible); }
            if (!visible) return;

            int per = (Segments + 1) * 2;
            float x0 = -halfWidth * 1.25f;
            float step = halfWidth * 2.5f / Segments;
            for (int j = 0; j <= Segments; j++) _edge[j].Step(dt, reducedMotion);
            for (int k = 0; k < BandCount; k++)
            {
                float yc = depth * Mathf.Tan(ElevationDegrees[k] * Mathf.Deg2Rad);
                float halfT = Thickness * 0.5f * weight;
                for (int j = 0; j <= Segments; j++)
                {
                    SwayBody s = _sway[k][j];
                    s.Step(dt, reducedMotion);
                    float wave = s.Normalized * WaveMeters * weight;
                    float x = x0 + j * step;
                    float bottom = halfT * (1f + _edge[j].Normalized * EdgeWave);
                    _verts[k * per + j * 2] = new Vector3(x, yc + wave + halfT, depth);
                    _verts[k * per + j * 2 + 1] = new Vector3(x, yc + wave - bottom, depth);
                }
            }
            if (_mesh != null) _mesh.SetVertices(_verts);
        }

        public void Dispose()
        {
            if (_go != null) SkyUtil.Kill(_go);
            if (_mesh != null) SkyUtil.Kill(_mesh);
        }
    }
}
