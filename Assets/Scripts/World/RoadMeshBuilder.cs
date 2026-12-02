using System;
using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Bir parcalik seker seridi yol izgarasi. Kesit (x, y) z boyunca &lt;= maxStep aralikli halkalara cekilir;
    /// egrilme kose basina calistigi icin uzun yuzeyler alt bolunmeli. Koseler kesit parcasi basina iki kez
    /// yazilir (keskin renk ve duz normal). Yerel z: 0 = parca basi, length = parca sonu.
    /// </summary>
    public static class RoadMeshBuilder
    {
        public const float DefaultMaxStep = 1f;

        private struct Segment
        {
            public Vector2 A;
            public Vector2 B;
            public Color32 Color;

            public Segment(float ax, float ay, float bx, float by, Color32 color)
            {
                A = new Vector2(ax, ay);
                B = new Vector2(bx, by);
                Color = color;
            }
        }

        // Sag yari kesit, ustten disari ve alta (normal = (-dy, dx) disa bakar). Sol yari aynadan uretilir.
        private static readonly Segment[] RightHalf =
        {
            new Segment(0f, 0f, 1.9f, 0f, Palette.RoadPink),
            new Segment(1.9f, 0f, 2.1f, 0f, Palette.RoadCream),          // serit cizgisi (x = 2)
            new Segment(2.1f, 0f, 6.0f, 0f, Palette.RoadPink),
            new Segment(6.0f, 0f, 6.0f, 0.15f, Palette.RoadEdge),        // kenar bandi ic yuzu
            new Segment(6.0f, 0.15f, 6.6f, 0.15f, Palette.RoadEdge),     // kenar bandi ustu
            new Segment(6.6f, 0.15f, 6.6f, -0.15f, Palette.RoadEdge),
            new Segment(6.6f, -0.15f, 6.6f, -0.6f, Palette.RoadCream),   // kek katmani 1 (krem)
            new Segment(6.6f, -0.6f, 6.5f, -0.75f, Palette.RoadEdge),
            new Segment(6.5f, -0.75f, 6.4f, -1.15f, Palette.RoadPink),   // kek katmani 2 (pembe)
            new Segment(6.4f, -1.15f, 5.9f, -1.6f, Palette.RoadPink),    // yuvarlak alt
            new Segment(5.9f, -1.6f, 4.5f, -1.9f, Palette.RoadPink),
            new Segment(4.5f, -1.9f, 0f, -2.0f, Palette.RoadPink),
        };

        /// <summary>Tam kesitteki parca sayisi (sag + sol).</summary>
        public static int SegmentCount { get { return RightHalf.Length * 2; } }

        /// <summary>length boyunca kac halka araligi (alt bolum) olusur: ceil(length / maxStep).</summary>
        public static int StepCount(float length, float maxStep)
        {
            int steps = Mathf.CeilToInt(length / maxStep - 1e-4f);
            return steps < 1 ? 1 : steps;
        }

        public static Mesh Build(float length, float maxStep = DefaultMaxStep)
        {
            List<Segment> segments = new List<Segment>(SegmentCount);
            for (int i = 0; i < RightHalf.Length; i++)
            {
                Segment s = RightHalf[i];
                segments.Add(s);
                segments.Add(new Segment(-s.B.x, s.B.y, -s.A.x, s.A.y, s.Color)); // ayna (yon ters: normal yine disa)
            }

            int steps = StepCount(length, maxStep);
            int rings = steps + 1;
            Vector3[] positions = new Vector3[segments.Count * 2 * rings];
            Vector3[] normals = new Vector3[positions.Length];
            Color32[] colors = new Color32[positions.Length];
            List<int> triangles = new List<int>(segments.Count * steps * 6);

            for (int s = 0; s < segments.Count; s++)
            {
                Segment seg = segments[s];
                Vector2 t = seg.B - seg.A;
                Vector3 normal = new Vector3(-t.y, t.x, 0f).normalized;
                int baseIndex = s * 2 * rings;
                for (int r = 0; r < rings; r++)
                {
                    float z = length * r / steps;
                    int i = baseIndex + r * 2;
                    positions[i] = new Vector3(seg.A.x, seg.A.y, z);
                    positions[i + 1] = new Vector3(seg.B.x, seg.B.y, z);
                    normals[i] = normal;
                    normals[i + 1] = normal;
                    colors[i] = seg.Color;
                    colors[i + 1] = seg.Color;
                }
                for (int r = 0; r < steps; r++)
                {
                    int a = baseIndex + r * 2;      // A, z0
                    int b = a + 1;                  // B, z0
                    int c = a + 3;                  // B, z1
                    int d = a + 2;                  // A, z1
                    // On yuz normal yonune: cross(b - a, c - a) normal ile ayni yonde olmali.
                    Vector3 cross = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                    if (Vector3.Dot(cross, normal) >= 0f)
                        triangles.AddRange(new[] { a, b, c, a, c, d });
                    else
                        triangles.AddRange(new[] { a, c, b, a, d, c });
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "CandyRoad";
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------------------------------------
        // Biyom profilleri (RoadProfile). Eski Build(length) aynen yukarida kalir (Sabah, 960 kose); profil yolu
        // butceli (<= 600 kose / 19 m) ve desen fazli: bkz. RoadProfiles.
        // ------------------------------------------------------------------------------------------------

        private static readonly List<Vector2> UvScratch = new List<Vector2>();

        /// <summary>
        /// Profil mesh'i. phaseMeters = parca basinin dunya z'sinin profil periyodundaki kalani (RoadProfiles.PhaseCm / 100):
        /// ardisik parcalarda desen kesintisiz akar. Renkler theme'den (RoadPalette); her kose (slot, parca) cifti uv0'da
        /// tasinir, boylece Recolor mesh'i yeniden kurmadan boyar.
        /// </summary>
        public static Mesh Build(RoadProfile profile, float length, float phaseMeters, ThemeData theme)
        {
            RoadMeshWriter w = new RoadMeshWriter();
            List<RoadSeg> section = profile.FullSection();
            List<float> rings = new List<float>(64);
            List<RoadSlot> slots = new List<RoadSlot>(64);
            for (int i = 0; i < section.Count; i++)
            {
                RoadSeg seg = section[i];
                Rings(length, seg.MaxStep, seg.Pattern, phaseMeters, rings);
                slots.Clear();
                for (int r = 0; r + 1 < rings.Count; r++)
                    slots.Add(seg.Pattern == null ? seg.Slot : seg.Pattern.SlotAt(0.5f * (rings[r] + rings[r + 1]) + phaseMeters));
                w.Strip(seg.A, seg.B, rings, slots, seg.Part);
            }
            if (profile.Props != null) profile.Props(w, phaseMeters, length);
            return w.ToMesh("Road_" + profile.Name, theme);
        }

        /// <summary>Mesh'i (Build ile kurulmus) tema renklerine boyar; kose basina slot uv0'dan okunur. scratch yeniden kullanilir.</summary>
        public static void Recolor(Mesh mesh, ThemeData theme, ref Color32[] scratch)
        {
            mesh.GetUVs(0, UvScratch);
            int n = UvScratch.Count;
            if (scratch == null || scratch.Length != n) scratch = new Color32[n];
            Color32[] table = RoadPalette.Table(theme);
            for (int i = 0; i < n; i++) scratch[i] = Tinted(table[(int)UvScratch[i].x], (RoadPart)Mathf.RoundToInt(UvScratch[i].y));
            mesh.colors32 = scratch;
        }

        /// <summary>SlotsOf baytinin slot bitleri (alt 4 bit); ust 4 bit = RoadPart.</summary>
        public const int SlotMask = 0x0F;

        /// <summary>
        /// Mesh'in kose basina (slot | parca &lt;&lt; 4) dizisi (uv0); onbellek bir kez okur, tema adiminda tekrar okunmaz.
        /// Parca, boyamada kose alfasina (RoadTint bolge kodu) yazilir.
        /// </summary>
        public static byte[] SlotsOf(Mesh mesh)
        {
            mesh.GetUVs(0, UvScratch);
            byte[] slots = new byte[UvScratch.Count];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = (byte)((int)UvScratch[i].x | (Mathf.RoundToInt(UvScratch[i].y) << 4));
            return slots;
        }

        /// <summary>Tahsissiz boyama: slot -> tablo rengi (+ parca alfasi), ortak tampon (en az slots.Length) uzerinden mesh'e yazilir.</summary>
        public static void RecolorSlots(Mesh mesh, byte[] slots, Color32[] table, Color32[] shared)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                Color32 c = table[slots[i] & SlotMask];
                c.a = PartAlpha[slots[i] >> 4];
                shared[i] = c;
            }
            mesh.SetColors(shared, 0, slots.Length);
        }

        // RoadPart -> kose alfasi (RoadTint bolge kodu): Surface 254, Edge 253, Under 252, Prop 255 (ton yok).
        private static readonly byte[] PartAlpha =
        {
            RoadTint.AlphaOf(RoadTint.CodeSurface), RoadTint.AlphaOf(RoadTint.CodeEdge), RoadTint.AlphaOf(RoadTint.CodeUnder), 255
        };

        /// <summary>Tablo rengi + parcanin alfa kodu.</summary>
        public static Color32 Tinted(Color32 c, RoadPart part)
        {
            c.a = PartAlpha[(int)part];
            return c;
        }

        // ------------------------------------------------------------------------------------------------
        // Bosluk (Gap) deligi: profil mesh'inden delik seritlerinin kesimi.
        // ------------------------------------------------------------------------------------------------

        /// <summary>Delik siniri toleransi (m): siniri tam ustundeki kose delikte sayilmaz.</summary>
        public const float HoleEpsilon = 1e-3f;

        /// <summary>Bu |x|'ten disaridaki dekor (buz kenari sarkiti gibi kenara asili) kenarla birlikte kalir.</summary>
        public const float EdgeAttachedX = 5.9f;

        /// <summary>
        /// Profil mesh'inden (Build(profile, ...): uv0 = (slot, parca)) delik seritlerini keser: holeMask bit i = serit i'de
        /// yol yok. Delik x araligi serit merkezi +-LaneSpacing/2; komsu delik seritleri birlesir (aradaki serit cizgisi de
        /// gider). Yuzey (Surface), alt kesit (Under) ve duz boyali dekor (serit cizgisi, oluk; y sabit) ucgenleri delik
        /// sinirinda x duzlemiyle KIRPILIR (profil yuzeyi tek parca [-6, 6] olabildigi icin ucgen merkezine gore atmak
        /// yetmez). Duz olmayan dekor (yildiz civisi kubbesi...) bagli bilesen olarak delige degerse TUMUYLE atilir
        /// (yarim civi kalmaz); |x| &gt;= EdgeAttachedX dekor (kenara asili sarkit) ve kenar profili kalir.
        /// Yeni mesh doner; full'a dokunmaz.
        /// </summary>
        public static Mesh CutLanes(Mesh full, int holeMask)
        {
            Vector3[] pos = full.vertices;
            Vector3[] nrm = full.normals;
            Color32[] col = full.colors32;
            List<Vector2> uvs = new List<Vector2>(pos.Length);
            full.GetUVs(0, uvs);
            int[] tris = full.triangles;

            // Tutulan x araliklari (deliklerin tumleyeni).
            List<float> holes = HoleIntervals(holeMask);
            List<Vector2> keep = new List<Vector2>(4);
            float from = float.NegativeInfinity;
            for (int i = 0; i < holes.Count; i += 2)
            {
                keep.Add(new Vector2(from, holes[i]));
                from = holes[i + 1];
            }
            keep.Add(new Vector2(from, float.PositiveInfinity));

            // Dekor bilesenleri (ortak koseyle bagli ucgenler) ve x/y sinirlari.
            int n = pos.Length;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (PartOf(uvs[tris[t]]) != RoadPart.Prop) continue;
                Union(parent, tris[t], tris[t + 1]);
                Union(parent, tris[t], tris[t + 2]);
            }
            Dictionary<int, Vector4> bounds = new Dictionary<int, Vector4>(); // (minX, maxX, minY, maxY)
            for (int t = 0; t < tris.Length; t++)
            {
                int v = tris[t];
                if (PartOf(uvs[v]) != RoadPart.Prop) continue;
                int r = Find(parent, v);
                Vector3 p = pos[v];
                Vector4 b;
                if (!bounds.TryGetValue(r, out b)) b = new Vector4(p.x, p.x, p.y, p.y);
                bounds[r] = new Vector4(Mathf.Min(b.x, p.x), Mathf.Max(b.y, p.x), Mathf.Min(b.z, p.y), Mathf.Max(b.w, p.y));
            }

            List<Vector3> outP = new List<Vector3>(pos);
            List<Vector3> outN = new List<Vector3>(nrm);
            List<Color32> outC = new List<Color32>(col);
            List<Vector2> outUv = new List<Vector2>(uvs);
            List<int> outT = new List<int>(tris.Length);
            List<Vector3> polyP = new List<Vector3>(8), polyN = new List<Vector3>(8), tmpP = new List<Vector3>(8), tmpN = new List<Vector3>(8);
            List<Color32> polyC = new List<Color32>(8), tmpC = new List<Color32>(8);

            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                float minX = Mathf.Min(pos[a].x, Mathf.Min(pos[b].x, pos[c].x));
                float maxX = Mathf.Max(pos[a].x, Mathf.Max(pos[b].x, pos[c].x));
                if (PartOf(uvs[a]) == RoadPart.Prop)
                {
                    Vector4 cb = bounds[Find(parent, a)];
                    bool flat = cb.w - cb.z < HoleEpsilon;
                    if (!flat)
                    {
                        bool edgeAttached = Mathf.Min(Mathf.Abs(cb.x), Mathf.Abs(cb.y)) >= EdgeAttachedX && cb.x * cb.y > 0f;
                        if (!edgeAttached && Overlaps(holes, cb.x, cb.y)) continue; // bilesen delige degiyor: tumuyle at
                        outT.Add(a); outT.Add(b); outT.Add(c);
                        continue;
                    }
                }
                if (!Overlaps(holes, minX, maxX))
                {
                    outT.Add(a); outT.Add(b); outT.Add(c);
                    continue;
                }
                Vector2 uv = uvs[a]; // ucgen tek slotlu (Strip ayni slot araligini paylastirir)
                for (int k = 0; k < keep.Count; k++)
                {
                    Vector2 range = keep[k];
                    if (maxX <= range.x + HoleEpsilon || minX >= range.y - HoleEpsilon) continue;
                    polyP.Clear(); polyN.Clear(); polyC.Clear();
                    polyP.Add(pos[a]); polyP.Add(pos[b]); polyP.Add(pos[c]);
                    polyN.Add(nrm[a]); polyN.Add(nrm[b]); polyN.Add(nrm[c]);
                    polyC.Add(col[a]); polyC.Add(col[b]); polyC.Add(col[c]);
                    if (!float.IsNegativeInfinity(range.x)) ClipX(polyP, polyN, polyC, tmpP, tmpN, tmpC, range.x, true);
                    if (!float.IsPositiveInfinity(range.y)) ClipX(polyP, polyN, polyC, tmpP, tmpN, tmpC, range.y, false);
                    if (polyP.Count < 3) continue;
                    int first = outP.Count;
                    for (int i = 0; i < polyP.Count; i++)
                    {
                        outP.Add(polyP[i]);
                        outN.Add(polyN[i].normalized);
                        outC.Add(polyC[i]);
                        outUv.Add(uv);
                    }
                    for (int i = 1; i + 1 < polyP.Count; i++)
                    {
                        outT.Add(first); outT.Add(first + i); outT.Add(first + i + 1);
                    }
                }
            }

            // Kullanilmayan koseleri at (kirpilan ucgenlerin ozgun koseleri): sikistir.
            int[] remap = new int[outP.Count];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            List<Vector3> fp = new List<Vector3>(outP.Count), fn = new List<Vector3>(outP.Count);
            List<Color32> fc = new List<Color32>(outP.Count);
            List<Vector2> fuv = new List<Vector2>(outP.Count);
            for (int i = 0; i < outT.Count; i++)
            {
                int v = outT[i];
                if (remap[v] < 0)
                {
                    remap[v] = fp.Count;
                    fp.Add(outP[v]); fn.Add(outN[v]); fc.Add(outC[v]); fuv.Add(outUv[v]);
                }
                outT[i] = remap[v];
            }

            Mesh cut = new Mesh();
            cut.name = full.name + "_Cut" + holeMask;
            cut.SetVertices(fp);
            cut.SetNormals(fn);
            cut.SetColors(fc);
            cut.SetUVs(0, fuv);
            cut.SetTriangles(outT, 0);
            cut.RecalculateBounds();
            return cut;
        }

        /// <summary>Delik x araliklari [lo0, hi0, lo1, hi1, ...] (artan, komsu delik seritleri birlesik).</summary>
        public static List<float> HoleIntervals(int holeMask)
        {
            List<float> result = new List<float>(6);
            float half = WorldLayout.LaneSpacing * 0.5f;
            for (int lane = 0; lane < 3; lane++)
            {
                if ((holeMask & (1 << lane)) == 0) continue;
                float lo = WorldLayout.LaneX(lane) - half, hi = WorldLayout.LaneX(lane) + half;
                if (result.Count > 0 && Mathf.Abs(result[result.Count - 1] - lo) < HoleEpsilon) result[result.Count - 1] = hi;
                else { result.Add(lo); result.Add(hi); }
            }
            return result;
        }

        private static bool Overlaps(List<float> holes, float minX, float maxX)
        {
            for (int i = 0; i < holes.Count; i += 2)
                if (maxX > holes[i] + HoleEpsilon && minX < holes[i + 1] - HoleEpsilon) return true;
            return false;
        }

        private static RoadPart PartOf(Vector2 uv)
        {
            return (RoadPart)Mathf.RoundToInt(uv.y);
        }

        private static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra != rb) parent[rb] = ra;
        }

        // Sutherland-Hodgman, tek x duzlemi: keepGreater ise x >= plane tutulur, degilse x <= plane. Yon (sarim) korunur.
        private static void ClipX(List<Vector3> p, List<Vector3> nrm, List<Color32> c, List<Vector3> tp, List<Vector3> tn, List<Color32> tc,
            float plane, bool keepGreater)
        {
            tp.Clear(); tn.Clear(); tc.Clear();
            int count = p.Count;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                float di = keepGreater ? p[i].x - plane : plane - p[i].x;
                float dj = keepGreater ? p[j].x - plane : plane - p[j].x;
                bool inI = di >= 0f, inJ = dj >= 0f;
                if (inI) { tp.Add(p[i]); tn.Add(nrm[i]); tc.Add(c[i]); }
                if (inI != inJ)
                {
                    float s = di / (di - dj);
                    Vector3 q = Vector3.Lerp(p[i], p[j], s);
                    q.x = plane;
                    tp.Add(q);
                    tn.Add(Vector3.Lerp(nrm[i], nrm[j], s));
                    tc.Add(Color32.Lerp(c[i], c[j], s));
                }
            }
            p.Clear(); nrm.Clear(); c.Clear();
            p.AddRange(tp); nrm.AddRange(tn); c.AddRange(tc);
        }

        /// <summary>
        /// Halka listesi: 0, length ve desen sinirlari; maxStep'ten uzun aralik esit bolunur. (Deseni olmayan parca da
        /// maxStep'e gore bolunur; egrilme kose basina calistigi icin uzun yuzey alt bolunur.)
        /// </summary>
        public static void Rings(float length, float maxStep, RoadZPattern pattern, float phaseMeters, List<float> result)
        {
            result.Clear();
            List<float> marks = new List<float>(32) { 0f, length };
            if (pattern != null) pattern.Breakpoints(length, phaseMeters, marks);
            marks.Sort();
            float last = float.NegativeInfinity;
            for (int i = 0; i < marks.Count; i++)
            {
                float m = marks[i];
                if (m - last < 1e-4f) continue;
                if (result.Count > 0)
                {
                    float a = result[result.Count - 1];
                    int steps = StepCount(m - a, maxStep);
                    for (int k = 1; k < steps; k++) result.Add(a + (m - a) * k / steps);
                }
                result.Add(m);
                last = m;
            }
            result[result.Count - 1] = length; // length'e 1e-4'ten yakin desen siniri atlanmis olabilir
        }
    }

    /// <summary>Yol kose rengi bolmesi (slot). Renk ThemeData'dan (+ yalniz +-%8 parlaklik turevi); yeni hex yok.</summary>
    public enum RoadSlot : byte { Pink = 0, PinkDark, Cream, CreamDark, Edge, EdgeDark, Lantern, Shade }

    /// <summary>Mesh bolgesi: Surface = yol yuzeyi (y = 0, |x| &lt;= 6); Edge = kenar profili; Under = alt kesit; Prop = ustune konan dekor.</summary>
    public enum RoadPart : byte { Surface = 0, Edge = 1, Under = 2, Prop = 3 }

    /// <summary>Slot -> renk. Pink/Cream/Edge ThemeData alanlari, *Dark = x0,92 (-%8), Lantern = Palette.CoinLight, Shade = ThemeData.CloudShade.</summary>
    public static class RoadPalette
    {
        public const int SlotCount = 8;
        public const float DarkFactor = 0.92f;
        public const float LightFactor = 1.08f;

        public static Color32 Scale(Color32 c, float f)
        {
            return new Color32(ScaleByte(c.r, f), ScaleByte(c.g, f), ScaleByte(c.b, f), 255);
        }

        private static byte ScaleByte(byte v, float f)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v * f), 0, 255);
        }

        public static Color32 Resolve(RoadSlot slot, ThemeData t)
        {
            switch (slot)
            {
                case RoadSlot.Pink: return t.RoadPink;
                case RoadSlot.PinkDark: return Scale(t.RoadPink, DarkFactor);
                case RoadSlot.Cream: return t.RoadCream;
                case RoadSlot.CreamDark: return Scale(t.RoadCream, DarkFactor);
                case RoadSlot.Edge: return t.RoadEdge;
                case RoadSlot.EdgeDark: return Scale(t.RoadEdge, DarkFactor);
                case RoadSlot.Lantern: return Palette.CoinLight;
                default: return t.CloudShade;
            }
        }

        public static Color32[] Table(ThemeData t)
        {
            Color32[] table = new Color32[SlotCount];
            Fill(t, table);
            return table;
        }

        /// <summary>Tabloyu yerinde doldurur (tahsissiz tema adimi icin).</summary>
        public static void Fill(ThemeData t, Color32[] table)
        {
            for (int i = 0; i < SlotCount; i++) table[i] = Resolve((RoadSlot)i, t);
        }

        /// <summary>Izinli renkler: yol uc alani, bulut golgesi, CoinLight ve yol uc alaninin +-%8 turevleri.</summary>
        public static List<Color32> Allowed(ThemeData t)
        {
            List<Color32> list = new List<Color32> { t.RoadPink, t.RoadCream, t.RoadEdge, t.CloudShade, Palette.CoinLight };
            Color32[] roads = { t.RoadPink, t.RoadCream, t.RoadEdge };
            for (int i = 0; i < roads.Length; i++)
            {
                list.Add(Scale(roads[i], DarkFactor));
                list.Add(Scale(roads[i], LightFactor));
            }
            return list;
        }
    }

    /// <summary>
    /// Profil kose yazici: kesit seritleri (halka paylasimli) ve dekor ilkelleri (direk, kubbe, kure, serit, sarkit).
    /// Her kose (slot, parca) uv0'da; renk ToMesh'te slot tablosundan gelir. Yerel z: 0 = parca basi.
    /// </summary>
    public sealed class RoadMeshWriter
    {
        private readonly List<Vector3> _p = new List<Vector3>(512);
        private readonly List<Vector3> _n = new List<Vector3>(512);
        private readonly List<Vector2> _uv = new List<Vector2>(512);
        private readonly List<int> _t = new List<int>(2048);

        public int VertexCount { get { return _p.Count; } }

        private int V(Vector3 p, Vector3 n, RoadSlot slot, RoadPart part)
        {
            _p.Add(p);
            _n.Add(n);
            _uv.Add(new Vector2((float)slot, (float)part));
            return _p.Count - 1;
        }

        // Uc kose: on yuz 'outward' yonune bakar.
        private void Tri(int a, int b, int c, Vector3 outward)
        {
            Vector3 cross = Vector3.Cross(_p[b] - _p[a], _p[c] - _p[a]);
            if (Vector3.Dot(cross, outward) >= 0f) { _t.Add(a); _t.Add(b); _t.Add(c); }
            else { _t.Add(a); _t.Add(c); _t.Add(b); }
        }

        // Dortgen a-b-c-d (cevre sirasi): iki ucgen.
        private void QuadIdx(int a, int b, int c, int d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        /// <summary>Kesit seridi: (a -> b) kesit parcasi z halkalari boyunca; ayni slotlu ardisik aralik kose paylasir.</summary>
        public void Strip(Vector2 a, Vector2 b, IList<float> zs, IList<RoadSlot> slots, RoadPart part)
        {
            Vector2 t = b - a;
            Vector3 n = new Vector3(-t.y, t.x, 0f).normalized;
            int count = zs.Count - 1;
            int i = 0;
            while (i < count)
            {
                int j = i + 1;
                while (j < count && slots[j] == slots[i]) j++;
                int start = _p.Count;
                for (int r = i; r <= j; r++)
                {
                    V(new Vector3(a.x, a.y, zs[r]), n, slots[i], part);
                    V(new Vector3(b.x, b.y, zs[r]), n, slots[i], part);
                }
                for (int r = 0; r < j - i; r++)
                {
                    int q = start + r * 2; // A z0, B z0, A z1, B z1
                    QuadIdx(q, q + 1, q + 3, q + 2, n);
                }
                i = j;
            }
        }

        /// <summary>Duz (tek normalli) dortgen.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, RoadSlot slot, RoadPart part)
        {
            int i0 = V(a, normal, slot, part);
            int i1 = V(b, normal, slot, part);
            int i2 = V(c, normal, slot, part);
            int i3 = V(d, normal, slot, part);
            QuadIdx(i0, i1, i2, i3, normal);
        }

        /// <summary>
        /// Direk (kare kesit): yalniz yoldan gorunen uc yuz (ust, arka -z, yolun ici). z araligi [0, length]'e kirpilir;
        /// arka yuz, direk parcanin icinde basliyorsa yazilir. inwardX: yolun ici -1 (sag direk) ya da +1 (sol direk).
        /// </summary>
        public void Post(float x, float yBase, float yTop, float half, float zCenter, float length, float inwardX, RoadSlot slot)
        {
            float z0 = zCenter - half, z1 = zCenter + half;
            float c0 = Mathf.Max(z0, 0f), c1 = Mathf.Min(z1, length);
            if (c1 - c0 < 1e-4f) return;
            float x0 = x - half, x1 = x + half;
            Quad(new Vector3(x0, yTop, c0), new Vector3(x1, yTop, c0), new Vector3(x1, yTop, c1), new Vector3(x0, yTop, c1),
                Vector3.up, slot, RoadPart.Prop);
            if (z0 >= 0f)
                Quad(new Vector3(x0, yBase, z0), new Vector3(x1, yBase, z0), new Vector3(x1, yTop, z0), new Vector3(x0, yTop, z0),
                    Vector3.back, slot, RoadPart.Prop);
            float xi = inwardX < 0f ? x0 : x1;
            Quad(new Vector3(xi, yBase, c0), new Vector3(xi, yBase, c1), new Vector3(xi, yTop, c1), new Vector3(xi, yTop, c0),
                new Vector3(inwardX, 0f, 0f), slot, RoadPart.Prop);
        }

        /// <summary>Altigen kubbe (yumusak normal, 1 + sides kose): tepe + taban halkasi y = 0. Parca disina tasarsa yazilmaz.</summary>
        public void Dome(float cx, float cz, float radius, float height, int sides, float length, RoadSlot slot)
        {
            if (cz - radius < 0f || cz + radius > length) return;
            int apex = V(new Vector3(cx, height, cz), Vector3.up, slot, RoadPart.Prop);
            int ring0 = _p.Count;
            for (int i = 0; i < sides; i++)
            {
                float th = i * Mathf.PI * 2f / sides;
                Vector3 dir = new Vector3(Mathf.Cos(th), 0f, Mathf.Sin(th));
                V(new Vector3(cx + dir.x * radius, 0f, cz + dir.z * radius), (dir * 0.6f + Vector3.up).normalized, slot, RoadPart.Prop);
            }
            for (int i = 0; i < sides; i++)
                Tri(apex, ring0 + i, ring0 + (i + 1) % sides, Vector3.up);
        }

        /// <summary>Kure (enlem halkalari -45/0/+45, yumusak normal): 2 + 3 * sides kose.</summary>
        public void Sphere(Vector3 center, float radius, int sides, RoadSlot slot)
        {
            int top = V(center + Vector3.up * radius, Vector3.up, slot, RoadPart.Prop);
            float[] lat = { 45f, 0f, -45f };
            int[] first = new int[lat.Length];
            for (int r = 0; r < lat.Length; r++)
            {
                first[r] = _p.Count;
                float la = lat[r] * Mathf.Deg2Rad;
                for (int i = 0; i < sides; i++)
                {
                    float th = i * Mathf.PI * 2f / sides;
                    Vector3 dir = new Vector3(Mathf.Cos(la) * Mathf.Cos(th), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Sin(th));
                    V(center + dir * radius, dir, slot, RoadPart.Prop);
                }
            }
            int bottom = V(center - Vector3.up * radius, Vector3.down, slot, RoadPart.Prop);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Tri(top, first[0] + i, first[0] + j, _p[first[0] + i] - center);
                for (int r = 0; r < 2; r++)
                {
                    int a = first[r] + i, b = first[r] + j, c = first[r + 1] + j, d = first[r + 1] + i;
                    QuadIdx(a, b, c, d, _p[a] + _p[c] - 2f * center);
                }
                Tri(bottom, first[2] + i, first[2] + j, _p[first[2] + i] - center);
            }
        }

        /// <summary>Dikey serit (ip): (z, y) noktalari x duzleminde, yukseklik height asagi; normal (inwardX, 0, 0).</summary>
        public void Ribbon(IList<Vector2> zy, float x, float height, float inwardX, RoadSlot slot)
        {
            Vector3 n = new Vector3(inwardX, 0f, 0f);
            int prevTop = -1, prevBottom = -1;
            for (int i = 0; i < zy.Count; i++)
            {
                int top = V(new Vector3(x, zy[i].y, zy[i].x), n, slot, RoadPart.Prop);
                int bottom = V(new Vector3(x, zy[i].y - height, zy[i].x), n, slot, RoadPart.Prop);
                if (prevTop >= 0) QuadIdx(prevTop, prevBottom, bottom, top, n);
                prevTop = top;
                prevBottom = bottom;
            }
        }

        /// <summary>
        /// Dalgali kapak (scallop): (z, yukseklik) ornekleri boyunca, x0 (iceri) .. x1 (disari) arasinda catı kesitli serit:
        /// kenarlar baseY'de, orta (tepe) baseY + h. Ornek basina 3 kose, yumusak normal; ortak koseler.
        /// </summary>
        public void Ridge(IList<Vector2> zh, float x0, float x1, float baseY, RoadSlot slot)
        {
            float xm = 0.5f * (x0 + x1);
            int prev = -1;
            for (int i = 0; i < zh.Count; i++)
            {
                float lo = i > 0 ? (zh[i].y - zh[i - 1].y) / (zh[i].x - zh[i - 1].x) : 0f;
                float hi = i + 1 < zh.Count ? (zh[i + 1].y - zh[i].y) / (zh[i + 1].x - zh[i].x) : 0f;
                float slope = 0.5f * (lo + hi);
                int a = V(new Vector3(x0, baseY, zh[i].x), new Vector3(-0.7f, 1f, -slope).normalized, slot, RoadPart.Prop);
                int b = V(new Vector3(xm, baseY + zh[i].y, zh[i].x), new Vector3(0f, 1f, -slope).normalized, slot, RoadPart.Prop);
                int c = V(new Vector3(x1, baseY, zh[i].x), new Vector3(0.7f, 1f, -slope).normalized, slot, RoadPart.Prop);
                if (prev >= 0)
                {
                    QuadIdx(prev, prev + 1, b, a, Vector3.up);
                    QuadIdx(prev + 1, prev + 2, c, b, Vector3.up);
                }
                prev = a;
            }
        }

        /// <summary>Sarkit perdesi: x duzleminde count adet asagi bakan ucgen (testere); ortak ust koseler. normal (outX, 0, 0).</summary>
        public void Curtain(float x, float topY, float depth, float z0, float spacing, int count, float outX, RoadSlot slot)
        {
            Vector3 n = new Vector3(outX, 0f, 0f);
            int firstTop = _p.Count;
            for (int i = 0; i <= count; i++) V(new Vector3(x, topY, z0 + i * spacing), n, slot, RoadPart.Prop);
            int firstTip = _p.Count;
            for (int i = 0; i < count; i++) V(new Vector3(x, topY - depth, z0 + (i + 0.5f) * spacing), n, slot, RoadPart.Prop);
            for (int i = 0; i < count; i++) Tri(firstTop + i, firstTip + i, firstTop + i + 1, n);
        }

        public Mesh ToMesh(string name, ThemeData theme)
        {
            Color32[] table = RoadPalette.Table(theme);
            Color32[] colors = new Color32[_p.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = RoadMeshBuilder.Tinted(table[(int)_uv[i].x], (RoadPart)Mathf.RoundToInt(_uv[i].y));
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(_p);
            mesh.SetNormals(_n);
            mesh.colors32 = colors;
            mesh.SetUVs(0, _uv);
            mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Periyodik dekor konumlari (yerel z): dunya konumu offset + n * period, yerel = dunya - phase. [-margin, length + margin]
        /// icindekiler artan sirada result'a eklenir (result onceden temizlenir).
        /// </summary>
        public static void Positions(List<float> result, float period, float offset, float phase, float length, float margin)
        {
            result.Clear();
            int n = Mathf.CeilToInt((phase - offset - margin) / period - 1e-4f);
            for (; ; n++)
            {
                float local = offset + n * period - phase;
                if (local > length + margin + 1e-4f) break;
                result.Add(local);
            }
        }
    }
}
