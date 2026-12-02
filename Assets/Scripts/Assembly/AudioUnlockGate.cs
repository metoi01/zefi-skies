using Bendrunner.Audio;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Tarayici ses kilidi: ilk gercek kullanici hareketi (Tap, tus, Oyna) bir kez gorulunce
    /// oturum boyunca "acik" sayilir; sonraki sahnelerdeki AudioDirector'lar acilista kilidi hemen acar
    /// (tarayicinin ses baglami sayfa duzeyinde acik kalir).
    /// </summary>
    public static class AudioUnlockGate
    {
        public static bool Unlocked { get; private set; }

        /// <summary>Kullanici hareketi geldi: kilidi ac (tekrar cagri zararsiz).</summary>
        public static void Notify(AudioDirector audio)
        {
            Unlocked = true;
            if (audio != null) audio.Unlock();
        }

        /// <summary>Sahne acilisinda: daha once hareket gorulduyse bu yonetmenin kilidini ac.</summary>
        public static void ApplyTo(AudioDirector audio)
        {
            if (Unlocked && audio != null) audio.Unlock();
        }
    }
}
