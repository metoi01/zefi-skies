using UnityEngine;

namespace Bendrunner.Render
{
    /// <summary>PixelGrid.Compute sonucu. Viewport ekran pikselinde, sol-alt koseden.</summary>
    public struct PixelGridResult
    {
        public int Scale;
        public int InternalWidth;
        public int InternalHeight;
        /// <summary>Ic goruntunun ekranda kapladigi dikdortgen (= ic boyut x Scale, ortalanmis).</summary>
        public RectInt Viewport;
    }

    /// <summary>
    /// Saf piksel izgarasi hesabi (sanat yonu belgesi bolum 2). Olcek her zaman tamsayi:
    /// s = max(1, round(cerceveY / hedef)). Cerceve dikey 9:16'dan genis ekranda ortalanmis
    /// 9:16 dikdortgendir; daha dar (uzun telefon) ekranda tum ekrandir. Ic boyut cift sayidir.
    /// </summary>
    public static class PixelGrid
    {
        public const int DefaultInternalHeight = 320;
        public const int HighInternalHeight = 480;

        public static PixelGridResult Compute(int screenW, int screenH, int targetInternalHeight)
        {
            screenW = Mathf.Max(2, screenW);
            screenH = Mathf.Max(2, screenH);
            targetInternalHeight = Mathf.Max(2, targetInternalHeight);

            // Cerceve: 9:16'dan genisse yanlar kesilir (yanlar duz renk), degilse tum ekran.
            int frameW = screenW;
            int frameH = screenH;
            if ((long)screenW * 16 > (long)screenH * 9)
                frameW = Mathf.Max(2, screenH * 9 / 16);

            int scale = Mathf.Max(1, Mathf.FloorToInt((float)frameH / targetInternalHeight + 0.5f));

            int internalW = EvenFloor(frameW / scale);
            int internalH = EvenFloor(frameH / scale);

            int viewW = internalW * scale;
            int viewH = internalH * scale;

            return new PixelGridResult
            {
                Scale = scale,
                InternalWidth = internalW,
                InternalHeight = internalH,
                Viewport = new RectInt((screenW - viewW) / 2, (screenH - viewH) / 2, viewW, viewH)
            };
        }

        private static int EvenFloor(int v)
        {
            return Mathf.Max(2, v & ~1);
        }
    }
}
