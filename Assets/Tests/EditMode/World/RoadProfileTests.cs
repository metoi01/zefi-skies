using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Dunya cesitliligi: biyom yol profilleri. Yuzey y = 0 ve +-6 m, kesit basina &lt;= 600 kose / 19 m, yalniz izinli
    /// renkler, desen periyotlari (dama 2, tahta 1,2, direk 6, oluk 3, civi 2, fener 12 m) MESH'ten olculur (profil
    /// sabitlerinden degil), ardisik parcalarda desen kesintisiz akar.
    /// </summary>
    public class RoadProfileTests
    {
        private const float L = 19f;

        [TearDown]
        public void TearDown()
        {
            RoadProfiles.Release();
        }

        // ---------------------------------------------------------------- yardimcilar

        private sealed class MeshData
        {
            public Mesh Mesh;
            public Vector3[] V;
            public Vector3[] N;
            public Vector2[] Uv;
            public Color32[] C;
            public int[] T;
            public float Start;
            public float Length;
        }

        private static MeshData Data(Mesh m, float start, float length)
        {
            return new MeshData { Mesh = m, V = m.vertices, N = m.normals, Uv = m.uv, C = m.colors32, T = m.triangles, Start = start, Length = length };
        }

        private static MeshData BuildOne(RoadProfile p, float start, float length = L)
        {
            Mesh m = RoadMeshBuilder.Build(p, length, RoadProfiles.PhaseCm(p, start) / 100f, ThemeData.At(p.Biome));
            return Data(m, start, length);
        }

        // Ardisik parca zinciri: parca k, dunya z'si k * 19'da baslar (WorldStreamer ile ayni).
        private static List<MeshData> Chain(RoadProfile p, int count)
        {
            List<MeshData> list = new List<MeshData>();
            for (int k = 0; k < count; k++) list.Add(BuildOne(p, k * L));
            return list;
        }

        private static void Destroy(IEnumerable<MeshData> list)
        {
            foreach (MeshData d in list) Object.DestroyImmediate(d.Mesh);
        }

        private static bool Same(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }

        private static RoadPart PartOf(MeshData d, int i)
        {
            return (RoadPart)(int)d.Uv[i].y;
        }

        // (x, z) noktasinin ustundeki yukari bakan en yuksek yuzun rengi.
        private static bool TopColor(MeshData d, float x, float z, out Color32 color, out float height)
        {
            color = default(Color32);
            height = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < d.T.Length; i += 3)
            {
                Vector3 a = d.V[d.T[i]], b = d.V[d.T[i + 1]], c = d.V[d.T[i + 2]];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 1e-12f || cross.normalized.y < 0.5f) continue;
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(den) < 1e-9f) continue;
                float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
                float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
                float w2 = 1f - w0 - w1;
                const float e = -1e-5f;
                if (w0 < e || w1 < e || w2 < e) continue;
                float y = w0 * a.y + w1 * b.y + w2 * c.y;
                if (y > height)
                {
                    height = y;
                    color = d.C[d.T[i]];
                    found = true;
                }
            }
            return found;
        }

        private struct Run
        {
            public Color32 Color;
            public float Z0;
            public float Z1;
            public float Length { get { return Z1 - Z0; } }
        }

        // Zincir boyunca x'teki renk dilimleri (dunya z). Sinirlar tum kose z'lerinden; esit renkli komsu aralik birlesir.
        private static List<Run> RunsAlongZ(List<MeshData> chain, float x)
        {
            SortedSet<float> zs = new SortedSet<float>();
            foreach (MeshData d in chain)
                foreach (Vector3 v in d.V) zs.Add(Mathf.Round((v.z + d.Start) * 1000f) / 1000f);
            List<float> zl = new List<float>(zs);
            List<Run> runs = new List<Run>();
            for (int i = 0; i + 1 < zl.Count; i++)
            {
                float mid = 0.5f * (zl[i] + zl[i + 1]);
                MeshData d = null;
                foreach (MeshData cand in chain)
                    if (mid >= cand.Start && mid < cand.Start + cand.Length) { d = cand; break; }
                if (d == null) continue;
                Color32 col;
                float h;
                if (!TopColor(d, x, mid - d.Start, out col, out h)) continue;
                if (runs.Count > 0 && Same(runs[runs.Count - 1].Color, col) && Mathf.Abs(runs[runs.Count - 1].Z1 - zl[i]) < 1e-3f)
                {
                    Run r = runs[runs.Count - 1];
                    r.Z1 = zl[i + 1];
                    runs[runs.Count - 1] = r;
                }
                else runs.Add(new Run { Color = col, Z0 = zl[i], Z1 = zl[i + 1] });
            }
            return runs;
        }

        private static List<Run> RunsAlongX(MeshData d, float z, float step)
        {
            List<Run> runs = new List<Run>();
            for (float x = -6f + step * 0.5f; x < 6f; x += step)
            {
                Color32 col;
                float h;
                if (!TopColor(d, x, z, out col, out h)) continue;
                if (runs.Count > 0 && Same(runs[runs.Count - 1].Color, col))
                {
                    Run r = runs[runs.Count - 1];
                    r.Z1 = x + step * 0.5f;
                    runs[runs.Count - 1] = r;
                }
                else runs.Add(new Run { Color = col, Z0 = x - step * 0.5f, Z1 = x + step * 0.5f });
            }
            return runs;
        }

        private static void AssertEvenRuns(List<Run> runs, float expected, float tol, string what)
        {
            Assert.GreaterOrEqual(runs.Count, 12, what + ": en az 12 dilim");
            for (int i = 1; i < runs.Count - 1; i++) // ilk ve son dilim zincir ucunda kesik olabilir
                Assert.AreEqual(expected, runs[i].Length, tol, what + ": dilim " + i + " @" + runs[i].Z0);
        }

        // Prop kose listesi: normal ve y suzgeci; x isaretine gore.
        private static List<Vector3> TopFaceCenters(MeshData d, float y, float xSign, out float width)
        {
            List<Vector3> pts = new List<Vector3>();
            width = 0f;
            List<Vector3> quad = new List<Vector3>();
            for (int i = 0; i < d.V.Length; i++)
            {
                if (PartOf(d, i) != RoadPart.Prop) continue;
                if (Mathf.Abs(d.V[i].y - y) > 1e-4f || d.N[i].y < 0.99f) continue;
                if (d.V[i].x * xSign < 0f) continue;
                quad.Add(d.V[i]);
                if (quad.Count == 4)
                {
                    Vector3 c = (quad[0] + quad[1] + quad[2] + quad[3]) * 0.25f;
                    float zmin = Mathf.Min(Mathf.Min(quad[0].z, quad[1].z), Mathf.Min(quad[2].z, quad[3].z));
                    float zmax = Mathf.Max(Mathf.Max(quad[0].z, quad[1].z), Mathf.Max(quad[2].z, quad[3].z));
                    width = zmax - zmin;
                    pts.Add(c);
                    quad.Clear();
                }
            }
            return pts;
        }

        private static List<float> WorldZ(List<MeshData> chain, System.Func<MeshData, List<float>> pick)
        {
            List<float> all = new List<float>();
            foreach (MeshData d in chain)
                foreach (float z in pick(d)) all.Add(z + d.Start);
            all.Sort();
            return all;
        }

        private static void AssertSpacing(List<float> zs, float expected, float tol, int minCount, string what)
        {
            Assert.GreaterOrEqual(zs.Count, minCount, what + ": adet");
            for (int i = 1; i < zs.Count; i++)
                Assert.AreEqual(expected, zs[i] - zs[i - 1], tol, what + ": aralik " + i + " (z " + zs[i - 1] + " -> " + zs[i] + ")");
        }

        // ---------------------------------------------------------------- 1. yuzey y = 0, +-6 m

        [Test]
        public void Surface_IsFlatAtY0_SpansExactlyPlusMinus6_AndFacesUp_InEveryProfileAndPhase()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                RoadProfile p = RoadProfiles.For(b);
                for (int k = 0; k < 12; k++)
                {
                    MeshData d = BuildOne(p, k * L);
                    try
                    {
                        float minX = float.MaxValue, maxX = float.MinValue;
                        int surfaceVerts = 0;
                        for (int i = 0; i < d.V.Length; i++)
                        {
                            if (PartOf(d, i) != RoadPart.Surface) continue;
                            surfaceVerts++;
                            Assert.AreEqual(0f, d.V[i].y, 1e-6f, p.Name + " k" + k + ": yuzey kosesi y = 0");
                            minX = Mathf.Min(minX, d.V[i].x);
                            maxX = Mathf.Max(maxX, d.V[i].x);
                            Assert.AreEqual(1f, d.N[i].y, 1e-4f, p.Name + ": yuzey normali yukari");
                        }
                        Assert.Greater(surfaceVerts, 0, p.Name);
                        Assert.AreEqual(-6f, minX, 1e-4f, p.Name + ": sol kenar -6");
                        Assert.AreEqual(6f, maxX, 1e-4f, p.Name + ": sag kenar +6");

                        // Yuzey ucgenleri 12 x 19 m'yi bosluksuz ve ust uste binmeden kaplar; hepsi yukari bakar (on yuz).
                        double area = 0;
                        for (int i = 0; i < d.T.Length; i += 3)
                        {
                            if (PartOf(d, d.T[i]) != RoadPart.Surface) continue;
                            Vector3 c = Vector3.Cross(d.V[d.T[i + 1]] - d.V[d.T[i]], d.V[d.T[i + 2]] - d.V[d.T[i]]);
                            Assert.Greater(c.y, 0f, p.Name + ": yuzey ucgeni yukari bakmali");
                            area += c.magnitude * 0.5;
                        }
                        Assert.AreEqual(12.0 * L, area, 0.01, p.Name + " k" + k + ": yuzey alani 12 x 19");
                    }
                    finally { Object.DestroyImmediate(d.Mesh); }
                }
            }
        }

        [Test]
        public void Triangles_FaceTheirVertexNormals_InEveryProfile()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                RoadProfile p = RoadProfiles.For(b);
                for (int k = 0; k < 3; k++)
                {
                    MeshData d = BuildOne(p, k * L);
                    try
                    {
                        for (int i = 0; i < d.T.Length; i += 3)
                        {
                            Vector3 cross = Vector3.Cross(d.V[d.T[i + 1]] - d.V[d.T[i]], d.V[d.T[i + 2]] - d.V[d.T[i]]);
                            if (cross.sqrMagnitude < 1e-12f) continue;
                            Vector3 n = d.N[d.T[i]] + d.N[d.T[i + 1]] + d.N[d.T[i + 2]];
                            Assert.Greater(Vector3.Dot(cross, n), 0f, p.Name + ": ucgen " + i / 3 + " normale ters");
                        }
                    }
                    finally { Object.DestroyImmediate(d.Mesh); }
                }
            }
        }

        // ---------------------------------------------------------------- 2. kose butcesi

        [Test]
        public void VertexBudget_AtMost600PerNineteenMeters_InEveryProfileAndPhase()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                RoadProfile p = RoadProfiles.For(b);
                int worst = 0;
                for (int k = 0; k < 24; k++)
                {
                    foreach (float len in new[] { 19f, 38f, 57f })
                    {
                        MeshData d = BuildOne(p, k * L, len);
                        int n = d.V.Length;
                        if (len == 19f) worst = Mathf.Max(worst, n);
                        Assert.LessOrEqual(n, 600 * (int)(len / 19f), p.Name + " k" + k + " len " + len + ": " + n + " kose");
                        Assert.LessOrEqual(d.Mesh.vertexCount, 65535, "16 bit indeks");
                        Object.DestroyImmediate(d.Mesh);
                    }
                }
                TestContext.WriteLine("[ROADBUDGET] " + p.Name + " en kotu faz (19 m): " + worst + " kose");
            }
        }

        // ---------------------------------------------------------------- 3. renkler

        [Test]
        public void Colors_AreOnlyThemeDataFields_PlusMinus8Percent_AndCoinLight()
        {
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                RoadProfile p = RoadProfiles.For(b);
                for (int theme = 0; theme < ThemeData.Count; theme++)
                {
                    ThemeData t = ThemeData.At(theme);
                    List<Color32> allowed = RoadPalette.Allowed(t);
                    Mesh m = RoadMeshBuilder.Build(p, L, 0f, t);
                    try
                    {
                        foreach (Color32 c in m.colors32)
                        {
                            bool ok = false;
                            foreach (Color32 a in allowed) ok |= Same(a, c);
                            Assert.IsTrue(ok, p.Name + " tema " + theme + ": izinsiz renk " + c.r + "," + c.g + "," + c.b);
                        }
                    }
                    finally { Object.DestroyImmediate(m); }
                }
            }
        }

        [Test]
        public void Palette_DerivedTonesAreExactlyPlusMinus8Percent()
        {
            ThemeData t = ThemeData.At(2);
            Color32 dark = RoadPalette.Resolve(RoadSlot.PinkDark, t);
            Assert.AreEqual(Mathf.RoundToInt(t.RoadPink.r * 0.92f), dark.r);
            Assert.AreEqual(Mathf.RoundToInt(t.RoadPink.g * 0.92f), dark.g);
            Assert.AreEqual(Mathf.RoundToInt(t.RoadPink.b * 0.92f), dark.b);
            Assert.IsTrue(Same(Palette.CoinLight, RoadPalette.Resolve(RoadSlot.Lantern, t)));
            Assert.IsTrue(Same(t.CloudShade, RoadPalette.Resolve(RoadSlot.Shade, t)));
        }

        // ---------------------------------------------------------------- 4. desen periyotlari (olculur)

        [Test]
        public void MintTerrace_Checker_Is2MeterCells_PhaseShiftedPerLane_AcrossChunkSeams()
        {
            List<MeshData> chain = Chain(RoadProfiles.MintTerrace, 8);
            try
            {
                ThemeData t = ThemeData.At(1);
                List<Run> center = RunsAlongZ(chain, 0f);
                AssertEvenRuns(center, 2f, 0.002f, "dama merkez serit");
                for (int i = 1; i < center.Count - 1; i++)
                {
                    Color32 expected = (i % 2 == 0) == Same(center[0].Color, t.RoadPink) ? t.RoadPink : t.RoadCream;
                    Assert.IsTrue(Same(expected, center[i].Color), "dama renkleri sirayla degisir: dilim " + i);
                }

                // Faz kaymasi: ayni z'de yan serit merkezin tersi (iki renk: RoadPink / RoadCream).
                List<Run> side = RunsAlongZ(chain, 4f);
                for (float z = 5.3f; z < 140f; z += 2f)
                {
                    Color32 a = ColorAt(center, z), b = ColorAt(side, z);
                    Assert.IsFalse(Same(a, b), "z " + z + ": serit basina faz kaymasi");
                    Assert.IsTrue((Same(a, t.RoadPink) && Same(b, t.RoadCream)) || (Same(a, t.RoadCream) && Same(b, t.RoadPink)), "yalniz iki renk");
                }

                // Bordur kapaklari: GEOMETRIK dalga. Tepe (x = 6,25) kose yuksekligi 0,3 + 0,3; tepe ornekleri 0,5 m aralikli
                // ciftler (plato 0,5 m), plato baslangiclari 1,5 m aralikli; renk RoadCream; parca dikislerinde kesintisiz.
                List<float> crest = new List<float>();
                foreach (MeshData d in chain)
                    for (int i = 0; i < d.V.Length; i++)
                    {
                        if (PartOf(d, i) != RoadPart.Prop || Mathf.Abs(d.V[i].x - 6.25f) > 1e-4f) continue;
                        Assert.IsTrue(Same(t.RoadCream, d.C[i]), "kapak RoadCream");
                        if (Mathf.Abs(d.V[i].y - 0.6f) < 1e-4f && d.V[i].z > 1e-3f && d.V[i].z < d.Length - 1e-3f) crest.Add(d.V[i].z + d.Start);
                    }
                crest.Sort();
                List<float> uniq = new List<float>();
                foreach (float z in crest) if (uniq.Count == 0 || z - uniq[uniq.Count - 1] > 1e-3f) uniq.Add(z);
                Assert.GreaterOrEqual(uniq.Count, 80, "tepe ornekleri");
                for (int i = 1; i < uniq.Count; i++)
                    Assert.AreEqual((i % 2 == 1) ? 0.5f : 1.0f, uniq[i] - uniq[i - 1], 0.002f, "plato 0,5 m, vadi 1,0 m: " + uniq[i - 1]);
                List<float> starts = new List<float>();
                for (int i = 0; i < uniq.Count; i += 2) starts.Add(uniq[i]);
                AssertSpacing(starts, 1.5f, 0.002f, 40, "kapak periyodu 1,5 m");
                float maxCap = float.MinValue;
                foreach (MeshData d in chain)
                    for (int i = 0; i < d.V.Length; i++) if (PartOf(d, i) == RoadPart.Prop) maxCap = Mathf.Max(maxCap, d.V[i].y);
                Assert.AreEqual(0.6f, maxCap, 1e-4f, "kapak bordurun 0,3 m ustune cikar");
            }
            finally { Destroy(chain); }
        }

        private static Color32 ColorAt(List<Run> runs, float z)
        {
            foreach (Run r in runs) if (z >= r.Z0 && z < r.Z1) return r.Color;
            Assert.Fail("z " + z + " dilimlerde yok");
            return default(Color32);
        }

        [Test]
        public void SunsetPlanks_Planks1p2Period_Seams0p12_PostsEvery6m_RopeFiveSagPoints()
        {
            List<MeshData> chain = Chain(RoadProfiles.SunsetPlanks, 8);
            try
            {
                ThemeData t = ThemeData.At(2);
                List<Run> runs = RunsAlongZ(chain, 0f);
                List<float> seamStarts = new List<float>();
                for (int i = 1; i < runs.Count - 1; i++)
                {
                    if (!Same(runs[i].Color, t.RoadEdge)) continue;
                    Assert.AreEqual(0.12f, runs[i].Length, 0.002f, "derz 0,12 m");
                    seamStarts.Add(runs[i].Z0);
                }
                AssertSpacing(seamStarts, 1.2f, 0.002f, 100, "tahta periyodu (derz baslangiclari)");

                // Tahta renkleri: RoadPink <-> %8 koyu, her tahtada ters.
                int pinkDark = 0, pink = 0;
                for (int i = 1; i < runs.Count - 1; i++)
                {
                    if (Same(runs[i].Color, t.RoadEdge)) continue;
                    Assert.AreEqual(1.08f, runs[i].Length, 0.002f, "tahta 1,08 m");
                    if (Same(runs[i].Color, t.RoadPink)) pink++;
                    else if (Same(runs[i].Color, RoadPalette.Resolve(RoadSlot.PinkDark, t))) pinkDark++;
                    else Assert.Fail("tahta rengi RoadPink ya da %8 koyusu olmali");
                }
                Assert.AreEqual(pink, pinkDark, 1, "tahtalar sirayla acik/koyu");

                // Direkler: 6 m, 0,25 kare, 1,1 m (ust yuz y = 1,1).
                float width;
                List<float> posts = new List<float>();
                foreach (MeshData d in chain)
                    foreach (Vector3 c in TopFaceCenters(d, 1.1f, +1f, out width))
                    {
                        Assert.AreEqual(0.25f, width, 1e-3f, "direk 0,25 kare");
                        posts.Add(c.z + d.Start);
                    }
                posts.Sort();
                AssertSpacing(posts, 6f, 0.002f, 20, "direk araligi");

                // Ip: iki direk arasi 5 noktali kavis, uclar 0,95, orta 0,6; sol ve sag ayni.
                float c0 = posts[8];
                List<Vector2> rope = RopeTop(chain, +1f);
                Assert.AreEqual(0.95f, RopeY(rope, c0), 0.003f, "ip direkte 0,95");
                Assert.AreEqual(0.6f, RopeY(rope, c0 + 3f), 0.003f, "ip ortada sarkar: 0,6");
                Assert.AreEqual(0.6875f, RopeY(rope, c0 + 1.5f), 0.003f, "ip 2. nokta");
                Assert.AreEqual(0.6875f, RopeY(rope, c0 + 4.5f), 0.003f, "ip 4. nokta");
                Assert.AreEqual(0.95f, RopeY(rope, c0 + 6f), 0.003f, "ip sonraki direkte");
                int pts = 0;
                foreach (Vector2 p in rope) if (p.x > c0 + 0.01f && p.x < c0 + 5.99f) pts++;
                Assert.AreEqual(3, pts, "iki direk arasinda 3 ara nokta (toplam 5 nokta)");
                List<Vector2> left = RopeTop(chain, -1f);
                Assert.AreEqual(rope.Count, left.Count, "sol ip sag ip ile ayni");
            }
            finally { Destroy(chain); }
        }

        // Ip ustu noktalari (dunya z, y): |x| = 6,06, normal.x yolun icine, ust kose; ayni z tek nokta.
        private static List<Vector2> RopeTop(List<MeshData> chain, float side)
        {
            SortedDictionary<int, Vector2> byZ = new SortedDictionary<int, Vector2>();
            foreach (MeshData d in chain)
            {
                for (int i = 0; i < d.V.Length; i++)
                {
                    if (PartOf(d, i) != RoadPart.Prop) continue;
                    if (Mathf.Abs(Mathf.Abs(d.V[i].x) - 6.06f) > 1e-4f || d.V[i].x * side < 0f) continue;
                    if (Mathf.Abs(d.N[i].x) < 0.99f) continue;
                    float z = d.V[i].z + d.Start;
                    int key = Mathf.RoundToInt(z * 1000f);
                    Vector2 cur;
                    if (!byZ.TryGetValue(key, out cur) || d.V[i].y > cur.y) byZ[key] = new Vector2(z, d.V[i].y);
                }
            }
            return new List<Vector2>(byZ.Values);
        }

        private static float RopeY(List<Vector2> pts, float z)
        {
            for (int i = 0; i + 1 < pts.Count; i++)
                if (z >= pts[i].x - 1e-4f && z <= pts[i + 1].x + 1e-4f)
                    return Mathf.Lerp(pts[i].y, pts[i + 1].y, (z - pts[i].x) / (pts[i + 1].x - pts[i].x));
            Assert.Fail("ip z " + z + " yok");
            return 0f;
        }

        [Test]
        public void FrostGlass_BandsAre1p2Wide_GroovesEvery3m_IceEdge0p4_IciclesEvery0p5Inside_KeelDepth2p4()
        {
            List<MeshData> chain = Chain(RoadProfiles.FrostGlass, 8);
            try
            {
                ThemeData t = ThemeData.At(3);
                // Serit ortasi bant: x'te 3 krem dilim, her biri 1,2 m (oluk olmayan bir z'de).
                List<Run> xr = RunsAlongX(chain[0], 3.0f, 0.01f);
                List<Run> bands = new List<Run>();
                foreach (Run r in xr) if (Same(r.Color, t.RoadCream)) bands.Add(r);
                Assert.AreEqual(3, bands.Count, "uc serit, uc bant");
                foreach (Run r in bands) Assert.AreEqual(1.2f, r.Length, 0.025f, "bant 1,2 m");
                Assert.AreEqual(0f, 0.5f * (bands[1].Z0 + bands[1].Z1), 0.02f, "orta serit bandi ortada");
                Assert.AreEqual(-4f, 0.5f * (bands[0].Z0 + bands[0].Z1), 0.02f);
                Assert.AreEqual(4f, 0.5f * (bands[2].Z0 + bands[2].Z1), 0.02f);

                // Oluk: 3 m'de bir 0,1 m, tum yol genisliginde.
                foreach (float x in new[] { 0f, 2.9f, 4f })
                {
                    List<Run> runs = RunsAlongZ(chain, x);
                    List<float> grooves = new List<float>();
                    for (int i = 1; i < runs.Count - 1; i++)
                    {
                        if (!Same(runs[i].Color, t.RoadEdge)) continue;
                        Assert.AreEqual(0.1f, runs[i].Length, 0.002f, "oluk 0,1 m (x " + x + ")");
                        grooves.Add(runs[i].Z0);
                    }
                    AssertSpacing(grooves, 3f, 0.002f, 35, "oluk araligi (x " + x + ")");
                }

                // Buz kenari 0,4 m, ters sivri kutle derinligi 2,4 m, sarkit yuksekligi.
                float maxEdge = float.MinValue, minY = float.MaxValue;
                for (int i = 0; i < chain[0].V.Length; i++)
                {
                    if (PartOf(chain[0], i) == RoadPart.Edge) maxEdge = Mathf.Max(maxEdge, chain[0].V[i].y);
                    minY = Mathf.Min(minY, chain[0].V[i].y);
                }
                Assert.AreEqual(0.4f, maxEdge, 1e-4f, "buz kenari 0,4 m");
                Assert.AreEqual(-2.4f, minY, 1e-4f, "ters sivri buz kutlesi derinligi 2,4 m");

                // Sarkitlar: buz kenari ust dudagindan (y 0,4) yolun icine bakan yuzde 0,3 m sarkar (uc y 0,1); uclari 0,5 m aralikli.
                for (int i = 0; i < chain[0].V.Length; i++)
                    if (PartOf(chain[0], i) == RoadPart.Prop && Mathf.Abs(chain[0].V[i].x) < 6f && chain[0].V[i].y > 0f && chain[0].V[i].y < 0.35f)
                        Assert.AreEqual(-Mathf.Sign(chain[0].V[i].x), chain[0].N[i].x, 1e-4f, "sarkit yolun icine bakar");
                List<float> tips = WorldZ(chain, d =>
                {
                    List<float> zs = new List<float>();
                    for (int i = 0; i < d.V.Length; i++)
                        if (PartOf(d, i) == RoadPart.Prop && d.V[i].x > 0f && Mathf.Abs(d.V[i].y - 0.1f) < 1e-4f) zs.Add(d.V[i].z);
                    return zs;
                });
                AssertSpacing(tips, 0.5f, 0.002f, 200, "sarkit araligi");
                foreach (MeshData d in chain)
                {
                    int perChunk = 0;
                    for (int i = 0; i < d.V.Length; i++)
                        if (PartOf(d, i) == RoadPart.Prop && d.V[i].x > 0f && Mathf.Abs(d.V[i].y - 0.1f) < 1e-4f) perChunk++;
                    Assert.AreEqual(38, perChunk, "19 m'de 38 sarkit");
                }
            }
            finally { Destroy(chain); }
        }

        [Test]
        public void StarBridge_StudsEvery2m_OnLaneLines_LanternsEvery12m_1p6High_CoinLightSphere()
        {
            List<MeshData> chain = Chain(RoadProfiles.StarBridge, 14);
            try
            {
                ThemeData t = ThemeData.At(4);
                foreach (float lane in new[] { 2f, -2f })
                {
                    List<float> studs = WorldZ(chain, d =>
                    {
                        List<float> zs = new List<float>();
                        for (int i = 0; i < d.V.Length; i++)
                            if (PartOf(d, i) == RoadPart.Prop && Mathf.Abs(d.V[i].y - 0.15f) < 1e-4f && Mathf.Abs(d.V[i].x - lane) < 1e-4f) zs.Add(d.V[i].z);
                        return zs;
                    });
                    AssertSpacing(studs, 2f, 0.002f, 120, "civi araligi (x " + lane + ")");
                }

                // Civi capi 0,25 m (taban halkasi yaricapi 0,125), 6 kenar.
                MeshData d0 = chain[0];
                int ring = 0;
                float minDx = float.MaxValue, maxDx = float.MinValue;
                for (int i = 0; i < d0.V.Length; i++)
                {
                    if (PartOf(d0, i) != RoadPart.Prop || Mathf.Abs(d0.V[i].y) > 1e-5f || Mathf.Abs(d0.V[i].x - 2f) > 0.3f || d0.V[i].z < 0.3f || d0.V[i].z > 0.7f) continue;
                    ring++;
                    minDx = Mathf.Min(minDx, d0.V[i].x);
                    maxDx = Mathf.Max(maxDx, d0.V[i].x);
                }
                Assert.AreEqual(0.45f, maxDx - minDx, 1e-3f, "civi capi 0,45 m (telefonda >= 3-4 px)");
                Assert.AreEqual(6, ring, "6 kenarli taban halkasi");

                // Surekli ince serit cizgisi: x = +-2'de 0,06 m RoadEdge (civi olmayan z'de), yanlari zemin.
                foreach (float lane in new[] { 2f, -2f })
                {
                    Color32 lc; float lh;
                    Assert.IsTrue(TopColor(d0, lane, 1.5f, out lc, out lh));
                    Assert.IsTrue(Same(t.RoadEdge, lc), "serit cizgisi RoadEdge (x " + lane + ")");
                    Assert.IsTrue(TopColor(d0, lane + 0.06f, 1.5f, out lc, out lh));
                    Assert.IsTrue(Same(t.RoadPink, lc), "cizginin yani zemin");
                    Assert.IsTrue(TopColor(d0, lane, 0.5f, out lc, out lh));
                    Assert.IsTrue(Same(t.RoadCream, lc), "civi cizginin ustunde");
                }

                // Fener: kure tepesi y = 1,6 (CoinLight), direkler 12 m aralikli.
                List<float> lanterns = new List<float>();
                foreach (MeshData d in chain)
                    for (int i = 0; i < d.V.Length; i++)
                        if (PartOf(d, i) == RoadPart.Prop && d.V[i].x > 0f && Mathf.Abs(d.V[i].y - 1.6f) < 1e-4f)
                        {
                            Assert.IsTrue(Same(Palette.CoinLight, d.C[i]), "fener kuresi CoinLight");
                            lanterns.Add(d.V[i].z + d.Start);
                        }
                lanterns.Sort();
                AssertSpacing(lanterns, 12f, 0.002f, 20, "fener araligi");

                // Direk gorunur kisim 1,4 m + kure 0,2 yaricap: toplam 1,6 m.
                float maxProp = float.MinValue;
                foreach (MeshData d in chain)
                    for (int i = 0; i < d.V.Length; i++) if (PartOf(d, i) == RoadPart.Prop) maxProp = Mathf.Max(maxProp, d.V[i].y);
                Assert.AreEqual(1.6f, maxProp, 1e-4f, "fener 1,6 m");

                // Alt orta CloudShade; zemin RoadPink.
                bool shade = false;
                for (int i = 0; i < d0.V.Length; i++) shade |= PartOf(d0, i) == RoadPart.Under && Same(d0.C[i], t.CloudShade);
                Assert.IsTrue(shade, "alt orta CloudShade");
                Color32 col; float h;
                Assert.IsTrue(TopColor(d0, 0.7f, 4.3f, out col, out h));
                Assert.IsTrue(Same(t.RoadPink, col), "zemin RoadPink");
            }
            finally { Destroy(chain); }
        }

        [Test]
        public void CandyRibbon_KeepsCakeEdgeAndLaneLines_AddsCreamBandsEvery1p2m()
        {
            Mesh legacy = RoadMeshBuilder.Build(L);
            MeshData old = Data(legacy, 0f, L);
            MeshData neu = BuildOne(RoadProfiles.CandyRibbon, 0f);
            List<MeshData> chain = Chain(RoadProfiles.CandyRibbon, 8);
            try
            {
                ThemeData t = ThemeData.At(0);
                // Kenar bandi, serit cizgileri ve zemin: eski kesitle ayni (cizgiler 1 cm boyali: yukseklik <= 0,011 fark; z = 7,3 pembe aralikta).
                int compared = 0;
                for (float x = -6.55f; x < 6.6f; x += 0.1f)
                {
                    Color32 a, b; float ha, hb;
                    bool fa = TopColor(old, x, 7.3f, out a, out ha);
                    bool fb = TopColor(neu, x, 7.3f, out b, out hb);
                    Assert.AreEqual(fa, fb, "x " + x);
                    if (!fa) continue;
                    Assert.IsTrue(Same(a, b), "x " + x + ": ust renk ayni");
                    Assert.AreEqual(ha, hb, 0.011f, "x " + x + ": ust yukseklik ayni (cizgi 1 cm)");
                    compared++;
                }
                Assert.Greater(compared, 120);

                // Krema bantlari: yol genisliginde, 0,4 m kalin (>= 0,3), 1,2 m aralikli; her x'te ayni; parca dikislerinde kesintisiz.
                foreach (float x in new[] { 0f, -4f, 4f, 5.5f })
                {
                    List<Run> runs = RunsAlongZ(chain, x);
                    List<float> bandStarts = new List<float>();
                    for (int i = 1; i < runs.Count - 1; i++)
                    {
                        if (Same(runs[i].Color, t.RoadCream))
                        {
                            Assert.AreEqual(0.4f, runs[i].Length, 0.002f, "krema bandi 0,4 m (x " + x + ")");
                            bandStarts.Add(runs[i].Z0);
                        }
                        else Assert.AreEqual(0.8f, runs[i].Length, 0.002f, "pembe aralik 0,8 m (x " + x + ")");
                    }
                    AssertSpacing(bandStarts, 1.2f, 0.002f, 100, "bant periyodu (x " + x + ")");
                }
                // Serit cizgisi z boyunca sabit krem (bantlarin ustunde de).
                Assert.AreEqual(1, RunsAlongZ(chain, 2f).Count, "serit cizgisi z boyunca sabit");
                Assert.AreEqual(1, RunsAlongZ(chain, -2f).Count);
            }
            finally
            {
                Object.DestroyImmediate(legacy);
                Object.DestroyImmediate(neu.Mesh);
                Destroy(chain);
            }
        }

        // ---------------------------------------------------------------- 5. API

        [Test]
        public void For_IsCyclicOverFiveBiomes_InThemeOrder()
        {
            Assert.AreSame(RoadProfiles.CandyRibbon, RoadProfiles.For(0));
            Assert.AreSame(RoadProfiles.MintTerrace, RoadProfiles.For(1));
            Assert.AreSame(RoadProfiles.SunsetPlanks, RoadProfiles.For(2));
            Assert.AreSame(RoadProfiles.FrostGlass, RoadProfiles.For(3));
            Assert.AreSame(RoadProfiles.StarBridge, RoadProfiles.For(4));
            Assert.AreSame(RoadProfiles.CandyRibbon, RoadProfiles.For(5));
            Assert.AreSame(RoadProfiles.StarBridge, RoadProfiles.For(-1));
            Assert.AreSame(RoadProfiles.MintTerrace, RoadProfiles.For(11));
        }

        [Test]
        public void MeshFor_IsCachedPerBiomePhaseAndLength_AndPhaseFollowsChunkStart()
        {
            Mesh a = RoadProfiles.MeshFor(1, 0f, 19f);
            Assert.AreSame(a, RoadProfiles.MeshFor(1, 0f, 19f), "ayni anahtar ayni mesh");
            Assert.AreNotSame(a, RoadProfiles.MeshFor(1, 19f, 19f), "Nane faz 19 mod 12 = 7 -> baska mesh");
            Assert.AreSame(a, RoadProfiles.MeshFor(1, 228f, 19f), "228 mod 12 = 0 -> ayni faz, ayni mesh");
            Assert.AreNotSame(a, RoadProfiles.MeshFor(1, 0f, 38f), "uzunluk 38 ayri mesh");
            Assert.AreNotSame(a, RoadProfiles.MeshFor(2, 0f, 19f), "biyom ayri mesh");
            Assert.AreEqual(19f, RoadProfiles.MeshFor(1, 0f, 19f).bounds.max.z, 1e-3f);

            Assert.AreEqual(100, RoadProfiles.PhaseCm(RoadProfiles.CandyRibbon, 19f), "19 mod 1,2 = 0,2... (1900 mod 120 = 100 cm)");
            Assert.AreEqual(700, RoadProfiles.PhaseCm(RoadProfiles.MintTerrace, 19f), "19 mod 12 = 7");
            Assert.AreEqual(700, RoadProfiles.PhaseCm(RoadProfiles.StarBridge, 19f), "19 mod 12 = 7");
            Assert.AreEqual(600, RoadProfiles.PhaseCm(RoadProfiles.SunsetPlanks, 19f * 6f), "114 mod 12 = 6");
        }

        [Test]
        public void PhaseCount_PerProfile_IsBounded_ForNineteenMeterChunks()
        {
            int[] expected = { 6, 12, 12, 3, 12 };
            for (int b = 0; b < RoadProfiles.Count; b++)
            {
                HashSet<int> phases = new HashSet<int>();
                for (int k = 0; k < 200; k++) phases.Add(RoadProfiles.PhaseCm(RoadProfiles.For(b), k * L));
                Assert.AreEqual(expected[b], phases.Count, RoadProfiles.For(b).Name + ": faz sayisi");
            }
        }

        [Test]
        public void Recolor_EqualsFreshBuild_AndSetThemeRepaintsCachedMeshes()
        {
            RoadProfile p = RoadProfiles.StarBridge;
            Mesh m = RoadMeshBuilder.Build(p, L, 0f, ThemeData.At(4));
            Mesh fresh = RoadMeshBuilder.Build(p, L, 0f, ThemeData.At(2));
            try
            {
                Color32[] scratch = null;
                RoadMeshBuilder.Recolor(m, ThemeData.At(2), ref scratch);
                Color32[] a = m.colors32, b = fresh.colors32;
                Assert.AreEqual(b.Length, a.Length);
                for (int i = 0; i < a.Length; i++) Assert.IsTrue(Same(a[i], b[i]), "kose " + i);
            }
            finally
            {
                Object.DestroyImmediate(m);
                Object.DestroyImmediate(fresh);
            }

            Mesh cached = RoadProfiles.MeshFor(4, 0f, 19f);
            Color32 before = cached.colors32[0];
            ThemeData blended = ThemeData.Lerp(ThemeData.At(4), ThemeData.At(0), 0.5f);
            RoadProfiles.SetTheme(4, blended);
            Color32[] after = cached.colors32;
            List<Color32> allowed = RoadPalette.Allowed(blended);
            foreach (Color32 c in after)
            {
                bool ok = false;
                foreach (Color32 al in allowed) ok |= Same(al, c);
                Assert.IsTrue(ok, "SetTheme sonrasi renk temada olmali");
            }
            Assert.IsFalse(Same(before, after[0]), "renk degisti");
            Mesh later = RoadProfiles.MeshFor(4, 19f, 19f);
            Assert.IsTrue(Same(blended.RoadPink, later.colors32[0]), "yeni mesh SetTheme'deki temayla kurulur");
            Assert.IsTrue(Same(blended.RoadPink, RoadProfiles.ThemeOf(4).RoadPink));
        }

        [Test]
        public void SetThemeAll_RepaintsEveryCachedProfile_WithTheSameTheme_AndPrewarmBuildsEveryPhase()
        {
            for (int b = 0; b < RoadProfiles.Count; b++) RoadProfiles.Prewarm(b, L);
            Assert.AreEqual(6 + 12 + 12 + 3 + 12, RoadProfiles.CachedCount, "faz sayisi toplami");
            for (int b = 0; b < RoadProfiles.Count; b++)
                for (int k = 0; k < 40; k++) RoadProfiles.MeshFor(b, k * L, L);
            Assert.AreEqual(6 + 12 + 12 + 3 + 12, RoadProfiles.CachedCount, "Prewarm sonrasi 40 parcalik akis yeni mesh kurmaz");

            ThemeData blended = ThemeData.Lerp(ThemeData.At(1), ThemeData.At(2), 0.4f);
            RoadProfiles.SetThemeAll(blended);
            List<Color32> allowed = RoadPalette.Allowed(blended);
            for (int b = 0; b < RoadProfiles.Count; b++)
                for (int k = 0; k < 12; k++)
                {
                    foreach (Color32 c in RoadProfiles.MeshFor(b, k * L, L).colors32)
                    {
                        bool ok = false;
                        foreach (Color32 al in allowed) ok |= Same(al, c);
                        Assert.IsTrue(ok, "biyom " + b + " faz " + k + ": karisim temasindan renk");
                    }
                }
            Assert.AreEqual(6 + 12 + 12 + 3 + 12, RoadProfiles.CachedCount);
        }
    }
}
