using System.Collections.Generic;
using Bendrunner.Core.Motion;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Pamuk-seker bulut alani (sanat yonu 5.1): en cok 22 billboard quad (uzak 4, orta 6, yakin 12),
    /// tek atlas, tek malzeme, havuzdan yeniden kullanim. Konumlar <see cref="Follow"/> cevresinde, yolculuk
    /// yonu +Z kabul edilir (derinlik = ileri, x = yana, y = yukari).
    ///
    /// Hareket fizik modelinden cikar: yakin bulutlarin uzamasi AirySoft, Fever tonu SoftSlowHeavy,
    /// coin dürtüsü (Puff) AiryLoose yayiyla; elle sure/ease/zamanlayici yok. Her yay yarida tutulabilir
    /// (hedef degisince mevcut konum ve hizdan devam eder).
    ///
    /// Yerlesim (bulut ic ice gecme duzeltmesi): durum ve kurallar saf <see cref="CloudSim"/>'de (derinlik bantlari,
    /// katman ici ekran ayrimi, ada/dekor/yol koridoru dislama kutulari); bu sinif yalniz gorunumu (quad, atlas) surer.
    ///
    /// CurveFollow: yakin katmanin _CurveStrength ile egrilmesi SIMDILIK YAPILMADI; bulutlar egilmez.
    /// Yakin katman yolla ayni CurvedCode egrilmesine baglanabilir (orta katman yarim guc).
    /// </summary>
    public sealed class CloudField : MonoBehaviour
    {
        public const int FarCount = CloudSim.FarCount;
        public const int MidCount = CloudSim.MidCount;
        public const int NearCount = CloudSim.NearCount;
        public const int MaxClouds = FarCount + MidCount + NearCount;

        public const int LayerFar = 0;
        public const int LayerMid = 1;
        public const int LayerNear = 2;

        /// <summary>Katman paralaks carpanlari: oyun hizinin kesri olarak bulut ilerlemesi.</summary>
        public static readonly float[] Parallax = CloudSim.Parallax;

        /// <summary>uzama = StretchPerSpeedRatio x hiz orani (sanat yonu 5.1).</summary>
        public const float StretchPerSpeedRatio = 0.4f;

        /// <summary>Puff'in orta katman ilk hiz dürtüsü (olcek kesri/sn): tepe ~%8 kabarma, AiryLoose ile birkac kez soner.</summary>
        public const float PuffImpulse = 1.6f;

        /// <summary>Katman sekil havuzlari: uzak = sis sekilleri (yalniz taban+orta ton), orta = tam tonlu kumeler.</summary>
        public static readonly int[] FarPool = { 3, 4, 7 };
        public static readonly int[] MidPool = { 0, 1, 2, 5, 6 };
        public static readonly int[] NearPool = { 0, 1, 3, 4, 7 };

        /// <summary>Yolculugun izlendigi nesne (kamera ya da oyuncu). Konumlar bunun cevresinde.</summary>
        public Transform Follow;

        /// <summary>Billboard icin kamera. Bos ise Follow'daki Camera, o da yoksa Camera.main.</summary>
        public Camera Viewer;

        /// <summary>Ada akisi (dislama kutulari). Bos ise sahnede ilk WorldStreamer aranir (Menu'de yok: dislama yok).</summary>
        public WorldStreamer World;

        /// <summary>Dekor halkasi (dislama kutulari). Bos ise sahnede ilk BiomeScene aranir.</summary>
        public BiomeScene Biome;

        /// <summary>Bu hizda (m/sn) hiz orani 1 olur.</summary>
        public float MaxSpeed = 30f;

        public int Seed = 20261129;

        /// <summary>true ise Update kendi Tick'ini cagirir (testler false yapip Tick'i kendisi surer).</summary>
        public bool AutoTick = true;

        /// <summary>Oyun hizi (m/sn), disaridan verilir.</summary>
        public float Speed { get; set; }

        /// <summary>Hedef Fever karisimi (0..1).</summary>
        public float Fever01 { get; set; }

        /// <summary>Sürüklenme, nefes ve uzama durur; Fever tonu tek adimda degisir.</summary>
        public bool ReducedMotion { get; set; }

        /// <summary>Yayla giden anlik Fever karisimi (0..1).</summary>
        public float FeverBlend => Mathf.Clamp01(_fever.Value);

        /// <summary>Yakin katman uzamasi (0 = yok).</summary>
        public float Stretch => _stretch.Value;

        /// <summary>Orta katman olcek carpani (1 = dinlenme).</summary>
        public float MidScale => 1f + _puff.Value;

        /// <summary>Su an atlasa yazili taban bulut tonu (Fever karisimiyla).</summary>
        public Color32 CurrentBaseTone => CloudAtlas.ToneColor(CloudAtlas.ToneBase, _appliedStep / (float)SkyUtil.FeverSteps, _tones);

        /// <summary>Tema katmaninin taban bulut tonu (Fever'siz).</summary>
        public Color32 ThemeBaseTone => _tones.Base;

        /// <summary>Atlas kac kez yeniden boyandi (test/izleme).</summary>
        public int AtlasRefreshCount { get; private set; }

        /// <summary>
        /// Tema katmani (ThemeDirector): 4 bulut tonu. Fever bunun UZERINE karisir. Degismediyse bir sey yapmaz;
        /// degistiyse atlas bir sonraki Tick'te bir kez yeniden boyanir (her karede degil).
        /// </summary>
        public void SetThemeTones(Color32 light, Color32 baseTone, Color32 mid, Color32 shade)
        {
            var t = new CloudTones(light, baseTone, mid, shade);
            if (t.SameAs(_tones)) return;
            _tones = t;
            _tonesDirty = true;
        }

        /// <summary>
        /// Kombo tonu katmani (Combo.ComboTint): 4 ton tint'e amount01 kadar karisir, Fever bunun UZERINE.
        /// Degismediyse bir sey yapmaz; degistiyse atlas bir sonraki Tick'te bir kez yeniden boyanir.
        /// </summary>
        public void SetComboTint(Color32 tint, float amount01)
        {
            float a = Mathf.Clamp01(amount01);
            if (a <= 0f && _comboAmount <= 0f) return;
            if (Mathf.Approximately(a, _comboAmount) && tint.r == _comboTint.r && tint.g == _comboTint.g && tint.b == _comboTint.b) return;
            _comboTint = tint; _comboAmount = a;
            _tonesDirty = true;
        }

        /// <summary>Uygulanan kombo tonu miktari (0..1).</summary>
        public float ComboAmount => _comboAmount;

        private CloudTones ComboTones()
        {
            if (_comboAmount <= 0f) return _tones;
            return new CloudTones(Color32.Lerp(_tones.Light, _comboTint, _comboAmount), Color32.Lerp(_tones.Base, _comboTint, _comboAmount),
                Color32.Lerp(_tones.Mid, _comboTint, _comboAmount), Color32.Lerp(_tones.Shade, _comboTint, _comboAmount));
        }

        public int CloudCount => _views.Count;

        // Gorunum: quad, mesh ve son uygulanan nesil (durum CloudSim'de).
        private sealed class CloudView
        {
            public Transform T;
            public MeshRenderer R;
            public Mesh Mesh;
            public int AppliedGeneration;
            public int AppliedAlpha;
        }

        private readonly List<CloudView> _views = new List<CloudView>(MaxClouds);
        private CloudSim _sim;
        private WorldCloudBlockers _blockers;
        private int _discoverFrames;
        private readonly Vector2[] _uv = new Vector2[4];
        private readonly Color32[] _col = new Color32[4];

        private readonly Spring _fever = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _stretch = SpringPresets.Create(SpringPreset.AirySoft);
        private readonly Spring _puff = SpringPresets.Create(SpringPreset.AiryLoose);

        private byte[] _toneMap;
        private Color32[] _buf;
        private Texture2D _atlas;
        private Material _mat;
        private int _appliedStep = -1;
        private bool _built;
        private CloudTones _tones = CloudTones.Default;
        private bool _tonesDirty;
        private Color32 _comboTint;
        private float _comboAmount;

        private void Awake() { Build(); }

        private void Update()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        private void OnDestroy() { Release(); }

        /// <summary>Atlas, malzeme ve 22 quad'i kurar (Awake otomatik cagirir; edit modunda elle).</summary>
        public void Build()
        {
            if (_built) return;
            Shader sh = SkyUtil.FindSpriteShader();
            if (sh == null)
            {
                Debug.LogError("CloudField: Sprites/Default bulunamadi.");
                enabled = false;
                return;
            }

            _toneMap = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            _atlas = CloudAtlas.CreateTexture(_toneMap, 0f);
            _appliedStep = 0;
            _tonesDirty = !_tones.SameAs(CloudTones.Default);

            _mat = new Material(sh) { name = "CloudAtlas", hideFlags = HideFlags.HideAndDontSave };
            _mat.mainTexture = _atlas;
            _mat.color = Color.white;

            _sim = new CloudSim(Seed);
            _blockers = null;
            _discoverFrames = 0;
            Vector3 origin = Follow != null ? Follow.position : Vector3.zero;
            _sim.Build(origin);

            var root = new GameObject("Clouds") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(transform, false);

            for (int layer = 0; layer < CloudSim.Layers.Length; layer++)
            {
                for (int i = 0; i < CloudSim.Layers[layer].Count; i++)
                {
                    var go = new GameObject("Cloud" + layer + "_" + i) { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(root.transform, false);
                    var mesh = SkyUtil.CreateQuad("CloudQuad");
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = _mat;
                    SkyUtil.ConfigureRenderer(mr);
                    _views.Add(new CloudView { T = go.transform, R = mr, Mesh = mesh, AppliedGeneration = -1, AppliedAlpha = -1 });
                }
            }

            _built = true;
            SyncViews();
            ApplyTransforms();
        }

        /// <summary>Kaynaklari serbest birakir (OnDestroy cagirir; edit modunda elle).</summary>
        public void Release()
        {
            if (!_built) return;
            _built = false;
            foreach (CloudView v in _views)
            {
                if (v.T != null) SkyUtil.Kill(v.T.gameObject);
                SkyUtil.Kill(v.Mesh);
            }
            _views.Clear();
            SkyUtil.Kill(_mat);
            SkyUtil.Kill(_atlas);
            _mat = null; _atlas = null;
            _sim = null; _blockers = null;
            _appliedStep = -1;
        }

        /// <summary>Orta katmana bir dürtü verir (coin alimi); AiryLoose yay birkac kez kabarip soner.</summary>
        public void Puff()
        {
            if (ReducedMotion) return;
            _puff.Impulse(PuffImpulse);
        }

        /// <summary>dt kadar ilerletir: yaylar, konumlar, atlas tonu, quad yerlesimi.</summary>
        public void Tick(float dt)
        {
            Build();
            if (!_built) return;

            float speed = Mathf.Max(0f, Speed);
            float ratio = MaxSpeed > 0f ? Mathf.Clamp01(speed / MaxSpeed) : 0f;
            float feverTarget = Mathf.Clamp01(Fever01);

            DiscoverBlockers();
            _sim.HideNear = ReducedMotion;

            if (ReducedMotion)
            {
                _fever.Snap(feverTarget);
                _stretch.Snap(0f);
                _puff.Snap(0f);
                // Konum ilerlemez; yalniz kural bakimi (dunya kutulari bulununca ve degisince ihlal eden bulut aninda yeniden yerlesir).
                _sim.Maintain(Mathf.Min(dt, 0.1f), Follow != null ? Follow.position : Vector3.zero, true);
            }
            else
            {
                _fever.Step(feverTarget, dt);
                _stretch.Step(StretchPerSpeedRatio * ratio, dt);
                _puff.Step(0f, dt);
                Vector3 origin = Follow != null ? Follow.position : Vector3.zero;
                _sim.Advance(Mathf.Min(dt, 0.1f), speed, origin);
            }

            int step = SkyUtil.FeverStep(FeverBlend);
            if (step != _appliedStep || _tonesDirty)
            {
                CloudAtlas.Refresh(_atlas, _toneMap, step / (float)SkyUtil.FeverSteps, ComboTones(), ref _buf);
                _appliedStep = step;
                _tonesDirty = false;
                AtlasRefreshCount++;
            }

            SyncViews();
            ApplyTransforms();
        }

        /// <summary>Yerlesim durumu (test/izleme): bulut kurallari bunun uzerinden olculur.</summary>
        public CloudSim Sim { get { return _sim; } }

        /// <summary>Elle dislama kaynagi ekler (testler; sahnede dunya akisi ve dekor kendiliginden bulunur).</summary>
        public void AddBlockerSource(ICloudBlockerSource source)
        {
            Build();
            if (_sim == null) return;
            _sim.AddBlockerSource(source);
            _sim.RefreshBlockers();
        }

        /// <summary>Test icin: i. bulutun dunya konumu.</summary>
        public Vector3 CloudPosition(int i) { return _views[i].T.position; }

        public int CloudLayer(int i) { return _sim.Clouds[i].Layer; }

        public int CloudShape(int i) { return _sim.Clouds[i].Shape; }

        /// <summary>i. bulutun kac kez (yeniden) kuruldugu; yeniden dogus testlerde ayirt edilir.</summary>
        public int CloudGeneration(int i) { return _sim.Clouds[i].Generation; }

        /// <summary>false: uygun yer bulunamadi, bulut gizli (kesisimli yerlesim yerine uyur).</summary>
        public bool CloudActive(int i) { return _sim.Clouds[i].Active; }

        public int CountInLayer(int layer)
        {
            int n = 0;
            for (int i = 0; i < _sim.Clouds.Length; i++) if (_sim.Clouds[i].Layer == layer) n++;
            return n;
        }

        // ---- ic isler ----

        // Dunya akisi (adalar) ve dekor halkasi bulununca dislama kaynagi kurulur: bir kez, ilk ~4 sn icinde.
        // Menu gibi dunyasiz sahnelerde bulunmaz, deneme biter.
        private void DiscoverBlockers()
        {
            if (_blockers != null || _discoverFrames > 240) return;
            _discoverFrames++;
            if ((_discoverFrames & 7) != 1) return;
            WorldStreamer world = World != null ? World : FindFirstObjectByType<WorldStreamer>();
            if (world == null) return;
            BiomeScene biome = Biome != null ? Biome : FindFirstObjectByType<BiomeScene>();
            Transform origin = Follow != null ? Follow : transform;
            _blockers = new WorldCloudBlockers(world, biome, origin);
            _sim.AddBlockerSource(_blockers);
            _sim.RefreshBlockers();
        }

        // Durum degisen bulutlarin uv/renk/gorunurlugu (nesil ya da solma degisince; tek tek, hepsini her karede degil).
        // Solma: kose renginin alfasi (CloudSim yayindan Fade); malzeme ve draw call ayni.
        private void SyncViews()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                CloudSim.Cloud c = _sim.Clouds[i];
                CloudView v = _views[i];
                bool visible = c.Active && c.Fade > 0.004f;
                if (v.R.enabled != visible) v.R.enabled = visible;
                if (c.Shape < 0) continue; // henuz hic yerlesmemis (bekliyor)
                int alpha = Mathf.RoundToInt(c.Fade * 255f);
                if (v.AppliedGeneration == c.Generation && v.AppliedAlpha == alpha) continue;

                if (v.AppliedGeneration != c.Generation)
                {
                    v.AppliedGeneration = c.Generation;
                    Rect uv = CloudAtlas.ShapeUv(c.Shape);
                    float u0 = c.Flip ? uv.xMax : uv.xMin;
                    float u1 = c.Flip ? uv.xMin : uv.xMax;
                    _uv[0] = new Vector2(u0, uv.yMin); _uv[1] = new Vector2(u1, uv.yMin);
                    _uv[2] = new Vector2(u0, uv.yMax); _uv[3] = new Vector2(u1, uv.yMax);
                    v.Mesh.uv = _uv;
                }
                v.AppliedAlpha = alpha;
                // Sprites/Default onceden carpimli degil: renk * alfa ile solar (kaynak karisimi SrcAlpha).
                var col = new Color32(c.Tint, c.Tint, c.Tint, (byte)alpha);
                _col[0] = col; _col[1] = col; _col[2] = col; _col[3] = col;
                v.Mesh.colors32 = _col;
            }
        }

        private Camera ResolveViewer()
        {
            if (Viewer != null) return Viewer;
            if (Follow != null)
            {
                Camera c = Follow.GetComponent<Camera>();
                if (c != null) return c;
            }
            return Camera.main;
        }

        private void ApplyTransforms()
        {
            Vector3 origin = Follow != null ? Follow.position : Vector3.zero;
            Camera cam = ResolveViewer();
            Quaternion rot = cam != null ? cam.transform.rotation : Quaternion.identity;

            for (int i = 0; i < _views.Count; i++)
            {
                CloudSim.Cloud c = _sim.Clouds[i];
                CloudLayerSpec cfg = CloudSim.Layers[c.Layer];
                Transform t = _views[i].T;
                // yakin katmanin x'i dunya x'idir (CloudSim.NearFollowsCamera = false): kamera serit degistirirken yerinde kalir
                float wx = CloudSim.WorldXOf(c, origin.x);
                t.position = new Vector3(wx, origin.y + c.Y, origin.z + c.Depth);
                t.rotation = rot;

                float w = cfg.Width * c.Scale;
                float h = w * (CloudAtlas.CellH / (float)CloudAtlas.CellW);
                if (c.Layer == LayerNear)
                {
                    w *= 1f + _stretch.Value;
                }
                else if (c.Layer == LayerMid)
                {
                    float p = MidScale;
                    w *= p;
                    h *= p;
                }
                t.localScale = new Vector3(w, h, 1f);
            }
        }
    }
}
