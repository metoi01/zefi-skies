using System.Collections;
using Bendrunner.Pufo;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Pufo gorsel olcegi tek sabitten (PufoTuning.VisualScale / MenuVisualScale) gelir; carpisma kutulari
    /// (CharacterController) eski degerlerinde; kadrajdaki genislik ~%12-18.
    /// </summary>
    public class PufoScaleTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return UnloadAll();
        }

        [Test]
        public void Sabitler_AraliktaVeMenuBiraz_Buyuk()
        {
            Assert.GreaterOrEqual(PufoTuning.VisualScale, 1.0f);
            Assert.LessOrEqual(PufoTuning.VisualScale, 1.15f, "1,5 kadraji fazla kapliyordu");
            Assert.GreaterOrEqual(PufoTuning.MenuVisualScale, PufoTuning.VisualScale);
            Assert.LessOrEqual(PufoTuning.MenuVisualScale, 1.35f);
        }

        [UnityTest]
        public IEnumerator Level_PufoOlcegiSabitten_ColliderDegismedi()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            Vector3 s = w.Pufo.transform.localScale;
            Assert.AreEqual(PufoTuning.VisualScale, s.x, 1e-5f);
            Assert.AreEqual(PufoTuning.VisualScale, s.y, 1e-5f);
            Assert.AreEqual(PufoTuning.VisualScale, s.z, 1e-5f);

            // Fizik boyutlari ESKI degerlerinde (yalniz gorsel kuculdu).
            CharacterController cc = w.Player.GetComponent<CharacterController>();
            Assert.AreEqual(2f, cc.height, 1e-5f, "CharacterController boyu");
            Assert.AreEqual(0.5f, cc.radius, 1e-5f, "CharacterController yaricapi");
            Assert.AreEqual(new Vector3(0f, 1f, 0f), cc.center);
            Assert.AreEqual(Vector3.one, w.Player.transform.localScale, "Player (collider sahibi) olcegi 1");
        }

        [UnityTest]
        public IEnumerator Level_PufoKadrajdaEkranGenisliginin_Yuzde12ile19u()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            yield return Frames(3);
            Camera cam = w.GameCamera;
            Vector3 toPufo = w.Pufo.transform.position - cam.transform.position;
            float depth = Vector3.Dot(toPufo, cam.transform.forward);
            float width = 2f * PufoTuning.BodyHalfXZ * PufoTuning.VisualScale;
            const float aspect = 9f / 16f;   // dikey telefon

            float AtFov(float fov) { return width / (2f * depth * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect); }
            float calm = AtFov(60f), fast = AtFov(70f);   // CameraJuice tam hizda +10 derece
            TestContext.Out.WriteLine("[PufoScale] derinlik " + depth.ToString("0.00") + " m, govde " + width.ToString("0.00") + " m; durgun %" + (calm * 100f).ToString("0.0") + ", tam hiz %" + (fast * 100f).ToString("0.0"));
            Assert.LessOrEqual(calm, 0.185f, "durgun kadrajda Pufo cok genis");
            Assert.GreaterOrEqual(fast, 0.12f, "tam hizda Pufo cok kucuk");
        }

        [UnityTest]
        public IEnumerator Menu_PufoOlcegiMenuSabitinden()
        {
            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            Assert.NotNull(menu);
            Assert.AreEqual(PufoTuning.MenuVisualScale, menu.Pufo.transform.localScale.x, 1e-5f);
            Assert.AreEqual(PufoTuning.MenuVisualScale, menu.Pufo.transform.localScale.z, 1e-5f);
        }
    }
}
