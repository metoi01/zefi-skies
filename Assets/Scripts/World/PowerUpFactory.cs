using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Guclendiriciler. Invincible: krem kabarcik halkasi icinde bulut tutami; CoinsDoubled: ust uste iki disk;
    /// HighJump: uc kivrimli yay + yukari ok; Magnet: adacayi cekirdek + egik yorungede uc altin nokta (cekim alani;
    /// at nali/miknatis klisesi yok). Koken nesne merkezi; trigger kure collider; y ekseninde doner.
    /// </summary>
    public static class PowerUpFactory
    {
        public const float SpinDegreesPerSecond = 120f;

        private static readonly Mesh[] Meshes = new Mesh[4];

        public static string TagFor(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return "InvinciblePowerUp";
                case PowerUpKind.CoinsDoubled: return "CoinPowerUp";
                case PowerUpKind.Magnet: return CollisionDetection.MagnetPowerUpTag;
                default: return "JumpPowerUp";
            }
        }

        public static GameObject Create(PowerUpKind kind)
        {
            GameObject go = new GameObject("PowerUp_" + kind);
            go.tag = TagFor(kind);
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(kind);
            go.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Outlined;
            SphereCollider col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.6f;
            go.AddComponent<Spin>().DegreesPerSecond = SpinDegreesPerSecond;
            go.AddComponent<PowerUpPickup>().Kind = kind;
            return go;
        }

        public static Mesh GetMesh(PowerUpKind kind)
        {
            int i = (int)kind;
            if (Meshes[i] == null)
            {
                MeshKit kit = new MeshKit();
                switch (kind)
                {
                    case PowerUpKind.Invincible:
                        kit.Torus(0.5f, 0.08f, Palette.RoadCream, 8, 16, Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)));
                        kit.Sphere(new Vector3(-0.15f, -0.06f, 0f), 0.18f, Palette.CloudLight, 5, 8);
                        kit.Sphere(new Vector3(0.15f, -0.06f, 0f), 0.18f, Palette.CloudLight, 5, 8);
                        kit.Sphere(new Vector3(0f, 0.1f, 0f), 0.2f, Palette.PufoBelly, 5, 8);
                        break;
                    case PowerUpKind.CoinsDoubled:
                        Quaternion face = Quaternion.Euler(90f, 0f, 0f);
                        CoinFactory.AddDisc(kit, Matrix4x4.TRS(new Vector3(-0.14f, -0.12f, 0.06f), face, Vector3.one), 0.36f, 0.06f);
                        CoinFactory.AddDisc(kit, Matrix4x4.TRS(new Vector3(0.14f, 0.14f, -0.06f), face, Vector3.one), 0.36f, 0.06f);
                        break;
                    case PowerUpKind.Magnet:
                        kit.Sphere(Vector3.zero, 0.24f, Palette.Accent, 6, 10);
                        kit.Sphere(new Vector3(-0.07f, 0.08f, -0.2f), 0.07f, Palette.CloudLight, 3, 6);
                        Matrix4x4 orbit = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, 24f));
                        for (int d = 0; d < 3; d++)
                        {
                            float a = d * Mathf.PI * 2f / 3f;
                            Vector3 p = orbit.MultiplyPoint3x4(new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f));
                            kit.Sphere(p, 0.11f, Palette.CoinBody, 4, 8);
                        }
                        break;
                    default:
                        for (int c = 0; c < 3; c++)
                            kit.Torus(0.3f, 0.06f, Palette.ObstacleLavender, 6, 12, Matrix4x4.Translate(new Vector3(0f, -0.5f + c * 0.16f, 0f)));
                        Vector2[] shaft = { new Vector2(0f, 0.3f), new Vector2(0.08f, 0.3f), new Vector2(0.08f, -0.12f), new Vector2(0f, -0.12f) };
                        kit.Lathe(shaft, new[] { Palette.RoadCream, Palette.RoadCream, Palette.RoadCream }, 8, Matrix4x4.identity);
                        Vector2[] head = { new Vector2(0f, 0.62f), new Vector2(0.24f, 0.3f), new Vector2(0f, 0.3f) };
                        kit.Lathe(head, new[] { Palette.ObstacleLavender, Palette.ObstacleLavender }, 8, Matrix4x4.identity);
                        break;
                }
                Meshes[i] = kit.ToMesh("PowerUp_" + kind);
            }
            return Meshes[i];
        }
    }
}
