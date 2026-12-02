using System.Collections;
using Bendrunner.Combo;
using Bendrunner.Pufo;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.ComboPlay
{
    /// <summary>
    /// Gercek Level sahnesi: kurdele kameranin yakin duzlemine degmez, butcede kalir, yeni nesne
    /// yok; Pufo'nun arkaya bakmasi oyuncu fizigini/seridini degistirmez; GameWiring engel mesafesini baglar.
    /// Batch'te WaitForEndOfFrame YOK.
    /// </summary>
    public class ComboRibbonSceneTests
    {
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private IEnumerator Load()
        {
            Time.timeScale = 1f;   // onceki testler duraklatilmis birakmis olabilir
            Time.captureDeltaTime = Dt; // kare = 1/60 sn (batch'te kareler cok kisa: yaylar ve kosu olculebilir ilerlesin)
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
        }

        [UnityTest]
        public IEnumerator Ribbon_NeverTouchesNearClip_StaysInBudget_NoNewObjects()
        {
            yield return Load();
            GameWiring w = FindWiring();
            ComboDirector d = w.Combo;
            Assert.AreSame(w.GameCamera, d.Trail.Viewer, "GameWiring kurdeleye kamerayi verir");
            bool fever = true;
            d.MultiplierOverride = () => 5;
            d.FeverOverride = () => fever;
            var bot = new Bendrunner.Tests.Assembly.RunnerBot(w.World, w.Player);
            yield return Frames(60, bot.Step);
            Assert.IsTrue(d.Trail.Visible, "seviye " + d.Level + " yumusak " + d.State.SmoothLevel + " zaman " + Time.timeScale);
            int trails = RainbowTrail.TotalCreated, quads = QuadPool.TotalCreated;
            Camera cam = w.GameCamera;
            float minDepth = float.MaxValue;
            for (int f = 0; f < 240; f++)
            {
                if (f == 60) InputManager.Inject(Bendrunner.Core.Input.InputCommand.Jump);
                if (f == 140) InputManager.Inject(w.Player.transform.position.x > -1f
                    ? Bendrunner.Core.Input.InputCommand.LaneLeft : Bendrunner.Core.Input.InputCommand.LaneRight);
                bot.Step();
                yield return null;
                Assert.LessOrEqual(d.Trail.ActiveQuads, ComboTuning.TrailMaxQuads);
                Vector3 cp = cam.transform.position, fwd = cam.transform.forward;
                for (int i = 0; i < d.Trail.VertexCount; i++)
                    minDepth = Mathf.Min(minDepth, Vector3.Dot(d.Trail.Vertex(i) - cp, fwd));
            }
            Assert.GreaterOrEqual(minDepth, cam.nearClipPlane + ComboTuning.TrailNearMargin - 0.05f,
                "kurdele yakin duzleme degmez (en yakin " + minDepth + ")");
            Assert.AreEqual(ComboTuning.TrailMaxQuads, d.Trail.ActiveQuads, "seviye 5: butce dolu");
            Assert.AreEqual(trails, RainbowTrail.TotalCreated);
            Assert.AreEqual(quads, QuadPool.TotalCreated);
        }

        [UnityTest]
        public IEnumerator LookBack_DoesNotChangePlayerPhysics_AndWiringProvidesObstacleDistance()
        {
            yield return Load();
            GameWiring w = FindWiring();
            PufoRig rig = w.Pufo;
            Assert.IsNotNull(rig.NextObstacleDistance, "GameWiring engel mesafesini baglar");
            float dist = rig.NextObstacleDistance();
            Assert.Greater(dist, -0.5f);
            Assert.AreEqual(w.NextObstacleDistance(), dist);

            // Bakis guvenli an gelince baslar; bu arada oyuncunun x'i (serit) ve CharacterController degismez.
            yield return WaitUntil(() => rig.LookBack(), "guvenli bakis ani", 1200);
            var cc = w.Player.GetComponent<CharacterController>();
            float x0 = w.Player.transform.position.x, h0 = cc.height;
            float z0 = w.Player.transform.position.z;
            float best = 0f;
            for (int i = 0; i < 40; i++)
            {
                yield return null;
                Assert.AreEqual(x0, w.Player.transform.position.x, 1e-4f, "serit/x degismez");
                Assert.AreEqual(h0, cc.height, 1e-4f);
                Assert.AreEqual(Quaternion.identity, rig.transform.localRotation, "yalniz govde doner, kok degil");
                best = Mathf.Max(best, Mathf.Abs(rig.LookYaw));
            }
            Assert.Greater(w.Player.transform.position.z, z0 + 1f, "kosu surer");
            Assert.Greater(best, 90f);
        }
    }
}
