using System;
using System.Collections;
using Bendrunner.Core.Chunks;
using UnityEngine;

// Guclendirici etkisinin tek sahibi. Gorunurluk World/PowerUpPickup.cs'te.
// Sureler WaitForSeconds ile (olcekli zaman): duraklatmada (Time.timeScale = 0) akmaz.
public class PowerUpsManager : MonoBehaviour
{
    public static class PowerUpEvents
    {
        public static Action<float> OnInvinciblePowerUpCollected;
        public static Action OnInvinciblePowerUpEnded;

        public static Action<float> OnCoinsDoubledPowerUpCollected;
        public static Action OnCoinsDoubledPowerUpEnded;

        // Ad eski, islev: yuksek ziplama.
        public static Action<float> OnTripleJumpPowerUpCollected;
        public static Action OnTripleJumpPowerUpEnded;

        public static Action<float> OnMagnetPowerUpCollected;
        public static Action OnMagnetPowerUpEnded;
    }

    private PlayerController _playerController;
    private bool _isInvincible;
    private bool _isCoinDoubled;
    private bool _isJumpBoosted;
    private bool _isMagnet;

    private Coroutine _invincibleCoroutine;
    private Coroutine _coinCoroutine;
    private Coroutine _jumpCoroutine;
    private Coroutine _magnetCoroutine;

    // Bitis anlari (Time.time, olcekli): kalan sure icin (kalkan uyarisi, HUD).
    private readonly float[] _ends = new float[4];

    private void OnEnable()
    {
        CollisionDetection.CollidedInvinciblePowerUp += ActivateInvinciblePowerUp;
        CollisionDetection.CollidedCoinPowerUp += ActivateCoinPowerUp;
        CollisionDetection.CollidedJumpPowerUp += ActivateJumpPowerUp;
        CollisionDetection.CollidedMagnetPowerUp += ActivateMagnetPowerUp;
        CollisionDetection.CheckInvincible += IsInvincible;
        GameLogic.OnGameReset += ResetPowerUps;
        GameLogic.OnGameRestartHold += ResetPowerUps;
    }

    private void OnDisable()
    {
        CollisionDetection.CollidedInvinciblePowerUp -= ActivateInvinciblePowerUp;
        CollisionDetection.CollidedCoinPowerUp -= ActivateCoinPowerUp;
        CollisionDetection.CollidedJumpPowerUp -= ActivateJumpPowerUp;
        CollisionDetection.CollidedMagnetPowerUp -= ActivateMagnetPowerUp;
        CollisionDetection.CheckInvincible -= IsInvincible;
        GameLogic.OnGameReset -= ResetPowerUps;
        GameLogic.OnGameRestartHold -= ResetPowerUps;
    }

    private void Start()
    {
        _playerController = FindObjectOfType<PlayerController>();
    }

    public void ActivateInvinciblePowerUp(GameObject powerUpObject)
    {
        if (_invincibleCoroutine != null) StopCoroutine(_invincibleCoroutine);
        _invincibleCoroutine = StartCoroutine(InvinciblePowerUpRoutine());
    }

    public void ActivateCoinPowerUp(GameObject powerUpObject)
    {
        if (_coinCoroutine != null) StopCoroutine(_coinCoroutine);
        _coinCoroutine = StartCoroutine(CoinPowerUpRoutine());
    }

    public void ActivateJumpPowerUp(GameObject powerUpObject)
    {
        if (_jumpCoroutine != null) StopCoroutine(_jumpCoroutine);
        _jumpCoroutine = StartCoroutine(JumpPowerUpRoutine());
    }

    public void ActivateMagnetPowerUp(GameObject powerUpObject)
    {
        if (_magnetCoroutine != null) StopCoroutine(_magnetCoroutine);
        _magnetCoroutine = StartCoroutine(MagnetPowerUpRoutine());
    }

    private IEnumerator InvinciblePowerUpRoutine()
    {
        float duration = PowerUpConfig.InvincibleDuration;
        _ends[(int)PowerUpKind.Invincible] = Time.time + duration;

        _isInvincible = true;
        PowerUpEvents.OnInvinciblePowerUpCollected?.Invoke(duration);

        yield return new WaitForSeconds(duration);

        _isInvincible = false;
        _invincibleCoroutine = null;
        PowerUpEvents.OnInvinciblePowerUpEnded?.Invoke();
    }

    private IEnumerator CoinPowerUpRoutine()
    {
        float duration = PowerUpConfig.CoinsDoubledDuration;
        _ends[(int)PowerUpKind.CoinsDoubled] = Time.time + duration;
        _isCoinDoubled = true;
        PowerUpEvents.OnCoinsDoubledPowerUpCollected?.Invoke(duration);

        yield return new WaitForSeconds(duration);

        _isCoinDoubled = false;
        _coinCoroutine = null;
        PowerUpEvents.OnCoinsDoubledPowerUpEnded?.Invoke();
    }

    private IEnumerator JumpPowerUpRoutine()
    {
        float duration = PowerUpConfig.JumpDuration;
        _ends[(int)PowerUpKind.HighJump] = Time.time + duration;
        _isJumpBoosted = true;
        SetJumpForceMultiplier(PowerUpConfig.JumpForceMultiplier);
        PowerUpEvents.OnTripleJumpPowerUpCollected?.Invoke(duration);

        yield return new WaitForSeconds(duration);

        SetJumpForceMultiplier(1f);
        _isJumpBoosted = false;
        _jumpCoroutine = null;
        PowerUpEvents.OnTripleJumpPowerUpEnded?.Invoke();
    }

    private IEnumerator MagnetPowerUpRoutine()
    {
        float duration = PowerUpConfig.MagnetDuration;
        _ends[(int)PowerUpKind.Magnet] = Time.time + duration;
        _isMagnet = true;
        PowerUpEvents.OnMagnetPowerUpCollected?.Invoke(duration);

        yield return new WaitForSeconds(duration);

        _isMagnet = false;
        _magnetCoroutine = null;
        PowerUpEvents.OnMagnetPowerUpEnded?.Invoke();
    }

    private void SetJumpForceMultiplier(float multiplier)
    {
        if (_playerController != null)
        {
            _playerController.SetJumpForceMultiplier(multiplier);
        }
    }

    // OnGameReset ve OnGameRestartHold: tum etkileri durdur, bayraklari ve ziplama carpanini sifirla.
    private void ResetPowerUps()
    {
        if (_invincibleCoroutine != null) StopCoroutine(_invincibleCoroutine);
        if (_coinCoroutine != null) StopCoroutine(_coinCoroutine);
        if (_jumpCoroutine != null) StopCoroutine(_jumpCoroutine);
        if (_magnetCoroutine != null) StopCoroutine(_magnetCoroutine);
        _invincibleCoroutine = null;
        _coinCoroutine = null;
        _jumpCoroutine = null;
        _magnetCoroutine = null;

        bool wasInvincible = _isInvincible;
        bool wasCoinDoubled = _isCoinDoubled;
        bool wasJumpBoosted = _isJumpBoosted;
        bool wasMagnet = _isMagnet;
        _isInvincible = false;
        _isCoinDoubled = false;
        _isJumpBoosted = false;
        _isMagnet = false;

        SetJumpForceMultiplier(1f);

        if (wasInvincible) PowerUpEvents.OnInvinciblePowerUpEnded?.Invoke();
        if (wasCoinDoubled) PowerUpEvents.OnCoinsDoubledPowerUpEnded?.Invoke();
        if (wasJumpBoosted) PowerUpEvents.OnTripleJumpPowerUpEnded?.Invoke();
        if (wasMagnet) PowerUpEvents.OnMagnetPowerUpEnded?.Invoke();
    }

    public static void EnablePowerUp(GameObject powerUpObject)
    {
        var renderer = powerUpObject.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.enabled = true;
        }
    }

    public bool IsInvincible()
    {
        return _isInvincible;
    }

    public bool IsCoinDoubled()
    {
        return _isCoinDoubled;
    }

    public bool IsJumpBoosted()
    {
        return _isJumpBoosted;
    }

    public bool IsMagnetActive()
    {
        return _isMagnet;
    }

    public bool IsActive(PowerUpKind kind)
    {
        switch (kind)
        {
            case PowerUpKind.Invincible: return _isInvincible;
            case PowerUpKind.CoinsDoubled: return _isCoinDoubled;
            case PowerUpKind.HighJump: return _isJumpBoosted;
            default: return _isMagnet;
        }
    }

    /// <summary>Kalan sure (sn, olcekli zaman); etkin degilse 0.</summary>
    public float Remaining(PowerUpKind kind)
    {
        return IsActive(kind) ? Mathf.Max(0f, _ends[(int)kind] - Time.time) : 0f;
    }
}
