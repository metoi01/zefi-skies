using System;

namespace Bendrunner.Core.Input
{
    /// <summary>
    /// Girdi esiklerinin TEK yeri. Asagidaki sayilar "oneri"dir; yapimci ayarlar.
    /// </summary>
    public static class InputTuning
    {
        /// <summary>
        /// Oneri: kaydirma esigi ekran kisa kenarinin %4,5'i (eski %6). Akici his: kisa, hizli kaydirmalar
        /// kacirilmaz; 1080 px kisa kenarda ~49 px.
        /// </summary>
        public const float SwipeScreenRatio = 0.045f;

        /// <summary>
        /// Oneri: kucuk ekranda esigin alt siniri (piksel; eski 40). TapSlopPixels'tan (20) buyuk kalmali:
        /// aradaki bosluk dokunma/kaydirma karismasini onler (test: KaydirmaEsigi_DokunmaSapmasindanBuyuk).
        /// </summary>
        public const float SwipeMinPixels = 28f;

        /// <summary>Oneri: dokunus bu sureden (sn) kisa surerse Tap olabilir.</summary>
        public const double TapMaxSeconds = 0.25;

        /// <summary>Oneri: Tap icin baslangictan en cok bu kadar piksel uzaklasilabilir.</summary>
        public const float TapSlopPixels = 20f;

        /// <summary>
        /// Oneri: iki Tap arasi (ilk Tap'in birakilisindan ikincinin birakilisina) bu sureden (sn) kisaysa cift dokunma.
        /// Subway Surfers tarzi: depodaki guclendiriciyi etkinlestirir. Ilk Tap hic gecikmez (kosu icinde zaten islevsiz).
        /// </summary>
        public const double DoubleTapMaxGapSeconds = 0.30;

        /// <summary>
        /// Oneri: cift dokunmada ikinci Tap, ilkine en cok bu kadar piksel uzak olabilir (iki ayri parmak vurusu
        /// ayni noktaya denk gelmez; TapSlopPixels tek vurusun kendi kaymasi, bu iki vurus arasi).
        /// </summary>
        public const float DoubleTapSlopPixels = 80f;

        /// <summary>Niyet (gorsel on-yatis) bu kadar pikselden sonra baslar: dokunma titremesi egilme yapmaz.</summary>
        public const float IntentDeadPixels = 10f;

        /// <summary>Kaydirma esigi = max(SwipeMinPixels, kisa kenar * SwipeScreenRatio).</summary>
        public static float SwipeThreshold(float screenW, float screenH)
        {
            return Math.Max(SwipeMinPixels, Math.Min(screenW, screenH) * SwipeScreenRatio);
        }
    }
}
