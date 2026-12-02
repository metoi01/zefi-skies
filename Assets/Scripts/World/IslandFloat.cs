using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Uzak adanin yukari-asagi "nefesi". Elle sinus ya da zamanlayici yok: ada, dinlenme yuksekligine bagli
    /// bir yay uzerindeki kutledir; yayin hedefi hareket yonune +-Swing konur (donus noktasinda yon degisince
    /// hedef de doner). Az sonumlu yay her donuste hedefi asar, boylece salinim kendini surdurur; genlik ve
    /// periyot yalniz modelden cikar:
    ///   kutle 0,35 ("airy" kutlesi, SpringPresets.AirySoft ile ayni: hafif govde),
    ///   frekans 0,25 Hz (nefes: UI yaylarinin 1,5 Hz altindaki "sakin" bolgenin de cok altinda, gozu yormaz),
    ///   zeta 0,35 (asma ~%31: hedef +-0,16 m iken kararli genlik ~0,30 m = 30 m uzakta ~3 ic piksel),
    ///   periyot = 1 / (0,25 x sqrt(1 - 0,35^2)) ~ 4,3 sn.
    /// Faz ada basina sabittir (konumdan turetilir), adalar birlikte inip kalkmaz. ReducedMotion: dinlenmede durur.
    /// </summary>
    public sealed class IslandFloat : MonoBehaviour
    {
        public const float Mass = 0.35f;
        public const float FrequencyHz = 0.25f;
        public const float DampingRatio = 0.35f;
        public const float Swing = 0.16f;

        /// <summary>Kararli genlik: Swing x (1 + asma) / (1 - asma).</summary>
        public static float Amplitude
        {
            get
            {
                float os = Mathf.Exp(-DampingRatio * Mathf.PI / Mathf.Sqrt(1f - DampingRatio * DampingRatio));
                return Swing * (1f + os) / (1f - os);
            }
        }

        private Spring _spring;
        private float _target;
        private float _baseY;

        /// <summary>Dinlenme yuksekligine gore anlik sapma (m).</summary>
        public float Offset { get { return _spring != null ? _spring.Value : 0f; } }

        public float BaseY { get { return _baseY; } }

        private Spring EnsureSpring()
        {
            if (_spring == null)
            {
                float w = 2f * Mathf.PI * FrequencyHz;
                float k = Mass * w * w;
                float c = 2f * DampingRatio * Mathf.Sqrt(k * Mass);
                _spring = new Spring(Mass, k, c);
            }
            return _spring;
        }

        /// <summary>Havuzdan cikinca: dinlenme yuksekligi ve sabit faz (0..1).</summary>
        public void Rest(float baseY, float phase01)
        {
            Spring s = EnsureSpring();
            _baseY = baseY;
            float x = (Mathf.Repeat(phase01, 1f) * 2f - 1f) * Amplitude;
            s.Snap(x);
            _target = x > 0f ? -Swing : Swing;
            Place();
        }

        public void Step(float dt, bool reducedMotion)
        {
            Spring s = EnsureSpring();
            if (reducedMotion)
            {
                s.Snap(0f);
            }
            else
            {
                s.Step(_target, dt);
                if (s.Velocity > 0f) _target = Swing;
                else if (s.Velocity < 0f) _target = -Swing;
            }
            Place();
        }

        private void Place()
        {
            Vector3 p = transform.localPosition;
            p.y = _baseY + _spring.Value;
            transform.localPosition = p;
        }
    }
}
