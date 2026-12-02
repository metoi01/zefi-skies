using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Baglama (sahnesiz; dunya ve SkyDropDirector kodla, oyuncu ciplak transform): parca yolu biyom profilinden
    /// (kapida degisir), bosluk parcasinda delik profil mesh'inde, 3000 m kosuda &lt;= 400 aktif nesne ve havuz/onbellek
    /// sizintisi yok, her parca SkyDropDirector'a beslenir, Drop icin cift nesne yok, hediye z 18 yuvasini alinca
    /// guclendirici yok (sayac ilerler), yeni kosuda director sizintisiz sifirlanir.
    /// </summary>
    public class WorldWiringTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Time.captureDeltaTime = Dt;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
        }

        private Transform MakePlayer()
        {
            GameObject p = new GameObject("WiringPlayer");
            _made.Add(p);
            p.transform.position = new Vector3(0f, 0f, 4f);
            return p.transform;
        }

        private WorldStreamer MakeWorld(Transform player, int zone, int seed, bool drops, bool powerUps = false, bool bonus = false,
            float startMeters = 0f)
        {
            GameObject go = new GameObject("WiringWorld");
            _made.Add(go);
            WorldStreamer s = go.AddComponent<WorldStreamer>();
            s.BeginOnStart = false;
            s.Player = player;
            s.ForceZone = zone;
            s.PowerUpsEnabled = powerUps;
            s.BonusEvents = bonus;
            s.StartMeters = startMeters;
            if (drops)
            {
                GameObject d = new GameObject("SkyDrops");
                d.transform.SetParent(go.transform, false);
                s.SkyDrops = d.AddComponent<SkyDropDirector>();
            }
            s.Begin(seed);
            return s;
        }

        // Oyuncu adim adim ilerler; dunya ve director her adimda (director hizi dunyanin egrisinden).
        private static void Step(WorldStreamer s, Transform player, float dz)
        {
            player.position += new Vector3(0f, 0f, dz);
            s.Tick(Dt);
            if (s.SkyDrops != null) s.SkyDrops.Tick(player.position.z, s.CurrentSpeed, Dt);
        }

        private static string ProfileName(int biome)
        {
            return "Road_" + RoadProfiles.For(biome).Name;
        }

        private static bool HasGap(ChunkMeta m)
        {
            foreach (ChunkObstacle o in m.Obstacles) if (o.Kind == ObstacleKind.Gap) return true;
            return false;
        }

        // ---------------------------------------------------------------- profil

        [UnityTest]
        public IEnumerator Stream_RoadProfileFollowsChunkBiome_ChangesAtZoneGate()
        {
            Transform player = MakePlayer();
            // Kapi (600 m) oyuncunun 120 m onunde: once Sabah, sonra Nane parcalari.
            WorldStreamer s = MakeWorld(player, 0, 4242, drops: false, startMeters: 480f);
            var seen = new HashSet<float>();
            var biomes = new HashSet<int>();
            int checkedChunks = 0, gapChunks = 0;
            int lastBiome = -1, changes = 0;
            for (int step = 0; step < 220; step++)
            {
                foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                {
                    if (!seen.Add(c.StartZ)) continue;
                    int b = c.Meta.Biome;
                    biomes.Add(b);
                    if (lastBiome >= 0 && b != lastBiome) changes++;
                    lastBiome = b;
                    float run = s.DistanceAt(c.StartZ);
                    if (c.Meta != ChunkLibrary.Entry)
                        Assert.AreEqual(run >= 600f - 1e-3f ? 1 : 0, b, "parca biyomu kapidan (run " + run + ")");
                    if (HasGap(c.Meta))
                    {
                        gapChunks++;
                        Assert.Greater(c.RoadPieces.Count, 0);
                        foreach (GameObject piece in c.RoadPieces)
                            StringAssert.StartsWith(ProfileName(b), piece.GetComponent<MeshFilter>().sharedMesh.name, "delikli parca da biyom profilinden");
                    }
                    else
                    {
                        Mesh m = c.Root.GetComponent<MeshFilter>().sharedMesh;
                        StringAssert.StartsWith(ProfileName(b), m.name, "parca " + c.Meta.Id + " (biyom " + b + ")");
                        Assert.AreSame(RoadProfiles.MeshFor(b, run, c.Length), m, "onbellekteki (biyom, faz, uzunluk) mesh'i");
                    }
                    checkedChunks++;
                }
                Step(s, player, 2.5f);
            }
            Debug.Log("[TF] profil: " + checkedChunks + " parca, delikli " + gapChunks + ", biyomlar " + string.Join(",", biomes) + ", degisim " + changes);
            Assert.IsTrue(biomes.Contains(0) && biomes.Contains(1), "kapinin iki yani gorulur");
            Assert.AreEqual(1, changes, "profil kapida bir kez degisir");
            yield return null;
        }

        // ---------------------------------------------------------------- delik

        [UnityTest]
        public IEnumerator Stream_GapChunk_HoleCutFromProfileMesh_NoSurfaceOrDecorInHole()
        {
            int found = 0;
            foreach (int seed in new[] { 31, 32, 33 })
            {
                Transform player = MakePlayer();
                WorldStreamer s = MakeWorld(player, 2, seed, drops: false);
                for (int step = 0; step < 160 && found < 6; step++)
                {
                    foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                    {
                        if (!HasGap(c.Meta) || c.RoadPieces.Count == 0) continue;
                        Assert.IsFalse(c.Root.GetComponent<MeshRenderer>().enabled, "bosluklu parcada kok yol kapali");
                        foreach (ChunkObstacle o in c.Meta.Obstacles)
                        {
                            if (o.Kind != ObstacleKind.Gap) continue;
                            AssertHole(c, o);
                            found++;
                        }
                    }
                    Step(s, player, 2.5f);
                }
            }
            Debug.Log("[TF] delik: " + found + " bosluk olculdu");
            Assert.Greater(found, 0, "bolge 2'de bosluk parcasi");
            yield return null;
        }

        private static void AssertHole(WorldStreamer.ActiveChunk c, ChunkObstacle gap)
        {
            float gx = WorldLayout.LaneX(gap.Lane);
            float z0 = c.StartZ + gap.ZStart, z1 = c.StartZ + gap.ZEnd;
            int inHole = 0, beside = 0, piecesOverHole = 0;
            foreach (GameObject piece in c.RoadPieces)
            {
                Mesh m = piece.GetComponent<MeshFilter>().sharedMesh;
                StringAssert.StartsWith(ProfileName(c.Meta.Biome), m.name);
                float pz = piece.transform.position.z;
                if (pz + m.bounds.max.z <= z0 + 0.01f || pz >= z1 - 0.01f) continue; // delik araliginin disi
                piecesOverHole++;
                Vector3[] v = m.vertices;
                int[] t = m.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 g = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    float wz = pz + g.z;
                    if (wz <= z0 || wz >= z1) continue;
                    if (g.y < -0.001f || g.y > 0.2f || Mathf.Abs(g.x) >= 6f) continue; // yuzey + boyali cizgi + civi
                    if (Mathf.Abs(g.x - gx) < WorldLayout.LaneSpacing * 0.5f - 0.01f) inHole++;
                    else if (Mathf.Abs(g.x - gx) > WorldLayout.LaneSpacing * 0.5f + 0.01f) beside++;
                }
            }
            Assert.Greater(piecesOverHole, 0, "delik araliginda yol parcasi var");
            Assert.AreEqual(0, inHole, "delik seridinde (serit " + gap.Lane + ") yuzey/dekor yok: " + c.Meta.Id);
            if (gap.Lane != 1 || HoleMaskAt(c.Meta, 0.5f * (gap.ZStart + gap.ZEnd)) != 7) Assert.Greater(beside, 0, "komsu seritlerde yol var");
        }

        private static int HoleMaskAt(ChunkMeta m, float z)
        {
            int mask = 0;
            foreach (ChunkObstacle o in m.Obstacles)
                if (o.Kind == ObstacleKind.Gap && o.ZStart < z && z < o.ZEnd) mask |= 1 << o.Lane;
            return mask;
        }

        // ---------------------------------------------------------------- 3000 m

        [UnityTest, Timeout(600000)]
        public IEnumerator Run3000m_ActiveAtMost400_NoPoolOrCacheLeak_SkyDropsWithinLimits()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeWorld(player, 0, 777, drops: true, powerUps: true);
            int profileMeshes = RoadProfiles.CachedCount;
            int[] totals = new int[2];
            int maxActive = 0, maxDrops = 0, maxFlyers = 0, maxGifts = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    player.position = new Vector3(0f, 0f, 4f);
                    s.Begin(777); // ayni tohum: ayni talep -> havuzlar buyumemeli
                }
                int step = 0;
                while (s.DistanceAt(player.position.z) < 3000f)
                {
                    Step(s, player, 2.5f);
                    if (++step % 8 == 0)
                    {
                        maxActive = Mathf.Max(maxActive, s.GetComponentsInChildren<Transform>(false).Length);
                        maxDrops = Mathf.Max(maxDrops, s.SkyDrops.ActiveDrops);
                        maxFlyers = Mathf.Max(maxFlyers, s.SkyDrops.ActiveFlyers);
                        maxGifts = Mathf.Max(maxGifts, s.SkyDrops.ActiveGifts);
                    }
                    if (step % 200 == 0) yield return null;
                }
                totals[pass] = s.GetComponentsInChildren<Transform>(true).Length;
            }
            Debug.Log("[TF] 3000 m: en cok aktif " + maxActive + ", toplam nesne " + totals[0] + " -> " + totals[1] + ", delikli yol onbellegi "
                      + s.CutMeshCount + " (kurulan " + s.CutMeshBuilds + "), profil onbellegi " + profileMeshes + " -> " + RoadProfiles.CachedCount
                      + ", dusen <= " + maxDrops + ", ucan <= " + maxFlyers + ", hediye <= " + maxGifts);
            Assert.LessOrEqual(maxActive, 400, "aktif nesne <= 400");
            Assert.AreEqual(totals[0], totals[1], "ikinci 3000 m (ayni tohum) havuzlari buyutmez: sizinti yok");
            Assert.LessOrEqual(s.CutMeshCount, WorldStreamer.MaxCutMeshes, "delikli yol onbellegi sinirli");
            Assert.AreEqual(profileMeshes, RoadProfiles.CachedCount, "acilis isitmasi tum fazlari kapsar (kosuda yeni profil mesh'i yok)");
            Assert.LessOrEqual(maxDrops, SkyDropDirector.MaxDrops);
            Assert.LessOrEqual(maxFlyers, SkyDropDirector.MaxFlyers);
            Assert.LessOrEqual(maxGifts, SkyDropDirector.MaxGifts);
        }

        // ---------------------------------------------------------------- SkyDropDirector beslemesi

        [UnityTest]
        public IEnumerator SkyDrops_FedEveryChunk_DropHasNoStreamerObject()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeWorld(player, 5, 2024, drops: true);
            var seen = new HashSet<float>();
            int dropMetas = 0, telegraphs = 0;
            for (int step = 0; step < 400; step++)
            {
                foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                {
                    if (!seen.Add(c.StartZ)) continue;
                    int drops = 0, others = 0;
                    foreach (ChunkObstacle o in c.Meta.Obstacles)
                    {
                        if (o.Kind == ObstacleKind.Drop) drops++;
                        else others++;
                    }
                    dropMetas += drops;
                    Assert.AreEqual(others, c.Obstacles.Count + c.Pads.Count, "parca nesneleri = Drop disi engeller");
                    int tagged = 0, dropInfos = 0;
                    foreach (ObstacleInfo info in c.Root.GetComponentsInChildren<ObstacleInfo>(true))
                        if (info.Kind == ObstacleKind.Drop) dropInfos++;
                    foreach (Collider col in c.Root.GetComponentsInChildren<Collider>(true))
                        if (col.CompareTag("Obstacle")) tagged++;
                    int hazards = 0;
                    foreach (ChunkObstacle o in c.Meta.Obstacles)
                        if (o.Kind != ObstacleKind.Drop && ObstacleFactory.IsHazard(o.Kind)) hazards++;
                    Assert.AreEqual(0, dropInfos, "Drop icin dunya nesnesi yok (cift nesne yok)");
                    Assert.AreEqual(CountHazardColliders(c), tagged, "ekstra 'Obstacle' nesnesi yok");
                    Assert.AreEqual(hazards, c.Obstacles.Count, "engel nesnesi sayisi");
                }
                Step(s, player, 2.5f);
                telegraphs = s.SkyDrops.TelegraphCount + s.SkyDrops.SkippedCount;
            }
            Debug.Log("[TF] Drop: meta'da " + dropMetas + ", director halka+atlanan " + telegraphs + ", inen " + s.SkyDrops.LandedCount);
            Assert.Greater(dropMetas, 0, "bolge 5'te Drop kalibi");
            Assert.Greater(s.SkyDrops.TelegraphCount, 0, "director parcalardan beslendi (Drop halkasi acildi)");
            yield return null;
        }

        // Parcanin engel nesnelerindeki 'Obstacle' etiketli collider'lar (Drop disi; her engel nesnesinin kendi collider'lari).
        private static int CountHazardColliders(WorldStreamer.ActiveChunk c)
        {
            int n = 0;
            foreach (GameObject go in c.Obstacles)
                foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
                    if (col.CompareTag("Obstacle")) n++;
            foreach (GameObject go in c.Pads)
                foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
                    if (col.CompareTag("Obstacle")) n++;
            return n;
        }

        // ---------------------------------------------------------------- hediye yuvasi

        [UnityTest, Timeout(600000)]
        public IEnumerator GiftTookSlot_NoPowerUpInThatChunk_ScheduleStillAdvances()
        {
            int overlaps = 0, gifts = 0, powerUps = 0;
            foreach (int seed in new[] { 11, 12, 13, 14, 15, 16 })
            {
                Transform player = MakePlayer();
                WorldStreamer s = MakeWorld(player, 4, seed, drops: true, powerUps: true, bonus: true);
                var schedule = new PowerUpSchedule(seed);
                var seen = new HashSet<float>();
                for (int step = 0; step < 1400; step++)
                {
                    // Parcalar kurulus sirasiyla (StartZ artan) gorulur.
                    foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                    {
                        if (!seen.Add(c.StartZ) || c.Meta == ChunkLibrary.Entry) continue;
                        PowerUpSlot slot;
                        bool scheduled = schedule.Next(out slot) && c.Length <= PassabilityTuning.DefaultChunkLength + 1e-3f
                                         && !PatternComposer.IsBonus(c.Meta);
                        if (c.GiftSlot)
                        {
                            gifts++;
                            Assert.AreEqual(0, c.PowerUps.Count, "hediyeli parcada guclendirici yok (tohum " + seed + ")");
                            if (scheduled) overlaps++;
                        }
                        else
                        {
                            Assert.AreEqual(scheduled ? 1 : 0, c.PowerUps.Count, "takvim senkron (sayac hediyede de ilerler), tohum " + seed);
                            if (scheduled) powerUps++;
                        }
                    }
                    Step(s, player, 2.5f);
                    if (step % 200 == 0) yield return null;
                }
                Object.Destroy(s.gameObject);
                if (overlaps >= 2) break;
            }
            Debug.Log("[TF] hediye: " + gifts + " hediyeli parca, " + overlaps + " tanesinde takvim guclendirici koyacakti, " + powerUps + " guclendirici");
            Assert.Greater(gifts, 0, "bolge 4'te hediye olayi");
            Assert.Greater(overlaps, 0, "olcum anlamli: en az bir hediyeli parcanin takvimde guclendiricisi vardi");
        }

        // ---------------------------------------------------------------- yeniden baslatma

        [UnityTest]
        public IEnumerator SkyDrops_BeginOnEveryRestart_ResetsWithoutLeak()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeWorld(player, 5, 77, drops: true);
            SkyDropDirector d = s.SkyDrops;
            int baseline = -1;
            for (int run = 0; run < 4; run++)
            {
                for (int step = 0; step < 160; step++) Step(s, player, 2.5f);
                Assert.Greater(d.TelegraphCount + d.SkippedCount + d.PendingDrops, 0, "kosu " + run + ": Drop akisi var");
                int total = d.GetComponentsInChildren<Transform>(true).Length;
                if (baseline < 0) baseline = total;
                Assert.AreEqual(baseline, total, "director nesne sayisi sabit (kosu " + run + ")");
                player.position = new Vector3(0f, 0f, 4f);
                s.Begin(77 + run + 1); // GameLogic.OnGameReset sonrasi WorldStreamer'in yaptigi gibi
                Assert.AreEqual(0, d.ActiveDrops, "yeni kosu: dusen yok");
                Assert.AreEqual(0, d.ActiveTelegraphs, "yeni kosu: halka yok");
                Assert.AreEqual(0, d.ActiveGifts, "yeni kosu: hediye yok");
                Assert.AreEqual(0, d.ActiveFlyers, "yeni kosu: ucan yok");
                Assert.AreEqual(0, d.TelegraphCount, "sayaclar sifir");
                Assert.AreSame(player, d.Player);
                yield return null;
            }
        }
    }
}
