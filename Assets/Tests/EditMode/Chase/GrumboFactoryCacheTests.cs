using Bendrunner.Chaser;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Grumbo statik mesh onbellegi: Editor'de Resources.UnloadUnusedAssets / sahne gecisi / baska bir testin DestroyImmediate'i
    /// mesh'leri yok edebilir (C# referansi kalir, Unity nesnesi gider). Onbellek yok edilmis mesh'i yakalayip yeniden kurmali
    /// (2026-12-02: ChaserAssetTests MissingReferenceException, yalniz Editor'de).
    /// </summary>
    public class GrumboFactoryCacheTests
    {
        [SetUp]
        public void SetUp() { GrumboFactory.Warm(); }

        // Onbellek bozuk kalmasin: sonraki testler yeniden kurulmus mesh'leri gorur.
        [TearDown]
        public void TearDown() { GrumboFactory.Warm(); }

        private static void AssertAllAlive()
        {
            for (int i = 0; i < GrumboFactory.PuffCount; i++)
                Assert.IsTrue(GrumboFactory.PuffMesh(i) != null, "Puff" + i + " yok edilmis mesh dondurdu");
            Assert.IsTrue(GrumboFactory.EyesMesh != null, "Eyes");
            Assert.IsTrue(GrumboFactory.CheekMesh != null, "Cheek");
            Assert.IsTrue(GrumboFactory.BrowMesh != null, "Brow");
            Assert.IsTrue(GrumboFactory.DropMesh != null, "Drop");
            // Gercekten okunabilir (MissingReferenceException atmaz).
            Assert.Greater(GrumboFactory.PuffMesh(0).vertexCount, 0);
            Assert.Greater(GrumboFactory.EyesMesh.vertexCount, 0);
            Assert.Greater(GrumboFactory.DropMesh.vertexCount, 0);
        }

        [Test]
        public void AllMeshesDestroyed_AccessorsRebuild()
        {
            for (int i = 0; i < GrumboFactory.PuffCount; i++) Object.DestroyImmediate(GrumboFactory.PuffMesh(i));
            Object.DestroyImmediate(GrumboFactory.EyesMesh);
            Object.DestroyImmediate(GrumboFactory.CheekMesh);
            Object.DestroyImmediate(GrumboFactory.BrowMesh);
            Object.DestroyImmediate(GrumboFactory.DropMesh);
            AssertAllAlive();
        }

        [Test]
        public void OnlyEyesDestroyed_Rebuilds()
        {
            Object.DestroyImmediate(GrumboFactory.EyesMesh);
            AssertAllAlive();
        }

        [Test]
        public void OnlyOnePuffDestroyed_Rebuilds()
        {
            Object.DestroyImmediate(GrumboFactory.PuffMesh(GrumboFactory.PuffCount - 1));
            AssertAllAlive();
        }

        [Test]
        public void Build_AfterMeshesDestroyed_EveryPartHasLiveMesh()
        {
            Object.DestroyImmediate(GrumboFactory.DropMesh);
            Object.DestroyImmediate(GrumboFactory.PuffMesh(0));
            GrumboRig rig = GrumboFactory.Build(null);
            try
            {
                foreach (MeshFilter mf in rig.Root.GetComponentsInChildren<MeshFilter>())
                    Assert.IsTrue(mf.sharedMesh != null, mf.name + " yok edilmis mesh");
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void Warm_WhenAlive_KeepsSameMeshes()
        {
            Mesh puff = GrumboFactory.PuffMesh(0), eyes = GrumboFactory.EyesMesh;
            GrumboFactory.Warm();
            Assert.AreSame(puff, GrumboFactory.PuffMesh(0), "saglam onbellek yeniden kurulmamali");
            Assert.AreSame(eyes, GrumboFactory.EyesMesh);
        }
    }
}
