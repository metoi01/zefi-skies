using System;
using Bendrunner.Core.Motion;

namespace Bendrunner.Core.Input
{
    /// <summary>
    /// Yanal (serit) hareketin saf modeli: govde, hedefi HER ZAMAN bir serit merkezi olan bir yaydir
    /// (kutle + sertlik + sonumleme; elle sure/ease yok). Model: "0,45 kutleli govde 2,96 Hz, zeta 0,82 yayla
    /// serit merkezine cekilir; kenar seritlerde disa komut kucuk bir durtuyle duvara yaslanip geri yaylanir."
    ///
    /// Komut kurallari ("niyeti okuyan"):
    /// - Duran govdeye ya da ilk hareketi QueueAt oranini gecmis govdeye komut ANINDA hedefi degistirir.
    /// - Ayni yondeki hareket henuz QueueAt'e varmadiysa komut kuyruga girer (en cok QueueMax); hareket
    ///   QueueAt'e varinca hedef bir sonraki seride kayar: cift kaydirma duraksamadan akar.
    /// - Ters yondeki komut once kuyruktaki son komutu iptal eder; kuyruk bossa hedefi aninda geri cevirir.
    ///   Yay mevcut konum ve hizdan devam eder (hiz sicramaz).
    /// Hiz ileri kosu hizindan bagimsizdir: yay zamanla calisir.
    /// </summary>
    public sealed class LaneMotor
    {
        /// <summary>Yerlesmis sayilma toleranslari (m, m/sn).</summary>
        public const float SettlePosTolerance = 0.02f;
        public const float SettleVelTolerance = 0.05f;

        /// <summary>Kuyruk kontrolunun yapildigi en buyuk alt adim (sn): kare hizindan bagimsiz zamanlama.</summary>
        public const float MaxSubStep = 1f / 120f;

        /// <summary>Tek Step'te islenen en uzun sure (uzun kare korumasi).</summary>
        public const float MaxFrameDt = 0.1f;

        private readonly Spring _spring;
        private readonly int[] _pending;
        private int _pendingCount;
        private int _committed;
        private int _from;
        private readonly float _edgeImpulse;

        public float LaneDistance { get; }
        public float LeftLaneX { get; }
        public int MaxLane { get; }
        public float QueueAt { get; }

        public LaneMotor(float laneDistance, float leftLaneX, int maxLane, int startLane,
                         float mass, float stiffness, float damping,
                         int queueMax, float queueAt, float edgeNudgePeak)
        {
            LaneDistance = laneDistance;
            LeftLaneX = leftLaneX;
            MaxLane = Math.Max(0, maxLane);
            QueueAt = queueAt;
            _pending = new int[Math.Max(0, queueMax)];
            _committed = _from = Clamp(startLane);
            _spring = new Spring(mass, stiffness, damping, CenterX(_committed));
            _edgeImpulse = edgeNudgePeak > 0f ? edgeNudgePeak / PeakPerImpulse(mass, stiffness, damping) : 0f;
        }

        /// <summary>PlayerTuning degerleriyle kurulu motor.</summary>
        public static LaneMotor FromTuning(float laneDistance, int startLane)
        {
            return new LaneMotor(laneDistance, PlayerTuning.LeftLaneX, PlayerTuning.MaxLaneIndex, startLane,
                PlayerTuning.LaneMass, PlayerTuning.LaneStiffness, PlayerTuning.LaneDamping,
                PlayerTuning.LaneQueueMax, PlayerTuning.LaneQueueAt, PlayerTuning.LaneEdgeNudgePeak);
        }

        public float X => _spring.Value;
        public float Velocity => _spring.Velocity;
        public float Mass => _spring.Mass;
        public float Stiffness => _spring.Stiffness;
        public float Damping => _spring.Damping;

        /// <summary>Yayin su anki hedef seridi.</summary>
        public int CommittedLane => _committed;

        /// <summary>Kuyruk dahil varilacak serit (LaneChanged bunu yayar).</summary>
        public int FinalLane
        {
            get
            {
                int lane = _committed;
                for (int i = 0; i < _pendingCount; i++) lane += _pending[i];
                return lane;
            }
        }

        public int PendingCount => _pendingCount;

        public float CenterX(int lane) => lane * LaneDistance + LeftLaneX;
        public float TargetX => CenterX(_committed);
        public float FinalX => CenterX(FinalLane);

        public bool IsMoving =>
            _pendingCount > 0 ||
            Math.Abs(X - TargetX) > SettlePosTolerance ||
            Math.Abs(Velocity) > SettleVelTolerance;

        /// <summary>Su anki bolumun (onceki hedef -> yeni hedef) ilerlemesi 0..1; bolum yoksa 1.</summary>
        public float SegmentProgress01
        {
            get
            {
                if (_from == _committed) return 1f;
                float a = CenterX(_from), b = CenterX(_committed);
                float p = (X - a) / (b - a);
                return p < 0f ? 0f : (p > 1f ? 1f : p);
            }
        }

        /// <summary>
        /// Yon komutu (-1 sol, +1 sag). FinalLane degistiyse true. Sinir disi komut false doner (kenarda,
        /// duran govdeye kucuk duvar durtusu verir).
        /// </summary>
        public bool Command(int dir)
        {
            if (dir == 0) return false;
            dir = dir > 0 ? 1 : -1;

            if (_pendingCount > 0)
            {
                if (_pending[_pendingCount - 1] == -dir)
                {
                    _pendingCount--; // fikir degisti: bekleyen son adim iptal
                    return true;
                }
                int cand = FinalLane + dir;
                if (cand < 0 || cand > MaxLane || _pendingCount >= _pending.Length) return false;
                _pending[_pendingCount++] = dir;
                return true;
            }

            int target = _committed + dir;
            if (target < 0 || target > MaxLane)
            {
                if (!IsMoving) _spring.Impulse(dir * _edgeImpulse);
                return false;
            }

            bool sameDirInFlight = Math.Sign(_committed - _from) == dir && IsMoving && SegmentProgress01 < QueueAt;
            if (sameDirInFlight && _pending.Length > 0)
            {
                _pending[_pendingCount++] = dir;
                return true;
            }

            Retarget(target);
            return true;
        }

        /// <summary>Yayi dt kadar ilerletir (alt adimlarda; kuyruk her alt adimda kontrol edilir). Yeni X.</summary>
        public float Step(float dt)
        {
            if (!(dt > 0f)) return X;
            if (dt > MaxFrameDt) dt = MaxFrameDt;
            int n = (int)Math.Ceiling(dt / MaxSubStep);
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                Promote();
                _spring.Step(TargetX, h);
            }
            Promote();
            return X;
        }

        /// <summary>Gercek konum modelden ayrildiysa (yan carpma) govde oraya oturur ve hizini kaybeder.</summary>
        public void SyncTo(float actualX, float tolerance = 0.01f)
        {
            if (Math.Abs(actualX - X) > tolerance) _spring.Snap(actualX);
        }

        /// <summary>Seride aninda yerlestirir (yeniden baslatma).</summary>
        public void Reset(int lane)
        {
            _committed = _from = Clamp(lane);
            _pendingCount = 0;
            _spring.Snap(CenterX(_committed));
        }

        private void Promote()
        {
            while (_pendingCount > 0 && SegmentProgress01 >= QueueAt)
            {
                int d = _pending[0];
                for (int i = 1; i < _pendingCount; i++) _pending[i - 1] = _pending[i];
                _pendingCount--;
                Retarget(Clamp(_committed + d));
            }
        }

        private void Retarget(int lane)
        {
            _from = _committed;
            _committed = lane;
        }

        private int Clamp(int lane) => lane < 0 ? 0 : (lane > MaxLane ? MaxLane : lane);

        /// <summary>Birim hiz durtusunun yayda biraktigi en buyuk sapma (kendi ayrik cozumuyle, 1/240 sn).</summary>
        public static float PeakPerImpulse(float mass, float stiffness, float damping)
        {
            var sim = new Spring(mass, stiffness, damping);
            sim.Impulse(1f);
            float max = 0f;
            for (int i = 0; i < 480; i++)
            {
                float v = Math.Abs(sim.Step(0f, 1f / 240f));
                if (v > max) max = v;
            }
            return max > 1e-6f ? max : 1f;
        }
    }
}
