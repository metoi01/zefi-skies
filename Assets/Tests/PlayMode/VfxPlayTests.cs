using System;
using Bendrunner;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Efekt PlayMode testleri: sahne yuklenmez; kamera, oyuncu ve VfxDirector kodla kurulur.
// Zaman Tick(dt) ile elle ilerletilir (belirleyici, AutoTick kapali).
public class VfxPlayTests
{
    private const float Dt = 1f / 60f;

    private GameObject _root;
    private Camera _cam;
    private Transform _player;
    private VfxDirector _vfx;
    private CameraJuice _juice;
    private float _playerSpeed;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        MotionSettings.Set(false, false);
        _root = new GameObject("VfxTestRoot");
        var camGo = new GameObject("VfxTestCam", typeof(Camera));
        camGo.transform.SetParent(_root.transform, false);
        _cam = camGo.GetComponent<Camera>();
        _cam.fieldOfView = 60f;
        _cam.nearClipPlane = 0.3f;
        _player = new GameObject("VfxTestPlayer").transform;
        _player.SetParent(_root.transform, false);
        _player.position = new Vector3(0f, 0f, 4f);
        PlaceCamera();
        _vfx = VfxDirector.Install(_root, _player, _cam);
        _vfx.AutoTick = false;
        _juice = _cam.GetComponent<CameraJuice>();
        _juice.AutoTick = false;
        _playerSpeed = 0f;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) UnityEngine.Object.Destroy(_root);
        PlayerEvents.ClearAll();
        MotionSettings.ResetCache();
    }

    private void PlaceCamera()
    {
        _cam.transform.position = _player.position + new Vector3(0f, 5f, -8f);
        _cam.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
    }

    // Bir kare: oyuncu ilerler, kamera onu izler (CameraFollow gibi yalniz konum), CameraJuice ve efektler ilerler.
    private void Frame()
    {
        _player.position += new Vector3(0f, 0f, _playerSpeed * Dt);
        _cam.transform.position = _player.position + new Vector3(0f, 5f, -8f);
        _juice.Tick(Dt);
        _vfx.Tick(Dt);
    }

    private void Frames(int n)
    {
        for (int i = 0; i < n; i++) Frame();
    }

    private GameObject MakeCoin(Vector3 pos)
    {
        var coin = new GameObject("VfxTestCoin");
        coin.transform.SetParent(_root.transform, false);
        coin.transform.position = pos;
        return coin;
    }

    // ---- coin ----

    [Test]
    public void CoinEvent_SpawnsSparkle_ThenReturnsEverythingToPool()
    {
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        CollisionDetection.CollidedCoin?.Invoke(coin);

        int n = _vfx.Pool.ActiveOfTag(VfxTag.Coin);
        Assert.That(n, Is.InRange(7, 9), "merkez + 6-8 kare");

        int peak = 0;
        for (int i = 0; i < 60 * 4; i++)
        {
            Frame();
            peak = Mathf.Max(peak, _vfx.Pool.ActiveCount);
            Assert.LessOrEqual(_vfx.Pool.ActiveCount, QuadPool.DefaultCapacity);
        }
        Assert.GreaterOrEqual(peak, 7);
        Assert.AreEqual(0, _vfx.Pool.ActiveCount, "omur fizikten biter: hepsi havuza doner");
    }

    [Test]
    public void CoinEvent_SpawnsAtCoinPosition()
    {
        var coin = MakeCoin(new Vector3(2f, 1.5f, 14f));
        CollisionDetection.CollidedCoin?.Invoke(coin);
        bool atCoin = false;
        for (int i = 0; i < _vfx.Pool.ActiveCount; i++)
            if ((_vfx.Pool.ActiveParticle(i).Pos - coin.transform.position).sqrMagnitude < 1e-6f) atCoin = true;
        Assert.IsTrue(atCoin, "merkez pirilti coin konumunda");
    }

    [Test]
    public void ChainedCoins_GrowSparkle_FiveSteps()
    {
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        var sizes = new int[5];
        for (int k = 0; k < 5; k++)
        {
            int before = _vfx.Pool.ActiveCount;
            CollisionDetection.CollidedCoin?.Invoke(coin);
            sizes[k] = _vfx.Pool.ActiveCount - before;
            Frame(); // zincir: 2 sn'den kisa aralik
        }
        Assert.AreEqual(7, sizes[0], "ilk coin: merkez + 6");
        Assert.AreEqual(9, sizes[4], "5. basamak: merkez + 8");
        // En son merkez pirilti en buyuk: 4 + 4 = 8 ic piksel
        float maxCore = 0f;
        for (int i = 0; i < _vfx.Pool.ActiveCount; i++)
            maxCore = Mathf.Max(maxCore, _vfx.Pool.ActiveParticle(i).SizePx);
        Assert.AreEqual(8f, maxCore, 0.01f);
    }

    [Test]
    public void CoinFlood_NeverExceedsBudget()
    {
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        for (int i = 0; i < 200; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
        Assert.LessOrEqual(_vfx.Pool.ActiveCount, QuadPool.DefaultCapacity);
        Assert.LessOrEqual(_vfx.Pool.PeakActive, QuadPool.DefaultCapacity);
        Frames(60 * 4);
        Assert.AreEqual(0, _vfx.Pool.ActiveCount);
    }

    // ---- toz ----

    [Test]
    public void Landed_SpawnsDustRing()
    {
        _playerSpeed = 15f;
        Frames(3);
        PlayerEvents.RaiseLanded();
        Assert.GreaterOrEqual(_vfx.Pool.ActiveOfTag(VfxTag.Dust), 10, "halka toz");
        _playerSpeed = 0f; // kosu tozu da durur
        Frames(60 * 4);
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust));
    }

    [Test]
    public void FootDust_FrequencyFollowsSpeed()
    {
        int Count(float speed)
        {
            var go = new GameObject("DustRig");
            var pool = new QuadPool(go.transform, 80);
            var ctx = new VfxContext(pool, _cam);
            var dust = new DustPuff(ctx);
            int total = 0;
            for (int i = 0; i < 360; i++)
            {
                total += dust.Run(Vector3.zero, speed, Dt);
                pool.Tick(Dt, _cam);
            }
            pool.Dispose();
            UnityEngine.Object.Destroy(go);
            return total;
        }
        int slow = Count(10f);
        int fast = Count(20f);
        Assert.Greater(slow, 10);
        Assert.AreEqual(2f, fast / (float)slow, 0.25f);
    }

    [Test]
    public void LevelUp_And_NearMiss_And_FeverBurst_Spawn()
    {
        _playerSpeed = 15f;
        Frames(3);
        _vfx.NotifyLevelUp(_player.position + Vector3.up);
        Assert.AreEqual(20, _vfx.Pool.ActiveOfTag(VfxTag.LevelUp), "14 halka + 6 parilti");
        _vfx.NotifyNearMiss(_player.position + new Vector3(1.2f, 1f, 3f));
        Assert.AreEqual(1, _vfx.Pool.ActiveOfTag(VfxTag.NearMiss));
        _vfx.Fever01 = 1f;
        Frame();
        Assert.GreaterOrEqual(_vfx.Pool.ActiveOfTag(VfxTag.Fever), 18, "Fever baslarken halka patlamasi");
    }

    // Fever'da surekli iz karesi yok; yalniz esikte baslangic halkasi + yere yatik serit.
    // KIRILIR: esigin altinda kare/serit cikarsa, esikte halka cikmazsa ya da Fever surerken kareler surekli uretilirse.
    [Test]
    public void Fever_OnlyAboveHalf_BurstThenNoContinuousSquares_RibbonStays()
    {
        _playerSpeed = 15f;
        _vfx.Fever01 = 0.4f;
        Frames(120);
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Fever));
        Assert.IsFalse(_vfx.Ribbon.Visible);
        _vfx.Fever01 = 0.9f;
        Frame();
        Assert.Greater(_vfx.Pool.ActiveOfTag(VfxTag.Fever), 0, "esikte baslangic halkasi");
        Frames(60 * 6);
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Fever), "Fever surerken surekli kare yok");
        Assert.IsTrue(_vfx.Ribbon.Visible, "Fever izi: gokkusagi seridi");
        _vfx.Fever01 = 0f;
        Frames(120);
        Assert.IsFalse(_vfx.Ribbon.Visible, "bitince serit toplanir");
    }

    [Test]
    public void SpeedLines_AppearWithSpeed_NotAtRest()
    {
        _playerSpeed = 15f;
        _vfx.Speed01 = 0f;
        Frames(120);
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.SpeedLine));
        _vfx.Speed01 = 1f;
        int max = 0;
        for (int i = 0; i < 180; i++)
        {
            Frame();
            max = Mathf.Max(max, _vfx.Pool.ActiveOfTag(VfxTag.SpeedLine));
        }
        Assert.Greater(max, 3);
        Assert.LessOrEqual(max, SpeedLines.MaxConcurrent);
    }

    // ---- soak: 5000 karede yeni nesne / GC yok ----

    [Test]
    public void FiveThousandFrames_NoNewObjects_PoolSizeConstant_AndBudgetHolds()
    {
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        _playerSpeed = 18f;
        _vfx.Speed01 = 1f;
        _vfx.Fever01 = 1f;
        Frames(30); // isinma: ilk karelerin tek seferlik ayirmalari

        int created = QuadPool.TotalCreated;
        long mem0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        int peak = 0;
        for (int i = 0; i < 5000; i++)
        {
            if (i % 7 == 0) CollisionDetection.CollidedCoin?.Invoke(coin);
            if (i % 40 == 0) PlayerEvents.RaiseLanded();
            if (i % 50 == 0) PlayerEvents.RaiseLaneChanged(i % 100 == 0 ? 0 : 2);
            if (i % 90 == 0) _vfx.NotifyNearMiss(_player.position + new Vector3(1f, 1f, 3f));
            if (i % 600 == 0) _vfx.NotifyLevelUp(_player.position + Vector3.up);
            Frame();
            peak = Mathf.Max(peak, _vfx.Pool.ActiveCount);
            if (_vfx.Pool.ActiveCount > QuadPool.DefaultCapacity) Assert.Fail("butce asildi, kare " + i);
        }
        Assert.AreEqual(created, QuadPool.TotalCreated, "havuz boyutu sabit: yeni quad yok");
        long grown = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - mem0;
        Assert.Less(grown, 128 * 1024, "5000 karede yonetilen bellek buyumesi (yaklasik GC olcusu): " + grown + " B");
        Assert.Greater(peak, 20, "test gercekten yuk uretti");

        _vfx.Fever01 = 0f;
        _vfx.Speed01 = 0f;
        _playerSpeed = 0f;
        Frames(60 * 6);
        Assert.AreEqual(0, _vfx.Pool.ActiveCount, "olaylar bitince tum parcalar havuza doner");
    }

    // ---- ReducedMotion ----

    [Test]
    public void ReducedMotion_NoLinesNoDustNoTrail_AndCameraStaysPut()
    {
        var juice = _juice;
        float baseFov = _cam.fieldOfView;
        Quaternion baseRot = _cam.transform.rotation;

        _vfx.ReducedMotion = true;
        _playerSpeed = 20f;
        _vfx.Speed01 = 1f;
        _vfx.Fever01 = 1f;
        for (int i = 0; i < 240; i++)
        {
            if (i == 30) PlayerEvents.RaiseLaneChanged(2);
            if (i == 60) PlayerEvents.RaiseLanded();
            if (i == 90) PlayerEvents.RaiseHit();
            if (i == 100) _vfx.NotifyNearMiss(_player.position + new Vector3(1f, 1f, 3f));
            Frame();
            Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.SpeedLine), "hiz cizgisi yok");
            Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust), "toz yok");
            Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Fever), "Fever izi yok");
            Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.NearMiss), "near-miss cizgisi yok");
            Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Impact));
        }
        Assert.AreEqual(baseFov, _cam.fieldOfView, 1e-4f, "FOV sabit");
        Assert.AreEqual(0f, juice.FovOffset, 1e-6f);
        Assert.AreEqual(0f, juice.Roll, 1e-6f);
        Assert.AreEqual(0f, juice.Pitch, 1e-6f, "sarsinti yok");
        Assert.AreEqual(0f, Quaternion.Angle(baseRot, _cam.transform.rotation), 0.05f, "kamera donusu degismez");
    }

    [Test]
    public void ReducedMotion_CoinAndLevelUp_AreSingleStaticSquare()
    {
        _vfx.ReducedMotion = true;
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        CollisionDetection.CollidedCoin?.Invoke(coin);
        Assert.AreEqual(1, _vfx.Pool.ActiveOfTag(VfxTag.Coin));
        Assert.AreEqual(Vector3.zero, _vfx.Pool.ActiveParticle(0).Vel);
        _vfx.NotifyLevelUp(_player.position);
        Assert.AreEqual(1, _vfx.Pool.ActiveOfTag(VfxTag.LevelUp));
    }

    [Test]
    public void NormalMotion_Control_ProducesLinesAndWidensFov()
    {
        var juice = _juice;
        _playerSpeed = 20f;
        _vfx.Speed01 = 1f;
        int maxLines = 0;
        for (int i = 0; i < 60 * 5; i++)
        {
            Frame();
            maxLines = Mathf.Max(maxLines, _vfx.Pool.ActiveOfTag(VfxTag.SpeedLine));
        }
        Assert.Greater(maxLines, 0, "kontrol: ReducedMotion kapaliyken cizgi var");
        Assert.AreEqual(70f, _cam.fieldOfView, 0.5f, "tam hizda FOV 60 -> 70");
        Assert.AreEqual(10f, juice.FovOffset, 0.5f);
    }

    // ---- kamera hissi ----

    [Test]
    public void CameraJuice_LaneChange_RollsAboutOneAndHalfDegrees_ThenSettles()
    {
        var juice = _juice;
        PlayerEvents.RaiseLaneChanged(2); // saga
        float maxAbs = 0f, sign = 0f;
        for (int i = 0; i < 90; i++)
        {
            juice.Tick(Dt);
            if (Mathf.Abs(juice.Roll) > maxAbs) { maxAbs = Mathf.Abs(juice.Roll); sign = Mathf.Sign(juice.Roll); }
        }
        Assert.AreEqual(1.5f, maxAbs, 0.2f);
        Assert.AreEqual(-1f, sign, "saga gecerken saat yonunde yatar");
        Assert.AreEqual(0f, juice.Roll, 0.01f, "yalpa yayla sifira doner");
    }

    [Test]
    public void CameraJuice_Landing_ShakesAboutOneInternalPixel()
    {
        var juice = _juice;
        PlayerEvents.RaiseLanded();
        float maxAbs = 0f;
        for (int i = 0; i < 60; i++)
        {
            juice.Tick(Dt);
            maxAbs = Mathf.Max(maxAbs, Mathf.Abs(juice.Pitch));
        }
        float onePx = 60f / 320f;
        Assert.AreEqual(onePx, maxAbs, onePx * 0.15f);
        Assert.AreEqual(0f, juice.Pitch, 0.01f);
    }

    // ---- abonelik sizintisi ----

    [Test]
    public void Disabled_NoLongerReactsToEvents()
    {
        _vfx.enabled = false;
        PlayerEvents.RaiseLanded();
        var coin = MakeCoin(new Vector3(0f, 1.5f, 14f));
        CollisionDetection.CollidedCoin?.Invoke(coin);
        Assert.AreEqual(0, _vfx.Pool.ActiveCount);
        _vfx.enabled = true;
        PlayerEvents.RaiseLanded();
        Assert.Greater(_vfx.Pool.ActiveCount, 0, "yeniden acilinca tekrar abone");
    }

    [UnityTest]
    public System.Collections.IEnumerator DestroyedDirector_LeavesNoSubscriptions_EventsRaiseNoErrors()
    {
        int coinHandlers = CollisionDetection.CollidedCoin != null ? CollisionDetection.CollidedCoin.GetInvocationList().Length : 0;
        Assert.GreaterOrEqual(coinHandlers, 1, "kurulumda abone var");

        UnityEngine.Object.Destroy(_vfx.gameObject);
        UnityEngine.Object.Destroy(_cam.GetComponent<CameraJuice>());
        yield return null;

        int after = CollisionDetection.CollidedCoin != null ? CollisionDetection.CollidedCoin.GetInvocationList().Length : 0;
        Assert.AreEqual(coinHandlers - 1, after, "OnDestroy sonrasi coin aboneligi kalmadi");

        var coin = MakeCoin(Vector3.zero);
        CollisionDetection.CollidedCoin?.Invoke(coin);
        PlayerEvents.RaiseJumped();
        PlayerEvents.RaiseLanded();
        PlayerEvents.RaiseSlid();
        PlayerEvents.RaiseSlideEnded();
        PlayerEvents.RaiseLaneChanged(0);
        PlayerEvents.RaiseHit();
        CollisionDetection.PowerUpCollected?.Invoke();
        yield return null;
        LogAssert.NoUnexpectedReceived();
    }
}
