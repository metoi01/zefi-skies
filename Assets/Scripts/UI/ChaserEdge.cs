using Bendrunner.Core.Chase;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Grumbo yakinligi HUD'u: ekran alt kenarinda CloudShade dither bandi, yuksekligi yakinlikla
    /// 0..10 ic piksel (320 ic piksel ekran yuksekliginde; tam piksel adimlarla), ve tek satir yazi:
    ///  - sersemlemede "Grumbo is close!" (toparlanma boyunca kalir),
    ///  - toparlaninca "Shook him off!" (kisa gorunur, soner).
    /// Hareket iki yaydan (SpeedToast ile ayni dil, sure yok): pop SnappyBouncy (olcek 0 -&gt; 1, kucuk asma),
    /// sonme SoftSlowHeavy (pop yerlesince hedef 0). Bant yuksekligi durumdan (Grumbo mesafe yayi) cikar; kendi yayi yok.
    /// Fotosensitivite: bant sabit renk, yanip sonme yok; yukseklik yavas (mesafe yayi ~1,4 Hz, &lt; 3 Hz) ve ekranin
    /// en cok %3'u (10/320). ReducedMotion: olcek hareketi yok (aninda tam boy), yalniz saydamlik soner.
    /// Yazilar UiStrings'ten (Ingilizce).
    /// </summary>
    public sealed class ChaserEdge : MonoBehaviour
    {
        /// <summary>Ekran yuksekligi (ic piksel): bant birimi.</summary>
        public const int InternalHeight = 320;

        /// <summary>Dither dokusu: 4 x EdgeMaxInternalPixels; alttan yukari seyrelen 4x4 Bayer deseni.</summary>
        public const int DitherWidth = 4;

        public const float SettleEps = 0.02f;
        public const float SettleVel = 0.15f;
        public const float HiddenAlpha = 0.01f;
        public const float PopKick = 2f;

        internal RectTransform Root;
        internal RawImage Band;
        internal Text Line;
        internal RectTransform LineRect;
        internal CanvasGroup LineGroup;
        internal Outline LineInk;

        /// <summary>Satirin dis cizgisi (ekran pikseli, Ink): beyaz bulut ustunde de okunsun.</summary>
        public const int LineOutlineScreenPixels = 2;
        private float _inkScale = -1f;

        private readonly Spring _pop = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _fade = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 0f);
        private bool _fading;
        private bool _shown;

        private static Texture2D _dither;

        public bool ReducedMotion { get; set; }

        /// <summary>Bant yuksekligi (ic piksel, 0..10).</summary>
        public int BandPixels { get; private set; }

        public string LineText => Line != null ? Line.text : null;
        public float LineAlpha => LineGroup != null ? LineGroup.alpha : 0f;
        public float LineScale => LineRect != null ? LineRect.localScale.x : 0f;
        public bool LineVisible => _shown && LineAlpha > HiddenAlpha;

        /// <summary>Kurulum (HudBuilder): HUD kokunun altina, alt kenara.</summary>
        public static ChaserEdge Build(RectTransform hudRoot, float margin)
        {
            RectTransform root = UiKit.NewRect("ChaserEdge", hudRoot);
            UiKit.Stretch(root);
            var edge = root.gameObject.AddComponent<ChaserEdge>();
            edge.Root = root;

            RectTransform bandRect = UiKit.NewRect("Band", root);
            var band = bandRect.gameObject.AddComponent<RawImage>();
            band.texture = DitherTexture();
            band.color = Color.white;
            band.raycastTarget = false;
            bandRect.anchorMin = new Vector2(0f, 0f);
            bandRect.anchorMax = new Vector2(1f, 0f);
            bandRect.pivot = new Vector2(0.5f, 0f);
            bandRect.anchoredPosition = Vector2.zero;
            bandRect.sizeDelta = new Vector2(0f, 0f);
            edge.Band = band;

            // Satir ustte, Flow cubugunun altinda ortada: altta Pufo ve Grumbo var (yazi onlari ortmesin).
            RectTransform lineRect = UiKit.NewRect("Line", root);
            UiKit.Place(lineRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -(margin + 430f)), new Vector2(900, 90));
            Text line = UiKit.NewText(lineRect, "Text", UiStrings.GrumboClose, UiTypography.Caption, TextAnchor.MiddleCenter, Palette.HudText);
            UiKit.Stretch(line.rectTransform);
            edge.Line = line;
            // UiPixelText'in ince konturuna ek olarak tam 2 ekran pikseli Ink dis cizgi (olcek degisince Tick yeniden ayarlar).
            edge.LineInk = line.gameObject.AddComponent<Outline>();
            edge.LineInk.effectColor = Palette.Ink;
            edge.LineInk.useGraphicAlpha = true;
            edge.LineRect = lineRect;
            edge.LineGroup = lineRect.gameObject.AddComponent<CanvasGroup>();
            edge.LineGroup.interactable = false;
            edge.LineGroup.blocksRaycasts = false;
            edge.Hide();
            return edge;
        }

        /// <summary>CloudShade 4x4 Bayer dither: satir 0 (alt) dolu, ust satirlara dogru seyrelir. Bir kez kurulur.</summary>
        public static Texture2D DitherTexture()
        {
            if (_dither != null) return _dither;
            int h = ChaseTuning.EdgeMaxInternalPixels;
            _dither = new Texture2D(DitherWidth, h, TextureFormat.RGBA32, false)
            {
                name = "ChaserEdgeDither",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            int[] bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            Color32 c = Palette.CloudShade;
            var px = new Color32[DitherWidth * h];
            for (int y = 0; y < h; y++)
            {
                float density = 1f - y / (float)h; // alt satir 1, ust satir 0,1
                for (int x = 0; x < DitherWidth; x++)
                {
                    bool on = (bayer[(y % 4) * 4 + x] + 0.5f) / 16f < density;
                    px[y * DitherWidth + x] = new Color32(c.r, c.g, c.b, (byte)(on ? 255 : 0));
                }
            }
            _dither.SetPixels32(px);
            _dither.Apply(false, false);
            return _dither;
        }

        /// <summary>Sersemleme: "Grumbo is close!" pop ile belirir; toparlanma boyunca kalir.</summary>
        public void NotifyStumble()
        {
            Show(UiStrings.GrumboClose, false);
        }

        /// <summary>Toparlanma: "Shook him off!" pop ile belirir, yerlesince soner.</summary>
        public void NotifyRecovered()
        {
            Show(UiStrings.GrumboShookOff, true);
        }

        private void Show(string text, bool thenFade)
        {
            if (Line == null) return;
            Line.text = text;
            LineRect.gameObject.SetActive(true);
            _shown = true;
            _fading = false;
            _fadeAfterPop = thenFade;
            if (ReducedMotion)
            {
                _pop.Snap(1f);
                _fade.Snap(1f);
                _fading = thenFade;
            }
            else
            {
                _fade.Snap(Mathf.Max(_fade.Value, 1f));
                _pop.Impulse(PopKick);
            }
            ApplyLine();
        }

        private bool _fadeAfterPop;

        /// <summary>Her karede (ChaserDirector): yakinlik 0..1 bandi belirler; yazi yaylari ilerler.</summary>
        public void Tick(float closeness01, float dt)
        {
            int px = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(closeness01) * ChaseTuning.EdgeMaxInternalPixels), 0, ChaseTuning.EdgeMaxInternalPixels);
            SetBand(px);

            if (!_shown || LineRect == null) return;
            ApplyInk();
            if (!_fading)
            {
                _pop.Step(1f, dt);
                if (_fadeAfterPop && Mathf.Abs(_pop.Value - 1f) < SettleEps && Mathf.Abs(_pop.Velocity) < SettleVel) _fading = true;
            }
            else
            {
                if (!ReducedMotion) _pop.Step(1f, dt);
                _fade.Step(0f, dt);
            }
            ApplyLine();
            if (_fading && _fade.Value <= HiddenAlpha) HideLine();
        }

        private void SetBand(int px)
        {
            BandPixels = px;
            if (Band == null) return;
            RectTransform host = Root != null ? Root : (RectTransform)transform;
            float unit = host.rect.height / InternalHeight;            // kanvas birimi / ic piksel
            RectTransform br = Band.rectTransform;
            br.sizeDelta = new Vector2(0f, px * unit);
            Band.enabled = px > 0;
            float widthPx = unit > 0f ? host.rect.width / unit : InternalHeight;
            int h = ChaseTuning.EdgeMaxInternalPixels;
            // Dokunun ust px satiri gorunur: bant her boyda seyrek ust kenarla biter, Grumbo yaklastikca dolu alt satirlar acilir.
            Band.uvRect = new Rect(0f, 1f - px / (float)h, widthPx / DitherWidth, px / (float)h);
        }

        private void ApplyInk()
        {
            if (LineInk == null || Line == null) return;
            Canvas c = Line.canvas;
            float s = c != null ? Mathf.Max(0.01f, c.rootCanvas.scaleFactor) : 1f;
            if (Mathf.Approximately(s, _inkScale)) return;
            _inkScale = s;
            float d = LineOutlineScreenPixels / s;
            LineInk.effectDistance = new Vector2(d, -d);
        }

        /// <summary>Dis cizgi kalinligi (kanvas birimi; test).</summary>
        public float LineOutlineUnits => LineInk != null ? LineInk.effectDistance.x : 0f;

        private void ApplyLine()
        {
            float s = Mathf.Max(0f, _pop.Value);
            LineRect.localScale = new Vector3(s, s, 1f);
            LineGroup.alpha = Mathf.Clamp01(_fade.Value);
        }

        private void HideLine()
        {
            _shown = false;
            _fading = false;
            _pop.Snap(0f);
            _fade.Snap(0f);
            if (LineGroup != null) LineGroup.alpha = 0f;
            if (LineRect != null)
            {
                LineRect.localScale = Vector3.zero;
                LineRect.gameObject.SetActive(false);
            }
        }

        /// <summary>Aninda gizler (oyun sonu, yeniden baslatma).</summary>
        public void Hide()
        {
            HideLine();
            SetBand(0);
        }
    }
}
