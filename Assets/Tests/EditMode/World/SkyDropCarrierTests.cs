using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.SkyDrop
{
    /// <summary>
    /// Tasarim ayari 2026-11-30 (engeller ucaktan dusmeli): her Drop ve hediye gorunur bir tasiyicidan birakilir.
    /// Rota CarrierPath (yalniz oyuncu uzakligina bagli), kargo birakma aninda dusen nesneyle ayni yerde/olcekte,
    /// tasiyici kadrajin ust bandinda, oyun nesnelerini ortmez, ReducedMotion'da duz cizgi.
    /// </summary>
    public class SkyDropCarrierTests
    {
        private const float Dt = SkyRig.Dt;

        // Her biyomda (dongu dahil): her telegraph bir tasiyici birakmasidir; birakma karesinde govde hedef seridin ustunde,
        // kargo nesnenin dogdugu yerde. Kirilma (MUTASYON): StartFall'da tasiyici sarti kaldirilinca (ucaksiz Drop) sayac
        // esitligi; birakma hizalamasi (Anchor) kaldirilinca ofset assert'i kirmizi.
        [TestCase(0, 7.8f)]
        [TestCase(0, 12f)]
        [TestCase(1, 16f)]
        [TestCase(2, 24f)]
        [TestCase(3, 12f)]
        [TestCase(4, 20f)]
        [TestCase(5, 31.2f)]
        public void EveryDrop_ReleasedByVisibleCarrier_AlignedOverLane(int biome, float v)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(biome, 100000f), -100f);
                float z = 200f;
                for (int k = 0; k < 6; k++) { rig.Dir.OnChunkSpawned(SkyRig.DropChunk(biome, k % 3), z); z += 4f * 19f; }
                int guard = 0, sawCarrying = 0;
                while (rig.Dir.LandedCount < 6 && guard++ < 60000)
                {
                    int before = rig.Dir.TelegraphCount;
                    rig.Step(v);
                    if (rig.Dir.CarryingFlyers > 0) sawCarrying++;
                    if (rig.Dir.TelegraphCount > before)
                    {
                        FlyerBody f = rig.Dir.FlyerAt(rig.Dir.LastReleaseFlyer);
                        Assert.IsTrue(f.Active && f.Exiting && f.Renderer.enabled, "birakan tasiyici gorunur");
                        Assert.AreEqual(FlyerFactory.CarrierOfBiome(biome), f.Kind);
                        Assert.IsFalse(f.CargoVisible, "kargo birakildi");
                    }
                }
                Assert.AreEqual(6, rig.Dir.LandedCount);
                Assert.AreEqual(rig.Dir.TelegraphCount, rig.Dir.CarrierDropReleases, "her Drop bir tasiyicidan");
                Assert.AreEqual(0, rig.Dir.CarrierlessSkips);
                // Birakma kosulu kare adiminda yakalanir: en cok bir karelik yol (v x dt) kadar rota ilerlemis olabilir.
                float step = v * Dt;
                Assert.Less(rig.Dir.MaxReleaseOffsetX, CarrierPath.LateralPerMeter * step + 0.01f, "birakmada govde hedef seridin ustunde");
                Assert.Less(rig.Dir.MaxReleaseCargoGap, step + 0.02f, "kargo nesnenin dogdugu yukseklikte (en cok bir karelik yol)");
                Assert.Greater(sawCarrying, 30, "tasiyici birakmadan once kargoyla gorunur ucar");
            }
        }

        // Hediye de tasiyicidan: birakmada kutu kargo olceginde baslar, yayla 1'e acilir.
        [Test]
        public void Gift_ReleasedByCarrier_StartsAtCargoScale_OpensToOne()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0), 300f, new ChunkEvents { Gift = true });
                int guard = 0;
                bool carried = false;
                while (!rig.Dir.Gift.InUse && guard++ < 6000) { rig.Step(12f); if (rig.Dir.CarryingFlyers > 0) carried = true; }
                Assert.IsTrue(carried, "hediye kargo olarak tasindi");
                Assert.AreEqual(1, rig.Dir.CarrierGiftReleases);
                Assert.AreEqual(SkyDropDirector.GiftReleaseScale, rig.Dir.Gift.transform.localScale.x, 0.05f, "kargo olceginde baslar");
                rig.Run(12f, 90);
                Assert.AreEqual(1f, rig.Dir.Gift.transform.localScale.x, 0.03f, "parasut acilir");
            }
        }

        // Uzakliga bagli: ayni hizda 30/60/144 Hz kare hiziyla ayni oyuncu z'sinde tasiyici pozu ayni.
        [Test]
        public void CarrierPose_DependsOnDistanceNotFrameRate()
        {
            float[] hz = { 30f, 60f, 144f };
            var poses = new List<Vector3>[hz.Length];
            for (int h = 0; h < hz.Length; h++)
            {
                poses[h] = new List<Vector3>();
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 0), 200f);
                    float z = 100f, v = 14f, dt = 1f / hz[h];
                    float[] marks = { 160f, 170f, 178f, 182f, 186f, 195f };
                    int m = 0;
                    while (m < marks.Length)
                    {
                        float next = Mathf.Min(z + v * dt, marks[m]);
                        float step = (next - z) / v;
                        z = next;
                        rig.Dir.Tick(z, v, step);
                        if (Mathf.Abs(z - marks[m]) < 1e-4f)
                        {
                            FlyerBody f = null;
                            for (int i = 0; i < 2; i++) if (rig.Dir.FlyerAt(i).Active && rig.Dir.FlyerAt(i).Owned) f = rig.Dir.FlyerAt(i);
                            Assert.IsNotNull(f, "tasiyici var (z " + marks[m] + ")");
                            poses[h].Add(f.Transform.position);
                            m++;
                        }
                    }
                }
            }
            for (int i = 0; i < poses[0].Count; i++)
                for (int h = 1; h < hz.Length; h++)
                    Assert.Less((poses[h][i] - poses[0][i]).magnitude, 0.02f, "ayni uzaklik = ayni poz (" + hz[h] + " Hz, ornek " + i + ")");
        }

        // Kamera (SceneBuilder) ile telefon 9:16 ve masaustu 9:16 sutun: tasiyici kadraja kenardan girer, yuksek seyirde kargo
        // ust ucte birde, birakmada govde ufuk hizasinin ustunde ve halka/nesne/oyuncuyla cakismaz, tam gorunur.
        [TestCase(390, 844, 12f)]
        [TestCase(390, 844, 24f)]
        [TestCase(390, 844, 7.8f)]
        [TestCase(405, 720, 20f)]
        public void Carrier_OnScreen_UpperBand_EntersFromEdge_NoOverlap(int w, int hgt, float v)
        {
            var camGo = new GameObject("TestCam");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.nearClipPlane = 5.5f;
                cam.aspect = (float)w / hgt;
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 2), 300f);
                    bool entered = false, sawUpper = false;
                    int releaseFrame = -1, frame = 0, guard = 0;
                    float firstX = float.NaN;
                    while (guard++ < 20000 && !(rig.Dir.DropAt(0).Landed))
                    {
                        rig.Step(v);
                        frame++;
                        camGo.transform.position = new Vector3(0f, CarrierPath.CamHeight, rig.Z - CarrierPath.CamBack);
                        camGo.transform.LookAt(new Vector3(0f, 2.3f, rig.Z + 14f));
                        FlyerBody f = Owned(rig);
                        if (f == null) continue;
                        Rect r = MeshRect(cam, f.Transform);
                        if (f.CargoVisible) r = Union(r, MeshRect(cam, f.Cargo));
                        if (float.IsNaN(firstX)) { firstX = r.center.x; entered = r.xMax < 0f || r.xMin > 1f; }
                        bool inside = r.xMin >= 0f && r.xMax <= 1f;
                        if (inside)
                        {
                            Assert.GreaterOrEqual(r.yMin, 0f);
                            Assert.LessOrEqual(r.yMax, 0.97f, "ust kenarda kesilmez");
                            if (f.Carrying && r.yMin >= 0.667f) sawUpper = true;
                        }
                        if (releaseFrame < 0 && rig.Dir.ActiveTelegraphs > 0)
                        {
                            releaseFrame = frame;
                            Rect body = MeshRect(cam, f.Transform);
                            Assert.IsTrue(body.xMin >= 0f && body.xMax <= 1f, "birakmada govde tam kadrajda " + body.ToString("F3"));
                            Rect drop = MeshRect(cam, rig.Dir.DropAt(0).Visual);
                            Rect ring = ScreenRect(cam, rig.Dir.Telegraph.RingTransform(0).GetComponent<Renderer>().bounds);
                            Rect player = ScreenRect(cam, new Bounds(new Vector3(0f, 1f, rig.Z), new Vector3(1.2f, 2f, 1.2f)));
                            Assert.IsFalse(body.Overlaps(drop), "govde nesneyi ortmez: govde " + body.ToString("F3") + " nesne " + drop.ToString("F3") + " ucak y " + f.Transform.position.y.ToString("F2") + " nesne y " + rig.Dir.DropAt(0).transform.position.y.ToString("F2") + " olcek " + rig.Dir.DropAt(0).Visual.localScale.y.ToString("F2") + " rot " + f.Transform.eulerAngles.ToString("F1") + " s " + f.Transform.localScale.x.ToString("F2") + " minY " + MinY(f.Transform).ToString("F2") + " z " + f.Transform.position.z.ToString("F1") + " dz " + rig.Dir.DropAt(0).transform.position.z.ToString("F1"));
                            Assert.IsFalse(body.Overlaps(ring), "govde halkayi ortmez");
                            Assert.IsFalse(body.Overlaps(player), "govde oyuncuyu ortmez");
                            Assert.Greater(body.yMin, drop.yMax, "govde nesnenin ustunde");
                            Assert.Greater(body.yMin, 0.58f, "govde ufuk bandinda (yol nesnelerinin ustu)");
                        }
                        else if (releaseFrame > 0)
                        {
                            Rect body = MeshRect(cam, f.Transform);
                            Rect ring = rig.Dir.ActiveTelegraphs > 0 ? ScreenRect(cam, rig.Dir.Telegraph.RingTransform(0).GetComponent<Renderer>().bounds) : default(Rect);
                            Rect drop = MeshRect(cam, rig.Dir.DropAt(0).Visual);
                            Assert.IsFalse(body.Overlaps(drop), "cikista nesneyi ortmez");
                            if (rig.Dir.ActiveTelegraphs > 0) Assert.IsFalse(body.Overlaps(ring), "cikista halkayi ortmez");
                        }
                    }
                    Assert.Greater(releaseFrame, 0, "birakti");
                    Assert.IsTrue(entered, "kadrajin disindan (kenardan) girer");
                    Assert.IsTrue(sawUpper, "yuksek seyirde ust ucte birde");
                }
            }
            finally { Object.DestroyImmediate(camGo); }
        }

        private static FlyerBody Owned(SkyRig rig)
        {
            for (int i = 0; i < 2; i++) if (rig.Dir.FlyerAt(i).Active && rig.Dir.FlyerAt(i).Owned) return rig.Dir.FlyerAt(i);
            return null;
        }

        internal static Rect ScreenRect(Camera cam, Bounds b)
        {
            float x0 = 9f, x1 = -9f, y0 = 9f, y1 = -9f;
            for (int c = 0; c < 8; c++)
            {
                Vector3 p = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                Vector3 vp = cam.WorldToViewportPoint(p);
                x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        // Gercek mesh koseleri (AABB kose izdusumu derinlik uzantisi yuzunden yaniltir).
        internal static Rect MeshRect(Camera cam, Transform t)
        {
            Mesh m = t.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 l2w = t.localToWorldMatrix;
            float x0 = 9f, x1 = -9f, y0 = 9f, y1 = -9f;
            foreach (Vector3 v in m.vertices)
            {
                Vector3 vp = cam.WorldToViewportPoint(l2w.MultiplyPoint3x4(v));
                x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        private static float MinY(Transform t)
        {
            float m = 99f;
            foreach (Vector3 v in t.GetComponent<MeshFilter>().sharedMesh.vertices) m = Mathf.Min(m, t.localToWorldMatrix.MultiplyPoint3x4(v).y);
            return m;
        }

        private static Rect Union(Rect a, Rect b)
        {
            return Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
        }

        // ReducedMotion: duz cizgi (sabit yukseklik, sabit yanal adim), yatis/yunuslama yok; birakma yine olur.
        [Test]
        public void ReducedMotion_CarrierFliesStraightLine_StillReleases()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = true;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(0, 1), 300f);
                var pts = new List<Vector3>();
                Quaternion rot0 = Quaternion.identity;
                bool first = true;
                float maxAngle = 0f;
                FlyerBody f = null;
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 6000)
                {
                    rig.Step(12f);
                    if (f == null) f = Owned(rig);
                    if (f == null || !f.Active) continue;
                    pts.Add(f.Transform.position);
                    if (first) { rot0 = f.Transform.rotation; first = false; }
                    maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(rot0, f.Transform.rotation));
                }
                Assert.AreEqual(1, rig.Dir.CarrierDropReleases, "ReducedMotion'da da birakir");
                Assert.Greater(pts.Count, 60);
                float maxSecond = 0f, ymin = 99f, ymax = -99f;
                for (int i = 2; i < pts.Count; i++) maxSecond = Mathf.Max(maxSecond, (pts[i] - 2f * pts[i - 1] + pts[i - 2]).magnitude);
                foreach (Vector3 p in pts) { ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y); }
                Assert.Less(ymax - ymin, 1e-3f, "sabit yukseklik");
                Assert.Less(maxSecond, 1e-3f, "duz cizgi: sabit adim");
                Assert.Less(maxAngle, 0.05f, "yatis/yunuslama yok");
            }
        }

        // Normal hareket: dalis ve tirmanis (yukseklik degisir), birakmada sarsinti (yatis) ve nesnenin donusu.
        [Test]
        public void NormalMotion_DivesToRelease_JoltAndSpin_ControlForReducedMotion()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = false;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 300f);
                float ymin = 99f, ymax = -99f, maxRoll = 0f, maxSpin = 0f;
                int guard = 0;
                while (!rig.Dir.DropAt(0).Landed && guard++ < 6000)
                {
                    rig.Step(12f);
                    FlyerBody f = Owned(rig);
                    if (f != null)
                    {
                        ymin = Mathf.Min(ymin, f.Transform.position.y);
                        ymax = Mathf.Max(ymax, f.Transform.position.y);
                        if (f.Exiting) maxRoll = Mathf.Max(maxRoll, Mathf.Abs(Mathf.DeltaAngle(0f, f.Transform.eulerAngles.x)));
                    }
                    if (rig.Dir.DropAt(0).gameObject.activeSelf)
                        maxSpin = Mathf.Max(maxSpin, Mathf.Abs(Mathf.DeltaAngle(0f, rig.Dir.DropAt(0).Visual.localEulerAngles.z)));
                }
                Assert.Greater(ymax - ymin, 2f, "yuksek banttan birakma yuksekligine dalar");
                Assert.Greater(maxRoll, 2f, "birakma sarsintisi");
                Assert.Greater(maxSpin, 5f, "nesne birakilirken doner");
                Assert.AreEqual(0f, Mathf.DeltaAngle(0f, rig.Dir.DropAt(0).Visual.localEulerAngles.z), 3f, "inise dek oturur");
            }
        }

        // Tasiyici: tek nesne (kus surusu degil), renkler o biyomun ThemeData alanlari +-%8 (+ ucak konturu ObstacleDark).
        [Test]
        public void CarrierMesh_SingleObjectPerBiome_ColorsFromThatBiome()
        {
            for (int b = 0; b < 5; b++)
            {
                Assert.AreNotEqual(FlyerKind.BirdFlock, FlyerFactory.CarrierOfBiome(b));
                Assert.AreNotEqual(FlyerKind.Balloons, FlyerFactory.CarrierOfBiome(b));
            }
            Assert.AreEqual(FlyerKind.PaperPlane, FlyerFactory.CarrierOfBiome(3), "Alacakaranlik: kagit ucak");
            for (int b = 0; b < 4; b++)
            {
                ThemeData t = ThemeData.At(b);
                Mesh m = FlyerFactory.CarrierMesh(b);
                Assert.LessOrEqual(m.vertexCount, FlyerFactory.MaxVertices);
                foreach (Color32 c in m.colors32)
                {
                    bool ok = Near(c, Bendrunner.Core.Visual.Palette.ObstacleDark, 1f) || Near(c, Bendrunner.Core.Visual.Palette.Ink, 1f) || Near(c, t.RoadCream, 1.08f) || Near(c, t.RoadCream, 1.04f) || Near(c, t.RoadCream, 0.92f);
                    Assert.IsTrue(ok, "biyom " + b + " renk " + c);
                }
            }
        }

        private static bool Near(Color32 c, Color32 f, float tone)
        {
            Color32 e = DecorFactory.Tone(f, tone);
            return Mathf.Abs(c.r - e.r) <= 1 && Mathf.Abs(c.g - e.g) <= 1 && Mathf.Abs(c.b - e.b) <= 1;
        }

        // Gec gorulen (kisa uyarili) Drop'ta da tasiyici var: kadraj icinde yayla belirip birakir.
        [Test]
        public void LateDrop_ShortWarning_CarrierPopsIn_AndReleases()
        {
            using (var rig = new SkyRig())
            {
                float v = 12f;
                rig.Z = 1000f;
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 1000f + 0.95f * v - 5f + v * Dt);
                rig.Step(v);
                Assert.AreEqual(1, rig.Dir.TelegraphCount);
                Assert.AreEqual(1, rig.Dir.CarrierDropReleases);
                FlyerBody f = rig.Dir.FlyerAt(rig.Dir.LastReleaseFlyer);
                Assert.IsTrue(f.Active && f.Exiting);
                Assert.Less(f.Transform.localScale.x, FlyerBody.SizeOf(f.Kind) * FlyerBody.CarryScale, "yayla belirir (kesik degil)");
            }
        }
            // Havuz dolu (iki tasiyici kargo tasiyor): tasiyicisi olmayan hediye DOGMAZ (ucaksiz nesne yok), sinirlar asilmaz.
        // Kirilma (MUTASYON): hediyede tasiyici sarti kaldirilinca hediye ucaksiz doger -> kirmizi.
        [Test]
        public void PoolFull_GiftWithoutCarrier_IsNotSpawned()
        {
            using (var rig = new SkyRig())
            {
                // v = 7,8: Drop'larin (z 305, seritler 0 ve 2) tasiyicilari once alinir; hediye (z 312, yalniz serit 1 guvenli) onlar
                // tasirken birakma uzakligina (v x 2 + 8) gelir: bos ucan yok.
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(0, 0, 2), 300f);
                var obs = new List<ChunkObstacle>
                {
                    new ChunkObstacle(0, 15f, 16.5f, ObstacleKind.Block),
                    new ChunkObstacle(2, 15f, 16.5f, ObstacleKind.Block)
                };
                rig.Dir.OnChunkSpawned(new ChunkMeta("T_Gift", 19f, obs, 1, 0, 1, null, "T_Gift"), 294f, new ChunkEvents { Gift = true });
                int guard = 0, maxCarrying = 0;
                while (rig.Dir.LandedCount < 2 && guard++ < 6000)
                {
                    rig.Step(7.8f);
                    maxCarrying = Mathf.Max(maxCarrying, rig.Dir.CarryingFlyers);
                    Assert.LessOrEqual(rig.Dir.ActiveFlyers, SkyDropDirector.MaxFlyers);
                }
                Assert.AreEqual(2, maxCarrying, "iki Drop iki tasiyiciyla");
                Assert.AreEqual(2, rig.Dir.CarrierDropReleases);
                Assert.AreEqual(0, rig.Dir.ActiveGifts + rig.Dir.CarrierGiftReleases, "tasiyicisiz hediye dogmadi");
                Assert.AreEqual(1, rig.Dir.CarrierlessSkips);
            }
        }
            // Kargo govdeye ipla bagli: ip govde orijininden kargonun ust ortasina uzanir (iki uc da degiyor), kargo ipin ucunda;
        // dalista kargo sarkac gibi sallanir (yay), ReducedMotion'da dik. Birakinca ip ve kargo gizlenir.
        // Kirilma (MUTASYON): ip gizlenirse ya da kargo ipten bagimsiz konumlanirsa kirmizi.
        [TestCase(false)]
        [TestCase(true)]
        public void Cargo_HangsOnTether_FromBody_SwingsInDive_StraightInReducedMotion(bool reduced)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.ReducedMotion = reduced;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 2), 300f);
                int guard = 0, checkedFrames = 0;
                float maxSwing = 0f;
                FlyerBody f = null;
                while (rig.Dir.TelegraphCount == 0 && guard++ < 6000)
                {
                    rig.Step(12f);
                    f = Owned(rig);
                    if (f == null || !f.Carrying) continue;
                    Assert.IsTrue(f.TetherVisible && f.CargoVisible, "tasirken ip ve kargo gorunur");
                    Transform t = f.Tether;
                    Vector3 top = t.position, bottom = t.position + t.rotation * new Vector3(0f, -t.localScale.y, 0f);
                    Assert.Less(Mathf.Abs(top.x - f.Transform.position.x) + Mathf.Abs(top.y - f.Transform.position.y), 1e-3f, "ip govdeden");
                    Bounds cb = f.Cargo.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Vector3 cargoTop = f.Cargo.TransformPoint(new Vector3(0f, cb.max.y, cb.center.z));
                    Assert.Less((bottom - cargoTop).magnitude, 0.02f, "ip kargonun ustune degiyor");
                    Assert.Greater(t.localScale.y, 0.3f, "ip boyu");
                    maxSwing = Mathf.Max(maxSwing, Mathf.Abs(f.SwingDegrees));
                    checkedFrames++;
                }
                Assert.Greater(checkedFrames, 60);
                if (reduced) Assert.Less(maxSwing, 1e-4f, "ReducedMotion: kargo dik");
                else Assert.Greater(maxSwing, 2f, "dalista kargo sallanir");
                Assert.IsFalse(f.TetherVisible || f.CargoVisible, "birakinca ip ve kargo gizli");
            }
        }

        // Birakma karesinde halka okunur (yari boydan buyuk) ve dusus cizgisi halkada biter; telegraph mesafesi ayni.
        // Kirilma (MUTASYON): halka on-acilisi (HalfRiseSeconds) 0 yapilinca bu test kirmizi.
        [TestCase(7.8f)]
        [TestCase(12f)]
        [TestCase(24f)]
        public void ReleaseFrame_RingAlreadyReadable(float v)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 1), 200f);
                int guard = 0;
                while (rig.Dir.TelegraphCount == 0 && guard++ < 6000) rig.Step(v);
                Assert.AreEqual(v * 1.2f + 6f, rig.Dir.LastTelegraphDistance, v * Dt + 1e-3f, "telegraph kurali ayni");
                Assert.IsTrue(rig.Dir.Telegraph.IsVisible(0));
                Assert.GreaterOrEqual(rig.Dir.Telegraph.Radius(0), DropTelegraph.FullRadius * 0.45f, "birakma karesinde halka okunur");
            }
        }

        // Burun gidis yonune bakar: ekranda burun kosesi kuyruktan gidis yonunde (her iki yon).
        [TestCase(0)]
        [TestCase(2)]
        public void PaperPlaneCarrier_NoseLeadsTravelDirection(int lane)
        {
            var camGo = new GameObject("NoseCam");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.aspect = 390f / 844f;
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(0, lane), 300f);
                    int guard = 0;
                    FlyerBody f = null;
                    float prevX = float.NaN, travel = 0f;
                    while (rig.Dir.TelegraphCount == 0 && guard++ < 6000)
                    {
                        rig.Step(12f);
                        camGo.transform.position = new Vector3(0f, CarrierPath.CamHeight, rig.Z - CarrierPath.CamBack);
                        camGo.transform.LookAt(new Vector3(0f, 2.3f, rig.Z + 14f));
                        f = Owned(rig);
                        if (f == null) continue;
                        float x = f.Transform.position.x;
                        if (!float.IsNaN(prevX)) travel = x - prevX;
                        prevX = x;
                    }
                    Assert.AreNotEqual(0f, travel);
                    Vector3 nose = cam.WorldToViewportPoint(f.Transform.TransformPoint(new Vector3(1.6f, 0f, 0f)));
                    Vector3 tail = cam.WorldToViewportPoint(f.Transform.TransformPoint(new Vector3(-1.2f, 0f, 0f)));
                    Assert.AreEqual(Mathf.Sign(travel), Mathf.Sign(nose.x - tail.x), "burun gidis yonunde");
                }
            }
            finally { Object.DestroyImmediate(camGo); }
        }
            // Uzakliga bagli, HIZ SICRAMASINDA da: hiz oyuncu z'sine bagli olarak 12 -> 7,8 (sersemleme) duser, birakma ve cikis
        // bu bolgede; 30/60/144 Hz'de ayni oyuncu z'sinde ayni poz (bulunan hata: 30 Hz'de cikis 1,37 m kayiyordu).
        // Kirilma (MUTASYON): birakmadan sonra DRel donduruldugunda (eski davranis) kirmizi.
        [TestCase(7.8f)]
        [TestCase(15.6f)]
        public void CarrierPose_SpeedJump_SameAcrossFrameRates(float slowSpeed)
        {
            float[] hz = { 30f, 60f, 144f };
            float[] marks = { 160f, 176f, 184f, 190f, 194f, 198f, 202f };
            var poses = new List<Vector3>[hz.Length];
            for (int h = 0; h < hz.Length; h++)
            {
                poses[h] = new List<Vector3>();
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 0), 200f);
                    float z = 100f, dt = 1f / hz[h];
                    int m = 0;
                    while (m < marks.Length)
                    {
                        float v = z < 178f ? 12f : slowSpeed;
                        float next = Mathf.Min(z + v * dt, marks[m]);
                        if (z < 178f && next > 178f) next = 178f;
                        float step = (next - z) / v;
                        z = next;
                        rig.Dir.Tick(z, z < 178f ? 12f : slowSpeed, step);
                        if (Mathf.Abs(z - marks[m]) < 1e-4f)
                        {
                            FlyerBody f = Owned(rig);
                            Assert.IsNotNull(f, "tasiyici var (z " + marks[m] + ")");
                            poses[h].Add(f.Transform.position);
                            m++;
                        }
                    }
                    Assert.AreEqual(1, rig.Dir.CarrierDropReleases, "birakti");
                }
            }
            for (int i = 0; i < marks.Length; i++)
                for (int h = 1; h < hz.Length; h++)
                    Assert.Less((poses[h][i] - poses[1][i]).magnitude, 0.1f, "ayni uzaklik = ayni poz (" + hz[h] + " Hz, z " + marks[i] + ")");
        }

        // Gorunur ucan isinlanmaz: Nane (iki bosta balon) + ardisik Drop'lar ve hediye; her karede kadrajda olan ucanin
        // konumu bir karede en cok kendi hareketi kadar degisir (calma yalniz kadraj disinda; yer gerekirse dekor yayla cekilir).
        // Kirilma (MUTASYON): gorunurluk sarti kaldirilip gorunur dekor calininca kirmizi.
        [TestCase(12f)]
        [TestCase(24f)]
        public void VisibleFlyers_NeverTeleport_WhenCarriersAreNeeded(float v)
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(1, 100000f), -100f);
                rig.Run(v, 30);
                float z = rig.Z + 120f;
                for (int k = 0; k < 8; k++)
                {
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(1, k % 3), z, k % 3 == 1 ? new ChunkEvents { Gift = true } : default(ChunkEvents));
                    z += 4f * 19f;
                }
                var prev = new Vector3[2];
                var prevVis = new bool[2];
                var prevOwned = new bool[2];
                int teleports = 0, guard = 0;
                float maxStep = 0f;
                while (rig.Z < z + 40f && guard++ < 20000)
                {
                    rig.Step(v);
                    for (int f = 0; f < 2; f++)
                    {
                        FlyerBody b = rig.Dir.FlyerAt(f);
                        // Gorunur = etkin, cizili, kadrajda ve kucuk degil (yayla cekilip kaybolan dekor sayilmaz). Olculen: bu karede
                        // tasiyici olarak alinan (calinan) ucanin ya da rotadaki tasiyicinin konum sicramasi. Bosta dekorun kendi
                        // kenarinda donusu (kenar kadraj disinda) calma degildir, sayilmaz.
                        bool vis = b.Active && b.Renderer.enabled && b.Transform.localScale.x > 0.2f * FlyerBody.SizeOf(b.Kind)
                                   && CarrierPath.MaybeVisible(b.Transform.position, b.Radius, rig.Z);
                        bool acquiredNow = b.Active && b.Owned && !prevOwned[f];
                        bool ownedBoth = b.Active && b.Owned && prevOwned[f];
                        if (prevVis[f] && (acquiredNow || ownedBoth))
                        {
                            float step = (b.Transform.position - prev[f]).magnitude;
                            maxStep = Mathf.Max(maxStep, step);
                            if (step > 3f) teleports++;
                        }
                        prevVis[f] = vis;
                        prevOwned[f] = b.Active && b.Owned;
                        prev[f] = b.Transform.position;
                    }
                }
                TestContext.Out.WriteLine("[ISINLANMA] v " + v + ": en buyuk kare adimi " + maxStep.ToString("0.00") + " m, Drop " + rig.Dir.CarrierDropReleases
                    + ", hediye " + rig.Dir.CarrierGiftReleases + ", ucaksiz " + rig.Dir.CarrierlessSkips);
                Assert.AreEqual(0, teleports, "gorunur ucan isinlandi (en buyuk adim " + maxStep + ")");
                Assert.Greater(rig.Dir.CarrierDropReleases, 5);
                Assert.AreEqual(0, rig.Dir.CarrierlessSkips, "yer ayirma: ucaksiz atlama yok");
            }
        }
            private static float Lum(Color32 c) { return (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f; }

        // Gorunurluk hiyerarsisi: tasiyici gokten (SkyTop/SkyMid/Horizon) dekor ucandan DAHA ayrisik. Olcu: mesh renklerinin gok
        // renklerine en buyuk parlaklik farki. Sabah ve Gun batimi (kagit ucak) ile Gece (zeplin).
        // Kirilma (MUTASYON): tasiyicinin alt yuzu krem yapilinca kirmizi.
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(4)]
        public void Carrier_MoreContrastThanDecor_AgainstSky(int biome)
        {
            ThemeData t = ThemeData.At(biome);
            Color32[] sky = { t.SkyTop, t.SkyMid, t.Horizon };
            System.Func<Mesh, float> contrast = m =>
            {
                float best = 0f;
                foreach (Color32 c in m.colors32)
                    foreach (Color32 k in sky) best = Mathf.Max(best, Mathf.Abs(Lum(c) - Lum(k)));
                return best;
            };
            FlyerKind decorKind = biome == 4 ? FlyerKind.LanternBlimp : FlyerKind.PaperPlane;
            float carrier = contrast(FlyerFactory.CarrierMesh(biome));
            float decor = contrast(FlyerFactory.GetMesh(decorKind));
            TestContext.Out.WriteLine("[HIYERARSI] biyom " + biome + ": tasiyici " + carrier.ToString("0.00") + ", dekor " + decor.ToString("0.00"));
            Assert.Greater(carrier, decor + 0.1f, "tasiyici dekordan belirgin");
            if (biome != 4)
            {
                int darkVerts = 0;
                foreach (Color32 c in FlyerFactory.CarrierMesh(biome).colors32) if (Lum(c) < 0.45f) darkVerts++;
                Assert.Greater(darkVerts, FlyerFactory.CarrierMesh(biome).vertexCount / 3, "koyu alt yuz + omurga");
                foreach (Color32 c in FlyerFactory.GetMesh(FlyerKind.PaperPlane).colors32) Assert.Greater(Lum(c), 0.5f, "dekor ucak kontursuz, soluk");
            }
        }

        // Gun batimi: taşıyıcı güneş diskinin önünden geçtiğinde koyu yüzü (alt yüz/omurga) güneşin en koyu renginden en az 0,4
        // parlaklık farkıyla ayrışır (bırakma yüksekliği 4 m sabit oldugu icin sag serit hedefinde günes sütunu dışlanamıyor).
        [Test]
        public void Sunset_CarrierDarkFace_ReadsInFrontOfSun()
        {
            Color32[] sun = DecorFactory.GetMesh(DecorKind.SunDisc).colors32;
            float sunMin = 9f;
            foreach (Color32 c in sun) sunMin = Mathf.Min(sunMin, Lum(c));
            float carrierMin = 9f;
            foreach (Color32 c in FlyerFactory.CarrierMesh(2).colors32) carrierMin = Mathf.Min(carrierMin, Lum(c));
            Assert.Greater(sunMin - carrierMin, 0.4f, "koyu yuz gunes onunde okunur (gunes " + sunMin + ", tasiyici " + carrierMin + ")");
        }

        // Caprazlama: dis serit hedefinde dalis KARSI kenar seridin ustunde baslar (yol eksenini bir kez gecer), birakma anında
        // govde hedef seridin +-1 m icinde; kargo birakma olcegi 0,55 x 1,3.
        // Kirilma (MUTASYON): dalis boyu eski 6 m'ye donerse dalis baslangici eksen gecmeden olur -> kirmizi.
        [TestCase(0)]
        [TestCase(2)]
        public void Dive_CrossesRoadAxis_FromOppositeEdgeLane_ReleaseOverTargetLane(int lane)
        {
            Assert.AreEqual(0.55f * 1.3f, SkyDropDirector.ReleaseScale, 1e-5f, "kargo 1,3x");
            using (var rig = new SkyRig())
            {
                const float v = 12f;
                rig.Dir.OnChunkSpawned(SkyRig.Empty(0, 100000f), -100f);
                rig.Dir.OnChunkSpawned(SkyRig.DropChunk(0, lane), 300f);
                float dropZ = 305f, dTel = SkyDropDirector.TelegraphDistance(v), laneX = WorldLayout.LaneX(lane);
                float diveStartX = float.NaN, yAtStart = float.NaN, yPrev = float.NaN;
                int guard = 0;
                FlyerBody f = null;
                while (rig.Dir.TelegraphCount == 0 && guard++ < 6000)
                {
                    rig.Step(v);
                    f = Owned(rig);
                    if (f == null) continue;
                    Assert.AreEqual(SkyDropDirector.ReleaseScale, f.Cargo.localScale.x, 1e-5f);
                    float u = dropZ - rig.Z - dTel;
                    if (float.IsNaN(diveStartX) && u <= CarrierPath.DiveMeters) { diveStartX = f.Transform.position.x; yAtStart = f.Transform.position.y; }
                    yPrev = f.Transform.position.y;
                }
                Assert.IsFalse(float.IsNaN(diveStartX));
                Assert.AreEqual(-Mathf.Sign(laneX), Mathf.Sign(diveStartX), "dalis yol ekseninin karsi tarafinda baslar");
                Assert.GreaterOrEqual(Mathf.Abs(diveStartX), 3f, "karsi kenar seridin ustunde");
                Assert.Less(Mathf.Abs(f.Transform.position.x - laneX), 1f + CarrierPath.LateralPerMeter * v * Dt, "birakmada govde hedef serit +-1 m");
                Assert.Greater(yAtStart - yPrev, 2f, "dalis bu gecis boyunca");
            }
        }
            // Hediye <= 1, hizli kosuda (v = 24) ve art arda hediye olayinda; ikinci hediye birincisi gecilene dek kurulmaz.
        [Test]
        public void Gift_AtMostOne_AtHighSpeed()
        {
            using (var rig = new SkyRig())
            {
                rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                float z = 200f;
                int accepted = 0;
                for (int k = 0; k < 6; k++)
                {
                    if (rig.Dir.OnChunkSpawned(SkyRig.Empty(2), z, new ChunkEvents { Gift = true })) accepted++;
                    z += 19f;
                }
                int peak = 0, guard = 0;
                while (rig.Z < z + 20f && guard++ < 20000)
                {
                    rig.Step(24f);
                    peak = Mathf.Max(peak, rig.Dir.ActiveGifts);
                    Assert.LessOrEqual(rig.Dir.ActiveGifts, SkyDropDirector.MaxGifts);
                }
                Assert.AreEqual(1, accepted, "bekleyen hediye varken yenisi kurulmaz");
                Assert.AreEqual(1, peak);
                Assert.AreEqual(1, rig.Dir.CarrierGiftReleases, "24 m/sn'de hediye tasiyicidan");
                Assert.AreEqual(0, rig.Dir.CarrierlessGiftSkips);
            }
        }

        // Hiz sicramasindan ONCE alinmis tasiyici (24 -> 15,6): birakma ve cikista 30/60/144 Hz farki <= 0,1 m (birakma oncesi
        // gecis fark kabul: kare adimi kisiti).
        [Test]
        public void CarrierPose_SpeedJumpAfterAcquire_ReleaseAndExitSameAcrossFrameRates()
        {
            float[] hz = { 30f, 60f, 144f };
            float[] marks = { 184f, 190f, 196f, 202f };
            var poses = new List<Vector3>[hz.Length];
            var cargoAtRelease = new float[hz.Length];
            for (int h = 0; h < hz.Length; h++)
            {
                poses[h] = new List<Vector3>();
                using (var rig = new SkyRig())
                {
                    rig.Dir.OnChunkSpawned(SkyRig.Empty(2, 100000f), -100f);
                    rig.Dir.OnChunkSpawned(SkyRig.DropChunk(2, 0), 200f);
                    float z = 100f, dt = 1f / hz[h];
                    int m = 0;
                    bool acquiredBeforeJump = false;
                    while (m < marks.Length)
                    {
                        float v = z < 170f ? 24f : 15.6f;
                        float next = Mathf.Min(z + v * dt, marks[m]);
                        if (z < 170f && next > 170f) next = 170f;
                        float step = (next - z) / v;
                        z = next;
                        rig.Dir.Tick(z, z < 170f ? 24f : 15.6f, step);
                        if (z <= 170f && Owned(rig) != null) acquiredBeforeJump = true;
                        if (Mathf.Abs(z - marks[m]) < 1e-4f)
                        {
                            FlyerBody f = Owned(rig);
                            Assert.IsNotNull(f, "tasiyici var (z " + marks[m] + ")");
                            poses[h].Add(f.Transform.position);
                            m++;
                        }
                    }
                    Assert.IsTrue(acquiredBeforeJump, "tasiyici sicramadan once alindi");
                    Assert.AreEqual(1, rig.Dir.CarrierDropReleases);
                    cargoAtRelease[h] = rig.Dir.MaxReleaseOffsetX;
                }
            }
            for (int i = 0; i < marks.Length; i++)
                for (int h = 0; h < hz.Length; h++)
                    Assert.Less((poses[h][i] - poses[1][i]).magnitude, 0.1f, "cikista ayni poz (" + hz[h] + " Hz, z " + marks[i] + ")");
            for (int h = 0; h < hz.Length; h++) Assert.Less(cargoAtRelease[h], 0.1f, "birakmada nesne kargonun yerinde (" + hz[h] + " Hz)");
        }
    }
}
