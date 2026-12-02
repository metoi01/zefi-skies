using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// HISS A (ziplama / inis / egilme) efekt ayarlarinin TEK yeri. Sure ya da ease yok: parcaciklarin omru
    /// QuadPool'un sonum yayindan (fadeOmega) cikar, kamera ofsetleri yaydir.
    /// </summary>
    public static class VfxTuning
    {
        // --- Inis siddeti: dusus hizindan 0..1 ---
        /// <summary>Bu dusus hizinda (m/sn) inis siddeti 1 (normal ziplama ~6 m/sn: ~0,5; havadan egilme dalisi 18: 1).</summary>
        public const float LandRefSpeed = 12f;

        public static float LandIntensity01(float fallSpeed)
        {
            return Mathf.Clamp01(Mathf.Max(0f, fallSpeed) / LandRefSpeed);
        }

        // --- Kalkis tozu ---
        public const int TakeOffRing = 8;              // yerde halka
        public const int PowerTakeOffRing = 14;        // yuksek ziplamada daha buyuk halka
        public const float TakeOffRingSpeed = 3.2f;
        public const float PowerTakeOffRingSpeed = 5f;
        public const int TakeOffBits = 3;              // yukari firlayan minik kare

        // --- Inis tozu (siddetle orantili) ---
        public const int LandRingMin = 10;
        public const int LandRingExtra = 8;            // siddet 1'de +8
        public const float LandRingSpeedMin = 3.4f;
        public const float LandRingSpeedExtra = 3f;
        public const int LandBitsMax = 4;              // siddetle yukari sicrayan kirinti

        // --- Egilme ---

        // --- Artil goruntu (takla) ---
        public const int AfterimageMax = 4;            // ayni anda en cok
        public const float AfterimageStepDeg = 70f;    // her bu kadar takla donusunde bir artil
        public const float AfterimageMinSpeed = 300f;  // derece/sn: bunun altinda artil yok
        public const float AfterimageFade = 7.5f;      // rad/sn sonum (solma)
        public const float AfterimageBodyFrac = 0.55f; // govde capina gore kare boyu
        public const float AfterimageInherit = 1f;     // kosucunun ileri hizindan pay (yanina takilir, dikey iz birakir)

        // --- Kamera ---
        public const float SlideCrouch = 0.3f;         // m: egilmede kamera yayla asagi
        public const float LandDipMin = 0.04f;         // m: inis dikey durtusu (siddet 0)
        public const float LandDipMax = 0.14f;         // m: siddet 1
    }
}
