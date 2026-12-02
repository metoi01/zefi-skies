using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Kodla sahne kurar, WorldStreamer ile bir kosu baslatir, oyuncuyu 3 farkli z'ye isinlar ve her birini
    /// 180x320 RT'ye (arkadan, ufka bakan kamera) cizip 6x en-yakin-komsu buyutmeyle PNG yazar.
    /// Batchmode (grafikli): -executeMethod Bendrunner.EditorTools.WorldCapture.Run
    /// </summary>
    public static class WorldCapture
    {
        public const string OutputDir = "Logs/captures/world";
        private const int Width = 180;
        private const int Height = 320;
        private const int Scale = 6;
        private const float CaptureCurve = 0.0008f;

        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(OutputDir);
            Shader.SetGlobalFloat("_CurveStrength", CaptureCurve);
            Debug.Log("[WorldCapture] PixelToon shader " + (Shader.Find(WorldMaterials.ToonShaderName) != null ? "VAR" : "YOK (yedek)"));

            GameObject player = new GameObject("CapturePlayer");
            // Olcek icin yer tutucu oyuncu (Pufo degil): 1 m genis, 2 m boy kapsul.
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 1f, 0f);
            Material bodyMat = new Material(Shader.Find("Unlit/Color"));
            bodyMat.SetColor("_Color", (Color)Palette.PufoBody);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject worldGo = new GameObject("World");
            WorldStreamer streamer = worldGo.AddComponent<WorldStreamer>();
            streamer.BeginOnStart = false;
            streamer.Player = player.transform;
            streamer.Begin(20261128);
            GameLogic._gameState = GameLogic.GameState.Playing;

            Camera cam = new GameObject("CaptureCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.SkyMid;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Point;
            cam.targetTexture = rt;

            float[] shots = { 0f, 140f, 420f };
            float z = 0f;
            for (int i = 0; i < shots.Length; i++)
            {
                // Hizla yuru: kosu suresi gercek hizla akar, zorluk artar.
                while (z < shots[i])
                {
                    float step = 2f;
                    z += step;
                    player.transform.position = new Vector3(0f, 0f, z);
                    streamer.Tick(step / streamer.CurrentSpeed);
                }
                // Oyuncu bir parcanin basina (engel bolgesi z >= 5 oncesi) konur: kamera engelin icine dusmez.
                float pz = SafeZ(streamer, shots[i]);
                player.transform.position = new Vector3(0f, 0f, pz);
                streamer.Tick(0f);
                cam.transform.position = new Vector3(0f, 4.2f, pz - 6.5f);
                cam.transform.LookAt(new Vector3(0f, 1.6f, pz + 20f));
                string path = Path.Combine(OutputDir, "world_" + i + "_z" + (int)shots[i] + ".png");
                Save(cam, rt, path);
                Debug.Log("[WorldCapture] " + path + " parcalar: " + Describe(streamer) + " hiz " + streamer.CurrentSpeed.ToString("0.0"));
            }

            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            Debug.Log("[WorldCapture] bitti");
        }

        private static float SafeZ(WorldStreamer s, float z)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                if (z >= c.StartZ && z < c.StartZ + s.ChunkLengthWorld)
                    return c.StartZ + 1f;
            return z;
        }

        private static string Describe(WorldStreamer s)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                sb.Append(c.Meta.Id).Append('@').Append(c.StartZ.ToString("0")).Append(' ');
            return sb.ToString();
        }

        private static void Save(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D small = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            small.Apply();
            RenderTexture.active = prev;

            Texture2D big = new Texture2D(Width * Scale, Height * Scale, TextureFormat.RGB24, false);
            Color32[] src = small.GetPixels32();
            Color32[] dst = new Color32[Width * Scale * Height * Scale];
            for (int y = 0; y < Height * Scale; y++)
                for (int x = 0; x < Width * Scale; x++)
                    dst[y * Width * Scale + x] = src[(y / Scale) * Width + (x / Scale)];
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(path, big.EncodeToPNG());
            Object.DestroyImmediate(small);
            Object.DestroyImmediate(big);
        }
    }
}
