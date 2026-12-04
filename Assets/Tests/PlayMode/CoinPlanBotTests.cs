using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Denetleyicinin yolunu izleyen bot: her parca icin CoinReachability.CanCollect'in buldugu yol (parca + sonraki parca
    /// penceresi, parcanin tum coin'leri; olmazsa gruplar sirayla eklenir) gercek girdi yoluyla (InputManager.Inject) z'sine
    /// gelince yurutulur. Plan hizi: hiz egrisinin parcaya varis anindaki degeri x anlik hiz orani (Fever/sersemleme).
    /// Plan bir parcanin sonunda o parcanin son seridinden devam eder (yerlesik ve yerde varsayilir).
    /// </summary>
    public sealed class CoinPlanBot
    {
        private readonly WorldStreamer _w;
        private readonly PlayerController _p;
        private readonly DifficultyCurve _curve =
            new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
        private readonly List<CoinReachability.Move> _moves = new List<CoinReachability.Move>();
        private readonly List<CoinReachability.Move> _buf = new List<CoinReachability.Move>();
        private int _next;
        private float _plannedUntil;
        private int _endLane;

        public int Chunks { get; private set; }
        public int FullPlans { get; private set; }
        public int PartialPlans { get; private set; }
        public int PlanFailures { get; private set; }
        public int PlannedCoins { get; private set; }

        public CoinPlanBot(WorldStreamer world, PlayerController player)
        {
            _w = world;
            _p = player;
            Reset();
        }

        public void Reset()
        {
            _moves.Clear();
            _next = 0;
            _plannedUntil = float.MinValue;
            _endLane = _p.LaneTarget;
            _haveState = false;
        }

        // Onceki planin kesimdeki model durumu (havada, serit degisiyor...): sonraki plan oradan surer.
        private bool _haveState;
        private CoinReachability.State _carried;
        private float _capAbs;

        public void Step()
        {
            if (GameLogic._gameState != GameLogic.GameState.Playing) return;
            float pz = _p.player.transform.position.z;
            PlanAhead(pz);
            while (_next < _moves.Count && _moves[_next].Z <= pz)
            {
                InputManager.Inject(Command(_moves[_next].Kind));
                _next++;
            }
        }

        private static InputCommand Command(CoinReachability.MoveKind k)
        {
            switch (k)
            {
                case CoinReachability.MoveKind.Jump: return InputCommand.Jump;
                case CoinReachability.MoveKind.Slide: return InputCommand.Slide;
                case CoinReachability.MoveKind.Left: return InputCommand.LaneLeft;
                default: return InputCommand.LaneRight;
            }
        }

        private void PlanAhead(float pz)
        {
            IReadOnlyList<WorldStreamer.ActiveChunk> active = _w.ActiveChunks;
            for (int i = 0; i + 1 < active.Count; i++)
            {
                WorldStreamer.ActiveChunk c = active[i];
                if (c.StartZ < _plannedUntil - 0.01f || c.StartZ > pz + 45f) continue;
                if (c.StartZ < pz) { _plannedUntil = c.EndZ; _haveState = false; continue; } // yetisilemez (yeniden baslama)
                Plan(i > 0 ? active[i - 1] : null, c, active[i + 1], pz);
                _plannedUntil = c.EndZ;
            }
        }

        /// <summary>Denetleyicinin yol buldugu (planlanan) coin nesneleri.</summary>
        public readonly HashSet<GameObject> Planned = new HashSet<GameObject>();

        // Denetleyiciyle ayni pencere: onceki parcanin cikis penceresinden (sonu - EdgeWindowMeters) baslar; onceki plan o
        // noktaya kadarki girdileri yurutmustur, serit _endLane. Girdiler bu parcanin cikis penceresine dek (sonraki plan oradan).
        private void Plan(WorldStreamer.ActiveChunk prev, WorldStreamer.ActiveChunk c, WorldStreamer.ActiveChunk next, float pz)
        {
            Chunks++;
            float vNow = Mathf.Max(1f, _p.forwardSpeed);
            float ratio = vNow / Mathf.Max(1f, _curve.Speed(_p.RunSeconds));
            float v = _curve.Speed(_p.RunSeconds + (c.StartZ - pz) / vNow) * ratio;
            ChunkMeta lead = prev != null ? prev.Meta : ChunkMeta.CreateEmpty(PassabilityTuning.EdgeWindowMeters);
            float off = lead.Length, origin = c.StartZ - off;
            float z0 = _haveState ? _capAbs - origin : off - PassabilityTuning.EdgeWindowMeters;
            if (z0 < 0f || z0 > off) { _haveState = false; z0 = off - PassabilityTuning.EdgeWindowMeters; }
            CoinReachability.Course course = new CoinReachability.Course(new[] { lead, c.Meta, next.Meta }, v);
            List<GameObject> objs = Sorted(c.Coins);
            List<CoinReachability.Target> coins = Targets(objs, off);
            CoinReachability.Search s0 = new CoinReachability.Search(course, z0, course.Length, coins, 0, coins.Count);
            CoinReachability.State start = _haveState ? _carried : s0.Init(_endLane);

            // Iki parca ufku: bu parca + sonrakinin coin'leri birlikte (kesimden sonrasi yurutulmez).
            _buf.Clear();
            List<CoinReachability.Target> both = new List<CoinReachability.Target>(coins);
            both.AddRange(Targets(Sorted(next.Coins), off + c.Length));
            bool ok = new CoinReachability.Search(course, z0, course.Length, both, 0, both.Count).RunFrom(start, _buf);
            if (!ok) { _buf.Clear(); ok = s0.RunFrom(start, _buf); }
            if (ok)
            {
                FullPlans++;
                PlannedCoins += coins.Count;
                foreach (GameObject g in objs) Planned.Add(g);
            }
            else
            {
                // Gruplari sirayla ekle: yol bulunan en genis alt kume.
                List<int> groups = new List<int>();
                CoinReachability.SplitGroups(coins, groups);
                List<int> chosenIdx = new List<int>();
                List<CoinReachability.Target> chosen = new List<CoinReachability.Target>();
                List<CoinReachability.Move> best = new List<CoinReachability.Move>();
                bool any = new CoinReachability.Search(course, z0, course.Length, chosen, 0, 0).RunFrom(start, best);
                for (int g = 0; g < groups.Count; g++)
                {
                    int end = g + 1 < groups.Count ? groups[g + 1] : coins.Count;
                    List<CoinReachability.Target> trial = new List<CoinReachability.Target>(chosen);
                    for (int k = groups[g]; k < end; k++) trial.Add(coins[k]);
                    List<CoinReachability.Move> b2 = new List<CoinReachability.Move>();
                    if (!new CoinReachability.Search(course, z0, course.Length, trial, 0, trial.Count).RunFrom(start, b2)) continue;
                    chosen = trial;
                    for (int k = groups[g]; k < end; k++) chosenIdx.Add(k);
                    best = b2;
                    any = true;
                }
                if (!any) { PlanFailures++; _haveState = false; return; }
                PartialPlans++;
                PlannedCoins += chosen.Count;
                foreach (int k in chosenIdx) Planned.Add(objs[k]);
                _buf.Clear();
                _buf.AddRange(best);
            }
            // Kesime (bu parcanin cikis penceresi) dek girdiler yurutulur; kesimdeki model durumu sonraki plana tasinir.
            float cut = off + c.Length - PassabilityTuning.EdgeWindowMeters;
            List<CoinReachability.Move> kept = new List<CoinReachability.Move>();
            int lane = _endLane;
            foreach (CoinReachability.Move m in _buf)
            {
                if (m.Z >= cut) break;
                if (m.Kind == CoinReachability.MoveKind.Left) lane--;
                else if (m.Kind == CoinReachability.MoveKind.Right) lane++;
                kept.Add(m);
                _moves.Add(new CoinReachability.Move { Z = origin + m.Z, Kind = m.Kind });
            }
            _endLane = lane;
            CoinReachability.Search rs = new CoinReachability.Search(course, z0, course.Length, new List<CoinReachability.Target>(), 0, 0);
            int nx = 0, deaths = 0;
            _carried = rs.Replay(start, kept, ref nx, cut, ref deaths);
            int steps = (int)Mathf.Ceil((cut - z0) / rs.StepLen - 1e-5f);
            _capAbs = origin + z0 + steps * rs.StepLen;
            _haveState = true;
        }

        private static List<GameObject> Sorted(List<GameObject> coins)
        {
            List<GameObject> objs = new List<GameObject>(coins);
            objs.Sort((a, b) => a.transform.localPosition.z.CompareTo(b.transform.localPosition.z));
            return objs;
        }

        private static List<CoinReachability.Target> Targets(List<GameObject> objs, float off)
        {
            List<CoinReachability.Target> t = new List<CoinReachability.Target>();
            foreach (GameObject g in objs)
            {
                Vector3 p = g.transform.localPosition;
                t.Add(new CoinReachability.Target(p.x, p.y, p.z + off));
            }
            return t;
        }
    }

    /// <summary>
    /// Olcum: denetleyicinin yolunu izleyen bot (CoinPlanBot) gercek kosuda (Level sahnesi, guclendiricisiz: miknatis yok)
    /// gecilen parcalardaki coin'lerin kacini alir? 3 tohum x 90 sn oyun zamani. Hedef &gt;= %95 (olum olan parcalar
    /// sayilmaz; olum sayisi ayrica yazilir). [COINBOT] satirlari.
    /// </summary>
    public class CoinPlanBotTests
    {
        private static readonly int[] Seeds = { 31337, 4242, 9001 };

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator PlanBot_3Seeds_90s_Collects95PercentOfCoins()
        {
            int total = 0, got = 0, deaths = 0, chunks = 0, full = 0, partial = 0, fails = 0, planned = 0, pTotal = 0, pGot = 0;
            var lines = new List<string>();
            foreach (int seed in Seeds)
            {
                Time.captureDeltaTime = Dt;
                MotionSettings.Set(false, persist: false);
                yield return LoadScene("Level");
                GameWiring w = FindWiring();
                UseMemorySave(w.Ui);
                w.World.PowerUpsEnabled = false;
                yield return Frames(10);
                w.World.Begin(seed);
                yield return null;
                var bot = new CoinPlanBot(w.World, w.Player);
                var counted = new HashSet<float>();
                var tainted = new HashSet<float>();
                int sTotal = 0, sGot = 0, sDeaths = 0, sPTotal = 0, sPGot = 0;
                for (int f = 0; f < 90 * 60; f++)
                {
                    bot.Step();
                    yield return null;
                    float pz = w.Player.player.transform.position.z;
                    if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                    {
                        sDeaths++;
                        foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                            if (c.StartZ - 2f <= pz && pz <= c.EndZ + 2f) tainted.Add(c.StartZ);
                        CountPassed(w, bot, pz + 1000f, counted, tainted, ref sTotal, ref sGot, ref sPTotal, ref sPGot, true);
                        GameLogic.RestartRun();
                        yield return Frames(3);
                        counted.Clear();
                        tainted.Clear();
                        bot.Reset();
                        continue;
                    }
                    CountPassed(w, bot, pz, counted, tainted, ref sTotal, ref sGot, ref sPTotal, ref sPGot, false);
                }
                total += sTotal; got += sGot; deaths += sDeaths; pTotal += sPTotal; pGot += sPGot;
                chunks += bot.Chunks; full += bot.FullPlans; partial += bot.PartialPlans; fails += bot.PlanFailures; planned += bot.PlannedCoins;
                lines.Add("tohum " + seed + ": coin " + sGot + "/" + sTotal + " (%" + (100f * sGot / Mathf.Max(1, sTotal)).ToString("0.0")
                          + "), olum " + sDeaths + ", plan parca " + bot.Chunks + " (tam " + bot.FullPlans + ", kismi " + bot.PartialPlans
                          + ", yolsuz " + bot.PlanFailures + ")");
                yield return UnloadAll();
            }
            float pct = 100f * got / Mathf.Max(1, total);
            float plannedShare = 100f * pTotal / Mathf.Max(1, total), plannedTaken = 100f * pGot / Mathf.Max(1, pTotal);
            string msg = "[COINBOT] denetleyici yolunu izleyen bot: " + got + "/" + total + " coin (%" + pct.ToString("0.0") + "); planlanabilen "
                         + pTotal + "/" + total + " (%" + plannedShare.ToString("0.0") + "), planlananlardan alinan " + pGot + "/" + pTotal
                         + " (%" + plannedTaken.ToString("0.0") + "), olum " + deaths
                         + ", plan parca " + chunks + " (tam " + full + ", kismi " + partial + ", yolsuz " + fails + ", planlanan coin " + planned + ") | "
                         + string.Join(" | ", lines);
            Debug.Log(msg);
            TestContext.Out.WriteLine(msg);
            Assert.Greater(total, 300, msg);
            Assert.GreaterOrEqual(plannedShare, 95f, "planlanabilen coin payi: " + msg);
            Assert.GreaterOrEqual(plannedTaken, 95f, "planlanan coin'lerden alinan: " + msg);
            Assert.GreaterOrEqual(pct, 95f, msg);
        }

        // Oyuncunun arkasinda kalan (sonu pz - 1'den once) parcalarin coin'leri bir kez sayilir; olumlu parca sayilmaz.
        private static void CountPassed(GameWiring w, CoinPlanBot bot, float pz, HashSet<float> counted, HashSet<float> tainted, ref int total,
            ref int got, ref int pTotal, ref int pGot, bool skipAll)
        {
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                if (c.EndZ > pz - 1f || counted.Contains(c.StartZ)) continue;
                counted.Add(c.StartZ);
                bool skip = skipAll || tainted.Contains(c.StartZ);
                foreach (GameObject coin in c.Coins)
                {
                    bool planned = bot.Planned.Remove(coin); // havuz nesnesi yeniden kullanilir: bir kez sayilir
                    if (skip) continue;
                    bool taken = coin.GetComponent<CoinPickup>().Collected;
                    total++;
                    if (taken) got++;
                    if (planned) { pTotal++; if (taken) pGot++; }
                }
            }
        }
    }
}
