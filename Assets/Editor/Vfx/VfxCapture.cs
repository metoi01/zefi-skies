using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Bendrunner.Core.Visual;
using Bendrunner.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Efekt yakalama araci: kodla kurulan bos sahnede (yol seridi, Pufo yerine kure, VfxDirector) efektleri
    /// sirayla tetikler ve 180x320 RT'den 6x buyutulmus kareler Logs/captures/vfx/*.png yazar (+ zaman seritleri).
    /// Komut (GRAFIKLI, -nographics YOK):
    /// Unity.exe -batchmode -projectPath ... -executeMethod Bendrunner.EditorTools.VfxCapture.Run -quit
    /// Duzenleme modunda MonoBehaviour OnEnable calismaz: abonelikleri yansimayla elle aciyoruz.
    /// </summary>
    public static class VfxCapture
    {
        public const string OutDir = "Logs/captures/vfx";
        private const int W = 180, H = 320, Scale = 6;
        private const float Dt = 1f / 60f;
        private static readonly Vector3 PlayerStart = new Vector3(0f, 0f, 4f);

        private static Camera _cam;
        private static RenderTexture _rt;
        private static Transform _player;
        private static VfxDirector _vfx;
        private static CameraJuice _juice;
        private static float _speed;
        private static readonly List<UnityEngine.Object> Cleanup = new List<UnityEngine.Object>();
        private static GameObject _coinVisual;
        private static GameObject _obstacle;

        [MenuItem("Bendrunner/Vfx/Capture")]
        public static void Run()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Directory.CreateDirectory(OutDir);
                Build();

                Shot("01_coin", 0f, () =>
                {
                    _coinVisual.SetActive(true);
                    _coinVisual.transform.position = _player.position + new Vector3(0.8f, 1.6f, 6f);
                    Step(2);
                },
                () =>
                {
                    _coinVisual.SetActive(false);
                    CollisionDetection.CollidedCoin?.Invoke(_coinVisual);
                }, 1, 4, 9, 16);

                Shot("02_coin_chain", 0f, () =>
                {
                    _coinVisual.SetActive(true);
                    _coinVisual.transform.position = _player.position + new Vector3(0.8f, 1.6f, 6f);
                    Step(2);
                },
                () =>
                {
                    _coinVisual.SetActive(false);
                    for (int i = 0; i < 5; i++) { CollisionDetection.CollidedCoin?.Invoke(_coinVisual); Step(1); }
                }, 1, 5, 10);

                Shot("03_run_dust", 16f, () => { _vfx.Speed01 = 0.3f; Step(90); }, null, 0, 20);
                Shot("04_landing", 16f, () => { _vfx.Speed01 = 0.3f; Step(60); }, () => Bendrunner.PlayerEvents.RaiseLanded(), 3, 8, 16, 28);
                Shot("05_slide", 16f, () => { _vfx.Speed01 = 0.3f; Step(30); Bendrunner.PlayerEvents.RaiseSlid(); }, null, 12, 40);
                Shot("06_lane_change", 16f, () => { _vfx.Speed01 = 0.3f; Step(30); }, () => Bendrunner.PlayerEvents.RaiseLaneChanged(2), 3, 8, 16);
                Shot("07_speed_lines", 22f, () => { _vfx.Speed01 = 1f; Step(5); }, null, 60, 61, 90);
                Shot("08_fever", 18f, () => { _vfx.Speed01 = 0.6f; Step(30); }, () => _vfx.Fever01 = 1f, 3, 10, 40, 100);
                Shot("09_level_up", 18f, () => { _vfx.Speed01 = 0.5f; Step(30); },
                    () => _vfx.NotifyLevelUp(_player.position + new Vector3(0f, 1f, 0f)), 3, 8, 16, 30);
                Shot("10_near_miss", 20f, () =>
                {
                    _vfx.Speed01 = 0.7f;
                    Step(10);
                    _obstacle.SetActive(true);
                    _obstacle.transform.position = _player.position + new Vector3(2.6f, 1f, 12f);
                    Step(10);
                },
                () => _vfx.NotifyNearMiss(new Vector3(1.6f, 1f, _player.position.z + 3f)), 2, 5, 9);
                Shot("11_combo", 22f, () =>
                {
                    _vfx.Speed01 = 1f;
                    _vfx.Fever01 = 1f;
                    Step(60);
                },
                () =>
                {
                    Bendrunner.PlayerEvents.RaiseLanded();
                    _coinVisual.transform.position = _player.position + new Vector3(0.8f, 1.6f, 6f);
                    CollisionDetection.CollidedCoin?.Invoke(_coinVisual);
                    _vfx.NotifyNearMiss(new Vector3(1.6f, 1f, _player.position.z + 3f));
                }, 4, 12);

                Debug.Log("[VfxCapture] tamam: " + OutDir);
            }
            catch (Exception e)
            {
                Debug.LogError("[VfxCapture] BASARISIZ: " + e);
                EditorApplication.Exit(1);
            }
            finally
            {
                Teardown();
                EditorSceneManager.CloseScene(scene, false);
            }
        }

        // ---- sahne ----

        private static void Build()
        {
            Shader.SetGlobalFloat("_CurveStrength", 0.0012f);
            Shader.SetGlobalFloat("_CurveX", 0f);
            Shader.SetGlobalVector("_ToonLightDir", new Vector3(0.4f, 0.8f, -0.3f).normalized);

            var camGo = new GameObject("CaptureCam");
            Cleanup.Add(camGo);
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Palette.SkyTop;
            _cam.fieldOfView = 60f;
            _cam.nearClipPlane = 5.5f;
            _cam.farClipPlane = 400f;
            _cam.allowMSAA = false;
            _cam.allowHDR = false;
            _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
            _cam.targetTexture = _rt;
            camGo.transform.rotation = Quaternion.Euler(7f, 0f, 0f);

            // Yol: 12 m genis, uzun serit + iki kenar.
            MakeBox("Road", new Vector3(0f, -0.1f, 200f), new Vector3(12f, 0.2f, 400f), Palette.RoadPink, false);
            MakeBox("EdgeL", new Vector3(-6.1f, 0f, 200f), new Vector3(0.3f, 0.3f, 400f), Palette.RoadEdge, false);
            MakeBox("EdgeR", new Vector3(6.1f, 0f, 200f), new Vector3(0.3f, 0.3f, 400f), Palette.RoadEdge, false);

            // Pufo yerine kure (ayaklar y = 0 -> merkez 0,75).
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "PufoStandIn";
            UnityEngine.Object.DestroyImmediate(ball.GetComponent<Collider>());
            ball.transform.localScale = Vector3.one * 1.5f;
            ball.GetComponent<Renderer>().sharedMaterial = ToonMat(Palette.PufoBody, true);
            Cleanup.Add(ball);
            var pl = new GameObject("Player");
            Cleanup.Add(pl);
            _player = pl.transform;
            _player.position = PlayerStart;
            ball.transform.SetParent(_player, false);
            ball.transform.localPosition = new Vector3(0f, 0.75f, 0f);

            _coinVisual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(_coinVisual.GetComponent<Collider>());
            _coinVisual.transform.localScale = new Vector3(0.9f, 0.9f, 0.2f);
            _coinVisual.GetComponent<Renderer>().sharedMaterial = ToonMat(Palette.CoinBody, true);
            _coinVisual.SetActive(false);
            Cleanup.Add(_coinVisual);

            _obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(_obstacle.GetComponent<Collider>());
            _obstacle.transform.localScale = new Vector3(2f, 2f, 2f);
            _obstacle.GetComponent<Renderer>().sharedMaterial = ToonMat(Palette.ObstacleLavender, true);
            _obstacle.SetActive(false);
            Cleanup.Add(_obstacle);

            _vfx = VfxDirector.Install(null, _player, _cam);
            _vfx.AutoTick = false;
            _juice = _cam.GetComponent<CameraJuice>();
            _juice.AutoTick = false;
            InvokeMessage(_vfx, "OnEnable");
            InvokeMessage(_juice, "OnEnable");
            Cleanup.Add(_vfx.gameObject);
            Follow();
        }

        private static void Teardown()
        {
            if (_vfx != null) { InvokeMessage(_vfx, "OnDisable"); InvokeMessage(_vfx, "OnDestroy"); }
            if (_juice != null) InvokeMessage(_juice, "OnDisable");
            Bendrunner.PlayerEvents.ClearAll();
            if (_cam != null) _cam.targetTexture = null;
            if (_rt != null) { _rt.Release(); UnityEngine.Object.DestroyImmediate(_rt); }
            foreach (var o in Cleanup)
            {
                if (o == null) continue;
                var go = o as GameObject;
                if (go != null)
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                UnityEngine.Object.DestroyImmediate(o);
            }
            Cleanup.Clear();
        }

        private static void InvokeMessage(object target, string name)
        {
            var m = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m != null) m.Invoke(target, null);
        }

        private static Material ToonMat(Color32 c, bool outline)
        {
            var m = new Material(Shader.Find("Bendrunner/PixelToon"));
            Color col = c;
            m.SetColor("_BaseColor", col);
            m.SetColor("_ShadeMid", col * new Color(0.95f, 0.84f, 0.80f, 1f));
            m.SetColor("_ShadeDark", col * new Color(0.86f, 0.68f, 0.64f, 1f));
            m.SetFloat("_OutlineWidth", outline ? 1f : 0f);
            return m;
        }

        private static void MakeBox(string name, Vector3 pos, Vector3 size, Color32 c, bool outline)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = pos;
            go.transform.localScale = size;
            var m = ToonMat(c, outline);
            m.SetColor("_ShadeMid", (Color)c);
            m.SetColor("_ShadeDark", (Color)c);
            go.GetComponent<Renderer>().sharedMaterial = m;
            Cleanup.Add(go);
        }

        // ---- adimlama ----

        private static void Follow()
        {
            _cam.transform.position = _player.position + new Vector3(0f, 5f, -8f);
        }

        private static void Step(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                _player.position += new Vector3(0f, 0f, _speed * Dt);
                Follow();
                _juice.Tick(Dt);
                _vfx.Tick(Dt);
            }
        }

        private static void ResetScene()
        {
            _vfx.Pool.ReleaseAll();
            _vfx.Fever01 = 0f;
            _vfx.Speed01 = 0f;
            _speed = 0f;
            _player.position = PlayerStart;
            _coinVisual.SetActive(false);
            _obstacle.SetActive(false);
            Bendrunner.PlayerEvents.RaiseSlideEnded();
            Step(2); // oyuncu konumunu yeniden okut (negatif sicrama 0'a kirpilir)
        }

        /// <summary>Sahneyi hazirla, tetikle, istenen kare sayilarinda goruntu al (her kare 6x PNG + 3x zaman seridi).</summary>
        private static void Shot(string name, float speed, Action prepare, Action trigger, params int[] framesAfter)
        {
            ResetScene();
            _speed = speed;
            prepare?.Invoke();
            trigger?.Invoke();

            var tiles = new List<Texture2D>();
            int at = 0;
            int peak = 0;
            for (int k = 0; k < framesAfter.Length; k++)
            {
                int target = framesAfter[k];
                if (target > at) { Step(target - at); at = target; }
                peak = Mathf.Max(peak, _vfx.Pool.ActiveCount);
                var small = Render();
                File.WriteAllBytes(Path.Combine(OutDir, name + "_f" + target.ToString("00") + ".png"), Upscale(small, Scale).EncodeToPNG());
                tiles.Add(small);
            }
            WriteStrip(name, tiles);
            foreach (var t in tiles) UnityEngine.Object.DestroyImmediate(t);
            Debug.Log("[VfxCapture] " + name + ": " + framesAfter.Length + " kare, tepe parcacik " + peak + " / " + QuadPool.DefaultCapacity);
        }

        private static Texture2D Render()
        {
            var prev = RenderTexture.active;
            _cam.Render();
            RenderTexture.active = _rt;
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

        // Zaman seridi: kareler yan yana (3x), tek bakista kiyas icin.
        private static void WriteStrip(string name, List<Texture2D> tiles)
        {
            const int k = 3;
            int tw = W * k, th = H * k;
            var sheet = new Texture2D(tw * tiles.Count + 6 * (tiles.Count - 1), th, TextureFormat.RGBA32, false);
            var bg = new Color32[sheet.width * sheet.height];
            Color32 b = Palette.Ink;
            for (int i = 0; i < bg.Length; i++) bg[i] = b;
            sheet.SetPixels32(bg);
            for (int i = 0; i < tiles.Count; i++)
            {
                var up = Upscale(tiles[i], k);
                sheet.SetPixels(i * (tw + 6), 0, tw, th, up.GetPixels());
                UnityEngine.Object.DestroyImmediate(up);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, name + "_strip.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }
    }
}
