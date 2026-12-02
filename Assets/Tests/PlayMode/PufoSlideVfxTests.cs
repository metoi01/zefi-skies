using Bendrunner;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;

// Kayma aninda Pufo'nun ustunde/onunde kare parcacik yok (yalniz yerde, govdenin yaninda/arkasinda
// toz); temas tozu dalisin karin ustu poza DEGDIGI anda (egilme aninda degil). Kurulum PufoFeelVfxTests ile ayni.
public class PufoSlideVfxTests
{
    private const float Dt = 1f / 60f;
    private const float Speed = 15f;
    private GameObject _root;
    private Camera _cam;
    private Transform _player;
    private PufoRig _rig;
    private VfxDirector _vfx;
    private CameraJuice _juice;
    private GameObject _coin;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        MotionSettings.Set(false, false);
        _root = new GameObject("SlideVfxRoot");
        var camGo = new GameObject("SlideVfxCam", typeof(Camera));
        camGo.transform.SetParent(_root.transform, false);
        _cam = camGo.GetComponent<Camera>();
        _player = new GameObject("SlideVfxPlayer").transform;
        _player.SetParent(_root.transform, false);
        _player.position = new Vector3(0f, 0f, 4f);
        _rig = PufoFactory.Create(_player);
        _rig.RunSpeed01 = 1f;
        _cam.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
        _vfx = VfxDirector.Install(_root, _player, _cam);
        _vfx.AutoTick = false;
        _juice = _cam.GetComponent<CameraJuice>();
        _juice.AutoTick = false;
        _coin = new GameObject("SlideVfxCoin");
        _coin.transform.SetParent(_root.transform, false);
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
        PlayerEvents.ClearAll();
        MotionSettings.ResetCache();
    }

    private void Frame()
    {
        _player.position += new Vector3(0f, 0f, Speed * Dt);
        _cam.transform.position = new Vector3(0f, 5f, _player.position.z - 8f);
        _rig.Advance(Dt);
        _juice.Tick(Dt);
        _vfx.Tick(Dt);
    }

    private void Frames(int n) { for (int i = 0; i < n; i++) Frame(); }

    // Pufo'nun sinir kutusu (golge haric tum parcalar) + 0,6 m, zemin dahil: icindeki KARE parcaciklar.
    // (Zemin seridi Streak'tir, kare degil.)
    private Bounds PufoBounds()
    {
        Bounds b = default;
        bool first = true;
        foreach (Renderer r in _rig.GetComponentsInChildren<Renderer>())
        {
            if (r.name == "Shadow") continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        b.Expand(1.2f); // her yana 0,6 m
        b.Encapsulate(new Vector3(b.center.x, _player.position.y - 0.05f, b.center.z)); // zemine kadar
        return b;
    }

    private int SquaresAroundPufo()
    {
        Bounds b = PufoBounds();
        int n = 0;
        QuadPool pool = _vfx.Pool;
        for (int i = 0; i < pool.ActiveCount; i++)
        {
            VfxParticle q = pool.ActiveParticle(i);
            if (q.Kind == VfxKind.Square && b.Contains(q.Pos)) n++;
        }
        return n;
    }

    private int GroundStreaks()
    {
        int n = 0;
        QuadPool pool = _vfx.Pool;
        for (int i = 0; i < pool.ActiveCount; i++)
        {
            VfxParticle q = pool.ActiveParticle(i);
            if (q.Kind == VfxKind.Streak && q.Tag == VfxTag.Dust) n++;
        }
        return n;
    }

    private void CoinAtBody()
    {
        _coin.transform.position = _player.position + new Vector3(0f, 0.6f, 0.2f);
        CollisionDetection.CollidedCoin?.Invoke(_coin);
    }

    [Test]
    public void WhileSliding_NoSquaresOverOrInFrontOfPufo_ButGroundDustExists()
    {
        Frames(40);
        // Pozitif kontrol: kosarken govde hizasinda coin parlamasi sayilir (olcum gercekten gorur)
        CoinAtBody();
        Frame();
        int control = SquaresAroundPufo();
        Assert.Greater(control, 0, "pozitif kontrol: coin parlamasi Pufo cevresinde sayildi");
        Frames(60);
        _vfx.Pool.ReleaseAll();
        _vfx.Fever01 = 1f; // Fever izi de acik (kayma aninda govde ustune dusmemeli)
        Frames(20);
        Assert.Greater(_vfx.Pool.ActiveOfTag(VfxTag.Fever), 0, "pozitif kontrol: Fever baslangic halkasi kosarken uretiliyor");
        _vfx.Pool.ReleaseAll();

        PlayerEvents.RaiseSlid();
        int maxAround = 0, maxStreak = 0, maxDust = 0;
        for (int i = 0; i < 40; i++)
        {
            _rig.SlideRemaining01 = 1f - i / 42f;
            if (i % 7 == 3) CoinAtBody(); // kayarken coin: Pufo'nun ustune kare dusmemeli
            if (i == 20) PlayerEvents.RaiseLaneChanged(2); // kayarken serit: kare serit tozu yok
            Frame();
            maxAround = Mathf.Max(maxAround, SquaresAroundPufo());
            maxStreak = Mathf.Max(maxStreak, GroundStreaks());
            maxDust = Mathf.Max(maxDust, _vfx.Pool.ActiveOfTag(VfxTag.Dust));
        }
        // kalkis dogrulmasi boyunca da (kosu tozu kare: dogrulma bitince)
        PlayerEvents.RaiseSlideEnded();
        int exitAround = 0;
        int exitFrames = 0;
        for (int i = 0; i < 40; i++)
        {
            Frame();
            if (!_vfx.SlidePose) break; // dogrulma bitti: normal kosu tozu doner
            exitFrames++;
            exitAround = Mathf.Max(exitAround, SquaresAroundPufo());
        }
        Assert.Greater(exitFrames, 5, "dogrulma birkac kare surer (olcum anlamli)");
        Debug.Log("[SLIDE-VFX] kontrol " + control + ", kayma cevre en cok " + maxAround + ", cikis cevre " + exitAround
                  + ", zemin seridi en cok " + maxStreak + ", toz quad en cok " + maxDust);
        Assert.AreEqual(0, maxAround, "kayma aninda Pufo sinir kutusu + 0,6 m icinde kare parcacik yok");
        Assert.AreEqual(0, exitAround, "kalkis dogrulmasinda da kare yok");
        Assert.AreEqual(0, maxStreak, "Zemin seridi kaldirildi (arkadan nokta gibi okunuyordu)");
        Assert.AreEqual(0, maxDust, "kayma boyunca toz quad yok");
    }

    [Test]
    public void DiveInAir_NoSquaresAroundPufo()
    {
        Frames(40);
        _vfx.Pool.ReleaseAll();
        PlayerEvents.RaiseJumped();
        int maxAround = 0;
        for (int i = 0; i < 30; i++)
        {
            if (i == 8) { _rig.SlideDiving = true; _vfx.Pool.ReleaseAll(); } // ziplama kalkis tozu dalis degil: olcum dalistan
            if (i == 12) CoinAtBody();
            Frame();
            if (i > 8) maxAround = Mathf.Max(maxAround, SquaresAroundPufo());
        }
        Assert.AreEqual(PufoSlidePhase.Dive, _rig.SlidePhase);
        Assert.AreEqual(0, maxAround, "dalista Pufo cevresinde kare yok (coin parlamasi ve artil dahil)");
    }

    [Test]
    public void SlideFov_RisesAbout5Degrees_NotInReducedMotion()
    {
        Frames(20);
        float before = _juice.SlideFovOffset;
        PlayerEvents.RaiseSlid();
        Frames(30);
        float during = _juice.SlideFovOffset;
        PlayerEvents.RaiseSlideEnded();
        Frames(60);
        Debug.Log("[SLIDE-FOV] once " + before + ", kayarken " + during + ", sonra " + _juice.SlideFovOffset);
        Assert.AreEqual(0f, before, 0.05f);
        Assert.That(during, Is.InRange(4f, 6f), "kayarken FOV +4..6 derece (yay)");
        Assert.AreEqual(0f, _juice.SlideFovOffset, 0.2f, "sonra geri");
        _juice.ReducedMotion = true;
        PlayerEvents.RaiseSlid();
        Frames(30);
        Assert.AreEqual(0f, _juice.SlideFovOffset, 1e-6f, "hareketi azaltta FOV degismez");
        PlayerEvents.RaiseSlideEnded();
    }

    [Test]
    public void SlideFov_AtFullSpeed_TotalBoostAtMost14Degrees()
    {
        _juice.Speed01 = 1f;
        Frames(180); // hiz FOV'u (+10, SoftSlowHeavy) oturur
        float speedOnly = _juice.FovOffset;
        PlayerEvents.RaiseSlid();
        float peak = 0f, slidePeak = 0f;
        for (int i = 0; i < 60; i++)
        {
            Frame();
            peak = Mathf.Max(peak, _juice.FovOffset + _juice.SlideFovOffset);
            slidePeak = Mathf.Max(slidePeak, _juice.SlideFovOffset);
        }
        PlayerEvents.RaiseSlideEnded();
        Debug.Log("[SLIDE-FOV] hiz=1: hiz payi " + speedOnly + ", kayma payi tepe " + slidePeak + ", toplam tepe " + peak);
        Assert.Greater(speedOnly, 9.5f, "hiz FOV'u oturdu (olcum anlamli)");
        Assert.LessOrEqual(peak, CameraJuice.MaxTotalFovBoost + 1e-3f, "toplam FOV artisi <= +14 derece");
        Assert.Greater(slidePeak, 3f, "kayma payi kalan boslukta yine okunur");
    }

    [Test]
    public void CoinOverPufo_NotDrawnWhileSliding_RestoredAfter()
    {
        var coin = new GameObject("SlideTestCoin");
        coin.tag = "Coin";
        coin.transform.SetParent(_root.transform, false);
        var col = coin.AddComponent<SphereCollider>();
        col.isTrigger = true;
        var mr = coin.AddComponent<MeshRenderer>();
        coin.AddComponent<MeshFilter>();
        System.Action place = () => { coin.transform.position = _player.position + new Vector3(0f, 0.6f, -0.3f); Physics.SyncTransforms(); };
        Frames(20);
        place(); Frame();
        Assert.IsFalse(mr.forceRenderingOff, "pozitif kontrol: kosarken coin cizilir");
        PlayerEvents.RaiseSlid();
        for (int i = 0; i < 20; i++) { place(); Frame(); }
        Assert.IsTrue(mr.forceRenderingOff, "kayarken Pufo'nun ekran kutusundaki coin cizilmez (onden binmez)");
        Assert.AreEqual(1, _vfx.HiddenCoinRenderers);
        PlayerEvents.RaiseSlideEnded();
        for (int i = 0; i < 60; i++) { place(); Frame(); }
        Assert.IsFalse(mr.forceRenderingOff, "kayma ve dogrulma bitince geri cizilir");
        Assert.AreEqual(0, _vfx.HiddenCoinRenderers);
    }

    [Test]
    public void Contact_HappensAfterDive_WithoutAnyDustQuads()
    {
        Frames(40);
        _vfx.Pool.ReleaseAll();
        PlayerEvents.RaiseSlid();
        int framesToContact = -1;
        for (int i = 0; i < 40 && framesToContact < 0; i++)
        {
            Frame();
            if (_rig.SlideContacts > 0) framesToContact = i;
            else Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust), "temastan once toz yok (kare " + i + ")");
        }
        Assert.Greater(framesToContact, 2, "temas egilme komutundan birkac kare sonra (dalis suresi)");
        Frame();
        Assert.AreEqual(0, _vfx.Pool.ActiveOfTag(VfxTag.Dust), "Temasta toz yok");
        Debug.Log("[SLIDE-VFX] temas " + framesToContact + ". karede");
    }
}
