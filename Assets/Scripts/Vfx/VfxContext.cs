using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>Efekt siniflarinin ortak girdisi: havuz, rastgele sayi, kamera, ReducedMotion bayragi.</summary>
    public sealed class VfxContext
    {
        /// <summary>Ortam (surekli) efektler havuzun bu kadar bosluk birakmadigi surece uretilmez: olay efektleri hep yer bulur.</summary>
        public const int AmbientReserve = 24;

        public readonly QuadPool Pool;
        public readonly Camera Cam;
        public VfxRng Rng;
        public bool ReducedMotion;

        public VfxContext(QuadPool pool, Camera cam, int seed = 20261129)
        {
            Pool = pool;
            Cam = cam;
            Rng = new VfxRng(seed);
        }

        public bool AmbientHasRoom => Pool.FreeCount > AmbientReserve;

        /// <summary>[-amp, amp]</summary>
        public float Signed(float amp) { return Rng.Signed() * amp; }

        /// <summary>Halka gibi Pufo cevresindeki efektler govdenin ONUNDE cizilsin: pos kameraya dogru d kadar cekilir.</summary>
        public Vector3 TowardCamera(Vector3 pos, float d)
        {
            return Cam != null ? pos - Cam.transform.forward * d : pos;
        }

        public Vector3 CamRight => Cam != null ? Cam.transform.right : Vector3.right;
        public Vector3 CamUp => Cam != null ? Cam.transform.up : Vector3.up;
    }

    /// <summary>Birden fazla efektin kullandigi ortak sekiller.</summary>
    public static class VfxShapes
    {
        /// <summary>
        /// (u, v) duzleminde esit aralikli halka: her kare merkezden disa dogru ilk hizla firlar, surtunmeyle
        /// yavaslar (halka genisler ve sonumlenir). inherit: kosucunun ileri hizindan alinan pay.
        /// </summary>
        public static int Ring(VfxContext ctx, int tag, Vector3 center, Vector3 u, Vector3 v, int count,
            float speed, Color32 color, float sizePx, float fadeOmega, float drag, Vector3 inherit, float gravity = 0f)
        {
            int made = 0;
            float phase = ctx.Rng.Next01() * Mathf.PI * 2f;
            for (int i = 0; i < count; i++)
            {
                float a = phase + i * (Mathf.PI * 2f / count);
                Vector3 dir = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                var p = ctx.Pool.SpawnSquare(tag, center + dir * 0.05f, dir * speed + inherit, color, sizePx, fadeOmega, gravity, drag);
                if (p != null) made++;
            }
            return made;
        }
    }
}
