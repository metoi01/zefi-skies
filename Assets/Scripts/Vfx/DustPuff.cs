using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Toz: kosuda ayak tozu (mesafe fazi: sik ligi hizla orantili, zamanlayici degil), inista halka toz,
    /// egilmede yer boyunca iz, serit degisiminde yana toz, ziplama kalkisinda minik tutam.
    /// Toz kosucunun ileri hizindan pay alir (inherit) ve surtunmeyle geride kalir; kosucuya yapismaz.
    /// Surekli uretenler (Run, Slide) ReducedMotion'da DirectorTick tarafindan hic cagrilmaz.
    /// </summary>
    public sealed class DustPuff
    {
        /// <summary>Iki ayak izi arasi yol (m): hiz 10..24 m/sn icin adim sikligi ~3..8/sn.</summary>
        public const float FootStride = 3f;
        /// <summary>Kosu tozu karesi (ic piksel); 4 -> 6 (gercek karede secilsin).</summary>
        public const float RunDustPx = 6f;

        private readonly VfxContext _ctx;
        private StridePhase _foot;
        private bool _left;

        public DustPuff(VfxContext ctx) { _ctx = ctx; }

        private Color32 PickColor()
        {
            // Pembe yolda krem/beyaz toz secilmiyordu (gercek karede gorunmez). Golge lavantasi ve yol kenari
            // pembesi yolun acik pembesinden belirgin koyu; az miktar beyaz parilti kalir.
            float r = _ctx.Rng.Next01();
            if (r < 0.45f) return Palette.CloudShade;
            if (r < 0.8f) return Palette.RoadEdge;
            return Palette.CloudLight;
        }

        /// <summary>
        /// Pembe yolda okunur halka: yarisi beyaz (CloudLight), yarisi golge lavantasi (CloudShade), ic ice iki halka
        /// (tek renkli halka RoadEdge cikinca yolda kayboluyordu; HISS A seridi).
        /// </summary>
        private int TwoToneRing(Vector3 center, int count, float ringSpeed, float sizePx, float fade, float drag, Vector3 inherit)
        {
            int a = (count + 1) / 2;
            int made = VfxShapes.Ring(_ctx, VfxTag.Dust, center, Vector3.right, Vector3.forward, a, ringSpeed,
                Palette.CloudLight, sizePx, fade, drag, inherit, -1f);
            made += VfxShapes.Ring(_ctx, VfxTag.Dust, center, Vector3.right, Vector3.forward, count - a, ringSpeed * 0.8f,
                Palette.CloudShade, sizePx, fade, drag, inherit, -1f);
            return made;
        }

        /// <summary>Kosu: speed (m/sn) ve dt'den kat edilen yol faza eklenir; her tam adimda bir toz (alternatif ayak).</summary>
        public int Run(Vector3 feet, float speed, float dt)
        {
            int steps = _foot.Advance(speed * dt, FootStride);
            if (steps > 1) steps = 1; // uzun karede tek puf (havuzu bogma)
            for (int i = 0; i < steps; i++)
            {
                if (!_ctx.AmbientHasRoom) break;
                _left = !_left;
                // +-0,4 govdenin (1,5 olcekli Pufo ~1,2 m genis) arkasinda kaliyordu; +-0,6 yanlardan gorunur.
                Vector3 p = feet + new Vector3(_left ? -0.6f : 0.6f, 0.15f, -0.55f);
                Vector3 v = new Vector3(_ctx.Rng.Signed() * 0.6f, _ctx.Rng.Range(1.0f, 1.7f), speed * 0.85f);
                _ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, PickColor(), RunDustPx, 3.2f, -1.5f, 3.5f);
            }
            return steps;
        }

        /// <summary>Inis darbesi (siddet 0): yerde buyuyen halka toz.</summary>
        public int Landing(Vector3 feet, float speed)
        {
            return Landing(feet, speed, 0f);
        }

        /// <summary>
        /// Inis darbesi: yerde buyuyen halka toz (yer duzleminde), kosucunun hizindan pay alir. intensity01 (dusus
        /// hizindan) halkanin kare sayisini ve hizini buyutur, yukari sicrayan kirinti ekler.
        /// </summary>
        public int Landing(Vector3 feet, float speed, float intensity01)
        {
            float k = Mathf.Clamp01(intensity01);
            int count = VfxTuning.LandRingMin + Mathf.RoundToInt(VfxTuning.LandRingExtra * k);
            float ringSpeed = VfxTuning.LandRingSpeedMin + VfxTuning.LandRingSpeedExtra * k;
            int made = TwoToneRing(feet + new Vector3(0f, 0.12f, 0f), count, ringSpeed, 5f, 3.4f, 3f, new Vector3(0f, 0.25f, speed * 0.75f));
            int bits = Mathf.RoundToInt(VfxTuning.LandBitsMax * k);
            for (int i = 0; i < bits; i++)
            {
                Vector3 p = feet + new Vector3(_ctx.Signed(0.4f), 0.1f, _ctx.Signed(0.2f));
                Vector3 v = new Vector3(_ctx.Rng.Signed() * 1.5f, _ctx.Rng.Range(2f, 3.2f), speed * 0.8f);
                if (_ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, PickColor(), 4f, 4f, -9f, 1.5f) != null) made++;
            }
            return made;
        }

        /// <summary>Serit degisimi: dir = +1 saga gecis, -1 sola; toz geldigi yone (ters) savrulur.</summary>
        public int LaneChange(Vector3 feet, int dir, float speed)
        {
            int made = 0;
            float side = dir >= 0 ? -1f : 1f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = feet + new Vector3(side * 0.2f, 0.1f + 0.05f * i, 0f);
                Vector3 v = new Vector3(side * _ctx.Rng.Range(1.4f, 2.6f), _ctx.Rng.Range(0.3f, 0.9f), speed * 0.8f);
                if (_ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, PickColor(), 4f, 4.2f, -1.2f, 2.8f) != null) made++;
            }
            return made;
        }

        /// <summary>
        /// Ziplama kalkisi (HISS A): yerde halka toz + iki yana minik toz + yukari firlayan minik kareler.
        /// power: yuksek ziplama guclendiricisi (daha buyuk, hizli halka).
        /// </summary>
        public int TakeOff(Vector3 feet, float speed, bool power)
        {
            int ring = power ? VfxTuning.PowerTakeOffRing : VfxTuning.TakeOffRing;
            float ringSpeed = power ? VfxTuning.PowerTakeOffRingSpeed : VfxTuning.TakeOffRingSpeed;
            int made = TwoToneRing(feet + new Vector3(0f, 0.08f, 0f), ring, ringSpeed, 5f, 3.8f, 3.2f, new Vector3(0f, 0.2f, speed * 0.75f));
            made += TakeOff(feet, speed);
            for (int i = 0; i < VfxTuning.TakeOffBits; i++)
            {
                Vector3 p = feet + new Vector3(_ctx.Signed(0.3f), 0.1f, 0f);
                Vector3 v = new Vector3(_ctx.Rng.Signed() * 0.8f, _ctx.Rng.Range(1.8f, 2.8f), speed * 0.8f);
                if (_ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, PickColor(), 3f, 4.5f, -6f, 2f) != null) made++;
            }
            return made;
        }

        /// <summary>Ziplama kalkisi: ayaklarin altindan iki yana minik toz.</summary>
        public int TakeOff(Vector3 feet, float speed)
        {
            int made = 0;
            for (int i = 0; i < 4; i++)
            {
                float side = (i & 1) == 0 ? -1f : 1f;
                Vector3 p = feet + new Vector3(side * 0.2f, 0.08f, 0f);
                Vector3 v = new Vector3(side * _ctx.Rng.Range(0.8f, 1.6f), _ctx.Rng.Range(0.3f, 0.7f), speed * 0.8f);
                if (_ctx.Pool.SpawnSquare(VfxTag.Dust, p, v, PickColor(), 3f, 5f, -1f, 2.8f) != null) made++;
            }
            return made;
        }

        public void ResetPhase() { _foot.Reset(); }
    }
}
