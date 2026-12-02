using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class BatchModeAudioMuteTests
{
    // Komut satiri test koşulari hoparlore ses basmamali (arka planda kosan testlerin sesi duyuluyordu).
    [Test]
    public void BatchMode_MastersOutputMuted()
    {
        if (!Application.isBatchMode) Assert.Ignore("yalniz batch koşusunda anlamli");
        Assert.IsTrue(EditorUtility.audioMasterMute, "batch editor koşusunda ana ses cikisi susturulmali");
    }
}
