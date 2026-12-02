using System;
using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    // Yalniz InMemorySaveStore kullanilir: gercek PlayerPrefs verisine dokunulmaz.
    public class SaveDataTests
    {
        private InMemorySaveStore _store;
        private SaveData _save;

        [SetUp]
        public void SetUp()
        {
            _store = new InMemorySaveStore();
            _save = new SaveData(_store);
            _save.Load();
        }

        private SaveData Reopen()
        {
            var reopened = new SaveData(_store); // oyun kapanip acildi
            reopened.Load();
            return reopened;
        }

        // KIRILIR: anahtar adlari degisirse (eski kayitlar kaybolur).
        [Test]
        public void Keys_AreStable()
        {
            Assert.AreEqual("bendrunner.v1.bestScore", SaveData.KeyBestScore);
            Assert.AreEqual("bendrunner.v1.bestDistance", SaveData.KeyBestDistance);
            Assert.AreEqual("bendrunner.v1.totalCoins", SaveData.KeyTotalCoins);
            Assert.AreEqual("bendrunner.v1.soundOn", SaveData.KeySoundOn);
            Assert.AreEqual("bendrunner.v1.schemaVersion", SaveData.KeySchemaVersion);
        }

        // KIRILIR: bos depoda varsayilanlar bozulursa (ses acik, sifir kayit).
        [Test]
        public void EmptyStore_LoadsDefaults()
        {
            Assert.AreEqual(0, _save.BestScore);
            Assert.AreEqual(0, _save.BestDistance);
            Assert.AreEqual(0, _save.TotalCoins);
            Assert.IsTrue(_save.SoundOn);
            Assert.AreEqual(0, _save.SchemaVersion);
        }

        // KIRILIR: SubmitRun yazmazsa ya da Load okumazsa (yeniden aciliste kayip).
        [Test]
        public void SubmitRun_PersistsAcrossReload()
        {
            _save.SubmitRun(1234.9, 321.7, 12);

            var reopened = Reopen();
            Assert.AreEqual(1234, reopened.BestScore, "asagi yuvarlanir");
            Assert.AreEqual(321, reopened.BestDistance);
            Assert.AreEqual(12, reopened.TotalCoins);
            Assert.AreEqual(ScoreTuning.SaveSchemaVersion, reopened.SchemaVersion);
            Assert.Greater(_store.SaveCount, 0, "depo flush edilmeli");
        }

        // KIRILIR: rekor karsilastirmasi bozulursa; rekor yalniz kiran turda ve yalniz bir kez bildirilir.
        [Test]
        public void NewBest_ReportedOnlyOnce()
        {
            RunResult first = _save.SubmitRun(100, 50, 0);
            Assert.IsTrue(first.NewBestScore);
            Assert.IsTrue(first.NewBestDistance);

            RunResult same = _save.SubmitRun(100, 50, 0); // esitlik rekor degil
            Assert.IsFalse(same.NewBestScore);
            Assert.IsFalse(same.NewBestDistance);

            RunResult lower = _save.SubmitRun(40, 20, 0);
            Assert.IsFalse(lower.NewBestScore);
            Assert.AreEqual(100, _save.BestScore, "rekor dusmemeli");

            RunResult higher = _save.SubmitRun(101, 10, 0);
            Assert.IsTrue(higher.NewBestScore);
            Assert.IsFalse(higher.NewBestDistance, "skor ve mesafe rekoru ayri");
            Assert.AreEqual(50, _save.BestDistance);
        }

        // KIRILIR: toplam coin birikmez de her turda ustune yazilirsa.
        [Test]
        public void TotalCoins_Accumulate()
        {
            _save.SubmitRun(10, 1, 5);
            RunResult result = _save.SubmitRun(5, 1, 7);
            Assert.AreEqual(12, result.TotalCoins);
            Assert.AreEqual(12, Reopen().TotalCoins);
        }

        // KIRILIR: toplam coin tasarsa negatife donerse (int.MaxValue'da doymali).
        [Test]
        public void TotalCoins_SaturatesAtIntMax()
        {
            _save.SubmitRun(0, 0, int.MaxValue);
            RunResult result = _save.SubmitRun(0, 0, 10);
            Assert.AreEqual(int.MaxValue, result.TotalCoins);
        }

        // KIRILIR: negatif/NaN/sonsuz girdi kabul edilirse (kayit bozulur ya da rekor sisirilir).
        [Test]
        public void InvalidInput_IsRejected_AndChangesNothing()
        {
            _save.SubmitRun(100, 50, 5);
            int saves = _store.SaveCount;

            RunResult[] rejected =
            {
                _save.SubmitRun(-1, 10, 1),
                _save.SubmitRun(double.NaN, 10, 1),
                _save.SubmitRun(10, double.NaN, 1),
                _save.SubmitRun(double.PositiveInfinity, 10, 1),
                _save.SubmitRun(10, double.PositiveInfinity, 1),
                _save.SubmitRun(10, -5, 1),
                _save.SubmitRun(10, 10, -1),
            };

            foreach (RunResult r in rejected)
            {
                Assert.IsFalse(r.Accepted);
                Assert.IsFalse(r.NewBestScore);
                Assert.IsFalse(r.NewBestDistance);
            }
            Assert.AreEqual(100, _save.BestScore);
            Assert.AreEqual(50, _save.BestDistance);
            Assert.AreEqual(5, _save.TotalCoins);
            Assert.AreEqual(saves, _store.SaveCount, "reddedilen girdi yazmamali");
        }

        // KIRILIR: gecerli kosu Accepted=true donmezse.
        [Test]
        public void ValidInput_IsAccepted()
        {
            Assert.IsTrue(_save.SubmitRun(0, 0, 0).Accepted);
        }

        // KIRILIR: ses tercihi kaydedilmez/okunmazsa.
        [Test]
        public void SoundPreference_Persists()
        {
            _save.SoundOn = false;
            _save.Save();
            Assert.IsFalse(Reopen().SoundOn);

            _save.SoundOn = true;
            _save.Save();
            Assert.IsTrue(Reopen().SoundOn);
        }

        // KIRILIR: bozuk (negatif) depo degeri Load'da temizlenmezse.
        [Test]
        public void CorruptNegativeStoreValues_AreClampedOnLoad()
        {
            _store.SetInt(SaveData.KeyBestScore, -50);
            _store.SetInt(SaveData.KeyBestDistance, -1);
            _store.SetInt(SaveData.KeyTotalCoins, -9);

            var reopened = Reopen();
            Assert.AreEqual(0, reopened.BestScore);
            Assert.AreEqual(0, reopened.BestDistance);
            Assert.AreEqual(0, reopened.TotalCoins);
        }

        // ---- Ses seviyeleri (muzik / SFX) ----

        // KIRILIR: anahtar adlari degisirse (kayitli seviyeler kaybolur).
        [Test]
        public void VolumeKeys_AreStable()
        {
            Assert.AreEqual("bendrunner.v1.musicVolume", SaveData.KeyMusicVolume);
            Assert.AreEqual("bendrunner.v1.sfxVolume", SaveData.KeySfxVolume);
        }

        [Test]
        public void EmptyStore_LoadsDefaultVolumes()
        {
            Assert.AreEqual(SaveData.DefaultMusicVolume, _save.MusicVolume, 1e-6f);
            Assert.AreEqual(SaveData.DefaultSfxVolume, _save.SfxVolume, 1e-6f);
            Assert.AreEqual(0.5f, SaveData.DefaultMusicVolume, 1e-6f);
            Assert.AreEqual(1f, SaveData.DefaultSfxVolume, 1e-6f);
        }

        // KIRILIR: Save ayarlanan seviyeyi yazmazsa ya da Load okumazsa.
        [Test]
        public void Volumes_PersistAcrossReload_ViaSave()
        {
            _save.MusicVolume = 0.3f;
            _save.SfxVolume = 0.8f;
            _save.Save();

            var reopened = Reopen();
            Assert.AreEqual(0.3f, reopened.MusicVolume, 1e-6f);
            Assert.AreEqual(0.8f, reopened.SfxVolume, 1e-6f);
        }

        [Test]
        public void Volumes_PersistAcrossReload_ViaSaveVolumes()
        {
            _save.MusicVolume = 0f;
            _save.SfxVolume = 0.1f;
            _save.SaveVolumes();

            var reopened = Reopen();
            Assert.AreEqual(0f, reopened.MusicVolume, 1e-6f);
            Assert.AreEqual(0.1f, reopened.SfxVolume, 1e-6f);
            Assert.AreEqual(0, _store.GetInt(SaveData.KeyMusicVolume, -1), "yuzde tam sayi");
            Assert.AreEqual(10, _store.GetInt(SaveData.KeySfxVolume, -1));
        }

        [Test]
        public void SaveVolumes_DoesNotWriteRecords()
        {
            _store.SetInt(SaveData.KeyBestScore, 777);
            _save.SfxVolume = 0.4f;
            _save.SaveVolumes();
            Assert.AreEqual(777, _store.GetInt(SaveData.KeyBestScore, 0));
            Assert.AreEqual(-1, _store.GetInt(SaveData.KeySchemaVersion, -1), "yalniz seviye anahtarlari yazildi");
        }

        [Test]
        public void VolumeSetters_ClampToUnitRange()
        {
            _save.MusicVolume = 3f;
            _save.SfxVolume = -2f;
            Assert.AreEqual(1f, _save.MusicVolume, 1e-6f);
            Assert.AreEqual(0f, _save.SfxVolume, 1e-6f);
        }

        [Test]
        public void VolumeSetters_RejectNaNAndInfinity_KeepPreviousValue()
        {
            _save.MusicVolume = 0.6f;
            _save.MusicVolume = float.NaN;
            _save.MusicVolume = float.PositiveInfinity;
            _save.MusicVolume = float.NegativeInfinity;
            Assert.AreEqual(0.6f, _save.MusicVolume, 1e-6f);

            _save.SfxVolume = float.NaN;
            Assert.AreEqual(SaveData.DefaultSfxVolume, _save.SfxVolume, 1e-6f);
        }

        [Test]
        public void CorruptVolumeStoreValues_AreClampedOnLoad()
        {
            _store.SetInt(SaveData.KeyMusicVolume, -40);
            _store.SetInt(SaveData.KeySfxVolume, 9999);

            var reopened = Reopen();
            Assert.AreEqual(0f, reopened.MusicVolume, 1e-6f);
            Assert.AreEqual(1f, reopened.SfxVolume, 1e-6f);
        }

        // KIRILIR: Save() ses anahtarlarini kosulsuz yazarsa (RunSession'in bayat ornegi her kosu sonunda kullanicinin
        // kayitli seviyesini varsayilanla ezer).
        [Test]
        public void Save_DoesNotOverwriteVolumes_ThisInstanceNeverSet()
        {
            var other = new SaveData(_store);       // ayarlar menusu
            other.Load();
            other.MusicVolume = 0.2f;
            other.SaveVolumes();

            _save.SubmitRun(10, 5, 1);               // bu ornek seviyeye hic dokunmadi (RunSession gibi)

            Assert.AreEqual(0.2f, Reopen().MusicVolume, 1e-6f);
        }

        [Test]
        public void Save_WritesVolumeThatWasExplicitlySet()
        {
            _save.SfxVolume = 0.5f;
            _save.SubmitRun(10, 5, 1);               // Save() cagirir
            Assert.AreEqual(0.5f, Reopen().SfxVolume, 1e-6f);
        }

        [Test]
        public void ExistingKeyNames_AreUnchanged()
        {
            Assert.AreEqual("bendrunner.v1.bestScore", SaveData.KeyBestScore);
            Assert.AreEqual("bendrunner.v1.soundOn", SaveData.KeySoundOn);
            Assert.AreEqual("bendrunner.v1.schemaVersion", SaveData.KeySchemaVersion);
        }

        // KIRILIR: depo null kabul edilirse.
        [Test]
        public void Constructor_RejectsNullStore()
        {
            Assert.Throws<ArgumentNullException>(() => new SaveData(null));
        }
    }
}
