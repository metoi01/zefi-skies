using System.Collections;
using System.Collections.Generic;
using Bendrunner.Chaser;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Sersemleme PlayMode (sahnesiz; oyuncu = PlayerController + CollisionDetection + Pufo, gercek fizik tetikleyicileri):
    /// yan surtme / kose siyirma / Drop / Gap = sersemleme (kosu surer), on carpma = olum, Shield hepsini yutar,
    /// 10 sn temiz kosuda toparlanma, toparlanma surerken ikinci sersemleme = Caught, yeniden baslatmada sifir,
    /// 30/60/144/240 Hz'de ayni sonuc, hareketi azaltta yalpa yok.
    /// </summary>
    public class StumblePlayTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _made = new List<GameObject>();
        private PlayerController _player;
        private int _collided, _caught, _stumbles, _recovered, _shieldBlocks, _gapFalls;
        private System.Action _onCollided, _onCaught, _onRecovered, _onGap;
        private System.Action<float, float> _onStumble;
        private System.Action<GameObject> _onShield;
        private System.Func<bool> _savedInvincible;

        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = Dt;
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _collided = _caught = _stumbles = _recovered = _shieldBlocks = _gapFalls = 0;
            _onCollided = () => _collided++;
            _onCaught = () => _caught++;
            _onRecovered = () => _recovered++;
            _onGap = () => _gapFalls++;
            _onStumble = (z, v) => _stumbles++;
            _onShield = go => _shieldBlocks++;
            CollisionDetection.Collided += _onCollided;
            CollisionDetection.ShieldBlocked += _onShield;
            PlayerEvents.Caught += _onCaught;
            PlayerEvents.Recovered += _onRecovered;
            PlayerEvents.StumbleStarted += _onStumble;
            PlayerEvents.GapFall += _onGap;
            _savedInvincible = CollisionDetection.CheckInvincible;
            CollisionDetection.CheckInvincible = null;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            CollisionDetection.Collided -= _onCollided;
            CollisionDetection.ShieldBlocked -= _onShield;
            PlayerEvents.ClearAll();
            CollisionDetection.CheckInvincible = _savedInvincible;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            MotionSettings.Set(false, persist: false);
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }

        // Sahnedeki gibi: PlayerController + CollisionDetection oyuncu nesnesinde, Pufo cocugu, yol y = 0.
        private IEnumerator MakePlayer(float z = 0f)
        {
            GameObject p = Track(new GameObject("StumblePlayer"));
            p.transform.position = new Vector3(0f, 0f, z);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            p.AddComponent<CollisionDetection>();
            var pufo = new GameObject("Pufo");
            pufo.transform.SetParent(p.transform, false);
            pufo.AddComponent<PufoRig>();
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
        }

        private PufoRig Pufo => _player.player.transform.Find("Pufo").GetComponent<PufoRig>();
        private Vector3 Pos => _player.player.transform.position;

        private GameObject Place(ObstacleKind kind, float x, float z, int id, float length = 0f)
        {
            GameObject go = Track(ObstacleFactory.Create(kind, 0));
            go.transform.position = new Vector3(x, 0f, z);
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            info.Id = id;
            info.ZStart = z;
            info.Lane = Mathf.RoundToInt(x / WorldLayout.LaneSpacing) + 1;
            info.ToLane = info.Lane;
            info.ZEnd = z + (length > 0f ? length : go.GetComponent<BoxCollider>().size.z);
            if (length > 0f) ObstacleFactory.SetLength(go, length);
            Physics.SyncTransforms();
            return go;
        }

        // Gokten dusen nesne, yere inmis gibi: kutu acik, etiket Obstacle.
        private GameObject PlaceDrop(float x, float z)
        {
            DropHazard h = DropHazard.CreateSlot(null);
            Track(h.gameObject);
            h.transform.position = new Vector3(x, 0f, z);
            h.ZStart = z;
            h.ZEnd = z + DropHazard.BoxDepth;
            h.Box.enabled = true;
            h.gameObject.SetActive(true);
            Physics.SyncTransforms();
            return h.gameObject;
        }

        private IEnumerator RunUntil(System.Func<bool> done, float seconds)
        {
            int n = Mathf.CeilToInt(seconds / Time.captureDeltaTime);
            for (int i = 0; i < n && !done(); i++) yield return null;
        }

        private IEnumerator ResetRig()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            _collided = _caught = _stumbles = _recovered = _shieldBlocks = _gapFalls = 0;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            yield return null;
        }

        // Yan surtme: orta seritten sola, sol seritteki uzun engelin YANINA serit degistir (z ortusurken).
        private IEnumerator SideScrape(float blockZ)
        {
            Place(ObstacleKind.Block, -4f, blockZ, 9101);
            yield return RunUntil(() => Pos.z > blockZ - 0.3f, 4f);
            InputManager.Inject(InputCommand.LaneLeft);
            yield return RunUntil(() => _stumbles > 0 || _collided > 0, 1f);
        }

        // ---------------------------------------------------------------- tablo

        [UnityTest]
        public IEnumerator SideScrape_Stumbles_RunContinues_BackToSourceLane()
        {
            yield return MakePlayer();
            yield return SideScrape(14f);
            Assert.AreEqual(1, _stumbles, "yan surtme = sersemleme");
            Assert.AreEqual(0, _collided, "olum yok");
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "kosu surer");
            Assert.IsTrue(_player.Stumble.IsRecovering);
            Assert.AreEqual(1, _player.LaneTarget, "kaynak serit (orta) yayla");
            yield return RunUntil(() => false, 0.6f);
            Assert.AreEqual(0f, Pos.x, 0.05f, "orta seride dondu");
            Assert.Less(_player.Stumble.SpeedFactor, 1.001f);
        }

        [UnityTest]
        public IEnumerator FrontCrash_OverlapAtLeast0_6_GameOver()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 0f, 10f, 9102);
            yield return RunUntil(() => _collided > 0 || _stumbles > 0, 2f);
            Assert.AreEqual(1, _collided, "on yuz carpmasi = olum");
            Assert.AreEqual(0, _stumbles);
            Assert.AreEqual(0, _caught, "neden Crash (Caught degil)");
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState);
        }

        [UnityTest]
        public IEnumerator CornerGraze_OverlapBelow0_6_Stumbles()
        {
            yield return MakePlayer();
            // Engel merkezi x = 2,05: ov = (1,7 + 0,5) - 2,05 = 0,15 < 0,6 (onden ama kose).
            Place(ObstacleKind.Block, 2.05f, 10f, 9103);
            yield return RunUntil(() => _collided > 0 || _stumbles > 0, 2f);
            Assert.AreEqual(1, _stumbles, "kose siyirma = sersemleme");
            Assert.AreEqual(0, _collided);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        }

        [UnityTest]
        public IEnumerator Drop_HeadOn_Stumbles_NeverKills()
        {
            yield return MakePlayer();
            PlaceDrop(0f, 10f);
            yield return RunUntil(() => _collided > 0 || _stumbles > 0, 2f);
            Assert.AreEqual(1, _stumbles, "Drop = her zaman sersemleme");
            Assert.AreEqual(0, _collided);
        }

        [UnityTest]
        public IEnumerator GapFall_Stumbles_CloudNetBounces()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Gap, 0f, 8f, 9104, 4f);
            yield return RunUntil(() => false, 4f);
            Assert.AreEqual(1, _gapFalls, "bulut agi bir kez");
            Assert.AreEqual(1, _stumbles, "Gap dususu = sersemleme");
            Assert.AreEqual(0, _collided);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            Assert.AreEqual(0f, Pos.y, 1e-3f, "yeniden yolda");
        }

        [UnityTest]
        public IEnumerator ShieldOn_NothingCounts_AllAbsorbed()
        {
            CollisionDetection.CheckInvincible = () => true;
            yield return MakePlayer();
            Place(ObstacleKind.Block, 0f, 10f, 9105);              // on
            Place(ObstacleKind.Block, 2.05f, 22f, 9106);           // kose
            PlaceDrop(0f, 34f);                                     // Drop
            Place(ObstacleKind.Gap, 0f, 46f, 9107, 4f);            // bosluk
            yield return RunUntil(() => Pos.z > 60f, 8f);
            Assert.Greater(Pos.z, 60f);
            Assert.AreEqual(0, _stumbles, "Shield: sersemleme sayilmaz");
            Assert.AreEqual(0, _collided);
            Assert.AreEqual(0, _player.Stumble.StumbleCount);
            Assert.IsFalse(_player.Stumble.IsRecovering);
            Assert.AreEqual(1, _gapFalls);
            Assert.GreaterOrEqual(_shieldBlocks, 4, "her temas ShieldBlocked");
        }

        // ---------------------------------------------------------------- ikinci sans

        [UnityTest]
        public IEnumerator Recovery_TenSecondsClean_SecondChanceBack()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 2.05f, 10f, 9108);
            yield return RunUntil(() => _stumbles > 0, 2f);
            Assert.AreEqual(1, _stumbles);
            int frames = 0;
            while (_recovered == 0 && frames < 12 * 60) { frames++; yield return null; }
            float seconds = frames * Dt;
            Debug.Log("[TG] toparlanma " + seconds.ToString("0.000") + " sn");
            Assert.AreEqual(1, _recovered, "toparlandi");
            Assert.AreEqual(ChaseTuning.RecoverySeconds, seconds, 3f * Dt, "10 sn temiz kosu");
            Assert.IsFalse(_player.Stumble.IsRecovering);

            // Ikinci hak geri geldi: yeni sersemleme yine uyari.
            Place(ObstacleKind.Block, 2.05f, Pos.z + 8f, 9109);
            yield return RunUntil(() => _stumbles > 1 || _collided > 0, 2f);
            Assert.AreEqual(2, _stumbles);
            Assert.AreEqual(0, _caught);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        }

        [UnityTest]
        public IEnumerator SecondStumble_WhileRecovering_Caught_GameOver()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 2.05f, 10f, 9110);
            yield return RunUntil(() => _stumbles > 0, 2f);
            Assert.AreEqual(1, _stumbles);
            // Dokunulmazlik (1,2 sn) bittikten sonra ikinci kose siyirma.
            Place(ObstacleKind.Block, 2.05f, Pos.z + 25f, 9111);
            yield return RunUntil(() => _caught > 0 || _collided > 0, 4f);
            Assert.AreEqual(1, _caught, "Grumbo yakaladi");
            Assert.AreEqual(1, _collided, "Game over");
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState);
        }

        [UnityTest]
        public IEnumerator Restart_AfterCaught_StateIsZero()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 2.05f, 10f, 9112);
            yield return RunUntil(() => _stumbles > 0, 2f);
            Place(ObstacleKind.Block, 2.05f, Pos.z + 25f, 9113);
            yield return RunUntil(() => _caught > 0, 4f);
            Assert.AreEqual(1, _caught);

            GameLogic.RestartRun();
            yield return null;
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            Assert.IsFalse(_player.Stumble.IsRecovering);
            Assert.IsFalse(_player.Stumble.IsInvulnerable);
            Assert.AreEqual(0, _player.Stumble.StumbleCount);
            Assert.AreEqual(1f, _player.Stumble.SpeedFactor);
        }

        [UnityTest]
        public IEnumerator Invulnerable_SameObstacleDoesNotCountTwice()
        {
            yield return MakePlayer();
            // Kose siyirma, hemen ardindan (0,6 sn icinde) ikinci kose: dokunulmazlik yutar.
            Place(ObstacleKind.Block, 2.05f, 10f, 9114);
            Place(ObstacleKind.Block, -2.05f, 15f, 9115);
            yield return RunUntil(() => Pos.z > 18f, 3f);
            Assert.AreEqual(1, _stumbles);
            Assert.AreEqual(0, _caught);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        }

        // ---------------------------------------------------------------- kare hizi

        [UnityTest]
        public IEnumerator FrameRateIndependent_30_60_144_240Hz_SameOutcomes()
        {
            var report = new List<string>();
            foreach (int hz in new[] { 30, 60, 144, 240 })
            {
                Time.captureDeltaTime = 1f / hz;

                yield return MakePlayer();
                Place(ObstacleKind.Block, 0f, 10f, 9200);
                yield return RunUntil(() => _collided > 0 || _stumbles > 0, 2f);
                string front = (_collided == 1 && _stumbles == 0) ? "Crash" : ("?" + _collided + "/" + _stumbles);
                yield return ResetRig();

                yield return MakePlayer();
                Place(ObstacleKind.Block, 2.05f, 10f, 9201);
                yield return RunUntil(() => _collided > 0 || _stumbles > 0, 2f);
                string corner = (_collided == 0 && _stumbles == 1) ? "Stumble" : ("?" + _collided + "/" + _stumbles);
                yield return ResetRig();

                yield return MakePlayer();
                yield return SideScrape(14f);
                string side = (_collided == 0 && _stumbles == 1) ? "Stumble" : ("?" + _collided + "/" + _stumbles);
                yield return ResetRig();

                report.Add(hz + " Hz: on " + front + ", kose " + corner + ", yan " + side);
                Assert.AreEqual("Crash", front, report[report.Count - 1]);
                Assert.AreEqual("Stumble", corner, report[report.Count - 1]);
                Assert.AreEqual("Stumble", side, report[report.Count - 1]);
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TG] kare hizi:\n" + string.Join("\n", report));
        }

        // ---------------------------------------------------------------- sendeleme gorunumu

        [UnityTest]
        public IEnumerator Stagger_Wobbles_ReducedMotion_SinglePose()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 2.05f, 10f, 9300);
            float peak = 0f;
            int sign = 0, flips = 0;
            for (int f = 0; f < 120; f++)
            {
                yield return null;
                float x = Pufo.StaggerOffset;
                peak = Mathf.Max(peak, Mathf.Abs(x));
                int s = x > 1e-3f ? 1 : (x < -1e-3f ? -1 : 0);
                if (s != 0 && sign != 0 && s != sign) flips++;
                if (s != 0) sign = s;
            }
            Assert.AreEqual(1, _stumbles);
            Assert.Greater(peak, 0.1f, "govde yana savrulur");
            Assert.GreaterOrEqual(flips, 1, "yalpa: karsi yana salinim (LightBouncy)");
            Assert.AreEqual(0f, Pufo.StaggerOffset, 0.01f, "2 sn'de oturur");
            yield return ResetRig();

            MotionSettings.Set(true, persist: false);
            yield return MakePlayer();
            Pufo.ReducedMotion = true;
            Place(ObstacleKind.Block, 2.05f, 10f, 9301);
            float rmPeak = 0f;
            for (int f = 0; f < 90; f++) { yield return null; rmPeak = Mathf.Max(rmPeak, Mathf.Abs(Pufo.StaggerOffset)); }
            Assert.AreEqual(1, _stumbles, "kural ayni");
            Assert.AreEqual(0f, rmPeak, 1e-6f, "hareketi azalt: yalpa yok (tek poz)");
        }

        // Dokunulmazlik konturu: CoinLight'a dogru tek yumusak dalga, ~0,8 Hz, parlaklik degisimi <= %15; azaltta sabit ton.
        [UnityTest]
        public IEnumerator InvulnerableOutline_SoftWave_0_8Hz_AtMost15Percent_ReducedSteady()
        {
            yield return MakePlayer();
            Place(ObstacleKind.Block, 2.05f, 10f, 9310);
            yield return RunUntil(() => _stumbles > 0, 2f);
            Assert.AreEqual(1, _stumbles);
            float l0 = PufoRig.Luminance(Palette.Ink);
            float min = 1f, max = 0f, tMax = 0f, t = 0f;
            float prev = PufoRig.Luminance(Pufo.OutlineColor);
            float steepest = 0f;
            for (int f = 0; f < 100; f++)
            {
                yield return null;
                t += Dt;
                float l = PufoRig.Luminance(Pufo.OutlineColor);
                if (l > max) { max = l; tMax = t; }
                min = Mathf.Min(min, l);
                steepest = Mathf.Max(steepest, Mathf.Abs(l - prev) / Dt);
                prev = l;
            }
            float freq = 1f / (2f * tMax);
            Debug.Log("[TG] kontur dalgasi: luminans " + l0.ToString("0.000") + " -> tepe " + max.ToString("0.000") + " (" + tMax.ToString("0.000")
                      + " sn, f ~ " + freq.ToString("0.00") + " Hz), en dik degisim " + steepest.ToString("0.00") + "/sn");
            Assert.LessOrEqual(max - Mathf.Min(min, l0), InvulnerableGlow.GlowBrightnessAmplitude + 1e-3f, "parlaklik genligi <= %15");
            Assert.Greater(max - l0, 0.08f, "dalga gorunur");
            Assert.AreEqual(InvulnerableGlow.GlowFrequency, freq, 0.1f, "~0,8 Hz");
            Assert.Less(freq, 3f, "fotosensitivite: < 3 Hz");
            yield return RunUntil(() => false, 1.2f);
            Assert.AreEqual(l0, PufoRig.Luminance(Pufo.OutlineColor), 0.01f, "dokunulmazlik bitince Ink");
            yield return ResetRig();

            MotionSettings.Set(true, persist: false);
            yield return MakePlayer();
            Pufo.ReducedMotion = true;
            Place(ObstacleKind.Block, 2.05f, 10f, 9311);
            yield return RunUntil(() => _stumbles > 0, 2f);
            yield return null;
            float first = PufoRig.Luminance(Pufo.OutlineColor);
            float drift = 0f;
            for (int f = 0; f < 50; f++) { yield return null; drift = Mathf.Max(drift, Mathf.Abs(PufoRig.Luminance(Pufo.OutlineColor) - first)); }
            Assert.Greater(first - l0, 0.02f, "azaltta sabit hafif ton");
            Assert.Less(drift, 1e-4f, "azaltta dalga yok");
        }

        // Serit degisirken onden kose siyirma (ov < 0,6): oyuncu kaynak seride doner, blogun icinden gecmez (30/60 Hz tarama).
        [UnityTest]
        public IEnumerator LaneChangeFrontGraze_ReturnsToSourceLane_NotInsideBlock()
        {
            var contacts = new List<ContactInfo>();
            System.Action<ContactInfo> onContact = c => contacts.Add(c);
            PlayerEvents.ObstacleContact += onContact;
            int cases = 0;
            var report = new List<string>();
            foreach (int hz in new[] { 30, 60 })
            {
                for (float d = 0.5f; d <= 4.01f; d += 0.25f)
                {
                    Time.captureDeltaTime = 1f / hz;
                    contacts.Clear();
                    yield return MakePlayer();
                    PlayerEvents.ObstacleContact -= onContact;
                    PlayerEvents.ObstacleContact += onContact;
                    Place(ObstacleKind.Block, -4f, 20f, 9320);
                    bool commanded = false;
                    for (int f = 0; f < hz * 3 && contacts.Count == 0; f++)
                    {
                        if (!commanded && Pos.z + PlayerTuning.Radius >= 20f - d) { InputManager.Inject(InputCommand.LaneLeft); commanded = true; }
                        yield return null;
                    }
                    if (contacts.Count > 0 && _stumbles == 1)
                    {
                        ContactInfo c = contacts[0];
                        bool front = StrikeClassifier.EnteredFromFront(c.PrevPos.z, PlayerTuning.Radius, c.Box.min.z);
                        if (front)
                        {
                            cases++;
                            float worstInside = 0f, finalInside = 0f;
                            float contactOv = (c.Box.extents.x + PlayerTuning.Radius) - Mathf.Abs(c.Pos.x - c.Box.center.x);
                            for (int f = 0; f < hz / 2; f++)
                            {
                                yield return null;
                                Vector3 p = Pos;
                                float ov = (c.Box.extents.x + PlayerTuning.Radius) - Mathf.Abs(p.x - c.Box.center.x);
                                if (p.z - PlayerTuning.Radius < c.Box.max.z) worstInside = Mathf.Max(worstInside, ov);
                                finalInside = p.z - PlayerTuning.Radius < c.Box.max.z ? ov : Mathf.Min(0f, ov);
                            }
                            report.Add(hz + " Hz d " + d.ToString("0.00") + ": serit " + _player.LaneTarget + ", temas ov " + contactOv.ToString("0.00")
                                       + ", sonra en derin " + worstInside.ToString("0.00") + ", son " + finalInside.ToString("0.00"));
                            Assert.AreEqual(1, _player.LaneTarget, report[report.Count - 1]);
                            Assert.LessOrEqual(worstInside, Mathf.Max(contactOv, 0f) + 0.05f, "temastan sonra blogun daha icine girmez: " + report[report.Count - 1]);
                            Assert.LessOrEqual(finalInside, 0f, "sonunda engelin icinde degil: " + report[report.Count - 1]);
                        }
                    }
                    yield return ResetRig();
                }
            }
            PlayerEvents.ObstacleContact -= onContact;
            Time.captureDeltaTime = Dt;
            Debug.Log("[TG] serit degisiminde onden kose siyirma (" + cases + " durum):\n" + string.Join("\n", report));
            Assert.Greater(cases, 0, "onden kose siyirma durumu olusmali");
        }

        [UnityTest]
        public IEnumerator Grumbo_ReducedMotion_DoesNotBob_ApproachStillVisible()
        {
            yield return MakePlayer();
            var host = Track(new GameObject("ChaserHost"));
            ChaserDirector d = ChaserDirector.Install(host, _player, null);
            d.ReducedMotion = true;
            Place(ObstacleKind.Block, 2.05f, 10f, 9400);
            yield return RunUntil(() => _stumbles > 0, 2f);
            float maxBob = 0f;
            var drop0 = new List<float>();
            for (int f = 0; f < 60; f++)
            {
                yield return null;
                maxBob = Mathf.Max(maxBob, Mathf.Abs(d.BodyBob));
                drop0.Add(d.Rig.Drops[0].localPosition.y);
            }
            Assert.IsTrue(d.IsGrumboVisible, "yaklasma gorunur");
            Assert.Greater(d.Closeness01, 0.8f);
            Assert.AreEqual(0f, maxBob, 1e-6f, "govde salinmaz");
            foreach (float y in drop0) Assert.AreEqual(drop0[0], y, 1e-6f, "damlalar asili, sabit");

            d.ReducedMotion = false;
            float bob = 0f;
            for (int f = 0; f < 60; f++) { yield return null; bob = Mathf.Max(bob, Mathf.Abs(d.BodyBob)); }
            Assert.Greater(bob, 1e-3f, "pozitif kontrol: normalde suzulur");
        }
    }
}
