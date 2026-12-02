using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>Guclendirici turu -> efekt renkleri (Palette; sanat yonu: ornament yok, iki ton).</summary>
    public static class PowerUpVfxColors
    {
        public static Color32 Main(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return Palette.CloudLight;
                case PowerUpKind.CoinsDoubled: return Palette.CoinBody;
                case PowerUpKind.HighJump: return Palette.ObstacleLavender;
                default: return Palette.Accent;
            }
        }

        public static Color32 Spark(PowerUpKind kind)
        {
            switch (kind)
            {
                case PowerUpKind.Invincible: return Palette.PufoBelly;
                case PowerUpKind.CoinsDoubled: return Palette.CoinLight;
                case PowerUpKind.HighJump: return Palette.CloudLight;
                default: return Palette.CoinBody;
            }
        }
    }

    /// <summary>
    /// Guclendirici efektleri (QuadPool kareleri; hareket ilk hiz + surtunme + yercekimi + ustel sonumden cikar,
    /// sure yok): alim patlamasi, kalkan carpma halkasi, yuksek ziplama ayak halkasi, miknatis izi.
    /// ReducedMotion: patlama ve kalkan tek hareketsiz kare (hizla soner); ayak halkasi ve iz yok.
    /// </summary>
    public sealed class PowerUpBurst
    {
        public const int BurstRing = 10;
        public const int BurstSparks = 4;
        public const int ShieldRing = 12;
        public const int JumpRing = 12;

        private readonly VfxContext _ctx;

        public PowerUpBurst(VfxContext ctx) { _ctx = ctx; }

        /// <summary>Alim: tur renginde disa acilan halka + yukari sacilan kivilcimlar. Uretilen kare sayisi.</summary>
        public int Pickup(PowerUpKind kind, Vector3 pos, float worldSpeed)
        {
            Color32 main = PowerUpVfxColors.Main(kind);
            if (_ctx.ReducedMotion)
                return _ctx.Pool.SpawnSquare(VfxTag.PowerUp, pos, Vector3.zero, main, 6f, 8f, 0f, 0f) != null ? 1 : 0;

            pos = _ctx.TowardCamera(pos, 1.2f);
            Vector3 inherit = new Vector3(0f, 0f, worldSpeed * 0.85f);
            int made = VfxShapes.Ring(_ctx, VfxTag.PowerUp, pos, _ctx.CamRight, _ctx.CamUp, BurstRing, 6f, main, 5f, 3.4f, 4.5f, inherit);
            Color32 spark = PowerUpVfxColors.Spark(kind);
            for (int i = 0; i < BurstSparks; i++)
            {
                Vector3 v = _ctx.CamRight * _ctx.Signed(1.6f) + _ctx.CamUp * _ctx.Rng.Range(2.6f, 4f) + inherit;
                if (_ctx.Pool.SpawnSquare(VfxTag.PowerUp, pos, v, spark, 3f, 2.8f, -6f, 1.8f) != null) made++;
            }
            return made;
        }

        /// <summary>Kalkan engeli yuttu: Pufo cevresinde krem halka (kabarcik parlamasi).</summary>
        public int ShieldHit(Vector3 pos, float worldSpeed)
        {
            if (_ctx.ReducedMotion)
                return _ctx.Pool.SpawnSquare(VfxTag.PowerUp, pos, Vector3.zero, Palette.CloudLight, 6f, 10f, 0f, 0f) != null ? 1 : 0;
            pos = _ctx.TowardCamera(pos, 1.1f);
            Vector3 inherit = new Vector3(0f, 0f, worldSpeed * 0.85f);
            return VfxShapes.Ring(_ctx, VfxTag.PowerUp, pos, _ctx.CamRight, _ctx.CamUp, ShieldRing, 6.5f, Palette.CloudLight, 3f, 4f, 6f, inherit);
        }

        /// <summary>Yuksek ziplama kalkisi: ayak altinda yatay acilan lavanta halka + iki yukari "sicrama izi".</summary>
        public int JumpRingAt(Vector3 feet, float worldSpeed)
        {
            if (_ctx.ReducedMotion) return 0;
            Vector3 inherit = new Vector3(0f, 0f, worldSpeed * 0.6f);
            int made = VfxShapes.Ring(_ctx, VfxTag.PowerUp, feet + Vector3.up * 0.1f, Vector3.right, Vector3.forward, JumpRing / 2, 4.5f,
                Palette.ObstacleLavender, 5f, 3.6f, 5f, inherit);
            made += VfxShapes.Ring(_ctx, VfxTag.PowerUp, feet + Vector3.up * 0.1f, Vector3.right, Vector3.forward, JumpRing / 2, 3.6f,
                Palette.CloudLight, 5f, 3.6f, 5f, inherit);
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = feet + new Vector3(i == 0 ? -0.25f : 0.25f, 0.2f, 0f);
                Vector3 v = new Vector3(0f, -0.4f, 0f); // dunyada kalir: Pufo uzaklasirken geride iz
                if (_ctx.Pool.SpawnSquare(VfxTag.PowerUp, p, v, Palette.CloudLight, 4f, 4f, 0f, 3f) != null) made++;
            }
            return made;
        }

        /// <summary>Miknatis izi: cekilen coin'in gectigi yerde minik altin nokta (ortam etiketi gibi yer varsa).</summary>
        public bool Trail(Vector3 pos)
        {
            if (_ctx.ReducedMotion || !_ctx.AmbientHasRoom) return false;
            return _ctx.Pool.SpawnSquare(VfxTag.PowerUp, pos, Vector3.zero, Palette.CoinLight, 2f, 7f, 0f, 0f) != null;
        }
    }
}
