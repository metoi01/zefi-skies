using System;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Kodla kucuk bir test sahnesi kurar (PixelToon kure, kup, kivrilan yol seridi), PixelRenderer
    /// ile 180x320'de cizer ve tamsayi buyutulmus PNG'leri Logs/captures/render altina yazar.
    /// Sahne dosyasi degismez: bos, kaydedilmeyen bir sahne kullanilir.
    /// </summary>
    public static class PixelRenderCapture
    {
        private const string OutDir = "Logs/captures/render";
        private const int Upscale = 3;

        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(OutDir);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Shader shader = Shader.Find("Bendrunner/PixelToon");
                if (shader == null) throw new Exception("Bendrunner/PixelToon bulunamadi");

                Camera cam = BuildScene(shader);
                var rendererGo = new GameObject("PixelRenderer");
                PixelRenderer pr = rendererGo.AddComponent<PixelRenderer>();
                pr.Setup(cam);
                pr.Rebuild(540, 960); // -> s=3, 180x320
                Debug.Log("[PixelRenderCapture] RT " + pr.Texture.width + "x" + pr.Texture.height
                          + " device=" + SystemInfo.graphicsDeviceType);

                Shader.SetGlobalVector("_ToonLightDir", new Vector3(0.4f, 0.8f, -0.3f).normalized);

                SetBend(0f, 0f);
                Capture(cam, pr.Texture, "01_bend_off");

                var sim = new BendSimulator { Speed01 = 0.7f };
                sim.SetLateralTarget(1f);
                for (int i = 0; i < 180; i++) sim.Step(1f / 60f);
                SetBend(sim.CurveStrength, sim.CurveX);
                Capture(cam, pr.Texture, "02_bend_on");

                sim.Fever01 = 1f;
                sim.SetLateralTarget(-1f);
                for (int i = 0; i < 180; i++) sim.Step(1f / 60f);
                SetBend(sim.CurveStrength, sim.CurveX);
                Capture(cam, pr.Texture, "03_bend_fever");

                UnityEngine.Object.DestroyImmediate(rendererGo);
                Debug.Log("[PixelRenderCapture] OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[PixelRenderCapture] HATA: " + e);
                EditorApplication.Exit(1);
            }
        }

        private static void SetBend(float vertical, float lateral)
        {
            Shader.SetGlobalFloat("_CurveStrength", vertical);
            Shader.SetGlobalFloat("_CurveX", lateral);
            Debug.Log("[PixelRenderCapture] bend v=" + vertical + " x=" + lateral);
        }

        private static Camera BuildScene(Shader shader)
        {
            var camGo = new GameObject("Camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.SkyMid;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 200f;
            cam.transform.position = new Vector3(0f, 2.6f, -5f);
            cam.transform.rotation = Quaternion.Euler(9f, 0f, 0f);

            // Yol: z boyunca alt bolumlu izgara (egrilme kose basina calisir).
            var road = new GameObject("Road");
            road.AddComponent<MeshFilter>().sharedMesh = BuildRoadMesh(6f, 140f, 140);
            road.AddComponent<MeshRenderer>().sharedMaterial =
                MakeMaterial(shader, Color.white, Color.Lerp(Color.white, Palette.Shadow, 0.15f),
                    Color.Lerp(Color.white, Palette.Shadow, 0.35f), 0f, true);

            // Karakter yerine kure (yumurta).
            Material pufo = MakeMaterial(shader, Palette.PufoBody,
                Color.Lerp(Palette.PufoBody, Palette.PufoCheek, 0.55f),
                Color.Lerp(Palette.PufoBody, Palette.Shadow, 0.35f), 1f, false);
            GameObject sphere = Primitive(PrimitiveType.Sphere, pufo, new Vector3(0f, 0.55f, 0f), new Vector3(1f, 1.1f, 1f));
            sphere.name = "Pufo";

            Material block = MakeMaterial(shader, Palette.ObstacleLavender, Palette.ObstacleDark, Palette.Shadow, 1f, false);
            Primitive(PrimitiveType.Cube, block, new Vector3(-2f, 0.6f, 5f), new Vector3(1.4f, 1.2f, 1.2f));

            Material coin = MakeMaterial(shader, Palette.CoinBody, Palette.CoinDark,
                Color.Lerp(Palette.CoinDark, Palette.Shadow, 0.5f), 1f, false);
            for (int i = 0; i < 5; i++)
            {
                Primitive(PrimitiveType.Cylinder, coin, new Vector3(2f, 0.12f, 4f + i * 3f), new Vector3(0.8f, 0.06f, 0.8f));
            }

            // Uzakta egrilmeyi okutan kupler.
            for (int i = 1; i <= 5; i++)
                Primitive(PrimitiveType.Cube, block, new Vector3(i % 2 == 0 ? -2f : 2f, 0.6f, 10f + i * 12f), Vector3.one * 1.2f);

            return cam;
        }

        private static GameObject Primitive(PrimitiveType type, Material m, Vector3 pos, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.transform.position = pos;
            go.transform.localScale = scale;
            return go;
        }

        private static Material MakeMaterial(Shader s, Color baseC, Color mid, Color dark, float outline, bool vertexColor)
        {
            var m = new Material(s);
            m.SetColor("_BaseColor", baseC);
            m.SetColor("_ShadeMid", mid);
            m.SetColor("_ShadeDark", dark);
            m.SetColor("_OutlineColor", Palette.Ink);
            m.SetFloat("_OutlineWidth", outline);
            m.SetFloat("_UseVertexColor", vertexColor ? 1f : 0f);
            return m;
        }

        /// <summary>Genislik x uzunluk serit; kose renkleri pembe zemin, krem serit cizgileri, kenar bandi.</summary>
        private static Mesh BuildRoadMesh(float width, float length, int segZ)
        {
            // Enine kirilim noktalari (x): kenar bandi, serit cizgileri x = +-1.
            float h = width * 0.5f;
            float[] xs = { -h, -h + 0.25f, -1.06f, -0.94f, 0.94f, 1.06f, h - 0.25f, h };
            Color32[] cols =
            {
                Palette.RoadEdge, Palette.RoadPink, Palette.RoadCream, Palette.RoadPink,
                Palette.RoadCream, Palette.RoadPink, Palette.RoadEdge
            };

            // Her bant kendi kose ciftine sahip (sert renk sinirlari icin kose paylasilmaz).
            int bands = xs.Length - 1;
            int rows = segZ + 1;
            var verts = new Vector3[bands * 2 * rows];
            var normals = new Vector3[verts.Length];
            var colors = new Color[verts.Length];
            var tris = new int[bands * segZ * 6];
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            int t = 0;
            for (int b = 0; b < bands; b++)
            {
                Color c = cols[b];
                if (linear) c = c.linear; // kose rengi otomatik donusturulmez
                for (int r = 0; r < rows; r++)
                {
                    float z = -6f + length * r / segZ;
                    int i = (b * rows + r) * 2;
                    verts[i] = new Vector3(xs[b], 0f, z);
                    verts[i + 1] = new Vector3(xs[b + 1], 0f, z);
                    normals[i] = normals[i + 1] = Vector3.up;
                    colors[i] = colors[i + 1] = c;
                    if (r < segZ)
                    {
                        int n = i + 2;
                        tris[t++] = i; tris[t++] = n; tris[t++] = i + 1;
                        tris[t++] = i + 1; tris[t++] = n; tris[t++] = n + 1;
                    }
                }
            }

            var mesh = new Mesh { name = "CaptureRoad" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one * 50f); // egrilme kirpilmasin
            return mesh;
        }

        private static void Capture(Camera cam, RenderTexture rt, string name)
        {
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var src = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            src.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            src.Apply();
            RenderTexture.active = prev;

            Color32[] p = src.GetPixels32();
            int w = rt.width, hgt = rt.height;
            var big = new Texture2D(w * Upscale, hgt * Upscale, TextureFormat.RGBA32, false);
            var q = new Color32[p.Length * Upscale * Upscale];
            int bw = w * Upscale;
            for (int y = 0; y < hgt * Upscale; y++)
                for (int x = 0; x < bw; x++)
                    q[y * bw + x] = p[(y / Upscale) * w + x / Upscale];
            big.SetPixels32(q);
            big.Apply();

            string path = Path.Combine(OutDir, name + ".png");
            File.WriteAllBytes(path, big.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(OutDir, name + "_1x.png"), src.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(src);
            UnityEngine.Object.DestroyImmediate(big);
            Debug.Log("[PixelRenderCapture] yazildi " + path);
        }
    }
}
