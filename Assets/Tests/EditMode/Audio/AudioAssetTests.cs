using System;
using System.IO;
using System.Linq;
using Bendrunner.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.Tests.Audio
{
    // Katalog ve ice aktarma ayarlari. Katalog: Bendrunner.EditorTools.AudioCatalogBuilder.Build ile uretilir.
    public class AudioAssetTests
    {
        private const string CatalogPath = "Assets/Audio/Resources/AudioCatalog.asset";

        private static AudioCatalog LoadCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CatalogPath);
            Assert.IsNotNull(catalog, "Katalog yuklenemedi: " + CatalogPath);
            return catalog;
        }

        [Test]
        public void Catalog_LoadsFromAssetDatabase_AndFromResourcesFallback()
        {
            LoadCatalog();
            Assert.IsNotNull(Resources.Load<AudioCatalog>("AudioCatalog"), "Resources yedegi");
        }

        // Her SfxId'nin sesi sentezden gelir (coin: CoinSynth); katalog eski SFX kliplerine BAGLI DEGIL (Resources uzerinden
        // build'e girmesinler). KIRILIR: katalog yeniden eski kliplere baglanirsa.
        [TestCaseSource(nameof(AllSfxIds))]
        public void EverySfxId_HasASynthClip_AndCatalogHoldsNoOldClip(SfxId id)
        {
            Assert.IsNull(LoadCatalog().GetClip(id), id + ": katalog eski klibe bagli (build'e girer)");
            if (id == SfxId.Coin) Assert.Greater(CoinSynth.RenderStep(0).Length, 0);
            else Assert.Greater(SfxSynth.Render(Bendrunner.Audio.AudioDirector.SynthClipFor(id)).Length, 0, id + " sentez klibi bos");
        }

        // Katalog bagimliliklari: muzik disinda ses dosyasi yok (build boyutu: eski SFX ~2,9 MB kaynak).
        [Test]
        public void Catalog_DependsOnlyOnMusic()
        {
            string[] deps = AssetDatabase.GetDependencies(CatalogPath, true)
                .Where(d => d.EndsWith(".wav") || d.EndsWith(".ogg") || d.EndsWith(".mp3")).ToArray();
            CollectionAssert.AreEqual(new[] { "Assets/Audio/Music/music_main.mp3" }, deps);
        }

        private static SfxId[] AllSfxIds() => (SfxId[])Enum.GetValues(typeof(SfxId));

        [Test]
        public void Music_IsAtLeastThirtySeconds()
        {
            AudioClip music = LoadCatalog().music;
            Assert.IsNotNull(music);
            Assert.GreaterOrEqual(music.length, 30f);
        }

        [Test]
        public void SfxImportSettings_AreMono_DecompressOnLoad_Vorbis()
        {
            string[] sfx = Directory.GetFiles("Assets/Audio/Sfx")
                .Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToArray();
            Assert.IsNotEmpty(sfx);
            foreach (string path in sfx)
            {
                var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(imp.forceToMono, path + " forceToMono");
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, imp.defaultSampleSettings.loadType, path);
                Assert.AreEqual(AudioCompressionFormat.Vorbis, imp.defaultSampleSettings.compressionFormat, path);
                Assert.AreEqual(0.5f, imp.defaultSampleSettings.quality, 1e-3f, path);
            }
        }

        [Test]
        public void MusicImportSettings_AreStereo_CompressedInMemory_LoadInBackground()
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath("Assets/Audio/Music/music_main.mp3");
            Assert.IsFalse(imp.forceToMono);
            Assert.IsTrue(imp.loadInBackground);
            Assert.AreEqual(AudioClipLoadType.CompressedInMemory, imp.defaultSampleSettings.loadType);
        }
    }
}
