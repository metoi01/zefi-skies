using Bendrunner.Core.Input;
using NUnit.Framework;

namespace Bendrunner.Tests.Input
{
    public class DoubleTapRecognizerTests
    {
        const float W = 400f, H = 800f;

        DoubleTapRecognizer _d;
        SwipeRecognizer _swipe;

        [SetUp]
        public void SetUp()
        {
            _d = new DoubleTapRecognizer();
            _swipe = new SwipeRecognizer();
        }

        static PointerSample P(PointerPhase ph, float x, float y, double t)
        {
            return new PointerSample(ph, x, y, t);
        }

        // Gercek hat: ayni ornek once SwipeRecognizer'a, uretilen komutla birlikte DoubleTapRecognizer'a gider.
        bool Feed(PointerSample s, bool armed = true)
        {
            InputCommand c = _swipe.Feed(s, W, H);
            return _d.Feed(s, c, armed);
        }

        // Kisa dokunus: Began t0, Ended t0 + 0.05. Donus: bu dokunusun cift dokunmayi tamamlayip tamamlamadigi.
        bool Tap(double t0, float x = 200f, float y = 400f, bool armed = true)
        {
            Feed(P(PointerPhase.Began, x, y, t0), armed);
            return Feed(P(PointerPhase.Ended, x, y, t0 + 0.05), armed);
        }

        // Mutasyon: DoubleTapMaxGapSeconds'u buyut/kucult ya da karsilastirmayi kaldir -> kirilir.
        [Test]
        public void IkinciDokunus_AralikIcinde_CiftDokunma()
        {
            Assert.IsFalse(Tap(0.0));
            Assert.IsTrue(Tap(0.15)); // Ended-Ended 0.15 sn
        }

        [Test]
        public void IkinciDokunus_SinirinaYakinIcinde_CiftDokunma()
        {
            Assert.IsFalse(Tap(0.0));
            Assert.IsTrue(Tap(0.29), "Ended-Ended 0.29 <= 0.30");
        }

        [TestCase(0.32)]
        [TestCase(0.40)]
        [TestCase(2.0)]
        public void IkinciDokunus_AralikDisinda_CiftDegil(double ikinciBaslangic)
        {
            Assert.IsFalse(Tap(0.0));
            Assert.IsFalse(Tap(ikinciBaslangic), "Ended-Ended > 0.30");
        }

        // Mutasyon: konum kontrolunu kaldir -> kirilir.
        [Test]
        public void IkinciDokunus_UzakKonumda_CiftDegil()
        {
            Assert.IsFalse(Tap(0.0, 100f, 400f));
            Assert.IsFalse(Tap(0.15, 100f + InputTuning.DoubleTapSlopPixels + 20f, 400f));
        }

        [Test]
        public void IkinciDokunus_YakinKonumda_CiftDokunma()
        {
            Assert.IsFalse(Tap(0.0, 100f, 400f));
            Assert.IsTrue(Tap(0.15, 100f + InputTuning.DoubleTapSlopPixels - 20f, 400f));
        }

        // Mutasyon: tetikten sonra durumu sifirlama -> ucuncu dokunus da tetikler, kirilir.
        [Test]
        public void UcDokunus_TekTetik()
        {
            Assert.IsFalse(Tap(0.0));
            Assert.IsTrue(Tap(0.12));
            Assert.IsFalse(Tap(0.24), "ucuncu dokunus yeni bir 'ilk' Tap");
        }

        [Test]
        public void DortDokunus_IkiTetik()
        {
            int tetik = 0;
            for (int i = 0; i < 4; i++) if (Tap(i * 0.12)) tetik++;
            Assert.AreEqual(2, tetik);
        }

        // Mutasyon: kaydirma komutunda bekleyen Tap'i silme -> kirilir.
        [Test]
        public void KaydirmaSonrasiDokunus_CiftSayilmaz()
        {
            Assert.IsFalse(Tap(0.0));
            // 0.10'da yukari kaydirma (Jump)
            Feed(P(PointerPhase.Began, 200f, 400f, 0.08));
            Feed(P(PointerPhase.Moved, 200f, 480f, 0.10));
            Feed(P(PointerPhase.Ended, 200f, 480f, 0.12));
            Assert.IsFalse(Tap(0.16), "kaydirma araya girdi: bu dokunus ilk Tap");
            Assert.IsTrue(Tap(0.28), "kaydirmadan sonraki iki dokunus yine cift olur");
        }

        [Test]
        public void KaydirmaSonrasiIlkDokunus_OncekiTapiTamamlamaz()
        {
            Assert.IsFalse(Tap(0.0));
            Feed(P(PointerPhase.Began, 200f, 400f, 0.06));
            Feed(P(PointerPhase.Moved, 260f, 400f, 0.08)); // LaneRight
            Assert.IsFalse(_d.HasPendingTap, "kaydirma bekleyen Tap'i siler");
        }

        [Test]
        public void TapOlmayanBirakis_BekleyenTapiSiler()
        {
            Assert.IsFalse(Tap(0.0));
            // 0.2 sn basili tutup 24 px suruklenen (esik alti, Tap sapmasi ustu) dokunus: Tap degil
            Feed(P(PointerPhase.Began, 200f, 400f, 0.06));
            Feed(P(PointerPhase.Moved, 224f, 400f, 0.10));
            Feed(P(PointerPhase.Ended, 224f, 400f, 0.14));
            Assert.IsFalse(_d.HasPendingTap);
            Assert.IsFalse(Tap(0.18), "silindi: bu ilk Tap");
        }

        [Test]
        public void Iptal_BekleyenTapiSiler()
        {
            Assert.IsFalse(Tap(0.0));
            Feed(P(PointerPhase.Began, 200f, 400f, 0.06));
            Feed(P(PointerPhase.Canceled, 200f, 400f, 0.07));
            Assert.IsFalse(Tap(0.14));
        }

        // Mutasyon: armed=false iken de Tap hatirla -> kirilir.
        [Test]
        public void KosuDisi_HicbirSeyHatirlanmaz_Tetiklenmez()
        {
            Assert.IsFalse(Tap(0.0, armed: false));
            Assert.IsFalse(_d.HasPendingTap);
            Assert.IsFalse(Tap(0.12, armed: false));
        }

        [Test]
        public void KosuDisiIlkDokunus_KosuyaGirinceIkinciyle_Birlesmez()
        {
            // "Baslat" dokunusu kosu disiyken (armed false); hemen ardindan kosuda gelen dokunus yalniz ilk Tap olur.
            Assert.IsFalse(Tap(0.0, armed: false));
            Assert.IsFalse(Tap(0.12, armed: true));
        }

        [Test]
        public void Duraklatma_ArasindaTapSilinir()
        {
            Assert.IsFalse(Tap(0.0));
            Feed(P(PointerPhase.Began, 200f, 400f, 0.06), armed: false);
            Feed(P(PointerPhase.Ended, 200f, 400f, 0.08), armed: false);
            Assert.IsFalse(Tap(0.12), "arada kosu disi dokunus: bekleyen Tap silindi");
        }

        // Tek Tap gecikmez: SwipeRecognizer'in Tap'i ayni ornekte hemen doner, DoubleTapRecognizer ilk dokunusta false
        // doner ve komutu degistirmez/tutmaz (komut girisi InputManager'da Tap'i her zaman hemen yayar).
        [Test]
        public void TekTap_AyniOrnekteHemenTapKomutu_GecikmeYok()
        {
            Feed(P(PointerPhase.Began, 200f, 400f, 0.0));
            PointerSample ended = P(PointerPhase.Ended, 200f, 400f, 0.05);
            InputCommand c = _swipe.Feed(ended, W, H);
            Assert.AreEqual(InputCommand.Tap, c, "Tap bu orneklemde hemen cikar");
            Assert.IsFalse(_d.Feed(ended, c, true), "ilk Tap cift dokunma degil");
            Assert.IsTrue(_d.HasPendingTap);
        }

        [Test]
        public void ZamanGeriGitmesi_CiftSayilmaz()
        {
            Assert.IsFalse(Tap(1.0));
            Assert.IsFalse(Tap(0.5), "saat geri gitti: aralik negatif, tetik yok");
        }

        [Test]
        public void Reset_BekleyenTapiSiler()
        {
            Tap(0.0);
            _d.Reset();
            Assert.IsFalse(Tap(0.12));
        }

        [Test]
        public void Esikler_BelgelenmisDegerler()
        {
            Assert.AreEqual(0.30, InputTuning.DoubleTapMaxGapSeconds, 1e-9);
            Assert.Greater(InputTuning.DoubleTapSlopPixels, InputTuning.TapSlopPixels);
        }
    }
}
