using System;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Zorluk ve hiz egrisi: sure -> hiz (MinSpeed -> MaxSpeed) smoothstep ile yumusak yukselir.
    /// Hiz monotondur ve MaxSpeed'i asla gecmez. Sayilar ONERIdir (10 -> 30, 180 sn).
    /// Istege bagli hiz sekli (speedEaseOutPower &gt; 0): hiz kesri = 1 - (1 - t / RampSeconds)^us (ease-out: erken
    /// hizlanir, tavana yumusak oturur). Zorluk (Difficulty01) her zaman smoothstep kalir; us 0 ise hiz da smoothstep.
    /// </summary>
    public sealed class DifficultyCurve
    {
        public const float DefaultMinSpeed = 10f;
        public const float DefaultMaxSpeed = 30f;
        public const float DefaultRampSeconds = 180f;

        public float MinSpeed { get; private set; }
        public float MaxSpeed { get; private set; }
        public float RampSeconds { get; private set; }
        /// <summary>Hiz ease-out ussu; 0 = hiz smoothstep (Difficulty01) ile ayni.</summary>
        public float SpeedEaseOutPower { get; private set; }

        public DifficultyCurve()
            : this(DefaultMinSpeed, DefaultMaxSpeed, DefaultRampSeconds)
        {
        }

        public DifficultyCurve(float minSpeed, float maxSpeed, float rampSeconds, float speedEaseOutPower = 0f)
        {
            if (!(minSpeed > 0f))
                throw new ArgumentOutOfRangeException("minSpeed", "MinSpeed > 0 olmali.");
            if (!(maxSpeed >= minSpeed))
                throw new ArgumentOutOfRangeException("maxSpeed", "MaxSpeed >= MinSpeed olmali.");
            if (!(rampSeconds > 0f))
                throw new ArgumentOutOfRangeException("rampSeconds", "RampSeconds > 0 olmali.");
            if (!(speedEaseOutPower >= 0f))
                throw new ArgumentOutOfRangeException("speedEaseOutPower", "SpeedEaseOutPower >= 0 olmali.");

            MinSpeed = minSpeed;
            MaxSpeed = maxSpeed;
            RampSeconds = rampSeconds;
            SpeedEaseOutPower = speedEaseOutPower;
        }

        /// <summary>0..1 zorluk; t = oyun suresi (sn). t &lt;= 0 veya NaN icin 0, t &gt;= RampSeconds icin 1.</summary>
        public float Difficulty01(float timeSeconds)
        {
            if (float.IsNaN(timeSeconds) || timeSeconds <= 0f) return 0f;
            if (timeSeconds >= RampSeconds) return 1f;
            double x = timeSeconds / (double)RampSeconds;
            double s = x * x * (3.0 - 2.0 * x); // smoothstep
            return (float)s;
        }

        /// <summary>Hiz (m/sn). t=0'da MinSpeed; hicbir zaman MaxSpeed'i asmaz.</summary>
        public float Speed(float timeSeconds)
        {
            double speed = MinSpeed + (MaxSpeed - MinSpeed) * Speed01(timeSeconds);
            if (speed > MaxSpeed) speed = MaxSpeed;
            if (speed < MinSpeed) speed = MinSpeed;
            return (float)speed;
        }

        // Hiz kesri 0..1: us 0 ise Difficulty01 (smoothstep), degilse 1 - (1 - x)^us.
        private double Speed01(float timeSeconds)
        {
            if (SpeedEaseOutPower <= 0f) return Difficulty01(timeSeconds);
            if (float.IsNaN(timeSeconds) || timeSeconds <= 0f) return 0.0;
            if (timeSeconds >= RampSeconds) return 1.0;
            double x = timeSeconds / (double)RampSeconds;
            return 1.0 - Math.Pow(1.0 - x, SpeedEaseOutPower);
        }
    }
}
