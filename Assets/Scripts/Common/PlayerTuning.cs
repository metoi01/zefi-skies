/// <summary>
/// Oyuncu ayarlarinin TEK yeri (eskiden PlayerController icinde sihirli sayilardi).
/// "Oneri" yazanlari yapimci oynayarak ayarlar.
/// </summary>
public static class PlayerTuning
{
    // --- Egilme (slide) ---

    /// <summary>Oneri: egilme sabit bu kadar saniye surer (sonra ayaga kalkar; ustte engel varsa bekler).</summary>
    public const float SlideSeconds = 0.7f;

    /// <summary>Havadayken Slide: dikey hiz SlideDiveAccel ivmesiyle en az bu kadar asagi (m/sn) cekilir, yere inince egilir.</summary>
    public const float SlideDiveSpeed = 18f;

    // --- CharacterController olculeri (ayaklar her ikisinde de transform.y'de) ---
    public const float Radius = 0.5f;
    public const float StandHeight = 2f;
    public const float StandCenterY = 1f;
    public const float SlideHeight = 0.9f;
    public const float SlideCenterY = 0.45f;
    public const float SlopeLimit = 45f;
    public const float StepOffset = 0.3f;

    // --- Serit ---
    /// <summary>En soldaki seridin x konumu; serit i icin x = i * laneDistance + LeftLaneX.</summary>
    public const float LeftLaneX = -4f;
    public const int MaxLaneIndex = 2;
    public const int StartLaneIndex = 1;

    // --- Serit yayi (Core/Input/LaneMotor): SmoothDamp yerine kutle + yay + sonumleme ---
    // His kelimeleri: "surtunmesiz, akiskan, niyeti okuyan, cevik ama yumusak" -> Feel.words("snappy, tight, smooth, light")
    // (cevik = snappy, niyeti okuyan = tight, akiskan/surtunmesiz = smooth + light). Sonuc: m 0,45, f 2,96 Hz, zeta 0,82.
    /// <summary>Kutle 0,45 ("light"): hafif govde, durtuye (kenar dokunusu) cabuk yanit verir.</summary>
    public const float LaneMass = 0.45f;
    /// <summary>Sertlik: f = sqrt(k/m)/2pi = 2,96 Hz; seridin yarisina ~0,08 sn'de varir (gecikmesiz his).</summary>
    public const float LaneStiffness = 156.0f;
    /// <summary>Sonumleme: zeta 0,82 -> ~%0,6 asma (gorunmez yumusak oturma), +-%2 bantta ~0,21 sn'de yerlesir.</summary>
    public const float LaneDamping = 13.78f;
    /// <summary>En cok bu kadar bekleyen serit komutu (cift kaydirma).</summary>
    public const int LaneQueueMax = 2;
    /// <summary>Ayni yondeki ikinci komut ilk hareket bu orana (0..1) varinca baslar (akarak gecer, duraksamaz).</summary>
    public const float LaneQueueAt = 0.6f;
    /// <summary>Kenar seritte disa kaydirma: govde duvara bu kadar (m) yaslanip geri yaylanir (komut yutulmus hissi yok).</summary>
    public const float LaneEdgeNudgePeak = 0.15f;

    // --- Tampon ve hosgoru (zamanlayici yok: yukseklik/mesafe kurali) ---
    /// <summary>Dususte zemine bu yukseklikten (m) yakinken basilan ziplama inince hemen gerceklesir.</summary>
    public const float JumpBufferHeight = 0.6f;
    /// <summary>Zıplamadan zeminden ayrilinca bu kadar (m) dusus icinde ziplama hala calisir (coyote).</summary>
    public const float CoyoteDrop = 0.25f;
    /// <summary>Havada egilme: yercekimine ek asagi ivme (m/sn^2); hiz SlideDiveSpeed'e kadar surekli artar (sicrama yok).</summary>
    public const float SlideDiveAccel = 120f;

    // --- Ziplama ve zemin ---
    /// <summary>Normal ziplama hizi (m/sn); TEK KAYNAK kural sabiti PassabilityTuning.JumpV0 (tepe 1,49 m, havada 1,101 sn).</summary>
    public const float BaseJumpForce = Bendrunner.Core.Chunks.PassabilityTuning.JumpV0;
    /// <summary>Eski "MIN_HEIGHT" hilesi: oyuncu transform.y'si bunun altina inmez (zemin seviyesi).</summary>
    public const float GroundY = 1f;
    public const float GroundedStickVelocity = -2f;
    /// <summary>Havada sayilmaya baslayan yukseklik payi (GroundY ustu).</summary>
    public const float AirborneEpsilon = 0.01f;

    // --- Hiz egrisi (Core/Chunks/DifficultyCurve) ---
    /// <summary>Baslangic hizi (m/sn). 10 -> 12: ilk dakika 10 -> 12,8 olculdu, "uyusuk"; 12 daha canli baslar.</summary>
    public const float MinSpeed = 12f;
    /// <summary>
    /// Hiz tavani (m/sn). Sahnedeki PlayerController.maxSpeed (500) kullanilmaz. 24 -> 26: gec oyunda hizlanma
    /// surer; parcalar PassabilityTuning.MaxRunSpeed (27) hizina dek dogrulanir.
    /// </summary>
    public const float MaxSpeedCap = 26f;
    /// <summary>
    /// Tavana ulasma suresi (sn). TEK KAYNAK: PlayerController ve WorldStreamer (SceneBuilder RampSeconds/MinSpeed/
    /// MaxSpeed'i buradan yazar) ayni egriyi kullanir. 210 -> 180 ve ease-out hiz: eski smoothstep ilk dakikada
    /// yalniz 12 -> 14,4 m/sn idi; simdi 30 sn 15,2, 60 sn 18,1, 90 sn 20,7, 120 sn 23,0, 180 sn 26.
    /// </summary>
    public const float RampSeconds = 180f;
    /// <summary>Hiz egrisi ussu: hiz kesri = 1 - (1 - t / RampSeconds)^bu. Zorluk (tier karisimi) smoothstep kalir.</summary>
    public const float SpeedEaseOutPower = 1.4f;

    /// <summary>Oyunun hiz egrisi (oyuncu, testler ve botlar ayni egriyi kurar).</summary>
    public static Bendrunner.Core.Chunks.DifficultyCurve NewSpeedCurve()
    {
        return new Bendrunner.Core.Chunks.DifficultyCurve(MinSpeed, MaxSpeedCap, RampSeconds, SpeedEaseOutPower);
    }

    // --- Puf suzulme (ziplamanin dususunde tus/parmak basili: yavas dusus) ---
    /// <summary>Suzulurken dikey hiz en cok bu kadar asagi (m/sn).</summary>
    public const float GlideMaxFallSpeed = 2.5f;
    /// <summary>Suzulurken yercekimi carpani (dusus bu kadar yavas hizlanir).</summary>
    public const float GlideGravityScale = 0.25f;
    /// <summary>Bir ziplamada en cok bu kadar suzulunur (sn); sonra normal dusus.</summary>
    public const float GlideMaxSeconds = 0.8f;

    // --- Dunya cesitliligi: firlatma, hiz durtusu, bosluk. Kurallar Core.Chunks.PassabilityTuning'de; burada oyuncu tarafi ---
    /// <summary>SpringPad dikey firlatma hizi (m/sn): tepe 4,0 m, havada 1,81 sn.</summary>
    public const float SpringLaunchV0 = Bendrunner.Core.Chunks.PassabilityTuning.SpringV0;
    /// <summary>Ramp firlatma hizi (m/sn): tepe 3,0 m, havada 1,56 sn (ileri hiz kosu hizi olarak surer).</summary>
    public const float RampLaunchV0 = Bendrunner.Core.Chunks.PassabilityTuning.RampV0;
    /// <summary>BoostPad hiz carpani (durtu; SoftSlowHeavy yayiyla 1'e doner).</summary>
    public const float BoostFactor = Bendrunner.Core.Chunks.PassabilityTuning.BoostFactor;
    /// <summary>BoostPad carpani plakadan sonra BoostFactor x v x bu sure (m) boyunca tutulur (coin koridoru; mesafe).</summary>
    public const float BoostHoldSeconds = Bendrunner.Core.Chunks.PassabilityTuning.BoostCorridorSeconds;
    /// <summary>Kosu hizi bunun ustundeyse BoostPad hiz vermez (yalniz coin koridoru).</summary>
    public const float BoostMaxSpeed = Bendrunner.Core.Chunks.PassabilityTuning.BoostMaxSpeed;
    /// <summary>Bosluk dususu esigi: ayak y'si bunun altina inince GapFall.</summary>
    public const float GapFallY = Bendrunner.Core.Chunks.PassabilityTuning.GapFallY;
    /// <summary>Bulut agi geri firlatma hizi (m/sn), serit ayni.</summary>
    public const float GapBounceV0 = 6f;

    // --- Yer yuksekligi (vagon guvertesi): zemin = groundY + GroundField.HeightAt ---
    /// <summary>Rampa egimi tan 22,6 = DeckTopY / DeckRampMeters (2,5 / 6): zemin kare basina en cok ileri yol x bu kadar degisirse yuzeyde kalinir.</summary>
    public const float DeckStickSlope = Bendrunner.Core.Chunks.PassabilityTuning.DeckTopY / Bendrunner.Core.Chunks.PassabilityTuning.DeckRampMeters;
    /// <summary>Kare adimi payi (carpan): rampa kare adimi tam egimde, kayan nokta ve hiz durtusu icin %5.</summary>
    public const float DeckStepSlack = 1.05f;
    /// <summary>Kare adimi payi (m): rampa baslangic/tepe kirilmasinda ve dusuk hizda yuzeyde kalma.</summary>
    public const float DeckStepPad = 0.005f;
    /// <summary>
    /// Guverteye giris toleransi (m, kare hizindan bagimsiz): yeni x'te onceki z'deki yuzey ayaktan en cok bu kadar
    /// yukaridaysa zemin olur; fazlasi yan yuz (yerden yandan giris = Stumble, guverteye cikis yok).
    /// </summary>
    public const float DeckEntryTolerance = 0.05f;

    // --- Egilirken ustu kontrol (kalkmadan once) ---
    /// <summary>Kalkma kontrol kapsulunun yaricapi (CharacterController yaricapindan kucuk: yan duvarlara takilmaz).</summary>
    public const float HeadCheckRadius = 0.4f;
    /// <summary>Kontrol bolgesi egik tepenin bu kadar ustunden baslar / ayakta tepenin bu kadar altinda biter.</summary>
    public const float HeadCheckMargin = 0.05f;
    /// <summary>Kalkma kontrol kutusu ileri-geri govde yaricapindan bu kadar genis (CC deri payi): tavan ucuna degmeden kalkar.</summary>
    public const float HeadCheckDepthPad = 0.1f;
}
