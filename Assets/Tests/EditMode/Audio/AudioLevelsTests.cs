using System;
using System.Linq;
using System.Reflection;
using Bendrunner.Audio;
using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Audio
{
    // Kaydirici seviyeleri (AudioLevels): kalicilik, kiskac, NaN reddi, olay. Yalniz InMemorySaveStore (gercek PlayerPrefs'e dokunmaz).
    public class AudioLevelsTests
    {
        private InMemorySaveStore _store;

        [SetUp]
        public void SetUp()
        {
            _store = new InMemorySaveStore();
            AudioLevels.UseStore(_store);
        }

        [TearDown]
        public void TearDown()
        {
            AudioLevels.UseStore(new InMemorySaveStore());
        }

        [Test]
        public void EmptyStore_GivesDefaults()
        {
            Assert.AreEqual(SaveData.DefaultMusicVolume, AudioLevels.Music, 1e-6f);
            Assert.AreEqual(SaveData.DefaultSfxVolume, AudioLevels.Sfx, 1e-6f);
        }

        // KIRILIR: kalicilik (SaveVolumes) kaldirilirsa yeniden aciliste deger kaybolur.
        [Test]
        public void Values_SurviveReopen()
        {
            AudioLevels.SetMusic(0.3f);
            AudioLevels.SetSfx(0.7f);

            AudioLevels.UseStore(_store);      // oyun kapanip acildi: ayni depodan yeniden yukle
            Assert.AreEqual(0.3f, AudioLevels.Music, 1e-6f);
            Assert.AreEqual(0.7f, AudioLevels.Sfx, 1e-6f);
        }

        [Test]
        public void Set_ClampsToUnitRange()
        {
            AudioLevels.SetMusic(1.7f);
            AudioLevels.SetSfx(-0.4f);
            Assert.AreEqual(1f, AudioLevels.Music, 1e-6f);
            Assert.AreEqual(0f, AudioLevels.Sfx, 1e-6f);
        }

        [Test]
        public void Set_RejectsNaNAndInfinity()
        {
            AudioLevels.SetMusic(0.4f);
            AudioLevels.SetMusic(float.NaN);
            AudioLevels.SetMusic(float.PositiveInfinity);
            Assert.AreEqual(0.4f, AudioLevels.Music, 1e-6f);
        }

        [Test]
        public void Set_WritesOnlyVolumeKeys_NeverTouchesRecords()
        {
            _store.SetInt(SaveData.KeyBestScore, 999);
            AudioLevels.UseStore(_store);
            AudioLevels.SetSfx(0.2f);
            Assert.AreEqual(999, _store.GetInt(SaveData.KeyBestScore, 0));
            Assert.AreEqual(20, _store.GetInt(SaveData.KeySfxVolume, -1), "yuzde olarak yazilir");
        }

        [Test]
        public void Changed_FiresOnRealChange_NotOnSameValueOrRejected()
        {
            int fired = 0;
            Action handler = () => fired++;
            AudioLevels.Changed += handler;
            try
            {
                AudioLevels.SetMusic(0.9f);
                Assert.AreEqual(1, fired);
                AudioLevels.SetMusic(0.9f);
                AudioLevels.SetMusic(float.NaN);
                Assert.AreEqual(1, fired, "ayni deger ve reddedilen girdi olay uretmez");
                AudioLevels.SetSfx(0.1f);
                Assert.AreEqual(2, fired);
            }
            finally
            {
                AudioLevels.Changed -= handler;
            }
        }

        [Test]
        public void RunSessionStyleSave_DoesNotOverwriteUserVolumes()
        {
            AudioLevels.SetMusic(0.2f);
            // RunSession'in kendi SaveData'si (ses seviyesini hic ayarlamaz) kosu sonunda Save eder
            var runSave = new SaveData(_store);
            runSave.Load();
            AudioLevels.SetMusic(0.8f);                  // sonra kullanici degistirir
            runSave.SubmitRun(100, 50, 3);               // bayat ornek Save()
            AudioLevels.UseStore(_store);
            Assert.AreEqual(0.8f, AudioLevels.Music, 1e-6f);
        }

        // Statik abonelik sizintisi: AudioLevels.Changed'a hic bir test/kod abonesi kalmamali.
        [Test]
        public void NoStaleSubscribers_AfterTests()
        {
            FieldInfo f = typeof(AudioLevels).GetField("Changed", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var d = f != null ? f.GetValue(null) as Delegate : null;
            Assert.AreEqual(0, d == null ? 0 : d.GetInvocationList().Count(x => x.Target is Bendrunner.Audio.AudioDirector));
        }
    }
}
