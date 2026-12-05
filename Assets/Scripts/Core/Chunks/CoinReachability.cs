using System;
using System.Collections.Generic;
using Bendrunner.Core.Input;
using Bendrunner.World;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Coin ulasilabilirlik denetleyicisi (saf hesap, Unity'siz; testler ve bot kullanir, oyun dongusu kullanmaz).
    /// TANIM (testler bu tanimi olcer):
    ///  (a) Tek-tek ulasilabilirlik: her coin icin, verilen giris seridinde yerlesik baslayan (parca basi, yerde) ve
    ///      verilen hizda kosan oyuncunun, hicbir engele carpmadan, coin'in (x, z, y) noktasindan alim yaricapi icinde
    ///      gectigi ve pencere sonuna dek yasadigi yasal bir yol vardir.
    ///  (b) Grup tutarliligi: z'ye gore sirali coin'lerde ardisik iki coin arasi &lt;= GroupGapMeters ise ayni gruptur
    ///      (CoinPath'in tek ogesi: cizgi, yay, slalom, ritim, kacis izi; 2 + bosluk + 2 kesikli grup tek gruptur). Bir
    ///      grubun TUM coin'leri tek bir surekli yasal yolla (sirayla) alinabilmeli. Grup en az GroupMinCoins coin'dir;
    ///      en yakin komsusu GroupGapMeters'tan uzak tek ya da cift coin yoktur (istisna: IsListedException).
    ///  (c) Cakisma: coin bir engelin hacmine (coin yaricapiyla) girmez, vagon govdesinin icinde (guverte yuzeyinin
    ///      altinda) durmaz, Gap seridinin uzerinde yer seviyesinde durmaz (InsideObstacle). Kayma gerektiren alcak
    ///      engelin ardinda kopuk coin ve ziplama yayi olmayan bosluk coin'i (a)/(b) yol aramasinda yakalanir.
    ///  (d) Parca birlesimi: dizide gruplar parca sinirindan gecebilir; pencere grubun son coin'inin parcasindan SONRAKI
    ///      parcanin sonuna dek uzar (sonraki parcanin ilk engeline gore de yasanir). Ayni kurallar.
    /// YASAL HAREKET MODELI (oyun kodundan; 1/60 sn adim, her StepsPerDecision adimda bir karar: bekle, zipla, egil,
    /// sola, saga):
    ///  - Serit: LaneMotor yayi (CoinPath.LaneShift; PlayerTuning m/k/c), iki serit komutu arasi
    ///    &gt;= PassabilityTuning.DefaultSwitchSeconds (gercek oyunda kuyruk daha cabuk; model temkinli).
    ///  - Ziplama: yalniz yerde ve inisten &gt;= CoinPath.LandReactSeconds sonra; y = BaseJumpForce t - g t^2 / 2
    ///    (PlayerTuning.BaseJumpForce, PassabilityTuning.Gravity); suzulme YOK (tus basili tutulmaz; temkinli).
    ///  - Egilme: PlayerTuning.SlideSeconds, boy SlideHeight; ustte tavan varsa surer. Havada egilme = dalis
    ///    (ActionRules.DiveVelocity, SlideDiveAccel/SlideDiveSpeed), inince egilir. Egilirken ziplama egilmeyi bitirir (ustte tavan yoksa; PlayerController.DoJump).
    ///  - Firlatma: SpringPad/Ramp (PassabilityTuning.SpringV0/RampV0), suzulmesiz. BoostPad hiz durtusu modelde
    ///    YOK (CoinPath de koreografiyi kosu hiziyla kurar; gercek etkiyi PlayMode bot olcumu gosterir).
    ///  - Vagon: zemin GroundField.HeightAt; yerde 45 dereceden dik yukselis on yuz (olum), rampa egiminden hizli
    ///    alcalis dusus; havadan inis yalniz ustten; yandan guverte kolonuna giris (SideReach = DeckHalfWidth + Radius
    ///    icinde, ayak ust yuzun altinda, yaklasiyor) olum.
    ///  - Engeller (WorldLayout olculeri): kutu yarim genislik ObstacleWidth / 2 + oyuncu Radius; Block/Drop 0-BlockHeight (Tall Block: 0-TallBlockHeight),
    ///    Low 0-LowHeight, High/Tunnel HighBottom-HighTop; SwingBar FinalKind konumunda; MovingBlock IKI seritte birden
    ///    (temkinli); Tunnel yan duvari; Gap seridinde yerde olum.
    ///  - Alim: oyuncu kapsulu (Radius, boy StandHeight/SlideHeight) ile coin tetik kuresi (CoinTriggerRadius) arasi
    ///    &lt; PickupReach (ReachMarginMeters temkin payi).
    /// Bulunan her yol modelde gercekten benzetilmis bir yoldur (yanlis "alinir" yok); durum birlestirme yalniz
    /// "alinamaz" yonunde temkinlidir.
    /// </summary>
    public static class CoinReachability
    {
        /// <summary>Benzetim adimi (sn) = oyunun sabit kare adimi (testlerde Time.captureDeltaTime).</summary>
        public const float StepSeconds = 1f / 60f;

        /// <summary>Karar araligi (adim): 0,05 sn'de bir girdi.</summary>
        public const int StepsPerDecision = 3;

        /// <summary>Coin tetik kuresi yaricapi (m). Kaynak: World/CoinFactory.cs SphereCollider.radius = 0.5 (orada literal,
        /// sabit degil; CoinFactory.Radius 0,45 yalniz gorsel disk).</summary>
        public const float CoinTriggerRadius = 0.5f;

        /// <summary>Alim temkin payi (m).</summary>
        public const float ReachMarginMeters = 0.05f;

        /// <summary>Kapsul ekseni ile coin merkezi arasi en buyuk uzaklik (m) = Radius + CoinTriggerRadius - pay.</summary>
        public const float PickupReach = PlayerTuning.Radius + CoinTriggerRadius - ReachMarginMeters;

        /// <summary>Ayni grubun ardisik iki coin'i arasi en buyuk z uzakligi (m): 2 m izgarada en cok bir bos hucre.</summary>
        public const float GroupGapMeters = 4f;

        /// <summary>Grup en az bu kadar coin (CoinPath.GroupMinCoins ile ayni).</summary>
        public const int GroupMinCoins = CoinPath.GroupMinCoins;

        /// <summary>SpringPad tetik yarim genisligi (m). Kaynak: World/ObstacleFactory.cs SetBox(box, 2.4f, ...) (literal).</summary>
        public const float PadHalfWidth = 1.2f;

        /// <summary>Tunel yan duvari kalinligi (m). Kaynak: ObstacleFactory.TunnelWallThickness (0,3; World katmaninda).</summary>
        public const float TunnelWallThickness = 0.3f;

        private const float HalfWidth = WorldLayout.ObstacleWidth * 0.5f;
        private const float Radius = PlayerTuning.Radius;
        private const float SideReach = PassabilityTuning.DeckHalfWidth + PlayerTuning.Radius; // = PlayerController.SideReach
        private const float ClimbSlope = 1f;   // tan(PlayerTuning.SlopeLimit 45 derece)
        private const float StepTol = 0.01f;   // kayan nokta payi (m)
        private const float SideTol = PlayerTuning.DeckEntryTolerance;
        private const float FallDepth = PassabilityTuning.DeckTopY + 1f;

        /// <summary>Hedef nokta (pencere/dizi koordinati: x yol merkezinden, y yoldan, z ilk parcanin basindan).</summary>
        public readonly struct Target
        {
            public readonly float X;
            public readonly float Y;
            public readonly float Z;

            public Target(float x, float y, float z)
            {
                X = x;
                Y = y;
                Z = z;
            }

            /// <summary>Parca koordinatindaki coin, parca basi dizide chunkStart iken.</summary>
            public static Target Of(CoinSpot c, float chunkStart)
            {
                return new Target(c.X, c.Y, c.Z + chunkStart);
            }
        }

        public enum MoveKind
        {
            Jump = 1,
            Slide = 2,
            Left = 3,
            Right = 4
        }

        /// <summary>Bulunan yolun bir girdisi: oyuncu Z'ye (dizi koordinati) gelince Kind.</summary>
        public struct Move
        {
            public float Z;
            public MoveKind Kind;
        }

        /// <summary>
        /// Parca dizisi (ardisik, bosluksuz) ve kosu hizi: engeller ve guverteler dizi koordinatinda.
        /// </summary>
        public sealed class Course
        {
            internal readonly List<ChunkObstacle> Obstacles = new List<ChunkObstacle>();
            internal readonly List<Deck> Decks = new List<Deck>();
            private float[] _starts = new float[0];
            private int _chunkCount;

            public float Speed { get; private set; }
            public float Length { get; private set; }
            public int ChunkCount { get { return _chunkCount; } }

            public Course(IList<ChunkMeta> chunks, float speed)
            {
                Reset(chunks, speed);
            }

            /// <summary>Ayni nesneyi yeni dizi/hizla doldurur (listeler yeniden kullanilir; oyun ici dogrulama).</summary>
            public void Reset(IList<ChunkMeta> chunks, float speed)
            {
                if (chunks == null) throw new ArgumentNullException("chunks");
                if (!(speed > 0f)) throw new ArgumentOutOfRangeException("speed");
                Speed = speed;
                Obstacles.Clear();
                Decks.Clear();
                if (_starts.Length < chunks.Count) _starts = new float[chunks.Count];
                _chunkCount = chunks.Count;
                float offset = 0f;
                for (int c = 0; c < chunks.Count; c++)
                {
                    _starts[c] = offset;
                    IReadOnlyList<ChunkObstacle> obs = chunks[c].Obstacles;
                    for (int i = 0; i < obs.Count; i++)
                    {
                        ChunkObstacle o = obs[i];
                        Obstacles.Add(new ChunkObstacle(o.Lane, o.ZStart + offset, o.ZEnd + offset, o.Kind, o.ToLane, o.FinalKind,
                            o.TriggerDistance, o.Flags));
                    }
                    IReadOnlyList<Deck> decks = chunks[c].Decks;
                    for (int i = 0; i < decks.Count; i++) Decks.Add(decks[i].Shifted(offset));
                    offset += chunks[c].Length;
                }
                Length = offset;
            }

            /// <summary>c. parcanin basi (dizi koordinati).</summary>
            public float StartOf(int chunk)
            {
                return _starts[chunk];
            }

            internal float Floor(float x, float z)
            {
                return GroundField.HeightAt(Decks, x, z);
            }
        }

        // ---------------------------------------------------------------- (b) gruplar ve (c) cakisma

        /// <summary>
        /// z'ye gore sirali hedefleri gruplara boler: starts'a her grubun ilk dizini eklenir (starts temizlenir).
        /// Ardisik iki hedef arasi z &gt; GroupGapMeters ise yeni grup.
        /// </summary>
        public static void SplitGroups(IList<Target> sorted, List<int> starts)
        {
            if (sorted == null) throw new ArgumentNullException("sorted");
            if (starts == null) throw new ArgumentNullException("starts");
            starts.Clear();
            for (int i = 0; i < sorted.Count; i++)
            {
                if (i == 0 || sorted[i].Z - sorted[i - 1].Z > GroupGapMeters + 1e-3f) starts.Add(i);
            }
        }

        /// <summary>
        /// Bilincli istisnalar (grup boyu kuralinin disinda tutulan tek coin'ler). Su an LISTE BOS: Drop'un yanindaki
        /// "guvenli yer" coin'i kacis izinin devami olarak yerlesir ve kendi grubuna (kacis kivrilmasi) baglanir.
        /// </summary>
        public static bool IsListedException(Course course, Target coin)
        {
            return false;
        }

        /// <summary>
        /// (c) Coin (gorsel yaricap CoinPath.CoinRadius ile) bir engelin hacmine giriyor mu? what: engel turu ve z'si.
        /// Block/Drop/MovingBlock (iki serit), Low ustu, High/Tunnel/SwingBar alti, vagon govdesi (guverte yuzeyi alti) ve
        /// Gap seridi uzerinde yer seviyesi (y &lt; CoinY + 0,5).
        /// </summary>
        public static bool InsideObstacle(Course course, Target t, out string what)
        {
            if (course == null) throw new ArgumentNullException("course");
            const float r = CoinPath.CoinRadius;
            List<ChunkObstacle> obs = course.Obstacles;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                if (t.Z + r <= o.ZStart || t.Z - r >= o.ZEnd) continue;
                float ox = GroundField.LaneX(o.Lane);
                bool near = Math.Abs(t.X - ox) < HalfWidth + r;
                bool hit = false;
                ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                switch (o.Kind)
                {
                    case ObstacleKind.Ramp:
                    case ObstacleKind.SpringPad:
                    case ObstacleKind.BoostPad:
                        break;
                    case ObstacleKind.Gap:
                        hit = Math.Abs(t.X - ox) < PassabilityTuning.LaneSpacing * 0.5f && t.Y < ChunkDecor.CoinY + 0.5f;
                        break;
                    case ObstacleKind.MovingBlock:
                        hit = (near || Math.Abs(t.X - GroundField.LaneX(o.ToLane)) < HalfWidth + r) && t.Y - r < WorldLayout.BlockHeight;
                        break;
                    case ObstacleKind.Wagon:
                        hit = near && t.Y - r < course.Floor(ox, t.Z) - 1e-3f;
                        break;
                    default:
                        if (!near) break;
                        if (k == ObstacleKind.Low) hit = t.Y - r < WorldLayout.LowHeight;
                        else if (k == ObstacleKind.High || k == ObstacleKind.Tunnel)
                            hit = t.Y + r > WorldLayout.HighBottom && t.Y - r < WorldLayout.HighTop;
                        else hit = t.Y - r < (ObstacleFlags.IsTallBlock(o.Kind, o.Flags) ? WorldLayout.TallBlockHeight : WorldLayout.BlockHeight); // Block, Drop
                        break;
                }
                if (hit)
                {
                    what = o.Kind + " serit " + o.Lane + " z " + o.ZStart.ToString("0.0") + "-" + o.ZEnd.ToString("0.0");
                    return true;
                }
            }
            what = null;
            return false;
        }

        // ---------------------------------------------------------------- (a)/(b) yol aramasi

        /// <summary>
        /// startLane'de yerlesik (yerde, startZ'de) baslayan oyuncu targets[first .. first + count) hedeflerinin HEPSINI
        /// sirayla alip endZ'ye dek yasayabilir mi? plan != null: bulunan yolun girdileri (dizi z'siyle) eklenir.
        /// count = 0: yalniz yasama (gecilebilirlik). Hedefler z'ye gore sirali olmali.
        /// </summary>
        public static bool CanCollect(Course course, int startLane, float startZ, float endZ, IList<Target> targets, int first,
            int count, List<Move> plan = null)
        {
            return CanCollect(course, startLane, startZ, endZ, targets, first, count, plan, int.MaxValue);
        }

        /// <summary>Dugum butceli bicim (oyun ici dogrulama): ziyaret edilen durum sayisi budget'i asarsa false (alinamaz sayilir).</summary>
        public static bool CanCollect(Course course, int startLane, float startZ, float endZ, IList<Target> targets, int first,
            int count, List<Move> plan, int budget)
        {
            if (course == null) throw new ArgumentNullException("course");
            if (targets == null) throw new ArgumentNullException("targets");
            if (startLane < 0 || startLane >= PassabilityTuning.LaneCount) throw new ArgumentOutOfRangeException("startLane");
            if (first < 0 || count < 0 || first + count > targets.Count) throw new ArgumentOutOfRangeException("count");
            // Havuzlu arama (yalniz bu statik yol; public Search nesneleri kendi tamponlarini tasir): sicak yolda ayirma yok.
            Search s = _pooled ?? (_pooled = new Search());
            s.Setup(course, startZ, endZ, targets, first, count);
            s.Budget = budget;
            return s.Run(startLane, plan);
        }

        [ThreadStatic] private static Search _pooled;

        // Hizdan bagimsiz tablolar (bir kez kurulur).
        private static readonly int CmdSteps = (int)Math.Ceiling(PassabilityTuning.DefaultSwitchSeconds / StepSeconds - 1e-4);
        private static readonly int SlideSteps = (int)Math.Ceiling(PlayerTuning.SlideSeconds / StepSeconds - 1e-4);
        private static readonly int ReactSteps = (int)Math.Ceiling(CoinPath.LandReactSeconds / StepSeconds - 1e-4);
        private static readonly float[] LaneFracTable = BuildLaneFrac();
        private static readonly float[][] AirTable =
        {
            Trajectory(PlayerTuning.BaseJumpForce), Trajectory(PassabilityTuning.SpringV0), Trajectory(PassabilityTuning.RampV0), Trajectory(0f)
        };

        private static float[] BuildLaneFrac()
        {
            float[] f = new float[CmdSteps + 1];
            for (int i = 0; i <= CmdSteps; i++) f[i] = CoinPath.LaneShift(i * StepSeconds);
            return f;
        }

        // Suzulmesiz balistik yorunge (kalkis zeminine gore): y_i = v0 t - g t^2 / 2, FallDepth altina dek.
        private static float[] Trajectory(float v0)
        {
            List<float> ys = new List<float>();
            for (int i = 0; ; i++)
            {
                float t = i * StepSeconds;
                float y = v0 * t - 0.5f * PassabilityTuning.Gravity * t * t;
                ys.Add(y);
                if (y <= -FallDepth) break;
            }
            return ys.ToArray();
        }

        public enum Mode { Ground = 0, Air = 1, Duck = 2, Dive = 3 }
        public enum AirKind { Jump = 0, Spring = 1, Ramp = 2, Fall = 3 }

        /// <summary>Oyuncu durumu (parcalar arasi tasinir: bot plani kesimdeki durumdan surer).</summary>
        public struct State
        {
            public int Lane, From, Switch;   // Switch: son serit komutundan beri adim (>= cmdSteps: yerlesik)
            public Mode Mode;
            public int ModeSteps;            // Air: kalkistan beri; Duck: egilmeden beri
            public float DiveY, DiveVy;      // Dive: yukseklik ve dikey hiz
            public float Base;               // Air: kalkis zemini
            public AirKind Air;
            public int Since;                // inisten beri adim
        }

        /// <summary>Tek pencerede arama (bot: RunFrom ile verilen durumdan, Replay ile girdileri yurutup kesimdeki durum).</summary>
        public sealed class Search
        {
            private Course _course;
            private float _v, _z0;
            private int _n;
            private Target[] _t = new Target[0];
            private int _tc;
            private int[] _nearFrom = new int[0], _nearTo = new int[0], _nearIdx = new int[0];
            private int _nearCount;
            private static readonly float[] _laneFrac = LaneFracTable;
            private static readonly float[][] _airY = AirTable;
            private static readonly int _cmdSteps = CmdSteps, _slideSteps = SlideSteps, _reactSteps = ReactSteps;
            private readonly Dictionary<long, int> _seen = new Dictionary<long, int>();
            private readonly List<Move> _rev = new List<Move>();
            public int Budget = int.MaxValue;

            internal Search()
            {
            }

            public Search(Course course, float startZ, float endZ, IList<Target> targets, int first, int count)
            {
                Setup(course, startZ, endZ, targets, first, count);
            }

            // Yeniden kullanim: tamponlar gerekirse buyur, yoksa ayni dizilerle doldurulur.
            internal void Setup(Course course, float startZ, float endZ, IList<Target> targets, int first, int count)
            {
                _course = course;
                _v = course.Speed;
                _z0 = startZ;
                _n = Math.Max(1, (int)Math.Ceiling((endZ - startZ) / (_v * StepSeconds) - 1e-6));
                if (_t.Length < count) _t = new Target[Math.Max(count, 2 * _t.Length)];
                _tc = count;
                for (int i = 0; i < count; i++) _t[i] = targets[first + i];
                _seen.Clear();
                _rev.Clear();
                Budget = int.MaxValue;

                // Adim basina yakin engeller (z +- 1,5 m): carpisma dongusu kisa kalir. Duz dizi: [_nearFrom[k], _nearTo[k]).
                List<ChunkObstacle> obs = course.Obstacles;
                int steps = _n + 2;
                if (_nearFrom.Length < steps)
                {
                    _nearFrom = new int[Math.Max(steps, 2 * _nearFrom.Length)];
                    _nearTo = new int[_nearFrom.Length];
                }
                _nearCount = 0;
                for (int k = 0; k < steps; k++)
                {
                    float z = Z(k);
                    _nearFrom[k] = _nearCount;
                    for (int i = 0; i < obs.Count; i++)
                    {
                        if (!(obs[i].ZStart - 1.5f < z && obs[i].ZEnd + 1.5f > z)) continue;
                        if (_nearCount == _nearIdx.Length) Array.Resize(ref _nearIdx, Math.Max(64, 2 * _nearIdx.Length));
                        _nearIdx[_nearCount++] = i;
                    }
                    _nearTo[k] = _nearCount;
                }
            }

            private float Z(int step)
            {
                return _z0 + step * _v * StepSeconds;
            }

            public bool Run(int lane, List<Move> plan)
            {
                State s = new State { Lane = lane, From = lane, Switch = _cmdSteps, Mode = Mode.Ground, Since = _reactSteps };
                if (!Search_(0, s, Collect(0, s, Z(0), _course.Floor(X(s), Z(0)), PlayerTuning.StandHeight))) return false;
                if (plan != null)
                    for (int i = _rev.Count - 1; i >= 0; i--) plan.Add(_rev[i]);
                return true;
            }

            /// <summary>Pencere basinda giris seridinde yerlesik, yerde durum.</summary>
            public State Init(int lane)
            {
                return new State { Lane = lane, From = lane, Switch = _cmdSteps, Mode = Mode.Ground, Since = _reactSteps };
            }

            /// <summary>Bir adimin z uzunlugu (m).</summary>
            public float StepLen { get { return _v * StepSeconds; } }

            /// <summary>Verilen durumdan (pencere basinda) hedeflerin hepsini alip sona dek yasayan yol; plan'a girdiler eklenir.</summary>
            public bool RunFrom(State s, List<Move> plan)
            {
                bool low = s.Mode == Mode.Ground || s.Mode == Mode.Duck;
                float f = _course.Floor(X(s), Z(0));
                if (!Search_(0, s, Collect(0, s, Z(0), low ? f : f + 1f, s.Mode == Mode.Duck ? PlayerTuning.SlideHeight : PlayerTuning.StandHeight))) return false;
                if (plan != null) for (int i = _rev.Count - 1; i >= 0; i--) plan.Add(_rev[i]);
                return true;
            }

            /// <summary>
            /// Girdileri (pencere z'si; z'si gecilen ilk adimda, bot gibi) s durumundan cutZ'ye dek yurutur ve oradaki durumu dondurur.
            /// Yasal olmayan girdi atlanir; carpismada deaths artar ve govde gecer (yer, egilme biter).
            /// </summary>
            public State Replay(State s, List<Move> moves, ref int next, float cutZ, ref int deaths)
            {
                int got = 0;
                for (int k = 0; k < _n && Z(k) < cutZ; k++)
                {
                    while (next < moves.Count && moves[next].Z <= Z(k) + 1e-3f)
                    {
                        State n = s;
                        if (Apply((int)moves[next].Kind, k, ref n)) s = n;
                        next++;
                    }
                    State before = s;
                    if (!Advance(k, ref s, ref got))
                    {
                        deaths++;
                        s = before;
                        s.Mode = Mode.Ground;
                        s.ModeSteps = 0;
                        s.Since = _reactSteps;
                        if (s.Switch < 1000) s.Switch++;
                    }
                }
                return s;
            }

            private long Key(int step, State s)
            {
                long k = step;
                k = k * 3 + s.Lane;
                k = k * 3 + s.From;
                k = k * 64 + Math.Min(s.Switch, _cmdSteps);
                k = k * 4 + (int)s.Mode;
                if (s.Mode == Mode.Dive) k = k * 512 + Math.Min(511, Math.Max(0, (int)(s.DiveY * 100f)));
                k = k * 512 + Math.Min(s.ModeSteps, 511);
                k = k * 4 + (int)s.Air;
                if (s.Mode == Mode.Air) k = k * 512 + Math.Min(511, Math.Max(0, (int)Math.Round(s.Base * 100f)));
                k = k * 64 + Math.Min(s.Since, _reactSteps);
                return k;
            }

            // Karar sirasi (yalniz hiz icin; sonuc siradan bagimsiz): siradaki hedefe dogru serit, bekle, zipla, egil, ote serit.
            private readonly int[] _order = new int[5];

            private bool Search_(int step, State s, int got)
            {
                if (step >= _n) return got == _tc;
                long key = Key(step, s);
                int prev;
                if (_seen.TryGetValue(key, out prev) && prev >= got) return false;
                if (_seen.Count >= Budget) return false; // dugum butcesi asildi: alinamaz sayilir
                _seen[key] = got;

                int toward = 0;
                if (got < _tc)
                {
                    float dx = _t[got].X - X(s);
                    if (dx > 0.5f) toward = 4;
                    else if (dx < -0.5f) toward = 3;
                }
                int m = 0;
                if (toward != 0) _order[m++] = toward;
                _order[m++] = 0;
                _order[m++] = 1;
                _order[m++] = 2;
                if (toward != 3) _order[m++] = 3;
                if (toward != 4 && m < 5) _order[m++] = 4;
                int a0 = _order[0], a1 = _order[1], a2 = _order[2], a3 = _order[3], a4 = _order[4];

                for (int ai = 0; ai < 5; ai++)
                {
                    int action = ai == 0 ? a0 : ai == 1 ? a1 : ai == 2 ? a2 : ai == 3 ? a3 : a4;
                    State n = s;
                    if (!Apply(action, step, ref n)) continue;
                    int k = step, g = got;
                    bool alive = true;
                    for (int i = 0; i < StepsPerDecision; i++)
                    {
                        if (!Advance(k, ref n, ref g)) { alive = false; break; }
                        k++;
                        if (g < _tc && Z(k) > _t[g].Z + PickupReach) { alive = false; break; }
                        if (k >= _n) break;
                    }
                    if (!alive) continue;
                    if (k >= _n)
                    {
                        if (g != _tc) continue;
                        Note(action, step);
                        return true;
                    }
                    if (Search_(k, n, g))
                    {
                        Note(action, step);
                        return true;
                    }
                }
                return false;
            }

            private void Note(int action, int step)
            {
                if (action == 0) return;
                _rev.Add(new Move { Z = Z(step), Kind = (MoveKind)action });
            }

            // 0 bekle, 1 zipla, 2 egil (havada dalis), 3 sola, 4 saga.
            private bool Apply(int action, int step, ref State s)
            {
                switch (action)
                {
                    case 0: return true;
                    case 1:
                        // Egilirken Jump egilmeyi bitirip ziplatir, ustte tavan varsa ziplamaz (PlayerController.DoJump:
                        // "Egilirken Jump egilmeyi iptal eder; ustte engel varsa kalkilamaz").
                        bool duckJump = s.Mode == Mode.Duck && s.Since >= _reactSteps && !CeilingOver(step, Z(step), X(s));
                        if (!duckJump && (s.Mode != Mode.Ground || s.Since < _reactSteps)) return false;
                        s.Mode = Mode.Air; s.Air = AirKind.Jump; s.ModeSteps = 0;
                        s.Base = _course.Floor(X(s), Z(step));
                        return true;
                    case 2:
                        if (s.Mode == Mode.Air)
                        {
                            float[] traj = _airY[(int)s.Air];
                            int i = Math.Min(s.ModeSteps, traj.Length - 1);
                            s.DiveY = s.Base + traj[i];
                            s.DiveVy = i + 1 < traj.Length ? (traj[i + 1] - traj[i]) / StepSeconds : 0f;
                            s.Mode = Mode.Dive; s.ModeSteps = 0;
                            return true;
                        }
                        if (s.Mode != Mode.Ground) return false;
                        s.Mode = Mode.Duck; s.ModeSteps = 0;
                        return true;
                    default:
                        int to = s.Lane + (action == 3 ? -1 : 1);
                        if (to < 0 || to >= PassabilityTuning.LaneCount || s.Switch < _cmdSteps) return false;
                        s.From = s.Lane; s.Lane = to; s.Switch = 0;
                        return true;
                }
            }

            private float X(State s)
            {
                float a = GroundField.LaneX(s.From), b = GroundField.LaneX(s.Lane);
                float f = s.Switch >= _laneFrac.Length ? 1f : _laneFrac[s.Switch];
                return a + (b - a) * f;
            }

            // Bir adim: durumu ilerletir; carpisma/dusus varsa false. got: alinan hedef sayisi.
            private bool Advance(int step, ref State s, ref int got)
            {
                float zPrev = Z(step), z = Z(step + 1);
                float xPrev = X(s);
                if (s.Switch < 1000) s.Switch++;
                if (s.Since < 1000) s.Since++;
                float x = X(s);
                float f = _course.Floor(x, z);
                float step_ = _v * StepSeconds;

                if (s.Mode == Mode.Ground || s.Mode == Mode.Duck)
                {
                    float fPrev = _course.Floor(xPrev, zPrev);
                    if (f > fPrev + step_ * ClimbSlope + StepTol) return false; // on yuz
                    if (f < fPrev - (step_ * PlayerTuning.DeckStickSlope + StepTol))
                    {
                        s.Mode = Mode.Air; s.Air = AirKind.Fall; s.ModeSteps = 0; s.Base = fPrev;
                    }
                }

                float y = f, h = PlayerTuning.StandHeight;
                if (s.Mode == Mode.Air)
                {
                    s.ModeSteps++;
                    float[] traj = _airY[(int)s.Air];
                    float ya = s.Base + traj[Math.Min(s.ModeSteps, traj.Length - 1)];
                    float yaPrev = s.Base + traj[Math.Min(s.ModeSteps - 1, traj.Length - 1)];
                    if (ya <= f)
                    {
                        if (!Landable(yaPrev, f)) return false;
                        s.Mode = Mode.Ground; s.ModeSteps = 0; s.Since = 0;
                    }
                    else y = ya;
                }
                else if (s.Mode == Mode.Dive)
                {
                    s.ModeSteps++;
                    s.DiveVy -= PassabilityTuning.Gravity * StepSeconds;
                    s.DiveVy = ActionRules.DiveVelocity(s.DiveVy, PlayerTuning.SlideDiveAccel, PlayerTuning.SlideDiveSpeed, StepSeconds);
                    float divePrev = s.DiveY;
                    s.DiveY += s.DiveVy * StepSeconds;
                    if (s.DiveY <= f)
                    {
                        if (!Landable(divePrev, f)) return false;
                        s.Mode = Mode.Duck; s.ModeSteps = 0; s.Since = 0; h = PlayerTuning.SlideHeight;
                    }
                    else y = s.DiveY;
                }
                else if (s.Mode == Mode.Duck)
                {
                    s.ModeSteps++;
                    h = PlayerTuning.SlideHeight;
                    if (s.ModeSteps >= _slideSteps && !CeilingOver(step + 1, z, x))
                    {
                        s.Mode = Mode.Ground; s.ModeSteps = 0; h = PlayerTuning.StandHeight;
                    }
                }

                bool grounded = s.Mode == Mode.Ground || s.Mode == Mode.Duck;
                bool atBase = y <= 0.01f;
                List<ChunkObstacle> obs = _course.Obstacles;
                int nk = Math.Min(step + 1, _n + 1);
                for (int j = _nearFrom[nk]; j < _nearTo[nk]; j++)
                {
                    ChunkObstacle o = obs[_nearIdx[j]];
                    float ox = GroundField.LaneX(o.Lane);
                    bool zHit = z + Radius > o.ZStart && z - Radius < o.ZEnd;
                    switch (o.Kind)
                    {
                        case ObstacleKind.Gap:
                            if (grounded && atBase && z > o.ZStart && z < o.ZEnd
                                && Math.Abs(x - ox) < PassabilityTuning.LaneSpacing * 0.5f) return false;
                            break;
                        case ObstacleKind.SpringPad:
                            if (grounded && atBase && z >= o.ZStart && z <= o.ZEnd && Math.Abs(x - ox) < PadHalfWidth)
                            {
                                s.Mode = Mode.Air; s.Air = AirKind.Spring; s.ModeSteps = 0; s.Base = 0f; grounded = false;
                            }
                            break;
                        case ObstacleKind.Ramp:
                            if (grounded && atBase && z >= o.ZEnd && zPrev < o.ZEnd)
                            {
                                s.Mode = Mode.Air; s.Air = AirKind.Ramp; s.ModeSteps = 0; s.Base = 0f; grounded = false;
                            }
                            break;
                        case ObstacleKind.BoostPad:
                            break;
                        case ObstacleKind.Wagon:
                        {
                            float dx = Math.Abs(x - ox), dxPrev = Math.Abs(xPrev - ox);
                            // Yandan giris: govde kolona degiyor, merkez guverte disinda, yaklasiyor, ayak ust yuzun altinda.
                            if (dx > HalfWidth && dx < SideReach && dx < dxPrev - 1e-5f
                                && z + Radius > o.ZStart && z - Radius < o.ZEnd
                                && y < TopOver(o, z - Radius, z + Radius) - SideTol) return false;
                            // Merkez yandan guverte kolonuna gecti: yalniz guverte yuksekliginde duz guverteye gecis serbest.
                            if (dx <= HalfWidth && dxPrev > HalfWidth && z >= o.ZStart && z <= o.ZEnd
                                && !(y >= PassabilityTuning.DeckTopY - SideTol && Profile(o, z) >= PassabilityTuning.DeckTopY - SideTol)) return false;
                            break;
                        }
                        default:
                        {
                            if (!zHit) break;
                            float bottom, top;
                            Extent(o, out bottom, out top);
                            bool overlapY = y < top && y + h > bottom;
                            if (overlapY && Math.Abs(x - ox) < HalfWidth + Radius) return false;
                            if (o.Kind == ObstacleKind.MovingBlock && overlapY
                                && Math.Abs(x - GroundField.LaneX(o.ToLane)) < HalfWidth + Radius) return false; // iki serit (temkinli)
                            if (o.Kind == ObstacleKind.Tunnel)
                            {
                                float d = Math.Abs(x - ox);
                                if (d > HalfWidth - Radius && d < HalfWidth + TunnelWallThickness + Radius) return false;
                            }
                            break;
                        }
                    }
                }
                got = Collect(got, s, z, y, h, x);
                return true;
            }

            private int Collect(int got, State s, float z, float y, float h)
            {
                return Collect(got, s, z, y, h, X(s));
            }

            private int Collect(int got, State s, float z, float y, float h, float x)
            {
                while (got < _tc && Touches(_t[got], x, y, h, z)) got++;
                return got;
            }

            private static bool Touches(Target t, float x, float y, float h, float z)
            {
                float dx = x - t.X, dz = z - t.Z;
                if (Math.Abs(dz) >= PickupReach || Math.Abs(dx) >= PickupReach) return false;
                float lo = y + Radius, hi = y + Math.Max(h - Radius, Radius);
                float py = t.Y < lo ? lo : (t.Y > hi ? hi : t.Y);
                float dy = t.Y - py;
                return dx * dx + dy * dy + dz * dz < PickupReach * PickupReach;
            }

            private bool Landable(float yPrev, float floor)
            {
                return yPrev >= floor - (_v * StepSeconds * ClimbSlope + StepTol);
            }

            private bool CeilingOver(int step, float z, float x)
            {
                List<ChunkObstacle> obs = _course.Obstacles;
                int nk = Math.Min(step, _n + 1);
                for (int j = _nearFrom[nk]; j < _nearTo[nk]; j++)
                {
                    ChunkObstacle o = obs[_nearIdx[j]];
                    ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                    if (k != ObstacleKind.High && k != ObstacleKind.Tunnel) continue;
                    if (z + Radius > o.ZStart && z - Radius < o.ZEnd && Math.Abs(x - GroundField.LaneX(o.Lane)) < HalfWidth + Radius) return true;
                }
                return false;
            }

            private static void Extent(ChunkObstacle o, out float bottom, out float top)
            {
                ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                switch (k)
                {
                    case ObstacleKind.Low: bottom = 0f; top = WorldLayout.LowHeight; return;
                    case ObstacleKind.High:
                    case ObstacleKind.Tunnel: bottom = WorldLayout.HighBottom; top = WorldLayout.HighTop; return;
                    default: bottom = 0f; top = ObstacleFlags.IsTallBlock(o.Kind, o.Flags) ? WorldLayout.TallBlockHeight : WorldLayout.BlockHeight; return;
                }
            }

            private static float Profile(ChunkObstacle o, float z)
            {
                return Deck.FromWagon(o).ProfileAt(z);
            }

            // [z0, z1] boyunca vagon ust yuzunun en yuksegi (parcali dogrusal: uclar ve kirilma noktalari).
            private static float TopOver(ChunkObstacle o, float z0, float z1)
            {
                Deck d = Deck.FromWagon(o);
                float a = Math.Max(z0, o.ZStart), b = Math.Min(z1, o.ZEnd);
                if (a > b) return 0f;
                float top = Math.Max(d.ProfileAt(a), d.ProfileAt(b));
                float k1 = o.ZStart + d.RampFrontLen, k2 = o.ZEnd - d.RampBackLen;
                if (k1 > a && k1 < b) top = Math.Max(top, d.ProfileAt(k1));
                if (k2 > a && k2 < b) top = Math.Max(top, d.ProfileAt(k2));
                return top;
            }

        }
    }
}
