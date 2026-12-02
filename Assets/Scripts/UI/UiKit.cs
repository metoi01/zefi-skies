using System.Collections.Generic;
using System.Globalization;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>uGUI nesnelerini koddan kurmak icin kucuk yardimcilar (gorunum karari yok).</summary>
    public static class UiKit
    {
        /// <summary>Bir "sanat pikseli" kanvas biriminde (1080 genislikli referans).</summary>
        public const float Px = 6f;

        private static readonly Dictionary<int, Sprite> Panels = new Dictionary<int, Sprite>();
        private static Sprite _focusRing;

        // --- Dizilim -------------------------------------------------------------

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // "UI"
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        /// <summary>Tek noktaya (anchor) sabitler; pos pivotun anchor'a gore konumu.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        // --- Gorsel --------------------------------------------------------------

        public static Image NewImage(Transform parent, string name, Sprite sprite, Color color, float sliceUnit = 0f)
        {
            RectTransform rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            if (sliceUnit > 0f)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f / sliceUnit; // sprite pikseli = sliceUnit kanvas birimi
            }
            return img;
        }

        /// <summary>Duz renkli dikdortgen (sprite yok).</summary>
        public static Image NewBlock(Transform parent, string name, Color color)
        {
            return NewImage(parent, name, null, color);
        }

        /// <summary>
        /// Metin (piksel yazi tipi). pixels = font pikseli kati: yazi boyutu HudFonts.Size(pixels) = 11 x pixels
        /// (UiPixelText ekranda tam piksel katina oturtur). Acik metinde HER ZAMAN ince koyu kontur (Outline, Palette.Ink;
        /// kalinlik font pikselinin ~1/3'u: ic bosluklar dolmasin) + hafif golge (Palette.Shadow, opak, konturun altinda
        /// kontur kalinliginda bir dudak; saydam golge kopyalari ust uste binip bantlasiyordu); Ink'e yakin koyu metinde
        /// (acik kart uzerinde, 14:1) ikisi de yok. chunky: kalemleri 2 piksel yapar (baslik).
        /// digits: rakam metni (skor, coin, carpan rozeti): HudFonts.Digits() yazi tipi, 1 birimlik ince kontur ve
        /// 2 birimlik alt golge (UiPixelText.DigitOutline/DigitShadow): kalin kontur 5/8, 6/9/0 bosluklarini kapatiyordu.
        /// </summary>
        public static Text NewText(Transform parent, string name, string content, int pixels,
                                   TextAnchor anchor, Color32 color, bool chunky = false, bool digits = false)
        {
            RectTransform rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = digits ? HudFonts.Digits() : HudFonts.Get();
            t.fontStyle = FontStyle.Normal;
            t.fontSize = digits ? HudFonts.DigitSize(pixels) : HudFonts.Size(pixels);
            t.alignment = anchor;
            t.color = color;
            t.text = content;
            t.raycastTarget = false;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;

            var px = rt.gameObject.AddComponent<UiPixelText>();
            px.Pixels = Mathf.Max(1, pixels);
            px.Digits = digits;
            // Ink'e yakin (koyu) metinde kontur bulaniklik yapar; acik metinde HER ZAMAN kontur.
            bool dark = Palette.ContrastRatio(color, Palette.Ink) < 3f;
            if (!dark)
            {
                if (chunky)
                {
                    // Piksel izgarasinda "kalin": ayni yazi 1 font piksel saga ikinci kez (govde rengiyle) basilir; kalemler
                    // 2 piksel olur. Konturdan ONCE eklenir: kontur ikisinin etrafini sarar. (Sahte kalin stil yok: bulaniklastirir.)
                    var bold = rt.gameObject.AddComponent<Shadow>();
                    bold.effectColor = color;
                    bold.effectDistance = new Vector2(pixels, 0f);
                    bold.useGraphicAlpha = true;
                    px.Bold = bold;
                }
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = Palette.Ink;
                float d = UiPixelText.OutlineUnits(pixels, digits);
                o.effectDistance = new Vector2(d, -d);
                o.useGraphicAlpha = true;
                var sh = rt.gameObject.AddComponent<Shadow>();
                sh.effectColor = Palette.Shadow;
                sh.effectDistance = new Vector2(0f, -UiPixelText.ShadowUnits(pixels, digits));
                sh.useGraphicAlpha = true;
                px.Outline = o;
                px.Shadow = sh;
            }
            return t;
        }

        /// <summary>Binlik ayiraci virgul (Ingilizce): 12480 -> "12,480".</summary>
        public static string FormatInt(long n)
        {
            return n.ToString("N0", CultureInfo.InvariantCulture);
        }

        // --- Piksel panel sprite'lari -----------------------------------------

        private const int LipRows = 2;

        /// <summary>
        /// 9-dilimli piksel panel: Ink kontur (1 piksel), kose yaricapi radius piksel (merdiven
        /// bicimli daire). lip: alt kenarda 2 piksellik koyu dudak (derinlik). Image'i sliceUnit ile
        /// kullan (NewImage): sprite pikseli = sliceUnit kanvas birimi.
        /// </summary>
        public static Sprite PanelSprite(Color32 fill, bool lip, int radius = 3)
        {
            int key = ((fill.r << 24) | (fill.g << 16) | (fill.b << 8) | (lip ? 1 : 0)) ^ (radius * 7919);
            Sprite s;
            if (Panels.TryGetValue(key, out s) && s != null) return s;

            int n = 2 * radius + 4;
            var px = new Color32[n * n];
            Color32 lipColor = new Color32((byte)(fill.r * 0.8f), (byte)(fill.g * 0.8f), (byte)(fill.b * 0.8f), 255);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (!Inside(x, y, n, radius)) continue; // saydam
                    bool edge = !Inside(x - 1, y, n, radius) || !Inside(x + 1, y, n, radius)
                             || !Inside(x, y - 1, n, radius) || !Inside(x, y + 1, n, radius);
                    Color32 c = edge ? Palette.Ink : (lip && y <= LipRows ? lipColor : fill);
                    px[y * n + x] = c; // Unity dokusu alt-sol orijin
                }
            }
            float b = radius + 1;
            s = MakeSprite(px, n, new Vector4(b, b, b, b));
            Panels[key] = s;
            return s;
        }

        private static bool Inside(int x, int y, int n, int radius)
        {
            if (x < 0 || y < 0 || x >= n || y >= n) return false;
            int dx = Mathf.Min(x, n - 1 - x), dy = Mathf.Min(y, n - 1 - y);
            if (dx >= radius || dy >= radius) return true;
            float ex = radius - dx - 0.5f, ey = radius - dy - 0.5f;
            return ex * ex + ey * ey <= radius * radius;
        }

        /// <summary>
        /// Odak halkasi: ici bos, 2 piksellik cerceve (dis Ink, ic Accent); Image.fillCenter=false.
        /// </summary>
        public static Sprite FocusRingSprite()
        {
            if (_focusRing != null) return _focusRing;
            const int n = 8;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y));
                    if (d == 0) px[y * n + x] = Palette.Ink;
                    else if (d == 1) px[y * n + x] = Palette.Accent;
                    // d >= 2: saydam
                }
            }
            // koseleri bir piksel kes: merdiven
            px[0] = default; px[n - 1] = default; px[(n - 1) * n] = default; px[n * n - 1] = default;
            _focusRing = MakeSprite(px, n, new Vector4(3, 3, 3, 3));
            return _focusRing;
        }

        private static Sprite MakeSprite(Color32[] px, int n, Vector4 border)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            t.SetPixels32(px);
            t.Apply(false, false);
            Sprite s = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0,
                                     SpriteMeshType.FullRect, border);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }
    }
}
