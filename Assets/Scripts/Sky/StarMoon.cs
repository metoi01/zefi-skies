using Bendrunner.Theme;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Gece gokyuzu (dunya cesitliligi): yildizlar (en cok 40 nokta quad, 1-2 ic piksel) ve hilal ay (iki diskin
    /// farki). Renkler ThemeData.At(4). Duz renkli, hareketsiz (yildizlar yanip sonmez: fotosensitivite). Yildizlar ve ay
    /// TEK mesh'te (tek draw call; ucgen sirasi: once yildizlar, ay ustte); kose renkli, kameraya bagli kok altinda
    /// (BiomeBackdrop), bulutlarin ARKASINDA cizilir (bulut tonlari koyu: yildiz bulut ustune binmemeli).
    /// Yildiz konumlari yalniz gorus genisligi/derinligi degisince yeniden dizilir; ay agirlikla buyur.
    /// </summary>
    public sealed class StarMoon : System.IDisposable
    {
        public const int MaxStars = 40;

        /// <summary>Yildiz boyu (m, 300 m'de 1 ic piksel ~1,08 m): 1 px ve 2 px.</summary>
        public const float SmallStar = 1.1f;
        public const float BigStar = 2.2f;

        /// <summary>Gokte yildiz bandi (ufuk ustu derece).</summary>
        public const float StarElevationMin = 6f;
        public const float StarElevationMax = 24f;

        public const float MoonRadius = 12f;
        public const float MoonElevation = 17f;
        public const float MoonSide = -0.4f; // yari genislik kesri

        private const int CrescentSegments = 14;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Vector3[] _verts;
        private readonly Vector3[] _moonSrc;
        private readonly float[] _u = new float[MaxStars];
        private readonly float[] _elev = new float[MaxStars];
        private readonly float[] _size = new float[MaxStars];
        private float _lastHalfWidth = -1f;
        private float _lastDepth = -1f;
        private float _lastMoonWeight = -1f;
        private bool _visible;

        public StarMoon(Transform parent, int seed = 4242)
        {
            ThemeData t = ThemeData.At(4);
            var rng = new SkyRng(seed);
            for (int i = 0; i < MaxStars; i++)
            {
                _u[i] = rng.Range(-1.1f, 1.1f);
                _elev[i] = rng.Range(StarElevationMin, StarElevationMax);
                _size[i] = rng.Next01() < 0.35f ? BigStar : SmallStar;
            }

            int moonVerts = (CrescentSegments + 1) * 2;
            _verts = new Vector3[MaxStars * 4 + moonVerts];
            _moonSrc = CrescentVertices();
            var cols = new Color32[_verts.Length];
            var tris = new int[MaxStars * 6 + CrescentSegments * 6];
            for (int i = 0; i < MaxStars; i++)
            {
                Color32 c = rng.Next01() < 0.7f ? t.RoadCream : t.CloudLight;
                for (int k = 0; k < 4; k++) cols[i * 4 + k] = c;
                int a = i * 4;
                tris[i * 6] = a; tris[i * 6 + 1] = a + 1; tris[i * 6 + 2] = a + 2;
                tris[i * 6 + 3] = a; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
            }
            int mb = MaxStars * 4;
            for (int i = 0; i < moonVerts; i++) cols[mb + i] = t.RoadCream;
            int to = MaxStars * 6;
            for (int k = 0; k < CrescentSegments; k++)
            {
                int a = mb + k * 2, b = a + 1, c = a + 2, e = a + 3;
                int o = to + k * 6;
                tris[o] = a; tris[o + 1] = c; tris[o + 2] = b;
                tris[o + 3] = c; tris[o + 4] = e; tris[o + 5] = b;
            }

            _mesh = new Mesh { name = "StarsMoon" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = cols;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 2000f));

            _go = new GameObject("StarsMoon");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _go.AddComponent<MeshRenderer>().sharedMaterial = DecorFactory.BackdropMaterial(DecorFactory.LayerStars);
            _go.SetActive(false);
        }

        public bool StarsVisible { get { return _visible; } }

        public bool MoonVisible { get { return _visible; } }

        public int StarCount { get { return MaxStars; } }

        /// <summary>Yildiz + ay tek cizim nesnesi (test/izleme).</summary>
        public GameObject Root { get { return _go; } }

        public Mesh Mesh { get { return _mesh; } }

        /// <summary>Ay'in kose konumlari (kamera yerel, test/izleme).</summary>
        public Vector3 MoonVertex(int i) { return _verts[MaxStars * 4 + i]; }

        public int MoonVertexCount { get { return (CrescentSegments + 1) * 2; } }

        /// <summary>weight 0..1 (gecis yayindan). Yildizlar agirlik > 0 iken tam gorunur; ay agirlikla buyur.</summary>
        public void Tick(float weight, float depth, float halfWidth)
        {
            bool visible = weight > 0.01f;
            if (_visible != visible) { _visible = visible; _go.SetActive(visible); }
            if (!visible) return;

            bool dirty = false;
            if (!Mathf.Approximately(halfWidth, _lastHalfWidth) || !Mathf.Approximately(depth, _lastDepth))
            {
                _lastHalfWidth = halfWidth;
                _lastDepth = depth;
                _lastMoonWeight = -1f;
                for (int i = 0; i < MaxStars; i++)
                {
                    float x = _u[i] * halfWidth;
                    float y = depth * Mathf.Tan(_elev[i] * Mathf.Deg2Rad);
                    float h = _size[i] * 0.5f;
                    _verts[i * 4] = new Vector3(x - h, y - h, depth);
                    _verts[i * 4 + 1] = new Vector3(x + h, y - h, depth);
                    _verts[i * 4 + 2] = new Vector3(x + h, y + h, depth);
                    _verts[i * 4 + 3] = new Vector3(x - h, y + h, depth);
                }
                dirty = true;
            }
            if (!Mathf.Approximately(weight, _lastMoonWeight))
            {
                _lastMoonWeight = weight;
                Vector3 center = new Vector3(MoonSide * halfWidth, depth * Mathf.Tan(MoonElevation * Mathf.Deg2Rad), depth);
                float r = MoonRadius * weight;
                int mb = MaxStars * 4;
                for (int i = 0; i < _moonSrc.Length; i++)
                    _verts[mb + i] = center + new Vector3(_moonSrc[i].x * r, _moonSrc[i].y * r, 0f);
                dirty = true;
            }
            if (dirty) _mesh.SetVertices(_verts);
        }

        public void Dispose()
        {
            if (_go != null) SkyUtil.Kill(_go);
            SkyUtil.Kill(_mesh);
        }

        // Hilal kose konumlari (birim): dis disk (yaricap 1, merkez 0) eksi ic disk (yaricap 0,82, merkez +0,42).
        private static Vector3[] CrescentVertices()
        {
            const float R = 1f, r = 0.82f, d = 0.42f;
            float xi = (d * d + R * R - r * r) / (2f * d);
            float yi = Mathf.Sqrt(Mathf.Max(0f, R * R - xi * xi));
            float alpha = Mathf.Atan2(yi, xi);
            float psi = Mathf.Atan2(yi, xi - d);
            var verts = new Vector3[(CrescentSegments + 1) * 2];
            for (int k = 0; k <= CrescentSegments; k++)
            {
                float f = k / (float)CrescentSegments;
                float th = alpha + (2f * Mathf.PI - 2f * alpha) * f;
                float ps = psi + (2f * Mathf.PI - 2f * psi) * f;
                verts[k * 2] = new Vector3(R * Mathf.Cos(th), R * Mathf.Sin(th), 0f);
                verts[k * 2 + 1] = new Vector3(d + r * Mathf.Cos(ps), r * Mathf.Sin(ps), 0f);
            }
            return verts;
        }

        /// <summary>Hilal mesh'i (birim olcek, test icin): iki diskin farki; XY duzleminde.</summary>
        public static Mesh BuildCrescent(Color32 color)
        {
            Vector3[] verts = CrescentVertices();
            var cols = new Color32[verts.Length];
            for (int i = 0; i < cols.Length; i++) cols[i] = color;
            var tris = new int[CrescentSegments * 6];
            for (int k = 0; k < CrescentSegments; k++)
            {
                int a = k * 2, b = a + 1, c = a + 2, e = a + 3;
                int o = k * 6;
                tris[o] = a; tris[o + 1] = c; tris[o + 2] = b;
                tris[o + 3] = c; tris[o + 4] = e; tris[o + 5] = b;
            }
            var mesh = new Mesh { name = "Crescent" };
            mesh.vertices = verts;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(2.2f, 2.2f, 0.1f));
            return mesh;
        }
    }
}
