using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// The isolation used by the UI tests must hide saved game data while a test runs and give it back afterwards.
    /// An outer isolation protects the machine's real data while this fixture plants a fake best score.
    /// </summary>
    public class PrefsIsolationTests
    {
        private readonly PrefsIsolation _outer = new PrefsIsolation();

        [SetUp]
        public void SetUp() { _outer.Begin(); }

        [TearDown]
        public void TearDown() { _outer.End(); }

        [Test]
        public void SavedScore_IsHiddenDuringTest_AndRestoredAfterwards()
        {
            PlayerPrefs.SetInt(SaveData.KeyBestScore, 248);
            PlayerPrefs.SetInt(SaveData.KeySoundOn, 0);
            var inner = new PrefsIsolation();
            inner.Begin();
            UiRoot root = null;
            try
            {
                Assert.IsFalse(PlayerPrefs.HasKey(SaveData.KeyBestScore), "saved score hidden while isolated");
                root = UiRoot.Build();
                Assert.AreEqual(UiStrings.Best(0), root.Menu.BestString, "menu starts from a clean save");
                Assert.AreEqual(UiStrings.SoundOn, root.Menu.SoundButton.LabelText, "sound preference hidden too");
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
                inner.End();
            }
            Assert.AreEqual(248, PlayerPrefs.GetInt(SaveData.KeyBestScore, -1), "saved score restored");
            Assert.AreEqual(0, PlayerPrefs.GetInt(SaveData.KeySoundOn, -1), "sound preference restored");
        }

        [Test]
        public void KeysThatWereNeverSaved_StayAbsentAfterwards()
        {
            var inner = new PrefsIsolation();
            inner.Begin();
            PlayerPrefs.SetInt(SaveData.KeyBestScore, 5); // a test run writing a score must not leak out
            inner.End();
            Assert.IsFalse(PlayerPrefs.HasKey(SaveData.KeyBestScore));
        }
    }
}
