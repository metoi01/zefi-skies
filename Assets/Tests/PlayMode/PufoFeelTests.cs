using System.Collections;
using System.Reflection;
using Bendrunner;
using Bendrunner.Pufo;
using Bendrunner.Vfx;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// HISS A PlayMode testleri: ziplama hazirlik/firlama sirasi, inis agirligi, egilme uzamasi, artillar, ReducedMotion,
// yarida tutma, abonelik. Sahne yuklenmez; zaman Advance/Tick(1/60) ile elle (WaitForEndOfFrame YOK).
public class PufoFeelTests
{
    private const float Dt = 1f / 60f;
    private GameObject _root;
    private PufoRig _rig;

    [SetUp]
    public void SetUp()
    {
        PlayerEvents.ClearAll();
        _root = new GameObject("PufoFeelRoot");
        _rig = PufoFactory.Create(_root.transform);
        _rig.RunSpeed01 = 1f;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
        PlayerEvents.ClearAll();
    }

    private void Run(float seconds)
    {
        int n = Mathf.CeilToInt(seconds / Dt);
        for (int i = 0; i < n; i++) _rig.Advance(Dt);
    }

    // Rig kokunu balistik tasir (oyuncu ziplamasi gibi): v0 yukari, g asagi; zemine (y 0) inene dek.
    private void Fly(float v0, float g, System.Action perFrame = null)
    {
        float y = 0f, v = v0;
        for (int i = 0; i < 600; i++)
        {
            v -= g * Dt;
            y += v * Dt;
            if (y <= 0f) { _root.transform.position = Vector3.zero; break; }
            _root.transform.position = new Vector3(0f, y, 0f);
            _rig.Advance(Dt);
            perFrame?.Invoke();
        }
    }

    // ------------------------------------------------------------------ Ziplama

    [Test]
    public void Jump_FirstFramesSquashThenStretch()
    {
        PlayerEvents.RaiseLanded();
        Run(1.5f);
        PlayerEvents.RaiseJumped();
        Assert.IsTrue(_rig.IsCrouching, "hazirlik basladi");
        var seq = new float[14];
        for (int i = 0; i < seq.Length; i++) { _rig.Advance(Dt); seq[i] = _rig.S; }
        Assert.Less(seq[0], -0.1f, "ilk karede ezilme");
        float min = Mathf.Min(seq[0], Mathf.Min(seq[1], seq[2]));
        Assert.Less(min, -0.3f, "hazirlik dibi ~ -0,35");
        int firstPos = -1;
        for (int i = 0; i < seq.Length; i++) if (seq[i] > 0f) { firstPos = i; break; }
        Assert.Greater(firstPos, 1, "once ezilme");
        float max = 0f;
        for (int i = firstPos; i < seq.Length; i++) max = Mathf.Max(max, seq[i]);
        Assert.Greater(max, 0.38f, "sonra firlama uzamasi ~ +0,45");
        Assert.IsFalse(_rig.IsCrouching);
    }

    [Test]
    public void Jump_InFlight_HangRoundsAtApex_StretchesWhileRisingAndFalling()
    {
        PlayerEvents.RaiseLanded();
        Run(1.5f);
        PlayerEvents.RaiseJumped();
        float riseS = 0f, apexS = 1f, fallS = 0f, apexEye = 0f;
        Fly(6f, 9.81f, () =>
        {
            float vy = _rig.VerticalSpeed;
            if (vy > 4f) riseS = Mathf.Max(riseS, _rig.S);
            if (Mathf.Abs(vy) < 0.4f) { apexS = Mathf.Min(apexS, _rig.S); apexEye = Mathf.Max(apexEye, _rig.Body.Find("EyeL").localScale.x); }
            if (vy < -4.5f) fallS = Mathf.Max(fallS, _rig.S);
        });
        Assert.Greater(riseS, 0.15f, "yukselirken uzar");
        Assert.Less(apexS, 0.05f, "tepede yuvarlak");
        Assert.Greater(apexEye, 1.15f, "tepede goz iri");
        Assert.Greater(fallS, 0.1f, "duserken uzar");
    }

    [Test]
    public void Landing_SquashesDeepThenOvershootsThenSettles()
    {
        PlayerEvents.RaiseJumped();
        Fly(6f, 9.81f);
        PlayerEvents.RaiseLanded();
        Assert.Greater(_rig.LastLandingSpeed, 4f, "dusus hizi olculdu");
        float min = 0f, maxAfter = -1f;
        bool bottomed = false;
        for (int i = 0; i < 40; i++)
        {
            _rig.Advance(Dt);
            min = Mathf.Min(min, _rig.S);
            if (_rig.S < -0.3f) bottomed = true;
            if (bottomed) maxAfter = Mathf.Max(maxAfter, _rig.S);
        }
        Assert.Less(min, -0.42f, "iniste buyuk ezilme (~ -0,5)");
        Assert.Greater(maxAfter, 0.06f, "asma (toparlanma)");
        Run(2f);
        Assert.AreEqual(0f, _rig.S, 0.03f, "yerlesir");
    }

    private float LandMin(float v0)
    {
        PlayerEvents.RaiseJumped();
        Fly(v0, 9.81f);
        PlayerEvents.RaiseLanded();
        float min = 0f;
        for (int i = 0; i < 40; i++) { _rig.Advance(Dt); min = Mathf.Min(min, _rig.S); }
        Run(2f);
        return min;
    }

    [Test]
    public void Landing_DepthGrowsWithFallSpeed()
    {
        float soft = LandMin(3f);
        float hard = LandMin(10f);
        Assert.Less(hard, soft - 0.05f, "hizli inis daha derin ezer");
    }

    // ------------------------------------------------------------------ Egilme

    [Test]
    public void Slide_LiesLongAndFlat_ThenExitStretchesUpAndHops()
    {
        PlayerEvents.RaiseLanded();
        Run(1.5f);
        PlayerEvents.RaiseSlid();
        Run(0.8f);
        // Yatik govde boyca (yerel y = kosu ekseni) uzun, dikeyde (yerel z) yassi
        // Kesit ince ve yuvarlak (x = z < 0,85), boyca uzun (yatay uzun eksen)
        // Uzama tavani y <= 1,3 -> kesit 0,88
        Assert.LessOrEqual(_rig.Body.localScale.x, 0.9f, "kesit ince (x)");
        Assert.LessOrEqual(_rig.Body.localScale.z, 0.9f, "kesit ince (z)");
        Assert.AreEqual(PufoTuning.SlideLongS, _rig.S, 0.05f, "boyca uzun");

        // PlayerController gibi kalan sure orani biter (kalkis hazirligi: uzama ve yan donus toplanir), sonra kalkis
        _rig.SlideRemaining01 = 0f;
        Run(0.25f);
        PlayerEvents.RaiseSlideEnded();
        float maxS = -1f, maxHop = 0f;
        for (int i = 0; i < 40; i++)
        {
            _rig.Advance(Dt);
            maxS = Mathf.Max(maxS, _rig.S);
            maxHop = Mathf.Max(maxHop, _rig.HopHeight);
        }
        // Kosuya donuste y <= 1,1: kalkis "pop"u kisa (eski olcut > 0,2 idi)
        Assert.Greater(maxS, 0.03f, "kalkista kisa uzama");
        Assert.LessOrEqual(maxS, 0.1f, "kalkista y <= 1,1");
        Assert.Greater(maxHop, 0.03f, "minik sekme");
        Run(2f);
        Assert.AreEqual(1f, _rig.StretchZ, 0.02f);
        Assert.AreEqual(0f, _rig.S, 0.03f);
    }
}
