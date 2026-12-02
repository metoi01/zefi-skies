using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Batch (komut satiri) editor koşularinda -- testler, ekran yakalama, derleme -- ses kartina cikis olmasin.
    /// Grafikli PlayMode koşulari muzik/coin/SFX'i gercek hoparlore basiyordu (Windows ses oturumu olcumu:
    /// Unity.exe -batchmode -runTests peak ~1,0). Yalniz ana cikis susturulur: AudioSource.volume/isPlaying/time ve
    /// klip verisi degismez, ses testleri ayni olcer. Etkilesimli editor ve oyuncu derlemeleri etkilenmez
    /// (Editor-only assembly). Cikista onceki deger geri yazilir.
    /// </summary>
    [InitializeOnLoad]
    public static class BatchModeAudioMute
    {
        static BatchModeAudioMute()
        {
            if (!Application.isBatchMode || EditorUtility.audioMasterMute) return;
            EditorUtility.audioMasterMute = true;
            EditorApplication.quitting += () => EditorUtility.audioMasterMute = false;
        }
    }
}
