using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Bendrunner.Core.Visual;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.Tests.UI
{
    /// <summary>Ingilizce metin (UiStrings), piksel yazi tipi, tipografik hiyerarsi, kivrik baslik yerlesimi.</summary>
    public class UiTextTests
    {
        private const string TurkishChars = "çğıİöşüÇĞÖŞÜ";

        // UiRoot.Build reads the real saved scores; isolate so the menu text does not depend on who ran the tests.
        private readonly PrefsIsolation _prefs = new PrefsIsolation();

        [SetUp]
        public void SetUp() { _prefs.Begin(); }

        [TearDown]
        public void TearDown() { _prefs.End(); }

        private static string[] AllStrings()
        {
            var list = new System.Collections.Generic.List<string>();
            foreach (FieldInfo f in typeof(UiStrings).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.FieldType == typeof(string)) list.Add((string)f.GetValue(null));
            return list.ToArray();
        }

        // --- UiStrings ----------------------------------------------------------

        [Test]
        public void UiStrings_HicbirMetinBosYaDaNullDegil_VeSayisiYeterli()
        {
            string[] all = AllStrings();
            Assert.GreaterOrEqual(all.Length, 20, "UiStrings alanlari okunamadi");
            foreach (string s in all) Assert.IsFalse(string.IsNullOrWhiteSpace(s), "bos metin");
        }

        [Test]
        public void UiStrings_TurkceKarakterYok_HepsiAscii()
        {
            foreach (string s in AllStrings())
            {
                foreach (char c in s)
                {
                    Assert.IsTrue(TurkishChars.IndexOf(c) < 0, "Turkce karakter '" + c + "': " + s);
                    Assert.Less((int)c, 128, "ASCII disi karakter '" + c + "': " + s);
                }
            }
        }

        [Test]
        public void UiStrings_SabitMetinler_Ingilizce()
        {
            Assert.AreEqual("Play", UiStrings.Play);
            Assert.AreEqual("Sound: On", UiStrings.SoundOn);
            Assert.AreEqual("Sound: Off", UiStrings.SoundOff);
            Assert.AreEqual("SPEED!", UiStrings.SpeedToast);
            Assert.AreEqual("FLOW", UiStrings.Flow);
            Assert.AreEqual("FEVER", UiStrings.Fever);
            Assert.AreEqual("New record!", UiStrings.NewRecord);
            Assert.AreEqual("Again", UiStrings.Again);
            Assert.AreEqual("Paused", UiStrings.Paused);
            Assert.AreEqual("Resume", UiStrings.Resume);
            Assert.AreEqual("Shield", UiStrings.PowerShield);
            Assert.AreEqual("Double Coins", UiStrings.PowerDoubleCoins);
            Assert.AreEqual("High Jump", UiStrings.PowerHighJump);
            Assert.AreEqual("Magnet", UiStrings.PowerMagnet);
        }

        [Test]
        public void UiStrings_BestBicimi()
        {
            Assert.AreEqual("Best: {0}", UiStrings.BestFormat);
            Assert.AreEqual("Best: 0", UiStrings.Best(0));
            Assert.AreEqual("Best: 12,480", UiStrings.Best(12480));
            Assert.AreEqual("x3 Close", UiStrings.NearMiss(3));
            Assert.AreEqual("1,250 m", UiStrings.DistanceMeters(1250));
            Assert.AreEqual(UiStrings.SoundOn, UiStrings.SoundLabel(true));
            Assert.AreEqual(UiStrings.SoundOff, UiStrings.SoundLabel(false));
        }

        [Test]
        public void ArayuzKodunda_StringLiteralindeTurkceKarakterYok()
        {
            string dir = Path.Combine(Application.dataPath, "Scripts", "UI");
            var literal = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"");
            int scanned = 0;
            foreach (string file in Directory.GetFiles(dir, "*.cs"))
            {
                scanned++;
                foreach (string raw in File.ReadAllLines(file))
                {
                    string line = raw.TrimStart();
                    if (line.StartsWith("//")) continue;
                    foreach (Match m in literal.Matches(line))
                        foreach (char c in m.Value)
                            Assert.IsTrue(TurkishChars.IndexOf(c) < 0, Path.GetFileName(file) + ": Turkce karakter '" + c + "' metinde: " + m.Value);
                }
            }
            Assert.Greater(scanned, 10);
        }

        // --- Yazi tipi ve tipografi -------------------------------------------------

        [Test]
        public void YaziTipi_PixelifySans_YuklenirVeDinamik()
        {
            Font f = HudFonts.Get();
            Assert.NotNull(f);
            StringAssert.Contains("Pixelify", f.name, "yedek yazi tipine dusuldu: " + f.name);
            Assert.IsTrue(f.dynamic);
        }

        [Test]
        public void YaziTipi_BoyutlarFontPikseliTamKati()
        {
            foreach (int k in UiTypography.All)
            {
                Assert.GreaterOrEqual(k, 1);
                Assert.AreEqual(0, HudFonts.Size(k) % HudFonts.GridPx, "k=" + k);
                Assert.AreEqual(HudFonts.GridPx * k, HudFonts.Size(k));
            }
        }

        [Test]
        public void RakamYaziTipi_Silkscreen_YuklenirVeDinamik()
        {
            Font f = HudFonts.Digits();
            Assert.NotNull(f);
            StringAssert.Contains("Silkscreen", f.name, "rakam yazi tipi yedege dustu: " + f.name);
            Assert.IsTrue(f.dynamic);
            Assert.IsTrue(HudFonts.DigitsSeparate());
            Assert.AreEqual(HudFonts.DigitGridPx, HudFonts.DigitGrid());
        }

        [Test]
        public void RakamBoyutu_RakamIzgarasininTamKati()
        {
            foreach (int k in UiTypography.All)
            {
                int size = HudFonts.DigitSize(k);
                Assert.AreEqual(0, size % HudFonts.DigitGrid(), "k=" + k + ": rakam boyutu rakam izgarasinin tam kati degil");
                Assert.AreEqual(HudFonts.DigitGrid() * HudFonts.DigitFontPixels(k), size, "k=" + k);
                // Gorsel boy Pixelify ile ayni em (en cok yarim rakam pikseli sapma): rakamlar kucuk ya da buyuk durmaz.
                Assert.AreEqual(HudFonts.Size(k), size, HudFonts.DigitGrid() * 0.5f + 0.01f, "k=" + k);
                foreach (float sc in new[] { 0.3611f, 0.375f, 0.5f, 1f, 1.5f, 2f })
                {
                    int m = UiPixelText.ScreenPixels(HudFonts.DigitFontPixels(k), sc);
                    float screen = UiPixelText.SnappedFontSize(k, sc, true) * sc;
                    Assert.AreEqual(HudFonts.DigitGrid() * m, screen, 0.5f * sc + 0.01f, "k=" + k + " s=" + sc + ": ekran boyutu rakam izgarasinin tam kati");
                }
            }
        }

        [Test]
        public void RakamKonturu_InceVeAltGolgeli_5ile8Ayrisir()
        {
            foreach (int k in UiTypography.All)
            {
                Assert.AreEqual(1, UiPixelText.OutlineUnits(k, true), "rakam konturu 1 birim");
                Assert.LessOrEqual(UiPixelText.OutlineUnits(k, true), UiPixelText.OutlineUnits(k, false), "rakam konturu digerinden ince degil");
                // Bir font pikselinin acik kenari (5'in sag ustu, 8'in ic bosluklari) kontur + golgeden sonra kapanmamali.
                float fontPx = HudFonts.DigitFontPixels(k);
                float open = fontPx - 2 * UiPixelText.OutlineUnits(k, true) - UiPixelText.ShadowUnits(k, true);
                Assert.GreaterOrEqual(open, 2f, "k=" + k + ": acik kenar kontur+golgeyle kapaniyor");
            }
        }

        [Test]
        public void Tipografi_Hiyerarsi_BuyukkenKucuge()
        {
            Assert.Greater(UiTypography.MenuTitle, UiTypography.Score, "menu basligi en buyuk");
            Assert.GreaterOrEqual(UiTypography.Score, UiTypography.Toast, "skor buyuk");
            Assert.Greater(UiTypography.Score, UiTypography.Coin, "skor > coin");
            Assert.Greater(UiTypography.Coin, UiTypography.Label, "coin orta > FLOW etiketi kucuk");
            Assert.Greater(UiTypography.Toast, UiTypography.Label);
            Assert.Greater(UiTypography.Toast, UiTypography.Caption, "toast orta");
        }

        [Test]
        public void PikselOturtma_EkranBoyutuTamKat_Olcek1deDegismez()
        {
            foreach (int k in UiTypography.All)
            {
                Assert.AreEqual(HudFonts.Size(k), UiPixelText.SnappedFontSize(k, 1f), "olcek 1'de tasarim boyutu");
                Assert.AreEqual((float)UiPixelText.OutlineUnits(k), UiPixelText.SnappedDistance(k, 1f), 1e-4f);
                foreach (float s in new[] { 0.3611f, 0.375f, 0.5f, 1.5f, 2f })
                {
                    int m = UiPixelText.ScreenPixels(k, s);
                    float screen = UiPixelText.SnappedFontSize(k, s) * s;
                    Assert.AreEqual(HudFonts.GridPx * m, screen, 0.5f * s + 0.01f, "k=" + k + " s=" + s + ": ekran boyutu 11'in tam kati");
                    float outlinePx = UiPixelText.SnappedDistance(k, s) * s;
                    Assert.AreEqual(Mathf.Round(outlinePx), outlinePx, 1e-3f, "kontur tam ekran pikseli");
                    Assert.GreaterOrEqual(outlinePx, 0.99f);
                }
            }
        }

        // --- Kurulmus arayuz --------------------------------------------------------

        [Test]
        public void KurulmusArayuz_HerMetinPikselOturtmaliVeFontPikseliKati()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                int n = 0;
                foreach (Text t in root.GetComponentsInChildren<Text>(true))
                {
                    n++;
                    var px = t.GetComponent<UiPixelText>();
                    Assert.NotNull(px, t.name + ": UiPixelText yok");
                    int grid = px.Digits ? HudFonts.DigitGrid() : HudFonts.GridPx;
                    Assert.AreEqual(0, t.fontSize % grid, t.name + ": boyut font pikseli kati degil");
                    Assert.AreEqual(px.Digits ? HudFonts.DigitSize(px.Pixels) : HudFonts.Size(px.Pixels), t.fontSize, t.name);
                    Assert.AreEqual(FontStyle.Normal, t.fontStyle, t.name + ": sahte kalin yok");
                }
                Assert.Greater(n, 20);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        [Test]
        public void KurulmusArayuz_AcikMetinKonturluVeKontrast45Ustu()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                int outlined = 0;
                foreach (Text t in root.GetComponentsInChildren<Text>(true))
                {
                    var o = t.GetComponent<Outline>();
                    if (o == null) continue;
                    outlined++;
                    Assert.GreaterOrEqual(Palette.ContrastRatio(t.color, o.effectColor), 4.5f, t.name + ": metin/kontur kontrasti");
                    Assert.AreEqual((Color)Palette.Ink, o.effectColor, t.name);
                    bool lip = false;
                    foreach (Shadow sh in t.GetComponents<Shadow>())
                        if (!(sh is Outline) && sh.effectColor == (Color)Palette.Shadow) lip = true;
                    Assert.IsTrue(lip, t.name + ": hafif golge (Palette.Shadow) yok");
                    var px = t.GetComponent<UiPixelText>();
                    int k = px.Pixels;
                    Assert.AreEqual(UiPixelText.OutlineUnits(k, px.Digits), o.effectDistance.x, 1e-4f, t.name + ": ince kontur");
                    Assert.Less(o.effectDistance.x, k * 0.5f, t.name + ": kontur 1 piksellik kalemlerin ic bosluklarini doldurmamali");
                }
                Assert.Greater(outlined, 8);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        [Test]
        public void KurulmusHud_RakamMetinleri_HudFontsDigitsKullanir_DigerleriPixelify()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                var digitNames = new System.Collections.Generic.HashSet<string> { "Score", "Count", "NearMissBadge" };
                var found = new System.Collections.Generic.HashSet<string>();
                foreach (Text t in root.Hud.GetComponentsInChildren<Text>(true))
                {
                    var px = t.GetComponent<UiPixelText>();
                    if (digitNames.Contains(t.name))
                    {
                        found.Add(t.name);
                        Assert.AreSame(HudFonts.Digits(), t.font, t.name + ": rakam yazi tipi HudFonts.Digits() degil");
                        Assert.IsTrue(px.Digits, t.name + ": UiPixelText.Digits kapali");
                    }
                    else if (t.name == "FlowLabel")
                    {
                        Assert.AreSame(HudFonts.Get(), t.font, "etiket Pixelify kalir");
                        Assert.IsFalse(px.Digits);
                    }
                }
                Assert.AreEqual(digitNames.Count, found.Count, "HUD rakam metinleri bulunamadi: " + string.Join(",", found));
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        [Test]
        public void KurulmusArayuz_MetinlerUiStringsten()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                Assert.AreEqual(UiStrings.Play, root.Menu.Play.LabelText);
                Assert.AreEqual(UiStrings.SoundOn, root.Menu.SoundButton.LabelText);
                Assert.AreEqual(UiStrings.Exit, root.Menu.ExitButton.LabelText);
                Assert.AreEqual(UiStrings.Best(0), root.Menu.BestString);
                Assert.AreEqual(UiStrings.Title, root.Menu.Title.Content);
                Assert.AreEqual(UiStrings.Title.Length, root.Menu.Title.LetterCount, "harf sayisi = metin uzunlugu");
                Assert.AreEqual(UiStrings.Flow, root.Hud.FlowString);
                Assert.AreEqual(UiStrings.Resume, root.Pause.ResumeButton.LabelText);
                Assert.AreEqual(UiStrings.Menu, root.Pause.MenuButton.LabelText);
                Assert.AreEqual(UiStrings.SoundOn, root.Pause.SoundButton.LabelText);
                Assert.AreEqual(UiStrings.Again, root.GameOver.RestartButton.LabelText);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        // --- Kivrik baslik yerlesimi (saf) ------------------------------------------

        [Test]
        public void CurvedLayout_Duz_YDegisimiVeAciYok()
        {
            var p = CurvedText.Layout(new[] { 40f, 40f, 40f, 40f }, 0f);
            Assert.AreEqual(4, p.Length);
            foreach (var l in p) { Assert.AreEqual(0f, l.Y, 1e-4f); Assert.AreEqual(0f, l.AngleDeg, 1e-4f); }
            Assert.AreEqual(-60f, p[0].X, 1e-3f);
            Assert.AreEqual(60f, p[3].X, 1e-3f);
        }

        [Test]
        public void CurvedLayout_Kemer_SimetrikUclarAsagiVeYaySonuAcisi()
        {
            const int n = 10;
            const float bend = 34f;
            var adv = new float[n];
            for (int i = 0; i < n; i++) adv[i] = 70f;
            var p = CurvedText.Layout(adv, bend);

            for (int i = 0; i < n / 2; i++)
            {
                var a = p[i]; var b = p[n - 1 - i];
                Assert.AreEqual(-a.X, b.X, 1e-3f, "x simetrik");
                Assert.AreEqual(a.Y, b.Y, 1e-3f, "y simetrik");
                Assert.AreEqual(-a.AngleDeg, b.AngleDeg, 1e-3f, "aci karsit");
            }
            Assert.Greater(p[n / 2].Y, p[0].Y, "orta harf uclardan yuksek (kemer)");
            Assert.LessOrEqual(p[n / 2 - 1].Y, 0f);
            Assert.Greater(p[0].AngleDeg, 0f, "sol harf saat yonunun tersine egik (yay yukari cikiyor)");
            Assert.Less(p[n - 1].AngleDeg, 0f);
            float expectedEnd = bend * 0.5f * (n - 1) / n;   // son harf merkezinin yay acisi
            Assert.AreEqual(expectedEnd, p[0].AngleDeg, 0.01f);
        }

        [Test]
        public void CurvedLayout_EksiKivrim_Cukur()
        {
            var adv = new[] { 60f, 60f, 60f, 60f, 60f };
            var up = CurvedText.Layout(adv, 30f);
            var down = CurvedText.Layout(adv, -30f);
            Assert.Greater(up[2].Y, up[0].Y);
            Assert.Less(down[2].Y, down[0].Y);
        }
    }
}
