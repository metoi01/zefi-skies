using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Kendini surduren yavas salinim (balon suzulmesi, agac sallanmasi, aurora dalgasi, ruzgar, atesbocegi nabzi).
    /// Elle sinus ya da zamanlayici yok: govde, dinlenme noktasina bagli bir yay uzerindeki kutledir; yayin hedefi
    /// hareket yonune +-Swing konur (donus noktasinda yon degisince hedef de doner; IslandFloat ile ayni model).
    /// Az sonumlu yay her donuste hedefi asar, boylece salinim kendini surdurur; genlik ve periyot yalniz
    /// modelden cikar:
    ///   genlik = Swing x (1 + asma) / (1 - asma),  asma = exp(-zeta pi / sqrt(1 - zeta^2))
    ///   limit cevrim frekansi = FrequencyHz x sqrt(1 - zeta^2)  (Hz)
    /// Faz (0..1) govde basina sabittir; ayni modelden iki govde birlikte inip kalkmaz.
    /// ReducedMotion: dinlenmede (0) durur, hiz sifirlanir; bayrak kalkinca ayni modelden yeniden baslar.
    /// </summary>
    public sealed class SwayBody
    {
        private readonly Spring _spring;
        private readonly float _swing;
        private readonly float _omega;
        private readonly float _amplitude;
        private float _target;

        public SwayBody(float mass, float frequencyHz, float dampingRatio, float swing)
        {
            float w = 2f * Mathf.PI * frequencyHz;
            float k = mass * w * w;
            float c = 2f * dampingRatio * Mathf.Sqrt(k * mass);
            _spring = new Spring(mass, k, c);
            _swing = swing;
            float zeta = Mathf.Clamp(dampingRatio, 0.05f, 0.95f);
            _omega = w * Mathf.Sqrt(1f - zeta * zeta);
            float os = Mathf.Exp(-zeta * Mathf.PI / Mathf.Sqrt(1f - zeta * zeta));
            _amplitude = swing * (1f + os) / (1f - os);
            _target = swing;
        }

        /// <summary>Anlik sapma (model birimi).</summary>
        public float Value { get { return _spring.Value; } }

        public float Velocity { get { return _spring.Velocity; } }

        /// <summary>Kararli genlik (model birimi).</summary>
        public float Amplitude { get { return _amplitude; } }

        /// <summary>Limit cevrim acisal frekansi (rad/sn).</summary>
        public float AngularFrequency { get { return _omega; } }

        /// <summary>Limit cevrim frekansi (Hz): 1 / periyot.</summary>
        public float Hz { get { return _omega / (2f * Mathf.PI); } }

        /// <summary>Sapma / genlik: yaklasik [-1, 1].</summary>
        public float Normalized { get { return _spring.Value / _amplitude; } }

        /// <summary>
        /// Faz kaymali okuma, bir fazor dondurmesi: x cos(phi) + (v / w) sin(phi) = A cos(w t + phi). Ayni salinimdan
        /// parcacik basina farkli fazli deger uretir (zaman fonksiyonu yok); c = cos(phi), s = sin(phi). Model birimi.
        /// </summary>
        public float Phased(float c, float s)
        {
            return _spring.Value * c + (_spring.Velocity / _omega) * s;
        }

        /// <summary>Phased / genlik: yaklasik [-1, 1].</summary>
        public float PhasedNormalized(float c, float s)
        {
            return Phased(c, s) / _amplitude;
        }

        /// <summary>Sabit faz (0..1) ile baslat: donus noktasinda, hizsiz.</summary>
        public void Rest(float phase01)
        {
            float x = (Mathf.Repeat(phase01, 1f) * 2f - 1f) * _amplitude;
            _spring.Snap(x);
            _target = x > 0f ? -_swing : _swing;
        }

        public void Step(float dt, bool reducedMotion)
        {
            if (reducedMotion)
            {
                _spring.Snap(0f);
                return;
            }
            _spring.Step(_target, dt);
            if (_spring.Velocity > 0f) _target = _swing;
            else if (_spring.Velocity < 0f) _target = -_swing;
        }
    }

    /// <summary>
    /// Yel degirmeni kanat donusu: bir volan. Aci hizi (omega) kutleli bir yayin degeridir; yayin hedefi ruzgarin
    /// aci hizidir ve yavas bir ruzgar esintisiyle (SwayBody) nefes alir. Aci = omega'nin integrali.
    /// His: "heavy, lazy" (Feel.words: kutle 3, 1,10 Hz, zeta 0,97 -> k 143,9, c 40,3): agir volan, kendiliginden
    /// yavas yavas hizlanir, asmaz (0 %). Elle sure/ease yok; hiz hedefi 0,45 rad/sn (~26 derece/sn: 14 sn'de bir tur).
    /// ReducedMotion: omega 0'a oturur, kanatlar durur (aci korunur); bayrak kalkinca volan yeniden hizlanir.
    /// </summary>
    public sealed class RotorBody
    {
        public const float Mass = 3f;
        public const float Stiffness = 143.9f;
        public const float Damping = 40.3f;

        /// <summary>Ruzgarin dengedeki aci hizi (rad/sn).</summary>
        public const float WindOmega = 0.45f;

        /// <summary>Esintinin aci hizina en cok katkisi (WindOmega kesri).</summary>
        public const float GustFraction = 0.3f;

        // Esinti: kutle 0,35 (airy), 0,07 Hz (14 sn'lik nefes), zeta 0,4.
        private const float GustMass = 0.35f;
        private const float GustHz = 0.07f;
        private const float GustZeta = 0.4f;
        private const float GustSwing = 0.1f;

        private readonly Spring _omega = new Spring(Mass, Stiffness, Damping);
        private readonly SwayBody _gust = new SwayBody(GustMass, GustHz, GustZeta, GustSwing);
        private float _angle;

        /// <summary>Aci (derece, 0..360).</summary>
        public float AngleDegrees { get { return _angle; } }

        /// <summary>Anlik aci hizi (rad/sn).</summary>
        public float Omega { get { return _omega.Value; } }

        /// <summary>Esinti fazi (0..1) ve baslangic acisi: ayni modelden her degirmen kendi seyrinde doner.</summary>
        public void Rest(float phase01)
        {
            _gust.Rest(phase01);
            _angle = Mathf.Repeat(phase01, 1f) * 360f;
            _omega.Snap(0f);
        }

        public void Step(float dt, bool reducedMotion)
        {
            _gust.Step(dt, reducedMotion);
            if (reducedMotion)
            {
                _omega.Snap(0f);
                return;
            }
            float target = WindOmega * (1f + GustFraction * _gust.Normalized);
            float w = _omega.Step(target, dt);
            _angle = Mathf.Repeat(_angle + w * Mathf.Rad2Deg * Mathf.Min(dt, Spring.MaxDt), 360f);
        }
    }
}
