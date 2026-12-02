using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Hiz kilometre tasi parlamasi: Pufo cevresinde disa yayilan ince (2 ic piksel) krem halka + 6 altin/krem
    /// kare parilti. Disaridan cagrilir (VfxDirector.NotifyLevelUp). ReducedMotion: tek hareketsiz krem kare.
    /// </summary>
    public sealed class LevelUpFlash
    {
        private readonly VfxContext _ctx;

        public LevelUpFlash(VfxContext ctx) { _ctx = ctx; }

        public int Play(Vector3 pos, float speed)
        {
            if (_ctx.ReducedMotion)
                return _ctx.Pool.SpawnSquare(VfxTag.LevelUp, pos, Vector3.zero, Palette.CloudLight, 4f, 8f, 0f, 0f) != null ? 1 : 0;

            pos = _ctx.TowardCamera(pos, 1.2f);
            Vector3 inherit = new Vector3(0f, 0f, speed * 0.7f);
            int made = VfxShapes.Ring(_ctx, VfxTag.LevelUp, pos, _ctx.CamRight, _ctx.CamUp, 14, 7.5f, Palette.CloudLight, 3f, 3f, 5f, inherit);
            Vector3 up = _ctx.CamUp;
            Vector3 right = _ctx.CamRight;
            for (int i = 0; i < 6; i++)
            {
                float a = (i + _ctx.Rng.Next01() * 0.5f) * (Mathf.PI * 2f / 6f);
                Vector3 dir = right * Mathf.Cos(a) + up * (Mathf.Sin(a) + 0.4f);
                Color32 c = (i & 1) == 0 ? Palette.CoinLight : Palette.CoinBody;
                if (_ctx.Pool.SpawnSquare(VfxTag.LevelUp, pos, dir * _ctx.Rng.Range(2.2f, 3.4f) + inherit, c, 4f, 3.2f, -4f, 2.5f) != null)
                    made++;
            }
            return made;
        }
    }
}
