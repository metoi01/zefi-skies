using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    public class FlowMeterTests
    {
        private const double Eps = 1e-9;
        private const double Gap = ScoreTuning.CoinStreakGapSeconds;
        private const double FeverSec = 8.0; // Fever Boost (2026-12-01): 5 -> 8 sn

        // Kapasite kadar coin'i 0.1 sn arayla verir; Fever'in basladigi "now"u dondurur.
        private static double FillToFever(FlowMeter flow, double start = 0)
        {
            double now = start;
            for (int i = 0; i < ScoreTuning.FlowCapacityCoins; i++)
            {
                now = start + i * 0.1;
                flow.AddCoin(now);
            }
            return now;
        }

        // KIRILIR: AddCoin sayaci artirmazsa ya da Fill01 bolme/kapasite hesabi bozulursa.
        [Test]
        public void AddCoin_FillsGaugeStepByStep()
        {
            var flow = new FlowMeter();
            flow.AddCoin(0);
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            flow.AddCoin(0.5);
            Assert.AreEqual(2f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            Assert.IsFalse(flow.FeverActive);
        }

        // KIRILIR: seri kontrolu '>' yerine '>=' olursa (tam sinirda kopar) ya da hic kopmazsa.
        [Test]
        public void Coin_ExactlyAtGap_ContinuesStreak()
        {
            var flow = new FlowMeter();
            flow.AddCoin(0);
            flow.AddCoin(Gap); // tam bosluk: seri surer
            Assert.AreEqual(2f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
        }

        // Denge (tasarim ayari): seri koparsa gosterge kopus basina TEK SEFER FlowStreakBreakKeep oranina iner
        // (bugun 1,0: korunur). KIRILIR: oran 0,9'un altina inerse, kopusta gosterge sifirlanirsa ya da yeni coin sayilmazsa.
        [Test]
        public void Coin_AfterGap_KeepsGauge_OneShotKeep()
        {
            Assert.GreaterOrEqual(ScoreTuning.FlowStreakBreakKeep, 0.9f, "tasarim ayari: oran >= 0,9");
            var flow = new FlowMeter();
            for (int i = 0; i < 8; i++) flow.AddCoin(i * 0.1);
            flow.AddCoin(0.7 + Gap + 0.01); // seri koptu: 8 -> floor(8 x oran), +1
            int kept = (int)(8 * ScoreTuning.FlowStreakBreakKeep);
            Assert.AreEqual((kept + 1f) / flow.Capacity, flow.Fill01, 1e-6f);
            Assert.GreaterOrEqual(kept, 7, "gosterge seri koptuktan sonra korunur");
        }

        // KIRILIR: erime periyodik olursa ve oran 1,0'in altindaysa (her bosluk suresinde bir daha: uzun sessizlikte soner).
        [Test]
        public void Tick_LongSilence_NoPeriodicDecay()
        {
            var flow = new FlowMeter();
            for (int i = 0; i < 8; i++) flow.AddCoin(i * 0.1);
            flow.Tick(0.7 + Gap); // sinirda: kopus yok
            Assert.AreEqual(8f / flow.Capacity, flow.Fill01, 1e-6f);
            double t = 0.7 + Gap + 0.01;
            flow.Tick(t);
            float afterBreak = flow.Fill01;
            Assert.AreEqual((int)(8 * ScoreTuning.FlowStreakBreakKeep) / (float)flow.Capacity, afterBreak, 1e-6f, "kopusta tek sefer");
            for (int i = 0; i < 20; i++) { t += Gap + 0.01; flow.Tick(t); }
            Assert.AreEqual(afterBreak, flow.Fill01, 1e-6f, "uzun sessizlikte erime yok (kopus basina tek sefer)");
            Assert.Greater(flow.Fill01, 0f);
        }

        // KIRILIR: dolunca Fever baslamazsa ya da sure FeverDurationSeconds'tan alinmazsa.
        [Test]
        public void FullGauge_StartsFever_WithFullDuration()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            Assert.IsTrue(flow.FeverActive);
            Assert.AreEqual(1f, flow.Fill01, 1e-6f);
            Assert.AreEqual(FeverSec, flow.FeverRemaining, Eps);
            flow.Tick(t + 2.0);
            Assert.AreEqual(FeverSec - 2.0, flow.FeverRemaining, Eps);
        }

        // KIRILIR: Fever 8 sn'den once ya da sonra biterse; bitince gosterge sifirlanmazsa.
        [Test]
        public void Fever_EndsExactlyAfterDuration_AndGaugeResets()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);

            flow.Tick(t + FeverSec - 0.001);
            Assert.IsTrue(flow.FeverActive, "8 sn dolmadan bitmemeli");

            flow.Tick(t + FeverSec);
            Assert.IsFalse(flow.FeverActive, "tam 8. saniyede bitmeli");
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);
            Assert.AreEqual(0.0, flow.FeverRemaining, Eps);
        }

        // Fever Boost (2026-12-01): Fever'daki coin artik yeniden dolum gostergesini (Refill01) doldurur; dolmadan
        // sure uzamaz. KIRILIR: dolum tamamlanmadan sure uzarsa (bitis kayar), Fill01 1'den duserse ya da
        // Fever sonrasi eski seri tasinirsa (Fill 0.1 yerine 0.2 olurdu).
        [Test]
        public void CoinsDuringFever_BelowRefill_DoNotExtend_NorCarryOver()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);

            flow.AddCoin(t + 6.0);
            flow.AddCoin(t + 6.9); // 2 / FeverRefillCoins: dolmadi
            Assert.IsTrue(flow.FeverActive);
            Assert.AreEqual(1f, flow.Fill01, 1e-6f);
            Assert.AreEqual(1, flow.Level);

            flow.Tick(t + FeverSec); // sure uzamadi
            Assert.IsFalse(flow.FeverActive);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);

            // Fever sonrasi bekleme (FlowCooldownSeconds): coin gostergeyi doldurmaz.
            flow.AddCoin(t + FeverSec + 0.1);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f, "bekleme: dolum yok");
            Assert.IsTrue(flow.CoolingDown);
            flow.AddCoin(t + FeverSec + ScoreTuning.FlowCooldownSeconds + 0.01); // yeni seri 1'den
            Assert.AreEqual(1f / flow.Capacity, flow.Fill01, 1e-6f, "kademeli kapasite (ikinci Fever icin)");
        }

        // KIRILIR: Fever sirasinda uzun coin boslugu Fever'i bozarsa (seri kopmasi Fever'i bitirmemeli).
        [Test]
        public void Fever_SurvivesLongCoinGap()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            flow.Tick(t + Gap + 1.0);
            Assert.IsTrue(flow.FeverActive);
        }

        // KIRILIR: Reset Fever'i ya da sayaci temizlemezse.
        [Test]
        public void Reset_ClearsGaugeAndFever()
        {
            var flow = new FlowMeter();
            FillToFever(flow);
            flow.Reset();
            Assert.IsFalse(flow.FeverActive);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);
            Assert.AreEqual(0.0, flow.FeverRemaining, Eps);

            flow.AddCoin(100);
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
        }

        // KIRILIR: Fever suresi degisirse. Tasarim ayari (Fever Boost, 2026-12-01): Fever 8 sn; degisiklik KASITLI olmali.
        [Test]
        public void ScoreTuning_FeverDurationSeconds_IsEight()
        {
            Assert.AreEqual(8.0, ScoreTuning.FeverDurationSeconds);
        }

        // Coin'leri 0.1 sn arayla verir; son "now"u dondurur.
        private static double Coins(FlowMeter flow, int n, double start = 0)
        {
            double now = start;
            for (int i = 0; i < n; i++)
            {
                now = start + i * 0.1;
                flow.AddCoin(now);
            }
            return now;
        }

        // KIRILIR: tasinan coin gosterge coin'inin yarisi (asagi yuvarlanmis) degilse.
        [Test]
        public void CarryOver_Gauge_IsHalfRoundedDown()
        {
            var empty = new FlowMeter();
            Assert.AreEqual(0, empty.CarryOverCoins);
            var one = new FlowMeter();
            Coins(one, 1);
            Assert.AreEqual(0, one.CarryOverCoins, "1 coin: yari 0");
            var forty = new FlowMeter();
            Coins(forty, 40);
            Assert.AreEqual(20, forty.CarryOverCoins);
            var forty1 = new FlowMeter();
            Coins(forty1, 41);
            Assert.AreEqual(20, forty1.CarryOverCoins, "41 coin: asagi yuvarlanir");
        }

        // KIRILIR: Fever'dayken tasinan FlowCapacityCoins / 2 (75 icin 37) degilse.
        [Test]
        public void CarryOver_DuringFever_IsHalfOfFirstCapacity()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            Assert.IsTrue(flow.FeverActive);
            Assert.AreEqual(ScoreTuning.FlowCapacityCoins / 2, flow.CarryOverCoins);
            Assert.AreEqual(37, flow.CarryOverCoins);
            flow.AddCoin(t + 0.1); // Fever'da yeniden dolum coin'i tasimayi degistirmez
            Assert.AreEqual(37, flow.CarryOverCoins);
        }

        // KIRILIR: Fever sonrasi bekleme icinde tasinirsa (bekleme tasinmaz).
        [Test]
        public void CarryOver_DuringCooldown_IsZero()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            flow.Tick(t + FeverSec);
            Assert.IsTrue(flow.CoolingDown);
            Assert.AreEqual(0, flow.CarryOverCoins);
        }

        // KIRILIR: tasinan deger ilk kapasiteye (75) ulasirsa; daha buyuk kademeli kapasitede (110/115) bile < 75 kalmali.
        [Test]
        public void CarryOver_AlwaysBelowFirstCapacity()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            flow.Tick(t + FeverSec + ScoreTuning.FlowCooldownSeconds + 0.01);
            Assert.Greater(flow.Capacity, ScoreTuning.FlowCapacityCoins, "ikinci gosterge daha buyuk");
            double now = t + FeverSec + ScoreTuning.FlowCooldownSeconds + 1.0;
            Coins(flow, flow.Capacity - 1, now); // Fever'a bir coin kala
            Assert.IsFalse(flow.FeverActive);
            Assert.Less(flow.CarryOverCoins, ScoreTuning.FlowCapacityCoins);
            Assert.AreEqual((flow.Capacity - 1) / 2, flow.CarryOverCoins);
        }

        // KIRILIR: tasinan coin gosterge baslangicina yansimazsa ya da ilk Fever (75 - tasinan) coin sonra baslamazsa.
        [Test]
        public void ResetWithCarry_StartsGaugeThere_AndFeverNeedsRemainingCoins()
        {
            const int carry = 20;
            var flow = new FlowMeter();
            flow.Reset(carry);
            Assert.AreEqual((float)carry / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            Assert.IsFalse(flow.FeverActive);
            Assert.AreEqual(ScoreTuning.FlowCapacityCoins, flow.Capacity, "kapasite ilk deger");

            int need = ScoreTuning.FlowCapacityCoins - carry;
            double t = 50; // Reset sonrasi saat: seri saati sifir degil
            Coins(flow, need - 1, t);
            Assert.IsFalse(flow.FeverActive, "bir coin eksik");
            flow.AddCoin(t + need * 0.1);
            Assert.IsTrue(flow.FeverActive, "tam (75 - tasinan) coin sonra Fever");
            Assert.AreEqual(FeverSec, flow.FeverRemaining, Eps);
        }

        // KIRILIR: Reset(startCoins) Fever'i, beklemeyi ya da kademeli kapasiteyi temizlemezse.
        [Test]
        public void ResetWithCarry_ClearsFeverCooldownAndCapacity()
        {
            var flow = new FlowMeter();
            double t = FillToFever(flow);
            flow.Tick(t + FeverSec);
            Assert.IsTrue(flow.CoolingDown);
            flow.Reset(10);
            Assert.IsFalse(flow.CoolingDown);
            Assert.IsFalse(flow.FeverActive);
            Assert.AreEqual(0, flow.FeversThisRun);
            Assert.AreEqual(ScoreTuning.FlowCapacityCoins, flow.Capacity);
            Assert.AreEqual(10f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            flow.AddCoin(0.1); // bekleme yok: coin dolar
            Assert.AreEqual(11f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
        }

        // KIRILIR: tasinan coin uzun beklemede (seri saati sifirken) erirse.
        [Test]
        public void ResetWithCarry_NotErodedBeforeFirstCoin()
        {
            var flow = new FlowMeter();
            flow.Reset(20);
            flow.Tick(1000.0);
            Assert.AreEqual(20f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            flow.AddCoin(1000.1);
            Assert.AreEqual(21f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
        }

        // KIRILIR: negatif/sifir/asiri baslangic degeri gostergeyi bozarsa (negatif doluluk, tasarak tek basina Fever).
        [Test]
        public void ResetWithCarry_ZeroNegativeAndHugeValues_AreSafe()
        {
            var flow = new FlowMeter();
            flow.Reset(0);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);
            flow.Reset(-5);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);
            flow.AddCoin(0);
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);

            flow.Reset(ScoreTuning.FlowCapacityCoins);
            Assert.IsFalse(flow.FeverActive, "tasima tek basina Fever baslatmaz");
            Assert.AreEqual((ScoreTuning.FlowCapacityCoins - 1f) / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
            flow.Reset(int.MaxValue);
            Assert.IsFalse(flow.FeverActive);
            Assert.Less(flow.Fill01, 1f);
            Assert.AreEqual(0, new FlowMeter().CarryOverCoins);
        }

        // KIRILIR: Reset yarim seriyi (Fever'siz) sifirlamazsa.
        [Test]
        public void Reset_ClearsPartialStreak()
        {
            var flow = new FlowMeter();
            flow.AddCoin(0);
            flow.AddCoin(0.1);
            flow.Reset();
            flow.AddCoin(0.2); // eski seri varsa 3 olurdu
            Assert.AreEqual(1f / ScoreTuning.FlowCapacityCoins, flow.Fill01, 1e-6f);
        }
    }
}
