using System;
using Bendrunner;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using UnityEngine;

/// <summary>
/// Oyuncu tetikleyici olaylari. Engel ("Obstacle"): ayni nesnede PlayerController varsa carpma siniflandirilir
/// (sersemleme + ikinci sans): StrikeClassifier (ContactInfo.ToStrikeInput) -&gt; PlayerController.Stumble kurallari -&gt;
/// Crashed = olum, Stumbled = sersemleme (kosu surer), Caught = Grumbo yakaladi (olum, ayri neden),
/// Absorbed = ShieldBlocked, Ignored = dokunulmazlik. GapFall (bulut agi) her zaman Stumble girdisidir.
/// Fever (PlayerController.Fever.Invulnerable): engel temasi siniflandirilmaz, FeverBoost.Bump (ceza yok); Gap dususu sayilmaz.
/// PlayerController yoksa (eski kurulum, sahnesiz testler) eski davranis: kalkan yoksa her temas olum.
/// </summary>
public class CollisionDetection : MonoBehaviour
{
    public const string MagnetPowerUpTag = "MagnetPowerUp";

    public static Action Collided;
    public static Action<GameObject> CollidedCoin;
    public static Action<GameObject> CollidedInvinciblePowerUp;
    public static Action<GameObject> CollidedCoinPowerUp;
    public static Action<GameObject> CollidedJumpPowerUp;
    public static Action<GameObject> CollidedMagnetPowerUp;
    public static Action PowerUpCollected;
    public static Func<bool> CheckInvincible;

    /// <summary>Kalkan acikken engele girildi (carpma yok sayildi): kabarcik parlamasi, kamera durtusu, ses.</summary>
    public static Action<GameObject> ShieldBlocked;

    private PlayerController _controller;
    private bool _controllerLooked;

    /// <summary>Ayni nesnedeki PlayerController (yoksa null: eski "her temas olum" yolu).</summary>
    private PlayerController Controller
    {
        get
        {
            if (!_controllerLooked)
            {
                _controller = GetComponent<PlayerController>();
                _controllerLooked = true;
            }
            return _controller;
        }
    }

    private void OnEnable()
    {
        PlayerEvents.GapFall += HandleGapFall;
    }

    private void OnDisable()
    {
        PlayerEvents.GapFall -= HandleGapFall;
    }

    private static bool ShieldActive()
    {
        return CheckInvincible != null && CheckInvincible.Invoke();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Obstacle"))
        {
            PlayerController pc = Controller;
            bool shield = ShieldActive();
            if (pc == null)
            {
                if (shield) ShieldBlocked?.Invoke(other.gameObject);
                else Die(false);
                return;
            }
            if (GameLogic._gameState == GameLogic.GameState.RestartingHold) return; // kosu bitti: ikinci olum/sayim yok
            ContactInfo contact = pc.BuildContact(other);
            StrikeInput input = contact.ToStrikeInput(PlayerTuning.Radius, shield);
            if (StrikeClassifier.IsDeckSurfaceContact(input)) return; // vagon ustune temas = guverte yuzeyi
            // Zemin alani bagliyken vagonun yan kutulari sayilmaz: yandan giris tek mekanizmayla (PlayerController analitik duvari)
            // karara baglanir; duvarda duran govde (2,2 m) yan kutuya (dis kenar 1,9) degse de ikinci temas (cift ShieldBlocked) yok.
            if (pc.Ground != null && Bendrunner.World.ObstacleFactory.IsWagonSideBox(other, contact.Kind)) return;
            // Fever: yalniz gercek engel temasi (guverte yuzeyi ve vagon yan kutusu yukarida ayiklandi) yumusak bump olur.
            if (pc.Fever.Invulnerable)
            {
                pc.Fever.Bump(other.transform.position);
                return;
            }
            StrikeResult result = StrikeClassifier.Classify(input);
            Resolve(pc, result, other.gameObject, contact, true);
        }
        else if (other.gameObject.CompareTag("Coin"))
        {
            CollidedCoin?.Invoke(other.gameObject);
        }
        else if (other.gameObject.CompareTag("InvinciblePowerUp"))
        {
            CollidedInvinciblePowerUp?.Invoke(other.gameObject);
            PowerUpCollected?.Invoke();
        }
        else if (other.gameObject.CompareTag("CoinPowerUp"))
        {
            CollidedCoinPowerUp?.Invoke(other.gameObject);
            PowerUpCollected?.Invoke();
        }
        else if (other.gameObject.CompareTag("JumpPowerUp"))
        {
            CollidedJumpPowerUp?.Invoke(other.gameObject);
            PowerUpCollected?.Invoke();
        }
        else if (other.gameObject.CompareTag(MagnetPowerUpTag))
        {
            CollidedMagnetPowerUp?.Invoke(other.gameObject);
            PowerUpCollected?.Invoke();
        }
    }

    /// <summary>
    /// Tetikleyicisiz (analitik) temas: PlayerController vagon yan duvarini GroundField'dan yakalar (fizik adimi gecikmesi
    /// yok, kare hizindan bagimsiz). Tetikleyici temasiyla ayni yol: kalkan, guverte yuzeyi ayiklamasi, StrikeClassifier,
    /// StumbleState (dokunulmazlik ikinci sayimi engeller).
    /// </summary>
    public static void ResolveAnalyticContact(PlayerController pc, ContactInfo contact)
    {
        if (pc == null || GameLogic._gameState != GameLogic.GameState.Playing) return;
        StrikeInput input = contact.ToStrikeInput(PlayerTuning.Radius, ShieldActive());
        if (StrikeClassifier.IsDeckSurfaceContact(input)) return;
        // Fever: ceza yok (Stumble/Caught yok) ama duvar govdeyi disarida tutmaya devam eder (x kiskaci cagirandan once
        // uygulandi): dokunulmaz Pufo vagonun icinden gecmez.
        if (pc.Fever.Invulnerable)
        {
            pc.Fever.Bump(contact.Pos);
            return;
        }
        Resolve(pc, StrikeClassifier.Classify(input), contact.Obstacle, contact, true);
    }

    // Bulut agi geri firlatti (PlayerController.GapBounce): Gap dususu = Stumble (Shield yutar, dokunulmazlikta sayilmaz).
    private void HandleGapFall()
    {
        PlayerController pc = Controller;
        if (pc == null || GameLogic._gameState != GameLogic.GameState.Playing) return;
        if (pc.Fever.Invulnerable) return; // Fever'da Gap dususu ceza vermez (kopru zaten zemin sayar)
        StrikeResult result = ShieldActive() ? StrikeResult.Absorbed : StrikeResult.Stumble;
        Resolve(pc, result, null, default(ContactInfo), false);
    }

    private static void Resolve(PlayerController pc, StrikeResult result, GameObject obstacle, ContactInfo contact, bool hasContact)
    {
        switch (pc.Stumble.Strike(result))
        {
            case StrikeOutcome.Absorbed:
                ShieldBlocked?.Invoke(obstacle);
                break;
            case StrikeOutcome.Stumbled:
                pc.BeginStumble(contact, hasContact);
                break;
            case StrikeOutcome.Caught:
                Die(true);
                break;
            case StrikeOutcome.Crashed:
                Die(false);
                break;
        }
    }

    // Kosu biter: caught = Grumbo yakaladi (Caught olayi Hit/Collided'dan once: oturum nedeni kaydeder).
    private static void Die(bool caught)
    {
        GameLogic._gameState = GameLogic.GameState.RestartingHold;
        if (caught) PlayerEvents.RaiseCaught();
        PlayerEvents.RaiseHit();
        Collided?.Invoke();
    }
}
