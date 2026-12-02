using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Coin toplama: CollisionDetection.CollidedCoin kendi nesnesi icin gelirse gorunmez ve dokunulmaz olur.
    /// Havuzdan yeniden kullanimda ResetPickup() ile acilir.
    /// </summary>
    public sealed class CoinPickup : MonoBehaviour
    {
        public bool Collected { get; private set; }

        private void OnEnable()
        {
            CollisionDetection.CollidedCoin += HandleCollided;
        }

        private void OnDisable()
        {
            CollisionDetection.CollidedCoin -= HandleCollided;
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
