using Bendrunner.Core.Chunks;
using Bendrunner.Core.Score;
using Bendrunner.Fever;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    /// <summary>
    /// Fever Boost cekirdegi (tasarim ayari 2026-12-01): seviye 1..3 yigma, sure yenileme, 2x dolum, seviye 3 bonusu,
    /// carpan tablosu ve tavan, hiz tablosu ve gecilebilirlik siniri min(1,3 v, 31,2), FeverBoost yay/kopru/uyari.
    /// </summary>
    public class FeverBoostCoreTests
    {
        private const double Eps = 1e-9;
        private const int Cap = ScoreTuning.FlowCapacityCoins;
        private const int RefillCoins = ScoreTuning.FeverRefillCoins;
        private const double Step = 0.05; // Fever ici coin araligi (seri boslugunun cok altinda)

        private static double StartFever(FlowMeter flow, double start = 0)
        {
            double now = start;
            for (int i = 0, n = flow.Capacity; i < n; i++)
            {
                now = start + i * 0.1;
                flow.AddCoin(now);
            }
            Assert.IsTrue(flow.FeverActive);
            return now;
        }

        // RefillCoins coin'i Step arayla verir; son coin'in sonucunu dondurur.
        private static FlowCoinResult Refill(FlowMeter flow, ref double now)
        {
            FlowCoinResult r = FlowCoinResult.None;
            for (int i = 0; i < RefillCoins; i++)
            {
                now += Step;
                r = flow.AddCoin(now);
            }
            return r;
        }

        // KIRILIR: Fever seviye 1 ile baslamazsa ya da baslangic sonucu bildirilmezse.
        [Test]
        public void FullGauge_StartsLevelOne()
        {
            var flow = new FlowMeter();
            FlowCoinResult last = FlowCoinResult.None;
            for (int i = 0; i < Cap; i++) last = flow.AddCoin(i * 0.1);
            Assert.AreEqual(FlowCoinResult.FeverStarted, last);
            Assert.AreEqual(1, flow.Level);
            Assert.AreEqual(0f, flow.Refill01, 1e-6f);
        }

        // KIRILIR: yeniden dolum RefillCoins'te tamamlanmazsa ya da yigma kaldirilirsa (seviye 1'de kalirsa) ya da
        // bitis +FeverLevelUpExtendSeconds uzamazsa.
        [Test]
        public void RefillDuringFever_StacksLevel_AndExtendsDuration()
        {
            var flow = new FlowMeter();
            double now = StartFever(flow);
            double start = now;
            for (int i = 0; i < RefillCoins - 1; i++)
            {
                now += Step;
                Assert.AreEqual(FlowCoinResult.None, flow.AddCoin(now), "dolum tamamlanmadan seviye atlamaz");
            }
            Assert.AreEqual((RefillCoins - 1) / (float)RefillCoins, flow.Refill01, 1e-6f);
            Assert.AreEqual(1, flow.Level);

            now += Step;
            Assert.AreEqual(FlowCoinResult.LevelUp, flow.AddCoin(now));
            Assert.AreEqual(2, flow.Level, "boost katlandi");
            Assert.AreEqual(start + ScoreTuning.FeverDurationSeconds + ScoreTuning.FeverLevelUpExtendSeconds - now,
                flow.FeverRemaining, 1e-6, "bitis +3 sn");
            Assert.AreEqual(0f, flow.Refill01, 1e-6f, "gosterge sifirlandi");
            Assert.AreEqual(1f, flow.Fill01, 1e-6f);
        }

        // KIRILIR: seviye 3 siniri yoksa (4'e cikarsa) ya da seviye 3'te dolum MaxLevelRefill vermezse.
        [Test]
        public void LevelCapsAtThree_RefillAtThreeReportsBonus()
        {
            var flow = new FlowMeter();
            double now = StartFever(flow);
            Assert.AreEqual(FlowCoinResult.LevelUp, Refill(flow, ref now));
            Assert.AreEqual(FlowCoinResult.LevelUp, Refill(flow, ref now));
            Assert.AreEqual(3, flow.Level);
            Assert.AreEqual(FlowCoinResult.MaxLevelRefill, Refill(flow, ref now));
            Assert.AreEqual(ScoreTuning.FeverMaxLevel, flow.Level, "en cok L3");
        }

        // KIRILIR (mutasyon): toplam sure tavani kaldirilirsa (yenilemeler Fever'i FeverMaxTotalSeconds'in otesine tasir).
        [Test]
        public void TotalDuration_CappedAtMax()
        {
            var flow = new FlowMeter();
            double start = StartFever(flow);
            double now = start;
            double maxEnd = 0;
            for (int k = 0; k < 5; k++) // yogun coin: 5 yenileme = 8 + 15 sn isterdi
            {
                Refill(flow, ref now);
                Assert.IsTrue(flow.FeverActive);
                maxEnd = System.Math.Max(maxEnd, now - start + flow.FeverRemaining);
            }
            Assert.AreEqual(ScoreTuning.FeverMaxTotalSeconds, maxEnd, 1e-6, "bitis tavana dayandi, asmadi");
            flow.Tick(start + ScoreTuning.FeverMaxTotalSeconds - 0.001);
            Assert.IsTrue(flow.FeverActive);
            flow.Tick(start + ScoreTuning.FeverMaxTotalSeconds);
            Assert.IsFalse(flow.FeverActive, "tavanda biter");
            Assert.AreEqual(20.0, ScoreTuning.FeverMaxTotalSeconds, "tasarim ayari ~20 sn");
        }

        // KIRILIR (mutasyon): Fever sonrasi bekleme kaldirilirsa (bitis aninda coin gostergeyi doldurur).
        [Test]
        public void Cooldown_BlocksFillAfterFever()
        {
            var flow = new FlowMeter();
            double start = StartFever(flow);
            double end = start + ScoreTuning.FeverDurationSeconds;
            flow.Tick(end);
            Assert.IsFalse(flow.FeverActive);
            for (double t = end + 0.1; t < end + ScoreTuning.FlowCooldownSeconds; t += 0.1) flow.AddCoin(t);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f, "bekleme boyunca dolum yok");
            flow.AddCoin(end + ScoreTuning.FlowCooldownSeconds + 0.05);
            Assert.AreEqual(1f / flow.Capacity, flow.Fill01, 1e-6f, "bekleme bitince dolar (kademeli kapasite)");
            Assert.AreEqual(6.0, ScoreTuning.FlowCooldownSeconds, "tasarim ayari ~6 sn");
        }

        // KIRILIR: kapasite kademeli artmazsa (ilk, ikinci, tavan), Reset'te ilk degere donmezse ya da
        // sersemleme indirmesi (Drain) kapasiteyi sifirlarsa.
        [Test]
        public void Capacity_Tiered_ResetToFirst_DrainKeepsTier()
        {
            var flow = new FlowMeter();
            var seen = new System.Collections.Generic.List<int>();
            double now = 0;
            for (int k = 0; k < 6; k++)
            {
                seen.Add(flow.Capacity);
                int cap = flow.Capacity;
                for (int i = 0; i < cap; i++) { now += 0.05; flow.AddCoin(now); }
                Assert.IsTrue(flow.FeverActive, "kapasite kadar coin Fever acar (" + cap + ")");
                now += ScoreTuning.FeverMaxTotalSeconds + ScoreTuning.FlowCooldownSeconds + 0.1;
                flow.Tick(now);
            }
            int first = ScoreTuning.FlowCapacityCoins, second = ScoreTuning.FlowCapacitySecondCoins, max = ScoreTuning.FlowCapacityMaxCoins;
            CollectionAssert.AreEqual(new[] { first, second, System.Math.Min(second + ScoreTuning.FlowCapacityStepCoins, max), max, max, max }, seen);
            Assert.Less(first, second, "ilk Fever daha az coin ister");

            for (int i = 0; i < 20; i++) { now += 0.05; flow.AddCoin(now); }
            int lost = flow.Drain(now, 0.7);
            Assert.AreEqual(6, lost, "20 -> 14");
            Assert.AreEqual(14f / max, flow.Fill01, 1e-6f, "kapasite (tavan) korundu");
            flow.Reset();
            Assert.AreEqual(first, flow.Capacity, "olum / yeni kosu: ilk kapasite");
        }

        // KIRILIR: Fever bitince seviye 0'a / Refill 0'a donmezse ya da sonraki Fever eski seviyeyle baslarsa.
        [Test]
        public void FeverEnd_ResetsLevelAndRefill()
        {
            var flow = new FlowMeter();
            double now = StartFever(flow);
            Refill(flow, ref now);
            now += Step;
            flow.AddCoin(now); // refill 1/RefillCoins
            Assert.AreEqual(2, flow.Level);
            now += ScoreTuning.FeverMaxTotalSeconds + 0.01;
            flow.Tick(now);
            Assert.IsFalse(flow.FeverActive);
            Assert.AreEqual(0, flow.Level);
            Assert.AreEqual(0f, flow.Refill01, 1e-6f);
            Assert.AreEqual(0f, flow.Fill01, 1e-6f);

            double t2 = StartFever(flow, now + ScoreTuning.FlowCooldownSeconds);
            Assert.AreEqual(1, flow.Level, "yeni Fever yine L1");
            Assert.Greater(t2, now);
        }

        // KIRILIR: Fever'da seri kopunca yeniden dolum sifirlanmazsa ya da seri kopmasi Fever'i bitirirse.
        [Test]
        public void RefillStreakGap_ResetsRefill_FeverContinues()
        {
            var flow = new FlowMeter();
            double now = StartFever(flow);
            flow.AddCoin(now + 0.1);
            flow.AddCoin(now + 0.2);
            Assert.AreEqual(2f / RefillCoins, flow.Refill01, 1e-6f);
            flow.Tick(now + 0.2 + ScoreTuning.CoinStreakGapSeconds + 0.01);
            Assert.IsTrue(flow.FeverActive);
            Assert.AreEqual(0f, flow.Refill01, 1e-6f);
        }

        // KIRILIR: carpan tablosu (1/2/3/4) ya da seviye kiskaci bozulursa.
        [Test]
        public void MultiplierTable()
        {
            Assert.AreEqual(1, ScoreTuning.FeverMultiplierFor(0));
            Assert.AreEqual(2, ScoreTuning.FeverMultiplierFor(1));
            Assert.AreEqual(3, ScoreTuning.FeverMultiplierFor(2));
            Assert.AreEqual(4, ScoreTuning.FeverMultiplierFor(3));
            Assert.AreEqual(4, ScoreTuning.FeverMultiplierFor(9));
            Assert.AreEqual(20, ScoreTuning.TotalMultiplierCap);
            Assert.LessOrEqual(ScoreTuning.MultiplierMax * ScoreTuning.FeverMultiplierFor(3), ScoreTuning.TotalMultiplierCap);
        }

        // KIRILIR: near-miss ve seviye carpani carpimsal degilse ya da seviye skora yansimazsa.
        [Test]
        public void RunScore_TotalMultiplier_FollowsLevel_Multiplicative()
        {
            var flow = new FlowMeter();
            var run = new RunScore(flow);
            run.AddNearMiss(); run.AddNearMiss(); // x3
            double now = StartFever(flow);
            Assert.AreEqual(3 * 2, run.TotalMultiplier);
            Refill(flow, ref now);
            Assert.AreEqual(3 * 3, run.TotalMultiplier);
            Refill(flow, ref now);
            Assert.AreEqual(3 * 4, run.TotalMultiplier);
            double before = run.Score;
            run.AddCoin();
            Assert.AreEqual(ScoreTuning.CoinPoints * 12, run.Score - before, Eps);
            run.AddNearMiss(); run.AddNearMiss(); run.AddNearMiss(); // x5 (tavan)
            Assert.AreEqual(20, run.TotalMultiplier, "5 x 4 = tavan 20");
        }

        // KIRILIR: sabit bonus carpanla buyurse ya da negatif bonus kabul edilirse.
        [Test]
        public void FlatBonus_IsUnmultiplied()
        {
            var flow = new FlowMeter();
            var run = new RunScore(flow);
            run.AddNearMiss();
            StartFever(flow);
            run.AddFlatBonus(ScoreTuning.FeverMaxLevelBonusPoints);
            Assert.AreEqual(ScoreTuning.FeverMaxLevelBonusPoints, run.Score, Eps);
            run.AddFlatBonus(-5);
            run.AddFlatBonus(double.NaN);
            Assert.AreEqual(ScoreTuning.FeverMaxLevelBonusPoints, run.Score, Eps);
        }

        // KIRILIR: hiz tablosu (+%10/+%15/+%20) degisirse.
        [Test]
        public void SpeedTable()
        {
            Assert.AreEqual(0f, ScoreTuning.FeverSpeedBoostFor(0));
            Assert.AreEqual(0.10f, ScoreTuning.FeverSpeedBoostFor(1), 1e-6f);
            Assert.AreEqual(0.15f, ScoreTuning.FeverSpeedBoostFor(2), 1e-6f);
            Assert.AreEqual(0.20f, ScoreTuning.FeverSpeedBoostFor(3), 1e-6f);
        }

        // KIRILIR: hiz siniri kaldirilirsa (BoostPad 1,3 x ustune Fever eklenir ya da v_hi 35,1 asilir) ya da var olan hiz
        // azaltilirsa.
        [Test]
        public void FeverSpeed_NeverExceedsPassabilityCap()
        {
            Assert.AreEqual(PassabilityTuning.VHi, FeverSpeed.Cap(30f), 1e-4f);
            Assert.AreEqual(1.3f * 12f, FeverSpeed.Cap(12f), 1e-4f);
            // L3: 24 x 1,2 = 28,8 < 35,1
            Assert.AreEqual(28.8f, FeverSpeed.Apply(24f, 24f, 0.2f), 1e-3f);
            // BoostPad zaten 1,3 x: Fever ek hiz vermez
            Assert.AreEqual(1.3f * 20f, FeverSpeed.Apply(1.3f * 20f, 20f, 0.2f), 1e-3f);
            // Hiz 28 (MaxRunSpeed 27 ustu): 1,3 x 28 = 36,4 > v_hi 35,1 -> 35,1 (eski: 25 ile 32,5 > 31,2)
            Assert.AreEqual(PassabilityTuning.VHi, FeverSpeed.Apply(28f, 28f, 0.3f), 1e-3f);
            // Var olan hiz sinirin ustundeyse azaltilmaz
            Assert.AreEqual(40f, FeverSpeed.Apply(40f, 24f, 0.2f), 1e-4f);
            // Fever yokken degismez
            Assert.AreEqual(17f, FeverSpeed.Apply(17f, 17f, 0f), 1e-6f);
            // Taramali: her tasarim hizinda ve seviyede sinir icinde
            for (float v = PlayerTuning.MinSpeed; v <= PlayerTuning.MaxSpeedCap + 4f; v += 0.5f)
                for (int lv = 0; lv <= 3; lv++)
                    Assert.LessOrEqual(FeverSpeed.Apply(v, v, ScoreTuning.FeverSpeedBoostFor(lv) * 1.01f),
                        System.Math.Max(v, System.Math.Min(1.3f * v, PassabilityTuning.VHi)) + 1e-4f);
        }

        // ---- FeverBoost (oyuncu tarafi, saf C#) ----

        private static float RunBoost(FeverBoost b, int level, float seconds, float dt)
        {
            b.LevelSource = () => level;
            int n = UnityEngine.Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < n; i++) b.Tick(dt, false);
            return b.SpeedBoost;
        }

        // KIRILIR: hiz yay yerine aninda (sicrama) ya da hic yukselmezse; Fever bitince donmezse.
        [Test]
        public void Boost_RisesBySpring_AndReturns()
        {
            var b = new FeverBoost { RemainingSource = () => 5.0 };
            b.LevelSource = () => 1;
            b.Tick(1f / 60f, false);
            Assert.Less(b.SpeedBoost, 0.02f, "ilk karede sicrama yok (yay)");
            Assert.AreEqual(0.10f, RunBoost(b, 1, 1.5f, 1f / 60f), 0.003f, "L1 +%10'a yerlesir");
            Assert.AreEqual(0.20f, RunBoost(b, 3, 1.5f, 1f / 60f), 0.003f, "L3 +%20");
            Assert.AreEqual(0f, RunBoost(b, 0, 1.5f, 1f / 60f), 0.003f, "bitince ayni yayla doner");
        }

        // KIRILIR: yay kare hizina bagliysa (30/60/144 Hz farkli sonuc).
        [Test]
        public void Boost_FrameRateIndependent()
        {
            float a = RunBoost(new FeverBoost { RemainingSource = () => 5.0 }, 2, 0.5f, 1f / 30f);
            float b = RunBoost(new FeverBoost { RemainingSource = () => 5.0 }, 2, 0.5f, 1f / 60f);
            float c = RunBoost(new FeverBoost { RemainingSource = () => 5.0 }, 2, 0.5f, 1f / 144f);
            Assert.AreEqual(b, a, 0.002f);
            Assert.AreEqual(b, c, 0.002f);
        }

        // KIRILIR: dokunulmazlik seviyeye bagli degilse; Gap koprusu Fever'da acilmazsa ya da Fever bittikten sonra
        // Gap disinda da surerse; Gap ortasinda Fever bitince kopru hemen kaybolursa.
        [Test]
        public void Invulnerable_AndGapBridge()
        {
            int level = 0;
            var b = new FeverBoost { LevelSource = () => level, RemainingSource = () => 5.0 };
            b.Tick(0.016f, false);
            Assert.IsFalse(b.Invulnerable);
            Assert.IsFalse(b.BridgeGap(true), "Fever yokken kopru yok");

            level = 1;
            b.Tick(0.016f, false);
            Assert.IsTrue(b.Invulnerable);
            Assert.IsTrue(b.BridgeGap(true));

            level = 0; // Gap ortasinda bitti
            b.Tick(0.016f, false);
            Assert.IsFalse(b.Invulnerable);
            Assert.IsTrue(b.BridgeGap(true), "kopru bu Gap bitene dek surer");
            Assert.IsFalse(b.BridgeGap(false));
            Assert.IsFalse(b.BridgeGap(true), "sonraki Gap'te kopru yok");
        }

        // KIRILIR: Fever bitince dokunulmazlik hiz yayi donerken hemen kesilirse ya da hic bitmezse.
        [Test]
        public void Invulnerable_TailUntilSpeedReturns()
        {
            int level = 3;
            var b = new FeverBoost { LevelSource = () => level, RemainingSource = () => 5.0 };
            for (int i = 0; i < 90; i++) b.Tick(1f / 60f, false);
            level = 0;
            int frames = 0;
            while (b.Invulnerable && frames < 600) { b.Tick(1f / 60f, false); frames++; }
            float tail = frames / 60f;
            Assert.Greater(tail, 0.3f, "yay donusu boyunca dokunulmaz");
            Assert.Less(tail, 1.0f, "kisa: hiz tabana donunce biter");
            Assert.LessOrEqual(b.SpeedBoost, FeverBoost.TailBoostEnd + 1e-4f);
        }

        // Fever bitisinde havada/eylemdeyse dokunulmazlik yere basana dek surer, en cok 2 sn; yerdeyse yalniz
        // hiz kuyrugu; bitisten sonra yeni ziplama kuyrugu yeniden acmaz.
        // KIRILIR (mutasyon): havada tutma kaldirilirsa (1,5 sn havada dokunulmazlik biter) ya da 2 sn tavani kaldirilirsa.
        [Test]
        public void Tail_HoldsWhileAirborne_UntilLanding_CappedAt2s()
        {
            int level = 3;
            var b = new FeverBoost { LevelSource = () => level, RemainingSource = () => 5.0 };
            for (int i = 0; i < 90; i++) b.Tick(1f / 60f, false, false);
            level = 0;
            for (int i = 0; i < 90; i++) // 1,5 sn havada (hiz kuyrugu ~0,5 sn'de biter)
            {
                b.Tick(1f / 60f, false, true);
                Assert.IsTrue(b.Invulnerable, "havadayken dokunulmaz (" + i + ". kare)");
            }
            b.Tick(1f / 60f, false, false); // indi
            Assert.IsFalse(b.Invulnerable, "yere basinca biter");
            b.Tick(1f / 60f, false, true); // yeni ziplama
            Assert.IsFalse(b.Invulnerable, "bitisten sonra yeni ziplama kuyrugu acmaz");

            level = 3;
            var c = new FeverBoost { LevelSource = () => level, RemainingSource = () => 5.0 };
            for (int i = 0; i < 90; i++) c.Tick(1f / 60f, false, true);
            level = 0;
            int frames = 0;
            while (c.Invulnerable && frames < 600) { c.Tick(1f / 60f, false, true); frames++; }
            Assert.AreEqual(FeverBoost.MaxTailSeconds, frames / 60f, 2f / 60f, "surekli havada: tavan 2 sn");
            Assert.AreEqual(2f, FeverBoost.MaxTailSeconds, "tasarim ayari ~2 sn");
        }

        // KIRILIR: son 1 sn'de yanip sonme olmazsa ya da hareketi azaltta yanip sonerse.
        [Test]
        public void Warning_BlinksOnlyWithMotion()
        {
            double remaining = 5.0;
            var b = new FeverBoost { LevelSource = () => 2, RemainingSource = () => remaining };
            for (int i = 0; i < 90; i++) b.Tick(1f / 60f, false);
            Assert.IsFalse(b.Warning);
            Assert.AreEqual(1f, b.Blink01, 1e-4f);

            remaining = 0.9;
            float minBlink = 1f;
            for (int i = 0; i < 30; i++) { b.Tick(1f / 60f, false); minBlink = UnityEngine.Mathf.Min(minBlink, b.Blink01); }
            Assert.IsTrue(b.Warning);
            Assert.Less(minBlink, 0.6f, "uyari yanip sonmesi");

            var rm = new FeverBoost { LevelSource = () => 2, RemainingSource = () => remaining };
            float rmMin = 1f;
            for (int i = 0; i < 60; i++) { rm.Tick(1f / 60f, true); rmMin = UnityEngine.Mathf.Min(rmMin, rm.Blink01); }
            Assert.AreEqual(1f, rmMin, 1e-4f, "hareketi azalt: yanip sonme yok");

        }

        // KIRILIR: Reset hizi/kopruyu temizlemezse.
        [Test]
        public void Reset_ClearsState()
        {
            var b = new FeverBoost { RemainingSource = () => 5.0 };
            RunBoost(b, 3, 1f, 1f / 60f);
            b.BridgeGap(true);
            b.Reset();
            Assert.AreEqual(0f, b.SpeedBoost);
            Assert.AreEqual(0, b.Level);
            b.LevelSource = () => 0;
            b.Tick(0.016f, false);
            Assert.IsFalse(b.BridgeGap(true));
        }
    }
}
