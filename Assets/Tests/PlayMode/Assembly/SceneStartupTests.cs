using System.Collections;
using System.Collections.Generic;
using Bendrunner.Audio;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Sahne acilisi: Menu (Editor'de dogrudan acilip Play) ve Level ekrana goruntu verir, tek AudioListener vardir,
    /// muzik calar ve Console'da "no cameras rendering" uyarisi gelmez.
    /// </summary>
    public class SceneStartupTests
    {
        private readonly List<string> _logs = new List<string>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _logs.Clear();
            Time.timeScale = 1f;
            Application.logMessageReceived += OnLog;
            AudioDirector.ResetSuspendState();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            Time.timeScale = 1f;
            yield return UnloadAll();
        }

        private void OnLog(string condition, string stack, LogType type)
        {
            if (type != LogType.Log) _logs.Add(type + ": " + condition);
        }

        [UnityTest]
        public IEnumerator Menu_RendersToScreen_HasListener_PlaysMusic()
        {
            yield return LoadScene("Menu");
            UseMemorySave(UiRoot.Instance);
            yield return CheckSceneOutput("Menu");
        }

        [UnityTest]
        public IEnumerator Level_RendersToScreen_HasListener_PlaysMusic()
        {
            yield return LoadScene("Level");
            UseMemorySave(UiRoot.Instance);   // kosu sonucu gercek PlayerPrefs en iyi skoruna yazilmasin
            yield return CheckSceneOutput("Level");
        }

        // Menu'den Oyna ile Level'e gecis: yeni sahnede de ekran kamerasi, tek dinleyici, muzik ve temiz Console.
        [UnityTest]
        public IEnumerator MenuPlay_ToLevel_RendersToScreen_HasListener_PlaysMusic()
        {
            yield return LoadScene("Menu");
            UseMemorySave(UiRoot.Instance);
            yield return Frames(20);

            UiRoot.Instance.Menu.Play.Press();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Oyna -> Level");
            yield return Frames(2);
            UseMemorySave(UiRoot.Instance);
            yield return CheckSceneOutput("Menu>Level");
        }

        private IEnumerator CheckSceneOutput(string scene)
        {
            // 5 sn gercek zaman: Console'a hicbir kamera/dinleyici uyarisi dusmemeli.
            float end = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < end) yield return null;

            Assert.GreaterOrEqual(Camera.allCamerasCount, 1, scene + ": sahnede kamera yok");
            Assert.IsTrue(RendersToScreen(), scene + ": Display 1e cizen kamera yok (Game gorunumu \"No cameras rendering\" yazar)");

            AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Assert.AreEqual(1, listeners.Length, scene + ": AudioListener sayisi");
            Assert.IsTrue(listeners[0].isActiveAndEnabled, scene + ": AudioListener etkin degil");

            AudioDirector audio = Object.FindFirstObjectByType<AudioDirector>();
            Assert.IsNotNull(audio, scene + ": AudioDirector yok");
            Assert.IsTrue(audio.IsMusicPlaying, scene + ": muzik calmiyor");
            Assert.Greater(audio.MusicSourceVolume, 0f, scene + ": muzik sesi 0");
            Assert.IsFalse(AudioListener.pause, scene + ": AudioListener.pause acik");
            Assert.Greater(AudioListener.volume, 0f, scene + ": AudioListener.volume 0");
            foreach (AudioSource s in audio.GetComponents<AudioSource>())
                if (s.isPlaying) Assert.IsFalse(s.mute, scene + ": calan kaynak susturulmus");

            foreach (string l in _logs)
                StringAssert.DoesNotContain("cameras rendering", l.ToLowerInvariant());
            Assert.IsEmpty(_logs, scene + ": beklenmeyen uyari/hata: " + string.Join(" | ", _logs));
        }

        /// <summary>
        /// Unity Game gorunumu "No cameras rendering" uyarisini, hedef dokusuz ve targetDisplay 0 olan etkin bir kamera
        /// yoksa gosterir (Editor'de dogrulandi: yalniz RenderTexture'a cizen kamera + Overlay Canvas yetmez).
        /// Unity'nin kendi sorgusu (EditorGUIUtility.IsDisplayReferencedByCameras) varsa o da sorulur.
        /// </summary>
        private static bool RendersToScreen()
        {
            bool ours = false;
            foreach (Camera c in Camera.allCameras)
                if (c.enabled && c.targetTexture == null && c.targetDisplay == 0) ours = true;
#if UNITY_EDITOR
            System.Reflection.MethodInfo unity = typeof(UnityEditor.EditorGUIUtility).GetMethod("IsDisplayReferencedByCameras",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (unity != null && !(bool)unity.Invoke(null, new object[] { 0 })) return false;
#endif
            return ours;
        }
    }
}
