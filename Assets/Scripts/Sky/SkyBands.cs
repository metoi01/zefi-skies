using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Gokyuzu bantlari (sanat yonu bolum 3 ve 5.1): SkyTop -> SkyMid -> Horizon arasi 7 duz bant,
    /// bantlar arasi 4x4 Bayer dither. Gradyan DEGIL, ayri renkli bantlar. Fever'da FeverSkyTop /
    /// FeverHorizon'a kayar. Saf kisim: Unity nesnesi gerektirmez.
    /// </summary>
    public static class SkyBands
    {
        public const int BandCount = 7;

        /// <summary>Doku genisligi: Bayer 4x4 deseni yatayda tekrar eder.</summary>
        public const int TextureWidth = 4;

        /// <summary>Dither bolgesi bant yuksekliginin kesri (bant cekirdeginin %55'i duz kalir).</summary>
        private const float DitherWidth = 0.45f;

        private static readonly byte[] Bayer =
        {
            0, 8, 2, 10,
            12, 4, 14, 6,
            3, 11, 1, 9,
            15, 7, 13, 5
        };

        /// <summary>k. bandin rengi (0 = en ust, BandCount-1 = ufuk). fever01 0..1.</summary>
        public static Color32 BandColor(int k, float fever01)
        {
            return BandColor(k, fever01, Palette.SkyTop, Palette.SkyMid, Palette.Horizon);
        }

        /// <summary>Tema tabanli bant rengi: tema (top/mid/hor) once, Fever onun uzerine karisir.</summary>
        public static Color32 BandColor(int k, float fever01, Color32 top, Color32 mid, Color32 hor)
        {
            float u = k / (float)(BandCount - 1);
            Color32 n = Ramp(top, mid, hor, u);
            if (fever01 <= 0f) return n;

            Color32 fMid = Mix(Palette.FeverSkyTop, Palette.FeverHorizon, 0.5f);
            Color32 f = Ramp(Palette.FeverSkyTop, fMid, Palette.FeverHorizon, u);
            return Mix(n, f, Mathf.Clamp01(fever01));
        }

        private static Color32 Ramp(Color32 top, Color32 mid, Color32 hor, float u)
        {
            return u < 0.5f ? Mix(top, mid, u * 2f) : Mix(mid, hor, (u - 0.5f) * 2f);
        }

        private static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, t)),
                255);
        }

        /// <summary>
        /// Bant indeksi: y satiri (0 = alt), height satirli dokuda. Ufuk cizgisinin altinda hep son bant.
        /// </summary>
        public static int BandAt(int x, int y, int height, float horizon01)
        {
            int horizonRow = Mathf.Clamp(Mathf.RoundToInt(height * horizon01), 0, height - 1);
            if (y <= horizonRow) return BandCount - 1;

            float span = height - horizonRow;
            float s = (height - 1 - y + 0.5f) / span; // 0 ust, 1 ufuk
            float f = s * BandCount;
            float b = (Bayer[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
            int idx = Mathf.FloorToInt(f + (b - 0.5f) * DitherWidth);
            return Mathf.Clamp(idx, 0, BandCount - 1);
        }

        /// <summary>TextureWidth x height renk dizisi (satir-oncelikli, y=0 alt).</summary>
        public static Color32[] Build(int height, float horizon01, float fever01, Color32[] buffer = null)
        {
            return Build(height, horizon01, fever01, Palette.SkyTop, Palette.SkyMid, Palette.Horizon, buffer);
        }

        /// <summary>Tema renkleriyle (top/mid/hor) doku dizisi; Fever tema uzerine karisir.</summary>
        public static Color32[] Build(int height, float horizon01, float fever01, Color32 top, Color32 mid, Color32 hor,
            Color32[] buffer = null)
        {
            int n = TextureWidth * height;
            if (buffer == null || buffer.Length != n) buffer = new Color32[n];

            var colors = new Color32[BandCount];
            for (int k = 0; k < BandCount; k++) colors[k] = BandColor(k, fever01, top, mid, hor);

            for (int y = 0; y < height; y++)
                for (int x = 0; x < TextureWidth; x++)
                    buffer[y * TextureWidth + x] = colors[BandAt(x, y, height, horizon01)];
            return buffer;
        }
    }
}
