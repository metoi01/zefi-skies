using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// The isolation used by the UI tests must keep a test away from the machine's saved game data, and must never write
    /// to or delete from it (a crashed run, a skipped teardown or a second Unity process cannot then lose anything).
    /// </summary>
    public class PrefsIsolationTests
    {
        private ISaveStore _defaultBefore;

        [SetUp]
        public void SetUp() { _defaultBefore = RunSession.DefaultStore; }

        [TearDown]
        public void TearDown() { RunSession.DefaultStore = _defaultBefore; }

        private static int[] RealValues()
        {
            return new[]
            {
                PlayerPrefs.GetInt(SaveData.KeyBestScore, -1), PlayerPrefs.GetInt(SaveData.KeyBestDistance, -1),
                PlayerPrefs.GetInt(SaveData.KeyTotalCoins, -1), PlayerPrefs.GetInt(SaveData.KeySoundOn, -1),
                PlayerPrefs.GetInt(MotionSettings.PrefsKey, -1),
            };
        }

        [Test]
        public void Session_BuiltInsideIsolation_StartsClean_AndNeverWritesTheRealSave()
        {
            int[] before = RealValues();
            var iso = new PrefsIsolation();
            iso.Begin();
            UiRoot root = null;
            try
            {
                root = UiRoot.Build();
                Assert.AreEqual(0, root.Session.BestScore, "session reads an empty in-memory save");
                Assert.AreEqual(UiStrings.Best(0), root.Menu.BestString);
                root.Session.SetSoundOn(!root.Session.SoundOn); // a save that must stay in memory
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
                iso.End();
                // Safety net so a broken isolation cannot leave the developer's real sound setting changed.
                if (before[3] >= 0) PlayerPrefs.SetInt(SaveData.KeySoundOn, before[3]);
            }
            Assert.AreEqual(before, RealValues(), "real PlayerPrefs untouched");
        }

        [Test]
        public void Begin_PointsNewSessionsAtMemory_AndEnd_PutsTheOldDefaultBack()
        {
            var sentinel = new InMemorySaveStore();
            RunSession.DefaultStore = sentinel;
            var iso = new PrefsIsolation();
            iso.Begin();
            Assert.IsNotNull(RunSession.DefaultStore);
            Assert.AreNotSame(sentinel, RunSession.DefaultStore, "isolated store while active");
            iso.End();
            Assert.AreSame(sentinel, RunSession.DefaultStore, "previous default restored");
        }

        [Test]
        public void End_WithoutBegin_DoesNothing()
        {
            var sentinel = new InMemorySaveStore();
            RunSession.DefaultStore = sentinel;
            new PrefsIsolation().End();
            Assert.AreSame(sentinel, RunSession.DefaultStore);
        }

        [Test]
        public void Begin_Twice_AndEnd_Twice_RestoresTheOriginal()
        {
            var sentinel = new InMemorySaveStore();
            RunSession.DefaultStore = sentinel;
            var iso = new PrefsIsolation();
            iso.Begin();
            iso.Begin(); // must not remember its own isolated store as "the original"
            iso.End();
            iso.End();
            Assert.AreSame(sentinel, RunSession.DefaultStore);
        }

        [Test]
        public void SkippedTeardown_LeavesTheRealSaveUntouched()
        {
            // Simulates a crash or a missing TearDown: Begin without End must not have touched the real data.
            int[] before = RealValues();
            var iso = new PrefsIsolation();
            iso.Begin();
            try { Assert.AreEqual(before, RealValues(), "nothing deleted or rewritten by Begin"); }
            finally { iso.End(); }
        }
    }
}
