using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Kendi y ekseninde sabit acisal hizla doner (hiz, sure degil; ease yok).</summary>
    public sealed class Spin : MonoBehaviour
    {
        public float DegreesPerSecond = 180f;

        private void Update()
        {
            transform.Rotate(0f, DegreesPerSecond * Time.deltaTime, 0f, Space.World);
        }
    }
}
