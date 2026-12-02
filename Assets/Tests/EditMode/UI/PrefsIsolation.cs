using System.Collections.Generic;
using Bendrunner.Core.Score;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Keeps tests independent of the machine they run on. UiRoot.Build creates a RunSession that reads the real
    /// PlayerPrefs, so a developer who has played the game (best score, sound off, reduced motion) would otherwise see
    /// different results than a fresh checkout. Begin() remembers the game's saved keys and clears them; End() puts the
    /// remembered values back, so the saved data is only borrowed for the duration of a test, never lost.
    /// </summary>
    internal sealed class PrefsIsolation
    {
        private static readonly string[] Keys =
        {
            SaveData.KeyBestScore, SaveData.KeyBestDistance, SaveData.KeyTotalCoins, SaveData.KeySoundOn,
            SaveData.KeySchemaVersion, SaveData.KeyMusicVolume, SaveData.KeySfxVolume, MotionSettings.PrefsKey,
        };

        private readonly Dictionary<string, int> _saved = new Dictionary<string, int>();

        public void Begin()
        {
            _saved.Clear();
            foreach (string key in Keys)
            {
                if (PlayerPrefs.HasKey(key)) _saved[key] = PlayerPrefs.GetInt(key);
                PlayerPrefs.DeleteKey(key);
            }
            MotionSettings.ResetCache();
        }

        public void End()
        {
            foreach (string key in Keys)
            {
                int value;
                if (_saved.TryGetValue(key, out value)) PlayerPrefs.SetInt(key, value);
                else PlayerPrefs.DeleteKey(key);
            }
            _saved.Clear();
            PlayerPrefs.Save();
            MotionSettings.ResetCache();
        }
    }
}
