using System;

namespace Bendrunner.Core.Score
{
    /// <summary>Bir kosunun kayda islenmis sonucu.</summary>
    public readonly struct RunResult
    {
        public RunResult(bool accepted, bool newBestScore, bool newBestDistance,
                         int bestScore, int bestDistance, int totalCoins)
        {
            Accepted = accepted;
            NewBestScore = newBestScore;
            NewBestDistance = newBestDistance;
            BestScore = bestScore;
            BestDistance = bestDistance;
            TotalCoins = totalCoins;
        }

        /// <summary>false: girdi gecersizdi (negatif/NaN/sonsuz), hicbir sey kaydedilmedi.</summary>
        public bool Accepted { get; }

        /// <summary>Yalniz bu tur eski rekoru ASTI (esitlik rekor degil).</summary>
        public bool NewBestScore { get; }
        public bool NewBestDistance { get; }

        public int BestScore { get; }
        public int BestDistance { get; }
        public int TotalCoins { get; }
    }

    /// <summary>
    /// Kalici ilerleme. Skor ve mesafe tam sayiya (asagi yuvarlanir, metre) cevrilip
    /// saklanir; int.MaxValue'da doyar.
    /// </summary>
    public sealed class SaveData
    {
        public const string KeyBestScore = "bendrunner.v1.bestScore";
        public const string KeyBestDistance = "bendrunner.v1.bestDistance";
        public const string KeyTotalCoins = "bendrunner.v1.totalCoins";
        public const string KeySoundOn = "bendrunner.v1.soundOn";
        public const string KeySchemaVersion = "bendrunner.v1.schemaVersion";
        public const string KeyMusicVolume = "bendrunner.v1.musicVolume";
        public const string KeySfxVolume = "bendrunner.v1.sfxVolume";

        /// <summary>
        /// Magazada harcanan coin toplami (PowerUpInventory yazar). TotalCoins'ten AYRI: TotalCoins omur boyu istatistiktir
        /// ve hic azalmaz; bakiye = TotalCoins - SpentCoins. Anahtar yoksa 0 (eski kayitlar). SaveData bu anahtara yazmaz.
        /// </summary>
        public const string KeySpentCoins = "bendrunner.v1.spentCoins";

        /// <summary>Guclendirici adedi anahtari on eki; sonuna PowerUpKind sayisal degeri eklenir (PowerUpInventory yazar).</summary>
        public const string KeyPowerUpCountPrefix = "bendrunner.v1.powerUpCount.";

        /// <summary>Ses seviyesi varsayilanlari (0..1). Muzik klibi cok sicak (-6,9 LUFS): 0,5 = kalibre seviye.</summary>
        public const float DefaultMusicVolume = 0.5f;
        public const float DefaultSfxVolume = 1f;

        // Seviyeler depoda tam sayi yuzde (0..100) olarak durur (ISaveStore yalniz int bilir).
        private const int PercentMax = 100;

        private readonly ISaveStore _store;

        public SaveData(ISaveStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            SoundOn = ScoreTuning.SoundOnDefault != 0;
            _musicVolume = DefaultMusicVolume;
            _sfxVolume = DefaultSfxVolume;
        }

        private float _musicVolume;
        private float _sfxVolume;
        private bool _musicDirty;
        private bool _sfxDirty;

        public int BestScore { get; private set; }
        public int BestDistance { get; private set; }
        public int TotalCoins { get; private set; }
        public bool SoundOn { get; set; }

        /// <summary>Muzik seviyesi, [0,1]. NaN/sonsuz reddedilir (deger degismez); aralik disi kiskaca alinir.</summary>
        public float MusicVolume
        {
            get { return _musicVolume; }
            set { if (TryClamp01(value, out float v)) { _musicVolume = v; _musicDirty = true; } }
        }

        /// <summary>SFX seviyesi, [0,1]. Kurallar MusicVolume ile ayni.</summary>
        public float SfxVolume
        {
            get { return _sfxVolume; }
            set { if (TryClamp01(value, out float v)) { _sfxVolume = v; _sfxDirty = true; } }
        }

        /// <summary>Depodaki sema surumu (kayit yoksa 0).</summary>
        public int SchemaVersion { get; private set; }

        public void Load()
        {
            // Bozuk (negatif) depo degeri 0'a cekilir.
            BestScore = Math.Max(0, _store.GetInt(KeyBestScore, 0));
            BestDistance = Math.Max(0, _store.GetInt(KeyBestDistance, 0));
            TotalCoins = Math.Max(0, _store.GetInt(KeyTotalCoins, 0));
            SoundOn = _store.GetInt(KeySoundOn, ScoreTuning.SoundOnDefault) != 0;
            SchemaVersion = _store.GetInt(KeySchemaVersion, 0);
            // Bozuk (aralik disi) depo degeri kiskaca alinir.
            _musicVolume = FromPercent(_store.GetInt(KeyMusicVolume, ToPercent(DefaultMusicVolume)));
            _sfxVolume = FromPercent(_store.GetInt(KeySfxVolume, ToPercent(DefaultSfxVolume)));
            _musicDirty = false;
            _sfxDirty = false;
        }

        public void Save()
        {
            _store.SetInt(KeyBestScore, BestScore);
            _store.SetInt(KeyBestDistance, BestDistance);
            _store.SetInt(KeyTotalCoins, TotalCoins);
            _store.SetInt(KeySoundOn, SoundOn ? 1 : 0);
            SchemaVersion = ScoreTuning.SaveSchemaVersion;
            _store.SetInt(KeySchemaVersion, SchemaVersion);
            WriteDirtyVolumes();
            _store.Save();
        }

        /// <summary>
        /// Yalniz ses seviyelerini yazar (rekor/coin alanlarina dokunmaz: baska bir SaveData ornegi onlari
        /// guncellemis olabilir, bayat degerle ezilmesin).
        /// </summary>
        public void SaveVolumes()
        {
            _store.SetInt(KeyMusicVolume, ToPercent(_musicVolume));
            _store.SetInt(KeySfxVolume, ToPercent(_sfxVolume));
            _musicDirty = false;
            _sfxDirty = false;
            _store.Save();
        }

        // Save(): seviyeyi yalniz bu ornekte acikca ayarlandiysa yazar. RunSession'in ornegi seviyeyi hic ayarlamaz;
        // her SubmitRun kullanicinin kayitli seviyesini varsayilanla ezmesin.
        private void WriteDirtyVolumes()
        {
            if (_musicDirty) { _store.SetInt(KeyMusicVolume, ToPercent(_musicVolume)); _musicDirty = false; }
            if (_sfxDirty) { _store.SetInt(KeySfxVolume, ToPercent(_sfxVolume)); _sfxDirty = false; }
        }

        private static bool TryClamp01(float value, out float clamped)
        {
            clamped = 0f;
            if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            clamped = value < 0f ? 0f : (value > 1f ? 1f : value);
            return true;
        }

        private static int ToPercent(float v)
        {
            return (int)Math.Round(v * PercentMax, MidpointRounding.AwayFromZero);
        }

        private static float FromPercent(int percent)
        {
            return Math.Max(0, Math.Min(PercentMax, percent)) / (float)PercentMax;
        }

        /// <summary>
        /// Bitmis kosuyu isler ve kaydeder. Negatif/NaN/sonsuz girdi reddedilir
        /// (Accepted=false, hicbir sey degismez).
        /// </summary>
        public RunResult SubmitRun(double score, double distance, int coins)
        {
            if (!IsValid(score) || !IsValid(distance) || coins < 0)
            {
                return new RunResult(false, false, false, BestScore, BestDistance, TotalCoins);
            }

            int scoreInt = ToInt(score);
            int distanceInt = ToInt(distance);

            bool newScore = scoreInt > BestScore;
            bool newDistance = distanceInt > BestDistance;
            if (newScore) BestScore = scoreInt;
            if (newDistance) BestDistance = distanceInt;
            TotalCoins = (int)Math.Min((long)TotalCoins + coins, int.MaxValue);

            Save();
            return new RunResult(true, newScore, newDistance, BestScore, BestDistance, TotalCoins);
        }

        private static bool IsValid(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
        }

        private static int ToInt(double value)
        {
            return (int)Math.Min(Math.Floor(value), int.MaxValue);
        }
    }
}
