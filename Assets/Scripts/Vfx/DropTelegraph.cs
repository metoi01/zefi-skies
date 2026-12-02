using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Gokten dusen nesnenin telegraph halkasi (dunya cesitliligi): hedef seritte yolda, kontursuz,
    /// duz bir halka + dolgu. Havuz: en cok RingCapacity (2) halka + 1 leke; hepsi yapimda olusturulur, sonrasi yeni nesne
    /// yok (GC 0). Paylasilan mesh'ler (statik) ve tek paylasilan malzeme (DecorFactory.WorldDecorMaterial: PixelToonPlain).
    ///
    /// Hareket yaydan (elle sure/ease yok): yaricap, LightSnappy yayiyla (kutle 0,45, k 181, c 13; zeta 0,72, 20 rad/sn)
    /// 0'dan FullRadius'a buyur; Hide'da ayni yay 0'a doner ve halka kuculunce havuza geri verilir.
    /// ReducedMotion: halka tam boy gorunur ve buyumez (oyun bilgisi statik kalir); Hide aninda kapatir.
    ///
    /// Leke (murekkep balonu patlayinca): 1 sn gorunur, oynanis etkisi yok. Kritik sonumlu yay x'' = -w^2 x - 2 w x' ile
    /// baslangic hizi -w: x(t) = e^(-w t); -34 dB (0,02) esiginde kalkar: t = ln(50)/w = 1 sn -> w = <see cref="StainOmega"/>
    /// (sure modelden turetildi, sayac yok). ReducedMotion'da leke hic cizilmez (hareketsiz, bilgi tasimaz).
    /// </summary>
    public sealed class DropTelegraph : IDisposable
    {
        public const int RingCapacity = 2;

        /// <summary>Halkanin tam yaricapi (m): capi serit genisliginin (4 m) 0,8'i; Drop kutusunun (2,4 x 1,4) izini kapsar.</summary>
        public const float FullRadius = 1.6f;

        public const float StainRadius = 1.3f;

        /// <summary>Lekenin sonum frekansi (rad/sn): ln(50) / 1 sn.</summary>
        public const float StainOmega = 3.912f;

        /// <summary>Yolun ustunde yukseklik (m): z-cakisma yok.</summary>
        public const float RoadLift = 0.04f;

        private const float HideBelow = 0.04f;   // yaricap (m): bunun altinda halka cizilmez ve havuza doner
        private const float StainGone = 0.02f;

        /// <summary>Halka bandinin ic yaricapi (birim yaricapin orani): kalin koyu band 0,45 m ~ 4 ic piksel; ic kisim ACIK (yol gorunur).</summary>
        public const float RingBandStart = 0.72f;

        /// <summary>Dusus cizgisinin kalinligi (m): ~1 ic piksel (orta uzaklik). Cizgi halka merkezinden nesnenin altina uzanir.</summary>
        public const float LineWidth = 0.11f;

        private static readonly Mesh[] _ringMeshes = new Mesh[5];
        private static Mesh _lineMesh;
        private static Mesh _stainMesh;

        private readonly GameObject _root;
        private readonly Transform[] _t = new Transform[RingCapacity];
        private readonly MeshRenderer[] _r = new MeshRenderer[RingCapacity];
        private readonly Transform[] _lnT = new Transform[RingCapacity];
        private readonly MeshRenderer[] _lnR = new MeshRenderer[RingCapacity];
        private readonly MeshFilter[] _mf = new MeshFilter[RingCapacity];
        private readonly Spring[] _radius = new Spring[RingCapacity];
        private readonly bool[] _used = new bool[RingCapacity];
        private readonly bool[] _hiding = new bool[RingCapacity];
        private readonly Transform _stainT;
        private readonly MeshRenderer _stainR;
        private readonly Spring _stain = new Spring(1f, StainOmega * StainOmega, 2f * StainOmega, 0f);
        private bool _stainUsed;
        private int _ringCount;

        public DropTelegraph(Transform parent)
        {
            _root = new GameObject("DropTelegraph");
            if (parent != null) _root.transform.SetParent(parent, false);
            Material mat = OutlineShell.Material;
            for (int i = 0; i < RingCapacity; i++)
            {
                MakeQuad("Ring" + i, GetRingMesh(0), mat, out _t[i], out _r[i]);
                _mf[i] = _t[i].GetComponent<MeshFilter>();
                MakeQuad("FallLine" + i, GetLineMesh(), mat, out _lnT[i], out _lnR[i]);
                _radius[i] = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
            }
            MakeQuad("Stain", GetStainMesh(), mat, out _stainT, out _stainR);
        }

        private void MakeQuad(string name, Mesh mesh, Material mat, out Transform t, out MeshRenderer r)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = false;
            t = go.transform;
        }

        /// <summary>Kullanimdaki halka sayisi (sonumdekiler dahil). En cok <see cref="RingCapacity"/>.</summary>
        public int ActiveRings { get { return _ringCount; } }

        public int ActiveStains { get { return _stainUsed ? 1 : 0; } }

        public bool IsUsed(int id) { return id >= 0 && id < RingCapacity && _used[id]; }

        public bool IsHiding(int id) { return id >= 0 && id < RingCapacity && _hiding[id]; }

        /// <summary>Halkanin anlik yaricapi (m).</summary>
        public float Radius(int id) { return _radius[id].Value; }

        /// <summary>Halka cizilir mi (yaricap esigin ustunde)?</summary>
        public bool IsVisible(int id) { return _used[id] && _r[id].enabled; }

        public Transform RingTransform(int id) { return _t[id]; }

        public Transform StainTransform { get { return _stainT; } }

        public bool StainVisible { get { return _stainUsed && _stainR.enabled; } }

        public float StainValue { get { return _stain.Value; } }

        /// <summary>
        /// Halka yaricap yayinin (LightSnappy, 0 -> FullRadius) yari yolu gectigi model suresi (sn). Kapali cozumden bir kez
        /// hesaplanir (sayi elle secilmedi). Tasiyici birakirken halka bu kadar once acilmis gibi baslar: birakma karesinde
        /// yaricap tam boyun yarisi, okunur (bas yaricap 0 iken birakma karesinde halka gorunmuyordu).
        /// </summary>
        public static readonly float HalfRiseSeconds = SolveHalfRise();

        private static float SolveHalfRise()
        {
            Spring p = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
            float lo = 0f, hi = 1f, x, v;
            for (int k = 0; k < 40; k++)
            {
                float mid = 0.5f * (lo + hi);
                SpringPath.Evaluate(p.Mass, p.Stiffness, p.Damping, -1f, 0f, mid, out x, out v);
                if (1f + x < 0.5f) lo = mid; else hi = mid;
            }
            return 0.5f * (lo + hi);
        }

        /// <summary>
        /// Yolda center'a (y yol yuzeyi) bir halka acar; havuz doluysa -1. headStartSeconds: yaricap yayi bu kadar once
        /// baslamis gibi (kapali cozumden konum ve hiz); 0 = 0'dan buyur.
        /// </summary>
        public int Show(Vector3 center, bool reducedMotion, int biome = 0, float headStartSeconds = 0f)
        {
            for (int i = 0; i < RingCapacity; i++)
            {
                if (_used[i]) continue;
                _used[i] = true;
                _hiding[i] = false;
                _ringCount++;
                _t[i].position = new Vector3(center.x, center.y + RoadLift, center.z);
                _mf[i].sharedMesh = GetRingMesh(biome);
                if (reducedMotion) _radius[i].Snap(FullRadius);
                else if (headStartSeconds > 0f)
                {
                    Spring sp = _radius[i];
                    float x, v;
                    SpringPath.Evaluate(sp.Mass, sp.Stiffness, sp.Damping, -FullRadius, 0f, headStartSeconds, out x, out v);
                    sp.Snap(FullRadius + x);
                    sp.Impulse(v);
                }
                else _radius[i].Snap(0f);
                Apply(i);
                return i;
            }
            return -1;
        }

        /// <summary>Halkayi kapatir: yay 0'a doner (ReducedMotion'da aninda).</summary>
        public void Hide(int id, bool reducedMotion)
        {
            if (!IsUsed(id)) return;
            if (reducedMotion) { Release(id); return; }
            _hiding[id] = true;
        }

        /// <summary>Murekkep lekesi: 1 sn (turetilmis) gorunur. ReducedMotion'da cizilmez. Aktif leke varsa yenisi onun yerini alir.</summary>
        public bool Stain(Vector3 center, bool reducedMotion)
        {
            if (reducedMotion) return false;
            _stainUsed = true;
            _stainT.position = new Vector3(center.x, center.y + RoadLift, center.z);
            _stain.Snap(1f);
            _stain.Impulse(-StainOmega);
            ApplyStain();
            return true;
        }

        public void Tick(float dt, bool reducedMotion)
        {
            for (int i = 0; i < RingCapacity; i++)
            {
                if (!_used[i]) continue;
                if (reducedMotion)
                {
                    // Buyume ve kuculme yok: tam boyda durur (Hide aninda kapatir).
                    _radius[i].Snap(_hiding[i] ? 0f : FullRadius);
                    if (_hiding[i]) { Release(i); continue; }
                }
                else
                {
                    _radius[i].Step(_hiding[i] ? 0f : FullRadius, dt);
                    if (_hiding[i] && _radius[i].Value < HideBelow) { Release(i); continue; }
                }
                Apply(i);
            }

            if (_stainUsed)
            {
                if (reducedMotion) { _stainUsed = false; _stainR.enabled = false; }
                else
                {
                    _stain.Step(0f, dt);
                    if (_stain.Value < StainGone) { _stainUsed = false; _stainR.enabled = false; }
                    else ApplyStain();
                }
            }
        }

        /// <summary>Hepsini hemen havuza geri verir (yeni kosu).</summary>
        public void Clear()
        {
            for (int i = 0; i < RingCapacity; i++) if (_used[i]) Release(i);
            _stainUsed = false;
            _stainR.enabled = false;
        }

        private void Release(int id)
        {
            _used[id] = false;
            _hiding[id] = false;
            _ringCount--;
            _radius[id].Snap(0f);
            _r[id].enabled = false;
            _lnR[id].enabled = false;
        }

        /// <summary>
        /// Dusus cizgisi: halka merkezinden (yolda) nesnenin altina dikey, noktali ObstacleDark iz. height = nesnenin alt yuksekligi
        /// (m): dusus ilerlemesinden gelir (uzakliga bagli, elle sure yok); inerken cizgi kisalir. 0: gizli.
        /// </summary>
        public void SetFallLine(int id, Vector3 center, float height)
        {
            if (!IsUsed(id)) return;
            height -= LineGap;
            bool vis = height >= 0.15f;
            _lnR[id].enabled = vis;
            if (!vis) return;
            _lnT[id].position = new Vector3(center.x, center.y + RoadLift * 1.8f, center.z);
            _lnT[id].localScale = new Vector3(1f, height, 1f);
        }

        /// <summary>Cizgi nesnenin altindan bu kadar (m) asagida biter: ~2-3 ic piksel bosluk (28 m derinlikte ~0,3 m).</summary>
        public const float LineGap = 0.3f;

        public bool LineVisible(int id) { return IsUsed(id) && _lnR[id].enabled; }

        public Transform LineTransform(int id) { return _lnT[id]; }

        private void Apply(int id)
        {
            float rad = Mathf.Max(0f, _radius[id].Value);
            bool vis = rad >= HideBelow;
            _r[id].enabled = vis;
            if (vis) _t[id].localScale = new Vector3(rad, 1f, rad);
        }

        private void ApplyStain()
        {
            float s = Mathf.Max(0f, _stain.Value) * StainRadius;
            bool vis = s > 0.02f;
            _stainR.enabled = vis;
            if (vis) _stainT.localScale = new Vector3(s, 1f, s);
        }

        public void Dispose()
        {
            if (_root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
            else UnityEngine.Object.DestroyImmediate(_root);
        }

        // ---------------------------------------------------------------- paylasilan mesh'ler (birim yaricap)

        /// <summary>
        /// Halka mesh'i (birim yaricap): YALNIZ kalin ObstacleDark bant (disk degil halka; ic kisim bos, yol gorunur: cukur/birikinti
        /// gibi okunmaz). biyom parametresi geriye uyum icin duruyor (bant renk her biyomda ayni: tehlike dili).
        /// </summary>
        /// <summary>Biyomun halka bandi ic yaricap orani: Gece 0,1 kalin (acik mavi yolda belirgin), digerleri RingBandStart.</summary>
        public static float BandStartOf(int biome)
        {
            return ((biome % 5) + 5) % 5 == 4 ? RingBandStart - 0.1f : RingBandStart;
        }

        public static Mesh GetRingMesh(int biome)
        {
            int b = ((biome % 5) + 5) % 5;
            if (_ringMeshes[b] == null)
            {
                MeshKit kit = new MeshKit();
                const int sides = 24;
                // Gece: band biraz kalin (acik mavi yolda koyu halka daha belirgin).
                float band = BandStartOf(b);
                Vector2[] ring = { new Vector2(band, 0.01f), new Vector2(1f, 0.01f) };
                kit.Lathe(ring, new[] { Palette.ObstacleDark }, sides, Matrix4x4.identity);
                // Lathe tek yuzlu (yukari bakar): yer ustunden yukari bakan kamera icin yeterli.
                _ringMeshes[b] = kit.ToMesh("DropTelegraphRing" + b);
            }
            return _ringMeshes[b];
        }

        /// <summary>Dikey noktali cizgi (birim yukseklik): 6 kisa parca, iki yuzlu, kameraya donuk (x-y duzlemi).</summary>
        public static Mesh GetLineMesh()
        {
            if (_lineMesh == null)
            {
                MeshKit kit = new MeshKit();
                const int dots = 6;
                float h = 0.5f / dots;
                for (int i = 0; i < dots; i++)
                {
                    float y0 = (i + 0.2f) / dots, y1 = y0 + h;
                    float x = LineWidth * 0.5f;
                    Vector3 a = new Vector3(-x, y0, 0f), b = new Vector3(x, y0, 0f), c = new Vector3(x, y1, 0f), d = new Vector3(-x, y1, 0f);
                    kit.FlatQuad(a, b, c, d, Vector3.back, Palette.ObstacleDark);
                    kit.FlatQuad(a, b, c, d, Vector3.forward, Palette.ObstacleDark);
                }
                _lineMesh = kit.ToMesh("DropFallLine");
            }
            return _lineMesh;
        }

        public static Mesh GetStainMesh()
        {
            if (_stainMesh == null)
            {
                MeshKit kit = new MeshKit();
                Vector2[] disc = { new Vector2(0f, 0f), new Vector2(1f, 0f) };
                kit.Lathe(disc, new[] { Palette.ObstacleDark }, 12, Matrix4x4.identity);
                _stainMesh = kit.ToMesh("DropStain");
            }
            return _stainMesh;
        }
    }
}
