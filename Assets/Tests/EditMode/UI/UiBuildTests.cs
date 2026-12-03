using Bendrunner.Core.Visual;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Bendrunner.Tests.UI
{
    /// <summary>Arayuz nesnelerinin yapisi (Play modu gerektirmez; kurulum UiRoot.Build'in kendisi).</summary>
    public class UiBuildTests
    {
        private UiRoot _root;
        private readonly PrefsIsolation _prefs = new PrefsIsolation();

        [SetUp]
        public void SetUp()
        {
            _prefs.Begin();
            _root = UiRoot.Build();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (_root != null) Object.DestroyImmediate(_root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
            finally
            {
                _prefs.End();
            }
        }

        [Test]
        public void AcikRenkliMetinler_HerZamanInkKonturlu()
        {
            int light = 0;
            foreach (Text t in _root.GetComponentsInChildren<Text>(true))
            {
                if (Palette.ContrastRatio(t.color, Palette.Ink) < 3f) continue; // Ink'e yakin koyu metin: acik kart uzerinde
                light++;
                var o = t.GetComponent<Outline>();
                Assert.NotNull(o, t.name + ": acik renkli metinde kontur yok");
                Assert.AreEqual((Color)Palette.Ink, o.effectColor, t.name);
            }
            Assert.Greater(light, 3, "HUD/menu acik metinleri bulunamadi");
        }

        [Test]
        public void KoyuMetinler_AcikZeminde_YeterliKontrast()
        {
            // Kart ve duz dugme zeminleri: HudText (krem), Accent; koyu metin Ink.
            Assert.GreaterOrEqual(Palette.ContrastRatio(Palette.Ink, Palette.HudText), 12f);
            Assert.GreaterOrEqual(Palette.ContrastRatio(Palette.Ink, Palette.Accent), 4.5f);
        }

        [Test]
        public void DokunmaHedefleri_EnAz44pt()
        {
            // 1080 birim = 390 pt genislik: 44 pt ~ 122 birim.
            int count = 0;
            foreach (UiButton b in _root.GetComponentsInChildren<UiButton>(true))
            {
                count++;
                Vector2 size = ((RectTransform)b.transform).sizeDelta;
                Assert.GreaterOrEqual(Mathf.Min(size.x, size.y), 122f, b.name);
            }
            // Oyna, Magaza, Ses, Cikis (menu); 4 kart + 4 Buy + Geri (magaza); Duraklat + depo guclendirici rozeti (HUD);
            // Tekrar; Devam, Music, SFX, Ses, Menu (duraklat; kaydiricilar UiButton uzerinde)
            Assert.AreEqual(21, count);
        }

        [Test]
        public void Ikonlar_12x12_PointFiltre_KonturluVeDolu()
        {
            Sprite[] icons = { PixelIcons.Coin(), PixelIcons.Invincible(), PixelIcons.CoinsDoubled(), PixelIcons.HighJump() };
            foreach (Sprite s in icons)
            {
                Texture2D t = s.texture;
                Assert.AreEqual(12, t.width);
                Assert.AreEqual(12, t.height);
                Assert.AreEqual(FilterMode.Point, t.filterMode);
                int opaque = 0, ink = 0;
                foreach (Color32 c in t.GetPixels32())
                {
                    if (c.a == 0) continue;
                    opaque++;
                    if (c.r == Palette.Ink.r && c.g == Palette.Ink.g && c.b == Palette.Ink.b) ink++;
                }
                Assert.Greater(opaque, 30, s.name);
                Assert.Greater(ink, 8, "kontur (#2B2340) yok");
            }
        }

        [Test]
        public void PanelSprite_KoseSaydam_KenarInk_IcDolgu()
        {
            Sprite s = UiKit.PanelSprite(Palette.Accent, false, 6);
            Texture2D t = s.texture;
            int n = t.width;
            Assert.AreEqual(0, t.GetPixel(0, 0).a, 1e-4f, "kose saydam olmali");
            Color32 edge = t.GetPixel(n / 2, n - 1);
            Assert.AreEqual(Palette.Ink.r, edge.r);
            Color32 mid = t.GetPixel(n / 2, n / 2);
            Assert.AreEqual(Palette.Accent.g, mid.g);
            Assert.AreEqual(FilterMode.Point, t.filterMode);
        }

        [Test]
        public void ExitSupported_YalnizMasaustunde()
        {
            Assert.IsFalse(MenuView.ExitSupported(RuntimePlatform.WebGLPlayer));
            Assert.IsFalse(MenuView.ExitSupported(RuntimePlatform.Android));
            Assert.IsFalse(MenuView.ExitSupported(RuntimePlatform.IPhonePlayer));
            Assert.IsTrue(MenuView.ExitSupported(RuntimePlatform.WindowsPlayer));
        }

        [Test]
        public void FormatInt_BinlikAyirici_Virgul()
        {
            Assert.AreEqual("12,480", UiKit.FormatInt(12480));
            Assert.AreEqual("0", UiKit.FormatInt(0));
        }

        [Test]
        public void Kurulum_BaslangicDurumu_HepsiGizli()
        {
            Assert.IsFalse(_root.Hud.IsShown);
            Assert.IsFalse(_root.Menu.IsShown);
            Assert.IsFalse(_root.GameOver.IsShown);
            Assert.IsFalse(_root.Pause.IsShown);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, _root.Canvas.renderMode);
            Assert.GreaterOrEqual(_root.Canvas.sortingOrder, 100);
            Assert.NotNull(_root.GetComponentInChildren<EventSystem>(true) ?? Object.FindFirstObjectByType<EventSystem>());
        }

        [Test]
        public void SafeFrame_MasaustundeOrtalanmisDikeyCerceve_OlcekGenislikten()
        {
            _root.Frame.ScreenSize = () => new Vector2(1280, 720);
            _root.Frame.SafeArea = () => new Rect(0, 0, 1280, 720);
            _root.Frame.Refit();
            var rt = (RectTransform)_root.Frame.transform;
            // 720 yukseklik -> 405 genislik: 405/1280 = 0.3164
            float width01 = rt.anchorMax.x - rt.anchorMin.x;
            Assert.AreEqual(405f / 1280f, width01, 1e-4f);
            Assert.AreEqual(0.5f, (rt.anchorMin.x + rt.anchorMax.x) * 0.5f, 1e-4f);
            Assert.AreEqual(405f / SafeFrame.ReferenceWidth, _root.Scaler.scaleFactor, 1e-4f);

            // Dar telefon: tum guvenli alan, olcek ekran genisliginden.
            _root.Frame.ScreenSize = () => new Vector2(390, 844);
            _root.Frame.SafeArea = () => new Rect(0, 0, 390, 844);
            _root.Frame.Refit();
            Assert.AreEqual(1f, rt.anchorMax.x - rt.anchorMin.x, 1e-4f);
            Assert.AreEqual(390f / SafeFrame.ReferenceWidth, _root.Scaler.scaleFactor, 1e-4f);
        }
    }
}
