// Tarayicinin "hareketi azalt" tercihi (CSS prefers-reduced-motion). 1 = azalt, 0 = normal ya da bilinmiyor.
// C# tarafi: Bendrunner.MotionSettings.PlatformDefault (yalniz WebGL oynaticisinda cagrilir).
mergeInto(LibraryManager.library, {
  MotionPrefs_PrefersReducedMotion: function () {
    try {
      if (typeof window === 'undefined' || !window.matchMedia) return 0;
      return window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 1 : 0;
    } catch (e) {
      return 0;
    }
  }
});
