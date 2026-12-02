using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Tests.Variety;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Wagon
{
    /// <summary>
    /// Vagon uctan uca: GERCEK Level sahnesi (GameWiring + PlayerController + WorldStreamer + CameraFollow, GPU'lu).
    /// Dunya bolge 2'nin basindan (StartMeters 600) akar; VarietyBot vagon ogreticisinin (W_Tut_Wagon) onundeki son engele dek
    /// oynar, sonra test orta seride gecer ve dokunmadan kosar: rampa, guverte (9 coin), rampasiz uctan dusus, inis.
    /// Hiz egrisi t = 0'a sabitlenir (ogretici kalibi composer'da yalniz ~15 m/sn altinda secilir: yaklasma 12 m/sn,
    /// 24 m/sn olcumunde hiz ogretici parcasi kurulduktan sonra yukseltilir).
    /// Ek senaryolar: (a) yerden rampanin YANINA serit degistirerek giris (Crash yok; siki olcut: govdeden gecmez, kaynak seride
    /// doner, tekrarlanabilir), (b) guverteden yana inis, (c) guverteden ziplayip uctan ote inis.
    /// Mutasyonlar (elle denendi): GameWiring'de Player.Ground baglanmazsa ana test kirmizi; WagonsEnabled
    /// acilmazsa ana test kirmizi; rampa yan kutusu 0,7 m genislige donerse (a) kirmizi.
    /// </summary>
    public class WagonEndToEndTests
    {
        private const float Top = PassabilityTuning.DeckTopY;
        private const int Seed = 4242;
        private int _seed = Seed;

        private GameWiring _w;
        private int _landed, _jumped, _deckCoins, _coins, _shieldBlocks;
        private System.Action _onLanded, _onJumped;
        private System.Action<GameObject> _onCoin, _onShield;
        private float _speed;

        // Ogretici vagonun dunya z'leri.
        private float _rampZ, _flatZ, _endZ;
        private Deck _deck;
        private float _deckChunkZ;

        [SetUp]
        public void SetUp()
        {
            _onLanded = () => _landed++;
            _onJumped = () => _jumped++;
            _onCoin = c =>
            {
                _coins++;
                if (c == null) return;
                Vector3 cp = c.transform.position;
                if (cp.y >= Top && cp.z >= _flatZ - 0.05f && cp.z <= _endZ) _deckCoins++; // duz guverte (rampa coin'leri haric)
            };
            _onShield = o => _shieldBlocks++;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Unsubscribe();
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private void Subscribe()
        {
            PlayerEvents.Landed += _onLanded;
            PlayerEvents.Jumped += _onJumped;
            CollisionDetection.CollidedCoin += _onCoin;
            CollisionDetection.ShieldBlocked += _onShield;
        }

        private void Unsubscribe()
        {
            PlayerEvents.Landed -= _onLanded;
            PlayerEvents.Jumped -= _onJumped;
            CollisionDetection.CollidedCoin -= _onCoin;
            CollisionDetection.ShieldBlocked -= _onShield;
        }

        private PlayerController P => _w.Player;
        private Vector3 Pos => _w.Player.player.transform.position;
        private bool Playing => GameLogic._gameState == GameLogic.GameState.Playing;

        // Hiz egrisi t = 0'da (12 m/sn) sabit; carpanla hedef hiz (sersemleme carpani ayrica).
        private void PinSpeed()
        {
            P.DebugSetRunSeconds(0f);
            P.SpeedFactor = _speed / PlayerTuning.MinSpeed;
        }

        private IEnumerator Boot(int hz)
        {
            Time.captureDeltaTime = 1f / hz;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            _w = FindWiring();
            UseMemorySave(_w.Ui);
            yield return Frames(10);
            // Baglama (vagon): kaliplar acik, oyuncu zemini dunyanin GroundField'i.
            Assert.IsTrue(_w.World.WagonsEnabled, "GameWiring vagon kaliplarini acti");
            Assert.AreSame(_w.World.Ground, P.Ground, "oyuncu zemini = WorldStreamer.Ground");
            _w.World.PowerUpsEnabled = false; // miknatis/kalkan olcumu bozmasin
            _w.World.StartMeters = ZoneRules.ZoneMeters;
            _speed = PlayerTuning.MinSpeed;
            PinSpeed();
            _w.World.Begin(_seed);
            yield return null;
            Subscribe();
        }

        // VarietyBot ogretici parcasi kurulana dek oynar; parca bulununca vagonun dunya z'leri kaydedilir.
        private IEnumerator ApproachTutorial(VarietyBot bot)
        {
            bool found = false;
            for (int f = 0; f < 60000 && !found; f++)
            {
                PinSpeed();
                bot.Step();
                yield return null;
                Assert.IsTrue(Playing, "yaklasmada kosu bitmedi (bot " + bot.RecentActions + ")");
                foreach (WorldStreamer.ActiveChunk c in _w.World.ActiveChunks)
                {
                    if (c.Meta.Decks.Count == 0) continue;
                    _deck = c.Meta.Decks[0];
                    _deckChunkZ = c.StartZ;
                    _rampZ = c.StartZ + _deck.ZStart;
                    _flatZ = _rampZ + _deck.RampFrontLen;
                    _endZ = c.StartZ + _deck.ZEnd;
                    Assert.AreEqual(1, _deck.Lane, "ilk vagon ogretici: orta serit (" + c.Meta.Id + ")");
                    StringAssert.StartsWith(PatternLibrary.WagonTutorial.Id, c.Meta.PatternId, "bolge 2'nin ilk vagonu ogretici");
                    found = true;
                    break;
                }
                Assert.Less(Pos.z, 2000f, "ogretici 2000 m icinde gelmedi");
            }
            Assert.IsTrue(found, "ogretici parcasi bulundu");
        }

        // Rampadan once gelen son engelin (her serit, vagon haric) dunya zEnd'i.
        private float LastHazardBeforeRamp()
        {
            float last = float.MinValue;
            foreach (WorldStreamer.ActiveChunk c in _w.World.ActiveChunks)
                foreach (ChunkObstacle o in c.Meta.Obstacles)
                {
                    if (o.Kind == ObstacleKind.Wagon) continue;
                    if (c.StartZ + o.ZStart < _rampZ) last = Mathf.Max(last, c.StartZ + o.ZEnd);
                }
            return last;
        }

        private IEnumerator BotUntil(VarietyBot bot, float z)
        {
            for (int f = 0; f < 60000 && Pos.z < z; f++)
            {
                PinSpeed();
                bot.Step();
                yield return null;
                Assert.IsTrue(Playing, "bot son engele dek kosu bitmedi (" + bot.RecentActions + ")");
            }
        }

        private void SteerTo(int lane)
        {
            if (P.LaneTarget == lane) return;
            InputManager.Inject(lane < P.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
        }

        private CameraFollow Cam => _w.GameCamera.GetComponent<CameraFollow>();

        private static readonly int[] Rates = { 30, 60, 144 };

        /// <summary>(a) Govdenin icinde ardisik bu kadar (m) kosmak kabul edilemez sayilir (sersemleme geri itmesindeki dokunus degil).</summary>
        private const float InsideRunMeters = 1.5f;

        // ---------------------------------------------------------------- ana senaryo

        [UnityTest, Timeout(1800000)]
        public IEnumerator Tutorial_RampDeckEdgeDrop_NoContact_9DeckCoins_CameraRisesAndReturns_AllRatesAndSpeeds()
        {
            var report = new System.Text.StringBuilder();
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            {
                string tag = speed + " m/sn " + hz + " Hz";
                yield return Boot(hz);
                var bot = new VarietyBot(_w.World, P);
                yield return ApproachTutorial(bot);
                yield return BotUntil(bot, LastHazardBeforeRamp() + PlayerTuning.Radius + 0.3f);
                Assert.Less(Pos.z, _rampZ - 4f, tag + ": rampadan once serit degisimine yer var (pz " + Pos.z + " rampa " + _rampZ + ")");
                _speed = speed;

                int stumble0 = P.Stumble.StumbleCount;
                _landed = _jumped = _deckCoins = _coins = _shieldBlocks = 0;
                float maxY = 0f, maxRise = 0f, laneErrAtRamp = -1f, leftDeckT = -1f, landT = -1f, t = 0f, flatMin = float.MaxValue;
                int landedAfterEdge = -1;
                bool left = false, down = false;
                float stopZ = float.MaxValue;
                for (int f = 0; f < 20000 && Pos.z < stopZ; f++)
                {
                    PinSpeed();
                    SteerTo(1);
                    yield return null;
                    t += Time.deltaTime;
                    Assert.IsTrue(Playing, tag + ": kosu bitmedi (Crash yok) @z " + Pos.z.ToString("0.00") + " y " + Pos.y.ToString("0.00"));
                    Vector3 p = Pos;
                    if (laneErrAtRamp < 0f && p.z >= _rampZ) laneErrAtRamp = Mathf.Abs(p.x - GroundField.LaneX(1));
                    maxY = Mathf.Max(maxY, p.y);
                    maxRise = Mathf.Max(maxRise, Cam.Rise);
                    if (p.z > _flatZ + 0.5f && p.z < _endZ - 0.5f) flatMin = Mathf.Min(flatMin, p.y);
                    if (!left && p.z > _endZ && p.y < Top - 1e-3f) { left = true; leftDeckT = t; landedAfterEdge = _landed; }
                    if (left && !down && p.y <= 1e-3f) { down = true; landT = t; stopZ = p.z + 3f; }
                }
                Assert.IsTrue(down, tag + ": uctan dusup indi");
                int stumbles = P.Stumble.StumbleCount - stumble0;
                float fall = landT - leftDeckT;
                string line = tag + ": tepe y " + maxY.ToString("F3") + ", guverte min y " + flatMin.ToString("F3") + ", guverte coin " + _deckCoins + "/" + _coins
                              + ", kamera yukselis en cok " + maxRise.ToString("F3") + ", dusus " + fall.ToString("F3") + " sn, Landed " + _landed
                              + " (uctan sonra " + (_landed - landedAfterEdge) + "), Jumped " + _jumped + ", Stumble " + stumbles + ", serit hatasi rampada " + laneErrAtRamp.ToString("F3");
                report.AppendLine(line);
                Debug.Log("[WAGON-E2E] " + line);

                Assert.Less(laneErrAtRamp, 0.3f, tag + ": rampaya orta seritten girdi");
                Assert.AreEqual(0, stumbles, tag + ": Stumble 0");
                Assert.AreEqual(0, _shieldBlocks, tag + ": kalkan/temas yok");
                Assert.AreEqual(Top, flatMin, 0.02f, tag + ": guvertede ayak 2,5'te (zemin baglandi)");
                Assert.LessOrEqual(maxY, Top + 0.02f, tag + ": tepede firlatma yok");
                Assert.AreEqual(9, _deckCoins, tag + ": guverte coin'leri (9) toplandi");
                Assert.AreEqual(0, _jumped, tag + ": ziplama yok");
                Assert.AreEqual(1, _landed - landedAfterEdge, tag + ": uctan inis tek Landed");
                Assert.AreEqual(Mathf.Sqrt(2f * Top / -Physics.gravity.y), fall, 2f / hz + 0.02f, tag + ": balistik dusus ~0,714 sn");
                if (speed <= 12f) Assert.AreEqual(Top, maxRise, 0.08f, tag + ": kamera ~2,5 m yukseldi");
                else Assert.Greater(maxRise, 1.2f, tag + ": kamera yukseldi (guverte 0,75 sn: yay oturmaz)");

                // Kamera geri iner: bot yeniden oynar, Rise ~0'a doner.
                bot.Reset();
                bool camDown = false;
                for (int f = 0; f < hz * 4 && !camDown; f++)
                {
                    PinSpeed();
                    bot.Step();
                    yield return null;
                    camDown = Cam.Rise < 0.05f;
                }
                Assert.IsTrue(camDown, tag + ": kamera geri indi (Rise " + Cam.Rise.ToString("F3") + ")");
                Unsubscribe();
                yield return UnloadAll();
            }
            Debug.Log("[WAGON-E2E] ozet\n" + report);
        }

        // ---------------------------------------------------------------- (a) yerden rampanin yanina giris

        private struct SideResult
        {
            public float Speed, Issue;
            public bool Crashed, Inside;
            public int Stumbles, FinalLane;
            public string Line;
            public string Sig;   // tekrarlanabilirlik imzasi: sonuc, Stumble, son serit, govde icinde en uzun kosu
        }

        // Komsu seritten (0) rampaya dogru serit degisimi; komut rampa basina gore farkli z'lerde (60 Hz; 12 ve 24 m/sn). Her denemede
        // sonuc (cezasiz rampaya cikis / Stumble / Crash), govde icinde ardisik en uzun kosu ve son serit kaydedilir.
        private IEnumerator SideEntrySweep(List<SideResult> results, int hz = 60, int seed = Seed)
        {
            _seed = seed;
            var report = new System.Text.StringBuilder();
            foreach (float speed in new[] { 12f, 24f })
            foreach (float issue in new[] { -2f, -1f, -0.5f, 0f, 0.5f, 1f, 1.5f, 3f, 4.5f })
            {
                yield return Boot(hz);
                var bot = new VarietyBot(_w.World, P);
                yield return ApproachTutorial(bot);
                yield return BotUntil(bot, LastHazardBeforeRamp() + PlayerTuning.Radius + 0.3f);
                _speed = speed;
                int stumble0 = P.Stumble.StumbleCount;
                // Once sol serit (bos), sonra komut z'sinde orta seride.
                bool issued = false, crashed = false, inside = false, onDeck = false;
                float insideZ = 0f, runStart = -1f, maxRun = 0f;
                var contacts = new System.Text.StringBuilder();
                System.Action<ContactInfo> onContact = c =>
                {
                    if (c.Kind != ObstacleKind.Wagon) return;
                    StrikeInput si = c.ToStrikeInput(PlayerTuning.Radius, false);
                    contacts.Append(" [temas yerel z " + (c.Pos.z - _rampZ).ToString("0.00") + " x " + c.Pos.x.ToString("0.00") + " giris x " + c.EntryPos.x.ToString("0.00")
                                    + " onceki z " + (c.PrevPos.z - _rampZ).ToString("0.00") + " y " + c.PrevPos.y.ToString("0.00") + " kutu x " + c.Box.center.x.ToString("0.00")
                                    + " z0 " + (c.Box.min.z - _rampZ).ToString("0.00") + " ust " + c.Box.max.y.ToString("0.00")
                                    + (StrikeClassifier.IsDeckSurfaceContact(si) ? " YUZEY" : " " + StrikeClassifier.Classify(si)) + "]");
                };
                PlayerEvents.ObstacleContact += onContact;
                for (int f = 0; f < 6000 && Pos.z < _endZ + 4f; f++)
                {
                    PinSpeed();
                    if (!issued)
                    {
                        if (Pos.z >= _rampZ + issue) { issued = true; SteerTo(1); }
                        else SteerTo(0);
                    }
                    yield return null;
                    if (!Playing) { crashed = true; break; }
                    Vector3 p = Pos;
                    float local = p.z - _deckChunkZ;
                    float profile = _deck.ProfileAt(local);
                    bool inX = Mathf.Abs(p.x - GroundField.LaneX(1)) < PassabilityTuning.DeckHalfWidth - PlayerTuning.Radius;
                    // Govde icinde: x vagonun icinde, ayak profilin 0,3 m altinda. Sersemleme geri itmesinde 1-2 karelik dokunus
                    // olur; yasak olan govdenin icinden KOSMAK (ardisik >= InsideRunMeters).
                    if (inX && profile > 0.6f && p.y < profile - 0.3f)
                    {
                        if (runStart < 0f) { runStart = p.z; if (!inside) insideZ = local - _deck.ZStart; }
                        maxRun = Mathf.Max(maxRun, p.z - runStart);
                        if (maxRun >= InsideRunMeters) inside = true;
                    }
                    else runStart = -1f;
                    if (inX && p.z > _flatZ + 1f && p.z < _endZ - 1f && p.y >= Top - 0.05f) onDeck = true;
                }
                int stumbles = P.Stumble.StumbleCount - stumble0;
                string res = crashed ? "Crash" : (stumbles > 0 ? "Stumble x" + stumbles : (onDeck ? "cezasiz rampaya cikis (guvertede)" : "cezasiz, guverteye cikmadi"));
                string line = "tohum " + seed + " " + hz + " Hz " + speed + " m/sn, komut rampa basi " + issue.ToString("+0.0;-0.0") + " m: " + res + ", govde icinde en uzun " + maxRun.ToString("0.0") + " m (rampa z " + insideZ.ToString("0.0") + "), son serit " + P.LaneTarget + (inside ? " | GOVDE ICINDE KOSTU" : "");
                PlayerEvents.ObstacleContact -= onContact;
                line += contacts.ToString();
                report.AppendLine(line);
                Debug.Log("[WAGON-E2E-A] " + line);
                string sig = speed + "/" + issue + ": " + res + " serit " + P.LaneTarget + " ic " + maxRun.ToString("0.0");
                results.Add(new SideResult { Speed = speed, Issue = issue, Crashed = crashed, Inside = inside, Stumbles = stumbles, FinalLane = P.LaneTarget, Line = line, Sig = sig });
                Unsubscribe();
                yield return UnloadAll();
            }
            Debug.Log("[WAGON-E2E-A] ozet\n" + report);
        }

        // (a) Kabul: hicbir zamanlamada Crash yok (rampa yan kutusu ince: ov <= 0,56 < 0,6). Diger sonuclar loglanir (Stumble cogunlukta;
        // 12 m/sn'de komut <= -1 m: cezasiz rampaya cikis). Rampa yan kutulari kapali: yandan giris analitik duvar.
        // Govdenin icinden kosma ve ters seride itilme: asagidaki A_Strict testi (artik varsayilan kosuda).
        [UnityTest, Timeout(1800000)]
        public IEnumerator A_SideEntryOntoRamp_FromGround_NeverCrashes()
        {
            var results = new List<SideResult>();
            yield return SideEntrySweep(results);
            var bad = new System.Text.StringBuilder();
            foreach (SideResult r in results)
                if (r.Crashed) bad.AppendLine(r.Line);
            Assert.AreEqual(0, bad.Length, "rampa yanina yerden giris Crash verdi:" + System.Environment.NewLine + bad);
        }

        // (a) Siki olcut: (1) yandan rampaya giris zemin vermez ve eskiden
        // durduran tek sey yan kutu tetikleyicisiydi (fizik adimi 0,02 sn: 24 m/sn'de kimi kosuda temas yok, oyuncu govdenin icinden
        // cezasiz ~22 m kosuyordu). Simdi PlayerController yan duvari GroundField'dan analitik yakalar (govde kolon kenarinda durur,
        // kaynak seride itilir, temas StrikeClassifier/StumbleState yolundan gecer). (2) BeginStumble geri itme yonunu temasin GIRIS
        // anindaki x'inden alir (gec temas karsi seride itmez). Kapsam: tohum x 30/60/144 Hz x 12/24 m/sn x 9 komut z'si; ayni kosul
        // ikinci kez kosulup imza (sonuc, serit, govde ici) birebir karsilastirilir.
        [UnityTest, Timeout(3600000)]
        public IEnumerator A_Strict_SideEntryStumble_PushesBackToSourceLane_NeverThroughBody()
        {
            var bad = new System.Text.StringBuilder();
            var all = new System.Text.StringBuilder();
            List<SideResult> first = null;
            foreach (int seed in new[] { Seed, 9001 })
            foreach (int hz in Rates)
            {
                var results = new List<SideResult>();
                yield return SideEntrySweep(results, hz, seed);
                if (seed == Seed && hz == 60) first = results;
                foreach (SideResult r in results)
                {
                    all.AppendLine(r.Line);
                    if (r.Crashed || r.Inside || (r.Stumbles > 0 && r.FinalLane != 0)) bad.AppendLine(r.Line);
                }
            }
            // Tekrarlanabilirlik: ayni tohum/kare hizi yeniden.
            var again = new List<SideResult>();
            yield return SideEntrySweep(again, 60, Seed);
            var diff = new System.Text.StringBuilder();
            for (int i = 0; i < again.Count; i++)
                if (first[i].Sig != again[i].Sig) diff.AppendLine(first[i].Sig + "  <>  " + again[i].Sig);
            TestContext.WriteLine("[WAGON-E2E-STRICT]\n" + all);
            Assert.AreEqual(0, bad.Length, "sersemleme kaynak serite (0) dondurmeli, govdeden gecmemeli, Crash yok:\n" + bad);
            Assert.AreEqual(0, diff.Length, "ayni tohum ve kosulda ayni sonuc:\n" + diff);
        }

        // ---------------------------------------------------------------- (b) guverteden yana inis

        [UnityTest, Timeout(1800000)]
        public IEnumerator B_SideDropFromDeck_Soft_NoStumble_OneLanded()
        {
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            {
                string tag = speed + " m/sn " + hz + " Hz";
                yield return Boot(hz);
                var bot = new VarietyBot(_w.World, P);
                yield return ApproachTutorial(bot);
                yield return BotUntil(bot, LastHazardBeforeRamp() + PlayerTuning.Radius + 0.3f);
                _speed = speed;
                int stumble0 = P.Stumble.StumbleCount;
                bool dropped = false, down = false;
                int landedAtDrop = 0;
                float issueZ = _flatZ + 3f;
                for (int f = 0; f < 20000 && !down; f++)
                {
                    PinSpeed();
                    if (Pos.z < issueZ) SteerTo(1);
                    else if (!dropped) { dropped = true; landedAtDrop = _landed; SteerTo(0); }
                    yield return null;
                    Assert.IsTrue(Playing, tag + ": kosu bitmedi @z " + Pos.z.ToString("0.00"));
                    if (dropped && Pos.y <= 1e-3f && Mathf.Abs(Pos.x - GroundField.LaneX(0)) < 0.3f) down = true;
                    Assert.Less(Pos.z, _endZ + 30f, tag + ": yana indi");
                }
                // Inis oturana dek birkac kare.
                for (int f = 0; f < hz / 4; f++) { PinSpeed(); yield return null; }
                int stumbles = P.Stumble.StumbleCount - stumble0;
                Debug.Log("[WAGON-E2E-B] " + tag + ": Stumble " + stumbles + ", Landed " + (_landed - landedAtDrop) + ", kalkan " + _shieldBlocks + ", inis z " + Pos.z.ToString("0.0") + " (guverte sonu " + _endZ.ToString("0.0") + ")");
                Assert.AreEqual(0, stumbles, tag + ": yana inis Stumble 0");
                Assert.AreEqual(0, _shieldBlocks, tag + ": temas yok");
                Assert.AreEqual(1, _landed - landedAtDrop, tag + ": tek Landed");
                Assert.AreEqual(0, P.LaneTarget, tag + ": sol seritte kaldi (geri itilmedi)");
                Unsubscribe();
                yield return UnloadAll();
            }
        }

        // ---------------------------------------------------------------- (c) guverteden ziplayip uctan ote inis

        [UnityTest, Timeout(1800000)]
        public IEnumerator C_JumpOffDeckEnd_LandsBeyond_NoDamage()
        {
            foreach (float speed in new[] { 12f, 24f })
            {
                string tag = speed + " m/sn 60 Hz";
                yield return Boot(60);
                var bot = new VarietyBot(_w.World, P);
                yield return ApproachTutorial(bot);
                yield return BotUntil(bot, LastHazardBeforeRamp() + PlayerTuning.Radius + 0.3f);
                _speed = speed;
                int stumble0 = P.Stumble.StumbleCount;
                bool jumped = false, down = false;
                float jumpZ = _endZ - speed * 0.3f, maxY = 0f, landZ = 0f;
                int landed0 = 0;
                for (int f = 0; f < 20000 && !down; f++)
                {
                    PinSpeed();
                    SteerTo(1);
                    if (!jumped && Pos.z >= jumpZ) { jumped = true; landed0 = _landed; InputManager.Inject(InputCommand.Jump); }
                    yield return null;
                    Assert.IsTrue(Playing, tag + ": kosu bitmedi @z " + Pos.z.ToString("0.00"));
                    maxY = Mathf.Max(maxY, Pos.y);
                    if (jumped && Pos.z > _endZ && Pos.y <= 1e-3f) { down = true; landZ = Pos.z; }
                    Assert.Less(Pos.z, _endZ + 60f, tag + ": indi");
                }
                for (int f = 0; f < 15; f++) { PinSpeed(); yield return null; }
                int stumbles = P.Stumble.StumbleCount - stumble0;
                Debug.Log("[WAGON-E2E-C] " + tag + ": tepe y " + maxY.ToString("F2") + ", inis z uctan " + (landZ - _endZ).ToString("0.0") + " m, Landed " + (_landed - landed0) + ", Jumped " + _jumped + ", Stumble " + stumbles);
                Assert.Greater(maxY, Top + 1.2f, tag + ": guverteden ziplandi (tepe guverte + ziplama)");
                Assert.Greater(landZ - _endZ, 2f, tag + ": uctan ote indi");
                Assert.AreEqual(0, stumbles, tag + ": Stumble 0");
                Assert.AreEqual(0, _shieldBlocks, tag + ": temas yok");
                Assert.AreEqual(1, _landed - landed0, tag + ": tek Landed");
                Unsubscribe();
                yield return UnloadAll();
            }
        }
    }
}
