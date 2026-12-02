using Bendrunner.Core.Motion;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Yay uzerinde kivrik baslik ("bend" imzasi): her harf kendi RectTransform'unda, yayin ustunde durur ve
    /// yayin teget acisina doner. BendDegrees = yazinin tamamini kapsayan yay acisi (derece); 0 = duz.
    /// Orta harf en yuksekte, uclar asagida ("kemer"). Harf aralari piksel izgarasina oturur: ilerlemeler
    /// 11 x ekran piksel kati boyutta olculur (UiPixelText ile ayni oturtma), kanvas birimine cevrilir.
    ///
    /// Giris: harfler SIRAYLA yayli sekerek belirir. Her harf bir UiSpringPose (LightBouncy dikey yay + Snappy olcek);
    /// sira = bir onceki harf %50 yola varinca (zamanlayici yok). ReducedMotion: hepsi aninda.
    /// </summary>
    public sealed class CurvedText : MonoBehaviour
    {
        /// <summary>Harfin gizliyken asagi kaymasi (kanvas birimi).</summary>
        public const float LetterRise = 130f;

        public struct LetterPlacement
        {
            public float X, Y, AngleDeg;
        }

        public int Pixels = 12;
        public float BendDegrees = 34f;

        /// <summary>
        /// Harf donusunun yay teget acisina orani (1 = tam teget, 0 = harfler dik): kemer yalniz dikey konumdan gelir.
        /// Piksel yazida egik harf kenar basamaklari uretir ve 's' ile 'e' karisir (LastLayout hep geometrik tegettir).
        /// </summary>
        public float LetterTilt = 1f;

        internal Text[] Letters = new Text[0];
        internal UiSpringPose[] Poses = new UiSpringPose[0];

        public int LetterCount { get { return Letters.Length; } }
        public string Content { get; private set; }
        public int StartedCount { get { return _next; } }
        public float LetterProgress(int index) { return Poses[index].Progress; }
        public LetterPlacement[] LastLayout { get; private set; }

        private Canvas _canvas;
        private float _appliedScale = -1f;
        private int _next;
        private bool _chaining;

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in Poses) p.ReducedMotion = value;
            }
        }

        // --- Saf yerlesim (yay uzerinde) ----------------------------------------------

        /// <summary>
        /// Harf ilerlemelerinden (kanvas birimi) yay yerlesimi. Merkez (0,0) = yazinin orta noktasi, yay ucu asagida.
        /// s = merkezden yay uzunlugu; phi = s / R; x = R sin(phi), y = R cos(phi) - R; aci = -phi (saat yonu).
        /// </summary>
        public static LetterPlacement[] Layout(float[] advances, float bendDegrees)
        {
            int n = advances.Length;
            var result = new LetterPlacement[n];
            float total = 0f;
            for (int i = 0; i < n; i++) total += advances[i];
            float bendRad = Mathf.Abs(bendDegrees) * Mathf.Deg2Rad;
            float radius = bendRad > 1e-4f && total > 0f ? total / bendRad : 0f;

            float cursor = -total * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float s = cursor + advances[i] * 0.5f;
                cursor += advances[i];
                if (radius <= 0f)
                {
                    result[i] = new LetterPlacement { X = s, Y = 0f, AngleDeg = 0f };
                    continue;
                }
                float phi = s / radius;
                float sign = bendDegrees < 0f ? -1f : 1f;   // eksi: cukur ("gulen yuz")
                result[i] = new LetterPlacement
                {
                    X = radius * Mathf.Sin(phi),
                    Y = sign * (radius * Mathf.Cos(phi) - radius),
                    AngleDeg = -sign * phi * Mathf.Rad2Deg
                };
            }
            return result;
        }

        // --- Kurulum -------------------------------------------------------------

        public static CurvedText Build(Transform parent, string name, string content, int pixels, float bendDegrees, Color32 color, float letterTilt = 1f)
        {
            RectTransform host = UiKit.NewRect(name, parent);
            var view = host.gameObject.AddComponent<CurvedText>();
            view.Pixels = pixels;
            view.BendDegrees = bendDegrees;
            view.LetterTilt = letterTilt;
            view.Content = content;
            view.Letters = new Text[content.Length];
            view.Poses = new UiSpringPose[content.Length];

            for (int i = 0; i < content.Length; i++)
            {
                Text t = UiKit.NewText(host, "Letter" + i + "_" + content[i], content[i].ToString(), pixels, TextAnchor.MiddleCenter, color, true);
                UiKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                            new Vector2(HudFonts.Size(pixels), HudFonts.Size(pixels) * 1.4f));
                var pose = t.gameObject.AddComponent<UiSpringPose>();
                pose.HiddenOffset = -LetterRise;
                pose.FadeWithProgress = true;
                view.Letters[i] = t;
                view.Poses[i] = pose;
            }
            view.Relayout(1f);
            foreach (var p in view.Poses) p.PlaceHidden();
            return view;
        }

        private void OnEnable()
        {
            Relayout(CanvasScale());
        }

        private float CanvasScale()
        {
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            return _canvas != null ? _canvas.rootCanvas.scaleFactor : 1f;
        }

        /// <summary>Harf ilerlemelerini bu kanvas olcegindeki tam piksel boyuttan okuyup yayi yeniden dizer.</summary>
        public void Relayout(float scale)
        {
            if (Letters.Length == 0) return;
            float s = Mathf.Max(0.01f, scale);
            _appliedScale = s;

            int m = UiPixelText.ScreenPixels(Pixels, s);
            int physical = HudFonts.GridPx * m;
            Font font = HudFonts.Get();
            font.RequestCharactersInTexture(Content, physical, FontStyle.Normal);
            var adv = new float[Letters.Length];
            for (int i = 0; i < adv.Length; i++)
            {
                CharacterInfo ci;
                float a = font.GetCharacterInfo(Content[i], out ci, physical, FontStyle.Normal) ? ci.advance : physical * 0.6f;
                adv[i] = (a + m) / s;     // ekran pikseli -> kanvas birimi; +1 font pikseli: "kalin" kopya genisletir
            }

            LastLayout = Layout(adv, BendDegrees);
            for (int i = 0; i < Letters.Length; i++)
            {
                RectTransform rt = Letters[i].rectTransform;
                LetterPlacement p = LastLayout[i];
                rt.sizeDelta = new Vector2(adv[i], rt.sizeDelta.y);
                rt.anchoredPosition = new Vector2(p.X, p.Y) + new Vector2(0f, Poses[i].Offset);
                rt.localRotation = Quaternion.Euler(0f, 0f, p.AngleDeg * LetterTilt);
                Poses[i].CaptureBase();
            }
        }

        // --- Giris / cikis -------------------------------------------------------

        /// <summary>Harfleri aninda gizler, zinciri durdurur.</summary>
        public void PlaceHidden()
        {
            _chaining = false;
            _next = 0;
            foreach (var p in Poses) p.PlaceHidden();
        }

        /// <summary>Harfler sirayla belirmeye baslar (ilk harf hemen).</summary>
        public void Reveal()
        {
            _next = 0;
            _chaining = true;
            Advance();
        }

        public void Hide()
        {
            _chaining = false;
            foreach (var p in Poses) p.MoveTo(1f, p.HiddenOffset);
        }

        private void Update()
        {
            if (!Mathf.Approximately(CanvasScale(), _appliedScale)) Relayout(CanvasScale());
            Tick();
        }

        public void Tick()
        {
            if (_chaining) Advance();
        }

        private void Advance()
        {
            while (_next < Poses.Length && (_next == 0 || Poses[_next - 1].Progress >= 0.5f))
            {
                Poses[_next].MoveTo(1f, 0f);
                _next++;
            }
            if (_next >= Poses.Length) _chaining = false;
        }
    }
}
