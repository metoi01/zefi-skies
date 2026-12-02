using System.Collections;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Malzeme basina draw call olcumu (ProfilerRecorder "Draw Calls Count", GPU'lu): tek bir mesh'li nesne bos bir
    /// sahnede cizilir; nesnenin eklemesi = ortalama(nesneli) - ortalama(nesnesiz). Dekor malzemesi 1, paylasilan
    /// Plain malzemesi 1 (PixelToonPlain), Outlined 2 (TOON + OUTLINE) draw call eklemeli. Bu, malzeme ayarini geri okuyan bir tautoloji degil:
    /// motorun gercekten cizdigi cagri sayisi.
    /// </summary>
    [Category("Measure")]
    public class BiomeMaterialDrawCallTests
    {
        private const int Settle = 8;
        private const int Sample = 30;

        private GameObject _camGo;
        private GameObject _obj;
        private RenderTexture _rt;

        [SetUp]
        public void SetUp()
        {
            _camGo = new GameObject("MatDcCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            _rt = new RenderTexture(64, 64, 24);
            cam.targetTexture = _rt;
            _camGo.transform.position = new Vector3(0f, 0f, -8f);
        }

        [TearDown]
        public void TearDown()
        {
            if (_obj != null) Object.Destroy(_obj);
            if (_camGo != null) Object.Destroy(_camGo);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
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

        private IEnumerator Added(ProfilerRecorder rec, Mesh mesh, Material mat, float[] result)
        {
            var r = new float[1];
            yield return Average(rec, r);
            float empty = r[0];
            _obj = new GameObject("MatDcObj");
            _obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            _obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
            _obj.transform.position = new Vector3(0f, 0f, 0f);
            yield return Average(rec, r);
            result[0] = r[0] - empty;
            Object.Destroy(_obj);
            _obj = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator DecorMaterial_AddsOneDrawCall_PlainMaterialAddsOne_OutlinedAddsTwo()
        {
            Mesh mesh = DecorFactory.GetMesh(DecorKind.LollipopTree);
            using (ProfilerRecorder rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                var r = new float[1];
                yield return Added(rec, mesh, DecorFactory.WorldDecorMaterial, r);
                float decor = r[0];
                yield return Added(rec, mesh, WorldMaterials.Plain, r);
                float plain = r[0];
                yield return Added(rec, mesh, WorldMaterials.Outlined, r);
                float outlined = r[0];
                Debug.Log("[MATDC] dekor malzemesi " + decor.ToString("0.00") + " draw call, Plain " + plain.ToString("0.00")
                    + ", Outlined " + outlined.ToString("0.00"));
                Assert.AreEqual(1f, plain, 0.2f, "Plain (yol/ada) tek pas, 1 draw call");
                Assert.AreEqual(2f, outlined, 0.2f, "kontrol: Outlined (TOON + OUTLINE) 2 draw call");
                Assert.AreEqual(1f, decor, 0.2f, "dekor malzemesi tek draw call");
            }
        }
    }
}
