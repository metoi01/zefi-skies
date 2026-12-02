using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Gokkusagi kurdelesi (seviye &gt;= 2): Pufo'nun iki yanindan cikan iki kanat; geriye, disa ve yukari kivrilan
    /// yumusak S dalgali kurdeleler. Kamera Pufo'nun arkasinda ve yukarida oldugu icin yere yatik iz ekranda altta
    /// ince bir serit kaliyordu; yukselen kanatlar ekranda Pufo'nun iki yaninda okunur, onundeki yolu kapatmaz.
    ///
    /// Tek dinamik mesh, en cok TrailMaxQuads (60) quad (kanat x segment); diziler ve doku yapimda ayrilir, Tick'te
    /// yeni nesne/GC yok (TotalCreated sabit). Renkler 6 texel'lik nokta suzgecli dokudan: kurdele eninde piksel
    /// basamakli 6 pastel serit (kontursuz, isiksiz Sprites/Default; vertex alfasi kuyrukta solar). Renk akisi yok:
    /// fotosensitivite icin renkler sabittir, yalniz bicim dalgalanir.
    ///
    /// Hareket: omurga (Point) Pufo'ya bagli bastan kuyruga kademeli yaylardir: i. nokta basi frekansi bastan
    /// kuyruga TrailFreqHead -&gt; TrailFreqTail inen bir yayla izler (zeta 0,75), boylece serit degisiminde kuyruk
    /// gecikip kivrilir; egim duvari sapmayi sinirlar. S dalgasi sabit acisal hizli bir fazla ilerler (sure/ease yok).
    /// ReducedMotion: omurga duz ve gecikmesiz, dalga durur, kurdele kisa.
    /// Viewer verilirse hicbir kose kameranin yakin duzlemine TrailNearMargin'dan yakin gelmez (itilir).
    /// </summary>
    public sealed class RainbowTrail
    {
        /// <summary>Surecte olusturulan iz nesnesi (mesh+GameObject) sayisi: bu deger kosu boyunca sabit kalmali.</summary>
        public static int TotalCreated { get; private set; }

        private const int Segs = ComboTuning.TrailMaxSegments;
        private const int Points = Segs + 1;
        private const int Ribbons = ComboTuning.TrailRibbons;
        private const int VertsPerRibbon = Points * 2;
        private const int Verts = Ribbons * VertsPerRibbon;

        /// <summary>Kurdeleden kameraya yaklasik yon (kamera Pufo'nun ~5,4 m ustunde, ~8,6 m arkasinda).</summary>
        public static readonly Vector3 DefaultViewDir = new Vector3(0f, 0.53f, -0.85f).normalized;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Material _mat;
        private readonly Texture2D _tex, _texFever;
        private readonly MeshRenderer _renderer;
        private readonly Vector3[] _verts = new Vector3[Verts];
        private readonly Color32[] _cols = new Color32[Verts];
        private readonly Vector2[] _uvs = new Vector2[Verts];
        private readonly Vector3[] _pts = new Vector3[Points];
        private readonly Spring[] _x = new Spring[Points];
        private readonly Spring[] _y = new Spring[Points];
        private bool _live;
        private bool _feverTex;
        private float _phase;

        public RainbowTrail(Transform parent)
        {
            _go = new GameObject("ComboRainbowTrail", typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "ComboRainbowTrail" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.uv = _uvs;
            var tris = new int[Ribbons * Segs * 6];
            int t = 0;
            for (int r = 0; r < Ribbons; r++)
                for (int i = 0; i < Segs; i++)
                {
                    int v = r * VertsPerRibbon + i * 2;
                    tris[t++] = v; tris[t++] = v + 2; tris[t++] = v + 1;
                    tris[t++] = v + 2; tris[t++] = v + 3; tris[t++] = v + 1;
                }
            _mesh.triangles = tris;
            _go.GetComponent<MeshFilter>().sharedMesh = _mesh;

            _tex = BuildTexture(false);
            _texFever = BuildTexture(true);
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Unlit/Texture");
            _mat = new Material(s) { name = "ComboRainbowTrail", mainTexture = _tex };
            _renderer = _go.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = _mat;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _renderer.enabled = false;

            for (int i = 0; i < Points; i++)
            {
                // Kademeli gecikme: bas sert (TrailFreqHead), kuyruk yumusak (TrailFreqTail); kutle 1, zeta TrailZeta.
                float f = Mathf.Lerp(ComboTuning.TrailFreqHead, ComboTuning.TrailFreqTail, i / (float)Segs);
                float w = 2f * Mathf.PI * f;
                _x[i] = new Spring(1f, w * w, 2f * ComboTuning.TrailZeta * w);
                _y[i] = new Spring(1f, w * w, 2f * ComboTuning.TrailZeta * w);
            }
            TotalCreated++;
        }

        public GameObject GameObject => _go;
        public bool Visible => _renderer.enabled;
        /// <summary>Su an cizilen quad sayisi (&lt;= TrailMaxQuads).</summary>
        public int ActiveQuads { get; private set; }
        /// <summary>Kurdele basina segment sayisi (gorunurken TrailMaxSegments).</summary>
        public int SegmentCount { get; private set; }
        public float Length { get; private set; }
        /// <summary>Tek renk seridinin genisligi (m) = kurdele genisligi / 6.</summary>
        public float StripeWidth { get; private set; }
        public float RibbonWidth { get; private set; }
        public float Alpha { get; private set; }
        /// <summary>Kuyruk yukselmesi (m) ve dalga genligi (m).</summary>
        public float Rise { get; private set; }
        public float WaveAmp { get; private set; }
        /// <summary>Dalga fazi (rad).</summary>
        public float Phase => _phase;

        /// <summary>Verilirse kurdele bu kameranin yakin duzlemine TrailNearMargin'dan yakin gelmez; genislik yonu ona bakar.</summary>
        public Camera Viewer { get; set; }

        /// <summary>i. omurga noktasinin dunya konumu (0 = bas, Pufo'ya bagli). Kanatlar buna RestOffset ekler.</summary>
        public Vector3 Point(int i) { return _pts[i]; }

        /// <summary>Cizilen kose (dunya); i &lt; Ribbons x (TrailMaxSegments + 1) x 2.</summary>
        public Vector3 Vertex(int i) { return _verts[i]; }
        public int VertexCount => Verts;

        /// <summary>
        /// Kanadin dinlenme bicimi (omurgaya gore ofset, m). u 0..1 bastan kuyruga, side -1 sol / +1 sag.
        /// x: govde yanindan disa acilir (kok u); y: geri giderken yukselir (1-(1-u)^2) + kuyruga buyuyen S dalgasi;
        /// z: 0 (omurga zaten geride). Saf fonksiyon (EditMode testi).
        /// </summary>
        public static Vector3 RestOffset(float u, float side, float flare, float rise, float waveAmp, float phase)
        {
            u = Mathf.Clamp01(u);
            float x = side * (ComboTuning.TrailAttachX + flare * Mathf.Sqrt(u));
            float lift = 1f - (1f - u) * (1f - u);
            float y = ComboTuning.TrailAttachY + rise * lift
                      + waveAmp * u * Mathf.Sin(2f * Mathf.PI * ComboTuning.TrailWaves * u - phase);
            return new Vector3(x, y, 0f);
        }

        /// <summary>
        /// anchor: izin basi (Pufo tabani + yukseklik, biraz govde icinde). smoothLevel 0..5 (yumusak).
        /// </summary>
        public void Tick(Vector3 anchor, float smoothLevel, bool fever, float dt, bool reducedMotion)
        {
            float appear = Mathf.Clamp01(smoothLevel - (ComboTuning.TrailMinLevel - 1));
            float grow = Mathf.Clamp01((smoothLevel - ComboTuning.TrailMinLevel) / (ComboTuning.MaxLevel - ComboTuning.TrailMinLevel));

            float full = reducedMotion
                ? ComboTuning.TrailLengthReduced
                : Mathf.Lerp(ComboTuning.TrailLengthMin, ComboTuning.TrailLengthMax, grow);
            Length = full * appear;
            RibbonWidth = Mathf.Lerp(ComboTuning.TrailRibbonWidthMin, ComboTuning.TrailRibbonWidthMax, grow)
                          * (fever ? ComboTuning.TrailFeverWidth : 1f) * Mathf.Lerp(0.5f, 1f, appear);
            StripeWidth = RibbonWidth / ComboTuning.TrailStripes;
            Alpha = (fever ? ComboTuning.TrailAlphaFever : Mathf.Lerp(ComboTuning.TrailAlphaMin, ComboTuning.TrailAlphaMax, grow)) * appear;
            Rise = (reducedMotion ? ComboTuning.TrailRiseMin : Mathf.Lerp(ComboTuning.TrailRiseMin, ComboTuning.TrailRiseMax, grow)) * appear;
            WaveAmp = reducedMotion ? 0f : Mathf.Lerp(ComboTuning.TrailWaveAmpMin, ComboTuning.TrailWaveAmpMax, grow) * appear;

            if (Length < 0.02f)
            {
                Hide();
                return;
            }
            SegmentCount = Segs;
            if (!reducedMotion && dt > 0f)
            {
                _phase += ComboTuning.TrailWaveRate * dt;
                if (_phase > 2f * Mathf.PI) _phase -= 2f * Mathf.PI;
            }

            UpdateSpine(anchor, dt, reducedMotion);
            float flare = (reducedMotion ? ComboTuning.TrailFlareMin : Mathf.Lerp(ComboTuning.TrailFlareMin, ComboTuning.TrailFlareMax, grow)) * appear;
            Fill(fever, flare);
            if (!_renderer.enabled) _renderer.enabled = true;
        }

        private void UpdateSpine(Vector3 anchor, float dt, bool reducedMotion)
        {
            _x[0].Snap(anchor.x);
            _y[0].Snap(anchor.y);
            _pts[0] = anchor;
            float spacing = Length / Segs;
            for (int i = 1; i < Points; i++)
            {
                if (!_live || reducedMotion)
                {
                    // Ilk gorunus (ya da ReducedMotion): basin yerinde, gecikme yok.
                    _x[i].Snap(anchor.x);
                    _y[i].Snap(anchor.y);
                }
                else
                {
                    _x[i].Step(anchor.x, dt);
                    _y[i].Step(anchor.y, dt);
                    float reach = i * spacing * ComboTuning.TrailMaxSlope;
                    Wall(_x[i], anchor.x, reach);
                    Wall(_y[i], anchor.y, reach);
                }
                _pts[i] = new Vector3(_x[i].Value, _y[i].Value, anchor.z - i * spacing);
            }
            _live = true;
        }

        /// <summary>Duvar: nokta bastan en cok reach uzakta; asarsa duvarda durur.</summary>
        private static void Wall(Spring s, float head, float reach)
        {
            float d = s.Value - head;
            if (d > reach) s.Snap(head + reach);
            else if (d < -reach) s.Snap(head - reach);
        }

        private void Fill(bool fever, float flare)
        {
            if (fever != _feverTex)
            {
                _feverTex = fever;
                _mat.mainTexture = fever ? _texFever : _tex;
            }
            Camera cam = Viewer;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
            float minDepth = cam != null ? cam.nearClipPlane + ComboTuning.TrailNearMargin : 0f;

            Vector3 min = _pts[0], max = _pts[0];
            for (int r = 0; r < Ribbons; r++)
            {
                float side = Ribbons == 1 ? 0f : (r == 0 ? -1f : 1f);
                for (int i = 0; i < Points; i++)
                {
                    float u = i / (float)Segs;
                    Vector3 c = WingPoint(i, side, flare);
                    // Teget (komsu noktalardan) ve kameraya yon: genislik ekranda kurdeleye dik
                    Vector3 a = WingPoint(Mathf.Max(0, i - 1), side, flare);
                    Vector3 b = WingPoint(Mathf.Min(Segs, i + 1), side, flare);
                    Vector3 view = cam != null ? (camPos - c).normalized : DefaultViewDir;
                    Vector3 w = Vector3.Cross(b - a, view);
                    if (w.sqrMagnitude < 1e-8f) w = Vector3.right;
                    w.Normalize();
                    // Kirmizi (doku u = 0) ustte/dista
                    if (Vector3.Dot(w, new Vector3(side * 0.6f, 1f, 0f)) < 0f) w = -w;
                    float half = 0.5f * RibbonWidth * Mathf.Lerp(1f, ComboTuning.TrailTailWidth, u);
                    Vector3 p0 = c + w * half, p1 = c - w * half;
                    if (cam != null)
                    {
                        p0 = KeepOffNear(p0, camPos, camFwd, minDepth);
                        p1 = KeepOffNear(p1, camPos, camFwd, minDepth);
                    }
                    int v = r * VertsPerRibbon + i * 2;
                    _verts[v] = p0;
                    _verts[v + 1] = p1;
                    _uvs[v] = new Vector2(0.001f, u);
                    _uvs[v + 1] = new Vector2(0.999f, u);
                    byte al = (byte)Mathf.RoundToInt(Mathf.Clamp01(Alpha * (1f - ComboTuning.TrailTailFade * u * u)) * 255f);
                    var col = new Color32(255, 255, 255, al);
                    _cols[v] = col;
                    _cols[v + 1] = col;
                    min = Vector3.Min(min, Vector3.Min(p0, p1));
                    max = Vector3.Max(max, Vector3.Max(p0, p1));
                }
            }
            ActiveQuads = Ribbons * Segs;

            _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_cols);
            _mesh.SetUVs(0, _uvs);
            _mesh.bounds = new Bounds((min + max) * 0.5f, (max - min) + Vector3.one * 0.2f);
        }

        /// <summary>
        /// Kanat orta noktasi: omurga + dinlenme bicimi. Gecikme kanadi yalniz DISA itebilir: kanat merkezi Pufo'nun
        /// (bas) yanindan en az TrailAttachX + yarim genislik uzakta kalir, boylece serit degisiminde govdenin ustune binmez.
        /// </summary>
        private Vector3 WingPoint(int i, float side, float flare)
        {
            Vector3 p = _pts[i] + RestOffset(i / (float)Segs, side, flare, Rise, WaveAmp, _phase);
            if (side != 0f)
            {
                float minOut = ComboTuning.TrailAttachX + 0.5f * RibbonWidth;
                float dx = p.x - _pts[0].x;
                if (dx * side < minOut) p.x = _pts[0].x + side * minOut;
            }
            return p;
        }

        private static Vector3 KeepOffNear(Vector3 p, Vector3 camPos, Vector3 fwd, float minDepth)
        {
            float d = Vector3.Dot(p - camPos, fwd);
            return d < minDepth ? p + fwd * (minDepth - d) : p;
        }

        private static Texture2D BuildTexture(bool fever)
        {
            int n = ComboPalette.Count;
            var t = new Texture2D(n, 1, TextureFormat.RGBA32, false)
            {
                name = fever ? "ComboRainbowFever" : "ComboRainbow",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                Color32 c = ComboPalette.Colors[i];
                if (fever) c = Color32.Lerp(c, Palette.CoinLight, ComboTuning.TrailFeverLift);
                c.a = 255;
                px[i] = c;
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        public void Hide()
        {
            ActiveQuads = 0;
            SegmentCount = 0;
            _live = false;
            if (_renderer.enabled) _renderer.enabled = false;
        }

        public void Reset()
        {
            Length = 0f;
            Alpha = 0f;
            Hide();
        }

        public void Dispose()
        {
            Kill(_go);
            Kill(_mesh);
            Kill(_mat);
            Kill(_tex);
            Kill(_texFever);
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
