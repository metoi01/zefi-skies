using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Gokyuzu ve bulutlari kodla kurulan bos bir sahnede cizer: 180x320 RT, 6x buyutme (nearest),
    /// Logs/captures/sky/*.png. Kamera ufka hafif asagidan bakar; baglam icin yer duzlemine pembe yol serilir.
    /// Calistirma: Unity.exe -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.SkyCapture.Run -quit
    /// </summary>
    public static class SkyCapture
    {
        private const string OutDir = "Logs/captures/sky";
        private const int W = 180;
        private const int H = 320;
        private const int Scale = 6;
        private const float Dt = 1f / 60f;

        private struct Shot
        {
            public string Name;
            public float Seconds;
            public float Speed;
            public float Fever;
            public bool Reduced;
            public bool Puff;
        }

        public static void Run()
        {
            Directory.CreateDirectory(OutDir);

            WriteAtlas();

            var shots = new[]
            {
                new Shot { Name = "01_normal_t0",       Seconds = 0f,  Speed = 12f },
                new Shot { Name = "02_normal_t4",       Seconds = 4f,  Speed = 12f },
                new Shot { Name = "03_normal_t9",       Seconds = 9f,  Speed = 12f },
                new Shot { Name = "04_fast_t4",         Seconds = 4f,  Speed = 30f },
                new Shot { Name = "05_fever_mid",       Seconds = 0.35f, Speed = 20f, Fever = 1f },
                new Shot { Name = "06_fever_t4",        Seconds = 4f,  Speed = 20f, Fever = 1f },
                new Shot { Name = "07_reduced_fever",   Seconds = 2f,  Speed = 30f, Fever = 1f, Reduced = true },
                new Shot { Name = "08_reduced_normal",  Seconds = 2f,  Speed = 30f, Reduced = true },
                new Shot { Name = "09_fever_puff",      Seconds = 3f,  Speed = 20f, Fever = 1f, Puff = true }
            };

            foreach (Shot s in shots) Capture(s);

            Debug.Log("SkyCapture: tamam -> " + OutDir);
        }

        private static void WriteAtlas()
        {
            byte[] map = CloudAtlas.BuildToneMap(CloudAtlas.DefaultSeed);
            foreach (float fever in new[] { 0f, 1f })
            {
                // Atlasi gokyuzu renginde bir zemin uzerinde 3x buyutup yaz (seffaflik gorunsun).
                Color32[] px = CloudAtlas.ToColors(map, fever);
                const int k = 3;
                var tex = new Texture2D(CloudAtlas.Size * k, CloudAtlas.Size * k, TextureFormat.RGBA32, false);
                Color32 bg = SkyBands.BandColor(2, fever);
                var outPx = new Color32[CloudAtlas.Size * k * CloudAtlas.Size * k];
                for (int y = 0; y < CloudAtlas.Size * k; y++)
                    for (int x = 0; x < CloudAtlas.Size * k; x++)
                    {
                        Color32 c = px[(y / k) * CloudAtlas.Size + x / k];
                        outPx[y * CloudAtlas.Size * k + x] = c.a == 0 ? bg : c;
                    }
                tex.SetPixels32(outPx);
                File.WriteAllBytes(OutDir + "/atlas_fever" + (int)fever + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
        }

        private static void Capture(Shot s)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("CaptureCamera");
            camGo.transform.position = new Vector3(0f, 4f, 0f);
            camGo.transform.rotation = Quaternion.Euler(8f, 0f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1000f;
            cam.allowMSAA = false;

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
            cam.targetTexture = rt;
            cam.aspect = W / (float)H;

            // Baglam: pembe yol (yer duzlemi, +Z yonunde), opak, derinlik yazar.
            var road = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(road.GetComponent<Collider>());
            road.transform.position = new Vector3(0f, 0f, 205f);
            road.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            road.transform.localScale = new Vector3(9f, 400f, 1f);
            var roadMat = new Material(Shader.Find("Unlit/Color")) { color = Palette.RoadPink };
            road.GetComponent<MeshRenderer>().sharedMaterial = roadMat;

            var skyGo = new GameObject("Sky");
            var sky = skyGo.AddComponent<SkyController>();
            sky.Viewer = cam;
            sky.AutoTick = false;
            sky.InternalResolution = new Vector2Int(W, H);

            var fieldGo = new GameObject("CloudField");
            var field = fieldGo.AddComponent<CloudField>();
            field.Follow = camGo.transform;
            field.Viewer = cam;
            field.AutoTick = false;
            field.Speed = s.Speed;
            field.Fever01 = s.Fever;
            field.ReducedMotion = s.Reduced;
            sky.Fever01 = s.Fever;
            sky.ReducedMotion = s.Reduced;

            sky.Tick(Dt);
            field.Tick(Dt);

            int frames = Mathf.RoundToInt(s.Seconds / Dt);
            for (int i = 0; i < frames; i++)
            {
                // Puff karesi: sure sonundan 12 kare once dürtü (kabarma tepede yakalansin).
                if (s.Puff && i == frames - 12) field.Puff();
                sky.Tick(Dt);
                field.Tick(Dt);
            }

            cam.Render();

            RenderTexture.active = rt;
            var small = new Texture2D(W, H, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            small.Apply();
            RenderTexture.active = null;

            Color32[] src = small.GetPixels32();
            var big = new Texture2D(W * Scale, H * Scale, TextureFormat.RGBA32, false);
            var dst = new Color32[W * Scale * H * Scale];
            for (int y = 0; y < H * Scale; y++)
                for (int x = 0; x < W * Scale; x++)
                    dst[y * W * Scale + x] = src[(y / Scale) * W + x / Scale];
            big.SetPixels32(dst);
            File.WriteAllBytes(OutDir + "/" + s.Name + ".png", big.EncodeToPNG());

            Object.DestroyImmediate(small);
            Object.DestroyImmediate(big);
            field.Release();
            sky.Release();
            Object.DestroyImmediate(roadMat);
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(road);
            Object.DestroyImmediate(skyGo);
            Object.DestroyImmediate(fieldGo);
        }
    }
}
