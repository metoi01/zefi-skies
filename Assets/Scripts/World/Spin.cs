using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Kendi y ekseninde sabit acisal hizla doner (hiz, sure degil; ease yok).
    /// PhaseDegreesPerMeter != 0 ise aci ortak saatten ve dunya z'sinden: aci = t x hiz + z x faz. Boylece ayni anda dogan
    /// coin dizisi hep birlikte yandan ince cizgiye donmez; donus yol boyunca akan bir dalga olur (yay okunur).</summary>
    public sealed class Spin : MonoBehaviour
    {
        public float DegreesPerSecond = 180f;
        public float PhaseDegreesPerMeter;

        private void Update()
        {
            if (PhaseDegreesPerMeter == 0f)
            {
                transform.Rotate(0f, DegreesPerSecond * Time.deltaTime, 0f, Space.World);
                return;
            }
            float angle = (Time.time * DegreesPerSecond + transform.position.z * PhaseDegreesPerMeter) % 360f;
            transform.rotation = Quaternion.Euler(0f, angle, 0f);
        }
    }
}
