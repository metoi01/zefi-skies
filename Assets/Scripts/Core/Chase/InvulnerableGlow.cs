using System;
using Bendrunner.Core.Motion;

namespace Bendrunner.Core.Chase
{
    /// <summary>
    /// Dokunulmazlik gorseli: Pufo konturu CoinLight'a dogru tek, yumusak bir parlaklik dalgasi; yanip sonme yok.
    /// Model (sure/zamanlayici yok): hafif sonumlu yay osilatoru ("soft": m 1, f GlowFrequency 0,8 Hz, zeta GlowDampingRatio 0,1),
    /// sersemlemede x = 1'den birakilir (cekme). Parlaklik w = kapi x (1 - x) / 2: 0'dan baslar (sicrama yok), yarim periyotta
    /// (~0,625 sn) tepe, periyot sonunda (~1,25 sn) yine dipte: 1,2 sn'lik dokunulmazliga tek dalga. Kapi SoftSlowHeavy ile
    /// dokunulmazlik bitince 0'a soner. w 0..1; kontur karisimi ve %15 parlaklik siniri PufoRig'de (GlowBrightnessAmplitude).
    /// Hareketi azalt: dalga yok; dokunulmazlik boyunca sabit hafif ton (w = 0,5 x kapi).
    /// </summary>
    public sealed class InvulnerableGlow
    {
        public const float GlowFrequency = 0.8f;
        public const float GlowDampingRatio = 0.1f;

        /// <summary>Kontur parlakliginin (goreli luminans 0..1) en buyuk degisimi.</summary>
        public const float GlowBrightnessAmplitude = 0.15f;

        private readonly Spring _osc;
        private readonly Spring _gate = SpringPresets.Create(SpringPreset.SoftSlowHeavy);

        public InvulnerableGlow()
        {
            // Sonumlu acisal frekans 2 pi f; dogal frekans omega_n = omega_d / sqrt(1 - zeta^2).
            double wd = 2.0 * Math.PI * GlowFrequency;
            double wn = wd / Math.Sqrt(1.0 - GlowDampingRatio * GlowDampingRatio);
            _osc = new Spring(1f, (float)(wn * wn), (float)(2.0 * GlowDampingRatio * wn));
        }

        /// <summary>Parlaklik 0..1.</summary>
        public float Value01 { get; private set; }

        /// <summary>Osilator konumu (test).</summary>
        public float Oscillator => _osc.Value;

        /// <summary>Sersemleme: osilator cekilir (x = 1).</summary>
        public void Pluck()
        {
            _osc.Snap(1f);
        }

        public float Tick(bool invulnerable, float dt, bool reducedMotion)
        {
            float gateTarget = invulnerable ? 1f : 0f;
            if (reducedMotion)
            {
                _osc.Snap(0f);
                _gate.Snap(gateTarget);
            }
            else
            {
                _osc.Step(0f, dt);
                _gate.Step(gateTarget, dt);
            }
            float gate = _gate.Value < 0f ? 0f : (_gate.Value > 1f ? 1f : _gate.Value);
            float wave = 0.5f * (1f - _osc.Value);
            Value01 = gate * (wave < 0f ? 0f : (wave > 1f ? 1f : wave));
            return Value01;
        }

        public void Reset()
        {
            _osc.Snap(1f);
            _gate.Snap(0f);
            Value01 = 0f;
        }
    }
}
