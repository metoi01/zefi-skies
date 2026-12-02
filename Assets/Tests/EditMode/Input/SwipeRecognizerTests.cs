using Bendrunner.Core.Input;
using NUnit.Framework;

namespace Bendrunner.Tests.Input
{
    public class SwipeRecognizerTests
    {
        // Kucuk ekran: 400*0.045 = 18 < 28, esik = SwipeMinPixels = 28 (tam sayi, kesin karsilastirma).
        const float SmallW = 400f, SmallH = 800f;
        // Buyuk ekran: kisa kenar 1000 -> oran esigi 45 > 28.
        const float BigW = 1000f, BigH = 2000f;

        SwipeRecognizer _r;

        [SetUp]
        public void SetUp() { _r = new SwipeRecognizer(); }

        static PointerSample P(PointerPhase ph, float x, float y, double t)
        {
            return new PointerSample(ph, x, y, t);
        }

        InputCommand Gesture(float dx, float dy, float w = SmallW, float h = SmallH)
        {
            _r.Feed(P(PointerPhase.Began, 200f, 400f, 0.0), w, h);
            return _r.Feed(P(PointerPhase.Moved, 200f + dx, 400f + dy, 0.05), w, h);
        }

        [Test]
        public void Esik_Sabitleri_KucukEkranda28()
        {
            Assert.AreEqual(28f, InputTuning.SwipeThreshold(SmallW, SmallH));
        }

        // Mutasyon: yon isaretini ters cevir veya bir yonu sil -> ilgili satir kirilir.
        [TestCase(60f, 0f, InputCommand.LaneRight)]
        [TestCase(-60f, 0f, InputCommand.LaneLeft)]
        [TestCase(0f, 60f, InputCommand.Jump)]   // yukari = Y artar
        [TestCase(0f, -60f, InputCommand.Slide)]
        public void DortYon(float dx, float dy, InputCommand beklenen)
        {
            Assert.AreEqual(beklenen, Gesture(dx, dy));
        }

        // Mutasyon: baskin eksen yerine hep yatay (ya da hep dikey) bak -> kirilir.
        [TestCase(100f, 70f, InputCommand.LaneRight)]
        [TestCase(-100f, -70f, InputCommand.LaneLeft)]
        [TestCase(70f, 100f, InputCommand.Jump)]
        [TestCase(-70f, -100f, InputCommand.Slide)]
        public void CaprazHareket_BaskinEksenKazanir(float dx, float dy, InputCommand beklenen)
        {
            Assert.AreEqual(beklenen, Gesture(dx, dy));
        }

        // Mutasyon: baskin ekseni degil bilesik uzakligi (hipotenus) esikle kiyasla -> kirilir.
        [Test]
        public void IkiEksenEsigeYakinAmaHicbiriAsmiyor_Komut_Yok()
        {
            // hipotenus ~35 > 28 ama her eksen 25 < 28
            Assert.AreEqual(InputCommand.None, Gesture(25f, 25f));
        }

        // Mutasyon: >= yerine > kullan -> tam esik satiri kirilir.
        [Test]
        public void TamEsikte_Komut_Verir()
        {
            Assert.AreEqual(InputCommand.LaneRight, Gesture(28f, 0f));
        }

        // Mutasyon: esigi 1px dusur (ya da >= yerine >= esik-1) -> kirilir.
        [Test]
        public void EsikMinusBirPiksel_Komut_Yok()
        {
            Assert.AreEqual(InputCommand.None, Gesture(27f, 0f));
        }

        // Mutasyon: esigi sabit 28 yap (oran dalini sil) -> kirilir.
        [Test]
        public void BuyukEkranda_Esik_OrandanGelir()
        {
            Assert.AreEqual(45f, InputTuning.SwipeThreshold(BigW, BigH), 1e-3f);
            Assert.AreEqual(InputCommand.None, Gesture(44f, 0f, BigW, BigH));
            Assert.AreEqual(InputCommand.LaneRight, Gesture(46f, 0f, BigW, BigH));
        }

        // Mutasyon: komut Moved yerine Ended'da ver -> kirilir.
        [Test]
        public void Komut_BirakmayiBeklemeden_MovedSirasindaGelir()
        {
            _r.Feed(P(PointerPhase.Began, 0f, 0f, 0.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 20f, 0f, 0.02), SmallW, SmallH));
            Assert.AreEqual(InputCommand.LaneRight, _r.Feed(P(PointerPhase.Moved, 45f, 0f, 0.04), SmallW, SmallH));
        }

        // Mutasyon: _fired bayragini kaldir -> ikinci Moved ve Ended ek komut/Tap uretir, kirilir.
        [Test]
        public void TekHareketten_EnFazlaBirKomut()
        {
            _r.Feed(P(PointerPhase.Began, 0f, 0f, 0.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.LaneRight, _r.Feed(P(PointerPhase.Moved, 50f, 0f, 0.05), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 120f, 0f, 0.07), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 120f, 90f, 0.09), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Ended, 120f, 90f, 0.10), SmallW, SmallH));
        }

        // Mutasyon: Began'de _fired sifirlamayi sil -> ikinci hareket komut vermez, kirilir.
        [Test]
        public void YeniParmakHareketi_YenidenKomutVerebilir()
        {
            Assert.AreEqual(InputCommand.LaneLeft, Gesture(-60f, 0f));
            _r.Feed(P(PointerPhase.Ended, 140f, 400f, 0.1), SmallW, SmallH);
            Assert.AreEqual(InputCommand.Jump, Gesture(0f, 60f));
        }

        // Mutasyon: Tap'i hic uretme / Ended'da yanlis kosul -> kirilir.
        [Test]
        public void HizliKisaDokunus_Tap()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.Tap, _r.Feed(P(PointerPhase.Ended, 103f, 102f, 1.10), SmallW, SmallH));
        }

        // Mutasyon: <= yerine < -> tam 0.25 sn satiri kirilir.
        [Test]
        public void TamTapSuresinde_Tap()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.Tap, _r.Feed(P(PointerPhase.Ended, 100f, 100f, 1.25), SmallW, SmallH));
        }

        // Mutasyon: sure kosulunu sil -> kirilir.
        [Test]
        public void YavasKucukHareket_Tap_Degil()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Ended, 102f, 100f, 1.30), SmallW, SmallH));
        }

        // Mutasyon: sapma (slop) kosulunu sil ya da sapmayi 30'a cikar -> kirilir.
        [Test]
        public void HizliAmaSlopuAsanHareket_Tap_Degil()
        {
            // 25 px: slop (20) ustu, kaydirma esigi (28) alti -> ne Tap ne komut.
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 125f, 100f, 1.05), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Ended, 125f, 100f, 1.10), SmallW, SmallH));
        }

        [Test]
        public void SlopAltindaHizliHareket_Tap()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            _r.Feed(P(PointerPhase.Moved, 118f, 100f, 1.05), SmallW, SmallH);
            Assert.AreEqual(InputCommand.Tap, _r.Feed(P(PointerPhase.Ended, 118f, 100f, 1.10), SmallW, SmallH));
        }

        // Akici his: eski esikte (40 px) kacan kisa hizli kaydirma artik komut verir.
        // Mutasyon: SwipeMinPixels'i 40'a geri al -> kirilir.
        [Test]
        public void KisaHizliKaydirma_30px_Komut()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.LaneLeft, _r.Feed(P(PointerPhase.Moved, 70f, 102f, 1.03), SmallW, SmallH));
        }

        // Dokunma/kaydirma karismasi: kaydirma esigi dokunma sapmasindan belirgin buyuk kalmali.
        [Test]
        public void KaydirmaEsigi_DokunmaSapmasindanBuyuk()
        {
            Assert.GreaterOrEqual(InputTuning.SwipeMinPixels - InputTuning.TapSlopPixels, 8f);
            Assert.Greater(InputTuning.TapSlopPixels, InputTuning.IntentDeadPixels, "niyet olu bolgesi dokunma icinde");
        }

        // Titrek dokunus (her yone 19 px'e kadar) komut uretmez, Tap kalir.
        [TestCase(19f, 0f)]
        [TestCase(-19f, 0f)]
        [TestCase(0f, 19f)]
        [TestCase(0f, -19f)]
        [TestCase(13f, -13f)]
        public void TitrekDokunus_KomutDegil_Tap(float dx, float dy)
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 100f + dx * 0.5f, 100f + dy * 0.5f, 1.03), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 100f + dx, 100f + dy, 1.06), SmallW, SmallH));
            Assert.AreEqual(InputCommand.Tap, _r.Feed(P(PointerPhase.Ended, 100f + dx, 100f + dy, 1.10), SmallW, SmallH));
        }

        // Mutasyon: Canceled'i Ended gibi isle -> Tap doner, kirilir.
        [Test]
        public void Canceled_HicbirSeyVermez()
        {
            _r.Feed(P(PointerPhase.Began, 100f, 100f, 1.0), SmallW, SmallH);
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Canceled, 100f, 100f, 1.05), SmallW, SmallH));
            // Iptalden sonra gelen artik Ended de Tap vermez (durum sifirlandi).
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Ended, 100f, 100f, 1.06), SmallW, SmallH));
        }

        // Mutasyon: _active kontrollerini sil -> Began'siz Moved/Ended komut/Tap uretir, kirilir.
        [Test]
        public void BeganOlmadanGelenOrnekler_Yok_Sayilir()
        {
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Moved, 500f, 0f, 0.1), SmallW, SmallH));
            Assert.AreEqual(InputCommand.None, _r.Feed(P(PointerPhase.Ended, 0f, 0f, 0.2), SmallW, SmallH));
        }
    }
}
