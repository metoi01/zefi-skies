using System;
using Bendrunner.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public class BatchModeAudioMuteTests
{
    // Komut satiri test koşulari hoparlore ses basmamali (arka planda kosan testlerin sesi duyuluyordu).
    [Test]
    public void BatchMode_MastersOutputMuted()
    {
        if (!Application.isBatchMode) Assert.Ignore("yalniz batch koşusunda anlamli");
        Assert.IsTrue(EditorUtility.audioMasterMute, "batch editor koşusunda ana ses cikisi susturulmali");
    }

    // Sahte editor durumu: tercih (bilgisayar geneli), "susturan benim" bayragi (oturum) ve kayitli cikis islevi.
    private sealed class Fake
    {
        public bool Muted;
        public bool Claimed;
        public Action OnQuit;
        public void Run(bool isBatch, bool firstLoad)
        {
            BatchModeAudioMute.Apply(isBatch, firstLoad, () => Muted, m => Muted = m, q => OnQuit += q,
                () => Claimed, c => Claimed = c);
        }
    }

    [Test]
    public void Batch_FromUnmuted_MutesAndRestoresOnQuit()
    {
        var f = new Fake();
        f.Run(isBatch: true, firstLoad: true);
        Assert.IsTrue(f.Muted);
        Assert.IsNotNull(f.OnQuit, "cikis geri yazimi kaydedilmedi");
        f.OnQuit();
        Assert.IsFalse(f.Muted);
    }

    // PlayMode koşusu domain'i yeniden yukler: tercih onceki domain'den zaten acik gelir, bayrak oturumda durur.
    // Cikis geri yazimi yine de kaydedilmeli, yoksa tercih sonsuza dek acik kalir ve etkilesimli editor sessiz acilir.
    [Test]
    public void Batch_AfterDomainReload_StillRestoresOnQuit()
    {
        var f = new Fake();
        f.Run(isBatch: true, firstLoad: true);   // ilk domain: susturur, bayragi alir
        f.OnQuit = null;                          // domain yeniden yuklendi: abonelikler silindi
        f.Run(isBatch: true, firstLoad: false);
        Assert.IsTrue(f.Muted);
        Assert.IsNotNull(f.OnQuit, "yeniden yuklemeden sonra cikis geri yazimi kaydedilmedi");
        f.OnQuit();
        Assert.IsFalse(f.Muted, "cikista ses acilmadi");
    }

    // Kullanici sesi bilerek kapali birakmis: batch susturmayi ona birakir, cikista acmaz.
    [Test]
    public void Batch_UserAlreadyMuted_LeavesItMutedOnQuit()
    {
        var f = new Fake { Muted = true };
        f.Run(isBatch: true, firstLoad: true);
        f.OnQuit = null;
        f.Run(isBatch: true, firstLoad: false);   // domain yeniden yuklemesi sonrasi da bayrak yok
        Assert.IsTrue(f.Muted);
        Assert.IsNull(f.OnQuit, "kullanicinin susturmasi icin cikis geri yazimi kaydedilmemeli");
    }

    [Test]
    public void Interactive_FirstLoad_MutedLeftOver_Unmutes()
    {
        var f = new Fake { Muted = true };
        LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("turned it back on"));
        f.Run(isBatch: false, firstLoad: true);
        Assert.IsFalse(f.Muted, "etkilesimli editor susturulmus ses bulunca acmali");
        Assert.IsNull(f.OnQuit);
    }

    [Test]
    public void Interactive_LaterLoad_KeepsUsersChoice()
    {
        var f = new Fake { Muted = true };
        f.Run(isBatch: false, firstLoad: false);
        Assert.IsTrue(f.Muted, "oturum icinde kullanicinin Mute Audio secimi ezilmemeli");
    }

    [Test]
    public void Interactive_FirstLoad_NotMuted_Untouched()
    {
        var f = new Fake();
        f.Run(isBatch: false, firstLoad: true);
        Assert.IsFalse(f.Muted);
        Assert.IsNull(f.OnQuit);
    }
}
