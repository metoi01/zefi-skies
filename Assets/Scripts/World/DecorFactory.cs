using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Biyom dekoru ve uzak dev nesneler (dunya cesitliligi). Sira biyom sirasidir (ThemeData.All).</summary>
    public enum DecorKind
    {
        // 0 Sabah
        LollipopTree = 0,
        CottonBush = 1,
        // 1 Nane
        BalloonCluster = 2,
        MintSapling = 3,
        // 2 Gun batimi
        SunDisc = 4,
        PennantPole = 5,
        // 3 Alacakaranlik
        Aurora = 6,
        SnowMound = 7,
        // 4 Gece
        Stars = 8,
        CrescentMoon = 9,
        // Uzak dev nesneler (biyom 1..4)
        TeapotIsland = 10,
        PaperBoat = 11,
        SnowGlobe = 12,
        Zeppelin = 13
    }

    /// <summary>
    /// Biyoma ozgu dekor ve uzak dev nesne fabrikasi. Yalniz ilkel sekiller (MeshKit: tornalar, kureler, simit, duz
    /// dortgenler), collider yok, kontursuz. Renkler biyomun ThemeData.At(biyom) alanlarindan (yeni hex yok; gerekirse
    /// <see cref="Tone"/> ile en cok +-%8 parlaklik). Mesh'ler paylasilir (statik, bir kez kurulur).
    ///
    /// Iki aile:
    ///  - Dunya dekoru (lolipop agaci, pamuk seker calisi, balon kumesi, nane fidani, bayrakli direk, kar yigini):
    ///    PixelToon (WorldMaterials.Plain), BiomeDecorRing yolun kenarinda ve gokte akitir.
    ///  - Ufuk nesneleri (gunes diski, dev cay danligi, kagit gemi, kar kuresi, zeplin; aurora/yildiz/ay Sky/'da):
    ///    kameraya bagli, duz renkli (Sprites/Default), egrilmez; her katmanin kendi cizim sirasi vardir.
    /// </summary>
    public static class DecorFactory
    {
        public const int BiomeCount = 5;
        public const int KindCount = 14;

        // Ufuk nesnelerinin cizim katmanlari (arkadan one): ZWrite kapali oldugundan sira malzeme kuyrugundan gelir.
        public const int LayerSun = 0;
        public const int LayerAurora = 1;
        public const int LayerGiant = 2;
        public const int LayerStars = 3;
        public const int LayerMoon = 4;
        public const int LayerCount = 5;

        // Cizim sirasi (malzeme kuyrugu; ZWrite kapali): yildiz + ay bulutlarin ARKASINDA (1000-2000 arasi, tek malzeme);
        // gunes, dev nesneler ve aurora bulutlardan (Sprites/Default, 3000) SONRA cizilir (tek malzeme): silueti bulut kesmez.
        // Ayni kuyruktaki katmanlar ayni malzemeyi paylasir (BiomeBackdrop bunlari tek mesh'te birlestirir).
        private static readonly int[] BackdropQueues = { 3002, 3002, 3002, 1501, 1501 };

        private static readonly DecorKind[][] Pairs =
        {
            new[] { DecorKind.LollipopTree, DecorKind.CottonBush },
            new[] { DecorKind.BalloonCluster, DecorKind.MintSapling },
            new[] { DecorKind.SunDisc, DecorKind.PennantPole },
            new[] { DecorKind.Aurora, DecorKind.SnowMound },
            new[] { DecorKind.Stars, DecorKind.CrescentMoon }
        };

        private static readonly Mesh[] Meshes = new Mesh[KindCount];
        private static readonly Material[] BackdropMaterials = new Material[LayerCount];
        private static Material _worldDecor;

        /// <summary>Biyomun iki dekoru.</summary>
        public static DecorKind[] DecorOf(int biome)
        {
            return Pairs[Wrap(biome)];
        }

        /// <summary>Biyomun uzak dev nesnesi; Sabah'ta (ogretici) yok.</summary>
        public static bool GiantOf(int biome, out DecorKind kind)
        {
            switch (Wrap(biome))
            {
                case 1: kind = DecorKind.TeapotIsland; return true;
                case 2: kind = DecorKind.PaperBoat; return true;
                case 3: kind = DecorKind.SnowGlobe; return true;
                case 4: kind = DecorKind.Zeppelin; return true;
                default: kind = DecorKind.TeapotIsland; return false;
            }
        }

        /// <summary>Kinds'in ait oldugu biyom.</summary>
        public static int BiomeOf(DecorKind kind)
        {
            switch (kind)
            {
                case DecorKind.LollipopTree:
                case DecorKind.CottonBush: return 0;
                case DecorKind.BalloonCluster:
                case DecorKind.MintSapling:
                case DecorKind.TeapotIsland: return 1;
                case DecorKind.SunDisc:
                case DecorKind.PennantPole:
                case DecorKind.PaperBoat: return 2;
                case DecorKind.Aurora:
                case DecorKind.SnowMound:
                case DecorKind.SnowGlobe: return 3;
                default: return 4;
            }
        }

        /// <summary>Yolun kenarinda ve gokte akan dunya dekoru mu (aksi halde kameraya bagli ufuk nesnesi)?</summary>
        public static bool IsWorldDecor(DecorKind kind)
        {
            switch (kind)
            {
                case DecorKind.LollipopTree:
                case DecorKind.CottonBush:
                case DecorKind.BalloonCluster:
                case DecorKind.MintSapling:
                case DecorKind.PennantPole:
                case DecorKind.SnowMound: return true;
                default: return false;
            }
        }

        /// <summary>Paylasilan mesh. Aurora/Stars/CrescentMoon Sky/'da kurulur: null doner.</summary>
        public static Mesh GetMesh(DecorKind kind)
        {
            int i = (int)kind;
            if (Meshes[i] == null)
            {
                MeshKit kit = new MeshKit();
                if (!Build(kind, kit)) return null;
                Meshes[i] = kit.ToMesh("Decor_" + kind);
            }
            return Meshes[i];
        }

        /// <summary>
        /// Dunya dekoru malzemesi: Bendrunner/PixelToonPlain (yalniz TOON pasi; PixelToon'un OUTLINE pasi LightMode etiketsiz
        /// oldugundan SetShaderPassEnabled ile kapanmaz ve _OutlineWidth = 0 pasi kapatmaz, bos bir draw call daha uretir).
        /// Boylece dekorun tamami tek draw call. Shader bulunamazsa (yedek) Plain kopyasi.
        /// </summary>
        public static Material WorldDecorMaterial
        {
            get
            {
                if (_worldDecor == null)
                {
                    Shader plain = Shader.Find(PlainShaderName);
                    if (plain != null)
                    {
                        _worldDecor = new Material(plain) { name = "WorldDecor" };
                        _worldDecor.SetColor("_BaseColor", Color.white);
                        _worldDecor.SetColor("_ShadeMid", new Color(0.86f, 0.83f, 0.92f, 1f));
                        _worldDecor.SetColor("_ShadeDark", new Color(0.66f, 0.62f, 0.78f, 1f));
                        _worldDecor.SetFloat("_DitherAmount", 0.5f);
                        _worldDecor.SetFloat("_UseVertexColor", 1f);
                    }
                    else
                    {
                        _worldDecor = new Material(WorldMaterials.Plain) { name = "WorldDecor" };
                    }
                }
                return _worldDecor;
            }
        }

        public const string PlainShaderName = "Bendrunner/PixelToonPlain";

        /// <summary>Ufuk nesnesi malzemesi (duz renk, kose rengi). Ayni kuyruga giden katmanlar ayni malzemeyi paylasir.</summary>
        public static Material BackdropMaterial(int layer)
        {
            layer = Mathf.Clamp(layer, 0, LayerCount - 1);
            int slot = BackdropQueues[layer] < 2000 ? 1 : 0;
            if (BackdropMaterials[slot] == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Unlit/Transparent Cutout");
                Material m = new Material(sh) { name = "Backdrop" + (slot == 1 ? "Behind" : "Front") };
                m.renderQueue = BackdropQueues[layer];
                BackdropMaterials[slot] = m;
            }
            return BackdropMaterials[slot];
        }

        /// <summary>Butun paylasilan mesh'leri onceden kurar (ilk gorunumde takilma ve kosu icinde GC olmasin).</summary>
        public static void Warm()
        {
            for (int i = 0; i < KindCount; i++) GetMesh((DecorKind)i);
        }

        /// <summary>Renk +-%8 parlaklik (k 0,92..1,08): yeni hex yok, ayni tonun acigi/koyusu.</summary>
        public static Color32 Tone(Color32 c, float k)
        {
            k = Mathf.Clamp(k, 0.92f, 1.08f);
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * k), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * k), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * k), 0, 255),
                255);
        }

        // ---------------------------------------------------------------- yardimci sekiller (IslandFactory de kullanir)

        /// <summary>Basik kure (elipsoid): rx yatay, ry dikey yaricap.</summary>
        public static void Squash(MeshKit kit, Vector3 center, float rx, float ry, Color32 color, int rings, int sides)
        {
            Vector2[] profile = new Vector2[rings + 1];
            Color32[] colors = new Color32[rings];
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * i / rings;
                profile[i] = new Vector2(Mathf.Sin(phi) * rx, Mathf.Cos(phi) * ry);
                if (i < rings) colors[i] = color;
            }
            kit.Lathe(profile, colors, sides, Matrix4x4.Translate(center));
        }

        /// <summary>Kapakli silindir: taban y = 0, tepe y = height (m ile yerlestirilir).</summary>
        public static void Cylinder(MeshKit kit, float radius, float height, Color32 color, int sides, Matrix4x4 m)
        {
            Vector2[] profile = { new Vector2(0f, height), new Vector2(radius, height), new Vector2(radius, 0f), new Vector2(0f, 0f) };
            kit.Lathe(profile, new[] { color, color, color }, sides, m);
        }

        /// <summary>Koni: taban y = 0, uc y = height.</summary>
        public static void Cone(MeshKit kit, float radius, float height, Color32 color, int sides, Matrix4x4 m)
        {
            Vector2[] profile = { new Vector2(0f, height), new Vector2(radius, 0f), new Vector2(0f, 0f) };
            kit.Lathe(profile, new[] { color, color }, sides, m);
        }

        /// <summary>Duz disk (y ekseni yukari bakar); m ile kameraya cevrilir.</summary>
        public static void Disc(MeshKit kit, float radius, Color32 color, int sides, Matrix4x4 m)
        {
            Vector2[] profile = { new Vector2(0f, 0f), new Vector2(radius, 0f) };
            kit.Lathe(profile, new[] { color }, sides, m);
        }

        /// <summary>Disk y ekseninden kameraya (-Z) bakacak sekilde XY duzlemine yatirir.</summary>
        public static readonly Matrix4x4 FaceCamera = Matrix4x4.Rotate(Quaternion.Euler(-90f, 0f, 0f));

        /// <summary>XY duzleminde (-Z'ye bakan) duz ucgen.</summary>
        public static void Tri(MeshKit kit, Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            kit.FlatQuad(a, b, c, c, Vector3.back, color);
        }

        /// <summary>XY duzleminde (-Z'ye bakan) duz dortgen.</summary>
        public static void Flat(MeshKit kit, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            kit.FlatQuad(a, b, c, d, Vector3.back, color);
        }

        /// <summary>Iki iplik arasi cubuk: a'dan b'ye ince silindir (ip).</summary>
        public static void Rod(MeshKit kit, Vector3 a, Vector3 b, float radius, Color32 color, int sides)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, d / len);
            Vector2[] profile = { new Vector2(radius, len), new Vector2(radius, 0f) };
            kit.Lathe(profile, new[] { color }, sides, Matrix4x4.TRS(a, rot, Vector3.one));
        }

        /// <summary>Kucuk ada kaidesi: ust cim, alt toprak (dekorun ayaginin altinda). Orijin = ust yuz.</summary>
        public static void Puck(MeshKit kit, float radius, Color32 grass, Color32 soil)
        {
            Vector2[] profile =
            {
                new Vector2(0f, 0f), new Vector2(radius, -0.06f), new Vector2(radius, -0.2f),
                new Vector2(radius * 0.55f, -0.62f), new Vector2(0f, -0.95f)
            };
            kit.Lathe(profile, new[] { grass, soil, soil, soil }, 9, Matrix4x4.identity);
        }

        // ---------------------------------------------------------------- mesh kurulumu

        private static int Wrap(int biome)
        {
            return ((biome % BiomeCount) + BiomeCount) % BiomeCount;
        }

        private static bool Build(DecorKind kind, MeshKit kit)
        {
            switch (kind)
            {
                case DecorKind.LollipopTree: BuildLollipop(kit); return true;
                case DecorKind.CottonBush: BuildCottonBush(kit); return true;
                case DecorKind.BalloonCluster: BuildBalloons(kit); return true;
                case DecorKind.MintSapling: BuildSapling(kit); return true;
                case DecorKind.SunDisc: BuildSun(kit); return true;
                case DecorKind.PennantPole: BuildPennant(kit); return true;
                case DecorKind.SnowMound: BuildSnowMound(kit); return true;
                case DecorKind.TeapotIsland: BuildTeapot(kit); return true;
                case DecorKind.PaperBoat: BuildPaperBoat(kit); return true;
                case DecorKind.SnowGlobe: BuildSnowGlobe(kit); return true;
                case DecorKind.Zeppelin: BuildZeppelin(kit); return true;
                default: return false; // Aurora, Stars, CrescentMoon: Sky/
            }
        }

        // Sabah: ince cubuk + buyuk seker topu (+ sarmal simit).
        private static void BuildLollipop(MeshKit kit)
        {
            ThemeData t = ThemeData.At(0);
            Puck(kit, 0.9f, t.IslandGrass, t.IslandSoil);
            Cylinder(kit, 0.1f, 2.1f, t.RoadCream, 6, Matrix4x4.Translate(new Vector3(0f, 0.02f, 0f)));
            Vector3 c = new Vector3(0f, 3.05f, 0f);
            kit.Sphere(c, 0.95f, t.RoadPink, 5, 10);
            Matrix4x4 m = Matrix4x4.TRS(c, Quaternion.Euler(0f, 0f, 38f), Vector3.one);
            kit.Torus(0.95f, 0.13f, t.RoadEdge, 4, 12, m);
        }

        // Sabah: uc pamuk topu yigini.
        private static void BuildCottonBush(MeshKit kit)
        {
            ThemeData t = ThemeData.At(0);
            Puck(kit, 0.85f, t.IslandGrass, t.IslandSoil);
            kit.Sphere(new Vector3(-0.35f, 0.55f, 0f), 0.62f, t.RoadCream, 4, 8);
            kit.Sphere(new Vector3(0.4f, 0.5f, 0.05f), 0.55f, t.RoadPink, 4, 8);
            kit.Sphere(new Vector3(0.02f, 1.05f, -0.05f), 0.5f, t.RoadCream, 4, 8);
        }

        // Nane: uc balon + ipler tek dugume iner. Orijin = dugum.
        private static void BuildBalloons(MeshKit kit)
        {
            ThemeData t = ThemeData.At(1);
            Color32 rope = Tone(t.IslandSoil, 0.92f);
            Vector3 knot = Vector3.zero;
            Vector3[] centers = { new Vector3(-0.95f, 3.1f, 0f), new Vector3(0.9f, 3.5f, 0.1f), new Vector3(0.05f, 4.3f, -0.1f) };
            float[] radius = { 0.8f, 0.72f, 0.66f };
            Color32[] colors = { t.IslandSoil, t.Horizon, t.RoadCream }; // nane gokten ayrisan sicak tonlar
            for (int i = 0; i < 3; i++)
            {
                Vector3 bottom = centers[i] + Vector3.down * radius[i];
                Rod(kit, knot, bottom, 0.06f, rope, 4);
                kit.Sphere(centers[i], radius[i], colors[i], 4, 8);
            }
        }

        // Nane: ince govde + iki basik yaprak catisi.
        private static void BuildSapling(MeshKit kit)
        {
            ThemeData t = ThemeData.At(1);
            Puck(kit, 0.95f, t.CloudMid, t.IslandSoil);
            Cylinder(kit, 0.13f, 1.2f, t.IslandSoil, 6, Matrix4x4.Translate(new Vector3(0f, 0.02f, 0f)));
            Squash(kit, new Vector3(0f, 1.5f, 0f), 1.15f, 0.5f, t.RoadEdge, 4, 10);
            Squash(kit, new Vector3(0.05f, 1.95f, 0f), 0.78f, 0.4f, t.RoadPink, 4, 10);
        }

        // Gun batimi: cift tonlu duz gunes diski (yaricap 1; yerlestirmede olceklenir).
        private static void BuildSun(MeshKit kit)
        {
            ThemeData t = ThemeData.At(2);
            Disc(kit, 1f, Tone(t.RoadPink, 0.92f), 28, FaceCamera);
            Disc(kit, 0.72f, Tone(t.RoadCream, 1.08f), 28, FaceCamera); // ic dolgu sabit, tam opak: gokten ayrisir
        }

        // Gun batimi: direk + tepe topu + iki yuzlu flama (direk ekseninde doner: flama dalgalanir).
        private static void BuildPennant(MeshKit kit)
        {
            ThemeData t = ThemeData.At(2);
            Puck(kit, 0.8f, t.IslandGrass, t.IslandSoil);
            Cylinder(kit, 0.08f, 3.3f, t.RoadCream, 6, Matrix4x4.Translate(new Vector3(0f, 0.02f, 0f)));
            kit.Sphere(new Vector3(0f, 3.45f, 0f), 0.16f, t.RoadEdge, 3, 8);
            Vector3 a = new Vector3(0.08f, 3.25f, 0f), b = new Vector3(0.08f, 2.55f, 0f);
            Vector3 c = new Vector3(1.35f, 2.78f, 0f), d = new Vector3(1.35f, 3.02f, 0f);
            kit.FlatQuad(a, b, c, d, Vector3.back, t.RoadPink);
            kit.FlatQuad(a, b, c, d, Vector3.forward, t.RoadEdge);
        }

        // Alacakaranlik: uc basik kar topu + kaide.
        private static void BuildSnowMound(MeshKit kit)
        {
            ThemeData t = ThemeData.At(3);
            Puck(kit, 0.95f, t.IslandGrass, t.IslandSoil);
            Squash(kit, new Vector3(-0.2f, 0.3f, 0f), 0.95f, 0.5f, t.CloudLight, 4, 10);
            Squash(kit, new Vector3(0.5f, 0.25f, 0.1f), 0.65f, 0.38f, t.CloudBase, 4, 8);
            Squash(kit, new Vector3(0.05f, 0.62f, -0.05f), 0.55f, 0.36f, t.CloudLight, 4, 8);
        }

        // Nane: dev cay danligi ada (govde, kapak, ucluk, ince kulp simidi, alt toprak). Birim: govde yaricapi 1.
        // Govde RoadEdge (nane gokte acik zeminden belirgin), ek parcalar %8 koyu, alt kaya CloudShade.
        private static void BuildTeapot(MeshKit kit)
        {
            ThemeData t = ThemeData.At(1);
            Color32 part = Tone(t.RoadEdge, 0.92f);
            Matrix4x4 down = Matrix4x4.TRS(new Vector3(0f, -0.55f, 0f), Quaternion.Euler(0f, 0f, 180f), Vector3.one);
            Cone(kit, 0.85f, 0.95f, t.CloudShade, 10, down);
            Matrix4x4 handle = Matrix4x4.TRS(new Vector3(-1.12f, 0.05f, 0f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            kit.Torus(0.52f, 0.1f, part, 6, 12, handle);
            Vector2[] spout = { new Vector2(0f, 1f), new Vector2(0.13f, 1f), new Vector2(0.27f, 0f) };
            kit.Lathe(spout, new[] { part, part }, 8,
                Matrix4x4.TRS(new Vector3(0.78f, -0.05f, 0f), Quaternion.Euler(0f, 0f, -55f), Vector3.one));
            Squash(kit, Vector3.zero, 1f, 0.85f, t.RoadEdge, 6, 14);
            Squash(kit, new Vector3(0f, 0.78f, 0f), 0.5f, 0.2f, part, 4, 12);
            kit.Sphere(new Vector3(0f, 1.02f, 0f), 0.13f, part, 3, 8);
        }

        // Gun batimi: dev kagit gemi: gövde yamugu + iki katli yelken ucgeni. Birim: gövde yari genisligi 1,25.
        private static void BuildPaperBoat(MeshKit kit)
        {
            ThemeData t = ThemeData.At(2);
            Flat(kit, new Vector3(-1.25f, 0f, 0f), new Vector3(1.25f, 0f, 0f), new Vector3(0.85f, -0.55f, 0f),
                new Vector3(-0.85f, -0.55f, 0f), t.CloudShade);
            Tri(kit, new Vector3(-0.9f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0f, 1.55f, 0f), t.CloudMid);
            Tri(kit, new Vector3(0f, 0f, 0f), new Vector3(0.9f, 0f, 0f), new Vector3(0f, 1.55f, 0f), t.RoadCream);
        }

        // Alacakaranlik: kar kuresi: yuksek kubbe (CloudLight +%8), CloudShade kenar halkasi, koyu taban bandi, 4 acik krem kar noktasi.
        // Birim: kubbe yaricapi 1 (yukseklik 1,25), taban genisligi 1,1.
        private static void BuildSnowGlobe(MeshKit kit)
        {
            ThemeData t = ThemeData.At(3);
            Color32 baseBand = Tone(t.CloudShade, 0.92f);
            Vector2[] baseProfile =
            {
                new Vector2(0f, 0.02f), new Vector2(1.1f, 0.02f), new Vector2(1.18f, -0.18f), new Vector2(1.18f, -0.42f), new Vector2(0f, -0.42f)
            };
            kit.Lathe(baseProfile, new[] { baseBand, baseBand, baseBand, baseBand }, 16, Matrix4x4.identity);
            // Kenar halkasi: kubbe ile taban birlesiminde CloudShade simit.
            kit.Torus(1.0f, 0.1f, t.CloudShade, 4, 16, Matrix4x4.Translate(new Vector3(0f, 0.04f, 0f)));
            int rings = 5;
            Vector2[] dome = new Vector2[rings + 1];
            Color32[] colors = new Color32[rings];
            Color32 domeColor = Tone(t.CloudLight, 1.08f);
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * 0.5f * i / rings;
                dome[i] = new Vector2(Mathf.Sin(phi) * 0.98f, Mathf.Cos(phi) * 1.25f);
                if (i < rings) colors[i] = domeColor;
            }
            kit.Lathe(dome, colors, 16, Matrix4x4.identity);
            // Kar noktalari (kubbenin onunde, kameraya dogru): kucuk CloudShade kureler; kubbeden ayrisir.
            Vector3[] dots =
            {
                new Vector3(-0.45f, 0.35f, -0.9f), new Vector3(0.3f, 0.7f, -0.82f), new Vector3(0.55f, 0.25f, -0.78f), new Vector3(-0.1f, 0.15f, -0.99f)
            };
            for (int i = 0; i < dots.Length; i++) kit.Sphere(dots[i], 0.1f, t.RoadCream, 3, 6); // acik krem kar noktalari
            Squash(kit, new Vector3(-0.42f, 0.95f, -0.85f), 0.2f, 0.12f, t.RoadCream, 3, 6); // yansima
        }

        /// <summary>Zeplin govdesinin birim yari boyutlari (telefon testi govde olcusunu bunlarla hesaplar).</summary>
        public const float ZeppelinBodyHalfX = 2.2f;
        public const float ZeppelinBodyHalfY = 1.5f;

        // Gece: dev zeplin: tombul govde (RoadEdge), govdeye BITISIK kisa kucuk kuyruk yuzgecleri (RoadEdge -%8: govdenin koyu
        // tonu), CloudShade gondol, uc CoinLight fener. Yuzgecler govdenin icine girer (govde sonra cizilir): kopuk degil.
        private static void BuildZeppelin(MeshKit kit)
        {
            ThemeData t = ThemeData.At(4);
            Color32 body = t.RoadEdge;
            Color32 fin = Tone(t.RoadEdge, 0.92f);
            Flat(kit, new Vector3(-1.2f, 0.8f, 0f), new Vector3(-2.15f, 0.3f, 0f), new Vector3(-2.75f, 1.55f, 0f), new Vector3(-1.9f, 1.7f, 0f), fin);
            Flat(kit, new Vector3(-1.2f, -0.8f, 0f), new Vector3(-2.15f, -0.3f, 0f), new Vector3(-2.75f, -1.55f, 0f), new Vector3(-1.9f, -1.7f, 0f), fin);
            Squash(kit, Vector3.zero, ZeppelinBodyHalfX, ZeppelinBodyHalfY, body, 6, 16);
            Squash(kit, new Vector3(0.2f, -1.7f, 0f), 0.8f, 0.3f, t.CloudShade, 3, 8);   // gondol
            float[] lx = { -1.2f, 0f, 1.2f };
            for (int i = 0; i < 3; i++)
            {
                float bottom = -ZeppelinBodyHalfY * Mathf.Sqrt(1f - (lx[i] / ZeppelinBodyHalfX) * (lx[i] / ZeppelinBodyHalfX));
                kit.Sphere(new Vector3(lx[i], bottom - 0.12f, -0.2f), 0.2f, Palette.CoinLight, 3, 8);
            }
        }
    }
}
