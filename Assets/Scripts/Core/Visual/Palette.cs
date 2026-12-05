using System;
using System.Globalization;
using UnityEngine;

namespace Bendrunner.Core.Visual
{
    /// <summary>
    /// Bendrunner pastel paleti. Renkler tek yerden gelir;
    /// kodda baska yerde hex yazilmaz.
    /// </summary>
    public static class Palette
    {
        public static readonly Color32 Ink = FromHex("#2B2340");
        public static readonly Color32 Shadow = FromHex("#4A3F66");

        public static readonly Color32 SkyTop = FromHex("#A9C8F0");
        public static readonly Color32 SkyMid = FromHex("#C9DDF6");
        public static readonly Color32 Horizon = FromHex("#F6D9E4");

        public static readonly Color32 CloudLight = FromHex("#FFFDF8");
        public static readonly Color32 CloudBase = FromHex("#F7EEF6");
        public static readonly Color32 CloudMid = FromHex("#E6DDF0");
        public static readonly Color32 CloudShade = FromHex("#C3BCE0");

        public static readonly Color32 IslandGrass = FromHex("#A8DDB5");
        public static readonly Color32 IslandSoil = FromHex("#D9B8A0");

        public static readonly Color32 RoadPink = FromHex("#F7B8CC");
        public static readonly Color32 RoadCream = FromHex("#FFF1DC");
        public static readonly Color32 RoadEdge = FromHex("#E58FAE");

        public static readonly Color32 PufoBody = FromHex("#FFC29A");
        public static readonly Color32 PufoBelly = FromHex("#FFF1DC");
        public static readonly Color32 PufoCheek = FromHex("#F58BA0");

        public static readonly Color32 CoinBody = FromHex("#FFD866");
        public static readonly Color32 CoinLight = FromHex("#FFF4B8");
        public static readonly Color32 CoinDark = FromHex("#D9A441");

        public static readonly Color32 ObstacleLavender = FromHex("#8E86C9");
        public static readonly Color32 ObstacleDark = FromHex("#6A60A8");

        // Islevsel engel aileleri (govde, koyu kenar, acik serit): renk gorevi soyler. Kapali/kiraz: gec, kapali. Atla/nane-turkuaz:
        // ustunden atla. Egil/murdum: altindan egil. Firsat/bal: coin rengi (CoinBody/CoinDark) + karamel. Engel boyalari yoldan,
        // Pufo'dan ve birbirinden ayrik; kenar tonlari her biyomun yolunda >= 3:1 (PaletteFamilyTests).
        public static readonly Color32 ObstacleCherry = FromHex("#D2506A");
        public static readonly Color32 ObstacleCherryDark = FromHex("#8C2A48");
        public static readonly Color32 ObstacleCherryLight = FromHex("#F08A98");
        public static readonly Color32 ObstacleMint = FromHex("#2E9A8E");
        public static readonly Color32 ObstacleMintDark = FromHex("#1C6660");
        public static readonly Color32 ObstacleMintLight = FromHex("#8FD8C8");
        public static readonly Color32 ObstaclePlum = FromHex("#7656C2");
        public static readonly Color32 ObstaclePlumDark = FromHex("#463287");
        public static readonly Color32 ObstaclePlumLight = FromHex("#B8A4EE");
        public static readonly Color32 ObstacleCaramel = FromHex("#E0904A");

        public static readonly Color32 Accent = FromHex("#7FB48F");

        // Vagon govde boyalari (biyom basina; WagonFactory.LiveryFor). Yol renklerinden ve vagon ust yuzunden ayrik, adacayindan uzak.
        public static readonly Color32 WagonCandy = FromHex("#C95F86");
        public static readonly Color32 WagonMint = FromHex("#2F8274");
        public static readonly Color32 WagonWood = FromHex("#B97A4E");
        public static readonly Color32 WagonIce = FromHex("#3F82C4");
        public static readonly Color32 WagonNavy = FromHex("#2B2F72");
        public static readonly Color32 WagonRampWood = FromHex("#B08B66");
        public static readonly Color32 WagonRampCaramel = FromHex("#C98A55");
        public static readonly Color32 WagonRoofGrey = FromHex("#7A7686");
        public static readonly Color32 WagonRoofGreyNight = FromHex("#8C8898");
        public static readonly Color32 HudText = FromHex("#FFFBF5");

        public static readonly Color32 FeverSkyTop = FromHex("#FFC7A8");
        public static readonly Color32 FeverHorizon = FromHex("#FFE2B8");
        public static readonly Color32 FeverCloud = FromHex("#FFE6D6");

        /// <summary>"#RRGGBB" ya da "RRGGBB" bicimini opak Color32'ye cevirir.</summary>
        public static Color32 FromHex(string hex)
        {
            if (hex == null)
                throw new ArgumentException("Hex bos olamaz.", nameof(hex));

            string s = hex.StartsWith("#", StringComparison.Ordinal) ? hex.Substring(1) : hex;
            if (s.Length != 6
                || !byte.TryParse(s.Substring(0, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte r)
                || !byte.TryParse(s.Substring(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte g)
                || !byte.TryParse(s.Substring(4, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte b))
            {
                throw new ArgumentException("Gecersiz hex: '" + hex + "' (beklenen #RRGGBB).", nameof(hex));
            }

            return new Color32(r, g, b, 255);
        }

        /// <summary>WCAG 2.x kontrast orani (1..21); sirasi onemsiz.</summary>
        public static float ContrastRatio(Color32 a, Color32 b)
        {
            float la = RelativeLuminance(a);
            float lb = RelativeLuminance(b);
            float hi = Mathf.Max(la, lb);
            float lo = Mathf.Min(la, lb);
            return (hi + 0.05f) / (lo + 0.05f);
        }

        private static float RelativeLuminance(Color32 c)
        {
            return 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);
        }

        private static float Linear(byte channel)
        {
            float v = channel / 255f;
            return v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }
    }
}
