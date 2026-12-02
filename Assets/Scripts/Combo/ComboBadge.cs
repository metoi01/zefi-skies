using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.Combo
{
    /// <summary>
    /// "Kocaman carpan" rozetini guclendirir (HudView'in near-miss rozeti korunur; yazisi UiStrings.NearMiss).
    /// - Olcek: seviyeyle 1,0 -&gt; 1,6 (HudView.BadgeBoost kancasi). SnappyBouncy yay ("cevik, sekmeli": ~2,9 Hz,
    ///   zeta ~0,6): artista hedef yukselir ve yay kendiliginden "pop" yapar; dusunce ayni yayla kuculur.
    /// - Artista kisa halka dalgasi: durtu + surtunme (sertlik 0); kendi kendine durur, opaklik konumdan.
    /// - Seviye 3+: yazi rengi gokkusagi tonuna kayar (LightSnappy karisim, faz sabit hizla).
    /// - Seviye 4+: rozetin "xN" kisminin arkasinda ince, 6 renkli, yavas donen halka.
    /// ReducedMotion: pop ve dalga yok, renk sabit (CoinBody), halka donmez.
    /// </summary>
    public sealed class ComboBadge
    {
        private readonly HudView _hud;
        private readonly Image _ring;
        private readonly Image _burst;
        private readonly Spring _boost = SpringPresets.Create(SpringPreset.SnappyBouncy, 1f);
        private readonly Spring _color = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly Spring _ringAlpha = SpringPresets.Create(SpringPreset.LightSnappy, 0f);
        private readonly Spring _wave = new Spring(1f, 0f, ComboTuning.BadgeBurstDamping);
        private int _shownMult = -1;
        private float _prefixCenter;

        public ComboBadge(HudView hud)
        {
            _hud = hud;
            if (hud == null || hud.BadgeRect == null) return;
            Transform parent = hud.BadgeRect.parent;
            int index = hud.BadgeRect.GetSiblingIndex();
            _ring = NewImage(parent, "ComboBadgeRing", RingSprite());
            _burst = NewImage(parent, "ComboBadgeWave", PixelIcons.Ring());
            _ring.rectTransform.SetSiblingIndex(index);       // rozet yazisinin ARKASINDA
            _burst.rectTransform.SetSiblingIndex(index);
        }

        public float Phase { get; private set; }
        /// <summary>Uygulanan olcek carpani (1,0..1,6 + pop).</summary>
        public float Boost => _boost.Value;
        public float ColorBlend => Mathf.Clamp01(_color.Value);
        public float RingAlpha => _ring != null && _ring.enabled ? _ring.color.a : 0f;
        public float WaveAlpha => _burst != null && _burst.enabled ? _burst.color.a : 0f;
        public Color TextColor => _hud != null && _hud.BadgeText != null ? _hud.BadgeText.color : Color.clear;
        public Image Ring => _ring;

        public static float TargetBoost(int level)
        {
            return Mathf.Lerp(ComboTuning.BadgeScaleMin, ComboTuning.BadgeScaleMax, level / (float)ComboTuning.MaxLevel);
        }

        public void Tick(ComboState state, float dt, bool reducedMotion)
        {
            if (_hud == null || _hud.BadgeRect == null) return;
            int level = state.Level;

            if (state.RoseFromMultiplier && !reducedMotion)
            {
                _wave.Snap(0f);
                _wave.Impulse(ComboTuning.BadgeBurstImpulse);
            }

            float boostTarget = TargetBoost(level);
            float colorTarget = level >= ComboTuning.BadgeColorMinLevel && !reducedMotion ? 1f : 0f;
            float ringTarget = level >= ComboTuning.BadgeRingMinLevel ? 1f : 0f;
            if (reducedMotion)
            {
                _boost.Snap(boostTarget);
                _color.Snap(colorTarget);
                _ringAlpha.Snap(ringTarget);
                _wave.Snap(0f);
            }
            else
            {
                _boost.Step(boostTarget, dt);
                _color.Step(colorTarget, dt);
                _ringAlpha.Step(ringTarget, dt);
                _wave.Step(0f, dt);
                Phase += ComboTuning.BadgeRingRevPerSec * Mathf.Min(dt, 0.1f);
                Phase -= Mathf.Floor(Phase);
            }

            _hud.BadgeBoost = Mathf.Max(0f, _boost.Value);

            Text text = _hud.BadgeText;
            Color32 tint = ComboPalette.Sample(Phase);
            text.color = Color.Lerp(Palette.CoinBody, tint, ColorBlend);

            if (state.Multiplier != _shownMult)
            {
                _shownMult = state.Multiplier;
                _prefixCenter = PrefixCenter(text, state.Multiplier);
            }
            PlaceRing(text.enabled);
        }

        private void PlaceRing(bool badgeVisible)
        {
            RectTransform badge = _hud.BadgeRect;
            float scale = badge.localScale.x;
            Vector2 center = badge.anchoredPosition + new Vector2(_prefixCenter * scale, 0f);

            float ra = badgeVisible ? Mathf.Clamp01(_ringAlpha.Value) : 0f;
            SetVisible(_ring, ra > 0.01f);
            if (_ring.enabled)
            {
                RectTransform rt = _ring.rectTransform;
                rt.anchoredPosition = center;
                rt.localScale = Vector3.one * scale;
                rt.localRotation = Quaternion.Euler(0f, 0f, -Phase * 360f);
                _ring.color = new Color(1f, 1f, 1f, 0.7f * ra);
            }

            float reach = ComboTuning.BadgeBurstImpulse / ComboTuning.BadgeBurstDamping;   // durma konumu v0*m/c
            float x = _wave.Value;
            float wa = badgeVisible && reach > 0f ? 1f - Mathf.Clamp01(x / (reach * 0.97f)) : 0f;
            SetVisible(_burst, wa > 0.01f);
            if (_burst.enabled)
            {
                RectTransform rt = _burst.rectTransform;
                rt.anchoredPosition = center;
                rt.localScale = Vector3.one * (scale * (1f + 1.6f * x));
                Color32 c = Palette.HudText;
                _burst.color = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 0.8f * wa);
            }
        }

        public void Reset()
        {
            _boost.Snap(1f);
            _color.Snap(0f);
            _ringAlpha.Snap(0f);
            _wave.Snap(0f);
            Phase = 0f;
            _shownMult = -1;
            if (_hud == null || _hud.BadgeRect == null) return;
            _hud.BadgeBoost = 1f;
            _hud.BadgeText.color = Palette.CoinBody;
            SetVisible(_ring, false);
            SetVisible(_burst, false);
        }

        public void Dispose()
        {
            if (_ring != null) Object.Destroy(_ring.gameObject);
            if (_burst != null) Object.Destroy(_burst.gameObject);
            if (_hud != null) _hud.BadgeBoost = 1f;
        }

        private static void SetVisible(Image img, bool on)
        {
            if (img != null && img.enabled != on) img.enabled = on;
        }

        private static Image NewImage(Transform parent, string name, Sprite sprite)
        {
            Image img = UiKit.NewImage(parent, name, sprite, Color.white);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(ComboTuning.BadgeRingSize, ComboTuning.BadgeRingSize);
            img.enabled = false;
            return img;
        }

        /// <summary>"xN" kisminin rozet yerel biriminde merkezi (yazi sola hizali, pivot sol).</summary>
        private static float PrefixCenter(Text text, int multiplier)
        {
            string full = UiStrings.NearMiss(multiplier);
            int cut = full.IndexOf(' ');
            string prefix = cut > 0 ? full.Substring(0, cut) : full;
            TextGenerationSettings s = text.GetGenerationSettings(Vector2.zero);
            float w = text.cachedTextGeneratorForLayout.GetPreferredWidth(prefix, s) / Mathf.Max(0.01f, text.pixelsPerUnit);
            return w * 0.5f;
        }

        private static Sprite _ringSprite;

        /// <summary>24x24 piksel halka, 6 gokkusagi yayi (dondukce okunur), 2 piksel kalin, Point.</summary>
        private static Sprite RingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int n = 24;
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 11.5f || r < 9.5f) continue;
                    float t = Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f;
                    int seg = Mathf.Min(ComboPalette.Count - 1, (int)(t * ComboPalette.Count));
                    px[y * n + x] = ComboPalette.Colors[seg];
                }
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "ComboBadgeRing",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            _ringSprite.hideFlags = HideFlags.HideAndDontSave;
            return _ringSprite;
        }
    }
}
