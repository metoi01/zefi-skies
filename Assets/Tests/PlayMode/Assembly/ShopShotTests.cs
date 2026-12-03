using System.Collections;
using System.IO;
using Bendrunner.Core.Score;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;
using CoreKind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Shop screenshots on the real Menu scene, phone 390x844 and desktop 1280x720: menu (Shop button and balance),
    /// shop opening mid-motion, shop with no coins, shop with coins, shop after buying. Same method as UiShotTests
    /// (world render texture scaled nearest-neighbour, UI from its own render texture on top). Saved data is in memory.
    /// Run with graphics: -testFilter Bendrunner.Tests.Assembly.ShopShotTests -> Logs/captures/shop/ (or SHOP_SHOTS_DIR)
    /// </summary>
    [Explicit("Writes screenshots with graphics; run by hand or by filter")]
    [Category("Capture")]
    public class ShopShotTests
    {
        private int _w, _h;
        private string _dir;
        private RenderTexture _uiRt;
        private Camera _uiCam;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            if (_uiRt != null) Object.Destroy(_uiRt);
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Phone390() { return Capture(390, 844); }

        [UnityTest]
        public IEnumerator Desktop1280() { return Capture(1280, 720); }

        private IEnumerator Capture(int w, int h)
        {
            _w = w; _h = h;
            string root = System.Environment.GetEnvironmentVariable("SHOP_SHOTS_DIR");
            _dir = string.IsNullOrEmpty(root) ? "Logs/captures/shop" : root;
            Directory.CreateDirectory(_dir);
            string tag = w + "x" + h;

            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);

            yield return LoadScene("Menu");
            MenuWiring menu = Object.FindFirstObjectByType<MenuWiring>();
            UiRoot ui = UiRoot.Instance;
            PrepareCapture(menu.Pixel, menu.Sky, ui);
            var store = new InMemorySaveStore();
            store.SetInt(SaveData.KeyBestScore, 0);
            ui.Session.Init(store);
            ui.Menu.SetBest(0);

            // 1) Menu at rest, new player (balance 0).
            yield return Settle(ui, () => ui.Menu.StartedItemCount == ui.Menu.ItemCount);
            Save(menu.Pixel, "menu_" + tag);

            // 2) Shop opening (mid-motion) and at rest, no coins.
            ui.OpenShop();
            yield return new WaitForSecondsRealtime(0.09f);
            Save(menu.Pixel, "shop_opening_" + tag);
            yield return Settle(ui, () => ui.Shop.CardProgress(ui.Shop.CardCount - 1) > 0.999f);
            Save(menu.Pixel, "shop_empty_" + tag);
            Assert.IsFalse(ui.Shop.BuyButton(0).interactable);

            // 3) Coins from earlier runs: 1,090 (enough for everything).
            ui.CloseShop();
            yield return Settle(ui, () => ui.Shop.SheetProgress < 0.001f);
            store.SetInt(SaveData.KeyTotalCoins, 1090);
            yield return Settle(ui, () => ui.Menu.BalanceString == "1,090");
            Save(menu.Pixel, "menu_funds_" + tag);
            ui.OpenShop();
            yield return Settle(ui, () => ui.Shop.CardProgress(ui.Shop.CardCount - 1) > 0.999f);
            Save(menu.Pixel, "shop_funds_" + tag);

            // 4) After buying 2 Magnet, 1 High Jump and 1 Shield (290 left), High Jump selected: Shield (300) is now out of reach.
            ShopView shop = ui.Shop;
            shop.BuyButton(shop.IndexOf(CoreKind.Magnet)).Press();
            shop.BuyButton(shop.IndexOf(CoreKind.Magnet)).Press();
            shop.BuyButton(shop.IndexOf(CoreKind.HighJump)).Press();
            shop.BuyButton(shop.IndexOf(CoreKind.Invincible)).Press();
            shop.CardButton(shop.IndexOf(CoreKind.HighJump)).Press();
            yield return new WaitForSecondsRealtime(0.06f);
            Save(menu.Pixel, "shop_buying_" + tag);   // counters mid-roll
            yield return Settle(ui, () => shop.BalanceString == UiKit.FormatInt(ui.Session.Inventory.Balance));
            yield return new WaitForSecondsRealtime(0.6f);
            Save(menu.Pixel, "shop_bought_" + tag);
            Assert.AreEqual(2, ui.Session.Inventory.Count(CoreKind.Magnet));
            Assert.AreEqual(CoreKind.HighJump, ui.Session.Inventory.Selected);
        }

        // UI springs run on unscaled time: wait real time, then a little more so pulses come to rest.
        private static IEnumerator Settle(UiRoot ui, System.Func<bool> done)
        {
            float end = Time.realtimeSinceStartup + 5f;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(done(), "UI did not settle");
            yield return new WaitForSecondsRealtime(0.4f);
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

        private void Save(PixelRenderer pixel, string name)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture world = pixel.Texture;
            cam.Render();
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
                    float t = b.a / 255f;
                    dst[y * _w + x] = new Color32(
                        (byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);
                }
            }
            var big = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(ui);
            Object.Destroy(big);
            TestContext.Out.WriteLine("[ShopShot] " + name);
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
