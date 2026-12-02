using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Vagon (yuksek rota) gorseli. Yerel koken: serit ortasi, yol yuzeyi y = 0, vagonun
    /// on yuzu z = 0; vagon +z yonunde uzunlugu kadar uzanir (ObstacleFactory ile ayni sozlesme). Olculer tum biyomlarda
    /// ayni: genislik 3,4 m (WorldLayout.ObstacleWidth), ust yuz DeckTopY = 2,5 m, rampa 6 m.
    ///
    /// Mesh: (biyom, uzunluk, rampa bayraklari) basina TEK paylasilan mesh (onbellekli, havuzdaki tum vagonlar ayni mesh'i
    /// kullanir). Uzunluk olcekle DEGIL modulle verilir: on rampa (6 m) + n x 6 m guverte modulu (+ kalan kisa modul,
    /// gercek metre; vagon ZEnd'de biter, GroundField ile birebir) + (varsa) arka rampa. Her mesh &lt;= 300 kose, her modul
    /// ve rampa &lt;= 120 kose (dinamik toplu cizime uygun: tek renderer, tek malzeme).
    ///
    /// Malzeme: TEK PASS (DecorFactory.WorldDecorMaterial = Bendrunner/PixelToonPlain); WorldOutlined 2 pass YASAK.
    /// Kontur yok: okunabilirlik renkten gelir. UST YUZ (TopColorFor) HICBIR yol rengiyle ayni degil: yolun kendi ailesi (krem/pembe/kenar
    /// ve +-%8 turevleri) ust yuzun +-%8 araligini zaten dolduruyor, bu yuzden ust yuz biyom yolundan bagimsiz ayri ton:
    /// ThemeData(Nane).IslandGrass x 1,08 (ada cimi dili: "basilir"), biyom isigina gore koyulasir (BiomeShade), her yol rengine karsi dE >= 15 (CIE76; testli).
    /// Rampa yuzeyi ust yuzun %86'si (okunur egim), rampa tabaninda 0,3 m ObstacleLavender bant (kenar anlami), rampa ucunda yolda 2 nokta (ust yuz rengi).
    /// YAN ve ON/ARKA yuz engel ailesi (ObstacleLavender, alt bant ObstacleDark) = carpilir. Nane derisinde ust yuzun
    /// kenarinda 0,40 m ObstacleDark seridi, korkuluk YOK (korkuluk kenari gizler). Renkler yalniz Palette/ThemeData.
    ///
    /// Deriler (MVP): Sabah = seker vagon (yuvarlak kutu, yan yuzde tekerlek diskleri), Nane = kayik (ustten dar govde,
    /// duz guverte). Alacakaranlik/Gun batimi/Gece Nane derisini kullanir (ust yuz rengi tum biyomlarda ayni).
    /// Rampa uzerinde tahta derzleri (rampa renginin %92'si).
    /// </summary>
    public static class WagonFactory
    {
        public enum Skin
        {
            /// <summary>Sabah: seker vagon.</summary>
            Candy = 0,

            /// <summary>Nane (ve MVP'de 3-5. biyomlar): kayik.</summary>
            Boat = 1
        }

        public const float Width = WorldLayout.ObstacleWidth;
        public const float HalfWidth = Width * 0.5f;
        public const float TopY = PassabilityTuning.DeckTopY;
        public const float RampLength = PassabilityTuning.DeckRampMeters;

        /// <summary>Guverte modulu uzunlugu (m): vagon uzunlugu = rampa + n x ModuleLength (+ kalan kisa modul).</summary>
        public const float ModuleLength = 6f;

        /// <summary>Yer tutucu / varsayilan uzunluk (ogretici: 6 m rampa + 18 m guverte).</summary>
        public const float DefaultLength = 24f;

        /// <summary>Tasarim sinirlari: mesh (rampa dahil) en cok 300 kose, modul ve rampa en cok 120 kose.</summary>
        public const int MaxMeshVertices = 300;
        public const int MaxModuleVertices = 120;

        /// <summary>
        /// Ust yuz kenar seridi genisligi (m; Nane derisi). Tasarimda 0,1 m; olcum: orta mesafede telefonda 1 pikselin altinda
        /// kaliyordu. 0,25 m yan yuzu telefonda y=520'de 33 px, 0,35 m tam 36 px verdi (pay 0); serit yan yuzle ayni koyu ailede
        /// okunur, 0,40 m ile toplam >= 38 px (hedef >= 36, pay >= 2 px).
        /// </summary>
        public const float EdgeStripWidth = 0.40f;

        /// <summary>Ust yuz renginin alindigi tema: Nane (ThemeData.At(1), "Nane ogle"); ThemeData sirasi testle dogrulanir.</summary>
        public const int TopBaseBiome = 1;

        /// <summary>Ust yuz taban rengi: Nane IslandGrass x 1,08 (200, 248, 179): Nane'nin ust yuzu; Sabah'inki mavi kanalda %3 koyulasmis (BiomeBlue[0]).</summary>
        public static Color32 TopBase { get { return RoadPalette.Scale(ThemeData.At(TopBaseBiome).IslandGrass, 1.08f); } }

        /// <summary>
        /// Biyom isigina gore ust yuz carpani (TopBase x): Sabah 1 (mavi kanal 0,97), Nane 1, Gun batimi 0,92, Alacakaranlik 0,86, Gece 0,80. Tum biyomlarda ayni
        /// RGB ekranin en parlak yuzeyi oluyordu (gercek ada cimleri cok daha koyu); koyu biyomlarda ust yuz koyulasir.
        /// </summary>
        public static readonly float[] BiomeShade = { 1.00f, 1.00f, 0.92f, 0.86f, 0.80f };

        /// <summary>
        /// Koyu biyomlarda yalniz mavi kanal ek carpan (zeytine/sariya kayar): lime'i salt koyultmak RGB'yi adacayi (Accent #7FB48F) bolgesine
        /// (uzaklik &lt;= 30) sokuyordu; telefon karelerinde Alacakaranlik kareleri %8,96 adacayi payi verdi (sinir %6). Nane degismez. Sabah: mavi kanal 0,97 (#C8F8B3 -> #C8F8AE, goz farki yok); gerekce: renkli uzak yolun
        /// nane bandi (#BCF2C9) ile ust yuz/rampa dE 14,4/14,5 idi (< 15); 0,97 ile 16,9/16,0 (WagonRoadTintTests).
        /// </summary>
        public static readonly float[] BiomeBlue = { 0.97f, 1.00f, 0.90f, 0.85f, 0.85f };

        /// <summary>Biyomun ust yuz (guverte) rengi: her yol rengine karsi dE >= 15 (testli), adacayi (Accent) payina girmez.</summary>
        public static Color32 TopColorFor(int biome)
        {
            int i = ((biome % BiomeShade.Length) + BiomeShade.Length) % BiomeShade.Length;
            Color32 c = TopBase;
            float k = BiomeShade[i];
            return new Color32(Channel(c.r, k), Channel(c.g, k), Channel(c.b, k * BiomeBlue[i]), 255);
        }

        private static byte Channel(byte v, float f)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v * f), 0, 255);
        }

        /// <summary>Rampa yuzeyi: ust yuzun %86'si (rampa ile guverte ayri okunur; ust-rampa dE >= 10).</summary>
        public const float RampShade = 0.86f;
        public static Color32 RampColorFor(int biome) { return RoadPalette.Scale(TopColorFor(biome), RampShade); }

        /// <summary>Rampa tabani bandi kalinligi (m), tum genislik boyunca ObstacleLavender.</summary>
        public const float RampBandLength = 0.3f;

        private const float SeamHalf = 0.06f;
        private const float OnTop = 0.012f;

        private static readonly Dictionary<int, Mesh> Meshes = new Dictionary<int, Mesh>();

        /// <summary>Vagonlarin render kuyrugu (Geometry + 1): vagonlar ardisik cizilir ve tek toplu cizime girer (olcum: 3 vagon +1 draw call; ortak kuyrukta +1..+2).</summary>
        public const int RenderQueue = 2001;

        private static Material _material;

        /// <summary>
        /// Tek pass malzeme (PixelToonPlain; WorldDecor'un kopyasi, yalniz render kuyrugu 2001: yeni shader yok). Tum vagonlar bu
        /// tek malzemeyi paylasir.
        /// </summary>
        public static Material Material
        {
            get
            {
                if (_material == null)
                {
                    _material = new Material(DecorFactory.WorldDecorMaterial) { name = "WorldWagon" };
                    _material.renderQueue = RenderQueue;
                }
                return _material;
            }
        }

        public static Skin SkinOf(int biome)
        {
            return biome == 0 ? Skin.Candy : Skin.Boat;
        }

        /// <summary>Rampa bayraklarinin on rampa uzunlugu: RampFront varsa DeckRampMeters, yoksa 0.</summary>
        public static float FrontRamp(byte flags)
        {
            return (flags & ObstacleFlags.RampFront) != 0 ? RampLength : 0f;
        }

        public static float BackRamp(byte flags)
        {
            return (flags & ObstacleFlags.RampBack) != 0 ? RampLength : 0f;
        }

        /// <summary>Vagonun paylasilan mesh'i (onbellekli). Uzunluk santimetreye yuvarlanir; rampalar sigmazsa guverte 0.</summary>
        public static Mesh GetMesh(int biome, float length, byte flags)
        {
            biome = Wrap(biome);
            int lengthCm = Mathf.Clamp(Mathf.RoundToInt(length * 100f), 1, 8191);
            int key = (((biome << 2) | FlagBits(flags)) << 13) | lengthCm;
            Mesh mesh;
            if (Meshes.TryGetValue(key, out mesh) && mesh != null) return mesh;
            mesh = Build(biome, lengthCm / 100f, flags);
            Meshes[key] = mesh;
            return mesh;
        }

        /// <summary>Kosu icinde ilk gorunumde mesh kurma (GC) olmasin: kalip kutuphanesindeki her vagon (uzunluk, bayrak) x 5 biyom.</summary>
        public static void Warm()
        {
            Phrase[] all = PatternLibrary.All;
            for (int p = 0; p < all.Length; p++)
            {
                IReadOnlyList<PhraseItem> items = all[p].Items;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Kind != ObstacleKind.Wagon) continue;
                    for (int b = 0; b < ZoneRules.BiomeCount; b++) GetMesh(b, items[i].Depth, items[i].Flags);
                }
            }
        }

        /// <summary>Onbellekteki mesh sayisi (test/izleme).</summary>
        public static int CachedMeshCount { get { return Meshes.Count; } }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Onbellegi bosaltir (yalniz test: Warm'in gercekten kurdugunu olcmek icin; yayin derlemesinde yok).</summary>
        public static void ResetCacheForTests()
        {
            foreach (KeyValuePair<int, Mesh> kv in Meshes)
            {
                if (kv.Value == null) continue;
                if (Application.isPlaying) Object.Destroy(kv.Value); else Object.DestroyImmediate(kv.Value);
            }
            Meshes.Clear();
        }
#endif

        /// <summary>Tek 6 m'lik guverte modulunun kose sayisi (tekerlekli/derzli en buyuk modul; tasarim: &lt;= 120).</summary>
        public static int ModuleVertexCount(int biome)
        {
            MeshKit kit = new MeshKit();
            AddModule(kit, ProfileFor(Wrap(biome)), 0f, ModuleLength, true);
            return kit.VertexCount;
        }

        /// <summary>On rampa parcasinin (yan yuzler, krem nokta ve derzler dahil) kose sayisi (tasarim: &lt;= 120).</summary>
        public static int RampVertexCount(int biome)
        {
            MeshKit kit = new MeshKit();
            AddRamp(kit, ProfileFor(Wrap(biome)), 0f, 0f, TopY, true);
            return kit.VertexCount;
        }

        private static int FlagBits(byte flags)
        {
            return ((flags & ObstacleFlags.RampFront) != 0 ? 1 : 0) | ((flags & ObstacleFlags.RampBack) != 0 ? 2 : 0);
        }

        private static int Wrap(int biome)
        {
            int n = ZoneRules.BiomeCount;
            return ((biome % n) + n) % n;
        }

        // ------------------------------------------------------------------ kesit

        // Yari kesit (x >= 0), ust ortadan disa ve asagi. Her parca bir renk; ilk parca ust yuz (merkezden baslar, aynalanir).
        private struct Seg
        {
            public float X0, Y0, X1, Y1;
            public Color32 Color;
            public bool Top; // ust yuz ailesi (rampada %90'a koyulasir)

            public Seg(float x0, float y0, float x1, float y1, Color32 color, bool top = false)
            {
                X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Color = color; Top = top;
            }
        }

        private sealed class Profile
        {
            public Seg[] Segs;
            public int SideStart;      // ust yuzden sonra asagi sarkan ilk parca
            public float BandTop;      // rampa yanlarinda bu yukseklikten asagisi alt bant (koyu)
            public float FlatHalf;     // ust yuz duz bolumunun yari genisligi (derzler bu genislikte)
            public Color32 Seam;       // ust yuz derz rengi (ust yuz -%8)
            public Color32 RampSeam;   // rampa derz rengi (rampa -%8)
            public Color32 Dot;        // rampa ucu noktalari: ust yuz rengi (yola karsi dE >= 15)
            public bool Wheels;        // yan yuzlerde tekerlek diskleri (Sabah)
            public Color32 WheelColor;
        }

        private static Profile ProfileFor(int biome)
        {
            ThemeData t = ThemeData.At(biome);
            Color32 lav = Palette.ObstacleLavender;
            Color32 dark = Palette.ObstacleDark;
            Color32 cream = TopColorFor(biome); // (eski ad) ust yuz rengi
            Profile p = new Profile();
            p.Seam = RoadPalette.Scale(cream, 0.92f);
            p.RampSeam = RoadPalette.Scale(RampColorFor(biome), 0.92f);
            p.Dot = cream;
            if (SkinOf(biome) == Skin.Candy)
            {
                // Yuvarlak kutu: ust duz + iki pah (ikincisi yan renginde) + yan + alt bant.
                p.Segs = new[]
                {
                    new Seg(0f, TopY, 1.05f, TopY, cream, true),
                    new Seg(1.05f, TopY, 1.40f, TopY - 0.10f, RoadPalette.Scale(cream, 0.96f), true),
                    new Seg(1.40f, TopY - 0.10f, HalfWidth, TopY - 0.50f, lav),
                    new Seg(HalfWidth, TopY - 0.50f, HalfWidth, 0.35f, lav),
                    new Seg(HalfWidth, 0.35f, HalfWidth, 0f, dark)
                };
                p.SideStart = 3;
                p.BandTop = 0.35f;
                p.FlatHalf = 1.05f;
                p.Wheels = true;
                p.WheelColor = dark;
            }
            else
            {
                // Kayik: duz guverte, kenarda 0,1 m koyu serit (korkuluk yok), ustten dar govde, alt bant koyu.
                p.Segs = new[]
                {
                    new Seg(0f, TopY, HalfWidth - EdgeStripWidth, TopY, cream, true),
                    new Seg(HalfWidth - EdgeStripWidth, TopY, HalfWidth, TopY, dark),
                    new Seg(HalfWidth, TopY, HalfWidth, 0.25f, lav),
                    new Seg(HalfWidth, 0.25f, 1.50f, 0.10f, dark)
                };
                p.SideStart = 2;
                p.BandTop = 0.25f;
                p.FlatHalf = HalfWidth - EdgeStripWidth;
                p.Wheels = false;
            }
            return p;
        }

        // ------------------------------------------------------------------ mesh

        private static Mesh Build(int biome, float length, byte flags)
        {
            Profile p = ProfileFor(biome);
            float front = FrontRamp(flags);
            float back = BackRamp(flags);
            float deck = Mathf.Max(0f, length - front - back);
            MeshKit kit = new MeshKit();

            if (front > 0f) AddRamp(kit, p, 0f, 0f, TopY, true);
            else AddCap(kit, p, 0f, -1f);

            // Guverte: 6 m'lik moduller + kalan kisa modul; derz her modul sinirinda (rampa-guverte sinirinda da).
            int modules = Mathf.CeilToInt(deck / ModuleLength - 1e-4f);
            for (int k = 0; k < modules; k++)
            {
                float za = front + k * ModuleLength;
                float zb = Mathf.Min(front + (k + 1) * ModuleLength, front + deck);
                AddModule(kit, p, za, zb, k % 3 == 0);
            }
            if (front > 0f && deck > 0f) AddSeam(kit, p, front, TopY);
            for (int k = 1; k < modules; k++) AddSeam(kit, p, front + k * ModuleLength, TopY);

            if (back > 0f) AddRamp(kit, p, front + deck, TopY, 0f, false);
            else AddCap(kit, p, length, 1f);

            Mesh mesh = kit.ToMesh("Wagon_B" + biome + "_" + Mathf.RoundToInt(length * 100f) + "_f" + FlagBits(flags));
            return mesh;
        }

        // Guverte modulu [za, zb]: kesit boyunca uzatilmis yuzler (ust duz tek dortgen, yanlar iki yanda).
        private static void AddModule(MeshKit kit, Profile p, float za, float zb, bool wheels)
        {
            for (int s = 0; s < p.Segs.Length; s++)
            {
                Seg g = p.Segs[s];
                if (s == 0)
                {
                    kit.FlatQuad(new Vector3(-g.X1, g.Y1, za), new Vector3(g.X1, g.Y1, za), new Vector3(g.X1, g.Y1, zb),
                        new Vector3(-g.X1, g.Y1, zb), Vector3.up, g.Color);
                    continue;
                }
                Vector3 n = SectionNormal(g);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x0 = side * g.X0, x1 = side * g.X1;
                    if (Mathf.Approximately(g.Y0, g.Y1) && Mathf.Approximately(g.X0, g.X1)) continue; // sifir uzunluklu parca
                    Vector3 nn = new Vector3(side * n.x, n.y, 0f);
                    kit.FlatQuad(new Vector3(x0, g.Y0, za), new Vector3(x1, g.Y1, za), new Vector3(x1, g.Y1, zb),
                        new Vector3(x0, g.Y0, zb), nn, g.Color);
                }
            }
            if (p.Wheels && wheels) AddWheels(kit, p, 0.5f * (za + zb));
        }

        // Sag yan icin disa bakan kesit normali (x, y); sol yan icin x aynalanir.
        private static Vector3 SectionNormal(Seg g)
        {
            Vector2 d = new Vector2(g.X1 - g.X0, g.Y1 - g.Y0);
            Vector2 n = new Vector2(-d.y, d.x).normalized;
            return new Vector3(n.x, n.y, 0f);
        }

        // Yan yuzlerde tekerlek diski: altigen (iki yamuk = 8 kose), yan renginden koyu.
        private static void AddWheels(MeshKit kit, Profile p, float z)
        {
            const float r = 0.38f, cy = 0.78f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (HalfWidth + OnTop);
                Vector3 normal = new Vector3(side, 0f, 0f);
                Vector3[] pts = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    float a = Mathf.PI * 2f * i / 6f;
                    pts[i] = new Vector3(x, cy + Mathf.Sin(a) * r, z + Mathf.Cos(a) * r);
                }
                kit.FlatQuad(pts[0], pts[1], pts[2], pts[3], normal, p.WheelColor);
                kit.FlatQuad(pts[3], pts[4], pts[5], pts[0], normal, p.WheelColor);
            }
        }

        // Ust yuzde modul derzi: ust duz bolumde yatay serit (yol rengi -%8; hiz okumasi).
        private static void AddSeam(MeshKit kit, Profile p, float z, float y)
        {
            kit.FlatQuad(new Vector3(-p.FlatHalf, y + OnTop, z - SeamHalf), new Vector3(p.FlatHalf, y + OnTop, z - SeamHalf),
                new Vector3(p.FlatHalf, y + OnTop, z + SeamHalf), new Vector3(-p.FlatHalf, y + OnTop, z + SeamHalf), Vector3.up, p.Seam);
        }

        // Uc yuz (rampasiz uc: dusulen ya da carpilan yuz): kesit bantlari, engel ailesi renkleri. dir +1: arka (z yonu), -1: on.
        private static void AddCap(MeshKit kit, Profile p, float z, float dir)
        {
            Vector3 normal = new Vector3(0f, 0f, dir);
            for (int s = 1; s < p.Segs.Length; s++)
            {
                Seg g = p.Segs[s];
                if (Mathf.Approximately(g.Y0, g.Y1)) continue; // yatay parca (kenar seridi) bant olusturmaz
                // Uc yuz hep engel ailesi: ust pah bandi (yol rengi) bile lavanta (cilpak yuz basilmaz).
                Color32 col = s < p.SideStart ? Palette.ObstacleLavender : g.Color;
                kit.FlatQuad(new Vector3(-g.X0, g.Y0, z), new Vector3(g.X0, g.Y0, z), new Vector3(g.X1, g.Y1, z), new Vector3(-g.X1, g.Y1, z),
                    normal, col);
            }
        }

        // Rampa: z0'dan z0 + 6'ya; yukseklik hA -> hB (on: 0 -> TopY, arka: TopY -> 0). Yuzey = kesitin ust parcalari egik taranir,
        // ust yuz ailesi %90'a koyu (RampColor); yer ucunda 0,3 m ObstacleLavender bant (tum genislik); yanlar uceken ucgen
        // (engel ailesi, alt bant koyu); on rampada yolda 2 lavanta nokta ve rampa uzerinde tahta derzleri.
        private static void AddRamp(MeshKit kit, Profile p, float z0, float hA, float hB, bool front)
        {
            float z1 = z0 + RampLength;
            float band = RampBandLength;
            // Yer ucu (on rampada z0, arka rampada z1) bandi; geri kalan rampa yuzeyi.
            if (front)
            {
                SweepTop(kit, p, z0, hA, hB, z0, z0 + band, true);
                SweepTop(kit, p, z0, hA, hB, z0 + band, z1, false);
            }
            else
            {
                SweepTop(kit, p, z0, hA, hB, z0, z1 - band, false);
                SweepTop(kit, p, z0, hA, hB, z1 - band, z1, true);
            }

            // Yanlar: uceken ucgenler (koyu alt bant + yan renginde ust).
            Seg sideSeg = p.Segs[p.SideStart];
            float ys = sideSeg.Y0;
            float tA = Mathf.Clamp01((TopY - ys) / TopY);
            float tB = Mathf.Clamp01((TopY - ys + p.BandTop) / TopY);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * HalfWidth;
                Vector3 nrm = new Vector3(side, 0f, 0f);
                kit.FlatQuad(new Vector3(x, 0f, RampZ(z0, front, tA)), new Vector3(x, p.BandTop, RampZ(z0, front, tB)),
                    new Vector3(x, p.BandTop, RampZ(z0, front, 1f)), new Vector3(x, 0f, RampZ(z0, front, 1f)), nrm, Palette.ObstacleDark);
                kit.FlatQuad(new Vector3(x, p.BandTop, RampZ(z0, front, tB)), new Vector3(x, ys, RampZ(z0, front, 1f)),
                    new Vector3(x, p.BandTop, RampZ(z0, front, 1f)), new Vector3(x, p.BandTop, RampZ(z0, front, 1f)), nrm, Palette.ObstacleLavender);
            }

            // Tahta derzleri (rampa boyunca 3 serit; egik yuzeye yatik; rampa renginin %92'si).
            for (int k = 1; k <= 3; k++)
            {
                float t = k * 0.25f;
                float zc = RampZ(z0, front, t);
                float za = zc - SeamHalf, zb = zc + SeamHalf;
                float ha = Mathf.Lerp(hA, hB, (za - z0) / RampLength) + OnTop;
                float hb = Mathf.Lerp(hA, hB, (zb - z0) / RampLength) + OnTop;
                Vector3 a = new Vector3(-p.FlatHalf, ha, za), b = new Vector3(p.FlatHalf, ha, za);
                Vector3 c = new Vector3(p.FlatHalf, hb, zb), d = new Vector3(-p.FlatHalf, hb, zb);
                kit.FlatQuad(a, b, c, d, UpNormal(a, b, d), p.RampSeam);
            }

            // Rampa ucu: yolda 2 nokta, ust yuz renginde (lavanta = carpilir dili, Gece'de golge gibi duruyordu; krem yol seridiyle ayni RGB'ydi; cap 1,2 m).
            if (front)
            {
                AddDot(kit, p.Dot, z0 - 1.6f);
                AddDot(kit, p.Dot, z0 - 3.2f);
            }
        }

        // Rampa yuzeyi [za, zb] araligi: kesitin ust parcalari (ust duz, pahlar) egik taranir. band: tum parcalar ObstacleLavender.
        private static void SweepTop(MeshKit kit, Profile p, float z0, float hA, float hB, float za, float zb, bool band)
        {
            float ha = Mathf.Lerp(hA, hB, (za - z0) / RampLength);
            float hb = Mathf.Lerp(hA, hB, (zb - z0) / RampLength);
            for (int s = 0; s < p.SideStart; s++)
            {
                Seg g = p.Segs[s];
                Color32 col = band ? Palette.ObstacleLavender : (g.Top ? RoadPalette.Scale(g.Color, RampShade) : g.Color);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (s == 0 && side == 1) continue; // ust duz tek dortgen (merkezden aynali)
                    float xa = s == 0 ? -g.X1 : side * g.X0;
                    float xb = s == 0 ? g.X1 : side * g.X1;
                    Vector3 a = new Vector3(xa, g.Y0 - TopY + ha, za);
                    Vector3 b = new Vector3(xb, g.Y1 - TopY + ha, za);
                    Vector3 c = new Vector3(xb, g.Y1 - TopY + hb, zb);
                    Vector3 d = new Vector3(xa, g.Y0 - TopY + hb, zb);
                    kit.FlatQuad(a, b, c, d, UpNormal(a, b, d), col);
                }
            }
        }

        // Rampa boyunca t (0..1, 1 = guverte ucu) -> z.
        private static float RampZ(float z0, bool front, float t)
        {
            return front ? z0 + t * RampLength : z0 + (1f - t) * RampLength;
        }

        private static Vector3 UpNormal(Vector3 a, Vector3 b, Vector3 d)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            return n.y < 0f ? -n : n;
        }

        // Yere yatik altigen nokta (iki yamuk = 8 kose; x yaricap 0,6 m = cap 1,2 m), z'de uzatilmis (kameradan basik gorunur).
        private static void AddDot(MeshKit kit, Color32 color, float z)
        {
            Vector3[] pts = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI * 2f * i / 6f;
                pts[i] = new Vector3(Mathf.Cos(a) * 0.6f, 0.02f, z + Mathf.Sin(a) * 0.55f);
            }
            kit.FlatQuad(pts[0], pts[1], pts[2], pts[3], Vector3.up, color);
            kit.FlatQuad(pts[3], pts[4], pts[5], pts[0], Vector3.up, color);
        }
    }
}
