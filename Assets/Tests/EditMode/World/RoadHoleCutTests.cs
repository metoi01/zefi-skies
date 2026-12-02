using System.Collections.Generic;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Bosluk (Gap) deligi profil mesh'inden (RoadMeshBuilder.CutLanes). Her biyom x delik maskesi x faz: delik
    /// seridinde yuzey, boyali cizgi ve civi yok (ucgenler OLCULUR: yuzey alani ve kose konumlari), komsu seritte yuzey
    /// tam alanla kalir, yarim civi kalmaz, kenar profili ve kenara asili sarkit kalir.
    /// </summary>
    public class RoadHoleCutTests
    {
        private static readonly int[] Masks = { 1, 2, 4, 3, 6, 5 };
        private static readonly float[] Phases = { 0f, 1f, 5f, 7f };

        private static Mesh Profile(int biome, float phase, float length)
        {
            RoadProfile p = RoadProfiles.For(biome);
            return RoadMeshBuilder.Build(p, length, RoadProfiles.PhaseCm(p, phase) / 100f, ThemeData.At(biome));
        }

        private static bool InHole(int mask, float x, float margin)
        {
            for (int lane = 0; lane < 3; lane++)
            {
                if ((mask & (1 << lane)) == 0) continue;
                if (Mathf.Abs(x - WorldLayout.LaneX(lane)) < WorldLayout.LaneSpacing * 0.5f - margin) return true;
            }
            return false;
        }

        // Ust yuz (yuzey + boyali dekor: y in [-0,001; 0,2], |x| < 6) ucgenlerinin delikteki alani ve delik disi alani.
        private static void TopArea(Mesh m, int mask, out float inHole, out float outside)
        {
            Vector3[] v = m.vertices;
            int[] t = m.triangles;
            inHole = 0f;
            outside = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 g = (a + b + c) / 3f;
                if (g.y < -0.001f || g.y > 0.2f || Mathf.Abs(g.x) >= 6f) continue;
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                if (InHole(mask, g.x, 0.01f)) inHole += area;
                else if (Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.y) > 0.99f && g.y < 0.001f) outside += area;
            }
        }

        [Test]
        public void CutLanes_EveryBiomeMaskAndPhase_NoSurfaceOrDecorInHole_NeighbourSurfaceKeepsFullArea()
        {
            const float len = 4f;
            int cases = 0;
            for (int b = 0; b < RoadProfiles.Count; b++)
                foreach (float phase in Phases)
                    foreach (int mask in Masks)
                    {
                        Mesh full = Profile(b, phase, len);
                        Mesh cut = RoadMeshBuilder.CutLanes(full, mask);
                        try
                        {
                            float hole, rest;
                            TopArea(cut, mask, out hole, out rest);
                            int solidLanes = 3 - CountBits(mask);
                            string what = "biyom " + b + " faz " + phase + " maske " + mask;
                            Assert.AreEqual(0f, hole, 1e-4f, what + ": delikte ust yuz alani yok");
                            // Yuzey (y = 0) delik disinda tam: serit basina 4 m x len (uc seritte |x| < 6).
                            Assert.AreEqual(solidLanes * 4f * len, rest, 0.02f * len, what + ": komsu seritlerde yuzey tam alanli");
                            cases++;
                        }
                        finally
                        {
                            Object.DestroyImmediate(full);
                            Object.DestroyImmediate(cut);
                        }
                    }
            Assert.AreEqual(RoadProfiles.Count * Phases.Length * Masks.Length, cases);
        }

        [Test]
        public void CutLanes_StarStuds_RemovedWholeBesideHole_KeptAwayFromHole()
        {
            // Gece civileri x = +-2 serit cizgilerinde; orta delik iki cizgiye de deger: hic civi kalmaz (yarim civi yok).
            Mesh full = Profile(4, 0f, 6f);
            Mesh mid = RoadMeshBuilder.CutLanes(full, 2);
            Mesh left = RoadMeshBuilder.CutLanes(full, 1);
            try
            {
                Assert.Greater(StudVerts(full, 2f), 0, "kontrol: tam mesh'te +2'de civi var");
                Assert.Greater(StudVerts(full, -2f), 0, "kontrol: tam mesh'te -2'de civi var");
                Assert.AreEqual(0, StudVerts(mid, 2f), "orta delik: +2 civisi tumuyle gider");
                Assert.AreEqual(0, StudVerts(mid, -2f), "orta delik: -2 civisi tumuyle gider");
                Assert.AreEqual(0, StudVerts(left, -2f), "sol delik: -2 civisi gider");
                Assert.AreEqual(StudVerts(full, 2f), StudVerts(left, 2f), "sol delik: +2 civisi eksiksiz kalir");
            }
            finally
            {
                Object.DestroyImmediate(full);
                Object.DestroyImmediate(mid);
                Object.DestroyImmediate(left);
            }
        }

        // Kubbe koseleri: serit cizgisinin (x0) yakininda, yuzeyden yukarida (boyali cizgi 0,01 m'nin ustu).
        private static int StudVerts(Mesh m, float x0)
        {
            int n = 0;
            foreach (Vector3 v in m.vertices)
                if (Mathf.Abs(v.x - x0) <= RoadProfiles.StudRadius + 0.01f && v.y > 0.02f && v.y < 0.2f) n++;
            return n;
        }

        [Test]
        public void CutLanes_EdgeProfileAndHangingIcicles_Stay()
        {
            // Sag delik (serit 2): buz kenari (x >= 6) ve kenara asili sarkit (x = 5,985) kalir.
            Mesh full = Profile(3, 0f, 6f);
            Mesh cut = RoadMeshBuilder.CutLanes(full, 4);
            try
            {
                Assert.Greater(EdgeTris(full, 1f), 0, "kontrol: sagda kenar/sarkit ucgeni var");
                Assert.AreEqual(EdgeTris(full, 1f), EdgeTris(cut, 1f), "sag kenar profili ve kenara asili sarkit ucgenleri aynen kalir");
                Assert.AreEqual(EdgeTris(full, -1f), EdgeTris(cut, -1f), "sol kenar aynen");
            }
            finally
            {
                Object.DestroyImmediate(full);
                Object.DestroyImmediate(cut);
            }
        }

        // Kenar profili (RoadPart.Edge) ve |x| > 5,9 dekor (sarkit) ucgenleri, side tarafinda (x isareti).
        private static int EdgeTris(Mesh m, float side)
        {
            Vector3[] v = m.vertices;
            Vector2[] uv = m.uv;
            int[] t = m.triangles;
            int n = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                RoadPart part = (RoadPart)Mathf.RoundToInt(uv[t[i]].y);
                float gx = (v[t[i]].x + v[t[i + 1]].x + v[t[i + 2]].x) / 3f;
                if (gx * side <= 0f) continue;
                if (part == RoadPart.Edge || (part == RoadPart.Prop && Mathf.Abs(gx) > RoadMeshBuilder.EdgeAttachedX)) n++;
            }
            return n;
        }

        [Test]
        public void CutLanes_KeepsSlotsForRecolor_AndWinding()
        {
            Mesh full = Profile(1, 3f, 5f);
            Mesh cut = RoadMeshBuilder.CutLanes(full, 2);
            try
            {
                byte[] slots = RoadMeshBuilder.SlotsOf(cut);
                Assert.AreEqual(cut.vertexCount, slots.Length);
                foreach (byte s in slots) Assert.Less(s & RoadMeshBuilder.SlotMask, RoadPalette.SlotCount, "slot gecerli (uv0 tamsayi; ust 4 bit parca)");
                // Ust yuz ucgenleri yukari bakar (kirpma sarimi korur).
                Vector3[] v = cut.vertices;
                int[] t = cut.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 g = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    if (Mathf.Abs(g.y) > 1e-4f || Mathf.Abs(g.x) >= 6f) continue;
                    Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (n.sqrMagnitude < 1e-10f) continue;
                    Assert.Greater(n.y, 0f, "yuzey ucgeni yukari bakar");
                }
            }
            finally
            {
                Object.DestroyImmediate(full);
                Object.DestroyImmediate(cut);
            }
        }

        private static int CountBits(int m)
        {
            int n = 0;
            for (; m != 0; m >>= 1) n += m & 1;
            return n;
        }
    }
}
