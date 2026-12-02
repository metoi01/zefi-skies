using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Uzak gokyuzu adasi: ters damla (ustu cim, alti toprak). Dekor: collider yok, kontursuz.
    /// Biyom basina ada varyantlari (dunya cesitliligi):
    ///   Sabah (0)         : mevcut 3 varyant (0-2 agac-topu), temayla yeniden boyanir.
    ///   Nane (1)          : cimli ada + nane yaprak catisi (2 basik kure), 2 varyant.
    ///   Gun batimi (2)    : ada + yel degirmeni (silindir govde + 3 kanatli doner pervane), 2 varyant.
    ///   Alacakaranlik (3) : kar baslikli ada (beyaz kubbe) + cam (2 koni), 2 varyant.
    ///   Gece (4)          : ada + kristal sutun (6 kenarli prizma), 2 varyant.
    /// Varyant indeksi kuresel: 0-2 Sabah, 3-4 Nane, 5-6 Gun batimi, 7-8 Alacakaranlik, 9-10 Gece.
    /// Sabah disindaki adalar kendi biyomunun ThemeData renkleriyle (gerekirse +-%8 parlaklik) pisirilir; yeniden
    /// boyanmaz (ada kendi biyomunda gorunur: bkz. <see cref="BiomeAt"/>).
    /// </summary>
    public static class IslandFactory
    {
        public const int SabahVariants = 3;
        public const int BiomeCount = 5;
        public const int VariantCount = SabahVariants + 2 * (BiomeCount - 1);

        private static readonly Mesh[] Meshes = new Mesh[VariantCount];
        private static readonly Color32[][] Originals = new Color32[SabahVariants][];
        private static readonly Color32[][] Buffers = new Color32[SabahVariants][];
        private static Mesh _rotorMesh;

        /// <summary>Biyomun ada varyant sayisi: Sabah 3, digerleri 2.</summary>
        public static int VariantsIn(int biome)
        {
            return Wrap(biome) == 0 ? SabahVariants : 2;
        }

        /// <summary>Biyomun ilk (kuresel) varyant indeksi.</summary>
        public static int FirstVariant(int biome)
        {
            int b = Wrap(biome);
            return b == 0 ? 0 : SabahVariants + (b - 1) * 2;
        }

        /// <summary>Varyantin ait oldugu biyom.</summary>
        public static int BiomeOfVariant(int variant)
        {
            return variant < SabahVariants ? 0 : 1 + (variant - SabahVariants) / 2;
        }

        /// <summary>
        /// Kosu mesafesindeki (m) biyom. Tema yonelimiyle ayni kural: temanin son TransitionMeters metresinde
        /// siradaki biyom sayilir (ThemeMap.TargetIndex). WorldStreamer parcanin mesafesinden ada varyantini secer.
        /// </summary>
        public static int BiomeAt(float distance)
        {
            return ThemeMap.TargetIndex(ThemeMap.Track(distance));
        }

        /// <summary>Mesh hangi varyantin mesh'i (yoksa -1).</summary>
        public static int VariantOfMesh(Mesh mesh)
        {
            for (int v = 0; v < VariantCount; v++)
                if (Meshes[v] != null && Meshes[v] == mesh) return v;
            return -1;
        }

        /// <summary>Butun ada mesh'lerini ve pervane mesh'ini onceden kurar (biyom ilk kez gelince takilma olmasin).</summary>
        public static void Warm()
        {
            for (int v = 0; v < VariantCount; v++) GetMesh(v);
            GetRotorMesh();
        }

        public static bool HasWindmill(int variant)
        {
            return variant == 5 || variant == 6;
        }

        public static GameObject Create(int variant)
        {
            GameObject go = new GameObject("Island_" + variant);
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(variant);
            go.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Plain;
            go.AddComponent<IslandFloat>();
            if (HasWindmill(variant)) AddRotor(go, variant);
            return go;
        }

        /// <summary>variant: kuresel varyant indeksi (Sabah'ta 0, 1, 2 = agac sayisi).</summary>
        public static Mesh GetMesh(int variant)
        {
            if (Meshes[variant] == null)
            {
                MeshKit kit = new MeshKit();
                int biome = BiomeOfVariant(variant);
                int which = variant - FirstVariant(biome);
                switch (biome)
                {
                    case 0: BuildSabah(kit, variant); break;
                    case 1: BuildMint(kit, which); break;
                    case 2: BuildSunset(kit, which); break;
                    case 3: BuildDusk(kit, which); break;
                    default: BuildNight(kit, which); break;
                }
                Meshes[variant] = kit.ToMesh("Island_" + variant);
                if (variant < SabahVariants)
                {
                    Originals[variant] = Meshes[variant].colors32;
                    Buffers[variant] = new Color32[Originals[variant].Length];
                }
            }
            return Meshes[variant];
        }

        /// <summary>
        /// Tema: paylasilan Sabah ada mesh'lerinin kose renklerini OZGUN renklerden yeniden esler (from[j] -> to[j]).
        /// Her zaman ozgunden esledigi icin art arda cagri birikmez. Yeni nesne olusturmaz. Diger biyomlarin adalari
        /// kendi renklerini tasir, yeniden boyanmaz.
        /// </summary>
        public static void Recolor(Color32[] from, Color32[] to)
        {
            for (int v = 0; v < SabahVariants; v++)
            {
                Mesh mesh = GetMesh(v);
                WorldRecolor.Map(Originals[v], from, to, Buffers[v]);
                mesh.colors32 = Buffers[v];
            }
        }

        // ---------------------------------------------------------------- mesh kurulumu

        private static int Wrap(int biome)
        {
            return ((biome % BiomeCount) + BiomeCount) % BiomeCount;
        }

        private static void AddBase(MeshKit kit, Color32 grass, Color32 soil)
        {
            Vector2[] profile =
            {
                new Vector2(0f, 0.55f), new Vector2(1.5f, 0.5f), new Vector2(2.2f, 0.25f), new Vector2(2.25f, 0.05f),
                new Vector2(1.9f, -0.5f), new Vector2(1.25f, -1.6f), new Vector2(0.55f, -2.7f), new Vector2(0f, -3.3f)
            };
            Color32[] colors = { grass, grass, grass, grass, soil, soil, soil };
            kit.Lathe(profile, colors, 9, Matrix4x4.identity);
        }

        // Sabah: variant = agac sayisi (0, 1, 2). Bugunku gorunum aynen.
        private static void BuildSabah(MeshKit kit, int variant)
        {
            AddBase(kit, Palette.IslandGrass, Palette.IslandSoil);
            for (int t = 0; t < variant; t++)
            {
                float x = variant == 1 ? 0.3f : (t == 0 ? -0.8f : 0.9f);
                float s = t == 0 ? 1f : 0.75f;
                Vector2[] trunk = { new Vector2(0f, 0.6f * s), new Vector2(0.13f, 0.6f * s), new Vector2(0.13f, 0f), new Vector2(0f, 0f) };
                kit.Lathe(trunk, new[] { Palette.IslandSoil, Palette.IslandSoil, Palette.IslandSoil }, 6,
                    Matrix4x4.Translate(new Vector3(x, 0.45f, 0.2f)));
                kit.Sphere(new Vector3(x, 0.45f + 0.6f * s + 0.45f * s, 0.2f), 0.6f * s, Palette.Accent, 4, 8);
            }
        }

        // Nane: govde + iki basik yaprak catisi (alt koyu, ust acik nane).
        private static void BuildMint(MeshKit kit, int which)
        {
            ThemeData t = ThemeData.At(1);
            AddBase(kit, t.CloudMid, t.IslandSoil); // ust yuz solgun nane (adacayina yakin ton ekranin %6'sini asmasin)
            if (which == 0)
            {
                MintTree(kit, t, 0.25f, 1f);
            }
            else
            {
                MintTree(kit, t, -0.8f, 1f);
                MintTree(kit, t, 0.9f, 0.65f);
            }
        }

        private static void MintTree(MeshKit kit, ThemeData t, float x, float s)
        {
            DecorFactory.Cylinder(kit, 0.13f * s, 0.7f * s, t.IslandSoil, 6, Matrix4x4.Translate(new Vector3(x, 0.45f, 0.2f)));
            float y = 0.45f + 0.7f * s;
            DecorFactory.Squash(kit, new Vector3(x, y + 0.15f * s, 0.2f), 1.05f * s, 0.46f * s, t.RoadEdge, 4, 10);
            DecorFactory.Squash(kit, new Vector3(x + 0.05f * s, y + 0.52f * s, 0.2f), 0.7f * s, 0.36f * s, t.RoadPink, 4, 10);
        }

        // Gun batimi: yel degirmeni govdesi + cati (kanatlar ayri, doner: AddRotor).
        private static void BuildSunset(MeshKit kit, int which)
        {
            ThemeData t = ThemeData.At(2);
            AddBase(kit, t.IslandGrass, t.IslandSoil);
            if (which == 0)
            {
                WindmillTower(kit, t, 0.15f, 1f);
            }
            else
            {
                WindmillTower(kit, t, -0.55f, 0.8f);
                kit.Sphere(new Vector3(0.95f, 0.62f, 0.2f), 0.42f, DecorFactory.Tone(t.IslandGrass, 0.92f), 4, 8);
            }
        }

        private const float TowerBaseY = 0.45f;
        private const float TowerHubHeight = 1.15f;   // govde tabanindan degirmen kafasina (olcek 1)
        private const float TowerHubRadius = 0.333f;  // o yukseklikte govde yaricapi (olcek 1)

        private static void WindmillTower(MeshKit kit, ThemeData t, float x, float s)
        {
            Vector2[] profile =
            {
                new Vector2(0f, 2.0f * s), new Vector2(0.44f * s, 1.45f * s), new Vector2(0.30f * s, 1.45f * s),
                new Vector2(0.46f * s, 0f), new Vector2(0f, 0f)
            };
            Color32[] colors = { t.RoadEdge, DecorFactory.Tone(t.RoadEdge, 0.92f), t.RoadCream, t.RoadCream };
            kit.Lathe(profile, colors, 9, Matrix4x4.Translate(new Vector3(x, TowerBaseY, 0.2f)));
        }

        /// <summary>Degirmen kafasi (ada yerel konumu) ve govde yaricapi, varyanta gore.</summary>
        private static void WindmillHub(int variant, out Vector3 hub, out float radius)
        {
            bool big = variant == 5;
            float s = big ? 1f : 0.8f;
            float x = big ? 0.15f : -0.55f;
            hub = new Vector3(x, TowerBaseY + TowerHubHeight * s, 0.2f);
            radius = TowerHubRadius * s;
        }

        // Alacakaranlik: beyaz kar kubbesi + cam(lar).
        private static void BuildDusk(MeshKit kit, int which)
        {
            ThemeData t = ThemeData.At(3);
            AddBase(kit, t.IslandGrass, t.IslandSoil);
            Vector2[] dome =
            {
                new Vector2(0f, 1.15f), new Vector2(0.7f, 1.05f), new Vector2(1.3f, 0.8f), new Vector2(1.85f, 0.48f), new Vector2(1.95f, 0.38f)
            };
            kit.Lathe(dome, new[] { t.CloudLight, t.CloudLight, t.CloudLight, t.CloudLight }, 9, Matrix4x4.identity);
            if (which == 0)
            {
                Pine(kit, t, 0.3f, 1.08f, 1f);
            }
            else
            {
                Pine(kit, t, -0.7f, 1.05f, 1f);
                Pine(kit, t, 0.85f, 0.98f, 0.7f);
            }
        }

        // Cam: kisa govde + iki ust uste koni (alt koyu, ust acik).
        private static void Pine(MeshKit kit, ThemeData t, float x, float surfaceY, float s)
        {
            float y = surfaceY - 0.05f;
            DecorFactory.Cylinder(kit, 0.1f * s, 0.5f * s, t.IslandSoil, 6, Matrix4x4.Translate(new Vector3(x, y, 0.2f)));
            DecorFactory.Cone(kit, 0.62f * s, 0.9f * s, DecorFactory.Tone(t.IslandGrass, 0.92f), 8,
                Matrix4x4.Translate(new Vector3(x, y + 0.3f * s, 0.2f)));
            DecorFactory.Cone(kit, 0.45f * s, 0.8f * s, t.IslandGrass, 8,
                Matrix4x4.Translate(new Vector3(x, y + 0.85f * s, 0.2f)));
        }

        // Gece: 6 kenarli kristal sutun(lar), tepesi bir ton acik.
        private static void BuildNight(MeshKit kit, int which)
        {
            ThemeData t = ThemeData.At(4);
            AddBase(kit, t.IslandGrass, t.IslandSoil);
            if (which == 0)
            {
                Crystal(kit, t, 0.2f, 0.2f, 1.7f, 0.38f, 0f);
            }
            else
            {
                Crystal(kit, t, -0.2f, 0.1f, 1.9f, 0.34f, 8f);
                Crystal(kit, t, 0.8f, 0.3f, 1.0f, 0.22f, -16f);
                Crystal(kit, t, -1.0f, 0.3f, 0.8f, 0.2f, 22f);
            }
        }

        private static void Crystal(MeshKit kit, ThemeData t, float x, float z, float height, float radius, float tiltDegrees)
        {
            Vector2[] profile =
            {
                new Vector2(0f, height), new Vector2(radius, height * 0.8f), new Vector2(radius, 0f), new Vector2(0f, 0f)
            };
            Color32[] colors = { DecorFactory.Tone(t.CloudLight, 1.08f), t.CloudLight, t.CloudLight };
            kit.Lathe(profile, colors, 6, Matrix4x4.TRS(new Vector3(x, TowerBaseY, z), Quaternion.Euler(0f, 0f, tiltDegrees), Vector3.one));
        }

        // ---------------------------------------------------------------- yel degirmeni pervanesi

        private static Mesh GetRotorMesh()
        {
            if (_rotorMesh == null)
            {
                ThemeData t = ThemeData.At(2);
                MeshKit kit = new MeshKit();
                for (int k = 0; k < 3; k++)
                {
                    Quaternion r = Quaternion.Euler(0f, 0f, k * -120f);
                    // Kol (koyu, ince) ve yelken (acik, bir yana ofsetli): ters yone bakan iki yuz.
                    Vector3 a = r * new Vector3(-0.035f, 0.12f, 0f), b = r * new Vector3(0.035f, 0.12f, 0f);
                    Vector3 c = r * new Vector3(0.035f, 1.5f, 0f), d = r * new Vector3(-0.035f, 1.5f, 0f);
                    kit.FlatQuad(a, b, c, d, Vector3.back, t.RoadEdge);
                    kit.FlatQuad(a, b, c, d, Vector3.forward, t.RoadEdge);
                    Vector3 e = r * new Vector3(0.035f, 0.4f, -0.005f), f = r * new Vector3(0.36f, 0.5f, -0.005f);
                    Vector3 g = r * new Vector3(0.36f, 1.45f, -0.005f), h = r * new Vector3(0.035f, 1.45f, -0.005f);
                    kit.FlatQuad(e, f, g, h, Vector3.back, t.RoadCream);
                    kit.FlatQuad(e, f, g, h, Vector3.forward, t.RoadPink);
                }
                kit.Sphere(new Vector3(0f, 0f, -0.04f), 0.15f, t.RoadEdge, 3, 8);
                _rotorMesh = kit.ToMesh("WindmillRotor");
            }
            return _rotorMesh;
        }

        private static void AddRotor(GameObject island, int variant)
        {
            Vector3 hub;
            float radius;
            WindmillHub(variant, out hub, out radius);
            GameObject blades = new GameObject("Blades");
            blades.transform.SetParent(island.transform, false);
            blades.transform.localPosition = hub;
            blades.AddComponent<MeshFilter>().sharedMesh = GetRotorMesh();
            blades.AddComponent<MeshRenderer>().sharedMaterial = DecorFactory.WorldDecorMaterial; // kontursuz tek pas: pervane 1 draw call
            WindmillRotor rotor = blades.AddComponent<WindmillRotor>();
            rotor.HubLocal = hub;
            rotor.HubRadius = radius;
        }
    }

    /// <summary>
    /// Yel degirmeninin 3 kanadi. Aci modeli <see cref="RotorBody"/> (agir volan: aci hizi hedef ruzgar hizini yayla
    /// izler; elle sure/ease yok). Ada gunluk rastgele donerken kanatlar dunya eksenine hizalanir (govde donel simetrik):
    /// kanat duzlemi hep kameraya bakar, govdenin onunde (dunya -Z) durur. ReducedMotion (MotionSettings): kanatlar durur.
    /// </summary>
    public sealed class WindmillRotor : MonoBehaviour
    {
        /// <summary>Degirmen kafasi, ada yerel uzayinda.</summary>
        public Vector3 HubLocal;

        /// <summary>Govdenin kafa yuksekligindeki yaricapi (ada olcegiyle carpilir).</summary>
        public float HubRadius = 0.33f;

        private readonly RotorBody _rotor = new RotorBody();
        private bool _rested;

        public float AngleDegrees { get { return _rotor.AngleDegrees; } }

        public float Omega { get { return _rotor.Omega; } }

        private void OnEnable()
        {
            _rested = false;
        }

        private void Update()
        {
            Step(Time.deltaTime, MotionSettings.ReducedMotion);
        }

        /// <summary>Bir adim (Update cagirir; testler elle de cagirir).</summary>
        public void Step(float dt, bool reducedMotion)
        {
            if (!_rested)
            {
                _rested = true;
                Vector3 p = transform.parent != null ? transform.parent.position : transform.position;
                _rotor.Rest(p.x * 0.071f + p.z * 0.137f);
            }
            _rotor.Step(dt, reducedMotion);
            Apply();
        }

        private void Apply()
        {
            Transform parent = transform.parent;
            float s = parent != null ? parent.lossyScale.x : 1f;
            Vector3 hub = parent != null ? parent.TransformPoint(HubLocal) : HubLocal;
            transform.position = hub + Vector3.back * ((HubRadius + 0.1f) * s);
            transform.rotation = Quaternion.Euler(0f, 0f, _rotor.AngleDegrees);
        }
    }
}
