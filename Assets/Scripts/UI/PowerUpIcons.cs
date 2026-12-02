using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Yeni guclendirici ikonlari (12x12 piksel, PixelIcons ile ayni dil: Palette renkleri, Ink kontur, nokta filtre).
    /// Magnet: adacayi yuvarlak cekirdek + cevresinde uc altin nokta (cekim alani). At nali/miknatis klisesi yok.
    /// </summary>
    public static class PowerUpIcons
    {
        public const int Size = PixelIcons.Size;

        private static Sprite _magnet;

        public static Sprite Magnet()
        {
            if (_magnet != null) return _magnet;
            var px = new Color32[Size * Size];
            Ellipse(px, 6f, 6.2f, 2.9f, 2.9f, Palette.Accent);
            Set(px, 5, 4, Palette.CloudLight);           // cekirdek parlamasi
            Set(px, 4, 5, Palette.CloudLight);
            // Uc yorunge noktasi (2x2): ust-sag, sol, alt-sag.
            Block(px, 9, 1, Palette.CoinBody);
            Block(px, 1, 5, Palette.CoinBody);
            Block(px, 8, 9, Palette.CoinBody);
            Outline(px, Palette.Ink);
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            t.SetPixels32(px);
            t.Apply(false, false);
            _magnet = Sprite.Create(t, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            _magnet.hideFlags = HideFlags.HideAndDontSave;
            return _magnet;
        }

        // ust-sol orijinli koordinatlar
        private static void Set(Color32[] p, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            p[(Size - 1 - y) * Size + x] = c;
        }

        private static Color32 Get(Color32[] p, int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return new Color32(0, 0, 0, 0);
            return p[(Size - 1 - y) * Size + x];
        }

        private static void Block(Color32[] p, int x, int y, Color32 c)
        {
            Set(p, x, y, c); Set(p, x + 1, y, c); Set(p, x, y + 1, c); Set(p, x + 1, y + 1, c);
        }

        private static void Ellipse(Color32[] p, float cx, float cy, float rx, float ry, Color32 c)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                    if (dx * dx + dy * dy <= 1f) Set(p, x, y, c);
                }
        }

        private static void Outline(Color32[] p, Color32 ink)
        {
            var snap = (Color32[])p.Clone();
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (Get(snap, x, y).a != 0) continue;
                    if (Get(snap, x - 1, y).a != 0 || Get(snap, x + 1, y).a != 0 || Get(snap, x, y - 1).a != 0 || Get(snap, x, y + 1).a != 0)
                        Set(p, x, y, ink);
                }
        }
    }
}
