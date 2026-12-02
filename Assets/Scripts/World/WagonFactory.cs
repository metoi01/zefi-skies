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
    /// Siluet her biyomda gercek bir vagon: uzun kutu govde (boyali yan panel, yatay kusak, pencere sirasi, koyu esik), altta iki
    /// boji (her yanda iki sekizgen tekerlek + kiris; statik), iceride koyu alt sasi perdesi, rampasiz uclarda tampon, kavrama ve
    /// merdiven. Onde tahta yukleme rampasi (yanlarda koyu kiris, ustte tahta derzleri, ucta lavanta basamak bandi).
    ///
    /// Mesh: (biyom, uzunluk, rampa bayraklari) basina TEK paylasilan mesh (onbellekli, havuzdaki tum vagonlar ayni mesh'i
    /// kullanir). Uzunluk olcekle DEGIL modulle verilir: on rampa (6 m) + n x 6 m guverte modulu (+ kalan kisa modul,
    /// gercek metre; vagon ZEnd'de biter, GroundField ile birebir) + (varsa) arka rampa. Her mesh &lt;= 450 kose, her modul
    /// ve rampa &lt;= 120 kose (dinamik toplu cizime uygun: tek renderer, tek malzeme).
    ///
    /// Malzeme: TEK PASS (DecorFactory.WorldDecorMaterial = Bendrunner/PixelToonPlain); WorldOutlined 2 pass YASAK.
    /// Kontur yok: okunabilirlik renkten gelir. UST YUZ (TopColorFor) HICBIR yol rengiyle ayni degil: yolun kendi ailesi (krem/pembe/kenar
    /// ve +-%8 turevleri) ust yuzun +-%8 araligini zaten dolduruyor, bu yuzden ust yuz biyom yolundan bagimsiz ayri ton:
    /// ThemeData(Nane).IslandGrass x 1,08 (ada cimi dili: "basilir"), biyom isigina gore koyulasir (BiomeShade), her yol rengine karsi dE >= 15 (CIE76; testli).
    /// Rampa yuzeyi ust yuzun %86'si (okunur egim), rampa tabaninda 0,3 m ObstacleLavender bant (basamak), rampa ucunda yolda 2 nokta (ust yuz rengi).
    /// Ust yuzun iki kenarinda 0,40 m ObstacleDark seridi, korkuluk YOK (korkuluk kenari gizler). YAN ve UC yuzler biyom boyasi
    /// (LiveryFor: Sabah ahududu, Nane koyu nane, Gun batimi ahsap, Alacakaranlik buz mavisi, Gece lacivert) = carpilir; esik ve
    /// tekerlekler engel ailesinin koyu tonlari. Renkler yalniz Palette/ThemeData.
    /// </summary>
    public static class WagonFactory
    {
        public const float Width = WorldLayout.ObstacleWidth;
        public const float HalfWidth = Width * 0.5f;
        public const float TopY = PassabilityTuning.DeckTopY;
        public const float RampLength = PassabilityTuning.DeckRampMeters;

        /// <summary>Guverte modulu uzunlugu (m): vagon uzunlugu = rampa + n x ModuleLength (+ kalan kisa modul).</summary>
        public const float ModuleLength = 6f;

        /// <summary>Yer tutucu / varsayilan uzunluk (ogretici: 6 m rampa + 18 m guverte).</summary>
        public const float DefaultLength = 24f;

        /// <summary>
        /// Tasarim sinirlari: mesh (rampa, boji ve uclar dahil) en cok 450 kose, modul ve rampa en cok 120 kose. 300'den 450'ye:
        /// vagon siluetinin bojileri (8 tekerlek) ve uc ayrintilari (tampon, merdiven) vagon basina bir kez eklenir; olcum en buyuk 30 m.
        /// </summary>
        public const int MaxMeshVertices = 450;
        public const int MaxModuleVertices = 120;

        /// <summary>
        /// Ust yuz kenar seridi genisligi (m; tum biyomlar). Tasarimda 0,1 m; olcum: orta mesafede telefonda 1 pikselin altinda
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

        /// <summary>Rampa tabani (basamak) bandi kalinligi (m), tum genislik boyunca ObstacleLavender.</summary>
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

        /// <summary>Tek 6 m'lik guverte modulunun kose sayisi (ust yuz, kenar seritleri, pencereler; tasarim: &lt;= 120).</summary>
        public static int ModuleVertexCount(int biome)
        {
            MeshKit kit = new MeshKit();
            AddModule(kit, PartsFor(Wrap(biome)), 0f, ModuleLength);
            return kit.VertexCount;
        }

        /// <summary>On rampa parcasinin (yan yuzler, krem nokta ve derzler dahil) kose sayisi (tasarim: &lt;= 120).</summary>
        public static int RampVertexCount(int biome)
        {
            MeshKit kit = new MeshKit();
            AddRamp(kit, PartsFor(Wrap(biome)), 0f, 0f, TopY, true);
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

        // ------------------------------------------------------------------ boya (biyom basina)

        /// <summary>
        /// Biyomun vagon boyasi: govde yan/uc paneli, kusak (yatay panel seridi), pencere ve (ahsap vagonda) tahta derzleri.
        /// Siluet tum biyomlarda ayni (uzun kutu govde, boji tekerlekleri, pencere sirasi, tampon); yalniz renk ve malzeme ipucu degisir.
        /// Renkler Palette/ThemeData'dan.
        /// </summary>
        public struct Livery
        {
            public Color32 Body;
            public Color32 Trim;
            public Color32 Window;
            public bool Planks;
        }

        public static Livery LiveryFor(int biome)
        {
            switch (Wrap(biome))
            {
                case 0: // Sabah: seker vagon, ahududu govde, krem kusak
                    return new Livery { Body = Palette.WagonCandy, Trim = Palette.RoadCream, Window = Palette.Shadow };
                case 1: // Nane: koyu nane govde, krem kusak
                    return new Livery { Body = Palette.WagonMint, Trim = ThemeData.At(1).RoadCream, Window = Palette.Shadow };
                case 2: // Gun batimi: acik ahsap vagon, tahta derzleri
                    return new Livery { Body = Palette.WagonWood, Trim = ThemeData.At(2).RoadCream, Window = Palette.Shadow, Planks = true };
                case 3: // Alacakaranlik: buz vagon, acik mavi govde, parlak kristal paneller
                    return new Livery { Body = Palette.WagonIce, Trim = ThemeData.At(4).RoadCream, Window = Palette.CloudLight };
                default: // Gece: lacivert yildiz vagon, yanan pencereler
                    return new Livery { Body = Palette.WagonNavy, Trim = ThemeData.At(4).RoadPink, Window = Palette.CoinLight };
            }
        }

        // ------------------------------------------------------------------ olculer (m; yerel, serit ortasi x = 0)

        /// <summary>Govde yan panelinin alt kenari (altinda koyu esik bandi, onun altinda tekerlekler).</summary>
        public const float PanelBottom = 0.62f;

        /// <summary>Esik (sasi) bandinin alt kenari: govdenin dibi.</summary>
        public const float BodyBottom = 0.48f;

        /// <summary>Kusak (yatay panel seridi).</summary>
        public const float BeltBottom = 1.30f, BeltTop = 1.48f;

        /// <summary>Pencere yuvalari: 6 m'lik modulde her yanda iki pencere.</summary>
        public const float WindowBottom = 1.68f, WindowTop = 2.22f, WindowLength = 1.4f;

        /// <summary>Tekerlek: yaricap, merkez yuksekligi ve govde yanindan iceri kayma (govdenin altinda durur).</summary>
        public const float WheelRadius = 0.40f, WheelY = 0.41f, WheelInset = 0.08f;

        /// <summary>Boji: govde ucundan boji merkezine uzaklik ve iki dingil arasi yari mesafe.</summary>
        public const float BogieFromEnd = 2.3f, AxleHalf = 0.9f;

        /// <summary>Alt sasi perdesi: govdenin altinda iceride kalan koyu yuz (yol gorunmez, kapali govde okunur).</summary>
        public const float SkirtX = 1.2f, SkirtBottom = 0.10f;

        // ------------------------------------------------------------------ mesh

        private struct Parts
        {
            public Livery L;
            public Color32 Top, Ramp, Seam, RampSeam;
            public float FlatHalf;
        }

        private static Parts PartsFor(int biome)
        {
            Parts p = new Parts();
            p.L = LiveryFor(biome);
            p.Top = TopColorFor(biome);
            p.Ramp = RampColorFor(biome);
            p.Seam = RoadPalette.Scale(p.Top, 0.92f);
            p.RampSeam = RoadPalette.Scale(p.Ramp, 0.92f);
            p.FlatHalf = HalfWidth - EdgeStripWidth;
            return p;
        }

        private static Mesh Build(int biome, float length, byte flags)
        {
            Parts p = PartsFor(biome);
            float front = FrontRamp(flags);
            float back = BackRamp(flags);
            float deck = Mathf.Max(0f, length - front - back);
            float zb0 = front, zb1 = front + deck;
            MeshKit kit = new MeshKit();

            if (front > 0f) AddRamp(kit, p, 0f, 0f, TopY, true);
            else AddEnd(kit, p, 0f, -1f);

            // Guverte: 6 m'lik moduller + kalan kisa modul; derz her modul sinirinda (rampa-guverte sinirinda da).
            int modules = Mathf.CeilToInt(deck / ModuleLength - 1e-4f);
            for (int k = 0; k < modules; k++)
            {
                float za = zb0 + k * ModuleLength;
                float zb = Mathf.Min(zb0 + (k + 1) * ModuleLength, zb1);
                AddModule(kit, p, za, zb);
            }
            if (front > 0f && deck > 0f) AddSeam(kit, p, front, TopY);
            for (int k = 1; k < modules; k++) AddSeam(kit, p, zb0 + k * ModuleLength, TopY);
            if (deck > 0f)
            {
                AddBodySides(kit, p, zb0, zb1);
                AddBogies(kit, zb0, zb1);
            }

            if (back > 0f) AddRamp(kit, p, zb1, TopY, 0f, false);
            else AddEnd(kit, p, length, 1f);

            return kit.ToMesh("Wagon_B" + biome + "_" + Mathf.RoundToInt(length * 100f) + "_f" + FlagBits(flags));
        }

        // Guverte modulu [za, zb]: ust duz yuz, iki yanda koyu kenar seridi (korkuluk yok) ve yan yuzlerde pencere yuvalari.
        private static void AddModule(MeshKit kit, Parts p, float za, float zb)
        {
            kit.FlatQuad(new Vector3(-p.FlatHalf, TopY, za), new Vector3(p.FlatHalf, TopY, za), new Vector3(p.FlatHalf, TopY, zb),
                new Vector3(-p.FlatHalf, TopY, zb), Vector3.up, p.Top);
            for (int side = -1; side <= 1; side += 2)
            {
                float xi = side * p.FlatHalf, xo = side * HalfWidth;
                kit.FlatQuad(new Vector3(xi, TopY, za), new Vector3(xo, TopY, za), new Vector3(xo, TopY, zb), new Vector3(xi, TopY, zb),
                    Vector3.up, Palette.ObstacleDark);
            }

            // Pencereler: modulun ceyrek noktalarinda; kisa modulde ortada tek pencere ya da hic.
            float len = zb - za;
            if (len >= 2f * WindowLength + 1.2f)
            {
                AddWindowPair(kit, p, za + len * 0.25f);
                AddWindowPair(kit, p, za + len * 0.75f);
            }
            else if (len >= WindowLength + 0.6f)
            {
                AddWindowPair(kit, p, za + len * 0.5f);
            }
        }

        private static void AddWindowPair(MeshKit kit, Parts p, float zc)
        {
            float h = WindowLength * 0.5f;
            for (int side = -1; side <= 1; side += 2)
                SideRect(kit, side, HalfWidth + OnTop, WindowBottom, WindowTop, zc - h, zc + h, p.L.Window);
        }

        // Govde yanlari (butun govde boyunca tek parca): boyali panel, kusak, (ahsapta) tahta derzleri, koyu esik ve iceride alt sasi perdesi.
        private static void AddBodySides(MeshKit kit, Parts p, float z0, float z1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                SideRect(kit, side, HalfWidth, PanelBottom, TopY, z0, z1, p.L.Body);
                SideRect(kit, side, HalfWidth, BodyBottom, PanelBottom, z0, z1, Palette.ObstacleDark);
                SideRect(kit, side, HalfWidth + OnTop, BeltBottom, BeltTop, z0, z1, p.L.Trim);
                if (p.L.Planks)
                {
                    Color32 seam = RoadPalette.Scale(p.L.Body, 0.82f);
                    SideRect(kit, side, HalfWidth + OnTop, 0.95f, 1.01f, z0, z1, seam);
                    SideRect(kit, side, HalfWidth + OnTop, 2.36f, 2.42f, z0, z1, seam);
                }
                SideRect(kit, side, SkirtX, SkirtBottom, BodyBottom, z0, z1, Palette.Ink);
            }
        }

        // Iki boji (govde kisaysa tek): her yanda iki tekerlek (sekizgen) ve aralarinda koyu boji kirisi. Tekerlekler statik.
        private static void AddBogies(MeshKit kit, float z0, float z1)
        {
            float body = z1 - z0;
            if (body >= 2f * BogieFromEnd + 2f * AxleHalf)
            {
                AddBogie(kit, z0 + BogieFromEnd);
                AddBogie(kit, z1 - BogieFromEnd);
            }
            else if (body >= 2f * AxleHalf + 2f * WheelRadius)
            {
                AddBogie(kit, 0.5f * (z0 + z1));
            }
        }

        private static void AddBogie(MeshKit kit, float zc)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (HalfWidth - WheelInset);
                AddWheel(kit, side, x, zc - AxleHalf);
                AddWheel(kit, side, x, zc + AxleHalf);
                SideRect(kit, side, HalfWidth - WheelInset + OnTop, WheelY - 0.10f, WheelY + 0.08f, zc - AxleHalf - 0.25f, zc + AxleHalf + 0.25f,
                    Palette.ObstacleDark);
            }
        }

        // Sekizgen tekerlek (uc dortgen = 12 kose), yan duzleminde disa bakar.
        private static void AddWheel(MeshKit kit, int side, float x, float z)
        {
            Vector3 normal = new Vector3(side, 0f, 0f);
            Vector3[] pts = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float a = Mathf.PI * 2f * (i + 0.5f) / 8f;
                pts[i] = new Vector3(x, WheelY + Mathf.Sin(a) * WheelRadius, z + Mathf.Cos(a) * WheelRadius);
            }
            kit.FlatQuad(pts[0], pts[1], pts[2], pts[3], normal, Palette.Shadow);
            kit.FlatQuad(pts[3], pts[4], pts[7], pts[0], normal, Palette.Shadow);
            kit.FlatQuad(pts[4], pts[5], pts[6], pts[7], normal, Palette.Shadow);
        }

        // x = side * x duzleminde, disa (side) bakan dikdortgen.
        private static void SideRect(MeshKit kit, int side, float x, float y0, float y1, float z0, float z1, Color32 color)
        {
            float sx = side * x;
            kit.FlatQuad(new Vector3(sx, y0, z0), new Vector3(sx, y1, z0), new Vector3(sx, y1, z1), new Vector3(sx, y0, z1),
                new Vector3(side, 0f, 0f), color);
        }

        // z duzleminde, dir (+1 arka, -1 on) yonune bakan dikdortgen.
        private static void EndRect(MeshKit kit, float z, float dir, float x0, float x1, float y0, float y1, Color32 color)
        {
            kit.FlatQuad(new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z),
                new Vector3(0f, 0f, dir), color);
        }

        // Ust yuzde modul derzi: ust duz bolumde yatay serit (ust yuz -%8; hiz okumasi).
        private static void AddSeam(MeshKit kit, Parts p, float z, float y)
        {
            kit.FlatQuad(new Vector3(-p.FlatHalf, y + OnTop, z - SeamHalf), new Vector3(p.FlatHalf, y + OnTop, z - SeamHalf),
                new Vector3(p.FlatHalf, y + OnTop, z + SeamHalf), new Vector3(-p.FlatHalf, y + OnTop, z + SeamHalf), Vector3.up, p.Seam);
        }

        // Rampasiz uc (dir +1: arka, -1: on): boyali uc panel, kusak, esik, alt sasi perdesi, iki tampon, kavrama ve merdiven.
        // Mesh vagon ucunu (z) gecmez (GroundField ile birebir): panel EndInset iceride, ayrintilar onun ustunde, en distaki z'de.
        private static void AddEnd(MeshKit kit, Parts p, float z, float dir)
        {
            float zp = z - dir * EndInset, zd = z - dir * EndInset * 0.5f;
            EndRect(kit, zp, dir, -HalfWidth, HalfWidth, PanelBottom, TopY, p.L.Body);
            EndRect(kit, zp, dir, -HalfWidth, HalfWidth, BodyBottom, PanelBottom, Palette.ObstacleDark);
            EndRect(kit, zp, dir, -SkirtX, SkirtX, SkirtBottom, BodyBottom, Palette.Ink);
            EndRect(kit, zd, dir, -HalfWidth, HalfWidth, BeltBottom, BeltTop, p.L.Trim);

            // Tamponlar (iki koyu kare) ve ortada kavrama.
            const float bx = 1.15f, bw = 0.22f;
            for (int side = -1; side <= 1; side += 2)
                EndRect(kit, z, dir, side * bx - bw, side * bx + bw, 0.62f, 1.02f, Palette.Shadow);
            EndRect(kit, z, dir, -0.18f, 0.18f, 0.56f, 0.86f, Palette.Ink);

            // Merdiven: iki dikme, iki basamak; kusak renginde.
            const float lx0 = 0.55f, lx1 = 0.95f, rail = 0.06f;
            EndRect(kit, z, dir, lx0, lx0 + rail, PanelBottom, TopY, p.L.Trim);
            EndRect(kit, z, dir, lx1 - rail, lx1, PanelBottom, TopY, p.L.Trim);
            EndRect(kit, z, dir, lx0, lx1, 1.78f, 1.84f, p.L.Trim);
            EndRect(kit, z, dir, lx0, lx1, 2.20f, 2.26f, p.L.Trim);
        }

        private const float EndInset = 0.024f;

        // Rampa: z0'dan z0 + 6'ya; yukseklik hA -> hB (on: 0 -> TopY, arka: TopY -> 0). Tahta yukleme rampasi: yuzey ust yuz ailesi
        // %86 (RampColor), iki yanda koyu kenar seridi; yer ucunda 0,3 m ObstacleLavender basamak bandi (tum genislik); yanlarda koyu
        // tahta kiris (ucgen); uzerinde tahta derzleri; on rampada yolda 2 nokta (ust yuz renginde).
        private static void AddRamp(MeshKit kit, Parts p, float z0, float hA, float hB, bool front)
        {
            float z1 = z0 + RampLength;
            float band = RampBandLength;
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

            // Yanlar: yerden guverteye ucgen kiris (koyu).
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * HalfWidth;
                Vector3 foot = new Vector3(x, 0f, RampZ(z0, front, 0f));
                Vector3 top = new Vector3(x, TopY, RampZ(z0, front, 1f));
                Vector3 bottom = new Vector3(x, 0f, RampZ(z0, front, 1f));
                kit.FlatQuad(foot, top, bottom, bottom, new Vector3(side, 0f, 0f), Palette.ObstacleDark);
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

            // Rampa ucu: yolda 2 nokta, ust yuz renginde (cap 1,2 m).
            if (front)
            {
                AddDot(kit, p.Top, z0 - 1.6f);
                AddDot(kit, p.Top, z0 - 3.2f);
            }
        }

        // Rampa yuzeyi [za, zb] araligi: orta duz yuz + iki yanda koyu kenar seridi egik taranir. band: hepsi ObstacleLavender.
        private static void SweepTop(MeshKit kit, Parts p, float z0, float hA, float hB, float za, float zb, bool band)
        {
            float ha = Mathf.Lerp(hA, hB, (za - z0) / RampLength);
            float hb = Mathf.Lerp(hA, hB, (zb - z0) / RampLength);
            SlopedStrip(kit, -p.FlatHalf, p.FlatHalf, za, zb, ha, hb, band ? Palette.ObstacleLavender : p.Ramp);
            for (int side = -1; side <= 1; side += 2)
                SlopedStrip(kit, side * p.FlatHalf, side * HalfWidth, za, zb, ha, hb, band ? Palette.ObstacleLavender : Palette.ObstacleDark);
        }

        private static void SlopedStrip(MeshKit kit, float xa, float xb, float za, float zb, float ha, float hb, Color32 color)
        {
            Vector3 a = new Vector3(xa, ha, za), b = new Vector3(xb, ha, za);
            Vector3 c = new Vector3(xb, hb, zb), d = new Vector3(xa, hb, zb);
            kit.FlatQuad(a, b, c, d, UpNormal(a, b, d), color);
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
