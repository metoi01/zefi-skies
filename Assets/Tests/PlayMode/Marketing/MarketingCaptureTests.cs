using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Chaser;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Tests.Variety;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// README media: the real Level scene (GameWiring), scripted bot runs with fixed seeds, one frame written per 1/30 s
    /// (MarketingRecorder). If the bot dies the scenario is recorded again with another seed (up to 6 tries). No cheats: the
    /// game logic runs as usual; only TRIGGERS are sped up (coin events are streamed quickly to fill the Flow bar for Fever,
    /// the near-miss condition is relaxed by a helper, the zone distance is skipped ahead).
    /// Every scenario is its own test: -testFilter Bendrunner.Tests.Marketing.MarketingCaptureTests.Fever (all of them: the class name).
    /// Needs graphics (batch mode without -nographics). Output: MEDIA_FRAMES (default Logs/media-frames)/&lt;scenario&gt;/f%05d.ppm.
    /// </summary>
    [Explicit("Writes frames with graphics (README media); run by hand or by filter only: tools/capture-media.ps1")]
    [Category("Capture")]
    public class MarketingCaptureTests
    {
        private const float Dt = MarketingRecorder.SimDt;
        private static readonly string[] BiomeNames = { "morning", "mint", "sunset", "dusk", "night" };

        private sealed class Ctx
        {
            public string Scenario;
            public int Attempt;
            public GameWiring W;
            public MarketingRecorder Rec;
            public Pilot Pilot;
            public bool Ok;
            public string Why = "";
            public readonly List<GameObject> Made = new List<GameObject>();
        }

        private Ctx _ctx;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_ctx != null)
            {
                foreach (GameObject go in _ctx.Made) if (go != null) UnityEngine.Object.Destroy(go);
                if (_ctx.Rec != null) _ctx.Rec.Dispose();
                _ctx = null;
            }
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            AudioListener.volume = 1f;
            InputManager.InjectJumpHeld(false);
            yield return UnloadAll();
        }

        // ------------------------------------------------------------------ shared

        // Scripted player: VarietyBot plus an optional near-miss helper. The bot plays as if it could not die, but collisions are
        // not hidden; if it dies the attempt counts as failed.
        private sealed class Pilot
        {
            private readonly GameWiring _w;
            private readonly VarietyBot _bot;
            private readonly HashSet<int> _done = new HashSet<int>();
            private float _lastReport = -99f;
            public bool Assist;
            public float MinInterval = 1.4f;
            public int Reports;

            public Pilot(GameWiring w)
            {
                _w = w;
                _bot = new VarietyBot(w.World, w.Player);
            }

            public bool Alive { get { return GameLogic._gameState == GameLogic.GameState.Playing; } }

            public void Reset() { _bot.Reset(); }

            public bool Step()
            {
                if (!Alive) return false;
                _bot.Step();
                if (Assist) NearMissAssist();
                return true;
            }

            // The real detector (NearMissSensor) only counts gaps of 0.6 m or less; a bot as brave as a person rarely gives that.
            // Helper: an obstacle passed in a side lane is reported as a near miss at most once per MinInterval seconds (the
            // real RunSession path: multiplier, badge, trails) and the same whoosh line is drawn at the obstacle edge.
            private void NearMissAssist()
            {
                Vector3 p = _w.Player.player.transform.position;
                float r = PlayerTuning.Radius;
                var chunks = _w.World.ActiveChunks;
                for (int c = 0; c < chunks.Count; c++)
                {
                    List<GameObject> list = chunks[c].Obstacles;
                    for (int i = 0; i < list.Count; i++)
                    {
                        GameObject go = list[i];
                        if (go == null || !go.activeSelf) continue;
                        ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                        if (info == null || _done.Contains(info.Id)) continue;
                        if (p.z - r <= info.ZEnd + 0.5f) continue;
                        _done.Add(info.Id);
                        float dx = Mathf.Abs(p.x - go.transform.position.x);
                        if (dx < 2.5f || dx > 4.6f) continue;
                        if (Time.time - _lastReport < MinInterval) continue;
                        if (_w.Ui.ReportNearMiss(info.Id, 0.3f, true))
                        {
                            _lastReport = Time.time;
                            Reports++;
                            if (_w.Vfx != null && _w.Sensor != null) _w.Vfx.NotifyNearMiss(_w.Sensor.EdgePoint(go.transform.position));
                        }
                    }
                }
            }
        }

        private static float TimeToReach(float meters)
        {
            return WorldVarietySceneTests.TimeToReach(meters);
        }

        // Adds meters to the run distance in one step (theme / HUD zone distance); real Tick path, speed provider swapped for one call.
        private static void BumpDistance(GameWiring w, float meters)
        {
            RunSession s = w.Ui.Session;
            Func<float> prev = s.SpeedProvider;
            s.SpeedProvider = () => meters / Dt;
            s.Tick(Dt);
            s.SpeedProvider = prev;
        }

        // Loads Level, seeds the world, attaches the recorder.
        private IEnumerator Boot(Ctx ctx, int seed, float startMeters = 0f, int forceZone = 0, float runSeconds = 0f)
        {
            _ctx = ctx;
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            AudioListener.volume = 0f;
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            ctx.W = w;
            UseMemorySave(w.Ui);
            w.World.PowerUpsEnabled = false; // keeps the power-up name toast (a big pop) out of the frames
            w.World.ForceZone = forceZone;
            w.World.StartMeters = startMeters;
            w.World.StartRunSeconds = runSeconds;
            w.Player.DebugSetRunSeconds(runSeconds);
            w.World.Begin(seed);
            ctx.Rec = new MarketingRecorder(ctx.Scenario);
            ctx.Rec.Attach(w.Pixel, w.Sky, w.Ui);
            ctx.Pilot = new Pilot(w);
            yield return null;
            if (startMeters > 0f) BumpDistance(w, startMeters + 30f);
            yield return null;
        }

        // Seed and retry loop: body sets ctx.Ok; if it does not, the scene is unloaded and the scenario starts over with another seed.
        private IEnumerator Attempts(string scenario, Func<Ctx, IEnumerator> body, int max = 6)
        {
            for (int a = 0; a < max; a++)
            {
                var ctx = new Ctx { Scenario = scenario, Attempt = a };
                yield return body(ctx);
                if (ctx.Ok)
                {
                    Debug.Log("[MKT] " + scenario + " done (attempt " + (a + 1) + ")");
                    yield break;
                }
                Debug.Log("[MKT] " + scenario + " attempt " + (a + 1) + " failed: " + ctx.Why + "; recording again");
                yield return TearDown();
            }
            Assert.Fail(scenario + ": not completed in " + max + " attempts");
        }

        private static bool Fail(Ctx ctx, string why)
        {
            ctx.Why = why;
            return false;
        }

        // Pilot step plus a check that the run goes on: if the bot dies ctx.Why is set and the step returns false.
        private static Func<bool> Drive(Ctx ctx, Action extra = null)
        {
            return () =>
            {
                if (!ctx.Pilot.Step()) { ctx.Why = "bot died (state " + GameLogic._gameState + ")"; return false; }
                if (extra != null) extra();
                return true;
            };
        }

        private static void Pose(GameWiring w, float z)
        {
            var cc = w.Player.player.GetComponent<CharacterController>();
            Vector3 p = w.Player.player.transform.position;
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(p.x, p.y, z);
            cc.enabled = true;
        }

        // Nearest obstacle in the player's lane (+-2.6 m); +infinity if there is none.
        private static float Ahead(GameWiring w) { return w.NextObstacleDistance(); }

        // Is there an active obstacle or pad in a z range (all lanes)?
        private static bool AnyHazardBetween(GameWiring w, float z0, float z1)
        {
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads })
                    foreach (GameObject go in list)
                    {
                        if (go == null || !go.activeSelf) continue;
                        ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                        if (i.ZEnd >= z0 && i.ZStart <= z1) return true;
                    }
            return false;
        }

        private void Finish(Ctx ctx, int from, int to, int poster, params string[] notes)
        {
            int n = ctx.Rec.Finalize(from, to, poster, notes);
            Debug.Log("[MKT] " + ctx.Scenario + ": " + n + " frames (" + (n / 30f).ToString("0.0") + " s) -> " + ctx.Rec.OutDir);
            ctx.Ok = true;
        }

        // ------------------------------------------------------------------ hero (top of the README): a steady Fever run

        [UnityTest, Timeout(1800000)]
        public IEnumerator Hero()
        {
            yield return Attempts("s0_hero", HeroScenario);
        }

        // The clip lies entirely inside Fever level 3 (sky tone, HUD and speed stay the same) so that it can be looped without a
        // jump; tools/make-videos.ps1 adds a short cross-fade at the seam.
        private IEnumerator HeroScenario(Ctx ctx)
        {
            yield return Boot(ctx, 100 + ctx.Attempt, 0f, 1, 14f);
            GameWiring w = ctx.W;
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 0.8f;
            var coin = new GameObject("MarketingCoin");
            ctx.Made.Add(coin);
            int pending = 0;
            Func<bool> drive = Drive(ctx);
            Func<bool> step = () =>
            {
                if (!drive()) return false;
                coin.transform.position = w.Player.player.transform.position + new Vector3(0f, 1f, -30f);
                int n = Mathf.Min(pending, 4);
                for (int i = 0; i < n; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
                pending -= n;
                return true;
            };
            yield return ctx.Rec.Run(170, step); // warm-up and normal running (frames are cut away)
            pending = ScoreTuning.FlowCapacityCoins; // Fever level 1
            yield return ctx.Rec.Run(90, step);
            pending = ScoreTuning.FeverRefillCoins; // level 2
            yield return ctx.Rec.Run(90, step);
            pending = ScoreTuning.FeverRefillCoins; // level 3
            yield return ctx.Rec.Run(150, step); // the sky blend and the HUD settle
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(390, step); // 6.5 s at level 3
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int mult = w.Ui.Session.NearMissMultiplier, level = w.Ui.Session.FeverLevel;
            Debug.Log("[MKT] hero multiplier x" + mult + " Fever L" + level + " active " + w.Ui.Session.FeverActive);
            if (level != 3 || !w.Ui.Session.FeverActive) { Fail(ctx, "Fever L" + level + ", multiplier x" + mult); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, start + 60, "hero: steady Fever level 3 (coin stream sped up); seam cross-fade is added when encoding");
        }

        // ------------------------------------------------------------------ menu and run start

        [UnityTest, Timeout(1800000)]
        public IEnumerator MenuAndRunStart()
        {
            yield return Attempts("s1_menu_run_start", MenuAndRunStartScenario);
        }

        private IEnumerator MenuAndRunStartScenario(Ctx ctx)
        {
            _ctx = ctx;
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            AudioListener.volume = 0f;
            yield return LoadScene("Menu");
            MenuWiring menu = UnityEngine.Object.FindFirstObjectByType<MenuWiring>();
            ctx.Rec = new MarketingRecorder(ctx.Scenario);
            UiRoot.Instance.Session.Init(new InMemorySaveStore());
            ctx.Rec.Attach(menu.Pixel, menu.Sky, UiRoot.Instance);
            // Menu: the title letters come in one by one, then Zefi runs in place; about 2.5 s.
            yield return ctx.Rec.Run(150);
            ctx.Rec.Mark("menu");
            // A tap on Play: pointer down (the button springs to its pressed scale), a short hold, then release and click.
            UiButton play = UiRoot.Instance.Menu.Play;
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ctx.Rec.Mark("press");
            yield return ctx.Rec.Run(30);
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null && UiRoot.Instance.Hud != null, "Level");
            yield return Frames(2);
            GameWiring w = FindWiring();
            ctx.W = w;
            UseMemorySave(w.Ui);
            ctx.Rec.Attach(w.Pixel, w.Sky, w.Ui);
            ctx.Pilot = new Pilot(w);
            ctx.Pilot.Assist = true;
            ctx.Rec.Mark("run");
            yield return ctx.Rec.Run(360, Drive(ctx)); // 6 s of running
            if (!ctx.Pilot.Alive) { Fail(ctx, "bot died"); yield break; }
            Finish(ctx, 0, ctx.Rec.Captured - 1, ctx.Rec.Marks["run"] + 8,
                "menu 2.5 s, a tap on Play (pressed button), 6 s of running");
        }

        // ------------------------------------------------------------------ Morning, coin chain, near-miss multiplier

        [UnityTest, Timeout(1800000)]
        public IEnumerator MorningCombo()
        {
            yield return Attempts("s2_morning_combo", MorningComboScenario);
        }

        private IEnumerator MorningComboScenario(Ctx ctx)
        {
            yield return Boot(ctx, 2100 + ctx.Attempt, 0f, 1, 12f);
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 1.1f;
            yield return ctx.Rec.Run(90, Drive(ctx)); // warm-up (frames are written, then cut away)
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(480, Drive(ctx)); // 8 s
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int mult = ctx.W.Ui.Session.NearMissMultiplier;
            Debug.Log("[MKT] combo final multiplier x" + mult + ", coins " + ctx.W.Ui.Session.Coins + ", near-miss helper " + ctx.Pilot.Reports);
            if (mult < 4) { Fail(ctx, "multiplier only x" + mult); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, ctx.Rec.Captured - 30,
                "near-miss trigger helped (relaxed condition), coins are real pickups");
        }

        // ------------------------------------------------------------------ Fever L1 -> L2 -> L3

        [UnityTest, Timeout(1800000)]
        public IEnumerator Fever()
        {
            yield return Attempts("s3_fever", FeverScenario);
        }

        private IEnumerator FeverScenario(Ctx ctx)
        {
            yield return Boot(ctx, 3100 + ctx.Attempt, 0f, 1, 14f);
            GameWiring w = ctx.W;
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 2f;
            var coin = new GameObject("MarketingCoin");
            ctx.Made.Add(coin);
            int pending = 0;
            Func<bool> feed = () =>
            {
                // Coin events fire behind the camera (so the pickup flash stays out of the frame); the Flow bar fills through the real path.
                coin.transform.position = w.Player.player.transform.position + new Vector3(0f, 1f, -30f);
                int n = Mathf.Min(pending, 4);
                for (int i = 0; i < n; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
                pending -= n;
                return true;
            };
            Func<bool> drive = Drive(ctx);
            Func<bool> step = () => drive() && feed();
            yield return ctx.Rec.Run(120, step);
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(40, step); // normal running
            pending = ScoreTuning.FlowCapacityCoins; // Fever L1
            yield return ctx.Rec.Run(110, step);
            int l1 = w.Ui.Session.FeverLevel;
            ctx.Rec.Mark("L1");
            pending = ScoreTuning.FeverRefillCoins; // L2
            yield return ctx.Rec.Run(100, step);
            int l2 = w.Ui.Session.FeverLevel;
            ctx.Rec.Mark("L2");
            pending = ScoreTuning.FeverRefillCoins; // L3
            yield return ctx.Rec.Run(45, step);
            int l3 = w.Ui.Session.FeverLevel;
            ctx.Rec.Mark("L3");
            yield return ctx.Rec.Run(150, step);
            Debug.Log("[MKT] fever levels L1 " + l1 + " L2 " + l2 + " L3 " + l3 + " Fever " + w.Ui.Session.FeverActive);
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            if (l1 != 1 || l2 != 2 || l3 != 3 || !w.Ui.Session.FeverActive) { Fail(ctx, "Fever levels " + l1 + "/" + l2 + "/" + l3); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, ctx.Rec.Marks["L3"] + 20,
                "Flow fill: coin events streamed quickly by the test (real RunSession path); Fever, speed, lane and score multiplier are real");
        }

        // ------------------------------------------------------------------ slide and dive

        [UnityTest, Timeout(1800000)]
        public IEnumerator SlideAndDive()
        {
            yield return Attempts("s4_slide_dive", SlideAndDiveScenario);
        }

        private IEnumerator SlideAndDiveScenario(Ctx ctx)
        {
            yield return Boot(ctx, 4100 + ctx.Attempt, 0f, 1, 16f);
            GameWiring w = ctx.W;
            int slides = 0, dives = 0, airSlides = 0;
            Action onSlid = () => { slides++; if (w.Player.player.transform.position.y > 0.4f) airSlides++; };
            PlayerEvents.Slid += onSlid;
            // Demo: while the road ahead is empty (no obstacle nearby) first a slide, then a jump with a mid-air crouch (dive). The bot
            // handles obstacles with its own actions; 32 m of clear road is required so the demo does not clash with it.
            int phase = 0, wait = 0, lastShow = -999;
            Func<bool> drive = Drive(ctx);
            Func<bool> step = () =>
            {
                if (!drive()) return false;
                int f = ctx.Rec.SimFrames;
                if (w.Pufo != null && w.Pufo.SlideDiving) dives++;
                if (phase == 0 && f - lastShow > 90 && Ahead(w) > 32f)
                {
                    InputManager.Inject(InputCommand.Slide); phase = 1; wait = 0; lastShow = f;
                }
                else if (phase == 1 && ++wait > 80) { phase = 2; wait = 0; }
                else if (phase == 2 && f - lastShow > 40 && Ahead(w) > 32f)
                {
                    InputManager.Inject(InputCommand.Jump); phase = 3; wait = 0; lastShow = f;
                }
                else if (phase == 3 && ++wait == 13) { InputManager.Inject(InputCommand.Slide); phase = 4; wait = 0; }
                else if (phase == 4 && ++wait > 90) { phase = 0; wait = 0; }
                return true;
            };
            yield return ctx.Rec.Run(120, step);
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(660, step);
            PlayerEvents.Slid -= onSlid;
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            Debug.Log("[MKT] slide-dive slides " + slides + " air slides " + airSlides + " dive frames " + dives);
            if (slides < 2 || dives < 10) { Fail(ctx, "demo too short (slides " + slides + ", in the air " + airSlides + ", dive frames " + dives + ")"); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, start + 60, "slide and dive: demo inputs given while the road was empty");
        }

        // ------------------------------------------------------------------ object dropped from a plane

        [UnityTest, Timeout(1800000)]
        public IEnumerator PlaneDrop()
        {
            yield return Attempts("s5_plane_drop", PlaneDropScenario);
        }

        private IEnumerator PlaneDropScenario(Ctx ctx)
        {
            const int zone = 3; // Sunset
            float startM = (zone - 1) * ZoneRules.ZoneMeters + 30f;
            yield return Boot(ctx, 5100 + ctx.Attempt, startM, zone, TimeToReach(startM));
            GameWiring w = ctx.W;
            SkyDropDirector drops = w.SkyDrops;
            yield return ctx.Rec.Run(240, Drive(ctx)); // let the theme settle
            ctx.Rec.RollingKeep = 150; // last 5 s
            int tel0 = drops.TelegraphCount, landed0 = drops.LandedCount;
            int carrierAt = -1, landedAt = -1;
            Func<bool> drive = Drive(ctx);
            Func<bool> step = () =>
            {
                if (!drive()) return false;
                if (carrierAt < 0)
                {
                    for (int f = 0; f < SkyDropDirector.MaxFlyers; f++)
                        if (drops.FlyerAt(f).Active && drops.FlyerAt(f).Carrying) { carrierAt = ctx.Rec.Captured; ctx.Rec.Hold(); }
                }
                else if (landedAt < 0 && drops.LandedCount > landed0) landedAt = ctx.Rec.Captured;
                return landedAt < 0 || ctx.Rec.Captured < landedAt + 50;
            };
            yield return ctx.Rec.Run(2700, step); // at most 45 s
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            if (carrierAt < 0 || landedAt < 0) { Fail(ctx, "no carrier or drop seen (rings " + (drops.TelegraphCount - tel0) + ")"); yield break; }
            int from = Mathf.Max(carrierAt - 45, ctx.Rec.FirstKept);
            int to = Mathf.Min(landedAt + 45, from + 330);
            Finish(ctx, from, to, landedAt - 20, "carrier plane, warning ring, falling cargo; Sunset, zone 3");
        }

        // ------------------------------------------------------------------ wagon

        [UnityTest, Timeout(1800000)]
        public IEnumerator Wagon()
        {
            yield return Attempts("s6_wagon_mint", WagonScenario, 16);
        }

        // Seconds of approach shown before the ramp, and the least time the player must spend in the side lane before the lane change.
        private const float WagonLeadSeconds = 3.4f;
        private const float WagonMinSideSeconds = 2.2f;
        // The lane change into the wagon lane starts this many seconds before the ramp.
        private const float WagonSwitchSeconds = 1.1f;

        // The first wagon (Mint tutorial: middle lane, 6 m ramp, 18 m deck, open end). The player comes along a side lane, so
        // the wagon is seen from the side, changes into the wagon lane shortly before the ramp, climbs, runs along the deck
        // and drops off the open end. The recorded game camera is not touched; only the start lane and timing are chosen.
        private IEnumerator WagonScenario(Ctx ctx)
        {
            // Another world seed per attempt: some seeds leave too little clear road before the wagon.
            yield return Boot(ctx, 4242 + ctx.Attempt, ZoneRules.ZoneMeters, 0, 0f);
            GameWiring w = ctx.W;
            PlayerController P = w.Player;
            Func<bool> pin = () => { P.DebugSetRunSeconds(0f); P.SpeedFactor = 1f; return true; };
            float rampZ = 0f, flatZ = 0f, endZ = 0f;
            bool found = false;
            Func<bool> drive = Drive(ctx);
            Func<bool> approach = () =>
            {
                pin();
                if (!drive()) return false;
                if (!found)
                {
                    foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                    {
                        if (c.Meta.Decks.Count == 0) continue;
                        Deck d = c.Meta.Decks[0];
                        rampZ = c.StartZ + d.ZStart;
                        flatZ = rampZ + d.RampFrontLen;
                        endZ = c.StartZ + d.ZEnd;
                        found = d.Lane == 1;
                        break;
                    }
                }
                return true;
            };
            ctx.Rec.RollingKeep = 330;
            Transform pt = P.player.transform;
            // 1) the bot plays until the tutorial wagon piece has been built
            for (int f = 0; f < 6000 && !found; f++) { if (!approach()) break; yield return ctx.Rec.Frame(); }
            if (!found) { Fail(ctx, ctx.Why.Length > 0 ? ctx.Why : "tutorial wagon not found"); yield break; }
            // 2) last obstacle end per lane before the ramp (a moving block counts in both of its lanes)
            var laneHazard = new[] { float.MinValue, float.MinValue, float.MinValue };
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (ChunkObstacle o in c.Meta.Obstacles)
                {
                    if (o.Kind == ObstacleKind.Wagon || c.StartZ + o.ZStart >= rampZ) continue;
                    float zEnd = c.StartZ + o.ZEnd;
                    laneHazard[o.Lane] = Mathf.Max(laneHazard[o.Lane], zEnd);
                    laneHazard[o.ToLane] = Mathf.Max(laneHazard[o.ToLane], zEnd);
                }
            float margin = PlayerTuning.Radius + 0.3f;
            float switchZ = rampZ - P.forwardSpeed * WagonSwitchSeconds;
            if (laneHazard[1] + margin > switchZ - P.forwardSpeed * 0.4f) { Fail(ctx, "middle lane is not clear before the lane change"); yield break; }
            // The bot plays until a side lane is clear ahead and the bot is in it (or in the middle lane next to it).
            int sideLane = -1;
            for (int f = 0; f < 6000 && sideLane < 0; f++)
            {
                if (!approach()) break;
                yield return ctx.Rec.Frame();
                int lane = P.LaneTarget;
                foreach (int candidate in new[] { lane, 0, 2 })
                {
                    if (candidate == 1 || (lane != candidate && lane != 1)) continue;
                    if (pt.position.z >= laneHazard[candidate] + margin) { sideLane = candidate; break; }
                }
                if (sideLane < 0 && pt.position.z > rampZ - P.forwardSpeed * WagonMinSideSeconds) break;
            }
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            float room = (rampZ - pt.position.z) / P.forwardSpeed;
            if (sideLane < 0 || room < WagonMinSideSeconds)
            {
                Fail(ctx, "no clear side lane (" + room.ToString("0.0") + " s before the ramp)");
                yield break;
            }
            // 3) side lane: held until shortly before the ramp, then the lane change into the wagon lane
            int stumble0 = P.Stumble.StumbleCount;
            int deckCoins = 0;
            Action<GameObject> onCoin = c => { if (c != null && c.transform.position.y >= PassabilityTuning.DeckTopY && c.transform.position.z >= flatZ - 0.05f && c.transform.position.z <= endZ) deckCoins++; };
            CollisionDetection.CollidedCoin += onCoin;
            bool left = false, down = false, onDeck = false;
            int landedAt = -1, rampAt = -1, lastCommand = -999, deckAt = -1, leftAt = -1;
            for (int f = 0; f < 3000 && landedAt < 0; f++)
            {
                pin();
                bool switching = pt.position.z >= rampZ - P.forwardSpeed * WagonSwitchSeconds;
                int wantLane = switching ? 1 : sideLane;
                if (P.LaneTarget != wantLane && ctx.Rec.SimFrames - lastCommand > 8)
                {
                    InputManager.Inject(wantLane < P.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
                    lastCommand = ctx.Rec.SimFrames;
                }
                if (!ctx.Pilot.Alive) { ctx.Why = "run ended (crash)"; break; }
                yield return ctx.Rec.Frame();
                Vector3 p = pt.position;
                if (rampAt < 0 && p.z >= rampZ) { rampAt = ctx.Rec.Captured; }
                if (!onDeck && p.y >= PassabilityTuning.DeckTopY - 0.05f) { onDeck = true; deckAt = ctx.Rec.Captured; }
                if (!left && p.z > endZ && p.y < PassabilityTuning.DeckTopY - 1e-3f) { left = true; leftAt = ctx.Rec.Captured; }
                if (left && !down && p.y <= 1e-3f) { down = true; landedAt = ctx.Rec.Captured; }
            }
            CollisionDetection.CollidedCoin -= onCoin;
            if (!down || !onDeck) { Fail(ctx, ctx.Why.Length > 0 ? ctx.Why : "no drop off the wagon"); yield break; }
            int stumbles = P.Stumble.StumbleCount - stumble0;
            if (stumbles != 0) { Fail(ctx, "stumble count " + stumbles); yield break; }
            if (P.LaneTarget != 1) { Fail(ctx, "player not in the wagon lane"); yield break; }
            yield return ctx.Rec.Run(80, () => { pin(); return true; }); // soft landing and a moment of running on
            float deckSeconds = (leftAt - deckAt) / 30f;
            Debug.Log("[MKT] wagon deck coins " + deckCoins + ", on deck " + deckSeconds.ToString("0.0") + " s");
            if (deckCoins < 3) { Fail(ctx, "only " + deckCoins + " coins on the deck"); yield break; }
            if (deckSeconds < 1f) { Fail(ctx, "only " + deckSeconds.ToString("0.0") + " s on the deck"); yield break; }
            int from = Mathf.Max(rampAt - Mathf.RoundToInt(WagonLeadSeconds * 30f), ctx.Rec.FirstKept);
            Finish(ctx, from, ctx.Rec.Captured - 1, rampAt + 40,
                "first wagon tutorial: side-lane approach, ramp, coins on the deck, drop off the open end; Mint, zone 2");
        }

        // ------------------------------------------------------------------ Grumbo

        [UnityTest, Timeout(1800000)]
        public IEnumerator Grumbo()
        {
            yield return Attempts("s7_grumbo", GrumboScenario);
        }

        // Lens shift for this clip: in play Grumbo peeks in from the bottom edge (only the face shows); the recorded frame is
        // shifted so the whole cloud is in view. Shifting only moves the picture; the game itself uses its normal camera.
        private const float GrumboLensShift = 0.34f;

        private IEnumerator GrumboScenario(Ctx ctx)
        {
            yield return Boot(ctx, 7100 + ctx.Attempt, 0f, 1, 14f);
            GameWiring w = ctx.W;
            ctx.Rec.LensShiftY = GrumboLensShift;
            ChaserDirector chaser = w.Chaser;
            Transform pt = w.Player.player.transform;
            yield return ctx.Rec.Run(120, Drive(ctx));
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(150, Drive(ctx)); // 2.5 s of clean running
            // Stumble: while the road ahead is empty, one block at the edge of the player's lane (a corner graze: stumble, not death).
            // The block is far away (38 m) and arrives with the same skin as the world pieces; the bot does not know about it and keeps running.
            for (int g = 0; g < 900; g++)
            {
                if (!ctx.Pilot.Step()) { Fail(ctx, ctx.Why); yield break; }
                yield return ctx.Rec.Frame();
                if (Ahead(w) > 50f && !AnyHazardBetween(w, pt.position.z, pt.position.z + 50f)) { Debug.Log("[MKT] grumbo empty road found at frame " + g); break; }
            }
            float laneX = WorldLayout.LaneX(w.Player.LaneTarget);
            GameObject b = ObstacleFactory.Create(ObstacleKind.Block, ZoneRules.BiomeOfZone(1));
            ctx.Made.Add(b);
            float bz = pt.position.z + 38f;
            b.transform.position = new Vector3(laneX + (laneX > 0f ? -2.05f : 2.05f), 0f, bz);
            Physics.SyncTransforms();
            int before = w.Player.Stumble.StumbleCount;
            int stumbleAt = -1, closeAt = -1;
            for (int f = 0; f < 600; f++)
            {
                if (!ctx.Pilot.Step()) { Fail(ctx, ctx.Why); yield break; }
                // While approaching, the block sits at the edge of the player's current lane (far away it follows a lane change of the bot).
                if (stumbleAt < 0 && bz - pt.position.z > 11f)
                {
                    float lx = WorldLayout.LaneX(w.Player.LaneTarget);
                    b.transform.position = new Vector3(lx + (lx > 0f ? -2.05f : 2.05f), 0f, bz);
                    Physics.SyncTransforms();
                }
                yield return ctx.Rec.Frame();
                if (stumbleAt < 0 && w.Player.Stumble.StumbleCount > before) { stumbleAt = ctx.Rec.Captured; ctx.Rec.Mark("stagger"); }
                if (stumbleAt >= 0 && closeAt < 0 && chaser.IsGrumboVisible) { closeAt = ctx.Rec.Captured; ctx.Rec.Mark("grumbo"); }
                if (closeAt >= 0 && ctx.Rec.Captured > closeAt + 150) break;
            }
            if (stumbleAt < 0 || closeAt < 0) { Fail(ctx, "no stumble or Grumbo (" + stumbleAt + "/" + closeAt + "), stumble count " + (w.Player.Stumble.StumbleCount - before) + ", block z " + bz.ToString("0") + " player z " + pt.position.z.ToString("0") + " x " + pt.position.x.ToString("0.0")); yield break; }
            if (chaser.IsCaught) { Fail(ctx, "caught"); yield break; }
            Finish(ctx, Mathf.Max(start, stumbleAt - 75), ctx.Rec.Captured - 1, closeAt + 15,
                "stumble: a block at the edge of the road grazes the player (trigger only), the Grumbo chase is real; recording lens shifted so Grumbo is fully in view");
        }

        // ------------------------------------------------------------------ five-biome tour

        [UnityTest, Timeout(1800000)]
        public IEnumerator BiomeTour()
        {
            yield return Attempts("s8_biome_tour", BiomeTourScenario);
        }

        private IEnumerator BiomeTourScenario(Ctx ctx)
        {
            yield return Boot(ctx, 8100 + ctx.Attempt, 0f, 1, 10f);
            GameWiring w = ctx.W;
            var cc = w.Player.player.GetComponent<CharacterController>();
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 1.2f;
            // One segment per zone: jump to the zone (world from the start of that zone, theme and HUD distance), run 4 s, record 2 s.
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                float start = b * ZoneRules.ZoneMeters + 30f;
                float t0 = TimeToReach(start);
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Player.DebugSetRunSeconds(t0);
                w.World.ForceZone = b + 1;
                w.World.StartMeters = start;
                w.World.StartRunSeconds = t0;
                w.World.Begin(8200 + b);
                ctx.Pilot.Reset();
                w.Ui.Session.BeginRun(); // every segment starts clean: Flow/Fever must not carry over from the previous one
                if (b > 0) BumpDistance(w, b * ZoneRules.ZoneMeters + 30f);
                yield return null;
                yield return Frames(260, () => ctx.Pilot.Step());
                if (!ctx.Pilot.Alive) { Fail(ctx, "bot died (" + BiomeNames[b] + ")"); yield break; }
                ctx.Rec.Mark("b" + b);
                yield return ctx.Rec.Run(96, Drive(ctx));
                if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
                Debug.Log("[MKT] biome-tour " + BiomeNames[b] + " theme " + w.Theme.CurrentTheme + " distance " + w.Ui.Session.Distance.ToString("0"));
            }
            Finish(ctx, 0, ctx.Rec.Captured - 1, ctx.Rec.Marks["b2"] + 20,
                "5 biomes x 2 s segments (Morning, Mint, Sunset, Dusk, Night); zone start set with ForceZone");
        }
    }
}
