using System.Collections.Generic;
using Bendrunner.Chaser;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Tohumlu parca akisi ve havuzlama. Dunya z'si surekli artar (kayma yok). Parcalari PatternComposer uretir
    /// (ChunkSequencer kalip modu; DEGISKEN uzunluk 19/38/57 m, bolge kosu mesafesinden). Giris parcasi (engelsiz)
    /// oyuncunun EntryBehind gerisinde kurulur; ilk parcanin basindan (AheadCount + 1) x 19 m hazir tutulur (19 m parcalarla eskisi gibi AheadCount + 1 parca), tamamen arkada
    /// kalan parca (BehindKeep payiyla) havuza doner. Hiz/zorluk DifficultyCurve(MinSpeed, MaxSpeed, RampSeconds);
    /// zaman = kosu suresi (yalnizca GameState.Playing iken akar). Coin izi CoinPath'ten (gecilebilir yol boyunca).
    /// Guclendiriciler PowerUpSchedule(seed): yuva (z 18) yalniz 19 m parcada; uzun parcada sayac ilerler, yer yok.
    /// Engel derisi parcanin biyomundan (ChunkMeta.Biome; ForceZone > 0 ise ZoneRules.BiomeOfZone; yolla ayni kaynak; adalar kendi hesabinda: IslandFactory.BiomeAt). Bosluk (Gap) parcasinda yol
    /// parcalara bolunur, delik seridinde yol yok. MovingBlock/SwingBar hareketi her karede OYUNCU UZAKLIGINDAN
    /// (zaman degil). Drop kayitlari SkyDropDirector'in isidir: burada nesne kurulmaz.
    /// GameLogic.OnGameReset: bir sonraki karede (oyuncu yeniden konumlandiktan sonra) yeni tohumla bastan kurar.
    /// Yer yuksekligi (vagon): Ground, YALNIZ etkin parcalarin guvertelerini (ChunkMeta.Decks, dunya z'sinde)
    /// tasir: parca kurulunca AddChunk, parca geri verilince (ya da Begin'de) Clear + kalan etkin parcalar yeniden (GroundField'da
    /// tekil silme yok; liste kapasitesi sinirli kalir, tahsis yok). Dunya z'si kaymaz. Tuketici baglantisi (PlayerController.Ground)
    /// GameWiring'dedir.
    /// </summary>
    public sealed class WorldStreamer : MonoBehaviour, IChunkClearer
    {
        public Transform Player;

        /// <summary>
        /// Yer yuksekligi alani (analitik; fizik collider'i degil): etkin parcalarin guverteleri, dunya z'sinde. Ayni nesne
        /// kosu boyunca (Begin dahil) yerinde kalir; tuketici (PlayerController, CameraFollow, ChaserDirector) bunu tutar.
        /// </summary>
        public readonly GroundField Ground = new GroundField();

        /// <summary>false: Ground beslenmez (olcum/test: GC A/B karsilastirmasi; sonraki Begin'den itibaren). Varsayilan true.</summary>
        [System.NonSerialized] public bool FeedGround = true;

        /// <summary>Ilk parcanin basindan (AheadCount + 1) x 19 m parca hazir tutulur.</summary>
        public int AheadCount = 6;

        /// <summary>Parcanin sonu oyuncunun bu kadar gerisinde kalinca geri verilir (arkadaki kamera icin pay).</summary>
        public float BehindKeep = 12f;

        /// <summary>Giris parcasinin basi, oyuncunun bu kadar gerisinde kurulur.</summary>
        public float EntryBehind = 8f;

        public float MinSpeed = DifficultyCurve.DefaultMinSpeed;
        public float MaxSpeed = 24f;
        public float RampSeconds = DifficultyCurve.DefaultRampSeconds;

        /// <summary>false: guclendirici dagitilmaz (test/olcum; sonraki Begin'den itibaren).</summary>
        public bool PowerUpsEnabled = true;

        /// <summary>Bonus olaylari (Coin Rain, Rainbow Bridge, Fever Gate, Gem, hediye). Bonus sistemi acar; o zamana dek kapali.</summary>
        public bool BonusEvents;

        /// <summary>
        /// Vagon kaliplari (PatternComposer.WagonsEnabled) uretilsin mi? Varsayilan false: dunya mevcut akisla birebir ayni
        /// (rastgele dizi de degismez). Yeni composer kurulurken (sonraki Begin'den itibaren) composer'a yazilir; baglayici
        /// (1d, GameWiring) ve testler acar, burada kendiliginden acilmaz.
        /// </summary>
        public bool WagonsEnabled;

        /// <summary>Olcum/test: 0 = bolge kosu mesafesinden; &gt; 0 = her parca bu bolgeden (sonraki Begin'den).</summary>
        public int ForceZone;

        /// <summary>Olcum/test: kosu bu mesafeden (m) ve bu sureden (sn, hiz egrisi) baslar (sonraki Begin'den).</summary>
        public float StartMeters;
        public float StartRunSeconds;

        /// <summary>Start'ta kendiliginden kosu baslatilsin mi (0 tohum = zamandan).</summary>
        public bool BeginOnStart = true;
        public int StartSeed;

        public sealed class ActiveChunk
        {
            public ChunkMeta Meta;
            public float StartZ;
            public float Length;
            public int Biome;
            public GameObject Root;

            /// <summary>Oyuncuyu durduran engeller ("Obstacle" etiketli: Block, Low, High, MovingBlock, SwingBar, Tunnel).</summary>
            public readonly List<GameObject> Obstacles = new List<GameObject>();

            /// <summary>Durdurmayan oynanis nesneleri: Gap, SpringPad, Ramp, BoostPad.</summary>
            public readonly List<GameObject> Pads = new List<GameObject>();

            public readonly List<GameObject> Coins = new List<GameObject>();
            public readonly List<GameObject> PowerUps = new List<GameObject>();
            public readonly List<GameObject> Islands = new List<GameObject>();
            public readonly List<IslandFloat> Floats = new List<IslandFloat>();
            public readonly List<GameObject> RoadPieces = new List<GameObject>();

            /// <summary>RoadPieces ile ayni sirada delikli yol onbellek anahtarlari (birakilinca referans duser).</summary>
            public readonly List<long> RoadKeys = new List<long>();

            /// <summary>Hediye bu parcanin z 18 guclendirici yuvasini aldi (SkyDropDirector.OnChunkSpawned true).</summary>
            public bool GiftSlot;
            public readonly List<MovingBlockMotion> Movers = new List<MovingBlockMotion>();
            public readonly List<SwingBarMotion> Swings = new List<SwingBarMotion>();

            public float EndZ { get { return StartZ + Length; } }

            internal void Clear()
            {
                Meta = null;
                Root = null;
                Obstacles.Clear();
                Pads.Clear();
                Coins.Clear();
                PowerUps.Clear();
                Islands.Clear();
                Floats.Clear();
                RoadPieces.Clear();
                RoadKeys.Clear();
                GiftSlot = false;
                Movers.Clear();
                Swings.Clear();
            }
        }

        /// <summary>Ada nefesi ve SwingBar salinimi durur (kilit yine olur), yastik yaylanmaz.</summary>
        public bool ReducedMotion { get; set; }

        /// <summary>
        /// Gokten birakilanlar (SkyDropDirector). Verilirse Begin onu da (ayni tohumla) baslatir/sifirlar ve her parca
        /// OnChunkSpawned(meta, parca basi dunya z'si, composer.LastEvents) ile beslenir; hediye parcanin z 18 yuvasini
        /// aldiysa o parcaya guclendirici konmaz (PowerUpSchedule sayaci yine ilerler). Drop icin burada nesne kurulmaz.
        /// </summary>
        public SkyDropDirector SkyDrops;

        /// <summary>Sabah profilinin 19 m yol mesh'i (faz 0; RoadProfiles onbellegi, tema renkleri buna da yazilir).</summary>
        public Mesh RoadMesh { get { EnsurePools(); return RoadProfiles.MeshFor(0, 0f, PassabilityTuning.DefaultChunkLength); } }

        // Ada tema anahtarlari: ozgun kose renkleri (sabah paleti) -> tema renkleri (yol artik RoadProfiles slotlarindan).
        private static readonly Color32[] ThemeKeys =
        {
            Palette.RoadPink, Palette.RoadCream, Palette.RoadEdge, Palette.IslandGrass, Palette.IslandSoil
        };
        private readonly Color32[] _themeTo = (Color32[])ThemeKeys.Clone();
        private bool _themed;
        private ThemeData _theme;

        /// <summary>Bosluklu parcanin yol parcasi (delik kesilmis profil mesh'i): onbellek girdisi.</summary>
        private sealed class CutEntry
        {
            public Mesh Mesh;
            public byte[] Slots;
            public int Refs;
            public int Stamp;
        }

        /// <summary>Bosluklu parca yol mesh onbellegi siniri; asilinca kullanilmayan en eski girdi atilir.</summary>
        public const int MaxCutMeshes = 160;

        private readonly Dictionary<long, CutEntry> _cuts = new Dictionary<long, CutEntry>();
        private readonly Color32[] _cutTable = new Color32[RoadPalette.SlotCount];
        private Color32[] _cutShared = new Color32[0];
        private int _cutStamp;
        private readonly List<float> _breaks = new List<float>(8);

        /// <summary>Delik kesilmis yol mesh onbellegindeki girdi sayisi (test/izleme).</summary>
        public int CutMeshCount { get { return _cuts.Count; } }

        /// <summary>Kurulan delikli yol mesh'i sayisi (onbellek iskasi; test/izleme).</summary>
        public int CutMeshBuilds { get; private set; }

        /// <summary>Hediyenin z 18 yuvasini aldigi parca sayisi (bu Begin'den beri; test/izleme).</summary>
        public int GiftSlotsTaken { get; private set; }

        private readonly List<ActiveChunk> _active = new List<ActiveChunk>();
        private readonly Stack<ActiveChunk> _chunkPool = new Stack<ActiveChunk>();
        private readonly Dictionary<int, GameObjectPool> _obstaclePools = new Dictionary<int, GameObjectPool>();
        private readonly Dictionary<PowerUpKind, GameObjectPool> _powerUpPools = new Dictionary<PowerUpKind, GameObjectPool>();
        private readonly GameObjectPool[] _islandPools = new GameObjectPool[IslandFactory.VariantCount];
        private GameObjectPool _coinPool;
        private GameObjectPool _rootPool;
        private GameObjectPool _roadPiecePool;
        private Transform _poolHome;

        private PatternComposer _composer;
        private ChunkSequencer _sequencer;
        private PowerUpSchedule _powerUpSchedule;
        private DifficultyCurve _curve;
        private ChunkMeta _prev;
        private float _nextZ;
        private float _originZ; // kosu mesafesi 0'in dunya z'si (biyom icin)
        private int _chunkIndex;
        private int _forcedChunkInZone;
        private int _coinLane = 1;
        private int _nextObstacleId = 1;
        private bool _resetPending;
        private bool _begun;
        private float _lastPlayerZ;

        /// <summary>Standart (en kisa) parca uzunlugu; parcalar 19/38/57 m olabilir (ActiveChunk.Length).</summary>
        public float ChunkLengthWorld { get { return PassabilityTuning.DefaultChunkLength; } }

        public int Seed { get; private set; }
        public float RunSeconds { get; private set; }
        public float CurrentSpeed { get { return _curve != null ? _curve.Speed(RunSeconds) : MinSpeed; } }
        public float Difficulty01 { get { return _curve != null ? _curve.Difficulty01(RunSeconds) : 0f; } }
        public IReadOnlyList<ActiveChunk> ActiveChunks { get { return _active; } }

        /// <summary>Kalip uretici (bolge, olay ve gecmis; test ve bonus olaylari icin salt okunur).</summary>
        public PatternComposer Composer { get { return _composer; } }

        /// <summary>Kac kez Begin cagrildi (test ve izleme icin).</summary>
        public int BuildCount { get; private set; }

        /// <summary>Dunya z'sinin kosu mesafesi (m).</summary>
        public float DistanceAt(float worldZ)
        {
            return worldZ - _originZ;
        }

        private void OnEnable()
        {
            GameLogic.OnGameReset += HandleGameReset;
        }

        private void OnDisable()
        {
            GameLogic.OnGameReset -= HandleGameReset;
        }

        private void Start()
        {
            if (BeginOnStart && !_begun)
                Begin(StartSeed != 0 ? StartSeed : System.Environment.TickCount);
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        private void HandleGameReset()
        {
            _resetPending = true;
        }

        /// <summary>Bir adim: kosu suresi (Playing iken), bekleyen yeniden kurulum, akis, hareketli engeller.</summary>
        public void Tick(float deltaTime)
        {
            if (_resetPending)
            {
                _resetPending = false;
                Begin(NextSeed());
                return;
            }
            if (!_begun) return;
            if (GameLogic._gameState == GameLogic.GameState.Playing && deltaTime > 0f)
                RunSeconds += deltaTime;
            Stream();
            PoseMovers(deltaTime);
            FloatIslands(deltaTime);
        }

        /// <summary>
        /// Tema (ThemeDirector'in o anki karisim rengi): tum biyom yol profilleri (RoadProfiles.SetThemeAll; slotlar
        /// zemin/krem/kenar/bulut golgesi), delikli yol parcalari ve ada (cim/toprak) kose renkleri. Engel, coin,
        /// guclendirici ve agac-topu renkleri sabit kalir. Paylasilan mesh'ler bir kez yeniden boyanir; cagiran yalniz
        /// tema basamagi degisince cagirir. Begin'den once cagrilirsa kurulumda uygulanir. Tahsis yok.
        /// </summary>
        public void ApplyTheme(ThemeData theme)
        {
            _theme = theme;
            _themeTo[0] = theme.RoadPink;
            _themeTo[1] = theme.RoadCream;
            _themeTo[2] = theme.RoadEdge;
            _themeTo[3] = theme.IslandGrass;
            _themeTo[4] = theme.IslandSoil;
            _themed = true;
            Recolor();
        }

        private void Recolor()
        {
            if (!_themed) return;
            RoadProfiles.SetThemeAll(_theme);
            RoadPalette.Fill(_theme, _cutTable);
            foreach (KeyValuePair<long, CutEntry> kv in _cuts)
                if (kv.Value.Mesh != null) RoadMeshBuilder.RecolorSlots(kv.Value.Mesh, kv.Value.Slots, _cutTable, _cutShared);
            IslandFactory.Recolor(ThemeKeys, _themeTo);
        }

        private void FloatIslands(float dt)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                List<IslandFloat> floats = _active[i].Floats;
                for (int j = 0; j < floats.Count; j++)
                    floats[j].Step(dt, ReducedMotion);
            }
        }

        // Hareketli engeller: konum yalniz oyuncu uzakligindan (zaman degil). Hiz yalniz yanal hiz raporu icin.
        private void PoseMovers(float dt)
        {
            if (Player == null) return;
            float pz = Player.position.z;
            float speed = dt > 0f ? Mathf.Max(0f, (pz - _lastPlayerZ) / dt) : 0f;
            _lastPlayerZ = pz;
            for (int i = 0; i < _active.Count; i++)
            {
                List<MovingBlockMotion> movers = _active[i].Movers;
                for (int j = 0; j < movers.Count; j++) movers[j].Pose(movers[j].WorldZ - pz, speed);
                List<SwingBarMotion> swings = _active[i].Swings;
                for (int j = 0; j < swings.Count; j++) swings[j].Pose(swings[j].WorldZ - pz, ReducedMotion);
            }
        }

        /// <summary>Dunyayi bu tohumla bastan kurar: giris parcasi + (AheadCount + 1) x 19 m'ye dek parcalar.</summary>
        public void Begin(int seed)
        {
            EnsurePools();
            ReleaseAll();
            Ground.Clear();

            Seed = seed;
            _curve = new DifficultyCurve(MinSpeed, MaxSpeed, RampSeconds);
            RunSeconds = Mathf.Max(0f, StartRunSeconds);
            _prev = null;
            _chunkIndex = 0;
            _forcedChunkInZone = 0;
            _coinLane = 1;
            float pz = Player != null ? Mathf.Floor(Player.position.z) : 0f;
            _lastPlayerZ = Player != null ? Player.position.z : 0f;
            _nextZ = pz - EntryBehind;
            _originZ = pz - StartMeters;
            _composer = new PatternComposer(seed, BonusEvents, _nextZ + ChunkLibrary.Entry.Length - _originZ);
            _composer.WagonsEnabled = WagonsEnabled;
            _sequencer = new ChunkSequencer(_composer);
            _powerUpSchedule = new PowerUpSchedule(seed);
            GiftSlotsTaken = 0;
            if (SkyDrops != null) SkyDrops.Begin(Player, seed); // yeni kosu: dusenler/hediye/ucanlar havuza (Reset)

            Spawn(ChunkLibrary.Entry, CurrentSpeed);
            Fill();
            Recolor();

            _begun = true;
            BuildCount++;
            PoseMovers(0f);
        }

        private int NextSeed()
        {
            unchecked
            {
                return Seed * 1103515245 + 12345 + BuildCount;
            }
        }

        private void Stream()
        {
            if (Player == null) return;
            float pz = Player.position.z;
            bool decksChanged = false;
            while (_active.Count > 0 && _active[0].EndZ < pz - BehindKeep)
            {
                if (_active[0].Meta.Decks.Count > 0) decksChanged = true;
                Release(_active[0]);
                _active.RemoveAt(0);
            }
            if (decksChanged && FeedGround) SyncGround();
            Fill();
        }

        // Ilk parcanin basindan (AheadCount + 1) x 19 m (19 m parcalarla eskisi gibi sabit AheadCount + 1 parca); arkada
        // uzun (38/57 m) parca dururken de oyuncunun onunde en az eski on gorus (AheadCount x 19 - BehindKeep) kalir.
        private void Fill()
        {
            float span = (AheadCount + 1) * PassabilityTuning.DefaultChunkLength;
            float pz = Player != null ? Player.position.z : _nextZ;
            float minAhead = span - PassabilityTuning.DefaultChunkLength - BehindKeep;
            while (_active.Count == 0 || _nextZ < Mathf.Max(_active[0].StartZ + span, pz + minAhead)) SpawnNext();
        }

        private void SpawnNext()
        {
            // Parcaya varis anindaki hiz ve zorluk (hiz monoton artar; varis hizi daha siki).
            float speedNow = Mathf.Max(CurrentSpeed, 1f);
            float ahead = Player != null ? Mathf.Max(0f, _nextZ - Player.position.z) : 0f;
            float t = RunSeconds + ahead / speedNow;
            float speed = Mathf.Max(_curve.Speed(t), 1f);
            float difficulty = _curve.Difficulty01(t);
            ChunkMeta meta = ForceZone > 0
                ? _composer.Next(speed, difficulty, ForceZone, _forcedChunkInZone++)
                : _sequencer.Next(_prev, speed, difficulty);
            Spawn(meta, speed);
        }

        private void Spawn(ChunkMeta meta, float speed)
        {
            ActiveChunk chunk = _chunkPool.Count > 0 ? _chunkPool.Pop() : new ActiveChunk();
            chunk.Meta = meta;
            chunk.StartZ = _nextZ;
            chunk.Length = meta.Length;
            // Engel derisi yol ile ayni kaynaktan: parcanin Meta.Biome'u (bolge kapisinda degisir; adalar kendi hesabinda).
            chunk.Biome = ForceZone > 0 ? ZoneRules.BiomeOfZone(ForceZone) : meta.Biome;
            chunk.Root = _rootPool.Get(transform);
            chunk.Root.name = "Chunk_" + _chunkIndex + "_" + meta.Id;
            chunk.Root.transform.localPosition = new Vector3(0f, 0f, _nextZ);

            BuildRoad(chunk);
            SpawnObstacles(chunk);
            SpawnCoins(chunk, speed);

            if (meta == ChunkLibrary.Entry)
            {
                ChunkDecor decor = ChunkLibrary.GetDecor(meta.Id);
                for (int i = 0; i < decor.PowerUps.Count; i++)
                    SpawnPowerUp(chunk, decor.PowerUps[i]);
            }
            // Gokten birakilanlar: Drop kayitlari ve hediye. Hediye z 18 yuvasini aldiysa guclendirici konmaz.
            if (SkyDrops != null)
            {
                ChunkEvents events = meta == ChunkLibrary.Entry ? default(ChunkEvents) : _composer.LastEvents;
                chunk.GiftSlot = SkyDrops.OnChunkSpawned(meta, chunk.StartZ, events);
                if (chunk.GiftSlot) GiftSlotsTaken++;
            }
            // Yuva (z 18) yalniz standart 19 m parcada; uzun parcada (set-piece) ve hediyeli parcada sayac yine ilerler.
            PowerUpSlot scheduled;
            if (meta != ChunkLibrary.Entry && _powerUpSchedule != null && _powerUpSchedule.Next(out scheduled) && PowerUpsEnabled
                && !chunk.GiftSlot && meta.Length <= PassabilityTuning.DefaultChunkLength + 1e-3f && !PatternComposer.IsBonus(meta))
                SpawnPowerUp(chunk, scheduled);

            SpawnIslands(chunk);

            _active.Add(chunk);
            if (FeedGround && meta.Decks.Count > 0) Ground.AddChunk(meta, chunk.StartZ);
            _prev = meta;
            _nextZ += meta.Length;
            _chunkIndex++;
        }

        private void SpawnObstacles(ActiveChunk chunk)
        {
            Transform root = chunk.Root.transform;
            IReadOnlyList<ChunkObstacle> obstacles = chunk.Meta.Obstacles;
            for (int i = 0; i < obstacles.Count; i++)
            {
                ChunkObstacle o = obstacles[i];
                if (o.Kind == ObstacleKind.Drop) continue; // gokten dusen nesne (SkyDropDirector)
                GameObject go = PoolFor(o.Kind, chunk.Biome).Get(root);
                float x = o.Kind == ObstacleKind.Ramp ? 0f : WorldLayout.LaneX(o.Lane);
                go.transform.localPosition = new Vector3(x, 0f, o.ZStart);
                go.transform.localRotation = Quaternion.identity;
                ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                info.Id = _nextObstacleId++;
                info.Lane = o.Lane;
                info.ToLane = o.ToLane;
                info.Kind = o.Kind;
                info.FinalKind = o.FinalKind;
                info.Flags = o.Flags;
                info.ZStart = chunk.StartZ + o.ZStart;
                info.ZEnd = chunk.StartZ + o.ZEnd;

                switch (o.Kind)
                {
                    case ObstacleKind.Gap:
                    case ObstacleKind.Tunnel:
                        ObstacleFactory.SetLength(go, o.ZEnd - o.ZStart);
                        break;
                    case ObstacleKind.Wagon:
                        ObstacleFactory.SetWagon(go, o.ZEnd - o.ZStart, o.Flags);
                        break;
                    case ObstacleKind.MovingBlock:
                        MovingBlockMotion m = go.GetComponent<MovingBlockMotion>();
                        m.WorldZ = info.ZStart;
                        m.Configure(x, WorldLayout.LaneX(o.ToLane), o.TriggerDistance);
                        chunk.Movers.Add(m);
                        break;
                    case ObstacleKind.SwingBar:
                        SwingBarMotion s = go.GetComponent<SwingBarMotion>();
                        s.WorldZ = info.ZStart;
                        s.Configure(o.FinalKind, o.TriggerDistance);
                        ObstacleFactory.SetSwingLane(go, o.Lane);
                        chunk.Swings.Add(s);
                        break;
                    case ObstacleKind.SpringPad:
                        PadSpring pad = go.GetComponent<PadSpring>();
                        pad.ReducedMotion = ReducedMotion;
                        pad.Rest();
                        break;
                }
                if (ObstacleFactory.IsHazard(o.Kind)) chunk.Obstacles.Add(go);
                else chunk.Pads.Add(go);
            }
        }

        // Coin izi: giris parcasinda el yapimi dekor, digerlerinde CoinPath (onceki parcanin cikis seridinden).
        private void SpawnCoins(ActiveChunk chunk, float speed)
        {
            Transform root = chunk.Root.transform;
            if (chunk.Meta == ChunkLibrary.Entry)
            {
                ChunkDecor decor = ChunkLibrary.GetDecor(chunk.Meta.Id);
                for (int i = 0; i < decor.Coins.Count; i++) PlaceCoin(chunk, root, decor.Coins[i]);
                return;
            }
            List<CoinSpot> coins = CoinPath.Build(chunk.Meta, _coinLane, speed, unchecked(Seed * 486187739 + _chunkIndex));
            for (int i = 0; i < coins.Count; i++)
                if (!InSwingArc(chunk.Meta, coins[i], speed)) PlaceCoin(chunk, root, coins[i]);
            PlaceSwingArcs(chunk, root, speed);
            if (coins.Count > 0) _coinLane = coins[coins.Count - 1].Lane;
        }

        /// <summary>
        /// SwingBar-Low cevresinde coin izi burada yeniden kurulur (CoinPath'e dokunmadan): o seritte yay araligindaki
        /// CoinPath coinleri yerine, cubuk merkezinin iki yaninda 2 m arayla ziplama yayi (CoinPath.JumpArcY) konur;
        /// ip/cubuk hatti (merkez +-SwingCoinClearMeters) bos kalir (coin agirlik topu ya da cubugu kapatan sutun gibi
        /// okunuyordu). Iz kopmaz: merkez cevresindeki bosluk 4 m.
        /// </summary>
        public const float SwingCoinClearMeters = 1.2f;

        private static bool InSwingArc(ChunkMeta meta, CoinSpot c, float speed)
        {
            IReadOnlyList<ChunkObstacle> obs = meta.Obstacles;
            float half = 0.5f * speed * PassabilityTuning.JumpAirTime;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (o.Kind != ObstacleKind.SwingBar || o.FinalKind != ObstacleKind.Low || o.Lane != c.Lane) continue;
                float center = 0.5f * (o.ZStart + o.ZEnd);
                if (Mathf.Abs(c.Z - center) <= half) return true;
            }
            return false;
        }

        private void PlaceSwingArcs(ActiveChunk chunk, Transform root, float speed)
        {
            IReadOnlyList<ChunkObstacle> obs = chunk.Meta.Obstacles;
            float half = 0.5f * speed * PassabilityTuning.JumpAirTime;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (o.Kind != ObstacleKind.SwingBar || o.FinalKind != ObstacleKind.Low) continue;
                float center = 0.5f * (o.ZStart + o.ZEnd);
                for (float d = CoinPath.SpacingMeters; d <= half; d += CoinPath.SpacingMeters)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float z = center + side * d;
                        if (z < 0f || z > chunk.Length || Mathf.Abs(z - center) < SwingCoinClearMeters) continue;
                        float y = Mathf.Max(ChunkDecor.CoinY, CoinPath.JumpArcY(z, center, speed));
                        PlaceCoin(chunk, root, new CoinSpot(o.Lane, z, y));
                    }
                }
            }
        }

        private void PlaceCoin(ActiveChunk chunk, Transform root, CoinSpot c)
        {
            GameObject go = _coinPool.Get(root);
            go.transform.localPosition = new Vector3(WorldLayout.LaneX(c.Lane), c.Y, c.Z);
            go.GetComponent<CoinPickup>().ResetPickup();
            chunk.Coins.Add(go);
        }

        private void SpawnPowerUp(ActiveChunk chunk, PowerUpSlot p)
        {
            GameObject go = _powerUpPools[p.Kind].Get(chunk.Root.transform);
            go.transform.localPosition = new Vector3(WorldLayout.LaneX(p.Lane), ChunkDecor.PowerUpY, p.Z);
            go.GetComponent<PowerUpPickup>().ResetPickup();
            chunk.PowerUps.Add(go);
        }

        // Uzak adalar: tohum + parca sirasindan belirlenir (ayni tohum = ayni gokyuzu).
        private void SpawnIslands(ActiveChunk chunk)
        {
            System.Random rng = new System.Random(unchecked(Seed * 7919 + _chunkIndex * 104729));
            int count = rng.Next(0, 3);
            int biome = IslandFactory.BiomeAt(chunk.StartZ - _originZ); // adalar parcanin biyomundan
            for (int i = 0; i < count; i++)
            {
                int variant = IslandFactory.FirstVariant(biome) + rng.Next(0, IslandFactory.VariantsIn(biome));
                GameObject go = _islandPools[variant].Get(chunk.Root.transform);
                float side = rng.Next(0, 2) == 0 ? -1f : 1f;
                float x = side * (10f + (float)rng.NextDouble() * 14f); // telefon dikey kadrajinin gorunur bandi (yari genislik 0,27 x derinlik)
                bool above = rng.NextDouble() < 0.65;
                float y = above ? 3f + (float)rng.NextDouble() * 11f : -5f - (float)rng.NextDouble() * 8f;
                float z = (float)rng.NextDouble() * chunk.Length;
                float scale = 1.4f + (float)rng.NextDouble() * 2.2f;
                go.transform.localPosition = new Vector3(x, y, z);
                go.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                go.transform.localScale = Vector3.one * scale;
                chunk.Islands.Add(go);
                // Sabit nefes fazi konumdan turer (rng dizisi degismez: ayni tohum = ayni gokyuzu).
                IslandFloat f = go.GetComponent<IslandFloat>();
                f.Rest(y, z * 0.137f + x * 0.071f);
                chunk.Floats.Add(f);
            }
        }

        // ------------------------------------------------------------------ yol

        // Yol zemini parcanin biyom profilinden (RoadProfiles; biyom = chunk.Meta.Biome, kapida degisir), fazi parca
        // basinin kosu mesafesinden (desen parcadan parcaya kesintisiz). Bosluksuz parca: kokte tek profil mesh'i.
        // Bosluklu parca: z kirilma noktalarinda parcalara bolunur, her parca o araliktaki delik seritleri kesilmis profil
        // mesh'i (yuzey + boyali cizgi/civi dekoru delikte yok; onbellekli: biyom, faz, uzunluk, delik maskesi).
        private void BuildRoad(ActiveChunk chunk)
        {
            MeshFilter rootFilter = chunk.Root.GetComponent<MeshFilter>();
            MeshRenderer rootRenderer = chunk.Root.GetComponent<MeshRenderer>();
            IReadOnlyList<ChunkObstacle> obs = chunk.Meta.Obstacles;
            int biome = chunk.Meta.Biome;
            float start = chunk.StartZ - _originZ;
            _breaks.Clear();
            for (int i = 0; i < obs.Count; i++)
            {
                if (obs[i].Kind != ObstacleKind.Gap) continue;
                _breaks.Add(obs[i].ZStart);
                _breaks.Add(obs[i].ZEnd);
            }
            if (_breaks.Count == 0)
            {
                rootFilter.sharedMesh = RoadProfiles.MeshFor(biome, start, chunk.Length);
                rootRenderer.enabled = true;
                return;
            }
            rootRenderer.enabled = false;
            _breaks.Add(0f);
            _breaks.Add(chunk.Length);
            _breaks.Sort();
            for (int i = 0; i + 1 < _breaks.Count; i++)
            {
                float a = _breaks[i], b = _breaks[i + 1];
                if (b - a < 0.01f) continue;
                float mid = 0.5f * (a + b);
                int mask = 0;
                for (int k = 0; k < obs.Count; k++)
                {
                    ChunkObstacle o = obs[k];
                    if (o.Kind == ObstacleKind.Gap && o.ZStart < mid && mid < o.ZEnd) mask |= 1 << o.Lane;
                }
                GameObject piece = _roadPiecePool.Get(chunk.Root.transform);
                piece.transform.localPosition = new Vector3(0f, 0f, a);
                long key;
                piece.GetComponent<MeshFilter>().sharedMesh = AcquireCut(biome, start + a, b - a, mask, out key);
                piece.GetComponent<MeshRenderer>().enabled = true;
                chunk.RoadPieces.Add(piece);
                chunk.RoadKeys.Add(key);
            }
        }

        private static long CutKey(int biome, int phaseCm, int lengthCm, int holeMask)
        {
            return (long)(biome & 0xF) | ((long)(phaseCm & 0xFFFF) << 4) | ((long)(lengthCm & 0xFFFF) << 20) | ((long)(holeMask & 7) << 36);
        }

        /// <summary>
        /// Bosluklu parcanin yol parcasi: biyom profili, kosu mesafesi startZ'den faz, length (m), holeMask bit i = serit i'de
        /// yol yok. Onbellekli (biyom, faz, uzunluk, maske) ve referans sayimli: parca birakilinca ReleaseCut. Onbellek
        /// MaxCutMeshes'i asarsa kullanilmayan en eski girdi atilir (sinirli buyume). Tema renkli.
        /// </summary>
        public Mesh RoadFor(int biome, float startZ, float length, int holeMask)
        {
            long key;
            Mesh m = AcquireCut(biome, startZ, length, holeMask, out key);
            ReleaseCut(key);
            return m;
        }

        private Mesh AcquireCut(int biome, float startZ, float length, int holeMask, out long key)
        {
            RoadProfile profile = RoadProfiles.For(biome);
            int phaseCm = RoadProfiles.PhaseCm(profile, startZ);
            key = CutKey(profile.Biome, phaseCm, Mathf.RoundToInt(length * 100f), holeMask);
            CutEntry e;
            if (_cuts.TryGetValue(key, out e) && e.Mesh != null)
            {
                e.Refs++;
                e.Stamp = ++_cutStamp;
                return e.Mesh;
            }
            if (e == null && _cuts.Count >= MaxCutMeshes) EvictCut();
            Mesh mesh = RoadMeshBuilder.Build(profile, length, phaseCm / 100f, RoadProfiles.ThemeOf(profile.Biome));
            if (holeMask != 0)
            {
                Mesh full = mesh;
                mesh = RoadMeshBuilder.CutLanes(full, holeMask);
                DestroyMesh(full);
            }
            CutMeshBuilds++;
            if (e == null)
            {
                e = new CutEntry();
                _cuts.Add(key, e);
            }
            e.Mesh = mesh;
            e.Slots = RoadMeshBuilder.SlotsOf(mesh);
            e.Refs++;
            e.Stamp = ++_cutStamp;
            if (_cutShared.Length < mesh.vertexCount) _cutShared = new Color32[mesh.vertexCount];
            return mesh;
        }

        private void ReleaseCut(long key)
        {
            CutEntry e;
            if (_cuts.TryGetValue(key, out e) && e.Refs > 0) e.Refs--;
        }

        // Kullanilmayan (Refs 0) en eski girdi atilir; hepsi kullanimdaysa sinir gecici asilir (aktif parca sayisi kadar).
        private void EvictCut()
        {
            long oldest = 0;
            int stamp = int.MaxValue;
            bool found = false;
            foreach (KeyValuePair<long, CutEntry> kv in _cuts)
            {
                if (kv.Value.Refs > 0 || kv.Value.Stamp >= stamp) continue;
                oldest = kv.Key;
                stamp = kv.Value.Stamp;
                found = true;
            }
            if (!found) return;
            DestroyMesh(_cuts[oldest].Mesh);
            _cuts.Remove(oldest);
        }

        private static void DestroyMesh(Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Object.Destroy(m);
            else Object.DestroyImmediate(m);
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<long, CutEntry> kv in _cuts) DestroyMesh(kv.Value.Mesh);
            _cuts.Clear();
        }

        // ------------------------------------------------------------------ havuzlar

        private GameObjectPool PoolFor(ObstacleKind kind, int biome)
        {
            int key = (int)kind * 8 + biome;
            GameObjectPool pool;
            if (!_obstaclePools.TryGetValue(key, out pool))
            {
                ObstacleKind k = kind;
                int b = biome;
                pool = new GameObjectPool(() => ObstacleFactory.Create(k, b), _poolHome);
                _obstaclePools.Add(key, pool);
            }
            return pool;
        }

        private void Release(ActiveChunk chunk)
        {
            ReturnObstacles(chunk.Obstacles);
            ReturnObstacles(chunk.Pads);
            for (int i = 0; i < chunk.Coins.Count; i++)
                _coinPool.Return(chunk.Coins[i]);
            for (int i = 0; i < chunk.PowerUps.Count; i++)
                _powerUpPools[chunk.PowerUps[i].GetComponent<PowerUpPickup>().Kind].Return(chunk.PowerUps[i]);
            for (int i = 0; i < chunk.Islands.Count; i++)
                _islandPools[IslandVariant(chunk.Islands[i])].Return(chunk.Islands[i]);
            for (int i = 0; i < chunk.RoadPieces.Count; i++)
                _roadPiecePool.Return(chunk.RoadPieces[i]);
            for (int i = 0; i < chunk.RoadKeys.Count; i++)
                ReleaseCut(chunk.RoadKeys[i]);
            _rootPool.Return(chunk.Root);
            chunk.Clear();
            _chunkPool.Push(chunk);
        }

        /// <summary>
        /// Haksizlik guvencesi (IChunkClearer; ChaserDirector sersemlemede cagirir): kutusu [zFrom, zTo] ile kesisen
        /// (zMax &gt;= zFrom ve zMin &lt;= zTo) etkin engel (Block/Low/High/MovingBlock/SwingBar/Tunnel) havuza doner ve
        /// parca listelerinden cikar (iki kez iade yok); her biri icin onCleared(kutu merkezi) bir kez cagrilir. Gap, pad ve
        /// rampa (ActiveChunk.Pads) ile coin dokunulmaz: yol deligi kapanirsa gorsel bozulur. Vagon da temizlenmez (rampali
        /// vagon tehdit degil; kirintiya donmesi okunaksiz; kapali vagon gelirse yalniz on yuzu karari sonraya birakildi). Gokten dusen Drop'lar da
        /// SkyDropDirector.ClearDropsInRange ile temizlenir. Tahsis yok (delege cagiranin).
        /// </summary>
        public void ClearObstaclesInRange(float zFrom, float zTo, System.Action<Vector3> onCleared)
        {
            for (int c = 0; c < _active.Count; c++)
            {
                ActiveChunk chunk = _active[c];
                List<GameObject> list = chunk.Obstacles;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    GameObject go = list[i];
                    ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                    if (info.Kind == ObstacleKind.Wagon) continue; // rampali vagon tehdit degil; 30 m'lik nesne kirintiya donmez
                    if (info.ZEnd < zFrom || info.ZStart > zTo) continue;
                    Collider col = go.GetComponent<Collider>();
                    Vector3 center = col != null ? col.bounds.center : go.transform.position;
                    list.RemoveAt(i);
                    MovingBlockMotion mover = go.GetComponent<MovingBlockMotion>();
                    if (mover != null) chunk.Movers.Remove(mover);
                    SwingBarMotion swing = go.GetComponent<SwingBarMotion>();
                    if (swing != null) chunk.Swings.Remove(swing);
                    PoolFor(info.Kind, info.Biome).Return(go);
                    if (onCleared != null) onCleared(center);
                }
            }
            if (SkyDrops != null) SkyDrops.ClearDropsInRange(zFrom, zTo, onCleared);
        }

        private void ReturnObstacles(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                ObstacleInfo info = list[i].GetComponent<ObstacleInfo>();
                PoolFor(info.Kind, info.Biome).Return(list[i]);
            }
        }

        // Etkin parcalarin guverteleri yeniden (Clear + AddChunk): yalniz parca geri verilince cagrilir; List kapasitesi sinirli, tahsis yok.
        private void SyncGround()
        {
            Ground.Clear();
            for (int i = 0; i < _active.Count; i++)
            {
                ChunkMeta meta = _active[i].Meta;
                if (meta.Decks.Count > 0) Ground.AddChunk(meta, _active[i].StartZ);
            }
        }

        private void ReleaseAll()
        {
            for (int i = 0; i < _active.Count; i++)
                Release(_active[i]);
            _active.Clear();
        }

        private int IslandVariant(GameObject island)
        {
            Mesh mesh = island.GetComponent<MeshFilter>().sharedMesh;
            for (int v = 0; v < IslandFactory.VariantCount; v++)
                if (mesh == IslandFactory.GetMesh(v)) return v;
            return 0;
        }

        private void EnsurePools()
        {
            if (_rootPool != null) return;

            GameObject home = new GameObject("WorldPool");
            home.transform.SetParent(transform, false);
            home.SetActive(false);
            _poolHome = home.transform;

            _rootPool = new GameObjectPool(() => CreateRoadHolder("Chunk"), _poolHome);
            _roadPiecePool = new GameObjectPool(() => CreateRoadHolder("RoadPiece"), _poolHome);
            _coinPool = new GameObjectPool(CoinFactory.Create, _poolHome);
            foreach (PowerUpKind kind in new[] { PowerUpKind.Invincible, PowerUpKind.CoinsDoubled, PowerUpKind.HighJump, PowerUpKind.Magnet })
            {
                PowerUpKind k = kind;
                _powerUpPools[k] = new GameObjectPool(() => PowerUpFactory.Create(k), _poolHome);
            }
            for (int v = 0; v < IslandFactory.VariantCount; v++)
            {
                int variant = v;
                _islandPools[v] = new GameObjectPool(() => IslandFactory.Create(variant), _poolHome);
            }

            // Kosu icinde ilk gorunumde mesh kurma (GC) olmasin: deriler ve sik yol parcalari onceden.
            ObstacleFactory.Warm();
            PrewarmRoads();
            PrewarmWagons();
        }

        /// <summary>Biyom basina vagon havuzu onceden (ekranda en cok 3 vagon; kosu icinde ilk vagonda nesne kurma olmasin).</summary>
        private const int WagonPrewarmPerBiome = 2;

        private void PrewarmWagons()
        {
            GameObject[] made = new GameObject[WagonPrewarmPerBiome];
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                GameObjectPool pool = PoolFor(ObstacleKind.Wagon, b);
                for (int i = 0; i < made.Length; i++) made[i] = pool.Get(_poolHome);
                for (int i = 0; i < made.Length; i++) pool.Return(made[i]);
            }
        }

        /// <summary>
        /// Tum biyom profillerinin 19/38/57 m mesh'leri, parca baslarinin alabilecegi her fazda (parca baslari tam metre:
        /// 19 m adimlariyla faz kumesi tum tam metre kalanlarini kapsar; periyot/ebob &lt;= 12). Delikli parcalar ilk
        /// gorunuste kurulur (onbellekli).
        /// </summary>
        public static void PrewarmRoads()
        {
            float[] lengths = { PassabilityTuning.DefaultChunkLength, PassabilityTuning.SetPieceLengthShort, PassabilityTuning.SetPieceLengthLong };
            for (int b = 0; b < RoadProfiles.Count; b++)
                for (int k = 0; k < 12; k++)
                    for (int i = 0; i < lengths.Length; i++)
                        RoadProfiles.MeshFor(b, k * PassabilityTuning.DefaultChunkLength, lengths[i]);
        }

        private static GameObject CreateRoadHolder(string name)
        {
            GameObject go = new GameObject(name);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Plain;
            return go;
        }
    }
}
