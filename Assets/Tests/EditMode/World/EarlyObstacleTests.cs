using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Bolge 1 (Sabah) engel derileri yenilendi (2026-12-01, kullanici: "oyunun basindaki engeller kotu duz blok"):
    /// Block = lokum yigini, Low = marshmallow ayakli seker cubugu cit, High = seker direkli bulut perde.
    /// Kanit: collider olculeri ESKISIYLE birebir (oynanis/gecilebilirlik ayni), kose butcesi eski mesh'in 1,5 kati,
    /// tek renderer + tek pasli kabuk malzemesi (draw call artisi yok), durus canliligi yalniz gorsel cocukta
    /// (kok ve collider kimildamaz), hareketi azaltta yok. Havuz sifirlamasi ve draw call: PlayMode EarlyObstaclePlayTests.
    /// </summary>
    public class EarlyObstacleTests
    {
        // Eski Sabah mesh kose sayilari (73427fe'deki BuildBlock/BuildLow/BuildHigh biyom 0): Block RoundedBox seg 8 = 6*8*8*4;
        // Low RoundedBox seg 12 = 6*12*12*4 + 2 krem nokta (2*8*4); High 10 direk + 5 kiris kuresi (5 halka x 8 kenar x 4)
        // + 2 sarkan (6 x 10 x 4) + golge dortgeni.
        public const int OldBlockVertices = 1536;
        public const int OldLowVertices = 3584;
        public const int OldHighVertices = 2884;
        public const float VertexBudgetFactor = 1.5f;

        private static readonly ObstacleKind[] Kinds = { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High };

        private readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _made) if (go != null) Object.DestroyImmediate(go);
            _made.Clear();
            MotionSettings.Set(false, persist: false);
        }

        private GameObject Make(ObstacleKind kind)
        {
            GameObject go = ObstacleFactory.Create(kind, 0);
            _made.Add(go);
            return go;
        }

        // Eski kutu (73427fe ObstacleFactory.SetBox): boyut ve merkez, kok yerel.
        private static void OldBox(ObstacleKind kind, out Vector3 size, out Vector3 center)
        {
            switch (kind)
            {
                case ObstacleKind.Block: size = new Vector3(3.4f, 2.5f, 1.6f); center = new Vector3(0f, 1.25f, 0.8f); return;
                case ObstacleKind.Low: size = new Vector3(3.4f, 0.8f, 0.7f); center = new Vector3(0f, 0.4f, 0.35f); return;
                default: size = new Vector3(3.4f, 0.8f, 0.6f); center = new Vector3(0f, 1.6f, 0.3f); return;
            }
        }

        [Test]
        public void SabahColliders_AreIdenticalToOld()
        {
            foreach (ObstacleKind k in Kinds)
            {
                GameObject go = Make(k);
                BoxCollider[] boxes = go.GetComponentsInChildren<BoxCollider>(true);
                Assert.AreEqual(1, boxes.Length, k + ": tek collider");
                Assert.AreSame(go, boxes[0].gameObject, k + ": collider kokte (CollisionDetection etiketi kokte okur)");
                Assert.IsTrue(boxes[0].isTrigger, k + " trigger");
                Assert.AreEqual(ObstacleFactory.ObstacleTag, go.tag, k + " etiket");
                Vector3 size, center;
                OldBox(k, out size, out center);
                Assert.AreEqual(size.ToString("F4"), boxes[0].size.ToString("F4"), k + " boyut eskiyle birebir");
                Assert.AreEqual(center.ToString("F4"), boxes[0].center.ToString("F4"), k + " merkez eskiyle birebir");
            }
        }

        [Test]
        public void SabahMeshes_StayWithinOneAndAHalfTimesOldVertexCount()
        {
            int[] old = { OldBlockVertices, OldLowVertices, OldHighVertices };
            for (int i = 0; i < Kinds.Length; i++)
            {
                Mesh m = ObstacleFactory.GetMesh(Kinds[i], 0);
                Assert.Greater(m.vertexCount, 0);
                Assert.LessOrEqual(m.vertexCount, Mathf.FloorToInt(old[i] * VertexBudgetFactor),
                    Kinds[i] + " kose butcesi (eski " + old[i] + " x 1,5), olcu " + m.vertexCount);
                Debug.Log("[EARLY] " + Kinds[i] + " kose " + m.vertexCount + " / eski " + old[i]);
            }
        }

        [Test]
        public void SabahObstacles_OneRenderer_SinglePassShellMaterial()
        {
            foreach (ObstacleKind k in Kinds)
            {
                Renderer[] rs = Make(k).GetComponentsInChildren<Renderer>(true);
                Assert.AreEqual(1, rs.Length, k + ": tek renderer (draw call artisi yok)");
                Assert.AreSame(OutlineShell.Material, rs[0].sharedMaterial, k + ": paylasilan tek pasli kabuk malzemesi");
                if (Shader.Find(OutlineShell.ShaderName) != null)
                    Assert.AreEqual(1, rs[0].sharedMaterial.passCount, k + ": tek pas");
                Mesh m = rs[0].GetComponent<MeshFilter>().sharedMesh;
                Assert.AreSame(ObstacleFactory.GetMesh(k, 0), m, k + ": paylasilan mesh");
                int shell = 0;
                foreach (Color32 c in m.colors32) if (OutlineShell.IsShell(c)) shell++;
                Assert.Greater(shell, m.vertexCount / 3, k + ": kontur kabugu mesh'e pisirilmis");
            }
            // Diger biyomlarin derileri DEGISMEDI: eski iki pasli konturlu malzeme, mesh kokte.
            for (int b = 1; b < ZoneRules.BiomeCount; b++)
                foreach (ObstacleKind k in Kinds)
                {
                    GameObject go = ObstacleFactory.Create(k, b);
                    _made.Add(go);
                    Assert.AreSame(WorldMaterials.Outlined, go.GetComponent<MeshRenderer>().sharedMaterial, k + " b" + b);
                    Assert.IsNull(go.GetComponent<ObstacleIdle>(), k + " b" + b + ": durus hareketi yalniz Sabah");
                }
        }

        // Okunurluk: gorsel collider'in kapladigi hacmi tasir (Block dolu ve yuksek, Low alcak, High'in sarkan ucu kafa hizasinda).
        [Test]
        public void SabahSilhouettes_ReadAsTheirAction()
        {
            Bounds block = BodyBounds(ObstacleFactory.GetMesh(ObstacleKind.Block, 0));
            Assert.GreaterOrEqual(block.size.x, 3.2f, "Block serit genisliginde");
            Assert.LessOrEqual(block.size.x, 3.8f);
            Assert.GreaterOrEqual(block.max.y, 2.3f, "Block yuksek");
            Assert.LessOrEqual(block.min.y, 0.15f, "Block yere oturur");

            Bounds low = BodyBounds(ObstacleFactory.GetMesh(ObstacleKind.Low, 0));
            Assert.LessOrEqual(low.max.y, WorldLayout.LowHeight + 0.02f, "Low alcak (zipla)");
            Assert.GreaterOrEqual(low.max.y, WorldLayout.LowHeight - 0.1f);
            Assert.GreaterOrEqual(low.size.x, 3.2f, "Low serit genisliginde");

            Bounds high = BodyBounds(ObstacleFactory.GetMesh(ObstacleKind.High, 0));
            Assert.GreaterOrEqual(high.size.x, 3.2f, "High serit genisliginde");
            Assert.GreaterOrEqual(high.max.y, WorldLayout.HighTop, "High kemeri yukarida");
            float tip = LowestHanging(ObstacleFactory.GetMesh(ObstacleKind.High, 0));
            Assert.LessOrEqual(tip, 1.0f, "sarkan uc kafa hizasina iner (egil)");
            Assert.Greater(tip, 0.85f, "sarkan uc kosuyu kapatmaz");
        }

        // Kabuk ve yere yatik isaretler (y <= 0,035) haric govde sinirlari.
        private static Bounds BodyBounds(Mesh m)
        {
            Vector3[] v = m.vertices;
            Color32[] c = m.colors32;
            bool any = false;
            Bounds b = new Bounds();
            for (int i = 0; i < v.Length; i++)
            {
                if (OutlineShell.IsShell(c[i])) continue;
                if (v[i].y <= 0.035f) continue; // yolda krem noktalar ve golge seridi
                if (!any) { b = new Bounds(v[i], Vector3.zero); any = true; }
                else b.Encapsulate(v[i]);
            }
            return b;
        }

        // Direklerin (|x| > 1,3) disindaki ve yerin (y > 0,1) ustundeki en alcak govde noktasi.
        private static float LowestHanging(Mesh m)
        {
            Vector3[] v = m.vertices;
            float min = float.MaxValue;
            foreach (Vector3 p in v)
                if (Mathf.Abs(p.x) < 1.3f && p.y > 0.1f) min = Mathf.Min(min, p.y);
            return min;
        }

        [Test]
        public void Idle_MovesOnlyTheVisual_ColliderAndRootStayPut()
        {
            foreach (ObstacleKind k in Kinds)
            {
                GameObject go = Make(k);
                go.transform.position = new Vector3(4f, 0f, 120f);
                ObstacleIdle idle = go.GetComponent<ObstacleIdle>();
                Assert.IsNotNull(idle, k + ": durus hareketi");
                BoxCollider box = go.GetComponent<BoxCollider>();
                Bounds before = box.bounds;
                Vector3 rootPos = go.transform.position;
                Vector3 rootScale = go.transform.localScale;
                float maxDev = 0f, minDev = 0f;
                for (int i = 0; i < 600; i++)
                {
                    idle.Step(1f / 60f, false);
                    float dev = idle.Visual.localScale.y - 1f;
                    maxDev = Mathf.Max(maxDev, dev);
                    minDev = Mathf.Min(minDev, dev);
                    Assert.AreEqual(rootPos, go.transform.position, k + " kok yerinde");
                    Assert.AreEqual(rootScale, go.transform.localScale, k + " kok olcegi ayni");
                }
                Assert.AreEqual(before.ToString("F5"), box.bounds.ToString("F5"), k + ": collider dunyada kimildamadi");
                Assert.Greater(maxDev, idle.Amplitude * 0.5f, k + ": nefes gorunur (hareket var)");
                Assert.LessOrEqual(maxDev, idle.Amplitude + 1e-4f, k + ": abartisiz (genlik siniri)");
                Assert.GreaterOrEqual(minDev, -idle.Amplitude - 1e-4f);
                Assert.LessOrEqual(idle.Amplitude, 0.03f, k + ": nefes en cok %3");
                // Hacim korunur: yanlar ters yonde yarim oranda.
                float sy = idle.Visual.localScale.y - 1f, sx = idle.Visual.localScale.x - 1f;
                Assert.AreEqual(-0.5f * sy, sx, 1e-4f, k + ": hacim korunur");
            }
        }

        [Test]
        public void Idle_IsAFunctionOfModelTime_FrameRateIndependent()
        {
            GameObject a = Make(ObstacleKind.Block);
            GameObject b = Make(ObstacleKind.Block);
            a.transform.position = b.transform.position = new Vector3(0f, 0f, 57f);
            ObstacleIdle ia = a.GetComponent<ObstacleIdle>(), ib = b.GetComponent<ObstacleIdle>();
            for (int i = 0; i < 30; i++) ia.Step(1f / 30f, false);
            for (int i = 0; i < 144; i++) ib.Step(1f / 144f, false);
            Assert.AreEqual(ia.Visual.localScale.y, ib.Visual.localScale.y, 1e-4f, "30 Hz ve 144 Hz ayni poz (kapali cozum)");
        }

        [Test]
        public void Idle_ReducedMotion_RestsAtIdentity()
        {
            foreach (ObstacleKind k in Kinds)
            {
                ObstacleIdle idle = Make(k).GetComponent<ObstacleIdle>();
                for (int i = 0; i < 40; i++) idle.Step(1f / 60f, false);
                idle.Step(1f / 60f, true);
                Assert.AreEqual(Vector3.one, idle.Visual.localScale, k + ": hareketi azaltta dinlenmede");
                for (int i = 0; i < 100; i++) idle.Step(1f / 60f, true);
                Assert.AreEqual(Vector3.one, idle.Visual.localScale, k + ": hareketi azaltta hic kimildamaz");
            }
        }

        // ------------------------------------------------------------------ renk ayrimi (CIEDE2000; uretimden bagimsiz)

        /// <summary>CIEDE2000 (sRGB D65 -> Lab), Sharma 2005 formulu.</summary>
        public static double DeltaE00(Color32 a, Color32 b)
        {
            double[] x = Lab(a), y = Lab(b);
            double L1 = x[0], a1 = x[1], b1 = x[2], L2 = y[0], a2 = y[1], b2 = y[2];
            double C1 = System.Math.Sqrt(a1 * a1 + b1 * b1), C2 = System.Math.Sqrt(a2 * a2 + b2 * b2);
            double Cm = (C1 + C2) / 2, Cm7 = System.Math.Pow(Cm, 7);
            double G = 0.5 * (1 - System.Math.Sqrt(Cm7 / (Cm7 + System.Math.Pow(25, 7))));
            double a1p = (1 + G) * a1, a2p = (1 + G) * a2;
            double C1p = System.Math.Sqrt(a1p * a1p + b1 * b1), C2p = System.Math.Sqrt(a2p * a2p + b2 * b2);
            double h1p = Hue(b1, a1p), h2p = Hue(b2, a2p);
            double dLp = L2 - L1, dCp = C2p - C1p, dhp;
            if (C1p * C2p == 0) dhp = 0;
            else if (System.Math.Abs(h2p - h1p) <= 180) dhp = h2p - h1p;
            else if (h2p - h1p > 180) dhp = h2p - h1p - 360;
            else dhp = h2p - h1p + 360;
            double dHp = 2 * System.Math.Sqrt(C1p * C2p) * System.Math.Sin(Rad(dhp / 2));
            double Lpm = (L1 + L2) / 2, Cpm = (C1p + C2p) / 2, hpm;
            if (C1p * C2p == 0) hpm = h1p + h2p;
            else if (System.Math.Abs(h1p - h2p) <= 180) hpm = (h1p + h2p) / 2;
            else if (h1p + h2p < 360) hpm = (h1p + h2p + 360) / 2;
            else hpm = (h1p + h2p - 360) / 2;
            double T = 1 - 0.17 * System.Math.Cos(Rad(hpm - 30)) + 0.24 * System.Math.Cos(Rad(2 * hpm))
                       + 0.32 * System.Math.Cos(Rad(3 * hpm + 6)) - 0.20 * System.Math.Cos(Rad(4 * hpm - 63));
            double dTheta = 30 * System.Math.Exp(-System.Math.Pow((hpm - 275) / 25, 2));
            double Cpm7 = System.Math.Pow(Cpm, 7);
            double Rc = 2 * System.Math.Sqrt(Cpm7 / (Cpm7 + System.Math.Pow(25, 7)));
            double Sl = 1 + 0.015 * (Lpm - 50) * (Lpm - 50) / System.Math.Sqrt(20 + (Lpm - 50) * (Lpm - 50));
            double Sc = 1 + 0.045 * Cpm, Sh = 1 + 0.015 * Cpm * T;
            double Rt = -System.Math.Sin(Rad(2 * dTheta)) * Rc;
            return System.Math.Sqrt(System.Math.Pow(dLp / Sl, 2) + System.Math.Pow(dCp / Sc, 2) + System.Math.Pow(dHp / Sh, 2)
                                    + Rt * (dCp / Sc) * (dHp / Sh));
        }

        private static double Rad(double d) { return d * System.Math.PI / 180; }

        private static double Hue(double b, double a)
        {
            if (a == 0 && b == 0) return 0;
            double h = System.Math.Atan2(b, a) * 180 / System.Math.PI;
            return h < 0 ? h + 360 : h;
        }

        private static double Lin(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : System.Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        private static double F(double t)
        {
            return t > 216.0 / 24389 ? System.Math.Pow(t, 1.0 / 3) : (24389.0 / 27 * t + 16) / 116;
        }

        private static double[] Lab(Color32 c)
        {
            double r = Lin(c.r), g = Lin(c.g), bl = Lin(c.b);
            double X = (0.4124564 * r + 0.3575761 * g + 0.1804375 * bl) / 0.95047;
            double Y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * bl;
            double Z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * bl) / 1.08883;
            double fx = F(X), fy = F(Y), fz = F(Z);
            return new[] { 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz) };
        }

        [Test]
        public void DeltaE00_KnownValues()
        {
            Assert.AreEqual(0.0, DeltaE00(Palette.RoadCream, Palette.RoadCream), 1e-6);
            Assert.AreEqual(100.0, DeltaE00(new Color32(0, 0, 0, 255), new Color32(255, 255, 255, 255)), 0.05, "siyah-beyaz");
        }

        // Mesh'in govde (kabuk degil) kose renkleri, bir filtreyle.
        private static HashSet<Color32> BodyColors(Mesh m, System.Func<Vector3, bool> where)
        {
            var set = new HashSet<Color32>();
            Vector3[] v = m.vertices;
            Color32[] c = m.colors32;
            for (int i = 0; i < v.Length; i++)
                if (!OutlineShell.IsShell(c[i]) && where(v[i])) set.Add(c[i]);
            return set;
        }

        [Test]
        public void Low_RailColors_StandOutFromCreamRoadStripes()
        {
            Mesh m = ObstacleFactory.GetMesh(ObstacleKind.Low, 0);
            HashSet<Color32> rail = BodyColors(m, p => p.y > 0.2f);
            Assert.Greater(rail.Count, 1);
            foreach (Color32 c in rail)
                foreach (Color32 road in new[] { Palette.RoadCream, Bendrunner.Theme.ThemeData.At(0).RoadCream })
                    Assert.GreaterOrEqual(DeltaE00(c, road), 20.0, "Low cubuk rengi " + c + " krem serit " + road + " ile karisir");
        }

        [Test]
        public void High_Drops_StandOutFromRoad()
        {
            Mesh m = ObstacleFactory.GetMesh(ObstacleKind.High, 0);
            HashSet<Color32> drops = BodyColors(m, p => Mathf.Abs(p.x) < 1.3f && p.y > 0.1f && p.y < 1.38f);
            Assert.Greater(drops.Count, 0, "sarkan damla var");
            Bendrunner.Theme.ThemeData t = Bendrunner.Theme.ThemeData.At(0);
            foreach (Color32 c in drops)
                foreach (Color32 road in new[] { Palette.RoadPink, Palette.RoadCream, t.RoadPink, t.RoadCream })
                    Assert.GreaterOrEqual(DeltaE00(c, road), 30.0, "High damla rengi " + c + " yol " + road + " ile karisir");
        }

        [Test]
        public void Block_TopIsNotAPlatform_AndDiffersFromGreenTops()
        {
            Mesh m = ObstacleFactory.GetMesh(ObstacleKind.Block, 0);
            Vector3[] v = m.vertices;
            Vector3[] n = m.normals;
            Color32[] c = m.colors32;
            int up = 0, cream = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (OutlineShell.IsShell(c[i]) || n[i].y < 0.7f || v[i].y < 2f) continue;
                up++;
                if (DeltaE00(c[i], Palette.RoadCream) < 5.0) cream++;
            }
            Assert.Greater(up, 0);
            Assert.LessOrEqual(cream, up * 0.4f, "ust yuzun cogu duz lavanta (krem yalniz on kenar parlamasi): " + cream + "/" + up);
            // Yesil ustlu nesnelerle ayrisma (paletin yesilleriyle olculur).
            foreach (Color32 col in BodyColors(m, p => p.y > 2f))
                foreach (Color32 green in new[] { Palette.Accent, Palette.IslandGrass })
                    Assert.GreaterOrEqual(DeltaE00(col, green), 20.0, "Block ust rengi " + col + " yesil " + green);
        }

        // Kabuklu mesh <=> tek pasli kabuk malzemesi (Drop dahil her tur, her biyom): kabuk koseleri yanlis shader'la cizilmez.
        [Test]
        public void ShellMesh_AlwaysPairsWithShellMaterial_AllKindsAllBiomes()
        {
            foreach (ObstacleKind k in (ObstacleKind[])System.Enum.GetValues(typeof(ObstacleKind)))
            {
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    GameObject go = ObstacleFactory.Create(k, b);
                    _made.Add(go);
                    MeshFilter mf = go.GetComponentInChildren<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    bool shell = false;
                    foreach (Color32 col in mf.sharedMesh.colors32) if (OutlineShell.IsShell(col)) { shell = true; break; }
                    Material mat = mf.GetComponent<MeshRenderer>().sharedMaterial;
                    if (shell) Assert.AreSame(OutlineShell.Material, mat, k + " b" + b + ": kabuklu mesh tek pasli kabuk malzemesiyle");
                    else Assert.AreNotSame(OutlineShell.Material, mat, k + " b" + b + ": kabuksuz mesh kabuk malzemesi almaz");
                }
            }
            GameObject drop = ObstacleFactory.Create(ObstacleKind.Drop, 0);
            _made.Add(drop);
            Assert.AreSame(OutlineShell.Material, drop.GetComponent<MeshRenderer>().sharedMaterial, "Drop b0 (Block mesh'i) kabuk malzemesi");
        }

        // ------------------------------------------------------------------ diger deriler degismedi

        /// <summary>Mesh icerik karmasi (FNV-1a): konum (mm), normal (x1000), renk, ucgen sirasi. Uretimden bagimsiz parmak izi.</summary>
        public static uint Fingerprint(Mesh m)
        {
            uint h = 2166136261u;
            System.Action<int> mix = v => { unchecked { h = (h ^ (uint)v) * 16777619u; } };
            foreach (Vector3 p in m.vertices) { mix(Mathf.RoundToInt(p.x * 1000f)); mix(Mathf.RoundToInt(p.y * 1000f)); mix(Mathf.RoundToInt(p.z * 1000f)); }
            foreach (Vector3 n in m.normals) { mix(Mathf.RoundToInt(n.x * 1000f)); mix(Mathf.RoundToInt(n.y * 1000f)); mix(Mathf.RoundToInt(n.z * 1000f)); }
            foreach (Color32 c in m.colors32) mix(c.r | (c.g << 8) | (c.b << 16) | (c.a << 24));
            foreach (int t in m.triangles) mix(t);
            return h;
        }

        // main 73427fe'de olculdu (ayni Fingerprint fonksiyonu): Sabah Block/Low/High
        // DISINDAKI her tur x biyom mesh'i birebir ayni kalmali (kose sayisi + icerik karmasi).
        private static readonly (string kind, int biome, int vertices, uint hash)[] MainMeshes =
        {
            ("SpringPad", 0, 1492, 0xFD0C67AFu),
            ("Ramp", 0, 572, 0xB1F319BBu),
            ("SwingBar", 0, 608, 0x9659627Du),
            ("BoostPad", 0, 20, 0x90E4A4C3u),
            ("Gap", 0, 656, 0xDEC39351u),
            ("Tunnel", 0, 2572, 0x3598744Bu),
            ("Block", 1, 520, 0x37114AE5u),
            ("Low", 1, 856, 0xBD69F26Du),
            ("High", 1, 1244, 0xE137A86Bu),
            ("SpringPad", 1, 1492, 0xE0DE6FAFu),
            ("Ramp", 1, 572, 0xF0F1F7BBu),
            ("SwingBar", 1, 608, 0x9659627Du),
            ("BoostPad", 1, 20, 0x90E4A4C3u),
            ("Gap", 1, 656, 0xB4F88A91u),
            ("Tunnel", 1, 2572, 0x9D45F04Bu),
            ("Block", 2, 408, 0xACB4FEBDu),
            ("Low", 2, 728, 0xE61E86B5u),
            ("High", 2, 1900, 0x6D94554Bu),
            ("SpringPad", 2, 1492, 0x5511F3AFu),
            ("Ramp", 2, 572, 0x0842A7BBu),
            ("SwingBar", 2, 608, 0x9659627Du),
            ("BoostPad", 2, 20, 0x90E4A4C3u),
            ("Gap", 2, 656, 0xC5806E71u),
            ("Tunnel", 2, 2572, 0x6DE4484Bu),
            ("Block", 3, 120, 0xC85CF2EDu),
            ("Low", 3, 608, 0xA57CCFC5u),
            ("High", 3, 1160, 0xD79A5E41u),
            ("SpringPad", 3, 1492, 0x13A6502Fu),
            ("Ramp", 3, 572, 0xAF901B93u),
            ("SwingBar", 3, 608, 0x9659627Du),
            ("BoostPad", 3, 20, 0x90E4A4C3u),
            ("Gap", 3, 656, 0xBCD0B5F9u),
            ("Tunnel", 3, 2572, 0x8CAF4753u),
            ("Block", 4, 792, 0x418FB335u),
            ("Low", 4, 560, 0x6EF08F1Du),
            ("High", 4, 1932, 0xABC22D3Bu),
            ("SpringPad", 4, 1492, 0x0CAC0467u),
            ("Ramp", 4, 572, 0x15F6015Fu),
            ("SwingBar", 4, 608, 0x9659627Du),
            ("BoostPad", 4, 20, 0x90E4A4C3u),
            ("Gap", 4, 656, 0xB21B0815u),
            ("Tunnel", 4, 2572, 0xA7FEF393u),
        };

        [Test]
        public void OtherSkins_AreByteIdenticalToMain()
        {
            foreach (var e in MainMeshes)
            {
                ObstacleKind k = (ObstacleKind)System.Enum.Parse(typeof(ObstacleKind), e.kind);
                Mesh m = ObstacleFactory.GetMesh(k, e.biome);
                Assert.AreEqual(e.vertices, m.vertexCount, e.kind + " b" + e.biome + " kose sayisi");
                Assert.AreEqual(e.hash.ToString("X8"), Fingerprint(m).ToString("X8"), e.kind + " b" + e.biome + " icerik karmasi");
            }
        }
    }
}
