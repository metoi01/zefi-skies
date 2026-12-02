using System;
using Bendrunner.Core.Motion;
using Bendrunner.Sky;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Biyoma ozgu ambiyans parcaciklari (dunya cesitliligi). Hepsi 2-3 ic piksellik kare. Butun parcaciklar TEK
    /// dinamik mesh'te (en cok <see cref="MaxQuads"/> = 30 quad, kose rengiyle) tek malzemeyle (Sprites/Default, tek
    /// pass, MaterialPropertyBlock yok) cizilir: ambiyansin toplam eklemesi 1 draw call. Parcacik yapimda degil
    /// kurulumda olusturulur (diziler ve yaylar onceden); kare basina yeni nesne ve GC yok.
    ///   Sabah          : seker serpintisi (krem/pembe, yavas iner)
    ///   Nane           : nane yapragi (3 px, savrularak iner)
    ///   Gun batimi     : kor tozu (sicak krem, yukari)
    ///   Alacakaranlik  : kar (ruzgarla egik iner)
    ///   Gece           : atesbocegi (yavas dolasir, nabiz <see cref="FireflyHz"/> Hz)
    ///
    /// His ("feathery, calm" / "airy, calm", Feel.words: c/m = 15,0 / 16,1 sn^-1): parcacik, havadaki hafif bir
    /// kutledir; hizi v' = g - k (v - w): yercekimi ile surtunmenin dengesi (inis hizi g/k = 0,6 m/sn) ve ruzgar w.
    /// Ruzgar w, kendini surduren iki yavas salinimdan (SwayBody: esinti 0,11 Hz, savrulma 0,4 Hz) parcacik basina
    /// farkli fazla okunur; elle sure/ease/zamanlayici yok. Parcacigin omru de zamandan degil konumdan gelir:
    /// gorus hacminden cikinca ya da biyom gidince kritik sonumlu yayla (e^(-2t)) kuculup biter.
    ///
    /// Gecis: tema yolu (ThemeDirector.Track, 90 m yay karisimi) from/to/blend olarak verilir; yeni karisim kurali yok:
    /// from biyomun hedef sayisi (1-blend) ile, to biyomun hedef sayisi blend ile carpilir.
    /// ReducedMotion: ambiyans durur (butun parcaciklar kaldirilir, yenisi uretilmez).
    /// </summary>
    public sealed class AmbientField : IDisposable
    {
        public const int MaxQuads = 30;

        /// <summary>Atesbocegi nabzi (Hz): limit cevrim frekansi; fotosensitivite icin en cok 0,5.</summary>
        public static float FireflyHz { get { return PulseHzValue; } }

        /// <summary>Biyom basina eszamanli hedef parcacik sayisi (hepsi <= MaxQuads).</summary>
        public static readonly int[] TargetCount = { 22, 18, 20, 30, 16 };

        private static readonly int[] SizePx = { 2, 3, 2, 2, 2 };
        // m/sn^2: negatif = asagi, pozitif = yukari (kor tozu).
        private static readonly float[] Gravity = { -9.81f, -9.81f, 9.81f, -9.81f, 0f };
        // k = c / m (1/sn): airy, calm = 5,6447 / 0,35; feathery, calm = 3,7575 / 0,25.
        private static readonly float[] Drag = { 16.13f, 16.13f, 16.13f, 15.03f, 15.03f };
        private static readonly float[] WindBias = { 0f, 0.2f, 0.15f, 1.6f, 0f };
        private static readonly float[] WindAmpX = { 0.5f, 1.3f, 0.35f, 0.9f, 0.5f };
        private static readonly float[] WindAmpY = { 0f, 0.25f, 0.2f, 0.15f, 0.5f };
        // 0 ust kenardan, 1 alttan, 2 her yerden
        private static readonly int[] SpawnMode = { 0, 0, 1, 0, 2 };

        private const float RetireOmega = 2f;          // rad/sn: sonum yayi e^(-2t)
        private const float MaxDt = 1f / 20f;
        private const float DepthMin = 9f;
        private const float DepthMax = 32f;
        private const int MaxSpawnPerTick = 2;
        private const float GoldenAngle = 2.39996f;
        private const int FallbackInternalHeight = 320;

        // Esinti: kutle 0,25 (feathery), 0,11 Hz, zeta 0,35. Savrulma: ayni kutle, 0,4 Hz. Nabiz: 0,45 Hz -> limit 0,42 Hz.
        private const float GustHz = 0.11f;
        private const float FlutterHz = 0.4f;
        private const float PulseHzSetting = 0.45f;
        private const float OscMass = 0.25f;
        private const float OscZeta = 0.35f;

        private static readonly float PulseHzValue = PulseHzSetting * Mathf.Sqrt(1f - OscZeta * OscZeta);
        private static Material _material;

        private readonly Camera _cam;
        private VfxRng _rng;

        private readonly SwayBody _gust = new SwayBody(OscMass, GustHz, OscZeta, 1f);
        private readonly SwayBody _flutter = new SwayBody(OscMass, FlutterHz, OscZeta, 1f);
        private readonly SwayBody _pulse = new SwayBody(OscMass, PulseHzSetting, OscZeta, 1f);

        // Parcacik yuvasi basina durum.
        private readonly bool[] _used = new bool[MaxQuads];
        private readonly bool[] _retiring = new bool[MaxQuads];
        private readonly int[] _biome = new int[MaxQuads];
        private readonly Vector3[] _pos = new Vector3[MaxQuads];
        private readonly Vector3[] _vel = new Vector3[MaxQuads];
        private readonly Spring[] _fade = new Spring[MaxQuads];
        private readonly Color32[] _color = new Color32[MaxQuads];
        private readonly Color32[] _bright = new Color32[MaxQuads];
        private readonly float[] _c1 = new float[MaxQuads], _s1 = new float[MaxQuads];
        private readonly float[] _c2 = new float[MaxQuads], _s2 = new float[MaxQuads];
        private readonly float[] _pc = new float[MaxQuads], _ps = new float[MaxQuads];
        private readonly int[] _alive = new int[ThemeData.Count];
        private readonly int[] _inUse = new int[ThemeData.Count];

        private readonly Color32[][] _palette = new Color32[ThemeData.Count][];
        private readonly Color32 _fireflyDim;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Vector3[] _verts = new Vector3[MaxQuads * 4];
        private readonly Color32[] _cols = new Color32[MaxQuads * 4];

        private int _active;
        private int _peak;
        private Vector3 _lastCam;
        private bool _hasLast;
        private bool _fill = true;
        private bool _reduced;
        private bool _colorsDirty;

        /// <summary>parent altinda tek mesh'lik cizim nesnesini kurar; cam: gorus hacmi ve takip kamerasi.</summary>
        public AmbientField(Transform parent, Camera cam, int seed = 20261129)
        {
            _cam = cam;
            _rng = new VfxRng(seed);

            for (int b = 0; b < ThemeData.Count; b++)
            {
                ThemeData t = ThemeData.At(b);
                switch (b)
                {
                    case 0: _palette[b] = new[] { t.RoadCream, t.RoadPink }; break;
                    case 1: _palette[b] = new[] { t.IslandGrass, t.RoadEdge }; break;
                    case 2: _palette[b] = new[] { t.RoadCream, t.Horizon }; break;
                    case 3: _palette[b] = new[] { t.CloudLight, t.CloudBase }; break;
                    default: _palette[b] = new[] { t.RoadCream, t.IslandGrass }; break;
                }
            }
            _fireflyDim = ThemeData.At(4).SkyMid;

            for (int i = 0; i < MaxQuads; i++)
            {
                float a = i * GoldenAngle;
                _c1[i] = Mathf.Cos(a); _s1[i] = Mathf.Sin(a);
                float b2 = i * GoldenAngle * 2f + 1.1f;
                _c2[i] = Mathf.Cos(b2); _s2[i] = Mathf.Sin(b2);
                _pc[i] = -1f; _ps[i] = 0f;
                // Kritik sonumlu yay: x'' = -w^2 x - 2 w x' (m = 1); baslangic hizi -w -> e^(-w t).
                _fade[i] = new Spring(1f, RetireOmega * RetireOmega, 2f * RetireOmega, 1f);
            }
            _gust.Rest(0.3f);
            _flutter.Rest(0.7f);
            _pulse.Rest(0.15f);

            var tris = new int[MaxQuads * 6];
            for (int i = 0; i < MaxQuads; i++)
            {
                int a = i * 4;
                tris[i * 6] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a; tris[i * 6 + 4] = a + 3; tris[i * 6 + 5] = a + 2;
            }
            _mesh = new Mesh { name = "AmbientQuads" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 100000f));

            _go = new GameObject("AmbientQuads");
            if (parent != null) _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer r = _go.AddComponent<MeshRenderer>();
            r.sharedMaterial = SharedMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = false;
        }

        private static Material SharedMaterial()
        {
            if (_material == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Unlit/Transparent Cutout");
                _material = new Material(sh) { name = "AmbientQuads" };
                _material.renderQueue = 3010; // bulutlarin (3000) ve ufuk nesnelerinin (3001-3002) onunde, dunyaya derinlik testli
            }
            return _material;
        }

        /// <summary>Cizim nesnesi (test/izleme).</summary>
        public GameObject Root { get { return _go; } }

        /// <summary>Havuz kapasitesi = ust sinir.</summary>
        public int Capacity { get { return MaxQuads; } }

        /// <summary>Su an gorunen ambiyans quad sayisi (sonumdekiler dahil).</summary>
        public int ActiveCount { get { return _active; } }

        public int FreeCount { get { return MaxQuads - _active; } }

        /// <summary>Omur boyu en cok eszamanli quad.</summary>
        public int PeakActive { get { return _peak; } }

        /// <summary>Biyomun gorunen (yok olmaya baslamamis) parcacik sayisi.</summary>
        public int AliveOfBiome(int biome) { return _alive[biome]; }

        /// <summary>Biyomun yuvalardaki (sonumdekiler dahil) parcacik sayisi.</summary>
        public int ActiveOfBiome(int biome) { return _inUse[biome]; }

        public bool IsUsed(int slot) { return _used[slot]; }
        public bool IsRetiring(int slot) { return _retiring[slot]; }
        public int BiomeOfSlot(int slot) { return _biome[slot]; }
        public Vector3 PositionOf(int slot) { return _pos[slot]; }
        public Color32 ColorOf(int slot) { return _color[slot]; }

        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                if (_reduced == value) return;
                _reduced = value;
                if (value) Clear();
                else _fill = true;
            }
        }

        /// <summary>Hepsini hemen kaldirir; sonraki Tick hacmi yeniden doldurur (yeni kosu, sahne sifirlama).</summary>
        public void Reset()
        {
            Clear();
            _fill = true;
            _hasLast = false;
        }

        private void Clear()
        {
            for (int i = 0; i < MaxQuads; i++) { _used[i] = false; _retiring[i] = false; }
            for (int b = 0; b < _alive.Length; b++) { _alive[b] = 0; _inUse[b] = 0; }
            _active = 0;
            _go.GetComponent<MeshRenderer>().enabled = false;
        }

        public void Dispose()
        {
            if (_go != null) SkyUtil.Kill(_go);
            SkyUtil.Kill(_mesh);
        }

        /// <summary>
        /// dt kadar ilerletir. from/to/blend: tema yolundan (ThemeMap.Resolve) biyom ikilisi ve karisim.
        /// </summary>
        public void Tick(float dt, int from, int to, float blend)
        {
            if (_cam == null || !(dt > 0f)) return;
            if (dt > MaxDt) dt = MaxDt;
            if (_reduced) return;

            Transform ct = _cam.transform;
            Vector3 camPos = ct.position;
            Vector3 camDelta = _hasLast ? camPos - _lastCam : Vector3.zero;
            _lastCam = camPos;
            _hasLast = true;

            _gust.Step(dt, false);
            _flutter.Step(dt, false);
            _pulse.Step(dt, false);

            float tanHalf = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = Mathf.Clamp(_cam.aspect, 0.4f, 2.4f);
            Vector3 right = ct.right, up = ct.up, fwd = ct.forward;
            int internalH = _cam.targetTexture != null ? _cam.targetTexture.height : FallbackInternalHeight;
            bool ortho = _cam.orthographic;

            // 1) Mevcut parcaciklar: kameraya baglan, ruzgar + omur kurali, hareket, quad.
            for (int i = 0; i < MaxQuads; i++)
            {
                if (!_used[i]) continue;
                int b = _biome[i];
                _pos[i] += camDelta;

                if (!_retiring[i])
                {
                    float wx = WindBias[b] + WindAmpX[b] * _gust.PhasedNormalized(_c1[i], _s1[i]);
                    float wy = WindAmpY[b] * _flutter.PhasedNormalized(_c2[i], _s2[i]);
                    if (b == 1) wx += WindAmpX[b] * 0.6f * _flutter.PhasedNormalized(_c2[i], _s2[i]); // yaprak savrulur
                    float k = Drag[b];
                    _vel[i].x += k * wx * dt;
                    _vel[i].y += k * wy * dt;

                    // Gorus hacmi: cikan yavasca kuculup biter (zamanlayici degil, konum).
                    Vector3 local = _pos[i] - camPos;
                    float lz = Vector3.Dot(local, fwd);
                    float halfH = lz * tanHalf;
                    float lx = Vector3.Dot(local, right), ly = Vector3.Dot(local, up);
                    if (lz < 4f || lz > DepthMax + 8f || Mathf.Abs(lx) > halfH * aspect * 1.3f || ly < -halfH * 1.05f || ly > halfH * 1.3f)
                        Retire(i);
                }

                // Hareket: yercekimi + surtunme (v *= e^(-k dt)).
                _vel[i].y += Gravity[b] * dt;
                _vel[i] *= Mathf.Exp(-Drag[b] * dt);
                _pos[i] += _vel[i] * dt;

                if (b == 4 && !_retiring[i]) PulseColor(i);
            }

            // 2) Biyom hedefleri: from (1-blend), to (blend); digerleri gider.
            blend = Mathf.Clamp01(blend);
            int spawned = 0;
            for (int b = 0; b < ThemeData.Count; b++)
            {
                int desired = 0;
                if (b == from) desired = Mathf.RoundToInt(TargetCount[b] * (1f - blend));
                else if (b == to) desired = Mathf.RoundToInt(TargetCount[b] * blend);

                if (_alive[b] > desired) RetireOneOf(b);
                else if (_alive[b] < desired)
                {
                    int limit = _fill ? int.MaxValue : MaxSpawnPerTick - spawned;
                    for (int n = _alive[b]; n < desired && limit > 0; n++, limit--)
                    {
                        if (!Spawn(b, camPos, right, up, fwd, tanHalf, aspect, _fill)) break;
                        spawned++;
                    }
                }
            }
            _fill = false;

            // 3) Quad'lari kur (kameraya donuk kare, boyut ic pikselle olculur); biten sonumleri yuvaya geri ver.
            for (int i = 0; i < MaxQuads; i++)
            {
                int v = i * 4;
                if (!_used[i])
                {
                    _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = Vector3.zero;
                    continue;
                }

                float fade = 1f;
                if (_retiring[i]) fade = _fade[i].Step(0f, dt);
                float sizePx = Mathf.Round(SizePx[_biome[i]] * fade);
                if (sizePx < 1f)
                {
                    Release(i);
                    _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = Vector3.zero;
                    continue;
                }

                float depth = Vector3.Dot(_pos[i] - camPos, fwd);
                float px = VfxMath.PixelWorldSize(depth, _cam.fieldOfView, internalH, ortho, _cam.orthographicSize);
                float h = sizePx * px * 0.5f;
                Vector3 r = right * h, u = up * h, p = _pos[i];
                _verts[v] = p - r - u;
                _verts[v + 1] = p + r - u;
                _verts[v + 2] = p + r + u;
                _verts[v + 3] = p - r + u;
            }

            _mesh.SetVertices(_verts);
            if (_colorsDirty)
            {
                _mesh.SetColors(_cols);
                _colorsDirty = false;
            }
            if (_peak < _active) _peak = _active;
            _go.GetComponent<MeshRenderer>().enabled = _active > 0;
        }

        // ---------------------------------------------------------------- ic isler

        private void Retire(int i)
        {
            if (_retiring[i]) return;
            _retiring[i] = true;
            _alive[_biome[i]]--;
            _fade[i].Snap(1f);
            _fade[i].Impulse(-RetireOmega); // e^(-w t)
        }

        private void Release(int i)
        {
            _used[i] = false;
            _retiring[i] = false;
            _inUse[_biome[i]]--;
            _active--;
        }

        private void RetireOneOf(int biome)
        {
            for (int i = 0; i < MaxQuads; i++)
            {
                if (_used[i] && !_retiring[i] && _biome[i] == biome)
                {
                    Retire(i);
                    return;
                }
            }
        }

        private bool Spawn(int b, Vector3 camPos, Vector3 right, Vector3 up, Vector3 fwd, float tanHalf, float aspect, bool anywhere)
        {
            int idx = -1;
            for (int i = 0; i < MaxQuads; i++)
                if (!_used[i]) { idx = i; break; }
            if (idx < 0) return false;

            float depth = _rng.Range(DepthMin, DepthMax);
            float halfH = depth * tanHalf;
            float halfW = halfH * aspect;
            float side = _rng.Next01() < 0.5f ? -1f : 1f;
            float xn = side * _rng.Range(0.4f, 1f);      // ortadaki oyun alanini bos birak
            float yn;
            int mode = anywhere ? 2 : SpawnMode[b];
            if (mode == 0) yn = _rng.Range(0.95f, 1.2f);
            else if (mode == 1) yn = _rng.Range(-0.25f, 0.05f);
            else yn = _rng.Range(-0.1f, 1.1f);

            Color32[] pal = _palette[b];
            Color32 color = pal[_rng.Next01() < 0.6f ? 0 : 1];

            _used[idx] = true;
            _retiring[idx] = false;
            _biome[idx] = b;
            _pos[idx] = camPos + fwd * depth + right * (xn * halfW) + up * (yn * halfH);
            _vel[idx] = Vector3.zero;
            _fade[idx].Snap(1f);
            _bright[idx] = color;
            SetColor(idx, color);
            _alive[b]++;
            _inUse[b]++;
            _active++;

            if (b == 4)
            {
                // Nabiz en dusuk noktadan baslar: atesbocegi belirmez, yavasca yanar.
                float ux = _pulse.Value / _pulse.Amplitude;
                float uv = _pulse.Velocity / _pulse.AngularFrequency / _pulse.Amplitude;
                float n = Mathf.Sqrt(ux * ux + uv * uv);
                if (n > 0.05f) { _pc[idx] = -ux / n; _ps[idx] = -uv / n; }
                else { _pc[idx] = -1f; _ps[idx] = 0f; }
                PulseColor(idx);
            }
            return true;
        }

        private void PulseColor(int i)
        {
            float u = 0.5f + 0.5f * _pulse.PhasedNormalized(_pc[i], _ps[i]);
            u = Mathf.Clamp01(u);
            SetColor(i, Color32.Lerp(_fireflyDim, _bright[i], u * u));
        }

        private void SetColor(int i, Color32 c)
        {
            _color[i] = c;
            int v = i * 4;
            _cols[v] = _cols[v + 1] = _cols[v + 2] = _cols[v + 3] = c;
            _colorsDirty = true;
        }
    }
}
