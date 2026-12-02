using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Engel cesitliligi PlayMode (sahnesiz; nesneler kodla, kare 1/60 sabit): SpringPad/Ramp tepe ve havada kalma, BoostPad durtusu
    /// ve yayla donus (v &gt; 20'de hiz yok), Gap dususu (GapFall bir kez, ayni seritte geri firlama), ObstacleContact
    /// verisi, MovingBlock/SwingBar hareketi yalniz oyuncu uzakligina bagli (sabit uzaklik), degisken parca akisi
    /// (bosluksuz/cakismasiz, &lt;= 400 aktif nesne), kararli kosuda GC.
    /// </summary>
    public class ObstacleVarietyPlayTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _made = new List<GameObject>();
        private int _gapFalls, _jumps, _landed;
        private readonly List<ContactInfo> _contacts = new List<ContactInfo>();
        private System.Action _onGap, _onJump, _onLand;
        private System.Action<ContactInfo> _onContact;
        private System.Func<bool> _savedInvincible;

        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = Dt;
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _gapFalls = _jumps = _landed = 0;
            _contacts.Clear();
            _onGap = () => _gapFalls++;
            _onJump = () => _jumps++;
            _onLand = () => _landed++;
            _onContact = c => _contacts.Add(c);
            PlayerEvents.GapFall += _onGap;
            PlayerEvents.Jumped += _onJump;
            PlayerEvents.Landed += _onLand;
            PlayerEvents.ObstacleContact += _onContact;
            _savedInvincible = CollisionDetection.CheckInvincible;
            CollisionDetection.CheckInvincible = null;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            PlayerEvents.ClearAll();
            CollisionDetection.CheckInvincible = _savedInvincible;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }

        // Sahnedeki gibi: PlayerController ve CollisionDetection oyuncu nesnesinde, yol y = 0.
        private IEnumerator MakePlayer(float x, float z, bool collision = false)
        {
            GameObject p = Track(new GameObject("VarietyPlayer"));
            p.transform.position = new Vector3(x, 0f, z);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            if (collision) p.AddComponent<CollisionDetection>();
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
        }

        private PlayerController _player;

        private GameObject Place(ObstacleKind kind, int biome, float x, float z, int id, float length = 0f)
        {
            GameObject go = Track(ObstacleFactory.Create(kind, biome));
            go.transform.position = new Vector3(x, 0f, z);
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            info.Id = id;
            info.ZStart = z;
            info.Lane = Mathf.RoundToInt(x / WorldLayout.LaneSpacing) + 1;
            info.ToLane = info.Lane;
            float depth = length > 0f ? length : go.GetComponent<BoxCollider>().size.z;
            if (kind == ObstacleKind.SwingBar) depth = ChunkLibrary.LowDepth;
            info.ZEnd = z + depth;
            if (length > 0f) ObstacleFactory.SetLength(go, length);
            Physics.SyncTransforms();
            return go;
        }

        private float Y { get { return _player.player.transform.position.y; } }

        // ---------------------------------------------------------------- firlatma

        private IEnumerator MeasureLaunch(ObstacleKind kind, float apexTarget, float airTarget)
        {
            yield return MakePlayer(0f, 0f);
            Place(kind, kind == ObstacleKind.Ramp ? 2 : 1, 0f, 6f, 9001);
            int launchFrame = -1, landFrame = -1;
            float apex = 0f;
            for (int f = 0; f < 400; f++)
            {
                yield return null;
                if (launchFrame < 0 && _player._verticalVelocity > 5f) { launchFrame = f; _landed = 0; }
                apex = Mathf.Max(apex, Y);
                if (launchFrame >= 0 && _landed > 0) { landFrame = f; break; }
            }
            Assert.GreaterOrEqual(launchFrame, 0, kind + " firlatmadi");
            Assert.GreaterOrEqual(landFrame, 0, kind + " inmedi");
            float air = (landFrame - launchFrame) * Dt;
            Debug.Log("[TD] " + kind + " tepe " + apex.ToString("0.000") + " m (hedef " + apexTarget + "), havada " + air.ToString("0.000")
                      + " sn (hedef " + airTarget + ")");
            Assert.AreEqual(apexTarget, apex, 0.1f, kind + " tepe");
            Assert.AreEqual(airTarget, air, airTarget * 0.1f, kind + " havada kalma");
        }

        [UnityTest]
        public IEnumerator SpringPad_Launches_Apex4m_Air1_81s()
        {
            yield return MeasureLaunch(ObstacleKind.SpringPad, 4.0f, 1.81f);
            Assert.IsFalse(_player.IsGliding);
        }

        [UnityTest]
        public IEnumerator Ramp_Launches_Apex3m_Air1_56s()
        {
            yield return MeasureLaunch(ObstacleKind.Ramp, 3.0f, 1.56f);
        }

        [UnityTest]
        public IEnumerator SpringPad_GlideIsOff_DuringLaunchFlight()
        {
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.SpringPad, 1, 0f, 6f, 9002);
            InputManager.InjectJumpHeld(true);
            bool glided = false;
            for (int f = 0; f < 200; f++)
            {
                yield return null;
                glided |= _player.IsGliding;
            }
            InputManager.InjectJumpHeld(false);
            Assert.IsFalse(glided, "firlatma ucusunda suzulme kapali (hava penceresi kesin)");
        }

        // ---------------------------------------------------------------- BoostPad

        // Tasarim karari: carpan plakadan sonra coin koridoru boyunca (ZStart + 1,3 v 1,5) 1,3'te TUTULUR
        // (mesafeye bagli), sonra SoftSlowHeavy yayiyla 1'e doner.
        [UnityTest]
        public IEnumerator BoostPad_HoldsTimes1_3_AlongCorridor_ThenSpringsBackToOne()
        {
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.BoostPad, 4, 0f, 6f, 9003);
            float v = _player.forwardSpeed;
            float corridorEnd = 6f + PlayerTuning.BoostFactor * v * PassabilityTuning.BoostCorridorSeconds;
            var mul = new List<float>();
            var ratio = new List<float>();
            var curve = new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
            var zs = new List<float>();
            float heldMeters = 0f, lastZ = 0f;
            for (int f = 0; f < 360; f++)
            {
                yield return null;
                float z = _player.player.transform.position.z;
                mul.Add(_player.SpeedMultiplier);
                ratio.Add(_player.forwardSpeed / curve.Speed(_player.RunSeconds));
                zs.Add(z);
                if (_player.SpeedMultiplier >= 1.3f * 0.95f) heldMeters += z - lastZ;
                lastZ = z;
            }
            int release = -1;
            for (int i = 0; i < zs.Count; i++)
            {
                if (zs[i] > 6.5f && zs[i] < corridorEnd - 0.5f)
                {
                    Assert.AreEqual(1.3f, mul[i], 1.3f * 0.05f, "koridorda x1,3 (z " + zs[i].ToString("0.0") + ")");
                    Assert.AreEqual(1.3f, ratio[i], 1.3f * 0.05f, "koridorda forwardSpeed / egri hizi (z " + zs[i].ToString("0.0") + ")");
                }
                if (release < 0 && zs[i] >= corridorEnd) release = i;
            }
            Assert.GreaterOrEqual(release, 0);
            Debug.Log("[TD] BoostPad koridor " + (corridorEnd - 6f).ToString("0.0") + " m, x1,3'te gecilen " + heldMeters.ToString("0.0")
                      + " m, birakistan 2 sn sonra " + mul[Mathf.Min(mul.Count - 1, release + 120)].ToString("0.0000"));
            Assert.GreaterOrEqual(heldMeters, (corridorEnd - 6f) * 0.9f, "coin koridoru x1,3 hizla gecilir");
            for (int i = release + 1; i < mul.Count; i++)
            {
                Assert.LessOrEqual(mul[i], mul[i - 1] + 1e-4f, "yayla duzgun donus");
                Assert.GreaterOrEqual(mul[i], 0.995f);
            }
            Assert.AreEqual(1f, mul[Mathf.Min(mul.Count - 1, release + 120)], 0.005f, "birakistan 2 sn icinde 1'e doner");
        }

        [UnityTest]
        public IEnumerator BoostPad_AboveTwentyMetersPerSecond_GivesNoSpeed()
        {
            yield return MakePlayer(0f, 0f);
            _player.DebugSetRunSeconds(200f);
            Assert.Greater(_player.forwardSpeed, PlayerTuning.BoostMaxSpeed);
            GameObject pad = Place(ObstacleKind.BoostPad, 4, 0f, 10f, 9004);
            float maxMul = 0f;
            bool passed = false;
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                maxMul = Mathf.Max(maxMul, _player.SpeedMultiplier);
                passed |= _player.player.transform.position.z > pad.transform.position.z + 2f;
            }
            Assert.IsTrue(passed, "plaka gecildi");
            Assert.AreEqual(1f, maxMul, 1e-4f, "v > 20: yalniz coin, hiz yok");
        }

        // ---------------------------------------------------------------- Gap

        [UnityTest]
        public IEnumerator Gap_FallsIn_GapFallOnce_BouncesBackInSameLane()
        {
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.Gap, 1, 0f, 8f, 9005, 4f);
            float minY = 0f, fallZ = float.NaN;
            for (int f = 0; f < 240; f++)
            {
                yield return null;
                minY = Mathf.Min(minY, Y);
                if (_gapFalls == 1 && float.IsNaN(fallZ)) fallZ = _player.player.transform.position.z;
            }
            Vector3 end = _player.player.transform.position;
            Debug.Log("[TD] Gap: GapFall " + _gapFalls + " kez, z " + fallZ.ToString("0.00") + ", en dusuk y " + minY.ToString("0.000") + ", son " + end);
            Assert.AreEqual(1, _gapFalls, "GapFall bir kez");
            Assert.That(fallZ, Is.InRange(8f, 12.5f), "delikte dustu");
            Assert.GreaterOrEqual(minY, PlayerTuning.GapFallY - 0.15f, "esikte geri firlar (bulut agi)");
            Assert.Less(minY, -0.25f, "gercekten delige dustu");
            Assert.AreEqual(0f, end.y, 1e-3f, "yeniden yolda");
            Assert.AreEqual(0f, end.x, 1e-3f, "ayni serit");
            Assert.Greater(end.z, 14f);
        }

        [UnityTest]
        public IEnumerator Gap_BesideInOtherLane_NoFall_AndJumpOverClears()
        {
            // Oyuncu orta seritte, bosluk sol seritte (x -4).
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.Gap, 1, -4f, 8f, 9006, 5f);
            for (int f = 0; f < 120; f++) yield return null;
            Assert.AreEqual(0, _gapFalls, "komsu seritte dusus yok");
            Assert.AreEqual(0f, Y, 1e-3f);

            // Ayni seritte zamaninda ziplayan oyuncu dusmez.
            Object.Destroy(_player.gameObject);
            yield return null;
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.Gap, 1, 0f, 30f, 9007, 5f);
            bool jumped = false;
            for (int f = 0; f < 240; f++)
            {
                float pz = _player.player.transform.position.z;
                float takeoff = (_player.forwardSpeed * PassabilityTuning.JumpAirTime - 5f) * 0.5f;
                if (!jumped && 30f - pz <= takeoff) { InputManager.Inject(InputCommand.Jump); jumped = true; }
                yield return null;
            }
            Assert.IsTrue(jumped);
            Assert.AreEqual(0, _gapFalls, "ziplayarak gecildi");
        }

        // ---------------------------------------------------------------- temas olayi

        [UnityTest]
        public IEnumerator Block_Contact_RaisesObstacleContactWithPrevPosAndBox_AndStillKills()
        {
            int collided = 0;
            System.Action onCollided = () => collided++;
            CollisionDetection.Collided += onCollided;
            try
            {
                yield return MakePlayer(0f, 0f, collision: true);
                Place(ObstacleKind.Block, 3, 0f, 8f, 9008);
                for (int f = 0; f < 90 && collided == 0; f++) yield return null;
            }
            finally
            {
                CollisionDetection.Collided -= onCollided;
            }
            Assert.AreEqual(1, collided, "mevcut davranis: carpma = olum");
            Assert.AreEqual(1, _contacts.Count, "ObstacleContact bir kez");
            ContactInfo c = _contacts[0];
            Debug.Log("[TD] temas: prevPos " + c.PrevPos.ToString("F3") + " pos " + c.Pos.ToString("F3") + " kutu " + c.Box.min.ToString("F3") + " - " + c.Box.max.ToString("F3"));
            Assert.AreEqual(ObstacleKind.Block, c.Kind);
            Assert.AreEqual(9008, c.ObstacleId);
            Assert.AreEqual(8f, c.Box.min.z, 1e-3f);
            Assert.AreEqual(new Vector3(3.4f, 2.5f, 1.6f).ToString(), c.Box.size.ToString());
            Assert.Less(c.PrevPos.z, c.Pos.z, "onceki konum geride");
            Assert.IsTrue(StrikeClassifier.EnteredFromFront(c.PrevPos.z, PlayerTuning.Radius, c.Box.min.z), "onden girdi");
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(c.ToStrikeInput(PlayerTuning.Radius, false)), "Sersemleme girdisi: on carpma");
        }

        // ---------------------------------------------------------------- uzakliga bagli hareket (akista)

        private WorldStreamer MakeStreamer(Transform player, int zone, int seed)
        {
            GameObject go = Track(new GameObject("VarietyWorld"));
            WorldStreamer s = go.AddComponent<WorldStreamer>();
            s.BeginOnStart = false;
            s.Player = player;
            s.ForceZone = zone;
            s.PowerUpsEnabled = false;
            s.Begin(seed);
            return s;
        }

        private static MovingBlockMotion FirstMover(WorldStreamer s)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                if (c.Movers.Count > 0) return c.Movers[0];
            return null;
        }

        private static SwingBarMotion FirstSwing(WorldStreamer s)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                if (c.Swings.Count > 0) return c.Swings[0];
            return null;
        }

        // Oyuncuyu (cipla transform) adim adim uzakliga getirir; son adim tam hedefe.
        private static IEnumerator Approach(Transform player, float targetZ, float step)
        {
            while (player.position.z + step < targetZ)
            {
                player.position += new Vector3(0f, 0f, step);
                yield return null;
            }
            player.position = new Vector3(player.position.x, 0f, targetZ);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MovingBlock_SameDistanceSamePose_IndependentOfTimeAndApproachSpeed()
        {
            Transform player = Track(new GameObject("BarePlayer")).transform;
            player.position = new Vector3(0f, 0f, 4f);
            WorldStreamer s = MakeStreamer(player, 3, 4242);
            MovingBlockMotion m = FirstMover(s);
            Assert.IsNotNull(m, "bolge 3 ogreticisi MovingBlock");
            float trig = m.TriggerDistance;
            Assert.GreaterOrEqual(trig, PassabilityRules.RequiredTriggerDistance(s.CurrentSpeed) - 1e-3f, "d_trig >= v (0,45 + 0,35) + 2");
            float z0 = m.WorldZ;

            // Yavas yaklasma (0,15 m/kare)
            yield return Approach(player, z0 - trig - 2f, 3f);
            yield return Approach(player, z0 - (trig - 4f), 0.15f);
            float xSlow = m.transform.position.x;

            // Ayni uzaklikta 90 kare bekle: zaman akar, konum degismez.
            for (int i = 0; i < 90; i++) yield return null;
            Assert.AreEqual(xSlow, m.transform.position.x, 1e-4f, "sabit uzaklik: zamanla kaymaz");

            // Hareketin ORTASINDA (tetikten 0,5 m sonra) bekle: konum kapali cozumle ayni ve zamanla degismez.
            player.position = new Vector3(0f, 0f, 4f);
            s.Begin(4242);
            m = FirstMover(s);
            yield return Approach(player, z0 - (trig - 0.5f), 0.4f);
            float duds;
            float expected = m.ToX + (m.FromX - m.ToX) * MovingBlockMotion.Remaining(trig - 0.5f, trig, out duds);
            Assert.Greater(Mathf.Abs(expected - m.FromX), 0.05f, "hareket ortasi");
            Assert.Greater(Mathf.Abs(expected - m.ToX), 0.05f, "hareket ortasi");
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                Assert.AreEqual(expected, m.transform.position.x, 1e-4f, "hareket ortasinda sabit uzaklik (kare " + i + ")");
            }

            // Bastan, hizli yaklasma (1,1 m/kare) ayni uzakliga: ayni konum.
            player.position = new Vector3(0f, 0f, 4f);
            s.Begin(4242);
            m = FirstMover(s);
            yield return Approach(player, z0 - (trig - 4f), 1.1f);
            float xFast = m.transform.position.x;
            Debug.Log("[TD] MovingBlock d=trig-4: yavas " + xSlow.ToString("0.0000") + " hizli " + xFast.ToString("0.0000"));
            Assert.AreEqual(xSlow, xFast, 1e-4f, "ayni uzaklik = ayni konum");
            Assert.That(xSlow, Is.Not.EqualTo(m.FromX).Within(0.05f), "tetikten sonra hareket basladi");
        }

        [UnityTest]
        public IEnumerator SwingBar_SameDistanceSamePose_IndependentOfTime()
        {
            Transform player = Track(new GameObject("BarePlayer")).transform;
            player.position = new Vector3(0f, 0f, 4f);
            WorldStreamer s = MakeStreamer(player, 4, 777);
            SwingBarMotion sw = FirstSwing(s);
            Assert.IsNotNull(sw, "bolge 4 ogreticisi SwingBar");
            float z0 = sw.WorldZ, trig = sw.TriggerDistance;
            foreach (float d in new[] { trig + 9f, trig - 2f })
            {
                yield return Approach(player, z0 - d, 0.3f);
                Quaternion r = sw.Pivot.localRotation;
                float y = sw.BarY;
                for (int i = 0; i < 60; i++) yield return null;
                Assert.AreEqual(0f, Quaternion.Angle(r, sw.Pivot.localRotation), 1e-3f, "d " + d + ": aci zamanla degismez");
                Assert.AreEqual(y, sw.BarY, 1e-4f, "d " + d + ": yukseklik zamanla degismez");
            }
            Assert.IsTrue(sw.Locked);
        }

        // ---------------------------------------------------------------- ResetRig

        private IEnumerator ResetRig()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            _contacts.Clear();
            _gapFalls = 0;
            _landed = 0;
            InputManager.InjectJumpHeld(false);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            yield return null;
        }

        // Bulut agi firlattiktan 1-3 kare sonra egilme: dalis delikte verilmez; oyuncu sonsuza dusmez, yere iner.
        [UnityTest]
        public IEnumerator Gap_SlideRightAfterBounce_NeverFallsForever_LandsOnRoad()
        {
            for (int delay = 1; delay <= 3; delay++)
            {
                yield return MakePlayer(0f, 0f);
                Place(ObstacleKind.Gap, 1, 0f, 8f, 9100 + delay, 5f);
                for (int f = 0; f < 120 && _gapFalls == 0; f++) yield return null;
                Assert.AreEqual(1, _gapFalls, "dustu");
                for (int i = 0; i < delay; i++) yield return null;
                InputManager.Inject(InputCommand.Slide);
                float minY = 0f;
                for (int i = 0; i < 600; i++)
                {
                    yield return null;
                    minY = Mathf.Min(minY, Y);
                }
                Debug.Log("[TD] Gap + egilme (" + delay + " kare): en dusuk y " + minY.ToString("0.00") + ", GapFall " + _gapFalls + ", son y " + Y.ToString("0.00"));
                Assert.GreaterOrEqual(minY, -1f, "gecikme " + delay + ": sonsuz dusus yok");
                Assert.AreEqual(0f, Y, 1e-3f, "gecikme " + delay + ": yerde");
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
                yield return ResetRig();
            }
        }

        // Uzak kenara 0,3-0,6 m kala inen oyuncu dusmez (algilayici her uctan kisaltildi).
        [UnityTest]
        public IEnumerator Gap_LandingNearFarEdge_DoesNotFall()
        {
            // y 1'den serbest dusus 0,4515 sn: inis z = baslangic + 12 x 0,4515. Uzak kenar 14; hedef inis ~13,6.
            GameObject p = Track(new GameObject("EdgePlayer"));
            p.transform.position = new Vector3(0f, 1f, 13.18f - 12f * 0.4515f);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            _player = pc;
            Place(ObstacleKind.Gap, 1, 0f, 10f, 9110, 4f);
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
            _landed = 0;
            float landZ = float.NaN;
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                if (float.IsNaN(landZ) && _landed > 0) landZ = p.transform.position.z;
            }
            Debug.Log("[TD] kenar inisi z " + landZ.ToString("0.00") + " (uzak kenar 14), GapFall " + _gapFalls);
            Assert.That(landZ, Is.InRange(13.35f, 13.75f), "inis uzak kenara 0,25-0,65 m kala");
            Assert.AreEqual(0, _gapFalls, "kenara inen oyuncu dusmez");
            Assert.AreEqual(0f, Y, 1e-3f);
        }

        // Duz on carpma her kare hizinda ve hizda Crash (prevPos gecmisi mesafe tabanli).
        [UnityTest]
        public IEnumerator Block_FrontCrash_IsCrash_AtAllFrameRatesAndSpeeds()
        {
            var report = new List<string>();
            foreach (int hz in new[] { 30, 60, 120, 144, 240 })
            {
                foreach (float runSeconds in new[] { 0f, 400f })
                {
                    Time.captureDeltaTime = 1f / hz;
                    yield return MakePlayer(0f, 0f);
                    _player.DebugSetRunSeconds(runSeconds);
                    Place(ObstacleKind.Block, 0, 0f, 8f, 9200);
                    for (int f = 0; f < hz * 2 && _contacts.Count == 0; f++) yield return null;
                    Assert.AreEqual(1, _contacts.Count, hz + " Hz temas");
                    ContactInfo c = _contacts[0];
                    StrikeResult r = StrikeClassifier.Classify(c.ToStrikeInput(PlayerTuning.Radius, false));
                    report.Add(hz + " Hz " + _player.forwardSpeed.ToString("0") + " m/sn: prevZ+r-zMin " + (c.PrevPos.z + PlayerTuning.Radius - c.Box.min.z).ToString("0.000")
                               + " pos-zMin " + (c.Pos.z - c.Box.min.z).ToString("0.00") + " -> " + r);
                    Assert.AreEqual(StrikeResult.Crash, r, report[report.Count - 1]);
                    yield return ResetRig();
                }
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TD] on carpma:\n" + string.Join("\n", report));
        }

        // Serit degisirken kose siyirma: siniflandirma, kare ornekleriyle hesaplanan gercek giris anina gore.
        [UnityTest]
        public IEnumerator LaneChangeCornerGraze_ClassifiedFromEntryPose_MatchesGroundTruth()
        {
            int stumbleCases = 0, checkedCases = 0;
            var report = new List<string>();
            foreach (int hz in new[] { 60, 120 })
            {
                for (float d = 0.5f; d <= 6.01f; d += 0.25f)
                {
                    Time.captureDeltaTime = 1f / hz;
                    yield return MakePlayer(0f, 0f);
                    Place(ObstacleKind.Block, 0, -4f, 20f, 9300);
                    var samples = new List<Vector3>();
                    bool commanded = false;
                    for (int f = 0; f < hz * 3 && _contacts.Count == 0; f++)
                    {
                        Vector3 pp = _player.player.transform.position;
                        samples.Add(pp);
                        if (!commanded && pp.z + PlayerTuning.Radius >= 20f - d) { InputManager.Inject(InputCommand.LaneLeft); commanded = true; }
                        yield return null;
                    }
                    if (_contacts.Count > 0)
                    {
                        samples.Add(_player.player.transform.position);
                        ContactInfo c = _contacts[0];
                        StrikeResult got = StrikeClassifier.Classify(c.ToStrikeInput(PlayerTuning.Radius, false));
                        bool front;
                        StrikeResult truth = GroundTruth(samples, c.Box, out front);
                        checkedCases++;
                        if (truth == StrikeResult.Stumble && front) stumbleCases++;
                        report.Add(hz + " Hz d " + d.ToString("0.00") + ": gercek " + truth + (front ? " (onden)" : " (yandan)") + ", olay " + got
                                   + " (giris x " + c.EntryPos.x.ToString("0.00") + ", gec x " + c.Pos.x.ToString("0.00") + ")");
                        Assert.AreEqual(truth, got, report[report.Count - 1]);
                    }
                    yield return ResetRig();
                }
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TD] kose siyirma (" + checkedCases + " temas, onden kose siyirma " + stumbleCases + "):\n" + string.Join("\n", report));
            Assert.Greater(stumbleCases, 0, "onden kose siyirma (ov < 0,6) durumu olusmali");
        }

        // Kare orneklerinden: kutuya degen ilk ornek ile onceki arasinda ikiye bolme -> giris noktasi; siniflandir.
        private static StrikeResult GroundTruth(List<Vector3> s, Bounds box, out bool front)
        {
            int i = 1;
            while (i < s.Count - 1 && !TouchesBox(s[i], box)) i++;
            Vector3 a = s[i - 1], b = s[i];
            for (int k = 0; k < 30; k++)
            {
                Vector3 m = (a + b) * 0.5f;
                if (TouchesBox(m, box)) b = m; else a = m;
            }
            front = StrikeClassifier.EnteredFromFront(a.z, PlayerTuning.Radius, box.min.z);
            var input = new StrikeInput
            {
                PrevZ = a.z, PlayerX = b.x, PlayerY = b.y, Radius = PlayerTuning.Radius,
                BoxZMin = box.min.z, BoxCenterX = box.center.x, BoxHalfWidth = box.extents.x, Kind = ObstacleKind.Block
            };
            return StrikeClassifier.Classify(input);
        }

        private static bool TouchesBox(Vector3 feet, Bounds box)
        {
            float r = PlayerTuning.Radius;
            return Mathf.Abs(feet.x - box.center.x) < box.extents.x + r && feet.z + r > box.min.z && feet.z - r < box.max.z
                   && feet.y < box.max.y && feet.y + PlayerTuning.StandHeight > box.min.y;
        }

        // Firlatma yastik/rampa UCUNDA (merkez z >= ZEnd - r); CoinPath yayi oyuncunun gercek yorungesine +-0,5 m.
        [UnityTest]
        public IEnumerator Launch_AtPadEnd_CoinArcMatchesTrajectory()
        {
            foreach (ObstacleKind kind in new[] { ObstacleKind.SpringPad, ObstacleKind.Ramp })
            {
                yield return MakePlayer(0f, 0f);
                const float padZ = 10f;
                GameObject pad = Place(kind, 2, 0f, padZ, 9400);
                ObstacleInfo info = pad.GetComponent<ObstacleInfo>();
                float speed = _player.forwardSpeed;
                var traj = new List<Vector2>();
                float launchZ = float.NaN;
                float prevZ = 0f;
                for (int f = 0; f < 200; f++)
                {
                    yield return null;
                    Vector3 pp = _player.player.transform.position;
                    if (float.IsNaN(launchZ) && _player._verticalVelocity > 5f) launchZ = prevZ;
                    prevZ = pp.z;
                    traj.Add(new Vector2(pp.z, pp.y));
                }
                Assert.IsFalse(float.IsNaN(launchZ), kind + " firlatmadi");
                Assert.GreaterOrEqual(launchZ, info.ZEnd - PlayerTuning.Radius - 1e-3f, kind + ": firlatma ucta");

                float depth = info.ZEnd - info.ZStart;
                var obstacle = new ChunkObstacle(1, 0f, depth, kind, 1, kind, 0f, ObstacleFlags.AirLaunch);
                var meta = new ChunkMeta("T", PassabilityTuning.SetPieceLengthShort, new[] { obstacle }, 0, 2, 1, null, "T", CoinRecipe.Arc);
                List<CoinSpot> coins = CoinPath.Build(meta, 1, speed, 1);
                float worst = 0f;
                int arc = 0;
                foreach (CoinSpot c in coins)
                {
                    if (c.Y < ChunkDecor.CoinY + 0.05f) continue;
                    float py = Interp(traj, padZ + c.Z) + ChunkDecor.CoinY; // coin yuksekligi tabani = ayak + 1
                    worst = Mathf.Max(worst, Mathf.Abs(py - c.Y));
                    arc++;
                }
                Debug.Log("[TD] " + kind + " firlatma z " + (launchZ - padZ).ToString("0.00") + " (ZEnd " + depth.ToString("0.0") + "), yay coin " + arc + ", en buyuk sapma " + worst.ToString("0.00") + " m");
                Assert.Greater(arc, 3);
                Assert.LessOrEqual(worst, 0.5f, kind + ": coin yayi yorungeye +-0,5 m");
                yield return ResetRig();
            }
        }

        private static float Interp(List<Vector2> t, float z)
        {
            for (int i = 1; i < t.Count; i++)
                if (t[i].x >= z) return Mathf.Lerp(t[i - 1].y, t[i].y, Mathf.InverseLerp(t[i - 1].x, t[i].x, z));
            return t[t.Count - 1].y;
        }

        // ---------------------------------------------------------------- Bulut agi ucusunda egilme

        // Bulut agi ucusunda (yol seviyesine ciktiktan 1 kare sonra) egilme dalisa donmez: ayni bosluga ikinci dusus yok.
        // Hiz x0,65 (sersemleme sonrasi v_lo 7,8), x1 ve 24 m/sn; 30/60/144 Hz.
        [UnityTest]
        public IEnumerator Gap_SlideOneFrameAfterSurfacing_NoSecondFall_AtLowSpeedAndFrameRates()
        {
            var cases = new (float factor, float runSeconds, int hz)[]
            {
                (0.65f, 0f, 60), (0.65f, 0f, 30), (0.65f, 0f, 144), (1f, 0f, 60), (1f, 400f, 60)
            };
            var report = new List<string>();
            foreach (var c in cases)
            {
                Time.captureDeltaTime = 1f / c.hz;
                yield return MakePlayer(0f, 0f);
                _player.DebugSetRunSeconds(c.runSeconds);
                _player.SpeedFactor = c.factor;
                Place(ObstacleKind.Gap, 1, 0f, 8f, 9500, 5f);
                for (int f = 0; f < c.hz * 3 && _gapFalls == 0; f++) yield return null;
                Assert.AreEqual(1, _gapFalls, "dustu");
                for (int f = 0; f < c.hz * 2 && Y < 0f; f++) yield return null;
                yield return null;
                InputManager.Inject(InputCommand.Slide);
                for (int f = 0; f < c.hz * 3; f++) yield return null;
                report.Add("x" + c.factor + " " + _player.forwardSpeed.ToString("0.0") + " m/sn " + c.hz + " Hz: GapFall " + _gapFalls + ", son y " + Y.ToString("0.00"));
                Assert.AreEqual(1, _gapFalls, report[report.Count - 1]);
                Assert.AreEqual(0f, Y, 1e-3f, report[report.Count - 1]);
                yield return ResetRig();
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TD] firlatma + egilme:\n" + string.Join("\n", report));
        }

        // Guvenlik agi: bulut agi esiginin 1 m altina inen oyuncu (ornegin dis etki) GapFall YAYMADAN geri firlatilir.
        [UnityTest]
        public IEnumerator Gap_SafetyNet_BouncesWithoutSecondGapFall()
        {
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.Gap, 1, 0f, 8f, 9510, 5f);
            for (int f = 0; f < 180 && _gapFalls == 0; f++) yield return null;
            Assert.AreEqual(1, _gapFalls);
            CharacterController cc = _player.player.GetComponent<CharacterController>();
            cc.enabled = false;
            Vector3 p = _player.player.transform.position;
            _player.player.transform.position = new Vector3(p.x, -1.6f, p.z);
            cc.enabled = true;
            _player._verticalVelocity = -5f;
            float minY = 0f;
            for (int f = 0; f < 240; f++)
            {
                yield return null;
                minY = Mathf.Min(minY, Y);
            }
            Debug.Log("[TD] guvenlik agi: en dusuk y " + minY.ToString("0.00") + ", GapFall " + _gapFalls + ", son y " + Y.ToString("0.00"));
            Assert.GreaterOrEqual(minY, -2.5f, "ag yakaladi");
            Assert.AreEqual(1, _gapFalls, "ag GapFall yaymaz");
            Assert.AreEqual(0f, Y, 1e-3f, "yeniden yolda");
        }

        // Pufo modeli rampa/yastik yuzeyinin icinde gorunmez: gorsel kok (Pufo) yuzeye gore yukari kalkar (fizik ayni).
        [UnityTest]
        public IEnumerator PufoVisual_RidesOnRampAndPadSurface_PhysicsUnchanged()
        {
            foreach (ObstacleKind kind in new[] { ObstacleKind.Ramp, ObstacleKind.SpringPad })
            {
                yield return MakePlayer(0f, 0f);
                Transform pufo = new GameObject("Pufo").transform;
                pufo.SetParent(_player.player.transform, false);
                GameObject pad = Place(kind, 2, 0f, 10f, 9520);
                ObstacleInfo info = pad.GetComponent<ObstacleInfo>();
                float worst = float.MaxValue, apex = 0f;
                int checkedFrames = 0;
                bool launched = false;
                for (int f = 0; f < 240; f++)
                {
                    yield return null;
                    Vector3 pp = _player.player.transform.position;
                    apex = Mathf.Max(apex, pp.y);
                    launched |= _player._verticalVelocity > 5f;
                    if (launched || pp.z < info.ZStart + 0.2f || pp.z > info.ZEnd - PlayerTuning.Radius) continue;
                    float surface = kind == ObstacleKind.Ramp
                        ? ObstacleFactory.RampRise * (pp.z - info.ZStart) / (info.ZEnd - info.ZStart)
                        : ObstacleFactory.SpringPadTopY;
                    worst = Mathf.Min(worst, pp.y + pufo.localPosition.y - surface);
                    checkedFrames++;
                }
                Debug.Log("[TD] " + kind + ": Pufo alti - yuzey en kotu " + worst.ToString("0.000") + " m (" + checkedFrames + " kare), tepe " + apex.ToString("0.000")
                          + ", inisten sonra gorsel ofset " + pufo.localPosition.y.ToString("0.000"));
                Assert.Greater(checkedFrames, 0);
                Assert.GreaterOrEqual(worst, -0.05f, kind + ": Pufo yuzeyin icinde");
                Assert.AreEqual(kind == ObstacleKind.Ramp ? 3.0f : 4.0f, apex, 0.1f, "fizik tepe degismedi");
                Assert.AreEqual(0f, pufo.localPosition.y, 0.01f, "ayrilinca yayla geri iner");
                yield return ResetRig();
            }
        }

        // ---------------------------------------------------------------- Gap dususunden sonra inis

        // Gap dususunden sonra Pufo zemini (golge) yeniden yolda: inis zemin yuksekligini geri yazar.
        [UnityTest]
        public IEnumerator PufoGround_AfterGapFall_BackOnRoad()
        {
            yield return MakePlayer(0f, 0f);
            Bendrunner.Pufo.PufoRig rig = Bendrunner.Pufo.PufoFactory.Create(_player.player.transform);
            Place(ObstacleKind.Gap, 1, 0f, 8f, 9600, 5f);
            float lowest = 0f;
            for (int f = 0; f < 240; f++)
            {
                yield return null;
                lowest = Mathf.Min(lowest, rig.GroundWorldY);
            }
            Transform shadow = null;
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true)) if (t.name == "Shadow") shadow = t;
            Debug.Log("[TD] Pufo zemini: dususte en dusuk " + lowest.ToString("0.000") + ", sonra " + rig.GroundWorldY.ToString("0.000")
                      + ", golge y " + (shadow != null ? shadow.position.y.ToString("0.000") : "-"));
            Assert.AreEqual(1, _gapFalls);
            Assert.AreEqual(0f, Y, 1e-3f);
            Assert.AreEqual(0f, rig.GroundWorldY, 1e-3f, "zemin yeniden y = 0");
            Assert.IsNotNull(shadow);
            Assert.AreEqual(0.02f, shadow.position.y, 0.01f, "golge yolun ustunde");
        }

        // Bulut agi ucusunda yeniden baslatma: ucus durumu sifirlanir (ilk ziplama + egilme = dalis).
        [UnityTest]
        public IEnumerator Restart_DuringBounceFlight_ClearsFlightState()
        {
            yield return MakePlayer(0f, 0f);
            Place(ObstacleKind.Gap, 1, 0f, 8f, 9610, 5f);
            for (int f = 0; f < 180 && _gapFalls == 0; f++) yield return null;
            Assert.AreEqual(1, _gapFalls);
            GameLogic.OnGameReset?.Invoke();
            GameLogic._gameState = GameLogic.GameState.Playing;
            InputManager.Inject(InputCommand.Jump); // ayni karede (yeniden baslatmadan sonra ilk Update'ten once)
            yield return null;
            yield return null;
            InputManager.Inject(InputCommand.Slide);
            for (int f = 0; f < 6; f++) yield return null;
            Debug.Log("[TD] yeniden baslatma sonrasi ziplama + egilme: dikey hiz " + _player._verticalVelocity.ToString("0.00"));
            Assert.Less(_player._verticalVelocity, 0f, "egilme dalisa dondu (bulut agi ucusu sifirlandi)");
        }

        // SpringPad'e giriste Pufo modeli tek karede sicramaz: kare basina en buyuk gorsel adim <= 0,2 m.
        [UnityTest]
        public IEnumerator PufoVisual_SpringPadEntry_RisesWithoutJump_AtFrameRates()
        {
            var report = new List<string>();
            foreach (int hz in new[] { 30, 60, 144 })
            {
                Time.captureDeltaTime = 1f / hz;
                yield return MakePlayer(0f, 0f);
                Transform pufo = new GameObject("Pufo").transform;
                pufo.SetParent(_player.player.transform, false);
                Place(ObstacleKind.SpringPad, 1, 0f, 10f, 9620);
                float last = 0f, worst = 0f, peak = 0f;
                for (int f = 0; f < hz && _player._verticalVelocity < 5f; f++)
                {
                    yield return null;
                    float v = pufo.localPosition.y;
                    worst = Mathf.Max(worst, Mathf.Abs(v - last));
                    peak = Mathf.Max(peak, v);
                    last = v;
                }
                report.Add(hz + " Hz: en buyuk kare adimi " + worst.ToString("0.000") + " m, en yuksek kaldirma " + peak.ToString("0.000"));
                Assert.LessOrEqual(worst, 0.2f, report[report.Count - 1]);
                Assert.Greater(peak, 0.1f, "kaldirma oldu");
                yield return ResetRig();
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TD] SpringPad girisi:\n" + string.Join("\n", report));
        }

        // SwingBar-Low parcasinda coin izi kopuk degil: cubuk cevresinde ardisik coin boslugu <= 4,5 m.
        [UnityTest]
        public IEnumerator SwingLow_CoinTrail_HasNoBigGap()
        {
            Transform player = Track(new GameObject("BarePlayer")).transform;
            player.position = new Vector3(0f, 0f, 4f);
            WorldStreamer s = MakeStreamer(player, 4, 777);
            SwingBarMotion sw = FirstSwing(s);
            Assert.IsNotNull(sw);
            Assert.AreEqual(ObstacleKind.Low, sw.FinalKind, "ogretici SwingBar-Low");
            float zs = sw.WorldZ;
            var zsList = new List<float>();
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                foreach (GameObject coin in c.Coins)
                {
                    float z = coin.transform.position.z;
                    if (Mathf.Abs(coin.transform.position.x - sw.transform.position.x) > 0.5f) continue; // yalniz SwingBar seridi
                    if (z > zs - 9f && z < zs + 9f) zsList.Add(z);
                }
            zsList.Sort();
            float worst = 0f;
            for (int i = 1; i < zsList.Count; i++) worst = Mathf.Max(worst, zsList[i] - zsList[i - 1]);
            Debug.Log("[TD] SwingBar-Low coin izi: " + zsList.Count + " coin, en buyuk bosluk " + worst.ToString("0.00") + " m");
            Assert.Greater(zsList.Count, 4);
            Assert.LessOrEqual(worst, 4.5f, "coin izi kopuk degil");
            yield return null;
        }

        // Firlatma ucusunda Pufo golgesi yolda (rampa/yastik kaldirmasi ucusta donmaz); ucus pozu inise dek surer;
        // iniste gorsel kaldirma birikmez.
        [UnityTest]
        public IEnumerator PufoShadow_DuringLaunchFlight_StaysOnRoad_FlyingUntilLanding()
        {
            var flyingField = typeof(Bendrunner.Pufo.PufoRig).GetField("_flying", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(flyingField);
            foreach (int hz in new[] { 60, 144 })
            {
                foreach (ObstacleKind kind in new[] { ObstacleKind.Ramp, ObstacleKind.SpringPad })
                {
                    Time.captureDeltaTime = 1f / hz;
                    yield return MakePlayer(0f, 0f);
                    Bendrunner.Pufo.PufoRig rig = Bendrunner.Pufo.PufoFactory.Create(_player.player.transform);
                    Transform shadow = null;
                    foreach (Transform t in rig.GetComponentsInChildren<Transform>(true)) if (t.name == "Shadow") shadow = t;
                    GameObject pad = Place(kind, 2, 0f, 10f, 9700);
                    ObstacleInfo info = pad.GetComponent<ObstacleInfo>();
                    bool launched = false;
                    float worstShadow = 0f, landLift = float.NaN;
                    int earlyGround = 0, airFrames = 0;
                    _landed = 0;
                    for (int f = 0; f < hz * 4; f++)
                    {
                        yield return null;
                        Vector3 pp = _player.player.transform.position;
                        launched |= _player._verticalVelocity > 5f;
                        if (!launched) continue;
                        if (_landed > 0) { if (float.IsNaN(landLift)) landLift = rig.transform.localPosition.y; continue; }
                        // Golge LateUpdate'te zemine (GroundWorldY + ShadowLift) konur; coroutine LateUpdate'ten once okur, bu yuzden
                        // zemin degeri olculur (golge tasimasi PufoRig.ApplyShadow: y = zemin + 0,02).
                        if (pp.z > info.ZEnd + 1f) worstShadow = Mathf.Max(worstShadow, Mathf.Abs(rig.GroundWorldY + Bendrunner.Pufo.PufoTuning.ShadowLift - 0.02f));
                        if (pp.z > info.ZEnd + 1f && pp.y > Bendrunner.Pufo.PufoTuning.AirMinHeight + 0.05f)
                        {
                            airFrames++;
                            if (!(bool)flyingField.GetValue(rig)) earlyGround++;
                        }
                    }
                    string line = hz + " Hz " + kind + ": golge sapmasi " + worstShadow.ToString("0.000") + ", havada " + airFrames + " karenin " + earlyGround
                                  + "'i ucus degil, iniste kaldirma " + landLift.ToString("0.000");
                    Debug.Log("[TD] " + line);
                    Assert.LessOrEqual(worstShadow, 0.01f, line);
                    Assert.AreEqual(0, earlyGround, line);
                    Assert.LessOrEqual(landLift, 0.02f, line);
                    yield return ResetRig();
                }
            }
            Time.captureDeltaTime = Dt;
        }

        // ---------------------------------------------------------------- Inis ve yandan giris

        // Pufo'nun gorsel alti ile rampa/yastik gorsel yuzeyi arasi (negatif = gomulme). Yuzey yoksa +sonsuz.
        private static float Embed(ObstacleKind kind, ObstacleInfo info, Vector3 pp, float lift)
        {
            float r = PlayerTuning.Radius;
            if (pp.z < info.ZStart || pp.z > info.ZEnd - r) return float.PositiveInfinity;
            float surface;
            if (kind == ObstacleKind.Ramp)
                surface = ObstacleFactory.RampRise * (pp.z - info.ZStart) / (info.ZEnd - info.ZStart);
            else
            {
                if (Mathf.Abs(pp.x - info.transform.position.x) > 0.9f) return float.PositiveInfinity;
                surface = ObstacleFactory.SpringPadTopY;
            }
            return pp.y + lift - surface;
        }

        private struct LiftRun
        {
            public float Worst, UpStep, MaxLift;
            public int Frames;
        }

        // Oyuncu rampa/yastiga (a) ziplayip, (b) ziplayip dalip iner ya da (c) yan seritten girer; gomulme ve yukari adim.
        private IEnumerator RunLift(ObstacleKind kind, int hz, string mode, float lateralAhead, LiftRun[] result)
        {
            Time.captureDeltaTime = 1f / hz;
            yield return MakePlayer(0f, 0f);
            Transform pufo = new GameObject("Pufo").transform;
            pufo.SetParent(_player.player.transform, false);
            const float padZ = 30f;
            float padX = mode == "lateral" || mode == "pass" ? -4f : 0f;
            GameObject pad = Place(kind, 2, padX, padZ, 9800);
            ObstacleInfo info = pad.GetComponent<ObstacleInfo>();
            float v = _player.forwardSpeed;
            float air = 2f * PlayerTuning.BaseJumpForce / PassabilityTuning.Gravity;
            float land = kind == ObstacleKind.Ramp ? padZ + 1.6f : padZ + 0.15f;
            float jumpAt = land - v * air;
            float diveAt = kind == ObstacleKind.Ramp ? padZ + 0.5f : padZ - 1.6f;
            if (mode == "dive") jumpAt += 4f;
            bool jumped = false, dived = false, laned = false;
            LiftRun run = new LiftRun { Worst = float.PositiveInfinity };
            float last = 0f, lastY = 0f;
            for (int f = 0; f < hz * 5 && _player._verticalVelocity < 7f; f++) // ziplama 6, firlatma 7,67/8,86
            {
                Vector3 pp = _player.player.transform.position;
                lastY = pp.y;
                if ((mode == "jump" || mode == "dive") && !jumped && pp.z >= jumpAt) { InputManager.Inject(InputCommand.Jump); jumped = true; }
                if (mode == "dive" && jumped && !dived && pp.z >= diveAt) { InputManager.Inject(InputCommand.Slide); dived = true; }
                if (mode == "lateral" && !laned && info.ZStart - (pp.z + PlayerTuning.Radius) <= lateralAhead) { InputManager.Inject(InputCommand.LaneLeft); laned = true; }
                yield return null;
                pp = _player.player.transform.position;
                float lift = pufo.localPosition.y;
                float e = Embed(kind, info, pp, lift);
                if (!float.IsInfinity(e)) { run.Worst = Mathf.Min(run.Worst, e); run.Frames++; }
                // Yukari adim: yalniz govde inmiyorken (inen govdenin yuzeye oturma snap'i adim sinirindan muaf).
                if (pp.y - lastY >= 0f) run.UpStep = Mathf.Max(run.UpStep, lift - last);
                run.MaxLift = Mathf.Max(run.MaxLift, lift);
                last = lift;
            }
            result[0] = run;
            yield return ResetRig();
        }

        [UnityTest]
        public IEnumerator Lift_LandingOnRampAndPad_AndLateralPadEntry_NoEmbed_SmallUpSteps()
        {
            var report = new List<string>();
            var r = new LiftRun[1];
            foreach (int hz in new[] { 30, 60, 144 })
            {
                foreach (ObstacleKind kind in new[] { ObstacleKind.Ramp, ObstacleKind.SpringPad })
                {
                    foreach (string mode in new[] { "jump", "dive" })
                    {
                        yield return RunLift(kind, hz, mode, 0f, r);
                        float limit = kind == ObstacleKind.Ramp && hz == 30 ? -0.06f : -0.05f;
                        string line = hz + " Hz " + kind + " " + mode + ": gomulme " + r[0].Worst.ToString("0.000") + " (" + r[0].Frames + " kare), yukari adim " + r[0].UpStep.ToString("0.000");
                        report.Add(line);
                        Assert.Greater(r[0].Frames, 0, line + " (yuzeye inmedi)");
                        Assert.GreaterOrEqual(r[0].Worst, limit, line);
                        Assert.LessOrEqual(r[0].UpStep, 0.2f, line);
                    }
                }
                foreach (float ahead in new[] { 1.5f, 2f, 3f })
                {
                    yield return RunLift(ObstacleKind.SpringPad, hz, "lateral", ahead, r);
                    string line = hz + " Hz SpringPad yandan (" + ahead + " m onde): gomulme " + r[0].Worst.ToString("0.000") + " (" + r[0].Frames + " kare), yukari adim " + r[0].UpStep.ToString("0.000");
                    report.Add(line);
                    Assert.Greater(r[0].Frames, 0, line);
                    Assert.GreaterOrEqual(r[0].Worst, -0.05f, line);
                    Assert.LessOrEqual(r[0].UpStep, 0.2f, line);
                }
                yield return RunLift(ObstacleKind.SpringPad, hz, "pass", 0f, r);
                report.Add(hz + " Hz yan seritten gecen: en buyuk kaldirma " + r[0].MaxLift.ToString("0.000"));
                Assert.LessOrEqual(r[0].MaxLift, 0.01f, "yan seritten gecen oyuncu yukselmez");
            }
            Time.captureDeltaTime = Dt;
            Debug.Log("[TD] inis/yandan giris:\n" + string.Join("\n", report));
        }

        // ---------------------------------------------------------------- akis

        [UnityTest]
        public IEnumerator Stream_VariableLengths_Contiguous_NoOverlap_AtMost400Active()
        {
            var lengths = new HashSet<float>();
            foreach (int zone in new[] { 0, 2, 3, 5 })
            {
                Transform player = Track(new GameObject("BarePlayer")).transform;
                player.position = new Vector3(0f, 0f, 4f);
                WorldStreamer s = MakeStreamer(player, zone, 1000 + zone);
                int maxActive = 0, step = 0;
                for (float z = 4f; z < 2600f; z += 2.5f)
                {
                    step++;
                    player.position = new Vector3(0f, 0f, z);
                    s.Tick(Dt);
                    IReadOnlyList<WorldStreamer.ActiveChunk> a = s.ActiveChunks;
                    for (int i = 0; i < a.Count; i++)
                    {
                        lengths.Add(a[i].Length);
                        if (i + 1 < a.Count)
                            Assert.AreEqual(a[i + 1].StartZ, a[i].StartZ + a[i].Length, 1e-3f, "bosluksuz/cakismasiz z " + z);
                    }
                    Assert.Less(a[0].StartZ, z, "oyuncu dunyanin icinde");
                    Assert.GreaterOrEqual(a[a.Count - 1].EndZ, z + s.AheadCount * s.ChunkLengthWorld - s.BehindKeep, "onde yeterli parca");
                    if (step % 20 == 0)
                        maxActive = Mathf.Max(maxActive, s.GetComponentsInChildren<Transform>(false).Length);
                }
                Debug.Log("[TD] akis bolge " + zone + ": en cok aktif nesne " + maxActive + ", composer yedek " + s.Composer.FallbackCount + "/" + s.Composer.ChunkCount);
                Assert.LessOrEqual(maxActive, 400, "aktif nesne <= 400");
                yield return null;
            }
            Debug.Log("[TD] gorulen parca uzunluklari: " + string.Join(", ", lengths));
            Assert.IsTrue(lengths.Contains(19f));
            Assert.IsTrue(lengths.Contains(38f) || lengths.Contains(57f), "set-piece (38/57) akista");
        }

        [UnityTest]
        public IEnumerator Stream_GapChunk_RoadHasHoleInGapLaneOnly()
        {
            Transform player = Track(new GameObject("BarePlayer")).transform;
            player.position = new Vector3(0f, 0f, 4f);
            WorldStreamer s = MakeStreamer(player, 2, 31);
            WorldStreamer.ActiveChunk gapChunk = null;
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                foreach (GameObject p in c.Pads)
                    if (p.GetComponent<ObstacleInfo>().Kind == ObstacleKind.Gap) gapChunk = gapChunk ?? c;
            Assert.IsNotNull(gapChunk, "bolge 2 ogreticisi Gap");
            Assert.IsFalse(gapChunk.Root.GetComponent<MeshRenderer>().enabled, "bosluklu parcada yol parcalara bolunur");
            Assert.GreaterOrEqual(gapChunk.RoadPieces.Count, 3);
            ObstacleInfo gap = null;
            foreach (GameObject p in gapChunk.Pads) if (p.GetComponent<ObstacleInfo>().Kind == ObstacleKind.Gap) gap = p.GetComponent<ObstacleInfo>();
            float gx = WorldLayout.LaneX(gap.Lane);
            float mid = 0.5f * (gap.ZStart + gap.ZEnd);
            int topInHole = 0, topBeside = 0;
            foreach (GameObject piece in gapChunk.RoadPieces)
            {
                Mesh m = piece.GetComponent<MeshFilter>().sharedMesh;
                float z0 = piece.transform.position.z;
                if (!(z0 <= mid && mid <= z0 + m.bounds.max.z)) continue;
                Vector3[] v = m.vertices;
                int[] t = m.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    if (Mathf.Abs(c.y) > 0.01f) continue; // yalniz yol yuzeyi
                    if (Mathf.Abs(c.x - gx) < 1.8f) topInHole++;
                    else if (Mathf.Abs(c.x - gx) > 2.3f && Mathf.Abs(c.x) < 6f) topBeside++;
                }
            }
            Assert.AreEqual(0, topInHole, "delik seridinde yol yuzeyi yok");
            Assert.Greater(topBeside, 0, "komsu seritlerde yol var");
            yield return null;
        }

        // ---------------------------------------------------------------- GC

        [UnityTest]
        public IEnumerator Stream_SteadyState_GcPerFrame_MedianZero_ComparedToEmptyFrames()
        {
            Transform player = Track(new GameObject("BarePlayer")).transform;
            player.position = new Vector3(0f, 0f, 4f);
            WorldStreamer s = MakeStreamer(player, 0, 99);
            // Isinma: bolge 1-3 (havuzlar ve yol parcalari dolar).
            for (int i = 0; i < 1200; i++)
            {
                player.position += new Vector3(0f, 0f, 1.5f);
                s.Tick(Dt);
            }
            var empty = new List<long>();
            var run = new List<long>();
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                s.enabled = false;
                for (int i = 0; i < 10; i++) yield return null;
                for (int i = 0; i < 300; i++) { yield return null; empty.Add(rec.LastValue); }
                s.enabled = true;
                for (int i = 0; i < 10; i++) yield return null;
                for (int i = 0; i < 900; i++)
                {
                    player.position += new Vector3(0f, 0f, 20f * Dt);
                    yield return null;
                    run.Add(rec.LastValue);
                }
            }
            long emptyMedian = Median(empty), runMedian = Median(run);
            int spawnFrames = 0;
            long total = 0;
            foreach (long b in run) { total += b; if (b > emptyMedian) spawnFrames++; }
            Debug.Log("[TD] GC bos kare medyan " + emptyMedian + " B, akis medyan " + runMedian + " B, ortalama " + (total / (double)run.Count).ToString("0.0")
                      + " B/kare, tahsisli kare " + spawnFrames + "/" + run.Count + " (parca kurma kareleri)");
            Assert.LessOrEqual(runMedian, emptyMedian, "kararli akis: kare basina medyan tahsis bos kareyi gecmez");
        }

        private static long Median(List<long> xs)
        {
            var c = new List<long>(xs);
            c.Sort();
            return c[c.Count / 2];
        }
    }
}
