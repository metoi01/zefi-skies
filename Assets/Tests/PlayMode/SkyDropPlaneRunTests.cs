using System.Collections;
using Bendrunner.Core.Chunks;
using Bendrunner.Tests.Variety;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Engeller ucaktan duser; uctan uca: gercek Level (GPU'lu), gercek WorldStreamer ve
    /// PatternComposer, VarietyBot. Bolge 1 (ilk 600 m), bolge 5 ve dongu (bolge 6): Drop cikar, her Drop'u gorunur bir
    /// tasiyici birakir (ucaksiz Drop yok), birakma karesinde tasiyici telefon kadrajinda (390x844, gercek kamera + egrilme)
    /// tam gorunur ve oyuncu/halka/nesneyle cakismaz.
    /// </summary>
    public class SkyDropPlaneRunTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Zone1_FirstDropAfter250m_EveryDropFromVisibleCarrier()
        {
            yield return Run(0, 600f, "bolge 1", true, 1);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Zone5_EveryDropFromVisibleCarrier()
        {
            yield return Run(5, 3600f, "bolge 5", false, 15);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Loop_Zone6_EveryDropFromVisibleCarrier()
        {
            yield return Run(6, 3000f, "dongu (bolge 6)", false, 12);
        }

        // Gercek oyun kamerasi SceneBuilder ile ayni: CarrierPath sabitleri (yukseklik, gerilik, egim, FOV) ona gore hesaplanir.
        [UnityTest]
        public IEnumerator CarrierPathCameraConstants_MatchLevelCamera()
        {
            Time.captureDeltaTime = Dt;
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            Camera cam = w.Pixel.TargetCamera;
            Transform p = w.Player.player.transform;
            Vector3 off = cam.transform.position - p.position;
            Assert.AreEqual(CarrierPath.CamHeight, cam.transform.position.y, 0.05f, "kamera yuksekligi");
            Assert.AreEqual(-CarrierPath.CamBack, off.z, 0.05f, "kamera geriligi");
            float pitch = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
            Assert.AreEqual(CarrierPath.CamPitch * Mathf.Rad2Deg, pitch, 0.3f, "kamera egimi");
            Assert.AreEqual(60f, cam.fieldOfView, 0.5f, "FOV");
        }

        private IEnumerator Run(int forceZone, float meters, string label, bool zoneOne, int minReleases)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            w.Pixel.Rebuild(390, 844);
            yield return Frames(10);
            w.World.ForceZone = forceZone;
            // Zorlanan bolgede composer metresi de o bolgeden baslar (ilk 250 m Drop yok kurali kosu metresine bakar).
            w.World.StartMeters = forceZone > 0 ? (forceZone - 1) * ZoneRules.ZoneMeters : 0f;
            w.World.Begin(4242);
            yield return null;
            SkyDropDirector drops = w.SkyDrops;
            Camera cam = w.Pixel.TargetCamera;
            var bot = new VarietyBot(w.World, w.Player);
            int frames = 0, telegraphs = 0, releases = 0, carrierless = 0, lastTel = 0, lastRel = 0, lastCl = 0, checkedReleases = 0;
            int maxFlyers = 0, maxDrops = 0, maxRings = 0;
            float firstDropMeters = -1f, minBottom = 9f, maxTop = -9f;
            int obstacleOverlaps = 0, obstacleChecks = 0;
            double accumulated = 0, dist = 0;
            while (accumulated + dist < meters && frames < 40000)
            {
                bot.Step();
                yield return null;
                frames++;
                dist = w.Ui.Session.Distance;
                if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                {
                    accumulated += dist;
                    dist = 0;
                    GameLogic.RestartRun();
                    lastTel = 0; lastRel = 0; lastCl = 0;
                    yield return Frames(3);
                    bot.Reset();
                    continue;
                }
                maxFlyers = Mathf.Max(maxFlyers, drops.ActiveFlyers);
                maxDrops = Mathf.Max(maxDrops, drops.ActiveDrops);
                maxRings = Mathf.Max(maxRings, drops.ActiveTelegraphs);
                if (drops.TelegraphCount > lastTel)
                {
                    telegraphs += drops.TelegraphCount - lastTel;
                    if (firstDropMeters < 0f) firstDropMeters = (float)(accumulated + dist) + drops.LastTelegraphDistance;
                    // Birakma karesi: birakan tasiyici(lar) tam kadrajda, oyuncu ve halkayla cakismaz (gercek kamera + yol egrilmesi).
                    Rect player = Bent(cam, new Bounds(w.Player.player.transform.position + Vector3.up, new Vector3(1.2f, 2f, 1.2f)));
                    for (int fi = 0; fi < SkyDropDirector.MaxFlyers; fi++)
                    {
                        FlyerBody f = drops.FlyerAt(fi);
                        if (!f.Active || !f.Owned) continue;
                        Assert.IsTrue(f.Renderer.enabled, label + ": tasiyici gorunur");
                        Rect body = BentMesh(cam, f.Transform);
                        if (!f.Exiting) continue; // bu karede birakanlar (cikista)
                        Assert.IsTrue(body.xMin >= 0f && body.xMax <= 1f && body.yMin >= 0f && body.yMax <= 0.99f,
                            label + ": birakan tasiyici kadrajda tam " + body.ToString("F3"));
                        Assert.IsFalse(body.Overlaps(player), label + ": tasiyici oyuncuyu ortmez");
                        for (int r = 0; r < 2; r++)
                        {
                            if (!drops.Telegraph.IsUsed(r)) continue;
                            Rect ring = Bent(cam, drops.Telegraph.RingTransform(r).GetComponent<Renderer>().bounds);
                            Assert.IsFalse(body.Overlaps(ring), label + ": tasiyici halkayi ortmez");
                        }
                        // Yoldaki engellerle (Block/Low/High, yerdeki Drop) ekran cakismasi yok.
                        foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                            foreach (GameObject o in c.Obstacles)
                            {
                                Renderer orr = o.GetComponentInChildren<Renderer>();
                                if (orr == null || !orr.enabled || !o.activeInHierarchy) continue;
                                Rect or = Bent(cam, orr.bounds);
                                if (or.xMax < 0f || or.xMin > 1f || or.yMax < 0f || or.yMin > 1f) continue;
                                if (body.Overlaps(or)) obstacleOverlaps++;
                                obstacleChecks++;
                            }
                        minBottom = Mathf.Min(minBottom, body.yMin);
                        maxTop = Mathf.Max(maxTop, body.yMax);
                    }
                    checkedReleases += drops.TelegraphCount - lastTel;
                }
                if (drops.CarrierDropReleases > lastRel) releases += drops.CarrierDropReleases - lastRel;
                if (drops.CarrierlessSkips > lastCl) carrierless += drops.CarrierlessSkips - lastCl;
                lastTel = drops.TelegraphCount;
                lastRel = drops.CarrierDropReleases;
                lastCl = drops.CarrierlessSkips;
            }
            Debug.Log("[PLANE-RUN] " + label + ": " + frames + " kare, " + (accumulated + dist).ToString("0") + " m, Drop (halka) " + telegraphs
                      + ", tasiyici birakmasi " + releases + ", ucaksiz atlanan " + carrierless + ", ilk Drop " + firstDropMeters.ToString("0.0")
                      + " m, birakmada govde alt/ust " + minBottom.ToString("0.000") + "/" + maxTop.ToString("0.000")
                      + ", en cok ucan " + maxFlyers + " Drop " + maxDrops + " halka " + maxRings
                      + ", engel cakismasi " + obstacleOverlaps + "/" + obstacleChecks);
            Assert.GreaterOrEqual(accumulated + dist, meters);
            Assert.Greater(telegraphs, 0, label + ": Drop cikti");
            Assert.AreEqual(telegraphs, releases, label + ": her Drop bir tasiyicidan");
            Assert.AreEqual(telegraphs, checkedReleases);
            Assert.AreEqual(0, carrierless, label + ": ucaksiz atlanan Drop yok");
            Assert.AreEqual(0, obstacleOverlaps, label + ": birakan tasiyici yoldaki engelleri ortmez");
            Assert.GreaterOrEqual(releases, minReleases, label + ": yeterli birakma ornegi");
            Assert.LessOrEqual(maxFlyers, SkyDropDirector.MaxFlyers);
            Assert.LessOrEqual(maxDrops, SkyDropDirector.MaxDrops);
            Assert.LessOrEqual(maxRings, 2);
            if (zoneOne)
            {
                Assert.GreaterOrEqual(firstDropMeters, ZoneRules.NoDropBeforeMeters, "ilk Drop 250 m'den sonra");
                Assert.Less(firstDropMeters, 360f, "ogretici Drop 250 m'den hemen sonra");
            }
        }

        // Ekran dikdortgeni: WorldToViewportPoint + CurvedCode.cginc egrilmesi (kirpma y -= k d^2, x += kx d^2 -> gorunum
        // y -= k d / 2, x += kx d / 2; d = gorunum derinligi).
        internal static Rect BentMesh(Camera cam, Transform t)
        {
            float k = Shader.GetGlobalFloat("_CurveStrength"), kx = Shader.GetGlobalFloat("_CurveX");
            Matrix4x4 l2w = t.localToWorldMatrix;
            float x0 = 9f, x1 = -9f, y0 = 9f, y1 = -9f;
            foreach (Vector3 v in t.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                Vector3 vp = cam.WorldToViewportPoint(l2w.MultiplyPoint3x4(v));
                float x = vp.x + kx * vp.z * 0.5f, y = vp.y - k * vp.z * 0.5f;
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        internal static Rect Bent(Camera cam, Bounds b)
        {
            float k = Shader.GetGlobalFloat("_CurveStrength"), kx = Shader.GetGlobalFloat("_CurveX");
            float x0 = 9f, x1 = -9f, y0 = 9f, y1 = -9f;
            for (int c = 0; c < 8; c++)
            {
                Vector3 p = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                Vector3 vp = cam.WorldToViewportPoint(p);
                float x = vp.x + kx * vp.z * 0.5f, y = vp.y - k * vp.z * 0.5f;
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }
    }
}
