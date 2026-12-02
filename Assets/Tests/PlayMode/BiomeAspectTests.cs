using System.Collections;
using Bendrunner.Pufo;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.BiomeDecor
{
    /// <summary>
    /// Oyunun kendisinde en-boy orani: gercek Level sahnesinde telefon (390x844) ve masaustu (1280x720) pencere boyutu icin
    /// PixelRenderer yeniden kurulur. Beklenen: masaustunde 9:16 cerceve ortalanir, kamera en-boy orani RT'ninkine esit,
    /// Pufo ekran piksellerinde ayni genislik/yukseklik oranina sahip (telefon = masaustu). Boylece masaustu karelerindeki
    /// yassi Pufo / oval gunes oyun hatasi degil, capture'in RT'yi pencereye orantisiz germesiydi.
    /// </summary>
    public class BiomeAspectTests
    {
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            yield return UnloadAll();
        }

        private static Vector2 PufoSizeInRtPixels(GameWiring w)
        {
            Camera cam = w.GameCamera;
            Bounds b = default;
            bool any = false;
            foreach (Renderer r in w.Pufo.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            Assert.IsTrue(any, "Pufo cizilebilir parca yok");
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 sp = cam.WorldToViewportPoint(corner);
                minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
            }
            RenderTexture rt = w.Pixel.Texture;
            return new Vector2((maxX - minX) * rt.width, (maxY - minY) * rt.height);
        }

        [UnityTest]
        public IEnumerator PufoWidthToHeightRatio_IsTheSameOnPhoneAndDesktop_CameraAspectFollowsTheFrame()
        {
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);

            var ratios = new float[2];
            int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
            for (int d = 0; d < 2; d++)
            {
                w.Pixel.enabled = false; // LateUpdate Rebuild(Screen) ile ezmesin
                w.Pixel.Rebuild(sizes[d][0], sizes[d][1]);
                yield return Frames(30);
                RenderTexture rt = w.Pixel.Texture;
                float rtAspect = rt.width / (float)rt.height;
                Assert.AreEqual(rtAspect, w.GameCamera.aspect, 0.01f, "kamera en-boy orani RT'ninkine esit (" + sizes[d][0] + "x" + sizes[d][1] + ")");
                if (sizes[d][0] * 16 > sizes[d][1] * 9)
                    Assert.AreEqual(9f / 16f, rtAspect, 0.02f, "yatay pencerede 9:16 cerceve");
                Vector2 p = PufoSizeInRtPixels(w);
                ratios[d] = p.x / p.y;
                Debug.Log("[ASPECT] " + sizes[d][0] + "x" + sizes[d][1] + " RT " + rt.width + "x" + rt.height + " kamera " + w.GameCamera.aspect.ToString("0.000")
                    + " Pufo " + p.x.ToString("0.0") + "x" + p.y.ToString("0.0") + " px oran " + ratios[d].ToString("0.000"));
            }
            Assert.AreEqual(ratios[0], ratios[1], 0.05f, "Pufo genislik/yukseklik orani telefon ve masaustunde ayni");
            Assert.That(ratios[1], Is.GreaterThan(0.55f).And.LessThan(0.95f), "Pufo yassi elips degil");
        }
    }
}
