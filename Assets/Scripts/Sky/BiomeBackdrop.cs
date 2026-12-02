using Bendrunner.Theme;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Ufuk katmani (dunya cesitliligi): kameraya bagli, duz renkli, egrilmeyen buyuk sekiller. Biyom basina:
    ///   Gun batimi    : dev iki tonlu gunes diski (ufukta) + dev kagit gemi silueti (hafif sallanir)
    ///   Nane          : dev cay danligi ada (yavasca suzulur)
    ///   Alacakaranlik : aurora (3 dalgali bant) + dev kar kuresi kubbesi
    ///   Gece          : yildizlar + hilal ay (tek mesh, bulut ARKASI) + dev zeplin silueti (yavasca suzulur)
    ///   Sabah         : yok (ogretici)
    /// Cizim: gunes, dev nesneler ve aurora TEK dinamik mesh'te ("Front": kose konumlari her karede CPU'da yazilir, tek
    /// malzeme, bulutlardan SONRA); yildiz + ay ayri tek mesh (StarMoon, bulut arkasi). Yani tum ufuk katmani en cok 2 draw call.
    ///
    /// Gecis SIRALIDIR (capraz solma yok): giden nesne ThemeData gecisinin ilk yarisinda kuculup kadrajin kendi yanina
    /// dogru cekilerek biter, gelen ikinci yarida ayni yandan girip buyur (<see cref="Weight"/>). Girdi, ThemeDirector'in
    /// yay izinden (ThemeMap.Resolve: from/to/blend, SoftSlowHeavy) gelir: yeni karisim kurali, sure ya da zamanlayici yok.
    /// Hareket SwayBody (kutle + yay + sonumleme): suzulme 0,1 Hz, zeta 0,4 (hafif "airy" kutle 0,35); ReducedMotion'da
    /// hepsi dinlenme konumunda. Hepsi kamera konumunun uzerine dunya eksenlerinde yerlesir: derinlik <see cref="Depth"/> m.
    /// </summary>
    public sealed class BiomeBackdrop : System.IDisposable
    {
        /// <summary>Kameradan uzaklik (m). Uzak kirpma 400 oldugundan altinda kalir.</summary>
        public const float Depth = 300f;

        // Sekil boyutlari (m) ve konumlar: x = yari genislik kesri, e = ufuk ustu derece.
        public const float SunRadius = 34f;
        // Telefon dikey kadrajinda (cam 60 derece, ~7 derece asagi bakis): merkez ekran yuksekliginin ~%12-32'sinde,
        // x ekran genisliginin %20-80'inde (yari genislik kesri +-0,6); silueti ekran genisliginin en az %30'u.
        private const float SunX = 0.4f, SunE = 8f;
        private const float TeapotSize = 24f, TeapotX = -0.4f, TeapotE = 12f, TeapotBob = 1.4f;
        private const float BoatSize = 30f, BoatX = -0.45f, BoatE = 8f, BoatRockDegrees = 2.5f;
        private const float GlobeSize = 34f, GlobeX = 0.45f, GlobeE = 10f;
        private const float ZeppelinSize = 14.6f, ZeppelinX = 0.3f, ZeppelinE = 9f, ZeppelinBob = 2f;

        /// <summary>Gecerken nesnenin kadrajin kendi yanina dogru kayma payi (yari genislik kesri).</summary>
        public const float SlideOut = 0.8f;

        // Suzulme: kutle 0,35 (airy), 0,1 Hz, zeta 0,4.
        private const float BobMass = 0.35f;
        private const float BobHz = 0.1f;
        private const float BobZeta = 0.4f;

        private sealed class Item
        {
            public int Biome;
            public DecorKind Kind;
            public float Size;
            public float X;
            public float E;
            public float Bob;     // m
            public float Rock;    // derece
            public SwayBody Sway;
            public Vector3[] Src; // kaynak mesh kose konumlari (yerel)
            public int VStart, VCount;
            public bool Visible;
            public float Scale;           // son uygulanan olcek (m)
            public Vector3 Center;        // son uygulanan merkez (kamera yerel)
            public Bounds SrcBounds;
        }

        private readonly GameObject _root;
        private readonly GameObject _frontGo;
        private readonly Mesh _front;
        private readonly Vector3[] _fv;
        private readonly Item _sun;
        private readonly Item[] _giants = new Item[ThemeData.Count]; // biyom 1..4
        private readonly AuroraBands _aurora;
        private readonly int _auroraStart;
        private readonly StarMoon _starMoon;
        private readonly Camera _cam;
        private bool _frontDirty;
        private bool _auroraVisibleApplied;

        public BiomeBackdrop(Transform parent, Camera cam)
        {
            _cam = cam;
            _root = new GameObject("Backdrop");
            _root.transform.SetParent(parent, false);

            // Birlesik "Front" mesh: gunes + 4 dev + aurora; renk ve ucgenler bir kez, kose konumlari her karede.
            var items = new System.Collections.Generic.List<Item>();
            _sun = MakeItem(DecorKind.SunDisc, 2, SunRadius, SunX, SunE, 0f, 0f, 0.4f);
            _giants[1] = MakeItem(DecorKind.TeapotIsland, 1, TeapotSize, TeapotX, TeapotE, TeapotBob, 0f, 0.1f);
            _giants[2] = MakeItem(DecorKind.PaperBoat, 2, BoatSize, BoatX, BoatE, 0f, BoatRockDegrees, 0.6f);
            _giants[3] = MakeItem(DecorKind.SnowGlobe, 3, GlobeSize, GlobeX, GlobeE, 0f, 0f, 0.8f);
            _giants[4] = MakeItem(DecorKind.Zeppelin, 4, ZeppelinSize, ZeppelinX, ZeppelinE, ZeppelinBob, 0f, 0.3f);
            items.Add(_sun);
            for (int b = 1; b < _giants.Length; b++) items.Add(_giants[b]);

            _aurora = new AuroraBands();
            int total = 0;
            foreach (Item it in items) { it.VStart = total; total += it.VCount; }
            _auroraStart = total;
            total += _aurora.Vertices.Length;

            _fv = new Vector3[total];
            var cols = new Color32[total];
            var tris = new System.Collections.Generic.List<int>();
            // Ucgen sirasi = cizim sirasi (ZWrite kapali): once aurora (en arkada), sonra gunes ve dev nesneler ustte.
            int[] at = _aurora.Triangles;
            for (int i = 0; i < at.Length; i++) tris.Add(_auroraStart + at[i]);
            foreach (Item it in items)
            {
                Mesh src = DecorFactory.GetMesh(it.Kind);
                Color32[] c = src.colors32;
                for (int i = 0; i < it.VCount; i++) cols[it.VStart + i] = c[i];
                int[] t = src.triangles;
                for (int i = 0; i < t.Length; i++) tris.Add(it.VStart + t[i]);
            }
            Color32[] ac = _aurora.Colors;
            for (int i = 0; i < ac.Length; i++) cols[_auroraStart + i] = ac[i];

            _front = new Mesh { name = "BackdropFront" };
            if (total > 65535) _front.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _front.MarkDynamic();
            _front.vertices = _fv;
            _front.colors32 = cols;
            _front.triangles = tris.ToArray();
            _front.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 4000f));

            _frontGo = new GameObject("BackdropFront");
            _frontGo.transform.SetParent(_root.transform, false);
            _frontGo.AddComponent<MeshFilter>().sharedMesh = _front;
            _frontGo.AddComponent<MeshRenderer>().sharedMaterial = DecorFactory.BackdropMaterial(DecorFactory.LayerGiant);
            _frontGo.SetActive(false);

            _starMoon = new StarMoon(_root.transform);
        }

        private Item MakeItem(DecorKind kind, int biome, float size, float x, float e, float bob, float rock, float phase)
        {
            Mesh m = DecorFactory.GetMesh(kind);
            var item = new Item { Biome = biome, Kind = kind, Size = size, X = x, E = e, Bob = bob, Rock = rock, Src = m.vertices, SrcBounds = m.bounds };
            item.VCount = item.Src.Length;
            item.Sway = new SwayBody(BobMass, BobHz, BobZeta, 1f);
            item.Sway.Rest(phase);
            return item;
        }

        public Transform Root { get { return _root.transform; } }

        public AuroraBands Aurora { get { return _aurora; } }

        public StarMoon StarMoon { get { return _starMoon; } }

        /// <summary>Gunes, dev nesneler ve aurora'nin tek cizim nesnesi (test/izleme).</summary>
        public GameObject FrontObject { get { return _frontGo; } }

        /// <summary>Gunes diski gorunur mu / olcegi (olcek = yaricap m; test/izleme).</summary>
        public bool SunVisible { get { return _sun.Visible; } }

        public float SunScale { get { return _sun.Scale; } }

        /// <summary>Gunesin ic dolgu ve dis halka rengi (kose renkleri; test/izleme).</summary>
        public Color32 SunInnerColor { get { return DecorFactory.GetMesh(DecorKind.SunDisc).colors32[_sun.VCount - 1]; } }

        public Color32 SunOuterColor { get { return DecorFactory.GetMesh(DecorKind.SunDisc).colors32[0]; } }

        public Vector3 SunCenter { get { return _sun.Center; } }

        /// <summary>Biyomun uzak dev nesnesi gorunur mu (Sabah: hep false).</summary>
        public bool GiantVisible(int biome)
        {
            return biome > 0 && biome < _giants.Length && _giants[biome] != null && _giants[biome].Visible;
        }

        /// <summary>Dev nesnenin olcegi (boyut, m) ve merkezi (kamera yerel konum).</summary>
        public float GiantScale(int biome) { return _giants[biome].Scale; }

        public Vector3 GiantCenter(int biome) { return _giants[biome].Center; }

        /// <summary>Dev nesnenin dunya sinir kutusu (kaynak mesh siniri x olcek; test/izleme).</summary>
        public Bounds GiantWorldBounds(int biome) { return WorldBounds(_giants[biome]); }

        public Bounds SunWorldBounds() { return WorldBounds(_sun); }

        private Bounds WorldBounds(Item it)
        {
            Vector3 c = _root.transform.TransformPoint(it.Center + new Vector3(it.SrcBounds.center.x * it.Scale, it.SrcBounds.center.y * it.Scale, 0f));
            return new Bounds(c, new Vector3(it.SrcBounds.size.x * it.Scale, it.SrcBounds.size.y * it.Scale, 1f));
        }

        /// <summary>Dev nesnenin dinlenmeden sapmasi (m, test/izleme).</summary>
        public float GiantBobOffset(int biome)
        {
            Item g = _giants[biome];
            return g.Sway.Normalized * g.Bob;
        }

        /// <summary>
        /// Sirali gecis agirligi: giden biyomun nesnesi blend 0,5'e dek kuculup cekilerek biter; gelen, blend 0,5'ten sonra
        /// belirir (capraz solma yok: ayni noktada iki nesne ust uste binmez). blend zaten ThemeDirector'in yay izinden
        /// (SoftSlowHeavy) gelir; burada sure ya da zamanlayici yok, yalniz bu yay durumunun egrisi var.
        /// </summary>
        public static float Weight(int biome, int from, int to, float blend)
        {
            blend = Mathf.Clamp01(blend);
            if (biome == from) return Mathf.Clamp01(1f - 2f * blend);
            if (biome == to) return Mathf.Clamp01(2f * blend - 1f);
            return 0f;
        }

        /// <summary>from/to/blend: tema yolu (ThemeMap.Resolve).</summary>
        public void Tick(float dt, int from, int to, float blend, bool reducedMotion)
        {
            Camera cam = _cam != null ? _cam : Camera.main;
            if (cam == null) return;
            blend = Mathf.Clamp01(blend);

            _root.transform.position = cam.transform.position;
            float halfH = Depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * Mathf.Clamp(cam.aspect, 0.4f, 2.4f);

            PlaceItem(_sun, dt, Weight(_sun.Biome, from, to, blend), halfW, reducedMotion);
            for (int b = 1; b < _giants.Length; b++)
                PlaceItem(_giants[b], dt, Weight(b, from, to, blend), halfW, reducedMotion);

            float aw = Weight(3, from, to, blend);
            _aurora.Tick(dt, reducedMotion, aw, Depth, halfW);
            bool auroraVisible = _aurora.VisibleBands > 0;
            if (auroraVisible || _auroraVisibleApplied)
            {
                Vector3[] av = _aurora.Vertices;
                if (auroraVisible) System.Array.Copy(av, 0, _fv, _auroraStart, av.Length);
                else for (int i = 0; i < av.Length; i++) _fv[_auroraStart + i] = Vector3.zero;
                _auroraVisibleApplied = auroraVisible;
                _frontDirty = true;
            }

            _starMoon.Tick(Weight(4, from, to, blend), Depth, halfW);

            bool any = _sun.Visible || _auroraVisibleApplied;
            for (int b = 1; b < _giants.Length && !any; b++) any = _giants[b] != null && _giants[b].Visible;
            if (_frontGo.activeSelf != any) _frontGo.SetActive(any);
            if (_frontDirty && any)
            {
                _front.SetVertices(_fv);
                _frontDirty = false;
            }
        }

        private void PlaceItem(Item it, float dt, float weight, float halfW, bool reducedMotion)
        {
            bool visible = weight > 0.01f;
            if (!visible)
            {
                if (it.Visible)
                {
                    it.Visible = false;
                    it.Scale = 0f;
                    for (int i = 0; i < it.VCount; i++) _fv[it.VStart + i] = Vector3.zero;
                    _frontDirty = true;
                }
                return;
            }
            it.Visible = true;

            it.Sway.Step(dt, reducedMotion);
            float s = it.Sway.Normalized;
            float slide = Mathf.Sign(it.X) * (1f - weight) * SlideOut * halfW; // giden yana cekilir, gelen yanindan girer
            Vector3 center = new Vector3(it.X * halfW + slide, Depth * Mathf.Tan(it.E * Mathf.Deg2Rad) + s * it.Bob, Depth);
            float k = it.Size * weight;
            Quaternion rot = Quaternion.Euler(0f, 0f, s * it.Rock);
            it.Scale = k;
            it.Center = center;
            for (int i = 0; i < it.VCount; i++)
            {
                Vector3 v = it.Src[i];
                _fv[it.VStart + i] = center + rot * new Vector3(v.x * k, v.y * k, 0f);
            }
            _frontDirty = true;
        }

        public void Dispose()
        {
            _aurora.Dispose();
            _starMoon.Dispose();
            SkyUtil.Kill(_front);
            if (_root != null) SkyUtil.Kill(_root);
        }
    }
}
