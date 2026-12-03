using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Plan izleyen bot (bot kosusu). Her parca icin PassabilityRules.TryFindPath (composer'in kanitladigi
    /// gecilebilir yol) serit planini verir; bot plandaki serit degisimlerini z'sine gelince komut eder, kendi
    /// seridindeki ziplama eylemlerinde (Low, Gap, SwingBar-Low) ortalayarak ziplar, egilme eylemlerinde (High, Tunnel,
    /// SwingBar-High) egilir. SpringPad/Ramp/BoostPad kendiliginden calisir. Komutlar InputManager.Inject (gercek
    /// girdi yolu). Bot oyunun kurallarini bilmez, yalniz plan + zamanlama yapar.
    /// </summary>
    public sealed class VarietyBot
    {
        private struct PlanStep
        {
            public float Z0, Z1;
            public int Lane, ToLane;
            public bool Issued;
        }

        private readonly WorldStreamer _w;
        private readonly PlayerController _p;
        private readonly List<PlanStep> _plan = new List<PlanStep>();
        private readonly List<PassabilityRules.PathStep> _buf = new List<PassabilityRules.PathStep>();
        private readonly HashSet<int> _acted = new HashSet<int>();
        private readonly Dictionary<int, string> _why = new Dictionary<int, string>();

        /// <summary>Tani: bu engel icin bot ne yapti (eylem, oyuncu z/y, durum).</summary>
        public string Explain(int id)
        {
            string w;
            return _why.TryGetValue(id, out w) ? w : "eylem yok (lane " + _p.LaneTarget + ")";
        }

        private string _lastJump = "-";
        private readonly List<string> _log = new List<string>();

        /// <summary>Son eylemler (tani).</summary>
        public string RecentActions { get { return string.Join(" ; ", _log); } }

        private void Note(ObstacleInfo o, string what, float pz)
        {
            _log.Add(what + " " + o.Kind + "#" + o.Id + "/" + o.Lane + " zs " + o.ZStart.ToString("0.0") + " @z " + pz.ToString("0.0") + " y " + _p.player.transform.position.y.ToString("0.00") + " f" + Time.frameCount);
            if (_log.Count > 6) _log.RemoveAt(0);
            what += " | onceki ziplama: " + _lastJump;
            if (what.StartsWith("zipla")) { _lastJump = o.Kind + " id " + o.Id + " zs " + o.ZStart.ToString("0.0") + " @z " + pz.ToString("0.0"); }
            _why[o.Id] = what + " @z " + pz.ToString("0.00") + " y " + _p.player.transform.position.y.ToString("0.00")
                         + " v " + _p.forwardSpeed.ToString("0.0") + " kayma " + _p.IsSliding + " v_y " + _p._verticalVelocity.ToString("0.0")
                         + " serit " + _p.LaneTarget + " gecis " + _p.IsLaneChanging;
        }
        private float _plannedUntil;
        private int _endLane;

        /// <summary>
        /// Istege bagli serit secici (coin izleyen bot, CoinFollowerBot): (oyuncu z, hiz, planin seridi) -&gt; olunmasi
        /// istenen serit. null iken davranis aynen eski plan izleyen bot. Atanmissa bot plan yerine bu seride gider ve
        /// ziplama/egilme kararlarinda o anki seridinin engellerini de hesaba katar.
        /// </summary>
        public System.Func<float, float, int, int> LaneChooser;

        private float _lastLaneCommandTime = float.MinValue;
        private const float LaneCommandGapSeconds = 0.25f; // iki serit komutu arasi (insan girdisi)

        public int Commands { get; private set; }
        public int PlanFailures { get; private set; }
        public int Jumps { get; private set; }
        public int Slides { get; private set; }
        public int LaneSwitches { get; private set; }

        public VarietyBot(WorldStreamer world, PlayerController player)
        {
            _w = world;
            _p = player;
            Reset();
        }

        public void Reset()
        {
            _plan.Clear();
            _acted.Clear();
            _plannedUntil = float.MinValue;
            _endLane = _p.LaneTarget;
            _lastJumpStart = _lastJumpEnd = _lastDuckEnd = float.MinValue;
        }

        public void Step()
        {
            if (GameLogic._gameState != GameLogic.GameState.Playing) return;
            Vector3 pos = _p.player.transform.position;
            float v = Mathf.Max(1f, _p.forwardSpeed);
            // Serit plani parca girerken bir kez yapilir ve mesafeyle yurutulur: Fever'in gecici hiz artisiyla (1,1-1,2 v)
            // yapilan plan, hiz tabana donunce gecersiz kalabiliyordu (gozlem: Fever bitisinden 1-3 sn sonra yerde
            // Low/High olumleri; Fever kapaliyken 0). Plan Fever'siz (taban) hizla; eylem zamanlamasi (Act) anlik hizla.
            float vPlan = Mathf.Max(1f, v / (1f + Mathf.Max(0f, _p.Fever.SpeedBoost)));
            PlanAhead(pos.z, vPlan);
            Steer(pos.z);
            Act(pos.z, v);
        }

        // Parca sinirini asan eylem kurallari (TryFindPath tek parcaya bakar; composer gecmisle kanitlar): onceki planin
        // son ziplama/egilme eyleminden sonra zincir ya da Low-High araligina dusen eylem engeli planlamada Block sayilir
        // (kural: "ikinci ziplama engeli kendi seridinde Block sayilir", seritten bagimsiz).
        private float _lastJumpStart = float.MinValue, _lastJumpEnd = float.MinValue, _lastDuckEnd = float.MinValue;

        private ChunkMeta WithCrossChunkRules(WorldStreamer.ActiveChunk c, float v)
        {
            float chain = v * (PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad);
            float mix = v * PassabilityTuning.ActionGapSeconds;
            var list = new List<ChunkObstacle>();
            bool changed = false;
            foreach (ChunkObstacle o in c.Meta.Obstacles)
            {
                float zs = c.StartZ + o.ZStart, ze = c.StartZ + o.ZEnd;
                bool block = false;
                if (PassabilityRules.IsJumpAction(o))
                {
                    bool single = ze - _lastJumpStart <= SingleJumpSpan;
                    block = (zs - _lastJumpEnd < chain && !single) || zs - _lastDuckEnd < mix;
                }
                else if (PassabilityRules.IsDuckAction(o))
                {
                    block = zs - _lastJumpEnd < mix;
                }
                if (block)
                {
                    list.Add(new ChunkObstacle(o.Lane, o.ZStart, o.ZEnd, ObstacleKind.Block, o.Lane, ObstacleKind.Block, 0f, o.Flags));
                    changed = true;
                }
                else list.Add(o);
            }
            return changed ? new ChunkMeta(c.Meta.Id, c.Meta.Length, list, c.Meta.Tier) : c.Meta;
        }

        private void RememberActions(WorldStreamer.ActiveChunk c)
        {
            foreach (ChunkObstacle o in c.Meta.Obstacles)
            {
                float zs = c.StartZ + o.ZStart, ze = c.StartZ + o.ZEnd;
                if (!PlannedIn(o.Lane, zs) && !PlannedIn(o.Lane, ze)) continue;
                if (PassabilityRules.IsJumpAction(o))
                {
                    if (zs - _lastJumpStart > SingleJumpSpan) _lastJumpStart = zs;
                    _lastJumpEnd = Mathf.Max(_lastJumpEnd, ze);
                }
                else if (PassabilityRules.IsDuckAction(o)) _lastDuckEnd = Mathf.Max(_lastDuckEnd, ze);
            }
        }

        private void PlanAhead(float pz, float v)
        {
            foreach (WorldStreamer.ActiveChunk c in _w.ActiveChunks)
            {
                if (c.StartZ < _plannedUntil - 0.01f || c.StartZ > pz + 60f) continue;
                ChunkMeta planMeta = WithCrossChunkRules(c, v);
                bool ok = false;
                for (int k = 0; k < 3 && !ok; k++)
                {
                    int lane = (_endLane + k) % 3;
                    _buf.Clear();
                    ok = PassabilityRules.TryFindPath(planMeta, lane, v, _buf);
                }
                if (!ok)
                {
                    PlanFailures++;
                    _plannedUntil = c.EndZ;
                    continue;
                }
                foreach (PassabilityRules.PathStep s in _buf)
                    _plan.Add(new PlanStep { Z0 = c.StartZ + s.ZStart, Z1 = c.StartZ + s.ZEnd, Lane = s.Lane, ToLane = s.ToLane });
                _endLane = _buf[_buf.Count - 1].ToLane;
                _plannedUntil = c.EndZ;
                RememberActions(c);
            }
            _plan.RemoveAll(s => s.Z1 < pz - 20f);
        }

        private void Steer(float pz)
        {
            int target = -1;
            for (int i = 0; i < _plan.Count; i++)
            {
                PlanStep s = _plan[i];
                if (s.Z0 > pz) continue; // parca sinirinda planlar ortusur: sirali degil
                if (s.Lane != s.ToLane)
                {
                    if (!s.Issued)
                    {
                        s.Issued = true;
                        _plan[i] = s;
                        target = s.ToLane;
                    }
                }
                else if (pz <= s.Z1) target = s.Lane;
            }
            if (LaneChooser != null)
            {
                int planLane = target >= 0 ? target : PlanLaneAt(pz);
                if (planLane < 0) planLane = _p.LaneTarget;
                target = LaneChooser(pz, Mathf.Max(1f, _p.forwardSpeed), planLane);
                // Iki serit komutu arasi en az serit degisimi suresi (insan girdisi; PlayerSim ile ayni).
                if (Time.time - _lastLaneCommandTime < LaneCommandGapSeconds) return;
            }
            if (target < 0 || _p.LaneTarget == target) return;
            Issue(target < _p.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
            _lastLaneCommandTime = Time.time;
            LaneSwitches++;
        }

        // Planin z'deki seridi (serit degisimi suruyorsa hedef serit); plan yoksa -1.
        private int PlanLaneAt(float z)
        {
            for (int i = 0; i < _plan.Count; i++)
            {
                PlanStep s = _plan[i];
                if (z >= s.Z0 && z <= s.Z1) return s.ToLane;
            }
            return -1;
        }

        private readonly List<ObstacleInfo> _inLane = new List<ObstacleInfo>();

        private static bool IsJump(ObstacleInfo o)
        {
            return o.Kind == ObstacleKind.Low || o.Kind == ObstacleKind.Gap
                   || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.Low);
        }

        private static bool IsDuck(ObstacleInfo o)
        {
            return o.Kind == ObstacleKind.High || o.Kind == ObstacleKind.Tunnel
                   || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.High);
        }

        // Kuraldaki "tek ziplamaya sigar" siniri: zEnd2 - zStart1 <= v_lo T_air - 1 (8,54 m).
        private static readonly float SingleJumpSpan =
            PassabilityTuning.VLo * PassabilityTuning.JumpAirTime - PassabilityTuning.SingleJumpPadMeters;

        // Ziplamada y >= 0,8 (Low ustu) araligi: v0 6, g 9,81 -> t 0,146..1,077 sn (paylarla 0,2..1,0).
        private const float LowClearStart = 0.2f;
        private const float LowClearEnd = 1.0f;

        // Eylemler planin o z'deki seridindeki engellere (simdiki seritten bagimsiz: havada serit degistirilebilir,
        // ziplama serit degisiminden once baslayabilir).
        private void Act(float pz, float v)
        {
            _inLane.Clear();
            foreach (WorldStreamer.ActiveChunk c in _w.ActiveChunks)
            {
                Collect(c.Obstacles, pz);
                Collect(c.Pads, pz);
            }
            _inLane.Sort((a, b) => a.ZStart.CompareTo(b.ZStart));
            float airSpan = v * PassabilityTuning.JumpAirTime;
            for (int i = 0; i < _inLane.Count; i++)
            {
                ObstacleInfo o = _inLane[i];
                if (_acted.Contains(o.Id)) continue;
                if (IsJump(o))
                {
                    // Ayni seritte tek ziplamaya sigan ziplama eylemleri (kural: zEnd2 - zStart1 <= v_lo T - 1) birlikte.
                    // Kalkis olabildigince ERKEN (en erken: kumenin sonu, Low icin y >= 0,8 penceresinin sonunda, bosluk
                    // icin inis oncesinde gecilir): erken inis, ardindan gelen egilme/ziplama icin zaman birakir.
                    float early = float.MinValue, late = float.MaxValue;
                    int last = i;
                    for (int k = i; k < _inLane.Count; k++)
                    {
                        ObstacleInfo n = _inLane[k];
                        if (k > i && (!IsJump(n) || n.ZEnd - o.ZStart > SingleJumpSpan)) break;
                        last = k;
                        if (n.Kind == ObstacleKind.Gap)
                        {
                            early = Mathf.Max(early, n.ZEnd + 0.3f - airSpan);
                            late = Mathf.Min(late, n.ZStart - 0.3f);
                        }
                        else
                        {
                            early = Mathf.Max(early, n.ZEnd + PlayerTuning.Radius - v * LowClearEnd);
                            late = Mathf.Min(late, n.ZStart - PlayerTuning.Radius - v * LowClearStart);
                        }
                    }
                    // Onde (henuz gecilmemis) egilme engeli varsa kalkis onu gectikten sonra.
                    for (int k = 0; k < i; k++)
                    {
                        ObstacleInfo d = _inLane[k];
                        if (IsDuck(d) && d.ZEnd + PlayerTuning.Radius > pz) early = Mathf.Max(early, d.ZEnd + PlayerTuning.Radius + 0.2f - 0.3f);
                    }
                    float takeoff = Mathf.Min(late, early + 0.3f);
                    // Coin izleyen: ziplama engel kumesinin ortasina gore (coin yayi orada); pencere icinde kalir.
                    if (LaneChooser != null)
                        takeoff = Mathf.Min(late, Mathf.Max(early + 0.3f, 0.5f * (o.ZStart + _inLane[last].ZEnd) - 0.5f * airSpan));
                    if (pz < takeoff) continue;
                    Issue(InputCommand.Jump);
                    // Ziplama reddedildiyse (ornegin tunel tavaninin altinda egik) sonraki karede yeniden dene.
                    bool accepted = _p._verticalVelocity > 0.1f || _p.IsJumpBuffered;
                    if (!accepted && pz < late) continue;
                    Jumps++;
                    for (int k = i; k <= last; k++)
                    {
                        _acted.Add(_inLane[k].Id);
                        Note(_inLane[k], "zipla (kume " + (last - i + 1) + ", kalkis " + takeoff.ToString("0.00") + ")", pz);
                    }
                }
                else if (IsDuck(o))
                {
                    if (o.ZStart - pz > v * 0.12f + 0.9f) continue;
                    Issue(InputCommand.Slide);
                    Slides++;
                    _acted.Add(o.Id);
                    Note(o, "egil", pz);
                }
            }
        }

        // Plan z'de bu seritte mi (serit degisimi suruyorsa kaynak ya da hedef serit)?
        private bool PlannedIn(int lane, float z)
        {
            if (LaneChooser != null) return lane == _p.LaneTarget; // secici: yalniz gidilen seridin engelleri (plan seridi degil)
            for (int i = 0; i < _plan.Count; i++)
            {
                PlanStep s = _plan[i];
                if (z < s.Z0 || z > s.Z1) continue;
                if (s.Lane == lane || s.ToLane == lane) return true;
            }
            return false;
        }

        private void Collect(List<GameObject> list, float pz)
        {
            for (int i = 0; i < list.Count; i++)
            {
                ObstacleInfo o = list[i].GetComponent<ObstacleInfo>();
                if (o.ZEnd < pz - 0.5f || o.ZStart > pz + 60f) continue;
                if (PlannedIn(o.Lane, o.ZStart) || PlannedIn(o.Lane, o.ZEnd)) _inLane.Add(o);
            }
        }

        private void Issue(InputCommand c)
        {
            Commands++;
            InputManager.Inject(c);
        }
    }
}
