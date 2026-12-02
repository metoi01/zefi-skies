using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Gokyuzu arka plani: kameraya gore yerlesen dev bir quad; uzerinde SkyBands'tan uretilen 4xN, point filtreli,
    /// bantli ve dither'li doku. Kamera hareket etse de quad ekranda yerinde kalir.
    /// Fever01'e gore FeverSkyTop / FeverHorizon'a kayar: karisim SoftSlowHeavy yayiyla surulur (zamanlayici yok).
    /// ReducedMotion: Fever tonu tek adimda degisir.
    /// </summary>
    public sealed class SkyController : MonoBehaviour
    {
        /// <summary>Sahneyi cizen kamera. Bos ise Camera.main.</summary>
        public Camera Viewer;

        /// <summary>Ufuk cizgisinin ekran yuksekligi (alttan, 0..1). Referansta ~0,6.</summary>
        [Range(0.2f, 0.9f)] public float HorizonHeight01 = 0.6f;

        /// <summary>true ise Update kendi Tick'ini cagirir (testler false yapip Tick'i kendisi surer).</summary>
        public bool AutoTick = true;

        /// <summary>Hedef Fever karisimi (0..1); gercek karisim yayla gider.</summary>
        public float Fever01 { get; set; }

        public bool ReducedMotion { get; set; }

        /// <summary>Yayla giden anlik karisim (0..1).</summary>
        public float FeverBlend => Mathf.Clamp01(_fever.Value);

        /// <summary>Ic cozunurluk (piksel). Doku yuksekligi = y; Bayer 4 genis ve yatayda tekrar eder.</summary>
        public Vector2Int InternalResolution
        {
            get => _res;
            set
            {
                Vector2Int v = new Vector2Int(Mathf.Max(4, value.x), Mathf.Max(8, value.y));
                if (v == _res) return;
                _res = v;
                _dirty = true;
            }
        }

        /// <summary>Su an dokuya yazili ust bant rengi (test icin).</summary>
        public Color32 TopBandColor => SkyBands.BandColor(0, _appliedStep / (float)SkyUtil.FeverSteps, Combo(_top), Combo(_mid), Combo(_hor));

        /// <summary>Tema katmaninin gok ust rengi (Fever'siz).</summary>
        public Color32 ThemeTop => _top;

        /// <summary>Doku kac kez yeniden boyandi (test/izleme: tema ve Fever basamaklari sinirli olmali).</summary>
        public int RebuildCount { get; private set; }

        /// <summary>
        /// Tema katmani (ThemeDirector): gok ust/orta/ufuk. Fever bunun UZERINE karisir. Renk degismediyse
        /// hicbir sey yapmaz; degistiyse doku bir sonraki Tick'te bir kez yeniden boyanir.
        /// </summary>
        public void SetThemeColors(Color32 top, Color32 mid, Color32 horizon)
        {
            if (Same(top, _top) && Same(mid, _mid) && Same(horizon, _hor)) return;
            _top = top; _mid = mid; _hor = horizon;
            _dirty = true;
        }

        private static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

        /// <summary>
        /// Kombo tonu katmani (Combo.ComboTint): tema renkleri tint'e amount01 kadar karisir, Fever bunun da UZERINE.
        /// Cagiran basamaklanmis deger verir; degismediyse hicbir sey yapmaz, degistiyse doku bir kez boyanir.
        /// </summary>
        public void SetComboTint(Color32 tint, float amount01)
        {
            float a = Mathf.Clamp01(amount01);
            if (a <= 0f && _comboAmount <= 0f) return;
            if (Mathf.Approximately(a, _comboAmount) && Same(tint, _comboTint)) return;
            _comboTint = tint; _comboAmount = a;
            _dirty = true;
        }

        /// <summary>Uygulanan kombo tonu miktari (0..1).</summary>
        public float ComboAmount => _comboAmount;

        private Color32 Combo(Color32 c) { return _comboAmount > 0f ? Color32.Lerp(c, _comboTint, _comboAmount) : c; }

        public Texture2D SkyTexture => _tex;

        private Vector2Int _res = new Vector2Int(180, 320);
        private Color32 _top = Palette.SkyTop;
        private Color32 _mid = Palette.SkyMid;
        private Color32 _hor = Palette.Horizon;
        private Color32 _comboTint;
        private float _comboAmount;
        private readonly Spring _fever = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private Texture2D _tex;
        private Material _mat;
        private Mesh _mesh;
        private Transform _quad;
        private Color32[] _buf;
        private int _appliedStep = -1;
        private int _builtHeight = -1;
        private bool _dirty = true;
        private bool _built;

        private void Awake() { Build(); }

        private void Update()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        private void OnDestroy() { Release(); }

        /// <summary>Kaynaklari olusturur (Awake otomatik cagirir; edit modunda elle).</summary>
        public void Build()
        {
            if (_built) return;
            Shader sh = SkyUtil.FindSpriteShader();
            if (sh == null)
            {
                Debug.LogError("SkyController: Sprites/Default bulunamadi.");
                enabled = false;
                return;
            }

            _mat = new Material(sh) { name = "SkyBands", hideFlags = HideFlags.HideAndDontSave };
            _mat.renderQueue = 1000; // Background: en arkada
            _mesh = SkyUtil.CreateQuad("SkyQuad");

            var go = new GameObject("SkyQuad") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            SkyUtil.ConfigureRenderer(mr);
            _quad = go.transform;
            _built = true;
        }

        /// <summary>Kaynaklari serbest birakir (OnDestroy cagirir; edit modunda elle).</summary>
        public void Release()
        {
            if (!_built) return;
            _built = false;
            if (_quad != null) SkyUtil.Kill(_quad.gameObject);
            SkyUtil.Kill(_mat);
            SkyUtil.Kill(_mesh);
            SkyUtil.Kill(_tex);
            _quad = null; _mat = null; _mesh = null; _tex = null;
            _appliedStep = -1;
            _builtHeight = -1;
            _dirty = true;
        }

        /// <summary>dt kadar ilerletir: yay, doku, quad yerlesimi.</summary>
        public void Tick(float dt)
        {
            Build();
            if (!_built) return;

            float target = Mathf.Clamp01(Fever01);
            if (ReducedMotion) _fever.Snap(target);
            else _fever.Step(target, dt);

            int step = SkyUtil.FeverStep(FeverBlend);
            if (_dirty || step != _appliedStep) RebuildTexture(step);

            Place();
        }

        private void RebuildTexture(int step)
        {
            if (_tex == null || _builtHeight != _res.y)
            {
                SkyUtil.Kill(_tex);
                _tex = new Texture2D(SkyBands.TextureWidth, _res.y, TextureFormat.RGBA32, false)
                {
                    name = "SkyBandsTex",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Repeat,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _builtHeight = _res.y;
                _mat.mainTexture = _tex;
            }

            float blend = step / (float)SkyUtil.FeverSteps;
            _buf = SkyBands.Build(_res.y, HorizonHeight01, blend, Combo(_top), Combo(_mid), Combo(_hor), _buf);
            RebuildCount++;
            _tex.SetPixels32(_buf);
            _tex.Apply(false, false);

            // Bayer 4 genis: yatayda ic cozunurluk/4 kez tekrar, boylece desen ic piksele oturur.
            float u = _res.x / (float)SkyBands.TextureWidth;
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(u, 0f), new Vector2(0f, 1f), new Vector2(u, 1f) };

            _appliedStep = step;
            _dirty = false;

            Camera cam = ResolveViewer();
            if (cam != null) cam.backgroundColor = SkyBands.BandColor(0, blend, Combo(_top), Combo(_mid), Combo(_hor));
        }

        private Camera ResolveViewer()
        {
            return Viewer != null ? Viewer : Camera.main;
        }

        private void Place()
        {
            Camera cam = ResolveViewer();
            if (cam == null || _quad == null) return;

            float d = cam.farClipPlane * 0.9f;
            Transform ct = cam.transform;
            _quad.position = ct.position + ct.forward * d;
            _quad.rotation = ct.rotation;
            float h = cam.orthographic
                ? cam.orthographicSize * 2f
                : 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float w = h * cam.aspect;
            _quad.localScale = new Vector3(w * 1.02f, h * 1.02f, 1f);
        }
    }
}
