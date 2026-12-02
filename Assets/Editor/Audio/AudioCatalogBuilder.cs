using System.IO;
using Bendrunner.Audio;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// AudioCatalog'u kodla uretir ve kliplere baglar. Menu: Bendrunner/Audio/Build Catalog;
    /// batch: -executeMethod Bendrunner.EditorTools.AudioCatalogBuilder.Build. Eksik klip varsa hata firlatir.
    /// </summary>
    public static class AudioCatalogBuilder
    {
        public const string CatalogPath = "Assets/Audio/Resources/AudioCatalog.asset";
        private const string Music = "Assets/Audio/Music/";

        [MenuItem("Bendrunner/Audio/Build Catalog")]
        public static void Build()
        {
            AssetDatabase.Refresh();

            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CatalogPath);
            bool isNew = catalog == null;
            if (isNew) catalog = ScriptableObject.CreateInstance<AudioCatalog>();

            // SFX artik sentez (SfxSynth): eski klipler katalogda TUTULMAZ, boylece Resources uzerinden build'e girmezler.
            // Dosyalari (Assets/Audio/Sfx) yalniz editor onizleme araci okur.
            catalog.coin = null;
            catalog.gameOver = null;
            catalog.feverStart = null;
            catalog.feverEnd = null;
            catalog.newRecord = null;
            catalog.whoosh = null;
            catalog.powerUp = null;
            catalog.jump = null;
            catalog.click = null;
            catalog.music = Load(Music + "music_main.mp3");

            if (isNew) AssetDatabase.CreateAsset(catalog, CatalogPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("AudioCatalogBuilder: katalog hazir -> " + CatalogPath);
        }

        private static AudioClip Load(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) throw new FileNotFoundException("Ses klibi yuklenemedi: " + path);
            return clip;
        }
    }
}
