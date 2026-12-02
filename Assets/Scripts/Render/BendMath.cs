using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Render
{
    /// <summary>
    /// Yol kivrimi ayarlari (sanat yonu belgesi bolum 5, "Bend kurali").
    /// Degerler kirpma uzayi katsayisidir: ofset = katsayi x uzaklik^2 (CurvedCode.cginc).
    /// Ekranda NDC kaymasi yaklasik katsayi x uzaklik; 60 birim uzakta 0,004 -> 0,24 NDC.
    /// </summary>
    public static class BendTuning
    {
        /// <summary>
        /// Durgun/yavas dikey egrilme. Oneri 0,0012 (Level.unity'deki WorldCurver 0,004 kullaniyordu;
        /// 180x320 test karesinde 0,0034 bile yolu ekranin ortasinda tepe gibi kesiyordu).
        /// Kamera acisina bagli; oyun kamerasiyla yeniden bakilmali.
        /// Oyun kamerasinda (5 m yukarida 5 m yukarida, 8 m geride, ~7 derece asagi): 0,0012 yolu ~20 m'de tepe gibi
        /// kesiyordu; 0,0005 ile yol ufka kadar uzanir, kivrim hissini yana kivrim (LateralMax) tasir.
        /// </summary>
        public const float VerticalBase = 0.0005f;

        /// <summary>Tam hizda (Speed01 = 1) eklenen dikey egrilme: 0,0007 (tavan 0,0012; Fever'da ~0,0019).</summary>
        public const float VerticalPerSpeed = 0.0007f;

        /// <summary>
        /// Yana kivrim katsayisinin MUTLAK tavani (Fever dahil): 0,0055 (0,008 uzak yolu ~60 m'de kadrajdan atiyordu); 40 m'de
        /// ~0,22 NDC. Yol-renkli: LateralTarget sonucu buraya kirpilir (mide bulandirmasin).
        /// </summary>
        public const float LateralMax = 0.0055f;

        /// <summary>
        /// Lateral = +-1 iken (Fever yok) yana kivrim katsayisi. Yol-renkli: eski 0,0055 rastgele hedefle "amacsiz sallanma"
        /// gibi duruyordu; 0,0034 yolu ufka kadar duz gosterdi (ekran goruntusunde). 0,0045: S tepesinde 40 m'de
        /// ~0,18 NDC; Fever'da LateralMax'a (0,0055) kirpilir.
        /// </summary>
        public const float LateralNormal = 0.0045f;

        /// <summary>Fever'da hedef carpani (tasarim: x1,6). Fever01 ile 1..1,6 arasi karisir.</summary>
        public const float FeverMultiplier = 1.6f;
    }

    /// <summary>Saf kivrim hedefi hesabi.</summary>
    public static class BendMath
    {
        public static float FeverScale(float fever01)
        {
            return Mathf.Lerp(1f, BendTuning.FeverMultiplier, Mathf.Clamp01(fever01));
        }

        /// <summary>Dikey hedef = (taban + k x Speed01) x Fever; ReducedMotion'da sabit taban.</summary>
        public static float VerticalTarget(float speed01, float fever01, bool reducedMotion)
        {
            if (reducedMotion) return BendTuning.VerticalBase;
            float v = BendTuning.VerticalBase + BendTuning.VerticalPerSpeed * Mathf.Clamp01(speed01);
            return v * FeverScale(fever01);
        }

        /// <summary>Yana hedef = lateral(-1..1) x LateralNormal x Fever, +-LateralMax'a kirpilir; ReducedMotion'da 0.</summary>
        public static float LateralTarget(float lateral01, float fever01, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            float x = Mathf.Clamp(lateral01, -1f, 1f) * BendTuning.LateralNormal * FeverScale(fever01);
            return Mathf.Clamp(x, -BendTuning.LateralMax, BendTuning.LateralMax);
        }
    }

    /// <summary>
    /// Dikey kivrimi SoftSlowHeavy yayiyla (kutle 3, sertlik 224, sonumleme 45; asmasiz, ~0,5 sn), yana kivrimi
    /// LateralSpring ile ("massive, very lazy": ~0,76 Hz, zeta 1,12, ~1,5 sn; tepe hiz adimin 1,63 kati / sn) tasir.
    /// ReducedMotion'da hareket yok: degerler aninda sabitlenir (yana 0).
    /// </summary>
    public sealed class BendSimulator
    {
        /// <summary>
        /// Yana kivrim yayi, Feel.words("massive, very lazy"): kutle 4,5, sertlik 102,87, sonumleme 48,2.
        /// 0,76 Hz: viraj "agir bir gemi gibi" yavas doner; zeta 1,12: asmasiz suzulur (S'nin sonunda geri tepme yok);
        /// kutle 4,5: hedef ada dengesiyle aniden degisse de deger hizlanmadan once gecikir (bas donmesin). Eski
        /// SoftSlowHeavy (1,37 Hz) ile rastgele +-1 hedef, uzak yolu 0,5 sn'de bir yandan obur yana savuruyordu.
        /// </summary>
        public static Spring CreateLateralSpring()
        {
            return SpringPresets.Create(SpringPreset.MassiveVeryLazy, 0f);
        }

        private readonly Spring _vertical = SpringPresets.Create(SpringPreset.SoftSlowHeavy, BendTuning.VerticalBase);
        private readonly Spring _lateral = CreateLateralSpring();

        public float Speed01;
        public float Fever01;
        public bool ReducedMotion;
        public float Lateral { get; private set; }

        public float CurveStrength => _vertical.Value;
        public float CurveX => _lateral.Value;

        public void SetLateralTarget(float lateral)
        {
            Lateral = Mathf.Clamp(lateral, -1f, 1f);
        }

        public void Step(float dt)
        {
            float v = BendMath.VerticalTarget(Speed01, Fever01, ReducedMotion);
            float x = BendMath.LateralTarget(Lateral, Fever01, ReducedMotion);
            if (ReducedMotion)
            {
                _vertical.Snap(v);
                _lateral.Snap(x);
                return;
            }
            _vertical.Step(v, dt);
            _lateral.Step(x, dt);
        }
    }
}
