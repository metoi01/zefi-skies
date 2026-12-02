using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Wagon
{
    /// <summary>
    /// Tasarim karari: vagona USTTEN temas guverte yuzeyidir (CollisionDetection, StrikeClassifier.IsDeckSurfaceContact ile
    /// siniflamadan yok sayar). Sahnesiz, belirleyici kurulum (WagonGroundPlayTests gibi: gercek PlayerController + CollisionDetection
    /// + Pufo, GroundField guvertesi): guvertede kosan oyuncunun ayagi, ustu ayaktan 0,05 m yukaridaki bir tetikleyici kutuya girer;
    /// onceki ayak &gt;= ust - 0,1: ustten temas. Tur Wagon: Stumble yok, kalkan halkasi yok. Ayni kutu Block
    /// turunde: Stumble (diger engellerde ustten giris Stumble kalir). Gercek oyunda bu temas nadir (yan duvar ustu 2,4 &lt; guverte,
    /// rampa yan kutusu ince); kural guvenlik agidir.
    /// Mutasyon (elle denendi): CollisionDetection'daki ayiklama kaldirilinca Wagon durumunda Stumble 1 -&gt; kirmizi.
    /// </summary>
    public class WagonTopContactPlayTests
    {
        private const float Top = PassabilityTuning.DeckTopY;
        private readonly List<GameObject> _made = new List<GameObject>();
        private PlayerController _player;
        private int _stumbles, _collided, _shield, _contacts;
        private System.Action<float, float> _onStumble;
        private System.Action _onCollided;
        private System.Action<GameObject> _onShield;
        private System.Action<ContactInfo> _onContact;
        private System.Func<bool> _savedInvincible;

        [SetUp]
        public void SetUp()
        {
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _onStumble = (z, v) => _stumbles++;
            _onCollided = () => _collided++;
            _onShield = o => _shield++;
            _onContact = c => _contacts++;
            CollisionDetection.Collided += _onCollided;
            CollisionDetection.ShieldBlocked += _onShield;
            _savedInvincible = CollisionDetection.CheckInvincible;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            CollisionDetection.Collided -= _onCollided;
            CollisionDetection.ShieldBlocked -= _onShield;
            CollisionDetection.CheckInvincible = _savedInvincible;
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            Clean();
        }

        private void Clean()
        {
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private IEnumerator MakePlayerOnDeck(int hz, bool shield)
        {
            Clean();
            PlayerEvents.ClearAll();
            _stumbles = _collided = _shield = _contacts = 0;
            PlayerEvents.StumbleStarted += _onStumble;
            PlayerEvents.ObstacleContact += _onContact;
            CollisionDetection.CheckInvincible = shield ? (System.Func<bool>)(() => true) : null;
            Time.captureDeltaTime = 1f / hz;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;

            GameObject p = new GameObject("TopContactPlayer");
            _made.Add(p);
            p.transform.position = new Vector3(0f, Top, 2f);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            var ground = new GroundField();
            ground.Add(new Deck(1, -20f, 200f, Top, 0f, 0f), 0f); // oyuncu basindan beri guvertede
            pc.Ground = ground;
            p.AddComponent<CollisionDetection>();
            var pufo = new GameObject("Pufo");
            pufo.transform.SetParent(p.transform, false);
            pufo.AddComponent<PufoRig>();
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
            yield return null;
        }

        // Guverte ustunde, oyuncunun bulundugu z'de bir tetikleyici kutu: ustu Top + 0,05 (ayak 2,5 kutunun icinde), onceki ayak
        // (gecmis kayitlari; hareket yonunun tersinde kutudan cikana dek) 2,5 >= ust - 0,1: ustten temas. Fizik zamanlamasina
        // bagli kalmamak icin temas oyuncuya OnTriggerEnter mesajiyla verilir (PlayerController.BuildContact ve CollisionDetection
        // gercek yollari; WagonEndToEndTests gercek fizikte bu temasin pratikte olusmadigini gosterdi: guvenlik agi).
        private BoxCollider AddBoxAtPlayer(ObstacleKind kind)
        {
            float pz = _player.player.transform.position.z;
            var go = new GameObject("TopBox_" + kind);
            _made.Add(go);
            go.tag = ObstacleFactory.ObstacleTag;
            float top = Top + 0.05f, bottom = Top - 1f;
            go.transform.position = new Vector3(0f, 0.5f * (top + bottom), pz + 1f);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(3.4f, top - bottom, 4f);
            ObstacleInfo info = go.AddComponent<ObstacleInfo>();
            info.Id = 777;
            info.Lane = 1;
            info.ToLane = 1;
            info.Kind = kind;
            info.FinalKind = kind;
            info.Flags = kind == ObstacleKind.Wagon ? ObstacleFlags.RampFront : (byte)0;
            info.ZStart = pz - 1f;
            info.ZEnd = pz + 3f;
            Physics.SyncTransforms();
            return box;
        }

        private IEnumerator TouchFromTop(ObstacleKind kind)
        {
            for (int i = 0; i < 20; i++) yield return null; // gecmis kayitlari guvertede ileri kosuyla dolsun
            BoxCollider box = AddBoxAtPlayer(kind);
            StrikeInput si = _player.BuildContact(box).ToStrikeInput(PlayerTuning.Radius, false);
            Assert.GreaterOrEqual(si.PrevY, si.BoxYMax - PassabilityTuning.TopEntryTolerance, "kurulum: ustten giris (onceki ayak " + si.PrevY + ", ust " + si.BoxYMax + ")");
            _player.player.SendMessage("OnTriggerEnter", box);
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator WagonTopContact_OnDeck_IsSurface_NoStumble_NoShieldRing_AllRates()
        {
            foreach (int hz in new[] { 30, 60, 144 })
            {
                string tag = hz + " Hz";
                yield return MakePlayerOnDeck(hz, false);
                yield return TouchFromTop(ObstacleKind.Wagon);
                Assert.Greater(_contacts, 0, tag + ": temas olayi geldi");
                Assert.AreEqual(0, _stumbles, tag + ": vagona ustten temas Stumble degil");
                Assert.AreEqual(0, _collided, tag + ": Crash yok");
                Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, tag);
                Assert.AreEqual(Top, _player.player.transform.position.y, 0.02f, tag + ": guvertede kosmaya devam");

                // Kalkan acikken de halka/ses yok (yutulacak carpma yok).
                yield return MakePlayerOnDeck(hz, true);
                yield return TouchFromTop(ObstacleKind.Wagon);
                Assert.Greater(_contacts, 0, tag + " kalkan: temas");
                Assert.AreEqual(0, _shield, tag + " kalkan: ShieldBlocked yok");
            }
        }

        [UnityTest]
        public IEnumerator BlockTopContact_OnDeck_StillStumbles()
        {
            yield return MakePlayerOnDeck(60, false);
            yield return TouchFromTop(ObstacleKind.Block);
            Assert.Greater(_contacts, 0, "temas olayi geldi");
            Assert.AreEqual(1, _stumbles, "Block'a ustten giris Stumble (kural degismedi)");
            Assert.AreEqual(0, _collided, "Crash degil");
        }
    }
}
