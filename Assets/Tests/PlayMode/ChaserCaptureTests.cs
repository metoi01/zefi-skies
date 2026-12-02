using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Chaser;
using Bendrunner.Core.Chunks;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Chase
{
    /// <summary>
    /// Grumbo ekran kareleri (gercek Level, arayuz dahil; UiShotTests yontemi): Grumbo gizli, sersemleme yalpasi, Grumbo yakin
    /// + "Grumbo is close!", toparlanma "Shook him off!", Caught ani. Telefon 390x844 ve masaustu 9:16 (720x1280).
    /// Grafikli: -testFilter Bendrunner.Tests.Chase.ChaserCaptureTests -&gt; CHASER_SHOTS (varsayilan Logs/captures/chaser).
    /// </summary>
    [Explicit("Grafikli ekran karesi uretir; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class ChaserCaptureTests
    {
        private int _w, _h;
        private string _dir;
        private RenderTexture _uiRt;
        private Camera _uiCam;
        private bool _netOn;
        private System.Func<bool> _net;
        private readonly List<GameObject> _made = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            if (_uiCam != null) Object.Destroy(_uiCam.gameObject);
            yield return UnloadAll();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Phone390() { return Capture(390, 844, "phone"); }

        [UnityTest, Timeout(900000)]
        public IEnumerator Desktop720x1280() { return Capture(720, 1280, "desktop"); }

        private IEnumerator Capture(int w, int h, string tag)
        {
            _w = w; _h = h;
            string root = System.Environment.GetEnvironmentVariable("CHASER_SHOTS");
            _dir = string.IsNullOrEmpty(root) ? "Logs/captures/chaser" : root;
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Level");
            GameWiring gw = FindWiring();
            UseMemorySave(gw.Ui);
            gw.World.PowerUpsEnabled = false; // guclendirici adi toast'i karelere girmesin
            gw.World.Begin(gw.World.Seed);
            _net = () => _netOn;
            _netOn = true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(20);
            ChaserDirector d = gw.Chaser; // GameWiring kurdu
            d.Clearer = new TestClearer(_made); // testin koydugu (dunya disi) engeller kirintiya doner; World baglantisi yerine
            PrepareCapture(gw.Pixel, gw.Sky, gw.Ui);
            yield return Frames(90);

            Save(gw.Pixel, "grumbo_hidden_" + tag);

            yield return Graze(gw);
            yield return Frames(5);
            Save(gw.Pixel, "pufo_stagger_" + tag);
            yield return Frames(40);
            Save(gw.Pixel, "grumbo_close_" + tag);

            // Toparlanma (10 sn temiz kosu): "Shook him off!"
            int rec = d.RecoveriesSeen;
            HideAhead(gw, 400f);
            yield return WaitUntil(() => d.RecoveriesSeen > rec, "toparlanma", 12 * 60);
            yield return Frames(8);
            Save(gw.Pixel, "shook_off_" + tag);

            // Caught: iki sersemleme ust uste.
            yield return Graze(gw);
            yield return Frames(80);
            yield return Graze(gw);
            yield return Frames(40);
            Save(gw.Pixel, "grumbo_caught_world_" + tag, false);
            // Panel tam acildiktan SONRA (arayuz yaylari gercek zamanla ilerler).
            yield return new WaitForSecondsRealtime(1.8f);
            Save(gw.Pixel, "grumbo_caught_" + tag);
            Assert.IsTrue(d.IsCaught);
        }

        private void HideAhead(GameWiring w, float meters)
        {
            Transform p = w.Player.player.transform;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads })
                    foreach (GameObject go in list)
                        if (go.activeSelf && go.transform.position.z > p.position.z - 2f && go.transform.position.z < p.position.z + meters)
                            go.SetActive(false);
        }

        private IEnumerator Graze(GameWiring w)
        {
            Transform p = w.Player.player.transform;
            HideAhead(w, 40f);
            GameObject b = ObstacleFactory.Create(ObstacleKind.Block, 0);
            _made.Add(b);
            float laneX = WorldLayout.LaneX(w.Player.LaneTarget);
            b.transform.position = new Vector3(laneX + (laneX > 0f ? -2.05f : 2.05f), 0f, p.position.z + 7f);
            Physics.SyncTransforms();
            int before = w.Player.Stumble.StumbleCount;
            _netOn = false;
            yield return WaitUntil(() => w.Player.Stumble.StumbleCount > before || GameLogic._gameState != GameLogic.GameState.Playing, "temas", 240);
            _netOn = true;
        }

        private void PrepareCapture(PixelRenderer pixel, SkyController sky, UiRoot ui)
        {
            pixel.Rebuild(_w, _h);
            pixel.enabled = false;
            if (sky != null) sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);
            if (_uiRt != null) Object.Destroy(_uiRt);
            _uiRt = new RenderTexture(_w, _h, 24, RenderTextureFormat.ARGB32);
            _uiCam = new GameObject("CaptureUiCamera").AddComponent<Camera>();
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.cullingMask = 1 << 5;
            _uiCam.orthographic = true;
            _uiCam.targetTexture = _uiRt;
            _uiCam.enabled = false;
            int w = _w, h = _h;
            ui.Frame.ScreenSize = () => new Vector2(w, h);
            ui.Frame.SafeArea = () => new Rect(0, 0, w, h);
            ui.Frame.Refit();
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = _uiCam;
            ui.Canvas.planeDistance = 1f;
        }

        // Test icin engel temizleyici (WorldStreamer yerine): testin koydugu engellerden aralikta olanlar kirintiya doner.
        private sealed class TestClearer : IChunkClearer
        {
            private readonly List<GameObject> _pool;
            public TestClearer(List<GameObject> pool) { _pool = pool; }

            public void ClearObstaclesInRange(float zFrom, float zTo, System.Action<Vector3> onCleared)
            {
                foreach (GameObject go in _pool)
                {
                    if (go == null || !go.activeSelf) continue;
                    Bounds b = go.GetComponent<Collider>().bounds;
                    if (b.max.z < zFrom || b.min.z > zTo) continue;
                    go.SetActive(false);
                    onCleared(b.center);
                }
            }
        }

        private void Save(PixelRenderer pixel, string name, bool withUi = true)
        {
            pixel.TargetCamera.Render();
            RenderTexture world = pixel.Texture;
            Texture2D small = Read(world);
            Canvas.ForceUpdateCanvases();
            _uiCam.Render();
            Texture2D ui = Read(_uiRt);
            int sx = world.width, sy = world.height;
            Color32[] src = small.GetPixels32();
            Color32[] over = ui.GetPixels32();
            var dst = new Color32[_w * _h];
            for (int y = 0; y < _h; y++)
            {
                int yy = Mathf.Min(sy - 1, y * sy / _h);
                for (int x = 0; x < _w; x++)
                {
                    Color32 a = src[yy * sx + Mathf.Min(sx - 1, x * sx / _w)];
                    Color32 b = over[y * _w + x];
                    float t = withUi ? b.a / 255f : 0f;
                    dst[y * _w + x] = new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            Debug.Log("[TGCAP] " + name);
        }

        private static Texture2D Read(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }
    }
}
