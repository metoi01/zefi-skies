using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Assets/Audio altindaki klipler icin deterministik ice aktarma ayarlari (elle .meta duzenlenmez).
    /// SFX: mono, Vorbis kalite 0.5, DecompressOnLoad (kisa, gecikmesiz).
    /// Muzik: stereo, Vorbis kalite 0.5, CompressedInMemory + arka planda yukleme.
    /// WebGL notu: tarayici ilk kullanici hareketine dek sesi engeller (AudioDirector.Unlock);
    /// iOS Safari'de cihazin sessiz modu Web Audio'yu da susturur, kodla asilamaz (kullaniciya "sessiz modu kapat" notu).
    /// </summary>
    public sealed class AudioImportSettings : AssetPostprocessor
    {
        public const string Root = "Assets/Audio/";
        public const string MusicRoot = "Assets/Audio/Music/";
        public const float VorbisQuality = 0.5f;

        // Kural degisince tum klipler yeniden ice aktarilir.
        public override uint GetVersion() => 1;

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (AudioImporter)assetImporter;
            Apply(importer, assetPath.StartsWith(MusicRoot));
        }

        public static void Apply(AudioImporter importer, bool music)
        {
            var settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = VorbisQuality;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            settings.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            importer.defaultSampleSettings = settings;

            importer.forceToMono = !music;
            importer.loadInBackground = music;
            importer.ambisonic = false;
        }
    }
}
