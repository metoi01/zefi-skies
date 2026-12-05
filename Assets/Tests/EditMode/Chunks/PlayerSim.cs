using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Kural kodundan BAGIMSIZ kucuk oyuncu benzetimi (PassabilityRules/PassabilityTuning kullanmaz; sabitler
    /// PlayerTuning ve WorldLayout degerleri). Sabit hizla kosan oyuncu icin dar arama: her 0,05 sn'de bir karar
    /// {bekle, zipla, egil, sola, saga}; en az bir yol hayatta kalirsa true.
    /// Model: ziplama v0 PlayerTuning.BaseJumpForce (5,4), g 9,81; suzulme (dususte yercekimi x0,25, en cok 2,5 m/sn dusus, en cok 0,8 sn) yalniz
    /// firlatma sonrasi en kotu durum olarak (launchGlide); normal ziplamada suzulmeye guvenilmez (insan payi);
    /// serit yayi m 0,45 k 156 c 13,78, iki serit komutu arasi >= 0,35 sn; egilme 0,7 sn (ustte tavan varsa surer);
    /// havada egilme = dalis (PlayerTuning.SlideDiveAccel 120, SlideDiveSpeed 18: asagi cekilir, inince egilir);
    /// tepki payi: inisten sonra yeni ziplama >= 0,2 sn. Engel kutusu 3,4 m genis; Block 2,5, Low 0,8, High 1,2-2,0 m.
    /// Oyuncu yaricapi 0,5, boy 2,0 (egik 0,9). Gap: seritte zemin yok (y &lt;= 0 iken dusus = olum sayilir).
    /// MovingBlock oyuncu TriggerDistance'a gelince 0,3 sn'de hedef seride kayar. SwingBar FinalKind konumunda.
    /// Vagon (yukseklik; GroundField'in KENDI kopyasi, kural kodu kullanilmaz): govde 3,4 m genis, ust yuz 2,5 m, on/arka
    /// rampa 6 m (bayrak RampFront/RampBack); zemin = merkezi govde ustunde (|x - seritX| &lt;= 1,7) olan vagonlarin profil
    /// yuksekliklerinin en buyugu. Yerde: zemin her adim en cok v dt tan 45 derece yukselir (rampaya cikis); daha fazlasi =
    /// on yuze carpma (olum); zemin v dt tan 22,6 derecesinden fazla duserse dusus (v0 0; firlatma gibi suzulen ve
    /// suzulmeyen iki durum). Havada zemine inis yalniz ustten (onceki adimda zeminin en cok bir tirmanma adimi altinda);
    /// degilse yan/on yuze carpma (olum). Yandan giris (temkinli):
    /// govde vagon kolonuna degiyor, merkez guverte disinda, vagona yaklasiyor ve ayak ust yuzun 0,05 m altinda = olum;
    /// merkez yandan vagon kolonuna gecerse (rampanin ustunden ziplayarak bile) olum, yalniz komsu guverteden guverte
    /// yuksekliginde duz guverteye gecis serbest.
    /// Coin hedefi (CanCollect): yol, bir adimda oyuncu kapsulu (yaricap 0,5, boy h) coin kuresine (yaricap 0,5) degerse
    /// coin'i "almis" sayilir; arama ancak coin alinip dizinin sonuna dek yasanirsa basarili (suzulmesiz).
    /// </summary>
    public sealed class PlayerSim
    {
        private const float Dt = 1f / 60f;
        private const int StepsPerDecision = 3;
        private const float G = 9.81f;
        internal const float JumpV0 = PlayerTuning.BaseJumpForce; // oyuncuyla ayni (5,4); SpeedCurveTests esitligi denetler
        private const float SpringV0 = 8.86f;       // belge: tepe 4,0 m
        private const float RampV0 = 7.67f;         // belge: tepe 3,0 m
        private const float GlideGravityScale = 0.25f, GlideMaxFall = 2.5f, GlideMaxSeconds = 0.8f;
        private const float LaneCommandSeconds = 0.35f;
        private const float SlideSeconds = 0.7f;
        private const float ReactAfterLandSeconds = 0.2f;
        private const float LaneMass = 0.45f, LaneStiffness = 156f, LaneDamping = 13.78f;
        private const float LaneSpacing = 4f;
        private const float HalfWidth = 1.7f, Radius = 0.5f, StandH = 2f, DuckH = 0.9f;
        private const float BlockH = 2.5f, LowH = 0.8f, HighBottom = 1.2f, HighTop = 2f;
        private const float PadHalfWidth = 1.2f, RoadLaneHalf = 2f, WallHalf = 0.15f;
        private const float MoverSeconds = 0.3f;
        private const float DiveAccel = 120f, DiveSpeed = 18f;   // PlayerTuning.SlideDiveAccel / SlideDiveSpeed
        private const float DeckTop = 2.5f, DeckRamp = 6f;           // tasarim: ust yuz 2,5 m, rampa 6 m (22,6 derece)
        private const float ClimbSlope = 1f;                         // CharacterController SlopeLimit 45 derece
        private const float StickSlope = DeckTop / DeckRamp;         // asagi yapisma: tan 22,6 derece
        private const float StepTol = 0.01f, SideTol = 0.05f;
        private const float FallDepth = 3.5f;                        // yorungeler kalkis yuksekliginin bu kadar altina uzar

        private enum Mode { Ground = 0, Air = 1, Duck = 2, Dive = 3 }
        private enum AirKind { Jump = 0, Spring = 1, Ramp = 2, Fall = 3 }

        private readonly List<ChunkObstacle> _obs = new List<ChunkObstacle>();
        private readonly List<ChunkObstacle> _wagons = new List<ChunkObstacle>();
        private readonly float _length;
        private readonly float _v;
        private readonly bool _launchGlide;
        private readonly float[] _laneFrac;
        private readonly float[][] _airY;    // [AirKind][adim] yukseklik; son eleman inis
        private readonly HashSet<long> _seen = new HashSet<long>();
        private readonly int _cmdSteps, _slideSteps, _reactSteps;
        private int _totalSteps;
        private int _wpStep = -1, _wpLane;
        private bool _stopAtWp;
        private bool _coinMode;
        private float _coinX, _coinY, _coinZ;
        private const float PickReach = 1f - 0.05f;   // kapsul yaricapi 0,5 + coin tetik yaricapi 0,5, 5 cm temkin

        /// <summary>Kuralin iddia ettigi nokta: parcanin cikis penceresi basi (sonu - 4,5 m), oyuncu orada seritte yerlesik.</summary>
        public const float ExitWindowMeters = 4.5f;

        public int Visited { get { return _seen.Count; } }

        private PlayerSim(IList<ChunkMeta> chunks, float speed, bool launchGlide)
        {
            float offset = 0f;
            for (int c = 0; c < chunks.Count; c++)
            {
                foreach (ChunkObstacle o in chunks[c].Obstacles)
                {
                    ChunkObstacle w = new ChunkObstacle(o.Lane, o.ZStart + offset, o.ZEnd + offset, o.Kind, o.ToLane, o.FinalKind, o.TriggerDistance, o.Flags);
                    _obs.Add(w);
                    if (o.Kind == ObstacleKind.Wagon) _wagons.Add(w);
                }
                offset += chunks[c].Length;
            }
            _length = offset;
            _v = speed;
            _launchGlide = launchGlide;
            _cmdSteps = (int)Math.Ceiling(LaneCommandSeconds / Dt - 1e-4);
            _slideSteps = (int)Math.Ceiling(SlideSeconds / Dt - 1e-4);
            _reactSteps = (int)Math.Ceiling(ReactAfterLandSeconds / Dt - 1e-4);
            _laneFrac = LaneCurve(_cmdSteps);
            _airY = new float[4][];
            _airY[(int)AirKind.Jump] = Trajectory(JumpV0, false);
            _airY[(int)AirKind.Spring] = Trajectory(SpringV0, launchGlide);
            _airY[(int)AirKind.Ramp] = Trajectory(RampV0, launchGlide);
            _airY[(int)AirKind.Fall] = Trajectory(0f, launchGlide);
            _totalSteps = (int)Math.Ceiling(_length / (_v * Dt)) + 1;
        }

        /// <summary>Oyuncu chunks dizisini (ilk parcanin basindan) en az bir yoldan gecebilir mi?
        /// Firlatma sonrasi suzulen ve suzulmeyen iki durumda da hayatta kalmali.</summary>
        public static bool Alive(IList<ChunkMeta> chunks, float speed)
        {
            return new PlayerSim(chunks, speed, false).AnyLane() && new PlayerSim(chunks, speed, true).AnyLane();
        }

        /// <summary>
        /// chunks[waypointChunk] parcasinin cikis penceresi basinda lane seridinde yerlesik olunabilir mi
        /// (ilk parcanin basindan, herhangi bir seritten)? Firlatmada suzulen ve suzulmeyen iki durumda da.
        /// </summary>
        public static bool CanReach(IList<ChunkMeta> chunks, float speed, int waypointChunk, int lane)
        {
            return Via(chunks, speed, waypointChunk, lane, true);
        }

        /// <summary>Ayni ara nokta (cikis penceresinde lane'de yerlesik) uzerinden dizinin sonuna kadar yasanabilir mi?</summary>
        public static bool AliveVia(IList<ChunkMeta> chunks, float speed, int waypointChunk, int lane)
        {
            return Via(chunks, speed, waypointChunk, lane, false);
        }

        private static bool Via(IList<ChunkMeta> chunks, float speed, int waypointChunk, int lane, bool stop)
        {
            float z = -ExitWindowMeters;
            for (int c = 0; c <= waypointChunk; c++) z += chunks[c].Length;
            for (int g = 0; g < 2; g++)
            {
                PlayerSim sim = new PlayerSim(chunks, speed, g == 1);
                sim._wpStep = (int)Math.Ceiling(z / (speed * Dt));
                sim._wpLane = lane;
                sim._stopAtWp = stop;
                if (!sim.AnyLane()) return false;
            }
            return true;
        }

        /// <summary>
        /// Oyuncu (suzulmesiz) coin'i (dizi koordinati: x yol merkezinden, z ilk parcanin basindan, y yoldan) alip
        /// dizinin sonuna dek yasayabilir mi?
        /// </summary>
        public static bool CanCollect(IList<ChunkMeta> chunks, float speed, float coinX, float coinZ, float coinY)
        {
            PlayerSim sim = new PlayerSim(chunks, speed, false);
            sim._coinMode = true;
            sim._coinX = coinX;
            sim._coinZ = coinZ;
            sim._coinY = coinY;
            return sim.AnyLane();
        }

        private bool AnyLane()
        {
            for (int lane = 0; lane < 3; lane++)
            {
                State s = new State { Lane = lane, From = lane, Switch = _cmdSteps, Mode = Mode.Ground, Since = _reactSteps };
                if (Search(0, s)) return true;
            }
            return false;
        }

        private struct State
        {
            public int Lane, From, Switch;   // Switch: son serit komutundan beri adim (>= _cmdSteps: yerlesik)
            public Mode Mode;
            public int ModeSteps;            // Air: kalkistan beri; Duck: egilmeden beri; Dive: dalistan beri
            public float DiveY, DiveVy;      // Dive: yukseklik ve dikey hiz
            public float Base;               // Air: kalkis zemini (yorunge buna gore)
            public AirKind Air;
            public int Since;                // inisten beri adim (tepki payi)
            public bool Got;                 // coin hedefi alindi
        }

        private long Key(int step, State s)
        {
            long k = step;
            k = k * 3 + s.Lane;
            k = k * 3 + s.From;
            k = k * 64 + Math.Min(s.Switch, _cmdSteps);
            k = k * 4 + (int)s.Mode;
            if (s.Mode == Mode.Dive) k = k * 256 + Math.Min(255, (int)(s.DiveY * 100f));
            k = k * 512 + Math.Min(s.ModeSteps, 511);
            k = k * 4 + (int)s.Air;
            if (s.Mode == Mode.Air) k = k * 512 + Math.Min(511, (int)Math.Round(s.Base * 100f));
            k = k * 64 + Math.Min(s.Since, _reactSteps);
            if (_coinMode) k = k * 2 + (s.Got ? 1 : 0);
            return k;
        }

        private bool Search(int step, State s)
        {
            if (step * _v * Dt >= _length) return !_coinMode || s.Got;
            if (!_seen.Add(Key(step, s))) return false;
            for (int action = 0; action < 5; action++)
            {
                State n = s;
                if (!Apply(action, step, ref n)) continue;
                bool alive = true;
                int k = step;
                for (int i = 0; i < StepsPerDecision; i++)
                {
                    if (!Advance(k, ref n)) { alive = false; break; }
                    k++;
                    if (k == _wpStep)
                    {
                        if (n.Lane != _wpLane || n.Switch < _cmdSteps) { alive = false; break; }
                        if (_stopAtWp) return true;
                    }
                    if (k * _v * Dt >= _length)
                    {
                        if (!_coinMode || n.Got) return true;
                        alive = false;
                        break;
                    }
                }
                if (alive && Search(k, n)) return true;
            }
            return false;
        }

        // 0 bekle, 1 zipla, 2 egil, 3 sola, 4 saga.
        private bool Apply(int action, int step, ref State s)
        {
            switch (action)
            {
                case 0: return true;
                case 1:
                    if (s.Mode != Mode.Ground || s.Since < _reactSteps) return false;
                    s.Mode = Mode.Air; s.Air = AirKind.Jump; s.ModeSteps = 0;
                    s.Base = Floor(X(s), step * _v * Dt);
                    return true;
                case 2:
                    if (s.Mode == Mode.Air)
                    {
                        float[] traj = _airY[(int)s.Air];
                        int i = Math.Min(s.ModeSteps, traj.Length - 1);
                        s.DiveY = s.Base + traj[i];
                        s.DiveVy = i + 1 < traj.Length ? (traj[i + 1] - traj[i]) / Dt : 0f;
                        s.Mode = Mode.Dive; s.ModeSteps = 0;
                        return true;
                    }
                    if (s.Mode != Mode.Ground) return false;
                    s.Mode = Mode.Duck; s.ModeSteps = 0;
                    return true;
                default:
                    int to = s.Lane + (action == 3 ? -1 : 1);
                    if (to < 0 || to > 2 || s.Switch < _cmdSteps) return false;
                    s.From = s.Lane; s.Lane = to; s.Switch = 0;
                    return true;
            }
        }

        private float X(State s)
        {
            float a = (s.From - 1) * LaneSpacing, b = (s.Lane - 1) * LaneSpacing;
            float f = s.Switch >= _laneFrac.Length ? 1f : _laneFrac[s.Switch];
            return a + (b - a) * f;
        }

        // Bir fizik adimi: durumu ilerletir, carpisma/dusus varsa false.
        private bool Advance(int step, ref State s)
        {
            float zPrev = step * _v * Dt;
            float z = (step + 1) * _v * Dt;
            float xPrev = X(s);
            if (s.Switch < 1000) s.Switch++;
            if (s.Since < 1000) s.Since++;
            float x = X(s);
            float f = Floor(x, z);

            // Yerde: zemin yukselirse rampaya yapisir (45 dereceden dik = on yuz, olum); fazla duserse dusus baslar.
            if (s.Mode == Mode.Ground || s.Mode == Mode.Duck)
            {
                float fPrev = Floor(xPrev, zPrev);
                if (f > fPrev + _v * Dt * ClimbSlope + StepTol) return false;
                if (f < fPrev - (_v * Dt * StickSlope + StepTol))
                {
                    s.Mode = Mode.Air; s.Air = AirKind.Fall; s.ModeSteps = 0; s.Base = fPrev;
                }
            }

            float y = f, h = StandH;
            if (s.Mode == Mode.Air)
            {
                s.ModeSteps++;
                float[] traj = _airY[(int)s.Air];
                float ya = s.Base + traj[Math.Min(s.ModeSteps, traj.Length - 1)];
                float yaPrev = s.Base + traj[Math.Min(s.ModeSteps - 1, traj.Length - 1)];
                if (ya <= f)
                {
                    if (!Landable(yaPrev, f)) return false; // yuzune carpti (ustten gelmedi)
                    s.Mode = Mode.Ground; s.ModeSteps = 0; s.Since = 0;
                }
                else y = ya;
            }
            else if (s.Mode == Mode.Dive)
            {
                s.ModeSteps++;
                s.DiveVy -= G * Dt;
                if (s.DiveVy > -DiveSpeed) s.DiveVy = Math.Max(-DiveSpeed, s.DiveVy - DiveAccel * Dt);
                float divePrev = s.DiveY;
                s.DiveY += s.DiveVy * Dt;
                if (s.DiveY <= f)
                {
                    if (!Landable(divePrev, f)) return false;
                    s.Mode = Mode.Duck; s.ModeSteps = 0; s.Since = 0; h = DuckH;
                }
                else y = s.DiveY;
            }
            else if (s.Mode == Mode.Duck)
            {
                s.ModeSteps++;
                h = DuckH;
                if (s.ModeSteps >= _slideSteps && !CeilingOver(z, x))
                {
                    s.Mode = Mode.Ground; s.ModeSteps = 0; h = StandH;
                }
            }

            bool grounded = s.Mode == Mode.Ground || s.Mode == Mode.Duck;
            bool atBase = y <= 0.01f;
            for (int i = 0; i < _obs.Count; i++)
            {
                ChunkObstacle o = _obs[i];
                float ox = (o.Lane - 1) * LaneSpacing;
                bool zHit = z + Radius > o.ZStart && z - Radius < o.ZEnd;
                switch (o.Kind)
                {
                    case ObstacleKind.Gap:
                        if (grounded && atBase && z > o.ZStart && z < o.ZEnd && Math.Abs(x - ox) < RoadLaneHalf) return false;
                        break;
                    case ObstacleKind.SpringPad:
                        if (grounded && atBase && z >= o.ZStart && z <= o.ZEnd && Math.Abs(x - ox) < PadHalfWidth)
                        {
                            s.Mode = Mode.Air; s.Air = AirKind.Spring; s.ModeSteps = 0; s.Base = 0f; grounded = false;
                        }
                        break;
                    case ObstacleKind.Ramp:
                        if (grounded && atBase && z >= o.ZEnd && z - _v * Dt < o.ZEnd)
                        {
                            s.Mode = Mode.Air; s.Air = AirKind.Ramp; s.ModeSteps = 0; s.Base = 0f; grounded = false;
                        }
                        break;
                    case ObstacleKind.BoostPad:
                        break;
                    case ObstacleKind.Wagon:
                    {
                        // Yandan giris (temkinli): govde kolona degiyor, merkez guverte disinda, vagona yaklasiyor, ayak ust yuzun altinda.
                        float dx = Math.Abs(x - ox), dxPrev = Math.Abs(xPrev - ox);
                        if (dx > HalfWidth && dx < HalfWidth + Radius && dx < dxPrev - 1e-5f
                            && z + Radius > o.ZStart && z - Radius < o.ZEnd
                            && y < TopOver(o, z - Radius, z + Radius) - SideTol) return false;
                        // Merkez yandan guverte kolonuna gecti (rampa ustu dahil): yalniz komsu guverteden, guverte
                        // yuksekliginde ve duz guverteye gecis serbest; digeri yandan binis = olum (temkinli).
                        if (dx <= HalfWidth && dxPrev > HalfWidth && z >= o.ZStart && z <= o.ZEnd
                            && !(y >= DeckTop - SideTol && Profile(o, z) >= DeckTop - SideTol)) return false;
                        break;
                    }
                    default:
                        if (!zHit) break;
                        float bx = ox;
                        if (o.Kind == ObstacleKind.MovingBlock) bx = MoverX(o, z);
                        float bottom, top;
                        Extent(o, out bottom, out top);
                        if (Math.Abs(x - bx) < HalfWidth + Radius && y < top && y + h > bottom) return false;
                        if (o.Kind == ObstacleKind.Tunnel)
                        {
                            float d = Math.Abs(x - ox);
                            if (d > HalfWidth - WallHalf - Radius && d < HalfWidth + WallHalf + Radius) return false;
                        }
                        break;
                }
            }
            if (_coinMode && !s.Got) s.Got = Touches(x, y, h, z);
            return true;
        }

        // Kapsul (merkez ekseni [y + r, y + h - r]) ile coin kuresi arasi uzaklik < PickReach.
        private bool Touches(float x, float y, float h, float z)
        {
            float dx = x - _coinX, dz = z - _coinZ;
            if (Math.Abs(dz) >= PickReach || Math.Abs(dx) >= PickReach) return false;
            float lo = y + Radius, hi = y + Math.Max(h - Radius, Radius);
            float py = _coinY < lo ? lo : (_coinY > hi ? hi : _coinY);
            float dy = _coinY - py;
            return dx * dx + dy * dy + dz * dz < PickReach * PickReach;
        }

        // Havadan inis: onceki adimdaki yukseklik simdiki zeminin en cok bir tirmanma adimi altindaysa (ustten ya da
        // rampa yuzeyine geldi) iner; daha asagidan geldiyse yan/on yuze carpti.
        private bool Landable(float yPrev, float floor)
        {
            return yPrev >= floor - (_v * Dt * ClimbSlope + StepTol);
        }

        // ---- Yer yuksekligi (GroundField'in bagimsiz kopyasi) ----

        private static float Profile(ChunkObstacle o, float z)
        {
            if (z < o.ZStart || z > o.ZEnd) return 0f;
            float front = (o.Flags & ObstacleFlags.RampFront) != 0 ? DeckRamp : 0f;
            float back = (o.Flags & ObstacleFlags.RampBack) != 0 ? DeckRamp : 0f;
            if (front > 0f && z < o.ZStart + front) return DeckTop * (z - o.ZStart) / front;
            if (back > 0f && z > o.ZEnd - back) return DeckTop * (o.ZEnd - z) / back;
            return DeckTop;
        }

        // [z0, z1] boyunca vagon ust yuzunun en yuksegi (parcali dogrusal: uclar ve kirilma noktalari).
        private static float TopOver(ChunkObstacle o, float z0, float z1)
        {
            float a = Math.Max(z0, o.ZStart), b = Math.Min(z1, o.ZEnd);
            if (a > b) return 0f;
            float top = Math.Max(Profile(o, a), Profile(o, b));
            float k1 = o.ZStart + DeckRamp, k2 = o.ZEnd - DeckRamp;
            if (k1 > a && k1 < b) top = Math.Max(top, Profile(o, k1));
            if (k2 > a && k2 < b) top = Math.Max(top, Profile(o, k2));
            return top;
        }

        private float Floor(float x, float z)
        {
            float f = 0f;
            for (int i = 0; i < _wagons.Count; i++)
            {
                ChunkObstacle o = _wagons[i];
                if (Math.Abs(x - (o.Lane - 1) * LaneSpacing) > HalfWidth) continue;
                f = Math.Max(f, Profile(o, z));
            }
            return f;
        }

        private float MoverX(ChunkObstacle o, float z)
        {
            float a = (o.Lane - 1) * LaneSpacing, b = (o.ToLane - 1) * LaneSpacing;
            float trigZ = o.ZStart - o.TriggerDistance;   // oyuncu bu z'yi gecince kaymaya baslar
            if (z <= trigZ) return a;
            float f = (z - trigZ) / (_v * MoverSeconds);
            return f >= 1f ? b : a + (b - a) * f;
        }

        private static void Extent(ChunkObstacle o, out float bottom, out float top)
        {
            ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
            switch (k)
            {
                case ObstacleKind.Low: bottom = 0f; top = LowH; return;
                case ObstacleKind.High:
                case ObstacleKind.Tunnel: bottom = HighBottom; top = HighTop; return;
                default: bottom = 0f; top = BlockH; return;
            }
        }

        private bool CeilingOver(float z, float x)
        {
            for (int i = 0; i < _obs.Count; i++)
            {
                ChunkObstacle o = _obs[i];
                ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
                if (k != ObstacleKind.High && k != ObstacleKind.Tunnel) continue;
                float ox = (o.Lane - 1) * LaneSpacing;
                if (z + Radius > o.ZStart && z - Radius < o.ZEnd && Math.Abs(x - ox) < HalfWidth + Radius) return true;
            }
            return false;
        }

        private static float[] LaneCurve(int steps)
        {
            float[] f = new float[steps];
            float x = 0f, vx = 0f;
            const int sub = 8;
            for (int i = 0; i < steps; i++)
            {
                f[i] = x;
                for (int k = 0; k < sub; k++)
                {
                    float a = (LaneStiffness * (1f - x) - LaneDamping * vx) / LaneMass;
                    vx += a * Dt / sub;
                    x += vx * Dt / sub;
                }
            }
            return f;
        }

        private static float[] Trajectory(float v0, bool glide)
        {
            List<float> ys = new List<float>();
            float y = 0f, vy = v0, glideT = 0f;
            ys.Add(0f);
            while (true)
            {
                bool gliding = glide && vy < 0f && glideT < GlideMaxSeconds;
                float g = gliding ? G * GlideGravityScale : G;
                vy -= g * Dt;
                if (gliding)
                {
                    if (vy < -GlideMaxFall) vy = -GlideMaxFall;
                    glideT += Dt;
                }
                y += vy * Dt;
                ys.Add(y);
                if (y <= -FallDepth) break;
            }
            return ys.ToArray();
        }
    }
}
