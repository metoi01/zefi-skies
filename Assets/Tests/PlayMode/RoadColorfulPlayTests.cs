using System.Collections;
using Bendrunner.Render;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.RoadColorful
{
    /// <summary>
    /// Renkli yol + anlamli viraj, gercek Level sahnesinde: (1) LateralBend (ada dengesi taramasi) ve her karede tema adimi
    /// (RoadProfiles.SetThemeAll -&gt; RoadTint.Apply) kare basina GC tahsisi yapmaz (A/B: kapali karelerle fark); POZITIF KONTROL:
    /// kare basina 64 B tahsis sayaca yansir. (2) Viraj aktifken (|_CurveX| &gt; 0) oyuncu serit hedefi yine -4/0/+4 ve kenar
    /// carpisma/fizik konumu egrilikten etkilenmez (egrilik yalniz shader'da).
    /// </summary>
    public class RoadColorfulPlayTests
    {
        private static byte[] _sink;
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private static double Median(double[] v)
        {
            var c = (double[])v.Clone();
            System.Array.Sort(c);
            return c[c.Length / 2];
        }

        [UnityTest]
        public IEnumerator LateralPlanAndRoadTint_AllocateNothingPerFrame_AndLanesStayOnGrid()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            if (w.Fever != null) w.Fever.enabled = false;
            LateralBend lateral = w.Lateral;
            Assert.IsNotNull(lateral);
            yield return Frames(240); // isinma: parcalar, adalar, ilk tema

            ThemeData a = ThemeData.Lerp(ThemeData.At(0), ThemeData.At(1), 0.3f), c = ThemeData.Lerp(ThemeData.At(0), ThemeData.At(1), 0.7f);
            // A/B serpistirilmis turlar (her kosul 8 kare): A hepsi kapali, B yalniz LateralBend (ada taramasi + plan), C yalniz her
            // karede tema adimi (SetThemeAll -> RoadTint.Apply + boyama), K pozitif kontrol (64 B/kare). BendController A/B/C'de
            // kapali: _CurveX sabit kalir (egrilik degisince bulut takibi gibi baska sistemlerin isi olcume karismasin);
            // D (hepsi acik) yalniz bilgi icin yazilir. Oyunun kendi tahsisi dalgali: serpistirme ayni oyun anini karsilastirir.
            BendController bend = lateral.Bend;
            const int Rounds = 30, Block = 8, N = Rounds * Block;
            var condA = new double[N];
            var condB = new double[N];
            var condC = new double[N];
            var condD = new double[N];
            var condE = new double[N];
            var control = new double[N];
            var lanes = new float[N];
            float maxCurve = 0f;
            int k = 0;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                for (int i = 0; i < 10; i++) yield return null;
                for (int r = 0; r < Rounds; r++)
                {
                    for (int cond = 0; cond < 6; cond++)
                    {
                        bool lat = cond == 1 || cond == 3 || cond == 5, theme = cond == 2 || cond == 3;
                        lateral.enabled = lat;
                        bend.enabled = cond == 3 || cond == 5;
                        yield return null; // gecis karesi sayilmaz
                        for (int i = 0; i < Block; i++)
                        {
                            if (theme) RoadProfiles.SetThemeAll(k++ % 2 == 0 ? a : c);
                            if (cond == 4) _sink = new byte[64];
                            yield return null;
                            double v = rec.LastValue;
                            int at = r * Block + i;
                            if (cond == 0) condA[at] = v; else if (cond == 1) condB[at] = v; else if (cond == 2) condC[at] = v; else if (cond == 3) condD[at] = v; else if (cond == 4) control[at] = v; else condE[at] = v;
                            if (cond == 3)
                            {
                                maxCurve = Mathf.Max(maxCurve, Mathf.Abs(Shader.GetGlobalFloat("_CurveX")));
                                lanes[at] = w.Player.LaneTargetX; // olculen karede Assert/metin yok (tahsis olcumu bozulmasin)
                            }
                        }
                    }
                }
            }
            lateral.enabled = true;
            bend.enabled = true;
            foreach (float laneX in lanes)
                Assert.IsTrue(Mathf.Abs(laneX + 4f) < 1e-3f || Mathf.Abs(laneX) < 1e-3f || Mathf.Abs(laneX - 4f) < 1e-3f, "serit hedefi -4/0/+4: " + laneX);
            double mA = Median(condA), mB = Median(condB), mC = Median(condC), mD = Median(condD), mE = Median(condE), mK = Median(control);
            Debug.Log("[ROADGC] medyan B/kare: A kapali " + mA.ToString("0") + ", B LateralBend " + mB.ToString("0") + ", C tema adimi " + mC.ToString("0")
                      + ", D hepsi (egrilik oynar; bilgi) " + mD.ToString("0") + ", E LateralBend + BendController, tema yok (bilgi) " + mE.ToString("0") + ", K pozitif kontrol " + mK.ToString("0")
                      + "; en buyuk |_CurveX| " + maxCurve.ToString("0.00000") + ", donus " + lateral.Turns + ", ada dengesi " + lateral.IslandBalance.ToString("0.00"));
            Assert.GreaterOrEqual(mK - mA, 48.0, "pozitif kontrol: 64 B/kare sayaca yansimali (olcu kor degil)");
            Assert.LessOrEqual(mB - mA, 8.0, "LateralBend kare basina tahsis yapmaz");
            Assert.LessOrEqual(mD - mA, 8.0, "hepsi acik (egrilik oynarken) kare basina tahsis yok");
            Assert.LessOrEqual(mC - mA, 8.0, "tema adimi (renkli yol tonlari dahil) kare basina tahsis yapmaz");
            Assert.LessOrEqual(maxCurve, BendTuning.LateralMax + 1e-6f, "egrilik tavani");
            Assert.AreEqual(1f, Shader.GetGlobalVector("_RoadTint").w, "renkli yol acik");
        }

        [UnityTest]
        public IEnumerator EveryNonRoadPlainMesh_KeepsAlpha255_SoRoadTintNeverTouchesIt()
        {
            // RoadTint bolge kodu kose alfasinda: PixelToonPlain SHADER'i ile cizilen (malzeme kopyalari dahil: WorldDecor,
            // FlyerPlain...) yol DISI her mesh'te alfa 255 olmali. 5 biyomun her birinde bolge basindan 30 m sonrasina gidilir;
            // biyomun gercekten degistigi yol mesh adindan (Road_<profil>) dogrulanir. Okunamayan mesh sayilir ve loglanir.
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            var cc = w.Player.player.GetComponent<CharacterController>();
            int checkedMeshes = 0, unreadable = 0;
            var seen = new System.Collections.Generic.HashSet<Mesh>();
            var names = new System.Text.StringBuilder();
            var unreadableNames = new System.Text.StringBuilder();
            string[] profiles = { "CandyRibbon", "MintTerrace", "SunsetPlanks", "FrostGlass", "StarBridge" };
            for (int b = 0; b < 5; b++)
            {
                float start = b * Bendrunner.Core.Chunks.ZoneRules.ZoneMeters + 30f;
                float t0 = Bendrunner.Tests.Variety.WorldVarietySceneTests.TimeToReach(start);
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Player.DebugSetRunSeconds(t0);
                w.World.ForceZone = b + 1;
                w.World.StartMeters = start;
                w.World.StartRunSeconds = t0;
                w.World.Begin(9100 + b);
                yield return Frames(90);
                bool biomeRoad = false;
                foreach (WorldStreamer.ActiveChunk ch in w.World.ActiveChunks)
                {
                    MeshFilter rf = ch.Root.GetComponent<MeshFilter>();
                    if (rf != null && rf.sharedMesh != null && rf.sharedMesh.name.Contains(profiles[b])) biomeRoad = true;
                }
                Assert.IsTrue(biomeRoad, "biyom " + b + " gercekten kuruldu (yol profili " + profiles[b] + ")");
                foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name != WorldMaterials.PlainShaderName) continue;
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || !seen.Add(mf.sharedMesh)) continue;
                    Mesh m = mf.sharedMesh;
                    if (m.name.StartsWith("Road_")) continue;
                    if (!m.isReadable) { unreadable++; unreadableNames.Append(m.name).Append(' '); continue; }
                    Color32[] cols = m.colors32;
                    int bad = -1;
                    for (int i = 0; i < cols.Length && bad < 0; i++) if (cols[i].a != 255) bad = i;
                    Assert.AreEqual(-1, bad, "PixelToonPlain mesh '" + m.name + "' (" + r.gameObject.name + ", " + r.sharedMaterial.name + "): alfa 255 degil");
                    checkedMeshes++;
                    names.Append(m.name).Append(' ');
                }
            }
            w.World.ForceZone = 0;
            Debug.Log("[ROADALPHA] yol disi PixelToonPlain mesh: " + checkedMeshes + " (" + names + "); okunamayan " + unreadable + " (" + unreadableNames + ")");
            Assert.GreaterOrEqual(checkedMeshes, 20, "5 biyomda taranan mesh sayisi anlamli");
        }

        // Adacayi siniflandiricisi: piksel #7FB48F'e CIE76 < 15 ise adacayi.
        private static float SageShare(Color32[] px)
        {
            Vector3 sage = Lab(new Color32(0x7F, 0xB4, 0x8F, 255));
            int n = 0;
            for (int i = 0; i < px.Length; i++) if ((Lab(px[i]) - sage).magnitude < 15f) n++;
            return n / (float)px.Length;
        }

        private static float LinC(byte v)
        {
            float x = v / 255f;
            return x <= 0.04045f ? x / 12.92f : Mathf.Pow((x + 0.055f) / 1.055f, 2.4f);
        }

        private static float Fl(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }

        private static Vector3 Lab(Color32 c)
        {
            float r = LinC(c.r), g = LinC(c.g), b = LinC(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f, y = 0.2126f * r + 0.7152f * g + 0.0722f * b, z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            return new Vector3(116f * Fl(y) - 16f, 500f * (Fl(x) - Fl(y)), 200f * (Fl(y) - Fl(z)));
        }

        private static Color32[] RenderFrame(Bendrunner.Render.PixelRenderer pixel)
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
        public IEnumerator SageShare_OnScreen_RoadTintAddsAtMostHalfPercent_AndStaysUnder6_PerBiome()
        {
            // Ekranda adacayi orani (telefon 390x844, ayni kare renkli yol acik / kapali): ton en cok +%0,5 ekler ve biyomun
            // kendi tonsuz orani %6'nin altindaysa tonlu oran da %6'yi asmaz (Nane'nin tonsuz %5-7'si yolun degil, sahnenin).
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("grafik aygiti yok (-nographics)");
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            if (w.Fever != null) w.Fever.enabled = false;
            w.Theme.AutoTick = false;
            w.Pixel.Rebuild(390, 844);
            w.Pixel.enabled = false;
            var cc = w.Player.player.GetComponent<CharacterController>();
            var log = new System.Text.StringBuilder();
            for (int b = 0; b < 5; b++)
            {
                float start = b * Bendrunner.Core.Chunks.ZoneRules.ZoneMeters + 300f;
                float t0 = Bendrunner.Tests.Variety.WorldVarietySceneTests.TimeToReach(start);
                cc.enabled = false;
                w.Player.player.transform.position = new Vector3(0f, 0f, 4f);
                cc.enabled = true;
                w.Player.DebugSetRunSeconds(t0);
                w.World.ForceZone = b + 1;
                w.World.StartMeters = start;
                w.World.StartRunSeconds = t0;
                w.World.Begin(9100 + b);
                for (int f = 0; f < 90; f++) { w.Theme.Distance = start; w.Theme.Tick(Dt); yield return null; }
                Color32[] on = RenderFrame(w.Pixel);
                RoadTint.Disable();
                Color32[] off = RenderFrame(w.Pixel);
                RoadTint.Apply(RoadProfiles.ThemeOf(b));
                float sOn = SageShare(on), sOff = SageShare(off);
                log.Append("biyom " + b + ": tonlu %" + (100f * sOn).ToString("0.00") + ", tonsuz %" + (100f * sOff).ToString("0.00") + "; ");
                Assert.LessOrEqual(sOn - sOff, 0.005f, "biyom " + b + ": renkli yol adacayi orani en cok +%0,5");
                if (sOff <= 0.06f) Assert.LessOrEqual(sOn, 0.06f, "biyom " + b + ": adacayi <= %6");
            }
            w.World.ForceZone = 0;
            Debug.Log("[ROADSAGE] ekran adacayi orani (#7FB48F CIE76 < 15): " + log);
        }
    }
}
