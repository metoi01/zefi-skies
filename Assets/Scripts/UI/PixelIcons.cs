using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Kodla cizilen 12x12 piksel ikonlar (sanat yonu bolum 5 guclendirici tablosu) ve halka.
    /// Texture2D'ler FilterMode.Point; renkler yalniz Palette'ten.
    /// </summary>
    public static class PixelIcons
    {
        public const int Size = 12;
        public const int RingSize = 20;

        private static Sprite _coin, _invincible, _coinsDoubled, _highJump, _ring, _disc;

        public static Sprite Coin() { return Cached(ref _coin, BuildCoin); }
        public static Sprite Invincible() { return Cached(ref _invincible, BuildInvincible); }
        public static Sprite CoinsDoubled() { return Cached(ref _coinsDoubled, BuildCoinsDoubled); }
        public static Sprite HighJump() { return Cached(ref _highJump, BuildHighJump); }
        /// <summary>Beyaz halka (20x20, kalinlik 3); renk Image.color ile verilir.</summary>
        public static Sprite Ring() { return Cached(ref _ring, BuildRing); }
        /// <summary>Beyaz dolu daire (20x20); renk Image.color ile verilir.</summary>
        public static Sprite Disc() { return Cached(ref _disc, BuildDisc); }

        private delegate Texture2D Builder();

        private static Sprite Cached(ref Sprite slot, Builder build)
        {
            if (slot == null)
            {
                Texture2D t = build();
                slot = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
                slot.hideFlags = HideFlags.HideAndDontSave;
            }
            return slot;
        }

        // --- Cizim yardimcisi (ust-sol orijin) ------------------------------------

        private sealed class Pix
        {
            public readonly int W, H;
            private readonly Color32[] _p;

            public Pix(int w, int h)
            {
                W = w; H = h;
                _p = new Color32[w * h];
            }

            public void Set(int x, int y, Color32 c)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return;
                _p[(H - 1 - y) * W + x] = c;
            }

            public void Row(int y, int x0, int x1, Color32 c)
            {
                for (int x = x0; x <= x1; x++) Set(x, y, c);
            }

            public void Ellipse(float cx, float cy, float rx, float ry, Color32 c)
            {
                for (int y = 0; y < H; y++)
                {
                    for (int x = 0; x < W; x++)
                    {
                        float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                        if (dx * dx + dy * dy <= 1f) Set(x, y, c);
                    }
                }
            }

            /// <summary>Dolu piksellerin bitisigindeki bos piksellere kontur koyar.</summary>
            public void AutoOutline(Color32 ink)
            {
                var snap = (Color32[])_p.Clone();
                for (int y = 0; y < H; y++)
                {
                    for (int x = 0; x < W; x++)
                    {
                        if (snap[(H - 1 - y) * W + x].a != 0) continue;
                        if (Solid(snap, x - 1, y) || Solid(snap, x + 1, y) || Solid(snap, x, y - 1) || Solid(snap, x, y + 1))
                            Set(x, y, ink);
                    }
                }
            }

            private bool Solid(Color32[] s, int x, int y)
            {
                return x >= 0 && y >= 0 && x < W && y < H && s[(H - 1 - y) * W + x].a != 0;
            }

            public Texture2D ToTexture()
            {
                var t = new Texture2D(W, H, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                t.SetPixels32(_p);
                t.Apply(false, false);
                return t;
            }
        }

        private static Texture2D BuildCoin()
        {
            var p = new Pix(Size, Size);
            p.Ellipse(6f, 6f, 4.8f, 4.8f, Palette.CoinBody);
            p.Ellipse(6f, 6.2f, 2.4f, 2.4f, Palette.CoinDark);
            p.Ellipse(6f, 6.2f, 1.4f, 1.4f, Palette.CoinBody);
            p.Set(3, 3, Palette.CoinLight);
            p.Set(4, 2, Palette.CoinLight);
            p.Set(5, 2, Palette.CoinLight);
            p.AutoOutline(Palette.Ink);
            return p.ToTexture();
        }

        // Daire kabarcik (krem) icinde 3 toplu bulut tutami.
        private static Texture2D BuildInvincible()
        {
            var p = new Pix(Size, Size);
            p.Ellipse(6f, 6f, 5f, 5f, Palette.PufoBelly);
            p.Ellipse(4.6f, 6.0f, 1.3f, 1.2f, Palette.ObstacleLavender);
            p.Ellipse(6.4f, 5.0f, 1.6f, 1.5f, Palette.ObstacleLavender);
            p.Ellipse(8.2f, 6.0f, 1.3f, 1.2f, Palette.ObstacleLavender);
            p.Row(6, 4, 8, Palette.ObstacleLavender);
            p.Row(7, 4, 8, Palette.ObstacleDark);
            p.AutoOutline(Palette.Ink);
            return p.ToTexture();
        }

        // Ust uste iki oval disk: arkadaki koyu, onde parlak.
        private static Texture2D BuildCoinsDoubled()
        {
            var p = new Pix(Size, Size);
            p.Ellipse(6f, 7.6f, 4.6f, 2.5f, Palette.CoinDark);
            p.Ellipse(6f, 5.0f, 5.2f, 3.4f, Palette.Ink);
            p.Ellipse(6f, 5.0f, 4.4f, 2.6f, Palette.CoinBody);
            p.Row(3, 4, 7, Palette.CoinLight);
            p.AutoOutline(Palette.Ink);
            return p.ToTexture();
        }

        // Uc kivrimli yay + ustte yukari bakan ok.
        private static Texture2D BuildHighJump()
        {
            var p = new Pix(Size, Size);
            p.Row(1, 5, 6, Palette.ObstacleLavender);
            p.Row(2, 4, 7, Palette.ObstacleLavender);
            p.Row(3, 5, 6, Palette.ObstacleLavender);
            p.Row(4, 5, 6, Palette.ObstacleLavender);
            p.Row(5, 3, 8, Palette.ObstacleLavender);
            p.Row(6, 7, 8, Palette.ObstacleDark);
            p.Row(7, 3, 8, Palette.ObstacleLavender);
            p.Row(8, 3, 4, Palette.ObstacleDark);
            p.Row(9, 3, 8, Palette.ObstacleLavender);
            p.AutoOutline(Palette.Ink);
            return p.ToTexture();
        }

        private static Texture2D BuildDisc()
        {
            var p = new Pix(RingSize, RingSize);
            p.Ellipse(RingSize / 2f, RingSize / 2f, RingSize / 2f, RingSize / 2f, new Color32(255, 255, 255, 255));
            return p.ToTexture();
        }

        private static Texture2D BuildRing()
        {
            var p = new Pix(RingSize, RingSize);
            float c = RingSize / 2f;
            Color32 white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < RingSize; y++)
            {
                for (int x = 0; x < RingSize; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= RingSize / 2f && d >= RingSize / 2f - 3f) p.Set(x, y, white);
                }
            }
            return p.ToTexture();
        }
    }
}
