using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    public class RoadMeshBuilderTests
    {
        [Test]
        public void ChunkRoad_IsSubdividedAlongZ_AtMostOneMeter()
        {
            Mesh mesh = RoadMeshBuilder.Build(ChunkLibrary.ChunkLength);
            try
            {
                SortedSet<float> zs = new SortedSet<float>();
                foreach (Vector3 v in mesh.vertices) zs.Add(Mathf.Round(v.z * 1000f) / 1000f);
                List<float> list = new List<float>(zs);
                Assert.That(list[0], Is.EqualTo(0f).Within(1e-3f));
                Assert.That(list[list.Count - 1], Is.EqualTo(ChunkLibrary.ChunkLength).Within(1e-3f));
                for (int i = 1; i < list.Count; i++)
                    Assert.That(list[i] - list[i - 1], Is.LessThanOrEqualTo(1f + 1e-3f), "z " + list[i - 1] + " -> " + list[i]);
                Assert.That(list.Count, Is.EqualTo(20), "19 m / 1 m = 19 aralik, 20 halka");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ChunkRoad_VertexCount_IsSegmentsTimesTwoTimesRings()
        {
            Mesh mesh = RoadMeshBuilder.Build(ChunkLibrary.ChunkLength);
            try
            {
                Assert.That(RoadMeshBuilder.SegmentCount, Is.EqualTo(24));
                Assert.That(mesh.vertexCount, Is.EqualTo(24 * 2 * 20));
                Assert.That(mesh.triangles.Length, Is.EqualTo(24 * 19 * 6));
                Assert.That(mesh.colors32.Length, Is.EqualTo(mesh.vertexCount));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ChunkRoad_HasPaletteColors_AndUpFacingPinkTop()
        {
            Mesh mesh = RoadMeshBuilder.Build(ChunkLibrary.ChunkLength);
            try
            {
                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                Color32[] c = mesh.colors32;
                bool pink = false, cream = false, edge = false;
                for (int i = 0; i < v.Length; i++)
                {
                    pink |= Same(c[i], Palette.RoadPink);
                    cream |= Same(c[i], Palette.RoadCream);
                    edge |= Same(c[i], Palette.RoadEdge);
                    Assert.That(Mathf.Abs(v[i].x), Is.LessThanOrEqualTo(6.6f + 1e-4f));
                }
                Assert.That(pink && cream && edge, Is.True);

                // Ust yuzey (y = 0, |x| < 6) ucgenleri yukari bakmali (on yuz).
                int[] t = mesh.triangles;
                int up = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], d = v[t[i + 2]];
                    if (Mathf.Abs(a.y) > 1e-4f || Mathf.Abs(b.y) > 1e-4f || Mathf.Abs(d.y) > 1e-4f) continue;
                    if (Mathf.Abs(a.x) > 6f || Mathf.Abs(b.x) > 6f || Mathf.Abs(d.x) > 6f) continue;
                    Assert.That(Vector3.Cross(b - a, d - a).y, Is.GreaterThan(0f));
                    Assert.That(n[t[i]].y, Is.EqualTo(1f).Within(1e-4f));
                    up++;
                }
                Assert.That(up, Is.EqualTo(6 * 19 * 2), "6 ust parca x 19 aralik x 2 ucgen");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private static bool Same(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }
    }
}
