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
    /// Fever + vagon (WagonGroundPlayTests kurulumu: oyuncu = PlayerController + CollisionDetection
    /// + Pufo, zemin GroundField, gercek vagon ObstacleFactory.Create(Wagon)). Fever seviyesi FeverBoost.LevelSource ile.
    /// Her olcum 30/60/144 Hz. Fever dokunulmaz ama vagon govdesinden GECMEZ (analitik duvar x kiskaci surer); guverte
    /// yuzeyi ve vagon yan kutusu temasi Bump sayilmaz.
    /// </summary>
    public class WagonFeverPlayTests
    {
        private static readonly int[] Rates = { 30, 60, 144 };
        private const float Top = PassabilityTuning.DeckTopY;
        private const float RampLen = PassabilityTuning.DeckRampMeters;

        private readonly List<GameObject> _made = new List<GameObject>();
        private PlayerController _player;
        private GroundField _ground;
        private int _stumbles, _collided, _landed, _level;
        private System.Action<float, float> _onStumble;
        private System.Action _onCollided, _onLanded;
        private System.Func<bool> _savedInvincible;

        [SetUp]
        public void SetUp()
        {
            PlayerEvents.ClearAll();
            FeverEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _onStumble = (z, v) => _stumbles++;
            _onCollided = () => _collided++;
            _onLanded = () => _landed++;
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
            FeverEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            Clean();
        }

        private void Clean()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private IEnumerator MakePlayer(int hz, float speed)
        {
            Clean();
            PlayerEvents.ClearAll();
            _stumbles = _collided = _landed = 0;
            PlayerEvents.StumbleStarted += _onStumble;
            PlayerEvents.Landed += _onLanded;
            Time.captureDeltaTime = 1f / hz;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            GameObject p = new GameObject("WagonFeverPlayer");
            _made.Add(p);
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
            pc.Fever.LevelSource = () => _level;
            pc.Fever.RemainingSource = () => 5.0;
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
            pc.SpeedFactor = speed / PlayerTuning.MinSpeed;
        }

        // Gercek vagon (fabrika: guverte ust yuzu, yan kutular) + ayni guverte zemin alaninda.
        private void AddWagon(int lane, float zStart, float length, byte flags, float rampFront, float rampBack)
        {
            _ground.Add(new Deck(lane, zStart, zStart + length, Top, rampFront, rampBack), 0f);
            GameObject wagon = ObstacleFactory.Create(ObstacleKind.Wagon, 1);
            _made.Add(wagon);
            ObstacleFactory.SetWagon(wagon, length, flags);
            wagon.transform.position = new Vector3(GroundField.LaneX(lane), 0f, zStart);
            Physics.SyncTransforms();
        }

        private Vector3 Pos => _player.player.transform.position;

        // KIRILIR (mutasyon): ResolveAnalyticContact Fever korumasi kaldirilirsa (yandan giris Stumble); Fever kontrolu yan kutu
        // ayiklamasinin onune alinirsa (iki bump); duvar
        // Fever'da govdeyi birakirsa (vagonun icine girer).
        [UnityTest]
        public IEnumerator Fever_SideEntry_NoPenalty_NeverInsideBody_BackToSourceLane_AllRates()
        {
            float edge = PassabilityTuning.DeckHalfWidth + PlayerTuning.Radius;
            foreach (int hz in Rates)
            {
                _level = 1;
                yield return MakePlayer(hz, 16f);
                AddWagon(2, 10f, 70f, ObstacleFlags.RampFront, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                InputManager.Inject(InputCommand.LaneRight);
                float maxX = float.NegativeInfinity, maxY = 0f;
                for (int i = 0; i < 2 * hz; i++)
                {
                    yield return null;
                    maxX = Mathf.Max(maxX, Pos.x);
                    maxY = Mathf.Max(maxY, Pos.y);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(0, _stumbles, tag + ": Fever'da yandan giris Stumble yok");
                Assert.AreEqual(0, _collided, tag + ": olum yok");
                Assert.IsFalse(_player.Stumble.IsRecovering, tag + ": toparlanma yok (Caught yolu yok)");
                Assert.LessOrEqual(maxX, GroundField.LaneX(2) - edge + 1e-3f, tag + ": govde vagonun icine girmedi (" + maxX + ")");
                Assert.Less(maxY, 0.05f, tag + ": guverteye ziplamadi");
                Assert.AreEqual(0f, Pos.x, 0.3f, tag + ": kaynak seride dondu");
                Assert.AreEqual(1, _player.Fever.Bumps, tag + ": tek yumusak bump (duvar); yan kutu ikinci kez sayilmaz");
            }
        }

        // KIRILIR: rampa/guverte/arka rampa kosusunda Fever Bump ya da ceza uretirse. (Not: guvertede tetikleyici temasi
        // olusmadigi olculdu; "Fever kontrolu ayiklamanin onune" sira mutasyonunu bu test degil, yandan giris testi yakalar.)
        [UnityTest]
        public IEnumerator Fever_RampAndDeckRun_NoBumpSpam_AllRates()
        {
            foreach (int hz in Rates)
            {
                _level = 1;
                yield return MakePlayer(hz, 20f);
                AddWagon(1, 10f, 40f, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack), RampLen, RampLen);
                float maxY = 0f;
                for (int i = 0; i < 6000 && Pos.z < 55f; i++)
                {
                    yield return null;
                    maxY = Mathf.Max(maxY, Pos.y);
                }
                string tag = hz + " Hz";
                Assert.AreEqual(Top, maxY, 0.03f, tag + ": rampadan guverteye cikti");
                Assert.AreEqual(0, _player.Fever.Bumps, tag + ": guverte yuzeyi/yan kutu Bump sayilmaz");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": ceza yok");
                Assert.AreEqual(0f, Pos.y, 1e-3f, tag + ": arka rampadan yere indi");
            }
        }

        // KIRILIR: Fever'da guverteden yana inis ya da rampasiz uctan dusus ceza/bump uretirse.
        [UnityTest]
        public IEnumerator Fever_DeckLateralExit_And_EndDrop_NoPenalty_AllRates()
        {
            foreach (int hz in Rates)
            {
                _level = 2;
                yield return MakePlayer(hz, 16f);
                AddWagon(1, 10f, 40f, ObstacleFlags.RampFront, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                string tag = hz + " Hz";
                Assert.AreEqual(Top, Pos.y, 0.03f, tag + ": guvertede");
                InputManager.Inject(InputCommand.LaneRight);
                for (int i = 0; i < 2 * hz && !(Pos.y <= 1e-3f && Pos.x > 3.5f); i++) yield return null;
                Assert.LessOrEqual(Pos.y, 1e-3f, tag + ": yana indi");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": yana iniste ceza yok");

                // Uctan dusus: ilk vagonu gectikten sonra (yaninda serit degisimi yan duvara carpar) orta seride donup ikinci
                // vagonun rampasiz ucundan duser.
                for (int i = 0; i < 4000 && Pos.z < 54f; i++) yield return null;
                InputManager.Inject(InputCommand.LaneLeft);
                float z2 = Pos.z + 16f;
                AddWagon(1, z2, 25f, ObstacleFlags.RampFront, RampLen, 0f);
                float endZ = z2 + 25f;
                bool onTop = false;
                for (int i = 0; i < 6000 && Pos.z < endZ + 12f; i++)
                {
                    yield return null;
                    onTop |= Pos.y > Top - 0.03f;
                }
                Assert.IsTrue(onTop, tag + ": ikinci guverteye cikti");
                Assert.LessOrEqual(Pos.y, 1e-3f, tag + ": uctan dusup yere indi");
                Assert.AreEqual(0, _stumbles + _collided, tag + ": uctan dususte ceza yok");
                Assert.AreEqual(0, _player.Fever.Bumps, tag + ": bump yok");
            }
        }

        // Rampasiz vagon onu: Fever'siz on yuz temasi Crash (pozitif kontrol); Fever'da ceza yok ve Pufo govdenin icinden
        // GECMEZ: on yuzu gectigi ilk karede ayak guverte ustunde (tek karede cikis: gorunur sicrama, kalkanla ayni; kabul),
        // govde boyunca guvertede kalir.
        // KIRILIR: Fever'da oyuncu vagonun icinde (y < ust) kosarsa ya da on yuz temasi ceza verirse.
        [UnityTest]
        public IEnumerator Fever_RamplessFront_ClimbsInOneFrame_NeverInsideBody_AllRates()
        {
            foreach (float speed in new[] { 12f, 24f })
            foreach (int hz in Rates)
            {
                _level = 1;
                yield return MakePlayer(hz, speed);
                const float front = 20f, length = 30f;
                AddWagon(1, front, length, 0, 0f, 0f);
                float minYInside = float.PositiveInfinity;
                int framesInside = 0;
                for (int i = 0; i < 8000 && Pos.z < front + length - 2f && _collided == 0; i++)
                {
                    yield return null;
                    // Govde araligi: ayak noktasi on yuzun yaricap kadar ilerisinde ve uctan once.
                    if (Pos.z > front + PlayerTuning.Radius && Pos.z < front + length - 0.5f)
                    {
                        framesInside++;
                        minYInside = Mathf.Min(minYInside, Pos.y);
                    }
                }
                string tag = speed + " m/sn " + hz + " Hz";
                Assert.AreEqual(0, _collided, tag + ": Fever'da on yuz olum degil");
                Assert.AreEqual(0, _stumbles, tag + ": Stumble yok");
                Assert.Greater(framesInside, 0, tag + ": govde araliginda kosuldu");
                Assert.GreaterOrEqual(minYInside, Top - 0.03f, tag + ": govdenin icinden gecmedi, guvertede (" + minYInside + ")");
            }

            // Pozitif kontrol: Fever'siz ayni on yuz olumcul.
            _level = 0;
            yield return MakePlayer(60, 12f);
            AddWagon(1, 20f, 30f, 0, 0f, 0f);
            for (int i = 0; i < 600 && _collided == 0; i++) yield return null;
            Assert.AreEqual(1, _collided, "Fever'siz rampasiz on yuz = Crash");
        }

        // Fever bitti, hiz yayi donerken (kuyruk dokunulmazligi) vagona yandan giris: ceza yok, govde disarida; kuyruk bitince
        // ayni giris yine Stumble (pozitif kontrol). KIRILIR: kuyruk dokunulmazligi vagon duvarinda islemezse.
        [UnityTest]
        public IEnumerator FeverTail_SideEntry_NoPenalty_ThenPenaltyAfterTail_AllRates()
        {
            float edge = PassabilityTuning.DeckHalfWidth + PlayerTuning.Radius;
            foreach (int hz in Rates)
            {
                _level = 3;
                yield return MakePlayer(hz, 16f);
                AddWagon(2, 10f, 120f, ObstacleFlags.RampFront, RampLen, 0f);
                for (int i = 0; i < 4000 && Pos.z < 30f; i++) yield return null;
                _level = 0; // Fever bitti
                yield return null;
                string tag = hz + " Hz";
                InputManager.Inject(InputCommand.LaneRight);
                bool contactInTail = false;
                float maxX = float.NegativeInfinity;
                for (int i = 0; i < hz && _player.Fever.Bumps == 0; i++)
                {
                    yield return null;
                    maxX = Mathf.Max(maxX, Pos.x);
                }
                contactInTail = _player.Fever.Bumps > 0;
                for (int i = 0; i < hz; i++) { yield return null; maxX = Mathf.Max(maxX, Pos.x); }
                Assert.AreEqual(0, _stumbles + _collided, tag + ": kuyrukta yandan giris cezasiz");
                Assert.IsTrue(contactInTail, tag + ": temas kuyruk icinde oldu (bump)");
                Assert.LessOrEqual(maxX, GroundField.LaneX(2) - edge + 1e-3f, tag + ": govde vagonun icine girmedi");

                for (int i = 0; i < 2 * hz && _player.Fever.Invulnerable; i++) yield return null;
                Assert.IsFalse(_player.Fever.Invulnerable, tag + ": kuyruk bitti");
                InputManager.Inject(InputCommand.LaneRight);
                for (int i = 0; i < 2 * hz && _stumbles == 0; i++) yield return null;
                Assert.AreEqual(1, _stumbles, tag + ": kuyruk bitince yandan giris yine Stumble");
            }
        }
    }
}
