using System.Collections;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Vagon dunya testleri (sahnesiz; WorldStreamer kodla kurulur, oyuncu bir Transform): WorldStreamer.Ground yalniz
    /// etkin parcalarin guverteleriyle eslesir (parca geri donusunde eski guverteler cikar), GroundField.HeightAt dunya z'sinde
    /// rampa/guverte degerleri verir ve gercek vagon mesh'iyle ayni yuksekligi soyler, ClearObstaclesInRange vagonu temizlemez,
    /// WagonsEnabled=false iken dunyada vagon/guverte yoktur ve akis degismez, Ground beslemesi kare basina tahsis yapmaz
    /// (ProfilerRecorder "GC Allocated In Frame", ayni tohumla beslemeli/beslemesiz A/B + pozitif kontrol).
    /// Mutasyonlar (elle denendi, kirmizi dondu): ClearObstaclesInRange'deki vagon atlamasi kaldirilinca; SyncGround
    /// cagrilmayinca; SyncGround'a her cagrida 4 KB dizi eklenince.
    /// </summary>
    public class WagonWorldTests
    {
        // Tohum: akista >= 3 vagon parcasi ve ekranda vagonlu >= 30 kare veren dunya (olcum testleri bunu ister). Kalip havuzu
        // buyuyunce (uzun barikat kaliplari) ve hiz/ziplama ayari degisince rastgele dizi degisti: 4242 bu dalda 1 vagon veriyordu
        // (31 tohumda ortalama vagon parcasi 2,87 -> 2,77, vagonlu kare 59,4 -> 54,9); sonra 3466 yalniz 2 guverte verdi
        // (1-30 tohumda ortalama 3,0 guverte, 52 vagonlu kare); 4 olculdu: 5 guverte, 141 vagonlu kare, 10 guverte geri donusu.
        private const int Seed = 4;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private static byte[] Sink;

        [SetUp]
        public void SetUp()
        {
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned) if (go != null) Object.Destroy(go);
            _spawned.Clear();
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        private Transform MakePlayer()
        {
            GameObject p = new GameObject("WagonTestPlayer");
            _spawned.Add(p);
            p.transform.position = new Vector3(0f, 0f, 4f);
            return p.transform;
        }

        private WorldStreamer MakeStreamer(Transform player, int seed, bool wagons, bool feed = true)
        {
            GameObject go = new GameObject("WagonTestWorld");
            _spawned.Add(go);
            WorldStreamer s = go.AddComponent<WorldStreamer>();
            s.BeginOnStart = false;
            s.Player = player;
            // Bolge 2'nin basindan (600 m) akar; ForceZone YOK: set-piece butcesi (140 m) bolge basina yenilenir, gercek kosudaki gibi.
            s.StartMeters = ZoneRules.ZoneMeters;
            s.WagonsEnabled = wagons;
            s.FeedGround = feed;
            s.Begin(seed);
            return s;
        }

        private struct DeckKey : System.IComparable<DeckKey>
        {
            public int Lane;
            public float Z0, Z1;
            public int CompareTo(DeckKey o)
            {
                int c = Z0.CompareTo(o.Z0);
                return c != 0 ? c : Lane.CompareTo(o.Lane);
            }
        }

        private static List<DeckKey> ExpectedDecks(WorldStreamer s)
        {
            var list = new List<DeckKey>();
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                for (int i = 0; i < c.Meta.Decks.Count; i++)
                {
                    Deck d = c.Meta.Decks[i];
                    list.Add(new DeckKey { Lane = d.Lane, Z0 = c.StartZ + d.ZStart, Z1 = c.StartZ + d.ZEnd });
                }
            list.Sort();
            return list;
        }

        private static List<DeckKey> GroundDecks(WorldStreamer s)
        {
            var list = new List<DeckKey>();
            for (int i = 0; i < s.Ground.Decks.Count; i++)
            {
                Deck d = s.Ground.Decks[i];
                list.Add(new DeckKey { Lane = d.Lane, Z0 = d.ZStart, Z1 = d.ZEnd });
            }
            list.Sort();
            return list;
        }

        private static string Describe(List<DeckKey> l)
        {
            var sb = new System.Text.StringBuilder();
            foreach (DeckKey k in l) sb.Append("[L" + k.Lane + " " + k.Z0.ToString("0.0") + ".." + k.Z1.ToString("0.0") + "] ");
            return sb.ToString();
        }

        private static IEnumerable<GameObject> ActiveWagons(WorldStreamer s)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                    if (go.GetComponent<ObstacleInfo>().Kind == ObstacleKind.Wagon) yield return go;
        }

        private static void Advance(Transform player, float dz)
        {
            player.position += new Vector3(0f, 0f, dz);
        }

        // ---------------------------------------------------------------- Ground eslesmesi

        [UnityTest, Timeout(300000)]
        public IEnumerator Ground_MatchesActiveChunks_EveryFrame_AndRecycledDecksLeave()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeStreamer(player, Seed, true);
            Assert.AreEqual(0, s.Ground.Decks.Count, "baslangicta giris parcasi: guverte yok");
            int meshesAtStart = WagonFactory.CachedMeshCount; // Begin (ObstacleFactory.Warm) kalip vagonlarini onceden kurdu
            var seen = new HashSet<float>();
            var retired = new List<DeckKey>();
            var prev = new List<DeckKey>();
            int maxDecks = 0, frames = 0, wagonObjectsChecked = 0;
            for (int f = 0; f < 420; f++)
            {
                Advance(player, 9f);
                yield return null;
                frames++;
                List<DeckKey> expected = ExpectedDecks(s);
                List<DeckKey> got = GroundDecks(s);
                Assert.AreEqual(expected.Count, got.Count, "kare " + f + ": Ground guverteleri etkin parcalarla ayni sayida.\nbeklenen " + Describe(expected) + "\nground " + Describe(got));
                for (int i = 0; i < expected.Count; i++)
                {
                    Assert.AreEqual(expected[i].Lane, got[i].Lane, "kare " + f);
                    Assert.AreEqual(expected[i].Z0, got[i].Z0, 1e-3f, "kare " + f);
                    Assert.AreEqual(expected[i].Z1, got[i].Z1, 1e-3f, "kare " + f);
                    seen.Add(expected[i].Z0);
                }
                foreach (DeckKey k in prev)
                    if (!expected.Exists(e => Mathf.Approximately(e.Z0, k.Z0) && e.Lane == k.Lane) && !retired.Exists(r => Mathf.Approximately(r.Z0, k.Z0)))
                        retired.Add(k);
                prev = expected;
                maxDecks = Mathf.Max(maxDecks, got.Count);

                // Gercek vagon nesneleri: konum = guverte basi, mesh = paylasilan mesh, yukseklik ayni.
                foreach (GameObject go in ActiveWagons(s))
                {
                    ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                    float len = info.ZEnd - info.ZStart;
                    Assert.AreEqual(info.ZStart, go.transform.position.z, 1e-3f, "vagon nesnesi guverte basinda");
                    Assert.AreEqual(WorldLayout.LaneX(info.Lane), go.transform.position.x, 1e-3f);
                    Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreSame(WagonFactory.GetMesh(info.Biome, len, info.Flags), mesh, "paylasilan mesh");
                    Assert.AreEqual(len, mesh.bounds.max.z, 0.01f);
                    float x = WorldLayout.LaneX(info.Lane);
                    for (float dz = 0.5f; dz < len - 0.4f; dz += 1.5f)
                        Assert.AreEqual(s.Ground.HeightAt(x, info.ZStart + dz), TopHeightAt(mesh, 0f, dz), 0.03f,
                            "mesh yuzeyi = GroundField.HeightAt (dz " + dz + ")");
                    wagonObjectsChecked++;
                }
            }
            TestContext.WriteLine("[WAGON-WORLD] " + frames + " kare, " + seen.Count + " farkli guverte goruldu, " + retired.Count
                + " guverte geri donustu, en cok " + maxDecks + " eszamanli guverte, " + wagonObjectsChecked + " vagon nesnesi dogrulandi");
            Assert.AreEqual(meshesAtStart, WagonFactory.CachedMeshCount, "kosu boyunca yeni vagon mesh'i kurulmadi (onbellek Warm'dan sabit)");
            Assert.GreaterOrEqual(seen.Count, 3, "olcum suresince en az 3 vagon parcasi akti");
            Assert.GreaterOrEqual(retired.Count, 2, "parca geri donusunde eski guverteler Ground'dan cikti");
            Assert.LessOrEqual(maxDecks, s.ActiveChunks.Count, "Ground yalniz aktif parcalarla sinirli");
            Assert.Greater(wagonObjectsChecked, 0);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HeightAt_OnWorldZ_RampDeckEndAndNeighbours()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeStreamer(player, Seed, true);
            GameObject target = null;
            for (int f = 0; f < 400 && target == null; f++)
            {
                Advance(player, 9f);
                yield return null;
                foreach (GameObject go in ActiveWagons(s))
                {
                    ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                    if (i.ZEnd - i.ZStart >= 20f) { target = go; break; }
                }
            }
            Assert.IsNotNull(target, "en az 20 m'lik vagon (ogretici) akti");
            ObstacleInfo info = target.GetComponent<ObstacleInfo>();
            float x = WorldLayout.LaneX(info.Lane);
            float z0 = info.ZStart, z1 = info.ZEnd;
            Assert.AreEqual(0f, s.Ground.HeightAt(x, z0 - 0.5f), 1e-4f, "rampa oncesi yer");
            Assert.AreEqual(0f, s.Ground.HeightAt(x, z0), 1e-3f, "rampa dibi");
            Assert.AreEqual(1.25f, s.Ground.HeightAt(x, z0 + 3f), 1e-3f, "rampa ortasi 1,25 m");
            Assert.AreEqual(PassabilityTuning.DeckTopY, s.Ground.HeightAt(x, z0 + 6f), 1e-3f, "rampa tepesi");
            Assert.AreEqual(PassabilityTuning.DeckTopY, s.Ground.HeightAt(x, 0.5f * (z0 + z1)), 1e-3f, "guverte 2,5 m");
            Assert.AreEqual(PassabilityTuning.DeckTopY, s.Ground.HeightAt(x + 1.6f, 0.5f * (z0 + z1)), 1e-3f, "govde kenari icinde");
            Assert.AreEqual(0f, s.Ground.HeightAt(x + 1.8f, 0.5f * (z0 + z1)), 1e-4f, "govde disi");
            Assert.AreEqual(0f, s.Ground.HeightAt(x + 4f, 0.5f * (z0 + z1)), 1e-4f, "komsu serit");
            Assert.AreEqual(0f, s.Ground.HeightAt(x - 4f, 0.5f * (z0 + z1)), 1e-4f, "komsu serit");
            Assert.AreEqual(0f, s.Ground.HeightAt(x, z1 + 0.5f), 1e-4f, "uctan sonra yer");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Begin_ResetsGround_SameInstance()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeStreamer(player, Seed, true);
            GroundField g = s.Ground;
            for (int f = 0; f < 200; f++) { Advance(player, 9f); yield return null; }
            player.position = new Vector3(0f, 0f, 4f);
            s.Begin(Seed + 1);
            Assert.AreSame(g, s.Ground, "tuketici ayni nesneyi tutar");
            Assert.AreEqual(ExpectedDecks(s).Count, g.Decks.Count);
            foreach (DeckKey k in GroundDecks(s)) Assert.Less(k.Z0, 400f, "eski kosunun guverteleri kalmadi (yeni dunya baslangic yakininda)");
            yield return null;
        }

        // ---------------------------------------------------------------- ClearObstaclesInRange

        [UnityTest, Timeout(300000)]
        public IEnumerator ClearObstaclesInRange_DoesNotClearWagon_ButClearsOtherHazardsInRange()
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeStreamer(player, Seed, true);
            int meshesAtStart = WagonFactory.CachedMeshCount;
            // Vagonla ayni parcada baska engel olan (ClimbOrDodge: Low + High) bir parca akana dek.
            GameObject wagon = null;
            int neighbours = 0;
            for (int f = 0; f < 600 && wagon == null; f++)
            {
                Advance(player, 9f);
                yield return null;
                foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                {
                    GameObject w = null;
                    int others = 0;
                    foreach (GameObject go in c.Obstacles)
                    {
                        if (go.GetComponent<ObstacleInfo>().Kind == ObstacleKind.Wagon) w = go; else others++;
                    }
                    if (w != null && others > 0) { wagon = w; neighbours = others; break; }
                }
            }
            Assert.IsNotNull(wagon, "vagonlu ve komsu engelli (ClimbOrDodge) parca akti (aksi halde test bos kalir)");
            ObstacleInfo info = wagon.GetComponent<ObstacleInfo>();
            Assert.AreEqual(17f, info.ZEnd - info.ZStart, 1e-3f, "ClimbOrDodge vagonu (17 m: ogretici disi uzunluk)");
            Assert.AreEqual(meshesAtStart, WagonFactory.CachedMeshCount, "17 m'lik vagon mesh'i de kosu icinde kurulmadi (Warm kapsiyor)");
            Assert.IsTrue(wagon.activeInHierarchy);
            float from = info.ZStart - 10f, to = info.ZEnd + 10f;
            int expected = 0, wagonsInRange = 0;
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                {
                    ObstacleInfo i = go.GetComponent<ObstacleInfo>();
                    if (i.ZEnd < from || i.ZStart > to) continue;
                    if (i.Kind == ObstacleKind.Wagon) wagonsInRange++; else expected++;
                }
            Assert.GreaterOrEqual(neighbours, 1);
            Assert.GreaterOrEqual(expected, neighbours, "aralikta vagonun komsu engelleri var");
            int cleared = 0;
            s.ClearObstaclesInRange(from, to, p => cleared++);
            Assert.AreEqual(expected, cleared, "pozitif kontrol: aralikteki vagon disi engellerin hepsi temizlendi (" + wagonsInRange + " vagon aralikta, dokunulmadi)");
            Assert.IsTrue(wagon.activeInHierarchy, "vagon kirintiya donmez, havuza gitmez");
            bool listed = false;
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks) if (c.Obstacles.Contains(wagon)) listed = true;
            Assert.IsTrue(listed, "vagon hala etkin parca listesinde");
            Assert.Greater(s.Ground.Decks.Count, 0, "guverte yerinde");
        }

        // ---------------------------------------------------------------- regresyon: vagonlar kapaliyken

        [UnityTest, Timeout(300000)]
        public IEnumerator WagonsDisabled_WorldHasNoWagonsNoDecks_AndStreamIsUnchangedByGroundFeed()
        {
            Transform player = MakePlayer();
            WorldStreamer off = MakeStreamer(player, Seed, false);
            WorldStreamer offNoFeed = MakeStreamer(player, Seed, false, false);
            WorldStreamer on = MakeStreamer(player, Seed, true);
            Assert.IsFalse(WagonsDefault(), "varsayilan kapali");
            int wagonChunksOn = 0;
            for (int f = 0; f < 420; f++)
            {
                Advance(player, 9f);
                yield return null;
                Assert.AreEqual(0, off.Ground.Decks.Count, "kare " + f + ": kapaliyken guverte yok");
                CollectIds(off, out string idsOff, out int wagonsOff);
                CollectIds(offNoFeed, out string idsNoFeed, out _);
                Assert.AreEqual(0, wagonsOff, "kapaliyken vagon engeli yok");
                Assert.AreEqual(idsOff, idsNoFeed, "kare " + f + ": Ground beslemesi akisi degistirmez");
                CollectIds(on, out _, out int wagonsOn);
                if (wagonsOn > 0) wagonChunksOn++;
            }
            Assert.Greater(wagonChunksOn, 0, "pozitif kontrol: acikken ayni tohumda vagon cikiyor");
            foreach (ObstacleInfo i in Object.FindObjectsByType<ObstacleInfo>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (i.Kind != ObstacleKind.Wagon) continue;
                Assert.IsTrue(i.transform.IsChildOf(on.transform), "etkin vagon yalniz acik dunyada");
            }
        }

        private bool WagonsDefault()
        {
            GameObject go = new GameObject("WagonDefaultProbe");
            _spawned.Add(go);
            go.SetActive(false); // Start/Begin calismasin
            return go.AddComponent<WorldStreamer>().WagonsEnabled;
        }

        private static void CollectIds(WorldStreamer s, out string ids, out int wagons)
        {
            var sb = new System.Text.StringBuilder();
            wagons = 0;
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
            {
                sb.Append(c.Meta.Id).Append('@').Append(c.StartZ.ToString("0.0")).Append(';');
                for (int i = 0; i < c.Meta.Obstacles.Count; i++) if (c.Meta.Obstacles[i].Kind == ObstacleKind.Wagon) wagons++;
            }
            ids = sb.ToString();
        }

        // ---------------------------------------------------------------- GC

        private sealed class GcRun
        {
            public long Total;
            public double Mean;
            public long Median;
            public int Frames;
            public int WagonChunks;
            public int Syncs;
        }

        private IEnumerator Stream(bool feed, bool control, GcRun result)
        {
            Transform player = MakePlayer();
            WorldStreamer s = MakeStreamer(player, Seed, true, feed);
            const int Warm = 40, N = 900;
            for (int i = 0; i < Warm; i++) { Advance(player, 12f); yield return null; }
            var gcs = new long[N];
            int prevDecks = s.Ground.Decks.Count;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 10; i++) yield return null;
                for (int i = 0; i < N; i++)
                {
                    Advance(player, 12f); // ~1 parca/kare: cok sayida parca dogumu ve geri donusu (vagonlu ve vagonsuz)
                    if (control) Sink = new byte[64];
                    yield return null;
                    gcs[i] = rec.LastValue;
                    int decks = s.Ground.Decks.Count;
                    if (decks > 0) result.WagonChunks++;
                    if (decks < prevDecks) result.Syncs++;
                    prevDecks = decks;
                }
            }
            long total = 0;
            foreach (long g in gcs) total += g;
            var sorted = (long[])gcs.Clone();
            System.Array.Sort(sorted);
            result.Total = total;
            result.Mean = total / (double)N;
            result.Median = sorted[N / 2];
            result.Frames = N;
            Object.Destroy(s.gameObject);
            Object.Destroy(player.gameObject);
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator GroundFeed_AllocatesNothingPerFrame_AB_WithPositiveControl()
        {
            var warm = new GcRun();
            var fed = new GcRun();
            var unfed = new GcRun();
            var fed2 = new GcRun();
            var control = new GcRun();
            yield return Stream(true, false, warm); // isinma: ilk calismanin tek seferlik onbellek/JIT tahsisleri olcume girmesin
            yield return Stream(false, false, unfed);
            yield return Stream(true, false, fed);
            yield return Stream(true, false, fed2);
            yield return Stream(true, true, control);
            double noise = System.Math.Abs(fed.Total - fed2.Total);
            double feedCost = fed.Total - unfed.Total;
            TestContext.WriteLine("[GCWAGON] beslemeli " + fed.Total + " B (medyan " + fed.Median + ", ort " + fed.Mean.ToString("0.0") + "), beslemesiz " + unfed.Total
                + " B (medyan " + unfed.Median + "), ikinci beslemeli " + fed2.Total + " B, kontrol " + control.Total + " B; vagonlu kare " + fed.WagonChunks + ", guverte geri donusu " + fed.Syncs
                + "; besleme maliyeti " + feedCost + " B, olcum gurultusu (ayni ayarda iki kosu) " + noise + " B");
            Assert.GreaterOrEqual(fed.WagonChunks, 30, "olcum suresince vagonlar ekranda (yol olculdu)");
            Assert.GreaterOrEqual(fed.Syncs, 3, "olcum suresince en az 3 kez guverte parcasi geri verildi (SyncGround yolu olculdu)");
            // Pozitif kontrol: kare basina bilerek 64 B (+ dizi basligi) tahsis sayaca yansir.
            Assert.GreaterOrEqual(control.Total - fed.Total, 0.9 * 64 * fed.Frames, "kontrol: sayac kare basina 64 B tahsisi gorur");
            // Karar: Ground beslemesi (AddChunk/SyncGround) tahsis yapmaz: besleme maliyeti olcum gurultusunun ustunde en cok 256 B
            // (900 karede; sayac ayni tohum ve ayni yolda belirleyici: ikinci beslemeli kosu birinciyle ayni).
            Assert.LessOrEqual(feedCost, noise + 256.0, "Ground beslemesi tahsis yapmamali (besleme maliyeti " + feedCost + " B, gurultu " + noise + " B)");
            Assert.LessOrEqual(fed.Median, unfed.Median + 8, "medyan kare tahsisi beslemeyle artmaz");
        }

        // ---------------------------------------------------------------- yardimci (EditMode testiyle ayni)

        private static float TopHeightAt(Mesh m, float x, float z)
        {
            Vector3[] v = m.vertices;
            int[] t = m.triangles;
            float best = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 fn = Vector3.Cross(b - a, c - a);
                if (Mathf.Abs(fn.normalized.y) < 0.2f) continue;
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                float l3 = 1f - l1 - l2;
                const float e = -1e-4f;
                if (l1 < e || l2 < e || l3 < e) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y > best) best = y;
            }
            return best;
        }
    }
}
