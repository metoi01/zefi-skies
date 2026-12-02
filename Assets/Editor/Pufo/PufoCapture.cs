using System;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Pufo yakalama araci: kodla kurulan bos sahnede Pufo'yu tasarlanan pozlarda 180x320 kucuk RT'ye cizer,
    /// 6x buyutup (en yakin komsu) Logs/captures/pj/*.png yazar (yatis, takla, yuvarlanma, sevinc donusu, carpma, puf, bakis dahil). Komut:
    /// Unity.exe -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.PufoCapture.Run -quit
    /// (GRAFIKLI: -nographics YOK).
    /// </summary>
    public static class PufoCapture
    {
        public const string OutDir = "Logs/captures/pj";
        private const int W = 180, H = 320, Scale = 6;
        private const float OrthoSize = 1.6f;

        private struct Pose
        {
            public string Name;
            public PufoState State;
            public float Yaw;     // 0 = on (kameraya bakar), -90 = yan (saga bakar), 180 = arka
            public float Lift;    // zemin ustu yukseklik (ziplama)
            public float Seconds; // oturma suresi
            public bool Cheer;
            public Action<PufoRig> Setup; // doluysa DebugForcePose yerine: olaylari elle tetikler, yaylari ilerletir
        }

        private static void Step(PufoRig rig, float seconds)
        {
            int n = Mathf.CeilToInt(seconds * 60f);
            for (int i = 0; i < n; i++) rig.Advance(1f / 60f);
        }

        private static readonly Pose[] Poses =
        {
            new Pose { Name = "01_front",      State = PufoState.Idle,  Yaw = 0f,   Seconds = 1.5f },
            new Pose { Name = "02_side",       State = PufoState.Idle,  Yaw = -90f, Seconds = 1.5f },
            new Pose { Name = "03_run",        State = PufoState.Run,   Yaw = -65f,  Seconds = 1.31f },
            new Pose { Name = "04_jump_apex",  State = PufoState.Jump,  Yaw = -25f,  Lift = 0.35f, Seconds = 1.5f },
            new Pose { Name = "05_slide",      State = PufoState.Slide, Yaw = -90f,  Seconds = 1.5f },
            new Pose { Name = "06_cheer",      State = PufoState.Cheer, Yaw = 0f,   Seconds = 3f },
            new Pose { Name = "07_hit",        State = PufoState.Hit,   Yaw = 160f,  Seconds = 1.5f },
            new Pose { Name = "08_back",       State = PufoState.Idle,  Yaw = 180f, Seconds = 1.5f },
            new Pose { Name = "09_bank_right", Yaw = 0f,   Setup = r => { r.OnLaneChanged(2); Step(r, 0.1f); } },
            new Pose { Name = "10_bank_left",  Yaw = 0f,   Setup = r => { r.OnLaneChanged(0); Step(r, 0.1f); } },
            new Pose { Name = "11_flip_mid",   Yaw = -65f, Lift = 0.9f, Setup = r => { r.OnJumped(); Step(r, 0.085f); } },
            new Pose { Name = "12_roll_mid",   Yaw = -65f, Setup = r => { r.OnSlid(); Step(r, 0.26f); } },
            new Pose { Name = "13_cheer_spin", Yaw = 0f,   Setup = r => { r.Cheer(); Step(r, 0.2f); } },
            new Pose { Name = "14_hit",        Yaw = 180f,  Setup = r => { r.OnHit(); Step(r, 2f); } },
            new Pose { Name = "15_puff",       Yaw = 0f,   Setup = r => { r.SetPuff(1f); Step(r, 2f); } },
            new Pose { Name = "16_idle_look",  Yaw = 0f,   Setup = r => Step(r, 1.7f) },
        };

        [MenuItem("Bendrunner/Pufo/Capture")]
        public static void Run()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cleanup = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                Directory.CreateDirectory(OutDir);

                var camGo = new GameObject("CaptureCam");
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = OrthoSize;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = (Color)Palette.Horizon;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 20f;
                cam.allowMSAA = false;
                // On goruntu: -Z'ye bakar (Pufo +Z'ye bakar), 8 derece yukaridan
                Vector3 target = new Vector3(0f, 0.8f, 0f);
                camGo.transform.rotation = Quaternion.Euler(8f, 180f, 0f);
                camGo.transform.position = target - camGo.transform.forward * 6f;
                cleanup.Add(camGo);

                var lightGo = new GameObject("CaptureLight");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1f;
                lightGo.transform.rotation = Quaternion.Euler(50f, 200f, 0f); // kameradan (+Z) gelen, ustten, hafif soldan
                cleanup.Add(lightGo);

                // Zemin: yol pembesi yassi quad (golgeyi okutmak icin; oyundaki yolun yerine gecmez)
                var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
                UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
                ground.name = "CaptureGround";
                ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                ground.transform.localScale = new Vector3(12f, 12f, 1f);
                var gmat = new Material(Shader.Find("Unlit/Color")) { color = (Color)Palette.RoadPink };
                ground.GetComponent<MeshRenderer>().sharedMaterial = gmat;
                cleanup.Add(ground);
                cleanup.Add(gmat);

                rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
                cam.targetTexture = rt;

                var sheetTiles = new List<Texture2D>();
                foreach (var pose in Poses)
                {
                    var holder = new GameObject("Holder_" + pose.Name);
                    cleanup.Add(holder);
                    holder.transform.position = new Vector3(0f, pose.Lift, 0f);
                    holder.transform.rotation = Quaternion.Euler(0f, pose.Yaw, 0f);
                    var rig = PufoFactory.Create(holder.transform);
                    rig.RunSpeed01 = 1f;
                    rig.GroundWorldY = 0f; // zemin: dunya y = 0 (golge buraya yapisir)
                    if (pose.Setup != null) { rig.Build(); pose.Setup(rig); }
                    else rig.DebugForcePose(pose.State, pose.Seconds);

                    Texture2D small = Render(cam, rt);
                    File.WriteAllBytes(Path.Combine(OutDir, pose.Name + ".png"), Upscale(small, Scale).EncodeToPNG());
                    sheetTiles.Add(small);

                    // Bu pozun nesnelerini hemen kaldir (malzemeler dahil)
                    DestroyRig(holder);
                }

                WriteSheet(sheetTiles, 4);
                Debug.Log("[PufoCapture] " + Poses.Length + " poz yazildi: " + OutDir);
            }
            catch (Exception e)
            {
                Debug.LogError("[PufoCapture] BASARISIZ: " + e);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (rt != null) { foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.targetTexture = null; rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                foreach (var o in cleanup) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                EditorSceneManager.CloseScene(scene, false);
            }
        }

        private static void DestroyRig(GameObject holder)
        {
            var mats = new HashSet<Material>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            UnityEngine.Object.DestroyImmediate(holder);
            foreach (var m in mats) UnityEngine.Object.DestroyImmediate(m);
        }

        private static Texture2D Render(Camera cam, RenderTexture rt)
        {
            var prev = RenderTexture.active;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static Texture2D Upscale(Texture2D src, int k)
        {
            var dst = new Texture2D(src.width * k, src.height * k, TextureFormat.RGBA32, false);
            var sp = src.GetPixels32();
            var dp = new Color32[dst.width * dst.height];
            for (int y = 0; y < dst.height; y++)
            {
                int sy = y / k;
                for (int x = 0; x < dst.width; x++)
                    dp[y * dst.width + x] = sp[sy * src.width + x / k];
            }
            dst.SetPixels32(dp);
            dst.Apply();
            return dst;
        }

        // Temas sayfasi: tum pozlar yan yana (3x), tek bakista kiyas icin
        private static void WriteSheet(List<Texture2D> tiles, int columns)
        {
            const int k = 3;
            int rows = (tiles.Count + columns - 1) / columns;
            int tw = W * k, th = H * k;
            var sheet = new Texture2D(tw * columns, th * rows, TextureFormat.RGBA32, false);
            var bg = new Color32[sheet.width * sheet.height];
            Color32 b = Palette.Horizon;
            for (int i = 0; i < bg.Length; i++) bg[i] = b;
            sheet.SetPixels32(bg);
            for (int i = 0; i < tiles.Count; i++)
            {
                var up = Upscale(tiles[i], k);
                int cx = (i % columns) * tw;
                int cy = (rows - 1 - i / columns) * th;
                sheet.SetPixels(cx, cy, tw, th, up.GetPixels());
                UnityEngine.Object.DestroyImmediate(up);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "sheet.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }
    }
}
