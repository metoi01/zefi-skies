using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Pastel gokkusagi (6 renk). Paletin doygunluguna uyumlu: HSV doygunlugu 0,25..0,45, parlaklik >= 0,88
    /// (RoadPink / CoinBody / IslandGrass / SkyTop ile ayni aile). Sira kirmizi -> mor.
    /// </summary>
    public static class ComboPalette
    {
        /// <summary>Mercan kirmizi (pastel).</summary>
        public static readonly Color32 Red = Palette.FromHex("#F7A1A8");
        /// <summary>Seftali turuncu.</summary>
        public static readonly Color32 Orange = Palette.FromHex("#FFC09A");
        /// <summary>Tereyagi sari.</summary>
        public static readonly Color32 Yellow = Palette.FromHex("#FFE38F");
        /// <summary>Nane yesil.</summary>
        public static readonly Color32 Green = Palette.FromHex("#A8E0B4");
        /// <summary>Gok mavi.</summary>
        public static readonly Color32 Blue = Palette.FromHex("#9FC6F2");
        /// <summary>Lila mor.</summary>
        public static readonly Color32 Violet = Palette.FromHex("#C3A8EC");

        public static readonly Color32[] Colors = { Red, Orange, Yellow, Green, Blue, Violet };
        public static readonly string[] Names = { "Red", "Orange", "Yellow", "Green", "Blue", "Violet" };

        public static int Count => Colors.Length;

        /// <summary>Dongusel ornek: t 0..1 (1 = 0), renkler arasi dogrusal karisim.</summary>
        public static Color32 Sample(float t)
        {
            float x = t - Mathf.Floor(t);
            float f = x * Colors.Length;
            int i = (int)f;
            if (i >= Colors.Length) i = 0;
            int j = (i + 1) % Colors.Length;
            return Color32.Lerp(Colors[i], Colors[j], f - i);
        }

        /// <summary>WCAG goreli parlaklik (0..1), fotosensitivite olcumu icin.</summary>
        public static float Luminance(Color32 c)
        {
            return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        }

        private static float Lin(byte channel)
        {
            float v = channel / 255f;
            return v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }
    }
}
