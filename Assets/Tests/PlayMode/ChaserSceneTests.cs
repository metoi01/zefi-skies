using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Bendrunner.Chaser;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Gercek Level sahnesi (GPU'lu): GameWiring.Awake kurar (w.Chaser).
    /// Caught -&gt; oyun sonu nedeni, yeniden baslatmada sifir; HUD kenari ve yazi; draw call (Grumbo acik/kapali kare kare
    /// donusumlu) &lt;= +3; kovalama sirasinda kare basi GC medyani 0 (pozitif kontrollu).
    /// </summary>
    public class ChaserSceneTests
    {
        private System.Func<bool> _net;
        private bool _netOn;
        private readonly List<GameObject> _made = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            _net = null;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private IEnumerator Boot(System.Action<GameWiring, ChaserDirector> ready)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => _netOn;
            _netOn = true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(20);
            ChaserDirector d = w.Chaser; // GameWiring.Awake kurar (Vfx ve Combo'dan sonra)
            Assert.IsNotNull(d, "GameWiring Grumbo'yu kurdu");
            yield return null;
            ready(w, d);
        }

        // Oyuncunun onundeki engelleri gizler (kare temiz, kazara carpma yok), onune kose siyirma Block'u koyar ve kalkani
        // kapatip temasi bekler. Sonuc: Stumble ya da Caught.
        private IEnumerator Graze(GameWiring w, float ahead = 7f)
        {
            Transform p = w.Player.player.transform;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                    if (go.activeSelf && go.transform.position.z > p.position.z - 2f && go.transform.position.z < p.position.z + 40f)
                        go.SetActive(false);
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject go in c.Pads)
                    if (go.activeSelf && go.transform.position.z > p.position.z - 2f && go.transform.position.z < p.position.z + 40f)
                        go.SetActive(false);
            GameObject b = ObstacleFactory.Create(ObstacleKind.Block, 0);
            _made.Add(b);
            float laneX = WorldLayout.LaneX(w.Player.LaneTarget);
            b.transform.position = new Vector3(laneX + (laneX > 0f ? -2.05f : 2.05f), 0f, p.position.z + ahead);
            Physics.SyncTransforms();
            int before = w.Player.Stumble.StumbleCount;
            _netOn = false;
            yield return WaitUntil(() => w.Player.Stumble.StumbleCount > before || GameLogic._gameState != GameLogic.GameState.Playing, "kose siyirma temasi", 240);
            _netOn = true;
        }

        // Yakin poz kameradan hesaplanir: Grumbo, kamera konumunu (CameraFollow 0) ve FOV/egimi (CameraJuice 50) yazdiktan SONRA
        // calismali; aksi halde sahne bilesen sirasi tek kare gecikme (goz satiri %5,6 -> %3,9) uretir.
        [Test]
        public void ChaserDirector_RunsAfterCameraFollowAndJuice()
        {
            var chaser = typeof(ChaserDirector).GetCustomAttribute<DefaultExecutionOrder>();
            Assert.IsNotNull(chaser, "ChaserDirector calisma sirasi tanimli");
            int follow = typeof(CameraFollow).GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
            var juice = typeof(Bendrunner.Vfx.CameraJuice).GetCustomAttribute<DefaultExecutionOrder>();
            Assert.IsNotNull(juice);
            Assert.Greater(chaser.order, follow, "kamera konumundan sonra");
            Assert.Greater(chaser.order, juice.order, "kamera FOV/egiminden sonra");
        }

        [UnityTest]
        public IEnumerator Level_Stumble_ThenCaught_EndCauseCaught_RestartResets()
        {
            GameWiring w = null;
            ChaserDirector d = null;
            yield return Boot((a, b) => { w = a; d = b; });
            Assert.IsFalse(d.IsGrumboVisible, "baslangicta gizli");
            Assert.IsNotNull(w.Ui.Hud.ChaserEdge, "HUD kenari kuruldu");

            yield return Graze(w);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState, "ilk sersemleme: kosu surer");
            Assert.AreEqual(1, w.Ui.Session.StumblePenalties, "oturum cezasi uygulandi");
            yield return null;
            ChaserEdge edge = w.Ui.Hud.ChaserEdge;
            Assert.GreaterOrEqual(edge.BandPixels, 3, "ilk karede bant >= 10 x 0,3 ic piksel (yazi ile birlikte)");
            Assert.IsTrue(edge.LineVisible, "yazi ayni karede");
            float scale = w.Ui.Canvas.rootCanvas.scaleFactor;
            Assert.AreEqual(ChaserEdge.LineOutlineScreenPixels, edge.LineOutlineUnits * scale, 0.05f, "2 px Ink dis cizgi");
            yield return Frames(45);
            // Yuz gorunur: goz satiri alt kenardan >= %4 yukarida; govde duraklat dugmesinin alanina binmez.
            Vector3 eye = w.GameCamera.WorldToViewportPoint(d.Rig.Body.TransformPoint(new Vector3(0f, GrumboFactory.EyeY, GrumboFactory.EyeZ)));
            Vector3 right = w.GameCamera.WorldToViewportPoint(d.Rig.Body.TransformPoint(new Vector3(GrumboFactory.BodyHalfWidth, GrumboFactory.EyeY, 0f)));
            Debug.Log("[TG] yakin poz: goz satiri viewport y " + eye.y.ToString("0.000") + ", sag kenar x " + right.x.ToString("0.000"));
            Assert.GreaterOrEqual(eye.y, 0.04f, "goz satiri alt kenardan >= %4 yukarida");
            Assert.LessOrEqual(right.x, ChaserDirector.PauseSafeViewportX + 0.01f, "duraklat dugmesine binmez");
            Assert.Greater(eye.y, (float)ChaseTuning.EdgeMaxInternalPixels / ChaserEdge.InternalHeight, "bant goz satirinin altinda");

            // Duraklatmada ugultu susar.
            Assert.Greater(d.HumVolume, 0f);
            w.Ui.SetPaused(true);
            yield return Frames(3);
            Assert.AreEqual(0f, d.HumVolume, "duraklatmada ugultu 0");
            Assert.IsFalse(d.HumPlaying, "duraklatmada kaynak durur");
            w.Ui.SetPaused(false);
            yield return Frames(3);
            Assert.IsTrue(d.IsGrumboVisible, "Grumbo yaklasti");
            Assert.Greater(d.Closeness01, 0.8f);
            Assert.AreEqual(UiStrings.GrumboClose, w.Ui.Hud.ChaserEdge.LineText);
            Assert.IsTrue(w.Ui.Hud.ChaserEdge.LineVisible);
            Assert.Greater(w.Ui.Hud.ChaserEdge.BandPixels, 7, "alt kenar bandi (0..10 ic piksel)");
            Assert.Greater(d.HumVolume, 0f, "ugultu yakinlikla");

            yield return Frames(45); // dokunulmazlik (1,2 sn) bitti
            yield return Graze(w);
            Assert.AreEqual(GameLogic.GameState.RestartingHold, GameLogic._gameState, "ikinci sersemleme = Game over");
            Assert.IsTrue(d.IsCaught);
            Assert.AreEqual(RunEndCause.Caught, w.Ui.Session.LastEndCause, "olum nedeni: Caught");
            Assert.AreEqual(UiStrings.GrumboCaught, UiStrings.RunOverTitle(w.Ui.Session.LastEndCause));
            Assert.AreEqual(UiStrings.GrumboCaught, w.Ui.GameOver.TitleString, "oyun sonu ekraninda neden");
            Assert.AreEqual(0, VisibleCoinsNear(w), "Caught: Grumbo cevresinde coin gorunmez");
            int hits0 = d.DropHits;
            yield return Frames(120);
            Assert.Greater(d.DropHits, hits0, "Caught: damlalar Pufo'ya duser (titreme)");
            float gy = d.Rig.Root.position.y - w.Player.player.transform.position.y;
            Assert.AreEqual(ChaserDirector.CaughtY, gy, 0.3f, "Grumbo Pufo'nun ustunde");

            GameLogic.RestartRun();
            yield return Frames(3);
            Assert.AreEqual(GameLogic.GameState.Playing, GameLogic._gameState);
            Assert.IsFalse(d.IsCaught);
            Assert.IsFalse(d.IsGrumboVisible, "yeniden baslatma: Grumbo gizli");
            Assert.AreEqual(0, w.Player.Stumble.StumbleCount);
            Assert.IsFalse(w.Player.Stumble.IsRecovering);
            Assert.AreEqual(RunEndCause.Crash, w.Ui.Session.LastEndCause, "yeni kosu: neden sifir");
            Assert.AreEqual(0, w.Ui.Hud.ChaserEdge.BandPixels);
        }

        [UnityTest]
        public IEnumerator Level_FrontCrash_EndCauseCrash()
        {
            GameWiring w = null;
            ChaserDirector d = null;
            yield return Boot((a, b) => { w = a; d = b; });
            _netOn = false;
            Transform p = w.Player.player.transform;
            Teleport(w.World, p.position.x, p.position.z + 2.5f, ObstacleKind.Block);
            yield return WaitUntil(() => GameLogic._gameState == GameLogic.GameState.RestartingHold, "on carpma", 240);
            Assert.AreEqual(RunEndCause.Crash, w.Ui.Session.LastEndCause);
            Assert.IsFalse(d.IsCaught);
            Assert.AreEqual(UiStrings.RunOver, w.Ui.GameOver.TitleString, "on carpma: Run over");
        }

        private static int VisibleCoinsNear(GameWiring w)
        {
            Vector3 p = w.Player.player.transform.position;
            int n = 0;
            foreach (CoinPickup c in Object.FindObjectsByType<CoinPickup>(FindObjectsSortMode.None))
            {
                Vector3 q = c.transform.position;
                if (Mathf.Abs(q.x - p.x) > 2f || q.z < p.z - 0.5f || q.z > p.z + 6f) continue;
                Renderer r = c.GetComponentInChildren<Renderer>();
                if (r != null && r.enabled && c.gameObject.activeInHierarchy) n++;
            }
            return n;
        }

        // Kare kare donusumlu ac/kapa. Grumbo: yonetmen calisirken (oyuncuyu izler) Renderer.forceRenderingOff; HUD kenari: nesne.
        private static IEnumerator Toggle(ProfilerRecorder rec, System.Action<bool> set, float[] result, int frames)
        {
            double on = 0, off = 0;
            int nOn = 0, nOff = 0;
            bool state = true;
            set(true);
            yield return null;
            for (int i = 0; i < frames; i++)
            {
                double v = rec.LastValue;
                if (state) { on += v; nOn++; } else { off += v; nOff++; }
                state = !state;
                set(state);
                yield return null;
            }
            set(true);
            result[0] = (float)(on / nOn);
            result[1] = (float)(off / nOff);
        }

        [UnityTest]
        public IEnumerator Grumbo_DrawCalls_AtMostThree()
        {
            GameWiring w = null;
            ChaserDirector d = null;
            yield return Boot((a, b) => { w = a; d = b; });
            w.Pixel.Rebuild(390, 844);
            yield return Graze(w);
            yield return Frames(60);
            Assert.IsTrue(d.IsGrumboVisible);
            var r = new float[2];
            Renderer[] parts = d.Rig.Renderers;
            System.Action<bool> grumboOn = on => { foreach (Renderer rr in parts) rr.forceRenderingOff = !on; };
            GameObject edgeGo = w.Ui.Hud.ChaserEdge.gameObject;
            System.Action<bool> edgeOn = on => edgeGo.SetActive(on);
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                yield return Frames(3);
                yield return Toggle(rec, grumboOn, r, 240);
                float grumbo = r[0] - r[1];
                Assert.IsTrue(d.IsGrumboVisible, "olcum boyunca Grumbo kadrajda (toparlanma suruyor)");
                yield return Toggle(rec, edgeOn, r, 240);
                float edge = r[0] - r[1];
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                Debug.Log("[TG] draw call: Grumbo acik/kapali farki " + grumbo.ToString("+0.00;-0.00", inv) + " (" + d.Rig.Renderers.Length
                          + " parca), HUD kenari farki " + edge.ToString("+0.00;-0.00", inv) + ", taban " + r[1].ToString("0.0", inv));
                Assert.LessOrEqual(grumbo, 3f, "Grumbo <= +3 draw call");
                Assert.LessOrEqual(grumbo + edge, 3.5f, "Grumbo + HUD kenari");
            }
            foreach (Renderer rr in d.Rig.Renderers)
            {
                Mesh m = rr.GetComponent<MeshFilter>().sharedMesh;
                Assert.LessOrEqual(m.vertexCount, GrumboFactory.MaxVerticesPerPart, m.name + " kose (kabuk dahil)");
            }
        }

        private static long Median(List<long> xs)
        {
            var c = new List<long>(xs);
            c.Sort();
            return c[c.Count / 2];
        }

        [UnityTest]
        public IEnumerator Chase_GcPerFrame_MedianZero_WithPositiveControl()
        {
            GameWiring w = null;
            ChaserDirector d = null;
            yield return Boot((a, b) => { w = a; d = b; });
            yield return Graze(w);
            yield return Frames(30);
            Assert.IsTrue(d.IsGrumboVisible);
            var off = new List<long>();
            var chase = new List<long>();
            var control = new List<long>();
            object keep = null;
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                // Kovalama (Grumbo gorunur, damlalar, kaslar, ugultu, HUD bandi): 240 kare.
                for (int i = 0; i < 240; i++) { yield return null; chase.Add(rec.LastValue); }
                d.enabled = false;
                for (int i = 0; i < 5; i++) yield return null;
                for (int i = 0; i < 120; i++) { yield return null; off.Add(rec.LastValue); }
                // Pozitif kontrol: kare basina bilerek 4 KB tahsis -> olcer gormeli.
                for (int i = 0; i < 120; i++) { keep = new byte[4096]; yield return null; control.Add(rec.LastValue); }
                d.enabled = true;
            }
            long mChase = Median(chase), mOff = Median(off), mControl = Median(control);
            Debug.Log("[TG] GC kare basi medyan: kovalama " + mChase + " B, yonetmen kapali " + mOff + " B, pozitif kontrol " + mControl + " B" + (keep != null ? "" : "!"));
            Assert.Greater(mControl, mOff, "pozitif kontrol: olcer tahsisi goruyor");
            Assert.LessOrEqual(mChase, mOff, "kovalama kare basi tahsis etmez");
        }
    }
}
