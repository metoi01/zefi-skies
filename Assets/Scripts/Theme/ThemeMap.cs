using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Mesafe -> tema eslemesi (saf). "Iz" (track) surekli bir sayidir: tam kismi gidilen temanin sirasi
    /// (dongusuz), kesir kismi siradakine karisim. Her MetersPerTheme metrede bir tema; temanin son
    /// TransitionMeters metresinde karisim 0 -> 1 dogrusal ilerler. Ilk tur Sabah (0), sondan sonra basa.
    /// </summary>
    public static class ThemeMap
    {
        public static float Track(float distance)
        {
            return Track(distance, ThemeTuning.MetersPerTheme, ThemeTuning.TransitionMeters);
        }

        public static float Track(float distance, float metersPerTheme, float transitionMeters)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance) || distance <= 0f) return 0f;
            float k = Mathf.Floor(distance / metersPerTheme);
            float p = distance - k * metersPerTheme;
            float t = transitionMeters > 0f
                ? Mathf.Clamp01((p - (metersPerTheme - transitionMeters)) / transitionMeters)
                : 0f;
            return k + t;
        }

        /// <summary>Izden (from, to, karisim): from = floor(iz), to = from + 1, dongusel indeksler.</summary>
        public static void Resolve(float track, out int from, out int to, out float blend)
        {
            if (float.IsNaN(track) || track < 0f) track = 0f;
            float k = Mathf.Floor(track);
            blend = track - k;
            from = Wrap((int)k);
            to = Wrap((int)k + 1);
        }

        /// <summary>
        /// Yoneldigi tema: karisim baslar baslamaz siradaki tema sayilir (ceil). Ses/efekt tetigi ve
        /// ReducedMotion'in tek adimlik hedefi budur.
        /// </summary>
        public static int TargetIndex(float track)
        {
            if (float.IsNaN(track) || track < 0f) return 0;
            return Wrap(Mathf.CeilToInt(track));
        }

        public static int Wrap(int index)
        {
            int n = ThemeData.Count;
            return ((index % n) + n) % n;
        }
    }
}
