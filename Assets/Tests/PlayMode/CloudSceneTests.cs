using System.Collections;
using System.Collections.Generic;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Gercek Level sahnesinde bulut ic ice gecme olcumu (GPU'lu PlayMode): 5 biyomda oyuncu o biyomun mesafesine
    /// isinlanir, dunya akisi gercek adalari ve dekor halkasini kurar; her ornekte bulut-bulut, bulut-ada (gercek
    /// MeshRenderer siniri), bulut-dekor yuvasi ve bulut-yol koridoru kesisimi sayilir: hepsi 0 olmali.
    /// (EditMode CloudPlacementTests 1200 benzetim ornegini kapsar; bu test gercek sahne baglantisini dogrular.)
    /// </summary>
    public class CloudSceneTests
    {
        private System.Func<bool> _net;
        private const float Margin = 1.5f;
        private const int SamplesPerBiome = 24;
        private const int FramesPerSample = 24;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Level_FiveBiomes_CloudsNeverIntersectIslandsDecorRoadOrEachOther()
        {
            return RunScene(false);
        }

        // E1: azaltilmis hareket acikken de kesisim yok (yakin katman gizli, orta/uzak ada akisinin otesinde sabit);
        // bulutlar durgun: konumlari kameraya gore degismez.
        [UnityTest]
        public IEnumerator Level_ReducedMotion_300Frames_NoIntersections_AndCloudsStayStill()
        {
            return RunScene(true);
        }

        private IEnumerator RunScene(bool reduced)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(reduced, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            w.enabled = false;
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            if (w.Fever != null) w.Fever.enabled = false;
            System.Action feedSpeed = () => w.Clouds.Speed = w.Player.forwardSpeed; // GameWiring kapali: oyun hizi (kosan oyuncunun gercek hizi) elle beslenir
            feedSpeed();

            var cc = w.Player.player.GetComponent<CharacterController>();
            Assert.IsNotNull(w.Biome, "BiomeScene kurulmadi");
            Assert.IsNotNull(w.Clouds.Sim, "CloudSim kurulmadi");

            var errors = new List<string>();
            int totalSamples = 0, sleeping = 0, blockersSeen = 0;
            if (reduced)
            {
                yield return Frames(60, feedSpeed);
                Assert.IsTrue(w.Clouds.ReducedMotion, "ReducedMotion bulutlara yayilmadi");
                var rel0 = new Vector3[w.Clouds.CloudCount];
                for (int i = 0; i < rel0.Length; i++) rel0[i] = w.Clouds.CloudPosition(i) - w.Clouds.Follow.position;
                int activeNear = 0, activeAny = 0;
                for (int sample = 0; sample < 10; sample++)
                {
                    yield return Frames(30, feedSpeed);
                    totalSamples++;
                    MeasureScene(w, 0, errors);
                    for (int i = 0; i < w.Clouds.CloudCount; i++)
                    {
                        if (!w.Clouds.CloudActive(i)) continue;
                        activeAny++;
                        if (w.Clouds.CloudLayer(i) == CloudField.LayerNear) activeNear++;
                    }
                }
                blockersSeen = w.Clouds.Sim.Blockers.Count;
                Assert.Greater(blockersSeen, 1, "dislama kutulari bulunmadi");
                Assert.IsEmpty(errors, string.Join(" | ", errors));
                Assert.AreEqual(0, activeNear, "azaltilmis harekette yakin katman gizli (dunyadan gecerdi)");
                Assert.Greater(activeAny, 0, "orta/uzak katman gorunur kalmali");
                for (int i = 0; i < rel0.Length; i++)
                {
                    if (!w.Clouds.CloudActive(i) || w.Clouds.CloudLayer(i) == CloudField.LayerNear) continue;
                    Vector3 rel1 = w.Clouds.CloudPosition(i) - w.Clouds.Follow.position;
                    Assert.AreEqual(rel0[i].x, rel1.x, 0.05f, "bulut " + i + " kipirdadi (x)");
                    Assert.AreEqual(rel0[i].z, rel1.z, 0.05f, "bulut " + i + " kipirdadi (z)");
                }
                yield break;
            }
            for (int b = 0; b < 5; b++)
            {
                Vector3 p = w.Player.player.transform.position;
                float distance = ThemeTuning.MetersPerTheme * b + 120f;
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(p.x, p.y, 4f + distance);
                cc.enabled = true;
                w.Theme.Distance = distance;
                w.World.Begin(w.World.Seed);
                yield return Frames(150, feedSpeed);

                for (int s = 0; s < SamplesPerBiome; s++)
                {
                    yield return Frames(FramesPerSample, feedSpeed);
                    totalSamples++;
                    int before = errors.Count;
                    sleeping += MeasureScene(w, b, errors);
                    blockersSeen = Mathf.Max(blockersSeen, w.Clouds.Sim.Blockers.Count);
                    if (errors.Count > before && errors.Count > 12) break;
                }
            }

            Assert.Greater(blockersSeen, 1, "dislama kutulari (koridor + ada/dekor) sahnede bulunmadi: Clouds dunyayi bulamadi");
            Assert.AreEqual(5 * SamplesPerBiome, totalSamples);
            Assert.IsEmpty(errors, string.Join("\n", errors));
            Assert.Less(sleeping / (float)(totalSamples * CloudSim.MaxClouds), 0.2f, "bulutlarin cogu uyumamali");
        }

        private static int MeasureScene(GameWiring w, int biome, List<string> errors)
        {
            CloudSim sim = w.Clouds.Sim;
            Vector3 o = w.Clouds.Follow.position;
            float pz = o.z;

            var islands = new List<Bounds>();
            foreach (WorldStreamer.ActiveChunk ch in w.World.ActiveChunks)
                foreach (GameObject isl in ch.Islands)
                {
                    if (!isl.activeInHierarchy) continue;
                    MeshRenderer mr = isl.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    Bounds bb = mr.bounds;
                    if (bb.min.z - pz > 260f) continue; // isinlanma artigi: dunya akisinin disinda
                    islands.Add(bb);
                }
            var ring = new List<Bounds>();
            for (int i = 0; i < BiomeDecorRing.SlotCount; i++)
            {
                Vector3 mn, mx;
                if (w.Biome.Ring.TryGetSlotBounds(i, out mn, out mx)) { var bb = new Bounds(); bb.SetMinMax(mn, mx); ring.Add(bb); }
            }

            int sleepers = 0;
            CloudSim.Cloud[] cl = sim.Clouds;
            for (int i = 0; i < cl.Length; i++)
            {
                CloudSim.Cloud a = cl[i];
                if (!a.Active) { sleepers++; continue; }
                Vector3 c = o + new Vector3(a.X + a.CX, a.Y + a.CY, a.Depth);
                Vector3 half = new Vector3(a.HW, a.HH, CloudSim.Thickness(a));

                for (int j = i + 1; j < cl.Length; j++)
                {
                    CloudSim.Cloud b = cl[j];
                    if (!b.Active) continue;
                    float gap = Mathf.Max(CloudSim.Layers[a.Layer].DepthGap, CloudSim.Layers[b.Layer].DepthGap) + CloudSim.Thickness(a) + CloudSim.Thickness(b);
                    if (Mathf.Abs(a.Depth - b.Depth) < gap
                        && Mathf.Abs((a.X + a.CX) - (b.X + b.CX)) < a.HW + b.HW + Margin
                        && Mathf.Abs((a.Y + a.CY) - (b.Y + b.CY)) < a.HH + b.HH + Margin)
                        errors.Add("biyom " + biome + ": bulut " + i + " x " + j + " 3B kesisim");
                    if (a.Layer == b.Layer && CloudSim.Layers[a.Layer].SeparateOnScreen)
                    {
                        float au = (a.X + a.CX) / a.Depth, bu = (b.X + b.CX) / b.Depth;
                        float av = (a.Y + a.CY) / a.Depth, bv = (b.Y + b.CY) / b.Depth;
                        if (Mathf.Abs(au - bu) < a.HW / a.Depth + b.HW / b.Depth && Mathf.Abs(av - bv) < a.HH / a.Depth + b.HH / b.Depth)
                            errors.Add("biyom " + biome + ": bulut " + i + " x " + j + " ayni katmanda ekranda ust uste");
                    }
                }

                foreach (Bounds bb in islands)
                    if (Hits(bb.min, bb.max, c, half)) errors.Add("biyom " + biome + ": bulut " + i + " (katman " + a.Layer + ") x ada " + bb.center);
                foreach (Bounds bb in ring)
                    if (Hits(bb.min, bb.max, c, half)) errors.Add("biyom " + biome + ": bulut " + i + " x dekor yuvasi " + bb.center);
                if (Hits(new Vector3(-WorldCloudBlockers.CorridorHalfX, WorldCloudBlockers.CorridorMinY, pz - 30f),
                         new Vector3(WorldCloudBlockers.CorridorHalfX, WorldCloudBlockers.CorridorMaxY, pz + CloudSim.IslandHorizon), c, half))
                    errors.Add("biyom " + biome + ": bulut " + i + " x yol koridoru " + c);
                if (Mathf.Abs(a.Depth - CloudSim.BackdropDepth) < CloudSim.Thickness(a) + 6f)
                    errors.Add("biyom " + biome + ": bulut " + i + " ufuk nesnesi duzleminde");
            }
            return sleepers;
        }

        private static bool Hits(Vector3 min, Vector3 max, Vector3 c, Vector3 half)
        {
            return c.x + half.x + Margin > min.x && c.x - half.x - Margin < max.x
                && c.y + half.y + Margin > min.y && c.y - half.y - Margin < max.y
                && c.z + half.z > min.z && c.z - half.z < max.z;
        }
    }
}
