using Bendrunner.Core.Visual;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Islevsel engel ailelerinin biyoma gore kaymasi (saf, deterministik; yeni hex yok). Govde: ayni ton, biyom parlaklik
    /// carpani (Sabah 1,00, Nane 1,04, Gun batimi 0,98, Alacakaranlik 0,96, Gece 0,92). Koyu kenar: ailenin koyu tonu, biyomun
    /// SkyTop rengine %15 karistirilmis (engel gokle ayni havada durur; yola karsi >= 3:1 PaletteFamilyTests'te). Acik serit:
    /// biyomun yol krem rengi (t.RoadCream).
    /// </summary>
    public static class BiomeTint
    {
        /// <summary>Koyu kenarin biyom gok rengine karisma orani.</summary>
        public const float EdgeSkyMix = 0.15f;

        // ThemeData sirasi: Sabah, Nane, Gun batimi, Alacakaranlik, Gece.
        private static readonly float[] Brightness01 = { 1.00f, 1.04f, 0.98f, 0.96f, 0.92f };

        /// <summary>Biyomun govde parlaklik carpani (indeks dongusel).</summary>
        public static float Brightness(int biome)
        {
            int n = Brightness01.Length;
            return Brightness01[((biome % n) + n) % n];
        }

        /// <summary>Aile govdesi, biyom parlakligiyla (ton ayni, kanallar carpilir).</summary>
        public static Color32 Body(Color32 family, int biome)
        {
            return DecorFactory.Tone(family, Brightness(biome));
        }

        /// <summary>Ailenin koyu tonu, biyomun SkyTop rengine %15 karistirilmis.</summary>
        public static Color32 Edge(Color32 familyDark, int biome)
        {
            Color32 sky = ThemeData.At(biome).SkyTop;
            return new Color32(
                Mix(familyDark.r, sky.r), Mix(familyDark.g, sky.g), Mix(familyDark.b, sky.b), 255);
        }

        /// <summary>Acik serit: biyomun yol krem rengi.</summary>
        public static Color32 Stripe(int biome)
        {
            return ThemeData.At(biome).RoadCream;
        }

        private static byte Mix(byte a, byte b)
        {
            return (byte)Mathf.RoundToInt(Mathf.Lerp(a, b, EdgeSkyMix));
        }
    }
}
