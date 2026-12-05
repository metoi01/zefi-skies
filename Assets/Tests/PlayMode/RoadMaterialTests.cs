using System.Collections;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.RoadCapture
{
    /// <summary>
    /// WorldMaterials.Plain (yol + adalar) PixelToon'dan (TOON + OUTLINE, nesne basina 2 draw call) tek pasli
    /// PixelToonPlain'e gecti. Bu test gercek Level sahnesinde (GPU'lu) her biyomda
    ///   (1) ayni karede eski malzeme (PixelToon, _OutlineWidth 0) ile yeni malzemenin ciktisini piksel piksel karsilastirir
    ///       (kontursuz yuzeyde OUTLINE pasi zaten hicbir piksel uretmemeli),
    ///   (2) draw call sayisini ProfilerRecorder "Draw Calls Count" ile kare kare donusumlu (eski/yeni, 120 + 120 kare) olcer.
    /// Tablo BENDRUNNER_SHOTS/drawcalls_road.txt'ye ve konsola ([RDC] satirlari) yazilir.
    /// Mutasyon: WorldMaterials.Plain geri iki pasli shader'a cevrilirse "yeni" = "eski" olur, fark testi kirmizi.
    /// </summary>
    [Category("Measure")]
    public class RoadMaterialTests
    {
        private static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        private System.Func<bool> _net;
        private Material _legacy;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            if (_legacy != null) Object.Destroy(_legacy);
            yield return UnloadAll();
        }

        // Eski Plain: PixelToon, kontur genisligi 0 (WorldMaterials'in onceki Create(name, 0) ayari). Golge bantlari guncel
        // WorldShade degerleri (karsilastirmada Plain'in o anki bantlari kopyalanir): test shader pasini (1 pas / 2 pas) karsilastirir.
        private static Material CreateLegacyPlain()
        {
            Material m = new Material(Shader.Find("Bendrunner/PixelToon")) { name = "LegacyPlain" };
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_ShadeMid", WorldShade.Mid);
            m.SetColor("_ShadeDark", WorldShade.Dark);
            m.SetColor("_OutlineColor", Palette.Ink);
            m.SetFloat("_OutlineWidth", 0f);
            m.SetFloat("_DitherAmount", 0.5f);
            m.SetFloat("_UseVertexColor", 1f);
            return m;
        }

        private static void Swap(Material to, Material a, Material b)
        {
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial == a || r.sharedMaterial == b) r.sharedMaterial = to;
        }

        private static Color32[] Render(PixelRenderer pixel)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture rt = pixel.Texture;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            Color32[] px = tex.GetPixels32();
            Object.Destroy(tex);
            return px;
        }

        [UnityTest]
        public IEnumerator PlainShaderSwap_LooksIdentical_AndDropsDrawCalls_InAllBiomes()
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
            Material plain = WorldMaterials.Plain;
            _legacy = CreateLegacyPlain();
            Assert.AreNotSame(plain, _legacy);

            var table = new System.Text.StringBuilder();
            table.AppendLine("biyom | eski Plain (PixelToon 2 pas) | yeni Plain (PixelToonPlain 1 pas) | fark | farkli piksel (390x844 -> 320 ic cozunurluk)");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                GameObject player = w.Player.player;
                cc.enabled = false;
                player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Theme.Distance = 0f;
                w.World.Begin(w.World.Seed);
                yield return Frames(5);

                float sumDiff = 0f, minDiff = float.MaxValue;
                for (int b = 0; b < 5; b++)
                {
                    float distance = ThemeTuning.MetersPerTheme * b + 120f;
                    cc.enabled = false;
                    player.transform.position = new Vector3(player.transform.position.x, player.transform.position.y, 4f + distance);
                    cc.enabled = true;
                    w.Theme.Distance = distance;
                    yield return Frames(240);

                    // (1) ayni kare, iki malzeme: kose rengi, golge bantlari ve dither ayni olmali. Renkli yol tonu (RoadTint, yalniz
                    // Plain'de; yol-renkli) bu karsilastirmada kapali: olculen sey OUTLINE pasinin yoklugu; ton ayri testli.
                    Bendrunner.Theme.RoadTint.Disable();
                    _legacy.SetColor("_ShadeMid", plain.GetColor("_ShadeMid")); // gecede ThemeDirector serin golge yazar: ayni bantlar
                    _legacy.SetColor("_ShadeDark", plain.GetColor("_ShadeDark"));
                    Swap(_legacy, plain, _legacy);
                    Color32[] before = Render(w.Pixel);
                    Swap(plain, plain, _legacy);
                    Color32[] after = Render(w.Pixel);
                    Bendrunner.Theme.RoadTint.Apply(Bendrunner.World.RoadProfiles.ThemeOf(b)); // sonraki tema adimi zaten yeniden yazar
                    Assert.AreEqual(before.Length, after.Length);
                    int differing = 0;
                    for (int i = 0; i < before.Length; i++)
                        if (before[i].r != after[i].r || before[i].g != after[i].g || before[i].b != after[i].b) differing++;

                    // (2) kare kare donusumlu draw call (karede okunan deger bir onceki karenin cizimi).
                    double sumLegacy = 0, sumPlain = 0;
                    int nLegacy = 0, nPlain = 0;
                    bool legacyState = true;
                    Swap(_legacy, plain, _legacy);
                    yield return null;
                    for (int i = 0; i < 240; i++)
                    {
                        double v = rec.LastValue;
                        if (legacyState) { sumLegacy += v; nLegacy++; } else { sumPlain += v; nPlain++; }
                        legacyState = !legacyState;
                        Swap(legacyState ? _legacy : plain, plain, _legacy);
                        yield return null;
                    }
                    Swap(plain, plain, _legacy);
                    // Gorunen Renderer'larin malzemeye gore dagilimi (rapor icin: kalan draw call nereden geliyor).
                    var counts = new System.Collections.Generic.SortedDictionary<string, int>();
                    foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy || !r.isVisible) continue;
                        string key = r.sharedMaterial != null ? r.sharedMaterial.name + "(" + r.sharedMaterial.passCount + " pas)" : "null";
                        int n;
                        counts.TryGetValue(key, out n);
                        counts[key] = n + 1;
                    }
                    var dist = new System.Text.StringBuilder();
                    foreach (var kv in counts) dist.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
                    Debug.Log("[RDC-MAT] biyom " + b + ": " + dist);
                    float dcLegacy = (float)(sumLegacy / nLegacy), dcPlain = (float)(sumPlain / nPlain);
                    float diff = dcLegacy - dcPlain;
                    sumDiff += diff;
                    minDiff = Mathf.Min(minDiff, diff);
                    string line = b + " | " + dcLegacy.ToString("0.0", inv) + " | " + dcPlain.ToString("0.0", inv) + " | -" + diff.ToString("0.0", inv)
                        + " | " + differing + " / " + before.Length;
                    table.AppendLine(line);
                    Debug.Log("[RDC] " + line);
                    Assert.AreEqual(0, differing, "biyom " + b + ": eski ve yeni Plain ayni kareyi vermeli (kontursuz yuzeyde OUTLINE pasi piksel uretmez)");
                }
                File.WriteAllText(Path.Combine(OutputDir, "drawcalls_road.txt"), table.ToString());
                Assert.GreaterOrEqual(sumDiff / 5f, 8f, "tek pasli Plain: 5 biyom ortalamasinda en az 8 draw call tasarruf (yol parcalari + adalar)");
                Assert.GreaterOrEqual(minDiff, 5f, "her biyomda en az 5 draw call tasarruf");
            }
        }
    }
}
