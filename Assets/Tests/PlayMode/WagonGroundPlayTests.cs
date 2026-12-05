using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Wagon
{
    /// <summary>
    /// Vagon: oyuncu + kamera yer yuksekligi. Sahnesiz: oyuncu = PlayerController + CollisionDetection
    /// + Pufo (StumblePlayTests gibi), yol y = 0, zemin GroundField.Add(Deck). Vagon yan yuzu gercek fizik tetikleyicisi
    /// (etiket Obstacle, tur Wagon; test kurulumu). Kare suresi Time.captureDeltaTime ile
    /// sabit; her olcum 30/60/144 Hz'de.
    /// </summary>
    public class WagonGroundPlayTests
    {
        private static readonly int[] Rates = { 30, 60, 144 };
        private const float Top = PassabilityTuning.DeckTopY;
        private const float RampLen = PassabilityTuning.DeckRampMeters;

        private readonly List<GameObject> _made = new List<GameObject>();
        private PlayerController _player;
        private GroundField _ground;
        private int _stumbles, _collided, _landed, _jumped;
        private System.Action<float, float> _onStumble;
        private System.Action _onCollided, _onLanded, _onJumped;
        private System.Func<bool> _savedInvincible;

        [SetUp]
        public void SetUp()
        {
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            InputManager.InjectJumpHeld(false);
            _onStumble = (z, v) => _stumbles++;
            _onCollided = () => _collided++;
            _onLanded = () => _landed++;
            _onJumped = () => _jumped++;
            CollisionDetection.Collided += _onCollided;
            _savedInvincible = CollisionDetection.CheckInvincible;
            CollisionDetection.CheckInvincible = null;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            CollisionDetection.Collided -= _onCollided;
            CollisionDetection.CheckInvincible = _savedInvincible;
            PlayerEvents.ClearAll();
            InputManager.InjectJumpHeld(false);
            MotionSettings.Set(false, persist: false);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            Clean();
        }

        private void Clean()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }

        // Her olcum icin taze kurulum (hiz: SpeedFactor; egri t = 0'da 12 m/sn, birkac sn'de degisimi < 0,02 m/sn).
        private IEnumerator MakePlayer(int hz, float speed)
        {
            Clean();
            PlayerEvents.ClearAll();
            _stumbles = _collided = _landed = _jumped = 0;
            PlayerEvents.StumbleStarted += _onStumble;
            PlayerEvents.Landed += _onLanded;
            PlayerEvents.Jumped += _onJumped;
            Time.captureDeltaTime = 1f / hz;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;

            GameObject p = Track(new GameObject("WagonPlayer"));
            p.transform.position = Vector3.zero;
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            _ground = new GroundField();
            pc.Ground = _ground;
            p.AddComponent<CollisionDetection>();
            var pufo = new GameObject("Pufo");
            pufo.transform.SetParent(p.transform, false);
            pufo.AddComponent<PufoRig>();
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
            pc.SpeedFactor = speed / PlayerTuning.MinSpeed;
        }

        // Govde tetikleyicisinin ustu guverte yuzunun bu kadar altinda: ustu tam TopY olunca guvertede kosan ayak
        // (y = TopY) kutuya degiyor ve rampa tepesinde onden giris = Crash veriyordu (olculdu). Vagon fabrikasi da ayni kurali kullanir.
        private const float SideTriggerTopInset = PassabilityTuning.TopEntryTolerance;

        // Guverte + yan yuz tetikleyicisi (govde kutusu: genislik 3,4, y 0..TopY - inset, rampa sonrasindan uca).
        private void AddWagon(int lane, float zStart, float zEnd, float rampFront, float rampBack)
        {
            _ground.Add(new Deck(lane, zStart, zEnd, Top, rampFront, rampBack), 0f);
            float z0 = zStart + rampFront, z1 = zEnd - rampBack;
            if (z1 <= z0) return;
            var go = Track(new GameObject("WagonSide"));
            go.tag = ObstacleFactory.ObstacleTag;
            float h = Top - SideTriggerTopInset;
            go.transform.position = new Vector3(GroundField.LaneX(lane), 0.5f * h, 0.5f * (z0 + z1));
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2f * PassabilityTuning.DeckHalfWidth, h, z1 - z0);
            ObstacleInfo info = go.AddComponent<ObstacleInfo>();
            info.Id = 900 + lane;
            info.Lane = lane;
            info.ToLane = lane;
            info.Kind = ObstacleKind.Wagon;
            info.FinalKind = ObstacleKind.Wagon;
            info.ZStart = z0;
            info.ZEnd = z1;
            Physics.SyncTransforms();
        }

        private Vector3 Pos => _player.player.transform.position;

        // ---- rampa: 12 ve 24 m/sn, tepede ayak 2,5 +- 0,02, dikey hiz <= 0 (firlatma yok) ----

        [UnityTest]
        public IEnumerator RampClimb_12And24_TopAt2_5_NoLaunch_AllRates()
        {
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, speed);
                AddWagon(1, 10f, 60f, RampLen, 0f);
                float maxY = 0f, maxV = float.NegativeInfinity, topMin = float.PositiveInfinity, topMax = float.NegativeInfinity;
                float rampErr = 0f;
                string tag = speed + " m/sn " + hz + " Hz";
                for (int i = 0; i < 4000 && Pos.z < 50f; i++)
                {
                    yield return null;
                    float z = Pos.z;
                    maxY = Mathf.Max(maxY, Pos.y);
                    maxV = Mathf.Max(maxV, _player._verticalVelocity);
                    if (z > 10f && z < 10f + RampLen) rampErr = Mathf.Max(rampErr, Mathf.Abs(Pos.y - Top * (z - 10f) / RampLen));
                    if (z >= 10f + RampLen + 0.5f)
                    {
                        topMin = Mathf.Min(topMin, Pos.y);
                        topMax = Mathf.Max(topMax, Pos.y);
                    }
                }
                Assert.GreaterOrEqual(Pos.z, 50f, tag + ": guverte sonuna kostu; pos " + Pos.ToString("F3") + " floor " + _player.FloorY
                    + " st " + _stumbles + " col " + _collided + " state " + GameLogic._gameState + " v " + _player.forwardSpeed);
                Assert.AreEqual(Top, topMin, 0.02f, tag + ": tepede ayak en alt (" + topMin + ")");
                Assert.AreEqual(Top, topMax, 0.02f, tag + ": tepede ayak en ust (" + topMax + ")");
                Assert.LessOrEqual(maxV, 0f, tag + ": dikey hiz hep <= 0 (firlatma yok)");
                Assert.LessOrEqual(maxY, Top + 0.02f, tag + ": tepeyi asmadi");
                Assert.Less(rampErr, 0.02f, tag + ": rampada her kare yuzeyde");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": temas yok");
                Assert.AreEqual(0, _jumped + _landed, tag + ": rampada ziplama/inis olayi yok");
                Assert.AreEqual(Top, _player.FloorY, 1e-3f, tag + ": FloorY guvertede");
                Debug.Log("[WagonGround] tepe " + tag + ": y " + topMin.ToString("F4") + ".." + topMax.ToString("F4") + " vmax " + maxV.ToString("F3"));
            }
        }

        // ---- rampasiz uc: balistik dusus 0,714 +- 0,02 sn, hasar yok, Landed ----

        [UnityTest]
        public IEnumerator EdgeDrop_Ballistic_0_714s_NoDamage_AllRates()
        {
            float g = -Physics.gravity.y;
            foreach (int hz in Rates)
            {
                float dt = 1f / hz;
                yield return MakePlayer(hz, 24f);
                AddWagon(1, 10f, 40f, RampLen, 0f);
                float t = 0f, t0 = -1f, ta = -1f, ya = 0f, va = 0f;
                bool left = false;
                for (int i = 0; i < 4000; i++)
                {
                    yield return null;
                    t += dt;
                    if (!left)
                    {
                        if (Pos.z > 20f && Pos.y >= Top - 1e-4f) t0 = t;
                        else if (t0 >= 0f && Pos.y < Top - 1e-4f) left = true;
                    }
                    if (left)
                    {
                        if (Pos.y <= 1e-4f) break;
                        ta = t;
                        ya = Pos.y;
                        va = _player._verticalVelocity;
                    }
                }
                string tag = hz + " Hz";
                Assert.IsTrue(left && ta > 0f, tag + ": uctan dustu");
                Assert.LessOrEqual(Pos.y, 1e-4f, tag + ": yere indi");
                // Son havadaki ornekten yer kesisimi (parabol): ornekler kare sonlarinda tam parabol noktasi.
                float tau = (va + Mathf.Sqrt(va * va + 2f * g * ya)) / g;
                float fall = ta - t0 + tau;
                Assert.AreEqual(0.714f, fall, 0.02f, tag + ": dusus suresi (" + fall + ")");
                Assert.AreEqual(PassabilityTuning.DeckDropSeconds, fall, 0.02f, tag + ": DeckDropSeconds");
                Assert.Greater(ta - t0, 0.714f - 2f * dt, tag + ": dusus kareler boyunca surdu (isinlanma degil)");
                yield return null;
                Assert.AreEqual(1, _landed, tag + ": tek Landed");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": hasar/sersemleme yok");
                Assert.AreEqual(0f, _player.FloorY, 1e-4f, tag + ": zemin tabanda");
                Debug.Log("[WagonGround] dusus " + tag + ": " + fall.ToString("F4") + " sn");
            }
        }

        // ---- yandan cikis: yumusak dusus, Stumble 0 ----

        [UnityTest]
        public IEnumerator LateralExit_SoftFall_NoStumble_AllRates()
        {
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 80f, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                string tag = hz + " Hz";
                Assert.AreEqual(Top, Pos.y, 0.02f, tag + ": guvertede");
                InputManager.Inject(InputCommand.LaneRight);
                bool fell = false;
                for (int i = 0; i < hz * 2; i++)
                {
                    yield return null;
                    fell |= Pos.y < Top - 0.05f;
                    if (fell && Pos.y <= 1e-4f) break;
                }
                Assert.IsTrue(fell, tag + ": guverteden dustu");
                Assert.LessOrEqual(Pos.y, 1e-4f, tag + ": yere indi");
                Assert.AreEqual(4f, Pos.x, 0.3f, tag + ": sag seritte");
                yield return null;
                Assert.AreEqual(1, _landed, tag + ": Landed");
                Assert.AreEqual(0, _stumbles, tag + ": yandan cikis Stumble 0");
                Assert.AreEqual(0, _collided, tag + ": olum yok");
            }
        }

        // ---- yandan giris (yerden): Stumble 1, guverteye cikis yok ----

        [UnityTest]
        public IEnumerator LateralEntry_FromGround_Stumble1_NoPopUp_AllRates()
        {
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 16f);
                AddWagon(2, 10f, 80f, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                string tag = hz + " Hz";
                InputManager.Inject(InputCommand.LaneRight);
                float maxY = 0f;
                for (int i = 0; i < hz * 2; i++)
                {
                    yield return null;
                    maxY = Mathf.Max(maxY, Pos.y);
                }
                Assert.AreEqual(1, _stumbles, tag + ": yandan giris Stumble 1");
                Assert.AreEqual(0, _collided, tag + ": olum yok");
                Assert.Less(maxY, 0.05f, tag + ": guverteye ziplamadi (" + maxY + ")");
                Assert.AreEqual(0f, Pos.x, 0.3f, tag + ": kaynak seride dondu");
                Assert.AreEqual(0f, _player.FloorY, 1e-4f, tag + ": zemin tabanda");
            }
        }

        // ---- arka rampa: asagi yapisma (inis olayi yok, her kare yuzeyde) ----

        [UnityTest]
        public IEnumerator RampBack_SticksDown_NoAirborne_AllRates()
        {
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 24f);
                AddWagon(1, 10f, 40f, RampLen, RampLen);
                float err = 0f;
                for (int i = 0; i < 4000 && Pos.z < 45f; i++)
                {
                    yield return null;
                    if (Pos.z > 34f && Pos.z < 40f) err = Mathf.Max(err, Mathf.Abs(Pos.y - Top * (40f - Pos.z) / RampLen));
                }
                string tag = hz + " Hz";
                Assert.GreaterOrEqual(Pos.z, 45f, tag + ": arka rampayi gecti");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": temas yok");
                Assert.Less(err, 0.02f, tag + ": arka rampada yuzeyde (" + err + ")");
                Assert.AreEqual(0f, Pos.y, 1e-4f, tag + ": rampa sonunda yerde");
                Assert.AreEqual(0, _landed + _jumped, tag + ": havalanma yok");
            }
        }

        // ---- ustte ziplama: tepe 2,5 + 1,49, guverteye iner ----

        [UnityTest]
        public IEnumerator JumpOnDeck_ApexAboveDeck_LandsOnDeck()
        {
            yield return MakePlayer(60, 16f);
            AddWagon(1, 10f, 80f, RampLen, 0f);
            for (int i = 0; i < 4000 && Pos.z < 25f; i++) yield return null;
            InputManager.Inject(InputCommand.Jump);
            float apex = 0f;
            for (int i = 0; i < 120 && _landed == 0; i++)
            {
                yield return null;
                apex = Mathf.Max(apex, Pos.y);
            }
            float jumpApex = PlayerTuning.BaseJumpForce * PlayerTuning.BaseJumpForce / (2f * -Physics.gravity.y);
            Assert.AreEqual(Top + jumpApex, apex, 0.05f, "tepe guverte + normal ziplama");
            Assert.AreEqual(1, _landed, "guverteye indi");
            Assert.AreEqual(Top, Pos.y, 0.02f, "inis guverte ustunde");
        }

        // ---- kamera: guvertede y farki 2,5 +- 0,05; hareketi azaltta aninda ----

        // Kamera LateUpdate'te yazar; coroutine "yield return null" ile LateUpdate'ten ONCE doner (WaitForEndOfFrame
        // batchmode'da yok). Olcum: CameraFollow'dan (0) sonra kosan prob ayni karenin kamera y'sini ve zemini kaydeder.
        private CamProbe _probe;

        private CameraFollow MakeCamera()
        {
            var cam = Track(new GameObject("WagonCam"));
            cam.transform.position = new Vector3(0f, 6f, -8f);
            CameraFollow f = cam.AddComponent<CameraFollow>();
            f.target = _player.player.transform;
            f.lane = _player;
            f.followX = 0.75f;
            f.followY = 0.6f;
            f.groundY = 0f;
            _probe = cam.AddComponent<CamProbe>();
            _probe.Player = _player;
            return f;
        }

        [UnityTest]
        public IEnumerator Camera_RisesWithDeck_SettlesAt2_5_AllRates()
        {
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 120f, RampLen, 0f);
                CameraFollow cam = MakeCamera();
                yield return null;
                yield return null;
                float baseY = _probe.CamY;
                float maxDiff = 0f;
                for (int i = 0; i < 6000 && Pos.z < 10f + RampLen + 16f * 2.5f; i++)
                {
                    yield return null;
                    maxDiff = Mathf.Max(maxDiff, _probe.CamY - baseY);
                }
                float diff = _probe.CamY - baseY;
                string tag = hz + " Hz";
                Assert.AreEqual(Top, Pos.y, 0.02f, tag + ": oyuncu guvertede");
                Assert.AreEqual(Top, diff, 0.05f, tag + ": kamera guvertede 2,5 yukarida (" + diff + ")");
                Assert.Less(maxDiff, Top + 0.1f, tag + ": agir yay, asma kucuk (" + maxDiff + ")");
                Debug.Log("[WagonGround] kamera " + tag + ": fark " + diff.ToString("F4") + " tepe " + maxDiff.ToString("F4"));
            }
        }

        [UnityTest]
        public IEnumerator Camera_ReducedMotion_FollowsFloorInstantly()
        {
            MotionSettings.Set(true, persist: false);
            yield return MakePlayer(60, 16f);
            AddWagon(1, 10f, 120f, RampLen, 0f);
            CameraFollow cam = MakeCamera();
            yield return null;
            yield return null;
            float baseY = _probe.CamY;
            float worst = 0f, worstZ = 0f;
            for (int i = 0; i < 6000 && Pos.z < 10f + RampLen + 2f; i++)
            {
                yield return null;
                float e = Mathf.Abs(_probe.CamY - baseY - _probe.Floor);
                if (e > worst) { worst = e; worstZ = _probe.Z; }
            }
            Assert.AreEqual(Top, _probe.Floor, 1e-3f, "oyuncu guvertede");
            Assert.Less(worst, 1e-3f, "hareketi azalt: kamera tabani zemini dogrudan izler (z " + worstZ + ")");
            Assert.AreEqual(Top, _probe.CamY - baseY, 1e-3f, "guverteye ilk karede oturdu");
        }

        // ---- yandan rampaya giris: kare hizindan bagimsiz (sabit DeckEntryTolerance) ----

        [UnityTest]
        public IEnumerator LateralRampSide_Entry_Blocked_SameAllRates()
        {
            // Uzun yumusak rampa (100 m'de 2,5 m): yandan giris aninda yuzey ~0,26 m. Eski kare adimi kurali 30 Hz/24 m/sn'de
            // (adim 0,355 m) cikiyor, 144 Hz'de (0,074 m) cikmiyordu. Rampanin yan tetikleyicisi YOK: duvari analitik kural verir
            // (govde kolon kenarinda durur, Stumble, kaynak seride doner).
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 24f);
                _ground.Add(new Deck(2, 0f, 100f, Top, 100f, 0f), 0f);
                for (int i = 0; i < 4000 && Pos.z < 10f; i++) yield return null;
                InputManager.Inject(InputCommand.LaneRight);
                float maxY = 0f;
                for (int i = 0; i < hz; i++)
                {
                    yield return null;
                    maxY = Mathf.Max(maxY, Pos.y);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(0f, Pos.x, 0.3f, tag + ": kaynak seride dondu");
                Assert.Less(maxY, 0.02f, tag + ": yandan rampaya cikmadi (" + maxY + ")");
                Assert.AreEqual(1, _stumbles, tag + ": tetikleyicisiz duvar Stumble 1");
                Assert.AreEqual(0, _collided, tag + ": olum yok");
                Assert.AreEqual(0f, _player.FloorY, 1e-4f, tag + ": zemin tabanda");
            }
        }

        // ---- tetikleyicisiz yan duvar: govde kolona girmez, kare hizindan bagimsiz, tekrarlanabilir ----

        [UnityTest]
        public IEnumerator SideWall_NoTrigger_StopsAtColumnEdge_Stumble_Reproducible_AllRatesSpeeds()
        {
            float edge = PassabilityTuning.DeckHalfWidth + PlayerTuning.Radius;
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            foreach (float issue in new[] { -2f, -1f, 0.5f, 3f, 12f })
            {
                string sig0 = null;
                for (int rep = 0; rep < 2; rep++)
                {
                    yield return MakePlayer(hz, speed);
                    // Yalniz zemin alani (tetikleyici kutusu yok): ayirt edici olan analitik duvar.
                    _ground.Add(new Deck(2, 20f, 60f, Top, RampLen, 0f), 0f);
                    for (int i = 0; i < 4000 && Pos.z < 20f + issue; i++) yield return null;
                    InputManager.Inject(InputCommand.LaneRight);
                    float maxX = float.NegativeInfinity, maxY = 0f;
                    for (int i = 0; i < 2 * hz; i++)
                    {
                        yield return null;
                        maxX = Mathf.Max(maxX, Pos.x);
                        maxY = Mathf.Max(maxY, Pos.y);
                    }
                    string tag = speed + " m/sn " + hz + " Hz komut " + issue + " m";
                    bool climbed = maxY > 0.05f;
                    string sig = (climbed ? "rampaya cikti" : "duvar") + " st " + _stumbles + " x " + Pos.x.ToString("F2") + " y " + Pos.y.ToString("F2");
                    Assert.AreEqual(0, _collided, tag + ": olum yok");
                    if (!climbed)
                    {
                        Assert.LessOrEqual(maxX, GroundField.LaneX(2) - edge + 1e-3f, tag + ": govde kolona girmedi (" + maxX + ")");
                        Assert.AreEqual(1, _stumbles, tag + ": Stumble 1");
                        Assert.AreEqual(0f, Pos.x, 0.3f, tag + ": kaynak seride dondu");
                    }
                    else
                    {
                        Assert.AreEqual(0, _stumbles, tag + ": rampa ayagindan cikis cezasiz");
                        Assert.Less(issue, 0f, tag + ": yalniz rampa ayagindan once verilen komut cikar");
                    }
                    if (rep == 0) sig0 = sig;
                    else Assert.AreEqual(sig0, sig, tag + ": ayni kosul ayni sonuc");
                    if (rep == 0) Debug.Log("[WagonGround] yan duvar " + tag + ": " + sig);
                }
            }
        }

        // ---- yandan sersemlemede yon giris anindaki x'ten (gec temas karsi seride itmez) ----

        [UnityTest]
        public IEnumerator BeginStumble_LateSideContact_DirectionFromEntry_ReturnsToSourceLane()
        {
            yield return MakePlayer(60, 12f);
            InputManager.Inject(InputCommand.LaneLeft);
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreEqual(-4f, Pos.x, 0.05f, "sol seritte");
            InputManager.Inject(InputCommand.LaneRight);
            // Olculen gec temas: giris x -2,40, temas ani x -1,43, ince rampa duvari merkezi -1,55.
            CharacterController cc = _player.player.GetComponent<CharacterController>();
            cc.enabled = false;
            _player.player.transform.position = new Vector3(-1.43f, 0f, Pos.z);
            cc.enabled = true;
            float z = Pos.z;
            var contact = new ContactInfo
            {
                PrevPos = new Vector3(-2.5f, 0f, z - 0.2f),
                Pos = new Vector3(-1.43f, 0f, z),
                EntryPos = new Vector3(-2.40f, 0f, z - 0.1f),
                Box = new Bounds(new Vector3(-1.55f, 1f, z), new Vector3(0.3f, 2f, 10f)),
                Kind = ObstacleKind.Wagon
            };
            _player.BeginStumble(contact, true);
            Assert.AreEqual(0, _player.LaneTarget, "kaynak serit (0) hedeflendi");
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreEqual(-4f, Pos.x, 0.1f, "kaynak seride dondu");
        }

        // ---- rampa ayagi ince tarama: sonuc UC KARE HIZINDA AYNI ----

        private struct FootRun
        {
            public bool Climbed;
            public int Stumbles, Lane;
            public float InsideMeters;
            public float EntryZ;
            public string Sig { get { return (Climbed ? "rampaya cikti" : "duvar") + " st " + Stumbles + " serit " + Lane + " ic " + InsideMeters.ToString("0.0"); } }
        }

        // Komsu seritten (1) rampaya (serit 2) yandan giris; komut aninda guverte oyuncunun gercek z'sine gore konur (rampa basi =
        // z - issue): komut noktasi kare hizindan bagimsiz tam ayni. Tetikleyici yok (yan kutular zemin alani varken sayilmaz).
        private IEnumerator RunFoot(int hz, float speed, float issue, FootRun[] result)
        {
            yield return MakePlayer(hz, speed);
            for (int i = 0; i < 4000 && Pos.z < 3f; i++) yield return null;
            float rampZ = Pos.z - issue;
            var deck = new Deck(2, rampZ, rampZ + 60f, Top, RampLen, 0f);
            _ground.Add(deck, 0f);
            InputManager.Inject(InputCommand.LaneRight);
            float maxY = 0f, inside = 0f, prevZ = Pos.z;
            float lx = GroundField.LaneX(2);
            for (int i = 0; i < Mathf.CeilToInt(1.6f * hz); i++)
            {
                yield return null;
                maxY = Mathf.Max(maxY, Pos.y);
                float surface = deck.ProfileAt(Pos.z);
                if (Mathf.Abs(Pos.x - lx) < PassabilityTuning.DeckHalfWidth && Pos.y < surface - 0.1f) inside += Pos.z - prevZ;
                prevZ = Pos.z;
            }
            result[0] = new FootRun { Climbed = maxY > 0.05f, Stumbles = _stumbles, Lane = _player.LaneTarget, InsideMeters = inside, EntryZ = _player.LastSideEntryLocalZ };
            Assert.AreEqual(0, _collided, hz + " Hz " + speed + " m/sn komut " + issue + ": olum yok");
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator RampFootSweep_FineSteps_SameOutcomeAcrossRates_NeverInside()
        {
            var r = new FootRun[1];
            var mismatch = new System.Text.StringBuilder();
            var bad = new System.Text.StringBuilder();
            var table = new System.Text.StringBuilder();
            int climbs = 0, walls = 0, boundary = 0;
            // Kabul cizgisi: yuzey ayaktan DeckEntryTolerance yukarida olan rampa z'si (0,12 m). Sart: kare hizlari ayni sonucu verir;
            // TEK istisna: kare hizlarinin gecis z'leri bu cizgiyi kendi aralarinda sariyor (min <= 0,12 <= max) ve yayilim
            // <= SpreadMax. Neden: serit yayi (LaneMotor/Spring alt adimi) 144 Hz'de 30/60 Hz'den ~0,6 ms geride: gecis z'si 24 m/sn'de
            // +0,015 m (olculdu). Ikili esigin tam ustundeki nokta iki yone de dusebilir; iki sonuc da gecerli olmali (asagidaki kotu listesi).
            float foot = PlayerTuning.DeckEntryTolerance * RampLen / Top;
            const float SpreadMax = 0.02f;
            foreach (float speed in new[] { 12f, 24f })
            for (int k = -40; k <= 40; k++)
            {
                float issue = k * 0.05f;
                string first = null;
                bool mixed = false;
                float zMin = float.PositiveInfinity, zMax = float.NegativeInfinity;
                var line = new System.Text.StringBuilder(speed + " m/sn komut " + issue.ToString("+0.00;-0.00") + ":");
                foreach (int hz in Rates)
                {
                    yield return RunFoot(hz, speed, issue, r);
                    FootRun f = r[0];
                    line.Append(" " + hz + "Hz[" + f.Sig + " giris z " + f.EntryZ.ToString("0.000") + "]");
                    if (first == null) first = f.Sig;
                    else if (f.Sig != first) mixed = true;
                    zMin = Mathf.Min(zMin, f.EntryZ);
                    zMax = Mathf.Max(zMax, f.EntryZ);
                    if (f.InsideMeters > 0f || (f.Stumbles > 0 && f.Lane != 1) || (!f.Climbed && f.Stumbles != 1)) bad.AppendLine(line.ToString());
                    if (hz == 60) { if (f.Climbed) climbs++; else walls++; }
                }
                table.AppendLine(line.ToString());
                if (mixed)
                {
                    if (zMin <= foot && foot <= zMax && zMax - zMin <= SpreadMax) boundary++;
                    else mismatch.AppendLine(line.ToString());
                }
            }
            TestContext.WriteLine("[WAGON-FOOT]\n" + table);
            Debug.Log("[WagonGround] rampa ayagi tarama: cikis " + climbs + ", duvar " + walls + ", esik bandinda karisik " + boundary);
            Assert.LessOrEqual(boundary, 2, "esik bandinda karisik sonuc yalniz esik basina en cok bir nokta (12 ve 24 m/sn)");
            Assert.AreEqual(0, mismatch.Length, "kare hizlari arasinda farkli sonuc:\n" + mismatch);
            Assert.AreEqual(0, bad.Length, "govde ici kosu / ters seride itilme / duvarda Stumble != 1:\n" + bad);
            Assert.Greater(climbs, 0, "rampa ayagindan cikis ornegi var");
            Assert.Greater(walls, 0, "duvar ornegi var");
        }

        // ---- rampa ayagindan kabul edilen giris kolona girerken rampaya cikar (govde icinde kosma yok) ----

        [UnityTest, Timeout(600000)]
        public IEnumerator SideEntryAcceptedAtFoot_ClimbsWhenEnteringColumn_NeverInsideBody()
        {
            var r = new FootRun[1];
            int climbs = 0;
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            for (int k = -40; k <= -4; k++)
            {
                float issue = k * 0.05f;
                yield return RunFoot(hz, speed, issue, r);
                string tag = speed + " m/sn " + hz + " Hz komut " + issue;
                Assert.AreEqual(0f, r[0].InsideMeters, tag + ": govdenin icinde kosmadi");
                if (r[0].Climbed)
                {
                    climbs++;
                    Assert.AreEqual(0, r[0].Stumbles, tag + ": rampa ayagindan cikis cezasiz");
                }
            }
            Assert.Greater(climbs, 0, "kabul edilen giris ornegi");
        }

        // ---- kalkan acikken yan duvar: tek sayim (analitik temas emilir, yan kutu ikinci kez saymaz) ----

        [UnityTest]
        public IEnumerator Shield_SideWall_AbsorbedOnce_SideBoxDoesNotCountAgain()
        {
            int shield = 0;
            System.Action<GameObject> onShield = o => shield++;
            CollisionDetection.ShieldBlocked += onShield;
            CollisionDetection.CheckInvincible = () => true;
            try
            {
                foreach (int hz in Rates)
                {
                    shield = 0;
                    yield return MakePlayer(hz, 16f);
                    _ground.Add(new Deck(2, 10f, 80f, Top, RampLen, 0f), 0f);
                    GameObject wagon = Track(ObstacleFactory.Create(ObstacleKind.Wagon, 1));
                    ObstacleFactory.SetWagon(wagon, 70f, ObstacleFlags.RampFront);
                    wagon.transform.position = new Vector3(GroundField.LaneX(2), 0f, 10f);
                    Physics.SyncTransforms();
                    for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                    InputManager.Inject(InputCommand.LaneRight);
                    for (int i = 0; i < 2 * hz; i++) yield return null;
                    string tag = hz + " Hz";
                    Assert.AreEqual(1, shield, tag + ": kalkan tek kez emdi");
                    Assert.AreEqual(0f, Pos.x, 0.3f, tag + ": kaynak seride dondu");
                    Assert.AreEqual(0, _collided + _stumbles, tag + ": olum/sersemleme yok");
                }
            }
            finally
            {
                CollisionDetection.ShieldBlocked -= onShield;
                CollisionDetection.CheckInvincible = null;
            }
        }

        // ---- guverte ustu hizasinda (ayak >= 2,4) yandan giris guverteye iner; altinda Stumble (sessiz geri itme yok) ----

        private IEnumerator SideEntryAtFeet(float feet, int[] stumbles, int[] lane, float[] y)
        {
            yield return MakePlayer(60, 16f);
            _ground.Add(new Deck(2, 10f, 80f, Top, RampLen, 0f), 0f);
            for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
            InputManager.Inject(InputCommand.LaneRight);
            CharacterController cc = _player.player.GetComponent<CharacterController>();
            // Govde kolona degene dek ayak sabit tutulur (havada, yanal), sonra serbest.
            for (int i = 0; i < 120 && Pos.x < GroundField.LaneX(2) - 2.25f; i++)
            {
                cc.enabled = false;
                _player.player.transform.position = new Vector3(Pos.x, feet, Pos.z);
                cc.enabled = true;
                _player._verticalVelocity = 0f;
                yield return null;
            }
            for (int i = 0; i < 90; i++) yield return null;
            stumbles[0] = _stumbles;
            lane[0] = _player.LaneTarget;
            y[0] = Pos.y;
        }

        [UnityTest]
        public IEnumerator SideEntry_AtDeckTopBand_LandsOnDeck_Below_Stumbles()
        {
            var st = new int[1];
            var ln = new int[1];
            var y = new float[1];
            yield return SideEntryAtFeet(2.43f, st, ln, y);
            Assert.AreEqual(0, st[0], "ayak 2,43: yuzey temasi, Stumble yok");
            Assert.AreEqual(2, ln[0], "ayak 2,43: guverteye indi (geri itilmedi)");
            Assert.AreEqual(Top, y[0], 0.02f, "guvertede");
            yield return SideEntryAtFeet(2.30f, st, ln, y);
            Assert.AreEqual(1, st[0], "ayak 2,30: yan duvar Stumble");
            Assert.AreEqual(1, ln[0], "ayak 2,30: kaynak seride");
        }

        // ---- komsu guverteler: yandan geciste 0,6 m boslukta dusus/Landed yok ----

        [UnityTest]
        public IEnumerator AdjacentDecks_LateralCross_NoLanded_AllRates()
        {
            foreach (int hz in Rates)
            {
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 80f, RampLen, 0f);
                AddWagon(2, 10f, 80f, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                InputManager.Inject(InputCommand.LaneRight);
                float minY = float.PositiveInfinity;
                for (int i = 0; i < hz; i++)
                {
                    yield return null;
                    minY = Mathf.Min(minY, Pos.y);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(4f, Pos.x, 0.05f, tag + ": komsu guvertede");
                Assert.AreEqual(Top, minY, 0.02f, tag + ": boslukta dusmedi (" + minY + ")");
                Assert.AreEqual(0, _landed, tag + ": Landed 0");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": temas yok");
            }
        }

        // ---- kamera: uctan dususte sicrama yok ----

        [UnityTest]
        public IEnumerator Camera_EdgeDrop_NoJump_AllRates()
        {
            foreach (int hz in Rates)
            {
                float dt = 1f / hz;
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 50f, RampLen, 0f);
                MakeCamera();
                yield return null;
                yield return null;
                float baseY = _probe.CamY;
                for (int i = 0; i < 6000 && Pos.z < 49f; i++) yield return null;
                float prev = _probe.CamY, maxUp = 0f, maxRate = 0f;
                for (int i = 0; i < 3 * hz; i++)
                {
                    yield return null;
                    float d = _probe.CamY - prev;
                    prev = _probe.CamY;
                    if (_landed == 0) maxUp = Mathf.Max(maxUp, d);
                    maxRate = Mathf.Max(maxRate, Mathf.Abs(d) / dt);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(1, _landed, tag + ": indi");
                Assert.Less(maxUp, 1e-3f, tag + ": dusus boyunca kamera yukari sicramadi (" + maxUp + ")");
                Assert.Less(maxRate, 12f, tag + ": kamera hizi yay sinirinda (" + maxRate + " m/sn)");
                Assert.AreEqual(0f, _probe.CamY - baseY, 0.05f, tag + ": kamera tabana dondu");
            }
        }

        // ---- guverteden ziplayip uctan yere inis ----

        [UnityTest]
        public IEnumerator JumpFromDeck_PastEnd_LandsOnGround_AllRates()
        {
            float g = -Physics.gravity.y;
            float v0 = PlayerTuning.BaseJumpForce;
            float expected = (v0 + Mathf.Sqrt(v0 * v0 + 2f * g * Top)) / g; // 2,5 m'den 6 m/sn ziplama: ~1,537 sn
            foreach (int hz in Rates)
            {
                float dt = 1f / hz;
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 40f, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 36f; i++) yield return null;
                InputManager.Inject(InputCommand.Jump);
                float t = 0f, apex = 0f;
                for (int i = 0; i < 3 * hz && _landed == 0; i++)
                {
                    yield return null;
                    t += dt;
                    apex = Mathf.Max(apex, Pos.y);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(1, _landed, tag + ": tek Landed (kosu boyunca)");
                Assert.AreEqual(0f, Pos.y, 1e-3f, tag + ": yerde");
                Assert.Greater(Pos.z, 40f, tag + ": guverte ucunu gecti");
                Assert.AreEqual(Top + v0 * v0 / (2f * g), apex, 0.05f, tag + ": tepe");
                Assert.AreEqual(expected, t, 0.02f + dt, tag + ": havada kalma (" + t + ")");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": hasar yok");
            }
        }

        // ---- guvertede egilme ----

        [UnityTest]
        public IEnumerator SlideOnDeck_StaysOnDeck_StandsUp()
        {
            yield return MakePlayer(60, 16f);
            AddWagon(1, 10f, 80f, RampLen, 0f);
            for (int i = 0; i < 4000 && Pos.z < 25f; i++) yield return null;
            InputManager.Inject(InputCommand.Slide);
            yield return null;
            Assert.IsTrue(_player.IsSliding, "guvertede hemen egildi (dalis degil)");
            float minY = float.PositiveInfinity, maxY = 0f;
            for (int i = 0; i < 90 && _player.IsSliding; i++)
            {
                yield return null;
                minY = Mathf.Min(minY, Pos.y);
                maxY = Mathf.Max(maxY, Pos.y);
            }
            Assert.IsFalse(_player.IsSliding, "egilme bitti, kalkti");
            Assert.AreEqual(Top, minY, 0.02f, "egilirken guvertede");
            Assert.AreEqual(Top, maxY, 0.02f, "egilirken guvertede");
            Assert.AreEqual(0, _landed + _stumbles + _collided, "inis/temas yok");
        }

        // ---- yol collider'i (CharacterController isGrounded/skinWidth/stepOffset) ile ayni sonuc ----

        [UnityTest]
        public IEnumerator WithRoadCollider_ClimbAndEdgeDrop_SameOutcome_AllRates()
        {
            foreach (int hz in Rates)
            {
                float dt = 1f / hz;
                yield return MakePlayer(hz, 16f);
                var road = Track(new GameObject("Road"));
                BoxCollider rc = road.AddComponent<BoxCollider>();
                rc.size = new Vector3(40f, 1f, 400f);
                road.transform.position = new Vector3(0f, -0.5f, 150f);
                Physics.SyncTransforms();
                AddWagon(1, 10f, 40f, RampLen, 0f);
                float topMin = float.PositiveInfinity, topMax = 0f, maxV = float.NegativeInfinity, t = 0f, t0 = -1f, tLand = -1f;
                int landedAtDeck = -1; // collider'a ilk yerlesme bir Landed verebilir (taban davranisi): guverteden sonrasi sayilir
                for (int i = 0; i < 8000 && tLand < 0f; i++)
                {
                    yield return null;
                    t += dt;
                    if (Pos.z > 10f && Pos.z < 40f) maxV = Mathf.Max(maxV, _player._verticalVelocity);
                    if (Pos.z > 17f && Pos.z < 39f)
                    {
                        topMin = Mathf.Min(topMin, Pos.y);
                        topMax = Mathf.Max(topMax, Pos.y);
                    }
                    if (Pos.z > 20f && Pos.y >= Top - 1e-4f)
                    {
                        t0 = t;
                        landedAtDeck = _landed;
                    }
                    else if (landedAtDeck >= 0 && _landed > landedAtDeck) tLand = t;
                }
                string tag = hz + " Hz";
                Assert.AreEqual(Top, topMin, 0.02f, tag + ": collider'la tepede (alt)");
                Assert.AreEqual(Top, topMax, 0.02f, tag + ": collider'la tepede (ust)");
                Assert.LessOrEqual(maxV, 0f, tag + ": firlatma yok");
                Assert.AreEqual(PassabilityTuning.DeckDropSeconds, tLand - t0, 0.02f + dt, tag + ": dusus suresi (" + (tLand - t0) + ")");
                for (int i = 0; i < 10; i++) yield return null;
                Assert.AreEqual(0f, Pos.y, 0.1f, tag + ": yol collider'inda duruyor (y " + Pos.y + ")");
                Assert.AreEqual(landedAtDeck + 1, _landed, tag + ": uctan iniste tek Landed");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": temas yok");
                int before = _landed;
                InputManager.Inject(InputCommand.Jump);
                for (int i = 0; i < 3 * hz && _landed == before; i++) yield return null;
                Assert.AreEqual(before + 1, _landed, tag + ": collider ustunde normal ziplama iner");
                Assert.AreEqual(0f, Pos.y, 0.1f, tag + ": ziplamadan sonra yolda");
            }
        }

        // ---- Ground null: ayni senaryoda bos alanla kare kare ayni (eski yol birebir) ----

        private IEnumerator Record(bool nullGround, List<Vector3> trace)
        {
            yield return MakePlayer(60, 12f);
            if (nullGround) _player.Ground = null;
            for (int i = 0; i < 200; i++)
            {
                if (i == 10) InputManager.Inject(InputCommand.Jump);
                if (i == 100) InputManager.Inject(InputCommand.LaneRight);
                if (i == 120) InputManager.Inject(InputCommand.Slide);
                if (i == 170) InputManager.Inject(InputCommand.Jump);
                yield return null;
                trace.Add(Pos);
            }
        }

        [UnityTest]
        public IEnumerator GroundNull_SameAsEmptyField_FrameByFrame()
        {
            var a = new List<Vector3>();
            var b = new List<Vector3>();
            yield return Record(true, a);
            Assert.AreEqual(0f, _player.FloorY, 0f, "Ground null: FloorY = groundY");
            int landedA = _landed;
            yield return Record(false, b);
            int landedB = _landed;
            float apex = 0f, worst = 0f;
            for (int i = 0; i < a.Count; i++)
            {
                if (i < 100) apex = Mathf.Max(apex, a[i].y);
                worst = Mathf.Max(worst, (a[i] - b[i]).magnitude);
            }
            float g = -Physics.gravity.y;
            Assert.AreEqual(PlayerTuning.BaseJumpForce * PlayerTuning.BaseJumpForce / (2f * g), apex, 0.02f, "eski ziplama tepesi");
            Assert.GreaterOrEqual(landedA, 1, "eski yol iner");
            Assert.AreEqual(landedA, landedB, "ayni inis sayisi");
            Assert.Less(worst, 1e-4f, "kare kare ayni konum (en buyuk fark " + worst + ")");
            Assert.AreEqual(0f, a[99].y, 1e-4f, "eski yol yerde");
        }
    }

    /// <summary>Test probu: CameraFollow (0) ve CameraJuice (50) sonrasi ayni karenin kamera y'si ve oyuncu zemini.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CamProbe : MonoBehaviour
    {
        public PlayerController Player;
        public float CamY, Floor, Z;

        private void LateUpdate()
        {
            CamY = transform.position.y;
            Floor = Player != null ? Player.FloorY : 0f;
            Z = Player != null ? Player.player.transform.position.z : 0f;
        }
    }
}
