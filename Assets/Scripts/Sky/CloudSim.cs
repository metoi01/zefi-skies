using System.Collections.Generic;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>Bir bulut katmaninin yerlesim ve hareket sabitleri (CloudField ve testler ayni tabloyu okur).</summary>
    public struct CloudLayerSpec
    {
        public int Count;
        public float DepthMin, DepthMax;     // geri donusum esigi ve ust sinir
        public float SpawnMin, SpawnMax;     // yeniden dogus araligi
        public float YMin, YMax;
        public float Width;                  // dunya birimi (ortalama)
        public float Drift;                  // m/sn sabit yana surukleme
        public float LatMin, LatMax;         // yanal konum: gorunur yari genisligin kesri
        public bool OutwardDrift;            // true: yoldan disari dogru
        public float EnvelopeX, EnvelopeY;   // hareketle (uzama, kabarma) buyuyen en genis ayak izi carpani
        public float DepthGap;               // iki bulut icin z'de en az ayrim (ayni bantta kesisim sayilir), m
        public bool SeparateOnScreen;        // true: katman ici bulutlar yasam boyu ekranda birbirine girmez
    }

    /// <summary>Dunya nesnesinin dunya eksenli kutusu (ada, dekor yuvasi, yol koridoru): bulut yerlesimi bunlari dislar.</summary>
    public struct CloudBlocker
    {
        public Vector3 Min, Max;
    }

    /// <summary>Bulut yerlesiminin dislanacak kutularini verir (CloudField bunu dunya akisi ve dekordan kurar).</summary>
    public interface ICloudBlockerSource
    {
        /// <summary>Kutulari dunya konumunda listeye ekler (liste onceden temizlenmistir).</summary>
        void Collect(List<CloudBlocker> into);
    }

    /// <summary>
    /// Bulut alaninin SAF mantigi (Unity nesnesi yok; EditMode'da dogrudan test edilir): bulut durumu, hareket ve
    /// yerlesim kurallari. Konumlar origin (Follow = kamera) cevresinde: x = yana, y = yukari, derinlik = ileri (+Z).
    /// Istisna: yakin katmanin x'i DUNYA x'idir (kameradan bagimsiz, ada ve dekor gibi yerinde durur); kamera serit
    /// degistirirken yakin bulutlar dunyayla birlikte paralaksla kayar (<see cref="NearFollowsCamera"/> = false).
    ///
    /// Kok neden (teshis): eski yerlesim her bulutu bagimsiz rastgele atiyordu; ayni katmanda bulutlar ust uste bini-
    /// yor (kume yigilmasi), yakin katman (dunyaya sabit, adalarla ayni hizda) adalarin ve yol koridorunun icinden geciyor,
    /// orta/uzak katman ada akisinin (en cok ~200 m) icinde kalip adalar duzlemlerini kesiyordu (derinlik testli
    /// bulut + opak ada = sert kesik cizgi). Yeni kurallar:
    ///   1. Derinlik bantlari: katman araliklari ayrik; yakin 3..48, orta ve uzak ada akisinin (IslandHorizon) ve
    ///      ufuk nesnelerinin duzleminin (BackdropDepth) disinda. Ayni katmanda iki bulut ayni derinlik bandinda
    ///      (DepthGap) ust uste binmez.
    ///   2. Katman ici ekran ayrimi (yakin, orta): sabit kamerada yasam boyu (derinlik azalirken, surukleme dahil)
    ///      ayak izleri ekranda ayri. Farkli katmanlarda onde olan arkadakini orter (kesismez). Kamera yanal
    ///      giderken derinligi farkli iki yakin bulutun paralaksla ust uste binmesi dogaldir (onde olan orter).
    ///   3. Dislama kutulari (ada, dekor yuvasi, yol koridoru): bulut 3B kutusu bunlarla kesismez; yakin katman
    ///      dunyaya sabit oldugundan dogum aninda bir kez, orta/uzak icin adalarin duzlemden gecis tahminiyle denetlenir.
    /// Uygun yer bulunamazsa bulut "bekler" (gizli, konumu ilerler) ve her karede birkac aday daha dener: kesisimli
    /// yerlesim yok, ve yerlesim maliyeti kareler arasina yayilir (en kotu kare ~1 ms altinda).
    /// Calisma zamani dogrulamasi (dunya degisti: yeni kosu, yeni ada): kare basina BIR bulut taranir; kural ihlali
    /// bulunursa bulut yay (AirySoft) ile solar, yeni yerinde yayla belirir (ReducedMotion'da aninda, solma yok).
    /// Ayni tohum ayni gokyuzu yalniz ayni dt dizisinde ve ayni dunyada (dogrulama dunyaya ve kareye bagli).
    /// </summary>
    public sealed class CloudSim
    {
        public const int FarCount = 4;
        public const int MidCount = 6;
        public const int NearCount = 12;
        public const int MaxClouds = FarCount + MidCount + NearCount;

        public const int LayerFar = 0;
        public const int LayerMid = 1;
        public const int LayerNear = 2;

        /// <summary>Katman paralaks carpanlari: oyun hizinin kesri olarak bulut ilerlemesi.</summary>
        public static readonly float[] Parallax = { 0.05f, 0.25f, 1.0f };

        /// <summary>
        /// Dunya akisinin kamera onunde ulasabildigi en uzak ada derinligi, WorldStreamer'dan turetilir: ilk parcadan
        /// (AheadCount + 1) x DefaultChunkLength, uzun (3 x 19 m) son parca, BehindKeep ve kamera-oyuncu mesafesi payi.
        /// AheadCount WorldStreamer'da ornek alani (varsayilan 6); CloudPlacementTests ayni degeri dogrular.
        /// Olculen: ~170 m tipik. Orta ve uzak katman bunun otesinde: ada bu katmanlarin duzlemlerinden hic gecmez.
        /// </summary>
        public const int WorldAheadCount = 6;
        public const float IslandHorizon = (WorldAheadCount + 1) * Bendrunner.Core.Chunks.PassabilityTuning.DefaultChunkLength
            + Bendrunner.Core.Chunks.PassabilityTuning.DefaultChunkLength * 3f + 12f;

        /// <summary>Ufuk nesnelerinin (gunes, dev nesneler, aurora) kameraya uzakligi (BiomeBackdrop.Depth ile ayni).</summary>
        public const float BackdropDepth = 300f;

        // tan(17,8 derece): 9:16 dikey ekranda 60 derece dikey FOV icin yari gorunur genislik / derinlik.
        public const float HalfWidthPerDepth = 0.33f;

        /// <summary>En az bos aralik (m): kutu ve bulut arasinda.</summary>
        public static float Clearance = 1.5f;

        /// <summary>
        /// true: yakin bulutlar kamerayla yanal gider (eski davranis). Serit degisiminde kamera x'i ~6 m kayar, dunya
        /// (ada, dekor) yerinde kalir: bu durumda dislama payi CameraSwayAllowance kadar sisirilmek zorunda.
        /// false (varsayilan): yakin bulut x'i dunyada sabit; sallanti payi gerekmez.
        /// </summary>
        public static bool NearFollowsCamera = false;

        /// <summary>
        /// Kamera kaymasi payi (m): yakin bulutlar kamerayla gidiyorsa serit-serit x kaymasi + one gecme (~8 m);
        /// dunyada sabitken yalniz y ve z (kamera y takibi, one gecme payi).
        /// </summary>
        public static float CameraSwayAllowance { get { return NearFollowsCamera ? LaneSwayAllowance : 0f; } }
        public const float LaneSwayAllowance = 8f;

        /// <summary>Kamera dikey takibi (followY) ve bulut-kutu y payi (m).</summary>
        public const float CameraYAllowance = 1f;

        /// <summary>Kamera one gecme payi (m): yakin bulutun dunya z'si bu kadar kayabilir.</summary>
        public const float CameraZAllowance = 2f;

        /// <summary>Katman ici ekran ayrimi payi (tan birimi, ~0,7 derece).</summary>
        public static float ScreenMargin = 0.012f;

        /// <summary>Ayni anda (kare basina) bekleyen bulut icin denenecek aday sayisi: maliyeti kareler arasina yayar.</summary>
        public const int AttemptsPerFrame = 3;

        /// <summary>
        /// Dogumda kabul sinirina ek pay: aday kural sinirinin tam ustunde (milimetre) kabul edilirse, kayan nokta
        /// yuvarlamasiyla (iki bulutun x'i farkli buyuklukte) sonradan sinirin altina dusebilir. Pay bunu onler.
        /// </summary>
        public const float SpawnExtraClearance = 0.25f;
        public const float SpawnScreenSlack = 1.15f;

        /// <summary>Hareketsiz bakimda (ReducedMotion) bekleyen bulutun deneme sayisi ve denemeler arasi sure (sn).</summary>
        public const int InstantAttempts = 24;
        public const float InstantRetrySeconds = 0.2f;

        /// <summary>Ilk yerlesimin (Build, bir kez) bulut basina aday sayisi: yer bulunamazsa sonradan yer degistirmesin.</summary>
        public const int BuildAttempts = 600;

        // Katmanlar: eski gorunumu korumak icin orta ve uzak katman, ufuk acisini ve boyutunu koruyarak ada akisinin
        // otesine tasindi (orta 105 m -> 248 m: x2,36; uzak 205 m -> 353 m: x1,72; genislik, y ve surukleme ayni oranda).
        public static readonly CloudLayerSpec[] Layers =
        {
            new CloudLayerSpec { Count = FarCount,  DepthMin = 326f, DepthMax = 390f, SpawnMin = 326f, SpawnMax = 390f, YMin = -7f,  YMax = 38f, Width = 129f, Drift = 0.86f, LatMin = 0f,   LatMax = 1.1f, EnvelopeX = 1f,    EnvelopeY = 1f,    DepthGap = 14f, SeparateOnScreen = false },
            new CloudLayerSpec { Count = MidCount,  DepthMin = 212f, DepthMax = 285f, SpawnMin = 212f, SpawnMax = 285f, YMin = -14f, YMax = 75f, Width = 76f,  Drift = 2.4f,  LatMin = 0f,   LatMax = 1.2f, EnvelopeX = 1.15f, EnvelopeY = 1.15f, DepthGap = 12f, SeparateOnScreen = true },
            new CloudLayerSpec { Count = NearCount, DepthMin = 3f,   DepthMax = 48f,  SpawnMin = 30f,  SpawnMax = 48f,  YMin = -20f, YMax = 3f,  Width = 6f,   Drift = 0.6f,  LatMin = 0.5f, LatMax = 1.7f, EnvelopeX = 1.4f,  EnvelopeY = 1f,    DepthGap = 2.5f, OutwardDrift = true, SeparateOnScreen = true }
        };

        /// <summary>Bir bulutun durumu (CloudField gorunumu bunu okur).</summary>
        public sealed class Cloud
        {
            public int Layer;
            public int Shape;
            public int Generation;
            public bool Flip;
            public bool Active;          // yerlesmis ve gorunur (solma sirasinda da true)
            public bool Pending;         // yer araniyor: gizli, konumu ilerler, her karede aday denenir
            public bool Retiring;        // kural ihlali: yayla soluyor, solunca yeniden yerlesecek
            public float PendDepth;      // bekleyenin hedef derinligi (<0: dogus araligindan rastgele)
            public int PendSide;         // bekleyenin zorunlu kenari (0: yok)
            public float RetryIn;        // hareketsiz bakimda: sonraki denemeye kalan sure (sn)
            public float Fade;           // gorunurluk (0..1), yaydan
            public float Scale;
            public float X, Y, Depth;    // X: yakin katmanda dunya x'i, digerlerinde origin'e gore
            public byte Tint;            // ton sapmasi (0,96..1,0 x 255)
            // Ayak izi (en genis zarf): merkezden kayma ve yari boyutlar (m)
            public float CX, CY, HW, HH;
        }

        public readonly Cloud[] Clouds = new Cloud[MaxClouds];

        /// <summary>Kurala uymadigi icin elenen aday sayisi (izleme).</summary>
        public int RejectedCandidates { get; private set; }

        /// <summary>
        /// Calisirken kural ihlali bulunup bulutun yeniden yerlestirilme sayisi (yeni kosu ile dunya degisti, kamera
        /// kaydi). Degismeyen dunyada ve gercekci kamerada ~0 olmali: yerlesim kurallari tek basina yeter.
        /// </summary>
        public int ForcedRespawns { get; private set; }

        /// <summary>ForcedRespawns nedenleri (izleme): dislama kutusu, bulut cifti.</summary>
        public int ForcedByBlocker { get; private set; }
        public int ForcedByPair { get; private set; }

        /// <summary>Yer bekleyen (gizli) bulut sayisi (anlik).</summary>
        public int SleepingCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Clouds.Length; i++) if (!Clouds[i].Active) n++;
                return n;
            }
        }

        /// <summary>
        /// true (ReducedMotion): yakin katman gizlenir. Dunya akmaya devam eder ama azaltilmis harekette bulutlar kameraya
        /// gore sabit kalir; kameraya sabit bir yakin bulut dunyanin (ada, dekor) icinden gecer ve her gecis yer
        /// degistirme (ani ziplama) demek olurdu. Orta ve uzak katman ada akisinin otesinde: sabit kalir, kesismez.
        /// </summary>
        public bool HideNear;

        private readonly ShapePicker[] _pickers = new ShapePicker[3];
        private readonly Core.Motion.Spring[] _fade = new Core.Motion.Spring[MaxClouds];
        private readonly Cloud _trial = new Cloud();
        private readonly Cloud _best = new Cloud();
        private readonly List<CloudBlocker> _blockers = new List<CloudBlocker>(96);
        private readonly List<ICloudBlockerSource> _sources = new List<ICloudBlockerSource>(4);
        private SkyRng _rng;
        private float _blockerAge = 99f;
        private int _scan;

        public CloudSim(int seed)
        {
            _rng = new SkyRng(seed);
            _pickers[LayerFar] = new ShapePicker(CloudField.FarPool, seed + 1);
            _pickers[LayerMid] = new ShapePicker(CloudField.MidPool, seed + 2);
            _pickers[LayerNear] = new ShapePicker(CloudField.NearPool, seed + 3);
        }

        public void AddBlockerSource(ICloudBlockerSource s)
        {
            if (s != null && !_sources.Contains(s)) _sources.Add(s);
        }

        public IReadOnlyList<CloudBlocker> Blockers { get { return _blockers; } }

        /// <summary>Ilk yerlesim: katman icinde derinlik tabakalara bolunur; yerlesemeyen bulut bekler.</summary>
        public void Build(Vector3 origin)
        {
            RefreshBlockers();
            int idx = 0;
            for (int layer = 0; layer < Layers.Length; layer++)
            {
                for (int i = 0; i < Layers[layer].Count; i++)
                {
                    var c = new Cloud { Layer = layer, Shape = -1, Fade = 1f };
                    _fade[idx] = Core.Motion.SpringPresets.Create(Core.Motion.SpringPreset.AirySoft, 1f);
                    Clouds[idx++] = c;
                    float slice = (i + _rng.Next01()) / Layers[layer].Count;
                    c.PendDepth = Mathf.Lerp(Layers[layer].DepthMin, Layers[layer].DepthMax, slice);
                    c.PendSide = 0;
                    c.Pending = true;
                    if (!TrySpawn(c, origin, BuildAttempts, true)) c.Fade = 0f; // ilk yerlesim bir kez: cok aday (sonradan yer degistirme ReducedMotion sozlesmesine aykiri)
                }
            }
        }

        /// <summary>Kutu kaynaklarini yeniden toplar (dunya akisi ve dekor degisir; CloudField ~4 Hz cagirir).</summary>
        public void RefreshBlockers()
        {
            _blockers.Clear();
            for (int i = 0; i < _sources.Count; i++) _sources[i].Collect(_blockers);
            _blockerAge = 0f;
        }

        /// <summary>dt kadar ilerletir: konum, yana tasma, yeniden dogus, bekleyenler, kutu dogrulamasi, solma.</summary>
        public void Advance(float dt, float speed, Vector3 origin)
        {
            for (int i = 0; i < Clouds.Length; i++)
            {
                Cloud c = Clouds[i];
                CloudLayerSpec cfg = Layers[c.Layer];
                c.Depth -= speed * Parallax[c.Layer] * dt;
                c.X += DriftDirection(c) * cfg.Drift * dt;
            }
            Maintain(dt, origin, false);
        }

        /// <summary>
        /// Hareketsiz bakim (ReducedMotion'da yalniz bu calisir: konum ilerlemez): kutular degistiyse yeniden toplanir,
        /// kare basina bir bulut dogrulanir, bekleyenler denenir. instant: solma yok, yerlesim aninda.
        /// </summary>
        public void Maintain(float dt, Vector3 origin, bool instant)
        {
            _blockerAge += dt;
            if (_blockerAge >= 0.25f && _sources.Count > 0) RefreshBlockers();

            for (int i = 0; i < Clouds.Length; i++)
            {
                Cloud c = Clouds[i];
                CloudLayerSpec cfg = Layers[c.Layer];

                if (c.Layer == LayerNear)
                {
                    if (HideNear)
                    {
                        // gizli: yer aranmaz, solma yok
                        if (c.Active || c.Pending || c.Retiring) { c.Active = false; c.Pending = false; c.Retiring = false; c.Generation++; }
                        _fade[i].Snap(0f);
                        c.Fade = 0f;
                        continue;
                    }
                    if (!c.Active && !c.Pending) Begin(c, -1f, 0, instant);
                }

                if (c.Pending)
                {
                    if (!instant) TrySpawn(c, origin, AttemptsPerFrame, false);
                    else
                    {
                        // Hareketsiz bakim: yer bulamayan bulut her karede degil, 0,2 sn'de bir dener (maliyet kareye binmez).
                        c.RetryIn -= dt;
                        if (c.RetryIn <= 0f && !TrySpawn(c, origin, InstantAttempts, true)) c.RetryIn = InstantRetrySeconds;
                    }
                }
                else if (c.Retiring)
                {
                    if (instant || c.Fade < 0.04f) Begin(c, c.PendDepth, c.PendSide, instant);
                }
                else
                {
                    float limit = LimitAt(c, cfg);
                    if (c.Depth < cfg.DepthMin) Retire(c, -1f, 0, instant, origin.x);
                    else if (Mathf.Abs(RelX(c, origin.x)) > limit)
                    {
                        if (cfg.OutwardDrift) Retire(c, -1f, 0, instant, origin.x);
                        else Retire(c, c.Depth, -1, instant, origin.x); // gorus alanindan yana cikti: karsi kenardan, ekran disindan girer
                    }
                }

                // Yay: solma ve belirme (hedef 1; bekleyen, solan 0). Solarken alfa yalniz azalir: yay hizi (belirirken yon
                // degisti) alfayi birkac kare yukselmesin.
                Core.Motion.Spring f = _fade[i];
                float target = (c.Active && !c.Retiring) ? 1f : 0f;
                float before = c.Fade;
                if (instant) f.Snap(target);
                else f.Step(target, dt);
                float v = Mathf.Clamp01(f.Value);
                if (c.Retiring && v > before) { f.Snap(before); v = before; }
                c.Fade = v;
            }

            // Calisma zamani dogrulamasi: kare basina bir bulut (dunya degisti ya da kamera kaydi).
            _scan = (_scan + 1) % Clouds.Length;
            Cloud s = Clouds[_scan];
            if (s.Active && !s.Retiring && Violates(_scan, origin))
            {
                ForcedRespawns++;
                Retire(s, -1f, 0, instant, origin.x);
            }
        }

        // Cikan (dogal yeniden dogus) ya da kural ihlali yapan bulut: yayla solar, solunca yeniden yerlesir; instant'ta aninda.
        // Ekranda gorunmeyen bulut solmaz (solacak bir sey yok) ve yeri hemen bosalir: yoksa gorus disi bekleme yogunlugu dusurur.
        private void Retire(Cloud c, float depth, int side, bool instant, float originX)
        {
            if (instant || !IsOnScreen(c, originX, 0.02f)) { Begin(c, depth, side, true); return; }
            c.Retiring = true;
            c.PendDepth = depth;
            c.PendSide = side;
        }

        // Cikan ya da kural ihlali yapan bulutu bekleme durumuna alir (gizli; konum ilerlemeye devam eder).
        private void Begin(Cloud c, float depth, int side, bool instant)
        {
            c.Active = false;
            c.Retiring = false;
            c.Pending = true;
            c.PendDepth = depth;
            c.PendSide = side;
            c.RetryIn = 0f;
            c.Generation++;
            if (instant) c.Fade = 0f;
        }

        /// <summary>Bulutun ayak izi gorus alaninda mi (9:16 dikey: yatay +-0,33, dikey -37..+23 derece; sabit kamera varsayimi). pad: gorus alani payi (tan).</summary>
        public static bool IsOnScreen(Cloud c, float originX, float pad = 0f)
        {
            if (c.Depth < 0.5f) return false;
            float rx = RelX(c, originX);
            float u0 = (rx + c.CX - c.HW) / c.Depth, u1 = (rx + c.CX + c.HW) / c.Depth;
            float v0 = (c.Y + c.CY - c.HH) / c.Depth, v1 = (c.Y + c.CY + c.HH) / c.Depth;
            return u1 > -HalfWidthPerDepth - pad && u0 < HalfWidthPerDepth + pad && v1 > -0.754f - pad && v0 < 0.424f + pad;
        }

        private float Rand(float min, float max) { return _rng.Range(min, max); }

        private static float LimitAt(Cloud c, CloudLayerSpec cfg)
        {
            return c.Depth * HalfWidthPerDepth + 0.62f * cfg.Width * c.Scale + 1f;
        }

        // ---- x cercevesi ----

        private static bool WorldAnchored(Cloud c) { return c.Layer == LayerNear && !NearFollowsCamera; }

        /// <summary>Bulutun kameraya gore x'i (yakin katmanda dunya x'inden kamera x'i cikarilir).</summary>
        public static float RelX(Cloud c, float originX) { return WorldAnchored(c) ? c.X - originX : c.X; }

        /// <summary>Bulutun dunya x'i.</summary>
        public static float WorldXOf(Cloud c, float originX) { return WorldAnchored(c) ? c.X : originX + c.X; }

        /// <summary>Surukleme yonu: yakin katmanda yoldan disari (dunya x'inin isareti), digerlerinde +x.</summary>
        public static float DriftDirection(Cloud c)
        {
            return Layers[c.Layer].OutwardDrift ? (c.X >= 0f ? 1f : -1f) : 1f;
        }

        // ---- yerlesim ----

        /// <summary>
        /// Bekleyen bulutu yerlestirmeyi dener: en cok attempts aday; ilk kurala uyan secilir (uzak katmanda ekran
        /// ayrimi yumusak: en iyisi). Uymazsa bulut bekler, sonraki karede yeniden denenir.
        /// </summary>
        private bool TrySpawn(Cloud c, Vector3 origin, int attempts, bool instant)
        {
            CloudLayerSpec cfg = Layers[c.Layer];
            bool found = false;
            bool haveBest = false;
            int bestScore = int.MaxValue;
            Cloud trial = _trial;
            trial.Layer = c.Layer;
            trial.Shape = -1;
            trial.Active = true;

            for (int a = 0; a < attempts && !found; a++)
            {
                Fill(trial, c.PendDepth, c.PendSide, cfg, origin.x);
                // Dogdugu anda gorus siniri disinda kalan aday hemen yeniden dogar (bos devir): elenir.
                if (Mathf.Abs(RelX(trial, origin.x)) > LimitAt(trial, cfg)) { RejectedCandidates++; continue; }
                if (HardViolations(trial, c, origin) > 0) { RejectedCandidates++; continue; }
                int soft = ScreenOverlaps(trial, c, origin);
                if (cfg.SeparateOnScreen)
                {
                    if (soft > 0) { RejectedCandidates++; continue; }
                    found = true;
                    Copy(trial, c);
                }
                else
                {
                    // Uzak sis katmani: ekran ayrimi yumusak, en az ortusen aday secilir.
                    if (soft < bestScore) { bestScore = soft; Copy(trial, _best); haveBest = true; }
                    if (soft == 0) { found = true; Copy(trial, c); }
                }
            }

            if (!found && haveBest) { found = true; Copy(_best, c); }
            if (!found) return false;

            c.Pending = false;
            c.Retiring = false;
            c.Active = true;
            c.Generation++;
            // Yeni yerinde yayla belirir (Fade 0'dan); Build ve instant'ta aninda.
            Core.Motion.Spring f = _fade[IndexOf(c)];
            f.Snap(instant ? 1f : 0f);
            c.Fade = instant ? 1f : 0f;
            return true;
        }

        private int IndexOf(Cloud c)
        {
            for (int i = 0; i < Clouds.Length; i++) if (Clouds[i] == c) return i;
            return 0;
        }

        private static void Copy(Cloud from, Cloud to)
        {
            to.Shape = from.Shape; to.Flip = from.Flip; to.Scale = from.Scale; to.X = from.X; to.Y = from.Y; to.Depth = from.Depth;
            to.Tint = from.Tint; to.CX = from.CX; to.CY = from.CY; to.HW = from.HW; to.HH = from.HH;
        }

        // Rastgele aday: sekil, olcek, ayna, konum; ayak izi hesaplanir. Yakin katmanda x dunya x'ine cevrilir.
        private void Fill(Cloud t, float depth, int forcedSide, CloudLayerSpec cfg, float originX)
        {
            t.Shape = _pickers[t.Layer].Next();
            t.Scale = _rng.Range(0.8f, 1.25f);
            t.Flip = _rng.Next01() < 0.5f;
            t.Depth = depth >= 0f ? depth : Rand(cfg.SpawnMin, cfg.SpawnMax);

            float half = t.Depth * HalfWidthPerDepth;
            if (forcedSide != 0)
            {
                t.X = forcedSide * (half + 0.6f * cfg.Width * t.Scale);
            }
            else if (cfg.LatMin > 0f)
            {
                float side = _rng.Next01() < 0.5f ? -1f : 1f;
                t.X = side * _rng.Range(cfg.LatMin, cfg.LatMax) * half;
            }
            else
            {
                t.X = _rng.Range(-cfg.LatMax, cfg.LatMax) * half;
            }
            t.Y = _rng.Range(cfg.YMin, cfg.YMax);
            if (WorldAnchored(t)) t.X += originX; // dogumda kameraya gore simetrik, sonra dunyada sabit

            // Ton sapmasi: carpim 1'i asamadigi icin [0,96 .. 1,0] araliginda (yalniz koyulasma yonu).
            t.Tint = (byte)Mathf.RoundToInt(255f * _rng.Range(0.96f, 1f));
            FillExtent(t, cfg);
        }

        /// <summary>Sekil siluetinin sikica kutusundan ayak izi (en genis zarf: uzama ve kabarma dahil).</summary>
        public static void FillExtent(Cloud c, CloudLayerSpec cfg)
        {
            Vector4 e = CloudAtlas.ShapeExtent(c.Shape);
            float w = cfg.Width * c.Scale;
            float h = w * (CloudAtlas.CellH / (float)CloudAtlas.CellW);
            float x0 = c.Flip ? 1f - e.y : e.x;
            float x1 = c.Flip ? 1f - e.x : e.y;
            c.CX = ((x0 + x1) * 0.5f - 0.5f) * w * cfg.EnvelopeX;
            c.HW = (x1 - x0) * 0.5f * w * cfg.EnvelopeX;
            c.CY = ((e.z + e.w) * 0.5f - 0.5f) * h * cfg.EnvelopeY;
            c.HH = (e.w - e.z) * 0.5f * h * cfg.EnvelopeY;
        }

        /// <summary>Bulutun z kalinligi (m): kamera egimiyle yatik duran billboard + bant payi.</summary>
        public static float Thickness(Cloud c) { return 0.5f + 0.14f * c.HH; }

        // ---- kurallar ----

        // Calisma zamani dogrulamasinda (Violates) solan bulut sayilmaz: yerinden ayrilmak uzere.
        private static bool Placed(Cloud o, Cloud self)
        {
            return o != self && o != null && o.Shape >= 0 && o.Active && !o.Retiring;
        }

        // Yeni dogan aday icin solan bulut da yer tutar (solma bitene dek gorunur): yoksa solan bulutla ust uste dogardi.
        private static bool Occupies(Cloud o, Cloud self)
        {
            return o != self && o != null && o.Shape >= 0 && o.Active;
        }

        private int HardViolations(Cloud t, Cloud self, Vector3 origin)
        {
            int n = 0;
            for (int i = 0; i < Clouds.Length; i++)
            {
                Cloud o = Clouds[i];
                if (!Occupies(o, self)) continue;
                if (Overlap3D(t, o, 1f, SpawnExtraClearance)) n++;
            }
            if (HitsBlocker(t, t.X, t.Y, t.Depth, origin, true)) n++;
            // Ufuk nesnelerinin duzlemi: bulut duzlemi o bandin icinde olmaz.
            if (Mathf.Abs(t.Depth - BackdropDepth) < Layers[t.Layer].DepthGap + Thickness(t)) n++;
            return n;
        }

        /// <summary>Iki bulutun 3B kutulari kesisiyor mu (z'de DepthGap bandi, x ve y'de ayak izi; Clearance paylari).</summary>
        public static bool Overlap3D(Cloud a, Cloud b, float slack = 1f, float extra = 0f)
        {
            float gap = Mathf.Max(Layers[a.Layer].DepthGap, Layers[b.Layer].DepthGap) + Thickness(a) + Thickness(b);
            if (Mathf.Abs(a.Depth - b.Depth) >= gap) return false;
            return Mathf.Abs((a.X + a.CX) - (b.X + b.CX)) < a.HW + b.HW + Clearance * slack + extra
                && Mathf.Abs((a.Y + a.CY) - (b.Y + b.CY)) < a.HH + b.HH + Clearance * slack + extra;
        }

        /// <summary>Ayni katmanda yasam boyu ekranda ust uste binen bulut sayisi (yalniz SeparateOnScreen katmanlar sayilir).</summary>
        private int ScreenOverlaps(Cloud t, Cloud self, Vector3 origin)
        {
            int n = 0;
            for (int i = 0; i < Clouds.Length; i++)
            {
                Cloud o = Clouds[i];
                if (!Occupies(o, self) || o.Layer != t.Layer) continue;
                if (ScreenOverlapOverLife(t, o, SpawnScreenSlack, origin.x)) n++;
            }
            return n;
        }

        // Yasam boyu ekran ayrimi icin referans oyun hizlari (m/sn): yavas hizda surukleme, hizli hizda yaklasma baskin.
        private static readonly float[] RefSpeeds = { 1f, 8f, 25f };
        private const int MaxPairSteps = 400;

        /// <summary>
        /// Ayni katmandaki iki bulutun, sabit kamerada ikisi de gorus alanindan cikana ya da yeniden dogana dek (gercek
        /// hareket: derinlik paralaksla azalir, x yone gore suruklenir) ekran (tan) ayak izlerinin ust uste binip
        /// binmedigi. Referans hizlar RefSpeeds: yavas kosuda surukleme, hizli kosuda yaklasma baskin; hepsinde ayri
        /// kalmali. (Derinlikleri farkli iki bulut ayni x surukleme kadar kaysa da acisal ayrimi degisir: x sabit sayilamaz.)
        /// </summary>
        public static bool ScreenOverlapOverLife(Cloud a, Cloud b, float slack, float originX)
        {
            CloudLayerSpec cfg = Layers[a.Layer];
            float p = Parallax[a.Layer];
            float dirA0 = DriftDirection(a);
            float dirB0 = DriftDirection(b);
            float margin = ScreenMargin * slack;
            for (int r = 0; r < RefSpeeds.Length; r++)
            {
                float v = RefSpeeds[r];
                float xa = RelX(a, originX), da = a.Depth, xb = RelX(b, originX), db = b.Depth;
                float stepMeters = Mathf.Clamp(0.01f * Mathf.Min(da, db), 0.25f, 4f);
                float dt = Mathf.Min(stepMeters / (p * v), 0.004f * Mathf.Min(da, db) / Mathf.Max(0.05f, cfg.Drift));
                for (int k = 0; k < MaxPairSteps; k++)
                {
                    float au = (xa + a.CX) / da, bu = (xb + b.CX) / db;
                    float av = (a.Y + a.CY) / da, bv = (b.Y + b.CY) / db;
                    if (Mathf.Abs(au - bu) < a.HW / da + b.HW / db + margin
                        && Mathf.Abs(av - bv) < a.HH / da + b.HH / db + margin)
                        return true;
                    da -= p * v * dt; db -= p * v * dt;
                    xa += dirA0 * cfg.Drift * dt; xb += dirB0 * cfg.Drift * dt;
                    // biri yeniden dogar ya da gorus alanindan cikar: o ana dek ayri kaldilar
                    if (da < cfg.DepthMin || db < cfg.DepthMin) break;
                    if (Mathf.Abs(xa) > da * HalfWidthPerDepth + 0.62f * cfg.Width * a.Scale + 1f
                        || Mathf.Abs(xb) > db * HalfWidthPerDepth + 0.62f * cfg.Width * b.Scale + 1f) break;
                }
            }
            return false;
        }

        // Calisma zamani dogrulamasi: kutu kesisimi (suruklenme yolu dahil) ya da diger bulutlarla ayak izi kesisimi.
        private bool Violates(int index, Vector3 origin)
        {
            Cloud c = Clouds[index];
            if (HitsBlocker(c, c.X, c.Y, c.Depth, origin, true, true)) { ForcedByBlocker++; return true; }
            for (int j = 0; j < Clouds.Length; j++)
            {
                Cloud o = Clouds[j];
                if (j == index || !Placed(o, c)) continue;
                if (Overlap3D(c, o, 0.5f)) { ForcedByPair++; return true; }
                // yakin katmanda ekran ayrimi kamera x'ine baglidir (paralaks): calisma zamanında yalniz kameraya bagli katmanlar
                if (o.Layer == c.Layer && Layers[c.Layer].SeparateOnScreen && !WorldAnchored(c) && ScreenOverlapOverLife(c, o, 0.5f, origin.x)) { ForcedByPair++; return true; }
            }
            return false;
        }

        /// <summary>
        /// Bulut (x, y, derinlik) konumunda bir dislama kutusuyla kesisir mi. Yakin katman dunyaya sabit (paralaks 1):
        /// dogrudan 3B kutu kesisimi. Orta/uzak katman daha yavas: kutu (ada) duzlemden ileride ya da icindeyse
        /// ileride duzlemden gececek, o zaman x-y ortusmesi yeter. relaxed: calisma zamani dogrulamasi (dogumdaki kamera
        /// payi harcanmis olabilir: yalniz Clearance).
        /// </summary>
        public bool HitsBlocker(Cloud c, float x, float y, float depth, Vector3 origin, bool sweepDrift, bool relaxed = false)
        {
            if (_blockers.Count == 0) return false;
            bool anchored = WorldAnchored(c);
            float ox = anchored ? 0f : origin.x;                 // blokorlar dunya x'inde
            float clrX = Clearance + (relaxed ? 0f : CameraSwayAllowance);
            float clrY = Clearance + (relaxed ? 0f : CameraYAllowance);
            float zA = relaxed ? 0f : CameraZAllowance;
            float xMin = x + c.CX - c.HW - clrX, xMax = x + c.CX + c.HW + clrX;
            if (sweepDrift)
            {
                // Bulut gorus alanindan cikip yeniden dogana dek surukleme yonunde gidebilecegi tum yol.
                CloudLayerSpec cfg = Layers[c.Layer];
                float limit = depth * HalfWidthPerDepth + 0.62f * cfg.Width * c.Scale + 1f;
                float dir = cfg.OutwardDrift ? (x >= 0f ? 1f : -1f) : 1f;
                float rel = anchored ? x - origin.x : x;
                float extra = Mathf.Max(0f, limit - dir * rel);
                if (dir > 0f) xMax += extra; else xMin -= extra;
            }
            float yMin = y + c.CY - c.HH - clrY, yMax = y + c.CY + c.HH + clrY;
            float th = Thickness(c);
            bool fixedToWorld = Parallax[c.Layer] >= 1f;
            for (int i = 0; i < _blockers.Count; i++)
            {
                CloudBlocker b = _blockers[i];
                if (xMax < b.Min.x - ox || xMin > b.Max.x - ox) continue;
                if (yMax < b.Min.y - origin.y || yMin > b.Max.y - origin.y) continue;
                float zMin = b.Min.z - origin.z, zMax = b.Max.z - origin.z;
                if (fixedToWorld)
                {
                    if (depth + th + zA < zMin || depth - th - zA > zMax) continue;
                }
                else
                {
                    if (zMax < depth - th) continue; // kutu duzlemin gerisinde kaldi: bir daha gecmez
                }
                return true;
            }
            return false;
        }
    }
}
