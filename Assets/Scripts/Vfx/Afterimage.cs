using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Takla artil goruntuleri: takla donerken her AfterimageStepDeg donuste govde merkezinde Pufo renginde bir kare
    /// (VfxTag.Afterimage) birakir; kare kosucunun ileri hizini alir, dikeyde yerinde kalir (yukselirken altta iz),
    /// sonum yayiyla kuculerek soner. Ayni anda en cok AfterimageMax; kareler QuadPool'dan (yeni nesne yok).
    /// Faz donus acisindan ilerler (zamanlayici yok). ReducedMotion'da VfxDirector hic cagirmaz.
    /// </summary>
    public sealed class Afterimage
    {
        private readonly VfxContext _ctx;
        private float _phaseDeg;
        private int _index;

        public Afterimage(VfxContext ctx) { _ctx = ctx; }

        /// <summary>
        /// center: govde merkezi (dunya), flipSpeed: takla acisal hizi (derece/sn), bodyWorld: govde capi (m).
        /// Uretilen kare sayisi.
        /// </summary>
        public int Tick(Vector3 center, float flipSpeed, float bodyWorld, float worldSpeed, float dt)
        {
            float w = Mathf.Abs(flipSpeed);
            if (w < VfxTuning.AfterimageMinSpeed || !(dt > 0f)) { _phaseDeg = 0f; _index = 0; return 0; }
            _phaseDeg += w * dt;
            int made = 0;
            while (_phaseDeg >= VfxTuning.AfterimageStepDeg)
            {
                _phaseDeg -= VfxTuning.AfterimageStepDeg;
                if (_ctx.Pool.ActiveOfTag(VfxTag.Afterimage) >= VfxTuning.AfterimageMax) continue;
                float px = PixelSize(center);
                float sizePx = Mathf.Max(4f, Mathf.Round(bodyWorld * VfxTuning.AfterimageBodyFrac / px));
                // Giderek solan: her yeni artil Pufo renginden goebek kremine biraz daha yaklasir
                Color32 c = Color32.Lerp(Palette.PufoBody, Palette.PufoBelly, 0.25f + 0.15f * (_index % 4));
                _index++;
                var v = new Vector3(0f, 0f, worldSpeed * VfxTuning.AfterimageInherit);
                if (_ctx.Pool.SpawnSquare(VfxTag.Afterimage, center, v, c, sizePx, VfxTuning.AfterimageFade, 0f, 0f) != null) made++;
            }
            return made;
        }

        public void Reset() { _phaseDeg = 0f; _index = 0; }

        private float PixelSize(Vector3 pos)
        {
            Camera cam = _ctx.Cam;
            if (cam == null) return 0.02f;
            float depth = Vector3.Dot(pos - cam.transform.position, cam.transform.forward);
            int h = cam.targetTexture != null ? cam.targetTexture.height : VfxMath.DefaultInternalHeight;
            return Mathf.Max(1e-4f, VfxMath.PixelWorldSize(depth, cam.fieldOfView, h, cam.orthographic, cam.orthographicSize));
        }
    }
}
