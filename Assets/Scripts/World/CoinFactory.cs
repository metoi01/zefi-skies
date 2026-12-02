using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>"Seker diski" coin: basik silindir CoinBody, iki yuzunde CoinDark ic daire; z'ye bakar, y ekseninde doner.</summary>
    public static class CoinFactory
    {
        public const string CoinTag = "Coin";
        public const float Radius = 0.45f;
        public const float SpinDegreesPerSecond = 180f;

        /// <summary>Donus fazi yol boyunca kayar: 24 derece/m = 15 m'lik dalga (komsu coin'ler 2 m arayla 48 derece farkli).</summary>
        public const float SpinPhaseDegreesPerMeter = 24f;

        private static Mesh _mesh;

        public static GameObject Create()
        {
            GameObject go = new GameObject("Coin");
            go.tag = CoinTag;
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Outlined;
            SphereCollider col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.5f;
            Spin spin = go.AddComponent<Spin>();
            spin.DegreesPerSecond = SpinDegreesPerSecond;
            spin.PhaseDegreesPerMeter = SpinPhaseDegreesPerMeter;
            go.AddComponent<CoinPickup>();
            return go;
        }

        public static Mesh GetMesh()
        {
            if (_mesh == null)
            {
                MeshKit kit = new MeshKit();
                AddDisc(kit, Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)), Radius, 0.07f);
                _mesh = kit.ToMesh("Coin");
            }
            return _mesh;
        }

        /// <summary>Disk: tornanin y ekseni m ile cevrilir (90 derece x donusu: disk z'ye bakar).</summary>
        public static void AddDisc(MeshKit kit, Matrix4x4 m, float radius, float halfThickness)
        {
            float inner = radius * 0.55f;
            Vector2[] profile =
            {
                new Vector2(0f, halfThickness), new Vector2(inner, halfThickness), new Vector2(radius, halfThickness),
                new Vector2(radius, -halfThickness), new Vector2(inner, -halfThickness), new Vector2(0f, -halfThickness)
            };
            Color32[] colors = { Palette.CoinDark, Palette.CoinBody, Palette.CoinBody, Palette.CoinBody, Palette.CoinDark };
            kit.Lathe(profile, colors, 14, m);
        }
    }
}
