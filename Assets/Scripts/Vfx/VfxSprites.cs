using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Kodla uretilen efekt sprite'lari (nokta filtre, ic piksel dili): kalkan kabarcigi ve "x2" isareti.
    /// Malzeme: Sprites/Default (Always Included; saydamlik SpriteRenderer.color.a ile).
    /// </summary>
    public static class VfxSprites
    {
        public const int BubbleSize = 64;
        /// <summary>Kabarcik dunya capi (m): Pufo (olcek 1,5) govdesini sarar.</summary>
        public const float BubbleDiameter = 3.0f;

        private static Sprite _bubble, _x2;
        private static Material _material;

        private static readonly float[] Bayer =
        {
            0f / 16f, 8f / 16f, 2f / 16f, 10f / 16f,
            12f / 16f, 4f / 16f, 14f / 16f, 6f / 16f,
            3f / 16f, 11f / 16f, 1f / 16f, 9f / 16f,
            15f / 16f, 7f / 16f, 13f / 16f, 5f / 16f
        };

        public static Material SpriteMaterial
        {
            get
            {
                if (_material == null)
                {
                    Shader sh = Shader.Find("Sprites/Default");
                    _material = new Material(sh) { name = "VfxSprite", hideFlags = HideFlags.HideAndDontSave };
                }
                return _material;
            }
        }

        /// <summary>
        /// Kabarcik: kontur YOK. Ic bolge tamamen saydam (Pufo net okunur; onceki surumde seyrek ic dither Pufo'yu
        /// benekli gosteriyordu), kenara dogru iki dither bandi (%19, %50) acik krem, sol ustte kisa parlak yay ve
        /// iki piksellik parilti.
        /// </summary>
        public static Sprite Bubble()
        {
            if (_bubble != null) return _bubble;
            int n = BubbleSize;
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, r = n * 0.5f - 0.5f;
            Color32 rim = Palette.CloudLight; rim.a = 220;
            Color32 shine = Palette.CloudLight; shine.a = 255;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    if (d > 1f) continue;
                    float t = Bayer[(y & 3) * 4 + (x & 3)];
                    Color32 col = new Color32(0, 0, 0, 0);
                    if (d > 0.88f) { if (t < 0.5f) col = rim; }
                    else if (d > 0.78f) { if (t < 0.19f) col = rim; }
                    // Parlak yay: sol ust (y yukari = buyuk y), d 0,66..0,74, aci 115..160 derece.
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    if (d > 0.64f && d < 0.74f && ang > 115f && ang < 160f) col = shine;
                    px[y * n + x] = col;
                }
            }
            // Iki piksellik parilti.
            Set(px, n, 20, 44, shine); Set(px, n, 21, 44, shine); Set(px, n, 20, 45, shine);
            _bubble = Make(px, n, n, n / BubbleDiameter);
            return _bubble;
        }

        /// <summary>"x2" isareti: 7x5 altin glif + 1 piksel sag-alt Ink golge (kutu/kontur yok; CoinDark pembe yolda okunmuyordu); ~0,45 m yuksek.</summary>
        public static Sprite X2()
        {
            if (_x2 != null) return _x2;
            // ust-sol orijinli 7x5 glif: x (3 sutun), bosluk, 2 (3 sutun)
            string[] rows =
            {
                "....###",
                "#.#...#",
                ".#..###",
                "#.#.#..",
                "....###",
            };
            int w = 8, h = 6;
            var px = new Color32[w * h];
            // Once golge (1 sag, 1 asagi), sonra glif ustune.
            for (int gy = 0; gy < 5; gy++)
                for (int gx = 0; gx < 7; gx++)
                    if (rows[gy][gx] == '#') Set(px, w, gx + 1, h - 1 - (gy + 1), Palette.Ink);
            for (int gy = 0; gy < 5; gy++)
                for (int gx = 0; gx < 7; gx++)
                    if (rows[gy][gx] == '#') Set(px, w, gx, h - 1 - gy, Palette.CoinBody);
            _x2 = Make(px, w, h, h / 0.45f);
            return _x2;
        }

        private static void Set(Color32[] px, int w, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= w || y * w + x >= px.Length) return;
            px[y * w + x] = c;
        }

        private static Sprite Make(Color32[] px, int w, int h, float ppu)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            t.SetPixels32(px);
            t.Apply(false, false);
            Sprite s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), ppu);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }
    }
}
