using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>Parcacik etiketleri: sayim ve ReducedMotion testleri icin (bagimsiz bayrak degil, yalniz sayac).</summary>
    public static class VfxTag
    {
        public const int Coin = 0;
        public const int Dust = 1;
        public const int SpeedLine = 2;
        public const int NearMiss = 3;
        public const int Fever = 4;
        public const int LevelUp = 5;
        public const int Impact = 6;
        public const int PowerUp = 7;
        public const int Afterimage = 8;   // HISS A: takla artil goruntusu (en cok VfxTuning.AfterimageMax)
        public const int Count = 9;

        /// <summary>Ortam (surekli) etiketler: ReducedMotion'da hic uretilmez, havuz payinda sonda kalir.</summary>
        public static bool IsAmbient(int tag) { return tag == Dust || tag == SpeedLine || tag == Fever; }
    }

    /// <summary>Tek yerde toplanan saf hesaplar (sanat yonu bolum 2: ic piksel dili).</summary>
    public static class VfxMath
    {
        /// <summary>RT yoksa (editor, test) varsayilan ic yukseklik (PixelGrid.DefaultInternalHeight).</summary>
        public const int DefaultInternalHeight = 320;

        /// <summary>Bir ic pikselin verilen derinlikteki dunya boyu (m). Perspektifte derinlikle, ortografikte sabit.</summary>
        public static float PixelWorldSize(float depth, float fovDegrees, int internalHeight, bool orthographic = false, float orthoSize = 0f)
        {
            int h = Mathf.Max(2, internalHeight);
            if (orthographic) return 2f * Mathf.Max(0.0001f, orthoSize) / h;
            float d = Mathf.Max(0.01f, depth);
            return 2f * d * Mathf.Tan(Mathf.Deg2Rad * Mathf.Clamp(fovDegrees, 1f, 170f) * 0.5f) / h;
        }

        /// <summary>Hiz cizgisi uretim hizi (cizgi/sn): Speed01 esiginin altinda 0, ustunde yukselir.</summary>
        public static float SpeedLineRate(float speed01)
        {
            float s = Mathf.Clamp01(speed01);
            if (s <= SpeedLineThreshold) return 0f;
            float t = (s - SpeedLineThreshold) / (1f - SpeedLineThreshold);
            return SpeedLineMaxRate * t * Mathf.Sqrt(t);
        }

        public const float SpeedLineThreshold = 0.1f;
        public const float SpeedLineMaxRate = 36f;

        /// <summary>Fever izi esigi (Fever01 bunun ustunde iken iz birakir).</summary>
        public const float FeverThreshold = 0.5f;
    }

    /// <summary>
    /// Mesafe tabanli faz birikimi (zamanlayici DEGIL): kat edilen yol adim boyuna bolunur, tam adimlar sayilir,
    /// kalan bir sonraki kareye tasinir. Adim sikligi = hiz / adim boyu.
    /// </summary>
    public struct StridePhase
    {
        public float Phase;

        /// <summary>distance (m) ilerleyince kac adim tamamlandi (0 ya da daha fazla).</summary>
        public int Advance(float distance, float stride)
        {
            if (!(distance > 0f) || !(stride > 0f)) return 0;
            Phase += distance / stride;
            int n = (int)Phase;
            Phase -= n;
            return n;
        }

        public void Reset() { Phase = 0f; }
    }

    /// <summary>Tohumlu xorshift32 (UnityEngine.Random'a baglanmaz: deterministik, GC yok).</summary>
    public struct VfxRng
    {
        private uint _s;

        public VfxRng(int seed)
        {
            unchecked { _s = (uint)seed * 2654435761u + 0x9E3779B9u; }
            if (_s == 0u) _s = 0x6D2B79F5u;
            Next01();
            Next01();
        }

        /// <summary>[0, 1)</summary>
        public float Next01()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return (_s & 0xFFFFFFu) / 16777216f;
        }

        public float Range(float min, float max) { return min + (max - min) * Next01(); }

        public float Signed() { return Next01() * 2f - 1f; }
    }
}
