using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Dunya malzemeleri: tum dunya mesh'leri koseye renkli, bu yuzden iki ortak malzeme yeter
    /// (konturlu: engel/coin/guclendirici; kontursuz: yol ve adalar). Konturlu: Bendrunner/PixelToon (TOON + OUTLINE,
    /// 2 pas). Kontursuz: Bendrunner/PixelToonPlain (yalniz TOON, 1 pas; PixelToon'un OUTLINE pasi LightMode etiketsiz,
    /// _OutlineWidth = 0 pasi kapatmaz, SetShaderPassEnabled calismaz: eski Plain nesne basina 2 draw call cizerdi).
    /// Shader sirasi (_BaseColor beyaz x kose rengi): PixelToon(Plain), yoksa Unlit/CurvedUnlit (kose rengi, egrilir),
    /// o da yoksa Unlit/Color (_Color beyaz; kose rengi kaybolur).
    /// </summary>
    public static class WorldMaterials
    {
        public const string ToonShaderName = "Bendrunner/PixelToon";
        public const string PlainShaderName = "Bendrunner/PixelToonPlain";

        private static Material _outlined;
        private static Material _plain;

        public static Material Outlined
        {
            get
            {
                if (_outlined == null) _outlined = Create("WorldOutlined", 1f, ToonShaderName);
                return _outlined;
            }
        }

        public static Material Plain
        {
            get
            {
                if (_plain == null) _plain = Create("WorldPlain", 0f, PlainShaderName);
                return _plain;
            }
        }

        private static Material Create(string name, float outlineWidth, string shaderName)
        {
            Shader toon = Shader.Find(shaderName);
            if (toon == null) toon = Shader.Find(ToonShaderName); // PixelToonPlain yoksa konturlu shader, genislik 0
            Material m;
            if (toon != null)
            {
                m = new Material(toon);
                m.SetColor("_BaseColor", Color.white);
                // Kose rengiyle carpilan golge bantlari (soluk lavanta tonlu).
                m.SetColor("_ShadeMid", new Color(0.86f, 0.83f, 0.92f, 1f));
                m.SetColor("_ShadeDark", new Color(0.66f, 0.62f, 0.78f, 1f));
                if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", Palette.Ink);
                if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", outlineWidth);
                m.SetFloat("_DitherAmount", 0.5f);
                m.SetFloat("_UseVertexColor", 1f);
            }
            else
            {
                Shader fallback = Shader.Find("Unlit/CurvedUnlit");
                if (fallback != null)
                {
                    m = new Material(fallback);
                }
                else
                {
                    m = new Material(Shader.Find("Unlit/Color"));
                    m.SetColor("_Color", Color.white);
                }
            }
            m.name = name;
            return m;
        }
    }
}
