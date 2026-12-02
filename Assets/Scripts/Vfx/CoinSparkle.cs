using Bendrunner.Audio;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>Saf basamak -> gorunum eslemesi (sanat yonu 6: art arda coin'de parilti her basamakta buyur).</summary>
    public static class CoinSparkleLogic
    {
        public const int Steps = CoinPitchRamp.Steps; // 5

        public static int ClampStep(int step) { return Mathf.Clamp(step, 0, Steps - 1); }

        /// <summary>Disa saçilan minik kare sayisi: 6, 7, 7, 8, 8.</summary>
        public static int SparkCount(int step) { return 6 + (ClampStep(step) + 1) / 2; }

        /// <summary>Merkezdeki krem pirilti (disk): 4 ic piksel + basamak (4..8).</summary>
        public static int CorePx(int step) { return 4 + ClampStep(step); }

        /// <summary>Saçilan karelerin boyu (ic piksel): 3, 3, 4, 4, 5.</summary>
        public static int SparkPx(int step) { return 3 + ClampStep(step) / 2; }

        /// <summary>Ilk dis hiz (m/sn).</summary>
        public static float SparkSpeed(int step) { return 2.8f + 0.4f * ClampStep(step); }
    }

    /// <summary>
    /// Coin toplaninca coin konumunda krem/altin kareler dise saçilir, yercekimiyle duser.
    /// ReducedMotion: tek krem kare (hareketsiz, hizla soner). Basamak sayaci Audio.CoinPitchRamp ile ayni mantik.
    /// </summary>
    public sealed class CoinSparkle
    {
        private readonly VfxContext _ctx;
        private readonly CoinPitchRamp _ramp = new CoinPitchRamp();

        public CoinSparkle(VfxContext ctx) { _ctx = ctx; }

        /// <summary>Son oynatilan basamak (0..4).</summary>
        public int Step => _ramp.Step;

        public int Play(Vector3 pos, double now)
        {
            _ramp.RegisterCoin(now);
            return PlayStep(pos, _ramp.Step);
        }

        /// <summary>Coin'i zincire kaydeder (basamak ilerler) ama kare uretmez (kayma pozu).</summary>
        public int Register(double now)
        {
            _ramp.RegisterCoin(now);
            return _ramp.Step;
        }

        /// <summary>Zincire girmeden belirli basamakta oynatir (guclendirici alimi gibi).</summary>
        public int PlayStep(Vector3 pos, int step)
        {
            step = CoinSparkleLogic.ClampStep(step);

            if (_ctx.ReducedMotion)
            {
                _ctx.Pool.SpawnSquare(VfxTag.Coin, pos, Vector3.zero, Palette.CoinLight, CoinSparkleLogic.CorePx(0), 16f, 0f, 0f);
                return step;
            }

            // Merkez: disk 4 ic piksellik krem pirilti, hizla dagilir.
            _ctx.Pool.SpawnSquare(VfxTag.Coin, pos, Vector3.zero, Palette.CoinLight, CoinSparkleLogic.CorePx(step), 11f, 0f, 0f);

            int n = CoinSparkleLogic.SparkCount(step);
            float speed = CoinSparkleLogic.SparkSpeed(step);
            int px = CoinSparkleLogic.SparkPx(step);
            Vector3 right = _ctx.CamRight;
            Vector3 up = _ctx.CamUp;
            float phase = _ctx.Rng.Next01() * Mathf.PI * 2f;
            for (int i = 0; i < n; i++)
            {
                float a = phase + i * (Mathf.PI * 2f / n) + _ctx.Rng.Signed() * 0.25f;
                float s = speed * _ctx.Rng.Range(0.7f, 1.15f);
                Vector3 dir = right * Mathf.Cos(a) + up * (Mathf.Sin(a) * 0.9f + 0.25f);
                Color32 c = (i & 1) == 0 ? Palette.CoinLight : Palette.CoinBody;
                _ctx.Pool.SpawnSquare(VfxTag.Coin, pos, dir * s, c, px, 3.2f, -9f, 2.2f);
            }
            return step;
        }

        public void ResetChain() { _ramp.Reset(); }
    }
}
