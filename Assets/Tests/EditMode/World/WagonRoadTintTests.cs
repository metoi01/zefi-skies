using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Birlesik kod (feat/road-colorful + vagon): vagon guverte ve rampa renkleri (WagonFactory) renkli yolun BUTUN renklerine
    /// karsi CIE76 dE &gt;= 15 olmali. WagonFactoryTests yalniz taban yol paletine (RoadPalette) baktigi icin renkli yol tonlari
    /// (RoadTint: yol / krem / kenar rengi ile ton karisimi, 1/3..3/3 basamak, her saf tema ve karisim) bu testle sinanir.
    /// Esik WagonFactoryTests'tekiyle ayni (15); gevsetilmez.
    /// </summary>
    public class WagonRoadTintTests
    {
        private const float MinDeltaE = 15f;

        // RoadTintTests'teki kurallarin birebir kopyasi (o test baska bir test assembly'sinde: paylasilamaz).
        private static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32((byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t), (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
                (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t), 255);
        }

        private static float Lin(byte v)
        {
            float s = v / 255f;
            return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f);
        }

        private static float F(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }

        private static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            return new Vector3(116f * F(y) - 16f, 500f * (F(x) - F(y)), 200f * (F(y) - F(z)));
        }

        private static float DeltaE(Color32 a, Color32 b) { return (Lab(a) - Lab(b)).magnitude; }

        private static IEnumerable<KeyValuePair<ThemeData, int[]>> ThemesAndNeighbourBiomes()
        {
            for (int i = 0; i < ThemeData.Count; i++)
            {
                yield return new KeyValuePair<ThemeData, int[]>(ThemeData.At(i), new[] { i });
                for (int k = 1; k <= 3; k++)
                    yield return new KeyValuePair<ThemeData, int[]>(
                        ThemeData.Lerp(ThemeData.At(i), ThemeData.At(i + 1), k * 0.25f), new[] { i, (i + 1) % ThemeData.Count });
            }
        }

        // Sabah (biyom 0) guverte, renkli yolun nane bandi #BCF2C9 ile dE 14,4 idi; tasarim ayari: WagonFactory.BiomeBlue[0] = 0,97 -> 16,9 / 16,0.
        [Test]
        public void WagonDeckAndRamp_AreFar_FromEveryRoadTintMix()
        {
            var hues = new Color32[RoadTint.HueCount];
            float worst = float.MaxValue;
            string worstWhere = "";
            var perBiome = new float[ThemeData.Count];
            for (int b = 0; b < perBiome.Length; b++) perBiome[b] = float.MaxValue;
            foreach (KeyValuePair<ThemeData, int[]> pair in ThemesAndNeighbourBiomes())
            {
                ThemeData t = pair.Key;
                RoadTint.Hues(t, hues);
                foreach (int biome in pair.Value)
                {
                    Color32 deck = WagonFactory.TopColorFor(biome), ramp = WagonFactory.RampColorFor(biome);
                    for (int h = 0; h < hues.Length; h++)
                        for (int s = 1; s <= 3; s++)
                            foreach (Color32 road in new[] { t.RoadPink, t.RoadCream, t.RoadEdge })
                            {
                                Color32 c = Mix(road, hues[h], s / 3f);
                                float d = Mathf.Min(DeltaE(deck, c), DeltaE(ramp, c));
                                if (d < perBiome[biome]) perBiome[biome] = d;
                                if (d < worst) { worst = d; worstWhere = t.Name + " vagon biyom " + biome + " ton " + h + " basamak " + s + "/3"; }
                            }
                }
            }
            var log = new System.Text.StringBuilder();
            for (int b = 0; b < perBiome.Length; b++) log.Append("biyom " + b + ": " + perBiome[b].ToString("0.0") + "; ");
            TestContext.WriteLine("[WAGON-ROADTINT] en yakin dE (guverte/rampa - renkli yol): " + log + "en kotu: " + worst.ToString("0.0") + " (" + worstWhere + ")");
            Assert.GreaterOrEqual(worst, MinDeltaE, "vagon, renkli yol tonuna dE >= 15 olmali: " + worstWhere);
        }
    }
}
