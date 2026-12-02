using System.Collections.Generic;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Tema okunabilirlik kurallari (saf). Sabit renkli oyun nesneleri her temada yoldan ve gokten secilmeli.
    ///
    /// Neden boyle: ilk hedefler "coin/yol >= 2:1" ve "Pufo/yol >= 1,8:1" WCAG parlaklik oranlari,
    /// "engel (#6A60A8)/yol >= 3:1" ile AYNI ANDA saglanamaz: engel kurali yol parlakligini L >= 0,58'e,
    /// Pufo kurali L &lt;= 0,33'e zorlar. Sabah paleti de coin 1,20, Pufo 1,06 verir. Coin ve Pufo
    /// konturlu nesneler: yoldan ayrilmalari koyu Ink konturu (parlaklik) ve ton farkiyla olur. Bu yuzden:
    ///   - engel: WCAG(ObstacleDark, yol) >= 3,0 (grafik nesne, hedef sayi);
    ///   - kontur: WCAG(Ink, yol) >= 4,5 (coin, Pufo, engel konturu yolda net);
    ///   - coin: CIE76 dE(CoinBody, yol) >= 40 (Sabah 66);  Pufo: dE(PufoBody, yol) >= 20 (Sabah 31);
    ///   - HUD: gokun her bandinda max(WCAG(HudText, gok), WCAG(Ink, gok)) >= 4,5 (metin hep konturlu).
    /// </summary>
    public static class ThemeRules
    {
        public const float MinObstacleContrast = 3.0f;
        public const float MinOutlineContrast = 4.5f;
        public const float MinCoinDeltaE = 40f;
        public const float MinPufoDeltaE = 20f;
        public const float MinHudContrast = 4.5f;

        /// <summary>Kural ihlallerini problems'e ekler; hic yoksa true.</summary>
        public static bool Check(ThemeData t, List<string> problems)
        {
            int before = problems.Count;
            Color32 road = t.RoadPink;

            float obstacle = Palette.ContrastRatio(Palette.ObstacleDark, road);
            if (obstacle < MinObstacleContrast) problems.Add(t.Name + ": engel/yol " + obstacle.ToString("0.00") + " < 3");

            float outline = Palette.ContrastRatio(Palette.Ink, road);
            if (outline < MinOutlineContrast) problems.Add(t.Name + ": kontur/yol " + outline.ToString("0.00") + " < 4,5");

            float coin = DeltaE(Palette.CoinBody, road);
            if (coin < MinCoinDeltaE) problems.Add(t.Name + ": coin/yol dE " + coin.ToString("0.0") + " < 40");

            float pufo = DeltaE(Palette.PufoBody, road);
            if (pufo < MinPufoDeltaE) problems.Add(t.Name + ": Pufo/yol dE " + pufo.ToString("0.0") + " < 20");

            CheckHud(t.Name + " gok ust", t.SkyTop, problems);
            CheckHud(t.Name + " gok orta", t.SkyMid, problems);
            CheckHud(t.Name + " ufuk", t.Horizon, problems);
            return problems.Count == before;
        }

        /// <summary>Konturlu HUD metninin bu gok renginde okunurlugu: dolgu ya da kontur, hangisi daha iyiyse.</summary>
        public static float HudLegibility(Color32 sky)
        {
            return Mathf.Max(Palette.ContrastRatio(Palette.HudText, sky), Palette.ContrastRatio(Palette.Ink, sky));
        }

        private static void CheckHud(string where, Color32 sky, List<string> problems)
        {
            float v = HudLegibility(sky);
            if (v < MinHudContrast) problems.Add(where + ": HUD " + v.ToString("0.00") + " < 4,5");
        }

        /// <summary>CIE76 renk farki (sRGB, D65). ~2 fark edilir, ~40+ belirgin baska renk.</summary>
        public static float DeltaE(Color32 a, Color32 b)
        {
            Vector3 la = Lab(a);
            Vector3 lb = Lab(b);
            return (la - lb).magnitude;
        }

        private static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        private static float Lin(byte v)
        {
            float s = v / 255f;
            return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f);
        }

        private static float F(float t)
        {
            return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
        }
    }
}
