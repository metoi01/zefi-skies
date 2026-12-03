using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Yayla yuvarlanan sayac (magaza bakiyesi, kart adedi, menu bakiyesi). Elle sure/ease yok: gosterilen sayi bir
    /// yayin konumudur, yeni hedef gelince sayi bulundugu yerden ve hizindan devam eder (yarida tutma).
    ///
    /// His (Feel.words):
    ///  - Sayi: "crisp" -> kutle 1, sertlik 570,1, sonumleme 43,93 (3,8 Hz, zeta 0,92). Asim %0,1: yuvarlanan rakam
    ///    hedefi gecip geri donmez, 1 coin'lik fark bile okunur; ~0,2 sn'de oturur, bekletmez.
    ///  - Olcek durtusu: "light, playful" -> kutle 0,45, sertlik 138,6, sonumleme 8,45 (2,8 Hz, zeta 0,54). Hafif kutle
    ///    durtuye hemen tepki verir; %14 asim tek kucuk "tik" olarak gorunur. Artista disari (+), azalista ice (-) itilir.
    /// ReducedMotion: sayi aninda hedefte, olcek 1.
    /// </summary>
    public sealed class CountRoll
    {
        public const float RollMass = 1f;
        public const float RollStiffness = 570.1f;
        public const float RollDamping = 43.93f;
        public const float PulseMass = 0.45f;
        public const float PulseStiffness = 138.6f;
        public const float PulseDamping = 8.45f;
        /// <summary>Degisimde olcege verilen hiz (olcek/sn): tepe ~%4 (minik).</summary>
        public const float PulseKick = 1.2f;

        private const float PulseRest = 0.002f;
        private const float PulseRestVelocity = 0.02f;

        private readonly Spring _value = new Spring(RollMass, RollStiffness, RollDamping);
        private readonly Spring _pulse = new Spring(PulseMass, PulseStiffness, PulseDamping);
        private int _target;
        private int _shown;

        public int Target { get { return _target; } }
        /// <summary>Su an gosterilen tam sayi (yuvarlanirken ara deger).</summary>
        public int Shown { get { return _shown; } }
        /// <summary>Metne uygulanacak olcek (1 = durgun).</summary>
        public float Scale { get { return Mathf.Max(0.5f, 1f + _pulse.Value); } }
        public bool Settled { get { return _shown == _target && Mathf.Abs(_pulse.Value) < PulseRest && Mathf.Abs(_pulse.Velocity) < PulseRestVelocity; } }

        /// <summary>Yeni hedef. instant: sayi aninda yerine gelir, durtu yok (ilk gosterim, ReducedMotion).</summary>
        public void SetTarget(int target, bool instant)
        {
            if (instant)
            {
                _target = target;
                _value.Snap(target);
                _pulse.Snap(0f);
                _shown = target;
                return;
            }
            if (target == _target) return;
            _pulse.Impulse(target > _target ? PulseKick : -PulseKick);
            _target = target;
        }

        /// <summary>Yaylari dt kadar ilerletir. Gosterilen sayi degistiyse true.</summary>
        public bool Step(float dt, bool reduced)
        {
            int before = _shown;
            if (reduced)
            {
                _value.Snap(_target);
                _pulse.Snap(0f);
                _shown = _target;
                return before != _shown;
            }
            float v = _value.Step(_target, dt);
            _pulse.Step(0f, dt);
            if (Mathf.Abs(_pulse.Value) < PulseRest && Mathf.Abs(_pulse.Velocity) < PulseRestVelocity) _pulse.Snap(0f);   // durgun olcek tam 1: Transform'a yazim durur
            if (Mathf.Abs(v - _target) < 0.5f && Mathf.Abs(_value.Velocity) < 1f) _value.Snap(_target);
            _shown = Mathf.RoundToInt(_value.Value);
            return before != _shown;
        }
    }
}
