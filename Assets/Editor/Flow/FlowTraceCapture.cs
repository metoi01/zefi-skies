using System;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Input;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Akici kontrol gorsel dogrulamasi (GRAFIKLI, -nographics YOK):
    /// Unity.exe -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.FlowTraceCapture.Run -quit
    /// 1) Logs/captures/fl/lane_trace.png: x(t) izleri (LaneMotor, 1/240 sn):
    ///    siyah = tek kaydirma (orta -> sag), mavi = cift kaydirma (sol -> sag), turuncu = yarida yon degistirme
    ///    (%30'da geri), yesil = kamera x / followX (tek kaydirma, on-takip), acik gri = eski SmoothDamp 0,15 sn.
    ///    Yatay kilavuz: serit merkezleri; dikey kirmizi: 0,09 sn (yarisina varis hedefi) ve 0,35 sn (yerlesme).
    /// 2) Logs/captures/fl/lane_strip.png: 3 satir x 10 kare (her 2 karede bir, 60 fps): tek, cift, yarida donus.
    /// </summary>
    public static class FlowTraceCapture
    {
        public const string OutDir = "Logs/captures/fl";
        private const float Lane = 4f;
        private const float H = 1f / 240f;

        [MenuItem("Bendrunner/Flow/Capture")]
        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(OutDir);
                WriteTrace();
                WriteStrip();
                Debug.Log("[FlowTrace] tamam: " + OutDir);
            }
            catch (Exception e)
            {
                Debug.LogError("[FlowTrace] BASARISIZ: " + e);
                EditorApplication.Exit(1);
            }
        }

        // ---- senaryolar (saf) ----

        private enum Scenario { Single, Double, Reverse }

        private static LaneMotor Start(Scenario s)
        {
            var m = LaneMotor.FromTuning(Lane, s == Scenario.Double ? 0 : 1);
            m.Command(+1);
            if (s == Scenario.Double) m.Command(+1);
            return m;
        }

        // Senaryoyu dt adimlarla surer; her adimda x yazar. Yarida donus %30'da tetiklenir.
        private static List<float> Simulate(Scenario s, float dt, float seconds, List<float> camOut = null)
        {
            var m = Start(s);
            float start = m.X;
            bool reversed = false;
            const float follow = 0.75f;
            Spring lead = CameraFollowMath.CreateLeadSpring();
            var xs = new List<float> { m.X };
            camOut?.Add(m.X);
            for (float t = 0f; t < seconds; t += dt)
            {
                if (s == Scenario.Reverse && !reversed && (m.X - start) / Lane >= 0.3f)
                {
                    m.Command(-1);
                    reversed = true;
                }
                m.Step(dt);
                lead.Step(CameraFollowMath.LeadTarget(m.X, m.FinalX, follow), dt);
                xs.Add(m.X);
                camOut?.Add(CameraFollowMath.CameraX(0f, m.X, follow, lead.Value) / follow);
            }
            return xs;
        }

        private static List<float> OldSmoothDamp(float seconds)
        {
            float x = 0f, v = 0f;
            var xs = new List<float> { x };
            for (float t = 0f; t < seconds; t += H)
            {
                x = Mathf.SmoothDamp(x, Lane, ref v, 0.15f, Mathf.Infinity, H);
                xs.Add(x);
            }
            return xs;
        }

        // ---- iz grafigi ----

        private const int GW = 1400, GH = 800, Pad = 60;
        private const float TMax = 0.8f, XMin = -5f, XMax = 5f;

        private static int Px(float t) => Pad + Mathf.RoundToInt(t / TMax * (GW - 2 * Pad));
        private static int Py(float x) => Pad + Mathf.RoundToInt((x - XMin) / (XMax - XMin) * (GH - 2 * Pad));

        private static void WriteTrace()
        {
            var tex = new Texture2D(GW, GH, TextureFormat.RGBA32, false);
            var px = new Color32[GW * GH];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(250, 250, 248, 255);
            tex.SetPixels32(px);

            var grid = new Color32(225, 225, 222, 255);
            for (float t = 0f; t <= TMax + 1e-4f; t += 0.05f) VLine(tex, Px(t), grid);
            foreach (float lx in new[] { -4f, 0f, 4f }) HLine(tex, Py(lx), new Color32(170, 170, 168, 255));
            VLine(tex, Px(0.09f), new Color32(220, 70, 70, 255));
            VLine(tex, Px(0.35f), new Color32(220, 70, 70, 255));

            Plot(tex, OldSmoothDamp(TMax), H, new Color32(185, 185, 185, 255), 2);
            var cam = new List<float>();
            Simulate(Scenario.Single, H, TMax, cam);
            Plot(tex, cam, H, new Color32(60, 160, 90, 255), 2);
            Plot(tex, Simulate(Scenario.Single, H, TMax), H, new Color32(20, 20, 20, 255), 3);
            Plot(tex, Simulate(Scenario.Double, H, TMax), H, new Color32(40, 90, 210, 255), 3);
            Plot(tex, Simulate(Scenario.Reverse, H, TMax), H, new Color32(235, 130, 30, 255), 3);

            // Lejant kutulari (sol ust): siyah, mavi, turuncu, yesil, gri.
            var legend = new[]
            {
                new Color32(20, 20, 20, 255), new Color32(40, 90, 210, 255), new Color32(235, 130, 30, 255),
                new Color32(60, 160, 90, 255), new Color32(185, 185, 185, 255)
            };
            for (int i = 0; i < legend.Length; i++) Box(tex, Pad + 10 + i * 30, GH - Pad + 15, 20, 20, legend[i]);

            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "lane_trace.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void Plot(Texture2D tex, List<float> xs, float dt, Color32 c, int thick)
        {
            for (int i = 1; i < xs.Count; i++)
            {
                float t0 = (i - 1) * dt, t1 = i * dt;
                if (t1 > TMax) break;
                Segment(tex, Px(t0), Py(xs[i - 1]), Px(t1), Py(xs[i]), c, thick);
            }
        }

        private static void Segment(Texture2D tex, int x0, int y0, int x1, int y1, Color32 c, int thick)
        {
            int n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            for (int i = 0; i <= n; i++)
            {
                int x = x0 + (x1 - x0) * i / n, y = y0 + (y1 - y0) * i / n;
                Box(tex, x - thick / 2, y - thick / 2, thick, thick, c);
            }
        }

        private static void Box(Texture2D tex, int x, int y, int w, int h, Color32 c)
        {
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int xx = x + i, yy = y + j;
                    if (xx >= 0 && yy >= 0 && xx < tex.width && yy < tex.height) tex.SetPixel(xx, yy, c);
                }
        }

        private static void VLine(Texture2D tex, int x, Color32 c) { for (int y = Pad; y < GH - Pad; y++) tex.SetPixel(x, y, c); }
        private static void HLine(Texture2D tex, int y, Color32 c) { for (int x = Pad; x < GW - Pad; x++) tex.SetPixel(x, y, c); }

        // ---- kare seridi ----

        private const int TW = 180, TH = 320, Cols = 10, Every = 2;

        private static void WriteStrip()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cleanup = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                Shader.SetGlobalFloat("_CurveStrength", 0f);
                Shader.SetGlobalFloat("_CurveX", 0f);
                Shader.SetGlobalVector("_ToonLightDir", new Vector3(0.4f, 0.8f, -0.3f).normalized);

                var camGo = new GameObject("FlowCam");
                cleanup.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Palette.SkyTop;
                cam.fieldOfView = 60f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 300f;
                cam.allowMSAA = false;
                cam.allowHDR = false;
                rt = new RenderTexture(TW, TH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                cam.targetTexture = rt;
                camGo.transform.rotation = Quaternion.Euler(12f, 0f, 0f);

                Box3(cleanup, new Vector3(0f, -0.1f, 150f), new Vector3(12f, 0.2f, 300f), Palette.RoadPink);
                foreach (float bx in new[] { -2f, 2f })
                    Box3(cleanup, new Vector3(bx, 0.01f, 150f), new Vector3(0.12f, 0.02f, 300f), new Color32(255, 255, 255, 255));
                for (int z = 0; z < 300; z += 4)
                    Box3(cleanup, new Vector3(0f, 0.005f, z), new Vector3(12f, 0.01f, 0.25f), Palette.RoadEdge);

                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.DestroyImmediate(ball.GetComponent<Collider>());
                ball.transform.localScale = Vector3.one * 1.5f;
                ball.GetComponent<Renderer>().sharedMaterial = ToonMat(Palette.PufoBody);
                cleanup.Add(ball);

                var sheet = new Texture2D(TW * Cols, TH * 3, TextureFormat.RGBA32, false);
                var read = new Texture2D(TW, TH, TextureFormat.RGBA32, false);
                Scenario[] rows = { Scenario.Single, Scenario.Double, Scenario.Reverse };
                const float dt = 1f / 60f, speed = 16f, follow = 0.75f;
                for (int r = 0; r < rows.Length; r++)
                {
                    var m = Start(rows[r]);
                    float start = m.X, z = 4f;
                    bool reversed = false;
                    Spring lead = CameraFollowMath.CreateLeadSpring();
                    for (int f = 0; f < Cols * Every; f++)
                    {
                        if (f % Every == 0)
                        {
                            ball.transform.position = new Vector3(m.X, 0.75f, z);
                            camGo.transform.position = new Vector3(CameraFollowMath.CameraX(0f, m.X, follow, lead.Value), 5f, z - 8f);
                            cam.Render();
                            var prev = RenderTexture.active;
                            RenderTexture.active = rt;
                            read.ReadPixels(new Rect(0, 0, TW, TH), 0, 0);
                            RenderTexture.active = prev;
                            int col = f / Every;
                            sheet.SetPixels(col * TW, (rows.Length - 1 - r) * TH, TW, TH, read.GetPixels());
                        }
                        if (rows[r] == Scenario.Reverse && !reversed && (m.X - start) / Lane >= 0.3f)
                        {
                            m.Command(-1);
                            reversed = true;
                        }
                        m.Step(dt);
                        lead.Step(CameraFollowMath.LeadTarget(m.X, m.FinalX, follow), dt);
                        z += speed * dt;
                    }
                }
                // Kare sinirlari
                for (int c = 1; c < Cols; c++) for (int y = 0; y < sheet.height; y++) sheet.SetPixel(c * TW, y, Color.black);
                for (int r = 1; r < 3; r++) for (int x = 0; x < sheet.width; x++) sheet.SetPixel(x, r * TH, Color.black);
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, "lane_strip.png"), sheet.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheet);
                UnityEngine.Object.DestroyImmediate(read);
            }
            finally
            {
                foreach (var o in cleanup)
                {
                    var go = o as GameObject;
                    if (go != null)
                        foreach (var rr in go.GetComponentsInChildren<Renderer>(true))
                            if (rr.sharedMaterial != null) UnityEngine.Object.DestroyImmediate(rr.sharedMaterial);
                    if (o != null) UnityEngine.Object.DestroyImmediate(o);
                }
                if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                EditorSceneManager.CloseScene(scene, false);
            }
        }

        private static Material ToonMat(Color32 c)
        {
            var shader = Shader.Find("Bendrunner/PixelToon") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(shader);
            Color col = c;
            m.SetColor("_BaseColor", col);
            if (m.HasProperty("_ShadeMid")) m.SetColor("_ShadeMid", col * new Color(0.95f, 0.84f, 0.80f, 1f));
            if (m.HasProperty("_ShadeDark")) m.SetColor("_ShadeDark", col * new Color(0.86f, 0.68f, 0.64f, 1f));
            if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", 0f);
            return m;
        }

        private static void Box3(List<UnityEngine.Object> cleanup, Vector3 pos, Vector3 size, Color32 c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = ToonMat(c);
            cleanup.Add(go);
        }
    }
}
