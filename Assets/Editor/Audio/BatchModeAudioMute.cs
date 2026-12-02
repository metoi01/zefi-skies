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
    /// dugmesi; tum Unity surecleri ve projeler paylasir). Kurallar bundan dogar:
    /// 1) Batch, sustura yalniz oturumun basinda ses ACIKKEN basladiysa "susturan benim" bayragini alir (SessionState:
    ///    domain yeniden yuklemesinden sagkalir) ve yalniz o zaman cikista acar. Kullanici sesi bilerek kapali birakmissa
    ///    batch ona dokunmaz.
    /// 2) Cikis geri yazimi her domain yuklemesinde yeniden kaydedilir. PlayMode koşusu domain'i yeniden yukler, olay
    ///    abonelikleri silinir; "zaten susturulmus" diye atlayan eski surum geri yazimi kaybediyordu ve tercih sonsuza dek
    ///    acik kaliyordu (etkilesimli editor sessiz aciliyordu).
    /// 3) Etkilesimli editor, oturumun ilk yuklemesinde susturulmus ses bulursa acar (onceki batch koşusundan kalmis olabilir).
    /// </summary>
    [InitializeOnLoad]
    public static class BatchModeAudioMute
    {
        private const string SessionSeenKey = "Bendrunner.AudioMuteChecked";
        private const string ClaimedKey = "Bendrunner.AudioMuteClaimedByBatch";

        static BatchModeAudioMute()
        {
            bool firstLoadOfSession = !SessionState.GetBool(SessionSeenKey, false);
            SessionState.SetBool(SessionSeenKey, true);
            Apply(Application.isBatchMode, firstLoadOfSession,
                () => EditorUtility.audioMasterMute,
                muted => EditorUtility.audioMasterMute = muted,
                onQuit => EditorApplication.quitting += onQuit,
                () => SessionState.GetBool(ClaimedKey, false),
                claimed => SessionState.SetBool(ClaimedKey, claimed));
        }

        /// <summary>
        /// Karar mantigi (test icin durum disaridan verilir). batch: sustur; cikista yalniz "susturan benim" ise ac.
        /// Etkilesimli: oturumun ilk yuklemesinde susturulmus ses varsa ac; sonraki yuklemelerde dokunma
        /// (kullanici dugmeyle kapatmis olabilir).
        /// </summary>
        public static void Apply(bool isBatch, bool firstLoadOfSession, Func<bool> isMuted, Action<bool> setMuted,
            Action<Action> registerQuit, Func<bool> getClaimed, Action<bool> setClaimed)
        {
            if (isBatch)
            {
                if (firstLoadOfSession) setClaimed(!isMuted());
                setMuted(true);
                if (getClaimed()) registerQuit(() => setMuted(false));
                return;
            }
            if (firstLoadOfSession && isMuted())
            {
                setMuted(false);
                Debug.Log("Editor audio was muted by an earlier run; turned it back on.");
            }
        }
    }
}
