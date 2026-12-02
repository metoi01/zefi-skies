using Bendrunner.Core.Chunks;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Guclendirici toplama: dort guclendirici olayindan hangisi kendi nesnesi icin gelirse gelsin gizlenir
    /// (turden bagimsiz). Havuzdan yeniden kullanimda ResetPickup() ile acilir.
    /// </summary>
    public sealed class PowerUpPickup : MonoBehaviour
    {
        public PowerUpKind Kind;

        public bool Collected { get; private set; }

        private void OnEnable()
        {
            CollisionDetection.CollidedInvinciblePowerUp += HandleCollided;
            CollisionDetection.CollidedCoinPowerUp += HandleCollided;
            CollisionDetection.CollidedJumpPowerUp += HandleCollided;
            CollisionDetection.CollidedMagnetPowerUp += HandleCollided;
        }

        private void OnDisable()
        {
            CollisionDetection.CollidedInvinciblePowerUp -= HandleCollided;
            CollisionDetection.CollidedCoinPowerUp -= HandleCollided;
            CollisionDetection.CollidedJumpPowerUp -= HandleCollided;
            CollisionDetection.CollidedMagnetPowerUp -= HandleCollided;
        }

        private void HandleCollided(GameObject other)
        {
            if (other == gameObject) SetVisible(false);
        }

        public void ResetPickup()
        {
            SetVisible(true);
        }

        private void SetVisible(bool visible)
        {
            Collected = !visible;
            PickupVisibility.Set(gameObject, visible);
        }
    }
}
