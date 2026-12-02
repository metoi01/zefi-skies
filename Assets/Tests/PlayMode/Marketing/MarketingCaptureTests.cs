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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// README medyasi: gercek Level sahnesi (GameWiring), sabit tohumlu betikli bot kosulari, her karede PNG (MarketingRecorder).
    /// Bot olurse senaryo baska tohumla bastan kaydedilir (en cok 6 deneme). Hile yok: oyun mantigi yurur; yalniz TETIKLER
    /// hizlandirilir (Fever icin coin olaylari hizli akitilir, near-miss kosul gevsetilmis yardimci, bolge mesafesi atlanir).
    /// Her senaryo kendi testi: -testFilter Bendrunner.Tests.Marketing.MarketingCaptureTests.Fever (hepsi: sinif adi).
    /// Grafikli (batchmode, -nographics YOK). Cikti: MEDIA_FRAMES (varsayilan Logs/media-frames)/&lt;senaryo&gt;/f%05d.png.
    /// </summary>
    [Explicit("Grafikli kare uretir (README medyasi); yalniz elle/filtreyle: tools/capture-media.ps1")]
    [Category("Capture")]
    public class MarketingCaptureTests
    {
        private const float Dt = MarketingRecorder.SimDt;
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };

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

        // ------------------------------------------------------------------ ortak

        // Betikli oynayan: VarietyBot + (istege bagli) near-miss yardimcisi. Bot hic olmeyecek gibi oynar ama carpisma gizlenmez;
        // olurse deneme basarisiz sayilir.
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

            // Gercek algilayici (NearMissSensor) yalniz <= 0,6 m bosluklarda sayar; insan kadar cesur bir bot bunu nadiren yapar.
            // Yardimci: yan seritte gecilen engel, en fazla MinInterval sn'de bir, near-miss olarak bildirilir (gercek RunSession
            // yolu: carpan, rozet, izler) ve engel kenarinda ayni "vuus" cizgisi cizilir.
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

        // Kosu mesafesine tek adimda metre ekler (tema/HUD bolge mesafesi); gercek Tick yolu, hiz saglayicisi gecici.
        private static void BumpDistance(GameWiring w, float meters)
        {
            RunSession s = w.Ui.Session;
            Func<float> prev = s.SpeedProvider;
            s.SpeedProvider = () => meters / Dt;
            s.Tick(Dt);
            s.SpeedProvider = prev;
        }

        // Level'i yukler, dunyayi tohumla kurar, kaydediciyi baglar.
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
            w.World.PowerUpsEnabled = false; // guclendirici adi toast'i (buyuk pop) karelere girmesin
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

        // Tohum ve deneme dongusu: body ctx.Ok'u koyar; olmezse sahne bosaltilir, baska tohumla bastan.
        private IEnumerator Attempts(string scenario, Func<Ctx, IEnumerator> body, int max = 6)
        {
            for (int a = 0; a < max; a++)
            {
                var ctx = new Ctx { Scenario = scenario, Attempt = a };
                yield return body(ctx);
                if (ctx.Ok)
                {
                    Debug.Log("[MKT] " + scenario + " tamam (deneme " + (a + 1) + ")");
                    yield break;
                }
                Debug.Log("[MKT] " + scenario + " deneme " + (a + 1) + " basarisiz: " + ctx.Why + "; yeniden kaydedilecek");
                yield return TearDown();
            }
            Assert.Fail(scenario + ": " + max + " denemede de tamamlanmadi");
        }

        private static bool Fail(Ctx ctx, string why)
        {
            ctx.Why = why;
            return false;
        }

        // Pilot adimi + kosu surdurme kontrolu: olurse ctx.Why dolar, perFrame false.
        private static Func<bool> Drive(Ctx ctx, Action extra = null)
        {
            return () =>
            {
                if (!ctx.Pilot.Step()) { ctx.Why = "bot oldu (durum " + GameLogic._gameState + ")"; return false; }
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

        // Oyuncunun seridinde (+-2,6 m) en yakin engel; yoksa +sonsuz.
        private static float Ahead(GameWiring w) { return w.NextObstacleDistance(); }

        // Bir z araliginda (tum seritler) etkin engel/ped var mi?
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
            Debug.Log("[MKT] " + ctx.Scenario + ": " + n + " kare (" + (n / 30f).ToString("0.0") + " sn) -> " + ctx.Rec.OutDir);
            ctx.Ok = true;
        }

        // ------------------------------------------------------------------ hero (README en ustu): kosu -> carpan -> Fever

        [UnityTest, Timeout(1800000)]
        public IEnumerator Hero()
        {
            yield return Attempts("s0_hero", HeroScenario);
        }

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
            yield return ctx.Rec.Run(90, step);
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(80, step);
            pending = ScoreTuning.FlowCapacityCoins;
            yield return ctx.Rec.Run(150, step);
            pending = ScoreTuning.FeverRefillCoins;
            yield return ctx.Rec.Run(150, step);
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int mult = w.Ui.Session.NearMissMultiplier, level = w.Ui.Session.FeverLevel;
            Debug.Log("[MKT] hero carpan x" + mult + " Fever L" + level);
            if (mult < 3 || level < 2) { Fail(ctx, "carpan x" + mult + ", Fever L" + level); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, ctx.Rec.Captured - 20, "hero: kosu, carpan, Fever (coin akisi hizlandirildi)");
        }

        // ------------------------------------------------------------------ menu ve kosu basi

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
            // Menu: baslik harfleri sirayla girer, sonra Pufo yerinde kosar; ~4 sn.
            yield return ctx.Rec.Run(150);
            ctx.Rec.Mark("menu");
            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null && UiRoot.Instance.Hud != null, "Level");
            yield return Frames(2);
            GameWiring w = FindWiring();
            ctx.W = w;
            UseMemorySave(w.Ui);
            ctx.Rec.Attach(w.Pixel, w.Sky, w.Ui);
            ctx.Pilot = new Pilot(w);
            ctx.Pilot.Assist = true;
            ctx.Rec.Mark("run");
            yield return ctx.Rec.Run(360, Drive(ctx)); // 6 sn kosu
            if (!ctx.Pilot.Alive) { Fail(ctx, "bot oldu"); yield break; }
            Finish(ctx, 0, ctx.Rec.Captured - 1, ctx.Rec.Marks["run"] + 8,
                "menu 2,5 sn, Oyna, 6 sn kosu; karakter adi sahnede Pufo (yeniden adlandirma sonra)");
        }

        // ------------------------------------------------------------------ Sabah, coin zinciri, near-miss carpani

        [UnityTest, Timeout(1800000)]
        public IEnumerator MorningCombo()
        {
            yield return Attempts("s2_sabah_combo", MorningComboScenario);
        }

        private IEnumerator MorningComboScenario(Ctx ctx)
        {
            yield return Boot(ctx, 2100 + ctx.Attempt, 0f, 1, 12f);
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 1.1f;
            yield return ctx.Rec.Run(90, Drive(ctx)); // isinma (kare yazilir, sonra kirpilir)
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(480, Drive(ctx)); // 8 sn
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            int mult = ctx.W.Ui.Session.NearMissMultiplier;
            Debug.Log("[MKT] combo son carpan x" + mult + ", coin " + ctx.W.Ui.Session.Coins + ", near-miss yardimi " + ctx.Pilot.Reports);
            if (mult < 4) { Fail(ctx, "carpan yalniz x" + mult); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, ctx.Rec.Captured - 30,
                "near-miss tetigi yardimli (kosul gevsetilmis), coin'ler gercek toplama");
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
                // Coin olaylari kameranin arkasinda tetiklenir (parlama kareye girmesin); Flow gercek yoldan dolar.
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
            yield return ctx.Rec.Run(40, step); // normal kosu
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
            Debug.Log("[MKT] fever seviyeler L1 " + l1 + " L2 " + l2 + " L3 " + l3 + " Fever " + w.Ui.Session.FeverActive);
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            if (l1 != 1 || l2 != 2 || l3 != 3 || !w.Ui.Session.FeverActive) { Fail(ctx, "Fever seviyeleri " + l1 + "/" + l2 + "/" + l3); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, ctx.Rec.Marks["L3"] + 20,
                "Flow dolumu: coin olaylari test tarafindan hizli akitildi (gercek RunSession yolu); Fever, hiz, serit, skor carpani gercek");
        }

        // ------------------------------------------------------------------ kayma ve dalis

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
            // Gosteri: yol onu bosken (yakin engel yok) once kayma, sonra ziplayip havada egilme (dalis); bot engel icin kendi
            // eylemini yapar, gosteri onunla cakismasin diye 45 m bosluk aranir.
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
            Debug.Log("[MKT] slide-dive kayma " + slides + " havada kayma " + airSlides + " dalis-kare " + dives);
            if (slides < 2 || dives < 10) { Fail(ctx, "gosteri yetersiz (kayma " + slides + ", havada " + airSlides + ", dalis kare " + dives + ")"); yield break; }
            Finish(ctx, start, ctx.Rec.Captured - 1, start + 60, "kayma ve dalis: gosteri girdileri yol bosken verildi");
        }

        // ------------------------------------------------------------------ ucaktan dusen nesne

        [UnityTest, Timeout(1800000)]
        public IEnumerator PlaneDrop()
        {
            yield return Attempts("s5_plane_drop", PlaneDropScenario);
        }

        private IEnumerator PlaneDropScenario(Ctx ctx)
        {
            const int zone = 3; // Gun batimi
            float startM = (zone - 1) * ZoneRules.ZoneMeters + 30f;
            yield return Boot(ctx, 5100 + ctx.Attempt, startM, zone, TimeToReach(startM));
            GameWiring w = ctx.W;
            SkyDropDirector drops = w.SkyDrops;
            yield return ctx.Rec.Run(240, Drive(ctx)); // tema yerlessin
            ctx.Rec.RollingKeep = 150; // son 5 sn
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
            yield return ctx.Rec.Run(2700, step); // en cok 45 sn
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            if (carrierAt < 0 || landedAt < 0) { Fail(ctx, "tasiyici/drop gorulmedi (halka " + (drops.TelegraphCount - tel0) + ")"); yield break; }
            int from = Mathf.Max(carrierAt - 45, ctx.Rec.FirstKept);
            int to = Mathf.Min(landedAt + 45, from + 330);
            Finish(ctx, from, to, landedAt - 20, "tasiyici ucak, telegraph halkasi, dusen kargo; Gun batimi, bolge 3");
        }

        // ------------------------------------------------------------------ vagon

        [UnityTest, Timeout(1800000)]
        public IEnumerator Wagon()
        {
            yield return Attempts("s6_vagon_nane", WagonScenario);
        }

        private IEnumerator WagonScenario(Ctx ctx)
        {
            yield return Boot(ctx, 4242, ZoneRules.ZoneMeters, 0, 0f);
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
            ctx.Rec.RollingKeep = 150;
            Transform pt = P.player.transform;
            // 1) ogretici vagon parcasi kurulana dek bot oynar
            for (int f = 0; f < 6000 && !found; f++) { if (!approach()) break; yield return ctx.Rec.Frame(); }
            if (!found) { Fail(ctx, ctx.Why.Length > 0 ? ctx.Why : "ogretici vagon bulunamadi"); yield break; }
            // 2) rampadan once son engele dek bot, sonra orta serit
            float lastHazard = float.MinValue;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (ChunkObstacle o in c.Meta.Obstacles)
                    if (o.Kind != ObstacleKind.Wagon && c.StartZ + o.ZStart < rampZ) lastHazard = Mathf.Max(lastHazard, c.StartZ + o.ZEnd);
            float steerAfter = lastHazard + PlayerTuning.Radius + 0.3f;
            for (int f = 0; f < 6000 && pt.position.z < steerAfter; f++) { if (!approach()) break; yield return ctx.Rec.Frame(); }
            if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
            if (pt.position.z > rampZ - 4f) { Fail(ctx, "rampadan once serit degisimine yer yok"); yield break; }
            int stumble0 = P.Stumble.StumbleCount;
            int deckCoins = 0;
            Action<GameObject> onCoin = c => { if (c != null && c.transform.position.y >= PassabilityTuning.DeckTopY && c.transform.position.z >= flatZ - 0.05f && c.transform.position.z <= endZ) deckCoins++; };
            CollisionDetection.CollidedCoin += onCoin;
            bool left = false, down = false, onDeck = false;
            int landedAt = -1, rampAt = -1;
            for (int f = 0; f < 3000 && landedAt < 0; f++)
            {
                pin();
                if (P.LaneTarget != 1) InputManager.Inject(1 < P.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
                if (!ctx.Pilot.Alive) { ctx.Why = "kosu bitti (Crash)"; break; }
                yield return ctx.Rec.Frame();
                Vector3 p = pt.position;
                if (rampAt < 0 && p.z >= rampZ) { rampAt = ctx.Rec.Captured; }
                if (p.y >= PassabilityTuning.DeckTopY - 0.05f) onDeck = true;
                if (!left && p.z > endZ && p.y < PassabilityTuning.DeckTopY - 1e-3f) left = true;
                if (left && !down && p.y <= 1e-3f) { down = true; landedAt = ctx.Rec.Captured; }
            }
            CollisionDetection.CollidedCoin -= onCoin;
            if (!down || !onDeck) { Fail(ctx, ctx.Why.Length > 0 ? ctx.Why : "vagondan inis yok"); yield break; }
            int stumbles = P.Stumble.StumbleCount - stumble0;
            if (stumbles != 0) { Fail(ctx, "sersemleme " + stumbles); yield break; }
            yield return ctx.Rec.Run(50, () => { pin(); return true; });
            Debug.Log("[MKT] wagon guverte coin " + deckCoins);
            int from = Mathf.Max(rampAt - 60, ctx.Rec.FirstKept);
            Finish(ctx, from, ctx.Rec.Captured - 1, rampAt + 20, "ilk vagon ogreticisi: rampa, guverte coin'i, uctan inis; Nane, bolge 2");
        }

        // ------------------------------------------------------------------ Grumbo

        [UnityTest, Timeout(1800000)]
        public IEnumerator Grumbo()
        {
            yield return Attempts("s7_grumbo", GrumboScenario);
        }

        private IEnumerator GrumboScenario(Ctx ctx)
        {
            yield return Boot(ctx, 7100 + ctx.Attempt, 0f, 1, 14f);
            GameWiring w = ctx.W;
            ChaserDirector chaser = w.Chaser;
            Transform pt = w.Player.player.transform;
            yield return ctx.Rec.Run(120, Drive(ctx));
            int start = ctx.Rec.Captured;
            yield return ctx.Rec.Run(150, Drive(ctx)); // 2,5 sn temiz kosu
            // Sersemleme: yol onu bosken oyuncunun seridinin kenarina tek blok (kose siyirma: sersemleme, olum degil).
            // Blok uzakta (38 m) ve dunya parcalariyla ayni deriyle gelir; bot onu planinda bilmez, yerinde kosar.
            for (int g = 0; g < 900; g++)
            {
                if (!ctx.Pilot.Step()) { Fail(ctx, ctx.Why); yield break; }
                yield return ctx.Rec.Frame();
                if (Ahead(w) > 50f && !AnyHazardBetween(w, pt.position.z, pt.position.z + 50f)) { Debug.Log("[MKT] grumbo bos yol bulundu kare " + g); break; }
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
                // Blok, yaklasirken oyuncunun o anki seridinin kenarina oturur (uzakta, bot serit degistirdiyse takip eder).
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
            if (stumbleAt < 0 || closeAt < 0) { Fail(ctx, "sersemleme/Grumbo yok (" + stumbleAt + "/" + closeAt + "), sersemleme sayaci " + (w.Player.Stumble.StumbleCount - before) + ", blok z " + bz.ToString("0") + " oyuncu z " + pt.position.z.ToString("0") + " x " + pt.position.x.ToString("0.0")); yield break; }
            if (chaser.IsCaught) { Fail(ctx, "yakalandi"); yield break; }
            Finish(ctx, Mathf.Max(start, stumbleAt - 75), ctx.Rec.Captured - 1, closeAt + 15,
                "sersemleme: yol onune bir blok kose siyirir (yalniz tetik), Grumbo kovalamasi gercek");
        }

        // ------------------------------------------------------------------ 5 biyom turu

        [UnityTest, Timeout(1800000)]
        public IEnumerator BiomeTour()
        {
            yield return Attempts("s8_biyom_turu", BiomeTourScenario);
        }

        private IEnumerator BiomeTourScenario(Ctx ctx)
        {
            yield return Boot(ctx, 8100 + ctx.Attempt, 0f, 1, 10f);
            GameWiring w = ctx.W;
            var cc = w.Player.player.GetComponent<CharacterController>();
            ctx.Pilot.Assist = true;
            ctx.Pilot.MinInterval = 1.2f;
            // Segment segment: bolgeye gec (dunya o bolgenin basindan, tema/HUD mesafesi), 4 sn isin, 2 sn kaydet.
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
                w.Ui.Session.BeginRun(); // her kesit temiz: Flow/Fever onceki kesitten tasmasin
                if (b > 0) BumpDistance(w, b * ZoneRules.ZoneMeters + 30f);
                yield return null;
                yield return Frames(260, () => ctx.Pilot.Step());
                if (!ctx.Pilot.Alive) { Fail(ctx, "bot oldu (" + Slugs[b] + ")"); yield break; }
                ctx.Rec.Mark("b" + b);
                yield return ctx.Rec.Run(96, Drive(ctx));
                if (!ctx.Pilot.Alive) { Fail(ctx, ctx.Why); yield break; }
                Debug.Log("[MKT] biome-tour " + Slugs[b] + " tema " + w.Theme.CurrentTheme + " mesafe " + w.Ui.Session.Distance.ToString("0"));
            }
            Finish(ctx, 0, ctx.Rec.Captured - 1, ctx.Rec.Marks["b2"] + 20,
                "5 biyom x 2 sn kesit (Sabah, Nane, Gun batimi, Alacakaranlik, Gece); bolge baslangici ForceZone ile");
        }
    }
}
