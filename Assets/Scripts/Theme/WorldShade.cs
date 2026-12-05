using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Dunya malzemelerinin golge bantlari (saf veri + yardimci). PixelToon golge bantlari kose rengini kanal kanal carpar:
    /// eski carpanlar (0,86/0,83/0,92 ve 0,66/0,62/0,78) mavi kanali az koyultup kirmiziyi cok kisiyor, golge gri-mor cikiyordu.
    /// Burada kirmizi az, mavi cok koyulur (Pufo ile ayni sicak dil: PufoMaterials 0,95/0,84/0,80 ve 0,86/0,68/0,64; dunyada
    /// biraz daha yumusak, cunku engel boyalari zaten koyu). Gecede paylasilan malzemeye serin varyant verilir: ayni malzeme,
    /// yalniz iki renk degeri (yeni malzeme ya da draw call yok).
    /// </summary>
    public static class WorldShade
    {
        public static readonly Color Mid = new Color(0.93f, 0.86f, 0.88f, 1f);
        public static readonly Color Dark = new Color(0.78f, 0.66f, 0.74f, 1f);

        public static readonly Color NightMid = new Color(0.86f, 0.88f, 0.98f, 1f);
        public static readonly Color NightDark = new Color(0.64f, 0.68f, 0.90f, 1f);

        /// <summary>Gece temasinin ThemeData indeksi (Gece: serin golge).</summary>
        public const int NightTheme = 4;

        public static Color MidAt(float night01)
        {
            return Color.Lerp(Mid, NightMid, Mathf.Clamp01(night01));
        }

        public static Color DarkAt(float night01)
        {
            return Color.Lerp(Dark, NightDark, Mathf.Clamp01(night01));
        }

        /// <summary>
        /// Gecelik (0..1): k. tema ile k+1. tema arasindaki karisimda (blend 0..1; ThemeDirector'un uyguladigi basamak) Gece payi.
        /// Alacakaranlik -> Gece'de 0'dan 1'e, Gece -> Sabah'ta 1'den 0'a; diger temalarda 0. Indeks dongusel.
        /// </summary>
        public static float Night01(int k, float blend)
        {
            float a = IsNight(k) ? 1f : 0f;
            float b = IsNight(k + 1) ? 1f : 0f;
            return Mathf.Lerp(a, b, Mathf.Clamp01(blend));
        }

        /// <summary>Malzemenin iki golge rengini gecelik payina gore yazar (ozellik yoksa dokunmaz).</summary>
        public static void Apply(Material m, float night01)
        {
            if (m == null) return;
            if (m.HasProperty("_ShadeMid")) m.SetColor("_ShadeMid", MidAt(night01));
            if (m.HasProperty("_ShadeDark")) m.SetColor("_ShadeDark", DarkAt(night01));
        }

        private static bool IsNight(int index)
        {
            int n = ThemeData.Count;
            return ((index % n) + n) % n == NightTheme;
        }
    }
}
