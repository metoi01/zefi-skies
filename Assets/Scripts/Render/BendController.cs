using UnityEngine;

namespace Bendrunner.Render
{
    /// <summary>
    /// Her karede kuresel _CurveStrength (dikey) ve _CurveX (yana) degerlerini yazar.
    /// Etkinken WorldCurver.Suppressed = true: iki bilesen ayni degiskene yazmaz.
    /// </summary>
    [ExecuteAlways] // WorldCurver gibi duzenleyicide de yazar; Suppressed duzenleyicide de tutarli kalir
    public sealed class BendController : MonoBehaviour
    {
        [Range(0f, 1f)] public float Speed01;
        [Range(0f, 1f)] public float Fever01;
        public bool ReducedMotion;

        private static readonly int CurveStrengthId = Shader.PropertyToID("_CurveStrength");
        private static readonly int CurveXId = Shader.PropertyToID("_CurveX");

        private readonly BendSimulator _sim = new BendSimulator();

        public float CurveStrength => _sim.CurveStrength;
        public float CurveX => _sim.CurveX;

        /// <summary>Yana kivrim hedefi (-1..1); yeni zemin parcasinda secilir.</summary>
        public void SetLateralTarget(float lateral)
        {
            _sim.SetLateralTarget(lateral);
        }

        private void OnEnable()
        {
            WorldCurver.Suppressed = true;
            Apply();
        }

        private void OnDisable()
        {
            WorldCurver.Suppressed = false;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Simulasyonu dt kadar ilerletip kuresel degiskenlere yazar.</summary>
        public void Tick(float dt)
        {
            _sim.Speed01 = Speed01;
            _sim.Fever01 = Fever01;
            _sim.ReducedMotion = ReducedMotion;
            _sim.Step(dt);
            Apply();
        }

        private void Apply()
        {
            Shader.SetGlobalFloat(CurveStrengthId, _sim.CurveStrength);
            Shader.SetGlobalFloat(CurveXId, _sim.CurveX);
        }
    }
}
