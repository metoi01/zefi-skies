using Bendrunner.Core.Motion;

namespace Bendrunner.Pufo
{
    /// <summary>
    /// Pufo "canlilik" ayarlarinin TEK yeri: acilar, buyuklukler ve yay on ayarlari.
    /// Hicbiri sure ya da ease degil: hareket yaylardan (kutle + sertlik + sonumleme) ve
    /// sabit acisal hizdan cikar. Ince ayar yalnizca burada yapilir.
    /// </summary>
    public static class PufoTuning
    {
        // --- Yatis (serit degisimi): olay + serit farki; hiza bakmaz ---
        public const float BankDegPerLane = 14f;
        public const float BankMaxDeg = 18f;
        public const float LaneYawDeg = 8f;
        public const SpringPreset BankPreset = SpringPreset.AiryLoose;  // tepe ~0,1 sn, geri toplanirken hafif asma; serit hareketi boyunca egik kalir
        public const SpringPreset YawPreset = SpringPreset.SnappyBouncy;
        public const float LaneGlance = 0.8f;          // goz ofseti darbesi (0..1 birimi)
        public const float LaneTailKick = 0.9f;        // kuyruk x darbesi (yerel birim/sn)

        // --- Takla (ziplama) ---
        public const int FlipTurns = 1;
        public const int PowerFlipTurns = 2;
        public const float DoubleFlipThreshold = 0.5f; // JumpPower01 >= esik: cift takla
        public const SpringPreset FlipPreset = SpringPreset.SnappyBouncy;
        public const float TurnSettleBias = 0.25f;     // tur yerlesirken ileri yuvarlama payi (tur)
        public const float AirTuftLift = 0.12f;        // havada tutam yukari (yerel birim)
        public const float TuftMaxReach = 0.2f;        // HISS A: tutam govde tepesinden en cok bu kadar uzaklasir (duvar: asmayi yakalar)

        // --- Yuvarlanma (egilme) ---
        public const float RollTurnsPerSecMin = 1.6f;  // en yavas kosuda tur/sn
        public const float RollTurnsPerSecMax = 2.6f;  // en hizli kosuda tur/sn
        public const float RollRoundS = -0.08f;        // top gibi (neredeyse yuvarlak)
        public const SpringPreset RollPreset = SpringPreset.LightSnappy;
        public const SpringPreset CurlPreset = SpringPreset.AirySoft; // kayma: "yumusak acilma" (1,76 Hz, zeta 0,77): 30 Hz'de de sicramasiz

        // --- Kosu ---
        public const float RunSwayDeg = 4f;
        public const float RunLeanMaxDeg = 10f;
        public const float TuftWindBack = 0.2f;        // yerel birim, hiz 1'de
        public const float TuftTremble = 0.012f;
        public const float TuftTrembleRate = 48f;      // rad/sn (sabit acisal hiz)

        // --- Sevinc / carpma ---
        public const float CheerPuff = 0.5f;
        public const float HitBackLeanDeg = -14f;
        public const float HitBackKick = -140f;        // geriye durtu (deg/sn)
        public const float HitLieDeg = 38f;            // yan yatma
        public const float HitTurnDeg = 180f;          // yarim tur savrulma
        public const float HitTurnKick = 380f;         // deg/sn

        // --- Bekleme (Idle): hepsi sabit acisal hizli fazlar ---
        public const float BreathRate = 2.2f;          // rad/sn
        public const float BreathDepth = 0.025f;       // s birimi
        public const float GazeRateA = 1.1f;
        public const float GazeRateB = 0.83f;
        public const float IdleHopRate = 0.9f;
        public const float IdleHopScale = 0.5f;
        public const float IdleBodyTurnDeg = 6f;

        // --- Goz ---
        public const float GazeShift = 0.05f;          // goz pivotu x kaymasi (birim)
        public const float EyeJumpWide = 0.6f;         // zipla: Y buyumesinin X'e yansima orani

        // --- Puf (Kirby esinli sisme; ozgun tasarim) ---
        public const SpringPreset PuffPreset = SpringPreset.JellyBody;
        public const float PuffGrow = 0.35f;           // olcek x (1 + 0.35 * amount)
        public const float PuffCheekGrow = 0.5f;
        public const float PuffCheekForward = 0.05f;
        public const float PuffCheekOut = 0.03f;
        public const float PuffEyeRound = 0.2f;
        public const float PuffTuftGrow = 0.25f;
        public const float PuffTailTremble = 0.015f;
        public const float SquishDepth = 0.12f;        // Squish(1): ilk dip (s)

        // --- Gorsel olcek (TEK yer; 1,5 kadraji fazla kapliyordu) ---
        // Yalniz GORSEL: CharacterController (r 0,5, boy 2) ve carpisma kutulari degismez. Govdenin en genis capi
        // 2 x BodyHalfXZ x olcek = 1,08 m (olcek 1,0): CharacterController capina (1,0) yakin; ekran genisliginin ~%18'i.
        public const float VisualScale = 1.0f;
        /// <summary>Menude Pufo kameraya yakin ve baslik/dugme arasinda tek oge: biraz buyuk.</summary>
        public const float MenuVisualScale = 1.2f;

        // --- HISS A: ziplama. Kelimeler: "cevik hazirlik, firlayan jole, tepede asili, tok inis" ---
        // Hazirlik: zipla komutunda govde yay durtusuyle ezilir (fizik kalkisi GECIKMEZ: yalniz gorsel). Ezilme yayi
        // "sert, cevik": kutle 0,45, sertlik 420, sonumleme 18 (f ~4,9 Hz, zeta 0,65): dibe ~2 karede iner, dipte
        // (hiz >= 0: konumdan karar, zamanlayici degil) firlama durtusu gelir ve kalkis kareleri ezilmeyi uzamaya cevirir.
        public const float AnticipateS = 0.35f;        // hazirlik dibi (s = -0,35)
        public const float CrouchMass = 0.45f;
        public const float CrouchStiffness = 420f;
        public const float CrouchDamping = 18f;
        public const float LaunchS = 0.45f;            // firlama tepe uzamasi
        public const float PowerLaunchExtra = 0.1f;    // yuksek ziplamada ek uzama
        public const float JumpTuftKick = 2.2f;        // kalkista tutam asagi gecikir (yerel birim/sn)
        public const float CrouchEyeKick = -6f;        // hazirlikta goz kisilir (goz Y yayina durtu)

        // Havada (yalniz gorsel; fizik degismez): dikey hiz (rig konumundan olculur) hedefi surer.
        public const float AirMinHeight = 0.15f;       // bu yuksekligin altinda "ucus" sayilmaz: hedef JumpStretch (eski poz)
        public const float AirRefSpeed = 5f;           // m/sn: bu hizda yukselis/dusus uzamasi tam
        public const float RiseS = 0.3f;               // yukselirken uzama
        public const float FallS = 0.2f;               // duserken asagi dogru uzama
        public const float HangBand = 2.2f;            // m/sn: |vy| bunun altinda "asili" (tepe)
        public const float HangRoundS = 0.06f;         // tepede hafif genisleme (s -0,06)
        public const float HangEyeGrow = 0.25f;        // tepede goz buyur
        public const float HangFeetSpread = 0.6f;      // tepede ayaklar hafif acilir (sarkar)
        public const float HangTuftLift = 0.04f;       // tepede tutam yukari suzulur
        public const float FallTuftLift = 0.06f;       // dususte tutam yukari surulur

        // Inis: "agir ama jole, tok". Ezilme dusus hizina orantili; inis yayi dusuk sonumlu (kutle 0,45, sertlik 150,
        // sonumleme 6: zeta 0,37, ~%29 asma) -> ezilme + asma (toparlanma); ilk asma tepesinde normal jole yayina doner.
        public const float LandDepthMin = 0.4f;        // dusus hizi 0'da
        public const float LandDepthMax = 0.58f;       // LandRefSpeed ve ustunde
        public const float LandRefSpeed = 12f;         // m/sn
        public const float LandMass = 0.45f;
        public const float LandStiffness = 150f;
        public const float LandDamping = 6f;
        public const float LandNodKick = 70f;          // inis: one kucuk bas sallama (derece/sn)
        public const float LandTuftKick = 5f;          // inis: tutam asagi devam eder (yerel birim/sn, hiz 1'de)
        public const float LandEyeKick = -7f;          // inis: goz kisilir

        // Takla hiz profili: "firlayip yavaslayan" -> kalkista yuksek acisal hiz, yay (zeta ~0,95) hedef tura yavaslatir.
        // Kutle 1, sertlik 81, sonumleme 17,1 (w 9 rad/sn): baslangic hizi = 360 x tur x w; asmasiz (<1 derece).
        public const float FlipMass = 1f;
        public const float FlipStiffness = 81f;
        public const float FlipDamping = 17.1f;
        public const float FlipLaunchOmega = 9f;

        // --- KAYMA (karakter sayfasindaki "tavsan" pozu). Kelimeler: "cevik hazirlik, one
        // dalis, karin ustu kaygan, jole temas, tavsan sicrayisi". Akis (hepsi yaylardan; evre kayma DURUMUNDAN, sure yok):
        //   Yerde egilme: kisa cokme + govde hafif geri (hazirlik; Crouch yayi, dip = hiz >= 0) -> ONE dalis: govde pitch
        //   SlidePoseDeg kadar one devrilir -> karin ustu kayma: yuz/yanaklar ileri (cene kalkik: gozler govde yuzeyinde
        //   yukari kayar), tutam basta ve geride savrulur, ayaklar ve kuyruk arkada (kuyruk govdeye gomulur).
        //   Alcaklik DEVRILMEDEN gelir; olcek yalniz jole (x <= ~1,15; x*y*z = 1).
        //   Havada egilme: ayni yonde bas one dalis (SlideDiveAirDeg), inince karin ustu poza devam (hazirliksiz, tok temas).
        //   Kalkis (SlideEnded): govde geri dogrulur (en yakin dik esdeger) + kisa uzama + minik sekme (tavsan sicrayisi).
        //   Kalan sure orani son SlideRisePrepBand'da bas hafif kalkar; tavan altinda oran 0'da kalir (sure yok).
        // Yaylar: dalis "light, snappy" (LightSnappy: m 0,45, f 3,19 Hz, zeta 0,72, %3,8 asma: karin ustu konunca minik
        // sallanma); kalinlik "light, bouncy" (LightBouncy: f 2,68 Hz, zeta 0,50: temas jolesi); cene "light, snappy".
        public const float SlidePoseDeg = 86f;          // karin ustu: govde one devrik (pitch)
        public const float SlideTuckDeg = -8f;         // hazirlik: govde hafif GERI (karsi yonde hazirlik)
        public const float SlideTuckS = 0.16f;         // hazirlik cokme dibi (s = -0,16; ziplamanin 0,35'inden kisa: "hizli")
        public const float SlideTuckMaxRollDeg = 20f;  // hazirlik yalniz govde bu kadar dikken...
        public const float SlideTuckMaxS = 0.12f;      // ...ve ezilme/uzama bu kadar kucukken (yoksa dogrudan dalis)
        public const float SlideArriveDeg = 20f;       // dalis poza bu kadar yaklasinca "temas" (jole darbesi + toz)
        public const float SlideLongS = 0.3f;          // tutusta boyca uzun (yerel y yatay), kesit ince ve yuvarlak (x = z = 0,82)
        public const float SlideThick = 1.0f;          // kesit yuvarlak (yan yatista yukseklik degismez); jole temasi yine bu yayda
        public const float SlideContactKick = 1.0f;    // temas: kalinlik yayina asagi hiz durtusu (birim/sn)
        public const float SlideDiveContactScale = 1.2f; // havadan dalisla temas biraz daha tok (asil tokluk inis ezilmesinden; genislik <= 1,3)
        public const float SlideReducedS = -0.42f;     // hareketi azalt: donus yok, basik alcak poz (hacim korunur)
        public const float SlideDiveAirDeg = 70f;      // havada dalis: bas one egik (dikey yumurta degil)
        public const float SlideDiveS = 0.08f;         // dalis: hafif akisa uzama (dikey yumurta degil)
        public const float SlideDiveThick = 0.95f;     // dalis: hafif ince
        public const float SlideBackSlack = 30f;       // dalis hedefinin esdegeri en cok bu kadar GERIDE olabilir (yoksa one tur)
        public const float SlideRisePrepBand = 0.25f;  // kalan sure orani bu bandin altinda: kalkisa hazirlik
        public const float SlideRisePrepDeg = 3f;      // hazirlikta bas hafif kalkar (pitch azalir; 0,9 m altinda kalir)
        public const float SlideDiveShadow = 1.0f;     // havada dalista golge olcegi alt siniri (okunur blob)
        public const float SlideDiveShadowStretch = 1.5f; // dalista golge kosu yonunde (1 + bu) kat uzar
        public const float SlideDiveForward = 0.42f;   // dalista govde merkezi one kayar (yerel birim): "gerilmis yumurta" degil
        // Yan yatis: karin ustu tutusta govde son serit degisimi yonune (yoksa saga) doner ve hafif yatar:
        // arkadan uctan gorulen yuvarlak, yan yatmis yumurta profiline doner. Yaw yayi YawPreset, yatis BankPreset.
        public const float SlideSideYawDeg = 88f;      // uzun eksen ekranda enlemesine-capraz (arkadan perspektifte ileri uzanan govde ekranda yukari uzuyordu: olculdu)
        public const float SlideSideBankDeg = 0f;
        public const float SlideSideRollDeg = 38f;     // uzun eksen etrafinda yan yatis (tutam ust yanda, ayaklar alt yanda)
        public const SpringPreset SlideSidePreset = SpringPreset.SnappyBouncy; // yan yatis/donus "snappy, bouncy" (m 1, f 2,86 Hz, zeta 0,60, ~%9 asma): sert, kararli giris
        // Tutam hiz gostergesi: karin ustunde tutam kosu ekseninde uzar (govde boyunun ~0,45'i), geriye ve
        // yukari kalkar, sabit acisal hizli faz + tutam yayi (TuftAiry) ile titrer.
        public const float SlideTuftStretch = 1.0f;    // tutam z olcegi 1 + bu (cene ile): uzunluk ~0,45 x govde boyu
        public const float SlideTuftRaiseDeg = 0f;     // tutamin arka ucu yukari (devrilme izlemesi 0,3 x 80 = 24 dereceye ek)
        public const float SlideTuftTremble = 0.03f;   // titreme genligi (yerel birim, hiz 1'de)
        public const float SlideTailTuckDeg = 12f;     // kuyruk govde bu acidan fazla devrikken gomulu kalir
        public const float SlideFootDrop = 0.15f;
        public const float SlideFootSide = 0.3f;       // karin ustu ayaklar govde merkezinin yaninda (yerel birim)...
        public const float SlideFootBack = 0.3f;        // ...ve arkasinda, yerde (alt yanda gorunur)
        public const float SlideRollS = 0.08f;
        public const float SlidePrepS = 0.06f;         // kalkis hazirliginda uzama y 1,1'e toplanir (Run'da y <= 1,1; tavan altinda tepe ~0,98 m)         // dalis sirasinda boy uzamasi baslar (temasta yumusak yayla SlideLongS'e)
        public const float SlideGroundGap = 0.035f;     // kayarken govde ile zemin arasi ince pay (m, yerel)
        public const float SlideFootUp = 0.06f;        // karin ustu ayaklar yerden bu kadar yukarida (govde altindan tasmaz)
        public const float SlideTuftLift = 0.06f;      // tutam govde yuzeyinin bu kadar disinda (icine girmez)
        public const float SlideTuftBackTiltDeg = 35f; // tutam kameraya dogru geriye yatar (ust yuzu gorunur)      // karin ustu: ayaklar arkada yere iner (yerel birim), tabanlar yere paralel
        public const float SlideMaxWidth = 1.3f;       // basik (kalinlik < 1) govdede genislik tavani (jole tepesi dahil)
        public const float SlideChinRise = 0.2f;       // cene: gozler/yanaklar govde yuzeyinde bu kadar yukari (yerel y)
        public const float SlideTuftFollow = 0.3f;     // tutam dalis/devrilme acisinin bu kadarini izler (ustte dik kalir)
        public const float SlideTuftUp = 0.18f;        // karin ustu: tutam bas tepesinden govdenin ustune (yerel birim)...
        public const float SlideTuftBack = 0.47f;      // ...ve geriye (govdenin ortasina dogru)
        public const SpringPreset SlideRollPreset = SpringPreset.LightSnappy;
        // Toplama: kalkis hazirliginda (kalan sure son SlideRisePrepBand) ve kayma bitisinde uzama + yan donus/yatis
        // SERT, KRITIK SONUMLU yayla toplanir: "cevik, kararli" (m 1, w 50 rad/sn = 8 Hz, zeta 1): ~0,1 sn'de oturur, asmasiz.
        // Kosuya gecildiginde govde zaten dik ve uzamasiz (kalas/egik poz yok).
        public const float CollapseMass = 1f;
        public const float CollapseStiffness = 2500f;
        public const float CollapseDamping = 100f;
        // Dogrulma (pitch): "cevik, kararli" kritik sonumlu (m 1, w 20 rad/sn = 3,2 Hz, zeta 1)
        public const float RiseMass = 1f;
        public const float RiseStiffness = 400f;
        public const float RiseDamping = 40f;
        public const SpringPreset SlideSideExitPreset = SpringPreset.AirySoft; // cikista yan donus/yatis: "yumusak, sakin"
        public const SpringPreset SlideHoldSPreset = SpringPreset.AirySoft;     // tutusta boy uzamasi: "yumusak, sakin"
        public const SpringPreset SlideRiseSPreset = SpringPreset.SoftSlowHeavy; // kalkista boy kisalmasi: "yumusak, agir" (1,37 Hz, zeta 0,87)
        public const SpringPreset SlideRisePreset = SpringPreset.AirySoft; // dogrulma: "yumusak, sakin" (1,76 Hz, zeta 0,77; tutam hizi <= 12 m/sn)
        public const SpringPreset StretchZPreset = SpringPreset.LightBouncy; // kalinlik yayi
        public const float SlideExitS = 0.08f;
        public const float RunMaxS = 0.1f;             // kosuya donuste uzama tavani (y <= 1,1)         // kalkis: kisa uzama (tavsan sicrayisi; 0,3 30 Hz kare adimini 0,2 ustune itiyordu)
        public const float SlideExitHopScale = 0.45f;  // kalkis: minik sekme (sevinc sekmesinin orani)
        public const float SlideExitLandScale = 0.25f; // kalkis sekmesinin inis ezilmesi (sevinc inisinin orani; 0,45 30 Hz kare adimini 0,2 ustune itiyordu)

        // --- YUZ: kamera Pufo'yu arkadan gorur; yuz ara sira gorunsun ---
        // Kelimeler: "omuz ustunden bakan, cevik ama yumusak, hafif asmali". Bakis yayi: kutle 1, f ~1,6 Hz
        // (w 10 rad/sn: k 100), zeta 0,72 (c 14,4): ~%4 asma (160 derecede ~6 derece), donus ~0,35 sn'de oturur.
        // Arkaya bakma faz birikimiyle gelir: faz kosarken LookBackRate (rad/sn) ile ilerler, 2 pi'de (guvenliyse)
        // bakis baslar. Aralik en yavas kosuda LookIntervalSlow, en hizlida LookIntervalFast saniye (zamanlayici degil:
        // sabit acisal hiz); kombo heyecani (Excite01) hizi (1 + LookExciteBoost x heyecan) katina cikarir.
        public const float LookBackDeg = 160f;         // omuz ustunden: 3/4 yuz (180 tam yuz, govde tam ters)
        public const float LookMass = 1f;
        public const float LookStiffness = 100f;
        public const float LookDamping = 14.4f;
        public const float LookIntervalSlow = 20f;     // sn (faz 2 pi / aralik)
        public const float LookIntervalFast = 12f;
        public const float LookExciteBoost = 0.8f;     // kombo 5'te 1,8 kat sik (~7-11 sn)
        /// <summary>
        /// Esik cifti (histerezis): bakis yalniz yoldaki bir sonraki engel LookStart metreden uzaktayken baslar (tum
        /// bakis ~1,3 sn surer: o surede kosulan yol + donus payi); suruyorsa engel LookAbort metreden yaklasinca hemen
        /// geri doner (~0,35 sn'lik donus + pay). Ikisi de hizla (RunSpeed01) buyur.
        /// </summary>
        public const float LookStartMin = 16f;
        public const float LookStartMax = 28f;
        public const float LookAbortMin = 7f;
        public const float LookAbortMax = 13f;
        public const float LookArriveDeg = 12f;        // hedefe bu kadar yaklasinca (ve yavaslayinca) gulumseme baslar
        public const float LookArriveSpeed = 120f;     // derece/sn
        public const float LookTuftKick = 2.4f;        // gulumsemede tutam yana sallanir (yerel birim/sn)
        public const float LookEyeKick = 5f;           // varista goz acilir (goz Y yayina durtu)
        // Gulumseme: "yumusak, sakin" yay (kutle 0,35, sertlik 43, sonumleme 6: ~1,8 Hz, zeta 0,77); 0,95'i gecince goz kirpar.
        public const float SmileReady = 0.95f;
        public const float SmilePuff = 0.12f;          // yanaklar hafif kabarir
        // Goz kirpma: "cevik" yay (LightSnappy), ilk tepe 1 (tam kapali); tepeden sonra 0,15'in altina inince geri donus.
        public const float WinkDone = 0.15f;
        /// <summary>Sevinc bakisi (guclendirici, kombo seviyesi): kisa (gulumsemesiz, yalniz goz kirpma).</summary>
        public const bool JoyGlanceShort = true;

        // --- Piruet (ziplama): ilk ziplama klasik takla; sonra her ardisik iki ziplamadan TAM BIRI piruet (tohumlu) ---
        // Piruet yaw'da tam tur (yuz bir an kameraya bakar); takla yayiyla ayni kutle/sertlik/sonumleme (firlayip yavaslayan).
        public const int PirouetteTurns = 1;
        public const int PowerPirouetteTurns = 2;      // yuksek ziplama: uzun piruet

        // --- Govde merkezi / zemin ---
        public const float BodyHalfXZ = 0.54f;         // yumurtanin en genis yaricapi (payli)
        public const float BodyHalfY = 0.6f;

        // --- Golge ---
        public const float ShadowDiameter = 1.15f;
        public const float ShadowHeightFalloff = 0.55f; // 1 / (1 + f * yukseklik)
        public const float ShadowMinScale = 0.35f;
        public const float ShadowLift = 0.02f;
    }
}
