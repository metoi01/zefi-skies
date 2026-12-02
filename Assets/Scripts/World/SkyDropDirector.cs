using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;
using Bendrunner.Vfx;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Gokten birakilanlar ve ucanlar (dunya cesitliligi). Drop yasam dongusu, telegraph halkasi,
    /// parasutlu hediye ve ucanlar bu siniftan yonetilir. WorldStreamer'dan BAGIMSIZ: parca kaynagi
    /// <see cref="OnChunkSpawned(ChunkMeta, float, ChunkEvents)"/> ile beslenir; oyuncu ilerlemesi <see cref="Tick(float, float, float)"/>.
    ///
    /// Drop (ObstacleKind.Drop, Telegraphed) yasam dongusu, oyuncu ile on yuz arasindaki uzaklik d (m), v oyuncu hizi:
    ///   d &lt;= v x 1,2 + 6   telegraph halkasi acilir (yaricap LightSnappy yayiyla buyur), tasiyici ucak birakir, nesne duser;
    ///   d &lt;= v x 0,6       dusus biter: nesne yerde Block gibi durur (kalici trigger collider 2,4 x 1,6 x 1,4).
    /// Dusus ilerlemesi p = (d_tel - d) / (d_tel - d_land) (uzakliga bagli, zamana degil); yukseklik h = H (1 - p^2):
    /// sabit hizda oyuncu icin sabit ivmeli serbest dusus (ivme H, sureden degil sozlesmeden: dusus d_land'de biter).
    /// Gec gorulen Drop: ilk gorulusunde d &lt; v x 0,8 ise ATLANIR (uyarisiz ya da cok kisa uyarili Block belirmez); v x 0,8 &lt;=
    /// d &lt;= d_tel ise kisa uyariyla iner (dusus yine d_land'de biter). Hiz ani sicrarsa (BoostPad) d_tel ve d_land yeni hizla
    /// hesaplanir; Drop atlanmaz, dusus ilerlemesi geri gitmez.
    ///
    /// Tasiyici: HER Drop ve hediye gorunur bir tasiyicidan
    /// (<see cref="FlyerFactory.CarrierOfBiome"/>: kagit ucak, Gece fener zeplini) birakilir. Tasiyici kadrajin bir kenarindan
    /// girer (ust bantta, altinda kargo asili), hedef seridin ustune alcalir, birakir (sarsinti), yukselip diger kenardan cikar;
    /// rota <see cref="CarrierPath"/> (yalniz oyuncu uzakligina bagli). Birakma aninda kargo ile dusen nesne ayni yer ve
    /// olcektedir (<see cref="ReleaseScale"/>). Tasiyici bulunamazsa nesne DOGMAZ (atlanir; engel eksilmek gecilebilirligi
    /// bozmaz): ucaksiz Drop yok.
    ///
    /// Havuz sinirlari: ucan &lt;= 2, dusen (inen + yerde) &lt;= 2, telegraph &lt;= 2, hediye &lt;= 1. Kaynak bulunamazsa
    /// o Drop hic uretilmez; sinir asilmaz.
    /// Hediye: <see cref="GiftCrate"/>; oyuncu alinca <see cref="GiftOpened"/> bir kez gelir.
    /// ReducedMotion: ucanlar duz cizgide suzulur, halka tam boy (buyumez), dusus yine olur; kanat/salinim/sikisma yok.
    ///
    /// Baglama (GameWiring): WorldStreamer parca kurunca <c>OnChunkSpawned(meta, startZ, composer.LastEvents)</c> (donen true ise o
    /// parcanin guclendirici yuvasi hediyeye gitti), her karede <c>Tick(player.z, hiz)</c>; kosu yenilenince <c>Reset()</c>.
    /// SOZLESME: Drop icin WorldStreamer nesne URETMEZ (ObstacleKind.Drop'u bu sinif yonetir); WorldStreamer havuzu yalniz
    /// Block/Low/High bilir, Drop gelirse KeyNotFound atar. Uretirse cift nesne olur (WorldStreamer Drop'u atlamali).
    /// </summary>
    public sealed class SkyDropDirector : MonoBehaviour
    {
        // ---- sozlesme ----
        public const float TelegraphLeadSeconds = 1.2f;
        public const float TelegraphLeadMeters = 6f;
        public const float LandLeadSeconds = 0.6f;

        public const int MaxFlyers = 2;
        public const int MaxDrops = 2;
        public const int MaxGifts = 1;

        /// <summary>Dusen nesnenin birakma yuksekligi (m).</summary>
        public const float DropStartHeight = 4f;

        public const float GiftReleaseSeconds = 2f;
        public const float GiftReleaseMeters = 8f;

        /// <summary>Dusen nesnenin birakma anindaki gorunur olcegi (yay 1'e buyur) = tasiyicinin altindaki kargonun olcegi.</summary>
        public const float ReleaseScale = 0.55f * 1.3f; // kargo birakmada ~1,3x okunsun (0,55 -> 0,715)

        /// <summary>Hediyenin birakma olcegi (parasut acilirken yayla 1'e) = tasiyicinin altindaki hediye kargosunun olcegi.</summary>
        public const float GiftReleaseScale = 0.6f;

        /// <summary>Birakilan nesnenin donme durtusu (derece/sn; LightBouncy: ~13 derece tepe, inise dek oturur).</summary>
        public const float ReleaseSpinKick = 400f;

        /// <summary>
        /// Hiz sicrayinca (sersemleme 0,65, BoostPad 1,3) birakma uzakligi bir anda degisir: tasiyicinin derinligi ve rota
        /// parametresi bu uzunlukta (oyuncu metresi) sonumlenerek yeni degere gecer (zamana degil uzakliga bagli; isinlama yok).
        /// </summary>
        public const float ReleaseDistanceDamperMeters = 3f;

        /// <summary>Oyuncu bu kadar (m) gecince nesne havuza doner.</summary>
        public const float PassedMeters = 6f;

        /// <summary>Ilk gorulusunde d &lt; v x bu kadar olan Drop atlanir (kisa uyari yeterli degil).</summary>
        public const float MinWarnSeconds = 0.8f;

        public const int MaxPending = 8;
        private const int RangeCount = 12;

        private const int Pending = 0;
        private const int Falling = 1;
        private const int Landed = 2;

        private const int GiftOwner = 100;
        private const int NoOwner = -1;

        // ---- saf kurallar ----

        /// <summary>Halkanin belirdigi oyuncu uzakligi: v x 1,2 + 6 (m).</summary>
        public static float TelegraphDistance(float speed)
        {
            return speed * TelegraphLeadSeconds + TelegraphLeadMeters;
        }

        /// <summary>Dususun bittigi oyuncu uzakligi: v x 0,6 (m).</summary>
        public static float LandDistance(float speed)
        {
            return speed * LandLeadSeconds;
        }

        /// <summary>Dusus ilerlemesi 0..1 (uzakliga bagli).</summary>
        public static float FallProgress(float distance, float speed)
        {
            float a = TelegraphDistance(speed);
            float b = LandDistance(speed);
            return Mathf.Clamp01((a - distance) / (a - b));
        }

        /// <summary>Serbest dusus profili: sabit hizda oyuncu icin sabit ivme, h = H (1 - p^2).</summary>
        public static float FallHeight(float progress, float startHeight)
        {
            return startHeight * (1f - progress * progress);
        }

        /// <summary>Hediyenin birakildigi oyuncu uzakligi.</summary>
        public static float GiftReleaseDistance(float speed)
        {
            return speed * GiftReleaseSeconds + GiftReleaseMeters;
        }

        // ---- yapi ----

        private struct DropEntry
        {
            public bool Used;
            public int State;
            public int Lane;
            public float Z;
            public float Dir;
            public DropKind Kind;
            public int Slot;
            public int Ring;
            public int Flyer;
            public float Progress;
            public int Biome;
            public bool Seen;
            /// <summary>Telegraph bastirmasi yuzunden baslatilamadi (bastirma bitince atlanma kurali yeniden bakilir).</summary>
            public bool Held;
        }

        private struct GiftEntry
        {
            public bool Used;
            public int State;   // 0 bekliyor, 1 iniyor/asili, 2 alindi
            public int Lane;
            public float Z;
            public float Dir;
            public int Flyer;
            public int Index;
            public int Biome;
        }

        // Bir tasiyicinin rotasi (CarrierPath girdileri): u = (TargetZ - oyuncu z) - DRel. DRel birakma uzakligini (hizdan)
        // UZAKLIKTA sonumleyerek izler, birakmadan once de sonra da (kare hizindan bagimsiz: ustel suzgec bolunmeden etkilenmez);
        // birakmadan once u en cok bu karenin yolu kadar negatif (bastirmada 0), birakinca serbest.
        private struct CarrierState
        {
            public bool Active;
            public int Owner;          // drop girdisi, GiftOwner ya da NoOwner (birakti)
            public bool Released;
            public bool Dropped;
            public bool JustReleased;
            public float TargetZ;
            public float ZOff;
            public float LaneX;
            public float Dir;
            public bool Gift;
            public float DRel;
            public float LastPlayerZ;
            public float YLow;
            public float Hang;         // govde orijini kargo orijininin bu kadar ustunde
            public float CargoMinY;    // kargonun alt kenari (kargo orijinine gore)
            public float Half;         // govdenin yari genisligi (m)
            public float PitchFactor;
        }

        private readonly DropEntry[] _drops = new DropEntry[MaxPending];
        private GiftEntry _gift;
        private readonly DropHazard[] _slots = new DropHazard[MaxDrops];
        private readonly Spring[] _pop = new Spring[MaxDrops];
        private readonly Spring[] _squash = new Spring[MaxDrops];
        private readonly Spring[] _spin = new Spring[MaxDrops];
        private readonly Spring[] _offX = new Spring[MaxDrops];
        private readonly FlyerBody[] _flyers = new FlyerBody[MaxFlyers];
        private readonly CarrierState[] _carrier = new CarrierState[MaxFlyers];
        private readonly GameObject[] _powerUps = new GameObject[4];
        private readonly float[] _dropTop = new float[3];
        private readonly float[] _dropMinY = new float[3];
        private float _giftTop, _giftMinY;
        private readonly float[] _carrierBelly = new float[5];
        private readonly float[] _carrierHalf = new float[5];
        private DropTelegraph _telegraph;
        private GiftCrate _crate;
        private GameObject _activePowerUp;
        private float _activePowerUpZ;
        private bool _built;
        private bool _begun;
        private int _seed = 1;
        private int _giftCounter;
        private int _spawnCounter;
        private float _lastPlayerZ;
        private int _biome;
        private readonly float[] _rangeStart = new float[RangeCount];
        private readonly float[] _rangeEnd = new float[RangeCount];
        private readonly int[] _rangeBiome = new int[RangeCount];
        private int _rangeNext;
        private float _suppressLeft;

        /// <summary>Hareketi azalt (GameWiring MotionSettings'i yayar).</summary>
        public bool ReducedMotion { get; set; }

        /// <summary>Hediye alindi: icerik (guclendirici/Gem/Coin Rain). Gem ve Coin Rain'in uygulamasi bonus olaylarina aittir.</summary>
        public event Action<GiftContent> GiftOpened;

        /// <summary>Dusen nesne yere indi (ses: yumusak "fiss"; tehlike yerde durur).</summary>
        public event Action<DropHazard> DropLanded;

        /// <summary>Murekkep balonu patladi (leke baslar).</summary>
        public event Action<DropHazard> DropBurst;

        public Transform Player { get; private set; }

        // ---- izleme (test) ----
        public DropTelegraph Telegraph { get { return _telegraph; } }
        public GiftCrate Gift { get { return _crate; } }
        public int LastGiftIndexUsed { get; private set; }
        public GiftContent LastGiftContent { get; private set; }
        public PowerUpKind LastGiftPowerUp { get; private set; }
        public Vector3 LastGiftPosition { get; private set; }
        public int GiftOpenCount { get; private set; }

        /// <summary>Son halkanin acildigi oyuncu uzakligi ve hizi.</summary>
        public float LastTelegraphDistance { get; private set; }
        public float LastTelegraphSpeed { get; private set; }

        /// <summary>Son inisin bittigi oyuncu uzakligi ve hizi.</summary>
        public float LastLandDistance { get; private set; }
        public float LastLandSpeed { get; private set; }

        /// <summary>Yeni telegraph'in bastirildigi kalan sure (sn; oyun zamani; 0 = bastirma yok).</summary>
        public float TelegraphSuppressRemaining { get { return _suppressLeft; } }

        public int TelegraphCount { get; private set; }
        public int LandedCount { get; private set; }
        public int SkippedCount { get; private set; }
        public int BurstCount { get; private set; }

        /// <summary>Tasiyicinin birakarak dogurdugu Drop sayisi (her telegraph bir tasiyici birakmasidir).</summary>
        public int CarrierDropReleases { get; private set; }

        /// <summary>Tasiyicinin biraktigi hediye sayisi.</summary>
        public int CarrierGiftReleases { get; private set; }

        /// <summary>Tasiyici bulunamadigi icin dogmayan Drop/hediye sayisi (SkippedCount'a da sayilir).</summary>
        public int CarrierlessSkips { get { return CarrierlessDropSkips + CarrierlessGiftSkips; } }

        /// <summary>Tasiyici bulunamadigi icin dogmayan Drop sayisi.</summary>
        public int CarrierlessDropSkips { get; private set; }

        /// <summary>Tasiyici bulunamadigi icin dogmayan hediye sayisi.</summary>
        public int CarrierlessGiftSkips { get; private set; }

        /// <summary>Birakma karesinde nesne gorunumunun, kargonun son tasima karesindeki yerinden en buyuk yanal/dikey uzakligi (m): nesne kargonun yerinde dogar.</summary>
        public float MaxReleaseOffsetX { get; private set; }
        public float MaxReleaseCargoGap { get; private set; }

        /// <summary>Son birakmanin tasiyicisi (FlyerAt indeksi).</summary>
        public int LastReleaseFlyer { get; private set; }

        public int ActiveFlyers { get { int n = 0; for (int i = 0; i < MaxFlyers; i++) if (_flyers[i] != null && _flyers[i].Active) n++; return n; } }
        public int ActiveDrops { get { int n = 0; for (int i = 0; i < MaxDrops; i++) if (_slots[i] != null && _slots[i].gameObject.activeSelf) n++; return n; } }
        public int FallingDrops { get { int n = 0; for (int i = 0; i < MaxPending; i++) if (_drops[i].Used && _drops[i].State == Falling) n++; return n; } }
        public int ActiveTelegraphs { get { return _telegraph != null ? _telegraph.ActiveRings : 0; } }
        public int ActiveGifts { get { return _crate != null && _crate.InUse ? 1 : 0; } }
        public int PendingDrops { get { int n = 0; for (int i = 0; i < MaxPending; i++) if (_drops[i].Used && _drops[i].State == Pending) n++; return n; } }
        public int CarryingFlyers { get { int n = 0; for (int i = 0; i < MaxFlyers; i++) if (_flyers[i] != null && _flyers[i].Active && _flyers[i].Carrying) n++; return n; } }

        public FlyerBody FlyerAt(int i) { return _flyers[i]; }
        public DropHazard DropAt(int i) { return _slots[i]; }

        // ---------------------------------------------------------------- yasam

        /// <summary>Kurar (ilk cagri) ve sifirlar. player: oyuncu govdesi (Tick(speed) z'yi buradan okur).</summary>
        public void Begin(Transform player, int seed = 1)
        {
            Player = player;
            _seed = seed;
            Build();
            Reset();
            _begun = true;
        }

        private void Build()
        {
            if (_built) return;
            _built = true;
            transform.localScale = Vector3.one;

            FlyerFactory.Warm();
            for (int k = 0; k < 3; k++)
            {
                Bounds b = DropHazard.GetMesh((DropKind)k).bounds;
                _dropTop[k] = b.max.y * ReleaseScale;
                _dropMinY[k] = b.min.y * ReleaseScale;
            }
            Bounds gb = GiftCrate.GetMesh().bounds;
            _giftTop = gb.max.y * GiftReleaseScale;
            _giftMinY = gb.min.y * GiftReleaseScale;
            for (int b = 0; b < 5; b++)
            {
                // Govdenin alti ve yari genisligi tasima durusunda (yaw + sabit yatis) donmus koselerden; yunuslama payi
                // (MaxPitch) icin kuyruk/burun inisi da eklenir: kanat ucu ya da kuyruk kargoya inmez.
                FlyerKind kind = FlyerFactory.CarrierOfBiome(b);
                float s = FlyerBody.SizeOf(kind) * FlyerBody.CarryScaleOf(kind);
                Vector3[] verts = FlyerFactory.CarrierMesh(b).vertices;
                float minY = 0f, half = 0f, reach = 0f;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    Quaternion q = FlyerBody.CarryRest(kind, dir);
                    for (int v = 0; v < verts.Length; v++)
                    {
                        Vector3 w = q * (verts[v] * s);
                        minY = Mathf.Min(minY, w.y);
                        half = Mathf.Max(half, Mathf.Abs(w.x));
                        reach = Mathf.Max(reach, Mathf.Abs(verts[v].x) * s);
                    }
                }
                float pitchFactor = kind == FlyerKind.LanternBlimp ? 0.3f : 1f;
                _carrierBelly[b] = -minY + reach * Mathf.Sin(CarrierPath.MaxPitch * pitchFactor * Mathf.Deg2Rad) * 0.5f;
                _carrierHalf[b] = half;
            }

            _telegraph = new DropTelegraph(transform);
            for (int i = 0; i < MaxDrops; i++)
            {
                _slots[i] = DropHazard.CreateSlot(transform);
                _slots[i].Touched = HandleTouched;
                _pop[i] = SpringPresets.Create(SpringPreset.LightBouncy, 1f);
                _squash[i] = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
                _spin[i] = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
                _offX[i] = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
            }
            for (int i = 0; i < MaxFlyers; i++)
            {
                _flyers[i] = new FlyerBody("Flyer" + i, transform);
                _carrier[i] = new CarrierState { Owner = NoOwner };
            }
            _crate = GiftCrate.CreateSlot(transform);
            _crate.Picked += HandlePicked;
            for (int k = 0; k < 4; k++)
            {
                GameObject pu = PowerUpFactory.Create((PowerUpKind)k);
                pu.transform.SetParent(transform, false);
                pu.SetActive(false);
                _powerUps[k] = pu;
            }
        }

        /// <summary>Her seyi havuza geri verir (yeni kosu).</summary>
        public void Reset()
        {
            if (!_built) return;
            for (int i = 0; i < MaxPending; i++) _drops[i] = new DropEntry { Slot = -1, Ring = -1, Flyer = -1 };
            _gift = new GiftEntry { Flyer = -1 };
            for (int i = 0; i < MaxDrops; i++) ReleaseSlot(i);
            _telegraph.Clear();
            for (int i = 0; i < MaxFlyers; i++) { _flyers[i].Deactivate(); _carrier[i] = new CarrierState { Owner = NoOwner }; }
            _crate.Hide();
            RetirePowerUp();
            for (int i = 0; i < RangeCount; i++) { _rangeStart[i] = 0f; _rangeEnd[i] = -1f; _rangeBiome[i] = 0; }
            _rangeNext = 0;
            _biome = 0;
            _giftCounter = 0;
            _spawnCounter = 0;
            _suppressLeft = 0f;
            _lastPlayerZ = float.NegativeInfinity;
            TelegraphCount = 0;
            LandedCount = 0;
            SkippedCount = 0;
            BurstCount = 0;
            GiftOpenCount = 0;
            CarrierDropReleases = 0;
            CarrierGiftReleases = 0;
            CarrierlessDropSkips = 0;
            CarrierlessGiftSkips = 0;
            MaxReleaseOffsetX = 0f;
            MaxReleaseCargoGap = 0f;
            LastReleaseFlyer = -1;
        }

        private void OnDestroy()
        {
            if (_telegraph != null) _telegraph.Dispose();
            if (_crate != null) _crate.Picked -= HandlePicked;
        }

        // ---------------------------------------------------------------- parca kaynagi

        /// <summary>Parca kuruldu (Drop engelleri ve hediye yuvasi). Donen true: hediye bu parcanin z 18 yuvasina yerlesti.</summary>
        public bool OnChunkSpawned(ChunkMeta meta, float startZ)
        {
            return OnChunkSpawned(meta, startZ, default(ChunkEvents));
        }

        public bool OnChunkSpawned(ChunkMeta meta, float startZ, ChunkEvents events)
        {
            if (!_begun || meta == null) return false;

            _rangeStart[_rangeNext] = startZ;
            _rangeEnd[_rangeNext] = startZ + meta.Length;
            _rangeBiome[_rangeNext] = meta.Biome;
            _rangeNext = (_rangeNext + 1) % RangeCount;

            // Ayni parcadaki Drop'larin tasiyicilari ayni yonden gelir (yan yana suzulur, birbirini kesmez); yon ilk Drop'un seridinden:
            // dis serit hedefinde tasiyici KARSI kenardan girer (kadraji gecerek gelir, birakma uzun gorunur).
            float chunkDir = 0f;
            IReadOnlyList<ChunkObstacle> obstacles = meta.Obstacles;
            for (int i = 0; i < obstacles.Count; i++)
            {
                ChunkObstacle o = obstacles[i];
                if (o.Kind != ObstacleKind.Drop) continue;
                if (meta.Decks.Count > 0) { SkippedCount++; continue; } // vagon parcasinda Drop yok
                int e = FreeEntry();
                if (e < 0) { SkippedCount++; continue; }
                if (chunkDir == 0f) chunkDir = o.Lane == 0 ? -1f : (o.Lane == 2 ? 1f : (((_spawnCounter++) & 1) == 0 ? 1f : -1f));
                _drops[e] = new DropEntry
                {
                    Used = true, State = Pending, Lane = o.Lane, Z = startZ + o.ZStart, Dir = chunkDir,
                    Kind = DropHazard.KindOfBiome(meta.Biome), Slot = -1, Ring = -1, Flyer = -1, Progress = 0f, Biome = meta.Biome
                };
            }

            // Hediye yuvasi (z 18) bir guvertenin z araligina dusuyorsa bu parcada hediye yok (hediye yol
            // seviyesine iner, vagon govdesinin icinde/altinda kalirdi; guverteye indirmek yerine atlanir, sayac sonraki parcaya kalmaz).
            if (events.Gift && !_gift.Used && !_crate.InUse && !DeckCoversSlot(meta))
            {
                int mask = meta.ExitSafeMask;
                int count = 0;
                for (int l = 0; l < PassabilityTuning.LaneCount; l++) if ((mask & (1 << l)) != 0) count++;
                if (count > 0)
                {
                    int pick = (int)(GiftLogic.Roll(_seed, _giftCounter, 3) * count);
                    if (pick >= count) pick = count - 1;
                    int lane = 0;
                    for (int l = 0; l < PassabilityTuning.LaneCount; l++)
                    {
                        if ((mask & (1 << l)) == 0) continue;
                        if (pick-- == 0) { lane = l; break; }
                    }
                    float dir = lane == 0 ? -1f : (lane == 2 ? 1f : (((_spawnCounter++) & 1) == 0 ? 1f : -1f));
                    _gift = new GiftEntry
                    {
                        Used = true, State = Pending, Lane = lane, Z = startZ + PowerUpSchedule.SlotZ, Dir = dir,
                        Flyer = -1, Index = _giftCounter, Biome = meta.Biome
                    };
                    _giftCounter++;
                    return true;
                }
            }
            return false;
        }

        private static bool DeckCoversSlot(ChunkMeta meta)
        {
            IReadOnlyList<Deck> decks = meta.Decks;
            for (int i = 0; i < decks.Count; i++)
                if (PowerUpSchedule.SlotZ >= decks[i].ZStart && PowerUpSchedule.SlotZ <= decks[i].ZEnd) return true;
            return false;
        }

        private int FreeEntry()
        {
            for (int i = 0; i < MaxPending; i++) if (!_drops[i].Used) return i;
            return -1;
        }

        // ---------------------------------------------------------------- kare

        /// <summary>Oyuncunun z'si (Player'dan) ve hizi ile bir kare (Time.deltaTime).</summary>
        public void Tick(float speed)
        {
            Tick(Player != null ? Player.position.z : _lastPlayerZ, speed, Time.deltaTime);
        }

        public void Tick(float playerZ, float speed)
        {
            Tick(playerZ, speed, Time.deltaTime);
        }

        public void Tick(float playerZ, float speed, float dt)
        {
            if (!_begun) return;
            bool rm = ReducedMotion;
            if (speed < 0f) speed = 0f;
            _lastPlayerZ = playerZ;
            _speedForCarriers = speed;
            _reserve = 0;
            _biome = BiomeAt(playerZ);
            if (_suppressLeft > 0f) _suppressLeft = Mathf.Max(0f, _suppressLeft - dt);

            _telegraph.Tick(dt, rm);
            for (int i = 0; i < MaxPending; i++)
                if (_drops[i].Used) UpdateDrop(i, playerZ, speed, rm);
            for (int s = 0; s < MaxDrops; s++) TickSlot(s, dt, rm);
            UpdateGift(playerZ, speed, dt, rm);
            UpdatePowerUp(playerZ);
            UpdateCarriers(playerZ, speed, rm);
            TickFlyers(dt, playerZ, rm);
        }

        private int BiomeAt(float z)
        {
            for (int i = 0; i < RangeCount; i++)
                if (z >= _rangeStart[i] && z < _rangeEnd[i]) return _rangeBiome[i];
            return _biome;
        }

        // ---------------------------------------------------------------- Drop

        private void UpdateDrop(int i, float playerZ, float speed, bool rm)
        {
            float d = _drops[i].Z - playerZ;
            float dTel = TelegraphDistance(speed);
            float dLand = LandDistance(speed);
            switch (_drops[i].State)
            {
                case Pending:
                {
                    if (!_drops[i].Seen)
                    {
                        _drops[i].Seen = true;
                        if (d < speed * MinWarnSeconds) { Skip(i); return; }
                    }
                    if (d <= dLand) { Skip(i); return; }
                    if (_drops[i].Flyer < 0)
                    {
                        float edge = DropEdgeMeters(i, dTel);
                        if (d - dTel <= edge) _drops[i].Flyer = AcquireDropCarrier(i, d, dTel, rm);
                        if (_drops[i].Flyer < 0 && d - dTel <= edge + ReserveLeadMeters) _reserve++;
                    }
                    if (d <= dTel)
                    {
                        if (_suppressLeft > 0f) { _drops[i].Held = true; break; }
                        // Bastirma yuzunden gecikenin kalan uyarisi MinWarnSeconds'tan kisaysa uyarisiz Block belirmesin: atlanir.
                        if (_drops[i].Held && d < speed * MinWarnSeconds) { Skip(i); return; }
                        StartFall(i, playerZ, d, speed, rm);
                    }
                    break;
                }
                case Falling:
                {
                    float p = Mathf.Max(_drops[i].Progress, FallProgress(d, speed));
                    _drops[i].Progress = p;
                    DropHazard h = _slots[_drops[i].Slot];
                    Vector3 pos = h.transform.position;
                    pos.y = FallHeight(p, DropStartHeight);
                    h.transform.position = pos;
                    if (p >= 1f || d <= dLand) Land(i, d, speed, rm);
                    else _telegraph.SetFallLine(_drops[i].Ring, new Vector3(h.transform.position.x, 0f, h.ZStart + DropHazard.BoxDepth * 0.5f), pos.y);
                    break;
                }
                default:
                {
                    if (d < -(DropHazard.BoxDepth + PassedMeters)) FreeDrop(i);
                    break;
                }
            }
        }

        /// <summary>
        /// Yeni telegraph (halka + inis baslangici) bu sure (sn, oyun zamani) boyunca baslamaz; acik olanlar surer. Bekleyen
        /// Drop gecikir; bastirma bitince kalan uyari v x 0,8'den kisaysa atlanir (haksizlik guvencesi).
        /// Daha uzun sure kisasini ezer, kisa cagri uzun olani kisaltmaz.
        /// </summary>
        public void SuppressTelegraphFor(float seconds)
        {
            if (seconds > _suppressLeft) _suppressLeft = seconds;
        }

        /// <summary>
        /// Haksizlik guvencesi (IChunkClearer'in Drop kolu): kutusu [zFrom, zTo] ile kesisen (zMax &gt;= zFrom ve zMin &lt;= zTo)
        /// Drop (bekleyen, inen, yerdeki) iade edilir: slot, halka ve tasiyici serbest. Gorunen (inen/yerdeki, patlamamis)
        /// her biri icin onCleared(merkez) bir kez cagrilir; bekleyen (henuz gorunmeyen) atlanmis sayilir, kirinti yok.
        /// Donen: iade edilen Drop sayisi.
        /// </summary>
        public int ClearDropsInRange(float zFrom, float zTo, Action<Vector3> onCleared)
        {
            int cleared = 0;
            for (int i = 0; i < MaxPending; i++)
            {
                if (!_drops[i].Used) continue;
                float zMin = _drops[i].Z, zMax = zMin + DropHazard.BoxDepth;
                if (zMax < zFrom || zMin > zTo) continue;
                cleared++;
                if (_drops[i].State == Pending) { Skip(i); continue; }
                DropHazard h = _slots[_drops[i].Slot];
                if (onCleared != null && !h.Burst)
                    onCleared(new Vector3(h.transform.position.x, h.transform.position.y + DropHazard.BoxHeight * 0.5f, zMin + DropHazard.BoxDepth * 0.5f));
                FreeDrop(i);
            }
            return cleared;
        }

        private void Skip(int i)
        {
            SkippedCount++;
            AbortCarrier(_drops[i].Flyer);
            _drops[i] = new DropEntry { Slot = -1, Ring = -1, Flyer = -1 };
        }

        private void FreeDrop(int i)
        {
            ReleaseSlot(_drops[i].Slot);
            if (_drops[i].Ring >= 0) _telegraph.Hide(_drops[i].Ring, ReducedMotion);
            AbortCarrier(_drops[i].Flyer);
            _drops[i] = new DropEntry { Slot = -1, Ring = -1, Flyer = -1 };
        }

        private void StartFall(int i, float playerZ, float d, float speed, bool rm)
        {
            // Ucaksiz Drop yok: tasiyici yoksa (gec gorulen ya da havuz doluyken) simdi kadraj icinde belirerek alinir; o da
            // yoksa nesne dogmaz.
            if (_drops[i].Flyer < 0) _drops[i].Flyer = AcquireDropCarrier(i, d, TelegraphDistance(speed), rm);
            if (_drops[i].Flyer < 0) { CarrierlessDropSkips++; Skip(i); return; }
            int slot = -1;
            for (int s = 0; s < MaxDrops; s++) if (!_slots[s].gameObject.activeSelf) { slot = s; break; }
            if (slot < 0) { Skip(i); return; }
            float laneX = WorldLayout.LaneX(_drops[i].Lane);
            int ring = _telegraph.Show(new Vector3(laneX, 0f, _drops[i].Z + DropHazard.BoxDepth * 0.5f), rm, _drops[i].Biome, DropTelegraph.HalfRiseSeconds);
            if (ring < 0) { Skip(i); return; }

            DropHazard h = _slots[slot];
            h.Kind = _drops[i].Kind;
            h.Lane = _drops[i].Lane;
            h.ZStart = _drops[i].Z;
            h.ZEnd = _drops[i].Z + DropHazard.BoxDepth;
            h.Landed = false;
            h.Burst = false;
            h.Box.enabled = false;
            h.VisualMesh.sharedMesh = DropHazard.GetMesh(h.Kind);
            h.VisualRenderer.enabled = true;
            float p0 = FallProgress(d, speed);
            h.transform.position = new Vector3(laneX, FallHeight(p0, DropStartHeight), _drops[i].Z);
            h.gameObject.SetActive(true);
            // Kargo devri: nesnenin gorunumu kargonun son tasima karesindeki yerinde ve sarkac acisinda baslar (atlama yok),
            // LightBouncy yaylariyla serit merkezine ve dike oturur; kok (collider, halka, cizgi) serit merkezinde.
            float offX = 0f, swing0 = 0f, cargoX = laneX, cargoY = h.transform.position.y;
            FlyerBody carrier = _flyers[_drops[i].Flyer];
            if (carrier.CargoVisible)
            {
                cargoX = carrier.Cargo.position.x;
                cargoY = carrier.Cargo.position.y;
                if (!rm) { offX = cargoX - laneX; swing0 = carrier.SwingDegrees; }
            }
            _pop[slot].Snap(rm ? 1f : ReleaseScale);
            _squash[slot].Snap(0f);
            _spin[slot].Snap(swing0);
            _offX[slot].Snap(offX);
            // Birakilis donusu: tasiyicinin gidis yonune ters yatar, LightBouncy ile inise dek oturur.
            if (!rm) _spin[slot].Impulse(_drops[i].Dir * ReleaseSpinKick);
            ApplyVisual(slot, rm);
            if (!rm)
            {
                MaxReleaseOffsetX = Mathf.Max(MaxReleaseOffsetX, Mathf.Abs(h.Visual.position.x - cargoX));
                MaxReleaseCargoGap = Mathf.Max(MaxReleaseCargoGap, Mathf.Abs(h.Visual.position.y - cargoY));
            }
            _telegraph.SetFallLine(ring, new Vector3(laneX, 0f, _drops[i].Z + DropHazard.BoxDepth * 0.5f), FallHeight(p0, DropStartHeight));

            _drops[i].Slot = slot;
            _drops[i].Ring = ring;
            _drops[i].State = Falling;
            _drops[i].Progress = p0;
            LastTelegraphDistance = d;
            LastTelegraphSpeed = speed;
            TelegraphCount++;

            // Tasiyici birakir (kargo gizlenir, ayni yerde nesne) ve rotasinda cikar.
            if (_flyers[_drops[i].Flyer].Carrying) CarrierDropReleases++;
            ReleaseCarrier(_drops[i].Flyer, playerZ, true);
            _drops[i].Flyer = -1;
        }

        private void Land(int i, float d, float speed, bool rm)
        {
            int slot = _drops[i].Slot;
            DropHazard h = _slots[slot];
            Vector3 pos = h.transform.position;
            pos.y = 0f;
            h.transform.position = pos;
            h.Landed = true;
            h.Box.enabled = true;
            if (!rm) _squash[slot].Impulse(-5f);
            _telegraph.SetFallLine(_drops[i].Ring, Vector3.zero, 0f);
            _telegraph.Hide(_drops[i].Ring, rm);
            _drops[i].Ring = -1;
            _drops[i].State = Landed;
            LastLandDistance = d;
            LastLandSpeed = speed;
            LandedCount++;
            Action<DropHazard> landed = DropLanded;
            if (landed != null) landed(h);
        }

        private void ReleaseSlot(int slot)
        {
            if (slot < 0 || _slots[slot] == null) return;
            DropHazard h = _slots[slot];
            h.Landed = false;
            h.Burst = false;
            h.Box.enabled = false;
            h.gameObject.SetActive(false);
        }

        private void TickSlot(int s, float dt, bool rm)
        {
            if (!_slots[s].gameObject.activeSelf) return;
            if (rm)
            {
                _pop[s].Snap(1f);
                _squash[s].Snap(0f);
                _spin[s].Snap(0f);
                _offX[s].Snap(0f);
            }
            else
            {
                _pop[s].Step(1f, dt);
                _squash[s].Step(0f, dt);
                _spin[s].Step(0f, dt);
                _offX[s].Step(0f, dt);
            }
            ApplyVisual(s, rm);
        }

        private void ApplyVisual(int s, bool rm)
        {
            float pop = rm ? 1f : Mathf.Max(0.01f, _pop[s].Value);
            float sq = rm ? 0f : _squash[s].Value;
            Transform v = _slots[s].Visual;
            v.localScale = new Vector3((1f - sq * 0.12f) * pop, (1f + sq * 0.25f) * pop, (1f - sq * 0.12f) * pop);
            v.localRotation = rm ? Quaternion.identity : Quaternion.Euler(0f, 0f, _spin[s].Value);
            v.localPosition = rm ? Vector3.zero : new Vector3(_offX[s].Value, 0f, 0f);
        }

        private void HandleTouched(DropHazard h)
        {
            if (h.Kind != DropKind.InkBalloon || h.Burst || !h.Landed) return;
            h.Burst = true;
            h.VisualRenderer.enabled = false;
            h.Box.enabled = false;
            _telegraph.Stain(new Vector3(h.transform.position.x, 0f, h.ZStart + DropHazard.BoxDepth * 0.5f), ReducedMotion);
            BurstCount++;
            Action<DropHazard> burst = DropBurst;
            if (burst != null) burst(h);
        }

        // ---------------------------------------------------------------- tasiyici

        private static int BiomeIndex(int biome) { return ((biome % 5) + 5) % 5; }

        private float DropEdgeMeters(int i, float dTel)
        {
            int b = BiomeIndex(_drops[i].Biome);
            return CarrierPath.EdgeMeters(dTel, DropHazard.BoxDepth * 0.5f, WorldLayout.LaneX(_drops[i].Lane), _carrierHalf[b]);
        }

        private int AcquireDropCarrier(int i, float d, float dTel, bool rm)
        {
            int b = BiomeIndex(_drops[i].Biome);
            int k = (int)_drops[i].Kind;
            float hang = _dropTop[k] + CarrierPath.CargoGap + _carrierBelly[b];
            float zOff = DropHazard.BoxDepth * 0.5f;
            float edge = CarrierPath.EdgeMeters(dTel, zOff, WorldLayout.LaneX(_drops[i].Lane), _carrierHalf[b]);
            CarrierState c = new CarrierState
            {
                Active = true, Owner = i, TargetZ = _drops[i].Z, ZOff = zOff, LaneX = WorldLayout.LaneX(_drops[i].Lane),
                Dir = _drops[i].Dir, DRel = Mathf.Min(dTel, d), LastPlayerZ = _drops[i].Z - d,
                YLow = DropStartHeight + hang, Hang = hang, CargoMinY = _dropMinY[k], Half = _carrierHalf[b],
                PitchFactor = FlyerFactory.CarrierOfBiome(b) == FlyerKind.LanternBlimp ? 0.3f : 1f
            };
            bool popIn = d - c.DRel < edge - 1f; // kadraj icinde alindi: yayla belirir
            return AcquireFlyer(c, b, DropHazard.GetMesh(_drops[i].Kind), ReleaseScale, popIn, rm);
        }

        private int AcquireGiftCarrier(float d, float dRel, bool rm)
        {
            int b = BiomeIndex(_gift.Biome);
            float hang = _giftTop + CarrierPath.CargoGap + _carrierBelly[b];
            float laneX = WorldLayout.LaneX(_gift.Lane);
            float edge = CarrierPath.EdgeMeters(dRel, 0f, laneX, _carrierHalf[b]);
            CarrierState c = new CarrierState
            {
                Active = true, Owner = GiftOwner, Gift = true, TargetZ = _gift.Z, ZOff = 0f, LaneX = laneX, Dir = _gift.Dir,
                DRel = Mathf.Min(dRel, d), LastPlayerZ = _gift.Z - d,
                YLow = GiftCrate.StartHeight + hang, Hang = hang, CargoMinY = _giftMinY, Half = _carrierHalf[b],
                PitchFactor = FlyerFactory.CarrierOfBiome(b) == FlyerKind.LanternBlimp ? 0.3f : 1f
            };
            bool popIn = d - c.DRel < edge - 1f;
            return AcquireFlyer(c, b, GiftCrate.GetMesh(), GiftReleaseScale, popIn, rm);
        }

        // Bos ucan; yoksa KADRAJ DISINDAKI bosta dekor; yoksa kadraj disindaki cikistaki tasiyici (rotasinda en ileride). Kargo
        // tasiyan ve gorunur ucan calinmaz (isinlanma yok): yer gerekirse TickFlyers gorunur dekoru yayla cektirir (_reserve).
        private int AcquireFlyer(CarrierState state, int biome, Mesh cargo, float cargoScale, bool popIn, bool rm)
        {
            float pz = state.LastPlayerZ;
            int pick = -1;
            for (int f = 0; f < MaxFlyers; f++) if (!_flyers[f].Active) { pick = f; break; }
            if (pick < 0)
            {
                for (int f = 0; f < MaxFlyers && pick < 0; f++)
                    if (!_flyers[f].Owned && !CarrierPath.MaybeVisible(_flyers[f].Transform.position, _flyers[f].Radius, pz)) pick = f;
            }
            if (pick < 0)
            {
                float most = float.MaxValue;
                for (int f = 0; f < MaxFlyers; f++)
                {
                    if (!_flyers[f].Exiting || CarrierPath.MaybeVisible(_flyers[f].Transform.position, _flyers[f].Radius, pz)) continue;
                    float u = _carrier[f].TargetZ - _carrier[f].LastPlayerZ - _carrier[f].DRel;
                    if (u < most) { most = u; pick = f; }
                }
            }
            if (pick < 0) return -1;
            _flyers[pick].StartCarry(FlyerFactory.CarrierOfBiome(biome), FlyerFactory.CarrierMesh(biome), cargo, cargoScale, state.Dir, popIn, rm);
            _carrier[pick] = state;
            PoseCarrier(pick, state.LastPlayerZ, rm);
            return pick;
        }

        // Birakma (dropped) ya da vazgecme: ayni rotada (u = d - DRel) cikisa gecer.
        private void ReleaseCarrier(int f, float playerZ, bool dropped)
        {
            if (f < 0 || !_carrier[f].Active) return;
            _carrier[f].JustReleased = dropped;
            _carrier[f].Released = true;
            _carrier[f].Dropped = dropped;
            _carrier[f].Owner = NoOwner;
            _flyers[f].Release(ReducedMotion, dropped);
        }

        private void AbortCarrier(int f)
        {
            if (f < 0 || !_carrier[f].Active || _carrier[f].Released) return;
            ReleaseCarrier(f, _lastPlayerZ, false);
        }

        private void UpdateCarriers(float playerZ, float speed, bool rm)
        {
            for (int f = 0; f < MaxFlyers; f++)
            {
                if (!_carrier[f].Active) continue;
                if (!_flyers[f].Owned) { _carrier[f].Active = false; continue; }
                PoseCarrier(f, playerZ, rm);
            }
        }

        private void PoseCarrier(int f, float playerZ, bool rm)
        {
            float moved = Mathf.Max(0f, playerZ - _carrier[f].LastPlayerZ);
            _carrier[f].LastPlayerZ = playerZ;
            float target = _carrier[f].Gift ? GiftReleaseDistance(_speedForCarriers) : TelegraphDistance(_speedForCarriers);
            _carrier[f].DRel += (target - _carrier[f].DRel) * (1f - Mathf.Exp(-moved / ReleaseDistanceDamperMeters));
            float d = _carrier[f].TargetZ - playerZ;
            if (!_carrier[f].Released)
            {
                // Birakmadan once hedefin otesine en cok bu karenin yolu kadar gecer (hiz dusunce sonumlenen DRel geride kalsa
                // da); bastirmayla bekleyen Drop'un tam ustunde durur (u = 0).
                int owner = _carrier[f].Owner;
                bool held = owner >= 0 && owner < MaxPending && _drops[owner].Held;
                float minU = held ? 0f : -moved;
                if (d - _carrier[f].DRel < minU) _carrier[f].DRel = d - minU;
            }
            float u = d - _carrier[f].DRel;

            float edge = CarrierPath.EdgeMeters(_carrier[f].DRel, _carrier[f].ZOff, _carrier[f].LaneX, _carrier[f].Half);
            if (_carrier[f].Released && u < -edge)
            {
                _flyers[f].Deactivate();
                _carrier[f].Active = false;
                return;
            }
            float depth = CarrierPath.CameraDepth(_carrier[f].DRel, _carrier[f].ZOff);
            float yHigh = Mathf.Max(_carrier[f].YLow, CarrierPath.WorldYAtScreen(depth, CarrierPath.BandBottom01) - _carrier[f].CargoMinY + _carrier[f].Hang);
            CarrierPose pose = CarrierPath.Pose(u, playerZ, _carrier[f].DRel, _carrier[f].ZOff, _carrier[f].LaneX, _carrier[f].Dir,
                _carrier[f].YLow, yHigh, _carrier[f].PitchFactor, _carrier[f].Dropped, rm);
            _flyers[f].PoseCarry(pose, pose.Y - _carrier[f].Hang, pose.Z - _carrier[f].ZOff, rm);

            if (_carrier[f].JustReleased)
            {
                // Nesne, kargonun son tasima karesindeki yerinde dogar mi: yanal (serit merkezi) ve dikey (birakma yuksekligi) fark.
                _carrier[f].JustReleased = false;
                LastReleaseFlyer = f;
            }

        }

        private float _speedForCarriers;
        private int _reserve;

        /// <summary>Tasiyicisi henuz olmayan Drop/hediye icin girisinden bu kadar (m) once ucan yeri ayrilir (dekor yayla cekilir).</summary>
        public const float ReserveLeadMeters = 20f;

        private void TickFlyers(float dt, float playerZ, bool rm)
        {
            FlyerKind idleKind;
            bool wantAny = FlyerFactory.KindOfBiome(_biome, out idleKind);
            int want = wantAny ? (idleKind == FlyerKind.Balloons ? 2 : 1) : 0;
            int owned = 0, idle = 0;
            for (int f = 0; f < MaxFlyers; f++)
            {
                if (!_flyers[f].Active) continue;
                if (_flyers[f].Owned) owned++;
                else if (!_flyers[f].Dismissed) idle++;
            }
            // Yaklasan tasiyicisiz Drop/hediye icin yer: fazla dekor kadraj disindaysa kapanir, gorunurse yayla cekilir.
            int wantNow = Mathf.Min(want, Mathf.Max(0, MaxFlyers - owned - _reserve));
            for (int f = MaxFlyers - 1; f >= 0 && idle > wantNow; f--)
            {
                FlyerBody b = _flyers[f];
                if (!b.Active || b.Owned || b.Dismissed) continue;
                if (CarrierPath.MaybeVisible(b.Transform.position, b.Radius, playerZ)) b.Dismiss(rm);
                else { b.Deactivate(); _carrier[f].Active = false; }
                idle--;
            }
            for (int f = 0; f < MaxFlyers && idle < wantNow; f++)
            {
                if (_flyers[f].Active) continue;
                _flyers[f].StartIdle(idleKind, playerZ, ((_spawnCounter++) & 1) == 0 ? 1f : -1f, _spawnCounter + 3);
                _carrier[f].Active = false;
                idle++;
            }
            for (int f = 0; f < MaxFlyers; f++)
            {
                FlyerBody b = _flyers[f];
                if (!b.Active) continue;
                b.Tick(dt, playerZ, rm);
                if (b.Owned || !b.EdgeReached) continue;
                if (b.Dismissed) { b.Deactivate(); continue; }
                if (!wantAny || idle > wantNow || b.Kind != idleKind) { b.Deactivate(); idle--; }
                else b.Turn(b.Kind);
            }
        }

        // ---------------------------------------------------------------- hediye

        private void UpdateGift(float playerZ, float speed, float dt, bool rm)
        {
            if (!_gift.Used) return;
            float d = _gift.Z - playerZ;
            float dRel = GiftReleaseDistance(speed);
            float laneX = WorldLayout.LaneX(_gift.Lane);
            if (_gift.State == Pending)
            {
                if (d <= 0f)
                {
                    AbortCarrier(_gift.Flyer);
                    _gift = new GiftEntry { Flyer = -1 };
                    SkippedCount++;
                    return;
                }
                if (_gift.Flyer < 0)
                {
                    int b = BiomeIndex(_gift.Biome);
                    float edge = CarrierPath.EdgeMeters(dRel, 0f, laneX, _carrierHalf[b]);
                    if (d - dRel <= edge) _gift.Flyer = AcquireGiftCarrier(d, dRel, rm);
                    if (_gift.Flyer < 0 && d - dRel <= edge + ReserveLeadMeters) _reserve++;
                }
                if (d <= dRel)
                {
                    if (_gift.Flyer < 0) _gift.Flyer = AcquireGiftCarrier(d, dRel, rm);
                    if (_gift.Flyer < 0)
                    {
                        // Ucaksiz hediye yok.
                        CarrierlessGiftSkips++;
                        SkippedCount++;
                        _gift = new GiftEntry { Flyer = -1 };
                        return;
                    }
                    _crate.Begin(laneX, _gift.Z, GiftReleaseScale, rm);
                    if (_flyers[_gift.Flyer].Carrying) CarrierGiftReleases++;
                    ReleaseCarrier(_gift.Flyer, playerZ, true);
                    _gift.Flyer = -1;
                    _gift.State = 1;
                }
            }
            else
            {
                if (_gift.State == 1) _crate.Step(dt, rm);
                if (d < -PassedMeters)
                {
                    _crate.Hide();
                    _gift = new GiftEntry { Flyer = -1 };
                }
            }
        }

        private void HandlePicked(GiftCrate crate)
        {
            _gift.State = 2;
            int index = _gift.Index;
            GiftContent content = GiftLogic.PickSeeded(_seed, index);
            LastGiftIndexUsed = index;
            LastGiftContent = content;
            LastGiftPosition = crate.transform.position;
            GiftOpenCount++;
            if (content == GiftContent.PowerUp)
            {
                PowerUpKind kind = GiftLogic.PickPowerUp(_seed, index);
                LastGiftPowerUp = kind;
                SpawnPowerUp(kind, crate.X, crate.Z + 1.6f);
            }
            Action<GiftContent> h = GiftOpened;
            if (h != null) h(content);
        }

        // Hediyeden cikan guclendirici: mevcut PowerUpFactory/PowerUpPickup yolu (etiket + trigger; CollisionDetection alir).
        private void SpawnPowerUp(PowerUpKind kind, float x, float z)
        {
            RetirePowerUp();
            GameObject go = _powerUps[(int)kind];
            go.transform.position = new Vector3(x, ChunkDecor.PowerUpY, z);
            go.SetActive(true);
            go.GetComponent<PowerUpPickup>().ResetPickup();
            _activePowerUp = go;
            _activePowerUpZ = z;
        }

        private void RetirePowerUp()
        {
            if (_activePowerUp == null) return;
            _activePowerUp.SetActive(false);
            _activePowerUp = null;
        }

        private void UpdatePowerUp(float playerZ)
        {
            if (_activePowerUp != null && _activePowerUpZ < playerZ - PassedMeters) RetirePowerUp();
        }
    }
}
