using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Bendrunner.World PlayMode testleri. Sahne yuklenmez; nesneler kodla kurulur.
// Gercek fizik: CharacterController.Move ile trigger collider'larin icinden gecilir, CollisionDetection olcer.
public class WorldTests
{
    private readonly List<GameObject> _spawned = new List<GameObject>();
    private readonly List<GameObject> _coinEvents = new List<GameObject>();
    private int _collided;
    private System.Func<bool> _savedInvincible;

    [SetUp]
    public void SetUp()
    {
        _collided = 0;
        _coinEvents.Clear();
        _savedInvincible = CollisionDetection.CheckInvincible;
        CollisionDetection.CheckInvincible = null;
        CollisionDetection.Collided += OnCollided;
        CollisionDetection.CollidedCoin += OnCoin;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
    }

    [TearDown]
    public void TearDown()
    {
        CollisionDetection.Collided -= OnCollided;
        CollisionDetection.CollidedCoin -= OnCoin;
        CollisionDetection.CheckInvincible = _savedInvincible;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        foreach (GameObject go in _spawned)
            if (go != null) Object.Destroy(go);
        _spawned.Clear();
    }

    private void OnCollided() { _collided++; }
    private void OnCoin(GameObject go) { _coinEvents.Add(go); }

    private GameObject Track(GameObject go)
    {
        _spawned.Add(go);
        return go;
    }

    // Oyuncu: PlayerController ile ayni CharacterController olculeri + CollisionDetection.
    private CharacterController MakePlayer(Vector3 position, float height)
    {
        GameObject p = Track(new GameObject("TestPlayer"));
        p.transform.position = position;
        CharacterController cc = p.AddComponent<CharacterController>();
        cc.radius = 0.5f;
        cc.height = height;
        cc.center = new Vector3(0f, height * 0.5f, 0f);
        cc.stepOffset = 0.3f;
        p.AddComponent<CollisionDetection>();
        return cc;
    }

    private WorldStreamer MakeStreamer(Transform player, int seed)
    {
        GameObject go = Track(new GameObject("TestWorld"));
        WorldStreamer s = go.AddComponent<WorldStreamer>();
        s.BeginOnStart = false;
        s.Player = player;
        s.Begin(seed);
        return s;
    }

    // Oyuncuyu z boyunca adim adim yurutur (y = yFunc(z)); her adimda bir fizik adimi bekler.
    private IEnumerator Walk(CharacterController cc, float zFrom, float zTo, float step,
                             System.Func<float, float> yFunc, System.Action<Vector3> onStep)
    {
        for (float z = zFrom; z <= zTo + 1e-4f; z += step)
        {
            Vector3 target = new Vector3(cc.transform.position.x, yFunc(z), z);
            cc.Move(target - cc.transform.position);
            if (onStep != null) onStep(cc.transform.position);
            yield return new WaitForFixedUpdate();
        }
        yield return new WaitForFixedUpdate();
    }

    private static float Ground(float z) { return 0f; }

    [UnityTest]
    public IEnumerator FactoryObjects_AreTriggers_WithCorrectTags()
    {
        foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High })
        {
            GameObject o = Track(ObstacleFactory.Create(k));
            Assert.That(o.CompareTag("Obstacle"), Is.True, k.ToString());
            Assert.That(o.GetComponent<ObstacleInfo>(), Is.Not.Null);
            foreach (Collider c in o.GetComponentsInChildren<Collider>(true))
                Assert.That(c.isTrigger, Is.True, k + " " + c.name);
        }
        GameObject coin = Track(CoinFactory.Create());
        Assert.That(coin.CompareTag("Coin"), Is.True);
        Assert.That(coin.GetComponent<Collider>().isTrigger, Is.True);
        Assert.That(PowerUpFactory.TagFor(PowerUpKind.Invincible), Is.EqualTo("InvinciblePowerUp"));
        Assert.That(PowerUpFactory.TagFor(PowerUpKind.CoinsDoubled), Is.EqualTo("CoinPowerUp"));
        Assert.That(PowerUpFactory.TagFor(PowerUpKind.HighJump), Is.EqualTo("JumpPowerUp"));
        foreach (PowerUpKind k in new[] { PowerUpKind.Invincible, PowerUpKind.CoinsDoubled, PowerUpKind.HighJump })
        {
            GameObject p = Track(PowerUpFactory.Create(k));
            Assert.That(p.CompareTag(PowerUpFactory.TagFor(k)), Is.True);
            Assert.That(p.GetComponent<Collider>().isTrigger, Is.True);
        }
        GameObject island = Track(IslandFactory.Create(2));
        Assert.That(island.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0), "ada oynanmaz");
        yield return null;
    }

    [UnityTest]
    public IEnumerator StreamedWorld_AllCollidersTriggers_ObstacleIdsUniqueAcrossRun()
    {
        GameObject player = Track(new GameObject("P"));
        WorldStreamer s = MakeStreamer(player.transform, 4242);
        Dictionary<int, float> idToZ = new Dictionary<int, float>();
        int colliders = 0;
        for (float z = 0f; z < 60 * s.ChunkLengthWorld; z += 7f)
        {
            player.transform.position = new Vector3(0f, 0f, z);
            s.Tick(0f);
            foreach (WorldStreamer.ActiveChunk chunk in s.ActiveChunks)
            {
                foreach (GameObject o in chunk.Obstacles)
                {
                    Assert.That(o.CompareTag("Obstacle"), Is.True);
                    ObstacleInfo info = o.GetComponent<ObstacleInfo>();
                    Assert.That(info.ZStart, Is.EqualTo(chunk.StartZ + o.transform.localPosition.z).Within(1e-3f));
                    float seenZ;
                    if (idToZ.TryGetValue(info.Id, out seenZ))
                        Assert.That(seenZ, Is.EqualTo(info.ZStart), "Id " + info.Id + " iki farkli engelde");
                    else
                        idToZ.Add(info.Id, info.ZStart);
                }
                foreach (Collider c in chunk.Root.GetComponentsInChildren<Collider>(true))
                {
                    Assert.That(c.isTrigger, Is.True, c.name);
                    colliders++;
                }
                foreach (GameObject island in chunk.Islands)
                    Assert.That(island.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            }
        }
        Assert.That(idToZ.Count, Is.GreaterThan(60));
        Assert.That(colliders, Is.GreaterThan(100));
        yield return null;
    }

    [UnityTest]
    public IEnumerator Streamer_RecyclesChunksBehindPlayer_ActiveCountConstant()
    {
        GameObject player = Track(new GameObject("P"));
        WorldStreamer s = MakeStreamer(player.transform, 7);
        int expected = s.AheadCount + 1;
        Assert.That(s.ActiveChunks.Count, Is.EqualTo(expected));
        float firstStart = s.ActiveChunks[0].StartZ;

        for (float z = 0f; z < 400f; z += 3f)
        {
            player.transform.position = new Vector3(0f, 0f, z);
            s.Tick(0.016f);
            Assert.That(s.ActiveChunks.Count, Is.EqualTo(expected), "z " + z);
            WorldStreamer.ActiveChunk first = s.ActiveChunks[0];
            WorldStreamer.ActiveChunk last = s.ActiveChunks[expected - 1];
            Assert.That(first.StartZ + s.ChunkLengthWorld, Is.GreaterThanOrEqualTo(z - s.BehindKeep), "arkada fazla parca");
            Assert.That(last.StartZ, Is.GreaterThan(z + (s.AheadCount - 2) * s.ChunkLengthWorld), "onde parca eksik");
            for (int i = 1; i < expected; i++)
                Assert.That(s.ActiveChunks[i].StartZ - s.ActiveChunks[i - 1].StartZ, Is.EqualTo(s.ChunkLengthWorld).Within(1e-3f));
        }
        Assert.That(s.ActiveChunks[0].StartZ, Is.GreaterThan(firstStart + 300f));

        // Geri donusum: hic yeni parca koku uretilmedi, havuzdakiler yeniden kullanildi.
        int roots = 0;
        foreach (MeshFilter mf in s.GetComponentsInChildren<MeshFilter>(true))
            if (mf.name.StartsWith("Chunk")) roots++;
        Assert.That(roots, Is.LessThanOrEqualTo(expected + 1));
        yield return null;
    }

    [UnityTest]
    public IEnumerator Block_RealCollision_FiresCollided()
    {
        GameObject block = Track(ObstacleFactory.Create(ObstacleKind.Block));
        block.transform.position = Vector3.zero;
        CharacterController cc = MakePlayer(new Vector3(0f, 0f, -3f), 2f);
        yield return new WaitForFixedUpdate();

        yield return Walk(cc, -3f, 4f, 0.2f, Ground, null);

        Assert.That(_collided, Is.GreaterThanOrEqualTo(1), "Block icinden gecen oyuncu carpmali");
    }

    [UnityTest]
    public IEnumerator Low_JumpedOver_NoCollision_ButRunningIntoItCollides()
    {
        // Ziplama: v0 = 6 m/sn (PlayerController BASE_JUMP_FORCE), yercekimi 9.81, ileri 10 m/sn; tepe ~1.83 m.
        const float jumpStartZ = -3f;
        System.Func<float, float> jump = z =>
        {
            if (z < jumpStartZ) return 0f;
            float t = (z - jumpStartZ) / 10f;
            return Mathf.Max(0f, 6f * t - 0.5f * 9.81f * t * t);
        };

        GameObject low = Track(ObstacleFactory.Create(ObstacleKind.Low));
        low.transform.position = Vector3.zero;
        CharacterController cc = MakePlayer(new Vector3(0f, 0f, -6f), 2f);
        yield return new WaitForFixedUpdate();

        float minFeetOver = float.MaxValue;
        float zA = -cc.radius, zB = ChunkLibrary.LowDepth + cc.radius;
        yield return Walk(cc, -6f, 4f, 0.2f, jump, p =>
        {
            if (p.z > zA && p.z < zB) minFeetOver = Mathf.Min(minFeetOver, p.y);
        });

        Assert.That(minFeetOver, Is.GreaterThan(WorldLayout.LowHeight), "engel ustunde ayak yuksekligi");
        Assert.That(_collided, Is.EqualTo(0), "ziplayan oyuncu Low'a carpmamali");

        // Kontrol: ziplamadan kosan oyuncu carpar (olcum bir sey olcuyor).
        // Isinla (engelin icinden geri yurumeden).
        cc.enabled = false;
        cc.transform.position = new Vector3(0f, 0f, -6f);
        cc.enabled = true;
        yield return new WaitForFixedUpdate();
        Assert.That(_collided, Is.EqualTo(0), "isinlama carpisma saymamali");
        yield return Walk(cc, -6f, 4f, 0.2f, Ground, null);
        Assert.That(_collided, Is.GreaterThanOrEqualTo(1), "ziplamayan oyuncu Low'a carpmali");
    }

    [UnityTest]
    public IEnumerator High_CrouchingPlayerPasses_StandingPlayerCollides()
    {
        GameObject high = Track(ObstacleFactory.Create(ObstacleKind.High));
        high.transform.position = Vector3.zero;

        CharacterController crouched = MakePlayer(new Vector3(0f, 0f, -3f), 0.9f);
        yield return new WaitForFixedUpdate();
        yield return Walk(crouched, -3f, 3f, 0.2f, Ground, null);
        Assert.That(_collided, Is.EqualTo(0), "egilen (0.9) oyuncu kemerin altindan gecmeli");
        crouched.gameObject.SetActive(false);

        CharacterController standing = MakePlayer(new Vector3(0f, 0f, -3f), 2f);
        yield return new WaitForFixedUpdate();
        yield return Walk(standing, -3f, 3f, 0.2f, Ground, null);
        Assert.That(_collided, Is.GreaterThanOrEqualTo(1), "ayakta (2.0) oyuncu kemere carpmali");
    }

    [UnityTest]
    public IEnumerator Coin_Collected_FiresEvent_AndHides_ResetShowsAgain()
    {
        GameObject coin = Track(CoinFactory.Create());
        coin.transform.position = new Vector3(0f, ChunkDecor.CoinY, 0f);
        CharacterController cc = MakePlayer(new Vector3(0f, 0f, -3f), 2f);
        yield return new WaitForFixedUpdate();

        yield return Walk(cc, -3f, 3f, 0.2f, Ground, null);

        Assert.That(_coinEvents, Has.Member(coin), "CollidedCoin gelmeli");
        Assert.That(coin.GetComponent<Renderer>().enabled, Is.False, "coin gizlenmeli");
        Assert.That(coin.GetComponent<Collider>().enabled, Is.False, "coin collider kapanmali");
        Assert.That(_collided, Is.EqualTo(0));

        coin.GetComponent<CoinPickup>().ResetPickup();
        Assert.That(coin.GetComponent<Renderer>().enabled, Is.True);
        Assert.That(coin.GetComponent<Collider>().enabled, Is.True);
    }

    [UnityTest]
    public IEnumerator PowerUps_AnyOfThreeEvents_HidesOnlyItsOwnObject()
    {
        GameObject a = Track(PowerUpFactory.Create(PowerUpKind.Invincible));
        GameObject b = Track(PowerUpFactory.Create(PowerUpKind.CoinsDoubled));
        GameObject c = Track(PowerUpFactory.Create(PowerUpKind.HighJump));
        yield return null;

        CollisionDetection.CollidedInvinciblePowerUp?.Invoke(a);
        Assert.That(a.GetComponent<Renderer>().enabled, Is.False);
        Assert.That(b.GetComponent<Renderer>().enabled, Is.True, "baska nesne etkilenmez");
        CollisionDetection.CollidedCoinPowerUp?.Invoke(b);
        CollisionDetection.CollidedJumpPowerUp?.Invoke(c);
        Assert.That(b.GetComponent<Collider>().enabled, Is.False);
        Assert.That(c.GetComponent<Collider>().enabled, Is.False);

        // Turden bagimsiz: Jump olayi Invincible nesnesi icin gelse de gizler.
        a.GetComponent<PowerUpPickup>().ResetPickup();
        CollisionDetection.CollidedJumpPowerUp?.Invoke(a);
        Assert.That(a.GetComponent<Renderer>().enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator GameReset_RebuildsWorld_AndReopensPooledPickups()
    {
        GameObject player = Track(new GameObject("P"));
        WorldStreamer s = MakeStreamer(player.transform, 99);
        int builds = s.BuildCount;
        int seed = s.Seed;

        GameObject taken = null;
        foreach (WorldStreamer.ActiveChunk chunk in s.ActiveChunks)
            foreach (GameObject coin in chunk.Coins)
            {
                CollisionDetection.CollidedCoin?.Invoke(coin);
                taken = coin;
            }
        Assert.That(taken, Is.Not.Null);
        Assert.That(taken.GetComponent<Renderer>().enabled, Is.False);

        GameLogic.OnGameReset?.Invoke();
        yield return null; // Update -> Tick: bekleyen yeniden kurulum
        yield return null;

        Assert.That(s.BuildCount, Is.EqualTo(builds + 1), "dunya yeniden kurulmali");
        Assert.That(s.Seed, Is.Not.EqualTo(seed), "yeni tohum");
        Assert.That(s.ActiveChunks.Count, Is.EqualTo(s.AheadCount + 1));
        Assert.That(s.ActiveChunks[0].Meta.Id, Is.EqualTo(ChunkLibrary.EntryId));
        int coins = 0;
        foreach (WorldStreamer.ActiveChunk chunk in s.ActiveChunks)
            foreach (GameObject coin in chunk.Coins)
            {
                coins++;
                Assert.That(coin.GetComponent<Renderer>().enabled, Is.True, "havuzdan gelen coin acik olmali");
                Assert.That(coin.GetComponent<Collider>().enabled, Is.True);
            }
        Assert.That(coins, Is.GreaterThan(0));
        Assert.That(taken.activeInHierarchy, Is.True, "toplanan coin havuzdan yeniden kullanilmali");
        Assert.That(taken.GetComponent<Renderer>().enabled, Is.True);
    }
}
