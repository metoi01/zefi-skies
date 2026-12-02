using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Bendrunner
{
    /// <summary>
    /// "Hareketi azalt" tercihinin TEK kaynagi. Kayit: PlayerPrefs "bendrunner.v1.reducedMotion" (1/0).
    /// Kayit yoksa varsayilan: WebGL oynaticisinda tarayicinin prefers-reduced-motion degeri
    /// (Plugins/WebGL/MotionPrefs.jslib), diger her yerde (editor dahil) false.
    /// Bilesenler bu degeri her karede okur (GameWiring/MenuWiring baglar); olay yok, sizinti yok.
    /// </summary>
    public static class MotionSettings
    {
        public const string PrefsKey = "bendrunner.v1.reducedMotion";

        private static bool? _cached;

        public static bool ReducedMotion
        {
            get
            {
                if (!_cached.HasValue) _cached = Load();
                return _cached.Value;
            }
        }

        /// <summary>Tercihi degistirir. persist=false: yalniz bu oturumda (testler kalici kayda dokunmaz).</summary>
        public static void Set(bool reduced, bool persist = true)
        {
            _cached = reduced;
            if (!persist) return;
            PlayerPrefs.SetInt(PrefsKey, reduced ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Onbellegi bosaltir: sonraki okuma kayittan/platformdan yeniden yapilir.</summary>
        public static void ResetCache()
        {
            _cached = null;
        }

        private static bool Load()
        {
            if (PlayerPrefs.HasKey(PrefsKey)) return PlayerPrefs.GetInt(PrefsKey) != 0;
            return PlatformDefault();
        }

        public static bool PlatformDefault()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try { return MotionPrefs_PrefersReducedMotion() != 0; }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int MotionPrefs_PrefersReducedMotion();
#endif
    }
}
