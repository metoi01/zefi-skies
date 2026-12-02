using System.Collections;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Bolge 1 (Sabah) yeni engel derileri, PlayMode: havuzdan cikis/donus durus hareketini sifirlar (OnEnable/OnDisable
    /// gercekten calisir), Update hareketi yalniz gorsel cocukta surer, ve draw call: yeni nesne eski malzemeyle
    /// (WorldMaterials.Outlined, TOON + OUTLINE = 2 cagri) cizilen ayni mesh'ten FAZLA cagri eklemez
    /// (ProfilerRecorder "Draw Calls Count", motorun gercek sayimi).
    /// </summary>
    public class EarlyObstaclePlayTests
    {
        private const int Settle = 8;
        private const int Sample = 30;
        private GameObject _camGo;
        private RenderTexture _rt;
        private GameObject _obj;

        [SetUp]
        public void SetUp()
        {
            MotionSettings.Set(false, persist: false);
            _camGo = new GameObject("EarlyDcCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            _rt = new RenderTexture(64, 64, 24);
            cam.targetTexture = _rt;
            _camGo.transform.position = new Vector3(0f, 1.2f, -8f);
        }

        [TearDown]
        public void TearDown()
        {
            if (_obj != null) Object.Destroy(_obj);
            if (_camGo != null) Object.Destroy(_camGo);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            MotionSettings.Set(false, persist: false);
        }

        [UnityTest]
        public IEnumerator Pool_ReturnAndGet_ResetsIdle_AndUpdateMovesOnlyTheVisual()
        {
            var pool = new GameObjectPool(() => ObstacleFactory.Create(ObstacleKind.High, 0), null);
            GameObject go = pool.Get(null);
            _obj = go;
            go.transform.position = new Vector3(0f, 0f, 30f);
            Physics.SyncTransforms(); // collider sinirlari yeni konumdan okunsun (otomatik esitleme sirasina bagli kalmasin)
            ObstacleIdle idle = go.GetComponent<ObstacleIdle>();
            Bounds box = go.GetComponent<BoxCollider>().bounds;
            for (int i = 0; i < 40; i++) yield return null;
            Assert.Greater(idle.ModelSeconds, 0f, "Update model saatini ilerletir");
            Assert.AreNotEqual(Vector3.one, idle.Visual.localScale, "kurulum: nefes aliyor");
            Physics.SyncTransforms();
            Assert.AreEqual(box.ToString("F5"), go.GetComponent<BoxCollider>().bounds.ToString("F5"), "collider kimildamadi");
            pool.Return(go);
            Assert.AreEqual(Vector3.one, idle.Visual.localScale, "havuza donunce dinlenmede");
            GameObject again = pool.Get(null);
            Assert.AreSame(go, again);
            Assert.AreEqual(Vector3.one, idle.Visual.localScale, "havuzdan cikinca dinlenmede");
            Assert.AreEqual(0f, idle.ModelSeconds, "model saati sifirlandi");

            MotionSettings.Set(true, persist: false);
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(Vector3.one, idle.Visual.localScale, "hareketi azalt: kimildamaz");
        }

        private static IEnumerator Average(ProfilerRecorder rec, float[] result)
        {
            for (int i = 0; i < Settle; i++) yield return null;
            double sum = 0;
            for (int i = 0; i < Sample; i++)
            {
                yield return null;
                sum += rec.LastValue;
            }
            result[0] = (float)(sum / Sample);
        }

        // Pozitif kontrol: her Update'te 256 B tahsis eden bilesen (sayac gercekten duyarli mi).
        private sealed class Allocator : MonoBehaviour
        {
            public static object Sink;
            private void Update() { Sink = new byte[256]; }
        }

        private static IEnumerator MedianAlloc(ProfilerRecorder rec, long[] result)
        {
            for (int i = 0; i < Settle; i++) yield return null;
            var samples = new System.Collections.Generic.List<long>();
            for (int i = 0; i < Sample; i++)
            {
                yield return null;
                samples.Add(rec.LastValue);
            }
            samples.Sort();
            result[0] = samples[samples.Count / 2];
        }

        // ObstacleIdle Update'i kare basina tahsis yapmaz (40 Sabah engeli nefes alirken GC "kare basina" tabani artmaz).
        [UnityTest, Category("Measure")]
        public IEnumerator Idle_AllocatesNothingPerFrame_WithPositiveControl()
        {
            var made = new System.Collections.Generic.List<GameObject>();
            var idles = new System.Collections.Generic.List<ObstacleIdle>();
            ObstacleKind[] kinds = { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High };
            for (int i = 0; i < 40; i++)
            {
                GameObject go = ObstacleFactory.Create(kinds[i % 3], 0);
                go.transform.position = new Vector3((i % 3 - 1) * 4f, 0f, 20f + i * 3f);
                made.Add(go);
                ObstacleIdle idle = go.GetComponent<ObstacleIdle>();
                idle.enabled = false;
                idles.Add(idle);
            }
            try
            {
                using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
                {
                    var r = new long[1];
                    yield return MedianAlloc(rec, r);
                    long off = r[0];
                    foreach (ObstacleIdle idle in idles) idle.enabled = true;
                    yield return MedianAlloc(rec, r);
                    long on = r[0];
                    Assert.Greater(idles[0].ModelSeconds, 0f, "nefes calisti");
                    var ctl = new GameObject("GcControl");
                    made.Add(ctl);
                    ctl.AddComponent<Allocator>();
                    yield return MedianAlloc(rec, r);
                    long control = r[0];
                    Debug.Log("[EARLYGC] kapali " + off + " B/kare, acik " + on + " B/kare, kontrol(+256 B) " + control + " B/kare");
                    Assert.GreaterOrEqual(control - on, 256L, "pozitif kontrol: sayac 256 B/kare tahsisi gorur");
                    Assert.LessOrEqual(on - off, 0L, "ObstacleIdle kare basina tahsis yapmaz");
                }
            }
            finally
            {
                foreach (GameObject go in made) if (go != null) Object.Destroy(go);
            }
        }

        [UnityTest, Category("Measure")]
        public IEnumerator DrawCalls_NewSabahObstacle_AddsNoMoreThanOldMaterial()
        {
            foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High })
            {
                using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
                {
                    var r = new float[1];
                    yield return Average(rec, r);
                    float empty = r[0];

                    // Eski yol: ayni mesh, eski iki pasli konturlu malzeme, tek renderer.
                    _obj = new GameObject("OldWay");
                    _obj.AddComponent<MeshFilter>().sharedMesh = ObstacleFactory.GetMesh(k, 0);
                    _obj.AddComponent<MeshRenderer>().sharedMaterial = WorldMaterials.Outlined;
                    yield return Average(rec, r);
                    float oldCost = r[0] - empty;
                    Object.Destroy(_obj);
                    yield return Average(rec, r);
                    empty = r[0];

                    _obj = ObstacleFactory.Create(k, 0);
                    yield return Average(rec, r);
                    float newCost = r[0] - empty;
                    Object.Destroy(_obj);
                    _obj = null;
                    Debug.Log("[EARLYDC] " + k + " eski malzeme " + oldCost.ToString("0.00") + ", yeni nesne " + newCost.ToString("0.00"));
                    Assert.AreEqual(2f, oldCost, 0.2f, "kontrol: eski konturlu malzeme 2 cagri");
                    Assert.LessOrEqual(newCost, oldCost + 0.2f, k + ": draw call artisi yok");
                    Assert.AreEqual(1f, newCost, 0.2f, k + ": tek pas, tek renderer = 1 cagri");
                }
            }
        }
    }
}
