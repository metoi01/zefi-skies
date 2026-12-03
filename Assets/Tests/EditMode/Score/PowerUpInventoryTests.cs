using Bendrunner.Core.Chunks;
using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    // Yalniz InMemorySaveStore kullanilir: gercek PlayerPrefs/registry'ye dokunulmaz.
    public class PowerUpInventoryTests
    {
        InMemorySaveStore _store;
        SaveData _save;
        PowerUpInventory _inv;

        [SetUp]
        public void SetUp()
        {
            _store = new InMemorySaveStore();
            _save = new SaveData(_store);
            _save.Load();
            _inv = new PowerUpInventory(_store);
        }

        // Gercek yol: kosu sonu SubmitRun TotalCoins'i artirir ve depoya yazar.
        void Earn(int coins) { _save.SubmitRun(0, 0, coins); }

        // KIRILIR: fiyatlar degisirse (bilincli denge ayari: testi de guncelle).
        [Test]
        public void Fiyatlar_BelgelenmisDegerler()
        {
            Assert.AreEqual(150, ShopTuning.Price(PowerUpKind.Magnet));
            Assert.AreEqual(250, ShopTuning.Price(PowerUpKind.CoinsDoubled));
            Assert.AreEqual(200, ShopTuning.Price(PowerUpKind.HighJump));
            Assert.AreEqual(300, ShopTuning.Price(PowerUpKind.Invincible));
            Assert.AreEqual(150, _inv.Price(PowerUpKind.Magnet));
        }

        // KIRILIR: kayit anahtarlari degisirse (eski kayitlar/yeni kayitlar kaybolur).
        [Test]
        public void KayitAnahtarlari_Sabit()
        {
            Assert.AreEqual("bendrunner.v1.spentCoins", SaveData.KeySpentCoins);
            Assert.AreEqual("bendrunner.v1.powerUpCount.", SaveData.KeyPowerUpCountPrefix);
        }

        // Eski kayit (envanter anahtarlari yok): sifir envanter, sifir harcama, bakiye = TotalCoins.
        [Test]
        public void EskiKayit_SifirEnvanterleOkunur()
        {
            var old = new InMemorySaveStore();
            old.SetInt(SaveData.KeyBestScore, 4200);
            old.SetInt(SaveData.KeyTotalCoins, 321);
            old.SetInt(SaveData.KeySchemaVersion, 1);
            var inv = new PowerUpInventory(old);

            Assert.AreEqual(321, inv.TotalCoins);
            Assert.AreEqual(0, inv.SpentCoins);
            Assert.AreEqual(321, inv.Balance);
            foreach (PowerUpKind k in new[] { PowerUpKind.Invincible, PowerUpKind.CoinsDoubled, PowerUpKind.HighJump, PowerUpKind.Magnet })
                Assert.AreEqual(0, inv.Count(k));
            Assert.IsNull(inv.Selected);
            Assert.IsNull(inv.TryConsume());
        }

        [Test]
        public void BosDepo_BakiyeSifir_SeciliYok()
        {
            Assert.AreEqual(0, _inv.Balance);
            Assert.IsNull(_inv.Selected);
            Assert.IsFalse(_inv.TryBuy(PowerUpKind.Magnet));
        }

        // Mutasyon: bakiye kontrolunu kaldir -> kirilir.
        [Test]
        public void TryBuy_YetersizBakiye_FalseVeYanEtkisiz()
        {
            Earn(ShopTuning.MagnetPrice - 1);
            int saves = _store.SaveCount;

            Assert.IsFalse(_inv.TryBuy(PowerUpKind.Magnet));

            Assert.AreEqual(0, _inv.Count(PowerUpKind.Magnet));
            Assert.AreEqual(0, _inv.SpentCoins);
            Assert.AreEqual(ShopTuning.MagnetPrice - 1, _inv.Balance);
            Assert.AreEqual(saves, _store.SaveCount, "basarisiz satin alma kayit yazmaz");
            Assert.IsNull(_inv.Selected);
        }

        [Test]
        public void TryBuy_TamBakiye_Basarili_BakiyeSifirlanir()
        {
            Earn(ShopTuning.MagnetPrice);
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.Magnet));
            Assert.AreEqual(1, _inv.Count(PowerUpKind.Magnet));
            Assert.AreEqual(0, _inv.Balance);
            Assert.AreEqual(ShopTuning.MagnetPrice, _inv.SpentCoins);
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected);
        }

        [TestCase(PowerUpKind.Invincible, 300)]
        [TestCase(PowerUpKind.CoinsDoubled, 250)]
        [TestCase(PowerUpKind.HighJump, 200)]
        [TestCase(PowerUpKind.Magnet, 150)]
        public void TryBuy_HerTurFiyatiKadarHarcar(PowerUpKind kind, int price)
        {
            Earn(1000);
            Assert.IsTrue(_inv.TryBuy(kind));
            Assert.AreEqual(1000 - price, _inv.Balance);
            Assert.AreEqual(1, _inv.Count(kind));
        }

        // Mutasyon: ust sinir kontrolunu kaldir -> kirilir.
        [Test]
        public void TryBuy_UstSinirda_FalseVeCoinHarcanmaz()
        {
            Earn(ShopTuning.MagnetPrice * (PowerUpInventory.MaxPerKind + 5));
            for (int i = 0; i < PowerUpInventory.MaxPerKind; i++) Assert.IsTrue(_inv.TryBuy(PowerUpKind.Magnet), "alis " + i);
            int balance = _inv.Balance;
            int spent = _inv.SpentCoins;

            Assert.IsFalse(_inv.TryBuy(PowerUpKind.Magnet), "99'dan sonra");

            Assert.AreEqual(PowerUpInventory.MaxPerKind, _inv.Count(PowerUpKind.Magnet));
            Assert.AreEqual(balance, _inv.Balance);
            Assert.AreEqual(spent, _inv.SpentCoins);
            Assert.IsFalse(_inv.CanBuy(PowerUpKind.Magnet));
            Assert.IsTrue(_inv.CanBuy(PowerUpKind.HighJump), "baska tur etkilenmez");
        }

        // Mutasyon: Balance'ta Max(0, ...) kiskacini kaldir -> kirilir.
        [Test]
        public void Balance_AslaNegatifOlmaz()
        {
            _store.SetInt(SaveData.KeyTotalCoins, 50);
            _store.SetInt(SaveData.KeySpentCoins, 500); // bozuk/elle degistirilmis kayit
            Assert.AreEqual(0, _inv.Balance);
            Assert.IsFalse(_inv.TryBuy(PowerUpKind.Magnet));

            _store.SetInt(SaveData.KeyTotalCoins, -9);
            _store.SetInt(SaveData.KeySpentCoins, -9);
            Assert.AreEqual(0, _inv.Balance);
            Assert.AreEqual(0, _inv.TotalCoins);
            Assert.AreEqual(0, _inv.SpentCoins);
        }

        // Mutasyon: harcamada TotalCoins'i dusur -> kirilir.
        [Test]
        public void Harcama_TotalCoinsiDusurmez()
        {
            Earn(500);
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.Magnet));
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.HighJump));

            Assert.AreEqual(500, _inv.TotalCoins, "omur boyu istatistik azalmaz");
            var reopened = new SaveData(_store);
            reopened.Load();
            Assert.AreEqual(500, reopened.TotalCoins, "kayittaki TotalCoins da ayni");
            Assert.AreEqual(500 - 150 - 200, _inv.Balance);
        }

        [Test]
        public void TotalCoins_HarcamadanSonraKosularlaArtmayaDevamEder()
        {
            Earn(500);
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.Invincible)); // 300 harcandi

            RunResult r = _save.SubmitRun(100, 100, 120);       // SaveData bayat bellekle spent'i ezmemeli
            Assert.AreEqual(620, r.TotalCoins);

            Assert.AreEqual(620, _inv.TotalCoins);
            Assert.AreEqual(300, _inv.SpentCoins, "SaveData.Save harcamayi silmez");
            Assert.AreEqual(320, _inv.Balance);
            Assert.AreEqual(1, new PowerUpInventory(_store).Count(PowerUpKind.Invincible), "adetler de silinmez");
        }

        // Mutasyon: tuketimde adet dusurmeyi kaldir -> kirilir.
        [Test]
        public void TryConsume_SeciliTurdenBirDusurur_TuruDoner()
        {
            Earn(1000);
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Magnet);

            Assert.AreEqual(PowerUpKind.Magnet, _inv.TryConsume());
            Assert.AreEqual(1, _inv.Count(PowerUpKind.Magnet));
            Assert.AreEqual(PowerUpKind.Magnet, _inv.TryConsume());
            Assert.AreEqual(0, _inv.Count(PowerUpKind.Magnet));
            Assert.IsNull(_inv.TryConsume(), "adet bitti");
            Assert.AreEqual(0, _inv.Count(PowerUpKind.Magnet), "eksiye dusmez");
        }

        [Test]
        public void TryConsume_Yok_YanEtkisiz()
        {
            int saves = _store.SaveCount;
            Assert.IsNull(_inv.TryConsume());
            Assert.AreEqual(saves, _store.SaveCount);
        }

        [Test]
        public void TryConsume_BakiyeyeDokunmaz()
        {
            Earn(400);
            _inv.TryBuy(PowerUpKind.Magnet);
            int balance = _inv.Balance;
            _inv.TryConsume();
            Assert.AreEqual(balance, _inv.Balance, "kullanmak coin iade etmez/harcamaz");
        }

        [Test]
        public void Selected_SadeceAdediOlanTurlerdenBiri()
        {
            Earn(2000);
            Assert.IsNull(_inv.Selected);
            _inv.TryBuy(PowerUpKind.Magnet);
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected);
            _inv.TryBuy(PowerUpKind.Invincible);
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected, "yeni alis seciliyi degistirmez");
        }

        // Mutasyon: Cycle'da adedi 0 olani atlamayi kaldir -> kirilir.
        [Test]
        public void CycleSelected_DolularArasindaDoner_BoslariAtlar()
        {
            Earn(5000);
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Invincible);
            _inv.TryBuy(PowerUpKind.CoinsDoubled);
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected);

            Assert.IsTrue(_inv.CycleSelected());
            Assert.AreEqual(PowerUpKind.Invincible, _inv.Selected, "Magnet(3) sonrasi basa sarar");
            Assert.IsTrue(_inv.CycleSelected());
            Assert.AreEqual(PowerUpKind.CoinsDoubled, _inv.Selected);
            Assert.IsTrue(_inv.CycleSelected());
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected, "HighJump'in adedi 0: atlanir");
        }

        [Test]
        public void CycleSelected_TekDoluTurVeyaHicYok_FalseVeDegismez()
        {
            Assert.IsFalse(_inv.CycleSelected());
            Earn(1000);
            _inv.TryBuy(PowerUpKind.HighJump);
            Assert.IsFalse(_inv.CycleSelected());
            Assert.AreEqual(PowerUpKind.HighJump, _inv.Selected);
        }

        [Test]
        public void SeciliTuruBitince_SiradakiDoluTureGecer_HepsiBitinceNull()
        {
            Earn(5000);
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Invincible);

            Assert.AreEqual(PowerUpKind.Magnet, _inv.TryConsume());
            Assert.AreEqual(PowerUpKind.Invincible, _inv.Selected, "Magnet bitti, Invincible secildi");
            Assert.AreEqual(PowerUpKind.Invincible, _inv.TryConsume());
            Assert.IsNull(_inv.Selected);
        }

        // Kalicilik: ayni depodan yeni ornek ve yeni SaveData ile okuma.
        [Test]
        public void Kalicilik_AyniDepodanYeniOrnekOkur()
        {
            Earn(2000);
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Invincible);
            _inv.TryConsume(); // Magnet 1

            var inv2 = new PowerUpInventory(_store);
            var save2 = new SaveData(_store);
            save2.Load();

            Assert.AreEqual(1, inv2.Count(PowerUpKind.Magnet));
            Assert.AreEqual(1, inv2.Count(PowerUpKind.Invincible));
            Assert.AreEqual(0, inv2.Count(PowerUpKind.HighJump));
            Assert.AreEqual(2000, save2.TotalCoins);
            Assert.AreEqual(150 * 2 + 300, inv2.SpentCoins);
            Assert.AreEqual(2000 - 600, inv2.Balance);
            Assert.AreEqual(PowerUpKind.Invincible, inv2.Selected, "secili kayitli degil: ilk dolu tur (sirayla)");
        }

        [Test]
        public void Kalicilik_HerDegisiklikSaveCagirir()
        {
            Earn(1000);
            int before = _store.SaveCount;
            _inv.TryBuy(PowerUpKind.Magnet);
            Assert.AreEqual(before + 1, _store.SaveCount);
            _inv.TryConsume();
            Assert.AreEqual(before + 2, _store.SaveCount);
        }

        [Test]
        public void BozukDepoDegerleri_Kiskaclanir()
        {
            _store.SetInt(SaveData.KeyPowerUpCountPrefix + (int)PowerUpKind.Magnet, 500);
            _store.SetInt(SaveData.KeyPowerUpCountPrefix + (int)PowerUpKind.HighJump, -3);
            var inv = new PowerUpInventory(_store);
            Assert.AreEqual(PowerUpInventory.MaxPerKind, inv.Count(PowerUpKind.Magnet));
            Assert.AreEqual(0, inv.Count(PowerUpKind.HighJump));
        }

        [Test]
        public void GecersizTur_AdetSifir_SatinAlinamaz()
        {
            Earn(100000);
            var bad = (PowerUpKind)99;
            Assert.AreEqual(0, _inv.Count(bad));
            Assert.IsFalse(_inv.CanBuy(bad));
            Assert.IsFalse(_inv.TryBuy(bad));
            Assert.AreEqual(0, _inv.SpentCoins);
        }

        [Test]
        public void Changed_YalnizGercekDegisimdeTetiklenir()
        {
            Earn(1000);
            int n = 0;
            _inv.Changed += () => n++;

            Assert.IsFalse(_inv.TryBuy((PowerUpKind)99));
            Assert.IsNull(_inv.TryConsume());
            Assert.IsFalse(_inv.CycleSelected());
            Assert.AreEqual(0, n);

            _inv.TryBuy(PowerUpKind.Magnet);
            Assert.AreEqual(1, n);
            _inv.TryBuy(PowerUpKind.Invincible);
            Assert.AreEqual(2, n);
            Assert.IsTrue(_inv.CycleSelected());
            Assert.AreEqual(3, n);
            _inv.TryConsume();
            Assert.AreEqual(4, n);
        }

        [Test]
        public void NullDepo_Atar()
        {
            Assert.Throws<System.ArgumentNullException>(() => new PowerUpInventory(null));
        }

        // --- PowerUpUseGate -------------------------------------------------------

        // Mutasyon: bekletme karsilastirmasini kaldir -> kirilir.
        [Test]
        public void UseGate_BekletmeIcindeIkinciGirisReddedilir()
        {
            var g = new PowerUpUseGate(0.6);
            Assert.IsTrue(g.TryEnter(10.0));
            Assert.IsFalse(g.TryEnter(10.3));
            Assert.IsFalse(g.TryEnter(10.59));
            Assert.IsTrue(g.TryEnter(10.61), "bekletme gecti");
        }

        [Test]
        public void UseGate_ReddedilenGiris_BekletmeyiUzatmaz()
        {
            var g = new PowerUpUseGate(0.6);
            Assert.IsTrue(g.TryEnter(0.0));
            Assert.IsFalse(g.TryEnter(0.5));
            Assert.IsTrue(g.TryEnter(0.61), "ilk girisin uzerinden sayilir, reddedilenin degil");
        }

        [Test]
        public void UseGate_IlkGirisHerZamanGecer_ResetTemizler()
        {
            var g = new PowerUpUseGate(0.6);
            Assert.IsTrue(g.TryEnter(0.0), "saat sifirda bile ilk giris gecer");
            Assert.IsFalse(g.TryEnter(0.1));
            g.Reset();
            Assert.IsTrue(g.TryEnter(0.1));
        }
    }
}
