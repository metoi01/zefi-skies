using System;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Gokten dusen tehlikenin turu (biyoma gore).</summary>
    public enum DropKind
    {
        /// <summary>Gun batimi: kagit top yigini (basik kure x3).</summary>
        PaperBalls = 0,

        /// <summary>Alacakaranlik: buz kupu (yuvarlak kutu, CloudLight).</summary>
        IceCube = 1,

        /// <summary>Gece: murekkep balonu (kure, ObstacleDark); dokununca patlar, yolda 1 sn leke, oynanis etkisi yok.</summary>
        InkBalloon = 2
    }

    /// <summary>
    /// Gokten dusen nesnenin isaretcisi + olculeri (dunya cesitliligi). Carpisma (CollisionDetection) bunu gorunce Stumble verir
    /// (Drop carpmasi HER ZAMAN Stumble, Shield yutar): <c>other.GetComponent&lt;DropHazard&gt;()</c>.
    /// Nesne kokunde tek trigger BoxCollider (2,4 x 1,6 x 1,4; Block gibi: serit ortasi, yol yuzeyi, on yuz z = 0, +z'ye uzanir)
    /// ve "Obstacle" etiketi vardir; collider yalniz yere inince (<see cref="Landed"/>) acilir ve yerde kalicidir.
    /// Gorunum cocuk "Visual"da (inis sirasinda yay olcegi oraya yazilir; collider olcegi degismez).
    /// </summary>
    public sealed class DropHazard : MonoBehaviour
    {
        /// <summary>Drop collider (G x Y x D, m).</summary>
        public const float BoxWidth = 2.4f;
        public const float BoxHeight = 1.6f;
        public const float BoxDepth = 1.4f;

        public DropKind Kind;
        public int Lane;

        /// <summary>Dunya z'si: on yuz ve arka yuz.</summary>
        public float ZStart;
        public float ZEnd;

        /// <summary>Yere indi: collider acik, Block gibi duruyor.</summary>
        public bool Landed { get; internal set; }

        /// <summary>Murekkep balonu patladi (collider ve gorunum kapali).</summary>
        public bool Burst { get; internal set; }

        public BoxCollider Box { get; internal set; }
        public Transform Visual { get; internal set; }
        public MeshFilter VisualMesh { get; internal set; }
        public MeshRenderer VisualRenderer { get; internal set; }

        /// <summary>Oyuncu (CharacterController) yere inmis nesneye girince; SkyDropDirector baglar.</summary>
        internal Action<DropHazard> Touched;

        private void OnTriggerEnter(Collider other)
        {
            if (!Landed || Burst) return;
            if (other.GetComponent<CharacterController>() == null) return;
            NotifyTouched();
        }

        /// <summary>Dokunma bildirimi (fizik ya da test).</summary>
        public void NotifyTouched()
        {
            Action<DropHazard> h = Touched;
            if (h != null) h(this);
        }

        // ---------------------------------------------------------------- yapim

        private static readonly Mesh[] Meshes = new Mesh[3];

        /// <summary>Bir yuva: kok (DropHazard + trigger kutu + etiket) + gorunum cocugu. Pasif baslar.</summary>
        public static DropHazard CreateSlot(Transform parent)
        {
            GameObject go = new GameObject("SkyDrop");
            go.tag = ObstacleFactory.ObstacleTag;
            if (parent != null) go.transform.SetParent(parent, false);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(BoxWidth, BoxHeight, BoxDepth);
            box.center = new Vector3(0f, BoxHeight * 0.5f, BoxDepth * 0.5f);
            box.enabled = false;

            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);
            MeshFilter mf = vis.AddComponent<MeshFilter>();
            MeshRenderer mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterial = OutlineShell.Material; // tek pas: dinamik toplu cizime girer (kontur mesh icine pisirilir, shader ic piksel iter)
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            DropHazard h = go.AddComponent<DropHazard>();
            h.Box = box;
            h.Visual = vis.transform;
            h.VisualMesh = mf;
            h.VisualRenderer = mr;
            go.SetActive(false);
            return h;
        }

        /// <summary>Biyomun dusen turu; Gun batimi/Alacakaranlik/Gece disinda (dongu ve test) kagit top.</summary>
        public static DropKind KindOfBiome(int biome)
        {
            switch (((biome % 5) + 5) % 5)
            {
                case 3: return DropKind.IceCube;
                case 4: return DropKind.InkBalloon;
                default: return DropKind.PaperBalls;
            }
        }

        public static Mesh GetMesh(DropKind kind)
        {
            int i = (int)kind;
            if (Meshes[i] == null) Meshes[i] = Build(kind);
            return Meshes[i];
        }

        // Mesh'i y ekseni etrafinda (merkez pivot) sabit aciyla dondurur (kose konumu ve normaller).
        private static Mesh Spin(Mesh m, Vector3 pivot, float degrees)
        {
            Quaternion q = Quaternion.Euler(0f, degrees, 0f);
            Vector3[] v = m.vertices;
            Vector3[] n = m.normals;
            for (int i = 0; i < v.Length; i++) { v[i] = pivot + q * (v[i] - pivot); n[i] = q * n[i]; }
            m.vertices = v;
            m.normals = n;
            m.RecalculateBounds();
            return m;
        }

        // 3 halkali basik kure: ust halka cap, orta mid, alt low.
        private static void Layered(MeshKit kit, Vector3 center, float rx, float ry, Color32 cap, Color32 mid, Color32 low)
        {
            const int rings = 3;
            Vector2[] profile = new Vector2[rings + 1];
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * i / rings;
                profile[i] = new Vector2(Mathf.Sin(phi) * rx, Mathf.Cos(phi) * ry);
            }
            kit.Lathe(profile, new[] { cap, mid, low }, 7, Matrix4x4.Translate(center));
        }

        private static Mesh Build(DropKind kind)
        {
            MeshKit kit = new MeshKit();
            float cz = BoxDepth * 0.5f;
            switch (kind)
            {
                case DropKind.PaperBalls:
                {
                    // Tehlike dili (tek): engel ailesi (Lavender govde, Dark alt yuz) + ust halka acik. Kagit top yigini
                    // paraşut kubbesinden (krem/altin) acikca koyu. Kutuya sigar: x +-1,2, y 0..1,6, z 0..1,4.
                    ThemeData t = ThemeData.At(2);
                    Color32 cap = DecorFactory.Tone(t.CloudShade, 1.0f);
                    Layered(kit, new Vector3(-0.58f, 0.52f, cz), 0.58f, 0.52f, cap, Palette.ObstacleLavender, Palette.ObstacleDark);
                    Layered(kit, new Vector3(0.6f, 0.5f, cz), 0.56f, 0.5f, cap, DecorFactory.Tone(Palette.ObstacleLavender, 1.08f), Palette.ObstacleDark);
                    Layered(kit, new Vector3(0f, 1.07f, cz), 0.52f, 0.5f, cap, Palette.ObstacleLavender, Palette.ObstacleDark);
                    break;
                }
                case DropKind.IceCube:
                {
                    // Hacimli buz blogu: keskin koseli kutu (yastik kose r 0,2), SABIT 28 derece donuk durus (yon sabit, zamanlayici yok):
                    // on yuz (ObstacleDark) + yan yuz (Lavender) + ust yuz (acik buz, CloudMid) uc yuz birden gorunur; on-ust kosede
                    // CloudLight parlama. 1,5 x 1,5 x 0,76 govde donunce kutuya (2,4 x 1,6 x 1,4) sigar; collider degismez.
                    ThemeData t = ThemeData.At(3);
                    const float hx = 0.75f, hy = 0.75f, hz = 0.38f, czi = 0.69f;
                    kit.RoundedBox(new Vector3(0f, hy + 0.04f, czi), new Vector3(hx * 2f, hy * 2f, hz * 2f), 0.2f, 2, p =>
                    {
                        float ax = Mathf.Abs(p.x) / hx, ay = Mathf.Abs(p.y) / hy, az = Mathf.Abs(p.z) / hz;
                        if (p.y > 0f && ay >= ax * 0.9f && ay >= az * 0.9f) return t.CloudMid;
                        if (p.y < -hy * 0.62f) return Palette.ObstacleDark;
                        if (p.z < 0f && az >= ax * 0.9f) return Palette.ObstacleDark;
                        return Palette.ObstacleLavender;
                    });
                    DecorFactory.Flat(kit, new Vector3(-0.6f, 1.22f, czi - hz - 0.01f), new Vector3(-0.25f, 1.22f, czi - hz - 0.01f),
                        new Vector3(-0.25f, 1.4f, czi - hz - 0.01f), new Vector3(-0.6f, 1.4f, czi - hz - 0.01f), t.CloudLight);
                    return OutlineShell.Add(Spin(kit.ToMesh("Drop_" + kind), new Vector3(0f, 0f, czi), 28f), Palette.Ink, -1);
                }
                default:
                {
                    // Murekkep balonu: yatik kure (x 1,88, y 1,5, z 1,35: kutuyu doldurur) + ust dugum; ust halkalar acik
                    // lavanta (Block ustu gibi), geri kalan ObstacleDark.
                    float r = 0.72f;
                    Vector3 c = new Vector3(0f, r + 0.04f, cz);
                    Matrix4x4 place = Matrix4x4.TRS(c, Quaternion.identity, new Vector3(1.25f, 1f, 0.9f));
                    const int rings = 5;
                    Vector2[] profile = new Vector2[rings + 1];
                    Color32[] colors = new Color32[rings];
                    for (int i = 0; i <= rings; i++)
                    {
                        float phi = Mathf.PI * i / rings;
                        profile[i] = new Vector2(Mathf.Sin(phi) * r, Mathf.Cos(phi) * r);
                        if (i < rings) colors[i] = i < 2 ? Palette.ObstacleLavender : Palette.ObstacleDark;
                    }
                    kit.Lathe(profile, colors, 10, place);
                    DecorFactory.Cone(kit, 0.18f, 0.2f, Palette.ObstacleDark, 7, Matrix4x4.Translate(c + new Vector3(0f, r - 0.08f, 0f))); // damla ucu
                    break;
                }
            }
            // Gece tehlikesinin kenari koyu bulut onunde okunsun: murekkep balonunun kabuk (kenar) rengi acik (ThemeData(4).CloudLight +%8);
            // digerleri Ink.
            Color32 rim = kind == DropKind.InkBalloon ? DecorFactory.Tone(ThemeData.At(4).CloudLight, 1.08f) : Palette.Ink;
            return OutlineShell.Add(kit.ToMesh("Drop_" + kind), rim, -1, kind == DropKind.InkBalloon ? (byte)96 : (byte)0); // gece kenari ~2,5 px (2 px ince kaliyordu)
        }
    }

    /// <summary>
    /// Tek pasli kontur (dunya cesitliligi): ters kabuk meshe pisirilir (kopya kose = AYNI konum, normal ayni, sarim ters,
    /// renk Ink, ALFA 0). Bendrunner/PixelToonShell alfasi 0 olan koseleri kirpma uzayinda sabit ~1 ic piksel normal yonunde
    /// iter (PixelToon OUTLINE pasi ile ayni sisirme yonu ve kalinlik, ama TEK pas): Cull Back ile yalniz govdenin arkasindaki
    /// ic yuz gorunur, siluet ince bir murekkep halka olur. Neden: OUTLINE pasi ikinci gecistir ve dinamik toplu cizime
    /// girmez (olculdu: Drop basina +2, hediye +4 draw call). Shader yoksa (yedek) PixelToonPlain: kabuk govdenin arkasinda kalir.
    /// </summary>
    public static class OutlineShell
    {
        public const string ShaderName = "Bendrunner/PixelToonShell";
        private static Material _material;

        /// <summary>Tek pasli kabuklu malzeme (paylasilan; halka, leke, golge, drop ve hediye ayni malzemeyi kullanir).</summary>
        public static Material Material
        {
            get
            {
                if (_material == null)
                {
                    Shader sh = Shader.Find(ShaderName);
                    if (sh != null)
                    {
                        _material = new Material(sh) { name = "SkyShell" };
                        _material.SetColor("_BaseColor", Color.white);
                        _material.SetColor("_ShadeMid", new Color(0.86f, 0.83f, 0.92f, 1f));
                        _material.SetColor("_ShadeDark", new Color(0.66f, 0.62f, 0.78f, 1f));
                        _material.SetFloat("_DitherAmount", 0.5f);
                        _material.SetFloat("_UseVertexColor", 1f);
                        _material.SetFloat("_ShellWidth", 1f);
                    }
                    else
                    {
                        // Build'de elenmis olabilir (Always Included Shaders / ProjectConfigurator.RequiredShaders): kontur gider.
                        Debug.LogWarning("[OutlineShell] shader bulunamadi: " + ShaderName + " (yedek: PixelToonPlain, kontursuz)");
                        _material = new Material(DecorFactory.WorldDecorMaterial) { name = "SkyShell" };
                    }
                }
                return _material;
            }
        }

        /// <summary>
        /// Mesh'e kabugu ekler (yerinde) ve ayni mesh'i dondurur. hullVertexCount: yalniz ilk N kose kabuklanir
        /// (&lt; 0: hepsi); ince cizgiler (iplik) kabuksuz kalir. Kabuklanan uclar tamamen ilk N kosede olmali.
        /// </summary>
        public static Mesh Add(Mesh m, Color32 ink, int hullVertexCount, byte shellAlpha = 0)
        {
            Vector3[] v = m.vertices;
            Vector3[] n = m.normals;
            Color32[] c = m.colors32;
            int[] t = m.triangles;
            int vc = v.Length;
            int hv = hullVertexCount < 0 || hullVertexCount > vc ? vc : hullVertexCount;
            int hullTris = 0;
            for (int k = 0; k < t.Length; k += 3)
                if (t[k] < hv && t[k + 1] < hv && t[k + 2] < hv) hullTris++;
            Vector3[] v2 = new Vector3[vc + hv];
            Vector3[] n2 = new Vector3[vc + hv];
            Color32[] c2 = new Color32[vc + hv];
            int[] t2 = new int[t.Length + hullTris * 3];
            for (int i = 0; i < vc; i++) { v2[i] = v[i]; n2[i] = n[i]; c2[i] = c[i]; }
            Color32 shell = new Color32(ink.r, ink.g, ink.b, shellAlpha); // alfa < 128 kabuk; alfa 64 = 2 px kalin
            for (int i = 0; i < hv; i++) { v2[vc + i] = v[i]; n2[vc + i] = n[i]; c2[vc + i] = shell; }
            System.Array.Copy(t, t2, t.Length);
            int w = t.Length;
            for (int k = 0; k < t.Length; k += 3)
            {
                if (!(t[k] < hv && t[k + 1] < hv && t[k + 2] < hv)) continue;
                t2[w++] = vc + t[k]; t2[w++] = vc + t[k + 2]; t2[w++] = vc + t[k + 1];
            }
            m.Clear();
            m.vertices = v2;
            m.normals = n2;
            m.colors32 = c2;
            m.triangles = t2;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Kabuk kosesi mi (alfa 0)?</summary>
        public static bool IsShell(Color32 c)
        {
            return c.a < 128;
        }
    }
}
