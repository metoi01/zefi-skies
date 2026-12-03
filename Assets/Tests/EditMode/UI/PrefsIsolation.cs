using Bendrunner.Audio;
using Bendrunner.Core.Score;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Keeps tests independent of the machine they run on. UiRoot.Build creates a RunSession (and the pause view reads
    /// AudioLevels) from the real PlayerPrefs, so a developer who has played the game (best score, sound off, reduced
    /// motion) would otherwise see different results than a fresh checkout.
    /// Begin() points those readers at in-memory stores and pins the motion preference; End() puts back what was there.
    /// Nothing is ever written to or deleted from the real PlayerPrefs, so a crash, a skipped teardown or a second Unity
    /// process sharing the same registry cannot lose saved data. End() without Begin() does nothing.
    /// </summary>
    internal sealed class PrefsIsolation
    {
        private bool _active;
        private ISaveStore _previousSessionStore;

        public void Begin()
        {
            if (_active) return;
            _active = true;
            _previousSessionStore = Bendrunner.UI.RunSession.DefaultStore;
            Bendrunner.UI.RunSession.DefaultStore = new InMemorySaveStore();
            AudioLevels.UseStore(new InMemorySaveStore());
            MotionSettings.Set(false, persist: false);
        }

        public void End()
        {
            if (!_active) return;
            _active = false;
            Bendrunner.UI.RunSession.DefaultStore = _previousSessionStore;
            _previousSessionStore = null;
            AudioLevels.UseStore(null);
            MotionSettings.ResetCache();
        }
    }
}
