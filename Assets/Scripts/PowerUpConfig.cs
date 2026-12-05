// Guclendirici sureleri (sn), carpanlar ve sinirlar tek yerde.
public static class PowerUpConfig
{
    /// <summary>Kalkan (Shield): engel carpmasi yok sayilir.</summary>
    public const float InvincibleDuration = 5f;
    /// <summary>Cift coin: her coin sayaca ve kayda 2 yazilir.</summary>
    public const float CoinsDoubledDuration = 8f;
    public const float JumpDuration = 6f;
    /// <summary>Miknatis: yaricap icindeki coin'ler Pufo'ya cekilir.</summary>
    public const float MagnetDuration = 7f;

    /// <summary>
    /// Depodaki guclendirici etkinlestirmeleri arasi en kisa sure (sn, gercek zaman; oneri): hizli ust uste
    /// dokunus ikinci bir guclendiriciyi tuketmesin (PowerUpUseGate).
    /// </summary>
    public const double UseCooldownSeconds = 0.6;

    /// <summary>Cift coin: bir coin'in sayaca/kayda yazilan adedi.</summary>
    public const int CoinsDoubledCount = 2;

    /// <summary>Yuksek ziplama acik mi isareti (PlayerController.SetJumpForceMultiplier; &gt; 1 = acik).</summary>
    public const float JumpForceMultiplier = 2f;
    /// <summary>
    /// Yuksek ziplamanin ayak tepe yuksekligi (m). TASARIM KURALI: hicbir guclendirici Block'u (2,5 m) asirmaz;
    /// normal ziplama ~1,49 m. Suzulme yalniz dususte basladigi icin tepeyi artirmaz.
    /// </summary>
    public const float HighJumpApex = 2.2f;
    /// <summary>Yuksek ziplamada yercekimi olcegi: daha yuksek ve "ay gibi" uzun havada kalis (~1,7 sn; normal ~1,1).</summary>
    public const float HighJumpGravityScale = 0.6f;

    /// <summary>Miknatis yaricapi (m, Pufo govde merkezinden).</summary>
    public const float MagnetRadius = 7f;
    /// <summary>Kalkanin son uyari penceresi (sn): kabarcik titrer ve soner.</summary>
    public const float ShieldWarnSeconds = 1f;
}
