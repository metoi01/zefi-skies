using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Her dunya temasindan bir kare (+ Fever'li gece ve bir ara karisim): WorldStreamer + SkyController +
    /// CloudField + ThemeDirector, Pufo yerine konturlu kure. 180x320 RT, 6x en-yakin-komsu buyutme.
    /// Batchmode (grafikli): -executeMethod Bendrunner.EditorTools.ThemeCapture.Run
    /// </summary>
    public static class ThemeCapture
    {
        public const string OutputDir = "Logs/captures/theme";
        private const int Width = 180;
        private const int Height = 320;
        private const int Scale = 6;
        private const float CaptureCurve = 0.0008f;
        private const float Dt = 1f / 60f;

        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(OutputDir);
            Shader.SetGlobalFloat("_CurveStrength", CaptureCurve);

            GameObject player = new GameObject("CapturePlayer");
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            body.transform.localScale = Vector3.one * 1.5f;
            Shader toon = Shader.Find(WorldMaterials.ToonShaderName);
            Material bodyMat = toon != null ? new Material(toon) : new Material(Shader.Find("Unlit/Color"));
            bodyMat.SetColor(toon != null ? "_BaseColor" : "_Color", (Color)Palette.PufoBody);
            if (toon != null)
            {
                bodyMat.SetColor("_ShadeMid", new Color(0.94f, 0.80f, 0.72f, 1f));
                bodyMat.SetColor("_ShadeDark", new Color(0.85f, 0.65f, 0.60f, 1f));
                bodyMat.SetFloat("_UseVertexColor", 0f);
                bodyMat.SetFloat("_OutlineWidth", 1f);
            }
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject worldGo = new GameObject("World");
            WorldStreamer streamer = worldGo.AddComponent<WorldStreamer>();
            streamer.BeginOnStart = false;
            streamer.Player = player.transform;
            streamer.Begin(20261128);
            GameLogic._gameState = GameLogic.GameState.Playing;

            Camera cam = new GameObject("CaptureCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Point;
            cam.targetTexture = rt;

            SkyController sky = new GameObject("Sky").AddComponent<SkyController>();
            sky.AutoTick = false;
            sky.Viewer = cam;
            CloudField clouds = new GameObject("Clouds").AddComponent<CloudField>();
            clouds.AutoTick = false;
            clouds.Follow = cam.transform;
            clouds.Viewer = cam;

            ThemeDirector dir = new GameObject("Themes").AddComponent<ThemeDirector>();
            dir.AutoTick = false;
            dir.Sky = sky;
            dir.Clouds = clouds;
            dir.World = streamer;

            // Ayni yerde (engel ve coin gorunur) tum temalar: kiyas icin sabit kadraj.
            float z = 0f;
            while (z < 140f)
            {
                z += 2f;
                player.transform.position = new Vector3(0f, 0f, z);
                streamer.Tick(2f / streamer.CurrentSpeed);
            }
            float pz = SafeZ(streamer, 140f);
            player.transform.position = new Vector3(0f, 0f, pz);
            streamer.Tick(0f);
            cam.transform.position = new Vector3(0f, 4.2f, pz - 6.5f);
            cam.transform.LookAt(new Vector3(0f, 1.6f, pz + 20f));

            dir.ReducedMotion = true;
            sky.ReducedMotion = true;
            clouds.ReducedMotion = true;
            for (int i = 0; i < ThemeData.Count; i++)
            {
                dir.Distance = i * ThemeTuning.MetersPerTheme + 50f;
                Settle(dir, sky, clouds, streamer);
                string path = Path.Combine(OutputDir, "theme_" + i + "_" + Slug(ThemeData.All[i].Name) + ".png");
                Save(cam, rt, path);
                Debug.Log("[ThemeCapture] " + path + " tema " + dir.CurrentTheme + " " + dir.Colors.Name);
            }

            // Fever'li gece.
            sky.Fever01 = 1f;
            clouds.Fever01 = 1f;
            Settle(dir, sky, clouds, streamer);
            Save(cam, rt, Path.Combine(OutputDir, "theme_4_gece_fever.png"));
            sky.Fever01 = 0f;
            clouds.Fever01 = 0f;

            // Ara karisim (Gun batimi -> Alacakaranlik %50): yay hareketli, yerlesmeye birakilir.
            dir.ReducedMotion = false;
            dir.Distance = 3f * ThemeTuning.MetersPerTheme - ThemeTuning.TransitionMeters * 0.5f;
            for (int i = 0; i < 120; i++) Settle(dir, sky, clouds, streamer, 1);
            Save(cam, rt, Path.Combine(OutputDir, "theme_blend_2_3.png"));
            Debug.Log("[ThemeCapture] karisim izi " + dir.Track.ToString("0.000"));

            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(dir.gameObject);
            Object.DestroyImmediate(clouds.gameObject);
            Object.DestroyImmediate(sky.gameObject);
            IslandFactory.Recolor(new Color32[0], new Color32[0]);
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
            Debug.Log("[ThemeCapture] bitti");
        }

        private static void Settle(ThemeDirector dir, SkyController sky, CloudField clouds, WorldStreamer w, int frames = 10)
        {
            for (int i = 0; i < frames; i++)
            {
                dir.Tick(Dt);
                sky.Tick(Dt);
                clouds.Tick(Dt);
                w.Tick(0f);
            }
        }

        private static string Slug(string name)
        {
            string s = name.ToLowerInvariant().Replace(' ', '_');
            return s.Replace('ö', 'o').Replace('ğ', 'g').Replace('ü', 'u').Replace('ı', 'i').Replace('ş', 's').Replace('ç', 'c');
        }

        private static float SafeZ(WorldStreamer s, float z)
        {
            foreach (WorldStreamer.ActiveChunk c in s.ActiveChunks)
                if (z >= c.StartZ && z < c.StartZ + s.ChunkLengthWorld)
                    return c.StartZ + 1f;
            return z;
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
