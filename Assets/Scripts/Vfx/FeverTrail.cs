using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Fever baslangic halkasi: Fever01 esigi asagidan yukari gecince Pufo cevresinde kamera duzleminde genisleyen kisa
    /// halka. Surekli iz karesi YOK (seridin cevresine sacilan kareler sus sayildi, govdeye
    /// yapisan kare hata gibi okunuyordu); Fever izi yalniz yere yatik gokkusagi seridi (FeverRibbon). ReducedMotion'da halka yok.
    /// </summary>
    public sealed class FeverTrail
    {
        private readonly VfxContext _ctx;
        private bool _wasActive;

        public FeverTrail(VfxContext ctx) { _ctx = ctx; }

        /// <summary>Fever01 esigin ustunde mi (son Tick'te).</summary>
        public bool Active => _wasActive;

        /// <summary>Esik gecildiyse true doner (patlama icin): yalniz asagidan yukari kenarda.</summary>
        public bool UpdateEdge(float fever01)
        {
            bool now = fever01 > VfxMath.FeverThreshold;
            bool rising = now && !_wasActive;
            _wasActive = now;
            return rising;
        }

        /// <summary>Fever baslangici: Pufo cevresinde kamera duzleminde genisleyen kisa halka.</summary>
        public int PlayBurst(Vector3 pos, float speed)
        {
            if (_ctx.ReducedMotion) return 0;
            pos = _ctx.TowardCamera(pos, 1.2f);
            int a = VfxShapes.Ring(_ctx, VfxTag.Fever, pos, _ctx.CamRight, _ctx.CamUp, 12, 5.2f, Palette.FeverHorizon, 4f, 4f, 4f,
                new Vector3(0f, 0f, speed * 0.7f));
            int b = VfxShapes.Ring(_ctx, VfxTag.Fever, pos, _ctx.CamRight, _ctx.CamUp, 6, 3.0f, Palette.CoinLight, 3f, 4.6f, 4f,
                new Vector3(0f, 0f, speed * 0.7f));
            return a + b;
        }

        public void Reset() { _wasActive = false; }
    }
}
