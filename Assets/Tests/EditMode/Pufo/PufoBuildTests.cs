using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Pufo
{
    // Rig duzenleyicide (Awake/OnEnable olmadan) kurulur; Advance elle cagrilir.
    public class PufoBuildTests
    {
        private const float Dt = 1f / 60f;
        private GameObject _root;
        private PufoRig _rig;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PufoTestRoot");
            _rig = PufoFactory.Create(_root.transform);
        }

        [TearDown]
        public void TearDown()
        {
            var mats = new HashSet<Material>();
            foreach (var r in _root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            Object.DestroyImmediate(_root);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }

        private static readonly string[] Expected =
        {
            "Body", "Torso", "Belly", "EyeL", "EyeR", "CheekL", "CheekR",
            "FootL", "FootR", "Tail", "Tuft", "TuftA", "TuftB", "TuftC"
        };

        private Transform Find(string name)
        {
            foreach (var t in _rig.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        [Test]
        public void Build_CreatesAllParts()
        {
            Assert.IsTrue(_rig.IsBuilt);
            foreach (var n in Expected) Assert.IsNotNull(Find(n), n);
        }

        [Test]
        public void Build_AddsNoColliders()
        {
            Assert.AreEqual(0, _rig.GetComponentsInChildren<Collider>(true).Length);
            Assert.IsNull(_rig.GetComponent<Collider>());
        }

        [Test]
        public void Build_IsIdempotent()
        {
            int before = _rig.GetComponentsInChildren<Transform>(true).Length;
            _rig.Build();
            Assert.AreEqual(before, _rig.GetComponentsInChildren<Transform>(true).Length);
        }

        [Test]
        public void Build_TorsoGrowsUpwardFromBodyPivot()
        {
            Transform torso = Find("Torso");
            Assert.AreEqual(0.5f * torso.localScale.y, torso.localPosition.y, 1e-4f); // taban pivotta
            Assert.AreEqual(1.2f, torso.localScale.y, 1e-4f);
        }

        [Test]
        public void Build_TorsoUsesPalettePufoBody()
        {
            Material m = Find("Torso").GetComponent<Renderer>().sharedMaterial;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.GetColor("_Color");
            Color32 got = c;
            Color32 expected = Palette.PufoBody;
            Assert.AreEqual(expected.r, got.r);
            Assert.AreEqual(expected.g, got.g);
            Assert.AreEqual(expected.b, got.b);
        }

        [TestCase(PufoState.Jump, 0.25f)]
        [TestCase(PufoState.Slide, PufoTuning.SlideLongS)]
        [TestCase(PufoState.Hit, -0.5f)]
        [TestCase(PufoState.Idle, 0f)]
        public void DebugForcePose_SettlesNearStateTarget(PufoState state, float expectedS)
        {
            _rig.RunSpeed01 = 0f;
            _rig.DebugForcePose(state, 2f);
            Assert.AreEqual(expectedS, _rig.S, 0.01f);
            Assert.AreEqual(state, _rig.State);
        }

        [Test]
        public void DebugForcePose_SlideLiesOnBellyHeadForward()
        {
            _rig.DebugForcePose(PufoState.Slide, 2f);
            // Slide pozu: karakter sayfasindaki karin ustu "tavsan" pozu: bas onde (+z), karin altta
            // uzun eksen yatay ve enlemesine (yan donus ~88 derece), uzun eksen etrafinda ~38 derece yan yatik
            Assert.Greater(Mathf.Abs(_rig.HeadingDeg), 60f, "uzun eksen enlemesine");
            Assert.Less(Mathf.Abs(_rig.Body.up.y), 0.25f, "govde yatik");
            Assert.Greater(Vector3.Dot(_rig.Body.forward, Vector3.down), 0.6f, "karin altta (yan yatik)");
        }

        [Test]
        public void ReducedMotion_SlideIsFlatLowPoseWithoutRotation()
        {
            _rig.ReducedMotion = true;
            _rig.DebugForcePose(PufoState.Slide, 1f);
            // Kayma: donus yok ama basik alcak kayma pozu okunur (hacim korunur)
            Vector3 sc = _rig.Body.localScale;
            Assert.AreEqual(1f + PufoTuning.SlideReducedS, sc.y, 1e-3f);
            Assert.AreEqual(1f, sc.x * sc.y * sc.z, 1e-3f);
            Assert.Less(Quaternion.Angle(_rig.Body.localRotation, Quaternion.identity), 0.01f); // donus yok
            Assert.AreEqual(0.5f, Find("EyeL").localScale.y, 1e-3f);  // yarim kapali goz
        }

        [Test]
        public void ReducedMotion_CheerDoesNotHop()
        {
            _rig.ReducedMotion = true;
            _rig.Cheer();
            for (int i = 0; i < 60; i++) _rig.Advance(Dt);
            Assert.AreEqual(0.06f, _rig.Body.localPosition.y, 1e-4f);
        }

        [Test]
        public void Cheer_HopsTwiceAndLandsBackOnGround()
        {
            _rig.Cheer();
            int ups = 0;
            bool wasUp = false;
            for (int i = 0; i < 240; i++)
            {
                _rig.Advance(Dt);
                bool up = _rig.Body.localPosition.y > 0.06f + 1e-3f;
                if (up && !wasUp) ups++;
                wasUp = up;
            }
            Assert.AreEqual(2, ups);
            Assert.AreEqual(0.06f, _rig.Body.localPosition.y, 1e-4f);
        }

        [Test]
        public void Advance_ZeroOrNegativeDtChangesNothing()
        {
            _rig.DebugForcePose(PufoState.Jump, 0.1f);
            float s = _rig.S;
            _rig.Advance(0f);
            _rig.Advance(-1f);
            Assert.AreEqual(s, _rig.S);
        }
    }
}
