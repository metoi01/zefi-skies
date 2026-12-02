using System;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Arayuzun oturdugu 9:16 cerceve. Guvenli alan (centik, ada) icinde, ekran 9:16'dan genisse
    /// ortalanmis dikey cerceve (masaustu); darsa tum guvenli alan. Kanvas olcegi cercevenin
    /// genisligine baglanir: cerceve her zaman 1080 kanvas birimi genisliginde (1080x1920
    /// referans), boylece dizilim telefon ve masaustunde ayni.
    /// </summary>
    public sealed class SafeFrame : MonoBehaviour
    {
        public const float ReferenceWidth = 1080f;
        public const float Aspect = 9f / 16f;

        public CanvasScaler Scaler;

        /// <summary>Ekran boyutu (piksel). Testte/araclarda enjekte edilir.</summary>
        public Func<Vector2> ScreenSize = () => new Vector2(Screen.width, Screen.height);

        /// <summary>Guvenli alan (piksel, ekran koordinati).</summary>
        public Func<Rect> SafeArea = () => Screen.safeArea;

        private Vector2 _lastScreen = new Vector2(-1f, -1f);
        private Rect _lastSafe = new Rect(-1f, -1f, 0f, 0f);

        private void LateUpdate()
        {
            Vector2 scr = ScreenSize();
            Rect safe = SafeArea();
            if (scr == _lastScreen && safe == _lastSafe) return;
            Refit();
        }

        public void Refit()
        {
            Vector2 scr = ScreenSize();
            Rect safe = SafeArea();
            if (!(scr.x > 0f) || !(scr.y > 0f) || !(safe.width > 0f) || !(safe.height > 0f)) return;
            _lastScreen = scr;
            _lastSafe = safe;

            float w = safe.width, h = safe.height;
            if (w / h > Aspect) w = h * Aspect;
            Vector2 c = safe.center;
            var frame = new Rect(c.x - w * 0.5f, c.y - h * 0.5f, w, h);

            if (Scaler != null)
            {
                Scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                Scaler.scaleFactor = w / ReferenceWidth;
            }

            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(frame.xMin / scr.x, frame.yMin / scr.y);
            rt.anchorMax = new Vector2(frame.xMax / scr.x, frame.yMax / scr.y);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
