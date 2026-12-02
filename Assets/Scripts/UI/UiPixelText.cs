using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Piksel yazi tipini EKRANDA tam piksel katinda cizdirir. Tasarimda boyut = font pikseli (k) x 11;
    /// kanvas olcegi s ile gercek ekranda bu k*s piksel eder (ornegin telefonda 0,36 olcekte 3,25: kesirli, glifler
    /// bozulur). Burada ekran piksel kati m = yuvarla(k*s) secilir, yazi boyutu 11*m/s kanvas birimine ayarlanir:
    /// glif = tam 11*m ekran pikseli, kontur ve golge kalinligi = tam ekran pikseli. Olcek 1'de (1080x1920) hicbir sey degismez.
    /// Kontur kalinligi font pikselinin ~1/3'u (ince): 1 piksellik kalemlerin kapali/ic bosluklari (8, e, a) dolmasin.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class UiPixelText : MonoBehaviour
    {
        /// <summary>Font pikseli kati (tasarim boyutu = HudFonts.Size(Pixels) kanvas birimi).</summary>
        public int Pixels = 6;

        /// <summary>Rakam metni (skor, coin, carpan): HudFonts.Digits() yazi tipi ve izgarasi, ince kontur (5/8, 6/9/0 ayrissin).</summary>
        public bool Digits;

        internal Shadow Bold;      // "kalin" (yalniz baslik): govde rengiyle 1 font piksel sagda kopya
        internal Outline Outline;
        internal Shadow Shadow;

        private Text _text;
        private float _appliedScale = -1f;

        /// <summary>Bir font pikselinin ekran piksel kati (en az 1).</summary>
        public static int ScreenPixels(int k, float scale)
        {
            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(1, k) * Mathf.Max(0.01f, scale)));
        }

        /// <summary>Kanvas biriminde yazi boyutu: ekranda tam 11 x ScreenPixels piksel.</summary>
        public static int SnappedFontSize(int k, float scale)
        {
            return SnappedFontSize(k, scale, false);
        }

        /// <summary>Rakamda rakam yazi tipinin izgarasi ve piksel kati (HudFonts.DigitGrid / DigitFontPixels) kullanilir.</summary>
        public static int SnappedFontSize(int k, float scale, bool digits)
        {
            float s = Mathf.Max(0.01f, scale);
            int grid = digits ? HudFonts.DigitGrid() : HudFonts.GridPx;
            int fontPixels = digits ? HudFonts.DigitFontPixels(k) : k;
            return Mathf.Max(1, Mathf.RoundToInt(grid * ScreenPixels(fontPixels, s) / s));
        }

        /// <summary>Tasarim boyutunda kontur kalinligi (kanvas birimi): font pikselinin ~1/3'u, en az 2.</summary>
        public static int OutlineUnits(int k)
        {
            return Mathf.Max(2, Mathf.RoundToInt(Mathf.Max(1, k) / 3f));
        }

        /// <summary>
        /// Rakam konturu (kanvas birimi): k'dan bagimsiz 1 birim. Font piksel kalemleri 1 piksel; 'k/3' kalin kontur
        /// 5'in acik kenarini ve 6/9/0'in ic bosluklarini kapatip 5/8'i ayirt edilmez yapiyordu.
        /// </summary>
        public const int DigitOutline = 1;

        /// <summary>Rakam alt golgesi (kanvas birimi): derinlik verir, kenar bosluklarini kapatmaz.</summary>
        public const int DigitShadow = 2;

        /// <summary>Kontur kalinligi (kanvas birimi): rakamda DigitOutline, diger metinde k/3.</summary>
        public static int OutlineUnits(int k, bool digits)
        {
            return digits ? DigitOutline : OutlineUnits(k);
        }

        /// <summary>Alt golge kalinligi (kanvas birimi): rakamda DigitShadow, diger metinde konturla ayni.</summary>
        public static int ShadowUnits(int k, bool digits)
        {
            return digits ? DigitShadow : OutlineUnits(k);
        }

        /// <summary>Kanvas biriminde kontur kalinligi: ekranda tam sayida piksel (en az 1).</summary>
        public static float SnappedDistance(int k, float scale)
        {
            return SnappedDistance(k, scale, false);
        }

        public static float SnappedDistance(int k, float scale, bool digits)
        {
            return Snap(OutlineUnits(k, digits), scale);
        }

        public static float SnappedShadow(int k, float scale, bool digits)
        {
            return Snap(ShadowUnits(k, digits), scale);
        }

        private static float Snap(int units, float scale)
        {
            float s = Mathf.Max(0.01f, scale);
            return Mathf.Max(1, Mathf.RoundToInt(units * s)) / s;
        }

        private void OnEnable()
        {
            Refresh(true);
        }

        private void Update()
        {
            Refresh(false);
        }

        /// <summary>Kanvas olcegi degistiyse (ya da force) boyutu ve konturu yeniden ayarlar.</summary>
        public void Refresh(bool force)
        {
            if (_text == null) _text = GetComponent<Text>();
            Canvas canvas = _text.canvas;
            float s = canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
            if (!force && Mathf.Approximately(s, _appliedScale)) return;
            _appliedScale = s;

            _text.fontSize = SnappedFontSize(Pixels, s, Digits);
            float d = SnappedDistance(Pixels, s, Digits);
            float sd = SnappedShadow(Pixels, s, Digits);
            if (Bold != null) Bold.effectDistance = new Vector2(ScreenPixels(Pixels, s) / Mathf.Max(0.01f, s), 0f);
            if (Outline != null) Outline.effectDistance = new Vector2(d, -d);
            if (Shadow != null) Shadow.effectDistance = new Vector2(0f, -sd);
        }
    }
}
