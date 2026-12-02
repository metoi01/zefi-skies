using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bendrunner.World
{
    /// <summary>
    /// Koseye renkli kucuk mesh kurucu (ilkel sekiller). Renkler koselerde durur (shader _UseVertexColor = 1);
    /// her yuz kendi koselerini alir, bu yuzden renk sinirlari keskin kalir.
    /// </summary>
    public sealed class MeshKit
    {
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<int> _triangles = new List<int>();

        public int VertexCount { get { return _positions.Count; } }

        /// <summary>Dort kose; sira ne olursa olsun on yuz 'outward' yonune bakacak sekilde sarilir.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                         Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Color32 color, Vector3 outward)
        {
            int i = _positions.Count;
            _positions.Add(a); _positions.Add(b); _positions.Add(c); _positions.Add(d);
            _normals.Add(na); _normals.Add(nb); _normals.Add(nc); _normals.Add(nd);
            _colors.Add(color); _colors.Add(color); _colors.Add(color); _colors.Add(color);

            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-12f) cross = Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(cross, outward) >= 0f)
            {
                _triangles.Add(i); _triangles.Add(i + 1); _triangles.Add(i + 2);
                _triangles.Add(i); _triangles.Add(i + 2); _triangles.Add(i + 3);
            }
            else
            {
                _triangles.Add(i); _triangles.Add(i + 2); _triangles.Add(i + 1);
                _triangles.Add(i); _triangles.Add(i + 3); _triangles.Add(i + 2);
            }
        }

        /// <summary>Duz (tek normalli) dortgen.</summary>
        public void FlatQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color32 color)
        {
            Quad(a, b, c, d, normal, normal, normal, normal, color, normal);
        }

        /// <summary>
        /// Yuvarlak koseli kutu: yuz izgarasi (seg x seg), her kose ic kutuya kenetlenip yaricap kadar disari itilir.
        /// Renk, dortgen merkezinin YEREL konumundan (merkeze gore) secilir.
        /// </summary>
        public void RoundedBox(Vector3 center, Vector3 size, float radius, int seg, Func<Vector3, Color32> color)
        {
            RoundedBox(Matrix4x4.Translate(center), size, radius, seg, color);
        }

        /// <summary>Yuvarlak koseli kutu, yerlestirme matrisiyle (merkez m'nin kokeninde; donuk/egik yigma icin).</summary>
        public void RoundedBox(Matrix4x4 m, Vector3 size, float radius, int seg, Func<Vector3, Color32> color)
        {
            Vector3 h = size * 0.5f;
            radius = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)));
            Vector3 inner = h - Vector3.one * radius;
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int u = (axis + 1) % 3;
                    int v = (axis + 2) % 3;
                    for (int i = 0; i < seg; i++)
                    {
                        for (int j = 0; j < seg; j++)
                        {
                            Vector3 p00 = FacePoint(axis, sign, u, v, h, i, j, seg);
                            Vector3 p10 = FacePoint(axis, sign, u, v, h, i + 1, j, seg);
                            Vector3 p11 = FacePoint(axis, sign, u, v, h, i + 1, j + 1, seg);
                            Vector3 p01 = FacePoint(axis, sign, u, v, h, i, j + 1, seg);

                            Vector3 n00, n10, n11, n01;
                            Vector3 q00 = Round(p00, inner, radius, out n00);
                            Vector3 q10 = Round(p10, inner, radius, out n10);
                            Vector3 q11 = Round(p11, inner, radius, out n11);
                            Vector3 q01 = Round(p01, inner, radius, out n01);
                            Vector3 mid = (q00 + q10 + q11 + q01) * 0.25f;
                            Vector3 outward = (n00 + n10 + n11 + n01);
                            Quad(m.MultiplyPoint3x4(q00), m.MultiplyPoint3x4(q10), m.MultiplyPoint3x4(q11), m.MultiplyPoint3x4(q01),
                                 m.MultiplyVector(n00), m.MultiplyVector(n10), m.MultiplyVector(n11), m.MultiplyVector(n01),
                                 color(mid), m.MultiplyVector(outward));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Torna: profil (r, y) noktalari yerel y ekseni etrafinda dondurulur. Profil ustten alta dogru verilmeli
        /// (normal = (-dy, dr)). segmentColors[i] = profil parcasi i'nin rengi. m: yerlestirme matrisi.
        /// </summary>
        public void Lathe(IList<Vector2> profile, IList<Color32> segmentColors, int sides, Matrix4x4 m)
        {
            if (profile.Count < 2 || segmentColors.Count < profile.Count - 1)
                throw new ArgumentException("Profil en az 2 nokta, her parca icin bir renk olmali.");
            for (int s = 0; s < profile.Count - 1; s++)
            {
                Vector2 p0 = profile[s];
                Vector2 p1 = profile[s + 1];
                Vector2 t = p1 - p0;
                Vector2 n2 = new Vector2(-t.y, t.x).normalized;
                for (int k = 0; k < sides; k++)
                {
                    float a0 = k * Mathf.PI * 2f / sides;
                    float a1 = (k + 1) * Mathf.PI * 2f / sides;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    Vector3 v00 = d0 * p0.x + Vector3.up * p0.y;
                    Vector3 v10 = d1 * p0.x + Vector3.up * p0.y;
                    Vector3 v11 = d1 * p1.x + Vector3.up * p1.y;
                    Vector3 v01 = d0 * p1.x + Vector3.up * p1.y;
                    Vector3 nA = (d0 * n2.x + Vector3.up * n2.y).normalized;
                    Vector3 nB = (d1 * n2.x + Vector3.up * n2.y).normalized;
                    Vector3 nAw = m.MultiplyVector(nA).normalized;
                    Vector3 nBw = m.MultiplyVector(nB).normalized;
                    Quad(m.MultiplyPoint3x4(v00), m.MultiplyPoint3x4(v10), m.MultiplyPoint3x4(v11), m.MultiplyPoint3x4(v01),
                         nAw, nBw, nBw, nAw, segmentColors[s], nAw + nBw);
                }
            }
        }

        public void Sphere(Vector3 center, float radius, Color32 color, int rings, int sides)
        {
            Vector2[] profile = new Vector2[rings + 1];
            Color32[] colors = new Color32[rings];
            for (int i = 0; i <= rings; i++)
            {
                float phi = Mathf.PI * i / rings;
                profile[i] = new Vector2(Mathf.Sin(phi) * radius, Mathf.Cos(phi) * radius);
                if (i < rings) colors[i] = color;
            }
            Lathe(profile, colors, sides, Matrix4x4.Translate(center));
        }

        /// <summary>Simit; ekseni m'nin yerel y ekseni.</summary>
        public void Torus(float majorRadius, float minorRadius, Color32 color, int tubeSegments, int sides, Matrix4x4 m)
        {
            Vector2[] profile = new Vector2[tubeSegments + 1];
            Color32[] colors = new Color32[tubeSegments];
            for (int i = 0; i <= tubeSegments; i++)
            {
                float phi = Mathf.PI * 2f * i / tubeSegments;
                profile[i] = new Vector2(majorRadius + Mathf.Sin(phi) * minorRadius, Mathf.Cos(phi) * minorRadius);
                if (i < tubeSegments) colors[i] = color;
            }
            Lathe(profile, colors, sides, m);
        }

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            if (_positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_positions);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 FacePoint(int axis, int sign, int u, int v, Vector3 h, int i, int j, int seg)
        {
            Vector3 p = Vector3.zero;
            p[axis] = sign * h[axis];
            p[u] = Mathf.Lerp(-h[u], h[u], i / (float)seg);
            p[v] = Mathf.Lerp(-h[v], h[v], j / (float)seg);
            return p;
        }

        private static Vector3 Round(Vector3 p, Vector3 inner, float radius, out Vector3 normal)
        {
            Vector3 c = new Vector3(
                Mathf.Clamp(p.x, -inner.x, inner.x),
                Mathf.Clamp(p.y, -inner.y, inner.y),
                Mathf.Clamp(p.z, -inner.z, inner.z));
            Vector3 d = p - c;
            normal = d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.up;
            return c + normal * radius;
        }
    }
}
