using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Arayuz yazi tipi TEK yerden: Pixelify Sans (SIL OFL 1.1; Assets/Fonts/Resources, lisans CREDITS.md).
    /// Yazi tipi 1000 birimlik em'de ~91 birimlik piksel izgarasina cizilmis: 1 font pikseli = em / 11.
    /// Bu yuzden tum boyutlar 11'in tam kati olmali (Size). Yazi tipi yuklenemezse yerlesik LegacyRuntime.ttf'e dusulur.
    /// </summary>
    public static class HudFonts
    {
        public const string ResourcePath = "PixelifySans";

        /// <summary>Em basina font pikseli (cap yuksekligi 7 piksel = 643 birim; piksel ~91 birim).</summary>
        public const int GridPx = 11;

        private static Font _font;

        /// <summary>Font pikselinin k kati kadar yazi boyutu (em, piksel/kanvas birimi).</summary>
        public static int Size(int k)
        {
            return GridPx * Mathf.Max(1, k);
        }

        public const string DigitsResourcePath = "Silkscreen-Regular";

        /// <summary>Rakam yazi tipinin em basina font pikseli (Silkscreen: piksel = em / 8, rakam 5x5 piksel).</summary>
        public const int DigitGridPx = 8;

        private static Font _digits;

        /// <summary>
        /// Rakam yazi tipi (skor, coin sayisi, carpan rozeti) TEK yerde: Silkscreen (SIL OFL 1.1; Assets/Fonts/Resources,
        /// lisans CREDITS.md). Pixelify Sans'in 5 ile 8'i (ve 6/9/0) HUD boyutunda ayirt edilmiyordu: 1 piksellik
        /// kalemler ve 1 piksellik acik kenarlar konturla kapaniyordu. Silkscreen rakami 5x5 iri piksel, acik kenarlari
        /// 1 tam piksel. Yuklenemezse Get()'e dusulur (ayni izgara kurallari).
        /// </summary>
        public static Font Digits()
        {
            if (_digits == null)
            {
                _digits = Resources.Load<Font>(DigitsResourcePath);
                if (_digits == null) return Get();
                PointFilter(_digits);
                Get();   // textureRebuilt aboneligi kurulu olsun
            }
            return _digits;
        }

        /// <summary>Rakam yazi tipi ayri bir yazi tipi mi (yedege dusmediyse true).</summary>
        public static bool DigitsSeparate()
        {
            return !ReferenceEquals(Digits(), Get());
        }

        /// <summary>Rakam yazi tipinin em basina font pikseli (yedekte Pixelify izgarasi).</summary>
        public static int DigitGrid()
        {
            return DigitsSeparate() ? DigitGridPx : GridPx;
        }

        /// <summary>
        /// Rakamda tasarim k'si (Pixelify font pikseli kati) rakam yazi tipinin piksel katina cevrilir: ayni em, ayni
        /// gorsel boy (skor 9 -> 12, coin 7 -> 10, rozet 6 -> 8).
        /// </summary>
        public static int DigitFontPixels(int k)
        {
            if (!DigitsSeparate()) return Mathf.Max(1, k);
            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(1, k) * (float)GridPx / DigitGridPx));
        }

        /// <summary>Rakam metni tasarim boyutu (kanvas birimi): rakam izgarasinin tam kati.</summary>
        public static int DigitSize(int k)
        {
            return DigitGrid() * DigitFontPixels(k);
        }

        public static Font Get()
        {
            if (_font == null)
            {
                _font = Resources.Load<Font>(ResourcePath);
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Font.textureRebuilt -= OnTextureRebuilt;
                Font.textureRebuilt += OnTextureRebuilt;
                PointFilter(_font);
            }
            return _font;
        }

        // Dinamik yazi dokusu yeniden kurulunca Point suzgeci geri gelir: tekrar koy (piksel kenarlari bulanmasin).
        private static void OnTextureRebuilt(Font f)
        {
            if (f == _font || f == _digits) PointFilter(f);
        }

        private static void PointFilter(Font f)
        {
            if (f != null && f.material != null && f.material.mainTexture != null)
                f.material.mainTexture.filterMode = FilterMode.Point;
        }
    }
}
