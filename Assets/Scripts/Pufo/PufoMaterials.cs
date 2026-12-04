using System.Collections.Generic;
using UnityEngine;
using Bendrunner.Core.Visual;

namespace Bendrunner.Pufo
{
    /// <summary>
    /// Pufo malzemeleri: Bendrunner/PixelToon, yoksa Unlit/Color yedegi.
    /// Her (renk, kontur) cifti icin tek malzeme; sahibi PufoRig, Dispose ile yok eder.
    /// </summary>
    internal sealed class PufoMaterials
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int ShadeMidId = Shader.PropertyToID("_ShadeMid");
        private static readonly int ShadeDarkId = Shader.PropertyToID("_ShadeDark");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        private readonly Dictionary<(Color32, bool), Material> _cache = new Dictionary<(Color32, bool), Material>();

        public Material Get(Color32 color, bool outline)
        {
            var key = (color, outline);
            if (_cache.TryGetValue(key, out Material cached) && cached != null) return cached;

            var mat = new Material(FindShader()) { name = "Pufo_" + ColorUtility.ToHtmlStringRGB(color) };
            Color c = color;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, c);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, c);
            // Sicak golge (referans: kaysi -> koyu turuncu, krem -> sicak bej; gri-lavanta degil).
            if (mat.HasProperty(ShadeMidId)) mat.SetColor(ShadeMidId, Warm(c, ShadeMidTint));
            if (mat.HasProperty(ShadeDarkId)) mat.SetColor(ShadeDarkId, Warm(c, ShadeDarkTint));
            if (mat.HasProperty(OutlineColorId)) mat.SetColor(OutlineColorId, (Color)Palette.Ink);
            if (!outline && mat.HasProperty(OutlineWidthId)) mat.SetFloat(OutlineWidthId, 0f);

            _cache[key] = mat;
            return mat;
        }

        private static readonly int UseVertexColorId = Shader.PropertyToID("_UseVertexColor");
        private Material _vertexTinted;

        /// <summary>
        /// Kose rengiyle carpilan malzeme (kuyruk: tek mesh, tek cizim; tup govde tonunda, uc tutam acik). Taban rengi
        /// color (en acik ton); kose rengi (0..1) her uc toon bandini kanal kanal carpar, Warm da kanal carpimi oldugu icin
        /// kose rengi govde/gobek orani olan koseler tam olarak govde malzemesinin bantlarini verir.
        /// </summary>
        public Material GetVertexTinted(Color32 color)
        {
            if (_vertexTinted != null) return _vertexTinted;
            Material src = Get(color, true);
            _vertexTinted = new Material(src) { name = src.name + "_VertexTint" };
            if (_vertexTinted.HasProperty(UseVertexColorId)) _vertexTinted.SetFloat(UseVertexColorId, 1f);
            return _vertexTinted;
        }

        /// <summary>Kontur rengi (dokunulmazlik dalgasi): bu ornegin tum malzemelerine; ayirmasiz.</summary>
        public void SetOutlineColor(Color color)
        {
            foreach (var m in _cache.Values)
                if (m != null && m.HasProperty(OutlineColorId)) m.SetColor(OutlineColorId, color);
            if (_vertexTinted != null && _vertexTinted.HasProperty(OutlineColorId)) _vertexTinted.SetColor(OutlineColorId, color);
        }

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static Texture2D _shadowTex;
        private Material _shadowMat;

        /// <summary>Blob golge: Palette.Shadow, 4x4 Bayer dither'li daire dokusu (Point), seffaf. Sprites/Default (her yapida var).</summary>
        public Material GetShadow()
        {
            if (_shadowMat != null) return _shadowMat;
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Transparent");
            if (sh == null) sh = FindShader();
            _shadowMat = new Material(sh) { name = "Pufo_Shadow" };
            if (_shadowMat.HasProperty(MainTexId)) _shadowMat.SetTexture(MainTexId, ShadowTexture());
            if (_shadowMat.HasProperty(ColorId)) _shadowMat.SetColor(ColorId, Color.white);
            if (_shadowMat.HasProperty(BaseColorId)) _shadowMat.SetColor(BaseColorId, Color.white);
            return _shadowMat;
        }

        private static readonly int[] Bayer4 = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        private static Texture2D ShadowTexture()
        {
            if (_shadowTex != null) return _shadowTex;
            const int n = 24;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "PufoShadowDither", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            Color32 c = Palette.Shadow;
            float r0 = n * 0.5f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f - r0) / r0, dy = (y + 0.5f - r0) / r0;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                // yogunluk: ortada 0,85, kenarda 0,1; sinirdan disari bos
                float density = r >= 1f ? 0f : Mathf.Lerp(0.85f, 0.1f, Mathf.Clamp01((r - 0.35f) / 0.65f));
                float threshold = (Bayer4[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
                px[y * n + x] = density > threshold ? c : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _shadowTex = tex;
            return tex;
        }

        // Kanal carpanlari: kirmizi az, mavi cok koyulur (sicak ton kaymasi).
        private static readonly Color ShadeMidTint = new Color(0.95f, 0.84f, 0.80f, 1f);
        private static readonly Color ShadeDarkTint = new Color(0.86f, 0.68f, 0.64f, 1f);

        private static Color Warm(Color c, Color tint)
        {
            return new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, 1f);
        }

        public void Dispose()
        {
            foreach (var m in _cache.Values)
            {
                if (m == null) continue;
                if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m);
            }
            _cache.Clear();
            if (_vertexTinted != null)
            {
                if (Application.isPlaying) Object.Destroy(_vertexTinted); else Object.DestroyImmediate(_vertexTinted);
                _vertexTinted = null;
            }
            if (_shadowMat != null)
            {
                if (Application.isPlaying) Object.Destroy(_shadowMat); else Object.DestroyImmediate(_shadowMat);
                _shadowMat = null;
            }
        }

        private static Shader FindShader()
        {
            Shader s = Shader.Find("Bendrunner/PixelToon");
            if (s == null) s = Shader.Find("Unlit/Color");
            if (s == null) s = Shader.Find("Sprites/Default");
            return s;
        }
    }
}
