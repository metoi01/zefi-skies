namespace Bendrunner.Audio
{
    /// <summary>
    /// Calinabilir ses efektleri. NearMiss ve Slide ayni "vuus" klibini kullanir (Slide perdeli).
    /// Serilestirme kurali: yeni girisler yalniz SONA eklenir.
    /// </summary>
    public enum SfxId
    {
        Coin,
        GameOver,
        FeverStart,
        FeverEnd,
        NewRecord,
        NearMiss,
        Slide,
        PowerUp,
        Jump,
        Click,
        FeverLevelUp
    }
}
