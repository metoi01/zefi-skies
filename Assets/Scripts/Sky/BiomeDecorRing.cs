using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Yolun kenarinda ve gokte akan biyom dekoru (lolipop agaci, pamuk seker calisi, balon kumesi, nane fidani, bayrakli
    /// direk, kar yigini). SlotCount yuva; oyuncunun gerisinde kalan yuva, onunde (<see cref="AheadMeters"/>) yeniden
    /// kurulur. Butun yuvalar TEK dinamik mesh'te birlestirilir (her yuvanin kose bolgesi sabit; kose konumlari her karede
    /// CPU'da yuvanin donusumuyle yazilir): dekorun toplam maliyeti tek malzeme, konturlu pass kapali, ~1 draw call.
    /// Yeni nesne yok (Awake'te tek GameObject ve mesh; sonra yalniz onceden ayrilmis diziler): kare basina GC yok.
    /// Dekorun biyomu, kuruldugu yerin kosu mesafesinden gelir (IslandFactory.BiomeAt: ada ile ayni kural): biyom
    /// degisince eski dekor arkada kalir, yenisi onden gelir; "kaybolma" mesafedir, zamanlayici degil.
    /// Gece dunya dekoru yok (yildiz/ay Sky'da): o yuvalar bos kalir.
    ///
    /// Hareket SwayBody (kutle + yay + sonumleme): agac/calisi/fidan sapindan hafif yatar (0,3 Hz, +-1,6 derece), balon
    /// suzulur (0,3 Hz, +-0,35 m dikey, ceyrek fazli +-0,18 m yanal), flama direginde doner (+-14 derece).
    /// Kar yigini durur. ReducedMotion: hepsi dinlenmede.
    /// </summary>
    public sealed class BiomeDecorRing : System.IDisposable
    {
        public const int SlotCount = 10;
        public const float BehindMeters = 14f;
        public const float AheadMeters = 150f;

        // Yerlesim (m): zemin dekoru yol kenarinda; balonlar yolun ustunde gokte (telefon dikey kadrajinda gorunur bant).
        private const float GroundXMin = 7.8f, GroundXMax = 10.2f, GroundY = -0.35f;
        private const float SkyXMin = 5f, SkyXMax = 12f, SkyYMin = 3f, SkyYMax = 8f;

        // Yuvanin dolu olma olasiligi (biyom basina): tek dunya dekoru olan biyomlar daha seyrek.
        private static readonly float[] Density = { 1f, 1f, 0.5f, 0.6f, 0f };

        // His: tepe sapmalar.
        private const float TiltDegrees = 1.6f;
        private const float BobMeters = 0.35f;
        private const float DriftMeters = 0.18f;
        private const float FlutterDegrees = 14f;

        private sealed class Source
        {
            public Vector3[] V;
            public Vector3[] N;
            public Color32[] C;
            public int[] T;
            public Bounds B;
        }

        private sealed class Slot
        {
            public SwayBody Sway;
            public bool Active;
            public DecorKind Kind;
            public int Biome;
            public float Z;
            public float X;
            public float Y;
            public float Yaw;
            public float Scale;
        }

        private static Source[] _sources;
        private static int _capacity;
        private static int _triCapacity;

        private readonly Slot[] _slots = new Slot[SlotCount];
        private readonly GameObject _root;
        private readonly GameObject _go;
        private readonly MeshRenderer _mr;
        private readonly Mesh _mesh;
        private readonly Vector3[] _verts;
        private readonly Vector3[] _normals;
        private readonly Color32[] _colors;
        private readonly int[] _tris;
        private bool _colorsDirty;
        private bool _trisDirty;
        private SkyRng _rng;
        private float _nextZ;

        public BiomeDecorRing(Transform parent, int seed = 20261129)
        {
            EnsureSources();
            _rng = new SkyRng(seed);
            _root = new GameObject("DecorRing");
            _root.transform.SetParent(parent, false);

            int n = SlotCount * _capacity;
            _verts = new Vector3[n];
            _normals = new Vector3[n];
            _colors = new Color32[n];
            _tris = new int[SlotCount * _triCapacity];
            _mesh = new Mesh { name = "DecorRing" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.colors32 = _colors;
            _mesh.triangles = _tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 100000f));

            _go = new GameObject("DecorMesh");
            _go.transform.SetParent(_root.transform, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer r = _go.AddComponent<MeshRenderer>();
            _mr = r;
            r.sharedMaterial = DecorFactory.WorldDecorMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            for (int i = 0; i < SlotCount; i++)
            {
                _slots[i] = new Slot { Sway = new SwayBody(0.35f, 0.3f, 0.35f, 1f) };
                ClearRegion(i);
            }
            _trisDirty = true;
        }

        private static void EnsureSources()
        {
            if (_sources != null) return;
            _sources = new Source[DecorFactory.KindCount];
            _capacity = 0;
            _triCapacity = 0;
            for (int i = 0; i < DecorFactory.KindCount; i++)
            {
                DecorKind k = (DecorKind)i;
                if (!DecorFactory.IsWorldDecor(k)) continue;
                Mesh m = DecorFactory.GetMesh(k);
                _sources[i] = new Source { V = m.vertices, N = m.normals, C = m.colors32, T = m.triangles, B = m.bounds };
                _capacity = Mathf.Max(_capacity, m.vertexCount);
                _triCapacity = Mathf.Max(_triCapacity, _sources[i].T.Length);
            }
        }

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < SlotCount; i++) if (_slots[i].Active) n++;
                return n;
            }
        }

        /// <summary>Birlestirilmis dekor nesnesi (test/izleme).</summary>
        public GameObject MeshObject { get { return _go; } }

        /// <summary>
        /// Etkin yuvanin dunya sinir kutusu (bulut yerlesimi bunu dislar): kaynak mesh siniri x olcek, yaw'dan bagimsiz
        /// (yatay yaricap), sapma payi dahil. Bos yuva icin false.
        /// </summary>
        public bool TryGetSlotBounds(int slot, out Vector3 min, out Vector3 max)
        {
            min = max = Vector3.zero;
            Slot s = _slots[slot];
            if (!s.Active) return false;
            Bounds b = _sources[(int)s.Kind].B;
            float sc = s.Scale;
            float reach = (new Vector2(b.center.x, b.center.z).magnitude + new Vector2(b.extents.x, b.extents.z).magnitude) * sc + DriftMeters + 0.2f;
            float y0 = s.Y + (b.center.y - b.extents.y) * sc - BobMeters;
            float y1 = s.Y + (b.center.y + b.extents.y) * sc + BobMeters;
            min = new Vector3(s.X - reach, y0, s.Z - reach);
            max = new Vector3(s.X + reach, y1, s.Z + reach);
            return true;
        }

        public DecorKind KindAt(int slot) { return _slots[slot].Kind; }

        public int BiomeAtSlot(int slot) { return _slots[slot].Biome; }

        public bool IsActive(int slot) { return _slots[slot].Active; }

        public float ZAt(int slot) { return _slots[slot].Z; }

        /// <summary>Dinlenmeden en buyuk salinim: sapma/genlik (test: hareket ediyor mu).</summary>
        public float MaxSway()
        {
            float m = 0f;
            for (int i = 0; i < SlotCount; i++)
                if (_slots[i].Active) m = Mathf.Max(m, Mathf.Abs(_slots[i].Sway.Normalized));
            return m;
        }

        /// <summary>Hepsini yeniden kurar: oyuncunun gerisinden onune sirayla (yeni kosu, sahne sifirlama).</summary>
        public void Reset(float playerZ, float distance)
        {
            float spacing = (BehindMeters + AheadMeters) / SlotCount;
            _nextZ = playerZ - BehindMeters;
            for (int i = 0; i < SlotCount; i++)
            {
                Place(i, playerZ, distance);
                _nextZ += spacing;
            }
            Flush();
        }

        public void Tick(float dt, float playerZ, float distance, bool reducedMotion)
        {
            float spacing = (BehindMeters + AheadMeters) / SlotCount;
            // Oyuncu isinlandi (en onde kalan yuva bile gerisinde): bastan kur.
            if (_nextZ < playerZ - BehindMeters) Reset(playerZ, distance);
            for (int i = 0; i < SlotCount; i++)
            {
                Slot s = _slots[i];
                if (s.Z < playerZ - BehindMeters)
                {
                    Place(i, playerZ, distance);
                    _nextZ += spacing * _rng.Range(0.8f, 1.2f);
                }
                if (!s.Active) continue;
                s.Sway.Step(dt, reducedMotion);
                Write(i);
            }
            Flush();
        }

        private void Flush()
        {
            _mr.enabled = ActiveCount > 0; // bos halka (ornegin Gece) draw call harcamaz
            _mesh.SetVertices(_verts);
            _mesh.SetNormals(_normals);
            if (_colorsDirty) { _mesh.SetColors(_colors); _colorsDirty = false; }
            if (_trisDirty) { _mesh.SetTriangles(_tris, 0); _trisDirty = false; }
        }

        private void ClearRegion(int i)
        {
            int b = i * _capacity;
            for (int k = 0; k < _capacity; k++) _verts[b + k] = Vector3.zero;
            int tb = i * _triCapacity;
            for (int k = 0; k < _triCapacity; k++) _tris[tb + k] = b;
            _trisDirty = true;
        }

        private void Place(int i, float playerZ, float distance)
        {
            Slot s = _slots[i];
            s.Z = _nextZ;
            float d = distance + (s.Z - playerZ);
            s.Biome = IslandFactory.BiomeAt(d);

            DecorKind[] pair = DecorFactory.DecorOf(s.Biome);
            DecorKind kind = pair[_rng.Range(0, pair.Length)];
            if (!DecorFactory.IsWorldDecor(kind))
            {
                // Bu cift icinde dunya dekoru bir tane (ya da hic) olabilir: diger dekoru dene.
                kind = pair[0] == kind ? pair[1] : pair[0];
            }

            if (!DecorFactory.IsWorldDecor(kind) || _rng.Next01() >= Density[s.Biome])
            {
                if (s.Active) ClearRegion(i);
                s.Active = false;
                return;
            }

            s.Kind = kind;
            float side = _rng.Next01() < 0.5f ? -1f : 1f;
            if (kind == DecorKind.BalloonCluster)
            {
                s.X = side * _rng.Range(SkyXMin, SkyXMax);
                s.Y = _rng.Range(SkyYMin, SkyYMax);
            }
            else
            {
                s.X = side * _rng.Range(GroundXMin, GroundXMax);
                s.Y = GroundY;
            }
            s.Yaw = _rng.Range(0f, 360f);
            s.Scale = _rng.Range(0.85f, 1.25f);
            s.Sway.Rest(_rng.Next01());
            s.Active = true;
            LoadKind(i, kind);
            Write(i);
        }

        // Kaynak mesh'in renk ve ucgenlerini yuvanin bolgesine yazar (yalniz kind degisince).
        private void LoadKind(int i, DecorKind kind)
        {
            Source src = _sources[(int)kind];
            int b = i * _capacity;
            int count = src.V.Length;
            for (int k = 0; k < count; k++) _colors[b + k] = src.C[k];
            Color32 last = src.C[count - 1];
            for (int k = count; k < _capacity; k++) _colors[b + k] = last;

            int tb = i * _triCapacity;
            int tc = src.T.Length;
            for (int k = 0; k < tc; k++) _tris[tb + k] = b + src.T[k];
            for (int k = tc; k < _triCapacity; k++) _tris[tb + k] = b; // bos ucgenler: dejenere
            _colorsDirty = true;
            _trisDirty = true;
        }

        // Yuvanin donusumunu (sapma dahil) kose dizisine yazar.
        private void Write(int i)
        {
            Slot s = _slots[i];
            Source src = _sources[(int)s.Kind];
            float n = s.Sway.Normalized;
            Vector3 pos = new Vector3(s.X, s.Y, s.Z);
            Quaternion rot = Quaternion.Euler(0f, s.Yaw, 0f);
            switch (s.Kind)
            {
                case DecorKind.BalloonCluster:
                    pos.y += n * BobMeters;
                    pos.x += s.Sway.PhasedNormalized(0f, 1f) * DriftMeters;
                    break;
                case DecorKind.PennantPole:
                    rot = Quaternion.Euler(0f, s.Yaw + n * FlutterDegrees, 0f);
                    break;
                case DecorKind.SnowMound:
                    break;
                default:
                    rot = Quaternion.Euler(0f, s.Yaw, 0f) * Quaternion.Euler(0f, 0f, n * TiltDegrees);
                    break;
            }

            int b = i * _capacity;
            int count = src.V.Length;
            float scale = s.Scale;
            for (int k = 0; k < count; k++)
            {
                _verts[b + k] = pos + rot * (src.V[k] * scale);
                _normals[b + k] = rot * src.N[k];
            }
        }

        public void Dispose()
        {
            if (_root != null) SkyUtil.Kill(_root);
            SkyUtil.Kill(_mesh);
        }
    }
}
