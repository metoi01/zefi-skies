using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Haksizlik guvencesi, Drop kolu: SkyDropDirector.SuppressTelegraphFor ve ClearDropsInRange.
    /// Sahte parca kaynagi (SkyRig); zaman elle (dt = 1/60). Beklenen degerler kuraldan: v = 12 m/sn'de telegraph
    /// d &lt;= 20,4, inis d = 7,2, ilk gorulusunde d &lt; 9,6 ise atlama.
    /// </summary>
    public class SkyDropClearTests
    {
        private const float V = 12f;
        private const float DropZ = 205f; // DropChunk(startZ 200): on yuz z 205

        private static void RunUntilDistance(SkyRig rig, float distance)
        {
            int guard = 0;
            while (DropZ - rig.Z > distance && guard++ < 6000) rig.Step(V);
            Assert.Less(guard, 6000, "mesafeye ulasilamadi");
        }

        // ---------------------------------------------------------------- bastirma

        [Test]
        public void Suppress_NoNewTelegraph_WhileActive_ThenHeldDropBelowMinWarningIsSkipped()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                RunUntilDistance(rig, SkyDropDirector.TelegraphDistance(V) + 3f);
                Assert.AreEqual(0, rig.Dir.TelegraphCount, "henuz halka yok");
                rig.Dir.SuppressTelegraphFor(1.2f);
                Assert.AreEqual(1.2f, rig.Dir.TelegraphSuppressRemaining, 1e-4f);
                // 1,15 sn: halka (d <= 20,4) esigi gecilir ama bastirma surer.
                for (int i = 0; i < 69; i++)
                {
                    rig.Step(V);
                    Assert.AreEqual(0, rig.Dir.TelegraphCount, "bastirma surerken yeni telegraph baslamaz (kare " + i + ")");
                    Assert.AreEqual(0, rig.Dir.ActiveTelegraphs);
                }
                Assert.Less(DropZ - rig.Z, SkyDropDirector.TelegraphDistance(V), "esik gecildi (testin bastirmayi sinadigi an)");
                // Bastirma bitince kalan uyari v x 0,8'den kisa: uyarisiz Block belirmez, Drop atlanir.
                for (int i = 0; i < 20; i++) rig.Step(V);
                Assert.AreEqual(0f, rig.Dir.TelegraphSuppressRemaining, "sure doldu");
                Assert.AreEqual(0, rig.Dir.TelegraphCount, "atlandi: halka hic acilmadi");
                Assert.AreEqual(1, rig.Dir.SkippedCount, "uyarisi kisalan Drop atlandi");
                Assert.AreEqual(0, rig.Dir.ActiveDrops);
            }
        }

        [Test]
        public void Suppress_Short_DelaysTelegraph_ThenDropFallsWithAdequateWarning()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                RunUntilDistance(rig, SkyDropDirector.TelegraphDistance(V) + 1f);
                rig.Dir.SuppressTelegraphFor(0.5f);
                for (int i = 0; i < 25; i++) { rig.Step(V); Assert.AreEqual(0, rig.Dir.TelegraphCount, "kare " + i); }
                for (int i = 0; i < 20 && rig.Dir.TelegraphCount == 0; i++) rig.Step(V);
                Assert.AreEqual(1, rig.Dir.TelegraphCount, "bastirma bitince halka acilir (kalan uyari >= v x 0,8)");
                Assert.AreEqual(0, rig.Dir.SkippedCount);
                Assert.GreaterOrEqual(rig.Dir.LastTelegraphDistance, V * SkyDropDirector.MinWarnSeconds, "kalan uyari >= 0,8 sn");
                for (int i = 0; i < 400 && !rig.Dir.DropAt(0).Landed; i++) rig.Step(V);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed, "Drop yine yere iner");
            }
        }

        [Test]
        public void Suppress_Control_WithoutSuppression_TelegraphOpensAtThreshold()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                RunUntilDistance(rig, SkyDropDirector.TelegraphDistance(V) - 1f);
                Assert.AreEqual(1, rig.Dir.TelegraphCount, "pozitif kontrol: bastirma yokken halka acilir");
            }
        }

        [Test]
        public void Suppress_OpenTelegraph_Continues_AndLongerDurationWins()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                RunUntilDistance(rig, SkyDropDirector.TelegraphDistance(V) - 1f);
                Assert.AreEqual(1, rig.Dir.TelegraphCount);
                rig.Dir.SuppressTelegraphFor(1.2f);
                rig.Dir.SuppressTelegraphFor(0.3f);
                Assert.AreEqual(1.2f, rig.Dir.TelegraphSuppressRemaining, 1e-4f, "kisa cagri uzun olani kisaltmaz");
                Assert.Greater(rig.Dir.ActiveTelegraphs, 0, "acik halka surer");
                for (int i = 0; i < 400 && !rig.Dir.DropAt(0).Landed; i++) rig.Step(V);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed, "acik olan Drop bastirmadan etkilenmez");
            }
        }

        [Test]
        public void Suppress_Timer_IsGameTime_PausedWhenDtZero_AndResetClears()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.SuppressTelegraphFor(1.2f);
                for (int i = 0; i < 30; i++) rig.Dir.Tick(0f, V, 0f); // duraklatma (timeScale 0 -> dt 0)
                Assert.AreEqual(1.2f, rig.Dir.TelegraphSuppressRemaining, 1e-4f, "dt 0: sayac durur");
                for (int i = 0; i < 30; i++) rig.Dir.Tick(0f, V, SkyRig.Dt);
                Assert.AreEqual(0.7f, rig.Dir.TelegraphSuppressRemaining, 1e-3f, "oyun zamaninda akar");
                rig.Dir.Reset();
                Assert.AreEqual(0f, rig.Dir.TelegraphSuppressRemaining, "yeni kosu: bastirma yok");
            }
        }

        // ---------------------------------------------------------------- temizleme

        [Test]
        public void ClearDrops_Landed_InRange_ReturnedOnce_WithCallback_OutsideUntouched()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                for (int i = 0; i < 3000 && !rig.Dir.DropAt(0).Landed; i++) rig.Step(V);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed);
                Assert.AreEqual(1, rig.Dir.ActiveDrops);

                int calls = 0;
                Vector3 center = Vector3.zero;
                int none = rig.Dir.ClearDropsInRange(rig.Z + 30f, rig.Z + 50f, c => calls++);
                Assert.AreEqual(0, none, "aralik disi: dokunulmaz");
                Assert.AreEqual(0, calls);
                Assert.AreEqual(1, rig.Dir.ActiveDrops);

                int n = rig.Dir.ClearDropsInRange(rig.Z, rig.Z + V * 1.6f, c => { calls++; center = c; });
                Assert.AreEqual(1, n);
                Assert.AreEqual(1, calls, "onCleared bir kez");
                Assert.AreEqual(WorldLayout.LaneX(1), center.x, 1e-3f);
                Assert.AreEqual(DropZ + DropHazard.BoxDepth * 0.5f, center.z, 1e-3f);
                Assert.AreEqual(0, rig.Dir.ActiveDrops, "slot havuza dondu");
                Assert.IsFalse(rig.Dir.DropAt(0).Box.enabled, "collider kapali: carpma olmaz");
                int again = rig.Dir.ClearDropsInRange(rig.Z, rig.Z + V * 1.6f, c => calls++);
                Assert.AreEqual(0, again, "ikinci kez iade yok");
                Assert.AreEqual(1, calls);
                rig.Run(V, 600);
                Assert.AreEqual(0, rig.Dir.ActiveDrops, "yeniden belirmez");
            }
        }

        [Test]
        public void ClearDrops_Falling_ReleasesSlotAndRing_AndPoolsStayConsistent()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 0, 2), 200f);
                RunUntilDistance(rig, SkyDropDirector.TelegraphDistance(V) - 3f);
                Assert.AreEqual(2, rig.Dir.FallingDrops, "iki Drop iniyor");
                Assert.AreEqual(2, rig.Dir.ActiveDrops);
                Assert.AreEqual(2, rig.Dir.ActiveTelegraphs);
                int calls = 0;
                int n = rig.Dir.ClearDropsInRange(rig.Z, rig.Z + V * 1.6f, c => calls++);
                Assert.AreEqual(2, n);
                Assert.AreEqual(2, calls, "iki kirinti noktasi");
                Assert.AreEqual(0, rig.Dir.FallingDrops);
                Assert.AreEqual(0, rig.Dir.ActiveDrops);
                for (int i = 0; i < 90; i++) rig.Step(V);
                Assert.AreEqual(0, rig.Dir.ActiveTelegraphs, "halkalar kapandi");
                Assert.AreEqual(0, rig.Dir.LandedCount, "temizlenen hic inmedi");
                // Slotlar yeniden kullanilabilir (sizinti yok): sonraki parcadaki Drop normal iner.
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), rig.Z + 120f);
                int guard = 0;
                while (guard++ < 4000 && rig.Dir.LandedCount == 0) rig.Step(V);
                Assert.AreEqual(1, rig.Dir.LandedCount, "slot havuzu tutarli: yeni Drop indi");
            }
        }

        [Test]
        public void ClearDrops_Pending_InRange_Skipped_NoCrumbs()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 500f);
                int calls = 0;
                int n = rig.Dir.ClearDropsInRange(504f, 507f, c => calls++);
                Assert.AreEqual(1, n);
                Assert.AreEqual(0, calls, "henuz gorunmeyen: kirinti yok");
                Assert.AreEqual(0, rig.Dir.PendingDrops);
                Assert.AreEqual(1, rig.Dir.SkippedCount);
            }
        }

        [Test]
        public void ClearDrops_BoxIntersection_UsesZMaxGreaterEqualFromAndZMinLessEqualTo()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 500f);
                float zMin = 505f, zMax = 505f + DropHazard.BoxDepth;
                Assert.AreEqual(0, rig.Dir.ClearDropsInRange(zMax + 0.01f, zMax + 5f, null), "zMax < zFrom: kesismez");
                Assert.AreEqual(0, rig.Dir.ClearDropsInRange(zMin - 5f, zMin - 0.01f, null), "zMin > zTo: kesismez");
                Assert.AreEqual(1, rig.Dir.ClearDropsInRange(zMax, zMax + 5f, null), "zMax == zFrom: kesisir");
            }
        }
    }
}
