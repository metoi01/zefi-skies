using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Dunya cesitliligi: gokten birakilanlar ve ucanlar. Sahte parca kaynagi (kendi ChunkMeta/ChunkObstacle'imiz ve
    /// gercek PatternComposer); WorldStreamer'a bagimli degil. Zaman elle surulur (dt = 1/60).
    /// </summary>
    internal sealed class SkyRig : System.IDisposable
    {
        public const float Dt = 1f / 60f;
        public readonly GameObject Root;
        public readonly SkyDropDirector Dir;
        public readonly Transform Player;
        public float Z;

        public SkyRig(int seed = 7)
        {
            MotionSettings.Set(false, false);
            Root = new GameObject("SkyRig");
            Player = new GameObject("SkyRigPlayer").transform;
            Dir = Root.AddComponent<SkyDropDirector>();
            Dir.Begin(Player, seed);
        }

        public void Step(float speed)
        {
            Z += speed * Dt;
            Player.position = new Vector3(0f, 0f, Z);
            Dir.Tick(Z, speed, Dt);
        }

        public void Run(float speed, int frames)
        {
            for (int i = 0; i < frames; i++) Step(speed);
        }

        public void Dispose()
        {
            Object.DestroyImmediate(Root);
            Object.DestroyImmediate(Player.gameObject);
            MotionSettings.ResetCache();
        }

        /// <summary>Drop'lu sahte parca: (serit, z) cifti her biri 1,4 m derin; biyom verilir.</summary>
        public static ChunkMeta DropChunk(int biome, params int[] lanes)
        {
            var obs = new List<ChunkObstacle>();
            for (int i = 0; i < lanes.Length; i++)
                obs.Add(new ChunkObstacle(lanes[i], 5f, 5f + PassabilityTuning.DropDepth, ObstacleKind.Drop, lanes[i], ObstacleKind.Drop, 0f, ObstacleFlags.Telegraphed));
            return new ChunkMeta("T_Drop", 19f, obs, 1, biome, 3, null, "T_Drop");
        }

        public static ChunkMeta Empty(int biome, float length = 19f)
        {
            return new ChunkMeta("T_Empty", length, new ChunkObstacle[0], 0, biome, 1, null, "T_Empty");
        }
    }

    public class SkyDropTests
    {
        private const float Dt = SkyRig.Dt;

        // ---------------------------------------------------------------- telegraph

        [TestCase(7.8f)]
        [TestCase(12f)]
        [TestCase(16f)]
        [TestCase(24f)]
        public void Telegraph_AppearsAt_V12Plus6_AndFallEndsAt_V06(float v)
        {
            using (var rig = new SkyRig())
            {
                float dropZ = 205f;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                float shown = -1f, land = -1f;
                for (int i = 0; i < 3000 && land < 0f; i++)
                {
                    rig.Step(v);
                    if (shown < 0f && rig.Dir.ActiveTelegraphs > 0) shown = dropZ - rig.Z;
                    if (land < 0f && rig.Dir.DropAt(0).Landed) land = dropZ - rig.Z;
                }
                float step = v * Dt;
                // Beklenen degerler formulun KENDISI (kodun sabitine bakmaz): v x 1,2 + 6 ve v x 0,6.
                Assert.AreEqual(v * 1.2f + 6f, shown, step + 1e-3f, "halka v x 1,2 + 6 m uzakta belirmeli");
                Assert.AreEqual(v * 0.6f, land, step + 1e-3f, "dusus v x 0,6 m uzakta bitmeli");
                Assert.AreEqual(v * 1.2f + 6f, rig.Dir.LastTelegraphDistance, step + 1e-3f);
                Assert.AreEqual(v * 0.6f, rig.Dir.LastLandDistance, step + 1e-3f);
            }
        }

        [Test]
        public void Telegraph_RadiusGrowsOnSpring_NotLinear()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                rig.Dir.ReducedMotion = false;
                int guard = 0;
                while (rig.Dir.ActiveTelegraphs == 0 && guard++ < 3000) rig.Step(12f);
                Assert.Greater(rig.Dir.ActiveTelegraphs, 0);
                DropTelegraph tel = rig.Dir.Telegraph;
                int ring = 0;
                var r = new List<float>();
                r.Add(tel.Radius(ring));
                for (int i = 0; i < 60; i++) { rig.Step(12f); r.Add(tel.Radius(ring)); }
                // Tasiyici birakirken halka yayin yari yukselme suresi kadar once acilmis gibi
                // baslar (kapali cozumden konum + hiz): birakma karesinde yaricap tam boyun yarisi, okunur. Hala yay: buyume
                // yavaslayarak oturur (sabit hiz degil).
                Assert.AreEqual(DropTelegraph.FullRadius * 0.5f, r[0], DropTelegraph.FullRadius * 0.03f, "birakma karesinde yari boy");
                Assert.IsTrue(tel.IsVisible(ring));
                Assert.Greater(r[1], r[0]);
                Assert.Less(r[3] - r[2], r[1] - r[0], "buyume yavaslar (yay), sabit hiz degil");
                float max = 0f;
                for (int i = 0; i < r.Count; i++) max = Mathf.Max(max, r[i]);
                Assert.LessOrEqual(max, DropTelegraph.FullRadius * 1.1f, "LightSnappy tasmasi en cok %10");
                Assert.AreEqual(DropTelegraph.FullRadius, r[r.Count - 1], DropTelegraph.FullRadius * 0.05f, "1 sn icinde tam boya oturur");
            }
        }

        [Test]
        public void Telegraph_ReducedMotion_FullSizeImmediately_NoGrowth_FallStillHappens()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = true;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                int guard = 0;
                while (rig.Dir.ActiveTelegraphs == 0 && guard++ < 3000) rig.Step(12f);
                DropTelegraph tel = rig.Dir.Telegraph;
                Assert.IsTrue(tel.IsVisible(0), "halka ayni karede gorunur");
                Assert.AreEqual(DropTelegraph.FullRadius, tel.Radius(0), 1e-4f, "tam boy, buyumez");
                float yTop = rig.Dir.DropAt(0).transform.position.y;
                for (int i = 0; i < 20; i++)
                {
                    rig.Step(12f);
                    Assert.AreEqual(DropTelegraph.FullRadius, tel.Radius(0), 1e-4f);
                }
                Assert.Less(rig.Dir.DropAt(0).transform.position.y, yTop, "dusus ReducedMotion'da yine olur");
                guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 3000) rig.Step(12f);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed);
            }
        }

        // Yarida tutma (feel verify): yayin ortasinda hedef degisince deger ve hiz korunur, ziplama yok.
        [Test]
        public void Telegraph_HideMidGrowth_ContinuesFromCurrentState_NoJump()
        {
            var root = new GameObject("TelRoot");
            try
            {
                using (var tel = new DropTelegraph(root.transform))
                {
                    int id = tel.Show(Vector3.zero, false);
                    float prev = tel.Radius(id), prevStep = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        tel.Tick(Dt, false);
                        float r = tel.Radius(id);
                        prevStep = r - prev;
                        prev = r;
                    }
                    Assert.Greater(prevStep, 0.02f, "buyuyor");
                    tel.Hide(id, false);
                    tel.Tick(Dt, false);
                    float after = tel.Radius(id);
                    // Hiz korunur: ilk adimda hala ileri gider (aniden geri atlamaz), degisim bir onceki adimin sinirinda.
                    Assert.Greater(after, prev - 1e-4f, "yariyi birakmak ani geri sicrama yapmaz");
                    Assert.LessOrEqual(Mathf.Abs(after - prev), Mathf.Abs(prevStep) * 1.5f, "adim buyuklugu sureklilik");
                    for (int i = 0; i < 90; i++) tel.Tick(Dt, false);
                    Assert.AreEqual(0, tel.ActiveRings, "sonunda havuza doner");
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void Flyer_ReleaseMidFlight_NoPositionJump_ContinuesAcrossTarget()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 0), 200f);
                int guard = 0;
                FlyerBody carrier = null;
                Vector3 before = default(Vector3), after = default(Vector3);
                bool released = false;
                while (!released && guard++ < 6000)
                {
                    rig.Step(12f);
                    for (int f = 0; f < 2 && carrier == null; f++)
                        if (rig.Dir.FlyerAt(f).Active && rig.Dir.FlyerAt(f).Carrying) carrier = rig.Dir.FlyerAt(f);
                    if (carrier == null) continue;
                    if (carrier.Carrying) before = carrier.Transform.position;
                    else { after = carrier.Transform.position; released = true; }
                }
                Assert.IsTrue(released, "tasiyici birakti");
                float step = (after - before).magnitude;
                Assert.Less(step, 1.2f, "birakirken konum atlamaz (kare basina hareket)");
                Assert.AreEqual(1, rig.Dir.TelegraphCount, "birakma ile halka ayni anda");
                // Birakinca yanal hiz korunur: bir saniye sonra hedef seridin (x = -4) otesine gecmis olur.
                // GUNCELLENDI (2026-11-30): dis serit hedefinde tasiyici karsi kenardan (sagdan) girer, sola gecerek cikar.
                rig.Run(12f, 60);
                Assert.Less(carrier.Transform.position.x, -4f, "ucan hedefin ustunden gecerek devam eder");
            }
        }

        [Test]
        public void Events_DropLandedAndBurst_FireOnceEach()
        {
            using (var rig = new SkyRig())
            {
                int landed = 0, burst = 0;
                rig.Dir.DropLanded += h => landed++;
                rig.Dir.DropBurst += h => burst++;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(4, 1), 200f);
                int guard = 0;
                while (rig.Dir.LandedCount == 0 && guard++ < 6000) rig.Step(12f);
                rig.Run(12f, 5);
                Assert.AreEqual(1, landed);
                rig.Dir.DropAt(0).NotifyTouched();
                rig.Dir.DropAt(0).NotifyTouched();
                Assert.AreEqual(1, burst);
            }
        }

        [Test]
        public void TelegraphPool_ThirdRingRefused_ClearEmpties()
        {
            var root = new GameObject("TelRoot");
            try
            {
                using (var tel = new DropTelegraph(root.transform))
                {
                    int a = tel.Show(Vector3.zero, false);
                    int b = tel.Show(Vector3.right, false);
                    int c = tel.Show(Vector3.left, false);
                    Assert.AreEqual(0, a);
                    Assert.AreEqual(1, b);
                    Assert.AreEqual(-1, c, "ucuncu halka havuz doldugu icin verilmez");
                    Assert.AreEqual(2, tel.ActiveRings);
                    tel.Clear();
                    Assert.AreEqual(0, tel.ActiveRings);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ---------------------------------------------------------------- Drop nesnesi

        [Test]
        public void Drop_ColliderMatchesSpec_MarkerPresent_BlockLikeAfterLanding()
        {
            for (int biome = 2; biome <= 4; biome++)
            {
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(biome, 0), 200f);
                    int guard = 0;
                    while (!rig.Dir.DropAt(0).gameObject.activeSelf && guard++ < 3000) rig.Step(12f);
                    DropHazard h = rig.Dir.DropAt(0);
                    Assert.IsTrue(h.gameObject.activeSelf);
                    Assert.IsFalse(h.Landed);
                    Assert.IsFalse(h.Box.enabled, "dusen nesne yere inene dek collider kapali (havadayken carpmaz)");
                    guard = 0;
                    while (!h.Landed && guard++ < 3000) rig.Step(12f);
                    Assert.IsTrue(h.Landed);
                    BoxCollider box = h.GetComponent<BoxCollider>();
                    Assert.IsNotNull(box);
                    Assert.IsTrue(box.enabled, "yerde Block gibi: kalici collider");
                    Assert.IsTrue(box.isTrigger);
                    Assert.AreEqual(2.4f, box.size.x, 0f, "G");
                    Assert.AreEqual(1.6f, box.size.y, 0f, "Y");
                    Assert.AreEqual(1.4f, box.size.z, 0f, "D");
                    Assert.AreEqual(new Vector3(0f, 0.8f, 0.7f), box.center);
                    Assert.AreEqual("Obstacle", h.gameObject.tag, "mevcut CollisionDetection ayni etiketi tanir (ince ayar)");
                    Assert.IsNotNull(h.GetComponent<DropHazard>());
                    Assert.AreEqual(DropHazard.KindOfBiome(biome), h.Kind);
                    Assert.AreEqual(0f, h.transform.position.y, 1e-4f, "yol yuzeyinde");
                    Assert.AreEqual(WorldLayout.LaneX(0), h.transform.position.x, 1e-4f, "inis serit merkezine kilitli");
                    Assert.AreEqual(205f, h.ZStart, 1e-3f);
                    Assert.AreEqual(206.4f, h.ZEnd, 1e-3f);
                    // Yerdeyken oyuncu gecene dek kalir.
                    for (int i = 0; i < 20; i++) { rig.Step(12f); Assert.IsTrue(box.enabled); Assert.IsTrue(h.gameObject.activeSelf); }
                }
            }
        }

        [Test]
        public void Drop_KindsFollowBiomes_MeshesFitBoxAndBudget()
        {
            Assert.AreEqual(DropKind.PaperBalls, DropHazard.KindOfBiome(2));
            Assert.AreEqual(DropKind.IceCube, DropHazard.KindOfBiome(3));
            Assert.AreEqual(DropKind.InkBalloon, DropHazard.KindOfBiome(4));
            Assert.AreEqual(DropKind.IceCube, DropHazard.KindOfBiome(8), "dongu: biyom katmani doner");
            for (int k = 0; k < 3; k++)
            {
                Mesh m = DropHazard.GetMesh((DropKind)k);
                Assert.LessOrEqual(m.vertexCount, 600, "kose butcesi (kabuk dahil): " + (DropKind)k);
                Bounds b = m.bounds;
                float w = 0.02f;
                Assert.LessOrEqual(b.max.x, 1.2f + w);
                Assert.GreaterOrEqual(b.min.x, -1.2f - w);
                Assert.GreaterOrEqual(b.min.y, -w);
                Assert.LessOrEqual(b.max.y, 1.6f + w);
                Assert.GreaterOrEqual(b.min.z, -w);
                Assert.LessOrEqual(b.max.z, 1.4f + w);
            }
        }

        [Test]
        public void SkyObjects_SinglePassMaterials_OutlineShellInMesh_NoExtraOutlinePass()
        {
            // PixelToon'un OUTLINE pasi cok gecislidir: dinamik toplu cizime girmez. Gokyuzu nesneleri tek pasli kabuk shader'iyla
            // (Bendrunner/PixelToonShell), konturu meshe pisirilmis cizilir (olcum: Outlined Drop +2, hediye +4 draw call).
            Material shell = OutlineShell.Material;
            Assert.AreEqual(OutlineShell.ShaderName, shell.shader.name);
            Assert.AreEqual(1, shell.passCount, "kabuk malzemesi tek pas");
            Assert.AreEqual(1, FlyerFactory.FlyerMaterial.passCount, "ucan malzemesi tek pas");
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 1), 200f);
                rig.Dir.OnChunkSpawned(SkyRig.Empty(3), 300f, new ChunkEvents { Gift = true });
                int guard = 0;
                while (!rig.Dir.DropAt(0).gameObject.activeSelf && guard++ < 3000) rig.Step(12f);
                while (!rig.Dir.Gift.InUse && guard++ < 6000) rig.Step(12f);
                Assert.AreSame(shell, rig.Dir.DropAt(0).VisualRenderer.sharedMaterial);
                Assert.AreSame(shell, rig.Dir.Gift.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreEqual(1, rig.Dir.Gift.GetComponentsInChildren<MeshRenderer>(true).Length, "hediye tek renderer (kutu + parasut tek mesh)");
                Mesh crate = rig.Dir.Gift.GetComponent<MeshFilter>().sharedMesh;
                Assert.LessOrEqual(crate.vertexCount, 700);
                Color32[] c = crate.colors32;
                Vector3[] v = crate.vertices;
                int shellCount = 0, thin = 0;
                for (int i = 0; i < c.Length; i++)
                {
                    if (!OutlineShell.IsShell(c[i])) continue;
                    shellCount++;
                    Assert.AreEqual(Bendrunner.Core.Visual.Palette.Ink.r, c[i].r, "kabuk Ink rengi");
                }
                Assert.Greater(shellCount, 100, "kabuk var");
                Assert.Less(shellCount, c.Length / 2, "iplikler kabuksuz (kabuk kosesi toplamin yarisindan az)");
                for (int i = 0; i < c.Length; i++)
                    if (!OutlineShell.IsShell(c[i]) && c[i].r == Bendrunner.Core.Visual.Palette.CoinDark.r && c[i].g == Bendrunner.Core.Visual.Palette.CoinDark.g && v[i].y > 0.3f) thin++;
                Assert.Greater(thin, 0, "iplik kosesi kabuksuz");
            }
        }

        static float Lum(Color32 c)
        {
            return 0.2126f * c.r / 255f + 0.7152f * c.g / 255f + 0.0722f * c.b / 255f;
        }

        static bool SameColor(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }

        [Test]
        public void HazardLanguage_AllDrops_ObstacleFamily_DarkerThanChute_GiftIsGold()
        {
            Color32 lav = Bendrunner.Core.Visual.Palette.ObstacleLavender;
            Color32 lavHi = DecorFactory.Tone(lav, 1.08f);
            Color32 dark = Bendrunner.Core.Visual.Palette.ObstacleDark;
            float chuteValue = Lum(Bendrunner.Core.Visual.Palette.RoadCream);
            for (int k = 0; k < 3; k++)
            {
                Color32[] c = DropHazard.GetMesh((DropKind)k).colors32;
                float sum = 0f;
                int n = 0, family = 0;
                for (int i = 0; i < c.Length; i++)
                {
                    if (OutlineShell.IsShell(c[i])) continue;
                    sum += Lum(c[i]); n++;
                    if (SameColor(c[i], lav) || SameColor(c[i], dark) || SameColor(c[i], lavHi)) family++;
                }
                Assert.Greater(family, n / 2, (DropKind)k + ": govdenin cogu engel ailesi (Lavender/Dark)");
                Assert.Less(sum / n, chuteValue - 0.25f, (DropKind)k + ": kubbeden belirgin koyu");
            }
            Color32[] g = GiftCrate.GetMesh().colors32;
            int gold = 0, goldDark = 0, hazard = 0;
            for (int i = 0; i < g.Length; i++)
            {
                if (OutlineShell.IsShell(g[i])) continue;
                if (SameColor(g[i], Bendrunner.Core.Visual.Palette.CoinBody)) gold++;
                if (SameColor(g[i], Bendrunner.Core.Visual.Palette.CoinDark)) goldDark++;
                if (SameColor(g[i], lav) || SameColor(g[i], dark)) hazard++;
            }
            Assert.Greater(gold, 60, "altin yuzler ve kubbe bandi");
            Assert.Greater(goldDark, 20, "koyu altin kenarlar");
            Assert.AreEqual(0, hazard, "hediyede tehlike rengi yok");
        }

        [Test]
        public void Telegraph_RingGeometry_EightyPercentLane_ThickDarkBandOnly_OpenInside()
        {
            Assert.AreEqual(0.8f * WorldLayout.LaneSpacing, DropTelegraph.FullRadius * 2f, 1e-4f, "cap = serit genisliginin 0,8'i");
            Assert.GreaterOrEqual(DropTelegraph.FullRadius * (1f - DropTelegraph.RingBandStart), 0.33f, "kalin band >= ~3 ic piksel");
            for (int b = 0; b < 5; b++)
            {
                Mesh m = DropTelegraph.GetRingMesh(b);
                Color32[] c = m.colors32;
                Vector3[] v = m.vertices;
                float minR = float.MaxValue;
                foreach (Color32 col in c) Assert.IsTrue(SameColor(col, Bendrunner.Core.Visual.Palette.ObstacleDark), "yalniz ObstacleDark bant, dolgu/nokta yok");
                foreach (Vector3 p in v) minR = Mathf.Min(minR, new Vector2(p.x, p.z).magnitude);
                Assert.AreEqual(DropTelegraph.BandStartOf(b), minR, 1e-3f, "ic kisim bos (merkezde nokta yok); GUNCELLENDI: Gece bandi 0,1 kalin");
            }
        }

        [Test]
        public void Drop_FallLineLinksObjectToRing_ShortensWithFall_VerticalOnRingCenter()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 2), 200f);
                int guard = 0;
                while (rig.Dir.ActiveTelegraphs == 0 && guard++ < 3000) rig.Step(12f);
                Assert.IsTrue(rig.Dir.Telegraph.LineVisible(0), "halka ile ayni karede cizgi var");
                float prev = float.MaxValue;
                int visibleFrames = 0;
                while (rig.Dir.FallingDrops > 0 && guard++ < 6000)
                {
                    DropHazard h = rig.Dir.DropAt(0);
                    DropTelegraph tel = rig.Dir.Telegraph;
                    if (tel.LineVisible(0))
                    {
                        visibleFrames++;
                        Transform ln = tel.LineTransform(0);
                        Assert.AreEqual(WorldLayout.LaneX(2), ln.position.x, 1e-4f, "cizgi serit merkezinde");
                        Assert.AreEqual(h.transform.position.x, ln.position.x, 1e-4f, "nesne ile ayni dikey hat");
                        Assert.AreEqual(h.ZStart + DropHazard.BoxDepth * 0.5f, ln.position.z, 1e-4f, "halka merkezinde");
                        Assert.AreEqual(tel.RingTransform(0).position.x, ln.position.x, 1e-4f);
                        Assert.AreEqual(tel.RingTransform(0).position.z, ln.position.z, 1e-4f);
                        Assert.LessOrEqual(ln.localScale.y, prev + 1e-4f, "dustukce kisalir");
                        Assert.LessOrEqual(ln.localScale.y, SkyDropDirector.DropStartHeight - DropTelegraph.LineGap + 1e-3f, "cizgi nesneye degmez (bosluk)");
                        Assert.AreEqual(h.transform.position.y - DropTelegraph.LineGap, ln.localScale.y, 1e-3f);
                        prev = ln.localScale.y;
                    }
                    rig.Step(12f);
                }
                Assert.Greater(visibleFrames, 10);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed);
                Assert.IsFalse(rig.Dir.Telegraph.LineVisible(0), "yere inen karede cizgi hemen kalkar");
                rig.Run(12f, 3);
                Assert.IsFalse(rig.Dir.Telegraph.LineVisible(0), "yere inince cizgi kalkar");
            }
        }

        [Test]
        public void Line_HiddenInstantlyOnLanding_EvenWhenHeightWasStillHigh()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 2), 200f);
                int guard = 0;
                while (guard++ < 6000)
                {
                    rig.Step(12f);
                    DropHazard h = rig.Dir.DropAt(0);
                    if (h.gameObject.activeSelf && !h.Landed && h.transform.position.y < 1.2f && h.transform.position.y > 0.8f) break;
                }
                Assert.IsTrue(rig.Dir.Telegraph.LineVisible(0), "cizgi hala gorunur (nesne havada)");
                rig.Step(60f); // hiz sicramasi: dusus ilerlemesi bir karede 1'e ulasir
                Assert.IsTrue(rig.Dir.DropAt(0).Landed, "indi");
                Assert.IsFalse(rig.Dir.Telegraph.LineVisible(0), "indigi karede cizgi aninda kalkar");
            }
        }

        [Test]
        public void Drop_StartsLow_BelowSunDisc_NearHorizonOnPhone()
        {
            // Telefon dikeyinde (kamera 5,4 m yuksek, 7 derece asagi, 60 derece FOV, 8,6 m geride) 20 m onunde 4 m yuksekte nesne,
            // ufkun hemen ustunde: gunes diski (ekran yuksekliginin ~%17-35'i) onunden gecmez.
            float dist = 20f + 8.6f;
            float angle = Mathf.Atan2(SkyDropDirector.DropStartHeight - 5.4f, dist) * Mathf.Rad2Deg + 7f;
            float y01 = 0.5f - angle / 60f; // ekranda yukaridan oran
            Assert.Greater(y01, 0.40f, "gunes diskinin (en alt ~%35) altinda baslar");
        }

        [Test]
        public void Drop_FallsMonotonically_FromSkyToRoad_AndIsPassedAndRecycled()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 1), 200f);
                int guard = 0;
                while (!rig.Dir.DropAt(0).gameObject.activeSelf && guard++ < 3000) rig.Step(14f);
                DropHazard h = rig.Dir.DropAt(0);
                float prev = h.transform.position.y;
                Assert.AreEqual(SkyDropDirector.DropStartHeight, prev, 0.2f, "yukaridan baslar");
                while (!h.Landed && guard++ < 6000)
                {
                    rig.Step(14f);
                    float y = h.transform.position.y;
                    Assert.LessOrEqual(y, prev + 1e-4f, "yukselmez");
                    prev = y;
                }
                Assert.AreEqual(0f, prev, 1e-3f);
                guard = 0;
                while (h.gameObject.activeSelf && guard++ < 3000) rig.Step(14f);
                Assert.IsFalse(h.gameObject.activeSelf, "oyuncu gecince havuza doner");
                Assert.AreEqual(0, rig.Dir.ActiveDrops);
            }
        }

        [TestCase(7.8f)]
        [TestCase(24f)]
        [TestCase(31.2f)]
        public void Late_FirstSeen_BelowPoint8V_Skipped_AboveStartsWithShortWarning(float v)
        {
            using (var rig = new SkyRig())
            {
                rig.Z = 1000f;
                // Ilk Tick'te d = 0,7 v: atlanir.
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 1000f + 0.7f * v - 5f + v * Dt);
                rig.Step(v);
                Assert.AreEqual(1, rig.Dir.SkippedCount, "d < v x 0,8 ilk gorulusunde atlanir");
                Assert.AreEqual(0, rig.Dir.ActiveTelegraphs);
                Assert.AreEqual(0, rig.Dir.ActiveDrops);
            }
            using (var rig = new SkyRig())
            {
                rig.Z = 1000f;
                // Ilk Tick'te d = 0,95 v (> 0,8 v): kisa uyariyla iner, atlanmaz.
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 1000f + 0.95f * v - 5f + v * Dt);
                rig.Step(v);
                Assert.AreEqual(0, rig.Dir.SkippedCount);
                Assert.AreEqual(1, rig.Dir.ActiveTelegraphs, "kisa uyariyla halka acilir");
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 600) rig.Step(v);
                Assert.IsTrue(rig.Dir.DropAt(0).Landed);
                Assert.AreEqual(v * 0.6f, rig.Dir.LastLandDistance, v * Dt + 1e-3f);
            }
        }

        [Test]
        public void SpeedJump_12To31_Distances_UseNewSpeed_NoSkip_HeightNeverRises()
        {
            using (var rig = new SkyRig())
            {
                float dropZ = 305f;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 1), 300f);
                int guard = 0;
                while (dropZ - rig.Z > 70f && guard++ < 6000) rig.Step(12f);
                Assert.AreEqual(0, rig.Dir.ActiveTelegraphs, "henuz uzak");
                float v = 31.2f;
                float shown = -1f, land = -1f, prevY = 99f;
                while (land < 0f && guard++ < 6000)
                {
                    rig.Step(v); // hiz bir karede 12 -> 31,2
                    if (shown < 0f && rig.Dir.ActiveTelegraphs > 0) shown = dropZ - rig.Z;
                    DropHazard h = rig.Dir.DropAt(0);
                    if (h.gameObject.activeSelf)
                    {
                        float y = h.transform.position.y;
                        Assert.LessOrEqual(y, prevY + 1e-4f, "yukselmez");
                        prevY = y;
                    }
                    if (h.Landed) land = dropZ - rig.Z;
                }
                float step = v * Dt;
                Assert.AreEqual(31.2f * 1.2f + 6f, shown, step + 1e-3f, "telegraph yeni hizla v x 1,2 + 6");
                Assert.AreEqual(31.2f * 0.6f, land, step + 1e-3f, "inis yeni hizla v x 0,6");
                Assert.AreEqual(0, rig.Dir.SkippedCount);
            }
        }

        [TestCase(12f)]
        [TestCase(24f)]
        public void LateStart_FirstFrame_HeightAndProgressMatchDistance_NotFullHeight(float v)
        {
            using (var rig = new SkyRig())
            {
                rig.Z = 1000f;
                float dTel = SkyDropDirector.TelegraphDistance(v), dLand = SkyDropDirector.LandDistance(v);
                float d0 = 0.5f * (dTel + dLand); // ilk gorulusunde dususun yarisinda
                Assert.Greater(d0, v * SkyDropDirector.MinWarnSeconds);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 1000f + d0 - 5f + v * Dt);
                rig.Step(v);
                DropHazard h = rig.Dir.DropAt(0);
                Assert.IsTrue(h.gameObject.activeSelf, "kisa uyariyla basladi");
                float d = h.ZStart - rig.Z;
                float p = SkyDropDirector.FallProgress(d, v);
                Assert.AreEqual(0.5f, p, 0.05f);
                float expect = SkyDropDirector.FallHeight(p, SkyDropDirector.DropStartHeight);
                Assert.AreEqual(expect, h.transform.position.y, 1e-3f, "ilk karede yukseklik ilerlemeye uygun");
                Assert.Less(h.transform.position.y, SkyDropDirector.DropStartHeight * 0.9f, "tam yukseklikten ziplamaz");
                Assert.AreEqual(expect - DropTelegraph.LineGap, rig.Dir.Telegraph.LineTransform(0).localScale.y, 1e-3f, "cizgi nesnenin altindan LineGap kadar bosluklu");
            }
        }

        [Test]
        public void Drop_LateChunk_IsSkipped_NoUnwarnedBlock()
        {
            using (var rig = new SkyRig())
            {
                rig.Z = 200f;
                rig.Step(12f);
                // Gec kurulan parca: Drop on yuzu oyuncudan v x 0,6'dan yakin (uyari mesafesi gecmis).
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                rig.Run(12f, 5);
                Assert.AreEqual(0, rig.Dir.ActiveDrops);
                Assert.AreEqual(0, rig.Dir.ActiveTelegraphs);
                Assert.AreEqual(1, rig.Dir.SkippedCount);
            }
        }

        // ---------------------------------------------------------------- murekkep balonu

        [Test]
        public void InkBalloon_BurstsOnTouch_StainLastsOneSecond_NoLasting_Effect()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(4, 1), 200f);
                int guard = 0;
                while ((rig.Dir.DropAt(0).Landed == false) && guard++ < 6000) rig.Step(12f);
                DropHazard h = rig.Dir.DropAt(0);
                Assert.AreEqual(DropKind.InkBalloon, h.Kind);
                Assert.IsTrue(h.Landed);
                h.NotifyTouched();
                Assert.IsTrue(h.Burst);
                Assert.IsFalse(h.Box.enabled, "patlayan balon ikinci kez carpmaz");
                Assert.IsFalse(h.VisualRenderer.enabled);
                Assert.AreEqual(1, rig.Dir.BurstCount);
                rig.Step(0f);
                Assert.IsTrue(rig.Dir.Telegraph.StainVisible);
                Assert.AreEqual(1, rig.Dir.Telegraph.ActiveStains);
                int frames = 0;
                while (rig.Dir.Telegraph.StainVisible && frames < 600) { rig.Step(0f); frames++; }
                // Kritik sonumlu yay x = e^(-w t), w = ln(50)/1 sn: 60 kare +- 3.
                Assert.AreEqual(60, frames, 3, "leke ~1 sn");
                Assert.AreEqual(0, rig.Dir.Telegraph.ActiveStains);
                // Ikinci dokunma etkisiz.
                h.NotifyTouched();
                Assert.AreEqual(1, rig.Dir.BurstCount);
            }
        }

        [Test]
        public void IceCube_Touch_DoesNothing_StaysBlock()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 1), 200f);
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 6000) rig.Step(12f);
                DropHazard h = rig.Dir.DropAt(0);
                h.NotifyTouched();
                Assert.IsFalse(h.Burst);
                Assert.IsTrue(h.Box.enabled);
                Assert.AreEqual(0, rig.Dir.BurstCount);
            }
        }

        [Test]
        public void InkBalloon_ReducedMotion_NoStain()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = true;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(4, 1), 200f);
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 6000) rig.Step(12f);
                rig.Dir.DropAt(0).NotifyTouched();
                rig.Step(0f);
                Assert.IsFalse(rig.Dir.Telegraph.StainVisible, "hareketsiz modda leke cizilmez");
            }
        }

        // ---------------------------------------------------------------- havuz sayaclari

        [TestCase(7.8f)]
        [TestCase(12f)]
        [TestCase(24f)]
        public void Pools_NeverExceedLimits_OverHundredChunks(float v)
        {
            using (var rig = new SkyRig(11))
            {
                // Agir trafik: her parcada iki Drop (serit 0 ve 2) + hediye olayi; kaynak normal kuraldan sik.
                int peakFlyers = 0, peakDrops = 0, peakTel = 0, peakGifts = 0, peakFalling = 0;
                float nextStart = 40f;
                int fed = 0;
                for (int i = 0; i < 60 * 400 && (fed < 100 || rig.Z < nextStart); i++)
                {
                    // Akis gibi: parca oyuncunun 6 parca onune gelince kurulur.
                    while (fed < 100 && nextStart - rig.Z < 6f * 19f)
                    {
                        rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2 + (fed % 3), 0, 2), nextStart, new ChunkEvents { Gift = true });
                        nextStart += 19f;
                        fed++;
                    }
                    rig.Step(v);
                    peakFlyers = Mathf.Max(peakFlyers, rig.Dir.ActiveFlyers);
                    peakDrops = Mathf.Max(peakDrops, rig.Dir.ActiveDrops);
                    peakTel = Mathf.Max(peakTel, rig.Dir.ActiveTelegraphs);
                    peakGifts = Mathf.Max(peakGifts, rig.Dir.ActiveGifts);
                    peakFalling = Mathf.Max(peakFalling, rig.Dir.FallingDrops);
                    Assert.LessOrEqual(rig.Dir.ActiveFlyers, 2, "ucan <= 2");
                    Assert.LessOrEqual(rig.Dir.ActiveDrops, 2, "dusen <= 2");
                    Assert.LessOrEqual(rig.Dir.ActiveTelegraphs, 2, "telegraph <= 2");
                    Assert.LessOrEqual(rig.Dir.ActiveGifts, 1, "hediye <= 1");
                }
                // Anlamsiz gecmesin: sinirlara gercekten dayanildi.
                Assert.AreEqual(2, peakDrops, "stres: iki yuva da doldu");
                Assert.AreEqual(2, peakTel, "stres: iki halka da acildi");
                Assert.GreaterOrEqual(peakFlyers, 1);
                // GUNCELLENDI (2026-11-30): gorunur ucan artik calinmaz (isinlanma yok); her parcada 2 Drop +
                // hediye olan bu strestte (normal sikligin cok ustu) hizli kosuda iki ucak hep yuklu ya da gorunur cikista kalir ve
                // hediye tasiyicisiz DOGMAZ. Hediye yolu ya kullanildi ya da tasiyicisizlikten atlandi (ucaksiz hediye yok).
                // Hediye ve Drop atlamasi AYRI sayaclarla (bulunan hata): hizli strestte hediye tasiyicisiz atlanir (sayaci > 0);
                // hediye <= 1 siniri o hizda ayrica SkyDropCarrierTests.Gift_AtMostOne_AtHighSpeed ile sinanir.
                if (v <= 12f) Assert.GreaterOrEqual(peakGifts, 1);
                else Assert.GreaterOrEqual(peakGifts + rig.Dir.CarrierlessGiftSkips, 1, "hediye yolu (hediye sayaci)");
                Assert.Greater(rig.Dir.SkippedCount, 0, "yuva yokken Drop uyarisiz belirmez: atlandi");
            }
        }

        // ---------------------------------------------------------------- gercek PatternComposer ile

        [TestCase(12f, 3)]
        [TestCase(24f, 4)]
        [TestCase(18f, 5)]
        public void RealComposer_EveryDropGetsWarningAndLandsAt06_NoneSkipped_GiftsPlaced(float v, int seed)
        {
            using (var rig = new SkyRig(seed))
            {
                // Bolge 3'ten (1200 m) baslayip birkac bolge: Gun batimi, Alacakaranlik, Gece.
                var composer = new PatternComposer(seed, true, 1200f);
                float nextStart = 1200f;
                rig.Z = 1200f - 8f;
                int totalDrops = 0, giftsPlaced = 0, chunks = 0;
                float step = v * Dt;
                float maxTel = 0f, minTel = float.MaxValue;
                while (chunks < 150)
                {
                    while (nextStart - rig.Z < 6f * 19f)
                    {
                        ChunkMeta m = composer.Next(v, 0.5f);
                        for (int i = 0; i < m.Obstacles.Count; i++) if (m.Obstacles[i].Kind == ObstacleKind.Drop) totalDrops++;
                        if (rig.Dir.OnChunkSpawned(m, nextStart, composer.LastEvents)) giftsPlaced++;
                        nextStart += m.Length;
                        chunks++;
                    }
                    int before = rig.Dir.TelegraphCount;
                    rig.Step(v);
                    if (rig.Dir.TelegraphCount > before)
                    {
                        maxTel = Mathf.Max(maxTel, rig.Dir.LastTelegraphDistance - (v * 1.2f + 6f));
                        minTel = Mathf.Min(minTel, rig.Dir.LastTelegraphDistance - (v * 1.2f + 6f));
                    }
                }
                while (rig.Z < nextStart + 30f) rig.Step(v);
                Assert.Greater(totalDrops, 3, "kaynak Drop uretti");
                Assert.AreEqual(0, rig.Dir.SkippedCount, "normal kurallarla havuz yeter: hicbir Drop atlanmaz");
                Assert.AreEqual(totalDrops, rig.Dir.LandedCount, "her Drop uyariyla indi");
                Assert.LessOrEqual(maxTel, 1e-3f, "halka hicbir zaman gec acilmaz");
                Assert.GreaterOrEqual(minTel, -step - 1e-3f, "halka bir kare kadar erken en cok");
                Assert.Greater(giftsPlaced, 0, "hediye yuvasi yerlesti");
            }
        }

        // ---------------------------------------------------------------- hediye

        [Test]
        public void GiftContent_Ratios_TenThousandSeeds_Within2Percent()
        {
            int[] n = new int[3];
            for (int seed = 0; seed < 10000; seed++) n[(int)GiftLogic.PickSeeded(seed, 0)]++;
            Assert.AreEqual(0.50, n[(int)GiftContent.PowerUp] / 10000.0, 0.02, "guclendirici %50");
            Assert.AreEqual(0.25, n[(int)GiftContent.Gem] / 10000.0, 0.02, "Gem %25");
            Assert.AreEqual(0.25, n[(int)GiftContent.CoinRain] / 10000.0, 0.02, "Coin Rain %25");

            // Ayni tohum, artan sira: ayni dagilim.
            var m = new int[3];
            for (int i = 0; i < 10000; i++) m[(int)GiftLogic.PickSeeded(77, i)]++;
            Assert.AreEqual(0.50, m[0] / 10000.0, 0.02);
            Assert.AreEqual(0.25, m[1] / 10000.0, 0.02);
            Assert.AreEqual(0.25, m[2] / 10000.0, 0.02);
        }

        [Test]
        public void GiftContent_PureAndSeeded_PowerUpKindFollowsScheduleWeights()
        {
            Assert.AreEqual(GiftLogic.PickSeeded(5, 9), GiftLogic.PickSeeded(5, 9));
            Assert.AreEqual(GiftContent.PowerUp, GiftLogic.Pick(0.0));
            Assert.AreEqual(GiftContent.PowerUp, GiftLogic.Pick(0.4999));
            Assert.AreEqual(GiftContent.Gem, GiftLogic.Pick(0.5));
            Assert.AreEqual(GiftContent.Gem, GiftLogic.Pick(0.7499));
            Assert.AreEqual(GiftContent.CoinRain, GiftLogic.Pick(0.75));
            Assert.AreEqual(GiftContent.CoinRain, GiftLogic.Pick(0.9999));
            var kinds = new int[4];
            for (int i = 0; i < 8000; i++) kinds[(int)GiftLogic.PickPowerUp(3, i)]++;
            double total = 0;
            for (int k = 0; k < 4; k++) total += PowerUpSchedule.KindWeights[k];
            for (int k = 0; k < 4; k++)
                Assert.AreEqual(PowerUpSchedule.KindWeights[k] / total, kinds[k] / 8000.0, 0.03, "guclendirici turu " + k);
        }

        [Test]
        public void GiftCrate_DescendsAtTwoMetersPerSecond_RestsAtOneMeter_PickedOnce()
        {
            var parent = new GameObject("CrateRoot");
            try
            {
                GiftCrate crate = GiftCrate.CreateSlot(parent.transform);
                int picked = 0;
                crate.Picked += c => picked++;
                crate.Begin(0f, 218f);
                Assert.AreEqual(GiftCrate.StartHeight, crate.Height, 1e-4f);
                float peak = 0f, min = 99f, prev = crate.Height;
                bool monotone = true;
                for (int i = 0; i < 60 * 9; i++)
                {
                    crate.Step(Dt, false);
                    peak = Mathf.Max(peak, crate.DescentSpeed);
                    min = Mathf.Min(min, crate.Height);
                    if (crate.Height > prev + 1e-5f) monotone = false;
                    prev = crate.Height;
                }
                Assert.AreEqual(2f, peak, 0.05f, "uc hiz 2 m/sn");
                Assert.IsTrue(monotone, "yalniz iner");
                Assert.GreaterOrEqual(min, 1f - 0.01f, "1 m'nin altina inmez (kritik sonumlu yay)");
                Assert.AreEqual(1f, crate.Height, 0.02f, "z 18 yuvasinda 1,0 m'de durur");
                Assert.IsTrue(crate.Hovering);
                Assert.AreEqual(218f, crate.transform.position.z, 1e-4f);
                crate.Open();
                crate.Open();
                Assert.AreEqual(1, picked, "olay bir kez");
                Assert.IsTrue(crate.Opened);
                Assert.IsFalse(crate.Visible);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void GiftCrate_ReducedMotion_StillDescends_NoSway()
        {
            var parent = new GameObject("CrateRoot");
            try
            {
                GiftCrate crate = GiftCrate.CreateSlot(parent.transform);
                crate.Begin(4f, 218f);
                float y0 = crate.Height;
                float maxAngle = 0f;
                for (int i = 0; i < 90; i++)
                {
                    crate.Step(Dt, true);
                    maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(Quaternion.identity, crate.transform.rotation));
                }
                Assert.Less(crate.Height, y0, "inis hareketsiz modda da olur");
                Assert.AreEqual(0f, maxAngle, 1e-3f, "salinim yok");
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [TestCase(GiftContent.PowerUp)]
        [TestCase(GiftContent.Gem)]
        [TestCase(GiftContent.CoinRain)]
        public void Director_Gift_PlacedOnSafeLane_Slot18_OpensWithContent_OnceOnly(GiftContent want)
        {
            // Hediye 0 numarali: icerigi istenen olan tohumu bul.
            int seed = 1;
            while (GiftLogic.PickSeeded(seed, 0) != want) seed++;
            using (var rig = new SkyRig(seed))
            {
                // Serit 1 ve 2'de engel, yalniz serit 0 cikis penceresinde guvenli degil: z 15-17'ye Block.
                var obs = new List<ChunkObstacle>
                {
                    new ChunkObstacle(1, 15f, 16.5f, ObstacleKind.Block),
                    new ChunkObstacle(2, 15f, 16.5f, ObstacleKind.Block)
                };
                var meta = new ChunkMeta("T_Gift", 19f, obs, 1, 3, 3, null, "T_Gift");
                Assert.AreEqual(1, meta.ExitSafeMask, "yalniz serit 0 guvenli");
                Assert.IsTrue(rig.Dir.OnChunkSpawned(meta, 200f, new ChunkEvents { Gift = true }), "hediye yerlesti");
                Assert.IsFalse(rig.Dir.OnChunkSpawned(SkyRig.Empty(3), 219f, new ChunkEvents { Gift = true }), "ikinci hediye (<= 1)");

                int opened = 0;
                GiftContent got = GiftContent.Gem;
                rig.Dir.GiftOpened += c => { opened++; got = c; };
                int guard = 0;
                float v = 12f;
                while (!rig.Dir.Gift.InUse && guard++ < 6000) rig.Step(v);
                Assert.IsTrue(rig.Dir.Gift.InUse);
                Assert.AreEqual(-4f, rig.Dir.Gift.X, 1e-4f, "guvenli serit (0 -> x = -4)");
                Assert.AreEqual(218f, rig.Dir.Gift.Z, 1e-4f, "z 18 yuvasi");
                Assert.AreEqual(218f - rig.Z, SkyDropDirector.GiftReleaseDistance(v), v * Dt + 1e-3f, "birakma uzakligi");
                // Oyuncu yavaslayip dursun: hediye yuvada 1,0 m'de durur.
                rig.Run(0f, 60 * 9);
                Assert.IsTrue(rig.Dir.Gift.Hovering);
                Assert.AreEqual(1f, rig.Dir.Gift.Height, 0.02f);

                rig.Dir.Gift.Open();
                rig.Dir.Gift.Open();
                Assert.AreEqual(1, opened, "GiftOpened bir kez");
                Assert.AreEqual(want, got);
                Assert.AreEqual(want, rig.Dir.LastGiftContent);
                PowerUpPickup[] pickups = rig.Root.GetComponentsInChildren<PowerUpPickup>(false);
                if (want == GiftContent.PowerUp)
                {
                    Assert.AreEqual(1, pickups.Length, "mevcut PowerUpFactory yolu: bir guclendirici uretildi");
                    Assert.AreEqual(PowerUpFactory.TagFor(rig.Dir.LastGiftPowerUp), pickups[0].gameObject.tag);
                    Assert.AreEqual(rig.Dir.LastGiftPowerUp, pickups[0].Kind);
                    Assert.AreEqual(218f + 1.6f, pickups[0].transform.position.z, 1e-3f);
                }
                else
                {
                    Assert.AreEqual(0, pickups.Length, "Gem ve Coin Rain'in sahne uygulamasi ayri bilesende: yalniz olay");
                }
            }
        }

        // ---------------------------------------------------------------- ucanlar

        [Test]
        public void Flyers_BiomeMapping_FourBiomes_SabahNone_LoopWraps()
        {
            FlyerKind k;
            Assert.IsFalse(FlyerFactory.KindOfBiome(0, out k));
            Assert.IsTrue(FlyerFactory.KindOfBiome(1, out k)); Assert.AreEqual(FlyerKind.Balloons, k);
            Assert.IsTrue(FlyerFactory.KindOfBiome(2, out k)); Assert.AreEqual(FlyerKind.PaperPlane, k);
            Assert.IsTrue(FlyerFactory.KindOfBiome(3, out k)); Assert.AreEqual(FlyerKind.BirdFlock, k);
            Assert.IsTrue(FlyerFactory.KindOfBiome(4, out k)); Assert.AreEqual(FlyerKind.LanternBlimp, k);
            Assert.IsTrue(FlyerFactory.KindOfBiome(8, out k)); Assert.AreEqual(FlyerKind.BirdFlock, k, "dongu");
            Assert.AreEqual(FlyerKind.PaperPlane, FlyerFactory.CarrierOfBiome(0));
            Assert.AreEqual(FlyerKind.PaperPlane, FlyerFactory.CarrierOfBiome(1), "balon tasiyici degil");
            Assert.AreEqual(FlyerKind.LanternBlimp, FlyerFactory.CarrierOfBiome(4));
        }

        [Test]
        public void Flyers_NoCollider_PlainMaterialDrawnAfterClouds_MeshesUnderBudget()
        {
            Material mat = FlyerFactory.FlyerMaterial;
            Assert.AreEqual(DecorFactory.PlainShaderName, mat.shader.name, "kontursuz tek pas shader");
            Assert.Greater(mat.renderQueue, 3002, "bulutlardan (3000) ve ufuk nesnelerinden (3001-3002) sonra");
            Assert.Less(mat.renderQueue, 3010, "ambiyansin (3010) onunde degil");
            var root = new GameObject("FlyerRoot");
            try
            {
                for (int k = 0; k < FlyerFactory.KindCount; k++)
                {
                    var f = new FlyerBody("F" + k, root.transform);
                    f.StartIdle((FlyerKind)k, 0f, 1f, 1);
                    Assert.AreEqual(0, f.GameObject.GetComponentsInChildren<Collider>(true).Length, "collider YOK: " + (FlyerKind)k);
                    Assert.AreSame(mat, f.Renderer.sharedMaterial, "paylasilan malzeme");
                    Mesh m = FlyerFactory.GetMesh((FlyerKind)k);
                    Assert.Greater(m.vertexCount, 8);
                    Assert.LessOrEqual(m.vertexCount, FlyerFactory.MaxVertices, "dinamik toplu cizim siniri " + (FlyerKind)k);
                    Assert.AreSame(m, FlyerFactory.GetMesh((FlyerKind)k), "paylasilan mesh");
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void Flyers_Colors_OnlyThemeFields_Within8Percent()
        {
            for (int k = 0; k < FlyerFactory.KindCount; k++)
            {
                int biome = FlyerFactory.BiomeOfKind((FlyerKind)k);
                ThemeData t = ThemeData.At(biome);
                Color32[] fields =
                {
                    t.SkyTop, t.SkyMid, t.Horizon, t.CloudLight, t.CloudBase, t.CloudMid, t.CloudShade,
                    t.RoadPink, t.RoadCream, t.RoadEdge, t.IslandGrass, t.IslandSoil
                };
                Color32[] cols = FlyerFactory.GetMesh((FlyerKind)k).colors32;
                Assert.Greater(cols.Length, 0);
                // Kagit ucak: yelkenden ayrisan ObstacleDark kontur/kat cizgisi (yeni renk degil, Palette) serbest.
                if ((FlyerKind)k == FlyerKind.PaperPlane) System.Array.Resize(ref fields, fields.Length + 1);
                if ((FlyerKind)k == FlyerKind.PaperPlane) fields[fields.Length - 1] = Bendrunner.Core.Visual.Palette.ObstacleDark;
                for (int i = 0; i < cols.Length; i++)
                    Assert.IsTrue(IsToneOfAny(cols[i], fields), (FlyerKind)k + " kose " + i + " rengi ThemeData(" + biome + ") +-%8 disinda: " + cols[i]);
            }
        }

        private static bool IsToneOfAny(Color32 c, Color32[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                Color32 f = fields[i];
                if (Within(c.r, f.r) && Within(c.g, f.g) && Within(c.b, f.b)) return true;
            }
            return false;
        }

        private static bool Within(int c, int f)
        {
            int lo = Mathf.RoundToInt(f * 0.92f) - 1;
            int hi = Mathf.Min(255, Mathf.RoundToInt(f * 1.08f) + 1);
            return c >= lo && c <= hi;
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(1)]
        public void Flyers_ReducedMotion_GlideInStraightLine_NoBobNoFlap(int biome)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = true;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(biome, 100000f), -100f);
                rig.Run(12f, 60);
                FlyerBody f = rig.Dir.FlyerAt(0);
                Assert.IsTrue(f.Active && !f.Carrying);
                var p = new List<Vector3>();
                var scale = new List<Vector3>();
                Quaternion rot0 = f.Transform.rotation;
                float maxAngle = 0f;
                for (int i = 0; i < 150; i++)
                {
                    rig.Step(12f);
                    p.Add(f.Transform.position);
                    scale.Add(f.Transform.localScale);
                    maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(rot0, f.Transform.rotation));
                }
                float ymin = float.MaxValue, ymax = float.MinValue, maxSecond = 0f;
                for (int i = 0; i < p.Count; i++)
                {
                    ymin = Mathf.Min(ymin, p[i].y);
                    ymax = Mathf.Max(ymax, p[i].y);
                    if (i >= 2) maxSecond = Mathf.Max(maxSecond, Mathf.Abs(p[i].x - 2f * p[i - 1].x + p[i - 2].x));
                    Assert.AreEqual(FlyerBody.SizeOf(f.Kind), scale[i].x, 1e-4f);
                    Assert.AreEqual(FlyerBody.SizeOf(f.Kind), scale[i].y, 1e-4f, "kanat cirpma yok");
                }
                Assert.Less(ymax - ymin, 1e-3f, "salinim yok: sabit yukseklik");
                Assert.Less(maxSecond, 1e-3f, "duz cizgi: yanal hiz sabit");
                Assert.Less(maxAngle, 0.05f, "yatis yok");
                Assert.Greater(Mathf.Abs(p[p.Count - 1].x - p[0].x), 1f, "suzulur (durmaz)");
            }
        }

        [TestCase(2)]
        [TestCase(3)]
        public void Flyers_NormalMotion_BobsAndBanks_ControlForReducedMotion(int biome)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = false;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(biome, 100000f), -100f);
                rig.Run(12f, 500);
                FlyerBody f = rig.Dir.FlyerAt(0);
                Quaternion rot0 = f.Transform.rotation;
                float ymin = float.MaxValue, ymax = float.MinValue, maxAngle = 0f, sy0 = f.Transform.localScale.y, syDelta = 0f;
                for (int i = 0; i < 600; i++)
                {
                    rig.Step(12f);
                    ymin = Mathf.Min(ymin, f.Transform.position.y);
                    ymax = Mathf.Max(ymax, f.Transform.position.y);
                    maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(rot0, f.Transform.rotation));
                    syDelta = Mathf.Max(syDelta, Mathf.Abs(f.Transform.localScale.y - sy0));
                }
                Assert.Greater(ymax - ymin, 0.1f, "suzulme salinimi var");
                if (biome == 2) Assert.Greater(maxAngle, 1f, "ucak yatar");
                if (biome == 3) Assert.Greater(syDelta, 0.05f, "kuslar kanat cirpar");
            }
        }

        [Test]
        public void Flyers_IdleCountPerBiome_AndCarrierForDrop_NeverMoreThanTwo()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(1, 100000f), -100f);
                rig.Run(12f, 30);
                Assert.AreEqual(2, rig.Dir.ActiveFlyers, "Nane: iki balon (yalniz dekor)");
            }
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                rig.Run(12f, 30);
                Assert.AreEqual(0, rig.Dir.ActiveFlyers, "Sabah: ucan yok");
            }
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 400f);
                rig.Run(12f, 30);
                Assert.AreEqual(1, rig.Dir.ActiveFlyers, "Gun batimi: bir bosta ucak");
                int carrying = 0, peak = 0;
                for (int i = 0; i < 60 * 40; i++)
                {
                    rig.Step(12f);
                    int c = 0;
                    for (int f = 0; f < 2; f++) if (rig.Dir.FlyerAt(f).Active && rig.Dir.FlyerAt(f).Carrying) c++;
                    carrying = Mathf.Max(carrying, c);
                    peak = Mathf.Max(peak, rig.Dir.ActiveFlyers);
                }
                Assert.AreEqual(1, carrying, "Drop bir tasiyici ucan getirir");
                Assert.AreEqual(2, peak);
            }
        }

        [Test]
        public void Rules_FallHeight_FreeFallProfile_Bounds()
        {
            Assert.AreEqual(8f, SkyDropDirector.FallHeight(0f, 8f), 1e-5f);
            Assert.AreEqual(0f, SkyDropDirector.FallHeight(1f, 8f), 1e-5f);
            float prev = 99f;
            for (int i = 0; i <= 20; i++)
            {
                float h = SkyDropDirector.FallHeight(i / 20f, 8f);
                Assert.LessOrEqual(h, prev);
                prev = h;
            }
            foreach (float v in new[] { 7.8f, 12f, 24f })
            {
                Assert.AreEqual(0f, SkyDropDirector.FallProgress(v * 1.2f + 6f, v), 1e-4f);
                Assert.AreEqual(1f, SkyDropDirector.FallProgress(v * 0.6f, v), 1e-4f);
            }
        }

        // ---------------------------------------------------------------- shader kaydi (build'de elenmesin)

        static System.Collections.Generic.List<Object> AlwaysIncluded()
        {
            var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            var result = new System.Collections.Generic.List<Object>();
            for (int i = 0; i < list.arraySize; i++) result.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            return result;
        }

        [Test]
        public void Shaders_FoundByShaderFind_AreInAlwaysIncludedList_AndInProjectConfigurator()
        {
            var names = new System.Collections.Generic.SortedSet<string>();
            // Koddaki "Bendrunner/..." shader adlari + sabitlerden gelenler.
            var rx = new System.Text.RegularExpressions.Regex("\"(Bendrunner/[A-Za-z0-9_]+)\"");
            foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Application.dataPath, "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
                foreach (System.Text.RegularExpressions.Match m in rx.Matches(System.IO.File.ReadAllText(f))) names.Add(m.Groups[1].Value);
            // Kodda Shader.Find("...") ile aranan TUM adlar (Foo/Bar dahil): GraphicsSettings'te ya da bilinen yerlesik yedek listesinde.
            var found = new System.Collections.Generic.SortedSet<string>();
            var rxFind = new System.Text.RegularExpressions.Regex("Shader\\.Find\\(\"([^\"]+)\"\\)");
            foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Application.dataPath, "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
                foreach (System.Text.RegularExpressions.Match m in rxFind.Matches(System.IO.File.ReadAllText(f))) found.Add(m.Groups[1].Value);
            Assert.Greater(found.Count, 3, "Shader.Find taramasi bos");
            var builtinFallbacks = new System.Collections.Generic.HashSet<string>
            {
                "Sprites/Default", "UI/Default", "Unlit/Color", "Unlit/CurvedUnlit",
                // yalniz birincil shader null donerse denenen yedekler
                "Unlit/Texture", "Unlit/Transparent", "Unlit/Transparent Cutout"
            };
            var includedNames = new System.Collections.Generic.HashSet<string>();
            foreach (Object o in AlwaysIncluded()) { Shader sh = o as Shader; if (sh != null) includedNames.Add(sh.name); }
            foreach (string n in found)
                Assert.IsTrue(includedNames.Contains(n) || builtinFallbacks.Contains(n), "Shader.Find ile aranan shader ne Always Included'ta ne yedek listede: " + n);
            names.Add(WorldMaterials.ToonShaderName);
            names.Add(DecorFactory.PlainShaderName);
            names.Add(OutlineShell.ShaderName);
            Assert.IsTrue(names.Contains("Bendrunner/PixelToonShell"));
            // ProjectConfigurator.RequiredShaders (kaynak metin: Editor derlemesi bu asmdef'ten gorunmez).
            string cfg = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Editor/Assembly/ProjectConfigurator.cs"));
            int a = cfg.IndexOf("RequiredShaders =", System.StringComparison.Ordinal);
            int b = cfg.IndexOf("};", a, System.StringComparison.Ordinal);
            var required = new System.Collections.Generic.List<string>();
            foreach (System.Text.RegularExpressions.Match m in new System.Text.RegularExpressions.Regex("\"([^\"]+)\"").Matches(cfg.Substring(a, b - a))) required.Add(m.Groups[1].Value);
            foreach (string n in names) CollectionAssert.Contains(required, n, "ProjectConfigurator.RequiredShaders'ta yok: " + n);
            var included = AlwaysIncluded();
            var all = new System.Collections.Generic.SortedSet<string>(names);
            foreach (string r in required) all.Add(r);
            foreach (string n in all)
            {
                Shader s = Shader.Find(n);
                Assert.IsNotNull(s, "Shader.Find bulamadi: " + n);
                Assert.IsTrue(included.Contains(s), "Always Included Shaders'ta yok (build'de elenir): " + n);
            }
        }

        // ---------------------------------------------------------------- ek kontroller

        [Test]
        public void Plane_StaysInRightWindow_FarFromBoat_TurnsOnSpring_NoYawJump()
        {
            var root = new GameObject("PlaneRoot");
            try
            {
                var f = new FlyerBody("P", root.transform);
                f.StartIdle(FlyerKind.PaperPlane, 0f, 1f, 3);
                float minScreen = 9f, maxYawStep = 0f, prevYaw = 0f;
                bool skipNext = false;
                int turns = 0;
                float prevDir = f.Direction;
                for (int i = 0; i < 60 * 60; i++)
                {
                    f.Tick(Dt, 0f, false);
                    bool edgeTurn = f.EdgeReached;
                    if (edgeTurn) f.Turn(FlyerKind.PaperPlane); // gorunmez kenarda isinlama: yaw atlamasi serbest
                    if (f.Direction != prevDir) { turns++; prevDir = f.Direction; }
                    minScreen = Mathf.Min(minScreen, FlyerBody.PlaneScreen01(f.Lateral));
                    float yaw = f.Transform.eulerAngles.y;
                    if (i > 0 && !edgeTurn && !skipNext) maxYawStep = Mathf.Max(maxYawStep, Mathf.Abs(Mathf.DeltaAngle(prevYaw, yaw)));
                    skipNext = edgeTurn; // isinlama sonraki Tick'te gorunur
                    prevYaw = yaw;
                }
                Assert.GreaterOrEqual(minScreen, FlyerBody.BoatScreen01 + FlyerBody.PlaneBoatGap01, "ucak merkezi gemiden >= %25 ekran genisligi");
                Assert.GreaterOrEqual(minScreen, FlyerBody.PlaneMinScreen01 - 0.05f, "pencere siniri (yay tasmasi payiyla)");
                Assert.Greater(turns, 2, "ucak sinirda doner (gecis tekrar eder)");
                Assert.Less(maxYawStep, 6f, "pencere sinirindaki yon degisimi yay ile: kare basina ani donus yok");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void Flock_AtMostThreeBirdsPerFlock_SixTotal_ColorAwayFromHazardIndigo()
        {
            Mesh m = FlyerFactory.GetMesh(FlyerKind.BirdFlock);
            int birds = m.vertexCount / 16; // kus basina iki kanat x iki yuz x 4 kose
            Assert.LessOrEqual(birds, 3, "suru basina en cok 3 kus (iki suru = 6)");
            Assert.AreEqual(2, SkyDropDirector.MaxFlyers);
            Color32[] hazards = { Bendrunner.Core.Visual.Palette.ObstacleDark, Bendrunner.Core.Visual.Palette.ObstacleLavender };
            foreach (Color32 c in m.colors32)
                foreach (Color32 h in hazards)
                {
                    float d = Mathf.Sqrt((c.r - h.r) * (c.r - h.r) + (c.g - h.g) * (c.g - h.g) + (c.b - h.b) * (c.b - h.b));
                    Assert.Greater(d, 25f, "kus rengi tehlike rengine yakin: " + c);
                }
        }

        [Test]
        public void IceCube_IsVolumetric_ThreeFaceTones_GlintCorner_ColliderUnchanged()
        {
            Color32[] c = DropHazard.GetMesh(DropKind.IceCube).colors32;
            ThemeData t = ThemeData.At(3);
            bool top = false, side = false, front = false, glint = false;
            foreach (Color32 col in c)
            {
                if (OutlineShell.IsShell(col)) continue;
                if (SameColor(col, t.CloudMid)) top = true;
                if (SameColor(col, Bendrunner.Core.Visual.Palette.ObstacleLavender)) side = true;
                if (SameColor(col, Bendrunner.Core.Visual.Palette.ObstacleDark)) front = true;
                if (SameColor(col, t.CloudLight)) glint = true;
            }
            Assert.IsTrue(top && side && front && glint, "ust acik buz, yan orta, on koyu, kose parlamasi");
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(3, 1), 200f);
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 6000) rig.Step(12f);
                BoxCollider box = rig.Dir.DropAt(0).Box;
                Assert.AreEqual(new Vector3(2.4f, 1.6f, 1.4f), box.size);
            }
        }

        [Test]
        public void NightHazardRim_LighterThanInk_OtherDropsKeepInk()
        {
            foreach (DropKind k in new[] { DropKind.PaperBalls, DropKind.IceCube, DropKind.InkBalloon })
            {
                Color32 shell = default(Color32);
                foreach (Color32 col in DropHazard.GetMesh(k).colors32) if (OutlineShell.IsShell(col)) { shell = col; break; }
                if (k == DropKind.InkBalloon) { Assert.Greater(Lum(shell), Lum(Bendrunner.Core.Visual.Palette.Ink) + 0.3f, "gece kenar isigi"); Assert.AreEqual(96, shell.a, "kenar ~2,5 px (GUNCELLENDI 2026-11-30 cila: 2 px ince kaliyordu)"); }
                else Assert.IsTrue(SameColor(shell, Bendrunner.Core.Visual.Palette.Ink), k + " Ink kontur");
            }
        }

        // GUNCELLENDI (2026-11-30): tasiyici birakinca bosta dekora donmez, ayni derinlikte yana cikar; olcek 0,6 kalir
        // (eskiden birakinca 1'e buyurdu: yakindaki ucak birden buyuyordu). Kadraj icinde gec alinan tasiyici yayla belirir.
        [Test]
        public void Carrier_ScaleIsCarryScaleWhileCarrying_AndWhileExiting_AlsoInReducedMotion()
        {
            Assert.AreEqual(0.75f, FlyerBody.CarryScale, 1e-6f); // Kagit ucak 0,6 -> 0,75 (dekordan buyuk); zeplin 0,6
            Assert.AreEqual(0.6f, FlyerBody.CarryScaleOf(FlyerKind.LanternBlimp), 1e-6f);
            foreach (bool reduced in new[] { false, true })
            {
                var root = new GameObject("CarryRoot");
                try
                {
                    var f = new FlyerBody("C", root.transform);
                    FlyerKind kind = FlyerKind.LanternBlimp;
                    float size = FlyerBody.SizeOf(kind);
                    f.StartCarry(kind, FlyerFactory.CarrierMesh(4), DropHazard.GetMesh(DropKind.InkBalloon), SkyDropDirector.ReleaseScale, 1f, true, reduced);
                    var pose = new CarrierPose { X = 0f, Y = 6f, Z = 20f };
                    f.PoseCarry(pose, 4f, 20f, reduced);
                    if (!reduced) Assert.Less(f.Transform.localScale.x, size * 0.2f, "gec alininca kucuk baslar");
                    for (int i = 0; i < 240; i++) { f.Tick(Dt, 0f, reduced); f.PoseCarry(pose, 4f, 20f, reduced); }
                    Assert.AreEqual(size * FlyerBody.CarryScaleOf(kind), f.Transform.localScale.x, size * 0.01f, "tasirken CarryScale (reduced=" + reduced + ")");
                    Assert.IsTrue(f.CargoVisible);
                    Assert.AreEqual(SkyDropDirector.ReleaseScale, f.Cargo.localScale.x, 1e-5f, "kargo birakma olceginde");
                    f.Release(reduced, true);
                    Assert.IsTrue(f.Exiting && !f.Carrying && f.Owned);
                    Assert.IsFalse(f.CargoVisible, "birakinca kargo gizlenir");
                    for (int i = 0; i < 300; i++) { f.Tick(Dt, 0f, reduced); f.PoseCarry(pose, 4f, 20f, reduced); }
                    Assert.AreEqual(size * FlyerBody.CarryScaleOf(kind), f.Transform.localScale.x, size * 0.01f, "cikista da CarryScale (reduced=" + reduced + ")");
                }
                finally { Object.DestroyImmediate(root); }
            }
        }


        [Test]
        public void Plane_ReducedMotion_NeverTurns_YawStepUnderSixDegrees_WindowLimitReborn()
        {
            var root = new GameObject("PlaneRmRoot");
            try
            {
                var f = new FlyerBody("P", root.transform);
                f.StartIdle(FlyerKind.PaperPlane, 0f, 1f, 3);
                float prevYaw = f.Transform.eulerAngles.y, maxStep = 0f, minScreen = 9f;
                int rebirths = 0;
                float prevX = f.Lateral;
                for (int i = 0; i < 60 * 40; i++) // pencere sinirina birden cok kez varan sure (~4,6 sn / tur)
                {
                    f.Tick(Dt, 0f, true);
                    Assert.AreEqual(-1f, f.Direction, "reduced-motion'da ucak donmez (yon sabit)");
                    float yaw = f.Transform.eulerAngles.y;
                    maxStep = Mathf.Max(maxStep, Mathf.Abs(Mathf.DeltaAngle(prevYaw, yaw)));
                    prevYaw = yaw;
                    if (f.Lateral > prevX + 1f) rebirths++;
                    prevX = f.Lateral;
                    minScreen = Mathf.Min(minScreen, FlyerBody.PlaneScreen01(f.Lateral));
                    if (f.EdgeReached) f.Turn(FlyerKind.PaperPlane);
                }
                Assert.LessOrEqual(maxStep, 6f, "yaw tek karede atlamaz");
                Assert.Greater(rebirths, 2, "pencere sinirina varildi ve sagdan yeniden dogdu");
                Assert.GreaterOrEqual(minScreen, FlyerBody.BoatScreen01 + FlyerBody.PlaneBoatGap01, "gemiden uzak");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
