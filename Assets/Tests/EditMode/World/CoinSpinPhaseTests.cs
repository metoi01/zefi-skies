using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Coin donus fazi yol boyunca kayar: ayni anda 2 m arayla duran iki coin farkli acida (24 derece/m x 2 m = 48 derece);
    /// ayni z'deki iki coin ayni acida (ortak saat, dogus anindan bagimsiz). Kirilma (MUTASYON): faz kapatilirsa (0) iki coin
    /// ayni acida kalir.
    /// </summary>
    public class CoinSpinPhaseTests
    {
        [Test]
        public void CoinSpin_PhaseFollowsRoadDistance()
        {
            GameObject a = CoinFactory.Create(), b = CoinFactory.Create(), c = CoinFactory.Create();
            try
            {
                a.transform.position = new Vector3(0f, 1f, 10f);
                b.transform.position = new Vector3(0f, 1f, 12f);
                c.transform.position = new Vector3(4f, 1f, 10f);
                c.transform.Rotate(0f, 77f, 0f); // farkli dogus acisi: ortak saat bunu siler
                System.Reflection.MethodInfo update = typeof(Spin).GetMethod("Update",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                foreach (GameObject g in new[] { a, b, c }) update.Invoke(g.GetComponent<Spin>(), null);
                float ya = a.transform.eulerAngles.y, yb = b.transform.eulerAngles.y, yc = c.transform.eulerAngles.y;
                Assert.AreEqual(2f * CoinFactory.SpinPhaseDegreesPerMeter, Mathf.Abs(Mathf.DeltaAngle(ya, yb)), 0.01f);
                Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(ya, yb)), 30f, "komsu coin'ler farkli fazda");
                Assert.AreEqual(0f, Mathf.DeltaAngle(ya, yc), 0.01f, "ayni z ayni faz");
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
                Object.DestroyImmediate(c);
            }
        }
    }
}
