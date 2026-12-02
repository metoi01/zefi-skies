using UnityEngine;

namespace Bendrunner.Core.Motion
{
    /// <summary>
    /// Kutle-yay-sonumleme modeli (float). Elle sure/ease yok: hareket fizikten cikar.
    /// Hedef degisince mevcut Value ve Velocity'den devam eder (yarida tutma).
    /// </summary>
    public sealed class Spring
    {
        /// <summary>Tek Step cagrisinda islenen en buyuk dt (uzun kare korumasi).</summary>
        public const float MaxDt = 1f / 20f;

        /// <summary>Alt adim boyu: en sert on ayarda (k 570, m 0,35) h*omega yaklasik 0,13.</summary>
        private const float SubStep = 1f / 240f;

        public float Value { get; private set; }
        public float Velocity { get; private set; }
        public float Mass { get; set; }
        public float Stiffness { get; set; }
        public float Damping { get; set; }

        public Spring(float mass, float stiffness, float damping, float initial = 0f)
        {
            if (!(mass > 0f))
                throw new System.ArgumentOutOfRangeException(nameof(mass), "Kutle > 0 olmali.");
            Mass = mass;
            Stiffness = stiffness;
            Damping = damping;
            Value = initial;
        }

        /// <summary>Yayi dt kadar ilerletir, yeni Value'yu dondurur. dt &lt;= 0 (ya da NaN) degistirmez.</summary>
        public float Step(float target, float dt)
        {
            if (!(dt > 0f) || float.IsNaN(target) || float.IsInfinity(target))
                return Value;

            if (dt > MaxDt) dt = MaxDt;

            int n = Mathf.CeilToInt(dt / SubStep);
            float h = dt / n;
            float x = Value;
            float v = Velocity;
            for (int i = 0; i < n; i++)
            {
                float accel = (Stiffness * (target - x) - Damping * v) / Mass;
                v += accel * h;   // yari-ortuk Euler: salinimda enerji sismez
                x += v * h;
            }

            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(v) || float.IsInfinity(v))
                return Value; // ayarlar bozuksa (ornegin negatif sertlik) onceki duruma don

            Value = x;
            Velocity = v;
            return x;
        }

        /// <summary>Hiza anlik ekleme (durtu).</summary>
        public void Impulse(float velocityDelta)
        {
            if (float.IsNaN(velocityDelta) || float.IsInfinity(velocityDelta)) return;
            Velocity += velocityDelta;
        }

        /// <summary>Degeri aninda koyar, hizi sifirlar.</summary>
        public void Snap(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            Value = value;
            Velocity = 0f;
        }
    }

    /// <summary>Vector3 icin uc bagimsiz Spring (ayni kutle/sertlik/sonumleme).</summary>
    public sealed class Spring3
    {
        private readonly Spring _x;
        private readonly Spring _y;
        private readonly Spring _z;

        public Spring3(float mass, float stiffness, float damping, Vector3 initial = default)
        {
            _x = new Spring(mass, stiffness, damping, initial.x);
            _y = new Spring(mass, stiffness, damping, initial.y);
            _z = new Spring(mass, stiffness, damping, initial.z);
        }

        public Vector3 Value => new Vector3(_x.Value, _y.Value, _z.Value);
        public Vector3 Velocity => new Vector3(_x.Velocity, _y.Velocity, _z.Velocity);

        public Vector3 Step(Vector3 target, float dt)
        {
            return new Vector3(_x.Step(target.x, dt), _y.Step(target.y, dt), _z.Step(target.z, dt));
        }

        public void Impulse(Vector3 velocityDelta)
        {
            _x.Impulse(velocityDelta.x);
            _y.Impulse(velocityDelta.y);
            _z.Impulse(velocityDelta.z);
        }

        public void Snap(Vector3 value)
        {
            _x.Snap(value.x);
            _y.Snap(value.y);
            _z.Snap(value.z);
        }
    }

    /// <summary>Sanat yonu belgesi bolum 4-6 adli yay on ayarlari.</summary>
    public enum SpringPreset
    {
        JellyBody,
        TuftAiry,
        SoftSlowHeavy,
        LightSnappy,
        LightBouncy,
        SnappyBouncy,
        Snappy,
        Firm,
        AirySoft,
        AiryLoose,
        /// <summary>Feel.words("massive, very lazy"): kutle 4,5, sertlik 102,87, sonumleme 48,2 (0,76 Hz, zeta 1,12; yol yana kivrimi).</summary>
        MassiveVeryLazy
    }

    public static class SpringPresets
    {
        public static Spring Create(SpringPreset p, float initial = 0f)
        {
            switch (p)
            {
                case SpringPreset.JellyBody:     return new Spring(0.45f, 150f, 10.0f, initial);
                case SpringPreset.TuftAiry:      return new Spring(0.35f, 73f, 4.7f, initial);
                case SpringPreset.SoftSlowHeavy: return new Spring(3f, 224f, 45f, initial);
                case SpringPreset.LightSnappy:   return new Spring(0.45f, 181f, 13f, initial);
                case SpringPreset.LightBouncy:   return new Spring(0.45f, 128f, 7.6f, initial);
                case SpringPreset.SnappyBouncy:  return new Spring(1f, 322f, 21.5f, initial);
                case SpringPreset.Snappy:        return new Spring(1f, 456f, 35f, initial);
                case SpringPreset.Firm:          return new Spring(1f, 570f, 45.4f, initial);
                case SpringPreset.AirySoft:      return new Spring(0.35f, 43f, 6.0f, initial);
                case SpringPreset.AiryLoose:     return new Spring(0.35f, 49f, 3.5f, initial);
                case SpringPreset.MassiveVeryLazy: return new Spring(4.5f, 102.87f, 48.2f, initial);
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(p), p, "Bilinmeyen yay on ayari.");
            }
        }
    }
}
