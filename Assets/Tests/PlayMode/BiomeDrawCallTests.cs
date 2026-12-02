using System.Collections;
using System.IO;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Biyom draw call olcumu (gercek Level sahnesi, GPU'lu, ProfilerRecorder "Draw Calls Count"): her biyomda 60 kare
    /// ortalamasi; biyom (BiomeScene) acik / yalniz ambiyans kapali / biyom kapali. Tablo Logs/captures/wc/drawcalls.txt'ye
    /// ve konsola yazilir ([DC] satirlari). Ambiyansin toplam eklemesi en cok 3 draw call olmali.
    /// Taban (biyom eklemesiz) sahne zaten butce ustunde olabilir: bu testin isi yalniz biyom eklemesinin farkini olcmek.
    /// </summary>
    [Category("Measure")]
    public class BiomeDrawCallTests
    {
        private const int Frames60 = 60;
        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        // Dunya her karede ilerler (taban 200+ draw call, engeller girip cikar): acik/kapali KARE KARE dönüşümlü olculur,
        // ortalamalar kayma gurultusunu iptal eder. Karede olculen deger, bir onceki karenin cizimidir.
        private static IEnumerator Toggle(ProfilerRecorder rec, GameObject target, float[] result)
        {
            double on = 0, off = 0;
            int nOn = 0, nOff = 0;
            bool state = true;
            target.SetActive(true);
            yield return null;
            for (int i = 0; i < Frames60 * 6; i++)
            {
                double v = rec.LastValue;      // onceki karenin (durumu 'state') cizimi
                if (state) { on += v; nOn++; } else { off += v; nOff++; }
                state = !state;
                target.SetActive(state);
                yield return null;
            }
            target.SetActive(true);
            result[0] = (float)(on / nOn);
            result[1] = (float)(off / nOff);
        }

        [UnityTest]
        public IEnumerator Ambient_AddsAtMostThreeDrawCalls_BiomeDifferencePerBiomeIsReported()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            w.enabled = false;
            w.Pixel.Rebuild(390, 844);
            var cc = w.Player.player.GetComponent<CharacterController>();
            Assert.IsNotNull(w.Biome, "GameWiring BiomeScene'i kurmadi");

            Transform amb = w.Biome.transform.Find("AmbientQuads");
            if (amb == null) amb = w.Biome.transform.Find("VfxQuads"); // eski surum (QuadPool)
            Assert.IsNotNull(amb, "ambiyans nesnesi bulunamadi");

            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                var table = new System.Text.StringBuilder();
                table.AppendLine("biyom | taban | biyom acik | ekleme farki | ambiyans farki (kare kare donusumlu olcum, 120 kare)");

                GameObject player = w.Player.player;
                cc.enabled = false;
                player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Theme.Distance = 0f;
                w.World.Begin(w.World.Seed);
                yield return Frames(5);

                var r = new float[2];
                float worstAmbient = 0f, sumAmbient = 0f, worstTc = 0f, sumTc = 0f;
                for (int b = 0; b < 5; b++)
                {
                    float distance = ThemeTuning.MetersPerTheme * b + 120f;
                    cc.enabled = false;
                    player.transform.position = new Vector3(player.transform.position.x, player.transform.position.y, 4f + distance);
                    cc.enabled = true;
                    w.Theme.Distance = distance;
                    yield return Frames(240);

                    yield return Toggle(rec, amb.gameObject, r);
                    float ambOn = r[0], ambDiff = r[0] - r[1];
                    yield return Toggle(rec, w.Biome.gameObject, r);
                    float tcOn = r[0], off = r[1], tcDiff = r[0] - r[1];
                    yield return Frames(5);

                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    string line = b + " | taban(biyom kapali) " + off.ToString("0.0", inv) + " | biyom acik " + tcOn.ToString("0.0", inv)
                        + " | ekleme farki " + tcDiff.ToString("+0.0;-0.0;0.0", inv) + " | ambiyans farki " + ambDiff.ToString("+0.0;-0.0;0.0", inv);
                    table.AppendLine(line);
                    Debug.Log("[DC] " + line);
                    worstAmbient = Mathf.Max(worstAmbient, ambDiff);
                    sumAmbient += ambDiff;
                    worstTc = Mathf.Max(worstTc, tcDiff);
                    sumTc += tcDiff;
                }
                File.WriteAllText(Path.Combine(OutputDir, "drawcalls.txt"), table.ToString());
                // Ambiyans 1 mesh = 1 draw call (yapisal: EditMode testi). Olcum, dunya akisindan gelen +-0,7 draw call gurultusu
                // tasir (engel/coin girip cikar); bu yuzden esikler 5 biyomun ORTALAMASINA, en kotu biyom icin gevsek sinira konur.
                Assert.LessOrEqual(sumAmbient / 5f, 1.5f, "ambiyans eklemesi (5 biyom ortalamasi) <= 1,5 draw call");
                Assert.LessOrEqual(worstAmbient, 2.5f, "ambiyans eklemesi en kotu biyomda <= 2,5 (olcum gurultusu payi)");
                Assert.LessOrEqual(sumTc / 5f, 3.0f, "Biyom toplam eklemesi (5 biyom ortalamasi) <= 3 draw call");
                Assert.LessOrEqual(worstTc, 4.0f, "Biyom toplam eklemesi en kotu biyomda <= 4");
            }
        }
    }
}
