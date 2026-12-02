using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Hiz cizgileri: Speed01 yukseldikce kameranin onunde, ekranin kenarlarina yakin ince (1-2 ic piksel)
    /// krem cizgiler ileri eksen (+Z) boyunca akar. Yogunluk = VfxMath.SpeedLineRate(Speed01); uretim
    /// birikimlidir (zamanlayici degil). NearMiss: engel kenarinda 3 piksel kalinliginda krem "vuus" cizgisi.
    /// Her ikisi de ReducedMotion'da uretilmez.
    /// </summary>
    public sealed class SpeedLines
    {
        /// <summary>Ayni anda en cok bu kadar hiz cizgisi (butce).</summary>
        public const int MaxConcurrent = 22;

        /// <summary>Near-miss cizgisi uzunlugu (m); 14 -> 18 (hizli kosuda kisa kaliyordu).</summary>
        public const float NearMissLength = 18f;

        private readonly VfxContext _ctx;
        private float _acc;

        public SpeedLines(VfxContext ctx) { _ctx = ctx; }

        public float Speed01 { get; set; }

        /// <summary>Dunya hizi (m/sn); cizgiler bunun yarisiyla ileri akar.</summary>
        public float WorldSpeed { get; set; }

        public int Tick(float dt)
        {
            float rate = VfxMath.SpeedLineRate(Speed01);
            if (rate <= 0f) { _acc = 0f; return 0; }
            _acc += rate * dt;
            int made = 0;
            while (_acc >= 1f)
            {
                _acc -= 1f;
                if (_ctx.Pool.ActiveOfTag(VfxTag.SpeedLine) >= MaxConcurrent || !_ctx.AmbientHasRoom) continue;
                if (SpawnOne()) made++;
            }
            return made;
        }

        private bool SpawnOne()
        {
            Camera cam = _ctx.Cam;
            if (cam == null) return false;
            Transform ct = cam.transform;
            float depth = _ctx.Rng.Range(9f, 22f);
            float halfH = depth * Mathf.Tan(Mathf.Deg2Rad * cam.fieldOfView * 0.5f);
            float halfW = halfH * Mathf.Clamp(cam.aspect, 0.4f, 1.8f);

            float side = _ctx.Rng.Next01() < 0.5f ? -1f : 1f;
            float xn = side * _ctx.Rng.Range(0.55f, 1f);   // ortadaki oyun alanini bos birak
            float yn = _ctx.Rng.Range(-0.6f, 0.9f);
            Vector3 pos = ct.position + ct.forward * depth + ct.right * (xn * halfW) + ct.up * (yn * halfH);

            float s = Mathf.Clamp01(Speed01);
            float length = Mathf.Lerp(9f, 15f, s) * _ctx.Rng.Range(0.8f, 1.2f);
            float width = s > 0.7f && _ctx.Rng.Next01() < 0.5f ? 2f : 1f;
            Vector3 vel = new Vector3(0f, 0f, WorldSpeed * 0.5f);
            return _ctx.Pool.SpawnStreak(VfxTag.SpeedLine, pos, vel, Palette.CloudLight, width, length,
                Vector3.forward, 9f, 0f) != null;
        }

        public void Reset() { _acc = 0f; }

        /// <summary>Near-miss "vuus": pos'ta (engel kenari) kalin, hizla kisalan krem cizgi.</summary>
        public bool PlayNearMissStreak(Vector3 pos)
        {
            if (_ctx.ReducedMotion) return false;
            return _ctx.Pool.SpawnStreak(VfxTag.NearMiss, pos, new Vector3(0f, 0f, WorldSpeed * 0.3f), Palette.CloudLight,
                3f, NearMissLength, Vector3.forward, 7f, 0f) != null;
        }
    }
}
