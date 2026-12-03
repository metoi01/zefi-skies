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
    /// Siluet her biyomda gercek bir vagon: uzun kutu govde (boyali yan panel, pencere sirasi, koyu esik), cati (gri tonlu duz
    /// yuz, iki yanda govde boyasinda alcak omuz: kavisli cati izlenimi, ortada ince omurga cizgisi), altta iki boji (her yanda
    /// iki koyu tekerlek, acik gobek; govdenin altindan tasar; statik), rampasiz uclarda tampon, kavrama ve iki kucuk pencere. Onde
    /// tahta yukleme rampasi: ortada %68 genislikte ahsap yuzey (basamak bandi, tahta derzleri), iki yanda govde boyasinda egik
    /// yanak ve kama; yanaklarin ust ucunda kucuk on pencere. Gorunen rampa zemin modeliyle (DeckHalfWidth 1,7 m) ayni genislikte.
    ///
    /// Mesh: (biyom, uzunluk, rampa bayraklari) basina TEK paylasilan mesh (onbellekli, havuzdaki tum vagonlar ayni mesh'i
    /// kullanir). Uzunluk olcekle DEGIL modulle verilir: on rampa (6 m) + n x 6 m guverte modulu (+ kalan kisa modul,
    /// gercek metre; vagon ZEnd'de biter, GroundField ile birebir) + (varsa) arka rampa. Her mesh &lt;= 300 kose, her modul
    /// ve rampa &lt;= 120 kose (dinamik toplu cizime uygun: tek renderer, tek malzeme).
    ///
    /// Malzeme: TEK PASS (DecorFactory.WorldDecorMaterial = Bendrunner/PixelToonPlain); WorldOutlined 2 pass YASAK.
    /// Kontur yok: okunabilirlik renkten gelir. Nesne basina iki ana renk: govde boyasi ve cati (TopColorFor = govdenin gri
    /// tonu; her yol rengine karsi dE >= 15, testli). Rampa ahsap (RampColorFor; cati-rampa dE >= 10). Renkler yalniz Palette/ThemeData.
    /// Carpisma ve zemin modeli bu gorselden bagimsizdir (GroundField ve ObstacleFactory kutulari tam 3,4 m genislik).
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
        /// Tasarim sinirlari: mesh (rampa, boji ve uclar dahil) en cok 300 kose, modul ve rampa en cok 120 kose. 300, dinamik toplu
        /// cizimin kose siniri: asilinca her vagon ayri draw call olur (olculdu: 3 vagon 330-340 koseyle +3 draw call).
        /// </summary>
        public const int MaxMeshVertices = 300;
        public const int MaxModuleVertices = 120;

        /// <summary>Cati omzu genisligi (m): cati duz yuzunun iki yaninda govde boyasinda egik serit (kenar telefonda okunur).</summary>
        public const float EdgeStripWidth = 0.40f;

        /// <summary>Cati omzunun dis kenarda inis yuksekligi (m): kavisli vagon catisi izlenimi; yan panel bu kadar asagida biter.</summary>
        public const float ShoulderDrop = 0.14f;

        /// <summary>Yan panelin ust kenari (omzun dis kenari).</summary>
        public const float PanelTop = TopY - ShoulderDrop;

        /// <summary>Rampanin ahsap yuzeyinin yari genisligi (m): govdenin ~%68'i; disinda HalfWidth'e kadar govde boyasinda yanak.</summary>
        public const float RampHalf = 1.15f;

        /// <summary>Biyom isigina gore rampa ahsabi carpani: Sabah 1, Nane 1, Gun batimi 0,92, Alacakaranlik 0,86, Gece 0,80.</summary>
        public static readonly float[] BiomeShade = { 1.00f, 1.00f, 0.92f, 0.86f, 0.80f };

        /// <summary>Cati tonu: govde boyasinin cati grisine dogru karisimi (gri tonlu, govdeyle ayni aile).</summary>
        public const float RoofGreyMix = 0.8f;

        /// <summary>Biyomun cati (guverte ust yuzu) rengi: govdenin gri tonu; her yol rengine karsi dE >= 15 (testli).</summary>
        public static Color32 TopColorFor(int biome)
        {
            return LiveryFor(biome).Roof;
        }

        /// <summary>Rampa yuzeyi: tahta yukleme rampasi (Palette.WagonRampWood), biyom isigina gore koyulasir (BiomeShade).</summary>
        public static Color32 RampColorFor(int biome)
        {
            return RoadPalette.Scale(Palette.WagonRampWood, BiomeShade[Wrap(biome)]);
        }

        /// <summary>Cati omurgasi ve rampa tahta derzi tonu: yuzey renginin %82'si (ince koyu serit).</summary>
        public const float LineShade = 0.82f;

        /// <summary>Rampa ucundaki basamak bandi: rampa ahsabinin %80'i (bir ton koyu tahta).</summary>
        public const float StepShade = 0.80f;

        /// <summary>Rampa tabani (basamak) bandi kalinligi (m), rampa genisligi boyunca.</summary>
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

        /// <summary>Tek 6 m'lik guverte modulunun kose sayisi (iki yanda pencere ciftleri; tasarim: &lt;= 120).</summary>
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
        /// Biyomun vagon boyasi: govde (yan ve uc yuzler, cati omzu, rampa kamalari), cati (govdenin gri tonu), pencere ve (ahsap
        /// vagonda) tek tahta derzi. Siluet tum biyomlarda ayni; yalniz renk degisir.
        /// </summary>
        public struct Livery
        {
            public Color32 Body;
            public Color32 Roof;
            public Color32 Window;
            public bool Planks;
        }

        public static Livery LiveryFor(int biome)
        {
            switch (Wrap(biome))
            {
                case 0: // Sabah: seker vagon, ahududu govde
                    return Make(Palette.WagonCandy, Palette.WagonRoofGrey, Palette.Shadow, false);
                case 1: // Nane: koyu nane govde
                    return Make(Palette.WagonMint, Palette.WagonRoofGrey, Palette.Shadow, false);
                case 2: // Gun batimi: ahsap vagon, tahta derzi
                    return Make(Palette.WagonWood, Palette.WagonRoofGrey, Palette.Shadow, true);
                case 3: // Alacakaranlik: buz mavisi govde
                    return Make(Palette.WagonIce, Palette.WagonRoofGrey, Palette.Shadow, false);
                default: // Gece: lacivert yildiz vagon, yanan pencereler; cati grisi bir ton acik (gece yolundan ayrisma)
                    return Make(Palette.WagonNavy, Palette.WagonRoofGreyNight, Palette.CoinLight, false);
            }
        }

        private static Livery Make(Color32 body, Color32 grey, Color32 window, bool planks)
        {
            Color32 roof = Color32.Lerp(body, grey, RoofGreyMix);
            roof.a = 255;
            return new Livery { Body = body, Roof = roof, Window = window, Planks = planks };
        }

        // ------------------------------------------------------------------ olculer (m; yerel, serit ortasi x = 0)

        /// <summary>Govde yan panelinin alt kenari (altinda koyu esik bandi, altinda tekerlekler).</summary>
        public const float PanelBottom = 0.62f;

        /// <summary>Esik (sasi) bandinin alt kenari: govdenin dibi.</summary>
        public const float BodyBottom = 0.48f;

        /// <summary>Yan pencere: 6 m'lik modulde her yanda bir genis pencere.</summary>
        public const float WindowBottom = 1.30f, WindowTop = 2.10f, WindowLength = 2.6f;

        /// <summary>On pencere: rampa yanaklarinin ust ucunda (rampa boyunca bu kesir araliginda), egime yatik kucuk pencere.</summary>
        public const float FrontWindowFrom = 0.74f, FrontWindowTo = 0.90f;

        /// <summary>Uc yuz pencereleri (arka uctaki tamponlarin ustunde) ve on pencerelerin genisligi: kucuk kare.</summary>
        public const float EndWindowBottom = 1.55f, EndWindowTop = 2.05f, EndWindowHalf = 0.17f;

        /// <summary>Tekerlek: yaricap, merkez yuksekligi; govde yaninin hemen onunde, govdenin altindan yola tasar.</summary>
        public const float WheelRadius = 0.50f, WheelY = 0.50f, HubHalf = 0.08f;

        /// <summary>Boji: govde ucundan boji merkezine uzaklik ve iki dingil arasi yari mesafe.</summary>
        public const float BogieFromEnd = 2.4f, AxleHalf = 0.9f;

        // ------------------------------------------------------------------ mesh

        private struct Parts
        {
            public Livery L;
            public Color32 Top, Ramp, Spine, RampSeam, Step;
            public float FlatHalf;
        }

        private static Parts PartsFor(int biome)
        {
            Parts p = new Parts();
            p.L = LiveryFor(biome);
            p.Top = p.L.Roof;
            p.Ramp = RampColorFor(biome);
            p.Spine = RoadPalette.Scale(p.Top, LineShade);
            p.RampSeam = RoadPalette.Scale(p.Ramp, LineShade);
            p.Step = RoadPalette.Scale(p.Ramp, StepShade);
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

            // Guverte: 6 m'lik moduller (yan pencereler) + kalan kisa modul.
            int modules = Mathf.CeilToInt(deck / ModuleLength - 1e-4f);
            for (int k = 0; k < modules; k++)
            {
                float za = zb0 + k * ModuleLength;
                float zb = Mathf.Min(zb0 + (k + 1) * ModuleLength, zb1);
                AddModule(kit, p, za, zb);
            }
            if (deck > 0f)
            {
                AddRoof(kit, p, zb0, zb1, front > 0f, back > 0f);
                AddBodySides(kit, p, zb0, zb1);
                AddBogies(kit, zb0, zb1);
            }

            if (back > 0f) AddRamp(kit, p, zb1, TopY, 0f, false);
            else AddEnd(kit, p, length, 1f);

            return kit.ToMesh("Wagon_B" + biome + "_" + Mathf.RoundToInt(length * 100f) + "_f" + FlagBits(flags));
        }

        // Cati (butun govde boyunca): gri tonlu duz ust yuz, iki yanda govde boyasinda alcak omuz (disa dogru ShoulderDrop iner),
        // ortada uzunlamasina ince omurga. Omurga vagon ucunu gecmez (mesh z araligi GroundField ile birebir).
        private static void AddRoof(MeshKit kit, Parts p, float za, float zb, bool rampFront, bool rampBack)
        {
            kit.FlatQuad(new Vector3(-p.FlatHalf, TopY, za), new Vector3(p.FlatHalf, TopY, za), new Vector3(p.FlatHalf, TopY, zb),
                new Vector3(-p.FlatHalf, TopY, zb), Vector3.up, p.Top);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = new Vector3(side * p.FlatHalf, TopY, za), b = new Vector3(side * HalfWidth, PanelTop, za);
                Vector3 c = new Vector3(side * HalfWidth, PanelTop, zb), d = new Vector3(side * p.FlatHalf, TopY, zb);
                kit.FlatQuad(a, b, c, d, UpNormal(a, b, d), p.L.Body);
            }
            float s0 = za + (rampFront ? 0f : SeamHalf), s1 = zb - (rampBack ? 0f : SeamHalf);
            kit.FlatQuad(new Vector3(-SeamHalf, TopY + OnTop, s0), new Vector3(SeamHalf, TopY + OnTop, s0),
                new Vector3(SeamHalf, TopY + OnTop, s1), new Vector3(-SeamHalf, TopY + OnTop, s1), Vector3.up, p.Spine);
        }

        // Guverte modulu [za, zb]: her yanda bir genis pencere (modul ortasinda; kisa modulde daha kisa ya da hic).
        private static void AddModule(MeshKit kit, Parts p, float za, float zb)
        {
            float len = zb - za;
            float w = len >= WindowLength + 0.8f ? WindowLength : len - 0.8f;
            if (w < 1f) return;
            float zc = 0.5f * (za + zb), h = 0.5f * w;
            for (int side = -1; side <= 1; side += 2)
                SideRect(kit, side, HalfWidth + OnTop, WindowBottom, WindowTop, zc - h, zc + h, p.L.Window);
        }

        // Govde yanlari (butun govde boyunca tek parca): boyali panel, (ahsapta) tek tahta derzi ve koyu esik.
        private static void AddBodySides(MeshKit kit, Parts p, float z0, float z1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                SideRect(kit, side, HalfWidth, PanelBottom, PanelTop, z0, z1, p.L.Body);
                SideRect(kit, side, HalfWidth, BodyBottom, PanelBottom, z0, z1, Palette.ObstacleDark);
                if (p.L.Planks)
                    SideRect(kit, side, HalfWidth + OnTop, 0.92f, 0.98f, z0, z1, RoadPalette.Scale(p.L.Body, LineShade));
            }
        }

        // Iki boji (govde kisaysa tek): her yanda iki tekerlek. Tekerlekler statik.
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
                AddWheel(kit, side, zc - AxleHalf);
                AddWheel(kit, side, zc + AxleHalf);
            }
        }

        // Altigen koyu tekerlek (iki yamuk = 8 kose) govde yaninin hemen onunde; alt kosesi yola deger. Ortada acik gobek (4 kose).
        private static void AddWheel(MeshKit kit, int side, float z)
        {
            float x = side * (HalfWidth + OnTop);
            Vector3 normal = new Vector3(side, 0f, 0f);
            Vector3[] pts = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI * 2f * i / 6f + Mathf.PI * 0.5f;
                pts[i] = new Vector3(x, WheelY + Mathf.Sin(a) * WheelRadius, z + Mathf.Cos(a) * WheelRadius);
            }
            kit.FlatQuad(pts[0], pts[1], pts[2], pts[3], normal, Palette.Ink);
            kit.FlatQuad(pts[3], pts[4], pts[5], pts[0], normal, Palette.Ink);
            SideRect(kit, side, HalfWidth + 2f * OnTop, WheelY - HubHalf, WheelY + HubHalf, z - HubHalf, z + HubHalf, Palette.CloudMid);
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

        // Rampasiz uc (dir +1: arka, -1: on): boyali uc panel (ust kenari cati omzunu izler), koyu esik, iki kucuk pencere, iki tampon
        // ve ortada kavrama. Mesh vagon ucunu (z) gecmez (GroundField ile birebir): panel EndInset iceride, ayrintilar en distaki z'de.
        private static void AddEnd(MeshKit kit, Parts p, float z, float dir)
        {
            float zp = z - dir * EndInset;
            EndRect(kit, zp, dir, -HalfWidth, HalfWidth, PanelBottom, PanelTop, p.L.Body);
            kit.FlatQuad(new Vector3(-HalfWidth, PanelTop, zp), new Vector3(HalfWidth, PanelTop, zp), new Vector3(HalfWidth - EdgeStripWidth, TopY, zp),
                new Vector3(-HalfWidth + EdgeStripWidth, TopY, zp), new Vector3(0f, 0f, dir), p.L.Body);
            EndRect(kit, zp, dir, -HalfWidth, HalfWidth, BodyBottom, PanelBottom, Palette.ObstacleDark);
            const float bx = 1.15f, bw = 0.22f;
            for (int side = -1; side <= 1; side += 2)
            {
                EndRect(kit, z, dir, side * bx - bw, side * bx + bw, 0.62f, 1.02f, Palette.Shadow);
                EndRect(kit, z, dir, side * 0.8f - EndWindowHalf, side * 0.8f + EndWindowHalf, EndWindowBottom, EndWindowTop, p.L.Window);
            }
            EndRect(kit, z, dir, -0.18f, 0.18f, 0.56f, 0.86f, Palette.Ink);
        }

        private const float EndInset = 0.024f;

        // Rampa: z0'dan z0 + 6'ya; yukseklik hA -> hB (on: 0 -> TopY, arka: TopY -> 0). Tahta yukleme rampasi, govdeden dar
        // (x +-RampHalf): ahsap yuzey, yer ucunda 0,3 m koyu ahsap basamak bandi, tahta derzleri, yanlarda govde boyasinda kama;
        // on rampada yolda 2 nokta (cati renginde).
        private static void AddRamp(MeshKit kit, Parts p, float z0, float hA, float hB, bool front)
        {
            float z1 = z0 + RampLength;
            float band = RampBandLength;
            if (front)
            {
                Sweep(kit, z0, hA, hB, z0, z0 + band, p.Step);
                Sweep(kit, z0, hA, hB, z0 + band, z1, p.Ramp);
            }
            else
            {
                Sweep(kit, z0, hA, hB, z0, z1 - band, p.Ramp);
                Sweep(kit, z0, hA, hB, z1 - band, z1, p.Step);
            }

            // Ahsap yuzeyin iki yaninda govde boyasinda egik yanak (RampHalf..HalfWidth): gorunen rampa zemin modeliyle ayni genislikte
            // (GroundField DeckHalfWidth); dis kenarda yerden guverteye kama. On rampada yanagin ust ucunda kucuk on pencere.
            for (int side = -1; side <= 1; side += 2)
            {
                SlopedStrip(kit, z0, hA, hB, z0, z1, side * RampHalf, side * HalfWidth, 0f, p.L.Body);
                float x = side * HalfWidth;
                Vector3 foot = new Vector3(x, 0f, RampZ(z0, front, 0f));
                Vector3 top = new Vector3(x, TopY, RampZ(z0, front, 1f));
                Vector3 bottom = new Vector3(x, 0f, RampZ(z0, front, 1f));
                kit.FlatQuad(foot, top, bottom, bottom, new Vector3(side, 0f, 0f), p.L.Body);
                if (front)
                {
                    float xc = side * 0.5f * (RampHalf + HalfWidth);
                    SlopedStrip(kit, z0, hA, hB, RampZ(z0, true, FrontWindowFrom), RampZ(z0, true, FrontWindowTo),
                        xc - EndWindowHalf, xc + EndWindowHalf, OnTop, p.L.Window);
                }
            }

            // Tahta derzleri (rampa boyunca 3 serit; egik yuzeye yatik; rampa rengi x LineShade).
            for (int k = 1; k <= 3; k++)
            {
                float t = k * 0.25f;
                float zc = RampZ(z0, front, t);
                float za = zc - SeamHalf, zb = zc + SeamHalf;
                float ha = Mathf.Lerp(hA, hB, (za - z0) / RampLength) + OnTop;
                float hb = Mathf.Lerp(hA, hB, (zb - z0) / RampLength) + OnTop;
                Vector3 a = new Vector3(-RampHalf, ha, za), b = new Vector3(RampHalf, ha, za);
                Vector3 c = new Vector3(RampHalf, hb, zb), d = new Vector3(-RampHalf, hb, zb);
                kit.FlatQuad(a, b, c, d, UpNormal(a, b, d), p.RampSeam);
            }

            if (front)
            {
                AddDot(kit, p.Top, z0 - 1.6f);
                AddDot(kit, p.Top, z0 - 3.2f);
            }
        }

        // Rampa yuzeyinin [za, zb] araligi (ahsap genisligi boyunca tek egik dortgen).
        private static void Sweep(MeshKit kit, float z0, float hA, float hB, float za, float zb, Color32 color)
        {
            SlopedStrip(kit, z0, hA, hB, za, zb, -RampHalf, RampHalf, 0f, color);
        }

        // Rampa egimine yatik dortgen: x [xa, xb], z [za, zb], yukseklik rampa profili + lift.
        private static void SlopedStrip(MeshKit kit, float z0, float hA, float hB, float za, float zb, float xa, float xb, float lift, Color32 color)
        {
            float ha = Mathf.Lerp(hA, hB, (za - z0) / RampLength) + lift;
            float hb = Mathf.Lerp(hA, hB, (zb - z0) / RampLength) + lift;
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
