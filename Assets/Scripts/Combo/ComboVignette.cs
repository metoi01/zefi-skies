using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Ekran kenarinda cok ince, dither'li gokkusagi vinyeti (seviye 4-5). Tam ekran RawImage, kodla uretilen
    /// dusuk cozunurluklu (72x128, Point) doku: kenar bandinda 4x4 Bayer ile ac/kapa texel, renk ekran cevresinde
    /// aciyla gokkusagi. Doku sabit; yalniz RawImage opakligi degisir (ComboTint.VignetteAlpha, yay uzerinden).
    /// HUD'un altinda (kanvasin ilk cocugu), raycastTarget KAPALI: dokunma/fare engellenmez.
    /// </summary>
    public sealed class ComboVignette
    {
        private static readonly int[] Bayer4 = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        private readonly RawImage _image;
        private readonly Texture2D _tex;

        public ComboVignette(Transform canvasRoot)
        {
            var go = new GameObject("ComboVignette", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvasRoot, false);
            rt.SetSiblingIndex(0);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _tex = BuildTexture();
            _image = go.AddComponent<RawImage>();
            _image.texture = _tex;
            _image.raycastTarget = false;
            _image.color = new Color(1f, 1f, 1f, 0f);
            _image.enabled = false;
        }

        public RawImage Image => _image;
        public float Alpha => _image != null && _image.enabled ? _image.color.a : 0f;

        public void Apply(float alpha)
        {
            if (_image == null) return;
            bool on = alpha > 0.002f;
            if (_image.enabled != on) _image.enabled = on;
            if (on) _image.color = new Color(1f, 1f, 1f, alpha);
        }

        public void Dispose()
        {
            if (_image != null) Kill(_image.gameObject);
            Kill(_tex);
        }

        private static Texture2D BuildTexture()
        {
            int w = ComboTuning.VignetteWidth, h = ComboTuning.VignetteHeight, band = ComboTuning.VignetteBand;
            var px = new Color32[w * h];
            float cx = (w - 1) * 0.5f, cy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    float p = 1f - edge / (float)band;              // 1 kenarda, 0 bandin icinde
                    float threshold = (Bayer4[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
                    bool on = p > threshold;
                    float t = Mathf.Atan2((y - cy) / h, (x - cx) / w) / (2f * Mathf.PI) + 0.5f;
                    Color32 c = ComboPalette.Sample(t);
                    c.a = on ? (byte)255 : (byte)0;
                    px[y * w + x] = c;
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ComboVignette",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
