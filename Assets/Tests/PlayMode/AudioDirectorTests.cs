using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Bendrunner;
using Bendrunner.Audio;
using Bendrunner.Core.Score;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Profiling;

// AudioDirector PlayMode testleri. Sahne yuklenmez; nesneler kodla kurulur, katalog Resources yedeginden gelir.
public class AudioDirectorTests
{
    private GameObject _go;
    private AudioDirector _director;
    private double _now;

    [SetUp]
    public void SetUp()
    {
        AudioLevels.UseStore(new InMemorySaveStore());   // gercek PlayerPrefs'e dokunma
        _now = 100.0;
        AudioDirector.ResetSuspendState();
        AudioListener.pause = false;
        _go = new GameObject("TestAudioDirector");
        _director = _go.AddComponent<AudioDirector>();
        _director.Clock = () => _now;
        _director.Build();
    }

    [TearDown]
    public void TearDown()
    {
        if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        AudioLevels.UseStore(new InMemorySaveStore());
        AudioDirector.ResetSuspendState();
        AudioListener.pause = false;
    }

    [Test]
    public void Build_LoadsCatalogFromResources_AndCreatesVoicePlusMusicSources()
    {
        Assert.IsTrue(_director.IsBuilt);
        Assert.IsNotNull(_director.catalog, "Resources yedegi katalogu bulamadi");
        Assert.AreEqual(AudioDirector.SfxVoices + 1, _go.GetComponents<AudioSource>().Length);
    }

    [Test]
    public void Build_Twice_DoesNotAddSources()
    {
        _director.Build();
        Assert.AreEqual(AudioDirector.SfxVoices + 1, _go.GetComponents<AudioSource>().Length);
    }

    [Test]
    public void Play_Coin_StartsOneVoice_WithSynthesizedNote_NotTheOldClip()
    {
        Assert.IsTrue(_director.Play(SfxId.Coin));
        Assert.AreEqual(1, _director.PlayedCount);
        var sources = _go.GetComponents<AudioSource>();
        Assert.IsTrue(sources.Any(s => s.clip != null && _director.CoinClips.Contains(s.clip)), "sentez notasi calmali");
        Assert.IsNull(_director.catalog.coin, "katalog eski sfx_coin.wav'a bagli degil (calamaz, build'e girmez)");
    }

    [Test]
    public void SetEnabledFalse_IsSilent_AndEnableRestoresSound()
    {
        _director.SetEnabled(false);
        Assert.IsFalse(_director.Play(SfxId.Coin));
        Assert.AreEqual(0, _director.PlayedCount);

        _director.SetEnabled(true);
        Assert.IsTrue(_director.Play(SfxId.Coin));
        Assert.AreEqual(1, _director.PlayedCount);
    }

    [Test]
    public void Locked_SwallowsPlay_UntilUnlock()
    {
        UnityEngine.Object.DestroyImmediate(_go);
        _go = new GameObject("TestAudioDirectorLocked");
        _director = _go.AddComponent<AudioDirector>();
        _director.requireUnlock = true;
        _director.Build();

        Assert.IsTrue(_director.IsLocked);
        Assert.IsFalse(_director.Play(SfxId.Click), "kilitliyken yutulmali");
        Assert.AreEqual(0, _director.PlayedCount);
        Assert.IsTrue(AudioListener.pause);

        _director.Unlock();
        Assert.IsFalse(_director.IsLocked);
        Assert.IsFalse(AudioListener.pause);
        Assert.IsTrue(_director.Play(SfxId.Click));
        Assert.AreEqual(1, _director.PlayedCount);
    }

    private void Coin(double at)
    {
        _now = at;
        CollisionDetection.CollidedCoin?.Invoke(null);
    }

    [Test]
    public void Build_Synthesizes_FivePentatonicClips_AtStartup()
    {
        Assert.AreEqual(CoinPitchRamp.Steps, _director.CoinClips.Count);
        foreach (var clip in _director.CoinClips)
        {
            Assert.IsNotNull(clip);
            Assert.AreEqual(1, clip.channels);
            Assert.AreEqual(CoinSynth.SampleRate, clip.frequency);
            Assert.AreEqual(CoinSynth.LengthSamples, clip.samples);
        }
    }

    [Test]
    public void ConsecutiveCoinEvents_PlaySynthNotes_InPentatonicOrder_ThenSway()
    {
        int[] expected = { 0, 1, 2, 3, 4, 2, 4 };
        for (int i = 0; i < expected.Length; i++)
        {
            Coin(100.0 + i * 0.45);
            Assert.AreEqual(expected[i], _director.LastCoinStep, "coin " + (i + 1));
        }
        Assert.AreEqual(expected.Length, _director.CoinNotesPlayed);
        Assert.AreEqual(expected.Length, _director.PlayedCount);
        var stray = _go.GetComponents<AudioSource>().Where(s => s.isPlaying && !s.loop && s.clip != null && !_director.CoinClips.Contains(s.clip))   // klipsiz kaynak ses vermez
            .Select(s => s.clip.name).ToArray();
        CollectionAssert.IsEmpty(stray, "yalniz sentez coin notalari caldi (muzik haric)");
        Assert.AreEqual(1f, _director.LastPitch, 1e-6f, "perde sabit: rastgele/yari ton yok");
    }

    [Test]
    public void CoinEvent_PlaysTheClipOfThatNote()
    {
        Coin(100.0);
        Coin(100.3);
        var playing = _go.GetComponents<AudioSource>().Where(s => s.clip != null && _director.CoinClips.Contains(s.clip)).Select(s => s.clip).ToArray();
        Assert.Contains(_director.CoinClips[0], playing);
        Assert.Contains(_director.CoinClips[1], playing);
    }

    [Test]
    public void TwoSecondsWithoutCoins_ReturnsToFirstNote()
    {
        Coin(100.0);
        Coin(100.3);
        Assert.AreEqual(1, _director.LastCoinStep);
        Coin(102.6);
        Assert.AreEqual(0, _director.LastCoinStep);
    }

    // KIRILIR: hiz sinirlayici kaldirilirsa (20 coin/sn -> 20 nota/sn).
    [Test]
    public void TwentyCoinsPerSecond_PlaysAtMostFiveNotesPerSecond()
    {
        for (int i = 0; i < 40; i++) Coin(100.0 + i / 20.0);     // 2 sn, saniyede 20 coin

        Assert.LessOrEqual(_director.CoinNotesPlayed, 10, "iki saniyede en cok 10 nota");
        Assert.GreaterOrEqual(_director.CoinNotesPlayed, 5, "merdiven calindi");
    }

    [Test]
    public void SkippedCoin_DoesNotAdvanceTheScale()
    {
        Coin(100.0);      // nota 0
        Coin(100.05);     // atlanir
        Coin(100.1);      // atlanir
        Coin(100.2);      // nota 1 (basamak yalniz calinan notada ilerler)
        Assert.AreEqual(2, _director.CoinNotesPlayed);
        Assert.AreEqual(1, _director.LastCoinStep);
    }

    [Test]
    public void CoinNotes_NeverExceedMaxConcurrentCoinVoices()
    {
        for (int i = 0; i < 12; i++) Coin(100.0 + i * CoinRateLimiter.MinInterval);
        int coinVoices = _go.GetComponents<AudioSource>().Count(s => s.isPlaying && s.clip != null && _director.CoinClips.Contains(s.clip));
        Assert.LessOrEqual(coinVoices, AudioDirector.MaxCoinVoices);
        Assert.Greater(coinVoices, 0, "sayac bir sey olcmuyor: hic coin sesi calmiyor");
    }

    [Test]
    public void CoinDoesNotPlay_WhenSoundOff()
    {
        _director.SetEnabled(false);
        Coin(100.0);
        Assert.AreEqual(0, _director.CoinNotesPlayed);
        Assert.AreEqual(0, _director.PlayedCount);
    }

    [Test]
    public void GameRestart_ResetsScaleAndRateLimit()
    {
        Coin(100.0);
        Coin(100.3);
        GameLogic.OnGameReset?.Invoke();
        Coin(100.31);        // sinir da sifirlandi: 0,01 sn sonra bile calar, ilk nota
        Assert.AreEqual(3, _director.CoinNotesPlayed);
        Assert.AreEqual(0, _director.LastCoinStep);
    }

    // ---- ses seviyeleri ----

    [Test]
    public void SfxLevel_ScalesCoinNote_AndOtherSfx()
    {
        AudioLevels.SetSfx(0.5f);
        Coin(100.0);
        Assert.AreEqual(0.5f * AudioDirector.CoinChannelGain, _director.LastSfxVolume, 1e-5f);

        _now += 0.2;
        _director.PlayClick();
        Assert.AreEqual(0.5f, _director.LastSfxVolume, 1e-5f);

        AudioLevels.SetSfx(0f);
        Coin(101.0);
        Assert.AreEqual(0f, _director.LastSfxVolume, 1e-6f);
    }

    [Test]
    public void MusicLevel_ChangesMusicSourceVolume()
    {
        AudioLevels.SetMusic(1f);
        Assert.AreEqual(AudioDirector.MusicBaseGain, _director.MusicSourceVolume, 1e-5f);
        AudioLevels.SetMusic(0.2f);
        Assert.AreEqual(AudioDirector.MusicBaseGain * 0.2f, _director.MusicSourceVolume, 1e-5f);
        AudioLevels.SetMusic(0f);
        Assert.AreEqual(0f, _director.MusicSourceVolume, 1e-6f);
    }

    [Test]
    public void MusicDefault_IsCalibratedAboutElevenDbBelowCoinNote()
    {
        // varsayilan kaydirici: muzik RMS'i coin notasinin en gurultulu 100 ms RMS'inin ~11 dB altinda (eskiden ~8; SFX +3 dB
        // daha belirgin). Pencere [-12,5; -9,5]: eski -8 dB'lik denge bu testi KIRAR.
        const double musicSourceRmsDbfs = AudioDirector.MusicClipRmsDbfs;
        double chime = Enumerable.Range(0, CoinPitchRamp.Steps)
            .Max(s => AudioMeasure.LoudestWindowRmsDbfs(CoinSynth.RenderStep(s), CoinSynth.SampleRate / 10))
            + AudioMeasure.ToDb(AudioDirector.CoinChannelGain);
        double music = musicSourceRmsDbfs + AudioMeasure.ToDb(AudioDirector.MusicBaseGain * SaveData.DefaultMusicVolume);
        Assert.AreEqual(-11.0, music - chime, 1.5, "muzik coin'in ~11 dB altinda olmali");
    }

    [UnityTest]
    public IEnumerator MusicVolume_FollowsLevelsEachFrame_WithDucker()
    {
        AudioLevels.SetMusic(0.6f);
        GameLogic.OnGameRestartHold?.Invoke();           // muzik kisilir
        yield return new WaitForSecondsRealtime(2.5f);   // SoftSlowHeavy yayi gercek zamanda yerlesir (kare sayisi degil)
        Assert.Less(_director.MusicSourceVolume, AudioDirector.MusicBaseGain * 0.6f * 0.5f, "ducker carpani uygulanmali");
        Assert.Greater(_director.MusicSourceVolume, 0f);
    }

    [Test]
    public void GameEvents_PlayExpectedSounds()
    {
        PlayerEvents.RaiseJumped();
        Assert.AreEqual(1, _director.PlayedCount, "zipla");

        PlayerEvents.RaiseSlid();
        Assert.AreEqual(2, _director.PlayedCount, "egil");
        Assert.AreEqual(AudioDirector.SlidePitch, _director.LastPitch, 1e-4f);

        CollisionDetection.CollidedInvinciblePowerUp?.Invoke(null);
        Assert.AreEqual(3, _director.PlayedCount, "guclendirici");

        GameLogic.OnGameRestartHold?.Invoke();
        Assert.AreEqual(4, _director.PlayedCount, "oyun sonu");
    }

    [Test]
    public void NamedHelpers_PlayOneSoundEach()
    {
        // aralikli: ayni anda calsalar kalabalik kurali (SfxMix) tik sesini atlar
        _director.PlayNearMiss(); _now += 0.3;
        _director.PlayFeverStart(); _now += 0.3;
        _director.PlayFeverLevelUp(); _now += 0.3;
        _director.PlayFeverEnd(); _now += 0.3;
        _director.PlayNewRecord(); _now += 0.3;
        _director.PlayClick();
        Assert.AreEqual(6, _director.PlayedCount);
    }

    // ---- ses dili: sentez klipleri, guclendirici turleri, tekrar siniri, kalabalik ----

    [Test]
    public void EverySfx_PlaysASynthesizedClip_NotTheOldCatalogClip()
    {
        foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
        {
            if (id == SfxId.Coin) continue;
            _now += 1.0;
            Assert.IsTrue(_director.Play(id), id + " caldi");
            AudioClip expected = _director.SynthClips[(int)AudioDirector.SynthClipFor(id)];
            Assert.IsTrue(_go.GetComponents<AudioSource>().Any(s => s.isPlaying && s.clip == expected), id + " sentez klibi");
        }
        Assert.AreEqual(Enum.GetValues(typeof(SynthClip)).Length, _director.SynthClips.Count);
    }

    [Test]
    public void PowerUpKinds_EachPlayItsOwnMotif()
    {
        Action<GameObject>[] events =
        {
            CollisionDetection.CollidedInvinciblePowerUp, CollisionDetection.CollidedCoinPowerUp,
            CollisionDetection.CollidedJumpPowerUp, CollisionDetection.CollidedMagnetPowerUp
        };
        SynthClip[] clips = { SynthClip.PowerUpShield, SynthClip.PowerUpDouble, SynthClip.PowerUpJump, SynthClip.PowerUpMagnet };
        for (int i = 0; i < events.Length; i++)
        {
            _now += 1.0;
            events[i]?.Invoke(null);
            AudioClip expected = _director.SynthClips[(int)clips[i]];
            Assert.IsTrue(_go.GetComponents<AudioSource>().Any(s => s.isPlaying && s.clip == expected), clips[i] + " caldi");
        }
        Assert.AreEqual(4, _director.PlayedCount);
    }

    // KIRILIR: ayni sesin tekrar siniri kaldirilirsa (ust uste "vuus vuus vuus").
    [Test]
    public void SameSfx_NotRepeatedFasterThanSixHz()
    {
        Assert.IsTrue(_director.Play(SfxId.Slide, AudioDirector.SlidePitch));
        _now += 0.1;
        Assert.IsFalse(_director.Play(SfxId.Slide, AudioDirector.SlidePitch), "0,1 sn sonra ayni ses: atlanir");
        _now += 0.07;
        Assert.IsTrue(_director.Play(SfxId.Slide, AudioDirector.SlidePitch), "1/6 sn sonra: calar");
        Assert.IsTrue(_director.Play(SfxId.Jump, AudioDirector.LandPitch), "baska ses engellenmez");
        Assert.AreEqual(1, _director.SuppressedCount);
    }

    // KIRILIR: kalabalik kurali kaldirilirsa (ayni anda 4+ belirgin ses tam seviyede).
    [Test]
    public void Crowd_LowPrioritySkipped_OthersDucked_WhenThreeProminent()
    {
        AudioLevels.SetSfx(1f);
        Assert.IsTrue(_director.Play(SfxId.FeverStart));
        Assert.AreEqual(1f, _director.LastSfxVolume, 1e-6f, "ilk ses tam");
        Assert.IsTrue(_director.Play(SfxId.Jump));
        Assert.AreEqual(SfxMix.CrowdGain, _director.LastSfxVolume, 1e-6f, "olay sesi (High) calarken ziplama kisik");
        Assert.IsTrue(_director.Play(SfxId.NewRecord));
        Assert.IsFalse(_director.Play(SfxId.Click), "3 belirgin ses varken tik (Low) atlanir");
        Assert.IsFalse(_director.PlayCoinNote(0), "coin (Low) da atlanir");
        Assert.IsTrue(_director.Play(SfxId.GameOver));
        Assert.AreEqual(SfxMix.CrowdGain, _director.LastSfxVolume, 1e-6f, "kalabalikta High da kisik");

        _now += SfxMix.ProminentSeconds + 0.01;
        Assert.IsTrue(_director.Play(SfxId.Click), "belirginlik gecince tik calar");
        Assert.AreEqual(1f, _director.LastSfxVolume, 1e-6f);
    }

    [Test]
    public void PlayRequested_LogsEveryRequest_WithOutcome()
    {
        var log = new System.Collections.Generic.List<string>();
        _director.PlayRequested = (t, id, pitch, played) => log.Add(id + ":" + played);
        Coin(100.0);
        Coin(100.05);
        _director.Play(SfxId.Jump);
        CollisionDetection.CollidedMagnetPowerUp?.Invoke(null);
        CollectionAssert.AreEqual(new[] { "Coin:True", "Coin:False", "Jump:True", "PowerUp:True" }, log);
    }

    // Sahne gecisinde yeniden sentez yok: ikinci yonetmen ayni klipleri kullanir, yok edilen yonetmen klipleri silmez.
    // KIRILIR: onbellek kaldirilirsa (her Build sentezler).
    [Test]
    public void SecondDirector_ReusesCachedClips_NoResynthesis()
    {
        int before = AudioDirector.SynthesisCount;
        AudioClip coin0 = _director.CoinClips[0], jump = _director.SynthClips[(int)SynthClip.Jump];
        UnityEngine.Object.DestroyImmediate(_go);
        _go = new GameObject("TestAudioDirector2");
        _director = _go.AddComponent<AudioDirector>();
        _director.Clock = () => _now;
        _director.Build();
        Assert.AreEqual(before, AudioDirector.SynthesisCount, "yeniden sentez yapilmadi");
        Assert.AreSame(coin0, _director.CoinClips[0]);
        Assert.AreSame(jump, _director.SynthClips[(int)SynthClip.Jump]);
        Assert.IsTrue(jump != null, "ilk yonetmen yok edilince klip yasiyor");
        Assert.AreEqual(HideFlags.DontUnloadUnusedAsset, jump.hideFlags & HideFlags.DontUnloadUnusedAsset, "sahne bosaltmasi klipleri silmez");
    }

    private static byte[] s_sink;

    private static double Median(double[] v)
    {
        var c = (double[])v.Clone();
        Array.Sort(c);
        return c[c.Length / 2];
    }

    // Calisirken GC yok: coin yolu (CoinChain + PlayCoinNote), guclendirici motifi (PlayPowerUp) ve SFX calma (tekrar siniri,
    // kalabalik karari, havuz) yonetilen bellek ayirmaz. Sayac: ProfilerRecorder "GC Allocated In Frame" (Unity Mono'da
    // GC.GetAllocatedBytesForCurrentThread hep 0; BiomeGcCalibrationTests). POZITIF KONTROL: kare basina 64 B sayacta gorunmeli.
    // KIRILIR: PlayCoinNote'a lambdali RemoveAll (delege tahsisi) geri gelirse.
    [UnityTest]
    public IEnumerator PlayingSfx_CoinAndPowerUpPaths_AllocateNothing()
    {
        Action playAll = () =>
        {
            _now += 0.3;
            CollisionDetection.CollidedCoin?.Invoke(null);                 // HandleCoin -> CoinChain -> PlayCoinNote
            _now += 0.2;
            _director.Play(SfxId.Jump);
            _director.Play(SfxId.Slide, AudioDirector.SlidePitch);
            _director.PlayPowerUp(Bendrunner.Core.Chunks.PowerUpKind.Magnet);
        };
        for (int i = 0; i < 30; i++) playAll();                             // isinma (JIT, ilk yollar)
        int coins0 = _director.CoinNotesPlayed, played0 = _director.PlayedCount;

        const int N = 120;
        var empty = new double[N];
        var active = new double[N];
        var control = new double[N];
        using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
        {
            for (int i = 0; i < 10; i++) yield return null;
            for (int i = 0; i < N; i++) { yield return null; empty[i] = rec.LastValue; }
            for (int i = 0; i < N; i++) { playAll(); yield return null; active[i] = rec.LastValue; }
            for (int i = 0; i < N; i++) { s_sink = new byte[64]; yield return null; control[i] = rec.LastValue; }
        }
        Assert.GreaterOrEqual(Median(control) - Median(empty), 64.0, "kontrol: sayac 64 B'yi gormeli (yoksa test bir sey olcmuyor)");
        Assert.Greater(_director.CoinNotesPlayed - coins0, N / 2, "olcumde coin notalari gercekten caldi");
        Assert.Greater(_director.PlayedCount - played0, N * 3, "olcumde SFX gercekten caldi");
        double diff = Median(active) - Median(empty);
        Debug.Log("[AUDIO-GC] bos " + Median(empty) + " B, ses calan " + Median(active) + " B, kontrol " + Median(control) + " B (kare medyani)");
        Assert.LessOrEqual(diff, 8.0, "ses calma kare basina GC tahsisi yapmamali (medyan fark " + diff + " B)");
    }

    // KIRILIR: coin ziplamanin hemen ardindan da calarsa (farkli seslerle 6 Hz ustu "di-dit").
    [Test]
    public void CoinRightAfterJump_IsSilent_ChainContinuesLater()
    {
        _director.Play(SfxId.Jump);
        Coin(100.05);
        Assert.AreEqual(0, _director.CoinNotesPlayed, "ziplamadan 50 ms sonra coin sessiz");
        Coin(100.3);
        Assert.AreEqual(1, _director.CoinNotesPlayed, "sonraki coin calar");
    }

    // ---- odak / gorunurluk duraklatmasi ----

    [Test]
    public void FocusLost_PausesListener_AndFocusReturnResumes()
    {
        _director.OnApplicationFocus(false);
        Assert.IsTrue(AudioDirector.IsSuspended);
        Assert.IsTrue(AudioListener.pause, "odak kaybinda ses duraklamali");

        _director.OnApplicationFocus(true);
        Assert.IsFalse(AudioDirector.IsSuspended);
        Assert.IsFalse(AudioListener.pause, "odak donunce ses devam etmeli");
        Assert.IsTrue(_director.Play(SfxId.Coin));
    }

    [Test]
    public void AppPause_PausesListener_AndResumeReleases()
    {
        _director.OnApplicationPause(true);
        Assert.IsTrue(AudioListener.pause);
        _director.OnApplicationPause(false);
        Assert.IsFalse(AudioListener.pause);
    }

    [Test]
    public void SetPageVisible_ZeroPauses_OneResumes()
    {
        _director.SetPageVisible(0);
        Assert.IsTrue(AudioDirector.IsSuspended);
        Assert.IsTrue(AudioListener.pause);

        _director.SetPageVisible(1);
        Assert.IsFalse(AudioDirector.IsSuspended);
        Assert.IsFalse(AudioListener.pause);
    }

    [Test]
    public void FocusReturn_WhileSoundOff_StaysSilent()
    {
        _director.SetEnabled(false);
        _director.OnApplicationFocus(false);
        _director.OnApplicationFocus(true);
        _director.SetPageVisible(0);
        _director.SetPageVisible(1);

        Assert.IsFalse(_director.IsEnabled, "odak donusu ses tercihini acmamali");
        Assert.IsFalse(_director.Play(SfxId.Coin));
        Assert.IsTrue(_go.GetComponents<AudioSource>().Single(s => s.loop).mute, "muzik kapali kalmali");
    }

    [Test]
    public void SoundOnWhileHidden_StaysPausedUntilPageReturns()
    {
        _director.SetEnabled(false);
        _director.SetPageVisible(0);
        _director.SetEnabled(true);
        Assert.IsTrue(AudioListener.pause, "gizliyken ses acmak duraklatmayi kaldirmamali");

        _director.SetPageVisible(1);
        Assert.IsFalse(AudioListener.pause);
    }

    [Test]
    public void Sources_AreIndependent_OneReturningDoesNotResume()
    {
        _director.OnApplicationFocus(false);
        _director.SetPageVisible(0);

        _director.OnApplicationFocus(true);
        Assert.IsTrue(AudioListener.pause, "sayfa hala gizli");

        _director.SetPageVisible(1);
        Assert.IsFalse(AudioListener.pause);
    }

    [Test]
    public void Unlock_WhileSuspended_KeepsPaused()
    {
        UnityEngine.Object.DestroyImmediate(_go);
        _go = new GameObject("TestAudioDirectorLocked");
        _director = _go.AddComponent<AudioDirector>();
        _director.requireUnlock = true;
        _director.Build();

        _director.OnApplicationFocus(false);
        _director.Unlock();
        Assert.IsTrue(AudioListener.pause, "kilit acilsa da odak yokken duraklamali");

        _director.OnApplicationFocus(true);
        Assert.IsFalse(AudioListener.pause);
    }

    [Test]
    public void NewDirector_InheritsSuspendedState()
    {
        _director.SetPageVisible(0);
        UnityEngine.Object.DestroyImmediate(_go);
        AudioListener.pause = false; // sahne gecisi: eski nesne duraklatmayi birakmis olabilir

        _go = new GameObject("TestAudioDirectorNext");
        _director = _go.AddComponent<AudioDirector>();
        _director.Build();
        Assert.IsTrue(AudioListener.pause, "yeni sahnenin sesi gizli sekmede calmamali");
    }

    [Test]
    public void RepeatedFocusEvents_DoNotDuplicateSourcesOrSubscriptions()
    {
        int subs = CountDirectorSubscriptions();
        for (int i = 0; i < 5; i++)
        {
            _director.OnApplicationFocus(false);
            _director.OnApplicationFocus(true);
            _director.SetPageVisible(0);
            _director.SetPageVisible(1);
            _director.OnApplicationPause(true);
            _director.OnApplicationPause(false);
        }

        Assert.AreEqual(subs, CountDirectorSubscriptions());
        var sources = _go.GetComponents<AudioSource>();
        Assert.AreEqual(AudioDirector.SfxVoices + 1, sources.Length);
        Assert.AreEqual(1, sources.Count(s => s.loop), "muzik kaynagi tek kalmali");
        Assert.AreEqual(1, sources.Count(s => s.clip == _director.catalog.music && s.loop));
    }

    [Test]
    public void Destroy_RemovesAllEventSubscriptions()
    {
        Assert.Greater(CountDirectorSubscriptions(), 0, "abonelik hic yok: sayac bir sey olcmuyor");
        Assert.AreEqual(1, LevelSubscribers(), "AudioLevels.Changed'a yonetmen abone olmali");

        UnityEngine.Object.DestroyImmediate(_go);
        _go = null;

        Assert.AreEqual(0, CountDirectorSubscriptions());
        Assert.AreEqual(0, LevelSubscribers(), "yok edilen yonetmen AudioLevels.Changed'dan cikmali");
    }

    private static int LevelSubscribers()
    {
        FieldInfo f = typeof(AudioLevels).GetField("Changed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var d = f != null ? f.GetValue(null) as Delegate : null;
        return d == null ? 0 : d.GetInvocationList().Count(x => x.Target is AudioDirector);
    }

    [UnityTest]
    public IEnumerator DisableAndEnable_DoesNotDoubleSubscribe()
    {
        int before = CountDirectorSubscriptions();
        _go.SetActive(false);
        _go.SetActive(true);
        yield return null;
        Assert.AreEqual(before, CountDirectorSubscriptions());
    }

    // Statik olaylardaki (alan ya da olay arka alani) AudioDirector hedefli delege sayisi.
    private static int CountDirectorSubscriptions()
    {
        int count = 0;
        foreach (Type t in new[] { typeof(CollisionDetection), typeof(GameLogic), typeof(PlayerEvents) })
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                var d = f.GetValue(null) as Delegate;
                if (d == null) continue;
                count += d.GetInvocationList().Count(x => x.Target is AudioDirector);
            }
        }
        return count;
    }
}
