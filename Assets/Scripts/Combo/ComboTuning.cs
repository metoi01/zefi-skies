namespace Bendrunner.Combo
{
    /// <summary>
    /// Kombo (carpan + gokkusagi) sistemi sayilarinin TEK yeri. Hareket sureleri yok: her gecis bir yayla
    /// (Core.Motion.SpringPresets) surulur; buradaki hizlar "faz ilerletme" hizidir (tur/sn), sure degil.
    /// </summary>
    public static class ComboTuning
    {
        // --- Seviye esleme ---------------------------------------------------------
        public const int MaxLevel = 5;
        /// <summary>Near-miss carpani 1 iken seviye 0; her +1 carpan +1 seviye.</summary>
        public const int BaseMultiplier = 1;
        /// <summary>Fever acikken seviyeye eklenen (ust sinir MaxLevel).</summary>
        public const int FeverBonus = 1;

        // --- Esikler (seviye) ------------------------------------------------------
        public const int TrailMinLevel = 2;
        public const int TintMinLevel = 3;
        public const int VignetteMinLevel = 4;
        public const int BadgeColorMinLevel = 3;
        public const int BadgeRingMinLevel = 4;

        // --- Ekran tonu (gok + bulut) ---------------------------------------------
        /// <summary>Seviye basina renk dongusu hizi (tur/sn); indeks = seviye. Yavas: tam tur 12-33 sn.</summary>
        public static readonly float[] PhaseRevPerSec = { 0f, 0f, 0f, 0.03f, 0.05f, 0.08f };
        /// <summary>Fotosensitivite ust siniri: hicbir durumda faz bundan hizli donmez.</summary>
        public const float MaxPhaseRevPerSec = 0.25f;
        /// <summary>Seviye basina tema -> kombo tonu karisim hedefi (0..1); indeks = seviye.</summary>
        public static readonly float[] TintAmount = { 0f, 0f, 0f, 0.12f, 0.19f, 0.26f };
        /// <summary>Bulutlar gogun bu kesri kadar kayar (yakin plan sakin kalsin).</summary>
        public const float CloudTintFactor = 0.6f;
        /// <summary>ReducedMotion: ton tek adimda ve bu kesirle (soluk), faz donmez.</summary>
        public const float ReducedTintFactor = 0.5f;
        /// <summary>Faz bu kadar basamaga yuvarlanir; gok dokusu yalniz basamak degisince boyanir.</summary>
        public const int PhaseSteps = 48;
        /// <summary>Karisim miktari bu kadar basamaga yuvarlanir (SkyController/CloudField).</summary>
        public const int TintSteps = 64;

        // --- Vinyet ----------------------------------------------------------------
        /// <summary>Seviye basina vinyet opakligi; indeks = seviye. ReducedMotion'da kapali.</summary>
        public static readonly float[] VignetteAlpha = { 0f, 0f, 0f, 0f, 0.07f, 0.11f };
        /// <summary>Vinyet dokusu (ic piksel, dikey ekran). Kenar bandi texel cinsinden.</summary>
        public const int VignetteWidth = 72;
        public const int VignetteHeight = 128;
        public const int VignetteBand = 9;

        // --- Gokkusagi kurdelesi --------------------------------------------------
        // Kamera Pufo'nun arkasinda ve ~5 m yukarida: yolun uzerine yatik iz ekranda yalniz altta ince serit gorunuyordu.
        // Kurdele: Pufo'nun iki yanindan cikan iki KANAT; geriye, disa ve YUKARI kivrilir (yumusak S dalgasi), ekranda
        // Pufo'nun iki yaninda okunur. Her kanat tek seritli dokulu bir kurdele (6 renk dokunun enine piksel basamaklari),
        // boylece quad butcesi renk sayisina bolunmez.
        public const int TrailStripes = 6;
        /// <summary>Kanat (kurdele) sayisi: 2 = Pufo'nun iki yani.</summary>
        public const int TrailRibbons = 2;
        /// <summary>Quad butcesi (kurdele x segment).</summary>
        public const int TrailMaxQuads = 60;
        public const int TrailMaxSegments = TrailMaxQuads / TrailRibbons;
        /// <summary>Kurdele uzunlugu (m, kosu ekseninde): seviye 2'de kisa, 5'te uzun. Kamera yakin duzlemi ~3,7 m geride.</summary>
        public const float TrailLengthMin = 1.1f;
        public const float TrailLengthMax = 2.5f;
        /// <summary>ReducedMotion: kisa, dalga durur.</summary>
        public const float TrailLengthReduced = 0.9f;
        /// <summary>Kurdele genisligi (m; 6 renk birlikte).</summary>
        public const float TrailRibbonWidthMin = 0.3f;
        public const float TrailRibbonWidthMax = 0.48f;
        /// <summary>Kanat baglanti noktasi: govde yaninda (x) ve baglanti yuksekligi farki (y, anchor'a gore).</summary>
        public const float TrailAttachX = 0.4f;
        public const float TrailAttachY = 0.1f;
        /// <summary>Kuyrukta disa acilma (m; kok u ile).</summary>
        public const float TrailFlareMin = 0.35f;
        public const float TrailFlareMax = 0.8f;
        /// <summary>Kuyrukta yukselme (m): geri giderken kalkar (kamera acisindan Pufo'nun yaninda kalir).</summary>
        public const float TrailRiseMin = 0.55f;
        public const float TrailRiseMax = 1.35f;
        /// <summary>S dalgasi: boy boyunca dalga sayisi, genlik (m; kuyruga dogru buyur), faz hizi (rad/sn, sabit).</summary>
        public const float TrailWaves = 1.25f;
        public const float TrailWaveAmpMin = 0.08f;
        public const float TrailWaveAmpMax = 0.2f;
        public const float TrailWaveRate = 5f;     // ~0,8 tur/sn: hareket, yanip sonme degil (renkler sabit)
        /// <summary>Gecikme yaylari: bas ~TrailFreqHead Hz, kuyruk ~TrailFreqTail Hz (zeta TrailZeta): serit degisiminde kuyruk kivrilir.</summary>
        public const float TrailFreqHead = 7f;
        public const float TrailFreqTail = 1.8f;
        public const float TrailZeta = 0.75f;
        /// <summary>Egim duvari: omurganin bastan sapmasi &lt;= bastan uzaklik x bu.</summary>
        public const float TrailMaxSlope = 0.6f;
        /// <summary>Kuyrukta genislik bu kesre iner.</summary>
        public const float TrailTailWidth = 0.45f;
        /// <summary>Izin Pufo tabanindan yuksekligi ve govde icinden baslama payi (m).</summary>
        public const float TrailHeight = 0.32f;
        public const float TrailStartBack = 0.15f;
        /// <summary>Kurdele kameranin yakin duzlemine bundan yakin gelmez (m; Viewer verilince itilir).</summary>
        public const float TrailNearMargin = 0.6f;
        /// <summary>Opaklik: seviye 2 -> 5, Fever'da tam. Kuyrukta TrailTailFade kadar solar.</summary>
        public const float TrailAlphaMin = 0.88f;
        public const float TrailAlphaMax = 0.95f;
        public const float TrailAlphaFever = 1f;
        public const float TrailTailFade = 0.4f;
        public const float TrailFeverWidth = 1.15f;
        /// <summary>Fever'da renkler CoinLight'a bu kadar acilir (parlak).</summary>
        public const float TrailFeverLift = 0.18f;

        // --- Rozet -----------------------------------------------------------------
        public const float BadgeScaleMin = 1.0f;
        public const float BadgeScaleMax = 1.6f;
        /// <summary>Rozet halkasi ve renk dongusu (tur/sn; yalniz rozet, ekran geneli degil).</summary>
        public const float BadgeRingRevPerSec = 0.18f;
        /// <summary>Artista halka "dalgasi": durtu (birim/sn) ve surtunme (yay sertligi 0).</summary>
        public const float BadgeBurstImpulse = 2.6f;
        public const float BadgeBurstDamping = 5.2f;
        public const float BadgeRingSize = 92f;

        // --- Ses -------------------------------------------------------------------
        /// <summary>Seviye atlayinca perde = SemitoneRatio ^ seviye (yarim ton basamak).</summary>
        public const float SemitoneRatio = 1.0594631f;
    }
}
