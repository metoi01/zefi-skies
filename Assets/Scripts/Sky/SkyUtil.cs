using UnityEngine;

namespace Bendrunner.Sky
{
    internal static class SkyUtil
    {
        /// <summary>Fever karisimi bu kadar basamaga yuvarlanir; doku yalniz basamak degisince yeniden boyanir.</summary>
        public const int FeverSteps = 16;

        public static int FeverStep(float blend)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(blend) * FeverSteps);
        }

        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public static Shader FindSpriteShader()
        {
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Unlit/Transparent Cutout");
            return s;
        }

        public static Mesh CreateQuad(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            m.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            var white = new Color32(255, 255, 255, 255);
            m.colors32 = new[] { white, white, white, white };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.1f));
            return m;
        }

        public static void ConfigureRenderer(MeshRenderer r)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
    }
}
