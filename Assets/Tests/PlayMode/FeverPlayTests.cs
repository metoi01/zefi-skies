using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Fever Boost PlayMode (sahnesiz; StumblePlayTests duzeni: oyuncu = PlayerController + CollisionDetection + Pufo,
    /// gercek fizik tetikleyicileri). Fever seviyesi FeverBoost.LevelSource ile verilir (oturum/sahne testi:
    /// FeverScenePlayTests). Dokunulmazlik (on Block, kose, Drop, Gap), Gap koprusu (Fever Gap ortasinda biterse),
    /// hiz yayi ve siniri, 30/60/144 Hz ayni sonuc.
    /// </summary>
    public class FeverPlayTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _made = new List<GameObject>();
        private PlayerController _player;
        private int _collided, _stumbles, _gapFalls, _bumps;
        private System.Action _onCollided, _onGap;
        private System.Action<float, float> _onStumble;
        private System.Action<Vector3> _onBump;
        private System.Func<bool> _savedInvincible;
        private int _level;
        private double _remaining;

        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = Dt;
            PlayerEvents.ClearAll();
            FeverEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _collided = _stumbles = _gapFalls = _bumps = 0;
            _level = 0;
            _remaining = 5.0;
            _onCollided = () => _collided++;
            _onGap = () => _gapFalls++;
            _onStumble = (z, v) => _stumbles++;
            _onBump = p => _bumps++;
            CollisionDetection.Collided += _onCollided;
            PlayerEvents.StumbleStarted += _onStumble;
            PlayerEvents.GapFall += _onGap;
            FeverEvents.Bumped += _onBump;
            _savedInvincible = CollisionDetection.CheckInvincible;
            CollisionDetection.CheckInvincible = null;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            CollisionDetection.Collided -= _onCollided;
            PlayerEvents.ClearAll();
            FeverEvents.ClearAll();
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

        private IEnumerator MakePlayer(float z = 0f)
        {
            GameObject p = Track(new GameObject("FeverPlayer"));
            p.transform.position = new Vector3(0f, 0f, z);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = 0f;
            p.AddComponent<CollisionDetection>();
            var pufo = new GameObject("Pufo");
            pufo.transform.SetParent(p.transform, false);
            pufo.AddComponent<PufoRig>();
            pc.Fever.LevelSource = () => _level;
            pc.Fever.RemainingSource = () => _remaining;
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
        }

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

        private float DesignSpeed()
        {
            return new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds).Speed(_player.RunSeconds);
        }

        // ---------------------------------------------------------------- dokunulmazlik

        // KIRILIR (mutasyon): CollisionDetection'daki Fever dokunulmazligi kaldirilirsa on Block olum, kose/Drop/Gap sersemleme.
        [UnityTest]
        public IEnumerator Fever_FrontBlock_Corner_Drop_Gap_NoPenalty()
        {
            _level = 1;
            yield return MakePlayer();
            Place(ObstacleKind.Block, 0f, 10f, 9201);              // on (Fever'siz: olum)
            Place(ObstacleKind.Block, 2.05f, 22f, 9202);           // kose (Fever'siz: sersemleme)
            PlaceDrop(0f, 34f);                                     // Drop
            Place(ObstacleKind.Gap, 0f, 46f, 9203, 4f);            // bosluk
            float minY = 0f;
            yield return RunUntil(() => { minY = Mathf.Min(minY, Pos.y); return Pos.z > 60f || _collided > 0; }, 8f);
            Assert.Greater(Pos.z, 60f, "kosu surdu");
            Assert.AreEqual(0, _collided, "Fever: Crash yok");
            Assert.AreEqual(0, _stumbles, "Fever: Stumble yok");
            Assert.AreEqual(0, _player.Stumble.StumbleCount);
            Assert.AreEqual(0, _gapFalls, "Fever: Gap'te dusme yok (gokkusagi koprusu)");
            Assert.GreaterOrEqual(minY, -0.01f, "Gap ustunde yol seviyesinde kaldi");
            Assert.GreaterOrEqual(_bumps, 3, "her engel temasi yumusak bump");
            Assert.AreEqual(_bumps, _player.Fever.Bumps);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        }

        // Pozitif kontrol: ayni on Block Fever'siz olum (kurulum gercekten carpiyor).
        [UnityTest]
        public IEnumerator NoFever_FrontBlock_Crashes_PositiveControl()
        {
            _level = 0;
            yield return MakePlayer();
            Place(ObstacleKind.Block, 0f, 10f, 9204);
            yield return RunUntil(() => _collided > 0, 2f);
            Assert.AreEqual(1, _collided);
            Assert.AreEqual(0, _bumps);
        }

        // KIRILIR: Fever Gap ortasinda bitince kopru hemen kaybolursa (dusus + sersemleme) ya da sonra hic bitmezse.
        [UnityTest]
        public IEnumerator FeverEndsMidGap_BridgeHoldsUntilGapEnds()
        {
            _level = 1;
            yield return MakePlayer();
            Place(ObstacleKind.Gap, 0f, 10f, 9205, 5f);
            yield return RunUntil(() => Pos.z > 12f, 3f);
            Assert.IsTrue(_player.IsOverGap == false, "kopru: Gap zemin sayilir");
            _level = 0; // Gap ortasinda Fever bitti
            float minY = 0f;
            yield return RunUntil(() => { minY = Mathf.Min(minY, Pos.y); return Pos.z > 18f; }, 3f);
            Assert.AreEqual(0, _gapFalls, "Gap bitene dek kopru surdu");
            Assert.GreaterOrEqual(minY, -0.01f);

            // Sonraki Gap'te kopru yok: dusus (bulut agi) ve sersemleme geri gelir.
            Place(ObstacleKind.Gap, 0f, Pos.z + 16f, 9206, 4f); // dokunulmazlik kuyrugu (~0,5 sn) bittikten sonra
            yield return RunUntil(() => _gapFalls > 0, 3f);
            Assert.AreEqual(1, _gapFalls, "Fever bitti: Gap yine dusurur");
        }

        // KIRILIR: Fever biter bitmez (hiz yayi donerken) dokunulmazlik kesilirse ya da sonra hic kesilmezse.
        [UnityTest]
        public IEnumerator FeverEnd_TailInvulnerable_ThenVulnerable()
        {
            _level = 3;
            yield return MakePlayer();
            yield return RunUntil(() => false, 1.5f);
            _level = 0; // Fever bitti, hiz yayi donuyor
            yield return null;
            Place(ObstacleKind.Block, 0f, Pos.z + 2.5f, 9208);
            yield return RunUntil(() => _collided > 0 || _bumps > 0, 0.4f);
            Assert.AreEqual(0, _collided, "kuyrukta carpma olum degil");
            Assert.Greater(_bumps, 0, "kuyrukta yumusak bump");

            yield return RunUntil(() => !_player.Fever.Invulnerable, 1.5f);
            Assert.IsFalse(_player.Fever.Invulnerable, "kuyruk biter");
            Place(ObstacleKind.Block, 0f, Pos.z + 6f, 9209);
            yield return RunUntil(() => _collided > 0, 2f);
            Assert.AreEqual(1, _collided, "kuyruk bitince carpma yine olum");
        }

        // ---------------------------------------------------------------- hiz

        // KIRILIR: hiz yayla degil sicramayla yukselirse, seviye oranina yerlesmezse, Fever bitince donmezse ya da
        // sinir min(1,3 v, 31,2) asilirsa.
        [UnityTest]
        public IEnumerator Speed_RisesBySpring_Capped_AndReturns()
        {
            yield return MakePlayer();
            yield return RunUntil(() => false, 0.3f);
            float before = _player.forwardSpeed / DesignSpeed();
            Assert.AreEqual(1f, before, 0.005f, "Fever'siz egri hizi");

            _level = 3;
            yield return null;
            float first = _player.forwardSpeed / DesignSpeed();
            Assert.Less(first, 1.02f, "ilk karede sicrama yok (yay)");
            float maxRatio = 0f;
            yield return RunUntil(() =>
            {
                float v = _player.forwardSpeed, d = DesignSpeed();
                maxRatio = Mathf.Max(maxRatio, v / d);
                Assert.LessOrEqual(v, Mathf.Min(1.3f * d, PassabilityTuning.VHi) + 1e-3f, "gecilebilirlik siniri");
                return false;
            }, 1.5f);
            float settled = _player.forwardSpeed / DesignSpeed();
            Debug.Log("[FEVER] L3 hiz orani " + settled.ToString("0.0000") + " tepe " + maxRatio.ToString("0.0000"));
            Assert.AreEqual(1.20f, settled, 0.005f, "L3 +%20");

            _level = 0;
            yield return RunUntil(() => false, 1.5f);
            Assert.AreEqual(1f, _player.forwardSpeed / DesignSpeed(), 0.005f, "Fever bitince ayni yayla doner");
        }

        // KIRILIR: hiz siniri kaldirilirsa (BoostPad 1,3 x ustune Fever eklenir).
        [UnityTest]
        public IEnumerator Speed_WithBoostPad_StaysWithinCap()
        {
            _level = 3;
            yield return MakePlayer();
            Place(ObstacleKind.BoostPad, 0f, 6f, 9207);
            float maxRatio = 0f;
            yield return RunUntil(() =>
            {
                maxRatio = Mathf.Max(maxRatio, _player.forwardSpeed / DesignSpeed());
                return Pos.z > 30f;
            }, 4f);
            Debug.Log("[FEVER] BoostPad + L3 tepe oran " + maxRatio.ToString("0.0000"));
            Assert.Greater(maxRatio, 1.25f, "pozitif kontrol: BoostPad hiz verdi");
            Assert.LessOrEqual(maxRatio, 1.3f + 1e-3f, "BoostPad + Fever <= 1,3 v_taban");
        }

        // KIRILIR: yay kare hizina bagliysa (30/60/144 Hz farkli hiz/mesafe).
        [UnityTest]
        public IEnumerator FrameRates_30_60_144_SameResult()
        {
            float[] rates = { 30f, 60f, 144f };
            var ratio = new float[rates.Length];
            var dist = new float[rates.Length];
            for (int r = 0; r < rates.Length; r++)
            {
                foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
                _made.Clear();
                GameLogic._gameState = GameLogic.GameState.ReadyToStart;
                Time.captureDeltaTime = 1f / rates[r];
                _level = 0;
                yield return null;
                yield return MakePlayer();
                _level = 2;
                float z0 = Pos.z;
                int n = Mathf.RoundToInt(1.0f * rates[r]);
                for (int i = 0; i < n; i++) yield return null;
                ratio[r] = _player.forwardSpeed / DesignSpeed();
                dist[r] = Pos.z - z0;
                Debug.Log("[FEVER] " + rates[r] + " Hz: oran " + ratio[r].ToString("0.0000") + " mesafe " + dist[r].ToString("0.000"));
            }
            Assert.AreEqual(ratio[1], ratio[0], 0.003f, "30 Hz");
            Assert.AreEqual(ratio[1], ratio[2], 0.003f, "144 Hz");
            Assert.AreEqual(dist[1], dist[0], 0.5f, "30 Hz mesafe");
            Assert.AreEqual(dist[1], dist[2], 0.5f, "144 Hz mesafe");
        }
    }
}
