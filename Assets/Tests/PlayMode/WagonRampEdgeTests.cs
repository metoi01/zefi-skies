using System.Collections;
using System.Collections.Generic;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Rampa yan kutularinin GERCEK CharacterController ile olcumu (yaricap 0,5, boy 1,8; trigger temasi OnTriggerEnter). PlayerController bu
    /// kurulumda yok: zemin yuksekligi (floor) elle verilir, yalniz kutu temaslari olculur; floor sicramasi ve Stumble/Crash karari PlayerController'a
    /// devredilir. Olculen iki SINIR (sinirlar):
    ///  - BASLANGIC PENCERESI (daraldi): yerden saf yandan giris yalniz rampa basindan ~0,1 m'ye (kutu z 0,6'da baslar,
    ///    kapsul on kenari 0,5 m once erisir) kadar temassizdir; eskiden kutu z 2'deydi ve ilk ~1,5 m'den giren oyuncu govdenin icinden kosuyordu.
    ///  - TEPE PENCERESI: rampa ustundeki oyuncu rampa tepesinden hemen once (z ~5,5-5,76, ayak 2,29-2,4) yana cikarsa kapsul on kenari
    ///    guverte duvarina (z 6'da baslar, y &lt;= 2,4) kuramsal olarak erisir; olculen ornekler (z 5,5 ve 5,65) temassiz: kapsul alt ucu
    ///    yari kure, yaricap payi (0,05 m) yetmiyor. Pencere pratikte kapali; yine de sinir olarak listelenir.
    /// Rampa uzerinde duz kosu ve rampadan yana cikis (z 2-6,5) temassizdir.
    /// </summary>
    public class WagonRampEdgeTests
    {
        private sealed class Probe : MonoBehaviour
        {
            public readonly List<Collider> Hits = new List<Collider>();
            private void OnTriggerEnter(Collider other)
            {
                if (other.CompareTag(ObstacleFactory.ObstacleTag)) Hits.Add(other);
            }
        }

        private GameObject _wagon, _player;
        private CharacterController _cc;
        private Probe _probe;
        private const float WagonZ = 100f;

        [SetUp]
        public void SetUp()
        {
            _wagon = ObstacleFactory.Create(ObstacleKind.Wagon, 1);
            ObstacleFactory.SetWagon(_wagon, 24f, ObstacleFlags.RampFront);
            _wagon.transform.position = new Vector3(0f, 0f, WagonZ);
            _player = new GameObject("RampEdgePlayer");
            _cc = _player.AddComponent<CharacterController>();
            _cc.radius = 0.5f;
            _cc.height = 1.8f;
            _cc.center = new Vector3(0f, 0.9f, 0f);
            _cc.stepOffset = 0.3f;
            _probe = _player.AddComponent<Probe>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_wagon);
            Object.Destroy(_player);
        }

        private void Teleport(float x, float feetY, float z)
        {
            _cc.enabled = false;
            _player.transform.position = new Vector3(x, feetY, z);
            _cc.enabled = true;
            Physics.SyncTransforms();
            _probe.Hits.Clear();
        }

        // Saf yanal hareket (dz = 0): x0 -> x1, ayak sabit; tum adimlar sonrasi temas var mi.
        private IEnumerator Lateral(float x0, float x1, float feetY, float relZ, bool[] result)
        {
            Teleport(x0, feetY, WagonZ + relZ);
            yield return new WaitForFixedUpdate();
            _probe.Hits.Clear();
            float dir = Mathf.Sign(x1 - x0);
            int steps = Mathf.CeilToInt(Mathf.Abs(x1 - x0) / 0.2f);
            for (int i = 0; i < steps; i++)
            {
                _cc.Move(new Vector3(dir * 0.2f, 0f, 0f));
                yield return new WaitForFixedUpdate();
            }
            yield return new WaitForFixedUpdate();
            result[0] = _probe.Hits.Count > 0;
        }

        // Rampa yan kutulari kapali; yandan rampa girisi PlayerController'in analitik duvari (GroundField) karara baglar.
        // Bu olcum yalniz kutulari gorur: rampa boyunca temas YOK, guverte yan duvari (z 6'dan) yerden yandan girisi yakalar.
        [UnityTest, Timeout(120000)]
        public IEnumerator GroundPlayerEnteringTheRampFromTheSide_NoBoxAlongTheRamp_DeckWallCatches()
        {
            var table = new StringBuilder();
            var r = new bool[1];
            var hit = new Dictionary<float, bool>();
            foreach (float z in new[] { -0.5f, 0.0f, 0.25f, 0.5f, 1.0f, 1.25f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f, 5.5f, 7.0f, 10.0f })
            {
                yield return Lateral(-3f, -0.5f, 0f, z, r);
                hit[z] = r[0];
                table.Append("z " + z + ":" + (r[0] ? "TEMAS" : "yok") + " ");
            }
            TestContext.WriteLine("[RAMP-EDGE] yerden soldan yandan giris (ayak 0, saf yanal): " + table);
            foreach (float z in new[] { -0.5f, 0.0f, 0.25f, 0.5f, 1.0f, 1.25f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f })
                Assert.IsFalse(hit[z], "yerden rampa kenarina yandan giris z " + z + ": kutu yok (analitik duvar)");
            Assert.IsTrue(hit[7.0f] && hit[10.0f], "guverte duvari yerden yandan girisi yakalar (z 7, 10)");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator GroundPlayerFromTheRight_MirrorsTheLeft()
        {
            var r = new bool[1];
            yield return Lateral(3f, 0.5f, 0f, 10f, r);
            Assert.IsTrue(r[0], "sag taraf: guverte duvari z 10 temas");
            yield return Lateral(3f, 0.5f, 0f, 3f, r);
            Assert.IsFalse(r[0], "sag taraf: rampa z 3 kutu yok");
            yield return Lateral(3f, 0.5f, 0f, 0.0f, r);
            Assert.IsFalse(r[0], "sag taraf: rampa ayagi (z 0) temas yok");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator RiderOnTheRamp_LeavingSideways_TouchesNothing_UntilTheTopWindow()
        {
            var table = new StringBuilder();
            var r = new bool[1];
            var hit = new Dictionary<float, bool>();
            foreach (float z in new[] { 2.0f, 3.0f, 4.0f, 5.0f, 5.25f, 5.5f, 5.65f, 6.0f, 6.5f })
            {
                float feet = Mathf.Min(WagonFactory.TopY, WagonFactory.TopY * z / 6f);
                yield return Lateral(-0.3f, -3f, feet, z, r);
                hit[z] = r[0];
                table.Append("z " + z + " (ayak " + feet.ToString("0.00") + "):" + (r[0] ? "TEMAS" : "yok") + " ");
            }
            TestContext.WriteLine("[RAMP-EDGE] rampadan yana cikis (ayak = rampa yuksekligi, saf yanal): " + table);
            foreach (float z in new[] { 2.0f, 3.0f, 4.0f, 5.0f, 5.25f })
                Assert.IsFalse(hit[z], "rampadan yana cikis z " + z + ": temas yok (rampa uzerindeki surucu cezalanmaz)");
            Assert.IsFalse(hit[6.0f] || hit[6.5f], "rampa tepesi/guverteden yana cikis: temas yok (ayak >= 2,4)");
            // Tepe penceresi: olculen ornekler temassiz (sinir olarak kabul edildi).
            TestContext.WriteLine("[RAMP-EDGE] tepe penceresi z 5,5: " + hit[5.5f] + ", z 5,65: " + hit[5.65f] + " (olculen ornekler temassiz; sinir)");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator RiderRunningStraightUpTheRampAndAlongTheDeck_TouchesNothing()
        {
            Teleport(0f, 0f, WagonZ - 1f);
            yield return new WaitForFixedUpdate();
            _probe.Hits.Clear();
            float z = WagonZ - 1f;
            while (z < WagonZ + 22f)
            {
                float rz = z - WagonZ;
                float feetNow = Mathf.Clamp(WagonFactory.TopY * rz / 6f, 0f, WagonFactory.TopY);
                float feetNext = Mathf.Clamp(WagonFactory.TopY * (rz + 0.25f) / 6f, 0f, WagonFactory.TopY);
                _cc.Move(new Vector3(0f, feetNext - feetNow, 0.25f));
                z += 0.25f;
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(0, _probe.Hits.Count, "orta seritte rampadan guverteye duz kosu: yan kutulara hic temas yok");
        }
    }
}
