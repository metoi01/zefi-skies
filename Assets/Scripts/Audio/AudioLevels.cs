using System;
using Bendrunner.Core.Score;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Kullanici ses kaydirici degerleri (muzik, SFX; 0..1), kalici. Tek dogru kaynak: kaydirici (PauseView) yazar,
    /// AudioDirector okur ve Changed'e abone olur. Kalicilik SaveData uzerinden (ISaveStore): yalniz ses anahtarlari
    /// yazilir (SaveVolumes), rekor/coin alanlari baska bir SaveData orneginin (RunSession) elinde kalir.
    /// Statik: sahne gecisinde degerler korunur. Testler UseStore ile bellek deposuna alir.
    /// </summary>
    public static class AudioLevels
    {
        private static ISaveStore _store;
        private static SaveData _save;

        /// <summary>Muzik ya da SFX seviyesi degisti.</summary>
        public static event Action Changed;

        public static float Music { get { Ensure(); return _save.MusicVolume; } }
        public static float Sfx { get { Ensure(); return _save.SfxVolume; } }

        /// <summary>Depoyu degistirir ve seviyeleri ondan yeniden yukler (yeniden acilis benzetimi). null: PlayerPrefs.</summary>
        public static void UseStore(ISaveStore store)
        {
            _store = store ?? new PlayerPrefsSaveStore();
            _save = new SaveData(_store);
            _save.Load();
            Changed?.Invoke();
        }

        /// <summary>Muzik seviyesi (0..1, aralik disi kiskaca, NaN reddedilir). Degisirse kalici yazilir.</summary>
        public static void SetMusic(float value)
        {
            Ensure();
            float before = _save.MusicVolume;
            _save.MusicVolume = value;
            if (_save.MusicVolume == before) return;
            _save.SaveVolumes();
            Changed?.Invoke();
        }

        /// <summary>SFX seviyesi; kurallar SetMusic ile ayni.</summary>
        public static void SetSfx(float value)
        {
            Ensure();
            float before = _save.SfxVolume;
            _save.SfxVolume = value;
            if (_save.SfxVolume == before) return;
            _save.SaveVolumes();
            Changed?.Invoke();
        }

        private static void Ensure()
        {
            if (_save != null) return;
            _store = new PlayerPrefsSaveStore();
            _save = new SaveData(_store);
            _save.Load();
        }
    }
}
