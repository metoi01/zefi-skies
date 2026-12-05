namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Gecilebilirlik kuralinin ayar sabitleri. Hepsi ONERI; yapimci degistirebilir.
    /// Birim: metre (m), saniye (sn).
    /// </summary>
    public static class PassabilityTuning
    {
        /// <summary>Serit sayisi (x = -4, 0, 4).</summary>
        public const int LaneCount = 3;

        /// <summary>Tek serit degisimi icin gereken sure. PlayerController SmoothDamp 0.15 sn; yerlesme payiyla 0.35 sn.</summary>
        public const float DefaultSwitchSeconds = 0.35f;

        /// <summary>
        /// Serit degisiminin (SwitchSeconds suren) ilk bu kesrinde oyuncu hala KAYNAK seridin engel izinde sayilir.
        /// Gercek serit yayindan olculdu (ayar): engel kutusu 3,4 m genis (WorldLayout.ObstacleWidth,
        /// yarim 1,7) + oyuncu yaricapi 0,5 = 2,2 m; serit arasi 4 m oldugundan oyuncu kaynak engel izinden yolun %55'inde
        /// cikar. LaneMotor yayiyla (PlayerTuning m 0,45, k 156, c 13,78; durgun baslangictan sayisal integral) bu
        /// 0,0890 sn = 0,35 sn'nin %25,4'u; yukari yuvarlanip 0,26 (onceki 0,24 ~0,085 sn diye
        /// yanlis yuvarlanmisti). (Eski deger 0,3; eski yorum yarim genisligi 0,5 m sayiyordu.)
        /// </summary>
        public const float SourceLaneClearFraction = 0.26f;

        /// <summary>
        /// Serit degisiminin bu kesrinden sonra oyuncu HEDEF seridin engel izine girmis sayilir.
        /// Gercek serit yayindan olculdu (ayar): hedef engel izine yolun %45'inde (4 - 2,2 = 1,8 m)
        /// girilir; LaneMotor yayiyla 0,0749 sn = 0,35 sn'nin %21,4'u (asagi yuvarlanip 0,21). Eski 0,5 iyimserdi: bagimsiz oyuncu benzetimi
        /// (Tests/EditMode/Chunks/PlayerSim) 3000 rastgele composer ciftinde 2 olum buldu; 0,26 / 0,21 ile 0 olum ve
        /// eski 16 el yapimi parca 10/17/24 m/sn'de gecilebilir kalir. Test: WorldVarietyFixTests.Sim_3000RandomFuzzPairs_NoDeaths.
        /// </summary>
        public const float DestLaneClearStartFraction = 0.21f;

        // BILINEN BOSLUK: kare alti pencere. Kural, baslangic penceresi bir kareden kisa
        // (ornek ~0,18 m = 20,8 m/sn'de ~9 ms) serit degisimlerini kabul edebilir; prev'in her cikis seridinden ayri
        // baslayan bagimsiz oyuncu benzetimi 1000 ciftte 2/7752 olum buldu. Zamanlama bandi (v x tau, tau 0,03-0,06 sn)
        // bu olumleri 0'a indirdi ama eski el yapimi parcalari (T2_Slalom/Zigzag/Crossfire @24) ve eski prefab listesini
        // (6 -> 8) bozdugu icin eklenmedi. Tarama: WorldVarietyFixTests.Sim_PerExitLane_* ([Explicit]).

        /// <summary>Oyuncu yaricapi (CharacterController radius 0.5): engelin onune ve arkasina eklenen pay.</summary>
        public const float ObstacleMarginMeters = 0.5f;

        /// <summary>
        /// Giris/cikis guvenli serit penceresi: parcanin ilk/son bu kadar metresinde hic engel olmayan serit "guvenli" sayilir.
        /// Ayni zamanda oyuncunun onceden serit degistirebilecegi bakis payidir.
        /// </summary>
        public const float EdgeWindowMeters = 4.5f;

        /// <summary>Gecilebilirlik hesabinin z izgara adimi (muhafazakar yuvarlama).</summary>
        public const float GridStepMeters = 0.25f;

        /// <summary>
        /// Ayni seritte Low (zipla) ve High (egil) engel arasindaki bosluk hiz x bu sureden kisaysa
        /// ikisi birlikte "gecilemez" sayilir (ziplayip hemen egilmek mumkun degil).
        /// </summary>
        public const float ActionGapSeconds = 0.5f;

        /// <summary>tileLength ile ayni (tileManagerObjectPooling.cs: 19).</summary>
        public const float DefaultChunkLength = 19f;

        // ---- Dunya cesitliligi (dunya cesitliligi tasarimi) ----

        /// <summary>Yercekimi (m/sn^2).</summary>
        public const float Gravity = 9.81f;

        /// <summary>
        /// Ziplama baslangic hizi (m/sn): tepe 1,49 m, havada T_air = 2 x JumpV0 / g = 1,101 sn (12 m/sn'de ~13,2 m,
        /// 26 m/sn'de ~28,6 m). 6 -> 5,4: engeller tek uzun ziplamayla fazla kolay geciliyordu. Alt sinir 5,245: v_lo'da
        /// GapMaxMeters'lik bosluk ziplanmali. Oyuncu tarafi PlayerTuning.BaseJumpForce bu sabite baglidir.
        /// </summary>
        public const float JumpV0 = 5.4f;

        /// <summary>Tepki payi (sn): kaliplar arasi bosluk >= v x ReactSeconds; d_trig ve slalom kurallarinda.</summary>
        public const float ReactSeconds = 0.45f;

        /// <summary>Sersemleme sonrasi hiz carpani.</summary>
        public const float StumbleSpeedFactor = 0.65f;

        /// <summary>BoostPad hiz carpani.</summary>
        public const float BoostFactor = 1.3f;

        /// <summary>Kosu taban hizi (m/sn): v_lo = StumbleSpeedFactor x BaseRunSpeed.</summary>
        public const float BaseRunSpeed = 12f;

        /// <summary>
        /// Kosu tavan hizi (m/sn): v_hi = MaxRunSpeed x BoostFactor. Oyunun hiz tavani (PlayerTuning.MaxSpeedCap 26) ve
        /// payi kapsar; parcalar bu hiza dek dogrulanir. 28 olamaz: B5_SlalomSprint 57 m'lik parcaya sigmaz.
        /// </summary>
        public const float MaxRunSpeed = 27f;

        /// <summary>En dusuk tasarim hizi v_lo = 0,65 x 12 = 7,8 m/sn.</summary>
        public const float VLo = StumbleSpeedFactor * BaseRunSpeed;

        /// <summary>En yuksek tasarim hizi v_hi = 27 x 1,3 = 35,1 m/sn.</summary>
        public const float VHi = MaxRunSpeed * BoostFactor;

        /// <summary>Gap uzunlugu alt siniri (m), tier 1.</summary>
        public const float GapMinMeters = 4f;

        /// <summary>Gap uzunlugu ust siniri (m), tier 2: v_lo'da G + 1 + 0,3 v &lt;= v T_air -&gt; G &lt;= 5,25.</summary>
        public const float GapMaxMeters = 5f;

        /// <summary>Gap kuralinda kalkis payi (m): G + GapTakeoffMeters + GapReactSeconds x v &lt;= v x T_air.</summary>
        public const float GapTakeoffMeters = 1f;

        /// <summary>Gap kuralinda zamanlama payi (sn).</summary>
        public const float GapReactSeconds = 0.3f;

        /// <summary>Ayni seritte iki ziplama eylemi arasi >= v x (T_air + JumpChainPad).</summary>
        public const float JumpChainPad = 0.2f;

        /// <summary>
        /// Ziplama ritmi kaliplarinda (Phrase.JumpRhythm) ziplama inisinden sonraki egilme icin tepki suresi (sn): Low
        /// satiri ortasindan High satiri basina 0,5 T_air + bu. Gecilebilirlik kurali ActionGapSeconds (0,5) aynen kalir;
        /// 0,8 yalniz ritim kaliplarinin yerlesimi (PlayerSim: dalisla 0,5 de gecilir, 0,8 insan icin rahat ritim).
        /// </summary>
        public const float RhythmReactSeconds = 0.8f;

        /// <summary>Ziplama ritmi kaliplarinda ilk satirin z'si (m, parca basina gore).</summary>
        public const float RhythmStartMeters = 6f;

        /// <summary>
        /// Ziplama ritmi: satir z = RhythmStartMeters + Z (sn) x (vMax + RhythmSpeedPad); pay kural esiginin ustunde tutar.
        /// Pay x (T_air + JumpChainPad) Low derinligini (0,7 m) asmali: 0,5 x 1,423 = 0,71 idi; T_air 1,101 ile 0,5 x 1,301 =
        /// 0,65 &lt; 0,7 olur ve ritim kalibi vMax'ta zincir kuralini kaybeder. 0,6 x 1,301 = 0,78.
        /// </summary>
        public const float RhythmSpeedPad = 0.6f;

        /// <summary>Ziplama ritmiyle ilk karsilasma (bolge &lt;= RhythmEarlyMaxZone): ardisik ziplamalar arasina ek pay (sn).</summary>
        public const float RhythmEarlyExtraSeconds = 0.15f;
        public const int RhythmEarlyMaxZone = 2;

        /// <summary>Ilk bolgelerde satir araligi carpani: (T_air + JumpChainPad + ek) / (T_air + JumpChainPad).</summary>
        public static readonly float RhythmEarlyScale =
            (AirTime(JumpV0) + JumpChainPad + RhythmEarlyExtraSeconds) / (AirTime(JumpV0) + JumpChainPad);

        /// <summary>Iki ziplama engeli tek ziplamaya sigar: zEnd2 - zStart1 &lt;= v_lo x T_air - SingleJumpPadMeters.</summary>
        public const float SingleJumpPadMeters = 1f;

        /// <summary>Hava penceresi sonuna eklenen pay (m).</summary>
        public const float AirWindowPad = 3f;

        /// <summary>
        /// Not: firlatma (SpringPad/Ramp) sonrasi suzulme inisi en cok ~v x 0,5 m oteye atar;
        /// hava penceresi sonuna v x GlideSecondsPad eklenir. Firlatma sonrasi suzulme kapatilirsa bu pay kaldirilabilir.
        /// </summary>
        public const float GlideSecondsPad = 0.5f;

        /// <summary>SpringPad firlatma hizi (m/sn): tepe 4,0 m, havada 1,81 sn.</summary>
        public const float SpringV0 = 8.86f;

        /// <summary>Ramp firlatma hizi (m/sn): tepe 3,0 m, havada 1,56 sn.</summary>
        public const float RampV0 = 7.67f;

        /// <summary>BoostPad coin koridoru suresi (sn): tum seritler [z, z + 1,3 v x 1,5] engelsiz.</summary>
        public const float BoostCorridorSeconds = 1.5f;

        /// <summary>Bu hizin ustunde BoostPad yalniz coin verir, hiz vermez (m/sn).</summary>
        public const float BoostMaxSpeed = 20f;

        /// <summary>Hareketli engel tetik payi (m): d_trig >= v x (ReactSeconds + DefaultSwitchSeconds) + TriggerPadMeters.</summary>
        public const float TriggerPadMeters = 2f;

        /// <summary>Tunnel girisi onunde [z - v x TunnelLeadSeconds, z] ayni seritte Low ve Gap yasak.</summary>
        public const float TunnelLeadSeconds = 0.8f;

        /// <summary>Tunnel uzunlugu (m).</summary>
        public const float TunnelMinMeters = 6f;
        public const float TunnelMaxMeters = 12f;

        /// <summary>Engel z derinlikleri (collider D, m). Block/Low/High: ChunkLibrary.</summary>
        public const float SpringPadDepth = 1.2f;
        public const float RampDepth = 4f;
        public const float BoostPadDepth = 2f;
        public const float DropDepth = 1.4f;

        /// <summary>Standart parca uzunlugu ve set-piece uzunluklari (19/38/57).</summary>
        public const float SetPieceLengthShort = 2f * DefaultChunkLength;
        public const float SetPieceLengthLong = 3f * DefaultChunkLength;

        /// <summary>Standart parcada kalip penceresi [5, 14] = [EdgeWindow + pay, Length - EdgeWindow - pay].</summary>
        public const float PhraseWindowStart = EdgeWindowMeters + ObstacleMarginMeters;
        public const float PhraseWindowEnd = DefaultChunkLength - EdgeWindowMeters - ObstacleMarginMeters;

        // ---- Carpisma siniflandirmasi (StrikeClassifier) ----

        /// <summary>Onden giris toleransi (m): prevPos.z + r &lt;= box.zMin + FrontEntryTolerance -&gt; onden girdi.</summary>
        public const float FrontEntryTolerance = 0.05f;

        /// <summary>Yanal ortusme bu degerden kucukse onden carpma bile koseden siyirmadir (m).</summary>
        public const float CrashOverlapMeters = 0.6f;

        /// <summary>Oyuncu bu y'nin altina duserse Gap dususu (m).</summary>
        public const float GapFallY = -0.3f;

        /// <summary>Ustten giris toleransi (m): prevY &gt;= box.yMax - TopEntryTolerance -&gt; ustten girdi (Stumble).</summary>
        public const float TopEntryTolerance = 0.1f;

        // ---- Yuksek rotalar: Vagon (yuksek rota tasarimi) ----

        /// <summary>Serit merkezleri arasi (m): serit x = (Lane - 1) x LaneSpacing (WorldLayout.LaneX ile ayni).</summary>
        public const float LaneSpacing = 4f;

        /// <summary>Guverte yarim genisligi (m) = WorldLayout.ObstacleWidth / 2: oyuncu merkezi |x - seritX| &lt;= bu iken guvertede.</summary>
        public const float DeckHalfWidth = 1.7f;

        /// <summary>Guverte ust yuzu (m) = Block yuksekligi: Yuksek Ziplama (tepe 2,2) vagona cikaramaz; tek giris rampa.</summary>
        public const float DeckTopY = 2.5f;

        /// <summary>On/arka rampa uzunlugu (m): egim atan(2,5 / 6) = 22,6 derece.</summary>
        public const float DeckRampMeters = 6f;

        /// <summary>Vagon uzunlugu (rampa dahil) alt ve ust siniri (m).</summary>
        public const float DeckMinMeters = 12f;
        public const float DeckMaxMeters = 30f;

        /// <summary>Rampasiz uctan dusus suresi sqrt(2 x DeckTopY / g) = 0,714 sn.</summary>
        public static readonly float DeckDropSeconds = (float)System.Math.Sqrt(2.0 * DeckTopY / Gravity);

        // ---- Turetilmis degerler ----

        /// <summary>Havada kalma suresi T_air(v0) = 2 v0 / g.</summary>
        public static float AirTime(float v0)
        {
            return 2f * v0 / Gravity;
        }

        /// <summary>Normal ziplamada havada kalma (1,101 sn).</summary>
        public static float JumpAirTime { get { return AirTime(JumpV0); } }
    }
}
