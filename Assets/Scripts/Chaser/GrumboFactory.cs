using Bendrunner.Core.Visual;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Chaser
{
    /// <summary>Kurulan Grumbo'nun parcalari (ChaserDirector hareket ettirir).</summary>
    public sealed class GrumboRig
    {
        public Transform Root;
        /// <summary>Govde (bulut kureleri + gozler); salinim (suzulme) buna yazilir.</summary>
        public Transform Body;
        public Transform BrowL, BrowR;
        public Transform CheekL, CheekR;
        public Transform[] Drops;
        public Renderer[] Renderers;
    }

    /// <summary>
    /// Grumbo: huysuz kucuk firtina bulutu. Yalniz ilkel sekiller (MeshKit), collider yok.
    ///  - Govde: 5 basik kure (CloudShade), her kurenin alt halkasi ObstacleDark (alt taraf koyu); on yuzde iki Ink nokta goz.
    ///  - Iki kalin kas (yassi kapsul, ObstacleDark), iki siskin yanak (CloudMid), altta 4 iri ciseleme damlasi (CloudMid).
    ///  - Kirmizi/siyah, dis, pence YOK; ofke kas acisi ve yanak sismesiyle (ChaserDirector).
    /// Renkler yalniz Palette (yeni hex yok). Kontur: OutlineShell (Bendrunner/PixelToonShell, tek pas, ~1 ic piksel Ink kabuk;
    /// gokten dusen nesnelerle (DropHazard) AYNI paylasilan malzeme: dinamik toplu cizime girer). Mesh'ler statik, bir kez kurulur, ornekler arasi paylasilir;
    /// her parca kabuk dahil &lt;= 300 kose (dinamik toplu cizim siniri). Grumbo yuzu kameraya (-z) bakar.
    /// </summary>
    public static class GrumboFactory
    {
        /// <summary>Parca basina kose siniri (kabuk dahil): dinamik toplu cizim (konum + normal + renk = 900 oznitelik).</summary>
        public const int MaxVerticesPerPart = 300;

        // Olculer (m). Govde merkezi Body yerel (0, 0, 0); yuz -z.
        public const float BodyHalfWidth = 1.15f;
        public const float BodyBottomY = -0.42f;
        public const float BodyTopY = 0.62f;

        /// <summary>Goz satiri (Body yerel y): yakin pozda alt kenardan ChaserDirector.PeekEyeViewport yukarida tutulur.</summary>
        public const float EyeY = 0.16f;
        /// <summary>Gozlerin on yuz derinligi (Body yerel z; yuz -z'ye bakar).</summary>
        public const float EyeZ = -0.57f;

        /// <summary>Damlalarin asili oldugu y (govde altinin biraz alti, Body yerel).</summary>
        public const float DropHangY = -0.5f;

        /// <summary>Damla x konumlari (Body yerel).</summary>
        public static readonly float[] DropX = { -0.62f, -0.2f, 0.22f, 0.6f };

        public static readonly Vector3 BrowLPos = new Vector3(-0.27f, 0.36f, -0.6f);
        public static readonly Vector3 BrowRPos = new Vector3(0.27f, 0.36f, -0.6f);
        public static readonly Vector3 CheekLPos = new Vector3(-0.5f, 0.02f, -0.52f);
        public static readonly Vector3 CheekRPos = new Vector3(0.5f, 0.02f, -0.52f);

        /// <summary>Bulut kureleri: (merkez, yaricap x/y/z). 0 orta buyuk, 1-2 dis yanlar, 3-4 ust yanlar (5 kure).</summary>
        private static readonly Vector3[] PuffCenter =
        {
            new Vector3(0f, 0.05f, 0f), new Vector3(-0.66f, -0.06f, 0.05f), new Vector3(0.66f, -0.06f, 0.05f),
            new Vector3(-0.3f, 0.34f, 0.12f), new Vector3(0.3f, 0.34f, 0.12f)
        };
        private static readonly Vector3[] PuffRadius =
        {
            new Vector3(0.68f, 0.55f, 0.6f), new Vector3(0.5f, 0.4f, 0.45f), new Vector3(0.5f, 0.4f, 0.45f),
            new Vector3(0.42f, 0.36f, 0.4f), new Vector3(0.42f, 0.36f, 0.4f)
        };

        // Kure cozunurlugu: halka x kenar x 4 kose; kabukla iki kat. 4 x 9 x 4 = 144 -> 288 (<= 300).
        private const int PuffRings = 4, PuffSides = 9;

        private static Mesh[] _puffs;
        private static Mesh _eyes, _cheek, _brow, _drop;

        public static int PuffCount => PuffCenter.Length;
        public static Mesh PuffMesh(int i) { Warm(); return _puffs[i]; }
        public static Mesh EyesMesh { get { Warm(); return _eyes; } }
        public static Mesh CheekMesh { get { Warm(); return _cheek; } }
        public static Mesh BrowMesh { get { Warm(); return _brow; } }
        public static Mesh DropMesh { get { Warm(); return _drop; } }

        // Unity 'sahte null': Editor'de Resources.UnloadUnusedAssets / sahne gecisi mesh'i yok eder, C# referansi kalir.
        // Dizi null kontrolu bunu gormez; her mesh Unity null karsilastirmasiyla (!m, yerel yoklama, GC yok) denetlenir.
        private static bool Alive()
        {
            if (_puffs == null || !_eyes || !_cheek || !_brow || !_drop) return false;
            for (int i = 0; i < _puffs.Length; i++) if (!_puffs[i]) return false;
            return true;
        }

        /// <summary>Paylasilan mesh'leri bir kez kurar (kosu icinde GC yok); yok edilmis mesh varsa yeniden kurar.</summary>
        public static void Warm()
        {
            if (Alive()) return;
            Color32 cloud = Palette.CloudShade, under = Palette.ObstacleDark, mid = Palette.CloudMid, ink = Palette.Ink;

            // Her bulut kuresi ayri parca (kabuk dahil 288 kose): ust halkalar bulut rengi, alt halka koyu (alt taraf).
            var puffs = new Mesh[PuffCenter.Length];
            for (int i = 0; i < puffs.Length; i++)
            {
                var k = new MeshKit();
                Ellipsoid(k, PuffCenter[i], PuffRadius[i], cloud, under, PuffRings, PuffSides);
                puffs[i] = OutlineShell.Add(k.ToMesh("Grumbo_Puff" + i), ink, -1);
            }

            // Gozler: iki Ink nokta, orta kurenin on yuzunde (kabuksuz: nokta zaten koyu).
            var kit = new MeshKit();
            Ellipsoid(kit, new Vector3(-0.2f, EyeY, EyeZ), new Vector3(0.075f, 0.09f, 0.05f), ink, ink, 3, 6);
            Ellipsoid(kit, new Vector3(0.2f, EyeY, EyeZ), new Vector3(0.075f, 0.09f, 0.05f), ink, ink, 3, 6);
            _eyes = kit.ToMesh("Grumbo_Eyes");

            kit = new MeshKit();
            Ellipsoid(kit, Vector3.zero, new Vector3(0.17f, 0.15f, 0.13f), mid, mid, 4, 8);
            _cheek = OutlineShell.Add(kit.ToMesh("Grumbo_Cheek"), ink, -1);

            // Kas: yassi kapsul (x boyunca uzun basik elipsoid).
            kit = new MeshKit();
            Ellipsoid(kit, Vector3.zero, new Vector3(0.2f, 0.065f, 0.06f), under, under, 3, 8);
            _brow = OutlineShell.Add(kit.ToMesh("Grumbo_Brow"), ink, -1);

            // Damla: ucu yukarida iri damla (torna profili ustten alta).
            kit = new MeshKit();
            Vector2[] profile =
            {
                new Vector2(0f, 0.2f), new Vector2(0.06f, 0.1f), new Vector2(0.1f, 0f), new Vector2(0.075f, -0.075f), new Vector2(0f, -0.1f)
            };
            kit.Lathe(profile, new[] { mid, mid, mid, mid }, 6, Matrix4x4.identity);
            _drop = OutlineShell.Add(kit.ToMesh("Grumbo_Drop"), ink, -1);
            _puffs = puffs;
        }

        // Elipsoid, YUMUSAK normallerle (kose normali = yuzey normali): toon bantlari yuvarlak okunur (torna halka basina tek
        // normal verir, bulut kosegen gorunuyordu). Alt halka 'bottom' rengi.
        private static void Ellipsoid(MeshKit kit, Vector3 c, Vector3 r, Color32 top, Color32 bottom, int rings, int sides)
        {
            for (int i = 0; i < rings; i++)
            {
                float p0 = Mathf.PI * i / rings, p1 = Mathf.PI * (i + 1) / rings;
                Color32 col = i == rings - 1 ? bottom : top;
                for (int k = 0; k < sides; k++)
                {
                    float a0 = 2f * Mathf.PI * k / sides, a1 = 2f * Mathf.PI * (k + 1) / sides;
                    Vector3 u00 = Unit(p0, a0), u10 = Unit(p0, a1), u11 = Unit(p1, a1), u01 = Unit(p1, a0);
                    kit.Quad(c + Scale(u00, r), c + Scale(u10, r), c + Scale(u11, r), c + Scale(u01, r),
                             Normal(u00, r), Normal(u10, r), Normal(u11, r), Normal(u01, r), col,
                             Normal(Unit(0.5f * (p0 + p1), 0.5f * (a0 + a1)), r));
                }
            }
        }

        private static Vector3 Unit(float polar, float azimuth)
        {
            float s = Mathf.Sin(polar);
            return new Vector3(s * Mathf.Cos(azimuth), Mathf.Cos(polar), s * Mathf.Sin(azimuth));
        }

        private static Vector3 Scale(Vector3 u, Vector3 r) { return new Vector3(u.x * r.x, u.y * r.y, u.z * r.z); }

        // Elipsoid yuzey normali: (x / rx, y / ry, z / rz) birim kure noktasindan.
        private static Vector3 Normal(Vector3 u, Vector3 r) { return new Vector3(u.x / r.x, u.y / r.y, u.z / r.z).normalized; }

        /// <summary>Grumbo'yu parent altinda kurar (gizli baslar degil; gorunurlugu ChaserDirector yonetir).</summary>
        public static GrumboRig Build(Transform parent)
        {
            Warm();
            Material mat = OutlineShell.Material;
            var rig = new GrumboRig();
            rig.Root = new GameObject("Grumbo").transform;
            rig.Root.SetParent(parent, false);
            rig.Body = new GameObject("Body").transform;
            rig.Body.SetParent(rig.Root, false);

            var renderers = new System.Collections.Generic.List<Renderer>(16);
            for (int i = 0; i < _puffs.Length; i++) Part("Puff" + i, _puffs[i], rig.Body, Vector3.zero, mat, renderers);
            Part("Eyes", _eyes, rig.Body, Vector3.zero, mat, renderers);
            rig.CheekL = Part("CheekL", _cheek, rig.Body, CheekLPos, mat, renderers);
            rig.CheekR = Part("CheekR", _cheek, rig.Body, CheekRPos, mat, renderers);
            rig.BrowL = Part("BrowL", _brow, rig.Body, BrowLPos, mat, renderers);
            rig.BrowR = Part("BrowR", _brow, rig.Body, BrowRPos, mat, renderers);
            rig.Drops = new Transform[DropX.Length];
            for (int i = 0; i < DropX.Length; i++)
                rig.Drops[i] = Part("Drop" + i, _drop, rig.Root, new Vector3(DropX[i], DropHangY, 0f), mat, renderers);
            rig.Renderers = renderers.ToArray();
            return rig;
        }

        private static Transform Part(string name, Mesh mesh, Transform parent, Vector3 pos, Material mat,
                                      System.Collections.Generic.List<Renderer> renderers)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            renderers.Add(mr);
            return go.transform;
        }
    }
}
