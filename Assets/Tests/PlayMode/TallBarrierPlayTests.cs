using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Uzun barikat PlayMode (sahnesiz, kare 1/60 sabit): yuksek ziplamanin tepesinde barikata on carpma Crash (ustten giris
    /// degil; Pufo'nun ustu barikat tepesinin altinda), kalkan yutar, WorldStreamer havuzunda uzun ve normal Block karismaz
    /// (geri donus ve ClearObstaclesInRange dahil).
    /// </summary>
    public class TallBarrierPlayTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _made = new List<GameObject>();
        private int _collided, _stumbles, _shieldBlocks;
        private System.Action _onCollided;
        private System.Action<float, float> _onStumble;
        private System.Action<GameObject> _onShield;
        private System.Func<bool> _savedInvincible;
        private PlayerController _player;

        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = Dt;
            PlayerEvents.ClearAll();
            MotionSettings.Set(false, persist: false);
            _collided = _stumbles = _shieldBlocks = 0;
            _onCollided = () => _collided++;
            _onStumble = (z, v) => _stumbles++;
            _onShield = go => _shieldBlocks++;
            CollisionDetection.Collided += _onCollided;
            CollisionDetection.ShieldBlocked += _onShield;
            PlayerEvents.StumbleStarted += _onStumble;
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
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }

        private Vector3 Pos { get { return _player.player.transform.position; } }

        // floorY: analitik zemin (guverte yuksekliginde kosu icin DeckTopY).
        private IEnumerator MakePlayer(float floorY = 0f)
        {
            GameObject p = Track(new GameObject("TallPlayer"));
            p.transform.position = new Vector3(0f, floorY, 0f);
            p.AddComponent<CharacterController>();
            PlayerController pc = p.AddComponent<PlayerController>();
            pc.player = p;
            pc.groundY = floorY;
            p.AddComponent<CollisionDetection>();
            _player = pc;
            yield return null;
            GameLogic._gameState = GameLogic.GameState.Playing;
            pc.DebugSetRunSeconds(0f);
        }

        // tall false: ayni konumda normal Block (kontrol kolu).
        private void PlaceTall(float z, int id, bool tall = true)
        {
            GameObject go = Track(ObstacleFactory.Create(ObstacleKind.Block, 2, tall));
            go.transform.position = new Vector3(0f, 0f, z);
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            info.Id = id;
            info.Lane = 1;
            info.ToLane = 1;
            info.ZStart = z;
            info.ZEnd = z + ChunkLibrary.BlockDepth;
            Physics.SyncTransforms();
        }

        // Yuksek ziplama acik, tepe barikatin on yuzune denk gelecek sekilde ziplar; temas anindaki ayak y'si olculur.
        private IEnumerator HighJumpInto(float blockZ)
        {
            _player.SetJumpForceMultiplier(PowerUpConfig.JumpForceMultiplier);
            float tApex = PlayerController.HighJumpVelocity() / (Mathf.Abs(Physics.gravity.y) * PowerUpConfig.HighJumpGravityScale);
            float jumpZ = blockZ - PlayerTuning.Radius - _player.forwardSpeed * tApex;
            for (int i = 0; i < 600 && Pos.z < jumpZ; i++) yield return null;
            InputManager.Inject(InputCommand.Jump);
        }

        [UnityTest]
        public IEnumerator HighJump_IntoTallBarrier_IsFrontCrash_HeadStaysBelowTop()
        {
            yield return MakePlayer();
            const float blockZ = 24f;
            PlaceTall(blockZ, 9301);
            yield return HighJumpInto(blockZ);
            float maxY = 0f, hitY = -1f;
            for (int i = 0; i < 240 && _collided == 0 && _stumbles == 0; i++)
            {
                yield return null;
                maxY = Mathf.Max(maxY, Pos.y);
                if (_collided > 0 || _stumbles > 0) hitY = Pos.y;
            }
            float pufoTop = maxY + 2f * PufoTuning.BodyHalfY * PufoTuning.VisualScale;
            Debug.Log("[TALL] yuksek ziplama carpma: ayak " + hitY.ToString("0.00") + " m, tepe " + maxY.ToString("0.00")
                      + " m, Pufo ustu " + pufoTop.ToString("0.00") + " / barikat " + WorldLayout.TallBlockHeight);
            Assert.AreEqual(1, _collided, "yuksek ziplamayla barikata on carpma = Crash");
            Assert.AreEqual(0, _stumbles, "ustten giris (Stumble) degil");
            Assert.Greater(hitY, PowerUpConfig.HighJumpApex * 0.6f, "carpma havada, tepeye yakin (olcum gecerli)");
            Assert.LessOrEqual(pufoTop + 0.4f, WorldLayout.TallBlockHeight + 1e-3f, "tepede Pufo'nun ustu barikatin altinda (0,4 pay)");
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState);
        }

        // Tall'a ozgu: guverte yuksekliginden (ayak 2,5) normal ziplama, temasta ayak normal Block'un tepesinin (2,5) en az
        // 0,3 m ustunde: normal Block asilirdi, uzun barikat (3,8) on carpma = Crash.
        // Kirilma (MUTASYON): TallBlockHeight 2,5'e inerse ayak kutunun ustunden gecer, temas yok -> kirmizi.
        [UnityTest]
        public IEnumerator DeckHeightJump_WouldClearBlock_ButCrashesIntoTallBarrier()
        {
            yield return MakePlayer(PassabilityTuning.DeckTopY);
            const float blockZ = 20f;
            PlaceTall(blockZ, 9303);
            float jumpZ = blockZ - PlayerTuning.Radius - _player.forwardSpeed * 0.16f;
            for (int i = 0; i < 600 && Pos.z < jumpZ; i++) yield return null;
            InputManager.Inject(InputCommand.Jump);
            float hitY = -1f;
            for (int i = 0; i < 180 && _collided == 0 && _stumbles == 0 && Pos.z < blockZ + 4f; i++)
            {
                float y = Pos.y;
                yield return null;
                if (_collided > 0 || _stumbles > 0) hitY = y;
            }
            Debug.Log("[TALL] guverteden ziplama: temas ayagi " + hitY.ToString("0.00") + " m (Block tepesi " + WorldLayout.BlockHeight
                      + ", barikat " + WorldLayout.TallBlockHeight + "), carpma " + _collided + ", sersemleme " + _stumbles);
            Assert.AreEqual(1, _collided, "guverte yuksekliginden ziplayan uzun barikata carpar (Crash)");
            Assert.AreEqual(0, _stumbles, "ustten giris degil");
            Assert.GreaterOrEqual(hitY, WorldLayout.BlockHeight + 0.3f, "temasta ayak normal Block tepesinin ustunde (Block asilirdi)");
        }

        // Kontrol kolu: ayni guverte ziplamasi, ayni konum ve zamanlama, ama normal Block: asilir (temas yok, cezasiz gecis).
        // Boylece onceki testteki Crash'in zamanlamadan degil barikat boyundan geldigi gorulur.
        // Kirilma (MUTASYON): kutu Tall bayragiyla kurulursa (3,8) ayak tepeye kadar inmeden carpar -> kirmizi.
        [UnityTest]
        public IEnumerator DeckHeightJump_SameJump_ClearsNormalBlock()
        {
            yield return MakePlayer(PassabilityTuning.DeckTopY);
            const float blockZ = 20f;
            PlaceTall(blockZ, 9304, false);
            float jumpZ = blockZ - PlayerTuning.Radius - _player.forwardSpeed * 0.16f;
            for (int i = 0; i < 600 && Pos.z < jumpZ; i++) yield return null;
            InputManager.Inject(InputCommand.Jump);
            float footAtBlock = -1f;
            for (int i = 0; i < 180 && Pos.z < blockZ + ChunkLibrary.BlockDepth + 2f; i++)
            {
                yield return null;
                if (Pos.z >= blockZ && footAtBlock < 0f) footAtBlock = Pos.y;
            }
            Debug.Log("[TALL] kontrol: normal Block, guverteden ziplama, kutu basinda ayak " + footAtBlock.ToString("0.00") + " m, carpma " + _collided + ", sersemleme " + _stumbles);
            Assert.Greater(Pos.z, blockZ + ChunkLibrary.BlockDepth, "normal Block gecildi");
            Assert.AreEqual(0, _collided, "ayni ziplama normal Block'a carpmaz");
            Assert.AreEqual(0, _stumbles, "sersemleme yok");
            Assert.GreaterOrEqual(footAtBlock, WorldLayout.BlockHeight + 0.3f, "kutuya varirken ayak Block tepesinin ustunde");
        }

        [UnityTest]
        public IEnumerator Invincible_AbsorbsTallBarrier()
        {
            CollisionDetection.CheckInvincible = () => true;
            yield return MakePlayer();
            const float blockZ = 24f;
            PlaceTall(blockZ, 9302);
            yield return HighJumpInto(blockZ);
            for (int i = 0; i < 300 && Pos.z < blockZ + 8f; i++) yield return null;
            Assert.Greater(Pos.z, blockZ + 8f, "kalkanla barikatin icinden gecildi");
            Assert.AreEqual(0, _collided);
            Assert.AreEqual(0, _stumbles);
            Assert.GreaterOrEqual(_shieldBlocks, 1, "kalkan yuttu");
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
        }

        // Havuz anahtari (tur, biyom, uzun): her karede etkin her Block'un kutusu ve mesh'i bayragiyla tutarli; parcalar geri
        // donerken ve ClearObstaclesInRange ile havuza donerken karismaz. Kirilma: anahtardan uzun bileseni dusurulurse
        // ayni havuzdan Tall parcaya normal Block (ya da tersi) gelir.
        [UnityTest, Timeout(300000)]
        public IEnumerator Pool_TallAndNormalBlocks_NeverMix_AcrossRecycling()
        {
            GameObject pgo = Track(new GameObject("TallPoolPlayer"));
            pgo.transform.position = new Vector3(0f, 0f, 4f);
            GameObject wgo = Track(new GameObject("TallPoolWorld"));
            WorldStreamer s = wgo.AddComponent<WorldStreamer>();
            s.BeginOnStart = false;
            s.Player = pgo.transform;
            s.StartMeters = 2f * ZoneRules.ZoneMeters;
            s.WagonsEnabled = true;
            s.Begin(7311);

            var tallSeen = new HashSet<int>();
            int normalChecks = 0, tallChecks = 0, cleared = 0;
            for (int f = 0; f < 900; f++)
            {
                pgo.transform.position += new Vector3(0f, 0f, 9f);
                yield return null;
                if (f == 450)
                {
                    float z = pgo.transform.position.z;
                    s.ClearObstaclesInRange(z, z + 120f, c => cleared++);
                }
                foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                    foreach (GameObject go in c.Obstacles)
                    {
                        ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                        if (info.Kind != ObstacleKind.Block) continue;
                        bool tall = ObstacleFlags.IsTallBlock(info.Kind, info.Flags);
                        float h = go.GetComponent<BoxCollider>().size.y;
                        Mesh m = go.GetComponentInChildren<MeshFilter>().sharedMesh;
                        if (tall)
                        {
                            tallChecks++;
                            tallSeen.Add(go.GetInstanceID());
                            Assert.AreEqual(WorldLayout.TallBlockHeight, h, 1e-4f, "uzun barikat kutusu");
                            Assert.AreSame(ObstacleFactory.TallBlockMesh(info.Biome), m, "uzun barikat mesh'i (biyomu)");
                        }
                        else
                        {
                            normalChecks++;
                            Assert.AreEqual(WorldLayout.BlockHeight, h, 1e-4f, "normal Block kutusu");
                            Assert.IsFalse(m.name.StartsWith("BlockTall"), "normal Block'ta barikat mesh'i");
                        }
                    }
            }
            Debug.Log("[TALL] havuz: uzun kontrol " + tallChecks + " (" + tallSeen.Count + " nesne), normal " + normalChecks
                      + ", temizlenen " + cleared + ", kurulum " + s.BuildCount);
            Assert.Greater(tallSeen.Count, 0, "akista uzun barikat cikti (aksi halde test bos)");
            Assert.Greater(normalChecks, 0);
            Assert.Greater(cleared, 0, "ClearObstaclesInRange yolu calisti");
        }
    }
}
