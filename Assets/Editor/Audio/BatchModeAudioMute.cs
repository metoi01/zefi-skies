using System;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Batch (komut satiri) editor koşularinda -- testler, ekran yakalama, derleme -- ses kartina cikis olmasin.
    /// Grafikli PlayMode koşulari muzik/coin/SFX'i gercek hoparlore basiyordu (Windows ses oturumu olcumu:
    /// Unity.exe -batchmode -runTests peak ~1,0). Yalniz ana cikis susturulur: AudioSource.volume/isPlaying/time ve
    /// klip verisi degismez, ses testleri ayni olcer. Oyuncu derlemeleri etkilenmez (Editor-only assembly).
    ///
    /// EditorUtility.audioMasterMute BILGISAYAR GENELI kalici bir editor tercihidir (Game gorunumundeki "Mute Audio"
    /// dugmesi; tum Unity surecleri ve projeler paylasir). Iki kural bundan dogar:
    /// 1) Her domain yuklemesinde susturulur ve cikis geri yazimi yeniden kaydedilir. PlayMode koşusu domain'i yeniden
    ///    yukler, olay abonelikleri silinir; "zaten susturulmus" diye atlayan eski surum geri yazimi kaybediyordu ve
    ///    tercih sonsuza dek acik kaliyordu (etkilesimli editor sessiz aciliyordu).
    /// 2) Etkilesimli editor, oturumun ilk yuklemesinde susturulmus ses bulursa acar (onceki batch koşusundan kalmis olabilir).
    /// </summary>
    [InitializeOnLoad]
    public static class BatchModeAudioMute
    {
        private const string InteractiveCheckedKey = "Bendrunner.AudioMuteChecked";

        static BatchModeAudioMute()
        {
            bool firstLoadOfSession = !SessionState.GetBool(InteractiveCheckedKey, false);
            SessionState.SetBool(InteractiveCheckedKey, true);
            Apply(Application.isBatchMode, firstLoadOfSession,
                () => EditorUtility.audioMasterMute,
                muted => EditorUtility.audioMasterMute = muted,
                onQuit =>
                {
                    EditorApplication.quitting += onQuit;
                });
        }

        /// <summary>
        /// Karar mantigi (test icin durum disaridan verilir). batch: sustur + cikista ac. Etkilesimli: oturumun ilk
        /// yuklemesinde susturulmus ses varsa ac; sonraki yuklemelerde dokunma (kullanici dugmeyle kapatmis olabilir).
        /// </summary>
        public static void Apply(bool isBatch, bool firstLoadOfSession, Func<bool> isMuted, Action<bool> setMuted,
            Action<Action> registerQuit)
        {
            if (isBatch)
            {
                setMuted(true);
                registerQuit(() => setMuted(false));
                return;
            }
            if (firstLoadOfSession && isMuted())
            {
                setMuted(false);
                Debug.Log("Bendrunner: editor sesi susturulmustu (onceki bir batch koşusundan kalma); acildi.");
            }
        }
    }
}
