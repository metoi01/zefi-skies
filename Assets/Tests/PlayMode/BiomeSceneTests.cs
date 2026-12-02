using System.Collections;
using System.Collections.Generic;
using Bendrunner;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Object = UnityEngine.Object;

// Dunya cesitliligi PlayMode testleri: biyom basina ada/dekor/uzak dev/ambiyans, gecis, 30 quad siniri, GC 0,
// ReducedMotion. Sahne yuklenmez; kamera, oyuncu ve BiomeScene kodla kurulur. Zaman Tick(dt) ile elle surulur.
public class BiomeSceneTests
{
    private const float Dt = 1f / 60f;
    private static byte[] Sink; // pozitif kontrol tahsisi derleyici/JIT tarafindan elenmesin
    private static readonly Vector3 CamOffset = new Vector3(0f, 5.4f, -8.6f);

    private GameObject _root;
    private Camera _cam;
    private Transform _player;
    private BiomeScene _scene;

    [SetUp]
    public void SetUp()
    {
        MotionSettings.Set(false, false);
        _root = new GameObject("BiomeTestRoot");
        _cam = new GameObject("BiomeTestCam").AddComponent<Camera>();
        _cam.fieldOfView = 60f;
        _cam.nearClipPlane = 5.5f;
        _cam.farClipPlane = 400f;
        _player = new GameObject("BiomeTestPlayer").transform;
        _player.position = new Vector3(0f, 0f, 4f);
        _cam.transform.position = _player.position + CamOffset;
        _cam.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
        _scene = BiomeScene.Install(_root, null, _player, _cam);
        _scene.AutoTick = false;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
        if (_cam != null) Object.Destroy(_cam.gameObject);
        if (_player != null) Object.Destroy(_player.gameObject);
        MotionSettings.ResetCache();
    }

    private void Frame(float track, float distance, float speed = 0f)
    {
        _player.position += new Vector3(0f, 0f, speed * Dt);
        _cam.transform.position = _player.position + CamOffset;
        _scene.SetManual(track, distance);
        _scene.Tick(Dt);
    }

    private void Run(float track, float distance, int frames, float speed = 0f)
    {
        for (int i = 0; i < frames; i++) Frame(track, distance, speed);
    }

    // ---------------------------------------------------------------- 1) biyom basina her sey gorunur

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void EachBiome_ShowsItsDecorGiantAndAmbient(int biome)
    {
        float distance = ThemeTuning.MetersPerTheme * biome + 100f;
        Run(biome, distance, 90);

        BiomeBackdrop bd = _scene.Backdrop;
        Assert.AreEqual(biome == 2, bd.SunVisible, "gunes diski yalniz Gun batimi");
        Assert.AreEqual(biome == 3 ? 3 : 0, bd.Aurora.VisibleBands, "aurora yalniz Alacakaranlik");
        Assert.AreEqual(biome == 4, bd.StarMoon.StarsVisible, "yildizlar yalniz Gece");
        Assert.AreEqual(biome == 4, bd.StarMoon.MoonVisible, "ay yalniz Gece");
        for (int b = 1; b <= 4; b++)
            Assert.AreEqual(b == biome, bd.GiantVisible(b), "uzak dev nesne biyom " + b);
        Assert.IsFalse(bd.GiantVisible(0), "Sabah'ta uzak dev yok");

        // Yol kenari / gok dekoru: kendi biyomunun dunya dekoru
        BiomeDecorRing ring = _scene.Ring;
        if (biome == 4) Assert.AreEqual(0, ring.ActiveCount, "gece dunya dekoru yok (yildiz/ay ufukta)");
        else Assert.Greater(ring.ActiveCount, 0, "biyom " + biome + " dekoru");
        for (int s = 0; s < BiomeDecorRing.SlotCount; s++)
        {
            if (!ring.IsActive(s)) continue;
            Assert.AreEqual(biome, ring.BiomeAtSlot(s));
            Assert.IsTrue(System.Array.IndexOf(DecorFactory.DecorOf(biome), ring.KindAt(s)) >= 0, "dekor " + ring.KindAt(s));
            Assert.IsTrue(DecorFactory.IsWorldDecor(ring.KindAt(s)));
        }
        if (biome == 0 || biome == 1) Assert.AreEqual(BiomeDecorRing.SlotCount, ring.ActiveCount);

        // Ambiyans: yalniz bu biyomun parcacigi, hedef sayida
        AmbientField a = _scene.Ambient;
        for (int b = 0; b < 5; b++)
        {
            if (b == biome) Assert.AreEqual(AmbientField.TargetCount[b], a.AliveOfBiome(b), "ambiyans hedef sayisi");
            else Assert.AreEqual(0, a.ActiveOfBiome(b), "baska biyomun parcacigi yok: " + b);
        }
        Assert.LessOrEqual(a.ActiveCount, AmbientField.MaxQuads);
    }

    [Test]
    public void BackdropGiantsAndSun_SitAt300m_RelativeToCamera()
    {
        Run(2f, 1300f, 30);
        Assert.AreEqual(_cam.transform.position, _scene.Backdrop.Root.position, "kok kameranin ustunde");
        Vector3 sun = _scene.Backdrop.SunCenter;
        Assert.AreEqual(BiomeBackdrop.Depth, sun.z, 1e-3f);
        Assert.Greater(sun.y, 0f, "ufuk ustunde");
        Assert.AreEqual(BiomeBackdrop.SunRadius, _scene.Backdrop.SunScale, 1e-3f, "tam agirlikta tam boy");
        Assert.Less(BiomeBackdrop.Depth, _cam.farClipPlane, "uzak kirpma icinde");
    }

    [Test]
    public void AmbientParticles_SpawnBesideTheRoad_NotInTheCentre_AndInsideTheViewVolume()
    {
        Run(3f, 1900f, 1); // kar: ilk dolum
        AmbientField a = _scene.Ambient;
        Assert.AreEqual(30, a.ActiveCount);
        float tanHalf = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        for (int i = 0; i < AmbientField.MaxQuads; i++)
        {
            Assert.IsTrue(a.IsUsed(i));
            Vector3 local = _cam.transform.InverseTransformPoint(a.PositionOf(i));
            float halfH = local.z * tanHalf;
            float halfW = halfH * _cam.aspect;
            Assert.GreaterOrEqual(local.z, 8f, "derinlik");
            Assert.LessOrEqual(local.z, 33f, "derinlik");
            Assert.GreaterOrEqual(Mathf.Abs(local.x), 0.35f * halfW, "ortadaki oyun alani bos: parcacik " + i);
            Assert.LessOrEqual(Mathf.Abs(local.x), halfW * 1.05f);
            Assert.AreEqual(3, a.BiomeOfSlot(i));
        }
    }

    // ---------------------------------------------------------------- 2) gecis

    [Test]
    public void Transition_SabahToNane_OldLeavesNewArrives_NoErrors()
    {
        Run(0f, 100f, 90);
        Assert.AreEqual(AmbientField.TargetCount[0], _scene.Ambient.AliveOfBiome(0));
        Assert.AreEqual(0, _scene.Ambient.ActiveOfBiome(1));
        Assert.IsFalse(_scene.Backdrop.GiantVisible(1));

        bool sawMixedAmbient = false, sawPartialGiant = false;
        const int steps = 300;
        for (int i = 0; i < steps; i++)
        {
            float track = i / (float)steps; // ThemeDirector.Track'in 90 m karisim yayi gibi 0 -> 1
            Frame(track, 510f + 90f * track);
            if (_scene.Ambient.AliveOfBiome(0) > 0 && _scene.Ambient.AliveOfBiome(1) > 0) sawMixedAmbient = true;
            if (_scene.Backdrop.GiantVisible(1))
            {
                float s = _scene.Backdrop.GiantScale(1);
                if (s > 0.5f && s < 23f) sawPartialGiant = true;
            }
        }
        Assert.IsTrue(sawMixedAmbient, "gecis ortasinda iki biyomun parcacigi birlikte (yay karisimi)");
        Assert.IsTrue(sawPartialGiant, "uzak dev nesne gecis boyunca buyur (agirlik = blend)");

        Run(1f, 700f, 240);
        Assert.AreEqual(0, _scene.Ambient.AliveOfBiome(0));
        Assert.AreEqual(0, _scene.Ambient.ActiveOfBiome(0), "eski biyomun parcaciklari sonumleyip havuza doner");
        Assert.AreEqual(AmbientField.TargetCount[1], _scene.Ambient.AliveOfBiome(1));
        Assert.IsTrue(_scene.Backdrop.GiantVisible(1));
        Assert.AreEqual(24f, _scene.Backdrop.GiantScale(1), 1e-3f, "yeni dev tam boy");
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void Transition_EveryBoundary_IncludingWrapAround_StaysWithinBudget()
    {
        int peak = 0;
        for (int boundary = 0; boundary < 5; boundary++)
        {
            Run(boundary, 600f * boundary + 100f, 60);
            for (int i = 0; i < 240; i++)
            {
                float track = boundary + i / 240f;
                Frame(track, 600f * boundary + 510f + 90f * (i / 240f));
                peak = Mathf.Max(peak, _scene.Ambient.ActiveCount);
                Assert.LessOrEqual(_scene.Ambient.ActiveCount, 30, "gecis " + boundary + " kare " + i);
            }
            Assert.AreEqual(boundary, _scene.From);
            Assert.AreEqual((boundary + 1) % 5, _scene.To, "gecis " + boundary + " siradaki biyoma (5'ten sonra basa)");
        }
        Assert.Greater(peak, 20, "kontrol: ambiyans gercekten calisti");
        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void ThemeDirector_DrivesBiomeThroughTheExistingArcBlend()
    {
        var dirGo = new GameObject("BiomeThemeDirector");
        try
        {
            var dir = dirGo.AddComponent<ThemeDirector>();
            dir.AutoTick = false;
            var scene2Go = new GameObject("BiomeSceneWithTheme");
            var scene = BiomeScene.Install(scene2Go, dir, _player, _cam);
            scene.AutoTick = false;

            // 0 .. 500 m: Sabah
            dir.Distance = 200f;
            for (int i = 0; i < 60; i++) { dir.Tick(Dt); scene.Tick(Dt); }
            Assert.AreEqual(0, scene.From);
            Assert.AreEqual(0f, scene.Blend, 1e-4f);

            // 90 m yayin ortasi (555 m): from Sabah, to Nane, karisim ~0,5 (yayla gelir)
            dir.Distance = 555f;
            for (int i = 0; i < 400; i++) { dir.Tick(Dt); scene.Tick(Dt); }
            Assert.AreEqual(0, scene.From);
            Assert.AreEqual(1, scene.To);
            Assert.AreEqual(0.5f, scene.Blend, 0.05f);
            Assert.AreEqual(dir.Track, 0.5f, 0.05f);

            // Gecis bitti: Nane
            dir.Distance = 700f;
            for (int i = 0; i < 400; i++) { dir.Tick(Dt); scene.Tick(Dt); }
            Assert.AreEqual(1, scene.From);
            Assert.IsTrue(scene.Backdrop.GiantVisible(1));
            Assert.AreEqual(1, dir.CurrentTheme);

            // ReducedMotion: tema tek adimda doner, dekor da tek adimda
            dir.ReducedMotion = true;
            dir.Distance = 1180f; // Nane -> Gun batimi gecis bolgesi
            dir.Tick(Dt);
            scene.Tick(Dt);
            Assert.AreEqual(2, scene.From, "ReducedMotion: yeni biyom hemen");
            Assert.AreEqual(0f, scene.Blend, 1e-4f);
            Object.Destroy(scene2Go);
        }
        finally { Object.Destroy(dirGo); }
    }

    // ---------------------------------------------------------------- 3) 30 quad siniri

    [Test]
    public void Ambient_NeverMoreThanThirtyQuads_PoolIsTheLimit_NoNewQuads()
    {
        AmbientField a = _scene.Ambient;
        Assert.AreEqual(30, a.Capacity, "havuz kapasitesi = ust sinir");
        Assert.LessOrEqual(AmbientField.MaxQuads, 30);

        int peak = 0;
        for (int i = 0; i < 2400; i++)
        {
            float track = i / 2400f * 5f;
            Frame(track, track * 600f, 12f);
            peak = Mathf.Max(peak, a.ActiveCount);
            Assert.LessOrEqual(a.ActiveCount, 30, "kare " + i);
            Assert.LessOrEqual(a.PeakActive, 30);
        }
        Assert.Greater(peak, 20);

        // Kar (butcenin tamami): havuz tam dolu, yenisi uretilemez.
        Run(3f, 1900f, 200);
        Assert.AreEqual(30, a.ActiveCount);
        Assert.AreEqual(0, a.FreeCount);
        LogAssert.NoUnexpectedReceived();
    }

    // ---------------------------------------------------------------- 4) GC

    // Sayac: Unity Mono'da GC.GetAllocatedBytesForCurrentThread HEP 0 doner (BiomeGcCalibrationTests ile olculdu), Recorder
    // "GC.Alloc" kare icinde guncellenmez, Is.Not.AllocatingGCMemory sure duyarlidir, Profiler.GetMonoUsedSizeLong yigin
    // durumuna baglidir. Kullanilan: ProfilerRecorder "GC Allocated In Frame" (kare basina tahsis edilen bayt). Tabani bos
    // karelerdir: oyuncu/kamera transform'u hareket eder ama Tick yok (~485 B/kare: motor + test kosucusu + transform
    // yazimi); kalibrasyon: kare basina 64 B tahsis +96 B gosterir. Karar: Tick'li karelerin medyani taban karelerinkinden
    // en cok 8 B yuksek olmali (kare basina >= ~8 B tahsis yakalanir); ortalama farki icin genis sinir 40 B.
    private static double Median(double[] values)
    {
        var copy = (double[])values.Clone();
        System.Array.Sort(copy);
        return copy[copy.Length / 2];
    }

    [UnityTest]
    public IEnumerator ThousandFrames_NoGcAlloc_NoNewObjects_AcrossTransitions()
    {
        // Isinma: butun yollar bir kez kosulur (5 biyom + donus, her gecis, atesbocegi nabzi, aurora, yildiz/ay, dev nesneler,
        // dekor yuvalarinin yeniden kurulmasi, ambiyansin dolup bosalmasi). Olculen dongu bunlarin hicbirini ilk kez gormez.
        for (int w = 0; w < 2600; w++)
        {
            float track = w / 2600f * 5.2f;
            Frame(track, track * 600f, 15f);
        }
        _player.position = new Vector3(0f, 0f, 4f);
        Run(0f, 0f, 60, 15f);

        using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
        {
            for (int i = 0; i < 15; i++) yield return null;

            // FindObjectsOfTypeAll buyuk bir dizi ayirir: olcum penceresinin disinda (once ve sonra) cagrilir.
            int objects = Resources.FindObjectsOfTypeAll<Object>().Length;
            for (int i = 0; i < 15; i++) yield return null;
            const int N = 600;
            // Diziler olcum penceresinden ONCE ayrilir (pencere icinde liste buyumesi sahte tahsis uretmesin).
            var emptyFrames = new double[N];
            var tickFrames = new double[N];
            var controlFrames = new double[N];
            double empty = 0;
            for (int i = 0; i < N; i++)
            {
                _player.position += new Vector3(0f, 0f, 0.3f);
                _cam.transform.position = _player.position + CamOffset;
                _scene.SetManual(i * (4f / N), i * 4f);
                yield return null;
                emptyFrames[i] = rec.LastValue;
                empty += rec.LastValue;
            }
            empty /= N;

            double ticked = 0;
            for (int f = 0; f < N; f++)
            {
                float track = f * (4f / N); // 0 -> 4: dort gecis
                _player.position += new Vector3(0f, 0f, 0.3f);
                _cam.transform.position = _player.position + CamOffset;
                _scene.SetManual(track, f * 4f);
                _scene.Tick(Dt);
                yield return null;
                tickFrames[f] = rec.LastValue;
                ticked += rec.LastValue;
            }
            ticked /= N;

            // Pozitif kontrol: ayni olcum, kare basina bilerek 64 B tahsisle.
            double control = 0;
            for (int i = 0; i < N; i++)
            {
                _player.position += new Vector3(0f, 0f, 0.3f);
                _cam.transform.position = _player.position + CamOffset;
                _scene.SetManual(i * (4f / N), i * 4f);
                Sink = new byte[64];
                yield return null;
                controlFrames[i] = rec.LastValue;
                control += rec.LastValue;
            }
            control /= N;
            Assert.GreaterOrEqual(Median(controlFrames) - Median(emptyFrames), 64.0, "kontrol: sayac kare basina 64 B tahsisi gorur (medyan bos " + Median(emptyFrames).ToString("0") + ", tahsisli " + Median(controlFrames).ToString("0") + ")");

            Debug.Log("[GCFRAME] bos " + empty.ToString("0.0") + " B/kare, Tick'li " + ticked.ToString("0.0") + " B/kare, kontrol " + control.ToString("0.0"));
            double medianDiff = Median(tickFrames) - Median(emptyFrames);
            Debug.Log("[GCFRAME] medyan fark " + medianDiff.ToString("0.0") + " B/kare, ortalama fark " + (ticked - empty).ToString("0.0"));
            // Karar medyanla: kare basina kesintisiz tahsis medyani kaydirir (32 B tahsis +64 B), soguk kosudaki tek seferlik
            // motor sicramalari (ortalamayi 0-22 B oynatir) medyani etkilemez. Ortalama icin genis sinir ek guvence.
            Assert.LessOrEqual(medianDiff, 8.0, "BiomeScene.Tick kare basina GC tahsisi yapmamali (medyan fark)");
            Assert.LessOrEqual(ticked - empty, 40.0, "BiomeScene.Tick ortalama tahsis siniri (genis guvence)");
            Assert.AreEqual(objects, Resources.FindObjectsOfTypeAll<Object>().Length, "yeni Unity nesnesi olusmamali");
            Assert.AreEqual(4, _scene.To, "kontrol: dort gecis gercekten oldu");
        }
    }

    // ---------------------------------------------------------------- 5) ReducedMotion

    [Test]
    public void ReducedMotion_StopsAmbientSwayRotationAndWaves_AndResumes()
    {
        // Nane: balon suzulmesi, uzak dev suzulmesi, ambiyans
        Run(1f, 700f, 240);
        Assert.Greater(_scene.Ring.MaxSway(), 0.2f, "kontrol: dekor salinir");
        Assert.Greater(Mathf.Abs(_scene.Backdrop.GiantBobOffset(1)), 0.01f, "kontrol: dev suzulur");
        Assert.Greater(_scene.Ambient.ActiveCount, 10, "kontrol: ambiyans var");

        _scene.ReducedMotion = true;
        Run(1f, 700f, 120);
        Assert.AreEqual(0, _scene.Ambient.ActiveCount, "ReducedMotion: ambiyans durur");
        Assert.AreEqual(0, _scene.Ambient.AliveOfBiome(1));
        Assert.AreEqual(0f, _scene.Ring.MaxSway(), 1e-5f, "dekor salinimi durur");
        Assert.AreEqual(0f, _scene.Backdrop.GiantBobOffset(1), 1e-5f, "dev suzulmesi durur");
        for (int i = 0; i < 300; i++)
        {
            Frame(1f, 700f);
            Assert.AreEqual(0, _scene.Ambient.ActiveCount, "bayrak acikken yeni parcacik uretilmez: kare " + i);
        }

        // Aurora dalgasi
        Run(3f, 1900f, 60);
        Assert.AreEqual(0f, _scene.Backdrop.Aurora.MaxWave(), 1e-5f, "aurora duz");
        Assert.AreEqual(3, _scene.Backdrop.Aurora.VisibleBands, "ama gorunur (oyun bilgisi degil, dekor)");

        // Geri acilinca yeniden baslar
        _scene.ReducedMotion = false;
        Run(3f, 1900f, 400);
        Assert.AreEqual(30, _scene.Ambient.ActiveCount, "ambiyans geri geldi");
        Assert.Greater(_scene.Backdrop.Aurora.MaxWave(), 0.3f, "aurora yeniden dalgalanir");
    }

    [Test]
    public void WindmillRotorOnStreamedIsland_StopsWithMotionSettings()
    {
        GameObject island = IslandFactory.Create(5);
        try
        {
            WindmillRotor r = island.GetComponentInChildren<WindmillRotor>(true);
            for (int i = 0; i < 300; i++) r.Step(Dt, MotionSettings.ReducedMotion);
            Assert.Greater(r.Omega, 0.1f, "kontrol: doner");

            MotionSettings.Set(true, false);
            float angle = r.AngleDegrees;
            for (int i = 0; i < 120; i++) r.Step(Dt, MotionSettings.ReducedMotion);
            Assert.AreEqual(angle, r.AngleDegrees, 1e-3f, "MotionSettings.ReducedMotion: kanatlar durur");
        }
        finally { Object.Destroy(island); }
    }

    [UnityTest]
    public IEnumerator WindmillRotorUpdate_ReadsMotionSettingsEveryFrame()
    {
        var parent = new GameObject("WindmillParent");
        GameObject island = IslandFactory.Create(6);
        island.transform.SetParent(parent.transform, false);
        WindmillRotor r = island.GetComponentInChildren<WindmillRotor>(true);
        for (int i = 0; i < 60; i++) yield return null;
        float moving = r.AngleDegrees;
        for (int i = 0; i < 30; i++) yield return null;
        Assert.AreNotEqual(moving, r.AngleDegrees, "Update kanatlari dondurur");

        MotionSettings.Set(true, false);
        yield return null;
        yield return null;
        float frozen = r.AngleDegrees;
        for (int i = 0; i < 30; i++) yield return null;
        Assert.AreEqual(frozen, r.AngleDegrees, 1e-3f, "bayrak acik: Update kanatlari durdurur");
        Object.Destroy(parent);
    }

    // ---------------------------------------------------------------- 6) dekor akisi ve yeni kosu

    [Test]
    public void Ring_FlowsWithPlayer_NothingLeftBehind_AllWithinWindow()
    {
        Run(0f, 100f, 10);
        float startZ = _player.position.z;
        for (int i = 0; i < 1500; i++)
        {
            Frame(0f, 100f + i * 0.2f, 12f);
            for (int s = 0; s < BiomeDecorRing.SlotCount; s++)
            {
                float z = _scene.Ring.ZAt(s);
                Assert.GreaterOrEqual(z, _player.position.z - BiomeDecorRing.BehindMeters - 1f, "yuva gerde kaldi: kare " + i);
                Assert.LessOrEqual(z, _player.position.z + BiomeDecorRing.AheadMeters + 40f, "yuva cok onde: kare " + i);
            }
        }
        Assert.Greater(_player.position.z - startZ, 250f, "kontrol: oyuncu ilerledi");
        Assert.AreEqual(10, _scene.Ring.ActiveCount);
    }

    [Test]
    public void NewRun_DistanceDrops_RingAndAmbientRebuiltForNewBiome()
    {
        Run(3f, 1900f, 120);
        Assert.AreEqual(30, _scene.Ambient.AliveOfBiome(3));
        for (int s = 0; s < BiomeDecorRing.SlotCount; s++)
            if (_scene.Ring.IsActive(s)) Assert.AreEqual(3, _scene.Ring.BiomeAtSlot(s));

        _player.position = new Vector3(0f, 0f, 4f);
        Run(0f, 0f, 2);
        Assert.AreEqual(0, _scene.Ambient.ActiveOfBiome(3), "yeni kosu: kar bir anda gider");
        Assert.AreEqual(AmbientField.TargetCount[0], _scene.Ambient.AliveOfBiome(0));
        Assert.AreEqual(BiomeDecorRing.SlotCount, _scene.Ring.ActiveCount);
        for (int s = 0; s < BiomeDecorRing.SlotCount; s++)
        {
            Assert.AreEqual(0, _scene.Ring.BiomeAtSlot(s));
            Assert.GreaterOrEqual(_scene.Ring.ZAt(s), 4f - BiomeDecorRing.BehindMeters - 1f);
        }
    }

    [Test]
    public void Teleport_RingRebuildsAroundThePlayer()
    {
        Run(0f, 100f, 10);
        _player.position = new Vector3(0f, 0f, 3000f);
        Run(0f, 100f, 2);
        for (int s = 0; s < BiomeDecorRing.SlotCount; s++)
            Assert.GreaterOrEqual(_scene.Ring.ZAt(s), 3000f - BiomeDecorRing.BehindMeters - 1f, "yuva isinlanan oyuncunun cevresinde");
    }

    // ---------------------------------------------------------------- 7) atesbocegi

    [Test]
    public void Fireflies_PulseSlowly_MeasuredOnTheQuad_AndStartDim()
    {
        Run(4f, 2500f, 60);
        AmbientField a = _scene.Ambient;
        Assert.AreEqual(16, a.AliveOfBiome(4));

        // Bir atesbocegini 60 sn izle: renk parlakligi zaman icinde dalgalanir.
        int slot = 0;
        while (!a.IsUsed(slot)) slot++;
        var series = new List<float>();
        for (int i = 0; i < 60 * 60; i++)
        {
            Frame(4f, 2500f);
            if (!a.IsUsed(slot) || a.IsRetiring(slot)) continue;
            Color32 c = a.ColorOf(slot);
            series.Add(c.r + c.g + c.b);
        }
        Assert.Greater(series.Count, 60 * 55, "izlenen atesbocegi gorus hacminde kaldi");
        float min = float.MaxValue, max = float.MinValue;
        foreach (float v in series) { min = Mathf.Min(min, v); max = Mathf.Max(max, v); }
        Assert.Greater(max - min, 60f, "nabiz gozle gorulur genlikte");

        float mid = (min + max) * 0.5f;
        int up = 0;
        for (int i = 1; i < series.Count; i++)
            if (series[i - 1] < mid && series[i] >= mid) up++;
        float hz = up / (series.Count * Dt);
        Assert.LessOrEqual(hz, 0.5f, "olculen nabiz " + hz + " Hz <= 0,5");
        Assert.Greater(hz, 0.2f);
    }

    // ---------------------------------------------------------------- 8) ada akisi (WorldStreamer)

    // Oyuncu z=0'da DEGIL de baska bir z'de baslayinca da ada biyomu kosu mesafesinden (StartZ - baslangic z) gelmeli.
    [TestCase(0f)]
    [TestCase(1234.5f)]
    public void Streamer_PlacesIslandsOfTheChunksBiome_AllFiveBiomesAndWindmills(float startZ)
    {
        float origin = Mathf.Floor(startZ);
        var player = new GameObject("IslandPlayer");
        player.transform.position = new Vector3(0f, 0f, startZ);
        var worldGo = new GameObject("IslandWorld");
        try
        {
            var w = worldGo.AddComponent<WorldStreamer>();
            w.BeginOnStart = false;
            w.Player = player.transform;
            w.Begin(777);

            var seen = new HashSet<int>();
            var seenVariants = new HashSet<int>();
            var chunksChecked = new HashSet<float>();
            int windmills = 0;
            float end = ThemeTuning.MetersPerTheme * 5f + 150f;
            for (float z = startZ; z < startZ + end; z += 7f)
            {
                player.transform.position = new Vector3(0f, 0f, z);
                w.Tick(0f);
                foreach (WorldStreamer.ActiveChunk chunk in w.ActiveChunks)
                {
                    if (!chunksChecked.Add(chunk.StartZ)) continue;
                    int biome = IslandFactory.BiomeAt(chunk.StartZ - origin);
                    foreach (GameObject island in chunk.Islands)
                    {
                        int v = IslandFactory.VariantOfMesh(island.GetComponent<MeshFilter>().sharedMesh);
                        Assert.GreaterOrEqual(v, 0);
                        Assert.AreEqual(biome, IslandFactory.BiomeOfVariant(v), "parca z=" + chunk.StartZ + " biyom " + biome + " ada varyanti " + v);
                        seen.Add(biome);
                        seenVariants.Add(v);
                        float ax = Mathf.Abs(island.transform.localPosition.x);
                        Assert.GreaterOrEqual(ax, 10f, "ada telefon kadrajinin gorunur bandinda (x >= 10)");
                        Assert.LessOrEqual(ax, 24f, "ada telefon kadrajinin gorunur bandinda (x <= 24)");
                        if (IslandFactory.HasWindmill(v))
                        {
                            windmills++;
                            Assert.AreEqual(1, island.GetComponentsInChildren<WindmillRotor>(true).Length);
                        }
                    }
                }
            }
            Assert.AreEqual(5, seen.Count, "bes biyomun hepsinde ada goruldu");
            Assert.Greater(windmills, 0, "yel degirmenli adalar goruldu");
            Assert.GreaterOrEqual(seenVariants.Count, 9, "cok sayida varyant kullanildi");
        }
        finally
        {
            Object.Destroy(worldGo);
            Object.Destroy(player);
            IslandFactory.Recolor(new Color32[0], new Color32[0]);
        }
    }

    // ---------------------------------------------------------------- 9) ufuk nesnelerinin telefon kadraji

    private static void InRange(float v, float lo, float hi, string msg)
    {
        Assert.GreaterOrEqual(v, lo, msg);
        Assert.LessOrEqual(v, hi, msg);
    }

    [TestCase(1, DecorKind.TeapotIsland, 0.30f, 0.60f, 0.08f, 0.40f)]
    [TestCase(2, DecorKind.PaperBoat, 0.30f, 0.60f, 0.08f, 0.40f)]
    [TestCase(3, DecorKind.SnowGlobe, 0.30f, 0.60f, 0.14f, 0.18f)]
    [TestCase(4, DecorKind.Zeppelin, 0.35f, 0.50f, 0.14f, 0.20f)]
    public void PhoneFrame_GiantSitsInTheSkyBand_MiddleOfScreen_BigEnough_FullyOnScreen(int biome, DecorKind kind,
        float minW, float maxW, float minH, float maxH)
    {
        _cam.aspect = 390f / 844f;
        Run(biome, ThemeTuning.MetersPerTheme * biome + 100f, 60);
        Assert.IsTrue(_scene.Backdrop.GiantVisible(biome), kind.ToString());
        Bounds b = _scene.Backdrop.GiantWorldBounds(biome);
        Vector3 c = _cam.WorldToViewportPoint(b.center);
        Vector3 lo = _cam.WorldToViewportPoint(b.min);
        Vector3 hi = _cam.WorldToViewportPoint(b.max);
        float fromTop = 1f - c.y;
        InRange(fromTop, 0.12f, 0.32f, kind + " merkez ekran yuksekliginin %12-32'sinde");
        InRange(c.x, 0.2f, 0.8f, kind + " merkez x ekran genisliginin %20-80'inde");
        float width = Mathf.Abs(hi.x - lo.x);
        float height = Mathf.Abs(hi.y - lo.y);
        InRange(width, minW, maxW, kind + " genislik ekran genisligine orani");
        InRange(height, minH, maxH, kind + " yukseklik ekran yuksekligine orani");
        Assert.GreaterOrEqual(Mathf.Min(lo.x, hi.x), 0f, kind + " tamamen ekranda (sol)");
        Assert.LessOrEqual(Mathf.Max(lo.x, hi.x), 1f, kind + " tamamen ekranda (sag)");
        Assert.GreaterOrEqual(1f - Mathf.Max(lo.y, hi.y), 0f, kind + " tamamen ekranda (ust)");
        if (kind == DecorKind.Zeppelin)
        {
            // Govde tek basina (yuzgecsiz, gondolsuz): genislik ekranin ~%40'i, yukseklik >= %12.
            float halfH = BiomeBackdrop.Depth * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * _cam.aspect;
            float scale = _scene.Backdrop.GiantScale(biome);
            float bodyW = 2f * DecorFactory.ZeppelinBodyHalfX * scale / (2f * halfW);
            float bodyH = 2f * DecorFactory.ZeppelinBodyHalfY * scale / (2f * halfH);
            InRange(bodyW, 0.36f, 0.44f, "zeplin govde genisligi ~%40");
            Assert.GreaterOrEqual(bodyH, 0.12f, "zeplin govde yuksekligi >= %12 (yuzgecsiz)");
        }
        _cam.ResetAspect();
    }

    [Test]
    public void SunGiantsAndAurora_OneMeshDrawnAfterClouds_StarsAndMoonOneMeshBehindThem()
    {
        Run(2f, 1300f, 20);
        MeshRenderer front = _scene.Backdrop.FrontObject.GetComponent<MeshRenderer>();
        Assert.IsTrue(_scene.Backdrop.FrontObject.activeInHierarchy);
        Assert.Greater(front.sharedMaterial.renderQueue, 3000, "gunes, dev nesne ve aurora bulutlardan sonra (tek mesh)");
        Run(4f, 2500f, 20);
        MeshRenderer back = _scene.Backdrop.StarMoon.Root.GetComponent<MeshRenderer>();
        Assert.IsTrue(_scene.Backdrop.StarMoon.Root.activeInHierarchy);
        Assert.Less(back.sharedMaterial.renderQueue, 2000, "yildiz + ay bulutlarin arkasinda (tek mesh)");
        Assert.Greater(back.sharedMaterial.renderQueue, 1000, "gok quad'inin onunde");
    }

    [Test]
    public void Sun_StaysSolidThroughTheTransition_InnerFillConstantOpaque_ScaleFollowsSequentialWeight()
    {
        ThemeData t = ThemeData.At(2);
        Color32 outer = DecorFactory.Tone(t.RoadPink, 0.92f);
        Color32 inner = DecorFactory.Tone(t.RoadCream, 1.08f);
        // Gun batimi gecis yayinin iki yani: Nane -> Gun batimi (gelen, blend > 0,5) ve Gun batimi -> Alacakaranlik (giden)
        int seen = 0;
        for (int dir = 0; dir < 2; dir++)
        {
            Run(dir == 0 ? 1f : 2f, 700f, 5);
            for (int i = 1; i <= 99; i++)
            {
                float track = (dir == 0 ? 1f : 2f) + i / 100f;
                Frame(track, 1000f);
                if (!_scene.Backdrop.SunVisible) continue;
                seen++;
                Color32 first = _scene.Backdrop.SunOuterColor, last = _scene.Backdrop.SunInnerColor;
                Assert.AreEqual(255, last.a, "ic dolgu opak");
                Assert.AreEqual(outer.r, first.r); Assert.AreEqual(outer.g, first.g); Assert.AreEqual(outer.b, first.b);
                Assert.AreEqual(inner.r, last.r, "ic dolgu gecis boyunca sabit (halkaya karismaz): iz " + track);
                Assert.AreEqual(inner.g, last.g); Assert.AreEqual(inner.b, last.b);
                float k = _scene.Backdrop.SunScale / BiomeBackdrop.SunRadius;
                float expected = BiomeBackdrop.Weight(2, _scene.From, _scene.To, _scene.Blend);
                Assert.AreEqual(expected, k, 0.01f, "olcek sirali agirliktan");
            }
        }
        Assert.Greater(seen, 20, "kontrol: gunes gecis boyunca gorundu");
    }

    [Test]
    public void Transition_NaneToGunBatimi_Sequential_TeapotLeavesBeforeBoatEnters_NeverOverlapping()
    {
        Run(1f, 700f, 5);
        bool teapotSeen = false, boatSeen = false, teapotGoneBeforeBoat = false;
        float lastTeapotX = float.NaN;
        for (int i = 0; i <= 100; i++)
        {
            Frame(1f + i / 100f, 1000f);
            bool teapot = _scene.Backdrop.GiantVisible(1), boat = _scene.Backdrop.GiantVisible(2);
            Assert.IsFalse(teapot && boat, "capraz solma yok: cikan ve giren ayni anda gorunmez (iz " + (1f + i / 100f) + ")");
            if (teapot) { teapotSeen = true; lastTeapotX = _scene.Backdrop.GiantCenter(1).x; }
            if (boat) { if (!boatSeen && teapotSeen && !teapot) teapotGoneBeforeBoat = true; boatSeen = true; }
        }
        Assert.IsTrue(teapotSeen && boatSeen, "ikisi de sirayla goruldu");
        Assert.IsTrue(teapotGoneBeforeBoat, "once cikan biter, sonra giren belirir");
        // Giden nesne kadrajin kendi yanina dogru cekilir: x, dinlenme x'inin disina gider.
        float halfW = BiomeBackdrop.Depth * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _cam.aspect;
        Assert.Less(lastTeapotX, -0.4f * halfW, "cikan caydanlik sola dogru cekildi (dinlenme -0,4 x yari genislik)");
    }

    [Test]
    public void Aurora_ThreeBandsSitInTheOpenSkyAtTopEightToTwentyPercentOnPhoneFrame_AndWaveClearly()
    {
        _cam.aspect = 390f / 844f;
        Run(3f, 1900f, 120);
        Vector3[] v = _scene.Backdrop.Aurora.Vertices;
        int per = (AuroraBands.Segments + 1) * 2;
        float prevTop = 1f;
        for (int k = 0; k < 3; k++)
        {
            float sum = 0f;
            int n = 0;
            for (int j = AuroraBands.Segments / 2 - 1; j <= AuroraBands.Segments / 2 + 1; j++)
            {
                Vector3 mid = (v[k * per + j * 2] + v[k * per + j * 2 + 1]) * 0.5f;
                Vector3 vp = _cam.WorldToViewportPoint(_scene.Backdrop.Root.TransformPoint(mid));
                sum += 1f - vp.y;
                n++;
            }
            float fromTop = sum / n;
            Assert.GreaterOrEqual(fromTop, 0.05f, "bant " + k + " ust sinir (dalga payi)");
            Assert.LessOrEqual(fromTop, 0.23f, "bant " + k + " alt sinir (dalga payi)");
            Assert.Less(fromTop, prevTop, "bantlar dikey ofsetle ayrilir");
            prevTop = fromTop;
        }
        float max = 0f;
        for (int i = 0; i < 60 * 20; i++) { Frame(3f, 1900f); max = Mathf.Max(max, _scene.Backdrop.Aurora.MaxWave()); }
        Assert.Greater(max, AuroraBands.WaveMeters * 0.6f, "yayla belirgin dalga");
        _cam.ResetAspect();
    }

    [Test]
    public void Install_BuildsAllParts_AndLeavesNothingBehind()
    {
        Assert.IsNotNull(_scene.Backdrop);
        Assert.IsNotNull(_scene.Ring);
        Assert.IsNotNull(_scene.Ambient);
        Assert.AreEqual(1, _root.transform.Find("Biome/DecorRing").childCount, "dekor tek birlesik mesh");
        Assert.IsNotNull(_root.transform.Find("Biome/Backdrop"));
        Assert.AreEqual(30 * 4, _root.transform.Find("Biome/AmbientQuads").GetComponent<MeshFilter>().sharedMesh.vertexCount,
            "ambiyans tek mesh, 30 quad");
        Assert.AreEqual(0, _root.GetComponentsInChildren<Collider>(true).Length, "dekorun collider'i yok");
    }

    [UnityTest]
    public IEnumerator Destroy_RemovesEverything()
    {
        Object.Destroy(_root);
        yield return null;
        yield return null;
        Assert.AreEqual(0, Object.FindObjectsByType<BiomeScene>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
        _root = null;
    }
}
