using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Hiz kilometre tasi etiketi: HUD'da ortada ustte kucuk "SPEED!" (UiStrings.SpeedToast) + seviye noktalari (1..4).
    /// Hareket iki yaydan cikar, sure/zamanlayici yok:
    ///  - Pop (SnappyBouncy, f ~2,9 Hz, zeta ~0,6): olcek 0 -> 1, kucuk asma ("cevik, zipzip").
    ///  - Fade (SoftSlowHeavy, f ~1,4 Hz, zeta ~0,87): pop YERLESINCE (|x-1| ve |v| esik alti) hedef 0'a
    ///    cekilir; saydamlik yavasca soner. Gorunur kalma ~ pop yerlesmesi (~0,4 sn) + sonme (~0,55 sn) ~ 1 sn.
    /// Yeni kilometre tasi yarida gelirse yaylar mevcut deger/hizdan devam eder (yarida tutma).
    /// ReducedMotion: olcek yok (aninda tam boy), yalniz saydamlik soner (hareket degil); oyun sonu Hide.
    /// </summary>
    public sealed class SpeedToast : MonoBehaviour
    {
        public const int MaxDots = 4;

        /// <summary>Pop yerlesme esigi (olcek birimi ve olcek/sn).</summary>
        public const float SettleEps = 0.02f;
        public const float SettleVel = 0.15f;
        /// <summary>Bunun altinda saydamlik: gizli (nesne kapanir).</summary>
        public const float HiddenAlpha = 0.01f;
        /// <summary>Gosterimde olcege verilen ek durtu (olcek/sn): 0'dan cikista tepe ~1,2; gorunurken yenilenirse ~+0,1 sicrama.</summary>
        public const float PopKick = 2f;

        internal RectTransform Body;
        internal CanvasGroup Group;
        internal Text Text;
        internal Image[] Dots;

        private readonly Spring _pop = SpringPresets.Create(SpringPreset.SnappyBouncy, 0f);
        private readonly Spring _fade = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 0f);
        private bool _fading;

        public bool ReducedMotion { get; set; }

        /// <summary>Su an gorunur (saydamlik esik ustu).</summary>
        public bool IsVisible { get { return Group != null && Group.alpha > HiddenAlpha && Body.gameObject.activeSelf; } }

        /// <summary>Son gosterilen seviye (1..4).</summary>
        public int Level { get; private set; }

        /// <summary>Kac kez gosterildi (test/izleme).</summary>
        public int ShowCount { get; private set; }

        /// <summary>Etiket metni (UiStrings.SpeedToast).</summary>
        public string Caption { get { return Text != null ? Text.text : null; } }

        public float Scale { get { return Body != null ? Body.localScale.x : 0f; } }
        public float Alpha { get { return Group != null ? Group.alpha : 0f; } }
        public bool Fading { get { return _fading; } }

        /// <summary>Kilometre tasi: etiketi gosterir (seviye noktalari 1..4).</summary>
        public void Show(int level)
        {
            if (Body == null) return;
            Level = Mathf.Clamp(level, 1, MaxDots);
            ShowCount++;
            for (int i = 0; i < Dots.Length; i++)
                Dots[i].color = i < Level ? (Color)Palette.CoinBody : new Color(1f, 1f, 1f, 0.35f);

            Body.gameObject.SetActive(true);
            _fading = false;
            if (ReducedMotion)
            {
                _pop.Snap(1f);
                _fade.Snap(1f);
                _fading = true; // olcek hareketi yok; dogrudan sonmeye gecer
            }
            else
            {
                _fade.Snap(Mathf.Max(_fade.Value, 1f));
                _pop.Impulse(PopKick);
            }
            Apply();
        }

        /// <summary>Aninda gizler (oyun sonu, yeniden baslatma).</summary>
        public void Hide()
        {
            _pop.Snap(0f);
            _fade.Snap(0f);
            _fading = false;
            if (Group != null) Group.alpha = 0f;
            if (Body != null)
            {
                Body.localScale = Vector3.zero;
                Body.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            // Oyun zamani: duraklatinca etiket de durur (kosuyla ayni saat; testlerde captureDeltaTime ile deterministik).
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (Body == null || !Body.gameObject.activeSelf) return;

            if (!_fading)
            {
                _pop.Step(1f, dt);
                if (Mathf.Abs(_pop.Value - 1f) < SettleEps && Mathf.Abs(_pop.Velocity) < SettleVel) _fading = true;
            }
            else
            {
                if (!ReducedMotion) _pop.Step(1f, dt);
                _fade.Step(0f, dt);
            }
            Apply();
            if (_fading && _fade.Value <= HiddenAlpha) Hide();
        }

        private void Apply()
        {
            float s = ReducedMotion ? 1f : Mathf.Max(0f, _pop.Value);
            Body.localScale = new Vector3(s, s, 1f);
            Group.alpha = Mathf.Clamp01(_fade.Value);
        }
    }
}
