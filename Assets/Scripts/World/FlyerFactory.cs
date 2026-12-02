using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Gokte ucanlar. Sira biyom sirasidir: tur = biyom - 1.</summary>
    public enum FlyerKind
    {
        /// <summary>Nane: balon kumesi (3 kure + ip); yalniz dekor.</summary>
        Balloons = 0,

        /// <summary>Gun batimi: kagit ucak (4 ucgen, RoadCream).</summary>
        PaperPlane = 1,

        /// <summary>Alacakaranlik: kus surusu (5 "V").</summary>
        BirdFlock = 2,

        /// <summary>Gece: fener zeplini (kapsul + kure fener).</summary>
        LanternBlimp = 3
    }

    /// <summary>
    /// Ucan nesnelerin gorunumu (dunya cesitliligi): ilkel sekiller (MeshKit), kontursuz, collider YOK, arka plan
    /// katmani. Malzeme: Bendrunner/PixelToonPlain (tek pas) kopyasi, cizim sirasi 3005: bulutlardan (3000), ufuk
    /// nesnelerinden (3001-3002) SONRA, ambiyansdan (3010) once; derinlik testli oldugundan yakindaki oyun nesnelerini
    /// kapatmaz (hepsi kamera goz hizinin ustunde ucar: oyun nesneleri altta kalir).
    /// Renkler yalniz biyomun ThemeData alanlari, +-%8 parlaklik (<see cref="DecorFactory.Tone"/>); yeni hex yok.
    /// Mesh'ler paylasilir (statik, bir kez); her mesh <see cref="MaxVertices"/> kosenin altinda (dinamik toplu cizim).
    /// </summary>
    public static class FlyerFactory
    {
        public const int KindCount = 4;
        public const int RenderQueue = 3005;
        public const int MaxVertices = 300;

        private static readonly Mesh[] Meshes = new Mesh[KindCount];
        private static Material _material;

        /// <summary>Biyomun dekor ucani: Nane balon, Gun batimi ucak, Alacakaranlik kus, Gece zeplin; Sabah yok.</summary>
        public static bool KindOfBiome(int biome, out FlyerKind kind)
        {
            int b = ((biome % 5) + 5) % 5;
            if (b == 0) { kind = FlyerKind.Balloons; return false; }
            kind = (FlyerKind)(b - 1);
            return true;
        }

        /// <summary>
        /// Tasiyici (Drop/hediye birakan TEK nesne): Gece fener zeplini, diger biyomlar kagit ucak (Sabah, Nane, Gun batimi;
        /// Alacakaranlik'ta kus surusu tek nesne olmadigi icin kagit ucak). Renkler biyomun ThemeData'sindan (<see cref="CarrierMesh"/>).
        /// </summary>
        public static FlyerKind CarrierOfBiome(int biome)
        {
            return ((biome % 5) + 5) % 5 == 4 ? FlyerKind.LanternBlimp : FlyerKind.PaperPlane;
        }

        private static readonly Mesh[] CarrierPlanes = new Mesh[5];
        private static Mesh _tether;

        /// <summary>Ip kalinligi (m): ~1 ic piksel (30 m'de 1 ic piksel ~0,11 m).</summary>
        public const float TetherWidth = 0.09f;

        /// <summary>Ip: birim dikey serit (x +-0,5, y 0..-1), cift yuzlu, Ink (kabuksuz; alfa 255).</summary>
        public static Mesh TetherMesh
        {
            get
            {
                if (_tether == null)
                {
                    MeshKit kit = new MeshKit();
                    Vector3 a = new Vector3(-0.5f, 0f, 0f), b = new Vector3(0.5f, 0f, 0f), c = new Vector3(0.5f, -1f, 0f), d = new Vector3(-0.5f, -1f, 0f);
                    kit.FlatQuad(a, b, c, d, Vector3.back, Palette.Ink);
                    kit.FlatQuad(a, b, c, d, Vector3.forward, Palette.Ink);
                    _tether = kit.ToMesh("Carrier_Tether");
                }
                return _tether;
            }
        }

        /// <summary>Biyomun tasiyici mesh'i: kagit ucak o biyomun RoadCream tonlariyla (+-%8), Gece koyu yuzgecli fener zeplini.</summary>
        public static Mesh CarrierMesh(int biome)
        {
            int b = ((biome % 5) + 5) % 5;
            if (CarrierPlanes[b] == null)
            {
                MeshKit kit = new MeshKit();
                if (CarrierOfBiome(b) == FlyerKind.PaperPlane) BuildPlane(kit, ThemeData.At(b), true);
                else BuildBlimp(kit, true);
                CarrierPlanes[b] = kit.ToMesh("Carrier_" + CarrierOfBiome(b) + "_" + b);
            }
            return CarrierPlanes[b];
        }

        /// <summary>Turun biyomu (ThemeData sirasi).</summary>
        public static int BiomeOfKind(FlyerKind kind)
        {
            return (int)kind + 1;
        }

        public static Mesh GetMesh(FlyerKind kind)
        {
            int i = (int)kind;
            if (Meshes[i] == null)
            {
                MeshKit kit = new MeshKit();
                switch (kind)
                {
                    case FlyerKind.Balloons: BuildBalloons(kit); break;
                    case FlyerKind.PaperPlane: BuildPlane(kit, ThemeData.At(2)); break;
                    case FlyerKind.BirdFlock: BuildFlock(kit); break;
                    default: BuildBlimp(kit); break;
                }
                Meshes[i] = kit.ToMesh("Flyer_" + kind);
            }
            return Meshes[i];
        }

        /// <summary>Butun mesh'leri onceden kurar (kosu icinde GC olmasin).</summary>
        public static void Warm()
        {
            for (int i = 0; i < KindCount; i++) GetMesh((FlyerKind)i);
            for (int b = 0; b < 5; b++) CarrierMesh(b);
            Mesh tether = TetherMesh;
            Material unused = FlyerMaterial;
        }

        /// <summary>Paylasilan kontursuz malzeme (tek pas, kose rengi), cizim sirasi 3005.</summary>
        public static Material FlyerMaterial
        {
            get
            {
                if (_material == null)
                {
                    Shader plain = Shader.Find(DecorFactory.PlainShaderName);
                    Material m;
                    if (plain != null)
                    {
                        m = new Material(plain);
                        m.SetColor("_BaseColor", Color.white);
                        m.SetColor("_ShadeMid", new Color(0.86f, 0.83f, 0.92f, 1f));
                        m.SetColor("_ShadeDark", new Color(0.66f, 0.62f, 0.78f, 1f));
                        m.SetFloat("_DitherAmount", 0.5f);
                        m.SetFloat("_UseVertexColor", 1f);
                    }
                    else
                    {
                        m = new Material(WorldMaterials.Plain);
                    }
                    m.name = "FlyerPlain";
                    m.renderQueue = RenderQueue;
                    _material = m;
                }
                return _material;
            }
        }

        /// <summary>Ucan govdesi: MeshFilter + MeshRenderer, collider YOK, golge ve prob kapali.</summary>
        public static GameObject Create(string name, Transform parent)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(FlyerKind.PaperPlane);
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = FlyerMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = false;
            return go;
        }

        // ---------------------------------------------------------------- mesh'ler

        // Nane: uc balon + ipler tek dugume iner (orijin = dugum, balonlar yukarida); rengi balon basina ThemeData(1).
        private static void BuildBalloons(MeshKit kit)
        {
            ThemeData t = ThemeData.At(1);
            Color32 rope = DecorFactory.Tone(t.IslandSoil, 0.92f);
            Vector3[] c = { new Vector3(-0.8f, 2.4f, 0f), new Vector3(0.75f, 2.7f, 0.1f), new Vector3(0f, 3.4f, -0.1f) };
            float[] r = { 0.62f, 0.56f, 0.5f };
            Color32[] col = { DecorFactory.Tone(t.RoadEdge, 0.92f), DecorFactory.Tone(t.IslandSoil, 0.92f), DecorFactory.Tone(t.RoadEdge, 1.08f) };
            for (int i = 0; i < 3; i++)
            {
                DecorFactory.Rod(kit, Vector3.zero, c[i] + Vector3.down * r[i], 0.04f, rope, 4);
                kit.Sphere(c[i], r[i], col[i], 3, 6);
            }
        }

        // Kagit ucak: 4 ucgen (iki kanat + iki sirt kivrimi), biyomun RoadCream tonlari (+-%8; dekor ucagi Gun batimi). Burun +x,
        // orijin govde ortasi. Her ucgen cift yuzlu (altindan da gorunur: kamera ucagin altinda).
        // carrier: tasiyici. Alt yuz ve omurga KOYU (ObstacleDark), ust yuz krem: kamera ucagin altindan baktigi icin acik gokte
        // ve gunes diskinin onunde koyu ok olarak okunur (Sabah/Gun batimi'nda krem govde gokte kayboluyordu).
        // Dekor (carrier false): kontursuz, yalniz krem tonlar: uzakta soluk kalir, tasiyicidan az belirgin (hiyerarsi).
        private static void BuildPlane(MeshKit kit, ThemeData t, bool carrier = false)
        {
            // Ok/dart silueti: sivri uzun burun, kanat uclari kuyruktan ONDE (ok ucu gibi geriye cekik), ince kuyruk.
            Vector3 nose = new Vector3(1.6f, 0f, 0f);
            Vector3 tail = new Vector3(-1.2f, 0f, 0f);
            Vector3 left = new Vector3(-0.9f, 0.22f, 0.85f);
            Vector3 right = new Vector3(-0.9f, 0.22f, -0.85f);
            Vector3 keel = new Vector3(-0.95f, carrier ? -0.6f : -0.32f, 0f); // dekor: ucan nesne derinligi (gunes halkasi boslugu olculu)
            Vector3 keelL = keel + new Vector3(0f, 0f, 0.03f);
            Vector3 keelR = keel + new Vector3(0f, 0f, -0.03f);
            Color32 dark = Palette.ObstacleDark;
            Color32 under = carrier ? dark : DecorFactory.Tone(t.RoadCream, 0.92f);
            Tri2(kit, nose, left, tail, DecorFactory.Tone(t.RoadCream, 1.08f), under);
            Tri2(kit, nose, tail, right, DecorFactory.Tone(t.RoadCream, 1.04f), under);
            // Omurga: tasiyicida paletin en koyusu (Ink): gunes diskinin onunde de ok govdesi okunur.
            Color32 keelColor = carrier ? Palette.Ink : DecorFactory.Tone(t.RoadCream, 0.92f);
            Tri2(kit, nose, keelL, tail + new Vector3(0f, 0f, 0.03f), keelColor, keelColor);
            Tri2(kit, nose, tail + new Vector3(0f, 0f, -0.03f), keelR, keelColor, keelColor);
        }

        // Cift yuzlu ucgen: normali yukari bakan yuz top, asagi bakan yuz bottom rengi.
        private static void Tri2(MeshKit kit, Vector3 a, Vector3 b, Vector3 c, Color32 top, Color32 bottom)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            Vector3 up = Vector3.up;
            Color32 cn = n.y >= 0f ? top : bottom, cm = n.y >= 0f ? bottom : top;
            kit.Quad(a, b, c, c, up, up, up, up, cn, n);
            kit.Quad(a, b, c, c, up, up, up, up, cm, -n);
        }

        // Cift yuzlu ucgen (dis ve ic yuz ayni renk).
        private static void Tri2(MeshKit kit, Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            // Sarim geometrik normalden (iki yuz), isik normali her iki yuzde yukari: kamera ucagin ALTINDAN bakar, alt yuz yine
            // en acik bandi alir (RoadCream korunur, gri golgeye dusmez).
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            Vector3 up = Vector3.up;
            kit.Quad(a, b, c, c, up, up, up, up, color, n);
            kit.Quad(a, b, c, c, up, up, up, up, color, -n);
        }

        // Alacakaranlik: 3 "V" kus (kamera duzleminde, iki ince kanat dortgeni) V dizilisinde; RoadEdge (donuk mor) tonlari (+-%8); en cok 2 suru (bosta + tasiyici) = 6 kus.
        private static void BuildFlock(MeshKit kit)
        {
            ThemeData t = ThemeData.At(3);
            Vector2[] at = { new Vector2(0f, 0f), new Vector2(-1.7f, 0.85f), new Vector2(-1.7f, -0.65f) };
            float[] tone = { 1.08f, 1.0f, 0.92f };
            for (int i = 0; i < at.Length; i++)
            {
                Color32 c = DecorFactory.Tone(t.RoadEdge, tone[i] * 0.92f); // gok tonuna yakin donuk mor: tehlike lacivertinden (ObstacleDark) ayrisir
                Vector3 p = new Vector3(at[i].x, at[i].y, 0f);
                Wing(kit, p, new Vector3(p.x - 0.62f, p.y + 0.36f, 0f), c);
                Wing(kit, p, new Vector3(p.x + 0.62f, p.y + 0.36f, 0f), c);
            }
        }

        private static void Wing(MeshKit kit, Vector3 from, Vector3 to, Color32 color)
        {
            Vector3 d = (to - from).normalized;
            Vector3 n = new Vector3(-d.y, d.x, 0f) * 0.1f;
            Vector3 a = from + n, b = from - n, c = to - n, e = to + n;
            kit.FlatQuad(a, b, c, e, Vector3.back, color);
            kit.FlatQuad(a, b, c, e, Vector3.forward, color);
        }

        // Gece: fener zeplini: tombul kapsul govde (RoadEdge), iki kisa kuyruk yuzgeci (-%8), gondol (CloudShade), kure fener
        // (RoadCream +%8: sicak isik). Burun +x.
        // carrier: tasiyici zeplin koyu yuzgecli (ObstacleDark) ve koyu gondollu: ayni biyomun dekor zeplininden ve dev
        // zeplin siluetinden (RoadEdge) ayrisir.
        private static void BuildBlimp(MeshKit kit, bool carrier = false)
        {
            ThemeData t = ThemeData.At(4);
            // Tasiyici: acik krem govde + koyu yuzgec/gondol (belirgin). Dekor: soluk ufuk tonu (Horizon +%8), gece gogunde geri planda.
            Color32 body = carrier ? t.RoadCream : DecorFactory.Tone(t.Horizon, 1.08f);
            Color32 fin = carrier ? Palette.ObstacleDark : DecorFactory.Tone(t.Horizon, 0.92f);
            DecorFactory.Flat(kit, new Vector3(-1.2f, 0.45f, 0f), new Vector3(-1.85f, 0.15f, 0f), new Vector3(-2.35f, 0.9f, 0f), new Vector3(-1.7f, 1.0f, 0f), fin);
            DecorFactory.Flat(kit, new Vector3(-1.2f, -0.45f, 0f), new Vector3(-1.85f, -0.15f, 0f), new Vector3(-2.35f, -0.9f, 0f), new Vector3(-1.7f, -1.0f, 0f), fin);
            // Govde x boyunca uzayan elipsoid (z yaricapi = y yaricapi): yandan zeplin, ustten disk (UFO) degil.
            Color32[] bc = new Color32[4];
            for (int i = 0; i < 4; i++) bc[i] = body;
            Vector2[] along = new Vector2[5];
            for (int i = 0; i <= 4; i++)
            {
                float phi = Mathf.PI * i / 4f;
                along[i] = new Vector2(Mathf.Sin(phi) * 0.85f, Mathf.Cos(phi) * 1.9f);
            }
            kit.Lathe(along, bc, 9, Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, -90f), Vector3.one));
            DecorFactory.Squash(kit, new Vector3(0.2f, -1.0f, 0f), 0.55f, 0.18f, carrier ? Palette.ObstacleDark : t.CloudShade, 2, 6);
            kit.Sphere(new Vector3(0.2f, -1.4f, 0f), 0.32f, carrier ? DecorFactory.Tone(t.RoadPink, 1.08f) : t.Horizon, 3, 6); // dekor feneri soluk
        }
    }

    /// <summary>Tasiyicinin bir andaki pozu (dunya; SkyDropDirector FlyerBody'ye yazar).</summary>
    public struct CarrierPose
    {
        /// <summary>Govde (X) ve kargonun asili oldugu nokta (CargoX).</summary>
        public float X, CargoX, Y, Z;
        public float PitchDegrees, RollDegrees;
    }

    /// <summary>
    /// Tasiyici ucagin rotasi (saf; ucak engeli gorunur birakir). Poz YALNIZ oyuncu uzakligina
    /// baglidir (MovingBlock ilkesi): u = birakmaya kalan oyuncu metresi (birakmadan sonra negatif), dRel = birakma
    /// uzakligi (Drop: v x 1,2 + 6, hediye: v x 2 + 8). Ayni u ve dRel = ayni poz; hiz yalniz dRel uzerinden girer.
    ///  - Derinlik sabit: ucak oyuncunun dRel + zOff onunde (z = oyuncu z + dRel + zOff): ekranda boyu degismez, birakmada
    ///    tam hedefin (Drop kutusunun ortasi / hediye yuvasi) ustundedir, birakinca ayni derinlikte yana cikar.
    ///  - Yanal: x = seritX - yon x LateralPerMeter x u (oyuncu metresi basina sabit yanal yol: suzulme). Giris ve cikis
    ///    ekranin disinda (<see cref="EdgeMeters"/>: 9:16 kadrajin yari genisligi + ucak + serit + kamera kaymasi).
    ///  - Dikey: yuksek seyir bandi (kargonun alt kenari ekranin <see cref="BandBottom01"/>'inde: ust ucte bir) ve birakma
    ///    yuksekligi (kargonun alti = nesnenin baslangic yuksekligi; ucagin alti ufuk hizasinda, yol nesnelerinin ustunde).
    ///    Gecis kutle-yay-sonumleme: "agir, yumusak suzulme" = SoftSlowHeavy (m 3, k 224, c 45; 1,37 Hz, zeta 0,87),
    ///    kapali cozum (SpringPath) model saniyesinde s = metre / <see cref="MetersPerModelSecond"/>. Dalis, yayin oturma
    ///    suresi kadar (<see cref="DiveSettleSeconds"/>) once baslar ve birakmada tam birakma yuksekligindedir; birakinca ayni
    ///    yay hizini koruyarak hedefi yuksek banda cevirir + yuk bosalinca yukari durtu (<see cref="ReleaseHop"/>).
    ///  - Birakma sarsintisi: yatis "hafif, sekmeli" = LightBouncy (m 0,45, k 128, c 7,6; 2,68 Hz, zeta 0,5) durtu yaniti.
    ///  - ReducedMotion: duz cizgi (sabit birakma yuksekligi, yatis/yunuslama yok); birakma yine olur.
    /// Kamera sabitleri SceneBuilder ile ayni (PlayMode testi gercek kamerayla karsilastirir).
    /// </summary>
    public static class CarrierPath
    {
        // ---- oyun kamerasi (SceneBuilder: LevelCamOffset (0, 5,4, -8,6), bakis (0, 2,3, 14), FOV 60, yakin 5,5) ----
        public const float CamHeight = 5.4f;
        /// <summary>Kamera, Tick'e verilen oyuncu govdesi z'sinin bu kadar gerisinde (Level'de olculdu: 8,8; SceneBuilder 8,6 koke gore).</summary>
        public const float CamBack = 8.8f;
        public static readonly float CamPitch = Mathf.Atan2(5.4f - 2.3f, 14f + 8.6f);
        public const float TanHalfFov = 0.5773503f;
        /// <summary>En genis oyun kadraji: masaustu de 9:16 sutun (PixelRenderer) -> en-boy 0,5625; telefon 0,462.</summary>
        public const float MaxAspect = 0.5625f;
        /// <summary>Kamera x'i oyuncuyu izler (followX 0,75 x serit 4 m).</summary>
        public const float CameraLaneShift = 3f;

        // ---- rota ----
        /// <summary>Oyuncu metresi basina yanal metre (suzulme).</summary>
        public const float LateralPerMeter = 0.5f;
        /// <summary>Yuksek seyirde kargonun alt kenari ekran yuksekliginin bu kesrinde (0 alt, 1 ust): ust ucte birin ustu.</summary>
        public const float BandBottom01 = 0.69f;
        /// <summary>Dis serit hedefinde govdenin ekran merkezine kaymasi (m; govde yari boyu ~2,3-2,7 m: kargo altinda kalir).</summary>
        public const float OuterLaneBodyInset = 1.0f;
        /// <summary>Ucagin alti ile kargonun ustu arasi (m).</summary>
        public const float CargoGap = 0.5f;
        /// <summary>Model saniyesi = oyuncu metresi / 12 (temel kosu hizi): temel hizda yay kendi temposunda oynar.</summary>
        public const float MetersPerModelSecond = 12f;
        /// <summary>SoftSlowHeavy'nin +-%2 oturma suresi (Feel "heavy, soft": 508 ms).</summary>
        public const float DiveSettleSeconds = 0.51f;
        /// <summary>
        /// Dalis boyu (oyuncu metresi): yanal 8 m (iki serit araligi): dis serit hedefinde dalis KARSI kenar seridin ustunde baslar,
        /// yol eksenini bir kez caprazlar, hedef seridin ustunde biter ("dunya bana firlatiyor" hissi onlenir). Dalis yayi bu
        /// boya yayilir (dalis model saniyesi = metre x DiveSettleSeconds / DiveMeters).
        /// </summary>
        public const float DiveMeters = 8f / LateralPerMeter;
        /// <summary>Yuk bosalinca dikey durtu (yuksek bant birimi / model sn).</summary>
        public const float ReleaseHop = 2f;
        /// <summary>Birakma sarsintisi: yatis durtusu (derece / model sn).</summary>
        public const float ReleaseRollKick = 160f;
        /// <summary>Yunuslama (burun) en cok bu kadar (derece); zeplin bunun %30'u. Kuyruk birakilan nesneye inmesin.</summary>
        public const float MaxPitch = 12f;
        /// <summary>Yunuslama kirisi (m, oyuncu metresi): ucak govde boyu (~3,4 m) kadar.</summary>
        public const float PitchChordMeters = 3f;

        /// <summary>Kamerada yatay uzaklik (m): oyuncu ile hedef arasi dRel + zOff + kamera geriligi.</summary>
        public static float CameraDepth(float dRel, float zOff)
        {
            return dRel + zOff + CamBack;
        }

        /// <summary>Kameradan yatay uzakligi depth olan noktanin ekranda viewY01 (0 alt, 1 ust) yuksekliginde gorundugu dunya y'si.</summary>
        public static float WorldYAtScreen(float depth, float viewY01)
        {
            float r = (2f * viewY01 - 1f) * TanHalfFov;
            float sp = Mathf.Sin(CamPitch), cp = Mathf.Cos(CamPitch);
            return CamHeight + depth * (r * cp - sp) / (cp + r * sp);
        }

        /// <summary>
        /// Dunya noktasi (yaricapli) oyun kadrajinda gorunebilir mi (temkinli: kamera seritte kaymis, 9:16 en genis kadraj)?
        /// Kadraj disindaki ucan (ya da yakin duzlemin onundeki) baska rotaya alinabilir: gorunur ucan isinlanmaz.
        /// </summary>
        public static bool MaybeVisible(Vector3 p, float radius, float playerZ)
        {
            float depth = p.z - (playerZ - CamBack);
            if (depth + radius < 5.5f) return false;
            float d = Mathf.Max(depth, 0.1f);
            if (Mathf.Abs(p.x) - radius > TanHalfFov * MaxAspect * d + CameraLaneShift) return false;
            if (p.y - radius > WorldYAtScreen(d, 1f) || p.y + radius < WorldYAtScreen(d, 0f)) return false;
            return true;
        }

        /// <summary>Giris/cikis: ucak |u| bu kadar metredeyken kadraj disinda (9:16, kamera seritte kaymis, ucak yari boyu dahil).</summary>
        public static float EdgeMeters(float dRel, float zOff, float laneX, float planeHalfWidth)
        {
            float half = TanHalfFov * MaxAspect * CameraDepth(dRel, zOff);
            return (half + planeHalfWidth + Mathf.Abs(laneX) + CameraLaneShift) / LateralPerMeter;
        }

        /// <summary>
        /// Dikey bant orani Y(u): 1 = yuksek seyir, 0 = birakma yuksekligi. Birakmadan once yay 1'den 0'a (dalis, birakmada
        /// tam 0), sonra ayni hizla 0'dan 1'e (tirmanis) + yuk bosalinca durtu (dropped). dYdu: u'ya gore turev.
        /// </summary>
        public static float Band(float u, bool dropped, out float dYdu)
        {
            float x, v;
            const float diveMps = DiveMeters / DiveSettleSeconds; // dalista metre / model sn
            float sEnd = DiveMeters / diveMps;
            float xEnd, vEnd;
            SpringPath.Evaluate(SpringPreset.SoftSlowHeavy, 1f, 0f, sEnd, out xEnd, out vEnd);
            float scale = 1f / (1f - xEnd);
            if (u >= DiveMeters)
            {
                dYdu = 0f;
                return 1f;
            }
            if (u >= 0f)
            {
                SpringPath.Evaluate(SpringPreset.SoftSlowHeavy, 1f, 0f, (DiveMeters - u) / diveMps, out x, out v);
                dYdu = -v * scale / diveMps;
                return (x - xEnd) * scale;
            }
            float v0 = vEnd * scale * MetersPerModelSecond / diveMps + (dropped ? ReleaseHop : 0f); // hiz tirmanis model saniyesine
            SpringPath.Evaluate(SpringPreset.SoftSlowHeavy, -1f, v0, -u / MetersPerModelSecond, out x, out v);
            dYdu = -v / MetersPerModelSecond;
            return 1f + x;
        }

        /// <summary>Birakma sarsintisi: yatis (derece), birakmadan sonraki oyuncu metresinden (LightBouncy durtu yaniti).</summary>
        public static float ReleaseRoll(float u)
        {
            if (u >= 0f) return 0f;
            float x, v;
            SpringPath.Evaluate(SpringPreset.LightBouncy, 0f, ReleaseRollKick, -u / MetersPerModelSecond, out x, out v);
            return x;
        }

        /// <summary>
        /// Poz. playerZ: oyuncu z'si; laneX/dir: hedef serit ve yon (+1 saga); yLow/yHigh: birakma ve yuksek seyir govde y'si;
        /// pitchFactor: yunuslama orani (ucak 1, zeplin 0,3); dropped: yuk birakildi (sarsinti var).
        /// </summary>
        public static CarrierPose Pose(float u, float playerZ, float dRel, float zOff, float laneX, float dir, float yLow, float yHigh,
            float pitchFactor, bool dropped, bool reducedMotion)
        {
            CarrierPose p;
            p.CargoX = laneX - dir * LateralPerMeter * u;
            // Dis seritte govde ekran merkezine kayar (kamera karsi seritte ve yol yana kivrikken kesilmesin); kargo govdenin
            // dis yarisinin altinda, serit merkezinde asili kalir.
            p.X = p.CargoX - Mathf.Sign(laneX) * (Mathf.Abs(laneX) > 0.5f ? OuterLaneBodyInset : 0f);
            p.Z = playerZ + dRel + zOff;
            if (reducedMotion)
            {
                p.Y = yLow;
                p.PitchDegrees = 0f;
                p.RollDegrees = 0f;
                return p;
            }
            float unused;
            float band = Band(u, dropped, out unused);
            float span = yHigh - yLow;
            p.Y = yLow + band * span;
            // Burun, govde boyu kadar (PitchChordMeters) kirisin egimini izler: rota surekli oldugundan tutum da sureklidir
            // (yay hedefi birakmada 0'dan 1'e donunce ivme sicrar; anlik egim tek karede donerdi). Yuk bosalma durtusu yalniz
            // yukseklige girer. Oyuncu ilerledikce u azalir: yanal LateralPerMeter, dikey -egim x span (burun yukari +).
            float ahead = Band(u - PitchChordMeters * 0.5f, false, out unused);
            float behind = Band(u + PitchChordMeters * 0.5f, false, out unused);
            float pitch = Mathf.Atan2((ahead - behind) / PitchChordMeters * span, LateralPerMeter) * Mathf.Rad2Deg;
            p.PitchDegrees = Mathf.Clamp(pitch, -MaxPitch, MaxPitch) * pitchFactor;
            p.RollDegrees = dropped ? ReleaseRoll(u) : 0f;
            return p;
        }
    }


    /// <summary>
    /// Bir ucanin davranisi (kutle + yay + sonumleme; elle sure/ease yok). Uc mod:
    ///  - Bosta (dekor): yan yana duz bir gecis (x, sabit yanal hiz yayindan: SoftSlowHeavy), z oyuncuyu yayla izler
    ///    (SoftSlowHeavy, sonumlu: oyuncu hizlaninca geride kalir), yukseklik AirySoft yayi. Gorunur alanin disindaki
    ///    kenara varinca doner (ya da kapanir): kenar gorunmez, kesme yok.
    ///  - Tasiyici (Carrying): altinda kargo (birakacagi nesnenin kopyasi, birakma olceginde) asili; poz disaridan
    ///    (<see cref="CarrierPath"/>, oyuncu uzakligina bagli) <see cref="PoseCarry"/> ile yazilir.
    ///  - Cikis (Exiting): birakti (ya da birakmadan vazgecti), ayni rotada kadraj disina cikar; SkyDropDirector kapatir.
    /// Hafif salinimlar (bosta suzulme, yatis, kanat cirpma) SwayBody (kutle 0,35, az sonumlu yay); ReducedMotion'da hepsi
    /// durur: ucan duz cizgide suzulur (kanat/salinim yok), olcek tam.
    /// </summary>
    public sealed class FlyerBody
    {
        private static readonly float[] Cruise = { 1.0f, 3.2f, 3.8f, 0.9f };
        private static readonly float[] BaseY = { 8.5f, 24.3f, 9.8f, 9.4f };
        private static readonly float[] Ahead = { 50f, 50f, 46f, 55f };
        // Gorunur buyukluk (olcek): telefon dikey kadrajinda ~%15-25 genislik (ucak ~6,6 m acikliginda, balon kumesi ~6 m, kus suru ~9 m, zeplin ~8 m).
        private static readonly float[] Size = { 2.0f, 2.4f, 2.6f, 2.1f };
        private static readonly float[] JitterM = { 1.2f, 0.25f, 1.2f, 1.2f };
        private static readonly float[] BobMeters = { 0.5f, 0.25f, 0.5f, 0.4f };
        private static readonly float[] RollDegrees = { 4f, 4f, 0f, 2f };

        /// <summary>Turun gorunur olcegi (mesh x olcek).</summary>
        public static float SizeOf(FlyerKind kind) { return Size[(int)kind]; }

        /// <summary>
        /// Kagit ucagin ekranda yatay penceresi (telefon dikeyi, ekran genisligi kesri). Gemi (BiomeBackdrop BoatX = -0,45
        /// yari genislik kesri) ekranda ~%27,5'te; ucak merkezi gemiden en az <see cref="PlaneBoatGap01"/> uzakta ve gemi
        /// yelkeninin sag kenarinin (~%49) sagindan baslar: pencere [PlaneMinScreen01, kadraj sagi]. Ucak sola kadar gelip bu
        /// sinirda yay (SoftSlowHeavy) ile doner; gemiye ve gunes diskinin ustundeki banda girmez.
        /// </summary>
        public const float PlaneMinScreen01 = 0.72f;
        public const float BoatScreen01 = 0.275f;
        public const float PlaneBoatGap01 = 0.25f;

        // Telefon dikey kadraji: yatay yari genislik = tan(30 derece) x 0,462 = 0,2667 x derinlik (kamera 8,6 m geride).
        private const float ViewHalfWidthPerMeter = 0.2667f;

        /// <summary>Ucagin sola donus x siniri (m): PlaneMinScreen01 ekran kesrine karsilik gelen dunya x'i.</summary>
        public static float PlaneMinX
        {
            get { return (2f * PlaneMinScreen01 - 1f) * ViewHalfWidthPerMeter * (Ahead[1] + 8.6f); }
        }

        /// <summary>Ucagin x'inin ekran kesri (0..1; kamera x = 0).</summary>
        public static float PlaneScreen01(float x)
        {
            return 0.5f + x / (2f * ViewHalfWidthPerMeter * (Ahead[1] + 8.6f));
        }

        /// <summary>Tasiyici ucanin olcegi: uzak dekor ucanlardan buyuk okunur, kadraji kaplamaz (0,6 -> 0,75); cikista da ayni.</summary>
        public const float CarryScale = 0.75f;

        /// <summary>Zeplin tasiyicinin olcegi: govdesi kagit ucaktan iri (5,4 m), 0,75'te dis seritte kadrajdan tasiyordu.</summary>
        public const float BlimpCarryScale = 0.6f;

        /// <summary>Turun tasima olcegi.</summary>
        public static float CarryScaleOf(FlyerKind kind) { return kind == FlyerKind.LanternBlimp ? BlimpCarryScale : CarryScale; }

        /// <summary>Kadraj icinde gec alinan tasiyicinin yay baslangic olcegi (gorunur yerde yayla belirir).</summary>
        public const float PopInScale = 0.05f;

        private readonly GameObject _go;
        private readonly Transform _t;
        private readonly MeshFilter _mf;
        private readonly MeshRenderer _r;
        private readonly GameObject _cargoGo;
        private readonly Transform _cargo;
        private readonly MeshFilter _cargoMf;
        private readonly MeshRenderer _cargoR;
        private readonly Spring _z = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _y = SpringPresets.Create(SpringPreset.AirySoft);
        private readonly Spring _vx = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _pop = SpringPresets.Create(SpringPreset.LightSnappy);
        // Yon cevirme yayi: agir ve sonumlu (kutle 3, 0,58 Hz, zeta 0,91): ucak yatik bir donusle doner, ani donmez.
        private readonly Spring _face = new Spring(3f, 40f, 20f);
        private readonly SwayBody _bob = new SwayBody(0.35f, 0.15f, 0.4f, 1f);
        private readonly SwayBody _flap = new SwayBody(0.35f, 1.2f, 0.35f, 1f);

        private float _idleX;
        private float _dir = 1f;
        private int _pass;
        private float _baseY;
        private float _edge;
        private float _cargoScale = 1f;
        private float _cargoTop;       // kargo ustu, kargo orijinine gore (olcekli)
        private float _cargoMidZ;      // kargo orta z'si, orijine gore (olcekli)
        private readonly GameObject _tetherGo;
        private readonly Transform _tether;
        private readonly MeshRenderer _tetherR;
        // Kargo sarkac acisi (derece, ekran duzleminde): "hafif, sekmeli" LightBouncy (m 0,45, k 128, c 7,6; 2,68 Hz, zeta 0,5).
        // Hedef ucagin yunuslamasinin -%60'i: ucak dalarken kargo geride kalir, duzlesince sallanip oturur.
        private readonly Spring _swing = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
        private float _swingTarget;

        public FlyerKind Kind { get; private set; }
        public bool Active { get; private set; }

        /// <summary>Kargo tasiyor (henuz birakmadi).</summary>
        public bool Carrying { get; private set; }

        /// <summary>Birakti (ya da vazgecti), rotasinda kadraj disina cikiyor (poz hala disaridan).</summary>
        public bool Exiting { get; private set; }

        /// <summary>Tasiyici ya da cikista: SkyDropDirector'un rotasinda (bosta dekor degil).</summary>
        public bool Owned { get { return Carrying || Exiting; } }

        public float Direction { get { return _dir; } }

        /// <summary>Bosta dekor yer aciyor: olcek yayla 0'a iner, kuculunce kapatilir (gorunur yerde isinlanma yok).</summary>
        public bool Dismissed { get; private set; }

        /// <summary>Gorunur yaricap (m; olcekli govde yari boyu, temkinli).</summary>
        public float Radius { get { return 2f * Size[(int)Kind] * (Owned ? CarryScaleOf(Kind) : 1f); } }

        /// <summary>Bosta mod gorunur alanin disindaki kenara vardi (yon cevrilmeli ya da kapanmali).</summary>
        public bool EdgeReached { get; private set; }

        public GameObject GameObject { get { return _go; } }
        public Transform Transform { get { return _t; } }
        public MeshRenderer Renderer { get { return _r; } }
        public float Lateral { get { return _t.position.x; } }

        /// <summary>Altta asili kargo (birakacagi nesnenin kopyasi; collider yok).</summary>
        public Transform Cargo { get { return _cargo; } }
        public MeshRenderer CargoRenderer { get { return _cargoR; } }
        public bool CargoVisible { get { return _cargoR.enabled; } }

        public FlyerBody(string name, Transform parent)
        {
            _go = FlyerFactory.Create(name, parent);
            _t = _go.transform;
            _mf = _go.GetComponent<MeshFilter>();
            _r = _go.GetComponent<MeshRenderer>();

            _cargoGo = new GameObject(name + "_Cargo");
            if (parent != null) _cargoGo.transform.SetParent(parent, false);
            _cargo = _cargoGo.transform;
            _cargoMf = _cargoGo.AddComponent<MeshFilter>();
            _cargoR = _cargoGo.AddComponent<MeshRenderer>();
            _cargoR.sharedMaterial = OutlineShell.Material; // dusen nesneyle ayni tek pasli malzeme (dinamik toplu cizim)
            _cargoR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _cargoR.receiveShadows = false;
            _cargoR.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _cargoR.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _cargoR.enabled = false;

            _tetherGo = new GameObject(name + "_Tether");
            if (parent != null) _tetherGo.transform.SetParent(parent, false);
            _tether = _tetherGo.transform;
            _tetherGo.AddComponent<MeshFilter>().sharedMesh = FlyerFactory.TetherMesh;
            _tetherR = _tetherGo.AddComponent<MeshRenderer>();
            _tetherR.sharedMaterial = OutlineShell.Material;
            _tetherR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tetherR.receiveShadows = false;
            _tetherR.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _tetherR.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _tetherR.enabled = false;
        }

        /// <summary>Kargoyu govdeye baglayan ip (koyu, ~1 ic piksel; collider yok).</summary>
        public Transform Tether { get { return _tether; } }
        public bool TetherVisible { get { return _tetherR.enabled; } }

        /// <summary>Kargonun sarkac acisi (derece).</summary>
        public float SwingDegrees { get { return _swing.Value; } }

        private static float Jitter(int pass, int salt)
        {
            return (float)GiftLogic.Roll(pass, salt, 7) * 2f - 1f;
        }

        private void SetKind(FlyerKind kind)
        {
            // Tasiyici biyom tonlu mesh tasimis olabilir: dekor her zaman kendi mesh'ine doner (atama, ayirma yok).
            _mf.sharedMesh = FlyerFactory.GetMesh(kind);
            Kind = kind;
        }

        /// <summary>Bosta mod: kenardan iceri dogru gecisle baslar (gorunmez baslangic).</summary>
        public void StartIdle(FlyerKind kind, float playerZ, float side, int seed)
        {
            SetKind(kind);
            Active = true;
            Dismissed = false;
            Carrying = false;
            Exiting = false;
            EdgeReached = false;
            _cargoR.enabled = false;
            _tetherR.enabled = false;
            _pass = seed;
            _dir = side >= 0f ? -1f : 1f;
            if (kind == FlyerKind.PaperPlane) _dir = -1f; // ucak daima sagdan girer (pencere sagda)
            _face.Snap(_dir);
            _edge = EdgeFor(kind);
            _idleX = -_dir * _edge;
            _baseY = BaseY[(int)kind] + Jitter(_pass, 1) * JitterM[(int)kind];
            _z.Snap(playerZ + Ahead[(int)kind]);
            _y.Snap(_baseY);
            _vx.Snap(_dir * Cruise[(int)kind]);
            _pop.Snap(1f);
            _bob.Rest(Mathf.Repeat(0.37f * seed, 1f));
            _flap.Rest(Mathf.Repeat(0.61f * seed, 1f));
            Apply(false);
            _r.enabled = true;
        }

        /// <summary>
        /// Tasiyici mod: govde (biyomun tasiyici mesh'i) + altinda kargo (cargoMesh, cargoScale olceginde). popIn: kadraj icinde
        /// gec alindi, olcek PopInScale'den yayla buyur; degilse (kadraj disinda giris) dogrudan CarryScale.
        /// Poz ilk PoseCarry ile yazilir.
        /// </summary>
        public void StartCarry(FlyerKind kind, Mesh body, Mesh cargoMesh, float cargoScale, float dir, bool popIn, bool reduced)
        {
            Kind = kind;
            _mf.sharedMesh = body != null ? body : FlyerFactory.GetMesh(kind);
            Active = true;
            Dismissed = false;
            Carrying = true;
            Exiting = false;
            EdgeReached = false;
            _dir = dir >= 0f ? 1f : -1f;
            _face.Snap(_dir);
            _pop.Snap(reduced || !popIn ? CarryScaleOf(kind) : PopInScale);
            _cargoScale = cargoScale;
            _cargoMf.sharedMesh = cargoMesh;
            _cargo.localScale = new Vector3(cargoScale, cargoScale, cargoScale);
            _cargoR.enabled = cargoMesh != null;
            _tetherR.enabled = cargoMesh != null;
            if (cargoMesh != null)
            {
                Bounds cb = cargoMesh.bounds;
                _cargoTop = cb.max.y * cargoScale;
                _cargoMidZ = cb.center.z * cargoScale;
            }
            _swing.Snap(0f);
            _swingTarget = 0f;
            _r.enabled = true;
        }

        /// <summary>Tasiyici/cikis pozu (dunya) ve kargonun kok konumu (kargo dik asili, donmez).</summary>
        public void PoseCarry(CarrierPose pose, float cargoY, float cargoZ, bool reduced)
        {
            if (!Owned) return;
            _t.SetPositionAndRotation(new Vector3(pose.X, pose.Y, pose.Z), CarryRotation(pose, reduced));
            ApplyCarryScale(reduced);
            _swingTarget = reduced ? 0f : -0.6f * pose.PitchDegrees;
            if (!_cargoR.enabled) return;
            // Ip govde orijininden (govde onu ortur) kargonun ust ortasina; kargo ipin ucunda sarkac gibi doner (ekran duzlemi).
            Vector3 attach = new Vector3(pose.X, pose.Y, cargoZ + _cargoMidZ);
            Vector3 top0 = new Vector3(pose.CargoX, cargoY + _cargoTop, cargoZ + _cargoMidZ);
            Quaternion swing = reduced ? Quaternion.identity : Quaternion.AngleAxis(_swing.Value, Vector3.forward);
            Vector3 top = attach + swing * (top0 - attach);
            _cargo.SetPositionAndRotation(top - swing * new Vector3(0f, _cargoTop, _cargoMidZ), swing);
            Vector3 rope = top - attach;
            float len = rope.magnitude;
            _tether.SetPositionAndRotation(attach, len > 1e-4f ? Quaternion.FromToRotation(Vector3.down, rope / len) : Quaternion.identity);
            _tether.localScale = new Vector3(FlyerFactory.TetherWidth, len, 1f);
        }

        private Quaternion CarryRotation(CarrierPose pose, bool reduced)
        {
            Quaternion rest = CarryRest(Kind, _dir);
            if (reduced) return rest;
            // Burun yerel +x: yunuslama yerel z ekseninde (burun yukari +; yon ne olursa olsun yerel cercevede), yatis burun ekseninde.
            float yaw = Kind == FlyerKind.LanternBlimp ? (_dir > 0f ? -10f : -170f) : (_dir > 0f ? -15f : -165f);
            float bank = Kind == FlyerKind.LanternBlimp ? 0f : CarrierBankDegrees * _dir;
            return Quaternion.Euler(0f, yaw, 0f) * Quaternion.AngleAxis(pose.PitchDegrees, Vector3.forward)
                   * Quaternion.AngleAxis(bank + pose.RollDegrees, Vector3.right);
        }

        /// <summary>
        /// Kagit ucak tasiyicinin sabit yatisi (derece; 30 -> 20, koyu omurga yandan okunsun): kamera ucakla
        /// neredeyse ayni yukseklikte, duz ucak kenardan ince bir cizgi gorunur; acik krem alt yuz kameraya ~30 derece doner (koyu kontur kopyasi ustte, arkada kalir), silueti okunur. Zeplin hacimli: yatis yok.
        /// </summary>
        public const float CarrierBankDegrees = 20f;

        /// <summary>Tasiyicinin yunuslama/sarsintisiz duruşu (yon, yaw ve sabit yatis).</summary>
        public static Quaternion CarryRest(FlyerKind kind, float dir)
        {
            float yaw = kind == FlyerKind.LanternBlimp ? (dir > 0f ? -10f : -170f) : (dir > 0f ? -15f : -165f);
            float bank = kind == FlyerKind.LanternBlimp ? 0f : CarrierBankDegrees * (dir > 0f ? 1f : -1f);
            return Quaternion.Euler(0f, yaw, 0f) * Quaternion.AngleAxis(bank, Vector3.right);
        }

        private void ApplyCarryScale(bool reduced)
        {
            float cs = CarryScaleOf(Kind);
            float s = (reduced ? cs : Mathf.Clamp(_pop.Value, 0f, cs * 1.1f)) * Size[(int)Kind];
            _t.localScale = new Vector3(s, s, s);
        }

        /// <summary>
        /// Birakti (dropCargo: kargo gizlenir, nesne SkyDropDirector'da dogar) ya da vazgecti (kargo tasimaya devam eder):
        /// tasiyicidan cikis moduna gecer; rota ayni (konum atlamaz).
        /// </summary>
        public void Release(bool reduced, bool dropCargo)
        {
            if (!Carrying) return;
            Carrying = false;
            Exiting = true;
            if (dropCargo) { _cargoR.enabled = false; _tetherR.enabled = false; }
        }

        /// <summary>Bosta dekoru cekilmeye gonderir (LightSnappy ile 0 olcege; ReducedMotion'da hemen). Kuculunce EdgeReached.</summary>
        public void Dismiss(bool reduced)
        {
            if (!Active || Owned) return;
            Dismissed = true;
            if (reduced) EdgeReached = true;
        }

        /// <summary>Kenarda: yeni tur ile geri cevir (gorunmez kenarda).</summary>
        public void Turn(FlyerKind kind)
        {
            SetKind(kind);
            EdgeReached = false;
            _dir = -_dir;
            _pop.Snap(1f);
            _face.Snap(_dir);
            _edge = EdgeFor(kind);
            _idleX = -_dir * _edge;
            _baseY = BaseY[(int)kind] + Jitter(++_pass, 3) * JitterM[(int)kind];
            _y.Snap(_baseY);
            _vx.Snap(_dir * Cruise[(int)kind]);
        }

        public void Deactivate()
        {
            Active = false;
            Carrying = false;
            Exiting = false;
            Dismissed = false;
            EdgeReached = false;
            _r.enabled = false;
            _cargoR.enabled = false;
            _tetherR.enabled = false;
        }

        // Gorunur yari genislik ~ 0,27 x (uzaklik + 8,6) (telefon dikey kadraj); kenar bunun disinda.
        private static float EdgeFor(FlyerKind kind)
        {
            if (kind == FlyerKind.PaperPlane) return ViewHalfWidthPerMeter * (Ahead[1] + 8.6f) + 1.6f * Size[1];
            return 0.3f * (Ahead[(int)kind] + 8.6f) + 2f + 2f * Size[(int)kind];
        }

        public void Tick(float dt, float playerZ, bool reduced)
        {
            if (!Active) return;
            if (Owned)
            {
                // Poz disaridan (uzakliga bagli); burada yalniz olcek yayi (kadraj icinde gec alininca belirme).
                if (reduced) { _pop.Snap(CarryScaleOf(Kind)); _swing.Snap(0f); }
                else { _pop.Step(CarryScaleOf(Kind), dt); _swing.Step(_swingTarget, dt); }
                ApplyCarryScale(reduced);
                return;
            }
            int k = (int)Kind;
            if (Kind == FlyerKind.PaperPlane && _dir < 0f && _idleX < PlaneMinX)
            {
                if (reduced) { _idleX = _edge; _vx.Snap(_dir * Cruise[k]); } // reduced-motion: donmez; sinirda sagdan yeniden dogar (yon ve yaw ayni)
                else _dir = 1f; // pencere siniri: yay ile don
            }
            _face.Step(_dir, dt);
            float vx = _vx.Step(_dir * Cruise[k], dt);
            _idleX += vx * dt;
            float x = _idleX;
            float y = _y.Step(_baseY, dt);
            float z = _z.Step(playerZ + Ahead[k], dt);
            if (_dir > 0f ? _idleX > _edge : _idleX < -_edge) EdgeReached = true;
            _bob.Step(dt, reduced);
            _flap.Step(dt, reduced);
            _pop.Step(Dismissed ? 0f : 1f, dt);
            if (Dismissed && _pop.Value < 0.03f) EdgeReached = true;
            Apply(reduced, x, y, z);
        }

        private void Apply(bool reduced)
        {
            Apply(reduced, _idleX, _y.Value, _z.Value);
        }

        private void Apply(bool reduced, float x, float y, float z)
        {
            int k = (int)Kind;
            float bob = reduced ? 0f : _bob.Normalized;
            float roll = bob * RollDegrees[k];
            float yaw;
            float sy = 1f;
            switch (Kind)
            {
                case FlyerKind.PaperPlane: yaw = -15f - 150f * (1f - (reduced ? _dir : _face.Value)) * 0.5f; break; // neredeyse yandan: ok ucu silueti okunur
                case FlyerKind.LanternBlimp: yaw = _dir > 0f ? -10f : -170f; break;
                case FlyerKind.BirdFlock:
                    yaw = _dir > 0f ? 0f : 180f;
                    // Kanat cirpma: V'lerin yuksekligi (ReducedMotion'da tam boy).
                    sy = reduced ? 1f : 0.7f + 0.3f * (0.5f + 0.5f * _flap.Normalized);
                    break;
                default: yaw = 0f; break;
            }
            float s = (reduced ? 1f : Mathf.Clamp(_pop.Value, 0f, 1.05f)) * Size[k];
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(Kind == FlyerKind.Balloons || Kind == FlyerKind.LanternBlimp ? 0f : roll, 0f, Kind == FlyerKind.Balloons || Kind == FlyerKind.LanternBlimp ? roll : 0f);
            _t.SetPositionAndRotation(new Vector3(x, y + bob * BobMeters[k], z), rot);
            _t.localScale = new Vector3(s, s * sy, s);
        }
    }
}
