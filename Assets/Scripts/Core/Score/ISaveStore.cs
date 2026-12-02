namespace Bendrunner.Core.Score
{
    /// <summary>Kalici anahtar-deger deposu; yalniz skor kaydinin gerek duydugu islemler.</summary>
    public interface ISaveStore
    {
        int GetInt(string key, int defaultValue);
        void SetInt(string key, int value);

        /// <summary>Yazilanlari kalici hale getirir (PlayerPrefs.Save).</summary>
        void Save();
    }
}
