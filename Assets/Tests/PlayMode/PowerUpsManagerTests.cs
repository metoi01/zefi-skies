using System.Collections;
using System.Reflection;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// PowerUpsManager PlayMode testleri. Sahne yuklenmez; nesneler kodla kurulur.
// Gercek PlayerController kullanilir (SetJumpForceMultiplier icin); durum Playing olmadigi icin Update calismaz.
public class PowerUpsManagerTests
{
    private GameObject _playerObject;
    private GameObject _controllerObject;
    private GameObject _managerObject;
    private GameObject _powerUpObject;
    private PlayerController _player;
    private PowerUpsManager _manager;

    private int _collectedCount;
    private int _endedCount;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        _collectedCount = 0;
        _endedCount = 0;

        _playerObject = new GameObject("TestPlayer");
        _controllerObject = new GameObject("TestPlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;

        _managerObject = new GameObject("TestPowerUpsManager");
        _manager = _managerObject.AddComponent<PowerUpsManager>();

        // Gercek PowerUpPickup bilesenli (Renderer + Collider'li) nesne: PowerUpPickup'in olay tetiklemedigini de olcer.
        _powerUpObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _powerUpObject.AddComponent<PowerUpPickup>().Kind = PowerUpKind.Invincible;

        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += OnCollected;
        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded += OnEnded;

        yield return null; // Start() cagrilari (FindObjectOfType<PlayerController>, renderer/collider onbellegi)
    }

    [TearDown]
    public void TearDown()
    {
        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= OnCollected;
        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpEnded -= OnEnded;

        Object.DestroyImmediate(_powerUpObject);
        Object.DestroyImmediate(_managerObject);
        Object.DestroyImmediate(_controllerObject);
        Object.DestroyImmediate(_playerObject);
    }

    private void OnCollected(float duration) { _collectedCount++; }
    private void OnEnded() { _endedCount++; }

    private void PickUpInvincible()
    {
        CollisionDetection.CollidedInvinciblePowerUp?.Invoke(_powerUpObject);
    }

    private float JumpMultiplier()
    {
        FieldInfo field = typeof(PlayerController).GetField(
            "_jumpForceMultiplier", BindingFlags.NonPublic | BindingFlags.Instance);
        return (float)field.GetValue(_player);
    }

    [UnityTest]
    public IEnumerator PickUp_RaisesCollectedEventExactlyOnce()
    {
        PickUpInvincible();
        yield return null;

        Assert.AreEqual(1, _collectedCount, "Sayac olayi tam 1 kez tetiklenmeli");
        Assert.IsTrue(_manager.IsInvincible());
        Assert.IsFalse(_powerUpObject.GetComponent<Renderer>().enabled, "Toplanan guclendirici gizlenmeli");
    }

    [UnityTest]
    public IEnumerator PickUpAgain_RefreshesDurationWithoutOverlap()
    {
        float d = PowerUpConfig.InvincibleDuration;

        PickUpInvincible();
        yield return new WaitForSeconds(d * 0.6f);
        PickUpInvincible(); // t = 0.6d: sure yenilenir, ikinci bitis t = 1.6d
        Assert.AreEqual(2, _collectedCount);

        yield return new WaitForSeconds(d * 0.6f); // t = 1.2d: ilk coroutine d'de bitmis olurdu
        Assert.IsTrue(_manager.IsInvincible(), "Yenileme sonrasi hala aktif olmali");
        Assert.AreEqual(0, _endedCount, "Eski coroutine bitis olayi atmamali");

        yield return new WaitForSeconds(d * 0.6f); // t = 1.8d: yenilenen bitmis olmali
        Assert.IsFalse(_manager.IsInvincible());
        Assert.AreEqual(1, _endedCount, "Bitis olayi tam 1 kez");
    }

    // Hedef mutasyon: ActivateCoinPowerUp'taki StopCoroutine silinirse eski coroutine t = d'de erken bitis atar.
    [UnityTest]
    public IEnumerator CoinPickUpAgain_RefreshesDurationWithoutOverlap()
    {
        float d = PowerUpConfig.CoinsDoubledDuration;
        int coinEnded = 0;
        System.Action onCoinEnded = () => coinEnded++;
        PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded += onCoinEnded;
        try
        {
            CollisionDetection.CollidedCoinPowerUp?.Invoke(_powerUpObject);
            yield return new WaitForSeconds(d * 0.6f);
            CollisionDetection.CollidedCoinPowerUp?.Invoke(_powerUpObject); // t = 0.6d: sure yenilenir, bitis t = 1.6d
            Assert.IsTrue(_manager.IsCoinDoubled());

            yield return new WaitForSeconds(d * 0.6f); // t = 1.2d: ilk coroutine d'de bitmis olurdu
            Assert.IsTrue(_manager.IsCoinDoubled(), "Yenileme sonrasi hala aktif olmali");
            Assert.AreEqual(0, coinEnded, "Eski coroutine bitis olayi atmamali");

            yield return new WaitForSeconds(d * 0.6f); // t = 1.8d: yenilenen bitmis olmali
            Assert.IsFalse(_manager.IsCoinDoubled());
            Assert.AreEqual(1, coinEnded, "Bitis olayi tam 1 kez");
        }
        finally
        {
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded -= onCoinEnded;
        }
    }

    // Hedef mutasyon: ActivateJumpPowerUp'taki StopCoroutine silinirse eski coroutine t = d'de carpani 1'e doner ve erken bitis atar.
    [UnityTest]
    public IEnumerator JumpPickUpAgain_RefreshesDurationWithoutOverlap()
    {
        float d = PowerUpConfig.JumpDuration;
        int jumpEnded = 0;
        System.Action onJumpEnded = () => jumpEnded++;
        PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded += onJumpEnded;
        try
        {
            CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject);
            yield return new WaitForSeconds(d * 0.6f);
            CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject); // t = 0.6d: sure yenilenir, bitis t = 1.6d
            Assert.AreEqual(PowerUpConfig.JumpForceMultiplier, JumpMultiplier());

            yield return new WaitForSeconds(d * 0.6f); // t = 1.2d: ilk coroutine d'de bitmis olurdu
            Assert.AreEqual(PowerUpConfig.JumpForceMultiplier, JumpMultiplier(), "Yenileme sonrasi carpan hala aktif olmali");
            Assert.AreEqual(0, jumpEnded, "Eski coroutine bitis olayi atmamali");

            yield return new WaitForSeconds(d * 0.6f); // t = 1.8d: yenilenen bitmis olmali
            Assert.AreEqual(1f, JumpMultiplier());
            Assert.AreEqual(1, jumpEnded, "Bitis olayi tam 1 kez");
        }
        finally
        {
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded -= onJumpEnded;
        }
    }

    [UnityTest]
    public IEnumerator GameReset_ClearsAllPowerUpState()
    {
        CollisionDetection.CollidedInvinciblePowerUp?.Invoke(_powerUpObject);
        CollisionDetection.CollidedCoinPowerUp?.Invoke(_powerUpObject);
        CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject);
        yield return null;

        Assert.IsTrue(_manager.IsInvincible());
        Assert.IsTrue(_manager.IsCoinDoubled());
        Assert.AreEqual(PowerUpConfig.JumpForceMultiplier, JumpMultiplier());

        GameLogic.OnGameReset?.Invoke();

        Assert.IsFalse(_manager.IsInvincible());
        Assert.IsFalse(_manager.IsCoinDoubled());
        Assert.AreEqual(1f, JumpMultiplier());
        Assert.AreEqual(1, _endedCount, "Reset, aktif etkinin bitis olayini atmali (UI yazisi kapansin)");
    }

    [UnityTest]
    public IEnumerator RestartHold_ClearsAllPowerUpState()
    {
        PickUpInvincible();
        CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject);
        yield return null;

        GameLogic.OnGameRestartHold?.Invoke();

        Assert.IsFalse(_manager.IsInvincible());
        Assert.AreEqual(1f, JumpMultiplier());
    }

    // Sahadaki durum: PowerUpPickup.Kind Invincible olsa bile CollisionDetection etikete gore Coin/Jump olayini
    // atar. Gizleme turden bagimsiz olmali.
    private void AssertHidden(string label)
    {
        Assert.IsFalse(_powerUpObject.GetComponent<Renderer>().enabled, label + ": Renderer kapanmali");
        Assert.IsFalse(_powerUpObject.GetComponent<Collider>().enabled, label + ": Collider kapanmali");
    }

    [UnityTest]
    public IEnumerator CoinPickUp_HidesRendererAndCollider_EvenIfTypeIsInvincible()
    {
        Assert.AreEqual(PowerUpKind.Invincible, _powerUpObject.GetComponent<PowerUpPickup>().Kind);

        CollisionDetection.CollidedCoinPowerUp?.Invoke(_powerUpObject);
        yield return null;

        AssertHidden("Coin");
    }

    [UnityTest]
    public IEnumerator JumpPickUp_HidesRendererAndCollider_EvenIfTypeIsInvincible()
    {
        Assert.AreEqual(PowerUpKind.Invincible, _powerUpObject.GetComponent<PowerUpPickup>().Kind);

        CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject);
        yield return null;

        AssertHidden("Jump");
    }

    [UnityTest]
    public IEnumerator RestartHold_ResetsCoinPowerUp()
    {
        int coinEnded = 0;
        System.Action onCoinEnded = () => coinEnded++;
        PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded += onCoinEnded;
        try
        {
            CollisionDetection.CollidedCoinPowerUp?.Invoke(_powerUpObject);
            yield return null;
            Assert.IsTrue(_manager.IsCoinDoubled());

            GameLogic.OnGameRestartHold?.Invoke();

            Assert.IsFalse(_manager.IsCoinDoubled());
            Assert.AreEqual(1, coinEnded, "RestartHold Coin bitis olayini tam 1 kez atmali");
        }
        finally
        {
            PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpEnded -= onCoinEnded;
        }
    }

    [UnityTest]
    public IEnumerator RestartHold_ResetsJumpPowerUp()
    {
        int jumpEnded = 0;
        System.Action onJumpEnded = () => jumpEnded++;
        PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded += onJumpEnded;
        try
        {
            CollisionDetection.CollidedJumpPowerUp?.Invoke(_powerUpObject);
            yield return null;
            Assert.AreEqual(PowerUpConfig.JumpForceMultiplier, JumpMultiplier());

            GameLogic.OnGameRestartHold?.Invoke();

            Assert.AreEqual(1f, JumpMultiplier());
            Assert.AreEqual(1, jumpEnded, "RestartHold Jump bitis olayini tam 1 kez atmali");
        }
        finally
        {
            PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpEnded -= onJumpEnded;
        }
    }
}
